using System.Globalization;
using System.IO;
using System.Text;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 命名テンプレートの展開、ファイル名禁止文字・予約デバイス名のサニタイズ、
/// および連番による重複回避を行う純粋ロジッククラスです。
/// </summary>
public static class CaptureFileNameBuilder
{
    /// <summary>
    /// タイトルが空または無効な場合に使用する既定タイトル文字列。
    /// </summary>
    public const string DefaultTitleFallback = "Capture";

    /// <summary>
    /// タイトル部分の最大文字数。
    /// </summary>
    public const int MaxTitleLength = 60;

    /// <summary>
    /// 拡張子を除いたベースファイル名の最大文字数。
    /// </summary>
    public const int MaxBaseFileNameLength = 120;

    private static readonly HashSet<char> InvalidFileNameChars = BuildInvalidCharSet();

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// ウィンドウタイトル等をファイル名に安全に使用できる文字列へサニタイズします。
    /// </summary>
    /// <param name="rawTitle">元のタイトル文字列。</param>
    /// <param name="fallback">空になった場合のフォールバック文字列。</param>
    /// <returns>安全なタイトル文字列。</returns>
    public static string SanitizeTitle(string? rawTitle, string fallback = DefaultTitleFallback)
    {
        return SanitizeWithMaxLength(rawTitle, fallback, MaxTitleLength);
    }

    /// <summary>
    /// ワークスペース上のリネーム等に向けて、拡張子を除いたファイル名を安全にサニタイズします。
    /// </summary>
    /// <param name="rawFileName">元のベースファイル名。</param>
    /// <param name="fallback">空になった場合のフォールバック文字列。</param>
    /// <returns>安全なベースファイル名。</returns>
    public static string SanitizeFileName(string? rawFileName, string fallback = DefaultTitleFallback)
    {
        return SanitizeWithMaxLength(rawFileName, fallback, MaxBaseFileNameLength);
    }

    private static string SanitizeWithMaxLength(string? rawValue, string fallback, int maxLength)
    {
        string safeFallback = string.IsNullOrWhiteSpace(fallback) ? DefaultTitleFallback : fallback.Trim();
        string cleaned = CleanFileNameSegment(rawValue);

        if (string.IsNullOrEmpty(cleaned))
        {
            cleaned = safeFallback;
        }

        if (cleaned.Length > maxLength)
        {
            cleaned = cleaned[..maxLength].TrimEnd(' ', '.', '_');
        }

        if (string.IsNullOrEmpty(cleaned))
        {
            cleaned = safeFallback;
        }

        return AvoidReservedDeviceName(cleaned);
    }

    /// <summary>
    /// 命名テンプレートと撮影情報から拡張子を除いたベースファイル名を生成します。
    /// </summary>
    /// <param name="template">ファイル名テンプレート（例: <c>{Date}_{Time}_{Title}</c>）。</param>
    /// <param name="timestamp">撮影日時。</param>
    /// <param name="title">対象タイトル文字列。</param>
    /// <param name="fallbackTitle">タイトルが空の場合のフォールバック。</param>
    /// <returns>サニタイズ済みのベースファイル名。</returns>
    public static string BuildBaseFileName(
        string? template,
        DateTimeOffset timestamp,
        string? title,
        string fallbackTitle = DefaultTitleFallback)
    {
        string effectiveTemplate = string.IsNullOrWhiteSpace(template)
            ? AppSettings.DefaultFileNameTemplate
            : template.Trim();

        string safeTitle = SanitizeTitle(title, fallbackTitle);
        string dateText = timestamp.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string timeText = timestamp.ToString("HHmmss", CultureInfo.InvariantCulture);

        string expanded = effectiveTemplate
            .Replace("{Date}", dateText, StringComparison.OrdinalIgnoreCase)
            .Replace("{Time}", timeText, StringComparison.OrdinalIgnoreCase)
            .Replace("{Title}", safeTitle, StringComparison.OrdinalIgnoreCase);

        string cleaned = CleanFileNameSegment(expanded);
        if (cleaned.Length > MaxBaseFileNameLength)
        {
            cleaned = cleaned[..MaxBaseFileNameLength].TrimEnd(' ', '.', '_');
        }

        if (string.IsNullOrEmpty(cleaned))
        {
            cleaned = $"{dateText}_{timeText}_{safeTitle}";
        }

        return AvoidReservedDeviceName(cleaned);
    }

    /// <summary>
    /// 保存画像形式に対応する拡張子（ドット付き）を返します。
    /// </summary>
    /// <param name="format">保存画像形式。</param>
    /// <returns><c>.png</c> または <c>.jpg</c>。</returns>
    public static string GetExtension(ImageSaveFormat format)
    {
        return format switch
        {
            ImageSaveFormat.Jpeg => ".jpg",
            _ => ".png"
        };
    }

    /// <summary>
    /// 指定ディレクトリ内で既存ファイルと重複しない一意なファイルパスを解決します。
    /// </summary>
    /// <param name="directory">保存先ディレクトリパス。</param>
    /// <param name="baseFileName">拡張子を除いたベースファイル名。</param>
    /// <param name="format">保存画像形式。</param>
    /// <param name="fileExists">ファイル存在確認デリゲート（テスト差し替え用、省略時は <see cref="File.Exists"/>）。</param>
    /// <returns>重複しないフルファイルパス。</returns>
    public static string ResolveUniqueFilePath(
        string directory,
        string baseFileName,
        ImageSaveFormat format,
        Func<string, bool>? fileExists = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        string safeBase = string.IsNullOrWhiteSpace(baseFileName)
            ? DefaultTitleFallback
            : AvoidReservedDeviceName(CleanFileNameSegment(baseFileName));
        if (string.IsNullOrEmpty(safeBase))
        {
            safeBase = DefaultTitleFallback;
        }

        string extension = GetExtension(format);
        Func<string, bool> exists = fileExists ?? File.Exists;

        string candidate = Path.Combine(directory, $"{safeBase}{extension}");
        if (!exists(candidate))
        {
            return candidate;
        }

        for (int suffix = 2; suffix < int.MaxValue; suffix++)
        {
            candidate = Path.Combine(directory, $"{safeBase}_{suffix}{extension}");
            if (!exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("一意な保存ファイル名を確保できませんでした。");
    }

    private static string CleanFileNameSegment(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(input.Length);
        bool previousWasUnderscore = false;

        foreach (char ch in input.Trim())
        {
            bool isInvalid = char.IsControl(ch) || InvalidFileNameChars.Contains(ch);
            if (isInvalid)
            {
                if (!previousWasUnderscore)
                {
                    builder.Append('_');
                    previousWasUnderscore = true;
                }
                continue;
            }

            if (ch == '_')
            {
                if (!previousWasUnderscore)
                {
                    builder.Append('_');
                    previousWasUnderscore = true;
                }
                continue;
            }

            builder.Append(ch);
            previousWasUnderscore = false;
        }

        return builder.ToString().Trim(' ', '.', '_');
    }

    private static string AvoidReservedDeviceName(string fileName)
    {
        int dotIndex = fileName.IndexOf('.');
        string stem = dotIndex >= 0 ? fileName[..dotIndex] : fileName;

        return ReservedDeviceNames.Contains(stem) ? $"_{fileName}" : fileName;
    }

    private static HashSet<char> BuildInvalidCharSet()
    {
        var chars = new HashSet<char>(Path.GetInvalidFileNameChars())
        {
            '\\', '/', ':', '*', '?', '"', '<', '>', '|'
        };
        return chars;
    }
}
