namespace NoteShot.Models;

/// <summary>
/// 領域選択オーバーレイにおけるユーザー操作の状態を表します。
/// </summary>
public enum OverlayInteractionState
{
    /// <summary>
    /// マウスホバーによりウィンドウまたは UI 要素を自動ハイライトしている状態。
    /// </summary>
    Hovering,

    /// <summary>
    /// 左ボタン押下直後で、クリック確定かドラッグ開始かを判定待ちしている状態。
    /// </summary>
    PendingDrag,

    /// <summary>
    /// 任意矩形をドラッグまたはキーボード微調整で選択している状態。
    /// </summary>
    Dragging
}
