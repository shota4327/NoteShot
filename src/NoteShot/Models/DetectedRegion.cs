namespace NoteShot.Models;

/// <summary>
/// 領域選択オーバーレイで自動検出されたウィンドウまたは UI 要素の候補領域を表します。
/// </summary>
/// <param name="Bounds">仮想デスクトップ物理ピクセル座標系での矩形。</param>
/// <param name="Title">要素名またはウィンドウタイトル。</param>
/// <param name="ZOrder">所属トップレベルウィンドウの Z オーダー（小さいほど前面）。</param>
/// <param name="Depth">UI 要素の階層深度（トップレベルウィンドウは 0、子要素ほど大きい）。</param>
/// <param name="OwnerWindowHandle">所属するトップレベルウィンドウのハンドル。</param>
/// <param name="IsTopLevelWindow">トップレベルウィンドウ自体であるか。</param>
public sealed record DetectedRegion(
    PixelRect Bounds,
    string Title,
    int ZOrder,
    int Depth,
    nint OwnerWindowHandle,
    bool IsTopLevelWindow);
