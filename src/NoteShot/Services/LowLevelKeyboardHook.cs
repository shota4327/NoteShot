using System.Runtime.InteropServices;
using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// 低レベルキーボードフックの操作を抽象化するインターフェースです。
/// </summary>
public interface IKeyboardHook : IDisposable
{
    /// <summary>
    /// フックが現在インストールされているかを取得します。
    /// </summary>
    bool IsInstalled { get; }

    /// <summary>
    /// フック対象ホットキーが捕捉された際に発生します。
    /// </summary>
    event EventHandler<HotkeyTriggeredEventArgs>? HotkeyTriggered;

    /// <summary>
    /// フック対象のホットキー一覧を更新し、必要に応じてフックをインストールまたは解除します。
    /// </summary>
    /// <param name="bindings">フックで捕捉するモード別ジェスチャーマップ。</param>
    /// <param name="win32ErrorCode">失敗時の Win32 エラーコード。</param>
    /// <returns>更新（インストールまたは不要時の解除）に成功した場合は <see langword="true"/>。</returns>
    bool TryUpdateBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings, out int win32ErrorCode);

    /// <summary>
    /// 低レベルキーボードフックをアンインストールします。
    /// </summary>
    void Uninstall();
}

/// <summary>
/// Win32 <c>WH_KEYBOARD_LL</c> を用いて Windows 11 等の <c>PrintScreen</c> 競合を回避するフック実装です。
/// </summary>
public sealed class LowLevelKeyboardHook : IKeyboardHook
{
    private readonly HotkeyHookMatcher _matcher = new();
    private readonly HotkeyNativeMethods.LowLevelKeyboardProc _hookProc;
    private readonly Dispatcher? _dispatcher;
    private SafeHookHandle? _hookHandle;
    private bool _disposed;

    /// <summary>
    /// <see cref="LowLevelKeyboardHook"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="dispatcher">イベント発火先ディスパッチャ（省略時は現在の WPF アプリケーションディスパッチャ）。</param>
    public LowLevelKeyboardHook(Dispatcher? dispatcher = null)
    {
        // コールバックデリゲートをインスタンスフィールドに保持して GC 回収を防止する
        _hookProc = HookCallback;
        _dispatcher = dispatcher ?? System.Windows.Application.Current?.Dispatcher;
    }

    /// <inheritdoc />
    public bool IsInstalled => _hookHandle is { IsInvalid: false, IsClosed: false };

    /// <inheritdoc />
    public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyTriggered;

    /// <inheritdoc />
    public bool TryUpdateBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings, out int win32ErrorCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(bindings);

        win32ErrorCode = 0;
        if (bindings.Count == 0)
        {
            Uninstall();
            return true;
        }

        _matcher.SetBindings(bindings);
        if (IsInstalled)
        {
            return true;
        }

        nint moduleHandle = HotkeyNativeMethods.GetModuleHandle(null);
        SafeHookHandle handle = HotkeyNativeMethods.SetWindowsHookEx(
            HotkeyNativeMethods.WhKeyboardLl,
            _hookProc,
            moduleHandle,
            0);

        if (handle.IsInvalid)
        {
            win32ErrorCode = Marshal.GetLastWin32Error();
            handle.Dispose();
            _matcher.Clear();
            return false;
        }

        _hookHandle = handle;
        return true;
    }

    /// <inheritdoc />
    public void Uninstall()
    {
        _matcher.Clear();
        _hookHandle?.Dispose();
        _hookHandle = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Uninstall();
        _disposed = true;
    }

    private nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && lParam != nint.Zero)
        {
            HotkeyNativeMethods.KbdLlHookStruct hookData =
                Marshal.PtrToStructure<HotkeyNativeMethods.KbdLlHookStruct>(lParam);

            HotkeyModifiers modifiers = GetCurrentModifiers(hookData.Flags);
            HotkeyHookMatchResult result = _matcher.ProcessKeyEvent(
                (int)wParam,
                (int)hookData.VkCode,
                modifiers);

            if (result is { TriggeredMode: { } mode, TriggeredGesture: { } gesture })
            {
                DispatchHotkeyTriggered(mode, gesture);
            }

            if (result.ShouldSwallow)
            {
                return new nint(1);
            }
        }

        return HotkeyNativeMethods.CallNextHookEx(nint.Zero, nCode, wParam, lParam);
    }

    private void DispatchHotkeyTriggered(CaptureMode mode, HotkeyGesture gesture)
    {
        var args = new HotkeyTriggeredEventArgs(mode, gesture, viaLowLevelHook: true);
        if (_dispatcher is not null)
        {
            // フックコールバックのタイムアウトによる OS 強制解除を防ぐため非同期で通知する
            _dispatcher.BeginInvoke(() => HotkeyTriggered?.Invoke(this, args));
            return;
        }

        HotkeyTriggered?.Invoke(this, args);
    }

    private static HotkeyModifiers GetCurrentModifiers(uint flags)
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;

        if ((flags & HotkeyNativeMethods.LlkhfAltDown) != 0
            || IsKeyPressed(VirtualKeyCodes.Menu)
            || IsKeyPressed(VirtualKeyCodes.LMenu)
            || IsKeyPressed(VirtualKeyCodes.RMenu))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (IsKeyPressed(VirtualKeyCodes.Control)
            || IsKeyPressed(VirtualKeyCodes.LControl)
            || IsKeyPressed(VirtualKeyCodes.RControl))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (IsKeyPressed(VirtualKeyCodes.Shift)
            || IsKeyPressed(VirtualKeyCodes.LShift)
            || IsKeyPressed(VirtualKeyCodes.RShift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (IsKeyPressed(VirtualKeyCodes.LWin) || IsKeyPressed(VirtualKeyCodes.RWin))
        {
            modifiers |= HotkeyModifiers.Win;
        }

        return modifiers;
    }

    private static bool IsKeyPressed(int virtualKey)
    {
        return (HotkeyNativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
    }
}
