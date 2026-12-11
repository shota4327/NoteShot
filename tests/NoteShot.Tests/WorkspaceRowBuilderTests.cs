using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceRowBuilder"/> の列数計算および仮想化行分割に関する単体テストです。
/// </summary>
public sealed class WorkspaceRowBuilderTests
{
    /// <summary>
    /// ビューポート幅に応じた列数算出と最小・異常値ガードを検証します。
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-100, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(380, 1)]
    [InlineData(480, 2)]
    [InlineData(700, 3)]
    [InlineData(3000, WorkspaceRowBuilder.MaxColumns)]
    public void CalculateColumnsPerRow_ReturnsClampedColumnCount(double viewportWidth, int expectedColumns)
    {
        int columns = WorkspaceRowBuilder.CalculateColumnsPerRow(viewportWidth);
        Assert.Equal(expectedColumns, columns);
    }

    /// <summary>
    /// 日付グループがヘッダー行と指定列数のカード行へ正しく分割されることを検証します。
    /// </summary>
    [Fact]
    public void BuildRows_SplitsGroupsIntoHeadersAndChunkedThumbnailRows()
    {
        using var loader = new ThumbnailLoaderService();
        DateTimeOffset now = new(2026, 12, 11, 21, 0, 0, TimeSpan.FromHours(9));
        WorkspaceGroup[] groups =
        [
            new(
                WorkspaceDateGroup.Today,
                "今日",
                [
                    CreateItem("1.png", now),
                    CreateItem("2.png", now.AddMinutes(-1)),
                    CreateItem("3.png", now.AddMinutes(-2))
                ]),
            new(
                WorkspaceDateGroup.Yesterday,
                "昨日",
                [
                    CreateItem("4.png", now.AddDays(-1))
                ])
        ];

        IReadOnlyList<WorkspaceDisplayRow> rows = WorkspaceRowBuilder.BuildRows(
            groups,
            item => new WorkspaceItemViewModel(item, loader),
            columnsPerRow: 2);

        Assert.Equal(5, rows.Count);

        WorkspaceGroupHeaderRow todayHeader = Assert.IsType<WorkspaceGroupHeaderRow>(rows[0]);
        Assert.Equal("今日", todayHeader.Title);
        Assert.Equal(3, todayHeader.ItemCount);

        WorkspaceThumbnailRow todayRow1 = Assert.IsType<WorkspaceThumbnailRow>(rows[1]);
        Assert.Equal(2, todayRow1.Items.Count);

        WorkspaceThumbnailRow todayRow2 = Assert.IsType<WorkspaceThumbnailRow>(rows[2]);
        Assert.Single(todayRow2.Items);

        WorkspaceGroupHeaderRow yesterdayHeader = Assert.IsType<WorkspaceGroupHeaderRow>(rows[3]);
        Assert.Equal("昨日", yesterdayHeader.Title);

        WorkspaceThumbnailRow yesterdayRow1 = Assert.IsType<WorkspaceThumbnailRow>(rows[4]);
        Assert.Single(yesterdayRow1.Items);
    }

    private static WorkspaceItem CreateItem(string fileName, DateTimeOffset capturedAt)
    {
        return new WorkspaceItem(
            $@"C:\Captures\{fileName}",
            fileName,
            System.IO.Path.GetFileNameWithoutExtension(fileName),
            fileName,
            ".png",
            capturedAt,
            512,
            capturedAt.UtcDateTime);
    }
}
