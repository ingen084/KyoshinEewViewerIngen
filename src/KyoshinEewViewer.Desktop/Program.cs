using Avalonia;
using CommandLine;
using KyoshinEewViewer;
using KyoshinEewViewer.Core;
using System;
using System.Globalization;
using System.IO;

namespace KyoshinEewViewer.Desktop;

internal static class Program
{
	// Initialization code. Don't use any Avalonia, third-party APIs or any
	// SynchronizationContext-reliant code before AppMain is called: things aren't initialized
	// yet and stuff might break.
	[STAThread]
	public static void Main(string[] args)
	{
		CultureInfo.CurrentCulture = new CultureInfo("ja-JP");

		Parser.Default.ParseArguments<StartupOptions>(args)
			.WithParsed(o =>
			{
				StartupOptions.Current = o;
				// 相対パスで指定された場合に備え、カレントディレクトリを変更する前に絶対パスにする
				if (o.ConfigDirectory is { } configDirectory)
				{
					o.ConfigDirectory = Path.GetFullPath(configDirectory);
					Directory.CreateDirectory(o.ConfigDirectory);
				}
				if ((o.WorkingDirectory ?? o.ConfigDirectory) is { } cd)
					Environment.CurrentDirectory = cd;
				if (o.ConsoleLog)
					LoggingAdapter.EnableConsoleLogger = true;
				if (o.DebugLog)
					LoggingAdapter.EnableDebugLog = true;
			});
		BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	// Avalonia configuration, don't remove; also used by visual designer.
	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
		.UsePlatformDetect()
		.With(new X11PlatformOptions
		{
			OverlayPopups = true,
			// .desktop の StartupWMClass と一致させ、通知・タスクバーでアプリと紐付ける
			WmClass = "KyoshinEewViewer",
		})
		.With(new MacOSPlatformOptions
		{
			// Avalonia が追加する英語の既定項目 (Services/Hide/Quit など) を出さず、App.axaml の NativeMenu だけを表示する
			DisableDefaultApplicationMenuItems = true,
		})
		.LogToTrace(Avalonia.Logging.LogEventLevel.Error)
		.UseKeviFonts()
		.UseSkia()
		.UseHarfBuzz();
}
