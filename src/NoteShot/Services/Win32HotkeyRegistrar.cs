using System.Runtime.InteropServices;
using System.Windows.Interop;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// Win32 <c>RegisterHotKey</c> / <c>UnregisterHotKey</c> 操作を抽象化するインターフェースです。
/// </summary>
public interface IHotkeyRegistrar : IDisposable
{
    /// <summary>
    /// 登録済みホットキーの <c>WM_HOTKEY</c> を受信した際に発生します。
    /// </summary>
    event EventHandler<int>? HotkeyPressed;

    /// <summary>
    /// 指定された ID とジェスチャーでグローバルホットキーを登録します。
    /// </summary>
    /// <param name="id">ホットキー識別 ID。</param>
    /// <param name="gesture">登録するホットキージェスチャー。</param>
    /// <param name="win32ErrorCode">失敗時の Win32 エラーコード。</param>
    /// <returns>登録に成功した場合は <see langword="true"/>。</returns>
    bool TryRegister(int id, HotkeyGesture gesture, out int win32ErrorCode);

    /// <summary>
    /// 指定された ID のグローバルホットキー登録を解除します。
    /// </summary>
    /// <param name="id">解除するホットキー識別 ID。</param>
    /// <returns>解除に成功した場合は <see langword="true"/>。</returns>
    bool Unregister(int id);
}

/// <summary>
/// メッセージ専用 <see cref="HwndSource"/>（<c>HWND_MESSAGE</c>）を用いて
/// Win32 <c>RegisterHotKey</c> / <c>UnregisterHotKey</c> を実行する実装です。
/// </summary>
public sealed class Win32HotkeyRegistrar : IHotkeyRegistrar
{
    private HwndSource? _hwndSource;
    private bool _disposed;

    /// <inheritdoc />
    public event EventHandler<int>? HotkeyPressed;

    /// <inheritdoc />
    public bool TryRegister(int id, HotkeyGesture gesture, out int win32ErrorCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        nint hwnd = EnsureMessageWindowHandle();
        uint modifiers = (uint)gesture.Modifiers | HotkeyNativeMethods.ModNoRepeat;
        bool registered = HotkeyNativeMethods.RegisterHotKey(hwnd, id, modifiers, (uint)gesture.VirtualKey);
        win32ErrorCode = registered ? 0 : Marshal.GetLastWin32Error();
        return registered;
    }

    /// <inheritdoc />
    public bool Unregister(int id)
    {
        if (_disposed || _hwndSource is null || _hwndSource.IsDisposed)
        {
            return false;
        }

        return HotkeyNativeMethods.UnregisterHotKey(_hwndSource.Handle, id);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }

        _disposed = true;
    }

    private nint EnsureMessageWindowHandle()
    {
        if (_hwndSource is { IsDisposed: false })
        {
            return _hwndSource.Handle;
        }

        // StartMinimizedToTray 時にも安定受信できるよう MainWindow 非依存のメッセージ専用ウィンドウを使う
        var parameters = new HwndSourceParameters("NoteShotHotkeySink")
        {
            ParentWindow = HotkeyNativeMethods.HwndMessage,
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };

        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
        return _hwndSource.Handle;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == HotkeyNativeMethods.WmHotkey)
        {
            int hotkeyId = unchecked((int)wParam.ToInt64());
            handled = true;
            HotkeyPressed?.Invoke(this, hotkeyId);
        }

        return nint.Zero;
    }
}
