namespace KyoshinEewViewer.JmaXmlParser.Data;

[JmaXmlType]
public sealed partial class Coordinate<TView>
{
	/// <summary>
	/// 文字列表現<br/>
	/// 例: 北緯３９．０度 東経１４０．９度 深さ １０ｋｍ、震源要素不明
	/// </summary>
	[JmaXml("@description!")]
	public partial string Description { get; }

	/// <summary>
	/// 測地系。記載されない場合は null<br/>
	/// 例: 日本測地系
	/// </summary>
	[JmaXml("@datum?")]
	public partial string? Datum { get; }

	/// <summary>
	/// 座標の種類<br/>
	/// 例: 震源位置（度分）、中心位置（度）、中心位置（度分）
	/// </summary>
	[JmaXml("@type?")]
	public partial string? Type { get; }

	/// <summary>
	/// ISO6709 に準拠した座標表記<br/>
	/// 座標が不明な場合空になる<br/>
	/// 例: +39.0+140.9-10000/
	/// </summary>
	[JmaXml(".")]
	public partial string Value { get; }
}
