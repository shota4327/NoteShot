namespace NoteShot.Services;

/// <summary>
/// ワークスペースウィンドウの自動フェードクローズに関する時間定数と一時停止・完了判定の純粋ロジックを提供します。
/// </summary>
public static class WorkspaceAutoHidePolicy
{
    /// <summary>
    /// ウィンドウを完全に不透明な状態で表示維持する時間（4 秒）。
    /// </summary>
    public static readonly TimeSpan DisplayDuration = TimeSpan.FromSeconds(4);

    /// <summary>
    /// ウィンドウを徐々に透明化（フェードアウト）するアニメーション時間（1 秒）。
    /// </summary>
    public static readonly TimeSpan FadeOutDuration = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 表示開始から自動で閉じるまでの合計時間（5 秒）。
    /// </summary>
    public static TimeSpan TotalDuration => DisplayDuration + FadeOutDuration;

    /// <summary>
    /// ユーザー操作中やピン留め・無効設定のため自動クローズおよびフェードアウトを一時停止すべきかを判定します。
    /// </summary>
    /// <param name="isMouseOver">マウスカーソルがウィンドウ上にあるか。</param>
    /// <param name="isContextMenuOpen">コンテキストメニューが開かれているか。</param>
    /// <param name="isRenaming">インライン名前変更の編集中であるか。</param>
    /// <param name="isDragging">ドラッグ＆ドロップや移動・リサイズ操作中であるか。</param>
    /// <param name="isAutoHideEnabled">自動フェードクローズ設定が有効であるか。</param>
    /// <param name="isPinned">ワークスペース上で一時ピン留めされているか。</param>
    /// <returns>一時停止すべき場合は <see langword="true"/>。</returns>
    public static bool ShouldPause(
        bool isMouseOver,
        bool isContextMenuOpen,
        bool isRenaming,
        bool isDragging,
        bool isAutoHideEnabled = true,
        bool isPinned = false)
    {
        return !isAutoHideEnabled
            || isPinned
            || isMouseOver
            || isContextMenuOpen
            || isRenaming
            || isDragging;
    }

    /// <summary>
    /// フェードアウトアニメーション完了時にウィンドウを実際に閉じてよいかを判定します。
    /// </summary>
    /// <param name="animationGeneration">アニメーション開始時の世代番号。</param>
    /// <param name="currentGeneration">現在の有効世代番号。</param>
    /// <param name="isVisible">ウィンドウが現在表示中であるか。</param>
    /// <param name="isPaused">操作中の一時停止条件に該当しているか。</param>
    /// <returns>自動で閉じてよい場合は <see langword="true"/>。</returns>
    public static bool CanCompleteAutoHide(
        int animationGeneration,
        int currentGeneration,
        bool isVisible,
        bool isPaused)
    {
        return animationGeneration == currentGeneration && isVisible && !isPaused;
    }
}
