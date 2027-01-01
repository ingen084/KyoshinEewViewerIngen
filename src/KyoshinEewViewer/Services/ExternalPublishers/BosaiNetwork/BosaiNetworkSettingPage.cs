using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using KyoshinEewViewer.Core;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.Series;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;

public record class BosaiNetworkRegionOption(string DisplayName, string? Value);

public partial class BosaiNetworkSettingPage : ObservableObject, ISettingPage
{
	public bool IsVisible => true;

	public string? Icon => null;

	public string Title => "BosaiNetwork";

	public Control DisplayControl => new BosaiNetworkPage() { DataContext = this };

	public ISettingPage[] SubPages => [];

	public static BosaiNetworkRegionOption[] RegionOptions { get; } =
	[
		new("自動 (最寄り)", null),
		new("東京", "tokyo"),
		new("大阪", "osaka"),
	];

	private ILogger Logger { get; }
	public KyoshinEewViewerConfiguration Config { get; }
	public BosaiNetworkInformationProvider Client { get; }

	[ObservableProperty]
	public partial string AuthStatusString { get; private set; } = "未認証";

	[ObservableProperty]
	public partial CancellationTokenSource? AuthorizeCancellationTokenSource { get; private set; }

	[ObservableProperty]
	public partial BosaiNetworkRegionOption SelectedRegionOption { get; set; }

	private bool _isUpdatingRegion;

	public BosaiNetworkSettingPage(
		ILogger<BosaiNetworkSettingPage> logger,
		KyoshinEewViewerConfiguration config,
		BosaiNetworkInformationProvider client)
	{
		Logger = logger;
		Config = config;
		Client = client;

		SelectedRegionOption = FindRegionOption(Config.BosaiNetwork.Region);
		UpdateAuthStatus();

		Client.ObservePropertyChanged(x => x.IsAuthenticated)
			.SubscribeLoggingErrors(_ => UpdateAuthStatus());

		Config.BosaiNetwork.ObservePropertyChanged(x => x.Region)
			.SubscribeLoggingErrors(region =>
			{
				_isUpdatingRegion = true;
				try { SelectedRegionOption = FindRegionOption(region); }
				finally { _isUpdatingRegion = false; }
			});
	}

	partial void OnSelectedRegionOptionChanged(BosaiNetworkRegionOption value)
	{
		if (_isUpdatingRegion || value == null)
			return;
		Config.BosaiNetwork.Region = value.Value;
	}

	public void CancelAuthorizeBosaiNetwork()
		=> AuthorizeCancellationTokenSource?.Cancel();

	public async Task AuthorizeBosaiNetwork()
	{
		if (AuthorizeCancellationTokenSource != null)
		{
			AuthorizeCancellationTokenSource.Cancel();
			return;
		}
		if (Client.IsAuthenticated)
			return;

		AuthStatusString = "ブラウザで認証しています…";
		var cts = new CancellationTokenSource();
		AuthorizeCancellationTokenSource = cts;
		try
		{
			await Client.AuthorizeAsync(cts.Token);
		}
		catch (OperationCanceledException)
		{
			Logger.LogInformation("BosaiNetwork のアカウント連携がキャンセルされました");
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の認可フロー中にエラーが発生しました");
		}
		finally
		{
			AuthorizeCancellationTokenSource = null;
			cts.Dispose();
			UpdateAuthStatus();
		}
	}

	public async Task UnauthorizeBosaiNetwork()
	{
		if (!Client.IsAuthenticated)
			return;

		AuthStatusString = "認証を解除しています…";
		try
		{
			await Client.UnauthorizeAsync();
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork のアカウント連携解除中にエラーが発生しました");
		}
		finally
		{
			UpdateAuthStatus();
		}
	}

	public async Task ReconnectImmediately()
	{
		try
		{
			await Client.ReconnectImmediatelyAsync();
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "BosaiNetwork の即時再接続に失敗しました");
		}
	}

	private void UpdateAuthStatus()
	{
		if (AuthorizeCancellationTokenSource != null)
			return;
		AuthStatusString = Client.IsAuthenticated ? "認証済み" : "未認証";
	}

	private static BosaiNetworkRegionOption FindRegionOption(string? region)
		=> RegionOptions.FirstOrDefault(o => string.Equals(o.Value, string.IsNullOrWhiteSpace(region) ? null : region, StringComparison.OrdinalIgnoreCase))
			?? RegionOptions[0];
}
