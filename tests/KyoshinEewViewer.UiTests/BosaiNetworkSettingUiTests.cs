using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;
using KyoshinEewViewer.UiTests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace KyoshinEewViewer.UiTests;

public sealed class BosaiNetworkSettingUiTests
{
	[AvaloniaFact]
	public void BosaiNetwork設定画面が未認証状態で表示されリージョン設定を変更できる()
	{
		using var bindingErrors = new BindingErrorRecorder();
		var config = new KyoshinEewViewerConfiguration();
		using var httpClient = new HttpClient(new FixtureHttpHandler());
		using var provider = new BosaiNetworkInformationProvider(
			config,
			NullLogger<BosaiNetworkInformationProvider>.Instance,
			httpClient,
			ownsHttpClient: false,
			_ => { },
			_ => { },
			new ManualTimeProvider());

		var page = new BosaiNetworkSettingPage(NullLogger<BosaiNetworkSettingPage>.Instance, config, provider);
		var window = new Window { Width = 700, Height = 1000, Content = page.DisplayControl };
		try
		{
			window.Show();
			Dispatcher.UIThread.RunJobs();

			var texts = Ui.VisibleTexts(window);
			Assert.Contains("未認証", texts);
			Assert.Contains("アカウント連携する", texts);

			// リージョン選択肢の変更が設定へ反映される
			page.SelectedRegionOption = BosaiNetworkSettingPage.RegionOptions[1];
			Dispatcher.UIThread.RunJobs();
			Assert.Equal("tokyo", config.BosaiNetwork.Region);

			Assert.Empty(bindingErrors.Errors);
		}
		finally { window.Close(); }
	}
}
