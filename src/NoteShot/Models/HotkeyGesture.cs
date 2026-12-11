using NoteShot.Native;
using NoteShot.Services;

namespace NoteShot.Models;

/// <summary>
/// 修飾キーと仮想キーコードの組み合わせを表す不変値オブジェクトです。
/// </summary>
/// <param name="Modifiers">組み合わせる修飾キー。</param>
/// <param name="VirtualKey">Win32 仮想キーコード。</param>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    /// <summary>
    /// 主キーが PrintScreen（<see cref="VirtualKeyCodes.PrintScreen"/>）かどうかを取得します。
    /// </summary>
    public bool IsPrintScreen => VirtualKey == VirtualKeyCodes.PrintScreen;

    /// <summary>
    /// 正規化されたホットキー文字列表現（例: <c>Ctrl+Shift+PrintScreen</c>）を返します。
    /// </summary>
    /// <returns>正規化済みホットキー文字列。</returns>
    public override string ToString() => HotkeyParser.Format(this);
}
