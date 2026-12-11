using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using NoteShot.ViewModels;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfWindow = System.Windows.Window;

namespace NoteShot.Views;

/// <summary>
/// 撮影完了時に画面右下へ控えめに表示されるプレビューおよび QR コード操作用トーストウィンドウです。
/// </summary>
public partial class ToastWindow : WpfWindow
{
    private const double ToastCardWidthDip = 376.0;
    private const double OuterShadowMarginDip = 8.0;
    private const double FallbackCardHeightDip = 128.0;
    private static readonly TimeSpan FadeInDuration = TimeSpan.FromMilliseconds(160);
    private static readonly TimeSpan FadeOutDuration = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan MinimumResumeDuration = TimeSpan.FromMilliseconds(500);

    private readonly ToastViewModel _viewModel;
    private readonly MonitorInfo _targetMonitor;
    private readonly DispatcherTimer _autoCloseTimer;
    private TimeSpan _remainingDuration;
    private DateTime _timerStartedUtc;
    private bool _isClosing;
    private bool _isClosed;

    /// <summary>
    /// <see cref="ToastWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="viewModel">トースト表示状態と操作コマンドを提供する ViewModel。</param>
    /// <param name="targetMonitor">配置基準となる対象モニター情報。</param>
    public ToastWindow(ToastViewModel viewModel, MonitorInfo targetMonitor)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _targetMonitor = targetMonitor ?? throw new ArgumentNullException(nameof(targetMonitor));
        _remainingDuration = _viewModel.AutoCloseDuration;

        InitializeComponent();
        DataContext = _viewModel;

        _autoCloseTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = _remainingDuration
        };
        _autoCloseTimer.Tick += OnAutoCloseTimerTick;

        _viewModel.CloseRequested += OnViewModelCloseRequested;
        Loaded += OnWindowLoaded;
        SizeChanged += OnWindowSizeChanged;
        MouseEnter += OnToastMouseEnter;
        MouseLeave += OnToastMouseLeave;
        Closed += OnWindowClosed;
    }

    /// <summary>
    /// フェードアウトを待たず、即座にトーストウィンドウを閉じます（差し替え表示・終了時用）。
    /// </summary>
    public void CloseImmediately()
    {
        if (_isClosed)
        {
            return;
        }

        _isClosing = true;
        _autoCloseTimer.Stop();
        BeginAnimation(OpacityProperty, null);
        Close();
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyToolWindowExtendedStyle();
        ApplyPlacementWithSetWindowPos();
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (!_isClosed)
        {
            ApplyPlacementWithSetWindowPos();
        }
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        ApplyPlacementWithSetWindowPos();
        StartFadeInAnimation();
        StartAutoCloseTimer();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isClosed && IsLoaded)
        {
            ApplyPlacementWithSetWindowPos();
        }
    }

    private void OnToastMouseEnter(object sender, WpfMouseEventArgs e)
    {
        if (_isClosed || _isClosing || !_autoCloseTimer.IsEnabled)
        {
            return;
        }

        _autoCloseTimer.Stop();
        TimeSpan elapsed = DateTime.UtcNow - _timerStartedUtc;
        TimeSpan remaining = _remainingDuration - elapsed;
        _remainingDuration = remaining > MinimumResumeDuration ? remaining : MinimumResumeDuration;
    }

    private void OnToastMouseLeave(object sender, WpfMouseEventArgs e)
    {
        if (_isClosed || _isClosing)
        {
            return;
        }

        StartAutoCloseTimer();
    }

    private void OnAutoCloseTimerTick(object? sender, EventArgs e)
    {
        RequestAnimatedClose();
    }

    private void OnViewModelCloseRequested(object? sender, EventArgs e)
    {
        RequestAnimatedClose();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        _isClosing = true;
        _autoCloseTimer.Stop();
        _autoCloseTimer.Tick -= OnAutoCloseTimerTick;

        _viewModel.CloseRequested -= OnViewModelCloseRequested;
        Loaded -= OnWindowLoaded;
        SizeChanged -= OnWindowSizeChanged;
        MouseEnter -= OnToastMouseEnter;
        MouseLeave -= OnToastMouseLeave;
        Closed -= OnWindowClosed;
    }

    private void ApplyToolWindowExtendedStyle()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        int currentStyle = CaptureNativeMethods.GetWindowLongW(hwnd, CaptureNativeMethods.GwlExStyle);
        CaptureNativeMethods.SetWindowLongW(
            hwnd,
            CaptureNativeMethods.GwlExStyle,
            currentStyle | CaptureNativeMethods.WsExToolWindow);
    }

    private void ApplyPlacementWithSetWindowPos()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        double widthDip = ActualWidth > 0 ? ActualWidth : ToastCardWidthDip;
        double heightDip = ActualHeight > 0 ? ActualHeight : FallbackCardHeightDip;
        // 影領域分の外側余白を差し引いてカード本体が既定マージン位置に揃うよう調整する
        double effectiveMarginDip = Math.Max(0.0, ToastPositionCalculator.DefaultMarginDip - OuterShadowMarginDip);

        PixelRect placement = ToastPositionCalculator.CalculateBottomRightPlacement(
            _targetMonitor,
            widthDip,
            heightDip,
            effectiveMarginDip);

        if (placement.IsEmpty)
        {
            return;
        }

        CaptureNativeMethods.SetWindowPos(
            hwnd,
            CaptureNativeMethods.HwndTopMost,
            placement.X,
            placement.Y,
            0,
            0,
            CaptureNativeMethods.SwpNoSize | CaptureNativeMethods.SwpNoActivate);
    }

    private void StartAutoCloseTimer()
    {
        _timerStartedUtc = DateTime.UtcNow;
        _autoCloseTimer.Interval = _remainingDuration;
        _autoCloseTimer.Start();
    }

    private void StartFadeInAnimation()
    {
        var animation = new DoubleAnimation(0.0, 1.0, FadeInDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(OpacityProperty, animation);
    }

    private void RequestAnimatedClose()
    {
        if (_isClosed || _isClosing)
        {
            return;
        }

        _isClosing = true;
        _autoCloseTimer.Stop();

        var fadeOut = new DoubleAnimation(Opacity, 0.0, FadeOutDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (!_isClosed)
            {
                Close();
            }
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }
}
