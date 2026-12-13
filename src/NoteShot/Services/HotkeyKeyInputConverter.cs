using System.Windows.Input;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// WPF のキー入力（<see cref="Key"/> と <see cref="ModifierKeys"/>）を <see cref="HotkeyGesture"/> へ変換する純粋ロジッククラスです。
/// </summary>
public static class HotkeyKeyInputConverter
{
    /// <summary>
    /// WPF のキーイベント情報から有効な <see cref="HotkeyGesture"/> を生成します。
    /// 修飾キー単体の押下や未対応キーの場合は <see langword="false"/> を返します。
    /// </summary>
    /// <param name="key">押下された <see cref="Key"/>。</param>
    /// <param name="systemKey"><see cref="Key.System"/> 時の実キー。</param>
    /// <param name="modifiers">現在押下されている修飾キー。</param>
    /// <param name="gesture">変換成功時に格納されるジェスチャー。</param>
    /// <param name="isWindowsKeyDown">Windows キーが押下されているかどうか。</param>
    /// <returns>有効なホットキージェスチャーに変換できた場合は <see langword="true"/>。</returns>
    public static bool TryCreateGesture(
        Key key,
        Key systemKey,
        ModifierKeys modifiers,
        out HotkeyGesture gesture,
        bool isWindowsKeyDown = false)
    {
        gesture = default;

        Key actualKey = key == Key.System ? systemKey : key;
        if (IsIgnoredOrModifierOnlyKey(actualKey))
        {
            return false;
        }

        int virtualKey = KeyInterop.VirtualKeyFromKey(actualKey);
        if (virtualKey <= 0)
        {
            return false;
        }

        HotkeyModifiers convertedModifiers = ConvertModifiers(modifiers, isWindowsKeyDown);
        var candidate = new HotkeyGesture(convertedModifiers, virtualKey);
        string formatted = HotkeyParser.Format(candidate);

        if (formatted.EndsWith($"0x{virtualKey:X2}", StringComparison.OrdinalIgnoreCase)
            || !HotkeyParser.TryParse(formatted, out _))
        {
            return false;
        }

        gesture = candidate;
        return true;
    }

    private static bool IsIgnoredOrModifierOnlyKey(Key key)
    {
        return key is Key.None
            or Key.LeftCtrl
            or Key.RightCtrl
            or Key.LeftAlt
            or Key.RightAlt
            or Key.LeftShift
            or Key.RightShift
            or Key.LWin
            or Key.RWin
            or Key.System
            or Key.DeadCharProcessed
            or Key.ImeProcessed
            or Key.NoName
            or Key.Cancel;
    }

    private static HotkeyModifiers ConvertModifiers(ModifierKeys modifiers, bool isWindowsKeyDown)
    {
        HotkeyModifiers result = HotkeyModifiers.None;

        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            result |= HotkeyModifiers.Control;
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            result |= HotkeyModifiers.Alt;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            result |= HotkeyModifiers.Shift;
        }

        if (modifiers.HasFlag(ModifierKeys.Windows) || isWindowsKeyDown)
        {
            result |= HotkeyModifiers.Win;
        }

        return result;
    }
}
