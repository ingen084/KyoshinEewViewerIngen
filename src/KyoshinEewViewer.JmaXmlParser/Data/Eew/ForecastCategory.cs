namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 予報カテゴリー
/// </summary>
[JmaXmlType]
public sealed partial class ForecastCategory<TView>
{
	/// <summary>
	/// 今回予報<br/>
	/// 名前は予報カテゴリー（緊急地震速報（警報）、緊急地震速報（予報））<br/>
	/// コードは予報カテゴリー、主要動の到達（予測）状況、または PLUM 法による震度予測であるかを示す
	/// </summary>
	[JmaXml("Kind!")]
	public partial Kind<TView> Kind { get; }
}
