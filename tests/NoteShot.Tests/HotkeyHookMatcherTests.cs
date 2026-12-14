using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="HotkeyHookMatcher"/> の単体テストです。
/// </summary>
public sealed class HotkeyHookMatcherTests
{
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private static Dictionary<CaptureMode, HotkeyGesture> CreateDefaultPrintScreenBindings()
    {
        return new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = new(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen),
            [CaptureMode.ActiveWindow] = new(HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen),
            [CaptureMode.FullScreen] = new(HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen),
            [CaptureMode.LastRegion] = new(HotkeyModifiers.Control, VirtualKeyCodes.PrintScreen),
            [CaptureMode.DelayedCapture] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, VirtualKeyCodes.PrintScreen)
        };
    }

    /// <summary>
    /// PrintScreen 単体および各種修飾付きキー押下が一致・イベント消費されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(WmKeyDown, HotkeyModifiers.None, CaptureMode.Region)]
    [InlineData(WmSysKeyDown, HotkeyModifiers.Alt, CaptureMode.ActiveWindow)]
    [InlineData(WmKeyDown, HotkeyModifiers.Shift, CaptureMode.FullScreen)]
    [InlineData(WmKeyDown, HotkeyModifiers.Control, CaptureMode.LastRegion)]
    [InlineData(WmKeyDown, HotkeyModifiers.Control | HotkeyModifiers.Shift, CaptureMode.DelayedCapture)]
    public void ProcessKeyEvent_MatchingPrintScreenShortcut_SwallowsAndTriggers(
        int message,
        HotkeyModifiers modifiers,
        CaptureMode expectedMode)
    {
        var matcher = new HotkeyHookMatcher();
        matcher.SetBindings(CreateDefaultPrintScreenBindings());

        HotkeyHookMatchResult result = matcher.ProcessKeyEvent(message, VirtualKeyCodes.PrintScreen, modifiers);

        Assert.True(result.ShouldSwallow);
        Assert.Equal(expectedMode, result.TriggeredMode);
        Assert.NotNull(result.TriggeredGesture);
        Assert.Equal(VirtualKeyCodes.PrintScreen, result.TriggeredGesture!.Value.VirtualKey);
    }

    /// <summary>
    /// キー長押しによる連続 KeyDown イベントでは 2 回目以降を発火させず消費し、KeyUp 後に再発火できることを検証します。
    /// </summary>
    [Fact]
    public void ProcessKeyEvent_AutoRepeatAndKeyUp_SuppressesRepeatUntilReleased()
    {
        var matcher = new HotkeyHookMatcher();
        matcher.SetBindings(CreateDefaultPrintScreenBindings());

        HotkeyHookMatchResult firstDown = matcher.ProcessKeyEvent(
            WmKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);
        HotkeyHookMatchResult repeatDown = matcher.ProcessKeyEvent(
            WmKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);
        HotkeyHookMatchResult keyUp = matcher.ProcessKeyEvent(
            WmKeyUp,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);
        HotkeyHookMatchResult secondDown = matcher.ProcessKeyEvent(
            WmKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);

        Assert.True(firstDown.ShouldSwallow);
        Assert.Equal(CaptureMode.Region, firstDown.TriggeredMode);

        Assert.True(repeatDown.ShouldSwallow);
        Assert.Null(repeatDown.TriggeredMode);

        Assert.True(keyUp.ShouldSwallow);
        Assert.Null(keyUp.TriggeredMode);

        Assert.True(secondDown.ShouldSwallow);
        Assert.Equal(CaptureMode.Region, secondDown.TriggeredMode);
    }

    /// <summary>
    /// Alt+PrintScreen 押下後に先に Alt を離しても PrintScreen の WM_KEYUP が消費・解除されることを検証します。
    /// </summary>
    [Fact]
    public void ProcessKeyEvent_AltReleasedBeforePrintScreen_StillSwallowsPrintScreenKeyUp()
    {
        var matcher = new HotkeyHookMatcher();
        matcher.SetBindings(CreateDefaultPrintScreenBindings());

        HotkeyHookMatchResult sysDown = matcher.ProcessKeyEvent(
            WmSysKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.Alt);
        HotkeyHookMatchResult altKeyUp = matcher.ProcessKeyEvent(
            WmKeyUp,
            VirtualKeyCodes.LMenu,
            HotkeyModifiers.None);
        HotkeyHookMatchResult prtScKeyUp = matcher.ProcessKeyEvent(
            WmKeyUp,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);

        Assert.True(sysDown.ShouldSwallow);
        Assert.Equal(CaptureMode.ActiveWindow, sysDown.TriggeredMode);

        // 修飾キー自身の KeyUp は通過させ、OS 側の Alt 固着を防ぐ
        Assert.False(altKeyUp.ShouldSwallow);

        // PrintScreen の KeyUp は消費されてガードが解除される
        Assert.True(prtScKeyUp.ShouldSwallow);
    }

    /// <summary>
    /// Alt を押したまま PrintScreen を離した際の WM_SYSKEYUP も消費・ガード解除されることを検証します。
    /// </summary>
    [Fact]
    public void ProcessKeyEvent_PrintScreenReleasedWhileAltHeld_SwallowsSysKeyUp()
    {
        var matcher = new HotkeyHookMatcher();
        matcher.SetBindings(CreateDefaultPrintScreenBindings());

        HotkeyHookMatchResult sysDown = matcher.ProcessKeyEvent(
            WmSysKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.Alt);
        HotkeyHookMatchResult sysUp = matcher.ProcessKeyEvent(
            WmSysKeyUp,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.Alt);
        HotkeyHookMatchResult secondSysDown = matcher.ProcessKeyEvent(
            WmSysKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.Alt);

        Assert.True(sysDown.ShouldSwallow);
        Assert.Equal(CaptureMode.ActiveWindow, sysDown.TriggeredMode);
        Assert.True(sysUp.ShouldSwallow);
        Assert.Null(sysUp.TriggeredMode);
        Assert.True(secondSysDown.ShouldSwallow);
        Assert.Equal(CaptureMode.ActiveWindow, secondSysDown.TriggeredMode);
    }

    /// <summary>
    /// 未登録のキーや修飾組み合わせはフックで消費せず通過させることを検証します。
    /// </summary>
    [Fact]
    public void ProcessKeyEvent_UnregisteredKeyOrModifiers_DoesNotSwallow()
    {
        var matcher = new HotkeyHookMatcher();
        matcher.SetBindings(CreateDefaultPrintScreenBindings());

        HotkeyHookMatchResult unrelatedKey = matcher.ProcessKeyEvent(
            WmKeyDown,
            VirtualKeyCodes.A,
            HotkeyModifiers.Control);
        HotkeyHookMatchResult unmatchedModifiers = matcher.ProcessKeyEvent(
            WmSysKeyDown,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.Control | HotkeyModifiers.Alt);
        HotkeyHookMatchResult unrelatedKeyUp = matcher.ProcessKeyEvent(
            WmKeyUp,
            VirtualKeyCodes.PrintScreen,
            HotkeyModifiers.None);

        Assert.False(unrelatedKey.ShouldSwallow);
        Assert.Null(unrelatedKey.TriggeredMode);
        Assert.False(unmatchedModifiers.ShouldSwallow);
        Assert.False(unrelatedKeyUp.ShouldSwallow);
    }

    /// <summary>
    /// 監視対象キーの事前判定が初期状態・登録・更新・クリアに追従することを検証します。
    /// </summary>
    [Fact]
    public void IsMonitoredVirtualKey_TracksBindingsLifecycle()
    {
        var matcher = new HotkeyHookMatcher();

        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.PrintScreen));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.A));

        matcher.SetBindings(new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = new(HotkeyModifiers.None, VirtualKeyCodes.PrintScreen),
            [CaptureMode.ActiveWindow] = new(HotkeyModifiers.Alt, VirtualKeyCodes.PrintScreen)
        });

        Assert.True(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.PrintScreen));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.A));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.LMenu));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.LControl));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.LShift));
        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.LWin));

        matcher.SetBindings(new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.FullScreen] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, VirtualKeyCodes.F1)
        });

        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.PrintScreen));
        Assert.True(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.F1));

        matcher.Clear();

        Assert.False(matcher.IsMonitoredVirtualKey(VirtualKeyCodes.F1));
    }
}
