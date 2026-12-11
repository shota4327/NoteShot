namespace NoteShot.Models;

/// <summary>
/// ワークスペースウィンドウの論理座標（DIP）による位置・サイズを保持します。
/// </summary>
/// <param name="Left">左端の X 座標（DIP）。</param>
/// <param name="Top">上端の Y 座標（DIP）。</param>
/// <param name="Width">ウィンドウ幅（DIP）。</param>
/// <param name="Height">ウィンドウ高さ（DIP）。</param>
public sealed record WorkspaceWindowBounds(
    double Left,
    double Top,
    double Width,
    double Height)
{
    /// <summary>既定のウィンドウ幅（DIP）。</summary>
    public const double DefaultWidth = 480.0;

    /// <summary>既定のウィンドウ高さ（DIP）。</summary>
    public const double DefaultHeight = 620.0;

    /// <summary>ウィンドウの最小幅（DIP）。</summary>
    public const double MinWidth = 380.0;

    /// <summary>ウィンドウの最小高さ（DIP）。</summary>
    public const double MinHeight = 420.0;

    /// <summary>
    /// 座標およびサイズが有限数であり、最小サイズ条件を満たしているかを検証します。
    /// </summary>
    /// <returns>有効なウィンドウ矩形である場合は <see langword="true"/>。</returns>
    public bool IsValid()
    {
        return double.IsFinite(Left)
            && double.IsFinite(Top)
            && double.IsFinite(Width)
            && double.IsFinite(Height)
            && Width >= MinWidth
            && Height >= MinHeight;
    }
}
