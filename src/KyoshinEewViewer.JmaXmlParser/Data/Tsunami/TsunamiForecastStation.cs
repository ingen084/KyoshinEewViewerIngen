using System;

namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

/// <summary>
/// 津波の予測値の潮位観測点
/// </summary>
[JmaXmlType]
public sealed partial class TsunamiForecastStation<TView>
{
	/// <summary>
	/// 観測点名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 潮位観測点コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }

	/// <summary>
	/// 満潮時刻
	/// </summary>
	[JmaXml("HighTideDateTime?")]
	public partial DateTimeOffset? HighTideDateTime { get; }

	/// <summary>
	/// 津波の到達予想時刻
	/// </summary>
	[JmaXml("FirstHeight!")]
	public partial FirstHeight<TView> FirstHeight { get; }
}
