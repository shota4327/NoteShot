using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="ToastPositionCalculator"/> の混在 DPI・マルチモニター右下配置計算に関する単体テストです。
/// </summary>
public sealed class ToastPositionCalculatorTests
{
    /// <summary>
    /// 100% DPI 環境かつタスクバー除外済みの作業領域右下に正しく配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_StandardDpiWithTaskbar_PlacesInsideWorkArea()
    {
        var monitor = new MonitorInfo(
            Bounds: new PixelRect(0, 0, 1920, 1080),
            WorkArea: new PixelRect(0, 0, 1920, 1032),
            DpiX: 96,
            DpiY: 96,
            IsPrimary: true);

        PixelRect placement = ToastPositionCalculator.CalculateBottomRightPlacement(monitor, 376, 120, 16);

        Assert.Equal(new PixelRect(1920 - 16 - 376, 1032 - 16 - 120, 376, 120), placement);
    }

    /// <summary>
    /// 150% および 200% の高 DPI 環境でスケーリングされた物理サイズと余白で右下配置されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(144u, 376, 120, 16, 564, 180, 24)]
    [InlineData(192u, 376, 120, 16, 752, 240, 32)]
    public void CalculateBottomRightPlacement_HighDpi_ScalesSizeAndMargin(
        uint dpi,
        double widthDip,
        double heightDip,
        double marginDip,
        int expectedWidth,
        int expectedHeight,
        int expectedMargin)
    {
        var monitor = new MonitorInfo(
            Bounds: new PixelRect(0, 0, 3840, 2160),
            WorkArea: new PixelRect(0, 0, 3840, 2064),
            DpiX: dpi,
            DpiY: dpi,
            IsPrimary: true);

        PixelRect placement = ToastPositionCalculator.CalculateBottomRightPlacement(
            monitor,
            widthDip,
            heightDip,
            marginDip);

        Assert.Equal(3840 - expectedMargin - expectedWidth, placement.X);
        Assert.Equal(2064 - expectedMargin - expectedHeight, placement.Y);
        Assert.Equal(expectedWidth, placement.Width);
        Assert.Equal(expectedHeight, placement.Height);
    }

    /// <summary>
    /// 負座標サブモニター上で作業領域右下に正しく配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_NegativeCoordinateMonitor_CalculatesRelativeToMonitorWorkArea()
    {
        var leftMonitor = new MonitorInfo(
            Bounds: new PixelRect(-1920, 0, 1920, 1080),
            WorkArea: new PixelRect(-1920, 0, 1920, 1040),
            DpiX: 96,
            DpiY: 96,
            IsPrimary: false);

        PixelRect placement = ToastPositionCalculator.CalculateBottomRightPlacement(leftMonitor, 360, 100, 16);

        Assert.Equal(-376, placement.X);
        Assert.Equal(924, placement.Y);
        Assert.Equal(360, placement.Width);
        Assert.Equal(100, placement.Height);
    }

    /// <summary>
    /// 作業領域より大きいトーストサイズが指定された場合に作業領域の左上端でクランプされることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBottomRightPlacement_ToastLargerThanWorkArea_ClampsToWorkAreaTopLeft()
    {
        var smallMonitor = new MonitorInfo(
            Bounds: new PixelRect(100, 50, 300, 200),
            WorkArea: new PixelRect(100, 50, 300, 200),
            DpiX: 96,
            DpiY: 96,
            IsPrimary: false);

        PixelRect placement = ToastPositionCalculator.CalculateBottomRightPlacement(smallMonitor, 400, 300, 16);

        Assert.Equal(100, placement.X);
        Assert.Equal(50, placement.Y);
        Assert.Equal(400, placement.Width);
        Assert.Equal(300, placement.Height);
    }
}
