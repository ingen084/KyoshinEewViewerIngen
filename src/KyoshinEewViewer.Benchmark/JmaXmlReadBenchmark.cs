using BenchmarkDotNet.Attributes;
using KyoshinEewViewer.JmaXmlParser;
using System.Text;

namespace KyoshinEewViewer.Benchmark;

[JmaXmlView]
internal partial struct BenchmarkStationsView;

[JmaXmlView]
internal partial struct BenchmarkHypocenterView;

/// <summary>
/// JMA XML の読み取り
/// </summary>
/// <remarks>
/// BenchmarkDotNet 0.15.8 は .NET 11 の SDK の検証で例外になるため、プロセス内で実行する。
/// トークナイザーが使うベクトル命令の幅は、起動時の環境変数で切り替える (x64 では DOTNET_EnableAVX512=0 で Vector256、DOTNET_EnableAVX2=0 で Vector128 まで)。
/// x64 で Vector256 を無効にした状態は、Vector256 がハードウェアで処理されない点で ARM64 と同じだが、命令ごとの速さは異なる
/// </remarks>
[MemoryDiagnoser]
[InProcess]
public class JmaXmlReadBenchmark
{
	private byte[] _data;

	/// <summary>震度観測点の数。大きな地震の震源・震度に関する情報では 1000 を超える</summary>
	[Params(20, 1000)]
	public int Stations { get; set; }

	[GlobalSetup]
	public void Setup() => _data = Encoding.UTF8.GetBytes(CreateEarthquakeInformation(Stations));

	/// <summary>観測点まですべて読む</summary>
	[Benchmark]
	public int ReadStations()
	{
		var report = JmaXml.Read<BenchmarkStationsView>(_data);
		var length = 0;
		foreach (var pref in report.EarthquakeBody.Intensity?.Observation?.Prefs ?? default)
		{
			foreach (var area in pref.Areas)
			{
				foreach (var city in area.Cities)
				{
					foreach (var station in city.IntensityStations)
						length += station.Name.Length + station.Code.Length + station.Int.Length;
				}
			}
		}
		return length;
	}

	/// <summary>震源だけ読み、震度は読み飛ばす</summary>
	[Benchmark]
	public string ReadHypocenter()
	{
		var earthquake = JmaXml.Read<BenchmarkHypocenterView>(_data).EarthquakeBody.Earthquake;
		return earthquake?.Hypocenter.Area.Name + earthquake?.Magnitude.Value;
	}

	/// <summary>
	/// 震源・震度に関する情報と同じ構造・字下げの電文を、架空の地名で作る
	/// </summary>
	internal static string CreateEarthquakeInformation(int stations)
	{
		const int stationsPerCity = 5, citiesPerArea = 2, areasPerPref = 2;
		var sb = new StringBuilder();
		sb.Append("""
			<?xml version="1.0" encoding="UTF-8"?>
			<Report xmlns="http://xml.kishou.go.jp/jmaxml1/" xmlns:jmx="http://xml.kishou.go.jp/jmaxml1/">
			  <Control>
			    <Title>震源・震度に関する情報</Title>
			    <DateTime>2026-01-01T03:05:00Z</DateTime>
			    <Status>通常</Status>
			    <EditorialOffice>気象庁本庁</EditorialOffice>
			    <PublishingOffice>気象庁</PublishingOffice>
			  </Control>
			  <Head xmlns="http://xml.kishou.go.jp/jmaxml1/informationBasis1/">
			    <Title>震源・震度情報</Title>
			    <ReportDateTime>2026-01-01T12:05:00+09:00</ReportDateTime>
			    <TargetDateTime>2026-01-01T12:05:00+09:00</TargetDateTime>
			    <EventID>20260101120000</EventID>
			    <InfoType>発表</InfoType>
			    <Serial>1</Serial>
			    <InfoKind>地震情報</InfoKind>
			    <InfoKindVersion>1.0_1</InfoKindVersion>
			    <Headline>
			      <Text>１日１２時００分ころ、地震がありました。</Text>
			    </Headline>
			  </Head>
			  <Body xmlns="http://xml.kishou.go.jp/jmaxml1/body/seismology1/" xmlns:jmx_eb="http://xml.kishou.go.jp/jmaxml1/elementBasis1/">
			    <Earthquake>
			      <OriginTime>2026-01-01T12:00:00+09:00</OriginTime>
			      <ArrivalTime>2026-01-01T12:00:00+09:00</ArrivalTime>
			      <Hypocenter>
			        <Area>
			          <Name>テスト県北部</Name>
			          <Code type="震央地名">390</Code>
			          <jmx_eb:Coordinate description="北緯３７．５度　東経１３７．３度　深さ　１０ｋｍ" datum="日本測地系">+37.5+137.3-10000/</jmx_eb:Coordinate>
			        </Area>
			      </Hypocenter>
			      <jmx_eb:Magnitude type="Mj" condition="" description="Ｍ７．０">7.0</jmx_eb:Magnitude>
			    </Earthquake>
			    <Intensity>
			      <Observation>
			        <CodeDefine>
			          <Type xpath="Pref/Code">地震情報／都道府県等</Type>
			          <Type xpath="Pref/Area/Code">地震情報／細分区域</Type>
			          <Type xpath="Pref/Area/City/Code">気象・地震・火山情報／市町村等</Type>
			          <Type xpath="Pref/Area/City/IntensityStation/Code">震度観測点</Type>
			        </CodeDefine>
			        <MaxInt>6+</MaxInt>

			""");
		var station = 0;
		for (var pref = 0; station < stations; pref++)
		{
			sb.Append($"        <Pref>\n          <Name>テスト県{pref}</Name>\n          <Code>{pref + 1:00}</Code>\n          <MaxInt>6+</MaxInt>\n");
			for (var area = 0; area < areasPerPref && station < stations; area++)
			{
				sb.Append($"          <Area>\n            <Name>テスト県{pref}テスト地方{area}</Name>\n            <Code>{(pref + 1) * 10 + area}</Code>\n            <MaxInt>6+</MaxInt>\n");
				for (var city = 0; city < citiesPerArea && station < stations; city++)
				{
					sb.Append($"            <City>\n              <Name>テスト市{pref}-{area}-{city}</Name>\n              <Code>{(pref + 1) * 100000 + area * 100 + city}</Code>\n              <MaxInt>6+</MaxInt>\n");
					for (var i = 0; i < stationsPerCity && station < stations; i++, station++)
						sb.Append($"              <IntensityStation>\n                <Name>テスト市観測点{station}＊</Name>\n                <Code>{1000000 + station}</Code>\n                <Int>{(station % 7) + 1}</Int>\n              </IntensityStation>\n");
					sb.Append("            </City>\n");
				}
				sb.Append("          </Area>\n");
			}
			sb.Append("        </Pref>\n");
		}
		sb.Append("""
			      </Observation>
			    </Intensity>
			    <Comments>
			      <ForecastComment codeType="固定付加文">
			        <Text>この地震による津波の心配はありません。</Text>
			        <Code>0215</Code>
			      </ForecastComment>
			    </Comments>
			  </Body>
			</Report>

			""");
		return sb.ToString();
	}
}
