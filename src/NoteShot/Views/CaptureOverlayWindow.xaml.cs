using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.Native;
using NoteShot.Services;
using NoteShot.ViewModels;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace NoteShot.Views;

/// <summary>
/// 画面凍結方式による任意領域選択およびウィンドウ/UI要素ハイライト表示を提供する全画面オーバーレイウィンドウです。
/// </summary>
public partial class CaptureOverlayWindow : Window
{
    private readonly CaptureOverlayViewModel _viewModel;
    private readonly MagnifierImageBuilder _magnifierBuilder;
    private readonly IWindowRegionDetector _windowRegionDetector;
    private CancellationTokenSource? _uiAutomationCts;
    private bool _isApplyingBounds;
    private bool _isRightClickPending;
    private bool _isClosed;

    /// <summary>
    /// <see cref="CaptureOverlayWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public CaptureOverlayWindow(
        BitmapSource snapshot,
        CaptureOverlayViewModel viewModel,
        MagnifierImageBuilder magnifierBuilder,
        IWindowRegionDetector windowRegionDetector)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _magnifierBuilder = magnifierBuilder ?? throw new ArgumentNullException(nameof(magnifierBuilder));
        _windowRegionDetector = windowRegionDetector ?? throw new ArgumentNullException(nameof(windowRegionDetector));

        InitializeComponent();

        DataContext = _viewModel;
        SnapshotImage.Source = snapshot;
        MagnifierImage.Source = _magnifierBuilder.MagnifierBitmap;

        _viewModel.CloseRequested += OnViewModelCloseRequested;
        _viewModel.CursorMoveRequested += OnViewModelCursorMoveRequested;

        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
        MouseLeftButtonDown += OnOverlayMouseLeftButtonDown;
        MouseMove += OnOverlayMouseMove;
        MouseLeftButtonUp += OnOverlayMouseLeftButtonUp;
        MouseRightButtonDown += OnOverlayMouseRightButtonDown;
        MouseRightButtonUp += OnOverlayMouseRightButtonUp;
        MouseWheel += OnOverlayMouseWheel;
        ContextMenuOpening += OnOverlayContextMenuOpening;
        KeyDown += OnOverlayKeyDown;
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyVirtualBoundsWithSetWindowPos();
        UpdateDpiScaleFromVisualTree();
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_isClosed)
        {
            return;
        }

        // 混在 DPI 環境で WM_DPICHANGED による意図しないウィンドウ縮小を防ぎ、仮想デスクトップ物理座標へ再配置する
        ApplyVirtualBoundsWithSetWindowPos();
        _viewModel.UpdateWindowDpiScale(newDpi.DpiScaleX, newDpi.DpiScaleY);
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        ApplyVirtualBoundsWithSetWindowPos();
        UpdateDpiScaleFromVisualTree();

        Activate();
        Focus();

        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        UpdatePointerAndMagnifier(cx, cy);
        StartUiAutomationScan();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        _uiAutomationCts?.Cancel();
        _uiAutomationCts?.Dispose();
        _uiAutomationCts = null;

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        _viewModel.CloseRequested -= OnViewModelCloseRequested;
        _viewModel.CursorMoveRequested -= OnViewModelCursorMoveRequested;

        Loaded -= OnWindowLoaded;
        Closed -= OnWindowClosed;
        MouseLeftButtonDown -= OnOverlayMouseLeftButtonDown;
        MouseMove -= OnOverlayMouseMove;
        MouseLeftButtonUp -= OnOverlayMouseLeftButtonUp;
        MouseRightButtonDown -= OnOverlayMouseRightButtonDown;
        MouseRightButtonUp -= OnOverlayMouseRightButtonUp;
        MouseWheel -= OnOverlayMouseWheel;
        ContextMenuOpening -= OnOverlayContextMenuOpening;
        KeyDown -= OnOverlayKeyDown;
    }

    private void OnViewModelCloseRequested(object? sender, EventArgs e)
    {
        if (_isClosed)
        {
            return;
        }

        DialogResult = _viewModel.ConfirmedRegion is { IsEmpty: false };
        Close();
    }

    private void OnViewModelCursorMoveRequested(object? sender, (int X, int Y) position)
    {
        if (_isClosed)
        {
            return;
        }

        CaptureNativeMethods.SetCursorPos(position.X, position.Y);
        string hex = _magnifierBuilder.Update(position.X, position.Y);
        _viewModel.UpdateCenterPixelHex(hex);
    }

    private void OnOverlayMouseLeftButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        _viewModel.BeginPointerPress(cx, cy);
        CaptureMouse();
        e.Handled = true;
    }

    private void OnOverlayMouseMove(object sender, WpfMouseEventArgs e)
    {
        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        if (cx == _viewModel.CursorPhysicalX && cy == _viewModel.CursorPhysicalY)
        {
            return;
        }

        UpdatePointerAndMagnifier(cx, cy);
    }

    private void OnOverlayMouseLeftButtonUp(object sender, WpfMouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        _viewModel.CompletePointerRelease(cx, cy);
        e.Handled = true;
    }

    private void OnOverlayMouseRightButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        // WM_RBUTTONUP / WM_CONTEXTMENU が背面のデスクトップや他アプリへ貫通しないよう押下時点では閉じず捕捉する
        _isRightClickPending = true;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnOverlayMouseRightButtonUp(object sender, WpfMouseButtonEventArgs e)
    {
        e.Handled = true;
        if (IsMouseCaptured && Mouse.LeftButton != MouseButtonState.Pressed)
        {
            ReleaseMouseCapture();
        }

        if (!_isRightClickPending)
        {
            return;
        }

        _isRightClickPending = false;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_isClosed)
            {
                _viewModel.HandleRightClick();
            }
        });
    }

    private void OnOverlayContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
    }

    private void OnOverlayMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta > 0)
        {
            _viewModel.CycleHighlightedRegion(1);
        }
        else if (e.Delta < 0)
        {
            _viewModel.CycleHighlightedRegion(-1);
        }

        e.Handled = true;
    }

    private void OnOverlayKeyDown(object sender, WpfKeyEventArgs e)
    {
        bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.Cancel();
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Space:
                _viewModel.ConfirmCurrentHighlight();
                e.Handled = true;
                break;
            case Key.Tab:
                _viewModel.CycleHighlightedRegion(isShift ? -1 : 1);
                e.Handled = true;
                break;
            case Key.Left:
                _viewModel.HandleArrowKey(-1, 0, isShift);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.HandleArrowKey(0, -1, isShift);
                e.Handled = true;
                break;
            case Key.Right:
                _viewModel.HandleArrowKey(1, 0, isShift);
                e.Handled = true;
                break;
            case Key.Down:
                _viewModel.HandleArrowKey(0, 1, isShift);
                e.Handled = true;
                break;
        }
    }

    private void OnHudElementSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.UpdateHudElementSizes(
            HudBadge.ActualWidth,
            HudBadge.ActualHeight,
            HintBar.ActualWidth,
            HintBar.ActualHeight);
    }

    private void UpdatePointerAndMagnifier(int physicalX, int physicalY)
    {
        _viewModel.UpdatePointerPosition(physicalX, physicalY);
        string hex = _magnifierBuilder.Update(_viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY);
        _viewModel.UpdateCenterPixelHex(hex);
    }

    private void ApplyVirtualBoundsWithSetWindowPos()
    {
        if (_isApplyingBounds)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        _isApplyingBounds = true;
        try
        {
            PixelRect bounds = _viewModel.VirtualScreenBounds;
            CaptureNativeMethods.SetWindowPos(
                hwnd,
                CaptureNativeMethods.HwndTopMost,
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height,
                CaptureNativeMethods.SwpNoActivate | CaptureNativeMethods.SwpShowWindow);
        }
        finally
        {
            _isApplyingBounds = false;
        }
    }

    private void UpdateDpiScaleFromVisualTree()
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        _viewModel.UpdateWindowDpiScale(dpi.DpiScaleX, dpi.DpiScaleY);
    }

    private (int X, int Y) GetCurrentPhysicalCursorPosition()
    {
        if (CaptureNativeMethods.GetCursorPos(out CaptureNativeMethods.NativePoint point))
        {
            return (point.X, point.Y);
        }

        return (_viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY);
    }

    private void StartUiAutomationScan()
    {
        nint ownHwnd = new WindowInteropHelper(this).Handle;
        IReadOnlyList<DetectedRegion> topWindows = _viewModel.InitialTopLevelWindows
            .Where(r => r.OwnerWindowHandle != ownHwnd)
            .ToList();

        if (topWindows.Count == 0)
        {
            return;
        }

        _uiAutomationCts = new CancellationTokenSource();
        CancellationToken token = _uiAutomationCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<DetectedRegion> uiRegions = await _windowRegionDetector
                    .DetectUiAutomationRegionsAsync(topWindows, _viewModel.VirtualScreenBounds, token)
                    .ConfigureAwait(false);

                if (!token.IsCancellationRequested && uiRegions.Count > 0)
                {
                    await Dispatcher.BeginInvoke(() =>
                    {
                        if (!_isClosed)
                        {
                            _viewModel.MergeDetectedRegions(uiRegions);
                        }
                    });
                }
            }
            catch (OperationCanceledException)
            {
                // オーバーレイ終了時の正常キャンセル
            }
            catch
            {
                // UI Automation 例外で常駐アプリが落ちないように抑止する
            }
        }, token);
    }
}
