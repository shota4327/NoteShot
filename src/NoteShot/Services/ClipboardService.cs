using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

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
        return ExecuteOnStaWithRetry(() => System.Windows.Clipboard.SetImage(image));
    }

    /// <inheritdoc />
    public bool TrySetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ExecuteOnStaWithRetry(() => System.Windows.Clipboard.SetText(text));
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
