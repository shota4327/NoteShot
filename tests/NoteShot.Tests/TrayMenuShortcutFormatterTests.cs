using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="TrayMenuShortcutFormatter"/> のトレイメニュー向けショートカット表記整形に関する単体テストです。
/// </summary>
public sealed class TrayMenuShortcutFormatterTests
{
    /// <summary>
    /// 既定ホットキー設定および null 指定時に 6 モードすべてのショートカット表記が構築されることを検証します。
    /// </summary>
    [Fact]
    public void BuildShortcutDisplayMap_DefaultAndNull_MapsAllCaptureModes()
    {
        IReadOnlyDictionary<CaptureMode, string> fromDefault =
            TrayMenuShortcutFormatter.BuildShortcutDisplayMap(HotkeySettings.CreateDefault());
        IReadOnlyDictionary<CaptureMode, string> fromNull =
            TrayMenuShortcutFormatter.BuildShortcutDisplayMap(null);

        Assert.Equal(6, fromDefault.Count);
        Assert.Equal("PrintScreen", fromDefault[CaptureMode.Region]);
        Assert.Equal("Alt+PrintScreen", fromDefault[CaptureMode.ActiveWindow]);
        Assert.Equal("Shift+PrintScreen", fromDefault[CaptureMode.FullScreen]);
        Assert.Equal("Ctrl+PrintScreen", fromDefault[CaptureMode.LastRegion]);
        Assert.Equal("Ctrl+Shift+PrintScreen", fromDefault[CaptureMode.DelayedCapture]);
        Assert.Equal("Ctrl+Alt+H", fromDefault[CaptureMode.OpenWorkspace]);

        Assert.Equal(fromDefault, fromNull);
    }

    /// <summary>
    /// 別名・大文字小文字混在・空白混入のホットキー表現が正規化されることを検証します。
    /// </summary>
    [Fact]
    public void BuildShortcutDisplayMap_NormalizesAliasesAndWhitespace()
    {
        var settings = new HotkeySettings
        {
            Region = " prtsc ",
            ActiveWindow = "shift+alt+f10",
            FullScreen = "control+shift+prtscn",
            LastRegion = "ctrl+d1",
            DelayedCapture = "win+ctrl+s",
            OpenWorkspace = "alt + control + h"
        };

        IReadOnlyDictionary<CaptureMode, string> map = TrayMenuShortcutFormatter.BuildShortcutDisplayMap(settings);

        Assert.Equal("PrintScreen", map[CaptureMode.Region]);
        Assert.Equal("Alt+Shift+F10", map[CaptureMode.ActiveWindow]);
        Assert.Equal("Ctrl+Shift+PrintScreen", map[CaptureMode.FullScreen]);
        Assert.Equal("Ctrl+1", map[CaptureMode.LastRegion]);
        Assert.Equal("Ctrl+Win+S", map[CaptureMode.DelayedCapture]);
        Assert.Equal("Ctrl+Alt+H", map[CaptureMode.OpenWorkspace]);
    }

    /// <summary>
    /// 空文字・null は空文字列、不正構文はトリム済み生文字列へフォールバックすることを検証します。
    /// </summary>
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(" Custom+UnknownKey ", "Custom+UnknownKey")]
    public void FormatShortcutDisplay_EmptyAndInvalidExpressions_BehaveAsExpected(string? raw, string expected)
    {
        Assert.Equal(expected, TrayMenuShortcutFormatter.FormatShortcutDisplay(raw));
    }

    /// <summary>
    /// 遅延キャプチャ親メニュー表示文字列がショートカット有無に応じて整形されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(null, "遅延キャプチャ")]
    [InlineData("", "遅延キャプチャ")]
    [InlineData("  ", "遅延キャプチャ")]
    [InlineData("Ctrl+Shift+PrintScreen", "遅延キャプチャ (Ctrl+Shift+PrintScreen)")]
    public void FormatDelayedMenuText_FormatsWithOrWithoutShortcut(string? shortcut, string expected)
    {
        Assert.Equal(expected, TrayMenuShortcutFormatter.FormatDelayedMenuText(shortcut));
    }
}
