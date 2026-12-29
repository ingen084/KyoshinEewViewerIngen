namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の府県予報区<br/>
/// 細分区域ごとに出現する
/// </summary>
[JmaXmlType]
public sealed partial class ForecastPref<TView>
{
	/// <summary>
	/// 府県予報区名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 府県予報区コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }

	/// <summary>
	/// 細分区域<br/>
	/// 仕様では 1 件だけ出現する
	/// </summary>
	[JmaXml("Area*")]
	public partial JmaXmlList<ForecastArea<TView>> Areas { get; }
}
