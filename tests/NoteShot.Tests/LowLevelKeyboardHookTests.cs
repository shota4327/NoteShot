using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="LowLevelKeyboardHook"/> の専用メッセージループスレッド運用およびライフサイクルに関する単体テストです。
/// </summary>
public sealed class LowLevelKeyboardHookTests
{
    private static Dictionary<CaptureMode, HotkeyGesture> CreateSampleBindings()
    {
        return new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = new(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen)
        };
    }

    /// <summary>
    /// 登録時に呼び出し元とは別の専用バックグラウンドスレッド上でフックがインストールされることを検証します。
    /// </summary>
    [Fact]
    public void TryUpdateBindings_InstallsOnDedicatedBackgroundThread()
    {
        using var hook = new LowLevelKeyboardHook();

        bool updated = hook.TryUpdateBindings(CreateSampleBindings(), out int errorCode);

        Assert.True(updated);
        Assert.Equal(0, errorCode);
        Assert.True(hook.IsInstalled);
        Assert.Equal(1, hook.ActiveBindingCount);
        Assert.NotNull(hook.HookManagedThreadId);
        Assert.NotEqual(Environment.CurrentManagedThreadId, hook.HookManagedThreadId);
    }

    /// <summary>
    /// 稼働中にバインドを再更新した際、同一の専用スレッドを維持したまま更新できることを検証します。
    /// </summary>
    [Fact]
    public void TryUpdateBindings_WhenAlreadyInstalled_ReusesDedicatedThread()
    {
        using var hook = new LowLevelKeyboardHook();
        Assert.True(hook.TryUpdateBindings(CreateSampleBindings(), out _));
        int? initialThreadId = hook.HookManagedThreadId;

        var updatedBindings = new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = new(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen),
            [CaptureMode.ActiveWindow] = new(HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen)
        };

        bool updated = hook.TryUpdateBindings(updatedBindings, out int errorCode);

        Assert.True(updated);
        Assert.Equal(0, errorCode);
        Assert.True(hook.IsInstalled);
        Assert.Equal(2, hook.ActiveBindingCount);
        Assert.Equal(initialThreadId, hook.HookManagedThreadId);
    }

    /// <summary>
    /// アンインストール後にスレッド状態がクリアされ、再度インストールできることを検証します。
    /// </summary>
    [Fact]
    public void Uninstall_AndReinstall_CleansUpThreadAndAllowsRestart()
    {
        using var hook = new LowLevelKeyboardHook();
        Assert.True(hook.TryUpdateBindings(CreateSampleBindings(), out _));

        hook.Uninstall();

        Assert.False(hook.IsInstalled);
        Assert.Equal(0, hook.ActiveBindingCount);
        Assert.Null(hook.HookManagedThreadId);

        bool reinstalled = hook.TryUpdateBindings(CreateSampleBindings(), out int errorCode);

        Assert.True(reinstalled);
        Assert.Equal(0, errorCode);
        Assert.True(hook.IsInstalled);
        Assert.Equal(1, hook.ActiveBindingCount);
        Assert.NotNull(hook.HookManagedThreadId);
    }

    /// <summary>
    /// 空バインドで自動解除され、二重 Dispose も安全かつ破棄後は例外となることを検証します。
    /// </summary>
    [Fact]
    public void TryUpdateBindings_WithEmptyBindingsAndDispose_UninstallsIdempotently()
    {
        var hook = new LowLevelKeyboardHook();
        Assert.True(hook.TryUpdateBindings(CreateSampleBindings(), out _));

        bool cleared = hook.TryUpdateBindings(new Dictionary<CaptureMode, HotkeyGesture>(), out int errorCode);

        Assert.True(cleared);
        Assert.Equal(0, errorCode);
        Assert.False(hook.IsInstalled);
        Assert.Equal(0, hook.ActiveBindingCount);
        Assert.Null(hook.HookManagedThreadId);

        Assert.True(hook.TryUpdateBindings(CreateSampleBindings(), out _));
        Assert.Equal(1, hook.ActiveBindingCount);
        hook.Dispose();
        hook.Dispose();

        Assert.False(hook.IsInstalled);
        Assert.Equal(0, hook.ActiveBindingCount);
        Assert.Null(hook.HookManagedThreadId);
        Assert.Throws<ObjectDisposedException>(() => hook.TryUpdateBindings(CreateSampleBindings(), out _));
    }

    /// <summary>
    /// 監視対象外のキー入力では修飾キー状態取得（GetAsyncKeyState）を一切呼ばずに通過させることを検証します。
    /// </summary>
    [Theory]
    [InlineData(HotkeyNativeMethods.WmKeyDown, VirtualKeyCodes.A, 0u)]
    [InlineData(HotkeyNativeMethods.WmKeyUp, VirtualKeyCodes.A, 0u)]
    [InlineData(HotkeyNativeMethods.WmSysKeyDown, VirtualKeyCodes.LMenu, HotkeyNativeMethods.LlkhfAltDown)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, VirtualKeyCodes.LControl, 0u)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, VirtualKeyCodes.LShift, 0u)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, VirtualKeyCodes.LWin, 0u)]
    public void ProcessHookKeyEvent_UnmonitoredKey_DoesNotQueryAsyncKeyState(
        int message,
        int virtualKey,
        uint flags)
    {
        int asyncKeyStateCallCount = 0;
        using var hook = new LowLevelKeyboardHook(getAsyncKeyState: _ =>
        {
            asyncKeyStateCallCount++;
            return unchecked((short)0x8000);
        });
        Assert.True(hook.TryUpdateBindings(CreateSampleBindings(), out _));

        HotkeyTriggeredEventArgs? triggered = null;
        hook.HotkeyTriggered += (_, args) => triggered = args;

        bool swallowed = hook.ProcessHookKeyEvent(message, virtualKey, flags);

        Assert.False(swallowed);
        Assert.Null(triggered);
        Assert.Equal(0, asyncKeyStateCallCount);
    }

    /// <summary>
    /// PrintScreen 単体および修飾キー付きホットキーの捕捉とキーリピート抑止・KeyUp 時の問い合わせ省略を検証します。
    /// </summary>
    [Theory]
    [InlineData(HotkeyNativeMethods.WmKeyDown, HotkeyNativeMethods.WmKeyUp, 0u, HotkeyModifiers.None, CaptureMode.Region)]
    [InlineData(HotkeyNativeMethods.WmSysKeyDown, HotkeyNativeMethods.WmSysKeyUp, HotkeyNativeMethods.LlkhfAltDown, HotkeyModifiers.Alt, CaptureMode.ActiveWindow)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, HotkeyNativeMethods.WmKeyUp, 0u, HotkeyModifiers.Shift, CaptureMode.FullScreen)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, HotkeyNativeMethods.WmKeyUp, 0u, HotkeyModifiers.Control, CaptureMode.LastRegion)]
    [InlineData(HotkeyNativeMethods.WmKeyDown, HotkeyNativeMethods.WmKeyUp, 0u, HotkeyModifiers.Control | HotkeyModifiers.Shift, CaptureMode.DelayedCapture)]
    public void ProcessHookKeyEvent_MonitoredPrintScreenWithModifiers_CapturesRepeatAndKeyUpCorrectly(
        int downMessage,
        int upMessage,
        uint flags,
        HotkeyModifiers expectedModifiers,
        CaptureMode expectedMode)
    {
        int asyncKeyStateCallCount = 0;
        short StubGetAsyncKeyState(int vk)
        {
            asyncKeyStateCallCount++;
            bool pressed = vk switch
            {
                VirtualKeyCodes.Menu or VirtualKeyCodes.LMenu => expectedModifiers.HasFlag(HotkeyModifiers.Alt),
                VirtualKeyCodes.Control or VirtualKeyCodes.LControl => expectedModifiers.HasFlag(HotkeyModifiers.Control),
                VirtualKeyCodes.Shift or VirtualKeyCodes.LShift => expectedModifiers.HasFlag(HotkeyModifiers.Shift),
                VirtualKeyCodes.LWin or VirtualKeyCodes.RWin => expectedModifiers.HasFlag(HotkeyModifiers.Win),
                _ => false
            };

            return pressed ? unchecked((short)0x8000) : (short)0;
        }

        using var hook = new LowLevelKeyboardHook(getAsyncKeyState: StubGetAsyncKeyState);
        var bindings = new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = new(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen),
            [CaptureMode.ActiveWindow] = new(HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen),
            [CaptureMode.FullScreen] = new(HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen),
            [CaptureMode.LastRegion] = new(HotkeyModifiers.Control, VirtualKeyCodes.PrintScreen),
            [CaptureMode.DelayedCapture] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen)
        };
        Assert.True(hook.TryUpdateBindings(bindings, out _));

        var triggeredEvents = new List<HotkeyTriggeredEventArgs>();
        hook.HotkeyTriggered += (_, args) => triggeredEvents.Add(args);

        // 初回押下で発火・消費される
        bool firstDownSwallowed = hook.ProcessHookKeyEvent(downMessage, VirtualKeyCodes.PrintScreen, flags);
        Assert.True(firstDownSwallowed);
        Assert.Single(triggeredEvents);
        Assert.Equal(expectedMode, triggeredEvents[0].Mode);
        Assert.Equal(expectedModifiers, triggeredEvents[0].Gesture.Modifiers);
        Assert.True(asyncKeyStateCallCount > 0);

        // リピート押下は消費されるが再発火しない
        bool repeatDownSwallowed = hook.ProcessHookKeyEvent(downMessage, VirtualKeyCodes.PrintScreen, flags);
        Assert.True(repeatDownSwallowed);
        Assert.Single(triggeredEvents);

        // KeyUp は消費されてガードが解除され、GetAsyncKeyState も呼ばれない
        int callsBeforeKeyUp = asyncKeyStateCallCount;
        bool keyUpSwallowed = hook.ProcessHookKeyEvent(upMessage, VirtualKeyCodes.PrintScreen, flags);
        Assert.True(keyUpSwallowed);
        Assert.Equal(callsBeforeKeyUp, asyncKeyStateCallCount);
        Assert.Single(triggeredEvents);

        // KeyUp 後の再押下で再度発火する
        bool secondDownSwallowed = hook.ProcessHookKeyEvent(downMessage, VirtualKeyCodes.PrintScreen, flags);
        Assert.True(secondDownSwallowed);
        Assert.Equal(2, triggeredEvents.Count);
        Assert.Equal(expectedMode, triggeredEvents[1].Mode);
    }
}
