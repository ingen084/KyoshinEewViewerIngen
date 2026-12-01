namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

[JmaXmlType]
public sealed partial class Area<TView>
{
	/// <summary>
	/// 地域名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 地域コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }
}
