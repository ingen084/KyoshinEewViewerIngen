# CLAUDE.md

## プロジェクト概要

**KyoshinEewViewer for ingen** — 日本の防災情報アプリケーション。

- C# .NET 11.0 + Avalonia UI によるクロスプラットフォーム対応
- 強震モニタ・気象庁(JMA)の地震情報を監視し、緊急地震速報や地震情報をリアルタイム表示する

## 言語ポリシー

防災アプリケーションという性質上、ユーザーに届く情報はすべて日本語で書く。

- **UIテキスト・ダイアログ・エラーメッセージ**: 日本語
- **ログメッセージ**: 日本語
- **コード内コメント**: 日本語
- **用語**: 地震・津波・気象用語は気象庁(JMA)の標準に従う
- 技術ドキュメントやコード構造の説明は英語でもよいが、実装内容の説明は日本語を優先する

## ビルド

```bash
# メインプロジェクト
dotnet build src/KyoshinEewViewer/KyoshinEewViewer.csproj

# デスクトップ版
dotnet build src/KyoshinEewViewer.Desktop/KyoshinEewViewer.Desktop.csproj
```

**ソースジェネレータが絡む変更 (`[ObservableProperty]` の付け外し、DI登録、CSV辞書など) を検証するときは `-t:Rebuild` を付ける。** 増分ビルドは古い生成物を再利用してエラーを見逃すことがあり、実際にはコンパイルできない状態で「成功」と報告される。

```bash
dotnet build KyoshinEewViewer.sln -t:Rebuild
```

## アーキテクチャ

### Series アーキテクチャ

監視機能ごとにモジュール分割されたプラグイン型の構成。

| Series | 役割 |
|---|---|
| KyoshinMonitor | 強震モニタの監視・緊急地震速報 |
| Earthquake | JMA XML 地震情報の処理 |
| Tsunami | 津波警報 |
| Typhoon | 台風追跡 |
| Radar | 気象レーダー |
| Qzss | 衛星災害危機管理通報(災危通報) |

各 Series の構成 (`src/KyoshinEewViewer/Series/[SeriesName]/`): View (AXAML/ViewModel)、Layer (地図描画)、Services (データ処理)、Models、SettingPages (設定UI)、Templates (通知テンプレート)、Workflow。

### プロジェクト構成

- `KyoshinEewViewer`: メインアプリ (Series、UI、サービス)
- `KyoshinEewViewer.Desktop`: デスクトップ版エントリポイント
- `KyoshinEewViewer.Core`: 共有モデル・テーマ・ユーティリティ
- `KyoshinEewViewer.Map`: 地図描画・投影
- `KyoshinEewViewer.CustomControl`: カスタムUIコントロール
- `KyoshinEewViewer.JmaXmlParser`: JMA XML パーサー
- `KyoshinEewViewer.JmaXmlParser.Generator`: JMA XML の読み取りコードのソースジェネレーター。JmaXmlParser と組で使う
- `KyoshinEewViewer.DCReportParser`: QZSS 災危通報パーサー
- `KyoshinEewViewer.CodeAnalysis`: 本体専用のソースジェネレーター (CSV辞書) とアナライザー
- `common.props`: 共有 MSBuild プロパティ (.NET 11.0、Nullable など)

### 技術スタック

Avalonia UI (AXAML / MVVM / コンパイル済みバインディング)、CommunityToolkit.Mvvm、System.Reactive、Microsoft.Extensions.DependencyInjection / Logging、KyoshinMonitorLib、FluentAvalonia、Scriban (テンプレートエンジン)、ManagedBass (音声)。

## 開発パターン

### UI開発 (Avalonia)

- ViewModel は `ViewModelBase` を継承する
- **通知プロパティ**: `[ObservableProperty]` を付けた partial プロパティで宣言する (後述)
- **コマンドバインディング**: Avalonia はメソッドを直接コマンドとして認識するため `ICommand` 実装は不要。ただし Avalonia 12 以降、コンパイル済みバインディングが解決できるのは引数なし、または `object` 1個のメソッドのみ (それ以外は AVLN2000)。`CommandParameter` を受け取るメソッドは `object?` で受けてガード節でキャストする (`if (parameter is not Foo foo) return;`)
  - **XAML からバインドするメソッド名にはオーバーロードを持たせない**。同名メソッドが複数あるとコンパイル済みバインディングは 1引数版を優先して選ぶ (`object` 1個 > その他の 1引数版 > 引数なし) ため、引数なし版を呼ぶつもりでも `CommandParameter` 未指定 (null) のまま 1引数版が呼ばれ、引数が値型なら unbox 時に `NullReferenceException` でクラッシュする。C# から型付き引数で呼ぶメソッドがある場合は、XAML 用に**別名**の引数なしメソッドを用意する (例: `Reload(bool)` に対する `ReloadFromGui()`、`Play(Dictionary)` に対する `PlayFromGui()`)。この規則は `XamlCommandBindingAnalyzer` (KEVIXAML001/KEVIXAML002) がコンパイルエラーとして検出する
- **StringFormat バインディング**: 表示専用で数値や日時を `StringFormat` バインドする場合 (`Run`/`TextBlock`/`Label` 含む) は必ず `Mode=OneWay` を明示する。指定しないと逆変換が試みられ、単位付き文字列 (例: `"000.1 km/h"`) で first-chance の `FormatException` 等が発生する。それでも解消しない場合は ViewModel 側で整形済み文字列プロパティを公開する
- **Markdown 表示**: 必ず `Controls/MarkdownViewer.cs` (`MarkdownViewer`) 経由で描画する。LiveMarkdown.Avalonia 2.2.0 のリンククリック不具合への回避策が入っているため、素の `MarkdownRenderer` は使わない

#### 通知プロパティ

`INotifyPropertyChanged` を伴うプロパティは CommunityToolkit.Mvvm の `[ObservableProperty]` で生成する。手書きのバッキングフィールド + `SetProperty` は書かない。

```csharp
public partial class SampleViewModel : ViewModelBase   // クラスは partial にする
{
    [ObservableProperty]
    public partial int Offset { get; set; } = 1100;    // 初期化子も書ける

    [ObservableProperty]
    public partial string? Message { get; private set; }   // setter の可視性も指定できる
}
```

- **partial プロパティ形式を使う**。プロパティ名・XMLドキュメントコメント・属性 (`[JsonIgnore]` など) が宣言側に残るため、公開APIと JSON の形が変わらない
- 修飾子の順序は `public required partial string Name` (`partial` は型名の直前)
- 値変更に伴う副作用は `partial void OnXxxChanged(T value)` / `OnXxxChanging` フックに書く

以下の場合は例外として手書きの `SetProperty` を使う。混在は問題ない。

- `SetProperty` の戻り値 (変化したか) が必要
- 代入の**前**に処理が必要 (旧オブジェクトのイベント解除など)
- 代入前後の値を比較する必要がある

**通知を伴わずにバッキングフィールドへ代入したい場合**は、partial プロパティではフィールドにアクセスできないため、フィールド形式の `[ObservableProperty]` を使う (相互更新ループの回避などで必要になる)。

```csharp
[ObservableProperty]
[property: JsonIgnore]      // 属性はプロパティ側へ転送する
private WorkflowTriggerInfo? _selectedTriggerInfo;
```

#### 条件付きスタイル

bool プロパティに応じたスタイル切り替えには、コンバーターではなく `Classes.` 構文を使う:

```xml
<Button>
    <Button.Styles>
        <Style Selector="ui|FASymbolIcon.muted">
            <Setter Property="Foreground" Value="{DynamicResource EmphasisForegroundColor}" />
        </Style>
    </Button.Styles>
    <ui:FASymbolIcon Classes.muted="{Binding IsMuted}" />
</Button>
```

- 複数コントロール・複数ファイルで再利用するスタイルは `UserControl.Styles` / `Window.Styles` や共有リソースディクショナリへ抽出する。アプリ全体で使うものはテーマファイルや `App.axaml` を検討する
- コンバーターを使うのは、複数箇所で再利用する場合や、単純な条件スタイルでは表現できない複雑な変換の場合のみ

### データ処理

- System.Reactive によるリアクティブストリーム
- プロパティの変更は `ObservePropertyChanged(x => x.Foo)` (`KyoshinEewViewer.Core` の `ReactiveExtensions`) で監視する。入れ子のプロパティは `ObservePropertyChanged(x => x.A, x => x.B)`、複数の値の合成は `Observable.CombineLatest(...)` を使う
- **`ObservePropertyChanged` から始まる購読は `SubscribeLoggingErrors` で終える**。標準の `Subscribe` は、ハンドラーが例外を投げると発行元 (プロパティを代入した側) へ伝播させ、その購読も解除する。`Throttle` / `Delay` / `ThrottleLast` の後段ではハンドラーがスレッドプール上で呼ばれるため、例外がそのままプロセスを落とす。`SubscribeLoggingErrors` は例外を Warning でログに記録して購読を続ける
- データ更新はスレッドセーフに行う
- クラス間のメッセージは `StrongReferenceMessenger.Default` (`Register<T>` / `Send`) で送受信する
- `TelegramProvideService` は同じカテゴリの購読者を順番に `await` する。ハンドラで長く待つと後続の購読者への配信が遅れるので、待つ必要のない処理は完了を待たずに返す
- **複数のストリームから同じ UI 状態を更新する場合**は、ストリームごとに `ObserveOn` で購読せず、`Observable.Merge` などで1本にまとめてから `ObserveOn` する。System.Reactive の `ObserveOn` は1回のディスパッチで1件しか処理せず、続きを改めてディスパッチャーへ投入するため、別々の購読の間では発行した順に処理されない (例: 先に発行した「取得中」の通知が、後から発行した「取得完了」の通知より後に処理され、表示が「取得中」のまま残る)。実装例は `EarthquakeSeries`
- **地図レイヤー描画**: CPU側でビットマップに事前ラスタライズしてキャッシュするのではなく、シェーダー (`SKRuntimeEffect`/SKSL) で毎フレーム、メッシュデータから直接画面出力へ変換する方式を優先する。テクスチャとして GPU にデータを渡す場合は「画像キャッシュ」ではなくデータ格納形式として扱う。ズームに応じた LOD (一次メッシュ粒度の切り替えなど) も選択肢に入れる

### JMA XML の読み取り

気象庁防災情報XMLは `KyoshinEewViewer.JmaXmlParser` の型 (`JmaXmlDocument<TView>` と `Data` 以下の型) で読む。読み取りコードは `JmaXmlGenerator` (`KyoshinEewViewer.JmaXmlParser.Generator`) が生成し、**コード上で参照したメンバーだけ**を1回の走査で読む。

```csharp
// 読み取りの単位。名前空間直下の partial 構造体として宣言する
[JmaXmlView]
internal partial struct EarthquakeStationsView;

var report = JmaXml.Read<EarthquakeStationsView>(stream);
foreach (var pref in report.EarthquakeBody.Intensity?.Observation.Prefs ?? default) { ... }
```

- **読み取りの単位は読み取り箇所ごとに宣言する**。同じ単位を複数の箇所で使うと、どこか1か所で参照したメンバーがすべての箇所で読み取られる。名前は UI の View (`TyphoonView` など) と重ならないようにする
- 参照していないメンバーは読み取られない。リフレクションなどで参照すると、値なしではなく `InvalidOperationException` になる。プロパティを列挙する仕組み (Scriban、JSON シリアライズ、バインディング) にこれらの型を渡さない
- **別のアセンブリ (テストなど) で読む場合は、そのアセンブリで読み取りの単位を宣言する**。他のアセンブリの単位に対して対象外のメンバーを参照すると KEVIJMA001 のコンパイルエラーになる。`common.props` を取り込んでいないプロジェクトで単位を宣言するには、`KyoshinEewViewer.JmaXmlParser` への参照に加えて、`KyoshinEewViewer.JmaXmlParser.Generator` へのアナライザー参照 (`OutputItemType="Analyzer" ReferenceOutputAssembly="false"`) が必要
- 型引数を型パラメーターのまま受け取るメソッド (`void F<TView>(Pref<TView> pref)`) の中で参照したメンバーは、すべての単位の読み取り対象に加わる。共通処理には、値に変換してから渡す
- 必須の要素や属性がない場合は、読み取り時ではなくメンバーを参照した時点で `JmaXmlParseException` になる
- 型にメンバーを追加するときは、`[JmaXml("経路")]` を付けた partial プロパティを宣言する。経路の書式は `JmaXmlAttribute` のドキュメントコメントを参照する。型は JmaXmlParser の中に定義する
- **数値として読める値 (コード・ランク・物理量など) は、既定の名前を string にし、同じ経路で `XxxAsInt` / `XxxAsFloat` を併記する** (例: `Code` と `CodeAsInt`)。数値は走査中に UTF-8 から直接変換するため、数値として使う箇所で数値側だけを参照すれば文字列は作られない。変換できない値は、null 許容型なら null、そうでなければ参照した時点で `JmaXmlParseException` になる
- **`KyoshinEewViewer.JmaXmlParser` と `KyoshinEewViewer.JmaXmlParser.Generator` は、この2つだけで他のプロジェクトから使える状態を保つ**。`common.props` を取り込まず、本体のプロジェクトや NuGet パッケージへの参照を追加しない

### 命名規則

- **P2P地震情報**: P2Pネットワーククライアント本体と、独立した HTTP/WebSocket の「P2P地震情報 JSON API」の2系統が存在する。データはほぼ同一のため、汎用・共通部分は `P2PQuake`、API固有部分は `P2PQuakeJsonApi` を使う (既存コードでは後者に `P2pQuakeApi` を使用)

### サンドボックスアプリ

PiDASPlusGraph などのおまけアプリは、`KyoshinEewViewer.Core` の共有コアモデル (例: `WindowTheme`) の変更を必要としてはならない (本体アプリ全体に影響するため)。既存の `DynamicResource` 公開色 (例: `SubForegroundColor`) を再利用するか、サンドボックスプロジェクト内で値を定義する。

### テーマシステム

- `IntensityTheme`: 震度表示色 / `WindowTheme`: アプリテーマ
- System.Text.Json でシリアライズ

### ワークフローシステム

Scriban テンプレートによるイベント駆動処理。**Trigger** (地震・緊急地震速報などの検知条件) → **Action** (通知・音声・Webhook などの応答処理)。Event がワークフローのデータを運び、Template が Scriban で動的コンテンツを生成する。

## ロギング

Microsoft.Extensions.Logging (MEL) を直接使う。独自のログ拡張メソッドは持たない。

### 実装パターン

```csharp
// ILogger<T> の直接DI (推奨)
public partial class SampleService : ObservableObject, IDisposable
{
    private ILogger Logger { get; }

    public SampleService(ILogger<SampleService> logger)
    {
        Logger = logger;
    }
}

// DIでロガーを受け取れない静的クラスなどでは AppLog を使う
AppLog.Default.LogError(ex, "処理に失敗しました");
// DI管理外のオブジェクトを手動で生成する場合は型付きロガーを作る
var child = new SomeHelper(AppLog.Create<SomeHelper>());
```

`AppLog` は `KyoshinEewViewer.Core` にある。`LoggingAdapter.Setup()` 前は何も出力しない `NullLogger` として振る舞う。

### ログメッセージの規則

- 日本語で書く
- **必ず構造化ログにする**。文字列補間 (`$"..."`) は使わず、名前付きプレースホルダと引数で渡す

  ```csharp
  // 良い例
  Logger.LogInformation("電文を取得しました: {EventId} ({Elapsed:0.000}ms)", eventId, sw.Elapsed.TotalMilliseconds);

  // 悪い例 — 構造化されず、値が本文に埋没する
  Logger.LogInformation($"電文を取得しました: {eventId} ({sw.Elapsed.TotalMilliseconds:0.000}ms)");
  ```

- プレースホルダ名は PascalCase。同一メッセージ内で重複させない (`{Name}` / `{Name2}`)
- 書式指定子はプレースホルダ側に置く (`{Time:yyyy/MM/dd HH:mm:ss}`)
- **外部由来の文字列 (ユーザー入力・JSON・電文本文など) を本文に直接連結しない**。`{}` を含むとテンプレートとして解釈され壊れるため、必ず引数で渡す

  ```csharp
  // 良い例
  Logger.LogDebug("受信しました: {Payload}", JsonSerializer.Serialize(message));
  // 悪い例 — JSON の {} がプレースホルダとして解釈される
  Logger.LogDebug("受信しました: " + JsonSerializer.Serialize(message));
  ```

- 例外は `Logger.LogError(ex, "メッセージ")` のように第1引数で渡す
- **Error レベルは Sentry で開発者に送信される**。バグ検知や重要な問題の追跡が特に必要な場合を除き、Warning を使う

## UI操作パターン

### サブウィンドウ

設定ウィンドウなどは `ISubWindowsService` 経由で表示する:

```csharp
var subWindowService = ServiceLocator.Current.GetService<ISubWindowsService>();
subWindowService?.ShowSettingWindow();
```

### ダイアログ

確認・エラーダイアログには `FluentAvalonia.UI.Controls.FAContentDialog` を使う:

```csharp
var result = await new FAContentDialog
{
    Title = "確認",
    Content = "この操作を実行しますか？",
    PrimaryButtonText = "はい",
    SecondaryButtonText = "いいえ",
    DefaultButton = FAContentDialogButton.Secondary
}.ShowAsync(this);

if (result == FAContentDialogResult.Primary)
{
    // 処理を実行
}
```

### トップレベルコントロール

ファイル選択やダイアログ表示の親ウィンドウには `KyoshinEewViewerApp.TopLevelControl` を使う:

```csharp
if (KyoshinEewViewerApp.TopLevelControl is not Window tlc) return;
var files = await tlc.StorageProvider.OpenFilePickerAsync(options);
```

## テスト

xUnit を使用。`tests/` ディレクトリに存在するプロジェクトのみテストを実行する。

- `KyoshinEewViewer.Tests`: テンプレートシステム
- `KyoshinEewViewer.JmaXmlParser.Tests`: XML パース検証、JMA XML のジェネレーターの診断と生成コード
- `KyoshinEewViewer.DCReportParser.Tests`: QZSS 災危通報パース検証

### テスト方針

- クラスの中核機能・ビジネスロジックに焦点を当て、公開APIの振る舞いと期待される結果を検証する
- 関連するシナリオはまとめて包括的なテストメソッドにする。類似シナリオはデータ配列やループで1メソッドに集約してよい
- テスト名は日本語の `DisplayName` でシナリオが分かるように書く

  ```csharp
  [Fact(DisplayName = "ビルダーパターンのメソッドチェーニングが正常に動作する")]
  ```

- テスト対象にしないもの: 単純なプロパティの設定/取得、`this` を返すだけのメソッドチェーン、単純な初期状態、インフラ実装詳細 (ManualResetEventSlim、内部タイマーなど)、定数定義、enum の存在確認
- 実装変更に伴うテスト修正は、その変更が妥当かをよく確認してから行う

### ユーザーの環境との隔離

起動引数 `-c <ディレクトリ>` (`--config-dir`) で設定ディレクトリを指定すると、`PlatformDirectories.ApplicationData` がそのディレクトリになり、設定・ワークフロー・テーマ・ログ・キャッシュをすべてそこで読み書きする。カレントディレクトリもそのディレクトリに変わる。ファイルを保存する処理を追加するときは `PlatformDirectories.ApplicationData` の下に置き、この切り替えに入るようにする。同じマシンの他のインスタンスと共有するもの (Toast のアイコン) だけは `PlatformDirectories.DefaultApplicationData` に置く。

結合テストの実行中 (`StartupOptions.IsIntegrationTestRun`) は、`PlatformDirectories.DefaultApplicationData` がカレントディレクトリ内の `appdata` に切り替わり、Toast 用のレジストリ登録も行わない。レジストリなど、ユーザーごとに1つしかない場所へ書き込む処理を追加するときは、この隔離に入るようにする。

`-c` だけの通常のテスト起動では、Toast のレジストリ登録を同じマシンで動いている本番インスタンスと共有し、最後に終了したインスタンスが削除する。

### UIテスト

`tests/KyoshinEewViewer.UiTests` は、Avalonia Headless で実際の画面を操作する、外部通信を禁止したテスト。実行方法・書き方・失敗の調べ方は `kevi-ui-tests` スキル (`.claude/skills/kevi-ui-tests/SKILL.md`) を参照する。

- Avalonia Headless は既定でテストごとに Dispatcher を作り直す。static なフィールドに `Dispatcher.UIThread` や、それを捕捉した `SynchronizationContext`・スケジューラーを保持すると、2件目以降のテストでは終了した Dispatcher へ処理が送られて実行されない。処理を送る時点の `Dispatcher.UIThread` を参照する (`UiScheduler` 参照)
- 数秒〜数分後に動くタイマーを持つクラスは、`TimeProvider` をコンストラクターで受け取れるようにする (本番は `TimeProvider.System`)。テストでは `ManualTimeProvider` で時刻を進め、実時間では待たない

### テストデータのURL規則

テスト実行中に本番サービスへ誤ってリクエストが飛ぶことを防ぐため、**テストデータに実在の本番URL・エンドポイントを使わない**。`api.dmdata.jp` / `ws.api.dmdata.jp` / `ws-tokyo.api.dmdata.jp` などの実ホスト名は禁止。

代わりに、名前解決できない改変文字列を使う:

- 改変URL: `wsdmdatajp`、`customapidmdatajp` など
- 改変エンドポイント: `tokyodmdatajp`、`osakadmdatajp` など
- ドメインが無関係なら `examplecom`、エラーテストには `invalid-endpoint` / `test-endpoint`

```csharp
// 良い例 — 実リクエストが発生しない改変URL
Url = "wss://wsdmdatajp/v2/socket"

// 悪い例 — 本番URL
Url = "wss://ws.api.dmdata.jp/v2/socket"
```

### テストデータの地名

**テストデータに実在の地名を使わない**。震央地名・都道府県・細分区域・市町村・観測点名・地方名のほか、テストデータのファイル名も対象。「テスト県」「サンプル県」「架空県」「ダミー県」に「北部」「テスト地方」「テスト市」などを組み合わせた架空の地名を使う。

- 地域コード・座標は実在の値のままでよい (本体がコードから位置や名前を引くため)
- 次の場合は実在の地名を使ってよい。その理由をコメントに書く
  - 実在の地名の表を引く処理のテスト (例: 地域名をまとめる `EewAreaGroups`)
  - 実際の電文やサンプルであると明記したデータ

## 実装の進め方

### 要件の確認

仕様が不明確なときは推測で進めず、ユーザーと確認してから実装する。特に以下は事前にすり合わせる: UIデザイン・レイアウト、データ入出力形式、既存システムとの接続点、パフォーマンス要件、エラーハンドリング。実装方針はユーザーに提示し、承認を得てからコーディングを開始する。

### 実装ポリシー

- 依頼された範囲・意図されたスコープで実装する。頼まれていない機能追加やリファクタリングは行わない
- 過剰な抽象化レイヤーを作らず、必要最小限の設計で実装する
- DRY 原則に従う。ただし短いコードでは可読性を優先してよい
- 早期リターンを使う場合は不要な `else` を避け、ガード節で可読性を上げる
- 「新規」「追加」「修正」「削除」のような、その場でしか意味を持たない一時的なコメントは残さない (開発中に書いた場合は仕上げ時に削除する)
- TODO は指示がない限り残さない
- 疑問や改善案があれば遠慮なく提案・指摘する

### ルールの追加

他の場面でも役立ちそうな知見が得られたら、CLAUDE.md への追記を提案してプロジェクトルールを継続的に改善する。

## 参考資料

- **Scriban テンプレート**: 編集時は [言語仕様](https://raw.githubusercontent.com/scriban/scriban/refs/heads/master/doc/language.md) と [組み込み関数](https://raw.githubusercontent.com/scriban/scriban/refs/heads/master/doc/builtins.md) を参照する。シンプルで分かりやすい実装を心がける
- **通知テンプレートの設計**: `docs/notification-design-guidelines.md` (実装例: `src/KyoshinEewViewer/Series/*/Templates/*Templates.cs`、テスト: `tests/KyoshinEewViewer.Tests/Templates/`)
