namespace KyoshinEewViewer.JmaXmlParser.Data.Meteorological;

[JmaXmlType]
public sealed partial class Axis<TView>
{
	/// <summary>
	/// 半径の方向<br/>
	/// 予報円の場合や、全方向で同じ半径の場合は値が空で condition および description が “全域”
	/// </summary>
	[JmaXml("jmx_eb:Direction!")]
	public partial PhysicalQuantity<TView> Direction { get; }

	/// <summary>
	/// 予報円/暴風域/強風域の半径
	/// </summary>
	[JmaXml("jmx_eb:Radius*")]
	public partial JmaXmlList<PhysicalQuantity<TView>> Radiuses { get; }
}
