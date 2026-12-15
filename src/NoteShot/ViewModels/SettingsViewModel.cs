using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NoteShot.Models;
using NoteShot.Services;

namespace NoteShot.ViewModels;

/// <summary>
/// 設定画面の左ナビゲーションで選択可能なカテゴリを表します。
/// </summary>
public enum SettingsCategory
{
    /// <summary>一般・起動設定。</summary>
    General,

    /// <summary>保存先・ファイル形式設定。</summary>
    Save,

    /// <summary>キャプチャ動作設定。</summary>
    Capture,

    /// <summary>ホットキー設定。</summary>
    Hotkeys,

    /// <summary>履歴管理設定。</summary>
    History
}

/// <summary>
/// 設定の永続化および即時反映処理の実行結果を表します。
/// </summary>
/// <param name="Succeeded">保存および必須反映処理が成功した場合は <see langword="true"/>。</param>
/// <param name="ErrorMessage">失敗時のエラーメッセージ。</param>
/// <param name="WarningMessage">保存成功後にユーザーへ通知すべき警告メッセージ（ホットキー競合等）。</param>
public sealed record SettingsApplyResult(
    bool Succeeded,
    string? ErrorMessage = null,
    string? WarningMessage = null);

/// <summary>
/// 設定画面（<c>SettingsWindow</c>）の状態管理・入力検証・保存・既定値リセットを制御する ViewModel です。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly Func<AppSettings, string> _saveDirectoryResolver;
    private readonly Func<AppSettings, SettingsApplyResult> _applySettingsCallback;
    private readonly Func<DateTimeOffset> _clock;

    [ObservableProperty]
    private SettingsCategory _selectedCategory = SettingsCategory.General;

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _startMinimizedToTray;

    [ObservableProperty]
    private bool _showCompletionNotification = true;

    [ObservableProperty]
    private bool _playShutterSound;

    [ObservableProperty]
    private string _saveDirectory = AppSettings.DefaultSaveDirectory;

    [ObservableProperty]
    private ImageSaveFormat _imageFormat = ImageSaveFormat.Png;

    [ObservableProperty]
    private int _jpegQuality = AppSettings.DefaultJpegQuality;

    [ObservableProperty]
    private string _fileNameTemplate = AppSettings.DefaultFileNameTemplate;

    [ObservableProperty]
    private FullScreenCaptureTarget _fullScreenTarget = FullScreenCaptureTarget.AllMonitors;

    [ObservableProperty]
    private int _delaySeconds = AppSettings.DefaultDelaySeconds;

    [ObservableProperty]
    private bool _includeMouseCursor;

    [ObservableProperty]
    private bool _enableQrAutoRead = true;

    [ObservableProperty]
    private bool _copyImageToClipboard = true;

    [ObservableProperty]
    private bool _hotkeyRegionEnabled = true;

    [ObservableProperty]
    private string _hotkeyRegion = HotkeySettings.DefaultRegion;

    [ObservableProperty]
    private bool _hotkeyActiveWindowEnabled = true;

    [ObservableProperty]
    private string _hotkeyActiveWindow = HotkeySettings.DefaultActiveWindow;

    [ObservableProperty]
    private bool _hotkeyFullScreenEnabled;

    [ObservableProperty]
    private string _hotkeyFullScreen = HotkeySettings.DefaultFullScreen;

    [ObservableProperty]
    private bool _hotkeyLastRegionEnabled;

    [ObservableProperty]
    private string _hotkeyLastRegion = HotkeySettings.DefaultLastRegion;

    [ObservableProperty]
    private bool _hotkeyDelayedCaptureEnabled;

    [ObservableProperty]
    private string _hotkeyDelayedCapture = HotkeySettings.DefaultDelayedCapture;

    [ObservableProperty]
    private bool _hotkeyOpenWorkspaceEnabled;

    [ObservableProperty]
    private string _hotkeyOpenWorkspace = HotkeySettings.DefaultOpenWorkspace;

    [ObservableProperty]
    private bool _useLowLevelKeyboardHook = true;

    [ObservableProperty]
    private bool _limitHistoryCount;

    [ObservableProperty]
    private string _maxHistoryCountText = "100";

    [ObservableProperty]
    private bool _limitHistoryDays;

    [ObservableProperty]
    private string _maxHistoryDaysText = "30";

    [ObservableProperty]
    private bool _deleteToRecycleBin = true;

    [ObservableProperty]
    private bool _enableWorkspaceAutoHide = true;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _warningMessage;

    /// <summary>
    /// <see cref="SettingsViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="initialSettings">現在のアプリケーション設定。</param>
    /// <param name="isStartupRegistered">実際のスタートアップ登録状態。</param>
    /// <param name="saveDirectoryResolver">保存先フォルダ絶対パス解決関数。</param>
    /// <param name="applySettingsCallback">保存およびアプリ全体への即時反映コールバック。</param>
    /// <param name="clock">ファイル名プレビュー用の時刻取得関数（テスト差し替え用）。</param>
    /// <param name="appVersionText">設定画面に表示するアプリバージョン表記（省略時はアセンブリから自動取得）。</param>
    /// <param name="settingsFileName">現在使用中の設定ファイル名（省略時は PC 名から自動生成）。</param>
    public SettingsViewModel(
        AppSettings initialSettings,
        bool isStartupRegistered,
        Func<AppSettings, string> saveDirectoryResolver,
        Func<AppSettings, SettingsApplyResult> applySettingsCallback,
        Func<DateTimeOffset>? clock = null,
        string? appVersionText = null,
        string? settingsFileName = null)
    {
        ArgumentNullException.ThrowIfNull(initialSettings);
        _saveDirectoryResolver = saveDirectoryResolver ?? throw new ArgumentNullException(nameof(saveDirectoryResolver));
        _applySettingsCallback = applySettingsCallback ?? throw new ArgumentNullException(nameof(applySettingsCallback));
        _clock = clock ?? (() => DateTimeOffset.Now);

        AppVersionText = string.IsNullOrWhiteSpace(appVersionText)
            ? AppVersionProvider.GetDisplayVersion()
            : appVersionText.Trim();
        SettingsFileNameText = string.IsNullOrWhiteSpace(settingsFileName)
            ? SettingsService.BuildMachineSettingsFileName()
            : settingsFileName.Trim();

        LoadFromSettings(initialSettings, isStartupRegistered);
    }

    /// <summary>
    /// 設定画面内に表示する現在のアプリケーションバージョン文字列（例: <c>v1.0.0</c>）を取得します。
    /// </summary>
    public string AppVersionText { get; }

    /// <summary>
    /// 現在使用中の PC 別設定ファイル名（例: <c>settings.PC名.json</c>）を取得します。
    /// </summary>
    public string SettingsFileNameText { get; }

    /// <summary>
    /// 設定画面を閉じるよう View へ要求するイベント（引数は保存完了時 <see langword="true"/>、キャンセル時 <see langword="false"/>）。
    /// </summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>
    /// 保存先フォルダ選択ダイアログの表示を View へ要求するイベントです。
    /// </summary>
    public event EventHandler? BrowseSaveDirectoryRequested;

    /// <summary>一般・起動カテゴリが選択されているかどうかを取得します。</summary>
    public bool IsGeneralSelected => SelectedCategory == SettingsCategory.General;

    /// <summary>保存・ファイルカテゴリが選択されているかどうかを取得します。</summary>
    public bool IsSaveSelected => SelectedCategory == SettingsCategory.Save;

    /// <summary>キャプチャカテゴリが選択されているかどうかを取得します。</summary>
    public bool IsCaptureSelected => SelectedCategory == SettingsCategory.Capture;

    /// <summary>ホットキーカテゴリが選択されているかどうかを取得します。</summary>
    public bool IsHotkeysSelected => SelectedCategory == SettingsCategory.Hotkeys;

    /// <summary>履歴管理カテゴリが選択されているかどうかを取得します。</summary>
    public bool IsHistorySelected => SelectedCategory == SettingsCategory.History;

    /// <summary>PNG 保存形式が選択されているかどうかを取得または設定します。</summary>
    public bool IsPngSelected
    {
        get => ImageFormat == ImageSaveFormat.Png;
        set
        {
            if (value)
            {
                ImageFormat = ImageSaveFormat.Png;
            }
        }
    }

    /// <summary>JPEG 保存形式が選択されているかどうかを取得または設定します。</summary>
    public bool IsJpegSelected
    {
        get => ImageFormat == ImageSaveFormat.Jpeg;
        set
        {
            if (value)
            {
                ImageFormat = ImageSaveFormat.Jpeg;
            }
        }
    }

    /// <summary>全画面撮影で「すべてのモニター」が選択されているかどうかを取得または設定します。</summary>
    public bool IsAllMonitorsSelected
    {
        get => FullScreenTarget == FullScreenCaptureTarget.AllMonitors;
        set
        {
            if (value)
            {
                FullScreenTarget = FullScreenCaptureTarget.AllMonitors;
            }
        }
    }

    /// <summary>全画面撮影で「カーソルのあるモニター」が選択されているかどうかを取得または設定します。</summary>
    public bool IsCursorMonitorSelected
    {
        get => FullScreenTarget == FullScreenCaptureTarget.CursorMonitor;
        set
        {
            if (value)
            {
                FullScreenTarget = FullScreenCaptureTarget.CursorMonitor;
            }
        }
    }

    /// <summary>遅延秒数 3 秒が選択されているかどうかを取得または設定します。</summary>
    public bool IsDelay3SecondsSelected
    {
        get => DelaySeconds == 3;
        set
        {
            if (value)
            {
                DelaySeconds = 3;
            }
        }
    }

    /// <summary>遅延秒数 5 秒が選択されているかどうかを取得または設定します。</summary>
    public bool IsDelay5SecondsSelected
    {
        get => DelaySeconds == 5;
        set
        {
            if (value)
            {
                DelaySeconds = 5;
            }
        }
    }

    /// <summary>遅延秒数 10 秒が選択されているかどうかを取得または設定します。</summary>
    public bool IsDelay10SecondsSelected
    {
        get => DelaySeconds == 10;
        set
        {
            if (value)
            {
                DelaySeconds = 10;
            }
        }
    }

    /// <summary>削除時にごみ箱へ移動する設定が選択されているかどうかを取得または設定します。</summary>
    public bool IsRecycleBinSelected
    {
        get => DeleteToRecycleBin;
        set => DeleteToRecycleBin = value;
    }

    /// <summary>削除時に完全削除する設定が選択されているかどうかを取得または設定します。</summary>
    public bool IsPermanentDeleteSelected
    {
        get => !DeleteToRecycleBin;
        set
        {
            if (value)
            {
                DeleteToRecycleBin = false;
            }
        }
    }

    /// <summary>エラーメッセージが存在するかどうかを取得します。</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>解決済みの保存先フォルダ絶対パスのプレビュー文字列を取得します。</summary>
    public string ResolvedSaveDirectoryPreview
    {
        get
        {
            try
            {
                var probe = new AppSettings { SaveDirectory = SaveDirectory };
                return _saveDirectoryResolver(probe);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or System.IO.PathTooLongException)
            {
                return "有効なフォルダパスを入力してください";
            }
        }
    }

    /// <summary>テンプレート展開後の保存ファイル名プレビュー文字列を取得します。</summary>
    public string FileNamePreview
    {
        get
        {
            string baseName = CaptureFileNameBuilder.BuildBaseFileName(
                FileNameTemplate,
                _clock(),
                "NoteShot");
            string extension = CaptureFileNameBuilder.GetExtension(ImageFormat);
            return $"{baseName}{extension}";
        }
    }

    /// <summary>現在の履歴保持上限設定の概要テキストを取得します。</summary>
    public string HistoryLimitSummaryText
    {
        get
        {
            if (!LimitHistoryCount && !LimitHistoryDays)
            {
                return "現在の設定: 無制限（古い履歴を自動削除しません）";
            }

            var parts = new List<string>(2);
            if (LimitHistoryCount)
            {
                parts.Add($"最大 {MaxHistoryCountText} 件");
            }

            if (LimitHistoryDays)
            {
                parts.Add($"最大 {MaxHistoryDaysText} 日");
            }

            return $"現在の設定: {string.Join(" / ", parts)} を超えた古い画像を撮影時に自動整理します";
        }
    }

    /// <summary>
    /// 指定されたキャプチャモードのホットキー文字列を更新します。
    /// </summary>
    /// <param name="mode">更新対象のキャプチャモード。</param>
    /// <param name="expression">新しいホットキー文字列表現。</param>
    public void UpdateHotkey(CaptureMode mode, string expression)
    {
        switch (mode)
        {
            case CaptureMode.Region:
                HotkeyRegion = expression;
                break;
            case CaptureMode.ActiveWindow:
                HotkeyActiveWindow = expression;
                break;
            case CaptureMode.FullScreen:
                HotkeyFullScreen = expression;
                break;
            case CaptureMode.LastRegion:
                HotkeyLastRegion = expression;
                break;
            case CaptureMode.DelayedCapture:
                HotkeyDelayedCapture = expression;
                break;
            case CaptureMode.OpenWorkspace:
                HotkeyOpenWorkspace = expression;
                break;
        }

        ErrorMessage = null;
    }

    /// <summary>
    /// 左ナビゲーションの表示カテゴリを切り替えます。
    /// </summary>
    /// <param name="category">切り替え先のカテゴリ。</param>
    [RelayCommand]
    public void SelectCategory(SettingsCategory category)
    {
        SelectedCategory = category;
    }

    /// <summary>
    /// 保存先フォルダ選択ダイアログの表示を要求します。
    /// </summary>
    [RelayCommand]
    public void BrowseSaveDirectory()
    {
        BrowseSaveDirectoryRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 指定されたキャプチャモードのホットキーのみを既定値へ戻します。
    /// </summary>
    /// <param name="mode">既定値へ戻すキャプチャモード。</param>
    [RelayCommand]
    public void ResetHotkey(CaptureMode mode)
    {
        string defaultExpression = mode switch
        {
            CaptureMode.Region => HotkeySettings.DefaultRegion,
            CaptureMode.ActiveWindow => HotkeySettings.DefaultActiveWindow,
            CaptureMode.FullScreen => HotkeySettings.DefaultFullScreen,
            CaptureMode.LastRegion => HotkeySettings.DefaultLastRegion,
            CaptureMode.DelayedCapture => HotkeySettings.DefaultDelayedCapture,
            CaptureMode.OpenWorkspace => HotkeySettings.DefaultOpenWorkspace,
            _ => HotkeySettings.DefaultRegion
        };

        UpdateHotkey(mode, defaultExpression);
    }

    /// <summary>
    /// 編集中のすべての設定項目を既定値へリセットします（保存するまで確定しません）。
    /// </summary>
    [RelayCommand]
    public void ResetToDefaults()
    {
        LoadFromSettings(AppSettings.CreateDefault(), isStartupRegistered: false);
        ErrorMessage = null;
        WarningMessage = null;
    }

    /// <summary>
    /// 編集内容を破棄して設定画面を閉じます。
    /// </summary>
    [RelayCommand]
    public void Cancel()
    {
        CloseRequested?.Invoke(this, false);
    }

    /// <summary>
    /// 入力内容を検証した上で設定を保存・即時反映し、成功時は設定画面を閉じます。
    /// </summary>
    [RelayCommand]
    public void Save()
    {
        HotkeySettings hotkeys = BuildHotkeySettings();
        var validationInput = new SettingsValidationInput(
            SaveDirectory,
            JpegQuality,
            FileNameTemplate,
            DelaySeconds,
            LimitHistoryCount,
            MaxHistoryCountText,
            LimitHistoryDays,
            MaxHistoryDaysText,
            hotkeys);

        SettingsValidationResult validation = SettingsValidator.Validate(validationInput);
        if (!validation.IsValid)
        {
            ErrorMessage = string.Join(Environment.NewLine, validation.Errors);
            return;
        }

        AppSettings updated = BuildAppSettings(validation, hotkeys);
        SettingsApplyResult applyResult = _applySettingsCallback(updated);
        if (!applyResult.Succeeded)
        {
            ErrorMessage = applyResult.ErrorMessage ?? "設定の保存に失敗しました。";
            return;
        }

        ErrorMessage = null;
        WarningMessage = applyResult.WarningMessage;
        CloseRequested?.Invoke(this, true);
    }

    private void LoadFromSettings(AppSettings source, bool isStartupRegistered)
    {
        AppSettings normalized = source.Clone();
        normalized.Normalize();

        RunAtStartup = isStartupRegistered;
        StartMinimizedToTray = normalized.StartMinimizedToTray;
        ShowCompletionNotification = normalized.ShowCompletionNotification;
        PlayShutterSound = normalized.PlayShutterSound;

        SaveDirectory = normalized.SaveDirectory;
        ImageFormat = normalized.ImageFormat;
        JpegQuality = normalized.JpegQuality;
        FileNameTemplate = normalized.FileNameTemplate;

        FullScreenTarget = normalized.FullScreenTarget;
        DelaySeconds = normalized.DelaySeconds;
        IncludeMouseCursor = normalized.IncludeMouseCursor;
        EnableQrAutoRead = normalized.EnableQrAutoRead;
        CopyImageToClipboard = normalized.CopyImageToClipboard;

        HotkeyRegionEnabled = normalized.Hotkeys.RegionEnabled;
        HotkeyRegion = normalized.Hotkeys.Region;
        HotkeyActiveWindowEnabled = normalized.Hotkeys.ActiveWindowEnabled;
        HotkeyActiveWindow = normalized.Hotkeys.ActiveWindow;
        HotkeyFullScreenEnabled = normalized.Hotkeys.FullScreenEnabled;
        HotkeyFullScreen = normalized.Hotkeys.FullScreen;
        HotkeyLastRegionEnabled = normalized.Hotkeys.LastRegionEnabled;
        HotkeyLastRegion = normalized.Hotkeys.LastRegion;
        HotkeyDelayedCaptureEnabled = normalized.Hotkeys.DelayedCaptureEnabled;
        HotkeyDelayedCapture = normalized.Hotkeys.DelayedCapture;
        HotkeyOpenWorkspaceEnabled = normalized.Hotkeys.OpenWorkspaceEnabled;
        HotkeyOpenWorkspace = normalized.Hotkeys.OpenWorkspace;
        UseLowLevelKeyboardHook = normalized.Hotkeys.UseLowLevelKeyboardHook;

        LimitHistoryCount = normalized.MaxHistoryCount is > 0;
        MaxHistoryCountText = (normalized.MaxHistoryCount ?? 100).ToString();
        LimitHistoryDays = normalized.MaxHistoryDays is > 0;
        MaxHistoryDaysText = (normalized.MaxHistoryDays ?? 30).ToString();
        DeleteToRecycleBin = normalized.DeleteToRecycleBin;
        EnableWorkspaceAutoHide = normalized.EnableWorkspaceAutoHide;
    }

    private HotkeySettings BuildHotkeySettings()
    {
        return new HotkeySettings
        {
            RegionEnabled = HotkeyRegionEnabled,
            Region = HotkeyRegion.Trim(),
            ActiveWindowEnabled = HotkeyActiveWindowEnabled,
            ActiveWindow = HotkeyActiveWindow.Trim(),
            FullScreenEnabled = HotkeyFullScreenEnabled,
            FullScreen = HotkeyFullScreen.Trim(),
            LastRegionEnabled = HotkeyLastRegionEnabled,
            LastRegion = HotkeyLastRegion.Trim(),
            DelayedCaptureEnabled = HotkeyDelayedCaptureEnabled,
            DelayedCapture = HotkeyDelayedCapture.Trim(),
            OpenWorkspaceEnabled = HotkeyOpenWorkspaceEnabled,
            OpenWorkspace = HotkeyOpenWorkspace.Trim(),
            UseLowLevelKeyboardHook = UseLowLevelKeyboardHook
        };
    }

    private AppSettings BuildAppSettings(SettingsValidationResult validation, HotkeySettings hotkeys)
    {
        var settings = new AppSettings
        {
            SaveDirectory = SaveDirectory.Trim(),
            ImageFormat = ImageFormat,
            JpegQuality = JpegQuality,
            FileNameTemplate = FileNameTemplate.Trim(),
            FullScreenTarget = FullScreenTarget,
            EnableQrAutoRead = EnableQrAutoRead,
            CopyImageToClipboard = CopyImageToClipboard,
            IncludeMouseCursor = IncludeMouseCursor,
            ShowCompletionNotification = ShowCompletionNotification,
            PlayShutterSound = PlayShutterSound,
            DelaySeconds = DelaySeconds,
            StartMinimizedToTray = StartMinimizedToTray,
            RunAtStartup = RunAtStartup,
            MaxHistoryCount = validation.ParsedMaxHistoryCount,
            MaxHistoryDays = validation.ParsedMaxHistoryDays,
            DeleteToRecycleBin = DeleteToRecycleBin,
            EnableWorkspaceAutoHide = EnableWorkspaceAutoHide,
            Hotkeys = hotkeys
        };
        settings.Normalize();
        return settings;
    }

    partial void OnSelectedCategoryChanged(SettingsCategory value)
    {
        OnPropertyChanged(nameof(IsGeneralSelected));
        OnPropertyChanged(nameof(IsSaveSelected));
        OnPropertyChanged(nameof(IsCaptureSelected));
        OnPropertyChanged(nameof(IsHotkeysSelected));
        OnPropertyChanged(nameof(IsHistorySelected));
    }

    partial void OnSaveDirectoryChanged(string value)
    {
        OnPropertyChanged(nameof(ResolvedSaveDirectoryPreview));
    }

    partial void OnImageFormatChanged(ImageSaveFormat value)
    {
        OnPropertyChanged(nameof(IsPngSelected));
        OnPropertyChanged(nameof(IsJpegSelected));
        OnPropertyChanged(nameof(FileNamePreview));
    }

    partial void OnFileNameTemplateChanged(string value)
    {
        OnPropertyChanged(nameof(FileNamePreview));
    }

    partial void OnFullScreenTargetChanged(FullScreenCaptureTarget value)
    {
        OnPropertyChanged(nameof(IsAllMonitorsSelected));
        OnPropertyChanged(nameof(IsCursorMonitorSelected));
    }

    partial void OnDelaySecondsChanged(int value)
    {
        OnPropertyChanged(nameof(IsDelay3SecondsSelected));
        OnPropertyChanged(nameof(IsDelay5SecondsSelected));
        OnPropertyChanged(nameof(IsDelay10SecondsSelected));
    }

    partial void OnLimitHistoryCountChanged(bool value)
    {
        OnPropertyChanged(nameof(HistoryLimitSummaryText));
    }

    partial void OnMaxHistoryCountTextChanged(string value)
    {
        OnPropertyChanged(nameof(HistoryLimitSummaryText));
    }

    partial void OnLimitHistoryDaysChanged(bool value)
    {
        OnPropertyChanged(nameof(HistoryLimitSummaryText));
    }

    partial void OnMaxHistoryDaysTextChanged(string value)
    {
        OnPropertyChanged(nameof(HistoryLimitSummaryText));
    }

    partial void OnDeleteToRecycleBinChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRecycleBinSelected));
        OnPropertyChanged(nameof(IsPermanentDeleteSelected));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }
}
