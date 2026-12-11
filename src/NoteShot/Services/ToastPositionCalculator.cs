using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 完了通知トーストを対象モニターの作業領域（タスクバー除外）右下へ配置するための純粋座標計算クラスです。
/// </summary>
public static class ToastPositionCalculator
{
    /// <summary>
    /// モニター作業領域の右端・下端から空ける既定の論理余白（DIP）。
    /// </summary>
    public const double DefaultMarginDip = 16.0;

    /// <summary>
    /// 指定されたモニター情報・トースト論理サイズ・余白に基づき、画面右下の物理ピクセル配置矩形を算出します。
    /// </summary>
    /// <param name="monitor">配置先となるモニター情報。</param>
    /// <param name="toastWidthDip">トーストウィンドウの論理幅（DIP）。</param>
    /// <param name="toastHeightDip">トーストウィンドウの論理高さ（DIP）。</param>
    /// <param name="marginDip">作業領域端からの論理余白（DIP）。</param>
    /// <returns>算出した物理ピクセル配置矩形。</returns>
    public static PixelRect CalculateBottomRightPlacement(
        MonitorInfo monitor,
        double toastWidthDip,
        double toastHeightDip,
        double marginDip = DefaultMarginDip)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        PixelRect workArea = monitor.WorkArea.IsEmpty ? monitor.Bounds : monitor.WorkArea;
        if (workArea.IsEmpty)
        {
            return PixelRect.Empty;
        }

        double safeWidthDip = Math.Max(1.0, toastWidthDip);
        double safeHeightDip = Math.Max(1.0, toastHeightDip);
        double safeMarginDip = Math.Max(0.0, marginDip);

        int physicalWidth = Math.Max(1, RoundToInt(DpiCoordinateService.DipToPhysical(safeWidthDip, monitor.DpiX)));
        int physicalHeight = Math.Max(1, RoundToInt(DpiCoordinateService.DipToPhysical(safeHeightDip, monitor.DpiY)));
        int marginX = Math.Max(0, RoundToInt(DpiCoordinateService.DipToPhysical(safeMarginDip, monitor.DpiX)));
        int marginY = Math.Max(0, RoundToInt(DpiCoordinateService.DipToPhysical(safeMarginDip, monitor.DpiY)));

        int x = Math.Max(workArea.Left, workArea.Right - marginX - physicalWidth);
        int y = Math.Max(workArea.Top, workArea.Bottom - marginY - physicalHeight);

        return new PixelRect(x, y, physicalWidth, physicalHeight);
    }

    private static int RoundToInt(double value)
    {
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
