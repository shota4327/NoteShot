using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="HotkeyService"/> の単体テストです。
/// </summary>
public sealed class HotkeyServiceTests
{
    private sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
    {
        public Dictionary<int, HotkeyGesture> RegisteredHotkeys { get; } = [];
        public List<int> UnregisteredHistory { get; } = [];
        public HashSet<HotkeyGesture> FailingGestures { get; } = [];
        public int FailureErrorCode { get; set; } = 1409;
        public bool Disposed { get; private set; }

        public event EventHandler<int>? HotkeyPressed;

        public bool TryRegister(int id, HotkeyGesture gesture, out int win32ErrorCode)
        {
            if (FailingGestures.Contains(gesture))
            {
                win32ErrorCode = FailureErrorCode;
                return false;
            }

            RegisteredHotkeys[id] = gesture;
            win32ErrorCode = 0;
            return true;
        }

        public bool Unregister(int id)
        {
            UnregisteredHistory.Add(id);
            return RegisteredHotkeys.Remove(id);
        }

        public void SimulateHotkeyPressed(int id)
        {
            HotkeyPressed?.Invoke(this, id);
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private sealed class FakeKeyboardHook : IKeyboardHook
    {
        public Dictionary<CaptureMode, HotkeyGesture> CurrentBindings { get; private set; } = [];
        public bool ShouldFailInstall { get; set; }
        public int FailureErrorCode { get; set; } = 5;
        public int UninstallCallCount { get; private set; }
        public bool Disposed { get; private set; }

        public bool IsInstalled { get; private set; }

        public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyTriggered;

        public bool TryUpdateBindings(IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings, out int win32ErrorCode)
        {
            if (bindings.Count == 0)
            {
                Uninstall();
                win32ErrorCode = 0;
                return true;
            }

            if (ShouldFailInstall)
            {
                IsInstalled = false;
                CurrentBindings = [];
                win32ErrorCode = FailureErrorCode;
                return false;
            }

            CurrentBindings = new Dictionary<CaptureMode, HotkeyGesture>(bindings);
            IsInstalled = true;
            win32ErrorCode = 0;
            return true;
        }

        public void Uninstall()
        {
            UninstallCallCount++;
            IsInstalled = false;
            CurrentBindings = [];
        }

        public void SimulateTrigger(CaptureMode mode, HotkeyGesture gesture)
        {
            HotkeyTriggered?.Invoke(this, new HotkeyTriggeredEventArgs(mode, gesture, viaLowLevelHook: true));
        }

        public void Dispose()
        {
            Disposed = true;
            Uninstall();
        }
    }

    /// <summary>
    /// 既定設定（低レベルフック有効・領域指定とアクティブウィンドウのみ有効）では 2 つの PrintScreen 系のみ低レベルフックへ登録されることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_DefaultSettings_RoutesAllPrintScreenBindingsToLowLevelHook()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(HotkeySettings.CreateDefault());

        Assert.Equal(2, summary.RegisteredCount);
        Assert.False(summary.HasIssues);
        Assert.True(summary.IsHookActive);
        Assert.Empty(registrar.RegisteredHotkeys);
        Assert.Equal(2, hook.CurrentBindings.Count);
    }

    /// <summary>
    /// PrintScreen と通常キーが混在する設定で、低レベルフックと RegisterHotKey に正しく振り分けられることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_HybridBindings_SplitsBetweenHookAndWin32Registrar()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);
        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "PrintScreen",
            ActiveWindowEnabled = true,
            ActiveWindow = "Alt+PrintScreen",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+F",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+L",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+D",
            OpenWorkspaceEnabled = true,
            OpenWorkspace = "Ctrl+Alt+H",
            UseLowLevelKeyboardHook = true
        };

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(settings);

        Assert.Equal(6, summary.RegisteredCount);
        Assert.False(summary.HasIssues);
        Assert.True(summary.IsHookActive);
        Assert.Equal(2, hook.CurrentBindings.Count);
        Assert.Equal(4, registrar.RegisteredHotkeys.Count);
    }

    /// <summary>
    /// PrintScreen を含まない設定では低レベルフックがインストールされないことを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_NoPrintScreenBindings_DoesNotInstallLowLevelHook()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);
        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "Ctrl+Alt+1",
            ActiveWindowEnabled = true,
            ActiveWindow = "Ctrl+Alt+2",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+3",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+4",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+5",
            OpenWorkspaceEnabled = true,
            OpenWorkspace = "Ctrl+Alt+6",
            UseLowLevelKeyboardHook = true
        };

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(settings);

        Assert.Equal(6, summary.RegisteredCount);
        Assert.False(summary.IsHookActive);
        Assert.False(hook.IsInstalled);
        Assert.Equal(6, registrar.RegisteredHotkeys.Count);
    }

    /// <summary>
    /// 低レベルフック無効設定時は PrintScreen 系も含めて有効なショートカットが RegisterHotKey へ登録されることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_WhenLowLevelHookDisabled_RegistersAllViaWin32Registrar()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);
        HotkeySettings settings = HotkeySettings.CreateDefault();
        settings.UseLowLevelKeyboardHook = false;

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(settings);

        Assert.Equal(2, summary.RegisteredCount);
        Assert.False(summary.IsHookActive);
        Assert.False(hook.IsInstalled);
        Assert.Equal(2, registrar.RegisteredHotkeys.Count);
    }

    /// <summary>
    /// RegisterHotKey 失敗時とフックインストール失敗時にサマリへエラーコード付きで記録されることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_WhenRegistrarOrHookFails_RecordsFailuresWithErrorCodes()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F", out HotkeyGesture failingGesture));
        var registrar = new FakeHotkeyRegistrar { FailureErrorCode = 1409 };
        registrar.FailingGestures.Add(failingGesture);
        var hook = new FakeKeyboardHook { ShouldFailInstall = true, FailureErrorCode = 5 };
        using var service = new HotkeyService(registrar, hook);

        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "PrintScreen",
            ActiveWindowEnabled = true,
            ActiveWindow = "Ctrl+Alt+W",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+F",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+L",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+D",
            OpenWorkspaceEnabled = true,
            OpenWorkspace = "Ctrl+Alt+H",
            UseLowLevelKeyboardHook = true
        };

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(settings);

        Assert.Equal(4, summary.RegisteredCount);
        Assert.False(summary.IsHookActive);
        Assert.Equal(2, summary.Failures.Count);
        Assert.Contains(
            summary.Failures,
            f => f.Mode == CaptureMode.FullScreen
                 && f.Reason == HotkeyFailureReason.RegistrationFailed
                 && f.Win32ErrorCode == 1409);
        Assert.Contains(
            summary.Failures,
            f => f.Mode == CaptureMode.Region
                 && f.Reason == HotkeyFailureReason.HookInstallationFailed
                 && f.Win32ErrorCode == 5);
    }

    /// <summary>
    /// 再登録時に既存の登録とフックが一度解除され、新しい設定で再構築されることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_CalledTwice_UnregistersPreviousBindingsFirst()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);

        var firstSettings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "Ctrl+Alt+1",
            ActiveWindowEnabled = true,
            ActiveWindow = "Ctrl+Alt+2",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+3",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+4",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+5",
            OpenWorkspaceEnabled = true,
            OpenWorkspace = "Ctrl+Alt+6",
            UseLowLevelKeyboardHook = false
        };
        service.RegisterFromSettings(firstSettings);
        List<int> firstIds = registrar.RegisteredHotkeys.Keys.ToList();

        HotkeyRegistrationSummary secondSummary = service.RegisterFromSettings(HotkeySettings.CreateDefault());

        Assert.Equal(6, firstIds.Count);
        Assert.All(firstIds, id => Assert.Contains(id, registrar.UnregisteredHistory));
        Assert.Empty(registrar.RegisteredHotkeys);
        Assert.Equal(2, secondSummary.RegisteredCount);
        Assert.Equal(2, hook.CurrentBindings.Count);
        Assert.True(hook.IsInstalled);
    }

    /// <summary>
    /// RegisterHotKey 経由とフック経由の双方が <see cref="HotkeyService.HotkeyTriggered"/> を正しい情報で発火することを検証します。
    /// </summary>
    [Fact]
    public void HotkeyTriggered_BothSources_RaisesEventWithAccurateMetadata()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);

        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "PrintScreen",
            ActiveWindowEnabled = true,
            ActiveWindow = "Alt+PrintScreen",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+F",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+L",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+D",
            UseLowLevelKeyboardHook = true
        };
        var received = new List<HotkeyTriggeredEventArgs>();
        service.HotkeyTriggered += (_, args) => received.Add(args);
        service.RegisterFromSettings(settings);

        int fullScreenId = registrar.RegisteredHotkeys.Single(kv => kv.Value.VirtualKey == VirtualKeyCodes.A + ('F' - 'A')).Key;
        registrar.SimulateHotkeyPressed(fullScreenId);
        hook.SimulateTrigger(CaptureMode.Region, hook.CurrentBindings[CaptureMode.Region]);

        Assert.Equal(2, received.Count);
        Assert.Equal(CaptureMode.FullScreen, received[0].Mode);
        Assert.False(received[0].ViaLowLevelHook);
        Assert.Equal(CaptureMode.Region, received[1].Mode);
        Assert.True(received[1].ViaLowLevelHook);
    }

    /// <summary>
    /// すべてのショートカットキーが無効化された場合、登録数 0 かつフック未インストールとなることを検証します。
    /// </summary>
    [Fact]
    public void RegisterFromSettings_WhenAllShortcutsDisabled_RegistersNothing()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        using var service = new HotkeyService(registrar, hook);

        var settings = new HotkeySettings
        {
            RegionEnabled = false,
            ActiveWindowEnabled = false,
            FullScreenEnabled = false,
            LastRegionEnabled = false,
            DelayedCaptureEnabled = false,
            OpenWorkspaceEnabled = false
        };

        HotkeyRegistrationSummary summary = service.RegisterFromSettings(settings);

        Assert.Equal(0, summary.RegisteredCount);
        Assert.False(summary.HasIssues);
        Assert.False(summary.IsHookActive);
        Assert.Empty(registrar.RegisteredHotkeys);
        Assert.False(hook.IsInstalled);
    }

    /// <summary>
    /// Dispose 呼び出し時にすべての登録・フックが解除され、二重 Dispose も安全に無視されることを検証します。
    /// </summary>
    [Fact]
    public void Dispose_UnregistersAllAndIsIdempotent()
    {
        var registrar = new FakeHotkeyRegistrar();
        var hook = new FakeKeyboardHook();
        var service = new HotkeyService(registrar, hook);

        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "PrintScreen",
            ActiveWindowEnabled = true,
            ActiveWindow = "Ctrl+Alt+W",
            FullScreenEnabled = true,
            FullScreen = "Ctrl+Alt+F",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+L",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+D",
            UseLowLevelKeyboardHook = true
        };
        service.RegisterFromSettings(settings);

        service.Dispose();
        service.Dispose();

        Assert.Empty(registrar.RegisteredHotkeys);
        Assert.True(registrar.Disposed);
        Assert.False(hook.IsInstalled);
        Assert.True(hook.Disposed);
        Assert.Throws<ObjectDisposedException>(() => service.RegisterFromSettings(settings));
    }
}
