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
    private const int BytesPerBgraPixel = 4;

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
            byte[] pixels = ExtractBgra32Pixels(image);
            var luminanceSource = new RGBLuminanceSource(
                pixels,
                image.PixelWidth,
                image.PixelHeight,
                RGBLuminanceSource.BitmapFormat.BGRA32);

            BarcodeReaderGeneric reader = CreateQrReader();
            Result? decoded = reader.Decode(luminanceSource);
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

    private static byte[] ExtractBgra32Pixels(BitmapSource image)
    {
        BitmapSource bgraImage = image.Format == PixelFormats.Bgra32
            ? image
            : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

        int stride = bgraImage.PixelWidth * BytesPerBgraPixel;
        byte[] pixels = new byte[stride * bgraImage.PixelHeight];
        bgraImage.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private static BarcodeReaderGeneric CreateQrReader()
    {
        return new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                PossibleFormats = [BarcodeFormat.QR_CODE],
                TryHarder = true,
                TryInverted = true
            }
        };
    }
}
