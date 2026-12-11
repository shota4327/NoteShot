using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceWindowBoundsCalculator"/> のウィンドウ位置・サイズ復元と作業領域クランプに関する単体テストです。
/// </summary>
public sealed class WorkspaceWindowBoundsCalculatorTests
{
    /// <summary>
    /// 記憶済み位置が存在しない場合に優先モニターの作業領域右下へ既定サイズで配置されることを検証します。
    /// </summary>
    [Fact]
    public void ResolvePlacement_WithoutSavedBounds_PlacesBottomRightInWorkArea()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96,
            IsPrimary: true);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.ResolvePlacement(null, [primary]);

        Assert.Equal(WorkspaceWindowBounds.DefaultWidth, resolved.Width);
        Assert.Equal(WorkspaceWindowBounds.DefaultHeight, resolved.Height);
        Assert.Equal(1920 - 20 - WorkspaceWindowBounds.DefaultWidth, resolved.Left);
        Assert.Equal(1040 - 20 - WorkspaceWindowBounds.DefaultHeight, resolved.Top);
    }

    /// <summary>
    /// 有効な記憶済み位置が作業領域内にある場合はそのまま復元され、部分的にはみ出た場合は作業領域内へ収められることを検証します。
    /// </summary>
    [Fact]
    public void ResolvePlacement_WithPartiallyOffScreenSavedBounds_ClampsIntoWorkArea()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96,
            IsPrimary: true);
        var saved = new WorkspaceWindowBounds(1700, 700, 500, 600);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.ResolvePlacement(saved, [primary]);

        Assert.Equal(1920 - 500, resolved.Left);
        Assert.Equal(1040 - 600, resolved.Top);
        Assert.Equal(500, resolved.Width);
        Assert.Equal(600, resolved.Height);
    }

    /// <summary>
    /// 接続外モニター座標など完全に画面外の位置が保存されていた場合、現在の作業領域内へフォールバックすることを検証します。
    /// </summary>
    [Fact]
    public void ResolvePlacement_WhenSavedBoundsAreCompletelyOffScreen_FallsBackToPrimary()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 2880, 1620),
            new PixelRect(0, 0, 2880, 1560),
            144,
            144,
            IsPrimary: true);
        var disconnectedSaved = new WorkspaceWindowBounds(4000, 200, 480, 620);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.ResolvePlacement(disconnectedSaved, [primary]);

        // 144 DPI (150%) における 2880x1560 の論理作業領域は 1920x1040 DIP
        Assert.Equal(1920 - 20 - WorkspaceWindowBounds.DefaultWidth, resolved.Left);
        Assert.Equal(1040 - 20 - WorkspaceWindowBounds.DefaultHeight, resolved.Top);
    }
}
