# Issue #6 実装計画: ワークスペース履歴ウィンドウ＆サムネイル管理

## 1. 目的とスコープ
GitHub Issue #6 に対応し、NoteShot（Phase 2）の中核機能である「コンパクトなパネル型ワークスペース履歴ウィンドウ」と「高速サムネイル管理・再利用・自動整理機能」を実装する。

1. **パネル型履歴ウィンドウ（`WorkspaceWindow`）と位置・サイズ記憶**:
   - 初期プレースホルダーの `MainWindow` を Screenpresso 風のコンパクトなダークテーマ履歴パネル（`WorkspaceWindow`）へ置き換える。
   - タスクトレイアイコンの左クリックおよび専用ホットキー（既定: `Ctrl+Alt+H`）で即座に開閉（トグル）でき、トレイメニュー「ワークスペースを表示」や二重起動通知時には最前面へ表示する。
   - ウィンドウの位置・サイズを `settings.json`（`AppSettings.WorkspaceWindowBounds`）へ記憶し、マルチモニター構成変更時でも画面外へ飛ばないよう現在の作業領域内へ安全にクランプして復元する。
2. **高速サムネイル一覧表示（`DecodePixelWidth` + UI 仮想化）**:
   - `ThumbnailLoaderService` にて `BitmapCacheOption.OnLoad`（ファイルロック防止）と `DecodePixelWidth = 320`、`Freeze()` を用いたバックグラウンド非同期読み込みと上限付きキャッシュを実装する。
   - 日付グループ表示とレスポンシブな複数列サムネイル一覧を保ったまま WPF 標準の UI 仮想化（`VirtualizingStackPanel` + `VirtualizationMode="Recycling"` + `ScrollUnit="Pixel"`）を 100% 有効化するため、グループヘッダー行と複数列カード行へフラット化する行ベース仮想化（`WorkspaceRowBuilder`）を採用する。
3. **再利用・共有操作**:
   - **ダブルクリック / `Enter` キー**: Windows の既定画像ビューアーで開く。
   - **クリップボードコピー（`Ctrl+C` / コンテキストメニュー）**: 選択画像をフル解像度 `BitmapImage` および `FileDrop` としてクリップボードへコピーする（チャット・Office・ペイント等へ画像貼り付け可能、エクスプローラーへはファイル貼り付け可能）。
   - **他アプリへのドラッグ＆ドロップ**: サムネイルカードをエクスプローラー・ブラウザ・チャット・Office 等へドラッグして `DataFormats.FileDrop`（`DragDropEffects.Copy`）として直接ドロップ可能にする。
4. **検索・日付グループ・ファイル管理操作**:
   - ファイル名・抽出タイトルに対するスペース区切り複数キーワード AND インクリメンタル検索（大文字小文字無視、`Ctrl+F` フォーカス、`Esc` クリア）。
   - ローカル日付基準の日付グループ表示（**今日／昨日／今月／以前**）と件数表示。
   - インライン名前変更（`F2` 開始、`Enter` 確定、`Esc` キャンセル、禁止文字サニタイズ・予約名回避・重複防止・拡張子維持）。
   - 削除（`Del`、設定 `DeleteToRecycleBin` に従い Win32 `SHFileOperationW` によるごみ箱移動または `File.Delete` による完全削除）。
   - 保存先フォルダをエクスプローラーで開く機能および選択ファイルをエクスプローラーで選択表示（`explorer.exe /select`）する機能。
5. **保持上限による自動整理機能**:
   - 初期値は無制限（`MaxHistoryCount = null`, `MaxHistoryDays = null`）。設定されている場合、撮影保存完了後に超過件数・保存期限切れの古い画像を `DeleteToRecycleBin` 設定に従って自動整理する。
6. **単体テストの充実**:
   - 履歴読み込み・検索・日付グルーピング・行分割・ウィンドウ位置復元計算・リネーム・削除・保持上限整理・ViewModel コマンドの単体テストを `tests/NoteShot.Tests` に追加し、全件 PASS を確認する。

---

## 2. アーキテクチャ方針

### 2.1 ワークスペースモデル＆純粋クエリロジック（`WorkspaceItem` / `WorkspaceQueryService` / `WorkspaceRowBuilder`）
- **`WorkspaceItem`（`Models/WorkspaceItem.cs`）**:
  - `FilePath`, `FileName`, `DisplayName`（拡張子除く）, `ExtractedTitle`（`yyyyMMdd_HHmmss_Title` 形式から抽出したタイトル、非該当時は `DisplayName`）, `Extension`, `CapturedAt`, `FileSizeBytes`, `LastWriteTimeUtc` を保持する不変レコード。
- **`WorkspaceDateGroup`（`Models/WorkspaceDateGroup.cs`）**:
  - `Today`（今日）, `Yesterday`（昨日）, `ThisMonth`（今月）, `Earlier`（以前）の 4 区分。
- **`WorkspaceQueryService`（`Services/WorkspaceQueryService.cs`）**:
  - **日付グループ分類 (`ClassifyDateGroup`)**: ローカル日付（`ToLocalTime().Date`）基準で判定。未来日付は安全に `Today` へ分類。
  - **検索＆グルーピング (`FilterAndGroup`)**: クエリを空白でトークン分割し、すべてのトークンが `FileName` / `DisplayName` / `ExtractedTitle` のいずれかに部分一致（`OrdinalIgnoreCase`）するアイテムのみを抽出。`CapturedAt` 降順（同値時は `FileName` 降順）で整列し、空でないグループのみ返す。
  - **保持上限整理対象算出 (`SelectItemsToPrune`)**: `maxHistoryDays > 0` による期限切れ対象と、`maxHistoryCount > 0` による最新 N 件超過対象の和集合を返す。どちらも `null` の場合は空集合。
- **`WorkspaceRowBuilder`（`Services/WorkspaceRowBuilder.cs`）**:
  - ビューポート幅とカード基準幅（例: 184 DIP）から列数 `ColumnsPerRow`（最小 1 列）を算出する。
  - グループ化されたアイテム一覧を、`WorkspaceGroupHeaderRow`（グループ見出し行）と `WorkspaceThumbnailRow`（`ColumnsPerRow` 個のアイテムを束ねた行）のフラット列へ変換する。これにより WPF の `VirtualizingStackPanel`（`VirtualizationMode="Recycling"`）による UI 仮想化がグループ表示時にも完全に機能する。

### 2.2 ファイル操作・サムネイル非同期読み込み・ごみ箱削除
- **`Native/ShellNativeMethods.cs`**:
  - 外部参照を増やさず Windows ごみ箱へ安全に移動するため、`shell32.dll` の `SHFileOperationW`（`FO_DELETE`、`FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT`）を定義する（二重ヌル終端文字列を厳密に構成）。
- **`IWorkspaceService` / `WorkspaceService`（`Services/WorkspaceService.cs`）**:
  - 対応画像拡張子（`.png`, `.jpg`, `.jpeg`, `.bmp`, `.webp`）を列挙し、`WorkspaceItem` 一覧を構築。
  - `RenameItem`: `CaptureFileNameBuilder.SanitizeTitle` 相当の安全化と予約デバイス名回避を行い、元の拡張子を保持してリネーム。同名ファイルが既存の場合は上書きせず失敗結果を返す。
  - `DeleteItem`: `moveToRecycleBin` が `true` の場合は `ShellNativeMethods.TryMoveToRecycleBin`、それ以外は `File.Delete` を実行。
  - `PruneHistory`: `LoadItems` → `WorkspaceQueryService.SelectItemsToPrune` → `DeleteItem` で自動整理を実行し、削除件数・削除パス一覧を返す。
- **`IThumbnailLoaderService` / `ThumbnailLoaderService`（`Services/ThumbnailLoaderService.cs`）**:
  - `BitmapImage` を `BitmapCacheOption.OnLoad`、`DecodePixelWidth = 320`、`BitmapCreateOptions.IgnoreColorProfile` でデコードして `Freeze()` するため、読み込み完了直後にファイルハンドルが即座に解放され、リネーム・削除時のファイルロック競合を根本防止する。
  - `SemaphoreSlim`（同時デコード数上限 4）によるバックグラウンド非同期読み込みと、`FilePath` + `LastWriteTimeUtc` をキーとする上限付きキャッシュ（例: 最大 250 件）で大量履歴でも軽快なスクロールと低メモリ消費を両立する。
  - ファイル削除・リネーム時は該当キーをキャッシュから即座に無効化する。

### 2.3 クリップボード・外部起動・ドラッグ＆ドロップ・自動整理連携
- **`IClipboardService` / `ClipboardService`（編集）**:
  - `bool TrySetImageFile(string filePath)` を追加。画像ファイルを `BitmapCacheOption.OnLoad` でフル解像度読み込み・`Freeze()` した上で、`DataObject` に画像（`SetImage`）とファイルドロップ（`SetFileDropList`）を設定し、既存の STA ディスパッチ＆リトライヘルパーで安全にコピーする。
- **`IExternalLauncherService` / `ExternalLauncherService`（編集）**:
  - `bool TryOpenDirectory(string directoryPath)`（フォルダをエクスプローラーで開く）および `bool TryRevealInExplorer(string filePath)`（`explorer.exe /select,"<path>"` で対象ファイルを選択表示する）を追加する。
- **`CaptureCoordinator`（編集）**:
  - オプション引数 `IWorkspaceService? workspaceService = null` および `Func<AppSettings, string>? saveDirectoryResolver = null`（または `PruneHistory` 委譲）と `event EventHandler<CaptureResult>? CaptureCompleted` を追加。
  - 撮影・保存完了後に保持上限設定（`MaxHistoryCount` / `MaxHistoryDays`）が指定されていれば自動整理を実行し、完了イベント経由で `WorkspaceViewModel` を自動リフレッシュする。
- **ドラッグ＆ドロップ（`WorkspaceWindow.xaml.cs`）**:
  - サムネイルカード上のマウス押下開始点から `SystemParameters.MinimumHorizontalDragDistance` / `MinimumVerticalDragDistance` を超えて移動したときに `DragDrop.DoDragDrop` を開始する。
  - `DataFormats.FileDrop` に選択中アイテムのファイルパス配列を設定し、`DragDropEffects.Copy` で外部アプリへ渡す（ダブルクリック `e.ClickCount == 2` と誤判定しないよう分離）。

### 2.4 ホットキー拡張とウィンドウ位置・サイズ記憶
- **`CaptureMode` / `HotkeySettings` / `HotkeyConflictDetector`（編集）**:
  - `CaptureMode.OpenWorkspace` および `HotkeySettings.OpenWorkspace`（既定値 `DefaultOpenWorkspace = "Ctrl+Alt+H"`）を追加し、`HotkeyConflictDetector` の登録・競合検知対象に含める。
  - `App.OnHotkeyTriggered` にて `CaptureMode.OpenWorkspace` 受信時に `WorkspaceWindow` の開閉をトグルする。
- **`WorkspaceWindowBounds`（`Models/WorkspaceWindowBounds.cs`）＆ `WorkspaceWindowBoundsCalculator`（`Services/WorkspaceWindowBoundsCalculator.cs`）**:
  - `AppSettings` に `WorkspaceWindowBounds? WorkspaceWindowBounds { get; set; }` を追加（初期値 `null`）。
  - 復元時は現在のモニター一覧（`DpiCoordinateService.GetMonitors()`）に対して交差確認を行い、画面外になっている場合はプライマリモニター（またはカーソル所在モニター）の作業領域内へクランプ／初期配置（幅 480 DIP × 高さ 620 DIP、作業領域右下寄せ）する。
  - ウィンドウ非表示時およびアプリ終了時に最新の通常状態位置・サイズ（`RestoreBounds` / `Left, Top, Width, Height`）を `settings.json` へ保存する。

### 2.5 ワークスペース UI 設計（`WorkspaceWindow` / `WorkspaceViewModel`）
- `ToastWindow` と統一感のあるダークスレートテーマ（背景 `#FF0F172A`、カード `#FF1E293B`、アクセント `#FF0284C7` / `#FF38BDF8`、テキスト `#FFF8FAFC` / `#FF94A3B8`）。
- 構成要素:
  1. **ヘッダー＆ツールバー**: アプリアイコン＋タイトル＋総件数、「領域撮影」（ウィンドウを一時非表示にして領域撮影を起動）、「保存先を開く」、「更新（`F5`）」。
  2. **検索バー**: インクリメンタル検索入力欄（`Ctrl+F` でフォーカス、入力時クリアボタン、`Esc` でクリア）＋ヒット件数表示。
  3. **仮想化サムネイル一覧**: `ListBox` / `ItemsControl`（`VirtualizingStackPanel`、ピクセルスクロール）による日付グループヘッダー＋レスポンシブ複数列サムネイルカード。カード内インラインリネーム（`F2`）、選択枠ハイライト、右クリックコンテキストメニュー（開く／クリップボードへコピー／名前変更／エクスプローラーで表示／削除）。
  4. **空状態パネル**: 履歴 0 件時および検索結果 0 件時のガイド表示。
  5. **フッターステータスバー**: 選択ファイル情報または操作フィードバックメッセージ＋ショートカット案内。
- `FileSystemWatcher`（デバウンス 300ms・例外保護付き）＋撮影完了イベント＋ウィンドウ表示時更新により、外部操作も含めて履歴一覧を最新状態に保つ。

---

## 3. 変更・新規作成対象ファイル一覧

### 3.1 Models（`src/NoteShot/Models/`）
1. `src/NoteShot/Models/WorkspaceDateGroup.cs`（新規）
   - 日付グループ列挙型（`Today`, `Yesterday`, `ThisMonth`, `Earlier`）および表示ラベル取得ヘルパーを定義。
2. `src/NoteShot/Models/WorkspaceItem.cs`（新規）
   - 履歴アイテムの値オブジェクト（パス・ファイル名・表示名・抽出タイトル・撮影日時・ファイルサイズ・更新日時）を定義。
3. `src/NoteShot/Models/WorkspaceWindowBounds.cs`（新規）
   - ワークスペースウィンドウの位置・サイズ（`Left`, `Top`, `Width`, `Height`）および妥当性検証を定義。
4. `src/NoteShot/Models/CaptureMode.cs`（編集）
   - `OpenWorkspace` を追加。
5. `src/NoteShot/Models/HotkeySettings.cs`（編集）
   - `DefaultOpenWorkspace = "Ctrl+Alt+H"`、`OpenWorkspace` プロパティ、および `Normalize()` 処理を追加。
6. `src/NoteShot/Models/AppSettings.cs`（編集）
   - `WorkspaceWindowBounds? WorkspaceWindowBounds` プロパティおよび `Normalize()` での妥当性検証を追加。

### 3.2 Native（`src/NoteShot/Native/`）
7. `src/NoteShot/Native/ShellNativeMethods.cs`（新規）
   - `SHFileOperationW`（`FO_DELETE` + `FOF_ALLOWUNDO`）による Windows ごみ箱移動の P/Invoke ラッパーを実装。

### 3.3 Services（`src/NoteShot/Services/`）
8. `src/NoteShot/Services/WorkspaceQueryService.cs`（新規）
   - 日付グループ分類、複数語 AND インクリメンタル検索、グループ構築、保持上限（最大件数／最大日数）による整理対象抽出を実装。
9. `src/NoteShot/Services/WorkspaceRowBuilder.cs`（新規）
   - ビューポート幅からの列数算出および UI 仮想化用のグループヘッダー行／サムネイルカード行の構築ロジックを実装。
10. `src/NoteShot/Services/WorkspaceWindowBoundsCalculator.cs`（新規）
    - 記憶済みウィンドウ矩形の検証・可視作業領域内クランプ・初回配置計算の純粋ロジックを実装。
11. `src/NoteShot/Services/WorkspaceService.cs`（新規）
    - `IWorkspaceService` および履歴読み込み・タイトル抽出・安全なリネーム・ごみ箱／完全削除・自動整理実行（`PruneHistory`）を実装。
12. `src/NoteShot/Services/ThumbnailLoaderService.cs`（新規）
    - `IThumbnailLoaderService` および `DecodePixelWidth`・`BitmapCacheOption.OnLoad`・並行制限・キャッシュ付き非同期サムネイルローダーを実装。
13. `src/NoteShot/Services/ClipboardService.cs`（編集）
    - `IClipboardService` へ `TrySetImageFile(string filePath)` を追加し、`BitmapImage` + `FileDrop` 複合コピーを実装。
14. `src/NoteShot/Services/ExternalLauncherService.cs`（編集）
    - `IExternalLauncherService` へ `TryOpenDirectory(string directoryPath)` および `TryRevealInExplorer(string filePath)` を追加実装。
15. `src/NoteShot/Services/HotkeyConflictDetector.cs`（編集）
    - `CaptureMode.OpenWorkspace` を列挙順および生バインド抽出へ追加。
16. `src/NoteShot/Services/CaptureCoordinator.cs`（編集）
    - 保存後の自動整理連携（`IWorkspaceService` 任意注入）および `CaptureCompleted` イベントを追加。
17. `src/NoteShot/Services/TrayIconService.cs`（編集）
    - トレイメニュー文言を「ワークスペースを表示」へ更新し、左クリックによる開閉トグルイベント（`ToggleWorkspaceRequested`）と明示表示イベント（`ShowWindowRequested`）を整理。

### 3.4 ViewModels（`src/NoteShot/ViewModels/`）
18. `src/NoteShot/ViewModels/WorkspaceItemViewModel.cs`（新規）
    - 各サムネイルカードの表示情報・遅延非同期サムネイル読み込み・選択状態・インラインリネーム状態を管理。
19. `src/NoteShot/ViewModels/WorkspaceDisplayRows.cs`（新規）
    - 行ベース仮想化用の `WorkspaceDisplayRow`、`WorkspaceGroupHeaderRow`、`WorkspaceThumbnailRow` を定義。
20. `src/NoteShot/ViewModels/WorkspaceViewModel.cs`（新規）
    - 履歴読み込み・検索・列数反映・各種コマンド（開く、コピー、リネーム開始/確定/キャンセル、削除、エクスプローラー表示、保存先を開く、更新、領域撮影要求、検索クリア）・フィードバック通知を実装。

### 3.5 Views & アプリケーション統合（`src/NoteShot/`）
21. `src/NoteShot/Views/WorkspaceWindow.xaml`（新規）
    - ダークテーマのコンパクトパネル型ワークスペース UI（ツールバー、検索バー、仮想化サムネイル一覧、空状態表示、フッター、コンテキストメニュー、キーバインディング）を定義。
22. `src/NoteShot/Views/WorkspaceWindow.xaml.cs`（新規）
    - 表示・トグル・非表示、位置・サイズ記憶と復元、ドラッグ＆ドロップ（`DataFormats.FileDrop`）、ダブルクリック、インラインリネーム入力フォーカス、ビューポート幅変化時の列数更新、`FileSystemWatcher` によるデバウンス更新、終了時クリーンアップを実装。
23. `src/NoteShot/App.xaml.cs`（編集）
    - `MainWindow` から `WorkspaceWindow` へ切り替え、`WorkspaceService`・`ThumbnailLoaderService`・`WorkspaceViewModel`・`CaptureCoordinator.CaptureCompleted`・`CaptureMode.OpenWorkspace` ホットキー・トレイクリック開閉トグル・終了時の位置保存とリソース解放を統合。
24. `src/NoteShot/MainWindow.xaml` / `src/NoteShot/MainWindow.xaml.cs`（削除）
    - 初期基盤プレースホルダーウィンドウを削除し、`WorkspaceWindow` へ一元化。

### 3.6 単体テスト（`tests/NoteShot.Tests/`）
25. `tests/NoteShot.Tests/WorkspaceQueryServiceTests.cs`（新規）
    - 日付グループ分類、検索フィルタリング、グループ構築、保持上限（件数／日数／併用／無制限）の境界値テスト。
26. `tests/NoteShot.Tests/WorkspaceRowBuilderTests.cs`（新規）
    - 列数算出、ヘッダー行・カード行の分割構築テスト。
27. `tests/NoteShot.Tests/WorkspaceWindowBoundsCalculatorTests.cs`（新規）
    - 記憶位置復元、画面外クランプ、マルチモニター環境でのフォールバック計算テスト。
28. `tests/NoteShot.Tests/WorkspaceServiceTests.cs`（新規）
    - 一時ディレクトリでの履歴列挙・タイトル抽出・リネーム（正常・サニタイズ・重複拒否）・完全削除・自動整理のテスト。
29. `tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（新規）
    - 読み込み・検索・選択・開く・クリップボードコピー・リネーム・削除・フォルダ起動・新規撮影リフレッシュの ViewModel テスト。
30. 既存テストの追従更新（編集）:
    - `tests/NoteShot.Tests/HotkeyServiceTests.cs`（`OpenWorkspace` 追加に伴う 6 モード対応）
    - `tests/NoteShot.Tests/HotkeyConflictDetectorTests.cs`（同上）
    - `tests/NoteShot.Tests/SettingsServiceTests.cs`（`WorkspaceWindowBounds` および `Hotkeys.OpenWorkspace` のラウンドトリップ・正規化検証）
    - `tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（`IClipboardService.TrySetImageFile` 対応、撮影後自動整理および `CaptureCompleted` イベント検証）
    - `tests/NoteShot.Tests/ToastViewModelTests.cs`（`IClipboardService` / `IExternalLauncherService` のインターフェース追加対応）

### 3.7 バージョン・ドキュメント同期（実装完了時に更新）
31. `Directory.Build.props`
    - 新機能追加に伴いバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.6.0` → `0.7.0`（`0.7.0.0`）へ更新。
32. `CHANGELOG.md`
    - エンドユーザー向け記述として `## [0.7.0] - 2026-12-11` セクションを追加し、最上部に空の `## [Unreleased]` を配置。
33. `docs/PROJECT.md`
    - Phase 2 のワークスペース履歴ウィンドウおよびワークスペース操作の 2 項目を `[x]` へ更新。
34. `docs/basic_design.md`
    - ワークスペース開閉の既定ホットキー（`Ctrl + Alt + H`）等の仕様同期。
35. `docs/plans/issue-6-workspace-history-walkthrough.md`（新規）
    - 実装・テスト検証完了後に検証報告を作成。

---

## 4. 検証計画
1. `dotnet build NoteShot.sln --no-restore -m:1 --disable-build-servers`
   - 警告 0・エラー 0 でビルドが成功すること。
2. `dotnet test NoteShot.sln --no-restore --no-build -m:1 --disable-build-servers`
   - 既存テストおよび新規追加テストがすべて 100% PASS すること。
3. 実機・動作確認観点（ユーザー確認用）
   - タスクトレイアイコン左クリックおよび `Ctrl+Alt+H` で `WorkspaceWindow` が即座に開閉し、移動・リサイズした位置・サイズが再起動後も復元されること。
   - 多数の履歴画像（数十〜数百枚）があってもサムネイルが滑らかにスクロール表示され、ファイル名・タイトルによるインクリメンタル検索と日付グループ（今日／昨日／今月／以前）が正しく機能すること。
   - サムネイルのダブルクリック（または `Enter`）で Windows 既定の画像ビューアーが開くこと。
   - `Ctrl+C` またはコンテキストメニューでクリップボードへコピーでき、他アプリへ画像を貼り付けられること。
   - サムネイルをエクスプローラー・ブラウザ・チャット・Office 等へドラッグ＆ドロップしてファイルを直接送信できること。
   - `F2` での名前変更（リネーム後にロックエラーが起きないこと）、`Del` でのごみ箱移動／完全削除、エクスプローラーで保存先を開く操作が正常に動作すること。
   - `settings.json` で `MaxHistoryCount` / `MaxHistoryDays` を設定した際、新規撮影後に超過分・期限切れ分が自動整理されること。
