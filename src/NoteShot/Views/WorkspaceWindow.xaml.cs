using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.DataObject;
using WpfDragDrop = System.Windows.DragDrop;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPoint = System.Windows.Point;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfWindow = System.Windows.Window;

namespace NoteShot.Views;

/// <summary>
/// 撮影したスクリーンショット履歴をサムネイル一覧で管理・再利用するパネル型ワークスペースウィンドウです。
/// </summary>
public partial class WorkspaceWindow : WpfWindow
{
    private const int WatcherDebounceMilliseconds = 300;

    private readonly WorkspaceViewModel _viewModel;
    private readonly DpiCoordinateService _dpiCoordinateService;
    private readonly Func<WorkspaceWindowBounds?> _savedBoundsAccessor;
    private readonly Action<WorkspaceWindowBounds> _boundsSaver;
    private readonly DispatcherTimer _watcherDebounceTimer;

    private FileSystemWatcher? _directoryWatcher;
    private string? _watchedDirectory;
    private WpfPoint? _dragOrigin;
    private WorkspaceItemViewModel? _dragTargetItem;
    private bool _hasInitializedBounds;
    private bool _isCleanedUp;

    /// <summary>
    /// トレイからの終了指示などによりウィンドウの実際のクローズを許可するかを取得または設定します。
    /// </summary>
    public bool AllowClose { get; set; }

    /// <summary>
    /// <see cref="WorkspaceWindow"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="viewModel">ワークスペース ViewModel。</param>
    /// <param name="dpiCoordinateService">モニター配置計算用 DPI 座標サービス。</param>
    /// <param name="savedBoundsAccessor">記憶済みウィンドウ矩形の取得関数。</param>
    /// <param name="boundsSaver">ウィンドウ矩形の永続化コールバック。</param>
    public WorkspaceWindow(
        WorkspaceViewModel viewModel,
        DpiCoordinateService dpiCoordinateService,
        Func<WorkspaceWindowBounds?> savedBoundsAccessor,
        Action<WorkspaceWindowBounds> boundsSaver)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _dpiCoordinateService = dpiCoordinateService ?? throw new ArgumentNullException(nameof(dpiCoordinateService));
        _savedBoundsAccessor = savedBoundsAccessor ?? throw new ArgumentNullException(nameof(savedBoundsAccessor));
        _boundsSaver = boundsSaver ?? throw new ArgumentNullException(nameof(boundsSaver));

        InitializeComponent();
        DataContext = _viewModel;

        _watcherDebounceTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(WatcherDebounceMilliseconds)
        };
        _watcherDebounceTimer.Tick += OnWatcherDebounceTimerTick;

        SizeChanged += OnWindowSizeChanged;
        PreviewKeyDown += OnWindowPreviewKeyDown;
    }

    /// <summary>
    /// ウィンドウを表示状態にし、最新の履歴と位置を適用して最前面へアクティブ化します。
    /// </summary>
    public void ShowAndActivate()
    {
        EnsurePlacementRestored();
        _viewModel.Refresh();
        EnsureDirectoryWatcherStarted();

        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        _viewModel.UpdateViewportWidth(RowsItemsControl.ActualWidth > 0 ? RowsItemsControl.ActualWidth : Width);
        Activate();

        // タスクトレイや別プロセスからの復帰時に確実に前面へ表示する
        bool wasTopmost = Topmost;
        Topmost = true;
        Topmost = wasTopmost;
        Focus();
    }

    /// <summary>
    /// ワークスペースの表示／非表示をトグルします。表示中の場合は位置を保存して格納します。
    /// </summary>
    public void ToggleVisibility()
    {
        if (IsVisible && WindowState != WindowState.Minimized && IsActive)
        {
            HideAndSaveBounds();
            return;
        }

        ShowAndActivate();
    }

    /// <summary>
    /// 現在のウィンドウ位置・サイズを保存し、監視リソースとタイマーを解放します。
    /// </summary>
    public void Cleanup()
    {
        if (_isCleanedUp)
        {
            return;
        }

        _isCleanedUp = true;
        PersistCurrentBounds();

        _watcherDebounceTimer.Stop();
        _watcherDebounceTimer.Tick -= OnWatcherDebounceTimerTick;
        SizeChanged -= OnWindowSizeChanged;
        PreviewKeyDown -= OnWindowPreviewKeyDown;

        DisposeDirectoryWatcher();
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideAndSaveBounds();
            return;
        }

        Cleanup();
        base.OnClosing(e);
    }

    private void HideAndSaveBounds()
    {
        _viewModel.CancelRename();
        PersistCurrentBounds();
        Hide();
    }

    private void EnsurePlacementRestored()
    {
        if (_hasInitializedBounds)
        {
            return;
        }

        _hasInitializedBounds = true;
        IReadOnlyList<MonitorInfo> monitors = _dpiCoordinateService.GetMonitors();
        MonitorInfo? preferredMonitor = _dpiCoordinateService.GetCursorMonitor();
        WorkspaceWindowBounds placement = WorkspaceWindowBoundsCalculator.ResolvePlacement(
            _savedBoundsAccessor(),
            monitors,
            preferredMonitor);

        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
    }

    private void PersistCurrentBounds()
    {
        if (!_hasInitializedBounds)
        {
            return;
        }

        Rect targetRect = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;

        var candidate = new WorkspaceWindowBounds(
            targetRect.Left,
            targetRect.Top,
            targetRect.Width,
            targetRect.Height);

        if (candidate.IsValid())
        {
            _boundsSaver(candidate);
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double viewportWidth = RowsItemsControl.ActualWidth > 0 ? RowsItemsControl.ActualWidth : e.NewSize.Width;
        _viewModel.UpdateViewportWidth(viewportWidth);
    }

    private void OnWindowPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            SearchTextBox.Focus();
            SearchTextBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5)
        {
            _viewModel.Refresh();
            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is WpfTextBox)
        {
            if (e.Key == Key.Escape && ReferenceEquals(Keyboard.FocusedElement, SearchTextBox))
            {
                HandleEscapeKey();
                e.Handled = true;
            }
            return;
        }

        HandleListShortcutKey(e);
    }

    private void HandleListShortcutKey(WpfKeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                _viewModel.OpenItem();
                e.Handled = true;
                break;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control:
                _viewModel.CopyImage();
                e.Handled = true;
                break;
            case Key.F2:
                _viewModel.BeginRename();
                e.Handled = true;
                break;
            case Key.Delete:
                _viewModel.DeleteItem();
                e.Handled = true;
                break;
            case Key.Escape:
                HandleEscapeKey();
                e.Handled = true;
                break;
        }
    }

    private void HandleEscapeKey()
    {
        if (_viewModel.TryCancelRename())
        {
            return;
        }

        if (_viewModel.HasSearchQuery)
        {
            _viewModel.ClearSearch();
            return;
        }

        HideAndSaveBounds();
    }

    private void OnThumbnailCardLoaded(object sender, RoutedEventArgs e)
    {
        RequestCardThumbnail(sender);
    }

    private void OnThumbnailCardDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        RequestCardThumbnail(sender);
    }

    private static void RequestCardThumbnail(object sender)
    {
        if (sender is FrameworkElement { DataContext: WorkspaceItemViewModel itemVm })
        {
            itemVm.EnsureThumbnailLoaded();
        }
    }

    private void OnThumbnailCardMouseLeftButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindVisualParent<WpfTextBox>(source) is not null)
        {
            return;
        }

        if (sender is not FrameworkElement { DataContext: WorkspaceItemViewModel itemVm })
        {
            return;
        }

        _viewModel.SelectItem(itemVm);

        if (e.ClickCount == 2 && !itemVm.IsRenaming)
        {
            _dragOrigin = null;
            _dragTargetItem = null;
            _viewModel.OpenItem(itemVm);
            e.Handled = true;
            return;
        }

        if (!itemVm.IsRenaming)
        {
            _dragOrigin = e.GetPosition(this);
            _dragTargetItem = itemVm;
        }
    }

    private void OnThumbnailCardMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed
            || !_dragOrigin.HasValue
            || _dragTargetItem is null
            || _dragTargetItem.IsRenaming
            || sender is not DependencyObject dragSource)
        {
            return;
        }

        WpfPoint current = e.GetPosition(this);
        Vector delta = current - _dragOrigin.Value;
        bool exceededThreshold =
            Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance;

        if (!exceededThreshold)
        {
            return;
        }

        string filePath = _dragTargetItem.Item.FilePath;
        _dragOrigin = null;
        _dragTargetItem = null;

        if (!File.Exists(filePath))
        {
            return;
        }

        var dataObject = new WpfDataObject(WpfDataFormats.FileDrop, new[] { filePath });
        WpfDragDrop.DoDragDrop(dragSource, dataObject, WpfDragDropEffects.Copy);
    }

    private void OnThumbnailCardMouseLeftButtonUp(object sender, WpfMouseButtonEventArgs e)
    {
        _dragOrigin = null;
        _dragTargetItem = null;
    }

    private void OnThumbnailCardMouseRightButtonDown(object sender, WpfMouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WorkspaceItemViewModel itemVm })
        {
            _viewModel.SelectItem(itemVm);
        }
    }

    private void OnRenameTextBoxIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is WpfTextBox textBox && e.NewValue is true)
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                () =>
                {
                    textBox.Focus();
                    textBox.SelectAll();
                });
        }
    }

    private void OnRenameTextBoxKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (sender is not WpfTextBox { DataContext: WorkspaceItemViewModel itemVm })
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            _viewModel.CommitRename(itemVm);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _viewModel.CancelRename();
            e.Handled = true;
        }
    }

    private void OnRenameTextBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is WpfTextBox { DataContext: WorkspaceItemViewModel itemVm } && itemVm.IsRenaming)
        {
            _viewModel.CommitRename(itemVm);
        }
    }

    private void EnsureDirectoryWatcherStarted()
    {
        string targetDirectory = _viewModel.CurrentSaveDirectory;
        if (string.Equals(_watchedDirectory, targetDirectory, StringComparison.OrdinalIgnoreCase)
            && _directoryWatcher is not null)
        {
            return;
        }

        DisposeDirectoryWatcher();
        if (!Directory.Exists(targetDirectory))
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(targetDirectory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            watcher.Created += OnDirectoryChanged;
            watcher.Deleted += OnDirectoryChanged;
            watcher.Renamed += OnDirectoryRenamed;
            watcher.Changed += OnDirectoryChanged;

            _directoryWatcher = watcher;
            _watchedDirectory = targetDirectory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 監視開始できない環境でも手動更新・撮影後更新で動作を継続する
        }
    }

    private void OnDirectoryChanged(object sender, FileSystemEventArgs e)
    {
        ScheduleWatcherRefresh();
    }

    private void OnDirectoryRenamed(object sender, RenamedEventArgs e)
    {
        ScheduleWatcherRefresh();
    }

    private void ScheduleWatcherRefresh()
    {
        if (_isCleanedUp || !IsVisible)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (!_isCleanedUp && IsVisible)
            {
                _watcherDebounceTimer.Stop();
                _watcherDebounceTimer.Start();
            }
        });
    }

    private void OnWatcherDebounceTimerTick(object? sender, EventArgs e)
    {
        _watcherDebounceTimer.Stop();
        if (_isCleanedUp || !IsVisible)
        {
            return;
        }

        // インライン名前変更中はフォーカス維持のためリフレッシュを保留する
        if (_viewModel.SelectedItem?.IsRenaming == true)
        {
            return;
        }

        _viewModel.Refresh();
    }

    private void DisposeDirectoryWatcher()
    {
        if (_directoryWatcher is null)
        {
            return;
        }

        _directoryWatcher.EnableRaisingEvents = false;
        _directoryWatcher.Created -= OnDirectoryChanged;
        _directoryWatcher.Deleted -= OnDirectoryChanged;
        _directoryWatcher.Renamed -= OnDirectoryRenamed;
        _directoryWatcher.Changed -= OnDirectoryChanged;
        _directoryWatcher.Dispose();
        _directoryWatcher = null;
        _watchedDirectory = null;
    }

    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        DependencyObject? current = child;
        while (current is not null)
        {
            if (current is T target)
            {
                return target;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
