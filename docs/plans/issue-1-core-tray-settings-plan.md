# Issue #1 実装計画: 単一インスタンス制御・タスクトレイ常駐・ポータブル設定管理

## 1. 目的とスコープ
GitHub Issue #1 に対応し、NoteShot（Phase 1）の基盤となる以下の 3 機能を実装する。

1. **単一インスタンス制御**: 名前付き `Mutex` と名前付きパイプ（`NamedPipeServerStream` / `NamedPipeClientStream`）により多重起動を防止し、2 回目起動時は既存インスタンスへウィンドウ表示を通知して即座に終了する。
2. **タスクトレイ常駐**: `System.Windows.Forms.NotifyIcon` およびコンテキストメニューを実装し、ウィンドウを閉じてもトレイに常駐できるライフサイクルを構築する。
3. **ポータブル設定管理**: EXE 同階層の `settings.json` を安全に読み書きする `AppSettings` モデルと `SettingsService` を実装する。

### アイコン適用方針（Issue #9 / 基本設計書 5.4 との整合）
- Issue #1 起票時の本文には `icon.png` をタスクトレイアイコンへ適用する記述があるが、後続の Issue #9 にて `icon.ico`（埋め込みリソース `Assets\icon.ico`）をタスクトレイ・タスクバー用、`icon.png`（埋め込みリソース `Assets\icon.png`）をウィンドウ・UI 表示用とする方針が `docs/basic_design.md`（5.4 節）および `GEMINI.md`（4.5 項）に確定している。
- そのため、本実装では基本設計書を正本として以下を採用する：
  - **タスクトレイアイコン (`NotifyIcon.Icon`)**: 埋め込みリソース `Assets\icon.ico` を読み込み適用（取得失敗時は安全なフォールバックを実施）。
  - **ウィンドウアイコン (`MainWindow.Icon`)**: 現行の `pack://application:,,,/Assets/icon.png` を維持。

---

## 2. 設計および変更・新規作成対象ファイル

### 2.1 Models（ポータブル設定モデル）
1. `src/NoteShot/Models/ImageSaveFormat.cs`（新規）
   - 保存画像形式を表す列挙型 `ImageSaveFormat`（`Png`, `Jpeg`）。
2. `src/NoteShot/Models/HotkeySettings.cs`（新規）
   - `docs/basic_design.md` 2.2 節に準拠した既定ホットキー設定と `UseLowLevelKeyboardHook`（初期値 `true`）を保持するモデル。
   - 既定値: `Region = "PrintScreen"`, `ActiveWindow = "Alt+PrintScreen"`, `FullScreen = "Shift+PrintScreen"`, `LastRegion = "Ctrl+PrintScreen"`, `DelayedCapture = "Ctrl+Shift+PrintScreen"`。
   - 空文字や `null` を既定値へ補正する `Normalize()` メソッドを備える。
3. `src/NoteShot/Models/AppSettings.cs`（新規）
   - `docs/basic_design.md` に基づく全設定項目と既定値を保持する POCO モデル：
     - `SaveDirectory`（既定 `"Captures"`：相対パス時は EXE 同階層基準で解決）
     - `ImageFormat`（既定 `ImageSaveFormat.Png`）
     - `JpegQuality`（既定 `90`、有効範囲 `1〜100`）
     - `FileNameTemplate`（既定 `"{Date}_{Time}_{Title}"`）
     - `EnableQrAutoRead`（既定 `true`）
     - `CopyImageToClipboard`（既定 `true`）
     - `IncludeMouseCursor`（既定 `false`）
     - `ShowCompletionNotification`（既定 `true`）
     - `PlayShutterSound`（既定 `false`）
     - `DelaySeconds`（既定 `3`、有効範囲 `1〜30`）
     - `StartMinimizedToTray`（既定 `false`）
     - `RunAtStartup`（既定 `false`）
     - `MaxHistoryCount`（`int?`、既定 `null`＝無制限、1 未満は `null` へ補正）
     - `MaxHistoryDays`（`int?`、既定 `null`＝無制限、1 未満は `null` へ補正）
     - `DeleteToRecycleBin`（既定 `true`）
     - `Hotkeys`（`HotkeySettings`）
   - `CreateDefault()` および範囲外値・不正値を安全にクランプ／補正する `Normalize()` メソッドを実装する。

### 2.2 Services（業務・システム統合サービス）
4. `src/NoteShot/Services/SettingsService.cs`（新規）
   - 既定パス: `Path.Combine(AppContext.BaseDirectory, "settings.json")`（テスト容易性のためコンストラクタで任意パス注入可）。
   - `Load()`:
     - ファイル未存在時は `AppSettings.CreateDefault()` を返す。
     - `System.Text.Json`（インデント出力、大文字小文字無視、`JsonStringEnumConverter`、コメント・末尾カンマ許容）でデシリアライズし、`Normalize()` を適用する。
     - JSON 破損・アクセス失敗・`null` 結果時は例外で終了させず、安全に既定値へフォールバックする。
   - `Save(AppSettings settings)`:
     - `Normalize()` 後に親ディレクトリを確認・作成し、同一ディレクトリの一時ファイル（`*.tmp`）へ書き込み後 `File.Move(..., overwrite: true)` でアトミック置換する（書き込み中断による破損防止）。
   - `ResolveSaveDirectory(AppSettings settings)`:
     - `SaveDirectory` が空または相対パスの場合は設定ファイル配置フォルダ（EXE 同階層）を基準に絶対パスへ解決し、絶対パス指定時はそのまま返す。
5. `src/NoteShot/Services/SingleInstanceService.cs`（新規）
   - `IDisposable` を実装。テスト容易性のため Mutex 名・名前付きパイプ名をコンストラクタ注入可能（既定値: `Local\NoteShot_SingleInstance_Mutex`, `NoteShot_SingleInstance_Pipe`）。
   - `TryAcquirePrimaryInstance()`: 名前付き `Mutex` を生成・取得し、プライマリインスタンスか判定する。
   - `StartListening(Action<string> onMessageReceived)`: バックグラウンドループで `NamedPipeServerStream` を待機し、後続インスタンスからのコマンド（例: `"SHOW"`）を受信してコールバックを通知する。
   - `NotifyPrimaryInstance(string command = "SHOW", int timeoutMs = 1500)`: 2 回目以降の起動側が `NamedPipeClientStream` でプライマリへコマンドを送信する（タイムアウトや接続失敗時は例外を飲み込み、安全に終了させる）。
   - `Dispose()`: `CancellationTokenSource` キャンセル、パイプ解放、所有中 `Mutex` の `ReleaseMutex()` および `Dispose()` を確実に実施する。
6. `src/NoteShot/Services/TrayIconService.cs`（新規）
   - `IDisposable` を実装し、`System.Windows.Forms.NotifyIcon` および `ContextMenuStrip` の管理責務を集約する。
   - 埋め込みリソース `Assets\icon.ico` から `System.Drawing.Icon` を生成して適用する（`IDisposable` リソースは確実に保持・破棄）。
   - コンテキストメニュー項目:
     - `ウィンドウを表示`（太字・既定項目。トレイアイコンの左クリックでも同一アクションを実行）
     - 区切り線
     - `終了`（アプリケーションを完全終了）
   - イベント `ShowWindowRequested`、`ExitRequested` を公開し、`Dispose()` 時に `Visible = false`、イベント購読解除、`ContextMenuStrip` / `Icon` / `NotifyIcon` の破棄を徹底する。

### 2.3 アプリケーション・ウィンドウ統合
7. `src/NoteShot/App.xaml`（編集）
   - `StartupUri="MainWindow.xaml"` を削除し、`ShutdownMode="OnExplicitShutdown"` を設定してトレイ常駐に対応する。
8. `src/NoteShot/App.xaml.cs`（編集）
   - `OnStartup` で以下を順に初期化する（各処理は 30〜50 行以内のヘルパーメソッドへ分割）：
     1. `SingleInstanceService` による単一インスタンス確認（2 回目起動時はプライマリへ `"SHOW"` 通知後に `Shutdown(0)`）。
     2. `SettingsService` による `settings.json` 読み込み（未存在時は既定設定で初回生成するか、読み込み・保持を行う。起動時に設定ファイルが存在しない場合は既定値で保存しポータブル構成を明示する）。
     3. `MainWindow` の生成と `TrayIconService` の初期化・イベント購読。
     4. `SingleInstanceService.StartListening` 開始（受信時は WPF `Dispatcher` 経由で `MainWindow.ShowAndActivate()` を呼び出し）。
     5. `AppSettings.StartMinimizedToTray` が `false` の場合は `MainWindow` を表示。
   - `OnExit` で `TrayIconService`・`SingleInstanceService` を確実に `Dispose()` する。
9. `src/NoteShot/MainWindow.xaml.cs`（編集）
   - `AllowClose` プロパティを追加し、`OnClosing` で `AllowClose == false` の場合は `e.Cancel = true` として `Hide()`（トレイへ格納）する。
   - 外部（トレイクリック／2 回目起動通知）から確実に最前面へ復帰させる `ShowAndActivate()` メソッドを追加する。

### 2.4 単体テスト（`tests/NoteShot.Tests`）
10. `tests/NoteShot.Tests/SettingsServiceTests.cs`（新規）
    - ファイル未存在時の既定値返却テスト
    - 保存・再読込のラウンドトリップテスト（全設定項目およびネストされたホットキー設定）
    - 破損 JSON・空ファイル・`null` JSON からの安全な既定値フォールバックテスト
    - 範囲外パラメータ（`JpegQuality`, `DelaySeconds`, `MaxHistoryCount`, `MaxHistoryDays`, 空テンプレート等）の正規化テスト
    - `ResolveSaveDirectory` の相対パス／空文字／絶対パス解決テスト
11. `tests/NoteShot.Tests/SingleInstanceServiceTests.cs`（新規）
    - 初回インスタンスのプライマリ取得成功テスト
    - 同一 Mutex 名での多重起動検知（2 つ目が `false` を返す）テスト
    - 2 つ目のインスタンスから名前付きパイプ経由でコマンドを送信し、プライマリ側で受信できることの確認テスト
    - プライマリ `Dispose` 後の再取得テスト

### 2.5 バージョン・ドキュメント同期（実装完了時に更新）
12. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目を `0.1.1` → `0.2.0`（`0.2.0.0`）へ更新。
13. `CHANGELOG.md`
    - エンドユーザー向けの変更内容を `## [0.2.0] - 2026-12-11` として追記し、最上部に空の `## [Unreleased]` を維持。
14. `docs/PROJECT.md`
    - Phase 1 の「単一インスタンス制御およびタスクトレイ常駐」「ポータブル設定管理」を `[x]` へ更新。

---

## 3. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存スモークテストおよび新規追加テスト（`SettingsServiceTests`, `SingleInstanceServiceTests`）が 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - アプリ起動時にタスクトレイアイコン（`icon.ico`）が表示され、ウィンドウの `×` ボタンで閉じてもトレイに常駐し続けること。
   - トレイアイコンのクリック／右クリックメニュー「ウィンドウを表示」でウィンドウが最前面に復帰し、「終了」で完全終了すること。
   - 多重起動時に 2 つ目のプロセスが即終了し、既存の NoteShot ウィンドウが前面表示されること。
   - EXE 同階層に `settings.json` が生成・保持されること。
