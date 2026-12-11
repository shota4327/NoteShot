namespace NoteShot.Models;

/// <summary>
/// 物理ピクセル座標系（左上基準・幅・高さ）を表す不変の値オブジェクトです。
/// </summary>
/// <param name="X">左端の物理 X 座標。</param>
/// <param name="Y">上端の物理 Y 座標。</param>
/// <param name="Width">矩形の物理幅（ピクセル）。</param>
/// <param name="Height">矩形の物理高さ（ピクセル）。</param>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    /// <summary>
    /// 空の矩形（0, 0, 0, 0）を取得します。
    /// </summary>
    public static PixelRect Empty => new(0, 0, 0, 0);

    /// <summary>
    /// 左端の物理 X 座標を取得します。
    /// </summary>
    public int Left => X;

    /// <summary>
    /// 上端の物理 Y 座標を取得します。
    /// </summary>
    public int Top => Y;

    /// <summary>
    /// 右端の物理 X 座標（排他的境界）を取得します。
    /// </summary>
    public int Right => X + Width;

    /// <summary>
    /// 下端の物理 Y 座標（排他的境界）を取得します。
    /// </summary>
    public int Bottom => Y + Height;

    /// <summary>
    /// 幅または高さが 0 以下の空矩形であるかを取得します。
    /// </summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// 矩形の面積（物理ピクセル数）を取得します。空矩形の場合は 0 を返します。
    /// </summary>
    public long Area => IsEmpty ? 0L : (long)Width * Height;

    /// <summary>
    /// 左上・右下エッジ座標から <see cref="PixelRect"/> を生成します。
    /// </summary>
    /// <param name="left">左端座標。</param>
    /// <param name="top">上端座標。</param>
    /// <param name="right">右端座標。</param>
    /// <param name="bottom">下端座標。</param>
    /// <returns>生成された矩形。幅または高さが 0 以下の場合は <see cref="Empty"/>。</returns>
    public static PixelRect FromEdges(int left, int top, int right, int bottom)
    {
        if (right <= left || bottom <= top)
        {
            return Empty;
        }

        return new PixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// 指定された物理座標点が矩形の内部（左上境界含む・右下境界除く）に含まれるかを判定します。
    /// </summary>
    /// <param name="x">判定対象の物理 X 座標。</param>
    /// <param name="y">判定対象の物理 Y 座標。</param>
    /// <returns>含まれる場合は <see langword="true"/>。</returns>
    public bool Contains(int x, int y)
    {
        if (IsEmpty)
        {
            return false;
        }

        return x >= Left && x < Right && y >= Top && y < Bottom;
    }

    /// <summary>
    /// 別の矩形との交差領域を返します。交差しない場合は <see cref="Empty"/> を返します。
    /// </summary>
    /// <param name="other">交差判定を行う相手矩形。</param>
    /// <returns>交差領域を表す <see cref="PixelRect"/>。</returns>
    public PixelRect Intersect(PixelRect other)
    {
        if (IsEmpty || other.IsEmpty)
        {
            return Empty;
        }

        int left = Math.Max(Left, other.Left);
        int top = Math.Max(Top, other.Top);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);

        return FromEdges(left, top, right, bottom);
    }

    /// <summary>
    /// 2 つの物理座標点（両端ピクセルを含む）を正規化して <see cref="PixelRect"/> を生成します。
    /// </summary>
    /// <param name="x1">始点 X 座標。</param>
    /// <param name="y1">始点 Y 座標。</param>
    /// <param name="x2">終点 X 座標。</param>
    /// <param name="y2">終点 Y 座標。</param>
    /// <returns>同一点指定時でも最小 1×1 ピクセルとなる正規化済み矩形。</returns>
    public static PixelRect FromPoints(int x1, int y1, int x2, int y2)
    {
        int left = Math.Min(x1, x2);
        int top = Math.Min(y1, y2);
        int right = Math.Max(x1, x2) + 1;
        int bottom = Math.Max(y1, y2) + 1;

        return FromEdges(left, top, right, bottom);
    }

    /// <summary>
    /// 矩形サイズを維持したまま指定量だけ移動し、境界矩形内へクランプします。
    /// </summary>
    /// <param name="dx">水平移動量（物理ピクセル）。</param>
    /// <param name="dy">垂直移動量（物理ピクセル）。</param>
    /// <param name="bounds">移動先の許容境界矩形。</param>
    /// <returns>移動・クランプ後の矩形。いずれかが空の場合は <see cref="Empty"/>。</returns>
    public PixelRect TranslateClamped(int dx, int dy, PixelRect bounds)
    {
        if (IsEmpty || bounds.IsEmpty)
        {
            return Empty;
        }

        int width = Math.Min(Width, bounds.Width);
        int height = Math.Min(Height, bounds.Height);
        int maxLeft = bounds.Right - width;
        int maxTop = bounds.Bottom - height;

        int nextLeft = Math.Clamp(X + dx, bounds.Left, maxLeft);
        int nextTop = Math.Clamp(Y + dy, bounds.Top, maxTop);

        return new PixelRect(nextLeft, nextTop, width, height);
    }

    /// <summary>
    /// 左上基準を維持しつつ幅と高さを増減し、最小 1×1 および境界矩形内へクランプします。
    /// </summary>
    /// <param name="deltaWidth">幅の増減量（物理ピクセル）。</param>
    /// <param name="deltaHeight">高さの増減量（物理ピクセル）。</param>
    /// <param name="bounds">サイズ変更後の許容境界矩形。</param>
    /// <returns>サイズ変更・クランプ後の矩形。いずれかが空の場合は <see cref="Empty"/>。</returns>
    public PixelRect ResizeClamped(int deltaWidth, int deltaHeight, PixelRect bounds)
    {
        if (IsEmpty || bounds.IsEmpty)
        {
            return Empty;
        }

        int left = Math.Clamp(X, bounds.Left, bounds.Right - 1);
        int top = Math.Clamp(Y, bounds.Top, bounds.Bottom - 1);
        int maxWidth = bounds.Right - left;
        int maxHeight = bounds.Bottom - top;

        int nextWidth = Math.Clamp(Width + deltaWidth, 1, maxWidth);
        int nextHeight = Math.Clamp(Height + deltaHeight, 1, maxHeight);

        return new PixelRect(left, top, nextWidth, nextHeight);
    }
}
