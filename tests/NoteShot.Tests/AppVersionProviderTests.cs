using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="AppVersionProvider"/> のバージョン取得および表示形式整形に関する単体テストです。
/// </summary>
public sealed class AppVersionProviderTests
{
    /// <summary>
    /// 情報バージョン文字列やビルドメタデータ付き文字列、フォールバック値が <c>vX.Y.Z</c> 形式へ整形されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("1.0.0", null, "v1.0.0")]
    [InlineData("v1.0.0", null, "v1.0.0")]
    [InlineData("V2.3.4", null, "v2.3.4")]
    [InlineData("1.0.0+abcdef123456", null, "v1.0.0")]
    [InlineData("  1.2.3 +meta  ", null, "v1.2.3")]
    public void FormatDisplayVersion_WithInformationalVersion_NormalizesPrefixAndMetadata(
        string? rawVersion,
        string? _,
        string expected)
    {
        string result = AppVersionProvider.FormatDisplayVersion(rawVersion, new Version(9, 9, 9, 0));

        Assert.Equal(expected, result);
    }

    /// <summary>
    /// 情報バージョンが空の場合にアセンブリ <see cref="Version"/> または既定値へフォールバックすることを検証します。
    /// </summary>
    [Fact]
    public void FormatDisplayVersion_WhenInformationalVersionIsMissing_UsesFallback()
    {
        Assert.Equal("v1.0.0", AppVersionProvider.FormatDisplayVersion(null, new Version(1, 0, 0, 0)));
        Assert.Equal("v0.12.3", AppVersionProvider.FormatDisplayVersion("   ", new Version(0, 12, 3, 4)));
        Assert.Equal("v0.0.0", AppVersionProvider.FormatDisplayVersion(null, null));
    }

    /// <summary>
    /// 実行アセンブリから現在のリリースバージョン（v1.0.0）が取得できることを検証します。
    /// </summary>
    [Fact]
    public void GetDisplayVersion_ReturnsCurrentAssemblyDisplayVersion()
    {
        string versionText = AppVersionProvider.GetDisplayVersion();

        Assert.Equal("v1.0.0", versionText);
    }
}
