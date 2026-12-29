using KyoshinEewViewer.JmaXmlParser.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Xunit;

namespace KyoshinEewViewer.JmaXmlParser.Tests;

public class JmaXmlGeneratorTest
{
	/// <summary>実行中のランタイムのアセンブリ。JmaXmlParser は含まない</summary>
	private static readonly MetadataReference[] FrameworkReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
		.Split(Path.PathSeparator)
		.Where(p => Path.GetDirectoryName(p) == Path.GetDirectoryName(typeof(object).Assembly.Location))
		.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
		.ToArray();

	private static readonly MetadataReference ParserReference = MetadataReference.CreateFromFile(typeof(JmaXml).Assembly.Location);

	private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

	/// <summary>
	/// [JmaXmlType] の型は属性と同じアセンブリにしか定義できないため、型の定義を検査するテストでは属性を自前で定義する
	/// </summary>
	private const string LibraryAttributes = """
		namespace KyoshinEewViewer.JmaXmlParser
		{
			public sealed class JmaXmlTypeAttribute : System.Attribute;
			public sealed class JmaXmlRootAttribute(string elementName) : System.Attribute { public string ElementName => elementName; }
			public sealed class JmaXmlAttribute(string path) : System.Attribute { public string Path => path; public bool Nil { get; set; } }
			public sealed class JmaXmlViewAttribute : System.Attribute;
			public readonly struct JmaXmlList<T>;
		}

		""";

	private static string Library(string members, string extra = "") => LibraryAttributes + $$"""
		namespace Sample
		{
			using KyoshinEewViewer.JmaXmlParser;

			[JmaXmlType, JmaXmlRoot("Report")]
			public sealed partial class Report<TView>
			{
				{{members}}
			}

			[JmaXmlType]
			public sealed partial class Child<TView>
			{
				[JmaXml("Name!")]
				public partial string Name { get; }
			}

			{{extra}}
		}
		""";

	private static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run(string assemblyName, string source, params MetadataReference[] references)
	{
		var compilation = CSharpCompilation.Create(
			assemblyName,
			[CSharpSyntaxTree.ParseText(source, ParseOptions, path: "Test.cs")],
			[.. FrameworkReferences, .. references],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
		CSharpGeneratorDriver.Create([new JmaXmlGenerator().AsSourceGenerator()], parseOptions: ParseOptions)
			.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
		return (output, diagnostics);
	}

	private static string Format(ImmutableArray<Diagnostic> diagnostics)
		=> string.Join("\n", diagnostics.Select(d => d.ToString()));

	/// <summary>診断の位置にあるソースの文字列。ジェネレーターはファイルの位置で報告するため、構文木からは引けない</summary>
	private static string TextAt(string source, Diagnostic diagnostic)
	{
		Assert.Equal("Test.cs", diagnostic.Location.GetLineSpan().Path);
		return source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length);
	}

	[Fact(DisplayName = "経路や型の誤りを KEVIJMA002 としてメンバーの位置に報告し、正しい定義では報告しない")]
	public void ReportsInvalidMembers()
	{
		(string Member, string Message)[] invalid =
		[
			("[JmaXml(\"Name\")] public partial string? Target { get; }", "要素名の後ろに"),
			("[JmaXml(\"Name!@type*\")] public partial string? Target { get; }", "属性は経路の最後に"),
			("[JmaXml(\"@type!/Name!\")] public partial string Target { get; }", "属性は経路の最後に"),
			("[JmaXml(\"Item!/Child*/Name*\")] public partial JmaXmlList<Child<TView>> Target { get; }", "一覧 (*) の後ろに"),
			("[JmaXml(\"Name?\")] public partial string Target { get; }", "null 許容型"),
			("[JmaXml(\"Parent?/Name!\")] public partial string Target { get; }", "null 許容型"),
			("[JmaXml(\"Name!\")] public partial System.Guid Target { get; }", "値の型は"),
			("[JmaXml(\"Child*\")] public partial string Target { get; }", "一覧の型は"),
			("[JmaXml(\"Time!\", Nil = true)] public partial string Target { get; }", "Nil を指定できるのは"),
			("[JmaXml(\"@time?\", Nil = true)] public partial System.DateTimeOffset? Target { get; }", "Nil を指定できるのは"),
			("[JmaXml(\"Child?\", Nil = true)] public partial Child<TView>? Target { get; }", "Nil を指定できるのは"),
			("[JmaXml(\".\")] public partial bool Target(out float value);", "partial プロパティです"),
		];
		foreach (var (member, message) in invalid)
		{
			var source = Library(member);
			var (_, diagnostics) = Run("InvalidMember", source);
			var reported = diagnostics.Where(d => d.Id == JmaXmlGenerator.InvalidMemberDiagnosticId).ToArray();
			Assert.True(reported.Length == 1, member + "\n" + Format(diagnostics));
			Assert.Contains(message, reported[0].GetMessage());
			Assert.Equal("Target", TextAt(source, reported[0]));
		}

		string[] valid =
		[
			"[JmaXml(\"Time?\", Nil = true)] public partial System.DateTimeOffset? Target { get; }",
			"[JmaXml(\"Parent!/Name!\")] public partial string Target { get; }",
			"[JmaXml(\"Parent?@code?\")] public partial int? Target { get; }",
			"[JmaXml(\"Child?\")] public partial Child<TView>? Target { get; }",
			"[JmaXml(\"Child*\")] public partial JmaXmlList<Child<TView>> Target { get; }",
			"[JmaXml(\"Item?/Kind*/Child!\")] public partial JmaXmlList<Child<TView>> Target { get; }",
			"[JmaXml(\"Parent?@code?\")] public partial string? Target { get; } [JmaXml(\"Parent?@code?\")] public partial int? TargetAsInt { get; }",
		];
		foreach (var member in valid)
		{
			var (_, diagnostics) = Run("ValidMember", Library(member));
			Assert.True(diagnostics.IsEmpty, member + "\n" + Format(diagnostics));
		}

		var (_, pair) = Run("InvalidType", Library("", "[JmaXmlType] public sealed partial class Pair<TA, TB>;"));
		Assert.Contains(pair, d => d.Id == JmaXmlGenerator.InvalidMemberDiagnosticId && d.GetMessage().Contains("型引数を 1 つだけ持つ"));
	}

	[Fact(DisplayName = "読み取りコードを生成できない読み取りの単位を KEVIJMA003 として報告する")]
	public void ReportsUnsupportedViews()
	{
		const string members = """
			[JmaXml("Child?")] public partial Child<TView>? ChildObject { get; }
			[JmaXml("Child?")] public partial string? ChildText { get; }
			""";
		(string Extra, string Message)[] cases =
		[
			("public static class Outer { [JmaXmlView] public partial struct Nested; }", "名前空間直下"),
			("[JmaXmlView] public partial struct Generic<T>;", "名前空間直下"),
			// 同じ要素をテキストとしても型としても読む
			("[JmaXmlView] public partial struct Mixed; public static class Use { public static object?[] Read(Report<Mixed> r) => [r.ChildObject, r.ChildText]; }", "組み合わせには対応していません: Child"),
		];
		foreach (var (extra, message) in cases)
		{
			var (_, diagnostics) = Run("UnsupportedView", Library(members, extra));
			var reported = diagnostics.Where(d => d.Id == JmaXmlGenerator.UnsupportedViewDiagnosticId).ToArray();
			Assert.True(reported.Length == 1, extra + "\n" + Format(diagnostics));
			Assert.Contains(message, reported[0].GetMessage());
		}
	}

	[Fact(DisplayName = "別のアセンブリの読み取りの単位に対して、対象外のメンバーの参照だけを KEVIJMA001 として報告する")]
	public void ReportsMembersNotSelectedByAnotherAssembly()
	{
		var (views, viewDiagnostics) = Run("Views", """
			using KyoshinEewViewer.JmaXmlParser;
			namespace Views;

			[JmaXmlView]
			public partial struct TitleView;

			public static class TitleReader
			{
				public static string Read(JmaXmlDocument<TitleView> report) => report.Control.Title;
			}
			""", ParserReference);
		using var image = new MemoryStream();
		var emitted = views.Emit(image);
		Assert.True(viewDiagnostics.IsEmpty && emitted.Success, Format(viewDiagnostics) + Format(emitted.Diagnostics));

		const string consumer = """
			using KyoshinEewViewer.JmaXmlParser;
			using Views;

			public static class Consumer
			{
				public static string Selected(JmaXmlDocument<TitleView> report) => report.Control.Title;
				public static string NotSelected(JmaXmlDocument<TitleView> report) => report.Head.Title;
			}
			""";
		var (_, diagnostics) = Run("Consumer", consumer, ParserReference, MetadataReference.CreateFromImage(image.ToArray()));

		var reported = diagnostics.Where(d => d.Id == JmaXmlGenerator.NotSelectedDiagnosticId).ToArray();
		Assert.True(reported.Length == 2, Format(diagnostics));
		Assert.Equal(new[] { "Head", "Title" }, reported.Select(d => TextAt(consumer, d)).Order().ToArray());
		Assert.All(reported, d => Assert.Contains("NotSelected", consumer.Split('\n')[d.Location.GetLineSpan().StartLinePosition.Line]));
		Assert.Contains(reported, d => d.GetMessage().StartsWith("JmaXmlDocument.Head は、Views で生成された読み取りの単位 TitleView の対象に含まれていません"));
	}

	[Fact(DisplayName = "利用側の名前空間に同名の拡張メソッドがあっても、生成コードはそれを呼ばない")]
	public void GeneratedCodeIsNotAffectedByExtensionMethodsOfConsumer()
	{
		// 生成コードが名前で拡張メソッドを呼ぶと、外側の名前空間にあるこれらが選ばれ、戻り値の型が合わずにコンパイルエラーになる
		var (output, diagnostics) = Run("Shadowing", """
			using System;
			using KyoshinEewViewer.JmaXmlParser;

			namespace KyoshinEewViewer
			{
				internal static class ShadowingExtensions
				{
					public static int ToUtf16(this ReadOnlySpan<byte> value) => 0;
					public static string SequenceEqual(this ReadOnlySpan<byte> value, ReadOnlySpan<byte> other) => "";
					public static string TryToInt32(this ReadOnlySpan<byte> value, out int result) { result = 0; return ""; }
					public static string TryToFloat32(this ReadOnlySpan<byte> value, out float result) { result = 0; return ""; }
					public static string TryToDateTimeOffset(this ReadOnlySpan<byte> value, out DateTimeOffset result) { result = default; return ""; }
				}
			}

			namespace KyoshinEewViewer.Sample
			{
				[JmaXmlView]
				internal partial struct SampleView;

				internal static class Use
				{
					public static object?[] Read(JmaXmlDocument<SampleView> report)
					{
						var magnitude = report.EarthquakeBody.Earthquake?.Magnitude;
						return
						[
							report.Control.Title,
							report.Control.DateTime,
							report.Head.TargetDateTime,
							magnitude?.Name,
							magnitude?.Type,
							magnitude?.RefId,
							magnitude?.RefIdAsInt,
							magnitude?.ValueAsInt,
							magnitude?.ValueAsFloat,
						];
					}
				}
			}
			""", ParserReference);

		Assert.True(diagnostics.IsEmpty, Format(diagnostics));
		Assert.Contains(output.SyntaxTrees, t => t.FilePath.EndsWith("JmaXmlView.KyoshinEewViewer.Sample.SampleView.g.cs"));
		var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
		Assert.True(errors.Length == 0, string.Join("\n", errors.Select(e => e.ToString())));
	}

	[Fact(DisplayName = "数値側のメンバーだけを参照した読み取りの単位は、同じ値から文字列を作らない")]
	public void NumericMemberDoesNotCreateString()
	{
		var (output, diagnostics) = Run("NumericOnly", """
			using KyoshinEewViewer.JmaXmlParser;
			namespace Sample;

			[JmaXmlView]
			internal partial struct NumberView;

			[JmaXmlView]
			internal partial struct TextView;

			internal static class Use
			{
				public static int Number(JmaXmlDocument<NumberView> report) => report.EarthquakeBody.Intensity!.Observation.Prefs[0].CodeAsInt;
				public static string Text(JmaXmlDocument<TextView> report) => report.EarthquakeBody.Intensity!.Observation.Prefs[0].Code;
			}
			""", ParserReference);

		Assert.True(diagnostics.IsEmpty, Format(diagnostics));
		var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
		Assert.True(errors.Length == 0, string.Join("\n", errors.Select(e => e.ToString())));

		string Generated(string view) => output.SyntaxTrees.Single(t => t.FilePath.EndsWith("JmaXmlView.Sample." + view + ".g.cs")).ToString();
		var number = Generated("NumberView");
		Assert.Contains("TryToInt32", number);
		Assert.DoesNotContain("ToUtf16", number);
		var text = Generated("TextView");
		Assert.Contains("ToUtf16", text);
		Assert.DoesNotContain("TryToInt32", text);
	}
}
