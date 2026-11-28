namespace KyoshinEewViewer.JmaXmlParser.Data.Tsunami;

/// <summary>
/// 津波の観測値の潮位観測点
/// </summary>
[JmaXmlType]
public sealed partial class TsunamiStation<TView>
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
	public partial int Code { get; }

	/// <summary>
	/// 観測した津波の第１波
	/// </summary>
	[JmaXml("FirstHeight!")]
	public partial FirstHeight<TView> FirstHeight { get; }

	/// <summary>
	/// 観測したこれまでの最大波<br/>
	/// これまでの最大波を観測していない場合は null
	/// </summary>
	[JmaXml("MaxHeight?")]
	public partial MaxHeight<TView>? MaxHeight { get; }
}
