namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

[JmaXmlType]
public sealed partial class Area<TView>
{
	/// <summary>
	/// 地域名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 地域コード
	/// </summary>
	[JmaXml("Code!")]
	public partial int Code { get; }

	/// <summary>
	/// 最大予測震度の下限 <c>0~7,不明</c><br/>
	/// 緊急地震速報以外は null
	/// <para>「～程度以上」と表現するときは上限が 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastInt?/From!")]
	public partial string? ForecastIntFrom { get; }

	/// <summary>
	/// 最大予測震度の上限 <c>0~7,over,不明</c><br/>
	/// 緊急地震速報以外は null
	/// <para>「～程度以上」と表現するときは 「over」となる</para>
	/// </summary>
	[JmaXml("ForecastInt?/To!")]
	public partial string? ForecastIntTo { get; }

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
	/// 最大震度<br/>
	/// 基準となる震度以上（当面は震度５弱以上とする）と考えられるが震度の値を入手していない市町村のみしか存在しない場合 null
	/// </summary>
	[JmaXml("MaxInt?")]
	public partial string? MaxInt { get; }

	/// <summary>
	/// 最大長周期地震動階級
	/// </summary>
	[JmaXml("MaxLgInt?")]
	public partial string? MaxLgInt { get; }

	/// <summary>
	/// 情報の更新（地域）<br/>
	/// 当該地域が新規に追加または更新される場合以外は null<br/>
	/// 例: 追加、上方修正
	/// </summary>
	[JmaXml("Revise?")]
	public partial string? Revise { get; }

	/// <summary>
	/// 警報等の種類<br/>
	/// 存在しない場合は <c>null</c>。地震情報の観測状況の地域には存在しない
	/// </summary>
	[JmaXml("Category?")]
	public partial Category<TView>? Category { get; }

	/// <summary>
	/// 市町村毎の震度の観測状況
	/// </summary>
	[JmaXml("City*")]
	public partial JmaXmlList<City<TView>> Cities { get; }

	/// <summary>
	/// 観測点毎の震度の観測状況
	/// </summary>
	[JmaXml("IntensityStation*")]
	public partial JmaXmlList<IntensityStation<TView>> IntensityStations { get; }
}
