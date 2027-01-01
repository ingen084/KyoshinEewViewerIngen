using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace BosaiNetworkSharp.WebSocket;

/// <summary>
/// BosaiNetwork バイナリ WebSocket の単一接続クライアント
/// </summary>
public sealed class BosaiNetworkWebSocket : IDisposable
{
	private const int MaxFrameBytes = 16 * 1024 * 1024;
	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan PongTimeout = TimeSpan.FromSeconds(15);

	private ILogger Logger { get; }
	private TimeProvider TimeProvider { get; }
	private ClientWebSocket WebSocket { get; } = new();
	private CancellationTokenSource SessionCts { get; } = new();
	private SemaphoreSlim SendLock { get; } = new(1, 1);

	private ITimer? _pingTimer;
	private ITimer? _pongTimeoutTimer;
	private long _pingSentTimestamp;
	private int _awaitingPong;
	private int _closedRaised;
	private bool _disposed;

	public bool IsConnected { get; private set; }
	public Guid? ConnectionId { get; private set; }

	public event Action<BosaiNetworkWebSocket, BosaiNetworkConnectedFrame>? Connected;
	public event Action<BosaiNetworkWebSocket, BosaiNetworkDataFrame>? DataReceived;
	public event Action<BosaiNetworkWebSocket, BosaiNetworkMigrateFrame>? MigrateRequested;
	public event Action<BosaiNetworkWebSocket, TimeSpan>? PingCompleted;
	public event Action<BosaiNetworkWebSocket, int?, string?>? Closed;

	public BosaiNetworkWebSocket(
		string? userAgent = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null)
	{
		Logger = logger ?? NullLogger.Instance;
		TimeProvider = timeProvider ?? TimeProvider.System;
		if (!string.IsNullOrWhiteSpace(userAgent))
			WebSocket.Options.SetRequestHeader("User-Agent", userAgent);
		// アプリケーション層のバイナリ ping/pong で死活監視を行う
		WebSocket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
	}

	/// <summary>
	/// 指定したチケット付き URL へ接続し、受信ループを開始する
	/// </summary>
	public async Task ConnectAsync(Uri uri, CancellationToken cancellationToken = default)
	{
		using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(SessionCts.Token, cancellationToken);
		linkedCts.CancelAfter(ConnectTimeout);

		await WebSocket.ConnectAsync(uri, linkedCts.Token).ConfigureAwait(false);

		_pingTimer = TimeProvider.CreateTimer(_ => _ = SendPingAsync(), null, PingInterval, PingInterval);
		_pongTimeoutTimer = TimeProvider.CreateTimer(_ => OnPongTimeout(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

		_ = Task.Run(ReceiveLoopAsync);
	}

	/// <summary>
	/// セッションを正常終了または中断する
	/// </summary>
	public async Task CloseAsync(WebSocketCloseStatus status = WebSocketCloseStatus.NormalClosure, string? description = null)
	{
		StopTimers();
		try
		{
			if (WebSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
			{
				using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
				await WebSocket.CloseAsync(status, description, closeCts.Token).ConfigureAwait(false);
			}
		}
		catch (Exception ex)
		{
			Logger.LogDebug(ex, "BosaiNetwork WebSocket のクローズ中に例外が発生しました");
		}
		finally
		{
			try { SessionCts.Cancel(); }
			catch (ObjectDisposedException) { }
		}
	}

	private async Task ReceiveLoopAsync()
	{
		int? closeCode = null;
		string? closeDescription = null;
		var buffer = new byte[16 * 1024];
		using var messageStream = new MemoryStream();

		try
		{
			while (WebSocket.State == WebSocketState.Open && !SessionCts.IsCancellationRequested)
			{
				messageStream.SetLength(0);
				ValueWebSocketReceiveResult result;
				do
				{
					result = await WebSocket.ReceiveAsync(buffer.AsMemory(), SessionCts.Token).ConfigureAwait(false);
					if (result.MessageType == WebSocketMessageType.Close)
					{
						closeCode = WebSocket.CloseStatus is { } s ? (int)s : null;
						closeDescription = WebSocket.CloseStatusDescription;
						if (WebSocket.State == WebSocketState.CloseReceived)
						{
							try
							{
								using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
								await WebSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, closeCts.Token).ConfigureAwait(false);
							}
							catch { }
						}
						return;
					}

					if (messageStream.Length + result.Count > MaxFrameBytes)
					{
						Logger.LogWarning("BosaiNetwork から受信したフレームが上限サイズを超えたため切断します");
						await CloseAsync(WebSocketCloseStatus.MessageTooBig, "Frame too big").ConfigureAwait(false);
						return;
					}
					messageStream.Write(buffer, 0, result.Count);
				} while (!result.EndOfMessage);

				if (result.MessageType != WebSocketMessageType.Binary)
				{
					Logger.LogDebug("バイナリ以外の WebSocket フレームを受信したため無視します: {MessageType}", result.MessageType);
					continue;
				}

				HandleBinaryFrame(messageStream.GetBuffer().AsSpan(0, (int)messageStream.Length));
			}
		}
		catch (OperationCanceledException) when (SessionCts.IsCancellationRequested)
		{
			closeCode ??= (int)WebSocketCloseStatus.NormalClosure;
		}
		catch (WebSocketException ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork WebSocket の受信中に通信エラーが発生しました");
			closeCode ??= WebSocket.CloseStatus is { } s ? (int)s : 1006;
			closeDescription ??= WebSocket.CloseStatusDescription ?? ex.Message;
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork WebSocket の受信ループで例外が発生しました");
			closeCode ??= 1006;
			closeDescription ??= ex.Message;
		}
		finally
		{
			IsConnected = false;
			StopTimers();
			RaiseClosedOnce(closeCode, closeDescription);
		}
	}

	private void HandleBinaryFrame(ReadOnlySpan<byte> payload)
	{
		BosaiNetworkBinaryFrame frame;
		try
		{
			frame = BosaiNetworkBinaryFrameParser.Parse(payload);
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork バイナリフレームの解析に失敗しました ({Length} bytes)", payload.Length);
			return;
		}

		switch (frame)
		{
			case BosaiNetworkPingFrame:
				// サーバーからの ping には即座に pong を返す
				_ = SendBinaryAsync(BosaiNetworkBinaryFrameParser.PongPayload);
				break;

			case BosaiNetworkPongFrame:
				if (Interlocked.Exchange(ref _awaitingPong, 0) == 1)
				{
					_pongTimeoutTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
					var rtt = Stopwatch.GetElapsedTime(_pingSentTimestamp);
					PingCompleted?.Invoke(this, rtt);
				}
				break;

			case BosaiNetworkConnectedFrame connected:
				IsConnected = true;
				ConnectionId = connected.ConnectionId;
				Connected?.Invoke(this, connected);
				break;

			case BosaiNetworkDataFrame data:
				DataReceived?.Invoke(this, data);
				break;

			case BosaiNetworkMigrateFrame migrate:
				MigrateRequested?.Invoke(this, migrate);
				break;

			case BosaiNetworkUnknownFrame unknown:
				Logger.LogDebug("未知のバイナリフレーム種別を無視しました: 0x{MessageType:X2}", unknown.MessageType);
				break;
		}
	}

	private async Task SendPingAsync()
	{
		if (SessionCts.IsCancellationRequested || WebSocket.State != WebSocketState.Open)
			return;
		// 仕様: ping は並行送信せず、前の pong を待機中は追加送信しない
		if (Interlocked.CompareExchange(ref _awaitingPong, 1, 0) != 0)
			return;

		_pingSentTimestamp = Stopwatch.GetTimestamp();
		_pongTimeoutTimer?.Change(PongTimeout, Timeout.InfiniteTimeSpan);

		if (!await SendBinaryAsync(BosaiNetworkBinaryFrameParser.PingPayload).ConfigureAwait(false))
		{
			Interlocked.Exchange(ref _awaitingPong, 0);
			_pongTimeoutTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
	}

	private void OnPongTimeout()
	{
		if (Interlocked.Exchange(ref _awaitingPong, 0) != 1)
			return;
		Logger.LogWarning("BosaiNetwork WebSocket の pong 応答がタイムアウトしたため再接続します");
		try { SessionCts.Cancel(); }
		catch (ObjectDisposedException) { }
	}

	private async Task<bool> SendBinaryAsync(byte[] payload)
	{
		try
		{
			await SendLock.WaitAsync(SessionCts.Token).ConfigureAwait(false);
			try
			{
				if (WebSocket.State != WebSocketState.Open || SessionCts.IsCancellationRequested)
					return false;
				await WebSocket.SendAsync(payload, WebSocketMessageType.Binary, endOfMessage: true, SessionCts.Token).ConfigureAwait(false);
				return true;
			}
			finally
			{
				SendLock.Release();
			}
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (Exception ex)
		{
			Logger.LogDebug(ex, "BosaiNetwork WebSocket への送信に失敗しました");
			return false;
		}
	}

	private void StopTimers()
	{
		try { _pingTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); }
		catch (ObjectDisposedException) { }
		try { _pongTimeoutTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); }
		catch (ObjectDisposedException) { }
	}

	private void RaiseClosedOnce(int? closeCode, string? closeDescription)
	{
		if (Interlocked.Exchange(ref _closedRaised, 1) == 0)
			Closed?.Invoke(this, closeCode, closeDescription);
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		StopTimers();
		try { SessionCts.Cancel(); }
		catch (ObjectDisposedException) { }
		_pingTimer?.Dispose();
		_pongTimeoutTimer?.Dispose();
		WebSocket.Dispose();
		SendLock.Dispose();
		SessionCts.Dispose();
	}
}
