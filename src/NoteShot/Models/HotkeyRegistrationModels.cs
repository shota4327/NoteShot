namespace NoteShot.Models;

/// <summary>
/// ホットキーの検証・登録時に発生した失敗理由を表します。
/// </summary>
public enum HotkeyFailureReason
{
    /// <summary>ホットキー文字列の構文が不正です。</summary>
    InvalidFormat,

    /// <summary>他のキャプチャモードと同一のキー組み合わせが重複しています。</summary>
    DuplicateGesture,

    /// <summary>Win32 <c>RegisterHotKey</c> による登録に失敗しました（他アプリとの競合等）。</summary>
    RegistrationFailed,

    /// <summary>低レベルキーボードフック（<c>WH_KEYBOARD_LL</c>）のインストールに失敗しました。</summary>
    HookInstallationFailed
}

/// <summary>
/// 2 つのキャプチャモード間でのホットキー競合情報を表します。
/// </summary>
/// <param name="FirstMode">先に優先登録されたモード。</param>
/// <param name="SecondMode">重複により競合したモード。</param>
/// <param name="Gesture">重複しているホットキージェスチャー。</param>
public sealed record HotkeyConflict(CaptureMode FirstMode, CaptureMode SecondMode, HotkeyGesture Gesture);

/// <summary>
/// 単一モードに対するホットキー検証または登録の失敗内容を表します。
/// </summary>
/// <param name="Mode">対象のキャプチャモード。</param>
/// <param name="RawExpression">設定されていた生のホットキー文字列。</param>
/// <param name="Reason">失敗理由。</param>
/// <param name="Win32ErrorCode">Win32 API 呼び出し失敗時のエラーコード（該当する場合）。</param>
public sealed record HotkeyRegistrationFailure(
    CaptureMode Mode,
    string RawExpression,
    HotkeyFailureReason Reason,
    int? Win32ErrorCode = null);

/// <summary>
/// ホットキー一括登録の結果サマリを表します。
/// </summary>
/// <param name="RegisteredCount">有効に登録されたホットキー件数。</param>
/// <param name="Failures">検証または登録に失敗した項目のリスト。</param>
/// <param name="Conflicts">検出されたモード間重複のリスト。</param>
/// <param name="IsHookActive">低レベルキーボードフックが稼働中かどうか。</param>
public sealed record HotkeyRegistrationSummary(
    int RegisteredCount,
    IReadOnlyList<HotkeyRegistrationFailure> Failures,
    IReadOnlyList<HotkeyConflict> Conflicts,
    bool IsHookActive)
{
    /// <summary>
    /// 失敗または競合が 1 件以上存在するかを取得します。
    /// </summary>
    public bool HasIssues => Failures.Count > 0 || Conflicts.Count > 0;
}

/// <summary>
/// グローバルホットキーが押下された際に通知されるイベント引数です。
/// </summary>
public sealed class HotkeyTriggeredEventArgs : EventArgs
{
    /// <summary>
    /// <see cref="HotkeyTriggeredEventArgs"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="mode">トリガーされたキャプチャモード。</param>
    /// <param name="gesture">トリガーされたホットキージェスチャー。</param>
    /// <param name="viaLowLevelHook">低レベルキーボードフック経由で捕捉された場合は <see langword="true"/>。</param>
    public HotkeyTriggeredEventArgs(CaptureMode mode, HotkeyGesture gesture, bool viaLowLevelHook)
    {
        Mode = mode;
        Gesture = gesture;
        ViaLowLevelHook = viaLowLevelHook;
    }

    /// <summary>
    /// トリガーされたキャプチャモードを取得します。
    /// </summary>
    public CaptureMode Mode { get; }

    /// <summary>
    /// トリガーされたホットキージェスチャーを取得します。
    /// </summary>
    public HotkeyGesture Gesture { get; }

    /// <summary>
    /// 低レベルキーボードフック経由で捕捉されたかを取得します。
    /// </summary>
    public bool ViaLowLevelHook { get; }
}
