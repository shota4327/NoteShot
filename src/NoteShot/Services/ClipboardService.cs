using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace NoteShot.Services;

/// <summary>
/// クリップボードへの画像コピー処理を提供するサービスインターフェースです。
/// </summary>
public interface IClipboardService
{
    /// <summary>
    /// 指定された画像をクリップボードへ設定します。
    /// </summary>
    /// <param name="image">コピー対象の画像。</param>
    /// <returns>コピーに成功した場合は <see langword="true"/>。</returns>
    bool TrySetImage(BitmapSource image);
}

/// <summary>
/// WPF のクリップボード API を用いて一時競合リトライ付きで画像をコピーするサービスです。
/// </summary>
public sealed class ClipboardService : IClipboardService
{
    private const int MaxRetryCount = 5;
    private const int RetryDelayMilliseconds = 25;

    /// <inheritdoc />
    public bool TrySetImage(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);

        System.Windows.Threading.Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            return dispatcher.Invoke(() => TrySetImageWithRetry(image));
        }

        return TrySetImageWithRetry(image);
    }

    private static bool TrySetImageWithRetry(BitmapSource image)
    {
        for (int attempt = 1; attempt <= MaxRetryCount; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetImage(image);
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
