namespace NoteShot.Models;

/// <summary>
/// ユーザー向け警告・エラー通知の重要度を表します。
/// </summary>
public enum AlertSeverity
{
    /// <summary>ホットキー競合など、継続動作可能な警告を表します。</summary>
    Warning,

    /// <summary>撮影・保存の失敗など、操作が完了できなかったエラーを表します。</summary>
    Error
}

/// <summary>
/// トーストウィンドウで表示する警告・エラー通知の内容を表します。
/// </summary>
/// <param name="Severity">通知の重要度。</param>
/// <param name="Title">通知ヘッダーに表示するタイトル。</param>
/// <param name="Message">状況や対処方針を伝える本文メッセージ。</param>
/// <param name="ActionLabel">通知上のアクションボタンに表示するラベル（省略時はボタン非表示）。</param>
/// <param name="ActionCallback">アクションボタン押下時に実行する処理（省略可）。</param>
/// <param name="AutoCloseSeconds">自動クローズまでの待機秒数（省略時は既定値を使用）。</param>
public sealed record AlertNotification(
    AlertSeverity Severity,
    string Title,
    string Message,
    string? ActionLabel = null,
    Action? ActionCallback = null,
    int? AutoCloseSeconds = null);
