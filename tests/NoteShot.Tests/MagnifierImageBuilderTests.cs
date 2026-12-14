using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="MagnifierImageBuilder"/> のルーペパッチ抽出、アルファ補正、および境界パディングを検証する単体テストです。
/// </summary>
public sealed class MagnifierImageBuilderTests
{
    /// <summary>
    /// Bgr32 スナップショットから中心ピクセルを正確に抽出し、アルファ値を 0xFF へ補正することを検証します。
    /// </summary>
    [Fact]
    public void Update_SamplesCenterPixelAndNormalizesBgr32AlphaToOpaque()
    {
        var virtualBounds = new PixelRect(0, 0, 30, 30);
        const int stride = 30 * 4;
        byte[] pixels = new byte[30 * stride];

        // 座標 (15, 12) に BGR=(0x11, 0x88, 0xEE), Alpha=0x00 を配置
        int targetIndex = ((12 * 30) + 15) * 4;
        pixels[targetIndex] = 0x11;
        pixels[targetIndex + 1] = 0x88;
        pixels[targetIndex + 2] = 0xEE;
        pixels[targetIndex + 3] = 0x00;

        BitmapSource snapshot = BitmapSource.Create(30, 30, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
        snapshot.Freeze();

        var builder = new MagnifierImageBuilder(snapshot, virtualBounds);
        builder.Update(15, 12);

        byte[] patchPixels = ReadPatchPixels(builder.MagnifierBitmap);
        int centerIndex = ((MagnifierImageBuilder.HalfPatch * MagnifierImageBuilder.PatchSize)
            + MagnifierImageBuilder.HalfPatch) * 4;

        Assert.Equal(0x11, patchPixels[centerIndex]);
        Assert.Equal(0x88, patchPixels[centerIndex + 1]);
        Assert.Equal(0xEE, patchPixels[centerIndex + 2]);
        Assert.Equal(0xFF, patchPixels[centerIndex + 3]);
    }

    /// <summary>
    /// 負座標原点の画面端でも範囲外が暗色パディング（#1A1A1A）で補完され、中心ピクセルが正確に一致することを検証します。
    /// </summary>
    [Fact]
    public void Update_AtScreenEdgeAndNegativeOrigin_AppliesPaddingWithoutThrowing()
    {
        var virtualBounds = new PixelRect(-100, -50, 10, 10);
        const int stride = 10 * 4;
        byte[] pixels = new byte[10 * stride];

        // 仮想座標 (-100, -50) = 先頭ピクセル (0, 0) に青ピクセルを設定
        pixels[0] = 0xFF;
        pixels[1] = 0x20;
        pixels[2] = 0x10;
        pixels[3] = 0xFF;

        BitmapSource snapshot = BitmapSource.Create(10, 10, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        snapshot.Freeze();

        var builder = new MagnifierImageBuilder(snapshot, virtualBounds);
        builder.Update(-100, -50);

        byte[] patchPixels = ReadPatchPixels(builder.MagnifierBitmap);

        // 左上隅 (0, 0) は仮想デスクトップ外のためパディング色 (#1A1A1A) になる
        Assert.Equal(0x1A, patchPixels[0]);
        Assert.Equal(0x1A, patchPixels[1]);
        Assert.Equal(0x1A, patchPixels[2]);
        Assert.Equal(0xFF, patchPixels[3]);

        // パッチ中心 (HalfPatch, HalfPatch) は仮想座標 (-100, -50) のピクセルと一致する
        int centerIndex = ((MagnifierImageBuilder.HalfPatch * MagnifierImageBuilder.PatchSize)
            + MagnifierImageBuilder.HalfPatch) * 4;
        Assert.Equal(0xFF, patchPixels[centerIndex]);
        Assert.Equal(0x20, patchPixels[centerIndex + 1]);
        Assert.Equal(0x10, patchPixels[centerIndex + 2]);
        Assert.Equal(0xFF, patchPixels[centerIndex + 3]);
    }

    private static byte[] ReadPatchPixels(WriteableBitmap bitmap)
    {
        int stride = MagnifierImageBuilder.PatchSize * 4;
        byte[] buffer = new byte[MagnifierImageBuilder.PatchSize * stride];
        bitmap.CopyPixels(buffer, stride, 0);
        return buffer;
    }
}
