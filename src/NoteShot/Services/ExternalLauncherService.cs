using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace NoteShot.Services;

/// <summary>
/// 既定ブラウザでの URL 起動や既定ビューアーでの画像ファイル起動を提供するサービスインターフェースです。
/// </summary>
public interface IExternalLauncherService
{
    /// <summary>
    /// 指定された安全な HTTP/HTTPS URL を既定のブラウザで開きます。
    /// </summary>
    /// <param name="url">開く対象の絶対 URL。</param>
    /// <returns>起動に成功した場合は <see langword="true"/>。</returns>
    bool TryOpenUrl(Uri url);

    /// <summary>
    /// 指定された画像ファイルを Windows の既定ビューアーで開きます。
    /// </summary>
    /// <param name="filePath">開く対象のファイルパス。</param>
    /// <returns>起動に成功した場合は <see langword="true"/>。</returns>
    bool TryOpenFile(string filePath);
}

/// <summary>
/// <see cref="Process.Start(ProcessStartInfo)"/> を用いて安全な外部プログラム起動を行うサービスです。
/// </summary>
public sealed class ExternalLauncherService : IExternalLauncherService
{
    /// <inheritdoc />
    public bool TryOpenUrl(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);

        if (!url.IsAbsoluteUri || !QrCodeService.TryParseHttpUrl(url.AbsoluteUri, out Uri? safeUri) || safeUri is null)
        {
            return false;
        }

        return TryStartShellExecute(safeUri.AbsoluteUri);
    }

    /// <inheritdoc />
    public bool TryOpenFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        return TryStartShellExecute(filePath);
    }

    private static bool TryStartShellExecute(string target)
    {
        try
        {
            using Process? _ = Process.Start(new ProcessStartInfo(target)
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }
}
