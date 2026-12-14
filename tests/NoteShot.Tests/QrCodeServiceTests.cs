using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;
using ZXing;
using ZXing.QrCode;
using ZXing.Rendering;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="QrCodeService"/> のオフライン QR コードデコードおよび安全な URL 判定に関する単体テストです。
/// </summary>
public sealed class QrCodeServiceTests
{
    private readonly QrCodeService _service = new();

    /// <summary>
    /// HTTP/HTTPS URL を含む QR コード画像をデコードした場合にテキストと URL 判定結果が正しく取得できることを検証します。
    /// </summary>
    [Fact]
    public void Decode_UrlQrCode_ReturnsResultWithParsedUrl()
    {
        const string expectedUrl = "https://example.com/noteshot?tab=qr#top";
        BitmapSource image = CreateQrBitmap(expectedUrl);

        QrCodeResult? result = _service.Decode(image);

        Assert.NotNull(result);
        Assert.Equal(expectedUrl, result.Text);
        Assert.True(result.IsUrl);
        Assert.Equal(new Uri(expectedUrl), result.Url);
    }

    /// <summary>
    /// 日本語を含む通常テキストの QR コード画像を正しくデコードし、非 URL として判定することを検証します。
    /// </summary>
    [Fact]
    public void Decode_PlainTextWithJapanese_ReturnsNonUrlResult()
    {
        const string expectedText = "NoteShot テスト文字列 12345";
        BitmapSource image = CreateQrBitmap(expectedText);

        QrCodeResult? result = _service.Decode(image);

        Assert.NotNull(result);
        Assert.Equal(expectedText, result.Text);
        Assert.False(result.IsUrl);
        Assert.Null(result.Url);
    }

    /// <summary>
    /// ダークテーマ等で白黒が反転した QR コード画像でもデコードできることを検証します。
    /// </summary>
    [Fact]
    public void Decode_InvertedQrCode_ReturnsDecodedResult()
    {
        const string expectedUrl = "https://github.com/shota4327/NoteShot";
        BitmapSource image = CreateQrBitmap(expectedUrl, invertColors: true);

        QrCodeResult? result = _service.Decode(image);

        Assert.NotNull(result);
        Assert.Equal(expectedUrl, result.Text);
        Assert.True(result.IsUrl);
    }

    /// <summary>
    /// BGRA32 以外のピクセル形式（Bgr24）の QR コード画像でも内部変換により正しくデコードできることを検証します。
    /// </summary>
    [Fact]
    public void Decode_NonBgra32BitmapFormat_ConvertsAndDecodesSuccessfully()
    {
        const string expectedText = "Bgr24-QR-Payload";
        BitmapSource bgra = CreateQrBitmap(expectedText);
        var bgr24 = new FormatConvertedBitmap(bgra, PixelFormats.Bgr24, null, 0);
        bgr24.Freeze();

        QrCodeResult? result = _service.Decode(bgr24);

        Assert.NotNull(result);
        Assert.Equal(expectedText, result.Text);
        Assert.False(result.IsUrl);
    }

    /// <summary>
    /// <see cref="PixelFormats.Bgr32"/> の QR コード画像がフォーマット変換なしで正しくデコードできることを検証します。
    /// </summary>
    [Fact]
    public void Decode_Bgr32BitmapFormat_DecodesDirectlyWithoutConversion()
    {
        const string expectedUrl = "https://example.com/bgr32-direct";
        BitmapSource bgra = CreateQrBitmap(expectedUrl);
        int stride = bgra.PixelWidth * 4;
        byte[] pixels = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(pixels, stride, 0);

        BitmapSource bgr32 = BitmapSource.Create(
            bgra.PixelWidth,
            bgra.PixelHeight,
            96,
            96,
            PixelFormats.Bgr32,
            null,
            pixels,
            stride);
        bgr32.Freeze();

        QrCodeResult? result = _service.Decode(bgr32);

        Assert.False(QrCodeService.RequiresFormatConversion(PixelFormats.Bgr32));
        Assert.False(QrCodeService.RequiresFormatConversion(PixelFormats.Bgra32));
        Assert.True(QrCodeService.RequiresFormatConversion(PixelFormats.Bgr24));
        Assert.NotNull(result);
        Assert.Equal(expectedUrl, result.Text);
        Assert.True(result.IsUrl);
    }

    /// <summary>
    /// 4K 相当の大解像度画像でも 1 ストリップあたりの一時バッファサイズが LOH 閾値（85,000 バイト）未満に収まることを検証します。
    /// </summary>
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void CalculateStripRowCount_KeepsStripBufferBelowLohThreshold(int width, int height)
    {
        int rowsPerStrip = QrCodeService.CalculateStripRowCount(width, height);
        int stripBytes = width * 4 * rowsPerStrip;

        Assert.True(rowsPerStrip >= 1);
        Assert.True(stripBytes < 85_000);
    }

    /// <summary>
    /// QR コードを含まない単色画像を渡した場合に <see langword="null"/> を返すことを検証します。
    /// </summary>
    [Fact]
    public void Decode_SolidImageWithoutQrCode_ReturnsNull()
    {
        BitmapSource solid = CreateSolidBitmap(200, 200, Colors.White);

        QrCodeResult? result = _service.Decode(solid);

        Assert.Null(result);
    }

    /// <summary>
    /// 極小サイズの画像を渡した場合に例外を投げず <see langword="null"/> を返すことを検証します。
    /// </summary>
    [Fact]
    public void Decode_TinyImage_ReturnsNull()
    {
        BitmapSource tiny = CreateSolidBitmap(4, 4, Colors.Black);

        QrCodeResult? result = _service.Decode(tiny);

        Assert.Null(result);
    }

    /// <summary>
    /// <see langword="null"/> 画像を渡した場合に <see cref="ArgumentNullException"/> が送出されることを検証します。
    /// </summary>
    [Fact]
    public void Decode_NullImage_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => _service.Decode(null!));
    }

    /// <summary>
    /// 有効な HTTP/HTTPS URL のみが許可され、危険または非 HTTP スキームや不正文字列が除外されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("http://example.com", true, "http://example.com/")]
    [InlineData("https://example.com/path?a=1&b=2", true, "https://example.com/path?a=1&b=2")]
    [InlineData("  https://Example.COM/Docs  ", true, "https://example.com/Docs")]
    [InlineData("ftp://example.com/file.zip", false, null)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false, null)]
    [InlineData("javascript:alert(1)", false, null)]
    [InlineData("mailto:user@example.com", false, null)]
    [InlineData("example.com/no-scheme", false, null)]
    [InlineData("", false, null)]
    [InlineData("   ", false, null)]
    [InlineData(null, false, null)]
    public void TryParseHttpUrl_VariousInputs_ReturnsExpectedResult(
        string? input,
        bool expectedValid,
        string? expectedUriString)
    {
        bool actualValid = QrCodeService.TryParseHttpUrl(input, out Uri? actualUri);

        Assert.Equal(expectedValid, actualValid);
        if (expectedValid)
        {
            Assert.NotNull(actualUri);
            Assert.Equal(expectedUriString, actualUri.AbsoluteUri);
        }
        else
        {
            Assert.Null(actualUri);
        }
    }

    private static BitmapSource CreateQrBitmap(string content, bool invertColors = false)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions
            {
                Width = 240,
                Height = 240,
                Margin = 4,
                CharacterSet = "UTF-8"
            }
        };

        PixelData pixelData = writer.Write(content);
        byte[] pixels = (byte[])pixelData.Pixels.Clone();

        if (invertColors)
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = (byte)(255 - pixels[i]);
                pixels[i + 1] = (byte)(255 - pixels[i + 1]);
                pixels[i + 2] = (byte)(255 - pixels[i + 2]);
            }
        }

        BitmapSource bitmap = BitmapSource.Create(
            pixelData.Width,
            pixelData.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            pixelData.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource CreateSolidBitmap(int width, int height, Color color)
    {
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
            pixels[i + 3] = color.A;
        }

        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }
}
