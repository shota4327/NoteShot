using System.Diagnostics;
using System.IO;
using System.Windows;
using NoteShot.Models;
using NoteShot.Services;

namespace NoteShot;

/// <summary>
/// NoteShot アプリケーションのエントリポイント。
/// </summary>
public partial class App : System.Windows.Application
{
    private SingleInstanceService? _singleInstanceService;
    private SettingsService? _settingsService;
    private TrayIconService? _trayIconService;
    private HotkeyService? _hotkeyService;
    private MainWindow? _mainWindow;

    /// <summary>
    /// 現在読み込まれているアプリケーション設定を取得します。
    /// </summary>
    public AppSettings CurrentSettings { get; private set; } = AppSettings.CreateDefault();

    /// <summary>
    /// 起動時または設定更新時のグローバルホットキー登録結果サマリを取得します。
    /// </summary>
    public HotkeyRegistrationSummary? LastHotkeyRegistrationSummary => _hotkeyService?.LastRegistrationSummary;

    /// <summary>
    /// 直近でホットキーからトリガーされた撮影モードを取得します（Issue #3/#4 連携用フック状態）。
    /// </summary>
    public CaptureMode? LastTriggeredCaptureMode { get; private set; }

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!EnsureSingleInstance())
        {
            Shutdown(0);
            return;
        }

        InitializeSettings();
        InitializeMainWindowAndTray();
        InitializeHotkeys();
        _singleInstanceService?.StartListening(OnSingleInstanceMessageReceived);

        if (!CurrentSettings.StartMinimizedToTray)
        {
            ShowMainWindow();
        }
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        if (_hotkeyService is not null)
        {
            _hotkeyService.HotkeyTriggered -= OnHotkeyTriggered;
            _hotkeyService.Dispose();
            _hotkeyService = null;
        }

        if (_trayIconService is not null)
        {
            _trayIconService.ShowWindowRequested -= OnShowWindowRequested;
            _trayIconService.ExitRequested -= OnExitRequested;
            _trayIconService.Dispose();
            _trayIconService = null;
        }

        _singleInstanceService?.Dispose();
        _singleInstanceService = null;

        base.OnExit(e);
    }

    private bool EnsureSingleInstance()
    {
        _singleInstanceService = new SingleInstanceService();
        if (_singleInstanceService.TryAcquirePrimaryInstance())
        {
            return true;
        }

        // 2回目以降の起動時は既存インスタンスへ表示要求を通知して終了する
        _singleInstanceService.NotifyPrimaryInstance();
        _singleInstanceService.Dispose();
        _singleInstanceService = null;
        return false;
    }

    private void InitializeSettings()
    {
        _settingsService = new SettingsService();
        bool fileExists = File.Exists(_settingsService.SettingsFilePath);
        CurrentSettings = _settingsService.Load();

        // 初回起動時はポータブル設定ファイルを生成し、設定の保存先を明確化する
        if (!fileExists)
        {
            try
            {
                _settingsService.Save(CurrentSettings);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 書き込み不可環境でも既定設定での動作は継続する
            }
        }
    }

    private void InitializeMainWindowAndTray()
    {
        _mainWindow = new MainWindow();
        MainWindow = _mainWindow;

        _trayIconService = new TrayIconService();
        _trayIconService.ShowWindowRequested += OnShowWindowRequested;
        _trayIconService.ExitRequested += OnExitRequested;
    }

    private void InitializeHotkeys()
    {
        _hotkeyService = new HotkeyService();
        _hotkeyService.HotkeyTriggered += OnHotkeyTriggered;
        _hotkeyService.RegisterFromSettings(CurrentSettings.Hotkeys);
    }

    private void OnHotkeyTriggered(object? sender, HotkeyTriggeredEventArgs e)
    {
        LastTriggeredCaptureMode = e.Mode;
        // TODO(Issue #3/#4): 各キャプチャモード（CaptureService / 領域選択オーバーレイ）へディスパッチする
        Debug.WriteLine($"Hotkey triggered: Mode={e.Mode}, Gesture={e.Gesture}, ViaHook={e.ViaLowLevelHook}");
    }

    private void OnSingleInstanceMessageReceived(string message)
    {
        if (string.Equals(message, SingleInstanceService.ShowWindowCommand, StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.BeginInvoke(ShowMainWindow);
        }
    }

    private void ShowMainWindow()
    {
        _mainWindow?.ShowAndActivate();
    }

    private void OnShowWindowRequested(object? sender, EventArgs e)
    {
        ShowMainWindow();
    }

    private void OnExitRequested(object? sender, EventArgs e)
    {
        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }

        Shutdown();
    }
}
