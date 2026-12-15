using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 実行ファイルと同階層の PC 別設定ファイル（<c>settings.&lt;PC名&gt;.json</c>）を読み書きするポータブル設定サービスです。
/// </summary>
public sealed class SettingsService
{
    /// <summary>
    /// 旧バージョン互換および初回移行元として参照する設定ファイル名。
    /// </summary>
    public const string DefaultFileName = "settings.json";

    /// <summary>
    /// PC 別設定ファイル名の接頭辞。
    /// </summary>
    public const string MachineSettingsFilePrefix = "settings.";

    /// <summary>
    /// PC 別設定ファイル名の拡張子。
    /// </summary>
    public const string MachineSettingsFileExtension = ".json";

    /// <summary>
    /// PC 名が空または使用不可文字のみの場合に使用するフォールバック名。
    /// </summary>
    public const string FallbackMachineName = "default";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// 実行ファイルと同階層の PC 別既定パス（および旧 <c>settings.json</c> からの初期移行フォールバック）を使用して <see cref="SettingsService"/> を初期化します。
    /// </summary>
    public SettingsService()
        : this(
            GetDefaultSettingsFilePath(),
            Path.Combine(AppContext.BaseDirectory, DefaultFileName))
    {
    }

    /// <summary>
    /// 指定された設定ファイルパスを使用して <see cref="SettingsService"/> を初期化します。
    /// </summary>
    /// <param name="settingsFilePath">設定ファイルのパス。</param>
    public SettingsService(string settingsFilePath)
        : this(settingsFilePath, legacyFallbackFilePath: null)
    {
    }

    /// <summary>
    /// 指定された設定ファイルパスおよび初回移行用の旧設定ファイルパスを使用して <see cref="SettingsService"/> を初期化します。
    /// </summary>
    /// <param name="settingsFilePath">PC 別設定ファイルのパス。</param>
    /// <param name="legacyFallbackFilePath">PC 別設定ファイルが未作成の場合にのみ引き継ぐ旧設定ファイルパス。</param>
    public SettingsService(string settingsFilePath, string? legacyFallbackFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
        SettingsFilePath = Path.GetFullPath(settingsFilePath);

        if (!string.IsNullOrWhiteSpace(legacyFallbackFilePath))
        {
            string normalizedLegacy = Path.GetFullPath(legacyFallbackFilePath);
            LegacyFallbackFilePath = string.Equals(normalizedLegacy, SettingsFilePath, StringComparison.OrdinalIgnoreCase)
                ? null
                : normalizedLegacy;
        }
    }

    /// <summary>
    /// 管理対象の設定ファイルの絶対パスを取得します。
    /// </summary>
    public string SettingsFilePath { get; }

    /// <summary>
    /// PC 別設定ファイルが存在しない場合にのみ初期移行元として参照する旧設定ファイルの絶対パスを取得します。
    /// </summary>
    public string? LegacyFallbackFilePath { get; }

    /// <summary>
    /// PC 名からファイルシステム安全な PC 別設定ファイル名（<c>settings.&lt;PC名&gt;.json</c>）を生成します。
    /// </summary>
    /// <param name="machineName">対象 PC 名（省略時は <see cref="Environment.MachineName"/>）。</param>
    /// <returns>サニタイズ済みの設定ファイル名。</returns>
    public static string BuildMachineSettingsFileName(string? machineName = null)
    {
        string raw = machineName ?? Environment.MachineName;

        string sanitized = SanitizeMachineName(raw);
        return $"{MachineSettingsFilePrefix}{sanitized}{MachineSettingsFileExtension}";
    }

    /// <summary>
    /// 指定ディレクトリ配下における PC 別設定ファイルの既定フルパスを取得します。
    /// </summary>
    /// <param name="baseDirectory">基準ディレクトリ（省略時は <see cref="AppContext.BaseDirectory"/>）。</param>
    /// <param name="machineName">対象 PC 名（省略時は <see cref="Environment.MachineName"/>）。</param>
    /// <returns>PC 別設定ファイルの絶対パス。</returns>
    public static string GetDefaultSettingsFilePath(string? baseDirectory = null, string? machineName = null)
    {
        string directory = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;

        return Path.GetFullPath(Path.Combine(directory, BuildMachineSettingsFileName(machineName)));
    }

    /// <summary>
    /// 設定ファイルを読み込み、正規化した <see cref="AppSettings"/> を返します。
    /// PC 別ファイルが存在しない場合は旧 <c>settings.json</c> から引き継ぎ、いずれも未存在または破損時は既定値へフォールバックします。
    /// </summary>
    /// <returns>読み込まれた設定、または既定値。</returns>
    public AppSettings Load()
    {
        string? pathToRead = ResolveReadableSettingsPath();
        if (pathToRead is null)
        {
            return AppSettings.CreateDefault();
        }

        try
        {
            string json = File.ReadAllText(pathToRead, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return AppSettings.CreateDefault();
            }

            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (loaded is null)
            {
                return AppSettings.CreateDefault();
            }

            loaded.Normalize();
            return loaded;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // 設定ファイルの破損や読み取り不能時は起動不能を避けるため既定値へフォールバックする
            return AppSettings.CreateDefault();
        }
    }

    /// <summary>
    /// 設定を正規化した上で、一時ファイル経由のアトミック置換により安全に保存します。
    /// </summary>
    /// <param name="settings">保存する設定オブジェクト。</param>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();

        string? directory = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{SettingsFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            string json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    /// <summary>
    /// 保存先ディレクトリ設定を絶対パスへ解決します。
    /// 相対パス指定時は設定ファイルの配置ディレクトリ（実行ファイルと同階層）を基準とします。
    /// </summary>
    /// <param name="settings">参照するアプリケーション設定。</param>
    /// <returns>解決済みの保存先ディレクトリ絶対パス。</returns>
    public string ResolveSaveDirectory(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string configured = string.IsNullOrWhiteSpace(settings.SaveDirectory)
            ? AppSettings.DefaultSaveDirectory
            : settings.SaveDirectory.Trim();

        if (Path.IsPathRooted(configured))
        {
            return Path.GetFullPath(configured);
        }

        string baseDirectory = Path.GetDirectoryName(SettingsFilePath) ?? AppContext.BaseDirectory;
        return Path.GetFullPath(Path.Combine(baseDirectory, configured));
    }

    private string? ResolveReadableSettingsPath()
    {
        if (File.Exists(SettingsFilePath))
        {
            return SettingsFilePath;
        }

        if (!string.IsNullOrEmpty(LegacyFallbackFilePath) && File.Exists(LegacyFallbackFilePath))
        {
            return LegacyFallbackFilePath;
        }

        return null;
    }

    private static string SanitizeMachineName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return FallbackMachineName;
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(rawName.Length);
        foreach (char ch in rawName.Trim())
        {
            builder.Append(char.IsControl(ch) || Array.IndexOf(invalidChars, ch) >= 0 ? '_' : ch);
        }

        string sanitized = builder.ToString().Trim().TrimEnd('.', ' ');
        return string.IsNullOrEmpty(sanitized) ? FallbackMachineName : sanitized;
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (IOException)
        {
            // 後始末時の削除失敗は無視する
        }
        catch (UnauthorizedAccessException)
        {
            // 後始末時の削除失敗は無視する
        }
    }
}
