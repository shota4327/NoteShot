# Issue #24 実装計画: 起動時ホットキー競合・撮影エラーのユーザー通知とトレイメニュー拡充

## 1. 目的とスコープ
GitHub Issue #24 に対応し、起動時のホットキー競合および撮影・保存失敗がサイレントに終了する課題を解消するとともに、タスクトレイメニューから全撮影モードへ素早くアクセスでき、現在のショートカット表記をひと目で確認・追従できるようにする。

- 起動時の `InitializeHotkeys()` で他アプリとの競合・フック登録失敗・設定重複等によりホットキー登録に失敗した場合、警告トースト通知を表示し、通知上の「設定を開く」ボタンから設定画面（ホットキーカテゴリ）へ直接誘導できるようにする。
- `App.ExecuteCaptureSafelyAsync` で撮影・保存に失敗した場合（保存先アクセス権限エラー、ディスク容量不足、パス不正、画面取得失敗等）にサイレント終了せず、原因を分かりやすく要約したエラートースト通知を表示する（保存関連エラー時は「設定を開く」ボタンから保存設定へ誘導）。
- `TrayIconService` のコンテキストメニューに「アクティブウィンドウを撮影」「全画面を撮影」を追加し、全キャプチャモードをトレイメニューから実行可能にする。
- トレイメニュー各項目に現在設定されているショートカットキー表記（`ShortcutKeyDisplayString`）を表示し、設定変更時にも動的に最新化する。
- 上記に関する単体テスト（`tests/NoteShot.Tests`）および関連ドキュメント（`docs/basic_design.md`, `README.md`, `docs/PROJECT.md`）を更新する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Models/AlertNotification.cs`（新規作成）
- **警告・エラー通知用モデル**:
  - `public enum AlertSeverity { Warning, Error }` を定義する。
  - `public sealed record AlertNotification(AlertSeverity Severity, string Title, string Message, string? ActionLabel = null, Action? ActionCallback = null, int? AutoCloseSeconds = null)` を定義する。
  - トースト表示に必要な重要度・タイトル・本文・任意アクションボタン（ラベル＋コールバック）・自動クローズ秒数オーバーライドを単一の不変モデルで表現する。

### 2.2 `src/NoteShot/Services/NotificationMessageBuilder.cs`（新規作成）
- **通知メッセージ構築の純粋ロジック（Win32/WPF 非依存で xUnit テスト可能）**:
  - `AlertNotification? BuildStartupHotkeyWarning(HotkeyRegistrationSummary? summary, Action? openSettingsAction = null)`:
    - `summary is null || !summary.HasIssues` の場合は `null` を返す。
    - `summary.Failures`（フォールバックとして `summary.Conflicts`）から失敗モード名（`SettingsValidator.GetCaptureModeDisplayName`）とキー表記を簡潔に整形し、他アプリとの競合や設定重複がある旨を案内する `AlertSeverity.Warning` 通知を生成する。
    - `openSettingsAction` が指定されている場合は `ActionLabel = "設定を開く"` を付与する。
  - `string? BuildSettingsHotkeyWarningMessage(HotkeyRegistrationSummary? summary)`:
    - 設定保存時のダイアログ向け警告文言（従来の `App.BuildHotkeyWarningMessage` 相当）を本クラスへ集約し、重複ロジックを排除する。
  - `AlertNotification BuildCaptureFailureAlert(CaptureMode mode, Exception exception, Action? openSaveSettingsAction = null)`:
    - 例外種別に応じてエンドユーザー向けの簡潔なエラーメッセージを生成する（改行除去・長文トリミング対応）:
      - `UnauthorizedAccessException`: 保存先フォルダへの書き込み権限不足（保存設定へ誘導）
      - `DirectoryNotFoundException`: 保存先フォルダが見つからない（保存設定へ誘導）
      - `PathTooLongException`: 保存先パスまたはファイル名が長すぎる（保存設定へ誘導）
      - `IOException`（`HResult` が `0x80070070` / `0x80070027` の場合）: ディスク空き容量不足（保存設定へ誘導）
      - その他 `IOException`: ファイル保存時の I/O エラー＋要約メッセージ（保存設定へ誘導）
      - `ArgumentException` / `NotSupportedException`: 保存先パスや設定形式の不正（保存設定へ誘導）
      - その他（`Win32Exception` / `InvalidOperationException` 等）: 撮影処理エラー＋要約メッセージ

### 2.3 `src/NoteShot/Services/TrayMenuShortcutFormatter.cs`（新規作成）
- **トレイメニュー用ショートカット表記整形の純粋ロジック**:
  - `string FormatShortcutDisplay(string? rawExpression)`:
    - `HotkeyParser.TryParse` に成功した場合は `HotkeyParser.Format` により正規化表記（例: `Ctrl+Shift+PrintScreen`）を返す。
    - 空白のみ・`null` の場合は空文字、構文不正時はトリム済み生文字列をフォールバック返却する。
  - `IReadOnlyDictionary<CaptureMode, string> BuildShortcutDisplayMap(HotkeySettings? hotkeys)`:
    - 6 つの `CaptureMode`（`Region`, `ActiveWindow`, `FullScreen`, `LastRegion`, `DelayedCapture`, `OpenWorkspace`）すべての正規化ショートカット表記マップを返す。
  - `string FormatDelayedMenuText(string? shortcutDisplay)`:
    - WinForms の `ToolStripMenuItem` は子メニュー（`DropDownItems`）を持つ親項目上で `ShortcutKeyDisplayString` の描画を仕様上省略するため、親メニューの `Text` にも表記を含められるよう `"遅延キャプチャ (Ctrl+Shift+PrintScreen)"` 形式（未設定時は `"遅延キャプチャ"`）を生成する。

### 2.4 `src/NoteShot/ViewModels/ToastViewModel.cs`（編集）
- **警告・エラー通知表示および汎用アクションボタン対応**:
  - 既存のキャプチャ完了用コンストラクタ `ToastViewModel(CaptureResult, IClipboardService, IExternalLauncherService)` のシグネチャと挙動は完全維持する。
  - `public const int AlertAutoCloseSeconds = 8;` を追加し、警告・エラー通知をユーザーが十分確認してボタンを押せる表示時間とする（マウスホバー中の一時停止は既存 `ToastWindow` の仕組みをそのまま活用）。
  - 新規コンストラクタ `public ToastViewModel(AlertNotification alert)` を追加する。
  - 追加プロパティ・コマンド:
    - `Thumbnail` を `BitmapSource?` 化し、`HasThumbnail` を追加する。
    - `IsAlert`, `IsWarning`, `IsError`, `AlertMessage`, `HasAlertMessage`, `HasSubtitle`, `ActionLabel`, `CanExecuteCustomAction`, `HasActionButtons` を追加する。
    - `CustomActionCommand` を追加し、実行時に `ActionCallback` を呼び出した後に `RequestClose()` を発火する。

### 2.5 `src/NoteShot/Views/ToastWindow.xaml`（編集）
- **警告・エラーモードの視認性向上とレイアウト統一**:
  - 外側カード `Border` の枠線色を `IsWarning` 時はアンバー系（`#99F59E0B`）、`IsError` 時はレッド系（`#99F87171`）へ切り替えるスタイル トリガーを追加する。
  - 左列を `Width="Auto"` とし、`HasThumbnail` が `true` のときは従来のサムネイル枠（`Margin="0,0,10,0"`）、`IsAlert` が `true` のときはコンパクトな警告／エラーアイコンバッジ（`36 × 36 DIP`）を表示する。
  - ヘッダーのステータスドット（`Ellipse`）に `IsWarning`（`#FFF59E0B`）および `IsError`（`#FFEF4444`）の `DataTrigger` を追加する。
  - `AlertMessage` 用の折り返し対応 `TextBlock`（`HasAlertMessage` で表示制御）を追加し、`Subtitle` は `HasSubtitle` で表示制御する。
  - アクションボタン行に `CustomActionCommand` / `ActionLabel` をバインドしたプライマリボタン（`CanExecuteCustomAction` で表示制御）を追加し、ボタンが 0 個のときは `StackPanel` 自体を `HasActionButtons` で非表示にする。

### 2.6 `src/NoteShot/Services/ToastNotificationService.cs`（編集）
- **`INotificationService` および実装の拡張**:
  - `INotificationService` に `void ShowAlert(AlertNotification notification);` を追加する。
  - `ToastNotificationService.ShowAlert` を実装し、`ShowCaptureCompleted` と同様に UI スレッド（`Dispatcher`）へのマーシャリングおよび破棄済みガードを行った上で、共通のプライベートメソッド `ShowToastWindow(ToastViewModel viewModel)` 経由で `ToastWindow` を表示する。

### 2.7 `src/NoteShot/Services/TrayIconService.cs`（編集）
- **撮影メニュー項目の拡充とショートカット表記の動的更新**:
  - 新規イベントを追加する:
    - `public event EventHandler? CaptureFullScreenRequested;`
    - `public event EventHandler? CaptureActiveWindowRequested;`
  - 新規メニュー項目を追加し、メニュー順を以下へ整理する:
    1. `領域を選択して撮影`（`Region`）
    2. `アクティブウィンドウを撮影`（`ActiveWindow`）
    3. `全画面を撮影`（`FullScreen`）
    4. `前回と同じ領域を再撮影`（`LastRegion`）
    5. `遅延キャプチャ`（`DelayedCapture`、サブメニュー: 3秒 / 5秒 / 10秒後にキャプチャ）
    6. 区切り線
    7. `ワークスペースを表示`（太字、`OpenWorkspace`）
    8. `設定...`
    9. 区切り線
    10. `終了`
  - コンストラクタに `HotkeySettings? initialHotkeys = null, int initialDelaySeconds = AppSettings.DefaultDelaySeconds` を追加し、初期化時点で `UpdateShortcuts(...)` を呼び出す。
  - `public void UpdateShortcuts(HotkeySettings hotkeys, int delaySeconds = AppSettings.DefaultDelaySeconds)` を追加する:
    - `TrayMenuShortcutFormatter.BuildShortcutDisplayMap(hotkeys)` の結果を各リーフ項目の `ShortcutKeyDisplayString` へ反映する。
    - 遅延キャプチャは親項目の `ShortcutKeyDisplayString` および `Text`（`遅延キャプチャ (キー)`）を更新しつつ、現在の `delaySeconds` に一致するサブメニュー項目にも `ShortcutKeyDisplayString` を設定してホットキー実行時の待機秒数を視認できるようにする。
  - `Dispose()` で新規メニュー項目の `Click` イベント購読解除を漏れなく実施し、コンストラクタ内のメニュー構築をヘルパーメソッドへ分割してメソッド行数制限（30〜50 行目安）を遵守する。

### 2.8 `src/NoteShot/Views/SettingsWindow.xaml.cs` & `src/NoteShot/App.xaml.cs`（編集）
- **`SettingsWindow.xaml.cs`**:
  - `public void SelectCategory(SettingsCategory category)` を追加し、既に設定ウィンドウが開いている場合でも指定カテゴリ（`Hotkeys` / `Save`）へ切り替えられるようにする。
- **`App.xaml.cs`**:
  - `InitializeMainWindowAndTray()`:
    - `new TrayIconService(CurrentSettings.Hotkeys, CurrentSettings.DelaySeconds)` で初期ショートカット表記を反映して生成する。
    - `CaptureFullScreenRequested` / `CaptureActiveWindowRequested` を購読し、`OnExit()` で購読解除する。
  - `InitializeHotkeys()`:
    - `RegisterFromSettings` の結果サマリを受け取り、問題がある場合は `NotificationMessageBuilder.BuildStartupHotkeyWarning(...)` で警告通知を生成し、`Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ...)` で `_notificationService?.ShowAlert(alert)` を表示する（ボタンから `ShowSettingsWindow(SettingsCategory.Hotkeys)` を開く）。
  - `ExecuteCaptureSafelyAsync(CaptureMode mode)`:
    - `OperationCanceledException` は正常キャンセルとして静かに終了する。
    - それ以外の例外捕捉時はログ出力に加えて `NotificationMessageBuilder.BuildCaptureFailureAlert(mode, ex, ...)` でエラー通知を生成し、`_notificationService?.ShowAlert(alert)` を呼び出す（`ShowCompletionNotification` が OFF でもエラー通知は必ず表示する）。
  - トレイからの撮影実行ハンドラー:
    - `OnCaptureFullScreenRequested` / `OnCaptureActiveWindowRequested` を追加する。
    - 全画面およびアクティブウィンドウ撮影時は、WinForms コンテキストメニューの閉じアニメーションが写り込まないよう `DispatcherPriority.Background` 経由で短い待機（150ms）後に `ExecuteCaptureSafelyAsync` を実行する。
  - `ShowSettingsWindow(SettingsCategory? initialCategory = null)`:
    - 初期カテゴリ指定時は新規生成した `SettingsViewModel` または既存 `_settingsWindow` の選択カテゴリを即座に切り替える。
  - `ApplyUpdatedSettings(AppSettings updated)`:
    - 設定保存・ホットキー再登録完了後に `_trayIconService?.UpdateShortcuts(updated.Hotkeys, updated.DelaySeconds)` を呼び出し、トレイメニューのショートカット表記を即座に最新化する。
    - ホットキー警告文言の構築を `NotificationMessageBuilder.BuildSettingsHotkeyWarningMessage` へ委譲する。

### 2.9 ドキュメント更新（実装完了時に同期）
- `docs/basic_design.md`: 2.3 節（通知仕様：起動時ホットキー競合警告・撮影／保存エラー通知）、5.1 節（ホットキー競合時の通知と設定画面誘導）、5.3 節（タスクトレイメニューの全撮影モードおよびショートカット動的表示）を更新する。
- `README.md`: タスクトレイからの全モード撮影・ショートカット表示およびエラー／競合通知について簡潔に追記する。
- `docs/PROJECT.md`: Phase 1 / Phase 2 の常駐・トレイ・通知項目の説明を最新化する。

### 2.10 単体テスト（`tests/NoteShot.Tests/`）
- **`tests/NoteShot.Tests/NotificationMessageBuilderTests.cs`（新規作成）**:
  - 起動時ホットキー警告: `null` / 問題なし時は `null`、単一失敗・複数失敗（競合・フック失敗・不正構文・重複）・`Conflicts` のみのフォールバック整形、アクションラベル設定を検証する。
  - 撮影・保存失敗エラー: `UnauthorizedAccessException`、`DirectoryNotFoundException`、`PathTooLongException`、ディスク不足 `IOException`（`0x80070070` / `0x80070027`）、一般 `IOException`、`ArgumentException`、`Win32Exception`、改行・長文メッセージの整形を検証する。
- **`tests/NoteShot.Tests/TrayMenuShortcutFormatterTests.cs`（新規作成）**:
  - 既定設定の 6 モード全マッピング、別名・小文字・空白混じり表記の正規化、空文字・不正文字列のフォールバック、`FormatDelayedMenuText` の整形結果を検証する。
- **`tests/NoteShot.Tests/ToastViewModelTests.cs`（編集）**:
  - `AlertNotification`（`Warning` / `Error`、アクション有無、自動クローズ秒数既定値 8 秒およびカスタム秒数）による ViewModel 状態と、`CustomActionCommand` 実行時のコールバック呼び出し・`CloseRequested` 発火を検証する。
- **`tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（編集）**:
  - `FakeNotificationService` に `ShowAlert(AlertNotification notification)` を実装する。

---

## 3. 検証計画
1. `dotnet build NoteShot.sln --no-restore`（必要に応じて初回のみ `dotnet restore NoteShot.sln`）:
   - 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build`:
   - 既存テストおよび新規追加テストがすべて 100% PASS すること。

---

## 4. バージョン・CHANGELOG 更新方針（PR 準備時）
- 起動時ホットキー競合警告通知・撮影／保存エラー通知の追加およびトレイメニューの機能拡充（全画面・アクティブウィンドウ追加、ショートカット表記の動的表示）を含むため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.11.0` → `0.12.0`（`0.12.0.0`）へマイナーインクリメントする。
- `CHANGELOG.md` にはエンドユーザー向けの分かりやすい文言で `## [0.12.0] - YYYY-MM-DD` セクションを追加し、最上部に空の `## [Unreleased]` を配置する（内部クラス名やファイル名等の開発者向け詳細は記載しない）。
