namespace NoteShot.Models;

/// <summary>
/// グローバルホットキーおよび入力フックに関する設定を保持します。
/// </summary>
public sealed class HotkeySettings
{
    /// <summary>
    /// 領域指定キャプチャの既定ホットキー。
    /// </summary>
    public const string DefaultRegion = "PrintScreen";

    /// <summary>
    /// アクティブウィンドウキャプチャの既定ホットキー。
    /// </summary>
    public const string DefaultActiveWindow = "Alt+PrintScreen";

    /// <summary>
    /// 全画面キャプチャの既定ホットキー。
    /// </summary>
    public const string DefaultFullScreen = "Shift+PrintScreen";

    /// <summary>
    /// 前回と同じ領域の再撮影の既定ホットキー。
    /// </summary>
    public const string DefaultLastRegion = "Ctrl+PrintScreen";

    /// <summary>
    /// 遅延キャプチャの既定ホットキー。
    /// </summary>
    public const string DefaultDelayedCapture = "Ctrl+Shift+PrintScreen";

    /// <summary>
    /// ワークスペース履歴ウィンドウ開閉の既定ホットキー。
    /// </summary>
    public const string DefaultOpenWorkspace = "Ctrl+Alt+H";

    /// <summary>
    /// 領域指定キャプチャのホットキー文字列を取得または設定します。
    /// </summary>
    public string Region { get; set; } = DefaultRegion;

    /// <summary>
    /// アクティブウィンドウキャプチャのホットキー文字列を取得または設定します。
    /// </summary>
    public string ActiveWindow { get; set; } = DefaultActiveWindow;

    /// <summary>
    /// 全画面キャプチャのホットキー文字列を取得または設定します。
    /// </summary>
    public string FullScreen { get; set; } = DefaultFullScreen;

    /// <summary>
    /// 前回と同じ領域の再撮影のホットキー文字列を取得または設定します。
    /// </summary>
    public string LastRegion { get; set; } = DefaultLastRegion;

    /// <summary>
    /// 遅延キャプチャのホットキー文字列を取得または設定します。
    /// </summary>
    public string DelayedCapture { get; set; } = DefaultDelayedCapture;

    /// <summary>
    /// ワークスペース履歴ウィンドウ開閉のホットキー文字列を取得または設定します。
    /// </summary>
    public string OpenWorkspace { get; set; } = DefaultOpenWorkspace;

    /// <summary>
    /// Windows 11 等の PrintScreen 競合回避のため低レベルキーボードフックを使用するかを取得または設定します。
    /// </summary>
    public bool UseLowLevelKeyboardHook { get; set; } = true;

    /// <summary>
    /// 既定のホットキー設定を生成します。
    /// </summary>
    /// <returns>既定値で初期化された <see cref="HotkeySettings"/> インスタンス。</returns>
    public static HotkeySettings CreateDefault() => new();

    /// <summary>
    /// 現在のホットキー設定の複製を生成します。
    /// </summary>
    /// <returns>同じ値を保持する新しい <see cref="HotkeySettings"/> インスタンス。</returns>
    public HotkeySettings Clone()
    {
        return new HotkeySettings
        {
            Region = Region,
            ActiveWindow = ActiveWindow,
            FullScreen = FullScreen,
            LastRegion = LastRegion,
            DelayedCapture = DelayedCapture,
            OpenWorkspace = OpenWorkspace,
            UseLowLevelKeyboardHook = UseLowLevelKeyboardHook
        };
    }

    /// <summary>
    /// 空文字や未設定のホットキー文字列を既定値へ正規化します。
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
