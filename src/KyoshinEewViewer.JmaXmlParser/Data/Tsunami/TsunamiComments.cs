namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

/// <summary>
/// 津波情報の付加文
/// </summary>
[JmaXmlType]
public sealed partial class TsunamiComments<TView>
{
	/// <summary>
	/// 固定付加文(本文)
	/// </summary>
	[JmaXml("WarningComment?/Text!")]
	public partial string? WarningCommentText { get; }

	/// <summary>
	/// 固定付加文(コード)
	/// </summary>
	[JmaXml("WarningComment?/Code!")]
	public partial string? WarningCommentCode { get; }

	/// <summary>
	/// 自由付加文
	/// </summary>
	[JmaXml("FreeFormComment?")]
	public partial string? FreeFormComment { get; }
}
