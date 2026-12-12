using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 直前に確定した撮影領域（物理ピクセル矩形）をスレッドセーフに保持し、再撮影時の有効範囲を解決するストアです。
/// </summary>
public sealed class LastCaptureRegionStore
{
    private readonly object _syncRoot = new();
    private PixelRect? _lastRegion;

    /// <summary>
    /// 直近で記憶されている物理ピクセル矩形（未設定時は <see langword="null"/>）を取得します。
    /// </summary>
    public PixelRect? LastRegion
    {
        get
        {
            lock (_syncRoot)
            {
                return _lastRegion;
            }
        }
    }

    /// <summary>
    /// 前回撮影領域を更新します。空の矩形は無視します。
    /// </summary>
    /// <param name="region">記憶する物理ピクセル矩形。</param>
    public void Update(PixelRect region)
    {
        if (region.IsEmpty)
        {
            return;
        }

        lock (_syncRoot)
        {
            _lastRegion = region;
        }
    }

    /// <summary>
    /// 記憶されている前回撮影領域をクリアします。
    /// </summary>
    public void Clear()
    {
        lock (_syncRoot)
        {
            _lastRegion = null;
        }
    }

    /// <summary>
    /// 記憶されている前回領域を、現在の仮想デスクトップ境界と交差させた有効範囲として解決します。
    /// </summary>
    /// <param name="virtualScreenBounds">現在の仮想デスクトップ境界（省略時または空の場合は前回領域をそのまま返却）。</param>
    /// <returns>再撮影可能な物理ピクセル矩形。未設定または完全に画面外の場合は <see langword="null"/>。</returns>
    public PixelRect? ResolveTargetRegion(PixelRect? virtualScreenBounds = null)
    {
        PixelRect? stored = LastRegion;
        if (stored is not { IsEmpty: false } region)
        {
            return null;
        }

        if (virtualScreenBounds is not { IsEmpty: false } virtualBounds)
        {
            return region;
        }

        PixelRect clamped = region.Intersect(virtualBounds);
        return clamped.IsEmpty ? null : clamped;
    }
}
