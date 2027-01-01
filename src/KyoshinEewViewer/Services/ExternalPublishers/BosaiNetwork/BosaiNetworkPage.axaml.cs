using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace KyoshinEewViewer.Services.ExternalPublishers.BosaiNetwork;

public partial class BosaiNetworkPage : UserControl
{
	public BosaiNetworkPage()
	{
		InitializeComponent();
	}

	private void InitializeComponent()
	{
		AvaloniaXamlLoader.Load(this);
	}
}
