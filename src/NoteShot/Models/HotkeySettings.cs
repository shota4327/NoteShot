namespace NoteShot.Models;

/// <summary>
/// ショートカットキーおよび入力フックに関する設定を保持します。
/// </summary>
public sealed class HotkeySettings
{
    /// <summary>
    /// 領域指定キャプチャの既定ショートカットキー。
    /// </summary>
    public const string DefaultRegion = "PrintScreen";

    /// <summary>
    /// アクティブウィンドウキャプチャの既定ショートカットキー。
    /// </summary>
    public const string DefaultActiveWindow = "Alt+PrintScreen";

    /// <summary>
    /// 全画面キャプチャの既定ショートカットキー。
    /// </summary>
    public const string DefaultFullScreen = "Shift+PrintScreen";

    /// <summary>
    /// 前回と同じ領域の再撮影の既定ショートカットキー。
    /// </summary>
    public const string DefaultLastRegion = "Ctrl+PrintScreen";

    /// <summary>
    /// 遅延キャプチャの既定ショートカットキー。
    /// </summary>
    public const string DefaultDelayedCapture = "Ctrl+Shift+PrintScreen";

    /// <summary>
    /// ワークスペース履歴ウィンドウ開閉の既定ショートカットキー。
    /// </summary>
    public const string DefaultOpenWorkspace = "Ctrl+Alt+H";

    /// <summary>
    /// 領域指定キャプチャのショートカットキーを有効にするかを取得または設定します（既定: <see langword="true"/>）。
    /// </summary>
    public bool RegionEnabled { get; set; } = true;

    /// <summary>
    /// 領域指定キャプチャのショートカットキー文字列を取得または設定します。
    /// </summary>
    public string Region { get; set; } = DefaultRegion;

    /// <summary>
    /// アクティブウィンドウキャプチャのショートカットキーを有効にするかを取得または設定します（既定: <see langword="true"/>）。
    /// </summary>
    public bool ActiveWindowEnabled { get; set; } = true;

    /// <summary>
    /// アクティブウィンドウキャプチャのショートカットキー文字列を取得または設定します。
    /// </summary>
    public string ActiveWindow { get; set; } = DefaultActiveWindow;

    /// <summary>
    /// 全画面キャプチャのショートカットキーを有効にするかを取得または設定します（既定: <see langword="false"/>）。
    /// </summary>
    public bool FullScreenEnabled { get; set; }

    /// <summary>
    /// 全画面キャプチャのショートカットキー文字列を取得または設定します。
    /// </summary>
    public string FullScreen { get; set; } = DefaultFullScreen;

    /// <summary>
    /// 前回と同じ領域の再撮影のショートカットキーを有効にするかを取得または設定します（既定: <see langword="false"/>）。
    /// </summary>
    public bool LastRegionEnabled { get; set; }

    /// <summary>
    /// 前回と同じ領域の再撮影のショートカットキー文字列を取得または設定します。
    /// </summary>
    public string LastRegion { get; set; } = DefaultLastRegion;

    /// <summary>
    /// 遅延キャプチャのショートカットキーを有効にするかを取得または設定します（既定: <see langword="false"/>）。
    /// </summary>
    public bool DelayedCaptureEnabled { get; set; }

    /// <summary>
    /// 遅延キャプチャのショートカットキー文字列を取得または設定します。
    /// </summary>
    public string DelayedCapture { get; set; } = DefaultDelayedCapture;

    /// <summary>
    /// ワークスペース履歴ウィンドウ開閉のショートカットキーを有効にするかを取得または設定します（既定: <see langword="false"/>）。
    /// </summary>
    public bool OpenWorkspaceEnabled { get; set; }

    /// <summary>
    /// ワークスペース履歴ウィンドウ開閉のショートカットキー文字列を取得または設定します。
    /// </summary>
    public string OpenWorkspace { get; set; } = DefaultOpenWorkspace;

    /// <summary>
    /// Windows 11 等の PrintScreen 競合回避のため低レベルキーボードフックを使用するかを取得または設定します。
    /// </summary>
    public bool UseLowLevelKeyboardHook { get; set; } = true;

    /// <summary>
    /// 指定されたキャプチャモードのショートカットキーが有効であるかを返します。
    /// </summary>
    /// <param name="mode">判定対象のキャプチャモード。</param>
    /// <returns>有効である場合は <see langword="true"/>。</returns>
    public bool IsModeEnabled(CaptureMode mode)
    {
        return mode switch
        {
            CaptureMode.Region => RegionEnabled,
            CaptureMode.ActiveWindow => ActiveWindowEnabled,
            CaptureMode.FullScreen => FullScreenEnabled,
            CaptureMode.LastRegion => LastRegionEnabled,
            CaptureMode.DelayedCapture => DelayedCaptureEnabled,
            CaptureMode.OpenWorkspace => OpenWorkspaceEnabled,
            _ => false
        };
    }

    /// <summary>
    /// 既定のショートカットキー設定を生成します。
    /// </summary>
    /// <returns>既定値で初期化された <see cref="HotkeySettings"/> インスタンス。</returns>
    public static HotkeySettings CreateDefault() => new();

    /// <summary>
    /// 現在のショートカットキー設定の複製を生成します。
    /// </summary>
    /// <returns>同じ値を保持する新しい <see cref="HotkeySettings"/> インスタンス。</returns>
    public HotkeySettings Clone()
    {
        return new HotkeySettings
        {
            RegionEnabled = RegionEnabled,
            Region = Region,
            ActiveWindowEnabled = ActiveWindowEnabled,
            ActiveWindow = ActiveWindow,
            FullScreenEnabled = FullScreenEnabled,
            FullScreen = FullScreen,
            LastRegionEnabled = LastRegionEnabled,
            LastRegion = LastRegion,
            DelayedCaptureEnabled = DelayedCaptureEnabled,
            DelayedCapture = DelayedCapture,
            OpenWorkspaceEnabled = OpenWorkspaceEnabled,
            OpenWorkspace = OpenWorkspace,
            UseLowLevelKeyboardHook = UseLowLevelKeyboardHook
        };
    }

    /// <summary>
    /// 空文字や未設定のショートカットキー文字列を既定値へ正規化します。
    /// </summary>
    public void Normalize()
    {
        Region = NormalizeHotkey(Region, DefaultRegion);
        ActiveWindow = NormalizeHotkey(ActiveWindow, DefaultActiveWindow);
        FullScreen = NormalizeHotkey(FullScreen, DefaultFullScreen);
        LastRegion = NormalizeHotkey(LastRegion, DefaultLastRegion);
        DelayedCapture = NormalizeHotkey(DelayedCapture, DefaultDelayedCapture);
        OpenWorkspace = NormalizeHotkey(OpenWorkspace, DefaultOpenWorkspace);
    }

    private static string NormalizeHotkey(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}
