using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 遅延キャプチャのカウントダウンバッジを対象モニター作業領域右上へ配置するための純粋座標計算クラスです。
/// </summary>
public static class DelayCountdownPositionCalculator
{
    /// <summary>
    /// モニター作業領域の右上端から空ける既定の論理余白（DIP）。
    /// </summary>
    public const double DefaultMarginDip = 24.0;

    /// <summary>
    /// 指定されたモニター情報とバッジ論理サイズに基づき、作業領域右上の物理ピクセル配置矩形を算出します。
    /// </summary>
    /// <param name="monitor">配置先となるモニター情報。</param>
    /// <param name="badgeWidthDip">バッジウィンドウの論理幅（DIP）。</param>
    /// <param name="badgeHeightDip">バッジウィンドウの論理高さ（DIP）。</param>
    /// <param name="marginDip">作業領域端からの論理余白（DIP）。</param>
    /// <returns>算出した物理ピクセル配置矩形。</returns>
    public static PixelRect CalculateTopRightPlacement(
        MonitorInfo monitor,
        double badgeWidthDip,
        double badgeHeightDip,
        double marginDip = DefaultMarginDip)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        PixelRect workArea = monitor.WorkArea.IsEmpty ? monitor.Bounds : monitor.WorkArea;
        if (workArea.IsEmpty)
        {
            return PixelRect.Empty;
        }

        double safeWidthDip = Math.Max(1.0, badgeWidthDip);
        double safeHeightDip = Math.Max(1.0, badgeHeightDip);
        double safeMarginDip = Math.Max(0.0, marginDip);

        int physicalWidth = Math.Max(1, RoundToInt(DpiCoordinateService.DipToPhysical(safeWidthDip, monitor.DpiX)));
        int physicalHeight = Math.Max(1, RoundToInt(DpiCoordinateService.DipToPhysical(safeHeightDip, monitor.DpiY)));
        int marginX = Math.Max(0, RoundToInt(DpiCoordinateService.DipToPhysical(safeMarginDip, monitor.DpiX)));
        int marginY = Math.Max(0, RoundToInt(DpiCoordinateService.DipToPhysical(safeMarginDip, monitor.DpiY)));

        int x = Math.Max(workArea.Left, workArea.Right - marginX - physicalWidth);
        int maxTop = Math.Max(workArea.Top, workArea.Bottom - physicalHeight);
        int y = Math.Clamp(workArea.Top + marginY, workArea.Top, maxTop);

        return new PixelRect(x, y, physicalWidth, physicalHeight);
    }

    private static int RoundToInt(double value)
    {
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
