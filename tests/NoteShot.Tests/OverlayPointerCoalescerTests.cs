using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="OverlayPointerCoalescer"/> の高頻度座標集約および不要更新抑止を検証する単体テストです。
/// </summary>
public sealed class OverlayPointerCoalescerTests
{
    /// <summary>
    /// アイドル状態で現在位置と同一座標が渡された場合はフレーム購読を予約しないことを検証します。
    /// </summary>
    [Fact]
    public void Enqueue_SameAsCurrentWhenIdle_DoesNotScheduleFrame()
    {
        var coalescer = new OverlayPointerCoalescer();

        bool shouldAttach = coalescer.Enqueue(100, 200, currentX: 100, currentY: 200);

        Assert.False(shouldAttach);
        Assert.False(coalescer.HasPending);
        Assert.False(coalescer.TryConsume(100, 200, out _, out _));
    }

    /// <summary>
    /// 連続した高頻度移動は初回のみフレーム予約を返し、消費時に最新座標のみが取り出されることを検証します。
    /// </summary>
    [Fact]
    public void Enqueue_HighFrequencyMoves_CoalescesToLatestCoordinateInSingleConsume()
    {
        var coalescer = new OverlayPointerCoalescer();

        Assert.True(coalescer.Enqueue(101, 200, currentX: 100, currentY: 200));
        Assert.False(coalescer.Enqueue(110, 210, currentX: 100, currentY: 200));
        Assert.False(coalescer.Enqueue(125, 230, currentX: 100, currentY: 200));
        Assert.True(coalescer.HasPending);

        bool consumed = coalescer.TryConsume(100, 200, out int px, out int py);

        Assert.True(consumed);
        Assert.Equal((125, 230), (px, py));
        Assert.False(coalescer.HasPending);
    }

    /// <summary>
    /// 同一フレーム内で元の座標へ戻った場合は消費時に更新スキップとなることを検証します。
    /// </summary>
    [Fact]
    public void TryConsume_RoundTripBackToCurrentCoordinate_SkipsUpdate()
    {
        var coalescer = new OverlayPointerCoalescer();
        Assert.True(coalescer.Enqueue(110, 205, currentX: 100, currentY: 200));
        Assert.False(coalescer.Enqueue(100, 200, currentX: 100, currentY: 200));

        bool consumed = coalescer.TryConsume(100, 200, out _, out _);

        Assert.False(consumed);
        Assert.False(coalescer.HasPending);
    }

    /// <summary>
    /// Clear 呼び出しで保留中の座標が破棄されることを検証します。
    /// </summary>
    [Fact]
    public void Clear_DiscardsPendingCoordinate()
    {
        var coalescer = new OverlayPointerCoalescer();
        Assert.True(coalescer.Enqueue(150, 260, currentX: 100, currentY: 200));

        coalescer.Clear();

        Assert.False(coalescer.HasPending);
        Assert.False(coalescer.TryConsume(100, 200, out _, out _));
    }
}
