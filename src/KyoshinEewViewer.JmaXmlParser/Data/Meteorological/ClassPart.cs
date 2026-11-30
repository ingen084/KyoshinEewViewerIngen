namespace KyoshinEewViewer.JmaXmlParser.Data.Meteorological;

[JmaXmlType]
public sealed partial class ClassPart<TView>
{
	/// <summary>
	/// 台風の階級
	/// <list type="bullet">
	/// <item>台風(TY)</item>
	/// <item>台風(STS)</item>
	/// <item>台風(TS)</item>
	/// <item>熱帯低気圧(TD)</item>
	/// <item>ハリケーン(Hurricane)</item>
	/// <item>発達した熱帯低気圧(Tropical Storm)</item>
	/// <item>温帯低気圧(LOW)</item>
	/// </list>
	/// 該当しない場合は空
	/// </summary>
	[JmaXml("jmx_eb:TyphoonClass!")]
	public partial string TyphoonClass { get; }

	/// <summary>
	/// 台風の大きさ
	/// <list type="bullet">
	/// <item>大型</item>
	/// <item>超大型</item>
	/// </list>
	/// 該当しない場合は空、「予報 X 時間後」では null
	/// </summary>
	[JmaXml("jmx_eb:AreaClass?")]
	public partial string? AreaClass { get; }

	/// <summary>
	/// 台風の強さ
	/// <list type="bullet">
	/// <item>強い</item>
	/// <item>非常に強い</item>
	/// <item>猛烈な</item>
	/// </list>
	/// 該当しない場合は空
	/// </summary>
	[JmaXml("jmx_eb:IntensityClass!")]
	public partial string IntensityClass { get; }
}
