---
name: kevi-test-launch
description: KyoshinEewViewer(KEVi)をテスト起動・動作確認する際、専用configプロファイルを指定して本番サーバー(Dmdata/防災科研等)への無用な負荷を避ける手順。「テスト起動」「動作確認」「アプリを起動して確認したい」「/run でKEViを動かす」等の際に使う。
---

# KEViのテスト起動

## Instructions

KyoshinEewViewer.Desktop（または launcher 経由）をテスト起動するときは、**必ず**専用プロファイルディレクトリを `-c` オプションで指定する。

### プロファイルの準備と起動

プロファイルのテンプレートはこのスキルの `templates/` 配下にあり、実行時はgitignore済みの `<repo>\tmp\` 配下へコピーして使う（KEViが実行中に保存するconfig.json/config.json.bak/Logsがgit差分に出ないようにするため）:

```powershell
# 初回またはリセットしたいとき（テンプレートを config.json という名前でコピーする）
New-Item -ItemType Directory -Force <repo>\tmp\test-profile
Copy-Item <repo>\.claude\skills\kevi-test-launch\templates\test-profile.json <repo>\tmp\test-profile\config.json

# 起動
kevi-launcher.exe -c <repo>\tmp\test-profile
```

launcher はコマンドライン引数をKEVi本体に転送するため、launcher経由でも `-c` はそのまま効く。

プロファイルディレクトリが既に存在する場合はコピー不要（前回の状態を引き継いで起動できる）。クリーンな状態から確認したい場合はディレクトリごと削除してテンプレートからコピーし直す。

### なぜ必要か

本番のconfig.json（AppData配下）にはDmdataのRefreshToken等が入っている。これをそのまま使ってテスト起動すると、起動のたびに以下が走り、防災科研やDmdataのサーバーに無用な負荷をかけてしまう:
- 強震モニタの毎秒画像取得
- Dmdata WebSocket再接続
- 観測点取得
- NTP時刻同期

### 用意されているテンプレート

- **`templates/test-profile.json`**: 汎用のテスト起動用。`SeriesEnable`（kyoshin-monitor/earthquake/tsunami）を全てfalseにし、外部サーバーアクセスを全抑制済み。
- **`templates/test-profile-eq.json`**: earthquakeシリーズのみ有効化した派生版。地震情報レイヤーの描画・ホバー確認用。起動時にJMA XMLフィードの取得が1回走る点が汎用テンプレートと異なる。`<repo>\tmp\test-profile-eq\config.json` へコピーして使う。
- **`templates/test-profile-qzss.json`**: qzss(災危通報)シリーズのみ有効化し、起動時にそのタブを選択する派生版。設定ウィンドウの「デバッグメニュー」にある災危通報 HEX 入力から電文を手動投入して表示確認する用途。`<repo>\tmp\test-profile-qzss\config.json` へコピーして使う。
- **`templates/test-profile-eewclient.json`**: kyoshin-monitorシリーズを有効化しつつ強震モニタ取得(`ReceiveMode=0`)・観測点更新・強震モニタ経由EEWを止め、EEW Client by DMDATA.JP 連携 (`Eew.DmdataEewClient`、ポート58325) だけを有効にした派生版。`scripts/mock_eewclient.py` (要 `pip install websockets`) を `python -X utf8 scripts/mock_eewclient.py 58325` で起動しておくと、接続直後に `start` → `server-status` (no-auth → connecting → open) → 訓練データ 1報 (`Eew.DmdataEewClient.ReceiveTraining` が true の場合のみ処理され、EEW パネルに「訓練」と表示される。テンプレートでは false) → EEW 3報 (同一通番の再配信含む、地点予測付き) を模擬配信する。`<repo>\tmp\test-profile-eewclient\config.json` へコピーして使う。接続状態はメインウィンドウ時刻横の「EEW Client」インジケータとログ (`DmdataEewClientReceiver`) で確認できる。
- **`scripts/open_setting_page.ps1`**: 起動中のKEVi (`-AppPid`) の歯車ボタンを実クリックして設定ウィンドウを開き、`-Category` (例: 強震モニタ) → `-PageName` (例: 外部アプリ連携) の順に NavigationViewItem を UIA で探してクリックし、`-OutDir\settings_page.png` に撮影する。設定ページの表示確認に使う。

各テンプレートには以下を設定済み:
- `SeriesEnable`: 対象シリーズをfalse（デフォルト有効シリーズの無効化）
- `NetworkTime.Enable`: false（TimerServiceがNTP通信せずローカル時刻UTC+9を返す。`TimerService.cs:135` で分岐）
- `Update.Enable`: false（GitHub releaseチェック停止）
- `ShowWizard`: false（初回ウィザードでテストが止まらないように）
- `Logging`: `Enable=true` / `UseCurrentDirectory=true`（`<profile>/Logs` にログが出るので動作検証しやすい）

### 注意点

- `-c` で指定したディレクトリでは、`config.json` のほか、ワークフロー (`workflows.json`)・テーマ (`Themes`/`IntensityThemes`)・ログ (macOS を含む)・観測点のキャッシュも読み書きされる。本番の AppData のワークフローやテーマは読み込まれない。ワークフローを使って確認したい場合は、プロファイルディレクトリに `workflows.json` を置く。
- KEViは終了時にconfigを完全形で保存し直すため、プロファイルディレクトリの `config.json` は起動のたびに上書きされる（ただし指定した値は維持される）。テンプレート側は上書きされないので、恒久的に設定を変えたい場合はテンプレートを編集すること。
- テンプレートのファイル名を `config.json` にしないこと（リポジトリの `.gitignore` が `config.json` をグローバルに無視するため追跡できない）。コピー時にリネームする現在の方式を守る。
- `EnableKyoshinMonitor` はEEW用フラグで、強震モニタのリアルタイム取得停止には `SeriesEnable` の方を使うこと（混同しやすい）。
- **本番インスタンスと通知の登録を共有する (Windows)**: テスト起動した KEVi は、Toast 用のレジストリ登録とクリックの受け口を、同じマシンで動いている本番インスタンスと共有する。登録を削除するのは最後に終了したインスタンスだけで、クリックは通知を出したインスタンスへ転送される。ただし相手がインスタンス間通信 (`Services/InterProcess`) を持たない古いバージョンだと、その終了時に登録が消え、クリックも転送されない。`-p:IntegrationTestBuild=true` のビルドを `--ui-test` などで起動する結合テストでは登録しない。
- **多重起動検知に注意**: 別のKEVi（`KyoshinEewViewer.exe` / `KyoshinEewViewer.Desktop.exe`）が既に稼働していると、Releaseビルドは `FocusExistingInstanceOnDuplicate` により既存インスタンスへIPC送信して**ダイアログもログも出さず静かに自動終了**する（Debugビルドではこの分岐は無効）。「起動したはずなのにプロセスがいない・ログが空」のときはまずこれを疑う。既存インスタンスを止めたくない場合は、exeを別名（例: `KEViSmokeTest.exe`）にコピーして起動すればプロセス名ベースの検知を回避できる。
- Visual Studio から起動した KEVi が動いていると Desktop プロジェクトの `bin\Debug` がロックされ通常のビルドが失敗する。その場合は `dotnet build src\KyoshinEewViewer.Desktop\KyoshinEewViewer.Desktop.csproj -f net11.0-windows10.0.19041.0 -o tmp\smoke-build` のように別の出力先へビルドし、そこの exe を起動する (ユーザーのプロセスは止めない)。
- 新しいシリーズだけを確認したい場合は、既存テンプレートを複製してそのシリーズだけ `SeriesEnable` をtrueにした派生テンプレートを `templates/` に作るとよい（`test-profile-eq.json` が前例）。
