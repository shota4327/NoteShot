using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using WpfClipboard = System.Windows.Clipboard;
using WpfDataObject = System.Windows.DataObject;

namespace NoteShot.Services;

/// <summary>
/// クリップボードへの画像・テキストコピー処理を提供するサービスインターフェースです。
/// </summary>
public interface IClipboardService
{
    /// <summary>
    /// 指定された画像をクリップボードへ設定します。
    /// </summary>
    /// <param name="image">コピー対象の画像。</param>
    /// <returns>コピーに成功した場合は <see langword="true"/>。</returns>
    bool TrySetImage(BitmapSource image);

    /// <summary>
    /// 指定された文字列をテキストとしてクリップボードへ設定します。
    /// </summary>
    /// <param name="text">コピー対象の文字列。</param>
    /// <returns>コピーに成功した場合は <see langword="true"/>。</returns>
    bool TrySetText(string text);

    /// <summary>
    /// 指定された画像ファイルをフル解像度画像およびファイルドロップ形式でクリップボードへ設定します。
    /// </summary>
    /// <param name="filePath">コピー対象の画像ファイルパス。</param>
    /// <returns>コピーに成功した場合は <see langword="true"/>。</returns>
    bool TrySetImageFile(string filePath);
}

/// <summary>
/// WPF のクリップボード API を用いて一時競合リトライ付きで画像・テキストをコピーするサービスです。
/// </summary>
public sealed class ClipboardService : IClipboardService
{
    private const int MaxRetryCount = 5;
    private const int RetryDelayMilliseconds = 25;

    /// <inheritdoc />
    public bool TrySetImage(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return ExecuteOnStaWithRetry(() => WpfClipboard.SetImage(image));
    }

    /// <inheritdoc />
    public bool TrySetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ExecuteOnStaWithRetry(() => WpfClipboard.SetText(text));
    }

    /// <inheritdoc />
    public bool TrySetImageFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        string fullPath = Path.GetFullPath(filePath);
        BitmapSource? image = LoadFullResolutionImage(fullPath);
        if (image is null)
        {
            return false;
        }

        return ExecuteOnStaWithRetry(() =>
        {
            var dataObject = new WpfDataObject();
            dataObject.SetImage(image);
            dataObject.SetFileDropList(new StringCollection { fullPath });
            WpfClipboard.SetDataObject(dataObject, copy: true);
        });
    }

    private static BitmapSource? LoadFullResolutionImage(string filePath)
    {
        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool ExecuteOnStaWithRetry(Action clipboardAction)
    {
        System.Windows.Threading.Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            return dispatcher.Invoke(() => ExecuteWithRetry(clipboardAction));
        }

        return ExecuteWithRetry(clipboardAction);
    }

    private static bool ExecuteWithRetry(Action clipboardAction)
    {
        for (int attempt = 1; attempt <= MaxRetryCount; attempt++)
        {
            try
            {
                clipboardAction();
                return true;
            }
            catch (ExternalException) when (attempt < MaxRetryCount)
            {
                // 他アプリがクリップボードを占有している一時競合のみ短時間待機して再試行する
                Thread.Sleep(RetryDelayMilliseconds);
            }
            catch (ExternalException)
            {
                return false;
            }
        }

        return false;
    }
}
