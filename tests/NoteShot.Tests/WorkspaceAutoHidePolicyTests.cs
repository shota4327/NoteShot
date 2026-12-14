using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceAutoHidePolicy"/> の自動クローズ時間定数および一時停止・完了判定に関する単体テストです。
/// </summary>
public sealed class WorkspaceAutoHidePolicyTests
{
    /// <summary>
    /// 表示時間 4 秒、フェードアウト時間 1 秒、合計 5 秒のタイミング定義を検証します。
    /// </summary>
    [Fact]
    public void TimingConstants_MatchExpectedDurations()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), WorkspaceAutoHidePolicy.DisplayDuration);
        Assert.Equal(TimeSpan.FromSeconds(1), WorkspaceAutoHidePolicy.FadeOutDuration);
        Assert.Equal(TimeSpan.FromSeconds(5), WorkspaceAutoHidePolicy.TotalDuration);
    }

    /// <summary>
    /// ホバー・コンテキストメニュー・リネーム・ドラッグのいずれかが有効な場合は一時停止判定となることを検証します。
    /// </summary>
    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, false, false, true, true)]
    [InlineData(true, true, true, true, true)]
    public void ShouldPause_ReturnsTrueWhenAnyInteractionIsActive(
        bool isMouseOver,
        bool isContextMenuOpen,
        bool isRenaming,
        bool isDragging,
        bool expected)
    {
        bool paused = WorkspaceAutoHidePolicy.ShouldPause(
            isMouseOver,
            isContextMenuOpen,
            isRenaming,
            isDragging);

        Assert.Equal(expected, paused);
    }

    /// <summary>
    /// 自動クローズ設定が無効またはピン留めされている場合は、他の操作中フラグがすべて false でも一時停止判定となることを検証します。
    /// </summary>
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, true, true)]
    public void ShouldPause_ReturnsTrueWhenAutoHideDisabledOrPinned(
        bool isAutoHideEnabled,
        bool isPinned,
        bool expected)
    {
        bool paused = WorkspaceAutoHidePolicy.ShouldPause(
            isMouseOver: false,
            isContextMenuOpen: false,
            isRenaming: false,
            isDragging: false,
            isAutoHideEnabled: isAutoHideEnabled,
            isPinned: isPinned);

        Assert.Equal(expected, paused);
    }

    /// <summary>
    /// フェード世代が一致し、表示中かつ一時停止中でない場合のみ自動クローズが完了許可されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(2, 2, true, false, true)]
    [InlineData(1, 2, true, false, false)]
    [InlineData(2, 2, false, false, false)]
    [InlineData(2, 2, true, true, false)]
    public void CanCompleteAutoHide_ValidatesGenerationVisibilityAndPauseState(
        int animationGeneration,
        int currentGeneration,
        bool isVisible,
        bool isPaused,
        bool expected)
    {
        bool canComplete = WorkspaceAutoHidePolicy.CanCompleteAutoHide(
            animationGeneration,
            currentGeneration,
            isVisible,
            isPaused);

        Assert.Equal(expected, canComplete);
    }
}
