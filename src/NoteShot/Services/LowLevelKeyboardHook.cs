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
/// <remarks>
/// UI スレッド上の同期処理による低レベルフックタイムアウト（OS によるサイレント解除）を防ぐため、
/// 専用のバックグラウンドメッセージループスレッド上でフックを登録・運用します。
/// </remarks>
public sealed class LowLevelKeyboardHook : IKeyboardHook
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly object _lifecycleLock = new();
    private readonly HotkeyHookMatcher _matcher = new();
    private readonly HotkeyNativeMethods.LowLevelKeyboardProc _hookProc;
    private readonly Dispatcher? _dispatcher;
    private readonly Func<int, short> _getAsyncKeyState;
    private volatile SafeHookHandle? _hookHandle;
    private volatile Thread? _hookThread;
    private volatile uint _hookNativeThreadId;
    private volatile int _hookManagedThreadId;
    private bool _disposed;

    /// <summary>
    /// <see cref="LowLevelKeyboardHook"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="dispatcher">イベント発火先ディスパッチャ（省略時は現在の WPF アプリケーションディスパッチャ）。</param>
    /// <param name="getAsyncKeyState">仮想キー状態取得デリゲート（テスト時の差し替え用、省略時は Win32 <c>GetAsyncKeyState</c>）。</param>
    public LowLevelKeyboardHook(Dispatcher? dispatcher = null, Func<int, short>? getAsyncKeyState = null)
    {
        // コールバックデリゲートをインスタンスフィールドに保持して GC 回収を防止する
        _hookProc = HookCallback;
        _dispatcher = dispatcher ?? System.Windows.Application.Current?.Dispatcher;
        _getAsyncKeyState = getAsyncKeyState ?? HotkeyNativeMethods.GetAsyncKeyState;
    }

    /// <inheritdoc />
    public bool IsInstalled => _hookHandle is { IsInvalid: false, IsClosed: false } && _hookThread is { IsAlive: true };

    /// <summary>
    /// フック専用バックグラウンドスレッドのマネージドスレッド ID を取得します（未稼働時は <see langword="null"/>）。
    /// </summary>
    public int? HookManagedThreadId
    {
        get
        {
            int id = _hookManagedThreadId;
            return id > 0 ? id : null;
        }
    }

    /// <summary>
    /// 現在フックが監視対象としているホットキーバインド件数を取得します。
    /// </summary>
    public int ActiveBindingCount => _matcher.BindingCount;

    /// <inheritdoc />
    public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyTriggered;

    /// <inheritdoc />
    public bool TryUpdateBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings, out int win32ErrorCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(bindings);

        lock (_lifecycleLock)
        {
            win32ErrorCode = 0;
            if (bindings.Count == 0)
            {
                UninstallCore();
                return true;
            }

            _matcher.SetBindings(bindings);
            if (IsInstalled)
            {
                return true;
            }

            return StartHookThread(out win32ErrorCode);
        }
    }

    /// <inheritdoc />
    public void Uninstall()
    {
        lock (_lifecycleLock)
        {
            UninstallCore();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return;
            }

            UninstallCore();
            _disposed = true;
        }
    }

    private bool StartHookThread(out int win32ErrorCode)
    {
        // SetBindings で設定済みのバインドを保持したまま既存スレッドのみ停止する
        StopHookThread();

        var startup = new HookStartupState();
        var thread = new Thread(() => RunHookThreadLoop(startup))
        {
            Name = "NoteShot.LowLevelKeyboardHook",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        };

        _hookThread = thread;
        thread.Start();

        if (!startup.Signal.Wait(StartupTimeout))
        {
            win32ErrorCode = 0;
            _matcher.Clear();
            StopHookThread();
            startup.Signal.Dispose();
            return false;
        }

        win32ErrorCode = startup.ErrorCode;
        bool succeeded = startup.Succeeded;
        startup.Signal.Dispose();

        if (!succeeded)
        {
            _matcher.Clear();
            _hookThread = null;
        }

        return succeeded;
    }

    private void RunHookThreadLoop(HookStartupState startup)
    {
        // GetMessage ループ開始前にメッセージキューを確実に初期化する
        HotkeyNativeMethods.PeekMessageW(out _, nint.Zero, 0, 0, HotkeyNativeMethods.PmNoRemove);
        uint nativeThreadId = HotkeyNativeMethods.GetCurrentThreadId();
        nint moduleHandle = HotkeyNativeMethods.GetModuleHandle(null);

        SafeHookHandle handle = HotkeyNativeMethods.SetWindowsHookEx(
            HotkeyNativeMethods.WhKeyboardLl,
            _hookProc,
            moduleHandle,
            0);

        if (handle.IsInvalid)
        {
            startup.ErrorCode = Marshal.GetLastWin32Error();
            startup.Succeeded = false;
            handle.Dispose();
            startup.Signal.Set();
            return;
        }

        _hookHandle = handle;
        _hookNativeThreadId = nativeThreadId;
        _hookManagedThreadId = Environment.CurrentManagedThreadId;
        startup.Succeeded = true;
        startup.Signal.Set();

        try
        {
            while (HotkeyNativeMethods.GetMessageW(out HotkeyNativeMethods.NativeMsg msg, nint.Zero, 0, 0) > 0)
            {
                HotkeyNativeMethods.TranslateMessage(ref msg);
                HotkeyNativeMethods.DispatchMessageW(ref msg);
            }
        }
        finally
        {
            _hookNativeThreadId = 0;
            _hookManagedThreadId = 0;
            _hookHandle = null;
            _hookThread = null;
            handle.Dispose();
        }
    }

    private void UninstallCore()
    {
        _matcher.Clear();
        StopHookThread();
    }

    private void StopHookThread()
    {
        uint nativeThreadId = _hookNativeThreadId;
        Thread? thread = _hookThread;
        int managedThreadId = _hookManagedThreadId;

        if (nativeThreadId != 0)
        {
            HotkeyNativeMethods.PostThreadMessageW(nativeThreadId, HotkeyNativeMethods.WmQuit, nint.Zero, nint.Zero);
        }

        if (thread is not null && thread.IsAlive && Environment.CurrentManagedThreadId != managedThreadId)
        {
            thread.Join(ShutdownTimeout);
        }

        _hookNativeThreadId = 0;
        _hookManagedThreadId = 0;
        _hookHandle = null;
        _hookThread = null;
    }

    private sealed class HookStartupState
    {
        public ManualResetEventSlim Signal { get; } = new(false);
        public bool Succeeded { get; set; }
        public int ErrorCode { get; set; }
    }

    private nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && lParam != nint.Zero)
        {
            HotkeyNativeMethods.KbdLlHookStruct hookData =
                Marshal.PtrToStructure<HotkeyNativeMethods.KbdLlHookStruct>(lParam);

            if (ProcessHookKeyEvent((int)wParam, (int)hookData.VkCode, hookData.Flags))
            {
                return new nint(1);
            }
        }

        return HotkeyNativeMethods.CallNextHookEx(nint.Zero, nCode, wParam, lParam);
    }

    /// <summary>
    /// フックで受信した単一キーイベントを評価し、必要時にホットキーを発火して消費可否を返します。
    /// </summary>
    /// <param name="message">ウィンドウメッセージ（<c>WM_KEYDOWN</c> 等）。</param>
    /// <param name="virtualKey">イベント対象の仮想キーコード。</param>
    /// <param name="flags"><c>KBDLLHOOKSTRUCT.Flags</c> の値。</param>
    /// <returns>OS や他アプリへ伝播させずイベントを消費する場合は <see langword="true"/>。</returns>
    internal bool ProcessHookKeyEvent(int message, int virtualKey, uint flags)
    {
        // 監視対象外の通常キー入力では修飾キー問い合わせ（最大 11 回の P/Invoke）を行わず即通過させる
        if (!_matcher.IsMonitoredVirtualKey(virtualKey))
        {
            return false;
        }

        // KeyUp 判定は仮想キーコードのみで完結するため、押下メッセージ時のみ修飾キーを取得する
        HotkeyModifiers modifiers = message is HotkeyNativeMethods.WmKeyDown or HotkeyNativeMethods.WmSysKeyDown
            ? GetCurrentModifiers(flags)
            : HotkeyModifiers.None;

        HotkeyHookMatchResult result = _matcher.ProcessKeyEvent(message, virtualKey, modifiers);

        if (result is { TriggeredMode: { } mode, TriggeredGesture: { } gesture })
        {
            DispatchHotkeyTriggered(mode, gesture);
        }

        return result.ShouldSwallow;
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

    private HotkeyModifiers GetCurrentModifiers(uint flags)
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

    private bool IsKeyPressed(int virtualKey)
    {
        return (_getAsyncKeyState(virtualKey) & 0x8000) != 0;
    }
}
