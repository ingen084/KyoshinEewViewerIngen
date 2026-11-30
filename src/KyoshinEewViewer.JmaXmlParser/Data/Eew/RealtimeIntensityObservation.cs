using KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

namespace KyoshinEewViewer.JmaXmlParser.Data.Eew;

/// <summary>
/// リアルタイム震度電文のリアルタイム震度（工学的基盤面の値）
/// </summary>
[JmaXmlType]
public sealed partial class RealtimeIntensityObservation<TView>
{
	/// <summary>
	/// コード体系の定義
	/// </summary>
	[JmaXml("CodeDefine!/Type*")]
	public partial JmaXmlList<CodeDefineType<TView>> CodeDefineTypes { get; }

	/// <summary>
	/// リアルタイム震度観測点が所属する都道府県<br/>
	/// 観測点の値は <see cref="IntensityStation{TView}.Int"/> (震度階級) と <see cref="IntensityStation{TView}.K"/> (計測震度)
	/// </summary>
	[JmaXml("Pref*")]
	public partial JmaXmlList<Pref<TView>> Prefs { get; }
}
