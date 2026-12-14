# Issue #23 実装計画: ワークスペースのキーボードナビゲーション・操作フィードバック・自動クローズ制御

## 1. 目的とスコープ
GitHub Issue #23 に対応し、ワークスペース履歴ウィンドウをキーボードだけでも快適に操作できるようにするとともに、コピー完了・リネーム失敗時の分かりやすい視覚フィードバックおよび自動フェードクローズの柔軟な制御を追加する。

- ワークスペース一覧で矢印キー（`←` / `→` / `↑` / `↓`）によるサムネイル選択移動および自動スクロール（`BringIntoView` / 仮想化パネル対応）を実装する。
- `Ctrl+C` およびコンテキストメニューによるコピー完了時（および失敗時）に、フレームレスパネルのミニマルな外観を損なわない控えめなフローティング視覚フィードバックを表示する。
- `WorkspaceViewModel.CommitRename` で失敗時に `WorkspaceRenameResult.ErrorMessage` を破棄せず、視覚的なエラー通知としてユーザーへ表示する。
- ワークスペース上でキーボード操作を行った際にも自動フェードクローズタイマーをリセットし、フェード途中の場合は即座に不透明へ復帰して操作中に意図せず閉じる挙動を防ぐ。
- 自動フェードクローズの永続 ON/OFF 設定（`AppSettings` / 設定画面「履歴管理」カテゴリ）と、自動クローズ有効時に一時停止できるワークスペース上のピン留め切替（`Ctrl+P` / 右上コンパクトピンボタン）を追加する。
- 上記に関する単体テスト（`tests/NoteShot.Tests`）および関連ドキュメント（`docs/basic_design.md`, `README.md`, `docs/PROJECT.md`）を更新する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Services/WorkspaceGridNavigator.cs`（新規作成）
- **矢印キーによるグリッド選択移動と行インデックス解決の純粋ロジック**:
  - `WorkspaceNavigationDirection` 列挙型（`Left`, `Right`, `Up`, `Down`）を定義する。
  - `WorkspaceItemViewModel? FindNextSelection(IReadOnlyList<WorkspaceDisplayRow> rows, WorkspaceItemViewModel? currentSelection, WorkspaceNavigationDirection direction)`:
    - `DisplayRows` から `WorkspaceThumbnailRow` のみを表示順に走査し、日付グループ見出し行（`WorkspaceGroupHeaderRow`）をまたいで自然に移動する。
    - 履歴が 0 件の場合は `null` を返す。
    - 未選択（または現在選択が一覧に存在しない）場合は、いずれの矢印キーでも先頭アイテム（最初のサムネイル行の先頭列）を返す。
    - `Right`: 同一行の右隣へ移動。行末の場合は次サムネイル行の先頭（次日付グループ含む）へ折り返す。末尾では末尾に留まる。
    - `Left`: 同一行の左隣へ移動。行頭の場合は前サムネイル行の末尾（前日付グループ含む）へ折り返す。先頭では先頭に留まる。
    - `Down`: 次サムネイル行の同一列へ移動（次行の列数が少ない場合は末尾列へクランプ）。最終行では現在位置に留まる。
    - `Up`: 前サムネイル行の同一列へ移動（前行の列数が少ない場合は末尾列へクランプ）。先頭行では現在位置に留まる。
  - `int FindDisplayRowIndex(IReadOnlyList<WorkspaceDisplayRow> rows, WorkspaceItemViewModel? item)`:
    - 指定アイテムが属する `DisplayRows` 上の行インデックスを返す（見つからない場合は `-1`）。

### 2.2 `src/NoteShot/Models/WorkspaceFeedback.cs`（新規作成）
- **ワークスペース内の一時フィードバック通知モデル**:
  - `WorkspaceFeedbackSeverity` 列挙型（`None`, `Success`, `Error`）。
  - `WorkspaceFeedbackMessage(string Message, WorkspaceFeedbackSeverity Severity)` レコード。

### 2.3 `src/NoteShot/Services/WorkspaceAutoHidePolicy.cs`（編集）
- **自動クローズ有効フラグ・ピン留め状態の一時停止判定統合**:
  - `ShouldPause` にオプショナル引数 `bool isAutoHideEnabled = true, bool isPinned = false` を追加する（既存呼び出しとの互換性を維持）。
  - `!isAutoHideEnabled || isPinned || isMouseOver || isContextMenuOpen || isRenaming || isDragging` の場合に `true` を返す。

### 2.4 `src/NoteShot/Models/AppSettings.cs`（編集）
- **自動フェードクローズ設定プロパティ追加**:
  - `public bool EnableWorkspaceAutoHide { get; set; } = true;` を追加する（既定値 `true` で既存 `settings.json` との後方互換性を維持）。
  - `Clone()` で `EnableWorkspaceAutoHide` を複製する。

### 2.5 `src/NoteShot/ViewModels/WorkspaceViewModel.cs`（編集）
- **キーボード選択移動コマンド・メソッド**:
  - `public WorkspaceItemViewModel? MoveSelection(WorkspaceNavigationDirection direction)`:
    - `WorkspaceGridNavigator.FindNextSelection(DisplayRows, SelectedItem, direction)` で次選択を算出し、`SelectedItem` を更新して結果を返す。
  - `public int FindDisplayRowIndex(WorkspaceItemViewModel? item)`:
    - `WorkspaceGridNavigator.FindDisplayRowIndex(DisplayRows, item)` へ委譲する。
- **操作フィードバック通知状態**:
  - `[ObservableProperty] private string? _feedbackMessage;`
  - `[ObservableProperty] private WorkspaceFeedbackSeverity _feedbackSeverity = WorkspaceFeedbackSeverity.None;`
  - 算出プロパティ: `HasFeedback`, `IsSuccessFeedback`, `IsErrorFeedback`。
  - イベント: `public event EventHandler<WorkspaceFeedbackMessage>? FeedbackRaised;`（同一文言の連続コピー時でも View 側タイマーを確実にリセットするため）。
  - `public void ClearFeedback()` を追加。
  - `CopyImage`: `_clipboardService.TrySetImageFile(...)` の成否に応じ、成功時は `"クリップボードにコピーしました"`（`Success`）、失敗時は `"クリップボードへのコピーに失敗しました。"`（`Error`）を通知する（`Ctrl+C` とコンテキストメニューの双方で共通動作）。
  - `CommitRename`: 失敗時（`!result.Succeeded || result.RenamedItem is null`）に `item.EditingName = item.Item.DisplayName;` へ復元した上で、`result.ErrorMessage`（空の場合は `"ファイル名を変更できませんでした。"`）を `Error` フィードバックとして通知する。成功時は既存のエラー表示をクリアする。
- **自動クローズ設定同期＆ピン留め制御**:
  - `[ObservableProperty] private bool _isPinned;`
  - `[ObservableProperty] private bool _isAutoHideEnabled = true;`（初期化時および `SyncAutoHideSetting()` で `_settingsAccessor().EnableWorkspaceAutoHide` を同期）。
  - `PinToolTipText` 算出プロパティ（`"ピン留め中: 自動クローズ一時停止中 (Ctrl+P)"` / `"ピン留め: 自動クローズを一時停止 (Ctrl+P)"`）。
  - `[RelayCommand] public void TogglePin()`: 自動クローズ設定が有効な場合に `IsPinned` を反転し、`"ピン留めしました（自動クローズ一時停止）"` または `"ピン留めを解除しました"` を通知する。
  - `public void ResetPin()`: ウィンドウを閉じた際に一時ピン留め状態を解除する。

### 2.6 `src/NoteShot/Views/WorkspaceVirtualizingStackPanel.cs`（新規作成）
- **仮想化リストの任意行スクロール対応パネル**:
  - `VirtualizingStackPanel` を継承し、`protected internal BringIndexIntoView(int index)` を呼び出す最小限のメソッド `public void ScrollIndexIntoView(int index)` を公開する。
  - これにより、まだビジュアルコンテナが生成されていない遠方の行へ矢印キーで移動した際も安全に実体化＆スクロールできる。

### 2.7 `src/NoteShot/Views/WorkspaceWindow.xaml`（編集）
- **仮想化パネル差し替え**:
  - `RowsItemsControl` の `ItemsPanelTemplate` を `<views:WorkspaceVirtualizingStackPanel />` に差し替える。
- **控えめなフローティング視覚フィードバックバナー**:
  - サムネイル一覧領域（`Grid.Row="0"`）の下部中央に、レイアウトを押し出さず操作を妨げない `IsHitTestVisible="False"` の角丸ピル型バナー（`x:Name="FeedbackBanner"`）をオーバーレイ配置する。
  - `HasFeedback` に応じて表示し、`IsErrorFeedback` 時は赤系（`#F0450A0A` / 枠 `#CCF87171` / 文字 `#FFFECACA`）、`IsSuccessFeedback` 時はダークスレート＋スカイブルー／エメラルド系アクセントで控えめに表示する。
- **右上コンパクトピン留めトグルボタン**:
  - サムネイル一覧領域（`Grid.Row="0"`）の右上に、`Focusable="False"` の小さなピンアイコン `ToggleButton`（`28 × 28 DIP`、スクロールバーと干渉しない余白配置、`IsAutoHideEnabled` が `true` のときのみ表示）を配置し、`IsChecked="{Binding IsPinned, Mode=OneWay}"` と `Command="{Binding TogglePinCommand}"`、ツールチップ `PinToolTipText` をバインドする。
  - 既存の 4 つの下部大型ボタン（最小幅 `480 DIP` 対応）やフレームレス構造はそのまま維持する。

### 2.8 `src/NoteShot/Views/WorkspaceWindow.xaml.cs`（編集）
- **矢印キーナビゲーション＆自動スクロール（`BringIntoView`）**:
  - `HandleListShortcutKey` に `Key.Left`, `Key.Right`, `Key.Up`, `Key.Down` を追加し、`_viewModel.MoveSelection(...)` と `ScrollItemIntoView(selected)` を実行する。
  - `Key.P`（`Ctrl+P`）で `_viewModel.TogglePin()` を実行する。
  - `Key.F2` 開始前にも選択中アイテムを `ScrollItemIntoView` で表示領域内へ収め、仮想化中でもインライン `TextBox` へ確実にフォーカスが当たるようにする。
  - `ScrollItemIntoView(WorkspaceItemViewModel? item)`:
    - コンテナが実体化済みなら `container.BringIntoView()` を直接呼び出す。
    - 未実体化なら `WorkspaceVirtualizingStackPanel.ScrollIndexIntoView(rowIndex)` を呼び出し、`DispatcherPriority.Loaded` で `BringIntoView()` と `EnsureRealizedThumbnailsLoaded()` を実行する。
  - コンテキストメニューが開いている間（`_isContextMenuOpen`）は一覧側のショートカット処理を行わない。
- **キーボード操作による自動クローズタイマーリセット**:
  - `OnWindowPreviewKeyDown` で、`Esc` によるウィンドウクローズ時を除くすべてのキーボード操作（矢印キー、`Ctrl+C`、`F2`、`Del`、`Enter`、`F5`、`Ctrl+P`、リネーム入力中キー等）において `ResetAutoHideOnUserActivity()` を呼び出し、進行中のフェードを中断して `Opacity = 1.0` へ復帰させた上で、一時停止条件に該当しない場合のみ 4 秒待機タイマーを先頭から再開する。
- **フィードバック自動消去タイマー制御**:
  - `_feedbackClearTimer`（`DispatcherTimer`）を追加し、`_viewModel.FeedbackRaised` 受信時に成功通知は約 `1.8 秒`、エラー通知は約 `3.5 秒` 後に自動で `_viewModel.ClearFeedback()` する（連続発生時はタイマーを再スタート）。
  - `HideAndSaveBounds()` および `Cleanup()` でタイマー停止・イベント購読解除・フィードバック消去・一時ピン留め解除（`ResetPin()`）を確実に行う。
- **自動クローズ設定・ピン留め変更の即時反映**:
  - `IsAutoHidePaused()` で `_viewModel.IsAutoHideEnabled` と `_viewModel.IsPinned` を `WorkspaceAutoHidePolicy.ShouldPause` へ渡す。
  - `_viewModel.PropertyChanged`（`IsPinned` 変更時）および `RefreshOnSettingsChangedAsync()`（設定画面保存時）で `SyncAutoHideSetting()` 後に即座に自動クローズタイマーを停止／再開する。
  - メソッド行数（30〜50 行目安）を守るよう、スクロール補助・フィードバック制御・キー処理をプライベートメソッドへ整理する。

### 2.9 `src/NoteShot/ViewModels/SettingsViewModel.cs` & `src/NoteShot/Views/SettingsWindow.xaml`（編集）
- **`SettingsViewModel.cs`**:
  - `[ObservableProperty] private bool _enableWorkspaceAutoHide = true;` を追加する。
  - `LoadFromSettings` で `normalized.EnableWorkspaceAutoHide` を読み込み、`BuildAppSettings` で `EnableWorkspaceAutoHide` を出力する（`ResetToDefaults` では既定値 `true` に戻る）。
- **`SettingsWindow.xaml`**:
  - 「履歴管理」カテゴリ（`IsHistorySelected`）に「ワークスペースの表示動作」セクションカードを追加し、`CheckBox`（「操作がない場合にワークスペースを自動で閉じる（5秒後にフェードアウト）」、`IsChecked="{Binding EnableWorkspaceAutoHide}"`）と補足説明文を配置する。

### 2.10 ドキュメント更新（実装完了時に同期）
- `docs/basic_design.md`: 1.2 節および 4.2 節へ、キーボードナビゲーション（矢印キー＋各種ショートカット）、コピー完了／リネーム失敗のフィードバック、キーボード操作による自動クローズ延長、自動フェードクローズ ON/OFF 設定およびピン留め切替を反映する。
- `README.md`: ワークスペースおよび設定画面の説明へキーボード操作・自動クローズ設定を簡潔に追記する。
- `docs/PROJECT.md`: Phase 2 ワークスペース項目および設定画面項目の説明を最新化する。

### 2.11 単体テスト（`tests/NoteShot.Tests/`）
- **`tests/NoteShot.Tests/WorkspaceGridNavigatorTests.cs`（新規作成）**:
  - 空一覧・未選択状態からの矢印キー移動（先頭選択）。
  - 同一行内での左右移動、行末／行頭での次行・前行および日付グループ跨ぎ折り返し、先頭・末尾でのクランプ。
  - 上下移動での列位置維持、短い行への列クランプ、複数日付グループ跨ぎ移動、境界クランプ。
  - `FindDisplayRowIndex` による見出し行込みの正確な行インデックス解決。
- **`tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（編集）**:
  - `MoveSelection` による `SelectedItem` 遷移と `IsSelected` 連動。
  - `CopyImage` 成功時・失敗時の `FeedbackMessage` / `FeedbackSeverity` / `FeedbackRaised` 検証。
  - `CommitRename` 失敗時に `WorkspaceRenameResult.ErrorMessage` がエラーフィードバックとして通知され、`EditingName` が元へ戻ること（およびフォールバック文言）の検証。
  - `TogglePin` / `ResetPin` / `SyncAutoHideSetting` の状態遷移検証。
- **`tests/NoteShot.Tests/WorkspaceAutoHidePolicyTests.cs`（編集）**:
  - `isAutoHideEnabled = false` および `isPinned = true` のときに `ShouldPause` が `true` を返すことの検証。
- **`tests/NoteShot.Tests/SettingsServiceTests.cs` & `tests/NoteShot.Tests/SettingsViewModelTests.cs`（編集）**:
  - `EnableWorkspaceAutoHide` の既定値（`true`）、保存・再読込ラウンドトリップ、`Clone()`、設定画面 ViewModel の読み込み・保存・既定値リセットの検証。

---

## 3. 検証計画
1. `dotnet build NoteShot.sln --no-restore`（必要に応じて初回のみ `dotnet restore NoteShot.sln`）:
   - 警告 0・エラー 0 でビルド成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build`:
   - 既存テストおよび新規追加テストがすべて 100% PASS すること。

---

## 4. バージョン・CHANGELOG 更新方針（PR 準備時）
- ワークスペースのキーボードナビゲーション、視覚フィードバック、自動クローズ制御（設定 ON/OFF・ピン留め）というエンドユーザー向けの機能拡張を含むため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.10.0` → `0.11.0`（`0.11.0.0`）へマイナーインクリメントする。
- `CHANGELOG.md` にはエンドユーザー向けの分かりやすい文言で `## [0.11.0] - YYYY-MM-DD` セクションを追加し、最上部に空の `## [Unreleased]` を配置する（内部クラス名やファイル名等の開発者向け詳細は記載しない）。
