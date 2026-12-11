using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="CaptureSaveService"/> の画像エンコードおよびファイル保存処理に関する単体テストです。
/// </summary>
public sealed class CaptureSaveServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly SettingsService _settingsService;

    /// <summary>
    /// テスト用一時ディレクトリと設定サービスを初期化します。
    /// </summary>
    public CaptureSaveServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"NoteShotSaveTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
        _settingsService = new SettingsService(Path.Combine(_tempDirectory, SettingsService.DefaultFileName));
    }

    /// <summary>
    /// テスト用の一時ディレクトリを削除します。
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 後始末時の削除失敗は無視する
        }
    }

    /// <summary>
    /// PNG 形式および重複時の連番ファイル保存が正しく実行されることを検証します。
    /// </summary>
    [Fact]
    public void Save_PngFormat_CreatesDirectoryAndAppendsSuffixOnDuplicate()
    {
        var saveService = new CaptureSaveService(_settingsService);
        var settings = new AppSettings
        {
            SaveDirectory = "Captures",
            ImageFormat = ImageSaveFormat.Png,
            FileNameTemplate = "{Date}_{Time}_{Title}"
        };
        BitmapSource image = CreateTestBitmap(16, 16);
        var capturedAt = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.FromHours(9));

        string firstPath = saveService.Save(image, settings, capturedAt, "Browser:Tab");
        string secondPath = saveService.Save(image, settings, capturedAt, "Browser:Tab");

        Assert.True(File.Exists(firstPath));
        Assert.True(File.Exists(secondPath));
        Assert.Equal("20261211_150000_Browser_Tab.png", Path.GetFileName(firstPath));
        Assert.Equal("20261211_150000_Browser_Tab_2.png", Path.GetFileName(secondPath));

        byte[] header = ReadHeaderBytes(firstPath, 4);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, header);
    }

    /// <summary>
    /// JPEG 形式および設定された品質レベルで保存できることを検証します。
    /// </summary>
    [Fact]
    public void Save_JpegFormat_WritesValidJpegFileWithConfiguredQuality()
    {
        var saveService = new CaptureSaveService(_settingsService);
        BitmapSource image = CreateGradientBitmap(128, 128);
        var capturedAt = new DateTimeOffset(2026, 12, 11, 15, 1, 0, TimeSpan.FromHours(9));

        var lowQualitySettings = new AppSettings
        {
            SaveDirectory = _tempDirectory,
            ImageFormat = ImageSaveFormat.Jpeg,
            JpegQuality = 10
        };
        var highQualitySettings = new AppSettings
        {
            SaveDirectory = _tempDirectory,
            ImageFormat = ImageSaveFormat.Jpeg,
            JpegQuality = 100
        };

        string lowPath = saveService.Save(image, lowQualitySettings, capturedAt, "QualityTest");
        string highPath = saveService.Save(image, highQualitySettings, capturedAt, "QualityTest");

        Assert.True(File.Exists(lowPath));
        Assert.True(File.Exists(highPath));
        Assert.Equal(".jpg", Path.GetExtension(lowPath));
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, ReadHeaderBytes(lowPath, 3));
        Assert.True(new FileInfo(highPath).Length > new FileInfo(lowPath).Length);
    }

    private static BitmapSource CreateTestBitmap(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;     // B
            pixels[i + 1] = 128; // G
            pixels[i + 2] = 64;  // R
            pixels[i + 3] = 255; // A
        }

        BitmapSource bitmap = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource CreateGradientBitmap(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = ((y * width) + x) * 4;
                pixels[index] = (byte)((x * 3 + y * 5) % 256);
                pixels[index + 1] = (byte)((x * 7 + y * 2) % 256);
                pixels[index + 2] = (byte)((x * 11 + y * 13) % 256);
                pixels[index + 3] = 255;
            }
        }

        BitmapSource bitmap = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte[] ReadHeaderBytes(string path, int count)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[count];
        int read = stream.Read(buffer, 0, count);
        Assert.Equal(count, read);
        return buffer;
    }
}
