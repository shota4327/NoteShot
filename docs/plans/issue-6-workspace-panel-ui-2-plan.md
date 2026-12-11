# Issue #6 追加改修 実装計画 (-2): ワークスペースウィンドウ UI 刷新＆自動フェードクローズ

## 1. 目的とスコープ
GitHub Issue #6（作業ブランチ `issue-6-workspace-history`）の追加改修として、ワークスペースウィンドウを「サムネイル閲覧と 3 つの主要アクションに集中できるミニマルなフレームレスパネル」へ刷新し、一定時間経過後に自動で透明になって閉じる挙動を実装する。

### 変更要件（全 6 項目）
1. **ウィンドウタイトルバー（最小化・最大化・閉じるボタン含む）の廃止**:
   - `WindowStyle="None"`、`AllowsTransparency="True"`、`Background="Transparent"` による完全フレームレスの角丸ダークカードウィンドウへ変更する。
   - 位置・サイズ記憶を引き続き活用できるよう、カードやボタン以外の余白ドラッグによるウィンドウ移動、およびウィンドウ外周の非侵入型リサイズハンドルによるサイズ変更に対応する。
2. **ウィンドウ下部ステータスバーの廃止**:
   - フッターのステータスメッセージ行およびショートカット案内行を削除する。
3. **ウィンドウ下部への大型正方形アイコンボタン横並び配置**:
   - ウィンドウ下部に左から順番に以下の 3 つの大きめ正方形ボタン（例: `88 × 88 DIP`、ベクターアイコン＋日本語ラベルの縦積み）を横並びで配置する。
     1. **キャプチャ**: カメラ／範囲撮影アイコン＋「キャプチャ」ラベル（押下で領域撮影を開始）
     2. **フォルダを開く**: フォルダアイコン＋「フォルダを開く」ラベル（押下で保存先フォルダをエクスプローラーで開く）
     3. **閉じる**: 閉じる（✕）アイコン＋「閉じる」ラベル（押下でワークスペースを即座に閉じてタスクトレイへ格納）
4. **検索機能の廃止**:
   - 検索バー UI（`SearchTextBox`、クリアボタン、検索一致 0 件ガイド、`Ctrl+F` ショートカット）を削除する。
   - `WorkspaceViewModel`・`WorkspaceQueryService` から検索クエリ関連のプロパティ・コマンド・ロジックを除去し、シンプルで保守性の高い構成へ整理する。
5. **ヘッダー（タイトル「ワークスペース」・件数バッジ「○ 件」・上部ボタン群）の廃止**:
   - 上部ヘッダー領域をすべて廃止し、下部ボタン領域以外はすべて仮想化サムネイル一覧（および履歴 0 件時の空状態案内）のみを表示する 2 段構成にする。
6. **3 秒表示 → 2 秒フェードアウト（合計 5 秒）による自動クローズ**:
   - ウィンドウ表示後、**3 秒間**は不透明（`Opacity = 1.0`）で表示し、その後 **2 秒間**かけて徐々に透明（`Opacity: 1.0 → 0.0`）へフェードアウトし、**合計 5 秒後**に自動でウィンドウを閉じる（タスクトレイへ格納し、常駐は継続）。
   - **操作中の保護（UX 配慮）**: マウスカーソルがウィンドウ上にある間、コンテキストメニューが開いている間、またはインライン名前変更（`F2`）・ドラッグ＆ドロップ操作中は自動クローズおよびフェードアウトを一時停止し、`Opacity = 1.0` へ即時復帰する。カーソルがウィンドウ外へ離れ操作が終了した時点で、再び 3 秒待機＋2 秒フェードアウト（計 5 秒）を開始する。

---

## 2. アーキテクチャ・設計詳細

### 2.1 ウィンドウ構造とレイアウト（`Views/WorkspaceWindow.xaml`）
- **ウィンドウ属性**:
  - `WindowStyle="None"`, `AllowsTransparency="True"`, `Background="Transparent"`, `ResizeMode="NoResize"`（OS 標準枠・タイトルバーを完全排除し、自前の軽量リサイズハンドル `Thumb` を外周・右下隅へ配置してリサイズ可能とする）。
  - 外側コンテナ（影用余白 8 DIP）の内側に角丸ダークカード `Border`（`Background="#F50F172A"`, `BorderBrush="#5594A3B8"`, `BorderThickness="1"`, `CornerRadius="12"`, `DropShadowEffect`）を配置し、`ToastWindow` とのビジュアル統一感を高める。
- **2 段レイアウト（`Grid`）**:
  - `Row 0 (Height="*")`: サムネイル一覧（`ItemsControl` + `VirtualizingStackPanel`、`VirtualizationMode="Recycling"`、`ScrollUnit="Pixel"`）＋履歴 0 件時のシンプル案内。ヘッダー・検索バー・ステータスバーは一切配置しない。
  - `Row 1 (Height="Auto")`: 下部アクションバー（上部に控えめな区切り線、中央揃えの横並び 3 つの大型正方形ボタン `88 × 88 DIP`、間隔 `14 DIP`）。
- **大型正方形ボタン（アイコン＋ラベル）**:
  - 高 DPI でも鮮明に表示される WPF ベクター `Path` アイコン（`28 × 28 DIP`）を上段、ラベルテキスト（`FontSize="11.5"`）を下段に配置する専用 `Button` スタイル（`WorkspaceSquareActionButtonStyle` / プライマリ用 `WorkspaceSquarePrimaryButtonStyle`）を定義する。
  - 配置順（左から固定）：
    1. 「キャプチャ」（`RequestCaptureRegionCommand`、プライマリブルーアクセント）
    2. 「フォルダを開く」（`OpenSaveDirectoryCommand`、ダークスレート）
    3. 「閉じる」（クリックで `HideAndSaveBounds()` 実行、ダークスレート／ホバー時強調）

### 2.2 自動フェードクローズ制御（`WorkspaceAutoHideTimer` 制御・世代管理）
- **タイミング定数（テスト可能な定義）**:
  - `AutoHideDelay = TimeSpan.FromSeconds(3)`（表示維持時間）
  - `AutoHideFadeDuration = TimeSpan.FromSeconds(2)`（透明化アニメーション時間）
  - 合計 `5 秒`（`3 秒 + 2 秒`）で自動クローズ（トレイ格納）。
- **状態遷移と WPF アニメーション競合対策**:
  - ウィンドウ表示時（`ShowAndActivate()`）：
    1. 進行中のタイマーおよび `Opacity` アニメーションを解除し、`Opacity = 1.0` に設定する。
    2. `Show()` / `Activate()` 後、3 秒待機タイマーを開始する。
  - 3 秒経過時（タイマー Tick）：
    - 一時停止条件（`IsMouseOver`、コンテキストメニュー表示中、`IsRenaming` 中、ドラッグ中）のいずれかに該当する場合はフェードを開始せず待機状態とする。
    - いずれにも該当しない場合、フェード世代カウンタ（`_fadeGeneration++`）をインクリメントし、`DoubleAnimation(1.0, 0.0, 2秒)` を開始する。
  - 2 秒フェード完了時（`Completed`）：
    - 現在の `_fadeGeneration` がアニメーション開始時の世代と一致し、かつウィンドウが表示中かつ一時停止条件に該当しない場合のみ、`HideAndSaveBounds()` を呼び出して自動で閉じる（格納後に `Opacity` アニメーションを解除し `1.0` に戻しておく）。
  - 操作・ホバーによる復帰（`MouseEnter` / コンテキストメニュー開始 / リネーム開始 / ドラッグ開始）：
    - `_fadeGeneration++` して進行中のタイマーおよびフェードアニメーションを即座にキャンセルし、`Opacity = 1.0` に復帰する。
  - 操作終了・カーソル離脱時（`MouseLeave` / コンテキストメニュー終了 / リネーム終了 / ドラッグ終了）：
    - ウィンドウが表示中かつ一時停止条件がすべて解除されていれば、改めて 3 秒待機タイマーを先頭から開始する。
- **フレームレス時の移動・リサイズ**:
  - カード・ボタン・スクロールバー・リサイズ `Thumb` 以外の余白で左ボタン押下された場合のみ `DragMove()` を実行する。
  - 下辺・右辺・右下隅（および左辺・上辺）に薄い透明 `Thumb` を配置し、最小サイズ（`340 × 380 DIP` 等、正方形ボタン 3 つが余裕で収まる最小幅）を守りつつリサイズ可能とする。

### 2.3 検索機能・不要状態モデルの整理（`WorkspaceQueryService` / `WorkspaceViewModel`）
- **`WorkspaceQueryService`（編集）**:
  - `FilterItems` / `FilterAndGroup` の検索クエリフィルタを廃止し、全履歴を新しい順に整列・日付グループ化する `GroupItems(IEnumerable<WorkspaceItem> items, DateTimeOffset now)` へシンプル化する（`ClassifyDateGroup` および `SelectItemsToPrune` はそのまま維持）。
- **`WorkspaceViewModel`（編集）**:
  - 廃止対象プロパティ・コマンドの削除：`SearchQuery`, `HasSearchQuery`, `IsSearchEmpty`, `FilteredItemCount`, `CountSummaryText`, `StatusMessage`, `ClearSearchCommand`。
  - 維持する機能：`DisplayRows`, `SelectedItem`, `ColumnsPerRow`, `TotalItemCount`, `IsEmpty`, `RefreshCommand`, `OpenItemCommand`, `CopyImageCommand`, `BeginRenameCommand`, `CommitRenameCommand`, `CancelRenameCommand` / `TryCancelRename()`, `DeleteItemCommand`, `RevealInExplorerCommand`, `OpenSaveDirectoryCommand`, `RequestCaptureRegionCommand`。
- **`WorkspaceWindowBounds`（編集）**:
  - 最小幅 `MinWidth` は下部 3 ボタン（`88 × 3 + 間隔 + 余白` ≒ 約 340 DIP）が崩れず収まるよう、既存の `380.0 DIP`（または適切な最小値）を維持する。

---

## 3. 変更対象ファイル一覧

### 3.1 Services & ViewModels（`src/NoteShot/`）
1. `src/NoteShot/Services/WorkspaceQueryService.cs`（編集）
   - 検索フィルタロジックを廃止し、`OrderItems` / `GroupItems` による整列＆日付グループ分類へ簡素化。
2. `src/NoteShot/ViewModels/WorkspaceViewModel.cs`（編集）
   - 検索・件数タイトル・ステータスバー用の不要プロパティ／コマンドを削除し、サムネイル一覧と主要コマンドへ集中。

### 3.2 Views（`src/NoteShot/Views/`）
3. `src/NoteShot/Views/WorkspaceWindow.xaml`（編集）
   - タイトルバー・ヘッダー・検索バー・ステータスバーを全廃。
   - `WindowStyle="None"`・`AllowsTransparency="True"` の角丸フレームレスパネルへ刷新。
   - 下部に「キャプチャ」「フォルダを開く」「閉じる」の 3 つの大型正方形アイコンボタンを左から横並び配置。
   - 外周リサイズ用 `Thumb` を配置。
4. `src/NoteShot/Views/WorkspaceWindow.xaml.cs`（編集）
   - 3 秒待機 → 2 秒フェードアウト（計 5 秒）自動クローズ制御（ホバー／コンテキストメニュー／リネーム／ドラッグ中の一時停止＆即時 `Opacity=1.0` 復帰・世代管理付き）を実装。
   - 検索ボックス関連および `Ctrl+F` ショートカットを削除し、「閉じる」ボタンハンドラ・余白 `DragMove()`・`Thumb` リサイズ処理を追加。
   - 終了時（`Cleanup`）に自動クローズタイマー・アニメーション・イベント購読を確実に解放。

### 3.3 単体テスト（`tests/NoteShot.Tests/`）
5. `tests/NoteShot.Tests/WorkspaceQueryServiceTests.cs`（編集）
   - `GroupItems` による日付グループ分類・降順整列および `SelectItemsToPrune` のテストへ更新（検索テストを削除）。
6. `tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（編集）
   - 検索関連テストを削除し、`Refresh`・グループ表示・選択・各種操作コマンド（開く／コピー／リネーム／削除／フォルダ開く／領域撮影要求）のテストへ更新。
7. `tests/NoteShot.Tests/WorkspaceWindowAutoHideTests.cs`（新規・または `WorkspaceWindow` 定数・ポリシー検証）
   - 自動クローズ待機時間（3 秒）・フェード時間（2 秒）・合計時間（5 秒）や一時停止判定ロジックの単体テストを追加（純粋ロジッククラスとして切り出した場合）。

### 3.4 ドキュメント同期（実装完了時に更新）
- **バージョン管理**: 同一 PR 内の追加改修のため、`Directory.Build.props` のバージョンは `0.7.0` のまま維持する（再インクリメントしない）。
8. `CHANGELOG.md`（編集）
   - `## [0.7.0] - 2026-12-11` セクションの記述から検索機能の記載を削除し、フレームレス UI・下部大型ボタン・5 秒自動フェードクローズの内容へ統合更新（エンドユーザー向け表現を厳守）。
9. `docs/PROJECT.md`（編集）
   - Phase 2 のワークスペース操作項目から「検索」の表記を除き、実装内容と同期。
10. `docs/basic_design.md`（編集）
    - 1.2 節および 4.2 節のワークスペース UI 仕様（フレームレスパネル、下部 3 ボタン、自動フェードクローズ、検索機能対象外化）を同期。
11. `docs/plans/issue-6-workspace-panel-ui-2-walkthrough.md`（新規）
    - 実装・検証完了後に連番 `-2` の検証報告を作成（既存の `issue-6-workspace-history-plan.md` / `walkthrough.md` は完全凍結）。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 全単体テストが 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - タイトルバー・ヘッダー（タイトル／件数）・検索バー・ステータスバーが表示されず、サムネイル一覧と下部 3 ボタンのみが表示されること。
   - ウィンドウ下部に左から「キャプチャ」「フォルダを開く」「閉じる」のアイコン付き大型正方形ボタンが横並びで表示され、それぞれ期待通りに動作すること。
   - ウィンドウ表示後、カーソルを乗せない状態で 3 秒間不透明表示されたあと、2 秒かけて徐々に透明になり、合計 5 秒後に自動で閉じること。
   - 表示中やフェード途中にマウスカーソルをウィンドウ上へ乗せると即座に不透明へ戻って閉じず、カーソルを外すと再び 3 秒＋2 秒で自動的に閉じること。
   - 再度トレイクリックまたは `Ctrl+Alt+H` で開いた際、透明のままにならず即座に `Opacity = 1.0` で正常表示されること。
