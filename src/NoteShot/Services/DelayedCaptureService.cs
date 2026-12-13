using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.ViewModels;
using NoteShot.Views;

namespace NoteShot.Services;

/// <summary>
/// 遅延キャプチャのカウントダウン表示・キャンセル・完了後撮影トリガーを統合管理するサービスインターフェースです。
/// </summary>
public interface IDelayedCaptureService : IDisposable
{
    /// <summary>
    /// 現在遅延カウントダウンが稼働中であるかを取得します。
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// 指定された秒数（3 / 5 / 10 秒）で遅延キャプチャのカウントダウンを開始します。既に稼働中の場合は新しい秒数で再開始します。
    /// </summary>
    /// <param name="delaySeconds">待機秒数。</param>
    /// <param name="onCompleted">カウントダウン完了後に実行する撮影アクション。</param>
    void Start(int delaySeconds, Action onCompleted);

    /// <summary>
    /// 稼働中であればキャンセルし、未稼働であれば指定秒数で遅延キャプチャを開始します（ホットキー用トグル）。
    /// </summary>
    /// <param name="delaySeconds">待機秒数。</param>
    /// <param name="onCompleted">カウントダウン完了後に実行する撮影アクション。</param>
    void StartOrCancel(int delaySeconds, Action onCompleted);

    /// <summary>
    /// 稼働中の遅延カウントダウンおよび完了後の撮影予約をキャンセルします。
    /// </summary>
    void Cancel();
}

/// <summary>
/// 非アクティブ・クリック透過カウントダウンウィンドウを用いた遅延キャプチャ制御サービスです。
/// </summary>
public sealed class DelayedCaptureService : IDelayedCaptureService
{
    private const int PostCloseCaptureDelayMilliseconds = 60;

    private readonly DpiCoordinateService _dpiCoordinateService;
    private readonly DelayCountdownController _controller;
    private readonly DelayCountdownViewModel _viewModel = new();
    private readonly DispatcherTimer _postCloseCaptureTimer;
    private DelayCountdownWindow? _currentWindow;
    private Action? _pendingCaptureAction;
    private int _sessionGeneration;
    private int _expectedCaptureGeneration;
    private bool _disposed;

    /// <summary>
    /// <see cref="DelayedCaptureService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="dpiCoordinateService">モニター配置解決用の DPI 座標サービス。</param>
    public DelayedCaptureService(DpiCoordinateService dpiCoordinateService)
    {
        _dpiCoordinateService = dpiCoordinateService ?? throw new ArgumentNullException(nameof(dpiCoordinateService));

        _controller = new DelayCountdownController(new DispatcherCountdownTimer());
        _controller.StateChanged += OnControllerStateChanged;
        _controller.Completed += OnControllerCompleted;
        _controller.Cancelled += OnControllerCancelled;

        _postCloseCaptureTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(PostCloseCaptureDelayMilliseconds)
        };
        _postCloseCaptureTimer.Tick += OnPostCloseCaptureTimerTick;
    }

    /// <inheritdoc />
    public bool IsRunning => _controller.IsRunning;

    /// <inheritdoc />
    public void Start(int delaySeconds, Action onCompleted)
    {
        ArgumentNullException.ThrowIfNull(onCompleted);
        if (_disposed)
        {
            return;
        }

        RunOnUiThread(() => StartCore(delaySeconds, onCompleted));
    }

    /// <inheritdoc />
    public void StartOrCancel(int delaySeconds, Action onCompleted)
    {
        ArgumentNullException.ThrowIfNull(onCompleted);
        if (_disposed)
        {
            return;
        }

        RunOnUiThread(() =>
        {
            if (_controller.IsRunning)
            {
                CancelCore();
                return;
            }

            StartCore(delaySeconds, onCompleted);
        });
    }

    /// <inheritdoc />
    public void Cancel()
    {
        if (_disposed)
        {
            return;
        }

        RunOnUiThread(CancelCore);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sessionGeneration++;
        _postCloseCaptureTimer.Stop();
        _postCloseCaptureTimer.Tick -= OnPostCloseCaptureTimerTick;

        _controller.StateChanged -= OnControllerStateChanged;
        _controller.Completed -= OnControllerCompleted;
        _controller.Cancelled -= OnControllerCancelled;
        _controller.Dispose();

        _pendingCaptureAction = null;
        CloseCurrentWindow();
    }

    private void StartCore(int delaySeconds, Action onCompleted)
    {
        if (_disposed)
        {
            return;
        }

        CancelCore();

        MonitorInfo? targetMonitor = ResolveTargetMonitor();
        _pendingCaptureAction = onCompleted;
        _sessionGeneration++;

        int normalizedSeconds = _controller.Start(delaySeconds);
        _viewModel.UpdateState(normalizedSeconds, normalizedSeconds);

        if (targetMonitor is not null)
        {
            ShowCountdownWindow(targetMonitor);
        }
    }

    private void CancelCore()
    {
        _sessionGeneration++;
        _postCloseCaptureTimer.Stop();
        _pendingCaptureAction = null;
        _controller.Cancel();
        CloseCurrentWindow();
    }

    private void OnControllerStateChanged(object? sender, EventArgs e)
    {
        _viewModel.UpdateState(_controller.RemainingSeconds, _controller.TotalSeconds);
    }

    private void OnControllerCompleted(object? sender, EventArgs e)
    {
        CloseCurrentWindow();
        if (_disposed || _pendingCaptureAction is null)
        {
            return;
        }

        // カウントダウンウィンドウの非表示が DWM コンポジタへ反映された後に画面凍結撮影を開始する
        _expectedCaptureGeneration = _sessionGeneration;
        _postCloseCaptureTimer.Stop();
        _postCloseCaptureTimer.Start();
    }

    private void OnControllerCancelled(object? sender, EventArgs e)
    {
        CloseCurrentWindow();
    }

    private void OnPostCloseCaptureTimerTick(object? sender, EventArgs e)
    {
        _postCloseCaptureTimer.Stop();
        if (_disposed || _expectedCaptureGeneration != _sessionGeneration)
        {
            return;
        }

        Action? action = _pendingCaptureAction;
        _pendingCaptureAction = null;
        action?.Invoke();
    }

    private void ShowCountdownWindow(MonitorInfo targetMonitor)
    {
        CloseCurrentWindow();

        var window = new DelayCountdownWindow(_viewModel, targetMonitor);
        window.Closed += OnCountdownWindowClosed;
        _currentWindow = window;
        window.Show();
    }

    private void CloseCurrentWindow()
    {
        if (_currentWindow is null)
        {
            return;
        }

        DelayCountdownWindow previous = _currentWindow;
        _currentWindow = null;
        previous.Closed -= OnCountdownWindowClosed;
        previous.CloseImmediately();
    }

    private void OnCountdownWindowClosed(object? sender, EventArgs e)
    {
        if (sender is DelayCountdownWindow closedWindow)
        {
            closedWindow.Closed -= OnCountdownWindowClosed;
            if (ReferenceEquals(_currentWindow, closedWindow))
            {
                _currentWindow = null;
            }
        }
    }

    private MonitorInfo? ResolveTargetMonitor()
    {
        if (_dpiCoordinateService.GetCursorMonitor() is { } cursorMonitor)
        {
            return cursorMonitor;
        }

        IReadOnlyList<MonitorInfo> monitors = _dpiCoordinateService.GetMonitors();
        return monitors.FirstOrDefault(static m => m.IsPrimary) ?? monitors.FirstOrDefault();
    }

    private static void RunOnUiThread(Action action)
    {
        Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(action);
            return;
        }

        action();
    }

    private sealed class DispatcherCountdownTimer : ICountdownTimer
    {
        private readonly DispatcherTimer _timer;
        private bool _disposed;

        public DispatcherCountdownTimer()
        {
            _timer = new DispatcherTimer(DispatcherPriority.Send);
            _timer.Tick += OnDispatcherTick;
        }

        public event EventHandler? Tick;

        public bool IsRunning => _timer.IsEnabled;

        public void Start(TimeSpan interval)
        {
            if (_disposed)
            {
                return;
            }

            _timer.Interval = interval;
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _timer.Stop();
            _timer.Tick -= OnDispatcherTick;
        }

        private void OnDispatcherTick(object? sender, EventArgs e)
        {
            Tick?.Invoke(this, EventArgs.Empty);
        }
    }
}
