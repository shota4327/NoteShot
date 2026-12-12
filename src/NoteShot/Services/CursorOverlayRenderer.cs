using System.Runtime.InteropServices;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// 現在のマウスカーソル位置・形状・ホットスポットを取得し、キャプチャメモリ DC へ合成描画するヘルパーです。
/// </summary>
public static class CursorOverlayRenderer
{
    /// <summary>
    /// システムメトリクス取得失敗時に使用する標準カーソルサイズ（ピクセル）。
    /// </summary>
    public const int DefaultCursorSize = 32;

    /// <summary>
    /// 撮影領域の左上基準におけるカーソルアイコンの描画座標を算出し、領域と交差するか判定します。
    /// </summary>
    /// <param name="captureRegion">撮影対象の物理ピクセル矩形。</param>
    /// <param name="cursorScreenX">カーソルの物理スクリーン X 座標。</param>
    /// <param name="cursorScreenY">カーソルの物理スクリーン Y 座標。</param>
    /// <param name="hotspotX">カーソルアイコンの水平ホットスポットオフセット。</param>
    /// <param name="hotspotY">カーソルアイコンの垂直ホットスポットオフセット。</param>
    /// <param name="drawX">撮影領域ローカルの描画 X 座標。</param>
    /// <param name="drawY">撮影領域ローカルの描画 Y 座標。</param>
    /// <param name="cursorWidth">カーソルアイコンの推定幅（ピクセル）。</param>
    /// <param name="cursorHeight">カーソルアイコンの推定高さ（ピクセル）。</param>
    /// <returns>カーソルが撮影領域と交差し描画対象となる場合は <see langword="true"/>。</returns>
    public static bool TryCalculateDrawPosition(
        PixelRect captureRegion,
        int cursorScreenX,
        int cursorScreenY,
        int hotspotX,
        int hotspotY,
        out int drawX,
        out int drawY,
        int cursorWidth = DefaultCursorSize,
        int cursorHeight = DefaultCursorSize)
    {
        if (captureRegion.IsEmpty)
        {
            drawX = 0;
            drawY = 0;
            return false;
        }

        int safeWidth = Math.Max(1, cursorWidth);
        int safeHeight = Math.Max(1, cursorHeight);
        int cursorLeft = cursorScreenX - hotspotX;
        int cursorTop = cursorScreenY - hotspotY;

        var cursorBounds = new PixelRect(cursorLeft, cursorTop, safeWidth, safeHeight);
        if (cursorBounds.Intersect(captureRegion).IsEmpty)
        {
            drawX = 0;
            drawY = 0;
            return false;
        }

        drawX = cursorLeft - captureRegion.X;
        drawY = cursorTop - captureRegion.Y;
        return true;
    }

    /// <summary>
    /// カーソルが表示中かつ撮影領域内にある場合、指定されたメモリ DC へマウスカーソルを描画します。
    /// </summary>
    /// <param name="memoryDc">描画先となるメモリデバイスコンテキスト。</param>
    /// <param name="captureRegion">キャプチャ対象の物理ピクセル矩形。</param>
    /// <returns>カーソルを描画した場合は <see langword="true"/>。</returns>
    internal static bool DrawCursorIfVisible(SafeMemoryDcHandle memoryDc, PixelRect captureRegion)
    {
        if (memoryDc.IsInvalid || captureRegion.IsEmpty)
        {
            return false;
        }

        var cursorInfo = new CaptureNativeMethods.NativeCursorInfo
        {
            CbSize = Marshal.SizeOf<CaptureNativeMethods.NativeCursorInfo>()
        };

        if (!CaptureNativeMethods.GetCursorInfo(ref cursorInfo)
            || (cursorInfo.Flags & CaptureNativeMethods.CursorShowing) == 0
            || cursorInfo.HCursor == nint.Zero)
        {
            return false;
        }

        // GetCursorInfo のハンドルは OS 共有のため、CopyIcon で複製した安全ハンドルのみ操作・破棄する
        using SafeIconHandle copiedIcon = CaptureNativeMethods.CopyIcon(cursorInfo.HCursor);
        if (copiedIcon.IsInvalid)
        {
            return false;
        }

        return DrawCopiedCursor(memoryDc, captureRegion, cursorInfo.PtScreenPos, copiedIcon);
    }

    private static bool DrawCopiedCursor(
        SafeMemoryDcHandle memoryDc,
        PixelRect captureRegion,
        CaptureNativeMethods.NativePoint cursorScreenPos,
        SafeIconHandle copiedIcon)
    {
        if (!CaptureNativeMethods.GetIconInfo(copiedIcon, out CaptureNativeMethods.NativeIconInfo iconInfo))
        {
            return false;
        }

        // GetIconInfo が生成したビットマップハンドルを確実に即時解放する
        using var maskBitmap = new SafeGdiObjectHandle(iconInfo.HbmMask);
        using var colorBitmap = new SafeGdiObjectHandle(iconInfo.HbmColor);

        int cursorWidth = ResolveCursorMetric(CaptureNativeMethods.SmCxCursor);
        int cursorHeight = ResolveCursorMetric(CaptureNativeMethods.SmCyCursor);

        if (!TryCalculateDrawPosition(
                captureRegion,
                cursorScreenPos.X,
                cursorScreenPos.Y,
                iconInfo.XHotspot,
                iconInfo.YHotspot,
                out int drawX,
                out int drawY,
                cursorWidth,
                cursorHeight))
        {
            return false;
        }

        return CaptureNativeMethods.DrawIconEx(
            memoryDc,
            drawX,
            drawY,
            copiedIcon,
            0,
            0,
            0u,
            nint.Zero,
            CaptureNativeMethods.DiNormal);
    }

    private static int ResolveCursorMetric(int metricIndex)
    {
        int metric = CaptureNativeMethods.GetSystemMetrics(metricIndex);
        return metric > 0 ? metric : DefaultCursorSize;
    }
}
