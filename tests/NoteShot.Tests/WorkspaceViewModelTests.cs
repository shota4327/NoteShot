using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceViewModel"/> の履歴読み込み・グループ構築・ファイル操作コマンドに関する単体テストです。
/// </summary>
public sealed class WorkspaceViewModelTests
{
    private static readonly TimeSpan Jst = TimeSpan.FromHours(9);
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 11, 21, 0, 0, Jst);

    /// <summary>
    /// 履歴読み込みによってグループ表示行および件数・空状態フラグが更新されることを検証します。
    /// </summary>
    [Fact]
    public void Refresh_UpdatesDisplayRowsAndEmptyState()
    {
        var workspace = new FakeWorkspaceService(
        [
            CreateItem(@"C:\Captures\20261211_200000_Login.png", "Login", FixedNow.AddHours(-1)),
            CreateItem(@"C:\Captures\20261210_180000_Dashboard.png", "Dashboard", FixedNow.AddDays(-1))
        ]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _);

        viewModel.Refresh();

        Assert.Equal(2, viewModel.TotalItemCount);
        Assert.False(viewModel.IsEmpty);
        Assert.Equal(4, viewModel.DisplayRows.Count);
        WorkspaceGroupHeaderRow todayHeader = Assert.IsType<WorkspaceGroupHeaderRow>(viewModel.DisplayRows[0]);
        Assert.Equal("今日", todayHeader.Title);
        WorkspaceGroupHeaderRow yesterdayHeader = Assert.IsType<WorkspaceGroupHeaderRow>(viewModel.DisplayRows[2]);
        Assert.Equal("昨日", yesterdayHeader.Title);

        var emptyWorkspace = new FakeWorkspaceService([]);
        WorkspaceViewModel emptyViewModel = CreateViewModel(emptyWorkspace, out _, out _, out _);
        emptyViewModel.Refresh();

        Assert.Equal(0, emptyViewModel.TotalItemCount);
        Assert.True(emptyViewModel.IsEmpty);
        Assert.Empty(emptyViewModel.DisplayRows);
    }

    /// <summary>
    /// 開く・クリップボードコピー・エクスプローラー表示・領域撮影要求の各コマンドが連携サービスを呼び出すことを検証します。
    /// </summary>
    [Fact]
    public void ItemActionCommands_InvokeExpectedServices()
    {
        WorkspaceItem item = CreateItem(@"C:\Captures\20261211_200000_Sample.png", "Sample", FixedNow);
        var workspace = new FakeWorkspaceService([item]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out FakeThumbnailLoader loader, out FakeClipboardService clipboard, out FakeExternalLauncherService launcher);

        viewModel.Refresh();
        WorkspaceThumbnailRow row = Assert.IsType<WorkspaceThumbnailRow>(viewModel.DisplayRows[1]);
        WorkspaceItemViewModel itemVm = row.Items[0];
        viewModel.SelectItem(itemVm);

        viewModel.OpenItem();
        viewModel.CopyImage();
        viewModel.RevealInExplorer();

        bool captureRequested = false;
        bool openSettingsRequested = false;
        viewModel.CaptureRegionRequested += (_, _) => captureRequested = true;
        viewModel.OpenSettingsRequested += (_, _) => openSettingsRequested = true;
        viewModel.RequestCaptureRegion();
        viewModel.RequestOpenSettings();

        Assert.Equal(item.FilePath, launcher.LastOpenedFile);
        Assert.Equal(item.FilePath, clipboard.LastCopiedImageFile);
        Assert.Equal(item.FilePath, launcher.LastRevealedFile);
        Assert.True(captureRequested);
        Assert.True(openSettingsRequested);
        Assert.Empty(loader.InvalidatedPaths);
    }

    /// <summary>
    /// 遅延キャプチャ要求コマンドが 3 / 5 / 10 秒のみを許可し、それ以外の値を既定 3 秒へ正規化して通知することを検証します。
    /// </summary>
    [Theory]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(1, 3)]
    [InlineData(7, 3)]
    [InlineData(30, 3)]
    public void RequestDelayedCapture_NormalizesSecondsAndRaisesEvent(int inputSeconds, int expectedSeconds)
    {
        var workspace = new FakeWorkspaceService([]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _);
        int? receivedSeconds = null;
        viewModel.CaptureDelayedRequested += (_, seconds) => receivedSeconds = seconds;

        viewModel.RequestDelayedCapture(inputSeconds);

        Assert.Equal(expectedSeconds, receivedSeconds);
    }

    /// <summary>
    /// インライン名前変更と削除コマンドでキャッシュ無効化・状態更新・ごみ箱フラグ伝搬が行われることを検証します。
    /// </summary>
    [Fact]
    public void RenameAndDeleteCommands_InvalidateCacheAndUpdateList()
    {
        WorkspaceItem first = CreateItem(@"C:\Captures\20261211_200000_First.png", "First", FixedNow);
        WorkspaceItem second = CreateItem(@"C:\Captures\20261211_190000_Second.png", "Second", FixedNow.AddHours(-1));
        var workspace = new FakeWorkspaceService([first, second]);
        var settings = new AppSettings { DeleteToRecycleBin = true };
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out FakeThumbnailLoader loader, out _, out _, settings);

        viewModel.Refresh();
        WorkspaceThumbnailRow row = Assert.IsType<WorkspaceThumbnailRow>(viewModel.DisplayRows[1]);
        WorkspaceItemViewModel targetVm = row.Items[0];

        viewModel.BeginRename(targetVm);
        Assert.True(targetVm.IsRenaming);
        targetVm.EditingName = "RenamedShot";

        viewModel.CommitRename(targetVm);

        Assert.False(targetVm.IsRenaming);
        Assert.Contains(first.FilePath, loader.InvalidatedPaths);
        Assert.NotNull(viewModel.SelectedItem);
        Assert.Equal("RenamedShot.png", viewModel.SelectedItem.FileName);

        string renamedPath = viewModel.SelectedItem.Item.FilePath;
        viewModel.DeleteItem();

        Assert.Equal(renamedPath, workspace.LastDeletedPath);
        Assert.True(workspace.LastMoveToRecycleBin);
        Assert.Equal(1, viewModel.TotalItemCount);
        Assert.NotNull(viewModel.SelectedItem);
        Assert.Equal(second.FilePath, viewModel.SelectedItem.Item.FilePath);
    }

    /// <summary>
    /// ダーティ状態管理および RefreshAsync / RefreshIfDirtyAsync（保存先変更・日付跨ぎ含む）の挙動を検証します。
    /// </summary>
    [Fact]
    public async Task RefreshIfDirtyAsync_RefreshesOnlyWhenDirtyOrContextChanged()
    {
        WorkspaceItem item = CreateItem(@"C:\Captures\20261211_200000_Sample.png", "Sample", FixedNow);
        var workspace = new FakeWorkspaceService([item]);
        string saveDirectory = @"C:\Captures";
        DateTimeOffset currentNow = FixedNow;
        WorkspaceViewModel viewModel = CreateViewModel(
            workspace,
            out _,
            out _,
            out _,
            saveDirectoryAccessor: () => saveDirectory,
            clock: () => currentNow);

        Assert.True(viewModel.IsDirty);

        await viewModel.RefreshIfDirtyAsync();
        Assert.False(viewModel.IsDirty);
        Assert.Equal(1, workspace.LoadItemsCallCount);

        // クリーン状態では全件スキャンが走らない
        await viewModel.RefreshIfDirtyAsync();
        Assert.Equal(1, workspace.LoadItemsCallCount);

        // 明示的ダーティ化で再読み込みされる
        viewModel.MarkDirty();
        Assert.True(viewModel.IsDirty);
        await viewModel.RefreshIfDirtyAsync();
        Assert.False(viewModel.IsDirty);
        Assert.Equal(2, workspace.LoadItemsCallCount);

        // 保存先フォルダ変更でダーティ扱いとなる
        saveDirectory = @"C:\Captures2";
        Assert.True(viewModel.IsDirty);
        await viewModel.RefreshIfDirtyAsync();
        Assert.False(viewModel.IsDirty);
        Assert.Equal(3, workspace.LoadItemsCallCount);

        // 日付跨ぎ（「今日」→「昨日」境界変化）でもダーティ扱いとなる
        currentNow = FixedNow.AddDays(1);
        Assert.True(viewModel.IsDirty);
        await viewModel.RefreshIfDirtyAsync();
        Assert.False(viewModel.IsDirty);
        Assert.Equal(4, workspace.LoadItemsCallCount);
    }

    /// <summary>
    /// 非表示中の連続撮影完了ではディレクトリ全走査を行わずダーティ状態のみ記録し、次回表示時に 1 回だけ最新化することを検証します。
    /// </summary>
    [Fact]
    public async Task HandleCaptureCompletedAsync_WhenHidden_MarksDirtyWithoutScanningUntilShown()
    {
        WorkspaceItem initial = CreateItem(@"C:\Captures\20261211_190000_Initial.png", "Initial", FixedNow.AddHours(-1));
        WorkspaceItem firstShot = CreateItem(@"C:\Captures\20261211_200000_Shot1.png", "Shot1", FixedNow);
        WorkspaceItem secondShot = CreateItem(@"C:\Captures\20261211_201000_Shot2.png", "Shot2", FixedNow.AddMinutes(10));
        var workspace = new FakeWorkspaceService([initial]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _);

        await viewModel.RefreshAsync();
        Assert.Equal(1, workspace.LoadItemsCallCount);

        workspace.AddItem(firstShot);
        workspace.AddItem(secondShot);

        bool firstUpdated = await viewModel.HandleCaptureCompletedAsync(firstShot.FilePath, isWorkspaceVisible: false);
        bool secondUpdated = await viewModel.HandleCaptureCompletedAsync(secondShot.FilePath, isWorkspaceVisible: false);

        Assert.False(firstUpdated);
        Assert.False(secondUpdated);
        Assert.True(viewModel.IsDirty);
        Assert.Equal(1, workspace.LoadItemsCallCount);
        Assert.Equal(0, workspace.TryLoadItemCallCount);

        await viewModel.RefreshIfDirtyAsync();
        Assert.False(viewModel.IsDirty);
        Assert.Equal(2, workspace.LoadItemsCallCount);
        Assert.Equal(3, viewModel.TotalItemCount);
    }

    /// <summary>
    /// 表示中の通常撮影では TryLoadItem で差分挿入して全件スキャンを回避し、同一 CacheKey の重複反映や保持上限時は適切に処理することを検証します。
    /// </summary>
    [Fact]
    public async Task HandleCaptureCompletedAsync_WhenVisible_UsesIncrementalUpdateAndHandlesDeduplicationAndPruneFallback()
    {
        WorkspaceItem initial = CreateItem(@"C:\Captures\20261211_190000_Initial.png", "Initial", FixedNow.AddHours(-1));
        WorkspaceItem shot = CreateItem(@"C:\Captures\20261211_200000_Shot.png", "Shot", FixedNow);
        var workspace = new FakeWorkspaceService([initial]);
        var settings = new AppSettings();
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _, settings);

        await viewModel.RefreshAsync();
        Assert.Equal(1, workspace.LoadItemsCallCount);

        int localChangeNotificationCount = 0;
        viewModel.LocalFileChanged += (_, _) => localChangeNotificationCount++;

        workspace.AddItem(shot);
        bool updated = await viewModel.HandleCaptureCompletedAsync(shot.FilePath, isWorkspaceVisible: true);

        Assert.True(updated);
        Assert.Equal(1, workspace.LoadItemsCallCount);
        Assert.Equal(1, workspace.TryLoadItemCallCount);
        Assert.Equal(1, localChangeNotificationCount);
        Assert.Equal(2, viewModel.TotalItemCount);

        // 同一 CacheKey 既反映時は再構築しない
        int displayRowsChangedCount = 0;
        viewModel.DisplayRows.CollectionChanged += (_, _) => displayRowsChangedCount++;
        bool duplicateUpdated = await viewModel.HandleCaptureCompletedAsync(shot.FilePath, isWorkspaceVisible: true);

        Assert.False(duplicateUpdated);
        Assert.Equal(0, displayRowsChangedCount);
        Assert.Equal(1, workspace.LoadItemsCallCount);

        // 保持上限設定が有効な場合は削除反映のため RefreshAsync へフォールバックする
        settings.MaxHistoryCount = 10;
        bool pruneFallbackUpdated = await viewModel.HandleCaptureCompletedAsync(shot.FilePath, isWorkspaceVisible: true);

        Assert.True(pruneFallbackUpdated);
        Assert.Equal(2, workspace.LoadItemsCallCount);
    }

    /// <summary>
    /// ReleaseAllThumbnails により保持中の全アイテムのサムネイル参照が解放されることを検証します。
    /// </summary>
    [Fact]
    public async Task ReleaseAllThumbnails_ClearsLoadedThumbnailsOnAllItems()
    {
        WorkspaceItem first = CreateItem(@"C:\Captures\20261211_200000_First.png", "First", FixedNow);
        WorkspaceItem second = CreateItem(@"C:\Captures\20261211_190000_Second.png", "Second", FixedNow.AddHours(-1));
        var workspace = new FakeWorkspaceService([first, second]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out FakeThumbnailLoader loader, out _, out _);

        byte[] pixels = new byte[2 * 2 * 4];
        BitmapSource bitmap = BitmapSource.Create(2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 8);
        bitmap.Freeze();
        loader.BitmapToReturn = bitmap;

        await viewModel.RefreshAsync();
        WorkspaceThumbnailRow row = Assert.IsType<WorkspaceThumbnailRow>(viewModel.DisplayRows[1]);
        foreach (WorkspaceItemViewModel itemVm in row.Items)
        {
            await itemVm.EnsureThumbnailLoadedAsync();
            Assert.NotNull(itemVm.Thumbnail);
        }

        viewModel.ReleaseAllThumbnails();

        foreach (WorkspaceItemViewModel itemVm in row.Items)
        {
            Assert.Null(itemVm.Thumbnail);
        }
    }

    /// <summary>
    /// MoveSelection によりグリッド上で選択が移動し、IsSelected 状態と表示行インデックスが連動することを検証します。
    /// </summary>
    [Fact]
    public void MoveSelection_UpdatesSelectedItemAndIsSelectedAcrossRows()
    {
        WorkspaceItem item1 = CreateItem(@"C:\Captures\20261211_200000_One.png", "One", FixedNow);
        WorkspaceItem item2 = CreateItem(@"C:\Captures\20261211_190000_Two.png", "Two", FixedNow.AddHours(-1));
        WorkspaceItem item3 = CreateItem(@"C:\Captures\20261210_180000_Three.png", "Three", FixedNow.AddDays(-1));
        var workspace = new FakeWorkspaceService([item1, item2, item3]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _);

        viewModel.Refresh();

        WorkspaceItemViewModel? first = viewModel.MoveSelection(WorkspaceNavigationDirection.Right);
        Assert.NotNull(first);
        Assert.Equal(item1.FilePath, first.Item.FilePath);
        Assert.True(first.IsSelected);
        Assert.Equal(1, viewModel.FindDisplayRowIndex(first));

        WorkspaceItemViewModel? second = viewModel.MoveSelection(WorkspaceNavigationDirection.Right);
        Assert.NotNull(second);
        Assert.Equal(item2.FilePath, second.Item.FilePath);
        Assert.False(first.IsSelected);
        Assert.True(second.IsSelected);

        WorkspaceItemViewModel? third = viewModel.MoveSelection(WorkspaceNavigationDirection.Down);
        Assert.NotNull(third);
        Assert.Equal(item3.FilePath, third.Item.FilePath);
        Assert.Equal(3, viewModel.FindDisplayRowIndex(third));
    }

    /// <summary>
    /// CopyImage の成功時・失敗時に適切な視覚フィードバックが設定され、連続コピー時も FeedbackRaised が発火することを検証します。
    /// </summary>
    [Fact]
    public void CopyImage_RaisesSuccessAndErrorFeedback()
    {
        WorkspaceItem item = CreateItem(@"C:\Captures\20261211_200000_Sample.png", "Sample", FixedNow);
        var workspace = new FakeWorkspaceService([item]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out FakeClipboardService clipboard, out _);

        viewModel.Refresh();
        WorkspaceThumbnailRow row = Assert.IsType<WorkspaceThumbnailRow>(viewModel.DisplayRows[1]);
        viewModel.SelectItem(row.Items[0]);

        var raised = new List<WorkspaceFeedbackMessage>();
        viewModel.FeedbackRaised += (_, msg) => raised.Add(msg);

        viewModel.CopyImage();
        Assert.True(viewModel.HasFeedback);
        Assert.True(viewModel.IsSuccessFeedback);
        Assert.False(viewModel.IsErrorFeedback);
        Assert.Equal("クリップボードにコピーしました", viewModel.FeedbackMessage);

        // 同一メッセージでも連続コピー時にイベントが再通知される
        viewModel.CopyImage();
        Assert.Equal(2, raised.Count);

        clipboard.CopyImageResult = false;
        viewModel.CopyImage();
        Assert.True(viewModel.IsErrorFeedback);
        Assert.Equal("クリップボードへのコピーに失敗しました。", viewModel.FeedbackMessage);

        viewModel.ClearFeedback();
        Assert.False(viewModel.HasFeedback);
        Assert.Equal(WorkspaceFeedbackSeverity.None, viewModel.FeedbackSeverity);
    }

    /// <summary>
    /// CommitRename 失敗時に ErrorMessage（空時はフォールバック）がエラーフィードバックとして通知され、編集文字列が復元されることを検証します。
    /// </summary>
    [Fact]
    public void CommitRename_WhenFailed_ShowsErrorFeedbackAndRestoresEditingName()
    {
        WorkspaceItem item = CreateItem(@"C:\Captures\20261211_200000_Sample.png", "Sample", FixedNow);
        var workspace = new FakeWorkspaceService([item]);
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _);

        viewModel.Refresh();
        WorkspaceThumbnailRow row = Assert.IsType<WorkspaceThumbnailRow>(viewModel.DisplayRows[1]);
        WorkspaceItemViewModel itemVm = row.Items[0];

        viewModel.BeginRename(itemVm);
        itemVm.EditingName = "Duplicate";
        workspace.NextRenameFailureMessage = "同じ名前のファイルが既に存在します。";

        viewModel.CommitRename(itemVm);

        Assert.False(itemVm.IsRenaming);
        Assert.Equal(item.DisplayName, itemVm.EditingName);
        Assert.True(viewModel.IsErrorFeedback);
        Assert.Equal("同じ名前のファイルが既に存在します。", viewModel.FeedbackMessage);

        // ErrorMessage が空の場合はフォールバック文言が表示される
        viewModel.BeginRename(itemVm);
        itemVm.EditingName = "Invalid";
        workspace.NextRenameFailureMessage = string.Empty;

        viewModel.CommitRename(itemVm);

        Assert.True(viewModel.IsErrorFeedback);
        Assert.Equal("ファイル名を変更できませんでした。", viewModel.FeedbackMessage);

        // リネーム成功時には前回のエラーフィードバックがクリアされる
        viewModel.BeginRename(itemVm);
        itemVm.EditingName = "ValidName";
        workspace.NextRenameFailureMessage = null;

        viewModel.CommitRename(itemVm);

        Assert.False(viewModel.HasFeedback);
    }

    /// <summary>
    /// ピン留め切替・リセットおよび自動クローズ設定同期の挙動を検証します。
    /// </summary>
    [Fact]
    public void PinAndAutoHideSync_RespectEnableSettingAndResetState()
    {
        var workspace = new FakeWorkspaceService([]);
        var settings = new AppSettings { EnableWorkspaceAutoHide = true };
        WorkspaceViewModel viewModel = CreateViewModel(workspace, out _, out _, out _, settings);

        Assert.True(viewModel.IsAutoHideEnabled);
        Assert.False(viewModel.IsPinned);

        viewModel.TogglePin();
        Assert.True(viewModel.IsPinned);
        Assert.True(viewModel.IsSuccessFeedback);

        viewModel.ResetPin();
        Assert.False(viewModel.IsPinned);

        // 自動クローズ無効化時はピン留めも自動解除され、TogglePin は無効となる
        viewModel.TogglePin();
        Assert.True(viewModel.IsPinned);
        settings.EnableWorkspaceAutoHide = false;
        viewModel.SyncAutoHideSetting();

        Assert.False(viewModel.IsAutoHideEnabled);
        Assert.False(viewModel.IsPinned);

        viewModel.TogglePin();
        Assert.False(viewModel.IsPinned);
    }

    /// <summary>
    /// QRコード自動読み取りトグルボタンの ON/OFF 切替、保存失敗時ロールバック、および設定同期の挙動を検証します。
    /// </summary>
    [Fact]
    public void ToggleQrAutoRead_UpdatesStatePersistsAndHandlesSaveFailure()
    {
        var workspace = new FakeWorkspaceService([]);
        var settings = new AppSettings { EnableQrAutoRead = true, EnableWorkspaceAutoHide = true };
        bool nextUpdateResult = true;
        var savedStates = new List<bool>();
        WorkspaceViewModel viewModel = CreateViewModel(
            workspace,
            out _,
            out _,
            out _,
            settings,
            qrAutoReadUpdater: enabled =>
            {
                savedStates.Add(enabled);
                if (nextUpdateResult)
                {
                    settings.EnableQrAutoRead = enabled;
                }

                return nextUpdateResult;
            });

        Assert.True(viewModel.IsQrAutoReadEnabled);
        Assert.Equal("QR読取 ON", viewModel.QrAutoReadButtonLabel);

        viewModel.ToggleQrAutoRead();
        Assert.False(viewModel.IsQrAutoReadEnabled);
        Assert.Equal("QR読取 OFF", viewModel.QrAutoReadButtonLabel);
        Assert.True(viewModel.IsSuccessFeedback);
        Assert.Equal("QRコード自動読み取りをオフにしました", viewModel.FeedbackMessage);
        Assert.Equal([false], savedStates);

        // 保存失敗時は元の OFF 状態を維持し、エラーフィードバックを表示する
        nextUpdateResult = false;
        viewModel.ToggleQrAutoRead();
        Assert.False(viewModel.IsQrAutoReadEnabled);
        Assert.True(viewModel.IsErrorFeedback);
        Assert.Equal("設定の保存に失敗しました。", viewModel.FeedbackMessage);

        // 設定画面側からの変更も SyncSettings で同期される
        settings.EnableQrAutoRead = true;
        settings.EnableWorkspaceAutoHide = false;
        viewModel.SyncSettings();
        Assert.True(viewModel.IsQrAutoReadEnabled);
        Assert.False(viewModel.IsAutoHideEnabled);
        Assert.Equal("QR読取 ON", viewModel.QrAutoReadButtonLabel);
    }

    private static WorkspaceViewModel CreateViewModel(
        FakeWorkspaceService workspace,
        out FakeThumbnailLoader loader,
        out FakeClipboardService clipboard,
        out FakeExternalLauncherService launcher,
        AppSettings? settings = null,
        Func<string>? saveDirectoryAccessor = null,
        Func<DateTimeOffset>? clock = null,
        Func<bool, bool>? qrAutoReadUpdater = null)
    {
        loader = new FakeThumbnailLoader();
        clipboard = new FakeClipboardService();
        launcher = new FakeExternalLauncherService();
        AppSettings effectiveSettings = settings ?? new AppSettings();
        Func<string> dirAccessor = saveDirectoryAccessor ?? (() => @"C:\Captures");

        return new WorkspaceViewModel(
            workspace,
            loader,
            clipboard,
            launcher,
            () => effectiveSettings,
            _ => dirAccessor(),
            clock ?? (() => FixedNow),
            qrAutoReadUpdater);
    }

    private static WorkspaceItem CreateItem(string filePath, string title, DateTimeOffset capturedAt)
    {
        string fileName = System.IO.Path.GetFileName(filePath);
        string displayName = System.IO.Path.GetFileNameWithoutExtension(filePath);
        return new WorkspaceItem(
            filePath,
            fileName,
            displayName,
            title,
            ".png",
            capturedAt,
            2048,
            capturedAt.UtcDateTime);
    }

    private sealed class FakeWorkspaceService(IEnumerable<WorkspaceItem> initialItems) : IWorkspaceService
    {
        private readonly List<WorkspaceItem> _items = [.. initialItems];

        public int LoadItemsCallCount { get; private set; }
        public int TryLoadItemCallCount { get; private set; }
        public string? LastDeletedPath { get; private set; }
        public bool LastMoveToRecycleBin { get; private set; }
        public string? NextRenameFailureMessage { get; set; }

        public void AddItem(WorkspaceItem item) => _items.Add(item);

        public IReadOnlyList<WorkspaceItem> LoadItems(string directoryPath)
        {
            LoadItemsCallCount++;
            return _items.ToArray();
        }

        public WorkspaceItem? TryLoadItem(string filePath)
        {
            TryLoadItemCallCount++;
            return _items.FirstOrDefault(x => string.Equals(x.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
        }

        public WorkspaceRenameResult RenameItem(WorkspaceItem item, string newDisplayName)
        {
            if (NextRenameFailureMessage is not null)
            {
                return new WorkspaceRenameResult(false, null, NextRenameFailureMessage);
            }

            string newPath = $@"C:\Captures\{newDisplayName}{item.Extension}";
            var updated = item with
            {
                FilePath = newPath,
                FileName = $"{newDisplayName}{item.Extension}",
                DisplayName = newDisplayName,
                ExtractedTitle = newDisplayName
            };
            int idx = _items.FindIndex(x => x.FilePath == item.FilePath);
            if (idx >= 0)
            {
                _items[idx] = updated;
            }

            return new WorkspaceRenameResult(true, updated, null);
        }

        public bool DeleteItem(string filePath, bool moveToRecycleBin)
        {
            LastDeletedPath = filePath;
            LastMoveToRecycleBin = moveToRecycleBin;
            return _items.RemoveAll(x => x.FilePath == filePath) > 0;
        }

        public WorkspacePruneResult PruneHistory(string directoryPath, AppSettings settings, DateTimeOffset? now = null) =>
            new(0, []);
    }

    private sealed class FakeThumbnailLoader : IThumbnailLoaderService
    {
        public BitmapSource? BitmapToReturn { get; set; }
        public List<string> InvalidatedPaths { get; } = [];

        public Task<BitmapSource?> LoadThumbnailAsync(WorkspaceItem item, CancellationToken cancellationToken = default) =>
            Task.FromResult(BitmapToReturn);

        public void Invalidate(string filePath) => InvalidatedPaths.Add(filePath);

        public void ClearCache()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeClipboardService : IClipboardService
    {
        public string? LastCopiedImageFile { get; private set; }
        public bool CopyImageResult { get; set; } = true;

        public bool TrySetImage(BitmapSource image) => true;

        public bool TrySetText(string text) => true;

        public bool TrySetImageFile(string filePath)
        {
            LastCopiedImageFile = filePath;
            return CopyImageResult;
        }
    }

    private sealed class FakeExternalLauncherService : IExternalLauncherService
    {
        public string? LastOpenedFile { get; private set; }
        public string? LastRevealedFile { get; private set; }

        public bool TryOpenUrl(Uri url) => true;

        public bool TryOpenFile(string filePath)
        {
            LastOpenedFile = filePath;
            return true;
        }

        public bool TryOpenDirectory(string directoryPath) => true;

        public bool TryRevealInExplorer(string filePath)
        {
            LastRevealedFile = filePath;
            return true;
        }
    }
}
