using System;

namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

[JmaXmlType]
public sealed partial class MaxHeight<TView>
{
	/// <summary>
	/// 観測時刻
	/// </summary>
	[JmaXml("DateTime?")]
	public partial DateTimeOffset? DateTime { get; }

	/// <summary>
	/// Forecast: 予想される津波の高さ<br/>
	/// マグニチュードが 8 を超える巨大地震と推定されるなど、地震規模推定の不確定性が大きい場合は condition=不明 高さは NaN になる<br/>
	/// また、 description に定性的表現(巨大/高い) 定性的表現がない津波注意報･津波予報の場合は空
	/// <para>Observation: これまでの最大波の高さ<br/>
	/// 水位が上昇中の場合は condition=上昇中 測定範囲を超えた場合は description の末尾が "以上" になる</para>
	/// </summary>
	[JmaXml("jmx_eb:TsunamiHeight?")]
	public partial PhysicalQuantity<TView>? TsunamiHeight { get; }

	/// <summary>
	/// Forecast: 大津波警報の津波予報区で予想される津波の高さが初めて数値で発表された、または上方修正された場合は "重要"
	/// <para>Observation:<br/>
	/// 観測データが欠測して最大波を観測できなかった場合は "欠測"<br/>
	/// 観測されたこれまでの最大波が非常に小さい場合、TsunamiHeight の代わりに "微弱"<br/>
	/// 津波警報以上の津波予報区において、観測されたこれまでの最大波の高さが予想される高さに比べて十分小さい場合、TsunamiHeight の代わりに "観測中"<br/>
	/// これまでの最大波の高さが大津波警報の基準を超え、追加あるいは更新された場合は "重要"<br/>
	/// "欠測" とそれ以外を併記する場合は全角空白で区切る (例: "重要 欠測")</para>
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
