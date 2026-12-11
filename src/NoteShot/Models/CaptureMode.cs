namespace NoteShot.Models;

/// <summary>
/// NoteShot がサポートするスクリーンショット撮影モードを表します。
/// </summary>
public enum CaptureMode
{
    /// <summary>領域指定キャプチャ。</summary>
    Region,

    /// <summary>アクティブウィンドウキャプチャ。</summary>
    ActiveWindow,

    /// <summary>全画面キャプチャ。</summary>
    FullScreen,

    /// <summary>前回と同じ領域の再撮影。</summary>
    LastRegion,

    /// <summary>遅延キャプチャ。</summary>
    DelayedCapture,

    /// <summary>ワークスペース履歴ウィンドウの開閉。</summary>
    OpenWorkspace
}
