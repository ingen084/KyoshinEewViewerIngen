using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using FluentAvalonia.UI.Controls;
using KyoshinEewViewer.Core;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.Core.Models.Events;
using KyoshinEewViewer.CustomControl;
using KyoshinEewViewer.Desktop.Services;
using KyoshinEewViewer.Desktop.Services.InterProcess;
using KyoshinEewViewer.Desktop.Views;
using KyoshinEewViewer.Notification;
using KyoshinEewViewer.Series;
using KyoshinEewViewer.Services;
using KyoshinEewViewer.ViewModels;
using System;
using System.Diagnostics;
using System.Linq;
using System.Reactive.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using static KyoshinEewViewer.Desktop.NativeMethods;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KyoshinEewViewer.Desktop;

public class App : Application
{
	private static Window? _mainWindow;
	private InterProcessMessenger? _messenger;

	public static Window? MainWindow
	{
		get => _mainWindow;
		set {
			_mainWindow = value;
			KyoshinEewViewerApp.TopLevelControl = value;
		}
	}

	public override void Initialize()
	{
		AvaloniaXamlLoader.Load(this);
#if DEBUG
		this.AttachDeveloperTools();
#endif
	}

	public override void OnFrameworkInitializationCompleted()
	{
		KyoshinEewViewerApp.Application = this;

#if INTEGRATION_TEST
		if (StartupOptions.Current?.UiTest == true)
			IntegrationTest.UiTestDriver.AttachBindingErrorSink();
#endif

		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			// 設定ディレクトリが指定された場合は、そのディレクトリ (アプリケーションデータディレクトリ) のテーマだけを読み込む
			KyoshinEewViewerApp.Selector = ThemeSelector.Create(StartupOptions.Current?.ConfigDirectory is null ? "." : null);
			KyoshinEewViewerApp.Selector.EnableThemes(this);
			desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;

			SplashWindow? splashWindow = null;
			if (!(StartupOptions.Current?.NoSplash ?? false))
			{
				splashWindow = new SplashWindow();
				desktop.MainWindow = splashWindow;
				splashWindow.Show();
			}

			var config = ServiceLocator.Current.RequireService<KyoshinEewViewerConfiguration>();
			var subWindow = ServiceLocator.Current.RequireService<ISubWindowsService>();

			// プロセスの優先度設定
			if (config.AutoProcessPriority && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				try
				{
					Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
				}
				catch { }

			// クラッシュファイルのダンプ･再起動設定
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				try
				{
					WerRegisterAppLocalDump("./Dumps");
				}
				catch (EntryPointNotFoundException)
				{
					// Windows 10 1709 より前の Windows には存在しないため、ダンプの保存は諦める
				}
				// 再起動後もカレントディレクトリ (実行ディレクトリの config.json を読むため) と設定ディレクトリを引き継ぐ
				var restartArguments = $"--working-directory {QuoteArgument(Environment.CurrentDirectory)}";
				if (StartupOptions.Current?.ConfigDirectory is { } configDirectory)
					restartArguments += $" -c {QuoteArgument(configDirectory)}";
				if (StartupOptions.Current?.StandaloneSeriesName is { } ssn)
					restartArguments += $" -s {QuoteArgument(ssn)}";
				RegisterApplicationRestart(restartArguments, RestartFlags.None);
			}

			// NOTE: 旧バージョンからの移行
			if (config.Theme.WindowThemeName is string windowTheme)
			{
				config.Theme.WindowTheme = KyoshinEewViewerApp.Selector.WindowThemes?.FirstOrDefault(t => t.Meta.Identifier == windowTheme)?.Meta ?? config.Theme.WindowTheme;
				config.Theme.WindowThemeName = null; // 古い設定を削除
			}
			if (config.Theme.IntensityThemeName is string intensityTheme)
			{
				config.Theme.IntensityTheme = KyoshinEewViewerApp.Selector.IntensityThemes?.FirstOrDefault(t => t.Meta.Identifier == intensityTheme)?.Meta ?? config.Theme.IntensityTheme;
				config.Theme.IntensityThemeName = null; // 古い設定を削除
			}

			KyoshinEewViewerApp.Selector.ApplyTheme(config.Theme.WindowTheme, config.Theme.IntensityTheme);
			KyoshinEewViewerApp.Selector.ObservePropertyChanged(x => x.SelectedIntensityTheme)
				.SubscribeLoggingErrors(x =>
				{
					if (x == null) return;
					config.Theme.IntensityTheme = x.Meta;
					// スプラッシュを表示しない起動ではウィンドウがまだないため、テーマを適用したアプリケーションから取得する
					Dispatcher.UIThread.Post(() => FixedObjectRenderer.UpdateIntensityPaintCache(this));
				});

			Task.Run(async () =>
			{
				try
				{
					// 多重起動警告
					if (StartupOptions.Current?.StandaloneSeriesName is null &&
#if INTEGRATION_TEST
						// 結合テスト時は既存インスタンスの検知で止まらないようにする
						StartupOptions.Current?.IsIntegrationTestRun != true &&
#endif
						Process.GetProcessesByName("KyoshinEewViewer.Desktop").Concat(Process.GetProcessesByName("KyoshinEewViewer")).Count(p => p.Responding) > 1)
					{
						// 設定に応じて処理を分岐
						if (config.FocusExistingInstanceOnDuplicate
#if DEBUG
						&& false // デバッグビルドでは無効化
#endif
						)
						{
							// 既存のウィンドウを最前面に表示
							if (await KyoshinEewViewerInstances.TryShowExistingMainWindowAsync(AppLog.Create<App>()))
							{
								await Dispatcher.UIThread.InvokeAsync(() =>
								{
									splashWindow?.Close();
									desktop.Shutdown();
								});
								return;
							}
							// 通信に失敗した場合は警告ダイアログにフォールバック
						}

						// 警告ダイアログを表示
						var mre = new ManualResetEventSlim(false);
						DuplicateInstanceWarningWindow? dialog = null;
						await Dispatcher.UIThread.InvokeAsync(() =>
						{
							dialog = new DuplicateInstanceWarningWindow();
							dialog.Closed += (s, e) => mre.Set();
							if (splashWindow != null)
								dialog.Show(splashWindow);
							else
								dialog.Show();
						});
						mre.Wait();
						if (!dialog?.IsContinue ?? false)
						{
							await Dispatcher.UIThread.InvokeAsync(() =>
							{
								splashWindow?.Close();
								desktop.Shutdown();
							});
							return;
						}
					}

					// ウィザード表示
					if (
						config.ShowWizard &&
						StartupOptions.Current?.StandaloneSeriesName is null
					)
					{
						await subWindow.ShowDialogSetupWizardWindow(async w =>
						{
							await Dispatcher.UIThread.InvokeAsync(() =>
							{
								desktop.MainWindow = w;
								splashWindow?.Close();
								splashWindow = null;
							});
						});
						config.ShowWizard = false;
						ConfigurationLoader.Save(config);
					}

					await Dispatcher.UIThread.InvokeAsync(() =>
					{
						desktop.MainWindow = MainWindow = new MainWindow
						{
							DataContext = ServiceLocator.Current.RequireService<MainViewModel>(),
						};
						desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
						KyoshinEewViewerApp.Selector.ObservePropertyChanged(x => x.SelectedWindowTheme).Where(x => x != null).SubscribeLoggingErrors(x =>
						{
							if (x == null) return;
							config.Theme.WindowTheme = x.Meta;
							Dispatcher.UIThread.Post(() => FixedObjectRenderer.UpdateIntensityPaintCache(desktop.MainWindow));

							if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || desktop.MainWindow.TryGetPlatformHandle()?.Handle is not { } handle)
								return;
							// Windowsにおけるウィンドウ周囲の色変更
							Avalonia.Media.Color FindColorResource(string name)
								=> (Avalonia.Media.Color)(desktop.MainWindow.FindResource(name) ?? throw new Exception($"リソース {name} が見つかりませんでした"));
							bool FindBoolResource(string name)
								=> (bool)(desktop.MainWindow.FindResource(name) ?? throw new Exception($"リソース {name} が見つかりませんでした"));

							var isDarkTheme = FindBoolResource("IsDarkTheme");
							var useDarkMode = isDarkTheme ? 1 : 0;
							DwmSetWindowAttribute(
								handle,
								Dwmwindowattribute.DwmwaUseImmersiveDarkMode,
								ref useDarkMode,
								Marshal.SizeOf(useDarkMode));

							var color = FindColorResource("TitleBackgroundColor");
							var intColor = color.R | color.G << 8 | color.B << 16;
							DwmSetWindowAttribute(
								handle,
								Dwmwindowattribute.DwmwaCaptionColor,
								ref intColor,
								Marshal.SizeOf(intColor));
						});
						MainWindow.Opened += (s, e) =>
						{
							subWindow.SetupWizardWindow?.Close();
							splashWindow?.Close();
							splashWindow = null;

							var messenger = _messenger ??= KyoshinEewViewerInstances.StartMessenger();

#if INTEGRATION_TEST
							// スモークテストモード: メインウィンドウ表示を記録して自動終了する
							if (StartupOptions.Current?.SmokeTest == true)
							{
								IntegrationTestSentinel.Write("main-window-opened");
								_ = Task.Run(async () =>
								{
									// テストドライバがインスタンス間通信の動作をログで確認する
									try
									{
										var info = await InterProcessMessenger.SendAsync(messenger.EndpointName, InterProcessMessages.GetInstanceInfo, InterProcessEmpty.Instance);
										AppLog.Default.LogInformation("IPC-CHECK|pid={ProcessId}", info.ProcessId);
									}
									catch (InterProcessException ex)
									{
										AppLog.Default.LogWarning(ex, "IPC-CHECK|failed");
									}

									// テストドライバが起動時ワークフローの結果をログで確認するので、完了してから終了する
									await Task.WhenAny(IntegrationTestSentinel.StartupWorkflowsCompleted.Task, Task.Delay(TimeSpan.FromSeconds(30)));
									await Task.Delay(3000);
									await Dispatcher.UIThread.InvokeAsync(() => desktop.Shutdown());
								});
							}
							if (StartupOptions.Current?.UiTest == true)
								_ = IntegrationTest.UiTestDriver.RunAsync(desktop);
#endif
						};
						MainWindow.Show();
						MainWindow.Activate();
					});
				}
				catch (Exception ex)
				{
					await Dispatcher.UIThread.InvokeAsync(async () =>
					{
						if (splashWindow != null)
						{
							await new FAContentDialog
							{
								Title = "起動に失敗しました",
								Content = new SelectableTextBlock { Text = ex.ToString() },
								CloseButtonText = "OK"
							}.ShowAsync(splashWindow);

							splashWindow?.Close();
						}
						desktop.Shutdown();
					});
				}
			}).ConfigureAwait(false);

			// macOS の Dock アイコンのクリックで、トレイに格納したメインウィンドウも開く。
			// クリックはウィンドウの表示中にも届くため、表示中なら前面に出すのは AppKit に任せ、他のウィンドウより手前に割り込ませない
			if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
				activatable.Activated += (_, e) =>
				{
					if (e.Kind == ActivationKind.Reopen && MainWindow is { IsVisible: false } or { WindowState: WindowState.Minimized })
						StrongReferenceMessenger.Default.Send(new ShowMainWindowRequested());
				};

			desktop.Exit += (s, e) =>
			{
				StrongReferenceMessenger.Default.Send(new ApplicationClosing());
				ConfigurationLoader.Save(config);
				_messenger?.Dispose();
			};
		}

		base.OnFrameworkInitializationCompleted();


	}

	/// <summary>
	/// override RegisterServices register custom service
	/// </summary>
	public override void RegisterServices()
	{
		var services = new ServiceCollection();
		services.SetupConfigurationAndLogging();
		services.AddKyoshinEewViewer();

		services.AddSingleton<ISubWindowsService, SubWindowsService>();

		// プラットフォーム依存の通知プロバイダを登録する。
		// 解決時 (NotificationService.Initialize) に生成し、AUMID 登録等が起動直後に走らないよう遅延させる。
		// 未対応 OS では null を返し、通知は無効になる
		services.AddSingleton(_ => CreateNotificationProvider()!);
		// トレイアイコンは Avalonia の TrayIcon で全デスクトップ共通に扱う
		services.AddSingleton<TrayIconProvider>(_ => new Notification.AvaloniaTrayIconProvider());

		ServiceLocator.SetProvider(services.BuildServiceProvider());
		base.RegisterServices();
	}

	/// <summary>
	/// Windows のコマンドライン引数として1つに解釈されるよう引用符で囲む。
	/// 末尾の \ (ドライブのルートなど) は閉じの引用符をエスケープしてしまうため重ねる
	/// </summary>
	private static string QuoteArgument(string value)
		=> $"\"{value.Replace("\"", "\\\"")}{(value.EndsWith('\\') ? "\\" : "")}\"";

	private static NotificationProvider? CreateNotificationProvider()
	{
#if WINDOWS
		return new Notification.Windows.WindowsNotificationProvider();
#else
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			return new Notification.MacOS.MacOsNotificationProvider();
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
			return new Notification.Linux.LinuxNotificationProvider();
		return null;
#endif
	}

	public void OpenSettingsClicked(object sender, EventArgs args)
		=> StrongReferenceMessenger.Default.Send(new ShowSettingWindowRequested());

	public void HideClicked(object sender, EventArgs args)
		=> this.TryGetFeature<IActivatableLifetime>()?.TryEnterBackground();

	public void QuitClicked(object sender, EventArgs args)
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
			desktop.TryShutdown();
	}
}
