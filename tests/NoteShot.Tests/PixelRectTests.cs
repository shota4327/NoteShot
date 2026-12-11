using NoteShot.Models;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="PixelRect"/> の座標演算・境界判定に関する単体テストです。
/// </summary>
public sealed class PixelRectTests
{
    /// <summary>
    /// 有効なエッジ座標および負座標を含むマルチモニター範囲から正しく矩形が生成されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(0, 0, 1920, 1080, 0, 0, 1920, 1080)]
    [InlineData(-1920, -200, 0, 880, -1920, -200, 1920, 1080)]
    public void FromEdges_WithValidCoordinates_CreatesExpectedRect(
        int left,
        int top,
        int right,
        int bottom,
        int expectedX,
        int expectedY,
        int expectedWidth,
        int expectedHeight)
    {
        var rect = PixelRect.FromEdges(left, top, right, bottom);

        Assert.False(rect.IsEmpty);
        Assert.Equal(expectedX, rect.X);
        Assert.Equal(expectedY, rect.Y);
        Assert.Equal(expectedWidth, rect.Width);
        Assert.Equal(expectedHeight, rect.Height);
        Assert.Equal(right, rect.Right);
        Assert.Equal(bottom, rect.Bottom);
        Assert.Equal((long)expectedWidth * expectedHeight, rect.Area);
    }

    /// <summary>
    /// 幅または高さが 0 以下となるエッジ指定時に <see cref="PixelRect.Empty"/> が返されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(10, 10, 10, 50)]
    [InlineData(10, 10, 50, 10)]
    [InlineData(100, 50, 20, 80)]
    [InlineData(50, 100, 80, 20)]
    public void FromEdges_WhenDegenerateOrInverted_ReturnsEmpty(int left, int top, int right, int bottom)
    {
        var rect = PixelRect.FromEdges(left, top, right, bottom);

        Assert.Equal(PixelRect.Empty, rect);
        Assert.True(rect.IsEmpty);
        Assert.Equal(0L, rect.Area);
    }

    /// <summary>
    /// 左上境界を含み、右下境界を排他とする点包含判定が正しく動作することを検証します。
    /// </summary>
    [Fact]
    public void Contains_EvaluatesInclusiveTopLeftAndExclusiveBottomRight()
    {
        var rect = new PixelRect(-100, 50, 200, 100);

        Assert.True(rect.Contains(-100, 50));
        Assert.True(rect.Contains(99, 149));
        Assert.False(rect.Contains(100, 50));
        Assert.False(rect.Contains(-100, 150));
        Assert.False(PixelRect.Empty.Contains(0, 0));
    }

    /// <summary>
    /// 最大化ウィンドウが仮想画面からはみ出した場合のクランプ（交差計算）および非交差ケースを検証します。
    /// </summary>
    [Fact]
    public void Intersect_ClampsOverflowingWindowAndReturnsEmptyWhenDisjoint()
    {
        var virtualScreen = new PixelRect(0, 0, 1920, 1080);
        var maximizedWindow = new PixelRect(-8, -8, 1936, 1096);
        var outsideRect = new PixelRect(2000, 0, 500, 500);

        PixelRect clamped = maximizedWindow.Intersect(virtualScreen);
        PixelRect disjoint = outsideRect.Intersect(virtualScreen);

        Assert.Equal(virtualScreen, clamped);
        Assert.Equal(PixelRect.Empty, disjoint);
        Assert.True(disjoint.IsEmpty);
    }
}
