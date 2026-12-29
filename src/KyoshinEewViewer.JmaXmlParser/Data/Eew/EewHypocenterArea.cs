namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// 緊急地震速報の震源位置
/// </summary>
[JmaXmlType]
public sealed partial class EewHypocenterArea<TView>
{
	/// <summary>
	/// 震央地名
	/// </summary>
	[JmaXml("Name!")]
	public partial string Name { get; }

	/// <summary>
	/// 震央地名コード
	/// </summary>
	[JmaXml("Code!")]
	public partial string Code { get; }

	/// <summary>
	/// <see cref="Code"/> を数値に変換した値
	/// </summary>
	[JmaXml("Code!")]
	public partial int CodeAsInt { get; }

	/// <summary>
	/// 震源要素
	/// </summary>
	[JmaXml("jmx_eb:Coordinate!")]
	public partial Coordinate<TView> Coordinate { get; }

	/// <summary>
	/// 短縮用震央地名
	/// </summary>
	[JmaXml("ReduceName!")]
	public partial string ReduceName { get; }

	/// <summary>
	/// 短縮用震央地名コード
	/// </summary>
	[JmaXml("ReduceCode!")]
	public partial string ReduceCode { get; }

	/// <summary>
	/// <see cref="ReduceCode"/> を数値に変換した値
	/// </summary>
	[JmaXml("ReduceCode!")]
	public partial int ReduceCodeAsInt { get; }

	/// <summary>
	/// 内陸判定 <c>内陸</c> または <c>海域</c><br/>
	/// 以下の場合は null
	/// <list type="bullet">
	///		<item>「緊急地震速報（地震動予報）」、および「緊急地震速報（予報）」において、非常に強い揺れを検知・最大予測震度のみの場合</item>
	///		<item>「仮定震源要素」の場合</item>
	/// </list>
	/// </summary>
	[JmaXml("LandOrSea?")]
	public partial string? LandOrSea { get; }
}
