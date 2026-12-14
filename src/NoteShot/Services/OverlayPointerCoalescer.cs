namespace NoteShot.Services;

/// <summary>
/// 高頻度なマウス移動イベントの物理座標をフレーム単位で集約（コアレス）する状態管理クラスです。
/// </summary>
public sealed class OverlayPointerCoalescer
{
    private bool _hasPending;
    private int _pendingX;
    private int _pendingY;

    /// <summary>
    /// 次の描画フレームで適用待ちの座標が保留されているかを取得します。
    /// </summary>
    public bool HasPending => _hasPending;

    /// <summary>
    /// 最新のマウス物理座標を保留キューへ登録し、新たに描画フレーム購読の開始が必要かを返します。
    /// </summary>
    /// <param name="physicalX">イベントで観測された最新の物理 X 座標。</param>
    /// <param name="physicalY">イベントで観測された最新の物理 Y 座標。</param>
    /// <param name="currentX">現在オーバーレイへ反映済みの物理 X 座標。</param>
    /// <param name="currentY">現在オーバーレイへ反映済みの物理 Y 座標。</param>
    /// <returns>未保留状態から新たに保留へ遷移し、フレーム購読を開始すべき場合は <see langword="true"/>。</returns>
    public bool Enqueue(int physicalX, int physicalY, int currentX, int currentY)
    {
        if (!_hasPending && physicalX == currentX && physicalY == currentY)
        {
            return false;
        }

        _pendingX = physicalX;
        _pendingY = physicalY;

        if (_hasPending)
        {
            return false;
        }

        _hasPending = true;
        return true;
    }

    /// <summary>
    /// 保留中の最新座標を取り出して状態を解除し、現在座標から変化がある場合のみ更新対象として返します。
    /// </summary>
    /// <param name="currentX">現在オーバーレイへ反映済みの物理 X 座標。</param>
    /// <param name="currentY">現在オーバーレイへ反映済みの物理 Y 座標。</param>
    /// <param name="physicalX">取り出された最新の物理 X 座標。</param>
    /// <param name="physicalY">取り出された最新の物理 Y 座標。</param>
    /// <returns>現在座標と異なる有効な保留座標を取り出した場合は <see langword="true"/>。</returns>
    public bool TryConsume(int currentX, int currentY, out int physicalX, out int physicalY)
    {
        if (!_hasPending)
        {
            physicalX = currentX;
            physicalY = currentY;
            return false;
        }

        _hasPending = false;
        if (_pendingX == currentX && _pendingY == currentY)
        {
            physicalX = currentX;
            physicalY = currentY;
            return false;
        }

        physicalX = _pendingX;
        physicalY = _pendingY;
        return true;
    }

    /// <summary>
    /// 保留中の座標を破棄してアイドル状態へ戻します。
    /// </summary>
    public void Clear()
    {
        _hasPending = false;
    }
}
