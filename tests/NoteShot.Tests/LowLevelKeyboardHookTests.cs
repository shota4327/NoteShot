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
}
