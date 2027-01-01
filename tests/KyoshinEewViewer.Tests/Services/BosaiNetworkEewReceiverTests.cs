using BosaiNetworkSharp.WebSocket;
using KyoshinEewViewer.Core.Models;
using KyoshinEewViewer.Series.KyoshinMonitor.Models;
using KyoshinEewViewer.Series.KyoshinMonitor.Services.Eew;
using KyoshinMonitorLib;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.IO.Compression;
using System.Text;

namespace KyoshinEewViewer.Tests.Services;

public class BosaiNetworkEewReceiverTests
{
	private static readonly DateTime NowJst = new(2026, 11, 8, 1, 5, 0);

	private const string FreeForecastJson = """
		{
			"type": "eew_forecast",
			"edition": "free",
			"version": "1.0",
			"status": "normal",
			"infoType": "issue",
			"reportTime": "2026-11-08T01:04:44+09:00",
			"eventId": "20261108010441",
			"serialNo": 2,
			"data": {
				"isWarning": false,
				"isLastInfo": true,
				"originTime": "2026-11-08T01:04:38+09:00",
				"arrivalTime": "2026-11-08T01:04:41+09:00",
				"hypocenter": {
					"type": "normal",
					"code": "450",
					"name": "テスト県東部",
					"coordinates": {
						"latitude": { "value": 35.0, "text": "35.0°N" },
						"longitude": { "value": 137.7, "text": "137.7°E" }
					},
					"depth": 10,
					"magnitude": 4.4
				},
				"forecastIntensity": {
					"maxIntensity": { "from": "4", "to": "4" }
				}
			}
		}
		""";

	private const string PaidForecastJson = """
		{
			"type": "eew_forecast",
			"edition": "paid",
			"version": "1.0",
			"status": "normal",
			"infoType": "issue",
			"reportTime": "2026-11-08T01:04:50+09:00",
			"pressTime": "2026-11-07T16:04:50Z",
			"eventId": "20261108010441",
			"serialNo": 3,
			"editorialOffice": "テスト気象台",
			"publishingOffice": "テスト庁",
			"data": {
				"isWarning": true,
				"isLastInfo": false,
				"originTime": "2026-11-08T01:04:38+09:00",
				"arrivalTime": "2026-11-08T01:04:41+09:00",
				"hypocenter": {
					"type": "normal",
					"code": "450",
					"name": "テスト県東部",
					"coordinates": {
						"latitude": { "value": 35.0, "text": "35.0°N" },
						"longitude": { "value": 137.7, "text": "137.7°E" }
					},
					"depth": 20,
					"magnitude": 6.2,
					"accuracy": {
						"epicenterRank": "4",
						"epicenterRank2": "9",
						"depthRank": "4",
						"magnitudeRank": "5",
						"magnitudeStationCount": "5"
					}
				},
				"forecastIntensity": {
					"maxIntensity": { "from": "5+", "to": "over" }
				},
				"regions": [
					{
						"code": "450",
						"name": "テスト県東部",
						"isWarning": true,
						"intensity": { "from": "5+", "to": "over" }
					},
					{
						"code": "451",
						"name": "テスト県西部",
						"isWarning": false,
						"intensity": { "from": "4", "to": "5-" }
					}
				]
			}
		}
		""";

	private const string LevelForecastJson = """
		{
			"type": "eew_forecast",
			"edition": "free",
			"version": "1.0",
			"status": "normal",
			"infoType": "issue",
			"reportTime": "2026-11-08T01:04:43+09:00",
			"eventId": "20261108010442",
			"serialNo": 1,
			"data": {
				"isWarning": false,
				"isLastInfo": false,
				"originTime": null,
				"arrivalTime": "2026-11-08T01:04:42+09:00",
				"hypocenter": {
					"type": "level",
					"code": "013",
					"name": "架空地方",
					"coordinates": {
						"latitude": { "value": 37.403, "text": "37.4°N" },
						"longitude": { "value": 137.3969, "text": "137.4°E" }
					}
				},
				"forecastIntensity": {
					"maxIntensity": { "from": "5-", "to": "over" }
				},
				"text": "架空市付近 最大震度5弱程度以上と推定"
			}
		}
		""";

	private const string SampleForecastXml = """
		<?xml version="1.0" encoding="UTF-8"?>
		<Report xmlns="http://xml.kishou.go.jp/jmaxml1/" xmlns:jmx="http://xml.kishou.go.jp/jmaxml1/">
			<Control>
				<Title>緊急地震速報（地震動予報）</Title>
				<DateTime>2026-11-07T16:04:50Z</DateTime>
				<Status>通常</Status>
				<EditorialOffice>テスト気象台</EditorialOffice>
				<PublishingOffice>テスト庁</PublishingOffice>
			</Control>
			<Head xmlns="http://xml.kishou.go.jp/jmaxml1/informationBasis1/">
				<Title>緊急地震速報（地震動予報）</Title>
				<ReportDateTime>2026-11-08T01:04:50+09:00</ReportDateTime>
				<TargetDateTime>2026-11-08T01:04:50+09:00</TargetDateTime>
				<EventID>20261108010441</EventID>
				<InfoType>発表</InfoType>
				<Serial>5</Serial>
				<InfoKind>緊急地震速報</InfoKind>
				<InfoKindVersion>1.1_0</InfoKindVersion>
				<Headline><Text /></Headline>
			</Head>
			<Body xmlns="http://xml.kishou.go.jp/jmaxml1/body/seismology1/" xmlns:jmx_eb="http://xml.kishou.go.jp/jmaxml1/elementBasis1/">
				<Earthquake>
					<OriginTime>2026-11-08T01:04:38+09:00</OriginTime>
					<ArrivalTime>2026-11-08T01:04:41+09:00</ArrivalTime>
					<Hypocenter>
						<Area>
							<Name>テスト県東部</Name>
							<Code type="震央地名">450</Code>
							<jmx_eb:Coordinate description="北緯35.0度 東経137.7度 深さ20km">+35.0+137.7-20000/</jmx_eb:Coordinate>
						</Area>
						<Accuracy>
							<Epicenter rank="4" rank2="9">4</Epicenter>
							<Depth rank="4">4</Depth>
							<MagnitudeCalculation rank="5">5</MagnitudeCalculation>
							<NumberOfMagnitudeCalculation>5</NumberOfMagnitudeCalculation>
						</Accuracy>
					</Hypocenter>
					<jmx_eb:Magnitude type="Mj" description="M6.2">6.2</jmx_eb:Magnitude>
				</Earthquake>
				<Intensity>
					<Forecast>
						<CodeDefine>
							<Type xpath="Pref/Area/Code">緊急地震速報／府県予報区</Type>
						</CodeDefine>
						<ForecastInt>
							<From>5+</From>
							<To>over</To>
						</ForecastInt>
						<Pref>
							<Name>テスト県</Name>
							<Code>23</Code>
							<Area>
								<Name>テスト県東部</Name>
								<Code>450</Code>
								<Category><Kind><Name>緊急地震速報（警報）</Name><Code>10</Code></Kind></Category>
								<ForecastInt><From>5+</From><To>over</To></ForecastInt>
							</Area>
							<Area>
								<Name>テスト県西部</Name>
								<Code>451</Code>
								<Category><Kind><Name>緊急地震速報（予報）</Name><Code>00</Code></Kind></Category>
								<ForecastInt><From>4</From><To>5-</To></ForecastInt>
							</Area>
						</Pref>
					</Forecast>
				</Intensity>
				<Comments>
					<WarningComment codeType="固定付加文">
						<Text>強い揺れに警戒してください。</Text>
						<Code>0201</Code>
					</WarningComment>
				</Comments>
				<NextAdvisory>この情報をもって、緊急地震速報：最終報とします。</NextAdvisory>
			</Body>
		</Report>
		""";

	private const string SampleWarningXml = """
		<?xml version="1.0" encoding="UTF-8"?>
		<Report xmlns="http://xml.kishou.go.jp/jmaxml1/" xmlns:jmx="http://xml.kishou.go.jp/jmaxml1/">
			<Control>
				<Title>緊急地震速報（警報）</Title>
				<DateTime>2026-11-07T16:04:51Z</DateTime>
				<Status>通常</Status>
				<EditorialOffice>テスト気象台</EditorialOffice>
				<PublishingOffice>テスト庁</PublishingOffice>
			</Control>
			<Head xmlns="http://xml.kishou.go.jp/jmaxml1/informationBasis1/">
				<Title>緊急地震速報（警報）</Title>
				<ReportDateTime>2026-11-08T01:04:51+09:00</ReportDateTime>
				<TargetDateTime>2026-11-08T01:04:51+09:00</TargetDateTime>
				<EventID>20261108010441</EventID>
				<InfoType>発表</InfoType>
				<Serial>1</Serial>
				<InfoKind>緊急地震速報</InfoKind>
				<InfoKindVersion>1.1_0</InfoKindVersion>
				<Headline><Text /></Headline>
			</Head>
			<Body xmlns="http://xml.kishou.go.jp/jmaxml1/body/seismology1/" xmlns:jmx_eb="http://xml.kishou.go.jp/jmaxml1/elementBasis1/">
				<Earthquake>
					<OriginTime>2026-11-08T01:04:38+09:00</OriginTime>
					<ArrivalTime>2026-11-08T01:04:41+09:00</ArrivalTime>
					<Hypocenter>
						<Area>
							<Name>テスト県東部</Name>
							<Code type="震央地名">450</Code>
							<jmx_eb:Coordinate description="北緯35.0度 東経137.7度 深さ20km">+35.0+137.7-20000/</jmx_eb:Coordinate>
						</Area>
					</Hypocenter>
					<jmx_eb:Magnitude type="Mj" description="M6.2">6.2</jmx_eb:Magnitude>
				</Earthquake>
				<Intensity>
					<Forecast>
						<ForecastInt><From>5+</From><To>over</To></ForecastInt>
						<Pref>
							<Name>テスト県</Name>
							<Code>23</Code>
							<Area>
								<Name>テスト県東部</Name>
								<Code>450</Code>
								<Category><Kind><Name>緊急地震速報（警報）</Name><Code>10</Code></Kind></Category>
							</Area>
						</Pref>
					</Forecast>
				</Intensity>
			</Body>
		</Report>
		""";

	[Fact(DisplayName = "BosaiNetworkの無料JSON予報電文とレベル法電文を取り込む")]
	public void BosaiNetworkの無料JSON予報電文とレベル法電文を取り込む()
	{
		var (freeEew, updatedTime) = ReceiveFrame(CreateJsonFrame(FreeForecastJson));
		Assert.Equal("20261108010441", freeEew.Id);
		Assert.Equal(EewSource.BosaiNetworkFree, freeEew.Source);
		Assert.Equal("BosaiNetwork", freeEew.DisplaySource);
		Assert.Equal(2, freeEew.SerialNo);
		Assert.True(freeEew.IsFinal);
		Assert.False(freeEew.IsWarning);
		Assert.Equal(JmaIntensity.Int4, freeEew.MaxIntensity);
		Assert.False(freeEew.IsIntensityOver);
		Assert.Equal(new DateTime(2026, 11, 8, 1, 4, 38), freeEew.Hypocenter?.OccurrenceTime);
		Assert.Equal("テスト県東部", freeEew.Hypocenter?.Place);
		Assert.Equal(10, freeEew.Hypocenter?.Depth);
		Assert.Equal(4.4f, freeEew.Hypocenter?.Magnitude);
		Assert.False(freeEew.Hypocenter?.IsTemporary);
		Assert.Null(freeEew.Hypocenter?.Accuracy);
		Assert.Null(freeEew.IntensityForecastMap);
		Assert.Null(freeEew.WarningAreas);
		Assert.Equal(NowJst, updatedTime);

		var (levelEew, _) = ReceiveFrame(CreateJsonFrame(LevelForecastJson));
		Assert.Equal("20261108010442", levelEew.Id);
		Assert.Equal(EewSource.BosaiNetworkFree, levelEew.Source);
		Assert.Equal(new DateTime(2026, 11, 8, 1, 4, 42), levelEew.Hypocenter?.OccurrenceTime);
		Assert.True(levelEew.Hypocenter?.IsTemporary);
		Assert.Equal(-1, levelEew.Hypocenter?.Depth);
		Assert.Null(levelEew.Hypocenter?.Magnitude);
		Assert.Equal(JmaIntensity.Int5Lower, levelEew.MaxIntensity);
		Assert.True(levelEew.IsIntensityOver);
	}

	[Fact(DisplayName = "BosaiNetworkの有料JSON電文から精度と細分区域予想震度と警報地域を取り込む")]
	public void BosaiNetworkの有料JSON電文を取り込む()
	{
		var (eew, _) = ReceiveFrame(CreateJsonFrame(PaidForecastJson));
		Assert.Equal(EewSource.BosaiNetwork, eew.Source);
		Assert.Equal("BosaiNetwork(テスト気象台)", eew.DisplaySource);
		Assert.True(eew.IsWarning);
		Assert.True(eew.IsIntensityOver);
		Assert.Equal(JmaIntensity.Int5Upper, eew.MaxIntensity);
		Assert.NotNull(eew.Hypocenter?.Accuracy);
		Assert.True(eew.Hypocenter!.Accuracy!.IsLocked);
		Assert.Equal(4, eew.Hypocenter.Accuracy.LocationAccuracy);
		Assert.Equal(4, eew.Hypocenter.Accuracy.DepthAccuracy);
		Assert.Equal(5, eew.Hypocenter.Accuracy.MagnitudeAccuracy);
		Assert.NotNull(eew.IntensityForecastMap);
		Assert.Equal(JmaIntensity.Int5Upper, eew.IntensityForecastMap[450]);
		Assert.Equal(JmaIntensity.Int5Lower, eew.IntensityForecastMap[451]);
		Assert.NotNull(eew.WarningAreas);
		Assert.Equal([450], eew.WarningAreas.Codes);
		Assert.Equal(["テスト県東部"], eew.WarningAreas.Names);
	}

	[Fact(DisplayName = "BosaiNetworkのpaid_rawのGzip圧縮XML予報電文と警報電文を取り込む")]
	public void BosaiNetworkのXML予報電文と警報電文を取り込む()
	{
		var (forecast, _) = ReceiveFrame(CreateXmlFrame(SampleForecastXml, "VXSE45", gzip: true));
		Assert.Equal("20261108010441", forecast.Id);
		Assert.Equal(EewSource.BosaiNetwork, forecast.Source);
		Assert.Equal("BosaiNetwork(テスト気象台)", forecast.DisplaySource);
		Assert.Equal(5, forecast.SerialNo);
		Assert.True(forecast.IsFinal);
		Assert.True(forecast.IsWarning);
		Assert.Equal(JmaIntensity.Int5Upper, forecast.MaxIntensity);
		Assert.True(forecast.IsIntensityOver);
		Assert.Equal(20, forecast.Hypocenter?.Depth);
		Assert.Equal(6.2f, forecast.Hypocenter?.Magnitude);
		Assert.True(forecast.Hypocenter?.Accuracy?.IsLocked);
		Assert.Equal(JmaIntensity.Int5Upper, forecast.IntensityForecastMap?[450]);
		Assert.Equal(JmaIntensity.Int5Lower, forecast.IntensityForecastMap?[451]);
		Assert.NotNull(forecast.WarningAreas);
		Assert.Equal([450], forecast.WarningAreas.Codes);

		var controller = new Mock<IEewController>();
		var warnings = new List<Eew>();
		controller.Setup(c => c.UpdateWarning(It.IsAny<Eew>(), It.IsAny<DateTime>())).Callback<Eew, DateTime>((e, _) => warnings.Add(e));
		var receiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, new KyoshinEewViewerConfiguration(), controller.Object, () => NowJst);
		receiver.Receive(CreateXmlFrame(SampleWarningXml, "VXSE43", gzip: false));

		var warning = Assert.Single(warnings);
		Assert.Equal(EewSource.BosaiNetwork, warning.Source);
		Assert.Equal("BosaiNetwork(テスト気象台) 警報電文", warning.DisplaySource);
		Assert.True(warning.IsWarning);
		Assert.NotNull(warning.WarningAreas);
		Assert.True(warning.WarningAreas.IsWarningTelegram);
		Assert.Equal([450], warning.WarningAreas.Codes);
	}

	[Fact(DisplayName = "BosaiNetworkの訓練報設定とテスト電文と取消報と期限切れ再送を正しく振り分ける")]
	public void 訓練報とテスト電文と取消報と再送を正しく振り分ける()
	{
		// 訓練報: ReceiveTraining が false なら無視、true なら IsTraining=true で取り込む
		var trainingJson = FreeForecastJson.Replace("\"status\": \"normal\"", "\"status\": \"exercise\"");
		var config = new KyoshinEewViewerConfiguration();
		config.BosaiNetwork.ReceiveTraining = false;
		var controller = new Mock<IEewController>();
		var receiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, config, controller.Object, () => NowJst);
		receiver.Receive(CreateJsonFrame(trainingJson));
		controller.VerifyNoOtherCalls();

		config.BosaiNetwork.ReceiveTraining = true;
		var received = new List<Eew>();
		controller.Setup(c => c.Update(It.IsAny<Eew>(), It.IsAny<DateTime>())).Callback<Eew, DateTime>((e, _) => received.Add(e));
		receiver.Receive(CreateJsonFrame(trainingJson));
		Assert.True(Assert.Single(received).IsTraining);

		// 配信テスト電文 (VXSE42 / eew_distribution_test) と試験 (test) は設定によらず無視
		var testController = new Mock<IEewController>();
		var testReceiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, config, testController.Object, () => NowJst);
		testReceiver.Receive(CreateXmlFrame(SampleForecastXml, "VXSE42", gzip: false));
		testReceiver.Receive(CreateJsonFrame(FreeForecastJson.Replace("\"status\": \"normal\"", "\"status\": \"test\"")));
		testReceiver.Receive(CreateJsonFrame("""{"type":"eew_distribution_test","edition":"paid","version":"1.0","status":"test","infoType":"issue","reportTime":"2026-11-08T01:04:44+09:00","data":{"text":"テスト"}}"""));
		testController.VerifyNoOtherCalls();

		// 取消報 (予報・警報)
		var cancelController = new Mock<IEewController>();
		var cancelReceiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, config, cancelController.Object, () => NowJst);
		cancelReceiver.Receive(CreateJsonFrame("""{"type":"eew_forecast","edition":"free","version":"1.0","status":"normal","infoType":"cancel","reportTime":"2026-11-08T01:04:55+09:00","eventId":"20261108010441","data":{"text":"取り消されました"}}"""));
		cancelReceiver.Receive(CreateJsonFrame("""{"type":"eew_warning","edition":"free","version":"1.0","status":"normal","infoType":"cancel","reportTime":"2026-11-08T01:04:55+09:00","eventId":"20261108010441","data":{"text":"取り消されました"}}"""));
		cancelController.Verify(c => c.Cancelled("20261108010441", NowJst), Times.Once);
		cancelController.Verify(c => c.WarningCancelled("20261108010441", NowJst), Times.Once);
		cancelController.VerifyNoOtherCalls();

		// 期限切れの再送 (resent=true かつ reportTime から 3 分以上経過) はスキップ、期限内再送は reportTime を受信時刻に使う
		var resentController = new Mock<IEewController>();
		var resentReceived = new List<(Eew, DateTime)>();
		resentController.Setup(c => c.Update(It.IsAny<Eew>(), It.IsAny<DateTime>())).Callback<Eew, DateTime>((e, t) => resentReceived.Add((e, t)));
		var recentReceiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, config, resentController.Object, () => NowJst);
		recentReceiver.Receive(CreateJsonFrame(FreeForecastJson, isResent: true));
		Assert.Equal(new DateTime(2026, 11, 8, 1, 4, 44), Assert.Single(resentReceived).Item2);

		var expiredController = new Mock<IEewController>();
		var expiredReceiver = new BosaiNetworkEewReceiver(NullLogger<BosaiNetworkEewReceiver>.Instance, config, expiredController.Object, () => NowJst.AddMinutes(5));
		expiredReceiver.Receive(CreateJsonFrame(FreeForecastJson, isResent: true));
		expiredController.VerifyNoOtherCalls();
	}

	private static (Eew Eew, DateTime UpdatedTime) ReceiveFrame(BosaiNetworkDataFrame frame)
	{
		var controller = new Mock<IEewController>();
		var received = new List<(Eew, DateTime)>();
		controller.Setup(c => c.Update(It.IsAny<Eew>(), It.IsAny<DateTime>())).Callback<Eew, DateTime>((e, t) => received.Add((e, t)));

		var receiver = new BosaiNetworkEewReceiver(
			NullLogger<BosaiNetworkEewReceiver>.Instance,
			new KyoshinEewViewerConfiguration(),
			controller.Object,
			() => NowJst);
		receiver.Receive(frame);

		controller.Verify(c => c.Update(It.IsAny<Eew>(), It.IsAny<DateTime>()), Times.Once);
		controller.VerifyNoOtherCalls();
		return received.Single();
	}

	private static BosaiNetworkDataFrame CreateJsonFrame(string json, bool isResent = false)
		=> new(
			BosaiNetworkDataFormat.BosaiNetworkJson,
			BosaiNetworkCompression.None,
			isResent,
			false,
			new string('0', 64),
			"telegram.eew.free.json",
			"",
			Encoding.UTF8.GetBytes(json));

	private static BosaiNetworkDataFrame CreateXmlFrame(string xml, string dataTypeCode, bool gzip)
	{
		var raw = Encoding.UTF8.GetBytes(xml);
		byte[] body;
		if (gzip)
		{
			using var ms = new MemoryStream();
			using (var gz = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
				gz.Write(raw);
			body = ms.ToArray();
		}
		else
		{
			body = raw;
		}
		return new(
			BosaiNetworkDataFormat.Xml,
			gzip ? BosaiNetworkCompression.Gzip : BosaiNetworkCompression.None,
			false,
			false,
			new string('1', 64),
			"telegram.eew.paid.raw",
			dataTypeCode,
			body);
	}
}
