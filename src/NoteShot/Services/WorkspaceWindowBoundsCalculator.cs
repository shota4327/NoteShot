using NoteShot.Models;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Services;

/// <summary>
/// ワークスペースウィンドウを現在のモニター作業領域の右下初期位置へ安全に配置する純粋計算クラスです。
/// </summary>
public static class WorkspaceWindowBoundsCalculator
{
    /// <summary>
    /// 右下固定配置時に作業領域の端から空ける論理余白（DIP）。
    /// </summary>
    public const double DefaultPlacementMarginDip = 20.0;

    /// <summary>
    /// モダンコンテキストメニューのドロップシャドウ用外側余白（DIP）。
    /// </summary>
    public const double ContextMenuShadowMarginDip = 10.0;

    /// <summary>
    /// 遅延キャプチャメニューと対象ボタン間の垂直ギャップ（DIP）。
    /// </summary>
    public const double DelayMenuVerticalGapDip = 6.0;

    private const double FallbackLeftDip = 100.0;
    private const double FallbackTopDip = 100.0;

    /// <summary>
    /// 現在のモニター一覧から、ワークスペースウィンドウを配置すべき作業領域右下の矩形（DIP）を算出します。
    /// </summary>
    /// <param name="monitors">現在接続されているモニター一覧。</param>
    /// <param name="preferredMonitor">優先するモニター（省略時はプライマリモニター）。</param>
    /// <returns>作業領域右下に収まる安全なウィンドウ矩形。</returns>
    public static WorkspaceWindowBounds CalculateBottomRightPlacement(
        IReadOnlyList<MonitorInfo> monitors,
        MonitorInfo? preferredMonitor = null)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        if (monitors.Count == 0)
        {
            return new WorkspaceWindowBounds(
                FallbackLeftDip,
                FallbackTopDip,
                WorkspaceWindowBounds.DefaultWidth,
                WorkspaceWindowBounds.DefaultHeight);
        }

        MonitorInfo referenceMonitor = monitors.FirstOrDefault(static m => m.IsPrimary) ?? monitors[0];
        MonitorInfo targetMonitor = preferredMonitor ?? referenceMonitor;
        WpfRect workArea = ToWorkAreaDip(targetMonitor, referenceMonitor);
        return CreateBottomRightDefault(workArea);
    }

    /// <summary>
    /// 対象コントロールの左端とポップアップの見た目上の左端を揃えつつ、上側へ表示するカスタムポップアップオフセット（物理 px）を算出します。
    /// </summary>
    /// <param name="popupHeightPx">ポップアップ全体の高さ（物理 px）。</param>
    /// <param name="dpiScaleX">ウィンドウの水平 DPI スケール比。</param>
    /// <param name="dpiScaleY">ウィンドウの垂直 DPI スケール比。</param>
    /// <param name="shadowMarginDip">影用の外側透明余白（DIP）。</param>
    /// <param name="verticalGapDip">ボタン上端とメニュー下端の間隔（DIP）。</param>
    /// <returns>WPF <c>CustomPopupPlacement</c> 用の相対座標（物理 px）。</returns>
    public static WpfPoint CalculateAboveTargetLeftAlignedOffset(
        double popupHeightPx,
        double dpiScaleX,
        double dpiScaleY,
        double shadowMarginDip = ContextMenuShadowMarginDip,
        double verticalGapDip = DelayMenuVerticalGapDip)
    {
        double safeScaleX = dpiScaleX > 0 ? dpiScaleX : 1.0;
        double safeScaleY = dpiScaleY > 0 ? dpiScaleY : 1.0;

        double x = -shadowMarginDip * safeScaleX;
        double y = -popupHeightPx + ((shadowMarginDip - verticalGapDip) * safeScaleY);
        return new WpfPoint(x, y);
    }

    /// <summary>
    /// 対象コントロールの左端とポップアップの見た目上の左端を揃えつつ、下側へフォールバック表示するカスタムポップアップオフセット（物理 px）を算出します。
    /// </summary>
    /// <param name="targetHeightPx">対象コントロールの高さ（物理 px）。</param>
    /// <param name="dpiScaleX">ウィンドウの水平 DPI スケール比。</param>
    /// <param name="dpiScaleY">ウィンドウの垂直 DPI スケール比。</param>
    /// <param name="shadowMarginDip">影用の外側透明余白（DIP）。</param>
    /// <param name="verticalGapDip">ボタン下端とメニュー上端の間隔（DIP）。</param>
    /// <returns>WPF <c>CustomPopupPlacement</c> 用の相対座標（物理 px）。</returns>
    public static WpfPoint CalculateBelowTargetLeftAlignedOffset(
        double targetHeightPx,
        double dpiScaleX,
        double dpiScaleY,
        double shadowMarginDip = ContextMenuShadowMarginDip,
        double verticalGapDip = DelayMenuVerticalGapDip)
    {
        double safeScaleX = dpiScaleX > 0 ? dpiScaleX : 1.0;
        double safeScaleY = dpiScaleY > 0 ? dpiScaleY : 1.0;

        double x = -shadowMarginDip * safeScaleX;
        double y = targetHeightPx - ((shadowMarginDip - verticalGapDip) * safeScaleY);
        return new WpfPoint(x, y);
    }

    private static WorkspaceWindowBounds CreateBottomRightDefault(WpfRect workArea)
    {
        double width = ClampSize(WorkspaceWindowBounds.DefaultWidth, WorkspaceWindowBounds.MinWidth, workArea.Width);
        double height = ClampSize(WorkspaceWindowBounds.DefaultHeight, WorkspaceWindowBounds.MinHeight, workArea.Height);

        double left = Math.Max(workArea.Left, workArea.Right - DefaultPlacementMarginDip - width);
        double top = Math.Max(workArea.Top, workArea.Bottom - DefaultPlacementMarginDip - height);

        return new WorkspaceWindowBounds(left, top, width, height);
    }

    private static WpfRect ToWorkAreaDip(MonitorInfo monitor, MonitorInfo referenceMonitor)
    {
        PixelRect area = monitor.WorkArea.IsEmpty ? monitor.Bounds : monitor.WorkArea;
        WpfRect dip = DpiCoordinateService.PhysicalToDip(area, referenceMonitor.DpiX, referenceMonitor.DpiY);

        return dip.IsEmpty || dip.Width <= 0 || dip.Height <= 0
            ? new WpfRect(0, 0, WorkspaceWindowBounds.DefaultWidth, WorkspaceWindowBounds.DefaultHeight)
            : dip;
    }

    private static double ClampSize(double desired, double minimum, double available)
    {
        if (available <= 0)
        {
            return minimum;
        }

        double effectiveMin = Math.Min(minimum, available);
        return Math.Clamp(desired, effectiveMin, available);
    }
}
