using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceWindowBoundsCalculator"/> の作業領域右下固定配置および DPI・小画面クランプに関する単体テストです。
/// </summary>
public sealed class WorkspaceWindowBoundsCalculatorTests
{
    /// <summary>
    /// プライマリモニター（96 DPI）の作業領域右下へ既定サイズ・20 DIP 余白で配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_PlacesBottomRightInPrimaryWorkArea()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96,
            IsPrimary: true);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.CalculateBottomRightPlacement([primary]);

        Assert.Equal(WorkspaceWindowBounds.DefaultWidth, resolved.Width);
        Assert.Equal(WorkspaceWindowBounds.DefaultHeight, resolved.Height);
        Assert.Equal(1920 - 20 - WorkspaceWindowBounds.DefaultWidth, resolved.Left);
        Assert.Equal(1040 - 20 - WorkspaceWindowBounds.DefaultHeight, resolved.Top);
    }

    /// <summary>
    /// 高 DPI（144 DPI / 150%）環境でも論理座標（DIP）基準で作業領域右下へ正しく配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_WithHighDpi_UsesLogicalDipWorkArea()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 2880, 1620),
            new PixelRect(0, 0, 2880, 1560),
            144,
            144,
            IsPrimary: true);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.CalculateBottomRightPlacement([primary]);

        // 144 DPI (150%) における 2880x1560 の論理作業領域は 1920x1040 DIP
        Assert.Equal(1920 - 20 - WorkspaceWindowBounds.DefaultWidth, resolved.Left);
        Assert.Equal(1040 - 20 - WorkspaceWindowBounds.DefaultHeight, resolved.Top);
        Assert.Equal(WorkspaceWindowBounds.DefaultWidth, resolved.Width);
        Assert.Equal(WorkspaceWindowBounds.DefaultHeight, resolved.Height);
    }

    /// <summary>
    /// マルチモニター環境で優先モニターが指定された場合、そのモニターの作業領域右下へ配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_WithPreferredMonitor_PlacesOnPreferredBottomRight()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96,
            IsPrimary: true);
        var secondary = new MonitorInfo(
            new PixelRect(1920, 0, 1600, 900),
            new PixelRect(1920, 0, 1600, 860),
            96,
            96,
            IsPrimary: false);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.CalculateBottomRightPlacement(
            [primary, secondary],
            preferredMonitor: secondary);

        Assert.Equal(1920 + 1600 - 20 - WorkspaceWindowBounds.DefaultWidth, resolved.Left);
        Assert.Equal(860 - 20 - WorkspaceWindowBounds.DefaultHeight, resolved.Top);
    }

    /// <summary>
    /// 既定サイズより狭い作業領域でもウィンドウが作業領域外へはみ出さずに収まることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_WithSmallWorkArea_ClampsInsideWorkArea()
    {
        var smallMonitor = new MonitorInfo(
            new PixelRect(0, 0, 640, 480),
            new PixelRect(0, 0, 640, 440),
            96,
            96,
            IsPrimary: true);

        WorkspaceWindowBounds resolved = WorkspaceWindowBoundsCalculator.CalculateBottomRightPlacement([smallMonitor]);

        Assert.Equal(640, resolved.Width);
        Assert.Equal(440, resolved.Height);
        Assert.Equal(0, resolved.Left);
        Assert.Equal(0, resolved.Top);
    }
}
