using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using NoteShot.Views;

namespace NoteShot;

/// <summary>
/// NoteShot アプリケーションのエントリポイント。
/// </summary>
public partial class App : System.Windows.Application
{
    private const int TrayCaptureDelayMilliseconds = 150;

    private SingleInstanceService? _singleInstanceService;
    private SettingsService? _settingsService;
    private DpiCoordinateService? _dpiCoordinateService;
    private IWorkspaceService? _workspaceService;
    private IThumbnailLoaderService? _thumbnailLoaderService;
    private IClipboardService? _clipboardService;
    private IExternalLauncherService? _externalLauncherService;
    private INotificationService? _notificationService;
    private LastCaptureRegionStore? _lastCaptureRegionStore;
    private IShutterSoundService? _shutterSoundService;
    private IDelayedCaptureService? _delayedCaptureService;
    private CaptureCoordinator? _captureCoordinator;
    private WorkspaceViewModel? _workspaceViewModel;
    private TrayIconService? _trayIconService;
    private HotkeyService? _hotkeyService;
    private IStartupRegistrationService? _startupRegistrationService;
    private WorkspaceWindow? _workspaceWindow;
    private SettingsWindow? _settingsWindow;
    private bool _hotkeysReappliedOnSettingsSave;

    /// <summary>
    /// 現在読み込まれているアプリケーション設定を取得します。
    /// </summary>
    public AppSettings CurrentSettings { get; private set; } = AppSettings.CreateDefault();

    /// <summary>
    /// 起動時または設定更新時のグローバルホットキー登録結果サマリを取得します。
    /// </summary>
    public HotkeyRegistrationSummary? LastHotkeyRegistrationSummary => _hotkeyService?.LastRegistrationSummary;

    /// <summary>
    /// 直近でホットキーからトリガーされた撮影モードを取得します（Issue #4 連携用フック状態）。
    /// </summary>
    public CaptureMode? LastTriggeredCaptureMode { get; private set; }

    /// <summary>
    /// 直近で完了したキャプチャ結果の軽量メタデータを取得します。
    /// </summary>
    public CaptureSummary? LastCaptureSummary => _captureCoordinator?.LastCaptureSummary;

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
        InitializeCaptureServices();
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
        if (_settingsWindow is not null)
        {
            _settingsWindow.Closed -= OnSettingsWindowClosed;
            _settingsWindow.Close();
            _settingsWindow = null;
        }

        if (_hotkeyService is not null)
        {
            _hotkeyService.HotkeyTriggered -= OnHotkeyTriggered;
            _hotkeyService.Dispose();
            _hotkeyService = null;
        }

        if (_trayIconService is not null)
        {
            _trayIconService.CaptureRegionRequested -= OnCaptureRegionRequested;
            _trayIconService.CaptureActiveWindowRequested -= OnCaptureActiveWindowRequested;
            _trayIconService.CaptureFullScreenRequested -= OnCaptureFullScreenRequested;
            _trayIconService.CaptureLastRegionRequested -= OnCaptureLastRegionRequested;
            _trayIconService.CaptureDelayedRequested -= OnTrayCaptureDelayedRequested;
            _trayIconService.ToggleWorkspaceRequested -= OnToggleWorkspaceRequested;
            _trayIconService.ShowWindowRequested -= OnShowWindowRequested;
            _trayIconService.OpenSettingsRequested -= OnOpenSettingsRequested;
            _trayIconService.ExitRequested -= OnExitRequested;
            _trayIconService.Dispose();
            _trayIconService = null;
        }

        if (_captureCoordinator is not null)
        {
            _captureCoordinator.CaptureCompleted -= OnCaptureCompleted;
        }

        if (_workspaceViewModel is not null)
        {
            _workspaceViewModel.CaptureRegionRequested -= OnWorkspaceCaptureRegionRequested;
            _workspaceViewModel.CaptureDelayedRequested -= OnWorkspaceCaptureDelayedRequested;
            _workspaceViewModel.OpenSettingsRequested -= OnWorkspaceOpenSettingsRequested;
        }

        _delayedCaptureService?.Dispose();
        _delayedCaptureService = null;

        _shutterSoundService?.Dispose();
        _shutterSoundService = null;

        _workspaceWindow?.Cleanup();
        _thumbnailLoaderService?.Dispose();
        _thumbnailLoaderService = null;

        _notificationService?.Dispose();
        _notificationService = null;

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

    private void InitializeCaptureServices()
    {
        if (_settingsService is null)
        {
            return;
        }

        _dpiCoordinateService = new DpiCoordinateService();
        var captureService = new CaptureService(_dpiCoordinateService);
        var windowRegionDetector = new WindowRegionDetector();
        var regionSelectionService = new RegionSelectionService(
            captureService,
            _dpiCoordinateService,
            windowRegionDetector);
        var saveService = new CaptureSaveService(_settingsService);
        _clipboardService = new ClipboardService();
        var qrCodeService = new QrCodeService();
        _externalLauncherService = new ExternalLauncherService();
        _workspaceService = new WorkspaceService();
        _thumbnailLoaderService = new ThumbnailLoaderService();
        _notificationService = new ToastNotificationService(
            _dpiCoordinateService,
            _clipboardService,
            _externalLauncherService);
        _lastCaptureRegionStore = new LastCaptureRegionStore();
        _shutterSoundService = new ShutterSoundService();
        _delayedCaptureService = new DelayedCaptureService(_dpiCoordinateService);
        _captureCoordinator = new CaptureCoordinator(
            captureService,
            saveService,
            _clipboardService,
            regionSelectionService,
            qrCodeService,
            _notificationService,
            _workspaceService,
            _settingsService.ResolveSaveDirectory,
            _lastCaptureRegionStore,
            _shutterSoundService,
            _dpiCoordinateService.GetVirtualScreenBounds);
        _captureCoordinator.CaptureCompleted += OnCaptureCompleted;
    }

    private void InitializeMainWindowAndTray()
    {
        if (_settingsService is null
            || _dpiCoordinateService is null
            || _workspaceService is null
            || _thumbnailLoaderService is null
            || _clipboardService is null
            || _externalLauncherService is null)
        {
            return;
        }

        _workspaceViewModel = new WorkspaceViewModel(
            _workspaceService,
            _thumbnailLoaderService,
            _clipboardService,
            _externalLauncherService,
            () => CurrentSettings,
            _settingsService.ResolveSaveDirectory,
            qrAutoReadUpdater: TryUpdateQrAutoReadSetting);
        _workspaceViewModel.CaptureRegionRequested += OnWorkspaceCaptureRegionRequested;
        _workspaceViewModel.CaptureDelayedRequested += OnWorkspaceCaptureDelayedRequested;
        _workspaceViewModel.OpenSettingsRequested += OnWorkspaceOpenSettingsRequested;

        _workspaceWindow = new WorkspaceWindow(
            _workspaceViewModel,
            _dpiCoordinateService);
        MainWindow = _workspaceWindow;

        _trayIconService = new TrayIconService(CurrentSettings.Hotkeys, CurrentSettings.DelaySeconds);
        _trayIconService.CaptureRegionRequested += OnCaptureRegionRequested;
        _trayIconService.CaptureActiveWindowRequested += OnCaptureActiveWindowRequested;
        _trayIconService.CaptureFullScreenRequested += OnCaptureFullScreenRequested;
        _trayIconService.CaptureLastRegionRequested += OnCaptureLastRegionRequested;
        _trayIconService.CaptureDelayedRequested += OnTrayCaptureDelayedRequested;
        _trayIconService.ToggleWorkspaceRequested += OnToggleWorkspaceRequested;
        _trayIconService.ShowWindowRequested += OnShowWindowRequested;
        _trayIconService.OpenSettingsRequested += OnOpenSettingsRequested;
        _trayIconService.ExitRequested += OnExitRequested;
        _startupRegistrationService = new StartupRegistrationService();
    }

    private void InitializeHotkeys()
    {
        _hotkeyService = new HotkeyService();
        _hotkeyService.HotkeyTriggered += OnHotkeyTriggered;
        HotkeyRegistrationSummary summary = _hotkeyService.RegisterFromSettings(CurrentSettings.Hotkeys);
        NotifyStartupHotkeyIssuesIfNeeded(summary);
    }

    private void NotifyStartupHotkeyIssuesIfNeeded(HotkeyRegistrationSummary summary)
    {
        AlertNotification? alert = NotificationMessageBuilder.BuildStartupHotkeyWarning(
            summary,
            () => Dispatcher.BeginInvoke(() => ShowSettingsWindow(SettingsCategory.Hotkeys)));
        if (alert is null)
        {
            return;
        }

        // 起動直後のトレイ初期化完了後に控えめな警告トーストを表示する
        Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () => _notificationService?.ShowAlert(alert));
    }

    private void OnHotkeyTriggered(object? sender, HotkeyTriggeredEventArgs e)
    {
        LastTriggeredCaptureMode = e.Mode;

        if (e.Mode == CaptureMode.OpenWorkspace)
        {
            Dispatcher.BeginInvoke(ToggleWorkspaceWindow);
            return;
        }

        if (e.Mode == CaptureMode.DelayedCapture)
        {
            _delayedCaptureService?.StartOrCancel(
                CurrentSettings.DelaySeconds,
                () => _ = ExecuteCaptureSafelyAsync(CaptureMode.Region));
            return;
        }

        if (e.Mode is CaptureMode.FullScreen
            or CaptureMode.ActiveWindow
            or CaptureMode.Region
            or CaptureMode.LastRegion)
        {
            _delayedCaptureService?.Cancel();
            _ = ExecuteCaptureSafelyAsync(e.Mode);
            return;
        }

        Debug.WriteLine($"Hotkey triggered: Mode={e.Mode}, Gesture={e.Gesture}, ViaHook={e.ViaLowLevelHook}");
    }

    private async Task ExecuteCaptureSafelyAsync(CaptureMode mode)
    {
        try
        {
            if (_captureCoordinator is null)
            {
                return;
            }

            CaptureResult? result = await _captureCoordinator.ExecuteCaptureAsync(mode, CurrentSettings);
            Debug.WriteLine($"Capture completed: Mode={mode}, SavedPath={result?.SavedFilePath}, Copied={result?.CopiedToClipboard}");
        }
        catch (OperationCanceledException)
        {
            // キャンセル時はエラー通知を出さずに終了する
        }
        catch (Exception ex)
        {
            // 常駐アプリが撮影・保存時の単発エラーで終了しないよう例外を捕捉してユーザーへ通知する
            Debug.WriteLine($"Capture failed: Mode={mode}, Error={ex}");
            AlertNotification alert = NotificationMessageBuilder.BuildCaptureFailureAlert(
                mode,
                ex,
                () => Dispatcher.BeginInvoke(() => ShowSettingsWindow(SettingsCategory.Save)));
            _notificationService?.ShowAlert(alert);
        }
    }

    private void OnCaptureRegionRequested(object? sender, EventArgs e)
    {
        TriggerTrayCapture(CaptureMode.Region, waitForMenuClose: false);
    }

    private void OnCaptureActiveWindowRequested(object? sender, EventArgs e)
    {
        TriggerTrayCapture(CaptureMode.ActiveWindow, waitForMenuClose: true);
    }

    private void OnCaptureFullScreenRequested(object? sender, EventArgs e)
    {
        TriggerTrayCapture(CaptureMode.FullScreen, waitForMenuClose: true);
    }

    private void OnCaptureLastRegionRequested(object? sender, EventArgs e)
    {
        TriggerTrayCapture(CaptureMode.LastRegion, waitForMenuClose: false);
    }

    private void TriggerTrayCapture(CaptureMode mode, bool waitForMenuClose)
    {
        // トレイのコンテキストメニューが閉じた直後に画面を取得するため Background 優先度で実行する
        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            async () =>
            {
                _delayedCaptureService?.Cancel();
                if (waitForMenuClose)
                {
                    // 全画面・アクティブウィンドウ撮影時はメニューフェードの写り込みとフォーカス復帰を待つ
                    await Task.Delay(TrayCaptureDelayMilliseconds);
                }

                await ExecuteCaptureSafelyAsync(mode);
            });
    }

    private void OnTrayCaptureDelayedRequested(object? sender, int delaySeconds)
    {
        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () => StartDelayedCapture(delaySeconds));
    }

    private void OnWorkspaceCaptureRegionRequested(object? sender, EventArgs e)
    {
        // 領域選択時にワークスペース自身が映り込まないよう一時非表示にしてから凍結撮影する
        if (_workspaceWindow?.IsVisible == true)
        {
            _workspaceWindow.Hide();
        }

        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () =>
            {
                _delayedCaptureService?.Cancel();
                _ = ExecuteCaptureSafelyAsync(CaptureMode.Region);
            });
    }

    private void OnWorkspaceCaptureDelayedRequested(object? sender, int delaySeconds)
    {
        if (_workspaceWindow?.IsVisible == true)
        {
            _workspaceWindow.Hide();
        }

        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () => StartDelayedCapture(delaySeconds));
    }

    private void OnWorkspaceOpenSettingsRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => ShowSettingsWindow());
    }

    private void StartDelayedCapture(int delaySeconds)
    {
        _delayedCaptureService?.Start(
            delaySeconds,
            () => _ = ExecuteCaptureSafelyAsync(CaptureMode.Region));
    }

    private void OnCaptureCompleted(object? sender, CaptureResult e)
    {
        if (_workspaceWindow is null || !_workspaceWindow.IsWorkspaceVisible)
        {
            _workspaceViewModel?.MarkDirty();
            return;
        }

        Dispatcher.BeginInvoke(() => _ = _workspaceWindow.HandleCaptureCompletedAsync(e.SavedFilePath));
    }

    private bool TryUpdateQrAutoReadSetting(bool enabled)
    {
        if (_settingsService is null)
        {
            return false;
        }

        bool previous = CurrentSettings.EnableQrAutoRead;
        CurrentSettings.EnableQrAutoRead = enabled;

        try
        {
            _settingsService.Save(CurrentSettings);
            _settingsWindow?.SyncQrAutoRead(enabled);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CurrentSettings.EnableQrAutoRead = previous;
            return false;
        }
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
        _workspaceWindow?.ShowAndActivate();
    }

    private void ToggleWorkspaceWindow()
    {
        _workspaceWindow?.ToggleVisibility();
    }

    private void OnToggleWorkspaceRequested(object? sender, EventArgs e)
    {
        ToggleWorkspaceWindow();
    }

    private void OnShowWindowRequested(object? sender, EventArgs e)
    {
        ShowMainWindow();
    }

    private void OnOpenSettingsRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => ShowSettingsWindow());
    }

    private void ShowSettingsWindow(SettingsCategory? initialCategory = null)
    {
        if (_settingsWindow is not null)
        {
            if (initialCategory.HasValue)
            {
                _settingsWindow.SelectCategory(initialCategory.Value);
            }

            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            _settingsWindow.Show();
            _settingsWindow.Activate();
            return;
        }

        if (_settingsService is null)
        {
            return;
        }

        // 設定画面でキー入力中にグローバルホットキーが誤作動しないよう一時停止する
        _hotkeyService?.UnregisterAll();
        _hotkeysReappliedOnSettingsSave = false;

        bool startupRegistered = _startupRegistrationService?.IsEnabled() ?? CurrentSettings.RunAtStartup;
        var viewModel = new SettingsViewModel(
            CurrentSettings,
            startupRegistered,
            _settingsService.ResolveSaveDirectory,
            ApplyUpdatedSettings,
            appVersionText: AppVersionProvider.GetDisplayVersion(),
            settingsFileName: Path.GetFileName(_settingsService.SettingsFilePath));
        if (initialCategory.HasValue)
        {
            viewModel.SelectCategory(initialCategory.Value);
        }

        _settingsWindow = new SettingsWindow(viewModel);
        _settingsWindow.Closed += OnSettingsWindowClosed;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private SettingsApplyResult ApplyUpdatedSettings(AppSettings updated)
    {
        if (_settingsService is null)
        {
            return new SettingsApplyResult(false, "設定サービスが初期化されていません。");
        }

        bool previousStartupState = _startupRegistrationService?.IsEnabled() ?? CurrentSettings.RunAtStartup;
        if (!TryApplyStartupSetting(updated.RunAtStartup, out string? startupError))
        {
            return new SettingsApplyResult(false, startupError);
        }

        if (!TrySaveSettingsWithRollback(updated, previousStartupState, out string? saveError))
        {
            return new SettingsApplyResult(false, saveError);
        }

        CurrentSettings = updated;

        HotkeyRegistrationSummary? hotkeySummary = _hotkeyService?.RegisterFromSettings(updated.Hotkeys);
        _hotkeysReappliedOnSettingsSave = true;
        _trayIconService?.UpdateShortcuts(updated.Hotkeys, updated.DelaySeconds);

        if (_workspaceWindow is not null)
        {
            _ = _workspaceWindow.RefreshOnSettingsChangedAsync();
        }
        else
        {
            _workspaceViewModel?.MarkDirty();
        }

        string? warning = NotificationMessageBuilder.BuildSettingsHotkeyWarningMessage(hotkeySummary);
        return new SettingsApplyResult(true, null, warning);
    }

    private bool TryApplyStartupSetting(bool enableStartup, out string? errorMessage)
    {
        errorMessage = null;
        if (_startupRegistrationService is null)
        {
            return true;
        }

        return _startupRegistrationService.TrySetEnabled(enableStartup, out errorMessage);
    }

    private bool TrySaveSettingsWithRollback(
        AppSettings updated,
        bool previousStartupState,
        out string? errorMessage)
    {
        errorMessage = null;
        if (_settingsService is null)
        {
            errorMessage = "設定サービスが初期化されていません。";
            return false;
        }

        try
        {
            _settingsService.Save(updated);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _startupRegistrationService?.TrySetEnabled(previousStartupState, out _);
            errorMessage = $"設定ファイルの保存に失敗しました: {ex.Message}";
            return false;
        }
    }

    private void OnSettingsWindowClosed(object? sender, EventArgs e)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Closed -= OnSettingsWindowClosed;
            _settingsWindow = null;
        }

        if (!_hotkeysReappliedOnSettingsSave)
        {
            _hotkeyService?.RegisterFromSettings(CurrentSettings.Hotkeys);
        }
    }

    private void OnExitRequested(object? sender, EventArgs e)
    {
        if (_workspaceWindow is not null)
        {
            _workspaceWindow.AllowClose = true;
            _workspaceWindow.Close();
        }

        Shutdown();
    }
}
