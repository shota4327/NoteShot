using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="SettingsValidator"/> の単体テストです。
/// </summary>
public sealed class SettingsValidatorTests
{
    private static SettingsValidationInput CreateValidInput()
    {
        return new SettingsValidationInput(
            SaveDirectory: AppSettings.DefaultSaveDirectory,
            JpegQuality: AppSettings.DefaultJpegQuality,
            FileNameTemplate: AppSettings.DefaultFileNameTemplate,
            DelaySeconds: AppSettings.DefaultDelaySeconds,
            LimitHistoryCount: false,
            MaxHistoryCountText: "100",
            LimitHistoryDays: false,
            MaxHistoryDaysText: "30",
            Hotkeys: HotkeySettings.CreateDefault());
    }

    /// <summary>
    /// 既定の設定値がすべて有効と判定されることを検証します。
    /// </summary>
    [Fact]
    public void Validate_DefaultInput_ReturnsValid()
    {
        SettingsValidationResult result = SettingsValidator.Validate(CreateValidInput());

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
        Assert.Null(result.ParsedMaxHistoryCount);
        Assert.Null(result.ParsedMaxHistoryDays);
    }

    /// <summary>
    /// 保存先フォルダが空・空白・不正文字を含む場合にエラーとなることを検証します。
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Captures*Invalid")]
    [InlineData("D:\\Captures\\Sub:Bad")]
    public void Validate_InvalidSaveDirectory_ReturnsInvalid(string saveDirectory)
    {
        SettingsValidationInput input = CreateValidInput() with { SaveDirectory = saveDirectory };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    /// <summary>
    /// JPEG 品質の境界値（1 および 100 は有効、0 および 101 は無効）を検証します。
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(101, false)]
    public void Validate_JpegQualityBoundaries_ReturnsExpectedValidity(int quality, bool expectedValid)
    {
        SettingsValidationInput input = CreateValidInput() with { JpegQuality = quality };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.Equal(expectedValid, result.IsValid);
    }

    /// <summary>
    /// 遅延キャプチャの待機秒数が 3 / 5 / 10 秒のみ許可されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(1, false)]
    [InlineData(7, false)]
    public void Validate_DelaySeconds_AllowsOnlyThreeFiveTen(int delaySeconds, bool expectedValid)
    {
        SettingsValidationInput input = CreateValidInput() with { DelaySeconds = delaySeconds };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.Equal(expectedValid, result.IsValid);
    }

    /// <summary>
    /// 履歴保持上限の有効化時のパースおよび境界値判定を検証します。
    /// </summary>
    [Theory]
    [InlineData(true, "1", true, "1", true, 1, 1)]
    [InlineData(true, "100000", true, "3650", true, 100000, 3650)]
    [InlineData(true, "0", false, "30", false, null, null)]
    [InlineData(true, "abc", false, "30", false, null, null)]
    [InlineData(false, "invalid", true, "3651", false, null, null)]
    public void Validate_HistoryLimits_ParsesAndValidatesBoundaries(
        bool limitCount,
        string countText,
        bool limitDays,
        string daysText,
        bool expectedValid,
        int? expectedCount,
        int? expectedDays)
    {
        SettingsValidationInput input = CreateValidInput() with
        {
            LimitHistoryCount = limitCount,
            MaxHistoryCountText = countText,
            LimitHistoryDays = limitDays,
            MaxHistoryDaysText = daysText
        };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.Equal(expectedValid, result.IsValid);
        Assert.Equal(expectedCount, result.ParsedMaxHistoryCount);
        Assert.Equal(expectedDays, result.ParsedMaxHistoryDays);
    }

    /// <summary>
    /// ショートカットキーの不正書式および有効なモード間の重複が検出されることを検証します。
    /// </summary>
    [Fact]
    public void Validate_InvalidOrDuplicateHotkeys_ReturnsErrorsWithModeNames()
    {
        HotkeySettings hotkeys = HotkeySettings.CreateDefault();
        hotkeys.Region = "Invalid+Key";
        hotkeys.ActiveWindow = "Ctrl+Alt+H";
        hotkeys.OpenWorkspaceEnabled = true;
        hotkeys.OpenWorkspace = "Ctrl+Alt+H";

        SettingsValidationInput input = CreateValidInput() with { Hotkeys = hotkeys };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("ショートカットキー") && e.Contains("領域指定") && e.Contains("Invalid+Key"));
        Assert.Contains(result.Errors, e => e.Contains("ショートカットキー") && e.Contains("アクティブウィンドウ") && e.Contains("ワークスペース開閉"));
    }

    /// <summary>
    /// 無効化されたショートカットキーに重複や不正書式が含まれていても検証エラーにならないことを検証します。
    /// </summary>
    [Fact]
    public void Validate_WhenDisabledHotkeyIsInvalidOrDuplicate_ReturnsValid()
    {
        HotkeySettings hotkeys = HotkeySettings.CreateDefault();
        hotkeys.Region = "PrintScreen";
        hotkeys.FullScreenEnabled = false;
        hotkeys.FullScreen = "PrintScreen";
        hotkeys.LastRegionEnabled = false;
        hotkeys.LastRegion = "Invalid++Key";

        SettingsValidationInput input = CreateValidInput() with { Hotkeys = hotkeys };

        SettingsValidationResult result = SettingsValidator.Validate(input);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }
}
