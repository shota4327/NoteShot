using Microsoft.Win32.SafeHandles;

namespace NoteShot.Native;

/// <summary>
/// Win32 フックハンドル（HHOOK）を安全に保持・解放する <see cref="SafeHandle"/> ラッパーです。
/// </summary>
internal sealed class SafeHookHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>
    /// <see cref="SafeHookHandle"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public SafeHookHandle()
        : base(ownsHandle: true)
    {
    }

    /// <summary>
    /// 保持しているフックハンドルを <see cref="HotkeyNativeMethods.UnhookWindowsHookEx"/> で解放します。
    /// </summary>
    /// <returns>解放に成功した場合は <see langword="true"/>。</returns>
    protected override bool ReleaseHandle()
    {
        return HotkeyNativeMethods.UnhookWindowsHookEx(handle);
    }
}
