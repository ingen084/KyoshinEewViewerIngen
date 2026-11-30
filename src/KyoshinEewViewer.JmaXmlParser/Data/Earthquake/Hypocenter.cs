namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

/// <summary>
/// 震源情報
/// </summary>
[JmaXmlType]
public sealed partial class Hypocenter<TView>
{
	/// <summary>
	/// 震源位置
	/// </summary>
	[JmaXml("Area!")]
	public partial HypocenterArea<TView> Area { get; }

	/// <summary>
	/// 精度情報<br/>
	/// 緊急地震速報以外は null
	/// </summary>
	[JmaXml("Accuracy?")]
	public partial HypocenterAccuracy<TView>? Accuracy { get; }

	/// <summary>
	/// 震源決定機関<br/>
	/// 国外で発生した地震について、気象庁以外の機関で決定された震源要素を採用して情報発表した場合<br/>
	/// 例: ＰＴＷＣ、ＮＴＷＣ、ＵＳＧＳ、ＳＣＳＴＡＣ、ＣＡＴＡＣ
	/// </summary>
	[JmaXml("Source?")]
	public partial string? Source { get; }
}
