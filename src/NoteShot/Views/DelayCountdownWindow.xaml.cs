using System.Windows;
using System.Windows.Interop;
using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using NoteShot.ViewModels;
using WpfWindow = System.Windows.Window;

namespace NoteShot.Views;

/// <summary>
/// フォーカスを奪わずマウス操作も透過する、遅延キャプチャ用の最前面カウントダウンバッジウィンドウです。
/// </summary>
public partial class DelayCountdownWindow : WpfWindow
{
    private const double BadgeWidthDip = 180.0;
    private const double OuterShadowMarginDip = 8.0;
    private const double FallbackBadgeHeightDip = 120.0;

    private readonly MonitorInfo _targetMonitor;
    private bool _isClosed;

    /// <summary>
    /// <see cref="DelayCountdownWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="viewModel">カウントダウン表示用 ViewModel。</param>
    /// <param name="targetMonitor">配置基準となる対象モニター情報。</param>
    public DelayCountdownWindow(DelayCountdownViewModel viewModel, MonitorInfo targetMonitor)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _targetMonitor = targetMonitor ?? throw new ArgumentNullException(nameof(targetMonitor));

        InitializeComponent();
        DataContext = viewModel;

        Loaded += OnWindowLoaded;
        SizeChanged += OnWindowSizeChanged;
        Closed += OnWindowClosed;
    }

    /// <summary>
    /// バッジウィンドウを即座に閉じます。
    /// </summary>
    public void CloseImmediately()
    {
        if (_isClosed)
        {
            return;
        }

        _isClosed = true;
        Close();
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNonIntrusiveExtendedStyles();
        ApplyPlacementWithSetWindowPos();
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(System.Windows.DpiScale oldDpi, System.Windows.DpiScale newDpi)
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
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isClosed && IsLoaded)
        {
            ApplyPlacementWithSetWindowPos();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        Loaded -= OnWindowLoaded;
        SizeChanged -= OnWindowSizeChanged;
        Closed -= OnWindowClosed;
    }

    private void ApplyNonIntrusiveExtendedStyles()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        int currentStyle = CaptureNativeMethods.GetWindowLongW(hwnd, CaptureNativeMethods.GwlExStyle);
        int nextStyle = currentStyle
            | CaptureNativeMethods.WsExToolWindow
            | CaptureNativeMethods.WsExTransparent
            | CaptureNativeMethods.WsExNoActivate;

        CaptureNativeMethods.SetWindowLongW(hwnd, CaptureNativeMethods.GwlExStyle, nextStyle);
    }

    private void ApplyPlacementWithSetWindowPos()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        double widthDip = ActualWidth > 0 ? ActualWidth : BadgeWidthDip;
        double heightDip = ActualHeight > 0 ? ActualHeight : FallbackBadgeHeightDip;
        double effectiveMarginDip = Math.Max(0.0, DelayCountdownPositionCalculator.DefaultMarginDip - OuterShadowMarginDip);

        PixelRect placement = DelayCountdownPositionCalculator.CalculateTopRightPlacement(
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
}
