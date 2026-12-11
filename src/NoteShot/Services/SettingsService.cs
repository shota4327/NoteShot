using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 実行ファイルと同階層の settings.json を読み書きするポータブル設定サービスです。
/// </summary>
public sealed class SettingsService
{
    /// <summary>
    /// 既定の設定ファイル名。
    /// </summary>
    public const string DefaultFileName = "settings.json";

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
    /// 実行ファイルと同階層の既定パスを使用して <see cref="SettingsService"/> を初期化します。
    /// </summary>
    public SettingsService()
        : this(Path.Combine(AppContext.BaseDirectory, DefaultFileName))
    {
    }

    /// <summary>
    /// 指定された設定ファイルパスを使用して <see cref="SettingsService"/> を初期化します。
    /// </summary>
    /// <param name="settingsFilePath">設定ファイル（settings.json）のパス。</param>
    public SettingsService(string settingsFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
        SettingsFilePath = Path.GetFullPath(settingsFilePath);
    }

    /// <summary>
    /// 管理対象の設定ファイル（settings.json）の絶対パスを取得します。
    /// </summary>
    public string SettingsFilePath { get; }

    /// <summary>
    /// 設定ファイルを読み込み、正規化した <see cref="AppSettings"/> を返します。
    /// ファイルが存在しない場合や JSON 破損時は既定値へフォールバックします。
    /// </summary>
    /// <returns>読み込まれた設定、または既定値。</returns>
    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            return AppSettings.CreateDefault();
        }

        try
        {
            string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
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
