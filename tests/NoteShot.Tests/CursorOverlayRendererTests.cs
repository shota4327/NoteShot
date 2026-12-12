using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="CursorOverlayRenderer"/> のカーソル描画座標算出および範囲判定に関する単体テストです。
/// </summary>
public sealed class CursorOverlayRendererTests
{
    /// <summary>
    /// カーソルが撮影領域内にある場合、ホットスポット補正後のローカル座標が正しく算出されることを検証します。
    /// </summary>
    [Fact]
    public void TryCalculateDrawPosition_InsideRegion_AppliesHotspotOffset()
    {
        var captureRegion = new PixelRect(100, 200, 800, 600);

        bool visible = CursorOverlayRenderer.TryCalculateDrawPosition(
            captureRegion,
            cursorScreenX: 250,
            cursorScreenY: 350,
            hotspotX: 12,
            hotspotY: 8,
            out int drawX,
            out int drawY);

        Assert.True(visible);
        Assert.Equal(250 - 12 - 100, drawX);
        Assert.Equal(350 - 8 - 200, drawY);
    }

    /// <summary>
    /// 負座標を含むマルチモニター環境で、カーソル本体のみが領域左上境界と重なる場合も描画対象となることを検証します。
    /// </summary>
    [Fact]
    public void TryCalculateDrawPosition_NegativeMonitorAndEdgeOverlap_ReturnsTrueWithNegativeLocalOffset()
    {
        var captureRegion = new PixelRect(-1000, 100, 500, 400);

        bool visible = CursorOverlayRenderer.TryCalculateDrawPosition(
            captureRegion,
            cursorScreenX: -1010,
            cursorScreenY: 110,
            hotspotX: 0,
            hotspotY: 0,
            out int drawX,
            out int drawY,
            cursorWidth: 32,
            cursorHeight: 32);

        Assert.True(visible);
        Assert.Equal(-10, drawX);
        Assert.Equal(10, drawY);
    }

    /// <summary>
    /// カーソル矩形が撮影領域と交差しない場合および空領域の場合に false を返すことを検証します。
    /// </summary>
    [Fact]
    public void TryCalculateDrawPosition_OutsideOrEmptyRegion_ReturnsFalse()
    {
        var captureRegion = new PixelRect(100, 100, 300, 300);

        bool outside = CursorOverlayRenderer.TryCalculateDrawPosition(
            captureRegion,
            cursorScreenX: 500,
            cursorScreenY: 500,
            hotspotX: 0,
            hotspotY: 0,
            out int drawX,
            out int drawY);

        Assert.False(outside);
        Assert.Equal(0, drawX);
        Assert.Equal(0, drawY);

        bool empty = CursorOverlayRenderer.TryCalculateDrawPosition(
            PixelRect.Empty,
            cursorScreenX: 0,
            cursorScreenY: 0,
            hotspotX: 0,
            hotspotY: 0,
            out _,
            out _);

        Assert.False(empty);
    }
}
