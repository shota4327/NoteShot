using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NoteShot.Models;
using NoteShot.Services;
using WpfApplication = System.Windows.Application;

namespace NoteShot.ViewModels;

/// <summary>
/// ワークスペース履歴ウィンドウのサムネイル一覧表示およびファイル管理コマンドを制御する ViewModel です。
/// </summary>
public sealed partial class WorkspaceViewModel : ObservableObject
{
    private readonly IWorkspaceService _workspaceService;
    private readonly IThumbnailLoaderService _thumbnailLoader;
    private readonly IClipboardService _clipboardService;
    private readonly IExternalLauncherService _externalLauncherService;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly Func<AppSettings, string> _saveDirectoryResolver;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Func<bool, bool>? _qrAutoReadUpdater;
    private readonly Dictionary<string, WorkspaceItemViewModel> _itemViewModels = new(StringComparer.OrdinalIgnoreCase);

    private List<WorkspaceItem> _allItems = [];
    private List<WorkspaceItemViewModel> _visibleItems = [];
    private int _dirtyVersion = 1;
    private int _appliedVersion;
    private int _fullRefreshId;
    private string? _lastLoadedDirectory;
    private DateOnly? _lastLoadedDate;

    [ObservableProperty]
    private WorkspaceItemViewModel? _selectedItem;

    [ObservableProperty]
    private int _columnsPerRow = 2;

    [ObservableProperty]
    private int _totalItemCount;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private WorkspaceFeedbackSeverity _feedbackSeverity = WorkspaceFeedbackSeverity.None;

    [ObservableProperty]
    private bool _isPinned;

    [ObservableProperty]
    private bool _isAutoHideEnabled = true;

    [ObservableProperty]
    private bool _isQrAutoReadEnabled = true;

    /// <summary>
    /// <see cref="WorkspaceViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="workspaceService">履歴読み込み・ファイル管理サービス。</param>
    /// <param name="thumbnailLoader">サムネイル非同期読み込みサービス。</param>
    /// <param name="clipboardService">クリップボード操作サービス。</param>
    /// <param name="externalLauncherService">外部ビューアー・エクスプローラー起動サービス。</param>
    /// <param name="settingsAccessor">現在のアプリケーション設定を取得する関数。</param>
    /// <param name="saveDirectoryResolver">保存先フォルダ絶対パスを解決する関数。</param>
    /// <param name="clock">日付グループ判定用の現在時刻取得関数（テスト差し替え用）。</param>
    /// <param name="qrAutoReadUpdater">QR コード自動読み取り設定の保存コールバック。</param>
    public WorkspaceViewModel(
        IWorkspaceService workspaceService,
        IThumbnailLoaderService thumbnailLoader,
        IClipboardService clipboardService,
        IExternalLauncherService externalLauncherService,
        Func<AppSettings> settingsAccessor,
        Func<AppSettings, string> saveDirectoryResolver,
        Func<DateTimeOffset>? clock = null,
        Func<bool, bool>? qrAutoReadUpdater = null)
    {
        _workspaceService = workspaceService ?? throw new ArgumentNullException(nameof(workspaceService));
        _thumbnailLoader = thumbnailLoader ?? throw new ArgumentNullException(nameof(thumbnailLoader));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _externalLauncherService = externalLauncherService ?? throw new ArgumentNullException(nameof(externalLauncherService));
        _settingsAccessor = settingsAccessor ?? throw new ArgumentNullException(nameof(settingsAccessor));
        _saveDirectoryResolver = saveDirectoryResolver ?? throw new ArgumentNullException(nameof(saveDirectoryResolver));
        _clock = clock ?? (() => DateTimeOffset.Now);
        _qrAutoReadUpdater = qrAutoReadUpdater;

        AppSettings currentSettings = _settingsAccessor();
        _isAutoHideEnabled = currentSettings.EnableWorkspaceAutoHide;
        _isQrAutoReadEnabled = currentSettings.EnableQrAutoRead;
    }

    /// <summary>
    /// 仮想化リストへバインドされるグループヘッダー行およびサムネイル行のコレクションを取得します。
    /// </summary>
    public ObservableCollection<WorkspaceDisplayRow> DisplayRows { get; } = [];

    /// <summary>
    /// 現在の保存先ディレクトリ絶対パスを取得します。
    /// </summary>
    public string CurrentSaveDirectory => _saveDirectoryResolver(_settingsAccessor());

    /// <summary>
    /// 次回ワークスペース表示時または更新要求時に履歴一覧の再読み込みが必要かを取得します。
    /// </summary>
    public bool IsDirty =>
        Volatile.Read(ref _dirtyVersion) != Volatile.Read(ref _appliedVersion)
        || !string.Equals(_lastLoadedDirectory, CurrentSaveDirectory, StringComparison.OrdinalIgnoreCase)
        || _lastLoadedDate != DateOnly.FromDateTime(_clock().LocalDateTime);

    /// <summary>
    /// ワークスペース自身のファイル操作や撮影保存反映をディレクトリ監視へ通知するときに発生します。
    /// </summary>
    public event EventHandler<WorkspaceFileChangeNotification>? LocalFileChanged;

    /// <summary>
    /// ツールバー等から領域指定撮影の実行が要求されたときに発生します。
    /// </summary>
    public event EventHandler? CaptureRegionRequested;

    /// <summary>
    /// ツールバー等から指定秒数（3 / 5 / 10 秒）の遅延キャプチャ実行が要求されたときに発生します。
    /// </summary>
    public event EventHandler<int>? CaptureDelayedRequested;

    /// <summary>
    /// ツールバー等から設定画面の表示が要求されたときに発生します。
    /// </summary>
    public event EventHandler? OpenSettingsRequested;

    /// <summary>
    /// コピー完了やリネーム失敗などの一時操作フィードバックが発行されたときに発生します。
    /// </summary>
    public event EventHandler<WorkspaceFeedbackMessage>? FeedbackRaised;

    /// <summary>
    /// 現在表示すべき操作フィードバックが存在するかを取得します。
    /// </summary>
    public bool HasFeedback =>
        !string.IsNullOrWhiteSpace(FeedbackMessage) && FeedbackSeverity != WorkspaceFeedbackSeverity.None;

    /// <summary>
    /// 現在のフィードバックが成功（通常）通知であるかを取得します。
    /// </summary>
    public bool IsSuccessFeedback => HasFeedback && FeedbackSeverity == WorkspaceFeedbackSeverity.Success;

    /// <summary>
    /// 現在のフィードバックがエラー通知であるかを取得します。
    /// </summary>
    public bool IsErrorFeedback => HasFeedback && FeedbackSeverity == WorkspaceFeedbackSeverity.Error;

    /// <summary>
    /// ピン留めボタンに表示する現在のツールチップ文言を取得します。
    /// </summary>
    public string PinToolTipText => IsPinned
        ? "ピン留め中: 自動クローズ一時停止中 (Ctrl+P)"
        : "ピン留め: 自動クローズを一時停止 (Ctrl+P)";

    /// <summary>
    /// QR コード自動読み取りボタンのラベル文字列を取得します。
    /// </summary>
    public string QrAutoReadButtonLabel => IsQrAutoReadEnabled ? "QR読取 ON" : "QR読取 OFF";

    /// <summary>
    /// QR コード自動読み取りボタンのツールチップ文言を取得します。
    /// </summary>
    public string QrAutoReadToolTipText => IsQrAutoReadEnabled
        ? "QRコード自動読み取り: オン（クリックでオフに切替）"
        : "QRコード自動読み取り: オフ（クリックでオンに切替）";

    /// <summary>
    /// 履歴が古い状態であることを記録し、次回表示時に再読み込みが行われるようにします。
    /// </summary>
    public void MarkDirty()
    {
        Interlocked.Increment(ref _dirtyVersion);
    }

    /// <summary>
    /// 保持しているすべてのサムネイル画像参照を解放し、進行中の読み込みをキャンセルします。
    /// </summary>
    public void ReleaseAllThumbnails()
    {
        foreach (WorkspaceItemViewModel vm in _itemViewModels.Values)
        {
            vm.ReleaseThumbnail();
        }
    }

    /// <summary>
    /// 保存先ディレクトリから最新の履歴を読み込み、一覧を再構築します。
    /// </summary>
    [RelayCommand]
    public void Refresh()
    {
        int targetDirtyVersion = Volatile.Read(ref _dirtyVersion);
        Interlocked.Increment(ref _fullRefreshId);
        string saveDirectory = CurrentSaveDirectory;

        IReadOnlyList<WorkspaceItem> loaded = _workspaceService.LoadItems(saveDirectory);
        ApplyLoadedItems(loaded, saveDirectory, targetDirtyVersion);
    }

    /// <summary>
    /// 保存先ディレクトリから最新の履歴をバックグラウンドで非同期読み込みし、一覧を再構築します。
    /// </summary>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>非同期リフレッシュの完了を表すタスク。</returns>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        int targetDirtyVersion = Volatile.Read(ref _dirtyVersion);
        int requestId = Interlocked.Increment(ref _fullRefreshId);
        string saveDirectory = CurrentSaveDirectory;

        IReadOnlyList<WorkspaceItem> loaded = await Task.Run(
            () => _workspaceService.LoadItems(saveDirectory),
            cancellationToken).ConfigureAwait(false);

        await ExecuteOnUiThreadAsync(() =>
        {
            if (requestId == Volatile.Read(ref _fullRefreshId))
            {
                ApplyLoadedItems(loaded, saveDirectory, targetDirtyVersion);
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 履歴がダーティ状態の場合のみ非同期で再読み込みします。
    /// </summary>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>更新処理の完了を表すタスク。</returns>
    public Task RefreshIfDirtyAsync(CancellationToken cancellationToken = default)
    {
        return IsDirty ? RefreshAsync(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>
    /// 撮影完了通知を受け取り、ワークスペースの表示状態と設定に応じてダーティ化・差分反映・全件更新を実行します。
    /// </summary>
    /// <param name="savedFilePath">保存されたスクリーンショットのファイルパス。</param>
    /// <param name="isWorkspaceVisible">ワークスペースウィンドウが現在表示中かどうか。</param>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>一覧が更新された場合は <see langword="true"/>。</returns>
    public async Task<bool> HandleCaptureCompletedAsync(
        string? savedFilePath,
        bool isWorkspaceVisible,
        CancellationToken cancellationToken = default)
    {
        if (!isWorkspaceVisible)
        {
            MarkDirty();
            return false;
        }

        AppSettings settings = _settingsAccessor();
        bool requiresFullRefresh = settings.MaxHistoryCount is > 0
            || settings.MaxHistoryDays is > 0
            || IsDirty
            || string.IsNullOrWhiteSpace(savedFilePath)
            || !IsInCurrentSaveDirectory(savedFilePath);

        if (requiresFullRefresh)
        {
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(savedFilePath))
            {
                await ExecuteOnUiThreadAsync(() =>
                    NotifyLocalFileChanged([savedFilePath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed))
                    .ConfigureAwait(false);
            }

            return true;
        }

        int baseFullRefreshId = Volatile.Read(ref _fullRefreshId);
        WorkspaceItem? loadedItem = await Task.Run(
            () => _workspaceService.TryLoadItem(savedFilePath!),
            cancellationToken).ConfigureAwait(false);

        bool needsFallbackRefresh = false;
        bool updated = false;

        await ExecuteOnUiThreadAsync(() =>
        {
            if (baseFullRefreshId != Volatile.Read(ref _fullRefreshId))
            {
                return;
            }

            if (loadedItem is null)
            {
                needsFallbackRefresh = true;
                return;
            }

            NotifyLocalFileChanged([loadedItem.FilePath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed);
            if (_allItems.Any(existing => string.Equals(existing.CacheKey, loadedItem.CacheKey, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            ApplyCapturedItemIncremental(loadedItem);
            updated = true;
        }).ConfigureAwait(false);

        if (needsFallbackRefresh)
        {
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        return updated;
    }

    /// <summary>
    /// 表示領域の幅（DIP）に応じて列数を更新し、変化時のみ行レイアウトを再構築します。
    /// </summary>
    /// <param name="viewportWidthDip">リスト表示領域の幅（DIP）。</param>
    public void UpdateViewportWidth(double viewportWidthDip)
    {
        int nextColumns = WorkspaceRowBuilder.CalculateColumnsPerRow(viewportWidthDip);
        if (nextColumns == ColumnsPerRow)
        {
            return;
        }

        ColumnsPerRow = nextColumns;
        RebuildVisibleRows(SelectedItem?.Item.FilePath);
    }

    /// <summary>
    /// 指定されたアイテムを選択状態にします。
    /// </summary>
    /// <param name="item">選択するアイテム（解除時は <see langword="null"/>）。</param>
    public void SelectItem(WorkspaceItemViewModel? item)
    {
        SelectedItem = item;
    }

    /// <summary>
    /// 現在の選択位置から指定方向へ選択アイテムを移動します。
    /// </summary>
    /// <param name="direction">矢印キーの移動方向。</param>
    /// <returns>移動後の選択アイテム。一覧が空の場合は <see langword="null"/>。</returns>
    public WorkspaceItemViewModel? MoveSelection(WorkspaceNavigationDirection direction)
    {
        WorkspaceItemViewModel? next = WorkspaceGridNavigator.FindNextSelection(DisplayRows, SelectedItem, direction);
        if (next is not null)
        {
            SelectedItem = next;
        }

        return next;
    }

    /// <summary>
    /// 指定されたアイテムが属する <see cref="DisplayRows"/> 上の行インデックスを取得します。
    /// </summary>
    /// <param name="item">検索対象のアイテム。</param>
    /// <returns>見つかった場合は 0 始まりの行インデックス。見つからない場合は -1。</returns>
    public int FindDisplayRowIndex(WorkspaceItemViewModel? item)
    {
        return WorkspaceGridNavigator.FindDisplayRowIndex(DisplayRows, item);
    }

    /// <summary>
    /// 表示中の操作フィードバックをクリアします。
    /// </summary>
    public void ClearFeedback()
    {
        FeedbackMessage = null;
        FeedbackSeverity = WorkspaceFeedbackSeverity.None;
    }

    /// <summary>
    /// 現在のアプリケーション設定から自動フェードクローズおよび QR コード自動読み取りの有効状態を同期します。
    /// </summary>
    public void SyncSettings()
    {
        SyncAutoHideSetting();
        SyncQrAutoReadSetting();
    }

    /// <summary>
    /// 現在のアプリケーション設定から自動フェードクローズの有効／無効状態を同期します。
    /// </summary>
    public void SyncAutoHideSetting()
    {
        bool enabled = _settingsAccessor().EnableWorkspaceAutoHide;
        IsAutoHideEnabled = enabled;
        if (!enabled && IsPinned)
        {
            IsPinned = false;
        }
    }

    /// <summary>
    /// 現在のアプリケーション設定から QR コード自動読み取りの有効／無効状態を同期します。
    /// </summary>
    public void SyncQrAutoReadSetting()
    {
        IsQrAutoReadEnabled = _settingsAccessor().EnableQrAutoRead;
    }

    /// <summary>
    /// 撮影時の QR コード自動読み取り設定の ON/OFF を切り替え、設定を保存します。
    /// </summary>
    [RelayCommand]
    public void ToggleQrAutoRead()
    {
        bool nextEnabled = !IsQrAutoReadEnabled;
        if (_qrAutoReadUpdater is not null && !_qrAutoReadUpdater(nextEnabled))
        {
            ShowFeedback("設定の保存に失敗しました。", WorkspaceFeedbackSeverity.Error);
            return;
        }

        IsQrAutoReadEnabled = nextEnabled;
        ShowFeedback(
            nextEnabled ? "QRコード自動読み取りをオンにしました" : "QRコード自動読み取りをオフにしました",
            WorkspaceFeedbackSeverity.Success);
    }

    /// <summary>
    /// 自動フェードクローズ有効時の一時ピン留め状態を切り替えます。
    /// </summary>
    [RelayCommand]
    public void TogglePin()
    {
        if (!IsAutoHideEnabled)
        {
            return;
        }

        IsPinned = !IsPinned;
        ShowFeedback(
            IsPinned ? "ピン留めしました（自動クローズ一時停止）" : "ピン留めを解除しました",
            WorkspaceFeedbackSeverity.Success);
    }

    /// <summary>
    /// ウィンドウ非表示時などに一時ピン留め状態を解除します。
    /// </summary>
    public void ResetPin()
    {
        IsPinned = false;
    }

    /// <summary>
    /// 対象アイテム（未指定時は選択中アイテム）を Windows 既定ビューアーで開きます。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void OpenItem(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null)
        {
            return;
        }

        _externalLauncherService.TryOpenFile(item.Item.FilePath);
    }

    /// <summary>
    /// 対象アイテム（未指定時は選択中アイテム）の画像とファイルパスをクリップボードへコピーします。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void CopyImage(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null)
        {
            return;
        }

        if (_clipboardService.TrySetImageFile(item.Item.FilePath))
        {
            ShowFeedback("クリップボードにコピーしました", WorkspaceFeedbackSeverity.Success);
            return;
        }

        ShowFeedback("クリップボードへのコピーに失敗しました。", WorkspaceFeedbackSeverity.Error);
    }

    /// <summary>
    /// 対象アイテム（未指定時は選択中アイテム）のインライン名前変更を開始します。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void BeginRename(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null)
        {
            return;
        }

        CancelAllRenamesExcept(item);
        SelectedItem = item;
        item.EditingName = item.Item.DisplayName;
        item.IsRenaming = true;
    }

    /// <summary>
    /// 対象アイテムのインライン名前変更を確定します。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void CommitRename(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null || !item.IsRenaming)
        {
            return;
        }

        string oldPath = item.Item.FilePath;
        string oldCacheKey = item.Item.CacheKey;
        string requestedName = item.EditingName;
        WorkspaceRenameResult result = _workspaceService.RenameItem(item.Item, requestedName);
        item.IsRenaming = false;

        if (!result.Succeeded || result.RenamedItem is null)
        {
            item.EditingName = item.Item.DisplayName;
            string errorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? "ファイル名を変更できませんでした。"
                : result.ErrorMessage;
            ShowFeedback(errorMessage, WorkspaceFeedbackSeverity.Error);
            return;
        }

        ClearFeedback();
        _thumbnailLoader.Invalidate(oldPath);
        if (_itemViewModels.Remove(oldCacheKey, out WorkspaceItemViewModel? oldVm))
        {
            oldVm.ReleaseThumbnail();
        }

        int index = _allItems.FindIndex(x => string.Equals(x.FilePath, oldPath, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _allItems[index] = result.RenamedItem;
        }

        RebuildVisibleRows(result.RenamedItem.FilePath);
        NotifyLocalFileChanged(
            [oldPath, result.RenamedItem.FilePath],
            WatcherChangeTypes.Renamed | WatcherChangeTypes.Created | WatcherChangeTypes.Deleted | WatcherChangeTypes.Changed);
    }

    /// <summary>
    /// 進行中のインライン名前変更をすべてキャンセルします。
    /// </summary>
    [RelayCommand]
    public void CancelRename()
    {
        TryCancelRename();
    }

    /// <summary>
    /// 進行中のインライン名前変更をすべてキャンセルし、キャンセル対象があったかを返します。
    /// </summary>
    /// <returns>キャンセルしたアイテムが存在した場合は <see langword="true"/>。</returns>
    public bool TryCancelRename()
    {
        bool cancelled = false;
        foreach (WorkspaceItemViewModel vm in _itemViewModels.Values)
        {
            if (vm.IsRenaming)
            {
                vm.IsRenaming = false;
                vm.EditingName = vm.Item.DisplayName;
                cancelled = true;
            }
        }

        return cancelled;
    }

    /// <summary>
    /// 対象アイテム（未指定時は選択中アイテム）を削除（ごみ箱移動または完全削除）します。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void DeleteItem(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null)
        {
            return;
        }

        AppSettings settings = _settingsAccessor();
        string filePath = item.Item.FilePath;
        string? nextSelectionPath = FindNeighborPath(filePath);

        if (!_workspaceService.DeleteItem(filePath, settings.DeleteToRecycleBin))
        {
            return;
        }

        _thumbnailLoader.Invalidate(filePath);
        if (_itemViewModels.Remove(item.Item.CacheKey, out WorkspaceItemViewModel? removedVm))
        {
            removedVm.ReleaseThumbnail();
        }

        _allItems.RemoveAll(x => string.Equals(x.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

        RebuildVisibleRows(nextSelectionPath);
        NotifyLocalFileChanged([filePath], WatcherChangeTypes.Deleted);
    }

    /// <summary>
    /// 対象アイテム（未指定時は選択中アイテム）をエクスプローラーで選択表示します。
    /// </summary>
    /// <param name="target">対象アイテム。</param>
    [RelayCommand]
    public void RevealInExplorer(WorkspaceItemViewModel? target = null)
    {
        WorkspaceItemViewModel? item = ResolveTarget(target);
        if (item is null)
        {
            return;
        }

        _externalLauncherService.TryRevealInExplorer(item.Item.FilePath);
    }

    /// <summary>
    /// 保存先フォルダを Windows エクスプローラーで開きます。
    /// </summary>
    [RelayCommand]
    public void OpenSaveDirectory()
    {
        string saveDirectory = CurrentSaveDirectory;
        try
        {
            Directory.CreateDirectory(saveDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        _externalLauncherService.TryOpenDirectory(saveDirectory);
    }

    /// <summary>
    /// 領域指定キャプチャの開始を要求します。
    /// </summary>
    [RelayCommand]
    public void RequestCaptureRegion()
    {
        CaptureRegionRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 指定された秒数（3 / 5 / 10 秒へ正規化）で遅延キャプチャの開始を要求します。
    /// </summary>
    /// <param name="delaySeconds">待機秒数。</param>
    [RelayCommand]
    public void RequestDelayedCapture(int delaySeconds)
    {
        int normalizedSeconds = AppSettings.NormalizeDelaySeconds(delaySeconds);
        CaptureDelayedRequested?.Invoke(this, normalizedSeconds);
    }

    /// <summary>
    /// 設定画面の表示を要求します。
    /// </summary>
    [RelayCommand]
    public void RequestOpenSettings()
    {
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedItemChanged(WorkspaceItemViewModel? oldValue, WorkspaceItemViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
            if (oldValue.IsRenaming)
            {
                oldValue.IsRenaming = false;
            }
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }
    }

    partial void OnFeedbackMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasFeedback));
        OnPropertyChanged(nameof(IsSuccessFeedback));
        OnPropertyChanged(nameof(IsErrorFeedback));
    }

    partial void OnFeedbackSeverityChanged(WorkspaceFeedbackSeverity value)
    {
        OnPropertyChanged(nameof(HasFeedback));
        OnPropertyChanged(nameof(IsSuccessFeedback));
        OnPropertyChanged(nameof(IsErrorFeedback));
    }

    partial void OnIsPinnedChanged(bool value)
    {
        OnPropertyChanged(nameof(PinToolTipText));
    }

    partial void OnIsQrAutoReadEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(QrAutoReadButtonLabel));
        OnPropertyChanged(nameof(QrAutoReadToolTipText));
    }

    private void ShowFeedback(string message, WorkspaceFeedbackSeverity severity)
    {
        FeedbackMessage = message;
        FeedbackSeverity = severity;
        FeedbackRaised?.Invoke(this, new WorkspaceFeedbackMessage(message, severity));
    }

    private void RebuildVisibleRows(string? preferredSelectedPath)
    {
        IReadOnlyList<WorkspaceGroup> groups = WorkspaceQueryService.GroupItems(_allItems, _clock());

        _visibleItems = [];
        IReadOnlyList<WorkspaceDisplayRow> rows = WorkspaceRowBuilder.BuildRows(
            groups,
            GetOrCreateItemViewModel,
            ColumnsPerRow);

        DisplayRows.Clear();
        foreach (WorkspaceDisplayRow row in rows)
        {
            DisplayRows.Add(row);
            if (row is WorkspaceThumbnailRow thumbnailRow)
            {
                _visibleItems.AddRange(thumbnailRow.Items);
            }
        }

        TotalItemCount = _allItems.Count;
        IsEmpty = TotalItemCount == 0;
        RestoreSelection(preferredSelectedPath);
    }

    private void RestoreSelection(string? preferredSelectedPath)
    {
        if (string.IsNullOrWhiteSpace(preferredSelectedPath))
        {
            SelectedItem = null;
            return;
        }

        WorkspaceItemViewModel? matched = _visibleItems.FirstOrDefault(
            vm => string.Equals(vm.Item.FilePath, preferredSelectedPath, StringComparison.OrdinalIgnoreCase));
        SelectedItem = matched;
    }

    private WorkspaceItemViewModel GetOrCreateItemViewModel(WorkspaceItem item)
    {
        if (_itemViewModels.TryGetValue(item.CacheKey, out WorkspaceItemViewModel? existing))
        {
            return existing;
        }

        var created = new WorkspaceItemViewModel(item, _thumbnailLoader);
        _itemViewModels[item.CacheKey] = created;
        return created;
    }

    private void PruneStaleItemViewModels()
    {
        var activeKeys = new HashSet<string>(_allItems.Select(static item => item.CacheKey), StringComparer.OrdinalIgnoreCase);
        string[] staleKeys = _itemViewModels.Keys.Where(key => !activeKeys.Contains(key)).ToArray();

        foreach (string key in staleKeys)
        {
            if (_itemViewModels.Remove(key, out WorkspaceItemViewModel? staleVm))
            {
                staleVm.ReleaseThumbnail();
            }
        }
    }

    private void ApplyLoadedItems(IReadOnlyList<WorkspaceItem> loaded, string saveDirectory, int targetDirtyVersion)
    {
        string? previousSelectedPath = SelectedItem?.Item.FilePath;
        _allItems = [.. loaded];
        PruneStaleItemViewModels();
        RebuildVisibleRows(previousSelectedPath);
        _lastLoadedDirectory = saveDirectory;
        _lastLoadedDate = DateOnly.FromDateTime(_clock().LocalDateTime);
        Volatile.Write(ref _appliedVersion, targetDirtyVersion);
    }

    private void ApplyCapturedItemIncremental(WorkspaceItem loadedItem)
    {
        _thumbnailLoader.Invalidate(loadedItem.FilePath);

        for (int i = _allItems.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_allItems[i].FilePath, loadedItem.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                string oldKey = _allItems[i].CacheKey;
                if (_itemViewModels.Remove(oldKey, out WorkspaceItemViewModel? oldVm))
                {
                    oldVm.ReleaseThumbnail();
                }

                _allItems.RemoveAt(i);
            }
        }

        int insertIndex = 0;
        while (insertIndex < _allItems.Count && CompareItemsDescending(_allItems[insertIndex], loadedItem) <= 0)
        {
            insertIndex++;
        }

        _allItems.Insert(insertIndex, loadedItem);
        RebuildVisibleRows(SelectedItem?.Item.FilePath);
    }

    private static int CompareItemsDescending(WorkspaceItem left, WorkspaceItem right)
    {
        int capturedComparison = right.CapturedAt.CompareTo(left.CapturedAt);
        return capturedComparison != 0
            ? capturedComparison
            : StringComparer.OrdinalIgnoreCase.Compare(right.FileName, left.FileName);
    }

    private bool IsInCurrentSaveDirectory(string filePath)
    {
        try
        {
            string? fileDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            string currentDirectory = Path.GetFullPath(CurrentSaveDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? normalizedFileDirectory = fileDirectory?
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(normalizedFileDirectory, currentDirectory, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private void NotifyLocalFileChanged(IReadOnlyList<string> filePaths, WatcherChangeTypes changeTypes)
    {
        LocalFileChanged?.Invoke(this, new WorkspaceFileChangeNotification(filePaths, changeTypes));
    }

    private static async Task ExecuteOnUiThreadAsync(Action action)
    {
        Dispatcher? dispatcher = WpfApplication.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            await dispatcher.InvokeAsync(action);
            return;
        }

        action();
    }

    private WorkspaceItemViewModel? ResolveTarget(WorkspaceItemViewModel? explicitTarget)
    {
        return explicitTarget ?? SelectedItem;
    }

    private void CancelAllRenamesExcept(WorkspaceItemViewModel activeItem)
    {
        foreach (WorkspaceItemViewModel vm in _itemViewModels.Values)
        {
            if (!ReferenceEquals(vm, activeItem) && vm.IsRenaming)
            {
                vm.IsRenaming = false;
            }
        }
    }

    private string? FindNeighborPath(string removedPath)
    {
        int index = _visibleItems.FindIndex(
            vm => string.Equals(vm.Item.FilePath, removedPath, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return null;
        }

        if (index + 1 < _visibleItems.Count)
        {
            return _visibleItems[index + 1].Item.FilePath;
        }

        return index > 0 ? _visibleItems[index - 1].Item.FilePath : null;
    }
}
