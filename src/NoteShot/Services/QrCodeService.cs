using System.Buffers;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using ZXing;
using ZXing.Common;

namespace NoteShot.Services;

/// <summary>
/// 画像内の QR コードをオフラインで解析・デコードするサービスインターフェースです。
/// </summary>
public interface IQrCodeService
{
    /// <summary>
    /// 指定された画像から QR コードを解析し、検出結果を返します。
    /// </summary>
    /// <param name="image">解析対象のビットマップ画像。</param>
    /// <returns>QR コードが検出された場合は <see cref="QrCodeResult"/>、未検出または解析不可時は <see langword="null"/>。</returns>
    QrCodeResult? Decode(BitmapSource image);
}

/// <summary>
/// <see cref="ZXing"/>（<c>RGBLuminanceSource</c>）を用いて撮影画像から QR コードをオフライン解析するサービスです。
/// </summary>
public sealed class QrCodeService : IQrCodeService
{
    private const int MinQrImageSize = 10;
    private const int BytesPer32BppPixel = 4;
    private const int StripBufferBudgetBytes = 64 * 1024;
    private const int MaxAutoRotatePixelCount = 2_500_000;

    /// <inheritdoc />
    public QrCodeResult? Decode(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (image.PixelWidth < MinQrImageSize || image.PixelHeight < MinQrImageSize)
        {
            return null;
        }

        try
        {
            BitmapSource source = PrepareSourceBitmap(image);
            LuminanceSource luminanceSource = CreateLuminanceSource(source);
            Result? decoded = DecodeWithStagedFallback(luminanceSource, source.PixelWidth, source.PixelHeight);
            string? text = decoded?.Text;

            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            bool isUrl = TryParseHttpUrl(text, out Uri? url);
            return new QrCodeResult(text, isUrl, url);
        }
        catch (Exception)
        {
            // 画像形式の特殊ケースや ZXing 内部例外で撮影・保存フローを中断させない
            return null;
        }
    }

    /// <summary>
    /// 文字列が安全な <c>http://</c> または <c>https://</c> の絶対 URL であるかを判定します。
    /// </summary>
    /// <param name="text">判定対象のデコード文字列。</param>
    /// <param name="url">有効な URL と判定された場合の <see cref="Uri"/>。</param>
    /// <returns>安全な HTTP/HTTPS URL である場合は <see langword="true"/>。</returns>
    public static bool TryParseHttpUrl(string? text, out Uri? url)
    {
        url = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed))
        {
            return false;
        }

        bool isHttpScheme = string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

        if (!isHttpScheme || string.IsNullOrWhiteSpace(parsed.Host))
        {
            return false;
        }

        url = parsed;
        return true;
    }

    internal static bool RequiresFormatConversion(PixelFormat format)
    {
        return format != PixelFormats.Bgr32 && format != PixelFormats.Bgra32;
    }

    internal static int CalculateStripRowCount(int width, int height)
    {
        int stride = width * BytesPer32BppPixel;
        return Math.Max(1, Math.Min(height, StripBufferBudgetBytes / stride));
    }

    private static BitmapSource PrepareSourceBitmap(BitmapSource image)
    {
        if (!RequiresFormatConversion(image.Format))
        {
            return image;
        }

        return new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
    }

    private static LuminanceSource CreateLuminanceSource(BitmapSource source)
    {
        int width = source.PixelWidth;
        int height = source.PixelHeight;
        int stride = width * BytesPer32BppPixel;
        int rowsPerStrip = CalculateStripRowCount(width, height);
        byte[] stripBuffer = ArrayPool<byte>.Shared.Rent(stride * rowsPerStrip);
        byte[] luminances = GC.AllocateUninitializedArray<byte>(width * height);

        try
        {
            for (int y = 0; y < height; y += rowsPerStrip)
            {
                int currentRows = Math.Min(rowsPerStrip, height - y);
                source.CopyPixels(new Int32Rect(0, y, width, currentRows), stripBuffer, stride, 0);

                for (int row = 0; row < currentRows; row++)
                {
                    int srcOffset = row * stride;
                    int dstOffset = (y + row) * width;
                    for (int x = 0; x < width; x++)
                    {
                        byte b = stripBuffer[srcOffset];
                        byte g = stripBuffer[srcOffset + 1];
                        byte r = stripBuffer[srcOffset + 2];
                        luminances[dstOffset + x] = (byte)((r + (g << 1) + b) >> 2);
                        srcOffset += BytesPer32BppPixel;
                    }
                }
            }

            return new PrecomputedLuminanceSource(luminances, width, height);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(stripBuffer);
        }
    }

    private static Result? DecodeWithStagedFallback(
        LuminanceSource luminanceSource,
        int width,
        int height)
    {
        // Stage 1: 通常向きの高速スキャン
        Result? decoded = CreateQrReader(autoRotate: false, tryHarder: false, tryInverted: false)
            .Decode(luminanceSource);
        if (decoded is not null && !string.IsNullOrWhiteSpace(decoded.Text))
        {
            return decoded;
        }

        // Stage 2: ダークテーマ等の白黒反転 QR 向け高速スキャン
        if (luminanceSource.InversionSupported)
        {
            LuminanceSource invertedSource = luminanceSource.invert();
            Result? invertedDecoded = CreateQrReader(autoRotate: false, tryHarder: false, tryInverted: false)
                .Decode(invertedSource);
            if (invertedDecoded is not null && !string.IsNullOrWhiteSpace(invertedDecoded.Text))
            {
                return invertedDecoded;
            }
        }

        // Stage 3: 未検出時のみ高負荷フォールバック（大画像では 4 方向回転スキャンを抑制）
        bool allowAutoRotate = (long)width * height <= MaxAutoRotatePixelCount;
        return CreateQrReader(autoRotate: allowAutoRotate, tryHarder: true, tryInverted: allowAutoRotate)
            .Decode(luminanceSource);
    }

    private static BarcodeReaderGeneric CreateQrReader(bool autoRotate, bool tryHarder, bool tryInverted)
    {
        return new BarcodeReaderGeneric
        {
            AutoRotate = autoRotate,
            Options = new DecodingOptions
            {
                PossibleFormats = [BarcodeFormat.QR_CODE],
                TryHarder = tryHarder,
                TryInverted = tryInverted
            }
        };
    }

    private sealed class PrecomputedLuminanceSource : BaseLuminanceSource
    {
        public PrecomputedLuminanceSource(byte[] luminances, int width, int height)
            : base(luminances, width, height)
        {
        }

        protected override LuminanceSource CreateLuminanceSource(byte[] newLuminances, int width, int height)
        {
            return new PrecomputedLuminanceSource(newLuminances, width, height);
        }
    }
}
