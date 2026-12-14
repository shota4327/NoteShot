# Issue #20 実装計画: ワークスペースのサムネイルメモリ解放・読込失敗時リトライ・不要リフレッシュ抑制

## 1. 目的とスコープ
GitHub Issue #20（`[性能改善] ワークスペースのサムネイルメモリ解放・読込失敗時リトライ・不要リフレッシュ抑制`）に対応し、履歴件数が多い環境でもワークスペースの常駐メモリと表示レスポンスを軽快に保つ。

- `WorkspaceItemViewModel.EnsureThumbnailLoaded` で読み込み失敗（`null` 返却や例外・キャンセル）時に読み込み要求状態を確実にリセットし、一時的なファイルロック後に「読込中...」のまま固着する不具合を修正する。
- ワークスペース非表示時および仮想化コンテナの再利用・アンロード時にビューポート外の `WorkspaceItemViewModel.Thumbnail` 参照を解放し、`ThumbnailLoaderService` の LRU 上限（250 件）がメモリ上で確実に機能するようにする。
- ワークスペース非表示中の撮影完了時（および設定変更・ディレクトリ監視イベント発生時）に UI スレッド上で毎回 `Refresh()`（ディレクトリ全走査）を実行しないようダーティフラグ管理へ変更し、次回表示時に非同期で最新化する。
- ワークスペース表示中の撮影完了と `FileSystemWatcher` による重複全件リフレッシュを整理し、通常撮影時の単一ファイル差分反映および全件リフレッシュの非同期読み込みへ改善する。
- 上記に関する単体テストを `tests/NoteShot.Tests` に追加・更新する。

---

## 2. 設計・変更対象ファイル

### 2.1 `src/NoteShot/Services/ThumbnailLoaderService.cs`（編集）
- **キャンセル時挙動の一貫性確保**:
  - `LoadThumbnailAsync` で `Task.Run` 開始前キャンセル等により送出され得る `OperationCanceledException` を捕捉して `null` 返却へ統一する。
  - `DecodeAndCacheAsync` にてデコード完了直前にキャンセルされていた場合はキャッシュへ登録せず `null` を返す。
- **キャッシュ件数検証用プロパティの追加**:
  - 単体テストで LRU 上限の維持を直接検証できるよう、`internal int CachedEntryCount` を追加する。

### 2.2 `src/NoteShot/ViewModels/WorkspaceItemViewModel.cs`（編集）
- **世代管理と一時失敗時リトライの実装**:
  - 既存の単一フラグ `_loadRequested` を、`Lock`（`_thumbnailStateLock`）で保護された世代カウンタ `_loadVersion`・読み込み中フラグ `_isLoading`・進行中 `CancellationTokenSource? _loadCts` による状態管理へ刷新する。
  - `EnsureThumbnailLoaded()`（およびテスト決定性確保用の `EnsureThumbnailLoadedAsync()`）で `LoadThumbnailAsync` が `null` を返した場合、またはキャンセル・例外が発生した場合に、該当世代が最新であれば `_isLoading = false` へ確実にリセットし、次回表示・再試行時に再読み込みできるようにする。
- **サムネイル参照解放（`ReleaseThumbnail()`）の実装**:
  - `public void ReleaseThumbnail()` を追加し、`_loadVersion` をインクリメントして進行中の `_loadCts` をキャンセルし、`_isLoading = false` および `Thumbnail = null` を設定する。
  - 非同期読み込み完了時および UI `Dispatcher.BeginInvoke` 適用時の双方で `_loadVersion == version` を検証することで、解放直後に遅延完了した読み込みが `Thumbnail` を再代入してメモリ参照リークを再発させる競合を完全に防止する。
  - `CancellationTokenSource` の `Dispose()` は読み込み処理側の `finally` ブロックでのみ実行し、キャンセル競合による `ObjectDisposedException` を防止する。

### 2.3 `src/NoteShot/Services/WorkspaceService.cs`（編集）
- **単一ファイル軽量読み込みと拡張子判定の公開**:
  - `IWorkspaceService` に `WorkspaceItem? TryLoadItem(string filePath)` を追加し、`WorkspaceService` にて既存の `CreateWorkspaceItem` を再利用して実装する（非対応拡張子・存在しないファイル・`IOException` / `UnauthorizedAccessException` 時は `null` を返却）。
  - `public static bool IsSupportedImageFile(string? filePath)` を公開し、ディレクトリ列挙と `FileSystemWatcher` フィルタの対応拡張子判定を一元化する。

### 2.4 `src/NoteShot/Services/WorkspaceWatcherCoalescer.cs`（新規作成）
- **自己操作と外部変更の重複リフレッシュ抑制ロジックの分離**:
  - `WorkspaceWindow` から `FileSystemWatcher` イベントのフィルタリングおよび重複排除ロジックを独立した純粋クラスとして切り出す（テスト容易性のため時計 `Func<DateTimeOffset>` を注入可能にする）。
  - 対応画像拡張子以外のファイルイベントを無視し、`WatcherChangeTypes` 単位の自己操作抑制ウィンドウ（既定 1500ms）を管理する。
    - 撮影完了: `Created | Changed` を抑制（直後の外部 `Deleted` 等は抑制しない）。
    - リネーム: 変更前後パスの `Renamed | Created | Deleted | Changed` を抑制。
    - 削除: `Deleted` を抑制。
  - 先行して監視イベントが保留キューへ入った後に自己操作通知が来た場合も保留パスから除去し、外部変更が残っていなければデバウンスタイマーをキャンセル可能とする。
  - バッファオーバーフロー等の監視エラー時は未特定変更フラグ（`RegisterUnattributedChange`）を立てて次回リフレッシュ対象とする。

### 2.5 `src/NoteShot/ViewModels/WorkspaceViewModel.cs`（編集）
- **ダーティフラグ管理（`IsDirty` / `MarkDirty`）**:
  - `Interlocked` / `Volatile` でスレッドセーフに管理する `_dirtyVersion`・`_appliedVersion` に加え、前回読み込み時の `_lastLoadedDirectory` および `_lastLoadedDate` を保持する。
  - 保存先フォルダの変更や日付跨ぎ（`今日` → `昨日` 等のグループ境界変化）も含めて `IsDirty` を自動判定する。
- **非同期リフレッシュ（`RefreshAsync` / `RefreshIfDirtyAsync`）**:
  - 既存の同期 `Refresh()` は互換維持しつつ、`Task.Run(() => _workspaceService.LoadItems(saveDirectory))` によりディレクトリ全走査をバックグラウンドで実行する `RefreshAsync(CancellationToken)` と、ダーティ時のみ更新する `RefreshIfDirtyAsync(CancellationToken)` を追加する。
  - `_fullRefreshId` で最新リクエストのみを UI 状態へ反映し、競合した古い読み込み結果を破棄する。
  - 初回非同期読み込み完了前に空状態メッセージが一瞬ちらつくのを防ぐため、`_isEmpty` の初期値を `false` とし初回読み込み反映時に件数に応じて確定する。
- **撮影完了ハンドリング（`HandleCaptureCompletedAsync`）**:
  - `isWorkspaceVisible == false` の場合: `MarkDirty()` のみ実行して即座に終了する（ディレクトリ走査 0 回）。
  - `isWorkspaceVisible == true` の場合:
    - 保持上限設定（`MaxHistoryCount` / `MaxHistoryDays`）有効時・既に `IsDirty` 時・保存パス未指定または現在表示外フォルダ時は `RefreshAsync()` を実行する。
    - 通常時（保持上限なし・クリーン状態・同一フォルダ）は `_workspaceService.TryLoadItem(savedFilePath)` をバックグラウンドで実行し、既存 `_allItems` に同一 `CacheKey` が既にあれば再構築をスキップ、未反映なら降順ソート位置へ差分挿入して `RebuildVisibleRows` を実行する（連続撮影でも `_fullRefreshId` 基準チェックにより取りこぼさない）。
- **サムネイル解放と自己ファイル操作通知**:
  - `ReleaseAllThumbnails()` を追加し、保持中の全 `WorkspaceItemViewModel` の `ReleaseThumbnail()` を呼び出す。
  - `PruneStaleItemViewModels()`・`CommitRename()`・`DeleteItem()` で破棄する `WorkspaceItemViewModel` に対しても `ReleaseThumbnail()` を呼び出す。
  - 撮影差分反映・リネーム・削除の完了時に自己ファイル操作通知イベント（`LocalFileChanged`）を発火し、`WorkspaceWindow` の `WorkspaceWatcherCoalescer` と連携する。

### 2.6 `src/NoteShot/Views/WorkspaceWindow.xaml` & `src/NoteShot/Views/WorkspaceWindow.xaml.cs`（編集）
- **`WorkspaceWindow.xaml`**:
  - サムネイルカードの `Border` に `Unloaded="OnThumbnailCardUnloaded"` を追加する。
- **`WorkspaceWindow.xaml.cs`**:
  - スレッドセーフな可視状態プロパティ `public bool IsWorkspaceVisible => _isVisibleState;`（`volatile bool`）を追加し、`IsVisibleChanged` で同期する。
  - 非表示遷移時（`IsVisible == false`）に、`_watcherDebounceTimer.Stop()`、`_watcherCoalescer.ClearPendingChanges()`、`_viewModel.ReleaseAllThumbnails()` を確実に実行する（`HideAndSaveBounds()` だけでなく撮影開始時の一時 `Hide()` でも漏れなく解放）。
  - 仮想化コンテナの解放・再利用制御として、`OnThumbnailCardUnloaded`・`OnThumbnailCardDataContextChanged`（`e.OldValue` の解放および `IsVisible` 時のみ `e.NewValue` の読み込み）・`VirtualizingStackPanel.AddCleanUpVirtualizedItemHandler(RowsItemsControl, OnRowsCleanUpVirtualizedItem)`（`Cleanup()` で確実に解除）を実装する。
  - `ShowAndActivate()` ではウィンドウ表示後に `_viewModel.IsDirty` を確認し、ダーティなら `RefreshIfDirtyAsync()` を非同期実行、クリーンならディレクトリ走査を省略して `EnsureRealizedThumbnailsLoaded()`（`ItemContainerGenerator.ContainerFromIndex` で実体化済みの行のみ `EnsureThumbnailLoaded()` を呼び出し）を実行する。
  - `FileSystemWatcher` イベントは非表示中であれば UI スレッドへディスパッチせず `_viewModel.MarkDirty()` のみ実行し、表示中のみ `WorkspaceWatcherCoalescer` 経由で外部変更を 300ms デバウンスして非同期リフレッシュする（`Error` イベントも購読し `Cleanup()` で解除）。
  - `HandleCaptureCompletedAsync(string? savedFilePath)` および `RefreshOnSettingsChangedAsync()`（保存先変更時の監視ディレクトリ追従を含む）を提供する。

### 2.7 `src/NoteShot/App.xaml.cs`（編集）
- **`OnCaptureCompleted` の最適化**:
  - `_workspaceWindow?.IsWorkspaceVisible != true` の場合は UI `Dispatcher` へのディスパッチ自体を行わず、バックグラウンドスレッドからスレッドセーフに `_workspaceViewModel?.MarkDirty()` のみ実行する。
  - ワークスペース表示中のみ `Dispatcher.BeginInvoke` で `_workspaceWindow.HandleCaptureCompletedAsync(e.SavedFilePath)` を呼び出す。
- **`ApplyUpdatedSettings` の最適化**:
  - 直接 `_workspaceViewModel?.Refresh()` を呼ばず、`_workspaceWindow?.RefreshOnSettingsChangedAsync()`（ウィンドウ未生成時は `_workspaceViewModel?.MarkDirty()`）を呼び出すように変更し、非表示中の不要な全件走査を抑制しつつ表示中の保存先変更へも追従させる。

### 2.8 単体テスト（`tests/NoteShot.Tests/`）
- **`tests/NoteShot.Tests/WorkspaceItemViewModelTests.cs`（新規作成）**:
  - 一時読み込み失敗（`null` 返却および例外送出）後に `EnsureThumbnailLoadedAsync()` を再実行すると正常に読み込まれること（「読込中...」固着解消）。
  - `ReleaseThumbnail()` で `Thumbnail` が `null` 解放され、進行中読み込みがキャンセルされ、遅延完了した結果も再代入されないこと。
  - 解放後の再呼び出しで再読み込みできること。
- **`tests/NoteShot.Tests/ThumbnailLoaderServiceTests.cs`（新規作成）**:
  - `maxCacheEntries` 上限を超えて読み込んだ際に `CachedEntryCount` が上限以内に収まり、`WorkspaceItemViewModel.ReleaseThumbnail()` 併用時に退避済み `BitmapSource` が `WeakReference` で GC 回収可能であること。
  - ファイル一時ロックによる読み込み失敗後、ロック解除後の再試行で正常にデコード・キャッシュされること。
  - キャンセル済みトークンで例外を送出せず安全に `null` を返すこと。
- **`tests/NoteShot.Tests/WorkspaceWatcherCoalescerTests.cs`（新規作成）**:
  - 撮影完了・リネーム・削除の自己操作イベントが先行・後続いずれの順序でも重複リフレッシュを抑制すること。
  - 撮影直後の外部削除など異なる変更種別は抑制されずに検知されること。
  - 未対応拡張子（`.txt`, `.tmp` 等）が無視され、抑制ウィンドウ経過後は同一パスでも再検知されること。
- **`tests/NoteShot.Tests/WorkspaceViewModelTests.cs`（編集）**:
  - `IsDirty` / `MarkDirty()` / `RefreshAsync()` / `RefreshIfDirtyAsync()`（クリーン時スキップ、ダーティ時更新、保存先変更・日付跨ぎ検知）を検証。
  - 非表示中の連続 `HandleCaptureCompletedAsync` で `LoadItems` が一度も呼ばれないことを検証。
  - 表示中の通常撮影で `TryLoadItem` による差分反映が行われ、`LoadItems`（全件走査）が呼ばれないこと、同一 `CacheKey` 既反映時は再構築しないこと、保持上限有効時は `RefreshAsync` へフォールバックすることを検証。
  - `ReleaseAllThumbnails()` により保持中の全アイテムの `Thumbnail` が解放されることを検証。
- **`tests/NoteShot.Tests/CaptureCoordinatorTests.cs`（編集）**:
  - `FakeWorkspaceService` に `TryLoadItem` 実装を追加する。

---

## 3. 検証計画
- `dotnet build NoteShot.sln`: 警告 0・エラー 0 でビルド成功すること。
- `dotnet test NoteShot.sln`: 既存テストおよび新規追加テストを含む全件が 100% PASS すること。

---

## 4. バージョン・ドキュメント更新方針（PR 準備時）
- 性能・メモリ改善およびバグ修正のため、PR 準備時に `Directory.Build.props` のバージョン 4 項目（`Version`, `InformationalVersion`, `AssemblyVersion`, `FileVersion`）を `0.9.2` → `0.9.3`（`0.9.3.0`）へパッチインクリメントする。
- `CHANGELOG.md` にエンドユーザー向けの改善・修正項目を追記する（内部クラス名・ファイル名等の開発者向け実装詳細は記述しない）。
- 実装完了時に `docs/basic_design.md` および `docs/PROJECT.md` の更新要否を確認し、必要に応じて同期更新する。
