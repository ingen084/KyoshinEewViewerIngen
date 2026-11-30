using Xunit;

namespace KyoshinEewViewer.JmaXmlParser.Tests;

public class NumericMemberTest
{
	[Fact(DisplayName = "同じ要素や属性を文字列と数値の両方で読め、数値に変換できない値は null 許容型なら null、そうでなければ欠落と区別した例外になる")]
	public void ReadsTextAndNumber()
	{
		var body = JmaXml.Read<TestView>("""
			<Report>
				<Body>
					<Earthquake>
						<Hypocenter>
							<Area><Name>テスト県沖</Name><Code>380</Code></Area>
							<Accuracy>
								<Epicenter rank="1" rank2="不明">1</Epicenter>
								<NumberOfMagnitudeCalculation>-</NumberOfMagnitudeCalculation>
							</Accuracy>
						</Hypocenter>
					</Earthquake>
					<Intensity>
						<Forecast>
							<Pref><Area><Category><Kind><Name>テスト</Name><Code>AB</Code></Kind></Category></Area></Pref>
						</Forecast>
					</Intensity>
				</Body>
			</Report>
			"""u8).EewBody;

		var hypocenter = body.Earthquake!.Hypocenter;
		Assert.Equal("380", hypocenter.Area.Code);
		Assert.Equal(380, hypocenter.Area.CodeAsInt);
		// 必須の要素がない場合は、数値側でも欠落として扱う
		Assert.Equal("ReduceCode ノードが存在しません", Assert.Throws<JmaXmlParseException>(() => hypocenter.Area.ReduceCodeAsInt).Message);

		var accuracy = hypocenter.Accuracy;
		Assert.Equal("1", accuracy.EpicenterRank);
		Assert.Equal(1, accuracy.EpicenterRankAsInt);
		Assert.Equal("不明", accuracy.EpicenterRank2);
		Assert.Equal("rank2 属性の値を数値に変換できません", Assert.Throws<JmaXmlParseException>(() => accuracy.EpicenterRank2AsInt).Message);
		Assert.Equal("-", accuracy.NumberOfMagnitudeCalculation);
		Assert.Equal("NumberOfMagnitudeCalculation ノードの値を数値に変換できません", Assert.Throws<JmaXmlParseException>(() => accuracy.NumberOfMagnitudeCalculationAsInt).Message);

		var kind = body.Intensity!.Forecast!.Prefs[0].Areas[0].Category.Kind;
		Assert.Equal("AB", kind.Code);
		Assert.Null(kind.CodeAsInt);
	}
}
