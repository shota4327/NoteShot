using System.IO;
using System.Security;
using Microsoft.Win32;

namespace NoteShot.Services;

/// <summary>
/// Windows スタートアップ用のレジストリ読み書きを抽象化するストアインターフェースです。
/// </summary>
public interface IStartupRegistryStore
{
    /// <summary>
    /// 指定された値名の登録文字列を取得します。
    /// </summary>
    /// <param name="valueName">レジストリ値名。</param>
    /// <returns>登録されているコマンド文字列（未登録時は <see langword="null"/>）。</returns>
    string? GetValue(string valueName);

    /// <summary>
    /// 指定された値名へコマンド文字列を書き込みます。
    /// </summary>
    /// <param name="valueName">レジストリ値名。</param>
    /// <param name="value">書き込むコマンド文字列。</param>
    void SetValue(string valueName, string value);

    /// <summary>
    /// 指定された値名を削除します（存在しない場合は何もしません）。
    /// </summary>
    /// <param name="valueName">レジストリ値名。</param>
    void DeleteValue(string valueName);
}

/// <summary>
/// Windows ログオン時の自動起動（スタートアップ登録）を管理するサービスインターフェースです。
/// </summary>
public interface IStartupRegistrationService
{
    /// <summary>
    /// 現在 NoteShot がスタートアップに登録されているかを返します。
    /// </summary>
    /// <returns>登録されている場合は <see langword="true"/>。</returns>
    bool IsEnabled();

    /// <summary>
    /// Windows ログオン時の自動起動の有効・無効を切り替えます。
    /// </summary>
    /// <param name="enabled">登録する場合は <see langword="true"/>、解除する場合は <see langword="false"/>。</param>
    /// <param name="errorMessage">失敗時のエラーメッセージ。</param>
    /// <returns>操作が成功した場合は <see langword="true"/>。</returns>
    bool TrySetEnabled(bool enabled, out string? errorMessage);
}

/// <summary>
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c> への登録・解除を行う <see cref="IStartupRegistrationService"/> 実装です。
/// </summary>
public sealed class StartupRegistrationService : IStartupRegistrationService
{
    /// <summary>
    /// スタートアップ登録先の HKCU サブキーパス。
    /// </summary>
    public const string RunRegistrySubKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// 登録するレジストリ値名。
    /// </summary>
    public const string RegistryValueName = "NoteShot";

    private readonly IStartupRegistryStore _registryStore;
    private readonly Func<string?> _executablePathProvider;

    /// <summary>
    /// 本番環境用のレジストリストアを使用して <see cref="StartupRegistrationService"/> を初期化します。
    /// </summary>
    public StartupRegistrationService()
        : this(new CurrentUserRunRegistryStore(), ResolveDefaultExecutablePath)
    {
    }

    /// <summary>
    /// テストや依存注入向けに抽象化されたストアを使用して <see cref="StartupRegistrationService"/> を初期化します。
    /// </summary>
    /// <param name="registryStore">レジストリアクセス抽象化ストア。</param>
    /// <param name="executablePathProvider">実行ファイルパス取得デリゲート。</param>
    public StartupRegistrationService(
        IStartupRegistryStore registryStore,
        Func<string?> executablePathProvider)
    {
        _registryStore = registryStore ?? throw new ArgumentNullException(nameof(registryStore));
        _executablePathProvider = executablePathProvider ?? throw new ArgumentNullException(nameof(executablePathProvider));
    }

    /// <summary>
    /// 実行ファイルパスをレジストリ登録用のダブルクォート付きコマンド文字列へ整形します。
    /// </summary>
    /// <param name="executablePath">実行ファイルのパス。</param>
    /// <returns>ダブルクォートで囲まれたコマンド文字列。</returns>
    public static string FormatRegistryCommand(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        string trimmed = executablePath.Trim().Trim('"');
        string normalized = Path.GetFullPath(trimmed);
        return $"\"{normalized}\"";
    }

    /// <inheritdoc />
    public bool IsEnabled()
    {
        try
        {
            string? value = _registryStore.GetValue(RegistryValueName);
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex) when (IsRegistryAccessException(ex))
        {
            return false;
        }
    }

    /// <inheritdoc />
    public bool TrySetEnabled(bool enabled, out string? errorMessage)
    {
        errorMessage = null;

        try
        {
            if (!enabled)
            {
                _registryStore.DeleteValue(RegistryValueName);
                return true;
            }

            string? executablePath = _executablePathProvider();
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                errorMessage = "実行ファイルのパスを取得できないため、スタートアップに登録できません。";
                return false;
            }

            string command = FormatRegistryCommand(executablePath);
            _registryStore.SetValue(RegistryValueName, command);
            return true;
        }
        catch (Exception ex) when (IsRegistryAccessException(ex))
        {
            errorMessage = $"スタートアップ設定の更新に失敗しました: {ex.Message}";
            return false;
        }
    }

    private static string? ResolveDefaultExecutablePath()
    {
        return Environment.ProcessPath;
    }

    private static bool IsRegistryAccessException(Exception ex)
    {
        return ex is UnauthorizedAccessException or SecurityException or IOException or ArgumentException;
    }

    private sealed class CurrentUserRunRegistryStore : IStartupRegistryStore
    {
        public string? GetValue(string valueName)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistrySubKeyPath, writable: false);
            return key?.GetValue(valueName) as string;
        }

        public void SetValue(string valueName, string value)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunRegistrySubKeyPath, writable: true)
                ?? throw new IOException("スタートアップ用レジストリキーを開けませんでした。");
            key.SetValue(valueName, value, RegistryValueKind.String);
        }

        public void DeleteValue(string valueName)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistrySubKeyPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }
}
