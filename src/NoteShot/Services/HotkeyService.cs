using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// <c>RegisterHotKey</c> と低レベルキーボードフック（<c>WH_KEYBOARD_LL</c>）を統合管理するホットキーサービスです。
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private readonly IHotkeyRegistrar _registrar;
    private readonly IKeyboardHook _keyboardHook;
    private readonly Dictionary<int, (CaptureMode Mode, HotkeyGesture Gesture)> _registeredHotkeys = [];
    private int _nextHotkeyId = 1;
    private bool _disposed;

    /// <summary>
    /// 本番環境用の Win32 実装を用いて <see cref="HotkeyService"/> を初期化します。
    /// </summary>
    public HotkeyService()
        : this(new Win32HotkeyRegistrar(), new LowLevelKeyboardHook())
    {
    }

    /// <summary>
    /// テストや依存注入向けに抽象化された実装を用いて <see cref="HotkeyService"/> を初期化します。
    /// </summary>
    /// <param name="registrar"><see cref="IHotkeyRegistrar"/> 実装。</param>
    /// <param name="keyboardHook"><see cref="IKeyboardHook"/> 実装。</param>
    public HotkeyService(IHotkeyRegistrar registrar, IKeyboardHook keyboardHook)
    {
        _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
        _keyboardHook = keyboardHook ?? throw new ArgumentNullException(nameof(keyboardHook));

        _registrar.HotkeyPressed += OnRegistrarHotkeyPressed;
        _keyboardHook.HotkeyTriggered += OnHookHotkeyTriggered;
    }

    /// <summary>
    /// 登録済みのいずれかのホットキーが押下された際に発生します。
    /// </summary>
    public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyTriggered;

    /// <summary>
    /// 直近の <see cref="RegisterFromSettings"/> 実行結果サマリを取得します。
    /// </summary>
    public HotkeyRegistrationSummary LastRegistrationSummary { get; private set; } =
        new(0, [], [], false);

    /// <summary>
    /// 現在のホットキー設定に基づいてシステムホットキーおよび低レベルフックを一括登録します。
    /// </summary>
    /// <param name="settings">適用するホットキー設定。</param>
    /// <returns>登録件数・競合・エラー情報を含む結果サマリ。</returns>
    public HotkeyRegistrationSummary RegisterFromSettings(HotkeySettings settings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(settings);

        UnregisterAll();

        IReadOnlyDictionary<CaptureMode, HotkeyGesture> validBindings =
            HotkeyConflictDetector.BuildBindings(
                settings,
                out IReadOnlyList<HotkeyRegistrationFailure> parseFailures,
                out IReadOnlyList<HotkeyConflict> conflicts);

        IReadOnlyDictionary<CaptureMode, string> rawBindings =
            HotkeyConflictDetector.ExtractRawBindings(settings);

        var failures = new List<HotkeyRegistrationFailure>(parseFailures);
        var hookBindings = new Dictionary<CaptureMode, HotkeyGesture>();
        int registeredCount = RegisterStandardOrCollectHookBindings(
            settings,
            validBindings,
            rawBindings,
            hookBindings,
            failures);

        registeredCount += ApplyHookBindings(hookBindings, rawBindings, failures);

        var summary = new HotkeyRegistrationSummary(
            registeredCount,
            failures,
            conflicts,
            _keyboardHook.IsInstalled);
        LastRegistrationSummary = summary;
        return summary;
    }

    /// <summary>
    /// 現在登録されているすべてのグローバルホットキーおよび低レベルフックを解除します。
    /// </summary>
    public void UnregisterAll()
    {
        foreach (int id in _registeredHotkeys.Keys.ToList())
        {
            _registrar.Unregister(id);
        }

        _registeredHotkeys.Clear();
        _keyboardHook.Uninstall();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _registrar.HotkeyPressed -= OnRegistrarHotkeyPressed;
        _keyboardHook.HotkeyTriggered -= OnHookHotkeyTriggered;

        UnregisterAll();
        _keyboardHook.Dispose();
        _registrar.Dispose();

        _disposed = true;
    }

    private int RegisterStandardOrCollectHookBindings(
        HotkeySettings settings,
        IReadOnlyDictionary<CaptureMode, HotkeyGesture> validBindings,
        IReadOnlyDictionary<CaptureMode, string> rawBindings,
        Dictionary<CaptureMode, HotkeyGesture> hookBindings,
        List<HotkeyRegistrationFailure> failures)
    {
        int count = 0;

        foreach ((CaptureMode mode, HotkeyGesture gesture) in validBindings)
        {
            if (settings.UseLowLevelKeyboardHook && gesture.IsPrintScreen)
            {
                hookBindings[mode] = gesture;
                continue;
            }

            int id = _nextHotkeyId++;
            if (_registrar.TryRegister(id, gesture, out int errorCode))
            {
                _registeredHotkeys[id] = (mode, gesture);
                count++;
            }
            else
            {
                failures.Add(new HotkeyRegistrationFailure(
                    mode,
                    rawBindings[mode],
                    HotkeyFailureReason.RegistrationFailed,
                    errorCode));
            }
        }

        return count;
    }

    private int ApplyHookBindings(
        IReadOnlyDictionary<CaptureMode, HotkeyGesture> hookBindings,
        IReadOnlyDictionary<CaptureMode, string> rawBindings,
        List<HotkeyRegistrationFailure> failures)
    {
        if (hookBindings.Count == 0)
        {
            _keyboardHook.Uninstall();
            return 0;
        }

        if (_keyboardHook.TryUpdateBindings(hookBindings, out int errorCode))
        {
            return hookBindings.Count;
        }

        foreach (CaptureMode mode in hookBindings.Keys)
        {
            failures.Add(new HotkeyRegistrationFailure(
                mode,
                rawBindings[mode],
                HotkeyFailureReason.HookInstallationFailed,
                errorCode));
        }

        return 0;
    }

    private void OnRegistrarHotkeyPressed(object? sender, int id)
    {
        if (_registeredHotkeys.TryGetValue(id, out (CaptureMode Mode, HotkeyGesture Gesture) binding))
        {
            HotkeyTriggered?.Invoke(
                this,
                new HotkeyTriggeredEventArgs(binding.Mode, binding.Gesture, viaLowLevelHook: false));
        }
    }

    private void OnHookHotkeyTriggered(object? sender, HotkeyTriggeredEventArgs e)
    {
        HotkeyTriggered?.Invoke(this, e);
    }
}
