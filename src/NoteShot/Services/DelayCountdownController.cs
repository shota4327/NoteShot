using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 遅延カウントダウン制御用の 1 秒周期タイマー抽象インターフェースです。
/// </summary>
public interface ICountdownTimer : IDisposable
{
    /// <summary>
    /// 指定間隔ごとに発生します。
    /// </summary>
    event EventHandler? Tick;

    /// <summary>
    /// タイマーが稼働中であるかを取得します。
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// 指定した間隔でタイマーを開始します。
    /// </summary>
    /// <param name="interval">ティック間隔。</param>
    void Start(TimeSpan interval);

    /// <summary>
    /// タイマーを停止します。
    /// </summary>
    void Stop();
}

/// <summary>
/// 遅延キャプチャの残り秒数・進捗・完了・キャンセル状態を決定的に管理するコントローラーです。
/// </summary>
public sealed class DelayCountdownController : IDisposable
{
    private readonly ICountdownTimer _timer;
    private bool _disposed;

    /// <summary>
    /// <see cref="DelayCountdownController"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="timer">秒カウントダウンを駆動するタイマー実装。</param>
    public DelayCountdownController(ICountdownTimer timer)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _timer.Tick += OnTimerTick;
    }

    /// <summary>カウントダウン状態（残り秒数・稼働状態）が変化したときに発生します。</summary>
    public event EventHandler? StateChanged;

    /// <summary>カウントダウンが 0 に到達して完了したときに発生します。</summary>
    public event EventHandler? Completed;

    /// <summary>進行中のカウントダウンがキャンセルされたときに発生します。</summary>
    public event EventHandler? Cancelled;

    /// <summary>現在カウントダウン中であるかを取得します。</summary>
    public bool IsRunning { get; private set; }

    /// <summary>現在のカウントダウン総秒数（3 / 5 / 10 秒）を取得します。</summary>
    public int TotalSeconds { get; private set; }

    /// <summary>現在の残り秒数を取得します。</summary>
    public int RemainingSeconds { get; private set; }

    /// <summary>現在の進捗率（1.0 → 0.0、停止時は 0.0）を取得します。</summary>
    public double Progress => IsRunning && TotalSeconds > 0
        ? Math.Clamp((double)RemainingSeconds / TotalSeconds, 0.0, 1.0)
        : 0.0;

    /// <summary>
    /// 指定された秒数（3 / 5 / 10 秒に正規化）でカウントダウンを開始します。既に進行中の場合は再開始します。
    /// </summary>
    /// <param name="delaySeconds">待機秒数。</param>
    /// <returns>正規化後に適用されたカウントダウン秒数。</returns>
    public int Start(int delaySeconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _timer.Stop();
        int normalizedSeconds = AppSettings.NormalizeDelaySeconds(delaySeconds);

        TotalSeconds = normalizedSeconds;
        RemainingSeconds = normalizedSeconds;
        IsRunning = true;

        StateChanged?.Invoke(this, EventArgs.Empty);
        _timer.Start(TimeSpan.FromSeconds(1));
        return normalizedSeconds;
    }

    /// <summary>
    /// 進行中のカウントダウンをキャンセルします。
    /// </summary>
    /// <returns>実際に進行中からキャンセルされた場合は <see langword="true"/>。</returns>
    public bool Cancel()
    {
        if (!IsRunning)
        {
            return false;
        }

        _timer.Stop();
        IsRunning = false;
        RemainingSeconds = 0;

        StateChanged?.Invoke(this, EventArgs.Empty);
        Cancelled?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _timer.Dispose();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (!IsRunning || _disposed)
        {
            return;
        }

        RemainingSeconds = Math.Max(0, RemainingSeconds - 1);
        if (RemainingSeconds > 0)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        _timer.Stop();
        IsRunning = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
        Completed?.Invoke(this, EventArgs.Empty);
    }
}
