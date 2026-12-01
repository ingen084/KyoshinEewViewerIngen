using System;

namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の細分区域
/// </summary>
[JmaXmlType]
public sealed partial class ForecastArea<TView>
{
	/// <summary>
	/// 細分区域名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 細分区域コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }

	/// <summary>
	/// 予報カテゴリー
	/// </summary>
	[JmaXml("Category!")]
	public partial ForecastCategory<TView> Category { get; }

	/// <summary>
	/// 最大予測震度の下限 <c>0~7,不明</c>
	/// <para>「～程度以上」と表現するときは上限が 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastInt!/From!")]
	public partial string ForecastIntFrom { get; }

	/// <summary>
	/// 最大予測震度の上限 <c>0~7,over,不明</c>
	/// <para>「～程度以上」と表現するときは 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastInt!/To!")]
	public partial string ForecastIntTo { get; }

	/// <summary>
	/// 最大予測長周期地震動階級の下限 <c>0~4,不明</c><br/>
	/// 「緊急地震速報（警報）」、「緊急地震速報（地震動予報）」以外、または震源の深さが150kmより深く推定された場合は null
	/// <para>「～程度以上」と表現するときは上限が 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastLgInt?/From!")]
	public partial string? ForecastLgIntFrom { get; }

	/// <summary>
	/// 最大予測長周期地震動階級の上限 <c>0~4,over,不明</c><br/>
	/// 「緊急地震速報（警報）」、「緊急地震速報（地震動予報）」以外、または震源の深さが150kmより深く推定された場合は null
	/// <para>「～程度以上」と表現するときは 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastLgInt?/To!")]
	public partial string? ForecastLgIntTo { get; }

	/// <summary>
	/// 主要動の到達予測時刻<br/>
	/// 主要動が未到達と推測される場合に記載される。<see cref="Condition"/> とは同時に出現しない
	/// <para>PLUM 法で予測している区域では、その震度（階級震度）を初めて予測した時刻になる</para>
	/// </summary>
	[JmaXml("ArrivalTime?")]
	public partial DateTimeOffset? ArrivalTime { get; }

	/// <summary>
	/// 主要動の到達に関する状況 <c>既に主要動到達と推測</c><br/>
	/// 主要動の到達予測時刻を過ぎている場合に記載される。<see cref="ArrivalTime"/> とは同時に出現しない
	/// </summary>
	[JmaXml("Condition?")]
	public partial string? Condition { get; }
}
