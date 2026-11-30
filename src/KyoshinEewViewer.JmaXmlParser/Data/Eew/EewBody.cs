namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報（警報・地震動予報・予報）とリアルタイム震度電文の内容部
/// </summary>
[JmaXmlType]
public sealed partial class EewBody<TView>
{
	/// <summary>
	/// 地震の諸要素（発生日時、震央地名、震源要素、マグニチュード等）<br/>
	/// 取消の場合は null
	/// </summary>
	[JmaXml("Earthquake?")]
	public partial EewEarthquake<TView>? Earthquake { get; }

	/// <summary>
	/// 震度・長周期地震動階級の予測、またはリアルタイム震度<br/>
	/// 以下の場合は null
	/// <list type="bullet">
	///		<item>震源の深さが 150km より深く推定された場合（PLUM 法による 2 点以上での震度予測がある場合を除く）</item>
	///		<item>観測点 1 点による震度予測の場合</item>
	///		<item>取消</item>
	///		<item>リアルタイム震度電文で、盛り込むべきリアルタイム震度がない場合</item>
	/// </list>
	/// </summary>
	[JmaXml("Intensity?")]
	public partial EewIntensity<TView>? Intensity { get; }

	/// <summary>
	/// 次回発表予定<br/>
	/// 最終報の場合のみ <c>この情報をもって、緊急地震速報：最終報とします。</c>
	/// </summary>
	[JmaXml("NextAdvisory?")]
	public partial string? NextAdvisory { get; }

	/// <summary>
	/// 付加文<br/>
	/// 緊急地震速報（警報）を発表している細分区域が 1 つでもある場合のみ。それ以外は null
	/// </summary>
	[JmaXml("Comments?")]
	public partial EewComments<TView>? Comments { get; }

	/// <summary>
	/// 自由文形式で追加的に情報を記載する必要がある場合等<br/>
	/// 非常に強い揺れを検知・最大予測震度のみの場合は観測点の所在地等、取消の場合は取消の概要や理由等
	/// </summary>
	[JmaXml("Text?")]
	public partial string? Text { get; }
}
