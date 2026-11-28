namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

[JmaXmlType]
public sealed partial class Intensity<TView>
{
	/// <summary>
	/// 震度・長周期地震動階級の観測
	/// </summary>
	[JmaXml("Observation!")]
	public partial IntensityObservation<TView> Observation { get; }
}
