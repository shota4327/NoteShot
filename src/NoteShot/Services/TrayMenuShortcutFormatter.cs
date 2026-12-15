using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// タスクトレイコンテキストメニューに表示するショートカットキー表記を整形する純粋ロジッククラスです。
/// </summary>
public static class TrayMenuShortcutFormatter
{
    /// <summary>
    /// 遅延キャプチャ親メニュー項目のベース表示名です。
    /// </summary>
    public const string DelayedCaptureMenuBaseText = "遅延キャプチャ";

    /// <summary>
    /// ホットキー設定文字列をメニュー表示用に正規化して返します。
    /// </summary>
    /// <param name="rawExpression">設定された生のホットキー文字列。</param>
    /// <returns>正規化済みのショートカット表記。未設定・空白のみの場合は空文字列。</returns>
    public static string FormatShortcutDisplay(string? rawExpression)
    {
        if (string.IsNullOrWhiteSpace(rawExpression))
        {
            return string.Empty;
        }

        return HotkeyParser.TryParse(rawExpression, out HotkeyGesture gesture)
            ? HotkeyParser.Format(gesture)
            : rawExpression.Trim();
    }

    /// <summary>
    /// ホットキー設定から各 <see cref="CaptureMode"/> に対応する表示用ショートカット文字列マップを構築します。
    /// </summary>
    /// <param name="hotkeys">ホットキー設定（<see langword="null"/> の場合は既定設定を使用）。</param>
    /// <returns>モードごとの正規化済みショートカット表記マップ。</returns>
    public static IReadOnlyDictionary<CaptureMode, string> BuildShortcutDisplayMap(HotkeySettings? hotkeys)
    {
        HotkeySettings effective = hotkeys ?? HotkeySettings.CreateDefault();

        return new Dictionary<CaptureMode, string>
        {
            [CaptureMode.Region] = FormatShortcutDisplay(effective.Region),
            [CaptureMode.ActiveWindow] = FormatShortcutDisplay(effective.ActiveWindow),
            [CaptureMode.FullScreen] = FormatShortcutDisplay(effective.FullScreen),
            [CaptureMode.LastRegion] = FormatShortcutDisplay(effective.LastRegion),
            [CaptureMode.DelayedCapture] = FormatShortcutDisplay(effective.DelayedCapture),
            [CaptureMode.OpenWorkspace] = FormatShortcutDisplay(effective.OpenWorkspace)
        };
    }

    /// <summary>
    /// ドロップダウン子メニューを持つ遅延キャプチャ親項目の表示ラベルを生成します。
    /// WinForms 仕様上、子メニューあり項目では <c>ShortcutKeyDisplayString</c> が描画されないため本文側へも併記します。
    /// </summary>
    /// <param name="shortcutDisplay">正規化済みショートカット表記。</param>
    /// <returns>親メニュー項目に設定する表示文字列。</returns>
    public static string FormatDelayedMenuText(string? shortcutDisplay)
    {
        return string.IsNullOrWhiteSpace(shortcutDisplay)
            ? DelayedCaptureMenuBaseText
            : $"{DelayedCaptureMenuBaseText} ({shortcutDisplay.Trim()})";
    }
}
