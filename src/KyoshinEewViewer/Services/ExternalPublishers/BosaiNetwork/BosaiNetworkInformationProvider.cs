using BosaiNetworkSharp;
using BosaiNetworkSharp.ApiResponses.V1;
using BosaiNetworkSharp.Authentication;
using BosaiNetworkSharp.Exceptions;
using BosaiNetworkSharp.Interfaces;
using BosaiNetworkSharp.WebSocket;
using CommunityToolkit.Mvvm.ComponentModel;
using KyoshinEewViewer.Core;
using KyoshinEewViewer.Core.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;

/// <summary>
/// WebSocket 切断コードに対する再接続方針
/// </summary>
internal enum BosaiNetworkCloseAction
{
	/// <summary>
	/// 通常のバックオフ付き再接続を行う
	/// </summary>
	ReconnectWithBackoff,
	/// <summary>
	/// 契約変更のためチャンネル一覧を再確認してから再接続を試みる
	/// </summary>
	RefreshChannelsAndReconnect,
	/// <summary>
	/// 認証が失効しているためトークンを破棄して停止する
	/// </summary>
	RevokeAndStop,
	/// <summary>
	/// 自動再接続を行わず停止する
	/// </summary>
	StopWithoutAutoReconnect,
}

/// <summary>
/// BosaiNetwork との認証・WebSocket 接続・電文配信を管理するサービス
/// </summary>
public partial class BosaiNetworkInformationProvider : ObservableObject, IDisposable
{
	public const string PaidRawEewChannel = BosaiNetworkConstants.Channels.TelegramEewPaidRaw;
	public const string FreeJsonEewChannel = BosaiNetworkConstants.Channels.TelegramEewFreeJson;

	public static readonly string[] RequiredScopes =
	[
		BosaiNetworkConstants.Scopes.OfflineAccess,
		BosaiNetworkConstants.Scopes.WebSocketConnect,
		BosaiNetworkConstants.Scopes.ContractRead,
		BosaiNetworkConstants.Scopes.TelegramsRead,
	];

	private const int DeduplicationCacheCapacity = 2000;
	private static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
	private static readonly TimeSpan ConnectionLimitBackoff = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan MaxConnectionLimitBackoff = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan MigrationOverlapMaxDelay = TimeSpan.FromSeconds(3);

	private static string UserAgentString => $"KEVi_{Utils.Version};@ingen084";

	private ILogger Logger { get; }
	private KyoshinEewViewerConfiguration Config { get; }
	private TimeProvider TimeProvider { get; }
	private HttpClient HttpClient { get; }
	private bool OwnsHttpClient { get; }
	private Action<string> OpenBrowser { get; }
	private Action<KyoshinEewViewerConfiguration> SaveConfig { get; }

	private BosaiNetworkOAuthRefreshTokenCredential Credential { get; set; }
	private IBosaiNetworkV1ApiClient ApiClient { get; set; }

	private readonly Lock _sessionLock = new();
	private readonly Lock _dedupLock = new();
	private readonly SemaphoreSlim _connectSemaphore = new(1, 1);
	private readonly HashSet<(string Channel, string Id)> _seenMessages = [];
	private readonly Queue<(string Channel, string Id)> _seenMessageOrder = [];
	private readonly Random _random = new();

	private BosaiNetworkWebSocket? _activeSession;
	private ITimer _reconnectTimer;
	private TimeSpan _currentBackoff = InitialBackoff;
	private int _consecutiveSubscriptionChangedCount;
	private bool _isFeatureRequired;
	private bool _disposed;
	private IDisposable? _configSubscription;

	[ObservableProperty]
	public partial bool IsAuthenticated { get; private set; }

	[ObservableProperty]
	public partial bool IsConnected { get; private set; }

	/// <summary>
	/// 認証済みかつ受信が有効になっているか (メイン画面のインジケータ表示用)
	/// </summary>
	[ObservableProperty]
	public partial bool IsReceivingEew { get; private set; }

	[ObservableProperty]
	public partial string CurrentStatus { get; private set; } = "未認証";

	[ObservableProperty]
	public partial string? SubscribedChannel { get; private set; }

	[ObservableProperty]
	public partial string SubscribedPlanDescription { get; private set; } = "未接続";

	[ObservableProperty]
	public partial string? CurrentRegion { get; private set; }

	[ObservableProperty]
	public partial long TotalMessagesReceived { get; private set; }

	[ObservableProperty]
	public partial string? LastErrorMessage { get; private set; }

	public event Action<BosaiNetworkDataFrame>? DataReceived;

	public BosaiNetworkInformationProvider(
		KyoshinEewViewerConfiguration config,
		ILogger<BosaiNetworkInformationProvider> logger)
		: this(
			config,
			logger,
			new HttpClient(),
			ownsHttpClient: true,
			UrlOpener.OpenUrl,
			saveConfig: ConfigurationLoader.Save,
			TimeProvider.System)
	{
	}

	internal BosaiNetworkInformationProvider(
		KyoshinEewViewerConfiguration config,
		ILogger<BosaiNetworkInformationProvider> logger,
		HttpClient httpClient,
		bool ownsHttpClient,
		Action<string> openBrowser,
		Action<KyoshinEewViewerConfiguration> saveConfig,
		TimeProvider timeProvider)
	{
		Config = config;
		Logger = logger;
		HttpClient = httpClient;
		OwnsHttpClient = ownsHttpClient;
		OpenBrowser = openBrowser;
		SaveConfig = saveConfig;
		TimeProvider = timeProvider;

		Credential = CreateCredential(Config.BosaiNetwork.RefreshToken);
		ApiClient = BuildApiClient(Credential);

		_reconnectTimer = TimeProvider.CreateTimer(_ => _ = ConnectAsync(resetBackoff: false), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

		UpdateAuthStateProperties();

		_configSubscription = Observable.CombineLatest(
				Config.BosaiNetwork.ObservePropertyChanged(x => x.Enable).AsUnitObservable(),
				Config.BosaiNetwork.ObservePropertyChanged(x => x.Region).AsUnitObservable())
			.Skip(1)
			.Throttle(TimeSpan.FromMilliseconds(500))
			.SubscribeLoggingErrors(async _ =>
			{
				UpdateAuthStateProperties();
				if (!_isFeatureRequired)
					return;

				if (IsReceivingEew)
					await ReconnectImmediatelyAsync();
				else
					await DisconnectAsync("停止中");
			});
	}

	private string EffectiveClientId
		=> string.IsNullOrWhiteSpace(Config.BosaiNetwork.OAuthClientId)
			? KyoshinEewViewerConfiguration.BosaiNetworkConfig.DefaultOAuthClientId
			: Config.BosaiNetwork.OAuthClientId;

	private BosaiNetworkOAuthRefreshTokenCredential CreateCredential(string? refreshToken)
		=> new(
			HttpClient,
			EffectiveClientId,
			refreshToken,
			authBaseUrl: Config.BosaiNetwork.AuthBaseUrl,
			resourceUri: Config.BosaiNetwork.ApiBaseUrl,
			onRefreshTokenUpdated: newRefreshToken =>
			{
				Config.BosaiNetwork.RefreshToken = newRefreshToken;
				SaveConfig(Config);
				UpdateAuthStateProperties();
			},
			timeProvider: TimeProvider,
			logger: AppLog.Create<BosaiNetworkOAuthRefreshTokenCredential>());

	private IBosaiNetworkV1ApiClient BuildApiClient(BosaiNetworkCredential credential)
		=> BosaiNetworkApiClientBuilder.Default
			.UseHttpClient(HttpClient)
			.UserAgent(UserAgentString)
			.SetApiBaseUrl(Config.BosaiNetwork.ApiBaseUrl)
			.UseCredential(credential)
			.UseLogger(AppLog.Create<BosaiNetworkV1ApiClient>())
			.BuildV1ApiClient();

	/// <summary>
	/// 強震モニタなど利用側が開始されたときに呼び出す
	/// </summary>
	public void Initialize()
	{
		if (_isFeatureRequired || _disposed)
			return;
		_isFeatureRequired = true;

		if (IsReceivingEew)
			_ = ConnectAsync(resetBackoff: true);
	}

	/// <summary>
	/// OAuth 認可を実行してアカウントを連携する
	/// </summary>
	public async Task AuthorizeAsync(CancellationToken cancellationToken)
	{
		LastErrorMessage = null;
		CurrentStatus = "認証しています…";
		try
		{
			var response = await BosaiNetworkSimpleOAuthAuthenticator.AuthorizeAsync(
				HttpClient,
				EffectiveClientId,
				RequiredScopes,
				OpenBrowser,
				authBaseUrl: Config.BosaiNetwork.AuthBaseUrl,
				resourceUri: Config.BosaiNetwork.ApiBaseUrl,
				appDisplayName: "KyoshinEewViewer for ingen",
				logger: Logger,
				cancellationToken: cancellationToken);

			Credential.ApplyTokenResponse(response, requireRefreshToken: true);
			UpdateAuthStateProperties();
			CurrentStatus = "認証完了";
		}
		catch (OperationCanceledException)
		{
			UpdateAuthStateProperties();
			CurrentStatus = IsAuthenticated ? "待機中" : "未認証";
			throw;
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の OAuth 認可に失敗しました");
			LastErrorMessage = ex.Message;
			UpdateAuthStateProperties();
			CurrentStatus = "認証に失敗しました";
			throw;
		}

		if (_isFeatureRequired && IsReceivingEew)
			_ = ConnectAsync(resetBackoff: true);
	}

	/// <summary>
	/// OAuth 連携を解除し、接続を切断する
	/// </summary>
	public async Task UnauthorizeAsync()
	{
		Logger.LogInformation("BosaiNetwork のアカウント連携を解除します");
		LastErrorMessage = null;
		await DisconnectAsync("連携解除中…");

		try
		{
			await Credential.RevokeAsync();
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork のトークン失効処理中にエラーが発生しました");
		}
		finally
		{
			UpdateAuthStateProperties();
			SubscribedChannel = null;
			SubscribedPlanDescription = "未接続";
			CurrentRegion = null;
			CurrentStatus = "未認証";
		}
	}

	/// <summary>
	/// バックオフをリセットして即座に再接続する
	/// </summary>
	public async Task ReconnectImmediatelyAsync()
	{
		if (!IsReceivingEew)
			return;
		LastErrorMessage = null;
		_consecutiveSubscriptionChangedCount = 0;
		await DisconnectAsync("再接続中…");
		await ConnectAsync(resetBackoff: true);
	}

	private async Task ConnectAsync(bool resetBackoff)
	{
		if (_disposed || !IsReceivingEew)
			return;

		await _connectSemaphore.WaitAsync();
		try
		{
			if (_disposed || !IsReceivingEew)
				return;

			StopReconnectTimer();
			if (resetBackoff)
			{
				_currentBackoff = InitialBackoff;
				_consecutiveSubscriptionChangedCount = 0;
			}

			BosaiNetworkWebSocket? existing;
			lock (_sessionLock)
			{
				existing = _activeSession;
				_activeSession = null;
			}
			if (existing != null)
			{
				DetachSessionEvents(existing);
				await existing.CloseAsync();
				existing.Dispose();
			}

			CurrentStatus = "チャンネル確認中…";
			var channelsResponse = await ApiClient.GetWebSocketChannelsAsync();
			var targetChannel = SelectEewChannel(channelsResponse);
			if (targetChannel == null)
			{
				IsConnected = false;
				SubscribedChannel = null;
				SubscribedPlanDescription = "利用不可";
				LastErrorMessage = "利用可能な緊急地震速報チャンネルが見つかりませんでした。契約状況を確認してください。";
				CurrentStatus = "利用可能なチャンネルがありません";
				Logger.LogWarning("BosaiNetwork で利用可能な EEW チャンネルが見つかりませんでした");
				return;
			}

			CurrentStatus = "接続チケット取得中…";
			var ticket = await ApiClient.CreateWebSocketTicketAsync(
				protocol: BosaiNetworkConstants.Protocols.Binary,
				channels: [targetChannel],
				region: Config.BosaiNetwork.Region);

			if (string.IsNullOrWhiteSpace(ticket.Url) || !Uri.TryCreate(ticket.Url, UriKind.Absolute, out var wsUri))
				throw new BosaiNetworkApiException(HttpStatusCode.InternalServerError, "WebSocket 接続先 URL を取得できませんでした。");

			CurrentStatus = "接続中…";
			var session = new BosaiNetworkWebSocket(UserAgentString, TimeProvider, AppLog.Create<BosaiNetworkWebSocket>());
			AttachSessionEvents(session);

			lock (_sessionLock)
			{
				_activeSession = session;
			}

			try
			{
				await session.ConnectAsync(wsUri, CancellationToken.None);
			}
			catch
			{
				DetachSessionEvents(session);
				lock (_sessionLock)
				{
					if (_activeSession == session)
						_activeSession = null;
				}
				session.Dispose();
				throw;
			}

			CurrentRegion = ticket.Region;
			SubscribedChannel = targetChannel;
			SubscribedPlanDescription = DescribeChannel(targetChannel);
			LastErrorMessage = null;
		}
		catch (BosaiNetworkAuthenticationException ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の認証エラーのため接続を停止します: {ErrorCode}", ex.ErrorCode);
			HandleAuthenticationRevoked("認証が無効になりました。再度アカウント連携を行ってください。");
		}
		catch (BosaiNetworkApiException ex)
		{
			HandleApiError(ex);
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork への接続に失敗しました。再接続を予約します");
			IsConnected = false;
			ScheduleReconnect("接続に失敗しました。", _currentBackoff, MaxBackoff);
		}
		finally
		{
			_connectSemaphore.Release();
		}
	}

	private async Task DisconnectAsync(string statusMessage)
	{
		StopReconnectTimer();
		BosaiNetworkWebSocket? session;
		lock (_sessionLock)
		{
			session = _activeSession;
			_activeSession = null;
		}

		if (session != null)
		{
			DetachSessionEvents(session);
			await session.CloseAsync();
			session.Dispose();
		}

		IsConnected = false;
		CurrentStatus = statusMessage;
	}

	private void AttachSessionEvents(BosaiNetworkWebSocket session, bool subscribeData = true)
	{
		session.Connected += OnSessionConnected;
		if (subscribeData)
			session.DataReceived += OnSessionDataReceived;
		session.MigrateRequested += OnSessionMigrateRequested;
		session.PingCompleted += OnSessionPingCompleted;
		session.Closed += OnSessionClosed;
	}

	private void DetachSessionEvents(BosaiNetworkWebSocket session)
	{
		session.Connected -= OnSessionConnected;
		session.DataReceived -= OnSessionDataReceived;
		session.MigrateRequested -= OnSessionMigrateRequested;
		session.PingCompleted -= OnSessionPingCompleted;
		session.Closed -= OnSessionClosed;
	}

	private void OnSessionConnected(BosaiNetworkWebSocket session, BosaiNetworkConnectedFrame frame)
	{
		lock (_sessionLock)
		{
			if (_activeSession != session)
				return;
		}

		IsConnected = true;
		_currentBackoff = InitialBackoff;
		_consecutiveSubscriptionChangedCount = 0;
		LastErrorMessage = null;
		if (frame.Channels.Length > 0)
		{
			SubscribedChannel = frame.Channels[0];
			SubscribedPlanDescription = DescribeChannel(frame.Channels[0]);
		}
		CurrentStatus = FormatConnectedStatus(null);
		Logger.LogInformation("BosaiNetwork WebSocket に接続しました: {ConnectionId} チャンネル: {Channels}", frame.ConnectionId, string.Join(", ", frame.Channels));
	}

	private void OnSessionPingCompleted(BosaiNetworkWebSocket session, TimeSpan rtt)
	{
		lock (_sessionLock)
		{
			if (_activeSession != session)
				return;
		}
		CurrentStatus = FormatConnectedStatus(rtt);
	}

	private void OnSessionDataReceived(BosaiNetworkWebSocket session, BosaiNetworkDataFrame frame)
	{
		// 移行期間中の重複受信・60秒リプレイによる重複受信を (channel, id) で排除する
		if (!TryMarkMessageSeen(frame.Channel, frame.Id))
		{
			Logger.LogDebug("重複メッセージをスキップしました: {Channel} {Id}", frame.Channel, frame.Id);
			return;
		}

		TotalMessagesReceived++;
		DataReceived?.Invoke(frame);
	}

	private void OnSessionMigrateRequested(BosaiNetworkWebSocket oldSession, BosaiNetworkMigrateFrame migrate)
	{
		lock (_sessionLock)
		{
			if (_activeSession != oldSession)
				return;
		}

		Logger.LogInformation("BosaiNetwork から接続移行 (migrate.v1) を受信しました (猶予: {ExpiresInMs}ms)", migrate.ExpiresInMs);
		_ = PerformMigrationAsync(oldSession, migrate);
	}

	/// <summary>
	/// 旧接続を維持したまま移行先 URL へ接続し、connected.v1 受信後に旧接続を正常終了する
	/// </summary>
	private async Task PerformMigrationAsync(BosaiNetworkWebSocket oldSession, BosaiNetworkMigrateFrame migrate)
	{
		if (!Uri.TryCreate(migrate.Url, UriKind.Absolute, out var newUri))
		{
			Logger.LogWarning("migrate.v1 の URL が不正です: {Url}", migrate.Url);
			return;
		}

		var newSession = new BosaiNetworkWebSocket(UserAgentString, TimeProvider, AppLog.Create<BosaiNetworkWebSocket>());
		var connectedTcs = new TaskCompletionSource<BosaiNetworkConnectedFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

		void OnNewConnected(BosaiNetworkWebSocket s, BosaiNetworkConnectedFrame f) => connectedTcs.TrySetResult(f);
		void OnNewClosed(BosaiNetworkWebSocket s, int? code, string? desc)
			=> connectedTcs.TrySetException(new InvalidOperationException($"移行先接続が確立前に切断されました ({code}: {desc})"));

		newSession.Connected += OnNewConnected;
		newSession.Closed += OnNewClosed;
		// 移行中も取りこぼさないよう、データ受信は接続確立前から購読しておく
		newSession.DataReceived += OnSessionDataReceived;

		try
		{
			await newSession.ConnectAsync(newUri, CancellationToken.None);

			using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
			var connectedFrame = await connectedTcs.Task.WaitAsync(timeoutCts.Token);

			newSession.Connected -= OnNewConnected;
			newSession.Closed -= OnNewClosed;
			AttachSessionEvents(newSession, subscribeData: false);

			bool swapped;
			lock (_sessionLock)
			{
				swapped = _activeSession == oldSession && !_disposed && IsReceivingEew;
				if (swapped)
					_activeSession = newSession;
			}

			if (!swapped)
			{
				DetachSessionEvents(newSession);
				await newSession.CloseAsync();
				newSession.Dispose();
				return;
			}

			OnSessionConnected(newSession, connectedFrame);
			Logger.LogInformation("BosaiNetwork の無停止移行先への接続が完了しました: {ConnectionId}", connectedFrame.ConnectionId);

			// 仕様推奨: 数秒待ってから旧接続を 1000 で閉じる
			var overlapDelayMs = Math.Min((int)Math.Min(migrate.ExpiresInMs / 2, int.MaxValue), (int)MigrationOverlapMaxDelay.TotalMilliseconds);
			if (overlapDelayMs > 0)
				await Task.Delay(TimeSpan.FromMilliseconds(overlapDelayMs), TimeProvider);

			DetachSessionEvents(oldSession);
			await oldSession.CloseAsync(WebSocketCloseStatus.NormalClosure, "Migrated");
			oldSession.Dispose();
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の接続移行に失敗しました。現在の接続を維持します");
			newSession.Connected -= OnNewConnected;
			newSession.Closed -= OnNewClosed;
			newSession.DataReceived -= OnSessionDataReceived;
			await newSession.CloseAsync();
			newSession.Dispose();
		}
	}

	private void OnSessionClosed(BosaiNetworkWebSocket session, int? closeCode, string? closeDescription)
	{
		lock (_sessionLock)
		{
			if (_activeSession != session)
				return;
			_activeSession = null;
		}

		DetachSessionEvents(session);
		session.Dispose();
		IsConnected = false;

		if (_disposed || !IsReceivingEew)
		{
			CurrentStatus = IsAuthenticated ? "停止中" : "未認証";
			return;
		}

		Logger.LogWarning("BosaiNetwork WebSocket が切断されました: Code={CloseCode} Description={Description}", closeCode, closeDescription);

		var action = ClassifyCloseCode(closeCode);
		switch (action)
		{
			case BosaiNetworkCloseAction.RevokeAndStop:
				HandleAuthenticationRevoked("認証または認可が無効化されたため切断されました。再度アカウント連携を行ってください。");
				break;

			case BosaiNetworkCloseAction.StopWithoutAutoReconnect:
				LastErrorMessage = closeCode switch
				{
					BosaiNetworkWebSocketCloseCode.DisconnectRequested => "サーバーまたはダッシュボードからの要求により切断されました。再開するには「今すぐ再接続」を押してください。",
					BosaiNetworkWebSocketCloseCode.InvalidMessage => "プロトコルエラー (1008) により切断されました。アプリを最新バージョンに更新してください。",
					_ => $"切断されました (Code: {closeCode})。",
				};
				CurrentStatus = "切断されました (自動再接続停止)";
				break;

			case BosaiNetworkCloseAction.RefreshChannelsAndReconnect:
				_consecutiveSubscriptionChangedCount++;
				if (_consecutiveSubscriptionChangedCount > 2)
				{
					LastErrorMessage = "契約内容の変更または同時接続数の上限により切断されました。契約状態と接続数を確認してください。";
					CurrentStatus = "切断されました (契約変更)";
					break;
				}
				Logger.LogInformation("契約変更 (4003) を検知したため、チャンネル一覧を再確認して再接続します");
				ScheduleReconnect("契約内容の変更により切断されました。", InitialBackoff, MaxBackoff);
				break;

			default:
				ScheduleReconnect("切断されました。", _currentBackoff, MaxBackoff);
				break;
		}
	}

	private void HandleApiError(BosaiNetworkApiException ex)
	{
		IsConnected = false;
		switch (ex.StatusCode)
		{
			case HttpStatusCode.Unauthorized:
				Logger.LogWarning(ex, "BosaiNetwork API が 401 を返したため認証を解除します");
				HandleAuthenticationRevoked("認証が無効になりました。再度アカウント連携を行ってください。");
				break;

			case HttpStatusCode.Forbidden when ex.ErrorCode == "service_not_started":
				Logger.LogWarning(ex, "BosaiNetwork はまだサービス開始前です");
				LastErrorMessage = "このアカウントでは現在 BosaiNetwork を利用できません (サービス開始前)。";
				CurrentStatus = "利用不可 (サービス開始前)";
				break;

			case HttpStatusCode.Forbidden when ex.ErrorCode == "account_unavailable":
				Logger.LogWarning(ex, "BosaiNetwork アカウントが利用不可状態です");
				LastErrorMessage = "アカウントが利用できない状態です。ダッシュボードをご確認ください。";
				CurrentStatus = "アカウント利用不可";
				break;

			case HttpStatusCode.Forbidden when ex.ErrorCode == "insufficient_scope":
				Logger.LogWarning(ex, "BosaiNetwork の OAuth スコープが不足しています");
				LastErrorMessage = "必要な権限 (スコープ) が不足しています。一度連携を解除し、再度アカウント連携を行ってください。";
				CurrentStatus = "権限不足";
				break;

			case HttpStatusCode.TooManyRequests:
				Logger.LogWarning(ex, "BosaiNetwork の WebSocket 同時接続数が上限に達しています");
				var limitDetail = ex.ErrorResponse is { Connections: { } c, MaxConnections: { } m }
					? $" ({c}/{m})"
					: "";
				LastErrorMessage = $"WebSocket の同時接続数が上限に達しています{limitDetail}。不要な接続を閉じるか、しばらくお待ちください。";
				ScheduleReconnect($"同時接続数上限{limitDetail}。", ConnectionLimitBackoff, MaxConnectionLimitBackoff);
				break;

			default:
				Logger.LogWarning(ex, "BosaiNetwork API でエラーが発生しました。再接続を予約します");
				ScheduleReconnect("接続エラーが発生しました。", _currentBackoff, MaxBackoff);
				break;
		}
	}

	private void HandleAuthenticationRevoked(string message)
	{
		StopReconnectTimer();
		Credential.SetRefreshToken(null);
		Config.BosaiNetwork.RefreshToken = null;
		try { SaveConfig(Config); }
		catch { }
		UpdateAuthStateProperties();
		IsConnected = false;
		SubscribedChannel = null;
		SubscribedPlanDescription = "未接続";
		CurrentRegion = null;
		LastErrorMessage = message;
		CurrentStatus = "再認証が必要です";
	}

	private void ScheduleReconnect(string reasonPrefix, TimeSpan baseDelay, TimeSpan maxDelay)
	{
		if (_disposed || !IsReceivingEew)
			return;

		// バックオフに 0.8〜1.2 倍のジッターを加える
		var jitter = 0.8 + _random.NextDouble() * 0.4;
		var delaySeconds = Math.Min(Math.Max(1.0, baseDelay.TotalSeconds * jitter), maxDelay.TotalSeconds);
		var delay = TimeSpan.FromSeconds(delaySeconds);

		_currentBackoff = TimeSpan.FromSeconds(Math.Min(Math.Max(baseDelay.TotalSeconds * 2, InitialBackoff.TotalSeconds), maxDelay.TotalSeconds));
		CurrentStatus = $"{reasonPrefix}{delay.TotalSeconds:0}秒後に再接続を行います…";
		try
		{
			_reconnectTimer.Change(delay, Timeout.InfiniteTimeSpan);
		}
		catch (ObjectDisposedException) { }
	}

	private void StopReconnectTimer()
	{
		try { _reconnectTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); }
		catch (ObjectDisposedException) { }
	}

	private void UpdateAuthStateProperties()
	{
		IsAuthenticated = !string.IsNullOrWhiteSpace(Config.BosaiNetwork.RefreshToken);
		IsReceivingEew = IsAuthenticated && Config.BosaiNetwork.Enable;
		if (!IsAuthenticated && !IsConnected)
			CurrentStatus = "未認証";
	}

	private string FormatConnectedStatus(TimeSpan? rtt)
	{
		var regionLabel = CurrentRegion switch
		{
			"tokyo" => "東京",
			"osaka" => "大阪",
			_ => CurrentRegion,
		};
		var regionPart = string.IsNullOrEmpty(regionLabel) ? "" : $" [{regionLabel}]";
		return rtt is { } elapsed
			? $"接続完了{regionPart} (RTT: {elapsed.TotalMilliseconds:0.0}ms)"
			: $"接続完了{regionPart}";
	}

	internal bool TryMarkMessageSeen(string channel, string id)
	{
		var key = (channel, id);
		lock (_dedupLock)
		{
			if (!_seenMessages.Add(key))
				return false;

			_seenMessageOrder.Enqueue(key);
			while (_seenMessageOrder.Count > DeduplicationCacheCapacity)
			{
				var oldest = _seenMessageOrder.Dequeue();
				_seenMessages.Remove(oldest);
			}
			return true;
		}
	}

	/// <summary>
	/// 利用可能なチャンネル一覧から購読する EEW チャンネルを選択する (paid.raw 優先、なければ free.json)
	/// </summary>
	internal static string? SelectEewChannel(WebSocketChannelsResponse response)
	{
		var channels = response.Channels;
		if (channels == null || channels.Length == 0)
			return null;

		if (IsAvailableBinaryChannel(channels, PaidRawEewChannel))
			return PaidRawEewChannel;
		if (IsAvailableBinaryChannel(channels, FreeJsonEewChannel))
			return FreeJsonEewChannel;
		return null;

		static bool IsAvailableBinaryChannel(BosaiNetworkChannelInfo[] list, string id)
			=> list.Any(c =>
				string.Equals(c.Id, id, StringComparison.Ordinal)
				&& c.Available
				&& (c.Protocols?.Contains(BosaiNetworkConstants.Protocols.Binary, StringComparer.OrdinalIgnoreCase) ?? false));
	}

	internal static BosaiNetworkCloseAction ClassifyCloseCode(int? closeCode)
		=> closeCode switch
		{
			BosaiNetworkWebSocketCloseCode.CredentialRevoked => BosaiNetworkCloseAction.RevokeAndStop,
			BosaiNetworkWebSocketCloseCode.DisconnectRequested or BosaiNetworkWebSocketCloseCode.InvalidMessage => BosaiNetworkCloseAction.StopWithoutAutoReconnect,
			BosaiNetworkWebSocketCloseCode.SubscriptionChanged => BosaiNetworkCloseAction.RefreshChannelsAndReconnect,
			_ => BosaiNetworkCloseAction.ReconnectWithBackoff,
		};

	internal static string DescribeChannel(string? channel)
		=> channel switch
		{
			PaidRawEewChannel => "有料プラン (気象庁XML)",
			FreeJsonEewChannel => "無料プラン (BosaiNetwork-JSON)",
			null or "" => "未接続",
			_ => channel,
		};

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_configSubscription?.Dispose();
		StopReconnectTimer();
		_reconnectTimer.Dispose();

		BosaiNetworkWebSocket? session;
		lock (_sessionLock)
		{
			session = _activeSession;
			_activeSession = null;
		}
		if (session != null)
		{
			DetachSessionEvents(session);
			session.Dispose();
		}

		Credential.Dispose();
		_connectSemaphore.Dispose();
		if (OwnsHttpClient)
			HttpClient.Dispose();
		GC.SuppressFinalize(this);
	}
}
