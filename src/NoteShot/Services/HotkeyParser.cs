using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// ホットキー文字列（例: <c>Ctrl+Shift+PrintScreen</c>）と <see cref="HotkeyGesture"/> の相互変換を行います。
/// </summary>
public static class HotkeyParser
{
    private static readonly Dictionary<string, HotkeyModifiers> ModifierMap = CreateModifierMap();
    private static readonly Dictionary<string, int> KeyParseMap = CreateKeyParseMap();
    private static readonly Dictionary<int, string> KeyFormatMap = CreateKeyFormatMap();

    /// <summary>
    /// ホットキー表現文字列を解析し、<see cref="HotkeyGesture"/> へ変換します。
    /// </summary>
    /// <param name="expression">解析対象のホットキー文字列。</param>
    /// <param name="gesture">解析成功時に格納されるジェスチャー。</param>
    /// <returns>有効なホットキー表現として解析できた場合は <see langword="true"/>。</returns>
    public static bool TryParse(string? expression, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(expression))
        {
            return false;
        }

        string[] rawTokens = expression.Split('+');
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        int? virtualKey = null;

        foreach (string rawToken in rawTokens)
        {
            string token = rawToken.Trim();
            if (token.Length == 0)
            {
                return false;
            }

            if (ModifierMap.TryGetValue(token, out HotkeyModifiers modifier))
            {
                if ((modifiers & modifier) != 0)
                {
                    return false;
                }

                modifiers |= modifier;
                continue;
            }

            if (virtualKey.HasValue || !KeyParseMap.TryGetValue(token, out int parsedKey))
            {
                return false;
            }

            virtualKey = parsedKey;
        }

        if (!virtualKey.HasValue)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, virtualKey.Value);
        return true;
    }

    /// <summary>
    /// <see cref="HotkeyGesture"/> を正規化された文字列表現（<c>Ctrl+Alt+Shift+Win+Key</c> 順）へ変換します。
    /// </summary>
    /// <param name="gesture">変換対象のジェスチャー。</param>
    /// <returns>正規化済みホットキー文字列。</returns>
    public static string Format(HotkeyGesture gesture)
    {
        var parts = new List<string>(5);
        AppendModifierNames(gesture.Modifiers, parts);

        string keyName = KeyFormatMap.TryGetValue(gesture.VirtualKey, out string? knownName)
            ? knownName
            : $"0x{gesture.VirtualKey:X2}";
        parts.Add(keyName);

        return string.Join("+", parts);
    }

    private static void AppendModifierNames(HotkeyModifiers modifiers, List<string> parts)
    {
        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }
    }

    private static Dictionary<string, HotkeyModifiers> CreateModifierMap()
    {
        return new Dictionary<string, HotkeyModifiers>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ctrl"] = HotkeyModifiers.Control,
            ["Control"] = HotkeyModifiers.Control,
            ["Alt"] = HotkeyModifiers.Alt,
            ["Shift"] = HotkeyModifiers.Shift,
            ["Win"] = HotkeyModifiers.Win,
            ["Windows"] = HotkeyModifiers.Win,
            ["LWin"] = HotkeyModifiers.Win,
            ["RWin"] = HotkeyModifiers.Win
        };
    }

    private static Dictionary<string, int> CreateKeyParseMap()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<int, string> pair in CreateCanonicalKeyNames())
        {
            map[pair.Value] = pair.Key;
        }

        RegisterKeyAliases(map);
        return map;
    }

    private static Dictionary<int, string> CreateKeyFormatMap()
    {
        return CreateCanonicalKeyNames();
    }

    private static Dictionary<int, string> CreateCanonicalKeyNames()
    {
        var names = new Dictionary<int, string>
        {
            [VirtualKeyCodes.PrintScreen] = "PrintScreen",
            [VirtualKeyCodes.Insert] = "Insert",
            [VirtualKeyCodes.Delete] = "Delete",
            [VirtualKeyCodes.Home] = "Home",
            [VirtualKeyCodes.End] = "End",
            [VirtualKeyCodes.PageUp] = "PageUp",
            [VirtualKeyCodes.PageDown] = "PageDown",
            [VirtualKeyCodes.Pause] = "Pause",
            [VirtualKeyCodes.ScrollLock] = "ScrollLock",
            [VirtualKeyCodes.Space] = "Space",
            [VirtualKeyCodes.Tab] = "Tab",
            [VirtualKeyCodes.Enter] = "Enter",
            [VirtualKeyCodes.Escape] = "Escape",
            [VirtualKeyCodes.Backspace] = "Backspace",
            [VirtualKeyCodes.Up] = "Up",
            [VirtualKeyCodes.Down] = "Down",
            [VirtualKeyCodes.Left] = "Left",
            [VirtualKeyCodes.Right] = "Right"
        };

        for (int vk = VirtualKeyCodes.A; vk <= VirtualKeyCodes.Z; vk++)
        {
            names[vk] = ((char)vk).ToString();
        }

        for (int i = 0; i <= 9; i++)
        {
            names[VirtualKeyCodes.D0 + i] = i.ToString();
            names[VirtualKeyCodes.NumPad0 + i] = $"NumPad{i}";
        }

        for (int i = 1; i <= 24; i++)
        {
            names[VirtualKeyCodes.F1 + i - 1] = $"F{i}";
        }

        return names;
    }

    private static void RegisterKeyAliases(Dictionary<string, int> map)
    {
        map["PrtSc"] = VirtualKeyCodes.PrintScreen;
        map["PrtScr"] = VirtualKeyCodes.PrintScreen;
        map["PrtScn"] = VirtualKeyCodes.PrintScreen;
        map["Snapshot"] = VirtualKeyCodes.PrintScreen;
        map["PrintScr"] = VirtualKeyCodes.PrintScreen;
        map["Print"] = VirtualKeyCodes.PrintScreen;
        map["Ins"] = VirtualKeyCodes.Insert;
        map["Del"] = VirtualKeyCodes.Delete;
        map["PgUp"] = VirtualKeyCodes.PageUp;
        map["PgDn"] = VirtualKeyCodes.PageDown;
        map["Scroll"] = VirtualKeyCodes.ScrollLock;
        map["Return"] = VirtualKeyCodes.Enter;
        map["Esc"] = VirtualKeyCodes.Escape;
        map["Back"] = VirtualKeyCodes.Backspace;

        for (int i = 0; i <= 9; i++)
        {
            map[$"D{i}"] = VirtualKeyCodes.D0 + i;
        }
    }
}
