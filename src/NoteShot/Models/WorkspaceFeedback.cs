namespace NoteShot.Models;

/// <summary>
/// ワークスペースウィンドウ内に一時表示する操作フィードバックの重要度を表します。
/// </summary>
public enum WorkspaceFeedbackSeverity
{
    /// <summary>フィードバックなし。</summary>
    None,

    /// <summary>操作完了や状態切り替えの通知。</summary>
    Success,

    /// <summary>エラーや失敗の通知。</summary>
    Error
}

/// <summary>
/// ワークスペースウィンドウへ通知する一時フィードバックメッセージを表します。
/// </summary>
/// <param name="Message">表示するメッセージ文字列。</param>
/// <param name="Severity">フィードバックの重要度。</param>
public sealed record WorkspaceFeedbackMessage(
    string Message,
    WorkspaceFeedbackSeverity Severity);
