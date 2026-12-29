using System;

namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

/// <summary>
/// 地震情報と津波情報の地震の諸要素<br/>
/// Body内 <c>Earthquake</c> タグに対応する
/// </summary>
[JmaXmlType]
public sealed partial class EarthquakeData<TView>
{
	/// <summary>
	/// 地震の発生した時刻（発震時刻）。秒値まで有効（「顕著な地震の震源要素更新のお知らせ」では分値まで有効）
	/// </summary>
	[JmaXml("OriginTime!")]
	public partial DateTimeOffset OriginTime { get; }

	/// <summary>
	/// 観測点で地震を検知した時刻（発現時刻）。秒値まで有効（「顕著な地震の震源要素更新のお知らせ」では分値まで有効）
	/// </summary>
	[JmaXml("ArrivalTime!")]
	public partial DateTimeOffset ArrivalTime { get; }

	/// <summary>
	/// 地震の位置に関する要素（震央地名、震源要素等）
	/// </summary>
	[JmaXml("Hypocenter!")]
	public partial Hypocenter<TView> Hypocenter { get; }

	/// <summary>
	/// 地震のマグニチュードの値
	/// <para><seealso cref="PhysicalQuantity{TView}.Type"/> にマグニチュードの種別(Mj,Mw等)<br/>
	/// <seealso cref="PhysicalQuantity{TView}.Description"/> に文字列表現</para>
	/// <para>マグニチュードが不明の場合、 <seealso cref="PhysicalQuantity{TView}.Condition"/> が "不明" となり値は "NaN" になる</para>
	/// </summary>
	[JmaXml("jmx_eb:Magnitude!")]
	public partial PhysicalQuantity<TView> Magnitude { get; }
}
