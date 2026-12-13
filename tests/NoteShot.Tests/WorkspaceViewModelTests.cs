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

    private static WorkspaceViewModel CreateViewModel(
        FakeWorkspaceService workspace,
        out FakeThumbnailLoader loader,
        out FakeClipboardService clipboard,
        out FakeExternalLauncherService launcher,
        AppSettings? settings = null)
    {
        loader = new FakeThumbnailLoader();
        clipboard = new FakeClipboardService();
        launcher = new FakeExternalLauncherService();
        AppSettings effectiveSettings = settings ?? new AppSettings();

        return new WorkspaceViewModel(
            workspace,
            loader,
            clipboard,
            launcher,
            () => effectiveSettings,
            _ => @"C:\Captures",
            () => FixedNow);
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

        public string? LastDeletedPath { get; private set; }
        public bool LastMoveToRecycleBin { get; private set; }

        public IReadOnlyList<WorkspaceItem> LoadItems(string directoryPath) => _items.ToArray();

        public WorkspaceRenameResult RenameItem(WorkspaceItem item, string newDisplayName)
        {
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
        public List<string> InvalidatedPaths { get; } = [];

        public Task<BitmapSource?> LoadThumbnailAsync(WorkspaceItem item, CancellationToken cancellationToken = default) =>
            Task.FromResult<BitmapSource?>(null);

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

        public bool TrySetImage(BitmapSource image) => true;

        public bool TrySetText(string text) => true;

        public bool TrySetImageFile(string filePath)
        {
            LastCopiedImageFile = filePath;
            return true;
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
