using NoteShot.Models;
using NoteShot.Services;
using Xunit;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="DpiCoordinateService"/> の DPI 変換・モニター判定ロジックに関する単体テストです。
/// </summary>
public sealed class DpiCoordinateServiceTests
{
    /// <summary>
    /// 代表的な DPI 値と DPI=0 フォールバックに対するスケール倍率計算を検証します。
    /// </summary>
    [Theory]
    [InlineData(0u, 1.0)]
    [InlineData(96u, 1.0)]
    [InlineData(120u, 1.25)]
    [InlineData(144u, 1.5)]
    [InlineData(192u, 2.0)]
    public void GetScaleFactor_ReturnsExpectedMultiplier(uint dpi, double expectedScale)
    {
        double actual = DpiCoordinateService.GetScaleFactor(dpi);

        Assert.Equal(expectedScale, actual, precision: 6);
    }

    /// <summary>
    /// 物理ピクセル矩形⇔論理矩形（DIP）の往復変換が各 DPI で欠損なく行われることを検証します。
    /// </summary>
    [Theory]
    [InlineData(96u, 96u)]
    [InlineData(120u, 120u)]
    [InlineData(144u, 144u)]
    [InlineData(192u, 192u)]
    public void PhysicalAndDipRoundTrip_PreservesPixelRect(uint dpiX, uint dpiY)
    {
        var original = new PixelRect(120, 240, 800, 600);

        WpfRect dip = DpiCoordinateService.PhysicalToDip(original, dpiX, dpiY);
        PixelRect roundTripped = DpiCoordinateService.DipToPhysical(dip, dpiX, dpiY);

        Assert.Equal(original, roundTripped);
    }

    /// <summary>
    /// 空矩形を変換した際に空の DIP 矩形・空の物理矩形が返されることを検証します。
    /// </summary>
    [Fact]
    public void EmptyRectConversions_ReturnEmpty()
    {
        Assert.Equal(WpfRect.Empty, DpiCoordinateService.PhysicalToDip(PixelRect.Empty, 144u, 144u));
        Assert.Equal(PixelRect.Empty, DpiCoordinateService.DipToPhysical(WpfRect.Empty, 144u, 144u));
        Assert.Equal(PixelRect.Empty, DpiCoordinateService.DipToPhysical(new WpfRect(10, 20, 0, 100), 96u, 96u));
    }

    /// <summary>
    /// 混在 DPI のマルチモニター環境で、モニター原点基準の相対変換がズレなく行われることを検証します。
    /// </summary>
    [Fact]
    public void RelativeMonitorConversion_OnMixedDpiSecondaryMonitor_PreservesCoordinates()
    {
        var secondaryMonitor = new MonitorInfo(
            Bounds: new PixelRect(1920, -360, 3840, 2160),
            WorkArea: new PixelRect(1920, -360, 3840, 2100),
            DpiX: 144u,
            DpiY: 144u,
            IsPrimary: false);
        var physicalSelection = new PixelRect(2220, -60, 1500, 900);

        WpfRect relativeDip = DpiCoordinateService.PhysicalToDipRelativeToMonitor(physicalSelection, secondaryMonitor);
        PixelRect restoredPhysical = DpiCoordinateService.DipToPhysicalRelativeToMonitor(relativeDip, secondaryMonitor);

        Assert.Equal(200.0, relativeDip.X, precision: 6);
        Assert.Equal(200.0, relativeDip.Y, precision: 6);
        Assert.Equal(1000.0, relativeDip.Width, precision: 6);
        Assert.Equal(600.0, relativeDip.Height, precision: 6);
        Assert.Equal(physicalSelection, restoredPhysical);
    }

    /// <summary>
    /// 点包含および矩形の最大交差面積に基づくモニター検索とフォールバック動作を検証します。
    /// </summary>
    [Fact]
    public void FindMonitorMethods_SelectContainingOrLargestOverlapMonitor()
    {
        var primary = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96u,
            96u,
            IsPrimary: true);
        var secondary = new MonitorInfo(
            new PixelRect(1920, 0, 2560, 1440),
            new PixelRect(1920, 0, 2560, 1400),
            144u,
            144u,
            IsPrimary: false);
        MonitorInfo[] monitors = [secondary, primary];

        MonitorInfo? byPoint = DpiCoordinateService.FindMonitorContainingPoint(monitors, 2000, 500);
        MonitorInfo? byOutsidePoint = DpiCoordinateService.FindMonitorContainingPoint(monitors, -500, -500);
        MonitorInfo? byOverlap = DpiCoordinateService.FindMonitorForRect(monitors, new PixelRect(1820, 100, 600, 400));
        MonitorInfo? byDisjointRect = DpiCoordinateService.FindMonitorForRect(monitors, new PixelRect(9000, 9000, 100, 100));

        Assert.Equal(secondary, byPoint);
        Assert.Equal(primary, byOutsidePoint);
        Assert.Equal(secondary, byOverlap);
        Assert.Equal(primary, byDisjointRect);
    }

    /// <summary>
    /// 負座標や異なる解像度を持つ複数モニターから仮想デスクトップ全体の外接矩形が正しく算出されることを検証します。
    /// </summary>
    [Fact]
    public void GetVirtualScreenBounds_WithMultipleMonitors_ReturnsBoundingUnion()
    {
        MonitorInfo[] monitors =
        [
            new(new PixelRect(-1920, 120, 1920, 1080), new PixelRect(-1920, 120, 1920, 1080), 96u, 96u, false),
            new(new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1400), 144u, 144u, true)
        ];

        PixelRect virtualBounds = DpiCoordinateService.GetVirtualScreenBounds(monitors);

        Assert.Equal(new PixelRect(-1920, 0, 4480, 1440), virtualBounds);
        Assert.Equal(PixelRect.Empty, DpiCoordinateService.GetVirtualScreenBounds([]));
    }
}
