using System.Windows;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Services;

/// <summary>
/// 領域選択オーバーレイにおける座標変換、ドラッグ閾値判定、HUD/ルーペ配置計算、
/// ウィンドウ/UI要素ヒットテスト、およびスナップショット切り抜きを行う純粋ロジック群です。
/// </summary>
public static class OverlaySelectionCalculator
{
    /// <summary>
    /// クリックとドラッグを区別するための既定の移動量閾値（物理ピクセル）。
    /// </summary>
    public const int DefaultDragThreshold = 4;

    private const string DesktopFallbackTitle = "Desktop";

    /// <summary>
    /// 開始座標から現在座標までの移動量がドラッグ開始閾値を超えたかを判定します。
    /// </summary>
    public static bool ExceedsDragThreshold(
        int startX,
        int startY,
        int currentX,
        int currentY,
        int threshold = DefaultDragThreshold)
    {
        int dx = Math.Abs(currentX - startX);
        int dy = Math.Abs(currentY - startY);
        return dx > threshold || dy > threshold;
    }

    /// <summary>
    /// 物理座標点を指定された境界矩形（内包点範囲）へクランプします。
    /// </summary>
    public static (int X, int Y) ClampPointToBounds(int x, int y, PixelRect bounds)
    {
        if (bounds.IsEmpty)
        {
            return (x, y);
        }

        int clampedX = Math.Clamp(x, bounds.Left, bounds.Right - 1);
        int clampedY = Math.Clamp(y, bounds.Top, bounds.Bottom - 1);
        return (clampedX, clampedY);
    }

    /// <summary>
    /// 仮想デスクトップ上の物理ピクセル座標を、オーバーレイウィンドウ基準の論理座標（DIP）へ変換します。
    /// </summary>
    public static WpfPoint PhysicalPointToOverlayDip(
        int physicalX,
        int physicalY,
        PixelRect virtualBounds,
        double windowScaleX,
        double windowScaleY)
    {
        double safeScaleX = windowScaleX > 0 ? windowScaleX : 1.0;
        double safeScaleY = windowScaleY > 0 ? windowScaleY : 1.0;

        double dipX = (physicalX - virtualBounds.X) / safeScaleX;
        double dipY = (physicalY - virtualBounds.Y) / safeScaleY;
        return new WpfPoint(dipX, dipY);
    }

    /// <summary>
    /// 仮想デスクトップ上の物理ピクセル矩形を、オーバーレイウィンドウ基準の論理矩形（DIP）へ変換します。
    /// </summary>
    public static WpfRect PhysicalRectToOverlayDip(
        PixelRect physicalRect,
        PixelRect virtualBounds,
        double windowScaleX,
        double windowScaleY)
    {
        if (physicalRect.IsEmpty)
        {
            return WpfRect.Empty;
        }

        double safeScaleX = windowScaleX > 0 ? windowScaleX : 1.0;
        double safeScaleY = windowScaleY > 0 ? windowScaleY : 1.0;

        double left = (physicalRect.Left - virtualBounds.X) / safeScaleX;
        double top = (physicalRect.Top - virtualBounds.Y) / safeScaleY;
        double width = physicalRect.Width / safeScaleX;
        double height = physicalRect.Height / safeScaleY;

        return new WpfRect(left, top, width, height);
    }

    /// <summary>
    /// 拡大ルーペパネルの配置位置（DIP）を算出します。モニター端ではみ出す場合は自動的に反対側へ反転します。
    /// </summary>
    public static WpfPoint CalculateLoupePosition(
        WpfPoint cursorDip,
        double loupeWidthDip,
        double loupeHeightDip,
        WpfRect monitorDipBounds,
        double offsetDip = 20.0,
        double marginDip = 8.0)
    {
        double x = cursorDip.X + offsetDip;
        if (x + loupeWidthDip > monitorDipBounds.Right - marginDip)
        {
            x = cursorDip.X - offsetDip - loupeWidthDip;
        }

        double y = cursorDip.Y + offsetDip;
        if (y + loupeHeightDip > monitorDipBounds.Bottom - marginDip)
        {
            y = cursorDip.Y - offsetDip - loupeHeightDip;
        }

        return ClampElementToMonitor(x, y, loupeWidthDip, loupeHeightDip, monitorDipBounds, marginDip);
    }

    /// <summary>
    /// 座標・サイズ HUD バッジの配置位置（DIP）を算出します。上端で見切れる場合は下側または内側へ自動配置します。
    /// </summary>
    public static WpfPoint CalculateBadgePosition(
        WpfRect activeDipRect,
        double badgeWidthDip,
        double badgeHeightDip,
        WpfRect monitorDipBounds,
        double gapDip = 8.0,
        double marginDip = 8.0)
    {
        if (activeDipRect.IsEmpty)
        {
            return new WpfPoint(monitorDipBounds.Left + marginDip, monitorDipBounds.Top + marginDip);
        }

        double x = activeDipRect.Left;
        double y = activeDipRect.Top - badgeHeightDip - gapDip;

        if (y < monitorDipBounds.Top + marginDip)
        {
            double belowY = activeDipRect.Bottom + gapDip;
            y = belowY + badgeHeightDip <= monitorDipBounds.Bottom - marginDip
                ? belowY
                : activeDipRect.Top + gapDip;
        }

        return ClampElementToMonitor(x, y, badgeWidthDip, badgeHeightDip, monitorDipBounds, marginDip);
    }

    /// <summary>
    /// 指定された物理座標配下にある最前面ウィンドウ内の最小面積要素（UI要素・子ウィンドウ・ウィンドウ本体）を特定します。
    /// </summary>
    /// <remarks>
    /// 背面ウィンドウの子要素が前面ウィンドウ越しに誤検出されないよう、まず最前面トップレベルウィンドウを確定し、
    /// そのハンドルに属する候補のみから最小領域を選択します。
    /// </remarks>
    public static DetectedRegion? FindHitRegion(
        IReadOnlyList<DetectedRegion> candidates,
        IReadOnlyList<MonitorInfo> monitors,
        int physicalX,
        int physicalY)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(monitors);

        DetectedRegion? frontTopLevel = FindFrontmostTopLevelWindow(candidates, physicalX, physicalY);
        if (frontTopLevel is null)
        {
            return CreateMonitorFallbackRegion(monitors, physicalX, physicalY);
        }

        return FindSmallestRegionInOwner(candidates, frontTopLevel, physicalX, physicalY);
    }

    /// <summary>
    /// 凍結済み仮想デスクトップスナップショットから、指定された物理ピクセル矩形を切り抜いてフリーズ済み画像を返します。
    /// </summary>
    public static BitmapSource CropFromSnapshot(
        BitmapSource snapshot,
        PixelRect virtualBounds,
        PixelRect targetRegion)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        PixelRect clamped = targetRegion.Intersect(virtualBounds);
        if (clamped.IsEmpty)
        {
            throw new ArgumentException("切り抜き対象領域が仮想デスクトップ境界と交差していません。", nameof(targetRegion));
        }

        int relX = clamped.X - virtualBounds.X;
        int relY = clamped.Y - virtualBounds.Y;

        var snapshotBounds = new PixelRect(0, 0, snapshot.PixelWidth, snapshot.PixelHeight);
        PixelRect pixelCrop = new PixelRect(relX, relY, clamped.Width, clamped.Height).Intersect(snapshotBounds);
        if (pixelCrop.IsEmpty)
        {
            throw new ArgumentException("切り抜き対象領域がスナップショット画像範囲外です。", nameof(targetRegion));
        }

        var cropped = new CroppedBitmap(
            snapshot,
            new Int32Rect(pixelCrop.X, pixelCrop.Y, pixelCrop.Width, pixelCrop.Height));
        cropped.Freeze();
        return cropped;
    }

    private static DetectedRegion? FindFrontmostTopLevelWindow(
        IReadOnlyList<DetectedRegion> candidates,
        int physicalX,
        int physicalY)
    {
        DetectedRegion? best = null;
        foreach (DetectedRegion candidate in candidates)
        {
            if (!candidate.IsTopLevelWindow || !candidate.Bounds.Contains(physicalX, physicalY))
            {
                continue;
            }

            if (best is null || candidate.ZOrder < best.ZOrder)
            {
                best = candidate;
            }
        }

        return best;
    }

    private static DetectedRegion FindSmallestRegionInOwner(
        IReadOnlyList<DetectedRegion> candidates,
        DetectedRegion frontTopLevel,
        int physicalX,
        int physicalY)
    {
        DetectedRegion best = frontTopLevel;
        long minArea = frontTopLevel.Bounds.Area;

        foreach (DetectedRegion candidate in candidates)
        {
            if (candidate.OwnerWindowHandle != frontTopLevel.OwnerWindowHandle
                || !candidate.Bounds.Contains(physicalX, physicalY))
            {
                continue;
            }

            long area = candidate.Bounds.Area;
            if (IsBetterCandidate(candidate, area, best, minArea))
            {
                best = candidate;
                minArea = area;
            }
        }

        return best;
    }

    private static bool IsBetterCandidate(
        DetectedRegion candidate,
        long candidateArea,
        DetectedRegion currentBest,
        long currentMinArea)
    {
        if (candidateArea < currentMinArea)
        {
            return true;
        }

        if (candidateArea > currentMinArea)
        {
            return false;
        }

        if (candidate.Depth != currentBest.Depth)
        {
            return candidate.Depth > currentBest.Depth;
        }

        return candidate.ZOrder < currentBest.ZOrder;
    }

    private static DetectedRegion? CreateMonitorFallbackRegion(
        IReadOnlyList<MonitorInfo> monitors,
        int physicalX,
        int physicalY)
    {
        MonitorInfo? monitor = DpiCoordinateService.FindMonitorContainingPoint(monitors, physicalX, physicalY);
        if (monitor is null || monitor.Bounds.IsEmpty)
        {
            return null;
        }

        return new DetectedRegion(
            monitor.Bounds,
            DesktopFallbackTitle,
            int.MaxValue,
            0,
            nint.Zero,
            IsTopLevelWindow: true);
    }

    private static WpfPoint ClampElementToMonitor(
        double x,
        double y,
        double width,
        double height,
        WpfRect monitorDipBounds,
        double marginDip)
    {
        double minX = monitorDipBounds.Left + marginDip;
        double maxX = Math.Max(minX, monitorDipBounds.Right - width - marginDip);
        double minY = monitorDipBounds.Top + marginDip;
        double maxY = Math.Max(minY, monitorDipBounds.Bottom - height - marginDip);

        return new WpfPoint(Math.Clamp(x, minX, maxX), Math.Clamp(y, minY, maxY));
    }
}
