using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="HotkeyParser"/> の単体テストです。
/// </summary>
public sealed class HotkeyParserTests
{
    /// <summary>
    /// 既定 5 種類のホットキー文字列が正しくパースされ、同一文字列表現へフォーマットされることを検証します。
    /// </summary>
    [Theory]
    [InlineData(HotkeySettings.DefaultRegion, HotkeyModifiers.None, VirtualKeyCodes.PrintScreen)]
    [InlineData(HotkeySettings.DefaultActiveWindow, HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen)]
    [InlineData(HotkeySettings.DefaultFullScreen, HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen)]
    [InlineData(HotkeySettings.DefaultLastRegion, HotkeyModifiers.Control, VirtualKeyCodes.PrintScreen)]
    [InlineData(HotkeySettings.DefaultDelayedCapture, HotkeyModifiers.Control | HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen)]
    public void TryParse_DefaultHotkeys_ReturnsExpectedGestureAndRoundTrips(
        string expression,
        HotkeyModifiers expectedModifiers,
        int expectedVirtualKey)
    {
        bool parsed = HotkeyParser.TryParse(expression, out HotkeyGesture gesture);

        Assert.True(parsed);
        Assert.Equal(expectedModifiers, gesture.Modifiers);
        Assert.Equal(expectedVirtualKey, gesture.VirtualKey);
        Assert.True(gesture.IsPrintScreen);
        Assert.Equal(expression, gesture.ToString());
    }

    /// <summary>
    /// エイリアス・大文字小文字・前後空白・修飾キー順序の揺れが正規化されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("  shift + alt + control + prtsc ", "Ctrl+Alt+Shift+PrintScreen", HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen)]
    [InlineData("windows+snapshot", "Win+PrintScreen", HotkeyModifiers.Win, VirtualKeyCodes.PrintScreen)]
    [InlineData("CTRL+ALT+d1", "Ctrl+Alt+1", HotkeyModifiers.Control | HotkeyModifiers.Alt, VirtualKeyCodes.D0 + 1)]
    [InlineData("alt+del", "Alt+Delete", HotkeyModifiers.Alt, VirtualKeyCodes.Delete)]
    [InlineData("ctrl+esc", "Ctrl+Escape", HotkeyModifiers.Control, VirtualKeyCodes.Escape)]
    [InlineData("shift+pgup", "Shift+PageUp", HotkeyModifiers.Shift, VirtualKeyCodes.PageUp)]
    [InlineData("ctrl+f12", "Ctrl+F12", HotkeyModifiers.Control, VirtualKeyCodes.F1 + 11)]
    public void TryParse_AliasesAndUnorderedModifiers_NormalizesFormattedOutput(
        string input,
        string expectedFormatted,
        HotkeyModifiers expectedModifiers,
        int expectedVirtualKey)
    {
        bool parsed = HotkeyParser.TryParse(input, out HotkeyGesture gesture);

        Assert.True(parsed);
        Assert.Equal(expectedModifiers, gesture.Modifiers);
        Assert.Equal(expectedVirtualKey, gesture.VirtualKey);
        Assert.Equal(expectedFormatted, HotkeyParser.Format(gesture));
    }

    /// <summary>
    /// 空文字、修飾のみ、重複修飾、複数キー、未知キーなどの不正構文を拒否することを検証します。
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+")]
    [InlineData("+PrintScreen")]
    [InlineData("Ctrl++A")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+Ctrl+A")]
    [InlineData("Control+Ctrl+PrintScreen")]
    [InlineData("A+B")]
    [InlineData("Ctrl+UnknownKey")]
    public void TryParse_InvalidExpressions_ReturnsFalse(string? invalidExpression)
    {
        bool parsed = HotkeyParser.TryParse(invalidExpression, out HotkeyGesture gesture);

        Assert.False(parsed);
        Assert.Equal(default, gesture);
    }

    /// <summary>
    /// PrintScreen 以外のキーで <see cref="HotkeyGesture.IsPrintScreen"/> が <see langword="false"/> になることを検証します。
    /// </summary>
    [Fact]
    public void IsPrintScreen_WhenNonPrintScreenKey_ReturnsFalse()
    {
        bool parsed = HotkeyParser.TryParse("Ctrl+Alt+R", out HotkeyGesture gesture);

        Assert.True(parsed);
        Assert.False(gesture.IsPrintScreen);
    }
}
