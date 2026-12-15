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

    /// <summary>
    /// 子ウィンドウ／UI 要素の自動検出対象とする最小幅（物理ピクセル）。
    /// </summary>
    public const int MinSubRegionWidth = 80;

    /// <summary>
    /// 子ウィンドウ／UI 要素の自動検出対象とする最小高さ（物理ピクセル）。
    /// </summary>
    public const int MinSubRegionHeight = 80;

    /// <summary>
    /// 親ウィンドウを覆うラッパー要素を除外するための最大面積比（85%）。
    /// </summary>
    public const double MaxSubRegionAreaRatio = 0.85;

    /// <summary>
    /// ウィンドウ全体選択を優先する上部タイトルバー／タブ帯の高さ基準（DIP）。
    /// </summary>
    public const double WindowTitleBarPreferenceDip = 40.0;

    /// <summary>
    /// ウィンドウ全体選択を優先する左右下端フレーム帯の幅基準（DIP）。
    /// </summary>
    public const double WindowBorderPreferenceDip = 12.0;

    /// <summary>
    /// タイトルバーを除外したクライアント領域とみなす最小上端オフセット（物理ピクセル）。
    /// </summary>
    public const int MinTitleBarExclusionPx = 16;

    /// <summary>
    /// 拡大ルーペパネルを画面端から離す既定余白（DIP）。
    /// </summary>
    public const double DefaultLoupeMarginDip = 16.0;

    /// <summary>
    /// 右下固定配置中の拡大ルーペへカーソルが接近したとみなす退避判定余白（DIP）。
    /// </summary>
    public const double DefaultLoupeAvoidancePaddingDip = 48.0;

    private const int DuplicateBoundsTolerancePx = 8;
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
    /// 拡大ルーペパネルの配置位置（DIP）を算出します。通常時は対象モニターの右下へ固定配置し、
    /// カーソルが右下付近へ接近した場合は左下へ退避させます。
    /// </summary>
    public static WpfPoint CalculateLoupePosition(
        WpfPoint cursorDip,
        double loupeWidthDip,
        double loupeHeightDip,
        WpfRect monitorDipBounds,
        double marginDip = DefaultLoupeMarginDip,
        double avoidancePaddingDip = DefaultLoupeAvoidancePaddingDip)
    {
        double rightX = monitorDipBounds.Right - loupeWidthDip - marginDip;
        double bottomY = monitorDipBounds.Bottom - loupeHeightDip - marginDip;

        bool isNearBottomRight = cursorDip.X >= rightX - avoidancePaddingDip
            && cursorDip.Y >= bottomY - avoidancePaddingDip;

        double targetX = isNearBottomRight
            ? monitorDipBounds.Left + marginDip
            : rightX;

        return ClampElementToMonitor(targetX, bottomY, loupeWidthDip, loupeHeightDip, monitorDipBounds, marginDip);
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
    /// 子ウィンドウまたは UI 要素が自動検出のサブ領域として有効（十分なサイズがあり、かつ親全体を覆うラッパーでない）かを判定します。
    /// ただし、タイトルバー部分を除外した標準アプリのクライアント領域は面積比 85% 超でも例外的に許可します。
    /// </summary>
    public static bool ShouldIncludeSubRegion(PixelRect childBounds, PixelRect ownerWindowBounds)
    {
        if (childBounds.IsEmpty || ownerWindowBounds.IsEmpty)
        {
            return false;
        }

        if (childBounds.Width < MinSubRegionWidth || childBounds.Height < MinSubRegionHeight)
        {
            return false;
        }

        double areaRatio = (double)childBounds.Area / ownerWindowBounds.Area;
        return areaRatio <= MaxSubRegionAreaRatio || IsTitleBarExcludedClientArea(childBounds, ownerWindowBounds);
    }

    /// <summary>
    /// タイトルバー部分を除いたウィンドウクライアント領域（全面ラッパーではない除外領域）であるかを判定します。
    /// </summary>
    public static bool IsTitleBarExcludedClientArea(PixelRect childBounds, PixelRect ownerWindowBounds)
    {
        if (childBounds.IsEmpty || ownerWindowBounds.IsEmpty)
        {
            return false;
        }

        return childBounds.Top >= ownerWindowBounds.Top + MinTitleBarExclusionPx
            && !AreNearlySameBounds(childBounds, ownerWindowBounds);
    }

    /// <summary>
    /// カーソル位置がウィンドウ上部のタイトルバー／タブ帯または外周フレーム帯にあり、ウィンドウ全体を優先すべきかを判定します。
    /// </summary>
    public static bool IsInWindowFramePreferenceZone(
        PixelRect windowBounds,
        int physicalX,
        int physicalY,
        double scaleX = 1.0,
        double scaleY = 1.0)
    {
        if (!windowBounds.Contains(physicalX, physicalY))
        {
            return false;
        }

        double safeScaleX = scaleX > 0 ? scaleX : 1.0;
        double safeScaleY = scaleY > 0 ? scaleY : 1.0;

        int topBand = Math.Max(32, (int)Math.Round(WindowTitleBarPreferenceDip * safeScaleY));
        int borderX = Math.Max(8, (int)Math.Round(WindowBorderPreferenceDip * safeScaleX));
        int borderY = Math.Max(8, (int)Math.Round(WindowBorderPreferenceDip * safeScaleY));

        return physicalY < windowBounds.Top + topBand
            || physicalX < windowBounds.Left + borderX
            || physicalX >= windowBounds.Right - borderX
            || physicalY >= windowBounds.Bottom - borderY;
    }

    /// <summary>
    /// 指定された物理座標配下における自動検出候補の優先階層一覧（有効ペイン／ウィンドウ全体／デスクトップ）を返します。
    /// </summary>
    public static IReadOnlyList<DetectedRegion> GetHitRegionHierarchy(
        IReadOnlyList<DetectedRegion> candidates,
        IReadOnlyList<MonitorInfo> monitors,
        int physicalX,
        int physicalY)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(monitors);

        DetectedRegion? monitorFallback = CreateMonitorFallbackRegion(monitors, physicalX, physicalY);
        DetectedRegion? frontTopLevel = FindFrontmostTopLevelWindow(candidates, physicalX, physicalY);
        if (frontTopLevel is null)
        {
            return monitorFallback is not null ? [monitorFallback] : [];
        }

        List<DetectedRegion> subRegions = CollectValidSubRegions(candidates, frontTopLevel, physicalX, physicalY);
        MonitorInfo? monitor = DpiCoordinateService.FindMonitorContainingPoint(monitors, physicalX, physicalY);
        bool preferWindowFrame = IsInWindowFramePreferenceZone(
            frontTopLevel.Bounds,
            physicalX,
            physicalY,
            monitor?.ScaleX ?? 1.0,
            monitor?.ScaleY ?? 1.0);

        return BuildOrderedHierarchy(frontTopLevel, subRegions, monitorFallback, preferWindowFrame);
    }

    /// <summary>
    /// 指定された物理座標配下にある最優先の自動検出領域（有効ペイン・ウィンドウ本体・モニター）を特定します。
    /// </summary>
    /// <remarks>
    /// 背面ウィンドウの子要素が前面ウィンドウ越しに誤検出されないよう、まず最前面トップレベルウィンドウを確定し、
    /// そのハンドルに属する候補のみを対象とします。
    /// </remarks>
    public static DetectedRegion? FindHitRegion(
        IReadOnlyList<DetectedRegion> candidates,
        IReadOnlyList<MonitorInfo> monitors,
        int physicalX,
        int physicalY)
    {
        IReadOnlyList<DetectedRegion> hierarchy = GetHitRegionHierarchy(candidates, monitors, physicalX, physicalY);
        return hierarchy.Count > 0 ? hierarchy[0] : null;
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

        var cropped = new WriteableBitmap(
            pixelCrop.Width,
            pixelCrop.Height,
            snapshot.DpiX,
            snapshot.DpiY,
            snapshot.Format,
            snapshot.Palette);
        cropped.Lock();

        try
        {
            snapshot.CopyPixels(
                new Int32Rect(pixelCrop.X, pixelCrop.Y, pixelCrop.Width, pixelCrop.Height),
                cropped.BackBuffer,
                cropped.BackBufferStride * pixelCrop.Height,
                cropped.BackBufferStride);
            cropped.AddDirtyRect(new Int32Rect(0, 0, pixelCrop.Width, pixelCrop.Height));
        }
        finally
        {
            cropped.Unlock();
        }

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

    private static List<DetectedRegion> CollectValidSubRegions(
        IReadOnlyList<DetectedRegion> candidates,
        DetectedRegion frontTopLevel,
        int physicalX,
        int physicalY)
    {
        List<DetectedRegion> matching = [];
        foreach (DetectedRegion candidate in candidates)
        {
            if (candidate.IsTopLevelWindow
                || candidate.OwnerWindowHandle != frontTopLevel.OwnerWindowHandle
                || !candidate.Bounds.Contains(physicalX, physicalY)
                || !ShouldIncludeSubRegion(candidate.Bounds, frontTopLevel.Bounds))
            {
                continue;
            }

            matching.Add(candidate);
        }

        matching.Sort((left, right) =>
        {
            int areaCompare = left.Bounds.Area.CompareTo(right.Bounds.Area);
            if (areaCompare != 0)
            {
                return areaCompare;
            }

            int depthCompare = right.Depth.CompareTo(left.Depth);
            return depthCompare != 0 ? depthCompare : left.ZOrder.CompareTo(right.ZOrder);
        });

        var deduplicated = new List<DetectedRegion>();
        foreach (DetectedRegion candidate in matching)
        {
            if (AreNearlySameBounds(candidate.Bounds, frontTopLevel.Bounds)
                || deduplicated.Any(existing => AreNearlySameBounds(existing.Bounds, candidate.Bounds)))
            {
                continue;
            }

            deduplicated.Add(candidate);
        }

        return deduplicated;
    }

    private static IReadOnlyList<DetectedRegion> BuildOrderedHierarchy(
        DetectedRegion frontTopLevel,
        IReadOnlyList<DetectedRegion> subRegions,
        DetectedRegion? monitorFallback,
        bool preferWindowFrame)
    {
        bool includeMonitor = monitorFallback is not null
            && !AreNearlySameBounds(monitorFallback.Bounds, frontTopLevel.Bounds);

        var hierarchy = new List<DetectedRegion>(subRegions.Count + 2);
        if (preferWindowFrame)
        {
            hierarchy.Add(frontTopLevel);
            if (includeMonitor)
            {
                hierarchy.Add(monitorFallback!);
            }

            hierarchy.AddRange(subRegions);
            return hierarchy;
        }

        hierarchy.AddRange(subRegions);
        hierarchy.Add(frontTopLevel);
        if (includeMonitor)
        {
            hierarchy.Add(monitorFallback!);
        }

        return hierarchy;
    }

    private static bool AreNearlySameBounds(PixelRect a, PixelRect b)
    {
        return Math.Abs(a.Left - b.Left) <= DuplicateBoundsTolerancePx
            && Math.Abs(a.Top - b.Top) <= DuplicateBoundsTolerancePx
            && Math.Abs(a.Right - b.Right) <= DuplicateBoundsTolerancePx
            && Math.Abs(a.Bottom - b.Bottom) <= DuplicateBoundsTolerancePx;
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
