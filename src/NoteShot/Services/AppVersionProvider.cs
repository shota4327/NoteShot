using System.Reflection;

namespace NoteShot.Services;

/// <summary>
/// アセンブリ情報からアプリケーションの表示用バージョン文字列（例: <c>v1.0.0</c>）を取得・整形するヘルパークラスです。
/// </summary>
public static class AppVersionProvider
{
    private const string FallbackDisplayVersion = "v0.0.0";

    /// <summary>
    /// 指定されたアセンブリ（省略時は NoteShot 本体アセンブリ）の表示用バージョン文字列を取得します。
    /// </summary>
    /// <param name="assembly">対象アセンブリ。</param>
    /// <returns><c>vX.Y.Z</c> 形式のバージョン文字列。</returns>
    public static string GetDisplayVersion(Assembly? assembly = null)
    {
        Assembly targetAssembly = assembly ?? typeof(AppVersionProvider).Assembly;
        string? infoVersion = targetAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        Version? assemblyVersion = targetAssembly.GetName().Version;

        return FormatDisplayVersion(infoVersion, assemblyVersion);
    }

    /// <summary>
    /// 情報バージョン文字列またはフォールバック用 <see cref="Version"/> を <c>vX.Y.Z</c> 形式へ整形します。
    /// </summary>
    /// <param name="rawInformationalVersion"><see cref="AssemblyInformationalVersionAttribute"/> から取得した生文字列。</param>
    /// <param name="fallbackVersion">フォールバック用のアセンブリバージョン。</param>
    /// <returns>整形済みの表示用バージョン文字列。</returns>
    public static string FormatDisplayVersion(string? rawInformationalVersion, Version? fallbackVersion = null)
    {
        if (!string.IsNullOrWhiteSpace(rawInformationalVersion))
        {
            string trimmed = rawInformationalVersion.Trim();
            int metadataIndex = trimmed.IndexOf('+');
            if (metadataIndex >= 0)
            {
                trimmed = trimmed[..metadataIndex].Trim();
            }

            if (!string.IsNullOrEmpty(trimmed))
            {
                return trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase)
                    ? $"v{trimmed[1..]}"
                    : $"v{trimmed}";
            }
        }

        if (fallbackVersion is not null)
        {
            int patch = Math.Max(0, fallbackVersion.Build);
            return $"v{fallbackVersion.Major}.{fallbackVersion.Minor}.{patch}";
        }

        return FallbackDisplayVersion;
    }
}
