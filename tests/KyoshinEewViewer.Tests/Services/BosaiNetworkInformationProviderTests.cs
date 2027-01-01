using BosaiNetworkSharp.ApiResponses.V1;
using BosaiNetworkSharp.WebSocket;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;
using Microsoft.Extensions.Logging.Abstractions;

namespace KyoshinEewViewer.Tests.Services;

public class BosaiNetworkInformationProviderTests
{
	[Fact(DisplayName = "利用可能チャンネルからpaid_raw優先でなければfree_jsonを選択する")]
	public void 利用可能チャンネルからEEWチャンネルを選択する()
	{
		var paidAndFree = new WebSocketChannelsResponse
		{
			Channels =
			[
				new() { Id = "telegram.eew.free.json", Protocols = ["json", "binary"], Available = true },
				new() { Id = "telegram.eew.paid.raw", Protocols = ["binary"], Available = true },
			],
		};
		Assert.Equal(BosaiNetworkInformationProvider.PaidRawEewChannel, BosaiNetworkInformationProvider.SelectEewChannel(paidAndFree));

		var freeOnly = new WebSocketChannelsResponse
		{
			Channels =
			[
				new() { Id = "telegram.eew.free.json", Protocols = ["json", "binary"], Available = true },
				new() { Id = "telegram.eew.paid.raw", Protocols = ["binary"], Available = false },
			],
		};
		Assert.Equal(BosaiNetworkInformationProvider.FreeJsonEewChannel, BosaiNetworkInformationProvider.SelectEewChannel(freeOnly));

		var noneAvailable = new WebSocketChannelsResponse
		{
			Channels =
			[
				new() { Id = "telegram.eew.free.json", Protocols = ["json"], Available = true }, // binary 非対応
				new() { Id = "telegram.earthquake.free.json", Protocols = ["json", "binary"], Available = true },
			],
		};
		Assert.Null(BosaiNetworkInformationProvider.SelectEewChannel(noneAvailable));
	}

	[Fact(DisplayName = "WebSocketクローズコード分類と重複排除が仕様通りに動作する")]
	public void WebSocketクローズコード分類と重複排除が仕様通りに動作する()
	{
		Assert.Equal(BosaiNetworkCloseAction.RevokeAndStop, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.CredentialRevoked));
		Assert.Equal(BosaiNetworkCloseAction.StopWithoutAutoReconnect, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.DisconnectRequested));
		Assert.Equal(BosaiNetworkCloseAction.StopWithoutAutoReconnect, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.InvalidMessage));
		Assert.Equal(BosaiNetworkCloseAction.RefreshChannelsAndReconnect, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.SubscriptionChanged));
		Assert.Equal(BosaiNetworkCloseAction.ReconnectWithBackoff, BosaiNetworkInformationProvider.ClassifyCloseCode(1006));
		Assert.Equal(BosaiNetworkCloseAction.ReconnectWithBackoff, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.ServerClosed));
		Assert.Equal(BosaiNetworkCloseAction.ReconnectWithBackoff, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.PongTimeout));
		Assert.Equal(BosaiNetworkCloseAction.ReconnectWithBackoff, BosaiNetworkInformationProvider.ClassifyCloseCode(BosaiNetworkWebSocketCloseCode.SendQueueOverflow));

		var config = new KyoshinEewViewerConfiguration();
		using var httpClient = new HttpClient(new ThrowingHandler());
		using var provider = new BosaiNetworkInformationProvider(
			config,
			NullLogger<BosaiNetworkInformationProvider>.Instance,
			httpClient,
			ownsHttpClient: false,
			_ => { },
			_ => { },
			TimeProvider.System);

		Assert.True(provider.TryMarkMessageSeen("telegram.eew.paid.raw", "abc"));
		Assert.False(provider.TryMarkMessageSeen("telegram.eew.paid.raw", "abc"));
		Assert.True(provider.TryMarkMessageSeen("telegram.eew.free.json", "abc"));
		Assert.True(provider.TryMarkMessageSeen("telegram.eew.paid.raw", "def"));
	}

	private sealed class ThrowingHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("テスト中に想定外の HTTP 通信が発生しました。");
	}
}
