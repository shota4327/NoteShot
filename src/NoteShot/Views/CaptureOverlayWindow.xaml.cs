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
    private readonly OverlayPointerCoalescer _pointerCoalescer = new();
    private CancellationTokenSource? _uiAutomationCts;
    private bool _isApplyingBounds;
    private bool _isRightClickPending;
    private bool _isRenderingSubscribed;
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
        KeyUp += OnOverlayKeyUp;
        Deactivated += OnWindowDeactivated;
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
        ClearPendingPointerMove();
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
        KeyUp -= OnOverlayKeyUp;
        Deactivated -= OnWindowDeactivated;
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

        ClearPendingPointerMove();
        CaptureNativeMethods.SetCursorPos(position.X, position.Y);
        _magnifierBuilder.Update(position.X, position.Y);
    }

    private void OnOverlayMouseLeftButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        ClearPendingPointerMove();
        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        if (cx != _viewModel.CursorPhysicalX || cy != _viewModel.CursorPhysicalY)
        {
            UpdatePointerAndMagnifier(cx, cy);
        }

        _viewModel.BeginPointerPress(cx, cy);
        CaptureMouse();
        e.Handled = true;
    }

    private void OnOverlayMouseMove(object sender, WpfMouseEventArgs e)
    {
        (int cx, int cy) = GetCurrentPhysicalCursorPosition();
        if (_pointerCoalescer.Enqueue(cx, cy, _viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY))
        {
            AttachRenderingHandler();
        }
    }

    private void OnOverlayMouseLeftButtonUp(object sender, WpfMouseButtonEventArgs e)
    {
        ClearPendingPointerMove();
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
        FlushPendingPointerMove();
        if (e.Delta > 0)
        {
            _viewModel.CycleHighlightedRegion(-1);
        }
        else if (e.Delta < 0)
        {
            _viewModel.CycleHighlightedRegion(1);
        }

        e.Handled = true;
    }

    private void OnOverlayKeyDown(object sender, WpfKeyEventArgs e)
    {
        bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        switch (e.Key)
        {
            case Key.Escape:
                ClearPendingPointerMove();
                _viewModel.Cancel();
                e.Handled = true;
                break;
            case Key.Enter:
                FlushPendingPointerMove();
                _viewModel.ConfirmCurrentHighlight();
                e.Handled = true;
                break;
            case Key.Space:
                HandleSpaceKeyDown(e.IsRepeat);
                e.Handled = true;
                break;
            case Key.Tab:
                FlushPendingPointerMove();
                _viewModel.CycleHighlightedRegion(isShift ? -1 : 1);
                e.Handled = true;
                break;
            case Key.Left:
                FlushPendingPointerMove();
                _viewModel.HandleArrowKey(-1, 0, isShift);
                e.Handled = true;
                break;
            case Key.Up:
                FlushPendingPointerMove();
                _viewModel.HandleArrowKey(0, -1, isShift);
                e.Handled = true;
                break;
            case Key.Right:
                FlushPendingPointerMove();
                _viewModel.HandleArrowKey(1, 0, isShift);
                e.Handled = true;
                break;
            case Key.Down:
                FlushPendingPointerMove();
                _viewModel.HandleArrowKey(0, 1, isShift);
                e.Handled = true;
                break;
        }
    }

    private void OnOverlayKeyUp(object sender, WpfKeyEventArgs e)
    {
        if (e.Key != Key.Space)
        {
            return;
        }

        FlushPendingPointerMove();
        _viewModel.EndSelectionPan();
        e.Handled = true;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isClosed)
        {
            _viewModel.EndSelectionPan();
        }
    }

    private void HandleSpaceKeyDown(bool isRepeat)
    {
        FlushPendingPointerMove();
        if (_viewModel.IsDragging)
        {
            _viewModel.BeginSelectionPan();
            return;
        }

        if (_viewModel.State == OverlayInteractionState.Hovering && !isRepeat)
        {
            _viewModel.ConfirmCurrentHighlight();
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

    private void AttachRenderingHandler()
    {
        if (_isRenderingSubscribed || _isClosed)
        {
            return;
        }

        CompositionTarget.Rendering += OnCompositionTargetRendering;
        _isRenderingSubscribed = true;
    }

    private void DetachRenderingHandler()
    {
        if (!_isRenderingSubscribed)
        {
            return;
        }

        CompositionTarget.Rendering -= OnCompositionTargetRendering;
        _isRenderingSubscribed = false;
    }

    private void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        // マウス静止時にレンダリングループを回し続けないよう即座に購読を解除する
        DetachRenderingHandler();
        if (_isClosed)
        {
            _pointerCoalescer.Clear();
            return;
        }

        if (_pointerCoalescer.TryConsume(_viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY, out int px, out int py))
        {
            UpdatePointerAndMagnifier(px, py);
        }
    }

    private void FlushPendingPointerMove()
    {
        DetachRenderingHandler();
        if (_pointerCoalescer.TryConsume(_viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY, out int px, out int py))
        {
            UpdatePointerAndMagnifier(px, py);
        }
    }

    private void ClearPendingPointerMove()
    {
        DetachRenderingHandler();
        _pointerCoalescer.Clear();
    }

    private void UpdatePointerAndMagnifier(int physicalX, int physicalY)
    {
        _viewModel.UpdatePointerPosition(physicalX, physicalY);
        _magnifierBuilder.Update(_viewModel.CursorPhysicalX, _viewModel.CursorPhysicalY);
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
