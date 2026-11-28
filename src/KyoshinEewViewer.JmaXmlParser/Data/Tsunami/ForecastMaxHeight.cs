namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

/// <summary>
/// 予想される津波の高さ（津波予報区）
/// </summary>
[JmaXmlType]
public sealed partial class ForecastMaxHeight<TView>
{
	/// <summary>
	/// 予想される津波の高さ<br/>
	/// マグニチュードが 8 を超える巨大地震と推定されるなど、地震規模推定の不確定性が大きい場合は condition=不明 高さは NaN になる<br/>
	/// また、 description に定性的表現(巨大/高い) 定性的表現がない津波注意報･津波予報の場合は空
	/// </summary>
	[JmaXml("jmx_eb:TsunamiHeight!")]
	public partial PhysicalQuantity<TView> TsunamiHeight { get; }

	/// <summary>
	/// 大津波警報の津波予報区で予想される津波の高さが初めて数値で発表された、または上方修正された場合は "重要"
	/// </summary>
	[JmaXml("Condition?")]
	public partial string? Condition { get; }

	/// <summary>
	/// 新たに出現した場合は 追加<br/>
	/// 既出かつ更新された場合は 更新
	/// </summary>
	[JmaXml("Revise?")]
	public partial string? Revise { get; }
}
