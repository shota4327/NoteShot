using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceQueryService"/> の日付グループ分類・整列・保持上限抽出に関する単体テストです。
/// </summary>
public sealed class WorkspaceQueryServiceTests
{
    private static readonly TimeSpan Jst = TimeSpan.FromHours(9);
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 11, 21, 0, 0, Jst);

    /// <summary>
    /// 日付グループ分類が今日・昨日・今月・以前・未来日時を正しく判定することを検証します。
    /// </summary>
    [Fact]
    public void ClassifyDateGroup_AssignsExpectedBucket()
    {
        Assert.Equal(WorkspaceDateGroup.Today, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2026, 12, 11, 0, 5, 0, Jst), BaseNow));
        Assert.Equal(WorkspaceDateGroup.Today, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2026, 12, 12, 1, 0, 0, Jst), BaseNow));
        Assert.Equal(WorkspaceDateGroup.Yesterday, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2026, 12, 10, 23, 59, 59, Jst), BaseNow));
        Assert.Equal(WorkspaceDateGroup.ThisMonth, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2026, 12, 1, 10, 0, 0, Jst), BaseNow));
        Assert.Equal(WorkspaceDateGroup.Earlier, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2026, 11, 30, 23, 59, 0, Jst), BaseNow));
        Assert.Equal(WorkspaceDateGroup.Earlier, WorkspaceQueryService.ClassifyDateGroup(new DateTimeOffset(2025, 12, 11, 12, 0, 0, Jst), BaseNow));
    }

    /// <summary>
    /// 履歴アイテムが撮影日時の新しい順に整列され、空でない日付グループ単位へ分類されることを検証します。
    /// </summary>
    [Fact]
    public void GroupItems_OrdersDescendingAndGroupsByDate()
    {
        WorkspaceItem[] items =
        [
            CreateItem("20261211_100000_Editor_QR.png", "Editor_QR", new DateTimeOffset(2026, 12, 11, 10, 0, 0, Jst)),
            CreateItem("20261211_120000_Browser_Docs.png", "Browser_Docs", new DateTimeOffset(2026, 12, 11, 12, 0, 0, Jst)),
            CreateItem("20261210_090000_Editor_Log.png", "Editor_Log", new DateTimeOffset(2026, 12, 10, 9, 0, 0, Jst)),
            CreateItem("20261202_180000_Editor_会議メモ.png", "Editor_会議メモ", new DateTimeOffset(2026, 12, 2, 18, 0, 0, Jst)),
            CreateItem("20261115_140000_Editor_Old.png", "Editor_Old", new DateTimeOffset(2026, 11, 15, 14, 0, 0, Jst))
        ];

        IReadOnlyList<WorkspaceGroup> allGroups = WorkspaceQueryService.GroupItems(items, BaseNow);
        Assert.Equal(4, allGroups.Count);
        Assert.Equal([WorkspaceDateGroup.Today, WorkspaceDateGroup.Yesterday, WorkspaceDateGroup.ThisMonth, WorkspaceDateGroup.Earlier],
            allGroups.Select(static g => g.Group).ToArray());
        Assert.Equal("20261211_120000_Browser_Docs.png", allGroups[0].Items[0].FileName);
        Assert.Equal("20261211_100000_Editor_QR.png", allGroups[0].Items[1].FileName);

        IReadOnlyList<WorkspaceGroup> emptyGroups = WorkspaceQueryService.GroupItems([], BaseNow);
        Assert.Empty(emptyGroups);
    }

    /// <summary>
    /// 保持上限（無制限・件数上限・日数上限・併用）が正しく削除対象を抽出することを検証します。
    /// </summary>
    [Fact]
    public void SelectItemsToPrune_HandlesUnlimitedCountDaysAndCombinedLimits()
    {
        WorkspaceItem itemNewest = CreateItem("a.png", "a", BaseNow.AddHours(-1));
        WorkspaceItem item2Days = CreateItem("b.png", "b", BaseNow.AddDays(-2));
        WorkspaceItem item5Days = CreateItem("c.png", "c", BaseNow.AddDays(-5));
        WorkspaceItem item10Days = CreateItem("d.png", "d", BaseNow.AddDays(-10));
        WorkspaceItem[] items = [item5Days, itemNewest, item10Days, item2Days];

        Assert.Empty(WorkspaceQueryService.SelectItemsToPrune(items, null, null, BaseNow));

        IReadOnlyList<WorkspaceItem> countOnly = WorkspaceQueryService.SelectItemsToPrune(items, maxHistoryCount: 2, maxHistoryDays: null, BaseNow);
        Assert.Equal([item10Days.FilePath, item5Days.FilePath], countOnly.Select(static x => x.FilePath).ToArray());

        IReadOnlyList<WorkspaceItem> daysOnly = WorkspaceQueryService.SelectItemsToPrune(items, maxHistoryCount: null, maxHistoryDays: 3, BaseNow);
        Assert.Equal([item10Days.FilePath, item5Days.FilePath], daysOnly.Select(static x => x.FilePath).ToArray());

        IReadOnlyList<WorkspaceItem> combined = WorkspaceQueryService.SelectItemsToPrune(items, maxHistoryCount: 3, maxHistoryDays: 4, BaseNow);
        Assert.Equal([item10Days.FilePath, item5Days.FilePath], combined.Select(static x => x.FilePath).ToArray());
    }

    private static WorkspaceItem CreateItem(string fileName, string title, DateTimeOffset capturedAt)
    {
        string displayName = System.IO.Path.GetFileNameWithoutExtension(fileName);
        return new WorkspaceItem(
            $@"C:\Captures\{fileName}",
            fileName,
            displayName,
            title,
            ".png",
            capturedAt,
            1024,
            capturedAt.UtcDateTime);
    }
}
