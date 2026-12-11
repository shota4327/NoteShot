using NoteShot.Services;

namespace NoteShot.Models;

/// <summary>
/// ディスプレイモニターの物理座標領域と DPI スケール情報を表します。
/// </summary>
/// <param name="Bounds">モニター全体の物理境界。</param>
/// <param name="WorkArea">タスクバー等を除いた作業領域。</param>
/// <param name="DpiX">水平方向の実効 DPI。</param>
/// <param name="DpiY">垂直方向の実効 DPI。</param>
/// <param name="IsPrimary">プライマリモニターであるか。</param>
public sealed record MonitorInfo(
    PixelRect Bounds,
    PixelRect WorkArea,
    uint DpiX,
    uint DpiY,
    bool IsPrimary)
{
    /// <summary>
    /// 水平方向の DPI スケール倍率（96 DPI を 1.0 とした比率）を取得します。
    /// </summary>
    public double ScaleX => DpiCoordinateService.GetScaleFactor(DpiX);

    /// <summary>
    /// 垂直方向の DPI スケール倍率（96 DPI を 1.0 とした比率）を取得します。
    /// </summary>
    public double ScaleY => DpiCoordinateService.GetScaleFactor(DpiY);
}
