using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// 画面キャプチャ処理（任意矩形・全画面・アクティブウィンドウ）を提供するサービスインターフェースです。
/// </summary>
public interface ICaptureService
{
    /// <summary>
    /// 指定された物理ピクセル矩形の画面領域をキャプチャします。
    /// </summary>
    /// <param name="region">キャプチャ対象の物理ピクセル矩形。</param>
    /// <param name="includeMouseCursor">撮影画像へマウスカーソルを合成する場合は <see langword="true"/>。</param>
    /// <returns>フリーズ済みの <see cref="BitmapSource"/>。</returns>
    BitmapSource CaptureRegion(PixelRect region, bool includeMouseCursor = false);

    /// <summary>
    /// 指定された対象範囲で全画面キャプチャを実行します。
    /// </summary>
    /// <param name="target">全画面キャプチャ対象（全モニターまたはカーソル所在モニター）。</param>
    /// <param name="includeMouseCursor">撮影画像へマウスカーソルを合成する場合は <see langword="true"/>。</param>
    /// <returns>キャプチャ結果。有効な画面領域が取得できない場合は <see langword="null"/>。</returns>
    CaptureResult? CaptureFullScreen(
        FullScreenCaptureTarget target = FullScreenCaptureTarget.AllMonitors,
        bool includeMouseCursor = false);

    /// <summary>
    /// 最前面のアクティブウィンドウ（ドロップシャドウ除外済み）をキャプチャします。
    /// </summary>
    /// <param name="includeMouseCursor">撮影画像へマウスカーソルを合成する場合は <see langword="true"/>。</param>
    /// <returns>キャプチャ結果。最小化中や有効領域がない場合は <see langword="null"/>。</returns>
    CaptureResult? CaptureActiveWindow(bool includeMouseCursor = false);
}

/// <summary>
/// Win32 GDI（<c>BitBlt</c>）および DWM API を用いて画面キャプチャを実行するサービスです。
/// </summary>
public sealed class CaptureService : ICaptureService
{
    private const string FullScreenTitle = "FullScreen";
    private const string DefaultWindowTitle = "Window";

    private readonly DpiCoordinateService _dpiCoordinateService;

    /// <summary>
    /// <see cref="CaptureService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="dpiCoordinateService">座標・モニター情報を提供するサービス。</param>
    public CaptureService(DpiCoordinateService dpiCoordinateService)
    {
        _dpiCoordinateService = dpiCoordinateService ?? throw new ArgumentNullException(nameof(dpiCoordinateService));
    }

    /// <inheritdoc />
    public BitmapSource CaptureRegion(PixelRect region, bool includeMouseCursor = false)
    {
        if (region.IsEmpty)
        {
            throw new ArgumentException("キャプチャ対象領域の幅および高さは 1 ピクセル以上である必要があります。", nameof(region));
        }

        using SafeWindowDcHandle screenDc = SafeWindowDcHandle.FromWindow(nint.Zero);
        if (screenDc.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "画面デバイスコンテキストの取得に失敗しました。");
        }

        using SafeMemoryDcHandle memoryDc = CaptureNativeMethods.CreateCompatibleDC(screenDc.DangerousGetHandle());
        if (memoryDc.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "互換メモリデバイスコンテキストの作成に失敗しました。");
        }

        using SafeGdiObjectHandle bitmap = CaptureNativeMethods.CreateCompatibleBitmap(
            screenDc.DangerousGetHandle(),
            region.Width,
            region.Height);
        if (bitmap.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "互換ビットマップの作成に失敗しました。");
        }

        CopyScreenToBitmap(screenDc, memoryDc, bitmap, region, includeMouseCursor);

        // HBITMAP を using スコープ内で即時解放できるよう、WPF 側へピクセルをコピーして Freeze する
        BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
            bitmap.DangerousGetHandle(),
            nint.Zero,
            Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();
        return source;
    }

    /// <inheritdoc />
    public CaptureResult? CaptureFullScreen(
        FullScreenCaptureTarget target = FullScreenCaptureTarget.AllMonitors,
        bool includeMouseCursor = false)
    {
        PixelRect bounds = target == FullScreenCaptureTarget.CursorMonitor
            ? _dpiCoordinateService.GetCursorMonitor()?.Bounds ?? _dpiCoordinateService.GetVirtualScreenBounds()
            : _dpiCoordinateService.GetVirtualScreenBounds();

        if (bounds.IsEmpty)
        {
            return null;
        }

        BitmapSource image = CaptureRegion(bounds, includeMouseCursor);
        return new CaptureResult(
            image,
            bounds,
            CaptureMode.FullScreen,
            FullScreenTitle,
            DateTimeOffset.Now);
    }

    /// <inheritdoc />
    public CaptureResult? CaptureActiveWindow(bool includeMouseCursor = false)
    {
        nint hwnd = CaptureNativeMethods.GetForegroundWindow();
        if (hwnd == nint.Zero || CaptureNativeMethods.IsIconic(hwnd))
        {
            return null;
        }

        PixelRect windowBounds = TryGetWindowBounds(hwnd);
        if (windowBounds.IsEmpty)
        {
            return null;
        }

        PixelRect virtualBounds = _dpiCoordinateService.GetVirtualScreenBounds();
        PixelRect targetBounds = virtualBounds.IsEmpty
            ? windowBounds
            : windowBounds.Intersect(virtualBounds);

        if (targetBounds.IsEmpty)
        {
            return null;
        }

        string title = GetWindowTitle(hwnd);
        BitmapSource image = CaptureRegion(targetBounds, includeMouseCursor);
        return new CaptureResult(
            image,
            targetBounds,
            CaptureMode.ActiveWindow,
            title,
            DateTimeOffset.Now);
    }

    private static void CopyScreenToBitmap(
        SafeWindowDcHandle screenDc,
        SafeMemoryDcHandle memoryDc,
        SafeGdiObjectHandle bitmap,
        PixelRect region,
        bool includeMouseCursor)
    {
        nint previousObject = CaptureNativeMethods.SelectObject(memoryDc, bitmap);
        if (previousObject == nint.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "メモリ DC へのビットマップ選択に失敗しました。");
        }

        try
        {
            uint rop = CaptureNativeMethods.SrcCopy | CaptureNativeMethods.CaptureBlt;
            bool copied = CaptureNativeMethods.BitBlt(
                memoryDc,
                0,
                0,
                region.Width,
                region.Height,
                screenDc,
                region.X,
                region.Y,
                rop);

            if (!copied)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt による画面転送に失敗しました。");
            }

            if (includeMouseCursor)
            {
                CursorOverlayRenderer.DrawCursorIfVisible(memoryDc, region);
            }
        }
        finally
        {
            CaptureNativeMethods.SelectObject(memoryDc, previousObject);
        }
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
            var extendedBounds = PixelRect.FromEdges(
                dwmRect.Left,
                dwmRect.Top,
                dwmRect.Right,
                dwmRect.Bottom);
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
