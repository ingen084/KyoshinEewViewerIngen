namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

[JmaXmlType]
public sealed partial class SvaPerPeriod<TView>
{
	/// <summary>
	/// 単位
	/// </summary>
	[JmaXml("@unit!")]
	public partial string Unit { get; }

	/// <summary>
	/// 周期帯
	/// </summary>
	[JmaXml("@PeriodicBand!")]
	public partial string PeriodicBand { get; }

	/// <summary>
	/// <see cref="PeriodicBand"/> を数値に変換した値
	/// </summary>
	[JmaXml("@PeriodicBand!")]
	public partial int PeriodicBandAsInt { get; }

	/// <summary>
	/// 周期帯(単位)
	/// </summary>
	[JmaXml("@PeriodUnit!")]
	public partial string PeriodUnit { get; }

	/// <summary>
	/// 絶対速度応答スペクトルの最大値
	/// </summary>
	[JmaXml(".")]
	public partial string Value { get; }

	/// <summary>
	/// <see cref="Value"/> を数値に変換した値
	/// </summary>
	[JmaXml(".")]
	public partial float ValueAsFloat { get; }
}
