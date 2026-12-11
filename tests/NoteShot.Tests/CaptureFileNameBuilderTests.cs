using System.IO;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="CaptureFileNameBuilder"/> のテンプレート展開・サニタイズ・重複回避に関する単体テストです。
/// </summary>
public sealed class CaptureFileNameBuilderTests
{
    /// <summary>
    /// 既定テンプレートおよび大文字小文字を混在させたテンプレートが正しく展開されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("{Date}_{Time}_{Title}", "Visual Studio Code", "20261211_143045_Visual Studio Code")]
    [InlineData("{date}-{time}-{title}", "NoteShot", "20261211-143045-NoteShot")]
    [InlineData(null, "FullScreen", "20261211_143045_FullScreen")]
    public void BuildBaseFileName_ExpandsTemplatePlaceholders(string? template, string title, string expected)
    {
        var timestamp = new DateTimeOffset(2026, 12, 11, 14, 30, 45, TimeSpan.FromHours(9));

        string actual = CaptureFileNameBuilder.BuildBaseFileName(template, timestamp, title);

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// ファイル名禁止文字・制御文字・末尾ドット等が安全にサニタイズされることを検証します。
    /// </summary>
    [Fact]
    public void SanitizeTitle_RemovesInvalidCharsControlCharsAndTrailingDots()
    {
        string raw = "  My:App*Title?/\"<>\t|\u0001Test...  ";

        string sanitized = CaptureFileNameBuilder.SanitizeTitle(raw);

        Assert.Equal("My_App_Title_Test", sanitized);
    }

    /// <summary>
    /// 空文字や禁止文字のみのタイトルが既定フォールバックへ変換されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("***///...")]
    public void SanitizeTitle_WhenEmptyOrOnlyInvalidChars_ReturnsFallback(string? raw)
    {
        string sanitized = CaptureFileNameBuilder.SanitizeTitle(raw);

        Assert.Equal(CaptureFileNameBuilder.DefaultTitleFallback, sanitized);
    }

    /// <summary>
    /// Windows 予約デバイス名が先頭アンダースコア付与によって安全に回避されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("nul", "_nul")]
    [InlineData("COM1", "_COM1")]
    [InlineData("LPT9.log", "_LPT9.log")]
    public void SanitizeTitle_AvoidsWindowsReservedDeviceNames(string raw, string expected)
    {
        string sanitized = CaptureFileNameBuilder.SanitizeTitle(raw);

        Assert.Equal(expected, sanitized);
    }

    /// <summary>
    /// 長すぎるタイトル文字列が上限文字数以内に安全に切り詰められることを検証します。
    /// </summary>
    [Fact]
    public void SanitizeTitle_TruncatesExcessivelyLongTitles()
    {
        string longTitle = new('A', 150);

        string sanitized = CaptureFileNameBuilder.SanitizeTitle(longTitle);

        Assert.Equal(CaptureFileNameBuilder.MaxTitleLength, sanitized.Length);
    }

    /// <summary>
    /// 既存ファイルが存在する場合に連番サフィックス（_2, _3）を付与して一意パスを解決することを検証します。
    /// </summary>
    [Fact]
    public void ResolveUniqueFilePath_AppendsIncrementalSuffixWhenFileExists()
    {
        string directory = @"C:\Temp\Captures";
        var existingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(directory, "20261211_143045_NoteShot.png"),
            Path.Combine(directory, "20261211_143045_NoteShot_2.png")
        };

        string resolved = CaptureFileNameBuilder.ResolveUniqueFilePath(
            directory,
            "20261211_143045_NoteShot",
            ImageSaveFormat.Png,
            existingPaths.Contains);

        Assert.Equal(Path.Combine(directory, "20261211_143045_NoteShot_3.png"), resolved);
    }
}
