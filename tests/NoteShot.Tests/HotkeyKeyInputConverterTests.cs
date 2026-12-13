using System.Windows.Input;
using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="HotkeyKeyInputConverter"/> の単体テストです。
/// </summary>
public sealed class HotkeyKeyInputConverterTests
{
    /// <summary>
    /// 修飾キー単体の押下が無視されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(Key.LeftCtrl, ModifierKeys.Control)]
    [InlineData(Key.RightAlt, ModifierKeys.Alt)]
    [InlineData(Key.LeftShift, ModifierKeys.Shift)]
    [InlineData(Key.LWin, ModifierKeys.Windows)]
    public void TryCreateGesture_ModifierOnlyKey_ReturnsFalse(Key key, ModifierKeys modifiers)
    {
        bool converted = HotkeyKeyInputConverter.TryCreateGesture(
            key,
            Key.None,
            modifiers,
            out _);

        Assert.False(converted);
    }

    /// <summary>
    /// PrintScreen および Alt+PrintScreen（Key.System 経由）が正しく変換されることを検証します。
    /// </summary>
    [Fact]
    public void TryCreateGesture_PrintScreenAndAltPrintScreen_ConvertsCorrectly()
    {
        bool singleResult = HotkeyKeyInputConverter.TryCreateGesture(
            Key.Snapshot,
            Key.None,
            ModifierKeys.None,
            out HotkeyGesture singleGesture);

        Assert.True(singleResult);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen), singleGesture);
        Assert.Equal("PrintScreen", singleGesture.ToString());

        bool altResult = HotkeyKeyInputConverter.TryCreateGesture(
            Key.System,
            Key.Snapshot,
            ModifierKeys.Alt,
            out HotkeyGesture altGesture);

        Assert.True(altResult);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen), altGesture);
        Assert.Equal("Alt+PrintScreen", altGesture.ToString());
    }

    /// <summary>
    /// 修飾キーと文字キー・Win キーの組み合わせが正規化文字列へ変換されることを検証します。
    /// </summary>
    [Fact]
    public void TryCreateGesture_CtrlAltHAndWinShiftS_ConvertsCorrectly()
    {
        bool workspaceResult = HotkeyKeyInputConverter.TryCreateGesture(
            Key.H,
            Key.None,
            ModifierKeys.Control | ModifierKeys.Alt,
            out HotkeyGesture workspaceGesture);

        Assert.True(workspaceResult);
        Assert.Equal("Ctrl+Alt+H", workspaceGesture.ToString());

        bool winResult = HotkeyKeyInputConverter.TryCreateGesture(
            Key.S,
            Key.None,
            ModifierKeys.Shift,
            out HotkeyGesture winGesture,
            isWindowsKeyDown: true);

        Assert.True(winResult);
        Assert.Equal("Shift+Win+S", winGesture.ToString());
    }
}
