namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の震度・長周期地震動階級
/// </summary>
[JmaXmlType]
public sealed partial class EewIntensity<TView>
{
	/// <summary>
	/// 震度・長周期地震動階級の予測<br/>
	/// リアルタイム震度電文では null
	/// </summary>
	[JmaXml("Forecast?")]
	public partial IntensityForecast<TView>? Forecast { get; }

	/// <summary>
	/// リアルタイム震度（工学的基盤面の値）<br/>
	/// リアルタイム震度電文以外は null
	/// </summary>
	[JmaXml("Observation?")]
	public partial RealtimeIntensityObservation<TView>? Observation { get; }
}
