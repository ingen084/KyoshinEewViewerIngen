using KyoshinEewViewer.Core;
using KyoshinEewViewer.Services.Workflows;

namespace KyoshinEewViewer.Tests.Services;

/// <summary>
/// <see cref="StartupOptions.Current"/> と <see cref="ConfigurationLoader"/> は静的な状態を持つため、ほかのテストと並行して実行しない
/// </summary>
[CollectionDefinition(nameof(ConfigDirectoryTests), DisableParallelization = true)]
public class ConfigDirectoryTestsCollection;

[Collection(nameof(ConfigDirectoryTests))]
public class ConfigDirectoryTests
{
	[Fact(DisplayName = "設定ディレクトリを指定すると、カレントディレクトリの設定とワークフローを無視し、指定したディレクトリだけで読み書きする")]
	public void 設定ディレクトリを指定すると指定したディレクトリだけで読み書きする()
	{
		var previousOptions = StartupOptions.Current;
		var configDirectory = Path.Combine(Path.GetTempPath(), "kevi-config-dir-" + Guid.NewGuid().ToString("N"));
		// 設定ディレクトリを指定しなければ優先して読み込まれる、カレントディレクトリのファイル
		var currentDirectoryConfig = Path.Combine(Environment.CurrentDirectory, "config.json");
		var currentDirectoryWorkflows = Path.Combine(Environment.CurrentDirectory, "workflows.json");
		Assert.False(File.Exists(currentDirectoryConfig), $"前回のテストのファイルが残っています: {currentDirectoryConfig}");
		Assert.False(File.Exists(currentDirectoryWorkflows), $"前回のテストのファイルが残っています: {currentDirectoryWorkflows}");
		const string currentDirectoryConfigJson = """{"ShowWizard":true}""";
		try
		{
			File.WriteAllText(currentDirectoryConfig, currentDirectoryConfigJson);
			File.WriteAllText(currentDirectoryWorkflows, """[{"Name":"カレントディレクトリのワークフロー"}]""");
			Directory.CreateDirectory(configDirectory);
			File.WriteAllText(Path.Combine(configDirectory, "config.json"), """{"ShowWizard":false}""");
			File.WriteAllText(Path.Combine(configDirectory, "workflows.json"), """[{"Name":"設定ディレクトリのワークフロー"}]""");

			StartupOptions.Current = new StartupOptions { ConfigDirectory = configDirectory };

			Assert.Equal(configDirectory, PlatformDirectories.ApplicationData);
			Assert.Equal(Path.Combine(configDirectory, "Logs"), PlatformDirectories.Logs);

			var config = ConfigurationLoader.Load();
			Assert.False(config.ShowWizard);
			var workflows = ConfigurationLoader.LoadWorkflows();
			Assert.Equal("設定ディレクトリのワークフロー", Assert.Single(workflows).Name);

			// 保存先も設定ディレクトリで、カレントディレクトリのファイルは変更しない
			config.ShowWizard = true;
			ConfigurationLoader.Save(config);
			ConfigurationLoader.SaveWorkflows([.. workflows, new Workflow { Name = "追加したワークフロー" }]);

			Assert.True(ConfigurationLoader.Load().ShowWizard);
			Assert.Equal(["設定ディレクトリのワークフロー", "追加したワークフロー"], ConfigurationLoader.LoadWorkflows().Select(w => w.Name));
			Assert.Equal(currentDirectoryConfigJson, File.ReadAllText(currentDirectoryConfig));
			Assert.Equal("""[{"Name":"カレントディレクトリのワークフロー"}]""", File.ReadAllText(currentDirectoryWorkflows));
		}
		finally
		{
			StartupOptions.Current = previousOptions;
			File.Delete(currentDirectoryConfig);
			File.Delete(currentDirectoryWorkflows);
			if (Directory.Exists(configDirectory))
				Directory.Delete(configDirectory, true);
		}
	}
}
