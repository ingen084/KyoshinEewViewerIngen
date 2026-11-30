namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の付加文
/// </summary>
[JmaXmlType]
public sealed partial class EewComments<TView>
{
	/// <summary>
	/// 固定付加文の内容
	/// </summary>
	[JmaXml("WarningComment!/Text!")]
	public partial string WarningCommentText { get; }

	/// <summary>
	/// 固定付加文のコード
	/// </summary>
	[JmaXml("WarningComment!/Code!")]
	public partial string WarningCommentCode { get; }
}
