namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

[JmaXmlType]
public sealed partial class HypocenterArea<TView>
{
	/// <summary>
	/// 震央地名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 震央地名コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }

	/// <summary>
	/// 震源要素(複数ある場合は1件目のみ)
	/// </summary>
	[JmaXml("jmx_eb:Coordinate!")]
	public partial Coordinate<TView> Coordinate { get; }

	/// <summary>
	/// 震源要素<br/>
	/// 顕著な地震の震源要素更新のお知らせ の場合は1件以上となる
	/// </summary>
	[JmaXml("jmx_eb:Coordinate*")]
	public partial JmaXmlList<Coordinate<TView>> Coordinates { get; }

	/// <summary>
	/// 詳細震央地名<br/>
	/// 国外で発生した地震について、震源地の詳細な位置
	/// </summary>
	[JmaXml("DetailedName?")]
	public partial string? DetailedName { get; }

	/// <summary>
	/// 詳細震央地名コード<br/>
	/// コード種別 は 詳細震央地名
	/// </summary>
	[JmaXml("DetailedCode?")]
	public partial string? DetailedCode { get; }

	/// <summary>
	/// <see cref="DetailedCode"/> を数値に変換した値
	/// </summary>
	[JmaXml("DetailedCode?")]
	public partial int? DetailedCodeAsInt { get; }

	/// <summary>
	/// 震央補助表現<br/>
	/// 日本近海で発生し、津波警報・注意報を発表した地震について、震源地の詳細な位置を示すための目印となる地名
	/// </summary>
	[JmaXml("NameFromMark?")]
	public partial string? NameFromMark { get; }
}
