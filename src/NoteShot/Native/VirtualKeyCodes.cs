namespace NoteShot.Native;

/// <summary>
/// Win32 API で使用される仮想キーコード定数を定義します。
/// </summary>
public static class VirtualKeyCodes
{
    /// <summary>Backspace キー。</summary>
    public const int Backspace = 0x08;

    /// <summary>Tab キー。</summary>
    public const int Tab = 0x09;

    /// <summary>Enter キー。</summary>
    public const int Enter = 0x0D;

    /// <summary>Shift キー（左右共通）。</summary>
    public const int Shift = 0x10;

    /// <summary>Control キー（左右共通）。</summary>
    public const int Control = 0x11;

    /// <summary>Alt（Menu）キー（左右共通）。</summary>
    public const int Menu = 0x12;

    /// <summary>Pause キー。</summary>
    public const int Pause = 0x13;

    /// <summary>Escape キー。</summary>
    public const int Escape = 0x1B;

    /// <summary>Space キー。</summary>
    public const int Space = 0x20;

    /// <summary>PageUp キー。</summary>
    public const int PageUp = 0x21;

    /// <summary>PageDown キー。</summary>
    public const int PageDown = 0x22;

    /// <summary>End キー。</summary>
    public const int End = 0x23;

    /// <summary>Home キー。</summary>
    public const int Home = 0x24;

    /// <summary>Left 矢印キー。</summary>
    public const int Left = 0x25;

    /// <summary>Up 矢印キー。</summary>
    public const int Up = 0x26;

    /// <summary>Right 矢印キー。</summary>
    public const int Right = 0x27;

    /// <summary>Down 矢印キー。</summary>
    public const int Down = 0x28;

    /// <summary>PrintScreen（VK_SNAPSHOT）キー。</summary>
    public const int PrintScreen = 0x2C;

    /// <summary>Insert キー。</summary>
    public const int Insert = 0x2D;

    /// <summary>Delete キー。</summary>
    public const int Delete = 0x2E;

    /// <summary>数字キー 0。</summary>
    public const int D0 = 0x30;

    /// <summary>数字キー 9。</summary>
    public const int D9 = 0x39;

    /// <summary>アルファベットキー A。</summary>
    public const int A = 0x41;

    /// <summary>アルファベットキー Z。</summary>
    public const int Z = 0x5A;

    /// <summary>左 Windows キー。</summary>
    public const int LWin = 0x5B;

    /// <summary>右 Windows キー。</summary>
    public const int RWin = 0x5C;

    /// <summary>テンキー 0。</summary>
    public const int NumPad0 = 0x60;

    /// <summary>テンキー 9。</summary>
    public const int NumPad9 = 0x69;

    /// <summary>ファンクションキー F1。</summary>
    public const int F1 = 0x70;

    /// <summary>ファンクションキー F24。</summary>
    public const int F24 = 0x87;

    /// <summary>ScrollLock キー。</summary>
    public const int ScrollLock = 0x91;

    /// <summary>左 Shift キー。</summary>
    public const int LShift = 0xA0;

    /// <summary>右 Shift キー。</summary>
    public const int RShift = 0xA1;

    /// <summary>左 Control キー。</summary>
    public const int LControl = 0xA2;

    /// <summary>右 Control キー。</summary>
    public const int RControl = 0xA3;

    /// <summary>左 Alt キー。</summary>
    public const int LMenu = 0xA4;

    /// <summary>右 Alt キー。</summary>
    public const int RMenu = 0xA5;
}
