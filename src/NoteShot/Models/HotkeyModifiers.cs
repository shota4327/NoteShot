namespace NoteShot.Models;

/// <summary>
/// ホットキーで使用する修飾キーの組み合わせを表します（Win32 MOD_* 定数に対応）。
/// </summary>
[Flags]
public enum HotkeyModifiers
{
    /// <summary>修飾キーなし。</summary>
    None = 0,

    /// <summary>Alt キー（MOD_ALT）。</summary>
    Alt = 0x0001,

    /// <summary>Control キー（MOD_CONTROL）。</summary>
    Control = 0x0002,

    /// <summary>Shift キー（MOD_SHIFT）。</summary>
    Shift = 0x0004,

    /// <summary>Windows キー（MOD_WIN）。</summary>
    Win = 0x0008
}
