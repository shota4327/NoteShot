namespace NoteShot.Models;

/// <summary>
/// 全画面キャプチャ時の対象ディスプレイ範囲を表します。
/// </summary>
public enum FullScreenCaptureTarget
{
    /// <summary>
    /// 接続されているすべてのモニター（仮想デスクトップ全体）を撮影します。
    /// </summary>
    AllMonitors,

    /// <summary>
    /// マウスカーソルが所在するモニターのみを撮影します。
    /// </summary>
    CursorMonitor
}
