namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の地震の位置要素
/// </summary>
[JmaXmlType]
public sealed partial class EewHypocenter<TView>
{
	/// <summary>
	/// 震源位置
	/// </summary>
	[JmaXml("Area!")]
	public partial EewHypocenterArea<TView> Area { get; }

	/// <summary>
	/// 精度情報
	/// </summary>
	[JmaXml("Accuracy!")]
	public partial HypocenterAccuracy<TView> Accuracy { get; }
}
