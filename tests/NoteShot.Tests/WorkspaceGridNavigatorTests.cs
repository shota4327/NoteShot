using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceGridNavigator"/> の矢印キー選択移動および行インデックス解決に関する単体テストです。
/// </summary>
public sealed class WorkspaceGridNavigatorTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(9));

    /// <summary>
    /// 履歴が空の場合はどの方向へ移動しても <see langword="null"/> が返ることを検証します。
    /// </summary>
    [Theory]
    [InlineData(WorkspaceNavigationDirection.Left)]
    [InlineData(WorkspaceNavigationDirection.Right)]
    [InlineData(WorkspaceNavigationDirection.Up)]
    [InlineData(WorkspaceNavigationDirection.Down)]
    public void FindNextSelection_WhenRowsEmpty_ReturnsNull(WorkspaceNavigationDirection direction)
    {
        WorkspaceItemViewModel? next = WorkspaceGridNavigator.FindNextSelection([], null, direction);

        Assert.Null(next);
    }

    /// <summary>
    /// 未選択状態でいずれかの矢印キーを押下すると先頭アイテムが選択されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(WorkspaceNavigationDirection.Left)]
    [InlineData(WorkspaceNavigationDirection.Right)]
    [InlineData(WorkspaceNavigationDirection.Up)]
    [InlineData(WorkspaceNavigationDirection.Down)]
    public void FindNextSelection_WhenSelectionIsNull_SelectsFirstItem(WorkspaceNavigationDirection direction)
    {
        List<WorkspaceItemViewModel> items = CreateItems(3);
        IReadOnlyList<WorkspaceDisplayRow> rows =
        [
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Today, "今日", 3),
            new WorkspaceThumbnailRow([items[0], items[1], items[2]])
        ];

        WorkspaceItemViewModel? next = WorkspaceGridNavigator.FindNextSelection(rows, null, direction);

        Assert.Same(items[0], next);
    }

    /// <summary>
    /// 左右移動で同一行内の移動、行末／行頭での日付グループを跨いだ折り返し、先頭・末尾のクランプが機能することを検証します。
    /// </summary>
    [Fact]
    public void FindNextSelection_LeftAndRight_WrapAcrossRowsAndDateGroupsWithClamping()
    {
        List<WorkspaceItemViewModel> items = CreateItems(5);
        IReadOnlyList<WorkspaceDisplayRow> rows =
        [
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Today, "今日", 3),
            new WorkspaceThumbnailRow([items[0], items[1]]),
            new WorkspaceThumbnailRow([items[2]]),
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Yesterday, "昨日", 2),
            new WorkspaceThumbnailRow([items[3], items[4]])
        ];

        // 先頭から左は先頭のまま
        Assert.Same(items[0], WorkspaceGridNavigator.FindNextSelection(rows, items[0], WorkspaceNavigationDirection.Left));
        // 同一行右移動
        Assert.Same(items[1], WorkspaceGridNavigator.FindNextSelection(rows, items[0], WorkspaceNavigationDirection.Right));
        // 行末から次行先頭へ折り返し
        Assert.Same(items[2], WorkspaceGridNavigator.FindNextSelection(rows, items[1], WorkspaceNavigationDirection.Right));
        // 見出し行を跨いで次グループ先頭へ折り返し
        Assert.Same(items[3], WorkspaceGridNavigator.FindNextSelection(rows, items[2], WorkspaceNavigationDirection.Right));
        // グループを跨いで前行末尾へ折り返し
        Assert.Same(items[2], WorkspaceGridNavigator.FindNextSelection(rows, items[3], WorkspaceNavigationDirection.Left));
        // 末尾から右は末尾のまま
        Assert.Same(items[4], WorkspaceGridNavigator.FindNextSelection(rows, items[4], WorkspaceNavigationDirection.Right));
    }

    /// <summary>
    /// 上下移動で列位置が維持され、列数が少ない行では末尾列へクランプし、最上段・最下段で留まることを検証します。
    /// </summary>
    [Fact]
    public void FindNextSelection_UpAndDown_MaintainsColumnOrClampsToRowEnd()
    {
        List<WorkspaceItemViewModel> items = CreateItems(6);
        // 行構成: [0, 1, 2], [3], [4, 5]
        IReadOnlyList<WorkspaceDisplayRow> rows =
        [
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Today, "今日", 4),
            new WorkspaceThumbnailRow([items[0], items[1], items[2]]),
            new WorkspaceThumbnailRow([items[3]]),
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Yesterday, "昨日", 2),
            new WorkspaceThumbnailRow([items[4], items[5]])
        ];

        // 最上段で上は留まる
        Assert.Same(items[2], WorkspaceGridNavigator.FindNextSelection(rows, items[2], WorkspaceNavigationDirection.Up));
        // 列 2 から列数 1 の行へ下移動すると列 0 へクランプ
        Assert.Same(items[3], WorkspaceGridNavigator.FindNextSelection(rows, items[2], WorkspaceNavigationDirection.Down));
        // 列 1 から最終行へ2段階移動
        WorkspaceItemViewModel? step1 = WorkspaceGridNavigator.FindNextSelection(rows, items[1], WorkspaceNavigationDirection.Down);
        Assert.Same(items[3], step1);
        WorkspaceItemViewModel? step2 = WorkspaceGridNavigator.FindNextSelection(rows, step1, WorkspaceNavigationDirection.Down);
        Assert.Same(items[4], step2);
        // 最終行で下は留まる
        Assert.Same(items[5], WorkspaceGridNavigator.FindNextSelection(rows, items[5], WorkspaceNavigationDirection.Down));
        // 最終行の列 1 から 1 列しかない前行へ上移動し、さらに上移動すると列 0 になる
        WorkspaceItemViewModel? up1 = WorkspaceGridNavigator.FindNextSelection(rows, items[5], WorkspaceNavigationDirection.Up);
        Assert.Same(items[3], up1);
        WorkspaceItemViewModel? up2 = WorkspaceGridNavigator.FindNextSelection(rows, up1, WorkspaceNavigationDirection.Up);
        Assert.Same(items[0], up2);
    }

    /// <summary>
    /// <see cref="WorkspaceGridNavigator.FindDisplayRowIndex"/> が見出し行を含む表示行上の正しいインデックスを返すことを検証します。
    /// </summary>
    [Fact]
    public void FindDisplayRowIndex_ReturnsExpectedIndexOrMinusOne()
    {
        List<WorkspaceItemViewModel> items = CreateItems(4);
        IReadOnlyList<WorkspaceDisplayRow> rows =
        [
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Today, "今日", 2),
            new WorkspaceThumbnailRow([items[0], items[1]]),
            new WorkspaceGroupHeaderRow(WorkspaceDateGroup.Yesterday, "昨日", 1),
            new WorkspaceThumbnailRow([items[2]])
        ];

        Assert.Equal(-1, WorkspaceGridNavigator.FindDisplayRowIndex(rows, null));
        Assert.Equal(-1, WorkspaceGridNavigator.FindDisplayRowIndex(rows, items[3]));
        Assert.Equal(1, WorkspaceGridNavigator.FindDisplayRowIndex(rows, items[0]));
        Assert.Equal(1, WorkspaceGridNavigator.FindDisplayRowIndex(rows, items[1]));
        Assert.Equal(3, WorkspaceGridNavigator.FindDisplayRowIndex(rows, items[2]));
    }

    private static List<WorkspaceItemViewModel> CreateItems(int count)
    {
        var loader = new DummyThumbnailLoader();
        var result = new List<WorkspaceItemViewModel>(count);
        for (int i = 0; i < count; i++)
        {
            var item = new WorkspaceItem(
                $@"C:\Captures\20261214_12000{i}_Shot{i}.png",
                $"20261214_12000{i}_Shot{i}.png",
                $"20261214_12000{i}_Shot{i}",
                $"Shot{i}",
                ".png",
                FixedNow.AddMinutes(-i),
                1024,
                FixedNow.UtcDateTime);
            result.Add(new WorkspaceItemViewModel(item, loader));
        }

        return result;
    }

    private sealed class DummyThumbnailLoader : IThumbnailLoaderService
    {
        public Task<System.Windows.Media.Imaging.BitmapSource?> LoadThumbnailAsync(
            WorkspaceItem item,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<System.Windows.Media.Imaging.BitmapSource?>(null);

        public void Invalidate(string filePath)
        {
        }

        public void ClearCache()
        {
        }

        public void Dispose()
        {
        }
    }
}
