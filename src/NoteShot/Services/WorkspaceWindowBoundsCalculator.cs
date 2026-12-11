using NoteShot.Models;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Services;

/// <summary>
/// 記憶されたワークスペースウィンドウの位置・サイズを現在のマルチモニター作業領域へ安全に復元・配置する純粋計算クラスです。
/// </summary>
public static class WorkspaceWindowBoundsCalculator
{
    /// <summary>
    /// 記憶されたウィンドウ位置を有効とみなすために必要な最低可視交差幅・高さ（DIP）。
    /// </summary>
    public const double MinimumVisibleIntersectionDip = 80.0;

    /// <summary>
    /// 初回配置時に作業領域の右下から空ける論理余白（DIP）。
    /// </summary>
    public const double DefaultPlacementMarginDip = 20.0;

    private const double FallbackLeftDip = 100.0;
    private const double FallbackTopDip = 100.0;

    /// <summary>
    /// 記憶済み矩形と現在のモニター一覧から、実際に適用すべき安全なウィンドウ位置・サイズ（DIP）を決定します。
    /// </summary>
    /// <param name="savedBounds">設定ファイルから読み込んだ記憶済み矩形（未保存時は <see langword="null"/>）。</param>
    /// <param name="monitors">現在接続されているモニター一覧。</param>
    /// <param name="preferredMonitor">初回配置や画面外フォールバック時に優先するモニター（省略時はプライマリ）。</param>
    /// <returns>作業領域内へ収まる安全なウィンドウ矩形。</returns>
    public static WorkspaceWindowBounds ResolvePlacement(
        WorkspaceWindowBounds? savedBounds,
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
        MonitorInfo fallbackMonitor = preferredMonitor ?? referenceMonitor;

        if (savedBounds is not null && savedBounds.IsValid())
        {
            WpfRect? matchedWorkArea = FindBestMatchingWorkArea(savedBounds, monitors, referenceMonitor);
            if (matchedWorkArea.HasValue)
            {
                return ClampToWorkArea(savedBounds, matchedWorkArea.Value);
            }
        }

        WpfRect fallbackWorkArea = ToWorkAreaDip(fallbackMonitor, referenceMonitor);
        return CreateBottomRightDefault(fallbackWorkArea);
    }

    private static WpfRect? FindBestMatchingWorkArea(
        WorkspaceWindowBounds savedBounds,
        IReadOnlyList<MonitorInfo> monitors,
        MonitorInfo referenceMonitor)
    {
        var savedRect = new WpfRect(savedBounds.Left, savedBounds.Top, savedBounds.Width, savedBounds.Height);
        WpfRect? bestWorkArea = null;
        double maxArea = 0.0;

        foreach (MonitorInfo monitor in monitors)
        {
            WpfRect workArea = ToWorkAreaDip(monitor, referenceMonitor);
            WpfRect intersection = WpfRect.Intersect(savedRect, workArea);
            if (intersection.IsEmpty
                || intersection.Width < MinimumVisibleIntersectionDip
                || intersection.Height < MinimumVisibleIntersectionDip)
            {
                continue;
            }

            double area = intersection.Width * intersection.Height;
            if (area > maxArea)
            {
                maxArea = area;
                bestWorkArea = workArea;
            }
        }

        return bestWorkArea;
    }

    private static WorkspaceWindowBounds ClampToWorkArea(WorkspaceWindowBounds bounds, WpfRect workArea)
    {
        double width = ClampSize(bounds.Width, WorkspaceWindowBounds.MinWidth, workArea.Width);
        double height = ClampSize(bounds.Height, WorkspaceWindowBounds.MinHeight, workArea.Height);

        double maxLeft = Math.Max(workArea.Left, workArea.Right - width);
        double maxTop = Math.Max(workArea.Top, workArea.Bottom - height);

        double left = Math.Clamp(bounds.Left, workArea.Left, maxLeft);
        double top = Math.Clamp(bounds.Top, workArea.Top, maxTop);

        return new WorkspaceWindowBounds(left, top, width, height);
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
