using System.IO;
using System.Windows.Media.Imaging;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 撮影したスクリーンショット画像を設定に従ってファイルへ保存するサービスインターフェースです。
/// </summary>
public interface ICaptureSaveService
{
    /// <summary>
    /// 指定された画像を命名テンプレートと形式に従って保存します。
    /// </summary>
    /// <param name="image">保存対象の画像。</param>
    /// <param name="settings">参照するアプリケーション設定。</param>
    /// <param name="capturedAt">撮影日時。</param>
    /// <param name="windowTitle">ファイル名テンプレート用のタイトル文字列。</param>
    /// <returns>保存されたファイルの絶対パス。</returns>
    string Save(BitmapSource image, AppSettings settings, DateTimeOffset capturedAt, string? windowTitle = null);
}

/// <summary>
/// スクリーンショット画像を PNG / JPEG 形式で保存先ディレクトリへ書き出すサービスです。
/// </summary>
public sealed class CaptureSaveService : ICaptureSaveService
{
    private const int MaxCreateRetryCount = 1000;
    private readonly Func<AppSettings, string> _saveDirectoryResolver;

    /// <summary>
    /// <see cref="SettingsService"/> の解決ロジックを使用して <see cref="CaptureSaveService"/> を初期化します。
    /// </summary>
    /// <param name="settingsService">設定サービス。</param>
    public CaptureSaveService(SettingsService settingsService)
        : this(settings =>
        {
            ArgumentNullException.ThrowIfNull(settingsService);
            return settingsService.ResolveSaveDirectory(settings);
        })
    {
        ArgumentNullException.ThrowIfNull(settingsService);
    }

    /// <summary>
    /// 任意の保存先ディレクトリ解決デリゲートを指定して <see cref="CaptureSaveService"/> を初期化します。
    /// </summary>
    /// <param name="saveDirectoryResolver">保存先ディレクトリを解決する関数。</param>
    public CaptureSaveService(Func<AppSettings, string> saveDirectoryResolver)
    {
        _saveDirectoryResolver = saveDirectoryResolver ?? throw new ArgumentNullException(nameof(saveDirectoryResolver));
    }

    /// <inheritdoc />
    public string Save(BitmapSource image, AppSettings settings, DateTimeOffset capturedAt, string? windowTitle = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(settings);

        string saveDirectory = _saveDirectoryResolver(settings);
        Directory.CreateDirectory(saveDirectory);

        string baseFileName = CaptureFileNameBuilder.BuildBaseFileName(
            settings.FileNameTemplate,
            capturedAt,
            windowTitle);

        return SaveWithUniquePath(image, saveDirectory, baseFileName, settings);
    }

    private static string SaveWithUniquePath(
        BitmapSource image,
        string saveDirectory,
        string baseFileName,
        AppSettings settings)
    {
        string extension = CaptureFileNameBuilder.GetExtension(settings.ImageFormat);
        string candidatePath = CaptureFileNameBuilder.ResolveUniqueFilePath(
            saveDirectory,
            baseFileName,
            settings.ImageFormat);

        for (int attempt = 0; attempt < MaxCreateRetryCount; attempt++)
        {
            try
            {
                using FileStream stream = new(candidatePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                BitmapEncoder encoder = CreateEncoder(settings);
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(stream);
                return candidatePath;
            }
            catch (IOException) when (File.Exists(candidatePath))
            {
                // 同一秒・並行実行等でファイルが先作成された場合は次の連番へ進める
                int nextSuffix = attempt + 2;
                candidatePath = Path.Combine(saveDirectory, $"{baseFileName}_{nextSuffix}{extension}");
            }
        }

        throw new IOException("保存先ファイルの作成リトライ上限に達しました。");
    }

    private static BitmapEncoder CreateEncoder(AppSettings settings)
    {
        if (settings.ImageFormat == ImageSaveFormat.Jpeg)
        {
            int quality = Math.Clamp(settings.JpegQuality, AppSettings.MinJpegQuality, AppSettings.MaxJpegQuality);
            return new JpegBitmapEncoder { QualityLevel = quality };
        }

        return new PngBitmapEncoder();
    }
}
