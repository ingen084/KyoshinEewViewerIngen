using System;

namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

[JmaXmlType]
public sealed partial class FirstHeight<TView>
{
	/// <summary>
	/// Forecast: 第1波の到達予想時刻<br/>
	/// Observation: 第1波の観測時刻
	/// </summary>
	[JmaXml("ArrivalTime?")]
	public partial DateTimeOffset? ArrivalTime { get; }

	/// <summary>
	/// 第1波の状況。通常は null
	/// <list type="bullet">
	/// <item>Forecast: "ただちに津波来襲と予測"、"津波到達中と推測"、"第１波の到達を確認"</item>
	/// <item>Observation: "第１波識別不能"、"欠測"</item>
	/// </list>
	/// "ただちに津波来襲と予測" 以外は <see cref="ArrivalTime"/> の代わりに出現する
	/// </summary>
	[JmaXml("Condition?")]
	public partial string? Condition { get; }

	/// <summary>
	/// 観測した津波の極性<br/>
	/// 押し or 引き
	/// </summary>
	[JmaXml("Initial?")]
	public partial string? Initial { get; }

	/// <summary>
	/// 新たに出現した場合は 追加<br/>
	/// 既出かつ更新された場合は 更新
	/// </summary>
	[JmaXml("Revise?")]
	public partial string? Revise { get; }
}
