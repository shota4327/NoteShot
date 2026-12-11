using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 凍結済みスナップショットからカーソル周辺の拡大ルーペ用画像パッチ（19×19 ピクセル）を
/// ゼロ割り当てで生成・更新するビルダーです。
/// </summary>
public sealed class MagnifierImageBuilder
{
    /// <summary>
    /// ルーペがサンプリングする正方形パッチの 1 辺の物理ピクセル数（奇数で中心を厳密配置）。
    /// </summary>
    public const int PatchSize = 19;

    /// <summary>
    /// パッチ中心から上下左右への半径ピクセル数。
    /// </summary>
    public const int HalfPatch = PatchSize / 2;

    /// <summary>
    /// ルーペの拡大倍率（8 倍）。
    /// </summary>
    public const int ZoomFactor = 8;

    private const int BytesPerPixel = 4;
    private const int PatchStride = PatchSize * BytesPerPixel;
    private const byte PaddingGray = 0x1A;

    private readonly BitmapSource _source;
    private readonly PixelRect _virtualBounds;
    private readonly byte[] _patchBuffer = new byte[PatchSize * PatchStride];
    private readonly byte[] _copyBuffer = new byte[PatchSize * PatchStride];

    /// <summary>
    /// <see cref="MagnifierImageBuilder"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="snapshot">凍結された仮想デスクトップ全体の静止画スナップショット。</param>
    /// <param name="virtualBounds">スナップショットに対応する仮想デスクトップ物理矩形。</param>
    public MagnifierImageBuilder(BitmapSource snapshot, PixelRect virtualBounds)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _source = EnsureBgraCompatible(snapshot);
        _virtualBounds = virtualBounds;
        MagnifierBitmap = new WriteableBitmap(PatchSize, PatchSize, 96, 96, PixelFormats.Bgra32, null);
    }

    /// <summary>
    /// 拡大表示にバインドする再利用可能な 19×19 の <see cref="WriteableBitmap"/> を取得します。
    /// </summary>
    public WriteableBitmap MagnifierBitmap { get; }

    /// <summary>
    /// 指定されたカーソル物理座標を中心にルーペ画像を更新し、中心ピクセルの 16 進カラー表記（<c>#RRGGBB</c>）を返します。
    /// </summary>
    /// <param name="cursorPhysicalX">カーソルの物理 X 座標。</param>
    /// <param name="cursorPhysicalY">カーソルの物理 Y 座標。</param>
    /// <returns>中心ピクセルの色を表す <c>#RRGGBB</c> 文字列。</returns>
    public string Update(int cursorPhysicalX, int cursorPhysicalY)
    {
        FillPaddingBackground();

        int desiredLeft = cursorPhysicalX - HalfPatch;
        int desiredTop = cursorPhysicalY - HalfPatch;
        var desiredRect = new PixelRect(desiredLeft, desiredTop, PatchSize, PatchSize);

        var sourceRect = new PixelRect(
            _virtualBounds.X,
            _virtualBounds.Y,
            Math.Min(_virtualBounds.Width, _source.PixelWidth),
            Math.Min(_virtualBounds.Height, _source.PixelHeight));
        PixelRect intersection = desiredRect.Intersect(sourceRect);

        if (!intersection.IsEmpty)
        {
            CopyIntersectionPixels(desiredLeft, desiredTop, intersection);
        }

        MagnifierBitmap.WritePixels(
            new Int32Rect(0, 0, PatchSize, PatchSize),
            _patchBuffer,
            PatchStride,
            0);

        return ReadCenterPixelHex();
    }

    private void CopyIntersectionPixels(int desiredLeft, int desiredTop, PixelRect intersection)
    {
        int srcX = intersection.X - _virtualBounds.X;
        int srcY = intersection.Y - _virtualBounds.Y;
        int copyStride = intersection.Width * BytesPerPixel;

        _source.CopyPixels(
            new Int32Rect(srcX, srcY, intersection.Width, intersection.Height),
            _copyBuffer,
            copyStride,
            0);

        int dstOffsetX = intersection.X - desiredLeft;
        int dstOffsetY = intersection.Y - desiredTop;

        for (int row = 0; row < intersection.Height; row++)
        {
            int srcRowStart = row * copyStride;
            int dstRowStart = (dstOffsetY + row) * PatchStride + dstOffsetX * BytesPerPixel;

            for (int col = 0; col < intersection.Width; col++)
            {
                int s = srcRowStart + col * BytesPerPixel;
                int d = dstRowStart + col * BytesPerPixel;

                _patchBuffer[d] = _copyBuffer[s];
                _patchBuffer[d + 1] = _copyBuffer[s + 1];
                _patchBuffer[d + 2] = _copyBuffer[s + 2];
                // CreateBitmapSourceFromHBitmap 由来の Bgr32 ではアルファが 0 のため完全不透明に補正する
                _patchBuffer[d + 3] = 0xFF;
            }
        }
    }

    private void FillPaddingBackground()
    {
        for (int i = 0; i < _patchBuffer.Length; i += BytesPerPixel)
        {
            _patchBuffer[i] = PaddingGray;
            _patchBuffer[i + 1] = PaddingGray;
            _patchBuffer[i + 2] = PaddingGray;
            _patchBuffer[i + 3] = 0xFF;
        }
    }

    private string ReadCenterPixelHex()
    {
        int centerOffset = (HalfPatch * PatchStride) + (HalfPatch * BytesPerPixel);
        byte b = _patchBuffer[centerOffset];
        byte g = _patchBuffer[centerOffset + 1];
        byte r = _patchBuffer[centerOffset + 2];
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static BitmapSource EnsureBgraCompatible(BitmapSource snapshot)
    {
        if (snapshot.Format == PixelFormats.Bgra32 || snapshot.Format == PixelFormats.Bgr32)
        {
            return snapshot;
        }

        var converted = new FormatConvertedBitmap(snapshot, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        return converted;
    }
}
