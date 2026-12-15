# Issue #27 追加改修 実装計画 (-2): ショートカットキー表記統一・個別有効化・トレイメニュー簡素化

## 1. 目的とスコープ
GitHub Issue #27（作業ブランチ `issue-27-polish-and-v1-release`）の追加改修として、ユーザーからのフィードバックに基づき以下 3 点を実装する。

1. **「ホットキー」表記の「ショートカットキー」への統一**:
   - 設定画面（カテゴリ名・見出し・説明文）、警告／エラーメッセージ、およびプロジェクトドキュメント上のユーザー向け表記「ホットキー」をすべて「ショートカットキー」へ統一する（既存 `settings.*.json` との後方互換性を保つため、C# 型名・JSON プロパティ名は維持する）。
2. **各ショートカットキーの有効／無効切り替え対応＆初期値の整理**:
   - 設定画面ですべてのショートカットキー（領域指定・アクティブウィンドウ・全画面・前回と同じ領域・遅延キャプチャ・ワークスペース開閉）に有効／無効チェックボックスを設け、個別に有効化・無効化できるようにする。
   - 初期状態（デフォルト）では **「領域指定」と「アクティブウィンドウ」のみ有効** とし、それ以外の 4 項目（全画面・前回と同じ領域・遅延キャプチャ・ワークスペース開閉）はデフォルト無効とする。
   - 無効なショートカットキーはシステム登録・低レベルフック登録・重複チェック・形式エラー検証の対象外とする。
3. **タスクトレイ右クリックメニューのシンプル化**:
   - タスクトレイアイコンの右クリックメニューからショートカットキー表記をすべて削除し、操作項目名のみのシンプルな表示に整理する。

---

## 2. 変更対象ファイルと設計

### 2.1 モデル・検証・登録・通知（`src/NoteShot/`）
1. **`src/NoteShot/Models/HotkeySettings.cs`（編集）**:
   - `RegionEnabled`（既定 `true`）、`ActiveWindowEnabled`（既定 `true`）、`FullScreenEnabled`（既定 `false`）、`LastRegionEnabled`（既定 `false`）、`DelayedCaptureEnabled`（既定 `false`）、`OpenWorkspaceEnabled`（既定 `false`）を追加する。
   - `IsModeEnabled(CaptureMode mode)` を追加し、`Clone()` で全 6 つの `*Enabled` フラグを複製する。
2. **`src/NoteShot/Services/HotkeyConflictDetector.cs`（編集）**:
   - `BuildBindings` で `!settings.IsModeEnabled(mode)` のモードをスキップし、無効なショートカットキーが登録対象・形式エラー・重複競合に含まれないようにする。
3. **`src/NoteShot/Services/SettingsValidator.cs`（編集）**:
   - バリデーションエラーメッセージの「ホットキー」表記を「ショートカットキー」へ統一する。
4. **`src/NoteShot/Services/NotificationMessageBuilder.cs`（編集）**:
   - 起動時・設定保存時の警告メッセージの「ホットキー」表記を「ショートカットキー」へ統一する。

### 2.2 タスクトレイメニューシンプル化（`src/NoteShot/`）
5. **`src/NoteShot/Services/TrayIconService.cs`（編集）**:
   - コンストラクタを引数なしの `public TrayIconService()` へ整理し、`UpdateShortcuts` / `ToShortcutDisplayString` およびショートカット表記の付与を削除する。
6. **`src/NoteShot/App.xaml.cs`（編集）**:
   - `new TrayIconService()` 呼び出しへ変更し、設定保存時の `_trayIconService?.UpdateShortcuts(...)` 呼び出しを削除する。
7. **`src/NoteShot/Services/TrayMenuShortcutFormatter.cs` & `tests/NoteShot.Tests/TrayMenuShortcutFormatterTests.cs`（削除）**:
   - トレイメニューのショートカット表記が不要になったため削除する。

### 2.3 設定画面 ViewModel・UI（`src/NoteShot/`）
8. **`src/NoteShot/ViewModels/SettingsViewModel.cs`（編集）**:
   - 6 つの `[ObservableProperty]`（`_hotkeyRegionEnabled`, `_hotkeyActiveWindowEnabled`, `_hotkeyFullScreenEnabled`, `_hotkeyLastRegionEnabled`, `_hotkeyDelayedCaptureEnabled`, `_hotkeyOpenWorkspaceEnabled`）を追加し、`LoadFromSettings` / `BuildHotkeySettings` で読み書きする。
9. **`src/NoteShot/Views/SettingsWindow.xaml`（編集）**:
   - ナビゲーションボタンおよびセクション見出し・説明文・履歴設定補足文の「ホットキー」を「ショートカットキー」へ変更する。
   - 各ショートカットキー行のラベルを `CheckBox`（`IsChecked` を `Hotkey*Enabled` にバインド）へ変更し、対応するキー入力 `TextBox` および「既定」ボタンに `IsEnabled` をバインドする（`SecondaryButtonStyle` に無効時オパシティトリガーを追加）。

### 2.4 単体テスト・ドキュメント同期
- `tests/NoteShot.Tests/HotkeyConflictDetectorTests.cs`, `HotkeyServiceTests.cs`, `SettingsValidatorTests.cs`, `NotificationMessageBuilderTests.cs`, `SettingsServiceTests.cs`, `SettingsViewModelTests.cs` を新仕様に合わせて更新・拡充する。
- `CHANGELOG.md`（`1.0.0` セクションへ追記、`Directory.Build.props` は `1.0.0` のまま維持）、`README.md`、`docs/basic_design.md`、`docs/PROJECT.md` を同期更新する。

---

## 3. 検証手順
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`（警告 0・エラー 0）
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`（全テスト PASS）
