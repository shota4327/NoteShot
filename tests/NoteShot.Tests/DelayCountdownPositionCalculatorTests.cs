using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="DelayCountdownPositionCalculator"/> の高 DPI・マルチモニター右上配置計算に関する単体テストです。
/// </summary>
public sealed class DelayCountdownPositionCalculatorTests
{
    /// <summary>
    /// 100% DPI プライマリモニターの作業領域右上へ指定余白付きで配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateTopRightPlacement_StandardDpi_PlacesInTopRightOfWorkArea()
    {
        var monitor = new MonitorInfo(
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            DpiX: 96,
            DpiY: 96,
            IsPrimary: true);

        PixelRect placement = DelayCountdownPositionCalculator.CalculateTopRightPlacement(monitor, 180, 120, 24);

        Assert.Equal(new PixelRect(1920 - 24 - 180, 24, 180, 120), placement);
    }

    /// <summary>
    /// 150% DPI かつ負座標を含むサブモニターでも物理ピクセルへ正しくスケーリング配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateTopRightPlacement_HighDpiNegativeBounds_ScalesToPhysicalPixels()
    {
        var monitor = new MonitorInfo(
            new PixelRect(-2560, 0, 2560, 1440),
            new PixelRect(-2560, 40, 2560, 1400),
            DpiX: 144,
            DpiY: 144,
            IsPrimary: false);

        PixelRect placement = DelayCountdownPositionCalculator.CalculateTopRightPlacement(monitor, 180, 120, 24);

        // 150% スケール: 180->270, 120->180, 24->36
        Assert.Equal(new PixelRect(0 - 36 - 270, 40 + 36, 270, 180), placement);
    }
}
