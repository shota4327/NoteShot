using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// マウスホバー時の自動検出対象となるウィンドウおよび UI 要素矩形を収集するインターフェースです。
/// </summary>
public interface IWindowRegionDetector
{
    /// <summary>
    /// 現在のデスクトップ上で可視状態のトップレベルウィンドウおよび子ウィンドウ矩形を Z オーダー順に収集します。
    /// </summary>
    /// <param name="virtualBounds">仮想デスクトップ全体の物理境界。</param>
    /// <param name="excludeWindowHandle">除外するウィンドウハンドル（オーバーレイ自身など）。</param>
    /// <returns>検出された領域候補の一覧。</returns>
    IReadOnlyList<DetectedRegion> DetectWindowRegions(PixelRect virtualBounds, nint excludeWindowHandle = 0);

    /// <summary>
    /// 取得済みトップレベルウィンドウの配下にある UI Automation 要素矩形を浅い階層・時間予算内で非同期収集します。
    /// </summary>
    /// <param name="topLevelWindows">走査対象のトップレベルウィンドウ一覧。</param>
    /// <param name="virtualBounds">仮想デスクトップ全体の物理境界。</param>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>追加検出された UI 要素候補の一覧。</returns>
    Task<IReadOnlyList<DetectedRegion>> DetectUiAutomationRegionsAsync(
        IReadOnlyList<DetectedRegion> topLevelWindows,
        PixelRect virtualBounds,
        CancellationToken cancellationToken);
}

/// <summary>
/// Win32 API（<c>EnumWindows</c> / DWM / <c>EnumChildWindows</c>）と浅層 UI Automation を併用して
/// ウィンドウおよび UI 要素矩形を高速・安全に収集するサービスです。
/// </summary>
public sealed class WindowRegionDetector : IWindowRegionDetector
{
    private const int MinElementSize = 16;
    private const int MaxUiDepth = 2;
    private const int MaxElementsPerWindow = 40;
    private const int MaxTotalUiElements = 200;
    private const int MaxUiAutomationTopWindows = 12;
    private const int UiAutomationBudgetMs = 250;
    private const string DefaultElementTitle = "Element";
    private const string DefaultWindowTitle = "Window";

    private static readonly HashSet<ControlType> AllowedUiControlTypes =
    [
        ControlType.Pane,
        ControlType.Document,
        ControlType.Group,
        ControlType.List,
        ControlType.Tree,
        ControlType.DataGrid,
        ControlType.Table,
        ControlType.Tab,
        ControlType.Window
    ];

    private static readonly HashSet<string> ExcludedShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd"
    };

    /// <inheritdoc />
    public IReadOnlyList<DetectedRegion> DetectWindowRegions(PixelRect virtualBounds, nint excludeWindowHandle = 0)
    {
        if (virtualBounds.IsEmpty)
        {
            return [];
        }

        var regions = new List<DetectedRegion>();
        int zOrder = 0;

        CaptureNativeMethods.EnumWindows((hwnd, _) =>
        {
            if (ShouldIncludeTopLevelWindow(hwnd, excludeWindowHandle, virtualBounds, out PixelRect bounds, out string title))
            {
                int currentZ = zOrder++;
                regions.Add(new DetectedRegion(bounds, title, currentZ, Depth: 0, hwnd, IsTopLevelWindow: true));
                TryAddClientAreaRegion(hwnd, currentZ, bounds, title, regions);
                CollectChildWindows(hwnd, currentZ, bounds, title, regions);
            }

            return true;
        }, nint.Zero);

        return regions;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DetectedRegion>> DetectUiAutomationRegionsAsync(
        IReadOnlyList<DetectedRegion> topLevelWindows,
        PixelRect virtualBounds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(topLevelWindows);

        if (topLevelWindows.Count == 0 || virtualBounds.IsEmpty)
        {
            return Task.FromResult<IReadOnlyList<DetectedRegion>>([]);
        }

        return Task.Run(() => CollectUiAutomationRegions(topLevelWindows, virtualBounds, cancellationToken), cancellationToken);
    }

    private static IReadOnlyList<DetectedRegion> CollectUiAutomationRegions(
        IReadOnlyList<DetectedRegion> topLevelWindows,
        PixelRect virtualBounds,
        CancellationToken cancellationToken)
    {
        var results = new List<DetectedRegion>();
        var stopwatch = Stopwatch.StartNew();
        int inspectedWindows = 0;

        foreach (DetectedRegion owner in topLevelWindows)
        {
            if (cancellationToken.IsCancellationRequested
                || stopwatch.ElapsedMilliseconds >= UiAutomationBudgetMs
                || results.Count >= MaxTotalUiElements
                || inspectedWindows >= MaxUiAutomationTopWindows)
            {
                break;
            }

            if (!owner.IsTopLevelWindow || owner.OwnerWindowHandle == nint.Zero)
            {
                continue;
            }

            inspectedWindows++;
            CollectElementsForWindow(owner, virtualBounds, results, stopwatch, cancellationToken);
        }

        return results;
    }

    private static void CollectElementsForWindow(
        DetectedRegion owner,
        PixelRect virtualBounds,
        List<DetectedRegion> results,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(owner.OwnerWindowHandle);
            if (root is null)
            {
                return;
            }

            PixelRect ownerClamp = owner.Bounds.Intersect(virtualBounds);
            if (ownerClamp.IsEmpty)
            {
                return;
            }

            int addedForWindow = 0;
            TraverseControlTree(root, owner, ownerClamp, depth: 1, results, ref addedForWindow, stopwatch, cancellationToken);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
        {
            // UI Automation 非対応または破棄済みウィンドウは無視して続行する
        }
    }

    private static void TraverseControlTree(
        AutomationElement parent,
        DetectedRegion owner,
        PixelRect ownerClamp,
        int depth,
        List<DetectedRegion> results,
        ref int addedForWindow,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        if (depth > MaxUiDepth
            || addedForWindow >= MaxElementsPerWindow
            || results.Count >= MaxTotalUiElements
            || stopwatch.ElapsedMilliseconds >= UiAutomationBudgetMs
            || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        AutomationElement? child = SafeGetFirstChild(parent);
        while (child is not null)
        {
            if (addedForWindow >= MaxElementsPerWindow
                || results.Count >= MaxTotalUiElements
                || stopwatch.ElapsedMilliseconds >= UiAutomationBudgetMs
                || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (TryCreateUiRegion(child, owner, ownerClamp, depth, out DetectedRegion? region))
            {
                results.Add(region!);
                addedForWindow++;
            }

            if (depth < MaxUiDepth)
            {
                TraverseControlTree(child, owner, ownerClamp, depth + 1, results, ref addedForWindow, stopwatch, cancellationToken);
            }

            child = SafeGetNextSibling(child);
        }
    }

    private static AutomationElement? SafeGetFirstChild(AutomationElement element)
    {
        try
        {
            return TreeWalker.ControlViewWalker.GetFirstChild(element);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
        {
            return null;
        }
    }

    private static AutomationElement? SafeGetNextSibling(AutomationElement element)
    {
        try
        {
            return TreeWalker.ControlViewWalker.GetNextSibling(element);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool TryCreateUiRegion(
        AutomationElement element,
        DetectedRegion owner,
        PixelRect ownerClamp,
        int depth,
        out DetectedRegion? region)
    {
        region = null;
        try
        {
            if (!AllowedUiControlTypes.Contains(element.Current.ControlType))
            {
                return false;
            }

            System.Windows.Rect rect = element.Current.BoundingRectangle;
            if (rect.IsEmpty
                || double.IsNaN(rect.Width)
                || double.IsNaN(rect.Height)
                || double.IsInfinity(rect.Width)
                || double.IsInfinity(rect.Height))
            {
                return false;
            }

            var rawBounds = PixelRect.FromEdges(
                (int)Math.Round(rect.Left),
                (int)Math.Round(rect.Top),
                (int)Math.Round(rect.Right),
                (int)Math.Round(rect.Bottom));
            PixelRect clamped = rawBounds.Intersect(ownerClamp);

            if (!OverlaySelectionCalculator.ShouldIncludeSubRegion(clamped, owner.Bounds))
            {
                return false;
            }

            string name = element.Current.Name;
            string title = string.IsNullOrWhiteSpace(name) ? owner.Title : name.Trim();
            if (string.IsNullOrEmpty(title))
            {
                title = DefaultElementTitle;
            }

            region = new DetectedRegion(clamped, title, owner.ZOrder, depth, owner.OwnerWindowHandle, IsTopLevelWindow: false);
            return true;
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool ShouldIncludeTopLevelWindow(
        nint hwnd,
        nint excludeWindowHandle,
        PixelRect virtualBounds,
        out PixelRect clampedBounds,
        out string title)
    {
        clampedBounds = PixelRect.Empty;
        title = DefaultWindowTitle;

        if (hwnd == nint.Zero
            || hwnd == excludeWindowHandle
            || !CaptureNativeMethods.IsWindowVisible(hwnd)
            || CaptureNativeMethods.IsIconic(hwnd)
            || IsWindowCloaked(hwnd)
            || IsClickThroughWindow(hwnd)
            || IsExcludedShellWindow(hwnd))
        {
            return false;
        }

        PixelRect rawBounds = TryGetWindowBounds(hwnd);
        clampedBounds = rawBounds.Intersect(virtualBounds);
        if (clampedBounds.Width < MinElementSize || clampedBounds.Height < MinElementSize)
        {
            return false;
        }

        title = GetWindowTitle(hwnd);
        return true;
    }

    private static void TryAddClientAreaRegion(
        nint ownerHwnd,
        int ownerZOrder,
        PixelRect ownerBounds,
        string ownerTitle,
        List<DetectedRegion> regions)
    {
        if (!CaptureNativeMethods.GetClientRect(ownerHwnd, out CaptureNativeMethods.NativeRect clientRect))
        {
            return;
        }

        int width = clientRect.Right - clientRect.Left;
        int height = clientRect.Bottom - clientRect.Top;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var topLeft = new CaptureNativeMethods.NativePoint { X = clientRect.Left, Y = clientRect.Top };
        if (!CaptureNativeMethods.ClientToScreen(ownerHwnd, ref topLeft))
        {
            return;
        }

        var clientBounds = new PixelRect(topLeft.X, topLeft.Y, width, height).Intersect(ownerBounds);
        if (OverlaySelectionCalculator.ShouldIncludeSubRegion(clientBounds, ownerBounds))
        {
            regions.Add(new DetectedRegion(clientBounds, ownerTitle, ownerZOrder, Depth: 1, ownerHwnd, IsTopLevelWindow: false));
        }
    }

    private static void CollectChildWindows(
        nint ownerHwnd,
        int ownerZOrder,
        PixelRect ownerBounds,
        string ownerTitle,
        List<DetectedRegion> regions)
    {
        CaptureNativeMethods.EnumChildWindows(ownerHwnd, (childHwnd, _) =>
        {
            if (!CaptureNativeMethods.IsWindowVisible(childHwnd) || IsClickThroughWindow(childHwnd))
            {
                return true;
            }

            if (!CaptureNativeMethods.GetWindowRect(childHwnd, out CaptureNativeMethods.NativeRect rect))
            {
                return true;
            }

            var childBounds = PixelRect.FromEdges(rect.Left, rect.Top, rect.Right, rect.Bottom)
                .Intersect(ownerBounds);
            if (!OverlaySelectionCalculator.ShouldIncludeSubRegion(childBounds, ownerBounds))
            {
                return true;
            }

            regions.Add(new DetectedRegion(childBounds, ownerTitle, ownerZOrder, Depth: 1, ownerHwnd, IsTopLevelWindow: false));
            return true;
        }, nint.Zero);
    }

    private static bool IsWindowCloaked(nint hwnd)
    {
        int hr = CaptureNativeMethods.DwmGetWindowAttribute(
            hwnd,
            CaptureNativeMethods.DwmwaCloaked,
            out int cloaked,
            sizeof(int));

        return hr == 0 && cloaked != 0;
    }

    private static bool IsClickThroughWindow(nint hwnd)
    {
        int exStyle = CaptureNativeMethods.GetWindowLongW(hwnd, CaptureNativeMethods.GwlExStyle);
        const int transparentLayered = CaptureNativeMethods.WsExTransparent | CaptureNativeMethods.WsExLayered;
        return (exStyle & transparentLayered) == transparentLayered;
    }

    private static bool IsExcludedShellWindow(nint hwnd)
    {
        char[] buffer = new char[128];
        int length = CaptureNativeMethods.GetClassNameW(hwnd, buffer, buffer.Length);
        if (length <= 0)
        {
            return false;
        }

        string className = new(buffer, 0, length);
        return ExcludedShellClasses.Contains(className);
    }

    private static PixelRect TryGetWindowBounds(nint hwnd)
    {
        int rectSize = Marshal.SizeOf<CaptureNativeMethods.NativeRect>();
        if (CaptureNativeMethods.DwmGetWindowAttribute(
                hwnd,
                CaptureNativeMethods.DwmwaExtendedFrameBounds,
                out CaptureNativeMethods.NativeRect dwmRect,
                rectSize) == 0)
        {
            var extendedBounds = PixelRect.FromEdges(dwmRect.Left, dwmRect.Top, dwmRect.Right, dwmRect.Bottom);
            if (!extendedBounds.IsEmpty)
            {
                return extendedBounds;
            }
        }

        if (CaptureNativeMethods.GetWindowRect(hwnd, out CaptureNativeMethods.NativeRect winRect))
        {
            return PixelRect.FromEdges(winRect.Left, winRect.Top, winRect.Right, winRect.Bottom);
        }

        return PixelRect.Empty;
    }

    private static string GetWindowTitle(nint hwnd)
    {
        int length = CaptureNativeMethods.GetWindowTextLengthW(hwnd);
        if (length <= 0)
        {
            return DefaultWindowTitle;
        }

        char[] buffer = new char[length + 1];
        int copiedLength = CaptureNativeMethods.GetWindowTextW(hwnd, buffer, buffer.Length);
        if (copiedLength <= 0)
        {
            return DefaultWindowTitle;
        }

        string title = new string(buffer, 0, copiedLength).Trim();
        return string.IsNullOrEmpty(title) ? DefaultWindowTitle : title;
    }
}
