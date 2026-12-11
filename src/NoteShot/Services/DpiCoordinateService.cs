using System.Runtime.InteropServices;
using NoteShot.Models;
using NoteShot.Native;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Services;

/// <summary>
/// Per-Monitor DPI V2 環境における物理ピクセル座標と論理座標（DIP）の相互変換、
/// およびマルチモニター情報の取得・検索を提供するサービスです。
/// </summary>
public sealed class DpiCoordinateService
{
    /// <summary>
    /// Windows 標準の 100% スケールに対応する基準 DPI 値（96 DPI）。
    /// </summary>
    public const double StandardDpi = 96.0;

    /// <summary>
    /// DPI 取得失敗時にフォールバックとして使用される標準 DPI 値（96）。
    /// </summary>
    public const uint DefaultDpi = 96u;

    /// <summary>
    /// 指定された DPI 値に対するスケール倍率（96 DPI = 1.0）を算出します。
    /// </summary>
    /// <param name="dpi">対象 DPI 値。0 の場合は 1.0 を返します。</param>
    /// <returns>スケール倍率。</returns>
    public static double GetScaleFactor(uint dpi)
    {
        return dpi == 0 ? 1.0 : dpi / StandardDpi;
    }

    /// <summary>
    /// 物理ピクセル値を論理座標（DIP）へ変換します。
    /// </summary>
    /// <param name="physicalValue">物理ピクセル値。</param>
    /// <param name="dpi">対象モニターの DPI。</param>
    /// <returns>論理座標（DIP）値。</returns>
    public static double PhysicalToDip(double physicalValue, uint dpi)
    {
        return physicalValue / GetScaleFactor(dpi);
    }

    /// <summary>
    /// 論理座標（DIP）値を物理ピクセル値へ変換します。
    /// </summary>
    /// <param name="dipValue">論理座標（DIP）値。</param>
    /// <param name="dpi">対象モニターの DPI。</param>
    /// <returns>物理ピクセル値。</returns>
    public static double DipToPhysical(double dipValue, uint dpi)
    {
        return dipValue * GetScaleFactor(dpi);
    }

    /// <summary>
    /// 物理ピクセル矩形を指定 DPI に基づいて WPF 論理矩形（DIP）へ変換します。
    /// </summary>
    /// <param name="physicalRect">物理ピクセル矩形。</param>
    /// <param name="dpiX">水平 DPI。</param>
    /// <param name="dpiY">垂直 DPI。</param>
    /// <returns>変換後の論理矩形。入力が空の場合は <see cref="WpfRect.Empty"/>。</returns>
    public static WpfRect PhysicalToDip(PixelRect physicalRect, uint dpiX, uint dpiY)
    {
        if (physicalRect.IsEmpty)
        {
            return WpfRect.Empty;
        }

        return new WpfRect(
            PhysicalToDip(physicalRect.X, dpiX),
            PhysicalToDip(physicalRect.Y, dpiY),
            PhysicalToDip(physicalRect.Width, dpiX),
            PhysicalToDip(physicalRect.Height, dpiY));
    }

    /// <summary>
    /// WPF 論理矩形（DIP）を指定 DPI に基づいて物理ピクセル矩形へ変換します。
    /// </summary>
    /// <param name="dipRect">論理矩形（DIP）。</param>
    /// <param name="dpiX">水平 DPI。</param>
    /// <param name="dpiY">垂直 DPI。</param>
    /// <returns>四捨五入したエッジから構築された物理ピクセル矩形。</returns>
    public static PixelRect DipToPhysical(WpfRect dipRect, uint dpiX, uint dpiY)
    {
        if (dipRect.IsEmpty || dipRect.Width <= 0 || dipRect.Height <= 0)
        {
            return PixelRect.Empty;
        }

        int left = RoundToInt(DipToPhysical(dipRect.Left, dpiX));
        int top = RoundToInt(DipToPhysical(dipRect.Top, dpiY));
        int right = RoundToInt(DipToPhysical(dipRect.Right, dpiX));
        int bottom = RoundToInt(DipToPhysical(dipRect.Bottom, dpiY));

        return PixelRect.FromEdges(left, top, right, bottom);
    }

    /// <summary>
    /// 混在 DPI 環境において、対象モニターの原点を基準とした論理矩形（DIP）へ変換します。
    /// </summary>
    /// <param name="physicalRect">仮想スクリーン上の物理ピクセル矩形。</param>
    /// <param name="monitor">基準となる対象モニター情報。</param>
    /// <returns>対象モニター原点基準の論理矩形（DIP）。</returns>
    public static WpfRect PhysicalToDipRelativeToMonitor(PixelRect physicalRect, MonitorInfo monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        if (physicalRect.IsEmpty)
        {
            return WpfRect.Empty;
        }

        double x = PhysicalToDip(physicalRect.X - monitor.Bounds.X, monitor.DpiX);
        double y = PhysicalToDip(physicalRect.Y - monitor.Bounds.Y, monitor.DpiY);
        double width = PhysicalToDip(physicalRect.Width, monitor.DpiX);
        double height = PhysicalToDip(physicalRect.Height, monitor.DpiY);

        return new WpfRect(x, y, width, height);
    }

    /// <summary>
    /// 対象モニターの原点基準で表された論理矩形（DIP）を仮想スクリーン上の物理ピクセル矩形へ変換します。
    /// </summary>
    /// <param name="dipRect">対象モニター原点基準の論理矩形（DIP）。</param>
    /// <param name="monitor">基準となる対象モニター情報。</param>
    /// <returns>仮想スクリーン上の物理ピクセル矩形。</returns>
    public static PixelRect DipToPhysicalRelativeToMonitor(WpfRect dipRect, MonitorInfo monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        if (dipRect.IsEmpty || dipRect.Width <= 0 || dipRect.Height <= 0)
        {
            return PixelRect.Empty;
        }

        int left = monitor.Bounds.X + RoundToInt(DipToPhysical(dipRect.Left, monitor.DpiX));
        int top = monitor.Bounds.Y + RoundToInt(DipToPhysical(dipRect.Top, monitor.DpiY));
        int right = monitor.Bounds.X + RoundToInt(DipToPhysical(dipRect.Right, monitor.DpiX));
        int bottom = monitor.Bounds.Y + RoundToInt(DipToPhysical(dipRect.Bottom, monitor.DpiY));

        return PixelRect.FromEdges(left, top, right, bottom);
    }

    /// <summary>
    /// 指定された物理座標点を含むモニターを検索します。見つからない場合はプライマリまたは先頭モニターへフォールバックします。
    /// </summary>
    /// <param name="monitors">候補モニター一覧。</param>
    /// <param name="physicalX">物理 X 座標。</param>
    /// <param name="physicalY">物理 Y 座標。</param>
    /// <returns>該当するモニター情報。候補が空の場合は <see langword="null"/>。</returns>
    public static MonitorInfo? FindMonitorContainingPoint(
        IEnumerable<MonitorInfo> monitors,
        int physicalX,
        int physicalY)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        MonitorInfo? primary = null;
        MonitorInfo? first = null;

        foreach (MonitorInfo monitor in monitors)
        {
            first ??= monitor;
            if (monitor.IsPrimary)
            {
                primary ??= monitor;
            }

            if (monitor.Bounds.Contains(physicalX, physicalY))
            {
                return monitor;
            }
        }

        return primary ?? first;
    }

    /// <summary>
    /// 指定された物理矩形との交差面積が最大のモニターを検索します。交差しない場合はプライマリまたは先頭へフォールバックします。
    /// </summary>
    /// <param name="monitors">候補モニター一覧。</param>
    /// <param name="rect">判定対象の物理矩形。</param>
    /// <returns>最も関連性の高いモニター情報。候補が空の場合は <see langword="null"/>。</returns>
    public static MonitorInfo? FindMonitorForRect(IEnumerable<MonitorInfo> monitors, PixelRect rect)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        MonitorInfo? bestMatch = null;
        long maxIntersectionArea = 0;
        MonitorInfo? primary = null;
        MonitorInfo? first = null;

        foreach (MonitorInfo monitor in monitors)
        {
            first ??= monitor;
            if (monitor.IsPrimary)
            {
                primary ??= monitor;
            }

            long area = monitor.Bounds.Intersect(rect).Area;
            if (area > maxIntersectionArea)
            {
                maxIntersectionArea = area;
                bestMatch = monitor;
            }
        }

        return bestMatch ?? primary ?? first;
    }

    /// <summary>
    /// モニター一覧をすべて包含する仮想デスクトップ全体の物理境界を算出します。
    /// </summary>
    /// <param name="monitors">対象モニター一覧。</param>
    /// <returns>仮想デスクトップ全体の <see cref="PixelRect"/>。有効なモニターがない場合は <see cref="PixelRect.Empty"/>。</returns>
    public static PixelRect GetVirtualScreenBounds(IEnumerable<MonitorInfo> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        bool hasAny = false;
        int minLeft = int.MaxValue;
        int minTop = int.MaxValue;
        int maxRight = int.MinValue;
        int maxBottom = int.MinValue;

        foreach (MonitorInfo monitor in monitors)
        {
            if (monitor.Bounds.IsEmpty)
            {
                continue;
            }

            hasAny = true;
            minLeft = Math.Min(minLeft, monitor.Bounds.Left);
            minTop = Math.Min(minTop, monitor.Bounds.Top);
            maxRight = Math.Max(maxRight, monitor.Bounds.Right);
            maxBottom = Math.Max(maxBottom, monitor.Bounds.Bottom);
        }

        return hasAny
            ? PixelRect.FromEdges(minLeft, minTop, maxRight, maxBottom)
            : PixelRect.Empty;
    }

    /// <summary>
    /// 現在接続されているすべてのディスプレイモニター情報と DPI を取得します。
    /// </summary>
    /// <returns>モニター情報の読み取り専用リスト。</returns>
    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();
        CaptureNativeMethods.MonitorEnumProc callback = (nint hMonitor, nint _, ref CaptureNativeMethods.NativeRect _, nint _) =>
        {
            if (TryCreateMonitorInfo(hMonitor) is { } info)
            {
                monitors.Add(info);
            }

            return true;
        };

        CaptureNativeMethods.EnumDisplayMonitors(nint.Zero, nint.Zero, callback, nint.Zero);
        return monitors;
    }

    /// <summary>
    /// 現在の仮想デスクトップ全体の物理矩形を Win32 システムメトリクスから取得します。
    /// </summary>
    /// <returns>仮想デスクトップ全体の <see cref="PixelRect"/>。</returns>
    public PixelRect GetVirtualScreenBounds()
    {
        int x = CaptureNativeMethods.GetSystemMetrics(CaptureNativeMethods.SmXVirtualScreen);
        int y = CaptureNativeMethods.GetSystemMetrics(CaptureNativeMethods.SmYVirtualScreen);
        int width = CaptureNativeMethods.GetSystemMetrics(CaptureNativeMethods.SmCxVirtualScreen);
        int height = CaptureNativeMethods.GetSystemMetrics(CaptureNativeMethods.SmCyVirtualScreen);

        return width > 0 && height > 0
            ? new PixelRect(x, y, width, height)
            : PixelRect.Empty;
    }

    /// <summary>
    /// 現在のマウスカーソルが所在するモニター情報を取得します。
    /// </summary>
    /// <returns>カーソル所在モニター情報。取得できない場合は <see langword="null"/>。</returns>
    public MonitorInfo? GetCursorMonitor()
    {
        if (!CaptureNativeMethods.GetCursorPos(out CaptureNativeMethods.NativePoint point))
        {
            return null;
        }

        nint hMonitor = CaptureNativeMethods.MonitorFromPoint(point, CaptureNativeMethods.MonitorDefaultToNearest);
        return hMonitor != nint.Zero ? TryCreateMonitorInfo(hMonitor) : null;
    }

    private static MonitorInfo? TryCreateMonitorInfo(nint hMonitor)
    {
        var nativeInfo = new CaptureNativeMethods.NativeMonitorInfo
        {
            CbSize = Marshal.SizeOf<CaptureNativeMethods.NativeMonitorInfo>()
        };

        if (!CaptureNativeMethods.GetMonitorInfoW(hMonitor, ref nativeInfo))
        {
            return null;
        }

        var bounds = PixelRect.FromEdges(
            nativeInfo.RcMonitor.Left,
            nativeInfo.RcMonitor.Top,
            nativeInfo.RcMonitor.Right,
            nativeInfo.RcMonitor.Bottom);
        var workArea = PixelRect.FromEdges(
            nativeInfo.RcWork.Left,
            nativeInfo.RcWork.Top,
            nativeInfo.RcWork.Right,
            nativeInfo.RcWork.Bottom);
        bool isPrimary = (nativeInfo.DwFlags & CaptureNativeMethods.MonitorInfoPrimary) != 0;

        (uint dpiX, uint dpiY) = QueryEffectiveDpi(hMonitor);
        return new MonitorInfo(bounds, workArea, dpiX, dpiY, isPrimary);
    }

    private static (uint DpiX, uint DpiY) QueryEffectiveDpi(nint hMonitor)
    {
        try
        {
            int hr = CaptureNativeMethods.GetDpiForMonitor(
                hMonitor,
                CaptureNativeMethods.MdtEffectiveDpi,
                out uint dpiX,
                out uint dpiY);

            if (hr == 0 && dpiX > 0 && dpiY > 0)
            {
                return (dpiX, dpiY);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // shcore.dll 非対応環境では標準 DPI へフォールバックする
        }

        return (DefaultDpi, DefaultDpi);
    }

    private static int RoundToInt(double value)
    {
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
