using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="DelayCountdownController"/> のカウントダウン進行・正規化・キャンセル制御に関する単体テストです。
/// </summary>
public sealed class DelayCountdownControllerTests
{
    /// <summary>
    /// 許可秒数（3 / 5 / 10 秒）でカウントダウンが進み、0 到達時に完了イベントが発火することを検証します。
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void Start_AllowedSeconds_CountsDownAndCompletes(int seconds)
    {
        var timer = new FakeCountdownTimer();
        using var controller = new DelayCountdownController(timer);
        int stateChangedCount = 0;
        int completedCount = 0;
        controller.StateChanged += (_, _) => stateChangedCount++;
        controller.Completed += (_, _) => completedCount++;

        int applied = controller.Start(seconds);

        Assert.Equal(seconds, applied);
        Assert.True(controller.IsRunning);
        Assert.True(timer.IsRunning);
        Assert.Equal(seconds, controller.RemainingSeconds);
        Assert.Equal(1.0, controller.Progress, precision: 6);

        for (int remaining = seconds - 1; remaining >= 1; remaining--)
        {
            timer.RaiseTick();
            Assert.True(controller.IsRunning);
            Assert.Equal(remaining, controller.RemainingSeconds);
            Assert.Equal((double)remaining / seconds, controller.Progress, precision: 6);
            Assert.Equal(0, completedCount);
        }

        timer.RaiseTick();

        Assert.False(controller.IsRunning);
        Assert.False(timer.IsRunning);
        Assert.Equal(0, controller.RemainingSeconds);
        Assert.Equal(0.0, controller.Progress, precision: 6);
        Assert.Equal(1, completedCount);
        Assert.Equal(seconds + 1, stateChangedCount);
    }

    /// <summary>
    /// 許可されていない秒数が指定された場合、既定の 3 秒へ正規化されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(30)]
    public void Start_DisallowedSeconds_NormalizesToDefaultThreeSeconds(int invalidSeconds)
    {
        var timer = new FakeCountdownTimer();
        using var controller = new DelayCountdownController(timer);

        int applied = controller.Start(invalidSeconds);

        Assert.Equal(3, applied);
        Assert.Equal(3, controller.TotalSeconds);
        Assert.Equal(3, controller.RemainingSeconds);
    }

    /// <summary>
    /// 進行中のキャンセルでタイマーが停止し、完了イベントは発火せずキャンセルイベントのみ発火することを検証します。
    /// </summary>
    [Fact]
    public void Cancel_WhileRunning_StopsTimerAndRaisesCancelledWithoutCompleted()
    {
        var timer = new FakeCountdownTimer();
        using var controller = new DelayCountdownController(timer);
        int completedCount = 0;
        int cancelledCount = 0;
        controller.Completed += (_, _) => completedCount++;
        controller.Cancelled += (_, _) => cancelledCount++;

        Assert.False(controller.Cancel());

        controller.Start(5);
        timer.RaiseTick();
        Assert.Equal(4, controller.RemainingSeconds);

        bool cancelled = controller.Cancel();

        Assert.True(cancelled);
        Assert.False(controller.IsRunning);
        Assert.False(timer.IsRunning);
        Assert.Equal(0, controller.RemainingSeconds);
        Assert.Equal(1, cancelledCount);
        Assert.Equal(0, completedCount);

        // キャンセル後にティックしても完了しない
        timer.RaiseTick();
        Assert.Equal(0, completedCount);
    }

    /// <summary>
    /// 進行中に別の秒数で Start を呼び出した場合、新しい秒数で安全に再開始されることを検証します。
    /// </summary>
    [Fact]
    public void Start_WhileAlreadyRunning_RestartsWithNewSeconds()
    {
        var timer = new FakeCountdownTimer();
        using var controller = new DelayCountdownController(timer);
        int completedCount = 0;
        controller.Completed += (_, _) => completedCount++;

        controller.Start(3);
        timer.RaiseTick();
        Assert.Equal(2, controller.RemainingSeconds);

        int restarted = controller.Start(10);

        Assert.Equal(10, restarted);
        Assert.True(controller.IsRunning);
        Assert.Equal(10, controller.TotalSeconds);
        Assert.Equal(10, controller.RemainingSeconds);
        Assert.Equal(0, completedCount);
    }

    private sealed class FakeCountdownTimer : ICountdownTimer
    {
        public event EventHandler? Tick;
        public bool IsRunning { get; private set; }

        public void Start(TimeSpan interval) => IsRunning = true;

        public void Stop() => IsRunning = false;

        public void RaiseTick() => Tick?.Invoke(this, EventArgs.Empty);

        public void Dispose() => IsRunning = false;
    }
}
