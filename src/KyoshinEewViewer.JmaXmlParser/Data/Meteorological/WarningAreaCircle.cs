namespace KyoshinEewViewer.JmaXmlParser.Data.Meteorological;

/// <summary>
/// 暴風域･強風域･暴風警戒域の範囲
/// </summary>
[JmaXmlType]
public sealed partial class WarningAreaCircle<TView>
{
	/// <summary>
	/// 範囲の半径
	/// </summary>
	[JmaXml("jmx_eb:Axes!/jmx_eb:Axis*")]
	public partial JmaXmlList<Axis<TView>> Axes { get; }
}
