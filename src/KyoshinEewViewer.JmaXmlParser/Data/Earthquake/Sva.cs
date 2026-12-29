namespace KyoshinEewViewer.JmaXmlParser.Data.Earthquake;

[JmaXmlType]
public sealed partial class Sva<TView>
{
	/// <summary>
	/// 単位
	/// </summary>
	[JmaXml("@unit!")]
	public partial string Unit { get; }

	/// <summary>
	/// 絶対速度応答スペクトルの最大値
	/// </summary>
	[JmaXml(".")]
	public partial string Value { get; }

	/// <summary>
	/// <see cref="Value"/> を数値に変換した値
	/// </summary>
	[JmaXml(".")]
	public partial float ValueAsFloat { get; }
}
