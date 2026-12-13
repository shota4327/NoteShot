# Issue #8 実装計画: 設定画面（保存先・形式・ホットキー編集・QR自動読み取り・スタートアップ登録・保持上限）

## 1. 目的とスコープ
GitHub Issue #8（`[Phase 2] 設定画面（保存先・形式・ホットキー編集・QR自動読み取り・スタートアップ登録・保持上限）`）に対応し、NoteShot の全設定項目を直感的に編集できる日本語 UI の設定画面（`SettingsWindow` / `SettingsViewModel`）と、Windows ログオン時の自動起動（スタートアップ登録）トグルを実装する。

1. **設定画面（`SettingsWindow` / `SettingsViewModel`）の実装**:
   - 保存先フォルダ変更、保存形式（PNG / JPEG）および JPEG 品質（1〜100）、ファイル名テンプレート
   - 各キャプチャモード（領域指定・アクティブウィンドウ・全画面・前回領域・遅延キャプチャ・ワークスペース開閉）のホットキー編集および低レベルキーボードフック設定
   - QRコード自動読み取り ON/OFF、画像クリップボード自動コピー ON/OFF、完了通知 ON/OFF
   - 遅延キャプチャ待機秒数（3秒・5秒・10秒の 3 択）、マウスカーソル含有 ON/OFF、シャッター音 ON/OFF、全画面対象モニター選択、トレイ最小化起動 ON/OFF
   - ワークスペース保持上限（無制限／最大保存件数／最大保存日数）および削除時の挙動（ごみ箱へ移動／完全削除）
2. **Windows スタートアップ自動起動トグル（`StartupRegistrationService`）**:
   - 初期値は OFF。設定画面のトグル ON/OFF 変更を確定した際、`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` への登録・解除を行う。
3. **永続化と即時反映**:
   - 変更内容を `settings.json` へアトミック保存し、アプリを再起動せず即座に動作（ホットキー再登録、ワークスペース保存先・一覧更新、キャプチャ設定、トレイ・スタートアップ状態）へ反映させる。
4. **単体テストの充実**:
   - 設定バリデーション、保存・既定値リセット、ホットキー入力変換、スタートアップ登録ロジックに関する xUnit 単体テストを `tests/NoteShot.Tests` に追加する。

---

## 2. アーキテクチャ方針

### 2.1 設定モデルの複製サポート（`AppSettings` / `HotkeySettings`）
- **`src/NoteShot/Models/AppSettings.cs`（編集）**:
  - `public AppSettings Clone()` を追加し、`Hotkeys.Clone()` および `WorkspaceWindowBounds` を含めて完全複製できるようにする。
- **`src/NoteShot/Models/HotkeySettings.cs`（編集）**:
  - `public HotkeySettings Clone()` を追加する。
- **編集時の安全性確保**:
  - 設定画面の編集中は `App.CurrentSettings` を直接書き換えず、保存確定時のみ新しい `AppSettings` を検証・適用する。
  - 適用時には現在の `CurrentSettings.WorkspaceWindowBounds` を引き継ぎ、設定保存によってワークスペースウィンドウの位置・サイズ記憶が消失しないようにする。

### 2.2 Windows スタートアップ自動起動サービス（`Services/StartupRegistrationService.cs` 新規）
- **`IStartupRegistrationService`**:
  - `bool IsEnabled()`
  - `bool TrySetEnabled(bool enabled, out string? errorMessage)`
- **レジストリアクセス抽象化（`IStartupRegistryStore`）**:
  - レジストリ操作を `IStartupRegistryStore` インターフェースへ分離し、本番実装は `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` の値名 `"NoteShot"` に対して、実行ファイルパス（`Environment.ProcessPath`）をダブルクォートで囲んだコマンド文字列（`FormatRegistryCommand(string executablePath)`）を登録・削除する。
  - 初期値は OFF。レジストリの読み書き失敗時は例外（`UnauthorizedAccessException`, `SecurityException`, `IOException` 等）を捕捉し、日本語のエラーメッセージを返却する。
  - ストア抽象化により、実 Windows レジストリを書き換えることなく単体テストで登録・解除・エラーハンドリングを検証可能にする。

### 2.3 設定バリデーションの分離（`Services/SettingsValidator.cs` 新規）
- 純粋静的クラス `SettingsValidator` と検証結果レコード `SettingsValidationResult` を新設し、各メソッド 30〜50 行以内の責務分離を保ちつつ以下の検証を行う：
  - **保存先フォルダ**: 空文字・空白のみ・パス禁止文字を含む指定をエラーとする（相対パス `Captures` および有効な絶対パスは許可）。
  - **JPEG 品質**: `1`〜`100`（`AppSettings.MinJpegQuality`〜`AppSettings.MaxJpegQuality`）の整数範囲チェック。
  - **ファイル名テンプレート**: 空文字・空白のみをエラーとする。
  - **遅延キャプチャ待機秒数**: `AppSettings.AllowedDelaySeconds`（`3`, `5`, `10`）のいずれかであること。
  - **ワークスペース保持上限**:
    - 「最大保存件数を制限する」ON 時は `1`〜`100000` の整数であること。
    - 「最大保存日数を制限する」ON 時は `1`〜`3650` の整数であること。
    - 両方 OFF の場合は無制限（`null`）として許可する。
  - **ホットキー（全 6 モード）**:
    - `HotkeyParser.TryParse` による構文検証。
    - `HotkeyConflictDetector.DetectConflicts` によるモード間重複チェック（重複時は競合している相手モード名を日本語で明示する）。

### 2.4 ホットキー入力変換と編集中の一時停止（`Services/HotkeyKeyInputConverter.cs` 新規）
- **純粋変換ロジック（`HotkeyKeyInputConverter.TryCreateGesture`）**:
  - WPF の `Key` と `ModifierKeys` の組み合わせから `HotkeyGesture`（および正規化ホットキー文字列）へ変換する。
  - 修飾キー単体（Ctrl / Alt / Shift / Win のみ）の押下は無視する。
  - `Key.System` が渡された場合は `SystemKey` を採用して `Alt + ...` の組み合わせを正しく取得する。
  - WPF で `PrintScreen`（`Key.Snapshot`）が `KeyDown` ではなく `KeyUp` で通知される仕様にも対応できるよう、イベント処理と組み合わせやすい純粋関数として設計する。
- **競合・暴発防止（編集中の一時停止と復帰）**:
  - 設定画面を開いている間は、`App` 側で `HotkeyService.UnregisterAll()` を呼び出してグローバルホットキーおよび低レベルキーボードフック（`WH_KEYBOARD_LL`）を一時停止する。これにより、ホットキー入力欄で `PrintScreen` や既登録ショートカットを押下しても撮影が暴発しない。
  - 設定画面が閉じられた際は、保存確定済みであれば新設定で、キャンセル時は元の設定で即座に `HotkeyService.RegisterFromSettings(...)` を実行し、確実にホットキーを再登録する。

### 2.5 ViewModel（`ViewModels/SettingsViewModel.cs` 新規）
- `CommunityToolkit.Mvvm`（`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`）を用いて、左ナビゲーションのカテゴリ選択状態、全設定項目の編集状態、リアルタイムプレビュー、およびエラー表示を管理する。
- **リアルタイムプレビュー**:
  - **ファイル名プレビュー**: 現在の `FileNameTemplate` と `ImageFormat` に基づき、`CaptureFileNameBuilder.BuildBaseFileName` を使ってサンプル出力名（例: `20261213_143000_NoteShot.png`）を表示する。
  - **保存先パスプレビュー**: 相対パス・絶対パス入力に対して解決済みの絶対パスを表示する。
- **保持上限の表現**:
  - 「最大保存件数を制限する（`LimitHistoryCount` + `MaxHistoryCountText`）」および「最大保存日数を制限する（`LimitHistoryDays` + `MaxHistoryDaysText`）」を個別に ON/OFF でき、両方 OFF 時は「無制限（自動削除しない）」と分かりやすく案内する。
- **公開コマンド**:
  - `SaveCommand`: `SettingsValidator` による検証 → `AppSettings` 構築 → 保存・即時反映コールバック実行 → 成功時にウィンドウクローズ要求イベント発火（失敗時はエラーバナーへ詳細表示）。
  - `CancelCommand`: 編集内容を破棄してウィンドウクローズ要求イベント発火。
  - `ResetToDefaultsCommand`: 編集中の全項目（スタートアップ OFF を含む）を既定値へリセットする（ユーザーが「保存」を押すまで設定ファイル・レジストリは確定変更しない）。
  - `ResetHotkeyCommand(CaptureMode)`: 指定モードのホットキーのみ既定値へ戻す。
  - `BrowseSaveDirectoryCommand`: フォルダ選択要求イベントを通じて `SaveDirectory` を更新する。

### 2.6 View（`Views/SettingsWindow.xaml` / `.xaml.cs` 新規）
- **ビジュアル統一**:
  - `WorkspaceWindow` / `ToastWindow` と統一感のあるダークスレート（`#FF0F172A` / `#FF1E293B`）＋シアンアクセント（`#FF0284C7` / `#FF38BDF8`）を採用した日本語 UI。
  - ウィンドウ仕様: `Width="740"`, `Height="560"`, `MinWidth="660"`, `MinHeight="480"`, `Title="NoteShot 設定"`, `Icon="pack://application:,,,/Assets/icon.png"`。
- **画面構成**:
  - **左サイドナビゲーション（5 カテゴリ）**:
    1. `一般・起動`（Windows スタートアップ登録、トレイ最小化起動、完了通知、シャッター音）
    2. `保存・ファイル`（保存先フォルダ＋参照ボタン＋解決パスプレビュー、保存形式 PNG/JPEG、JPEG 品質スライダー/入力、ファイル名テンプレート＋プレビュー）
    3. `キャプチャ`（全画面対象モニター、遅延キャプチャ待機秒数 3/5/10 秒、マウスカーソル含有、QRコード自動読み取り、画像クリップボード自動コピー）
    4. `ホットキー`（6 モードそれぞれのキー捕捉入力ボックス＋個別「既定に戻す」ボタン、低レベルキーボードフック使用 ON/OFF）
    5. `履歴管理`（最大保存件数・最大保存日数の制限設定、削除時の挙動「ごみ箱へ移動／完全削除」）
  - **右側スクロール可能設定パネル**: 選択中カテゴリの設定カード群を表示。
  - **下部固定アクションバー**: 左側に「既定値に戻す」、右側に「キャンセル」「保存」、上部に検証エラー／登録警告バナーを配置。
- **操作性の実装詳細**:
  - フォルダ選択には .NET 10 WPF 標準の `Microsoft.Win32.OpenFolderDialog` を使用。
  - ホットキー入力欄はフォーカス時に `PreviewKeyDown` / `PreviewKeyUp` でキー組み合わせを自動入力する。`Esc` キー押下時はウィンドウを閉じずに編集キャンセル／フォーカス解除を行う。

### 2.7 アプリ統合と即時反映（`TrayIconService.cs`, `App.xaml.cs` 編集）
- **`src/NoteShot/Services/TrayIconService.cs`（編集）**:
  - タスクトレイコンテキストメニューに「設定...」項目と `OpenSettingsRequested` イベントを追加し、`Dispose()` 時にイベント購読解除・リソース解放を徹底する（ワークスペースウィンドウのミニマル 3 ボタン構成は変更しない）。
- **`src/NoteShot/App.xaml.cs`（編集）**:
  - `IStartupRegistrationService`（`StartupRegistrationService`）を初期化する。
  - `ShowSettingsWindow()`:
    - 既に `_settingsWindow` が開いている場合はアクティブ化して前面表示する（多重表示防止）。
    - 新規表示時は `_hotkeyService?.UnregisterAll()` でホットキー・低レベルフックを一時停止し、`CurrentSettings` と実レジストリのスタートアップ状態（`IsEnabled()`）を読み込んだ上で `SettingsWindow` を表示する。
  - `ApplyUpdatedSettings(AppSettings updated)`:
    1. `updated.WorkspaceWindowBounds = CurrentSettings.WorkspaceWindowBounds;` でウィンドウ位置記憶を引き継ぐ。
    2. `_startupRegistrationService.TrySetEnabled(updated.RunAtStartup, out string? startupError)` でスタートアップ登録／解除を実施（失敗時はエラー返却して保存中断）。
    3. `_settingsService.Save(updated)` で `settings.json` へアトミック保存（失敗時はエラー返却し、スタートアップ状態変更も元へロールバックを試みる）。
    4. `CurrentSettings = updated;` へ差し替え、即座に後続の撮影・保存設定へ反映する。
    5. `_hotkeyService?.RegisterFromSettings(updated.Hotkeys)` を即座に再登録し、Win32 競合や登録失敗があれば警告情報を返す／通知する。
    6. `_workspaceViewModel?.Refresh()` を実行し、保存先フォルダ変更等をワークスペース一覧へ即座に反映する。
  - `OnSettingsWindowClosed`:
    - キャンセル等で保存せず閉じた場合でも確実に `_hotkeyService?.RegisterFromSettings(CurrentSettings.Hotkeys)` を呼び出してホットキーを復帰させ、`_settingsWindow = null` にクリアする。
  - `OnExit`:
    - 開いている `_settingsWindow` の安全クローズおよび `TrayIconService.OpenSettingsRequested` のイベント購読解除を実施する。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Models（`src/NoteShot/Models/`）
1. `src/NoteShot/Models/AppSettings.cs`（編集）: `Clone()` メソッド追加。
2. `src/NoteShot/Models/HotkeySettings.cs`（編集）: `Clone()` メソッド追加。

### 3.2 Services（`src/NoteShot/Services/`）
3. `src/NoteShot/Services/StartupRegistrationService.cs`（新規）: `IStartupRegistrationService`, `IStartupRegistryStore`, レジストリ登録／解除・コマンド整形ロジック。
4. `src/NoteShot/Services/SettingsValidator.cs`（新規）: 全設定項目の入力・範囲・テンプレート・保持上限・ホットキー構文／競合バリデーション。
5. `src/NoteShot/Services/HotkeyKeyInputConverter.cs`（新規）: WPF `Key` + `ModifierKeys` から `HotkeyGesture` への変換純粋ロジック。
6. `src/NoteShot/Services/TrayIconService.cs`（編集）: 「設定...」メニュー項目および `OpenSettingsRequested` イベント追加。

### 3.3 ViewModels & Views（`src/NoteShot/ViewModels/`, `src/NoteShot/Views/`）
7. `src/NoteShot/ViewModels/SettingsViewModel.cs`（新規）: 設定画面 ViewModel、カテゴリ管理、プレビュー、バリデーション、保存・キャンセル・既定値リセット。
8. `src/NoteShot/Views/SettingsWindow.xaml`（新規）: 5 カテゴリ構成の日本語設定ウィンドウ UI。
9. `src/NoteShot/Views/SettingsWindow.xaml.cs`（新規）: `OpenFolderDialog` 連携、ホットキー入力捕捉、ウィンドウクローズ制御。

### 3.4 エントリポイント（`src/NoteShot/`）
10. `src/NoteShot/App.xaml.cs`（編集）: 設定画面の単一表示、開表示中のホットキー一時停止／復帰、設定保存・即時反映・スタートアップ同期。

### 3.5 単体テスト（`tests/NoteShot.Tests/`）
11. `tests/NoteShot.Tests/StartupRegistrationServiceTests.cs`（新規）: レジストリ登録／解除／状態確認／パス引用符整形／例外ハンドリングの検証。
12. `tests/NoteShot.Tests/SettingsValidatorTests.cs`（新規）: 保存先・JPEG品質・テンプレート・遅延秒数・保持上限・ホットキー構文／重複の正常系・境界値・異常系の検証。
13. `tests/NoteShot.Tests/HotkeyKeyInputConverterTests.cs`（新規）: 修飾キー単体無視、`PrintScreen` / `Alt+PrintScreen` / `Ctrl+Alt+H` / `Key.System` 等の変換検証。
14. `tests/NoteShot.Tests/SettingsViewModelTests.cs`（新規）: 初期値ロード、バリデーション失敗時の保存抑止、正常保存とコールバック検証、既定値リセット、個別ホットキーリセット、ファイル名・解決パスプレビュー更新の検証。

### 3.6 ドキュメント・バージョン管理（実装完了時に同期更新）
15. `docs/PROJECT.md`（編集）: Phase 2「設定画面」を `[x]` に更新。
16. `docs/basic_design.md`（編集）: 設定画面の構成・即時反映・スタートアップ登録仕様を同期。
17. `README.md`（編集）: 設定画面・スタートアップ登録に関する記載を同期。
18. `Directory.Build.props`（編集）: `0.8.0` → `0.9.0`（4 項目すべて同期更新）。
19. `CHANGELOG.md`（編集）: エンドユーザー向け記述で `## [0.9.0]` を確定し、最上部に空の `## [Unreleased]` を配置。
20. `docs/plans/issue-8-settings-window-walkthrough.md`（新規）: 実装・検証完了後に記録。

---

## 4. 検証計画・完了条件
1. `dotnet test NoteShot.sln` が全単体テスト 100% PASS すること（既存テスト＋新規テスト）。
2. `dotnet build NoteShot.sln` が警告 0・エラー 0 で成功すること。
3. 実動作上の品質確認観点:
   - トレイ右クリックメニュー「設定...」から設定画面が開き、既定表示中に再選択しても二重起動せず前面表示されること。
   - 設定画面での変更内容が `settings.json` へ永続化され、再起動なしで保存先・保存形式・ホットキー・QR自動読み取り・通知・遅延秒数・カーソル含有・シャッター音・保持上限へ即座に反映されること。
   - ホットキー入力欄でのキー入力中に既存グローバルホットキー（`PrintScreen` 等）が誤作動せず、設定画面を閉じた後に新設定（またはキャンセル時は元設定）で再登録されること。
   - スタートアップ登録の ON/OFF トグルが `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` へ正しく登録・解除されること。
   - 「既定値に戻す」「キャンセル」が期待通り動作し、入力不正時やホットキー重複時は分かりやすい日本語エラーが表示されて保存が抑止されること。
