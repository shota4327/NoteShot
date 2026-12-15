using NoteShot.Models;
using NoteShot.Services;
using Xunit;
using WpfPoint = System.Windows.Point;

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

    /// <summary>
    /// 遅延キャプチャメニューのカスタム配置オフセットが 100% / 150% DPI 環境で左端揃え・影余白補正付きで算出されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(1.0, 140.0, 90.0, -10.0, -136.0, 90.0 - 4.0)]
    [InlineData(1.5, 210.0, 135.0, -15.0, -204.0, 135.0 - 6.0)]
    public void CalculateTargetLeftAlignedMenuOffsets_CompensatesShadowMarginAndDpi(
        double dpiScale,
        double popupHeightPx,
        double targetHeightPx,
        double expectedX,
        double expectedAboveY,
        double expectedBelowY)
    {
        WpfPoint above = WorkspaceWindowBoundsCalculator.CalculateAboveTargetLeftAlignedOffset(
            popupHeightPx,
            dpiScale,
            dpiScale);
        WpfPoint below = WorkspaceWindowBoundsCalculator.CalculateBelowTargetLeftAlignedOffset(
            targetHeightPx,
            dpiScale,
            dpiScale);

        Assert.Equal(expectedX, above.X, precision: 6);
        Assert.Equal(expectedAboveY, above.Y, precision: 6);
        Assert.Equal(expectedX, below.X, precision: 6);
        Assert.Equal(expectedBelowY, below.Y, precision: 6);
    }
}
