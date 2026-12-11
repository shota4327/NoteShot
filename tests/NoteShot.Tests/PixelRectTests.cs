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

    /// <summary>
    /// 2 点指定（逆方向ドラッグ・同一点・負座標含む）から正規化された矩形が生成されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(10, 20, 19, 29, 10, 20, 10, 10)]
    [InlineData(19, 29, 10, 20, 10, 20, 10, 10)]
    [InlineData(-100, -50, -100, -50, -100, -50, 1, 1)]
    [InlineData(-50, 10, -150, -20, -150, -20, 101, 31)]
    public void FromPoints_NormalizesForwardReverseAndSinglePoint(
        int x1,
        int y1,
        int x2,
        int y2,
        int expectedX,
        int expectedY,
        int expectedWidth,
        int expectedHeight)
    {
        var rect = PixelRect.FromPoints(x1, y1, x2, y2);

        Assert.Equal(new PixelRect(expectedX, expectedY, expectedWidth, expectedHeight), rect);
    }

    /// <summary>
    /// サイズを維持した移動と境界クランプが正しく動作することを検証します。
    /// </summary>
    [Fact]
    public void TranslateClamped_PreservesSizeAndClampsWithinBounds()
    {
        var bounds = new PixelRect(-100, 0, 200, 100);
        var rect = new PixelRect(40, 20, 50, 30);

        Assert.Equal(new PixelRect(41, 19, 50, 30), rect.TranslateClamped(1, -1, bounds));
        Assert.Equal(new PixelRect(50, 70, 50, 30), rect.TranslateClamped(500, 500, bounds));
        Assert.Equal(new PixelRect(-100, 0, 50, 30), rect.TranslateClamped(-500, -500, bounds));
        Assert.Equal(PixelRect.Empty, PixelRect.Empty.TranslateClamped(1, 1, bounds));
    }

    /// <summary>
    /// 最小 1×1 および境界内制限付きのリサイズが正しく動作することを検証します。
    /// </summary>
    [Fact]
    public void ResizeClamped_EnforcesMinimumAndBounds()
    {
        var bounds = new PixelRect(0, 0, 100, 80);
        var rect = new PixelRect(80, 60, 10, 10);

        Assert.Equal(new PixelRect(80, 60, 11, 9), rect.ResizeClamped(1, -1, bounds));
        Assert.Equal(new PixelRect(80, 60, 20, 20), rect.ResizeClamped(100, 100, bounds));
        Assert.Equal(new PixelRect(80, 60, 1, 1), rect.ResizeClamped(-50, -50, bounds));
        Assert.Equal(PixelRect.Empty, PixelRect.Empty.ResizeClamped(1, 1, bounds));
    }
}
