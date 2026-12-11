using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NoteShot.Models;
using NoteShot.Services;

namespace NoteShot.ViewModels;

/// <summary>
/// ワークスペース履歴ウィンドウの状態・検索・ファイル管理コマンドを制御する ViewModel です。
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
    private readonly Dictionary<string, WorkspaceItemViewModel> _itemViewModels = new(StringComparer.OrdinalIgnoreCase);

    private List<WorkspaceItem> _allItems = [];
    private List<WorkspaceItemViewModel> _visibleItems = [];

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private WorkspaceItemViewModel? _selectedItem;

    [ObservableProperty]
    private int _columnsPerRow = 2;

    [ObservableProperty]
    private int _totalItemCount;

    [ObservableProperty]
    private int _filteredItemCount;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isSearchEmpty;

    [ObservableProperty]
    private bool _hasSearchQuery;

    [ObservableProperty]
    private string _statusMessage = "準備完了";

    [ObservableProperty]
    private string _countSummaryText = "0 件";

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
    public WorkspaceViewModel(
        IWorkspaceService workspaceService,
        IThumbnailLoaderService thumbnailLoader,
        IClipboardService clipboardService,
        IExternalLauncherService externalLauncherService,
        Func<AppSettings> settingsAccessor,
        Func<AppSettings, string> saveDirectoryResolver,
        Func<DateTimeOffset>? clock = null)
    {
        _workspaceService = workspaceService ?? throw new ArgumentNullException(nameof(workspaceService));
        _thumbnailLoader = thumbnailLoader ?? throw new ArgumentNullException(nameof(thumbnailLoader));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _externalLauncherService = externalLauncherService ?? throw new ArgumentNullException(nameof(externalLauncherService));
        _settingsAccessor = settingsAccessor ?? throw new ArgumentNullException(nameof(settingsAccessor));
        _saveDirectoryResolver = saveDirectoryResolver ?? throw new ArgumentNullException(nameof(saveDirectoryResolver));
        _clock = clock ?? (() => DateTimeOffset.Now);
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
    /// ツールバー等から領域指定撮影の実行が要求されたときに発生します。
    /// </summary>
    public event EventHandler? CaptureRegionRequested;

    /// <summary>
    /// 保存先ディレクトリから最新の履歴を読み込み、一覧を再構築します。
    /// </summary>
    [RelayCommand]
    public void Refresh()
    {
        string? previousSelectedPath = SelectedItem?.Item.FilePath;
        string saveDirectory = CurrentSaveDirectory;

        _allItems = [.. _workspaceService.LoadItems(saveDirectory)];
        PruneStaleItemViewModels();
        RebuildVisibleRows(previousSelectedPath);

        if (SelectedItem is null)
        {
            StatusMessage = TotalItemCount == 0
                ? "保存されたスクリーンショットはまだありません"
                : $"{TotalItemCount} 件のスクリーンショットを読み込みました";
        }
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

        bool opened = _externalLauncherService.TryOpenFile(item.Item.FilePath);
        StatusMessage = opened
            ? $"{item.FileName} を開きました"
            : "ファイルを開けませんでした";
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

        bool copied = _clipboardService.TrySetImageFile(item.Item.FilePath);
        StatusMessage = copied
            ? $"{item.FileName} をクリップボードへコピーしました"
            : "クリップボードへのコピーに失敗しました";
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
        StatusMessage = "新しい名前を入力して Enter で確定、Esc でキャンセルします";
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
            StatusMessage = result.ErrorMessage ?? "名前を変更できませんでした";
            return;
        }

        _thumbnailLoader.Invalidate(oldPath);
        _itemViewModels.Remove(oldCacheKey);

        int index = _allItems.FindIndex(x => string.Equals(x.FilePath, oldPath, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            _allItems[index] = result.RenamedItem;
        }

        RebuildVisibleRows(result.RenamedItem.FilePath);
        StatusMessage = $"名前を {result.RenamedItem.FileName} に変更しました";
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

        if (cancelled)
        {
            StatusMessage = "名前の変更をキャンセルしました";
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
        string fileName = item.FileName;
        string? nextSelectionPath = FindNeighborPath(filePath);

        if (!_workspaceService.DeleteItem(filePath, settings.DeleteToRecycleBin))
        {
            StatusMessage = "ファイルを削除できませんでした";
            return;
        }

        _thumbnailLoader.Invalidate(filePath);
        _itemViewModels.Remove(item.Item.CacheKey);
        _allItems.RemoveAll(x => string.Equals(x.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

        RebuildVisibleRows(nextSelectionPath);
        StatusMessage = settings.DeleteToRecycleBin
            ? $"{fileName} をごみ箱へ移動しました"
            : $"{fileName} を削除しました";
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

        bool revealed = _externalLauncherService.TryRevealInExplorer(item.Item.FilePath);
        StatusMessage = revealed
            ? "エクスプローラーで表示しました"
            : "エクスプローラーで表示できませんでした";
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
            StatusMessage = "保存先フォルダを作成できませんでした";
            return;
        }

        bool opened = _externalLauncherService.TryOpenDirectory(saveDirectory);
        StatusMessage = opened
            ? "保存先フォルダを開きました"
            : "保存先フォルダを開けませんでした";
    }

    /// <summary>
    /// 検索キーワードをクリアします。
    /// </summary>
    [RelayCommand]
    public void ClearSearch()
    {
        if (!string.IsNullOrEmpty(SearchQuery))
        {
            SearchQuery = string.Empty;
        }
    }

    /// <summary>
    /// 領域指定キャプチャの開始を要求します。
    /// </summary>
    [RelayCommand]
    public void RequestCaptureRegion()
    {
        CaptureRegionRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSearchQueryChanged(string value)
    {
        HasSearchQuery = !string.IsNullOrWhiteSpace(value);
        RebuildVisibleRows(SelectedItem?.Item.FilePath);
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
            StatusMessage = $"{newValue.FileName} · {newValue.FileSizeText} · {newValue.TimeAndFormatText}";
        }
    }

    private void RebuildVisibleRows(string? preferredSelectedPath)
    {
        IReadOnlyList<WorkspaceGroup> groups = WorkspaceQueryService.FilterAndGroup(
            _allItems,
            SearchQuery,
            _clock());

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

        UpdateCountsAndEmptyStates();
        RestoreSelection(preferredSelectedPath);
    }

    private void UpdateCountsAndEmptyStates()
    {
        TotalItemCount = _allItems.Count;
        FilteredItemCount = _visibleItems.Count;
        HasSearchQuery = !string.IsNullOrWhiteSpace(SearchQuery);
        IsEmpty = TotalItemCount == 0;
        IsSearchEmpty = TotalItemCount > 0 && FilteredItemCount == 0;

        CountSummaryText = HasSearchQuery
            ? $"{FilteredItemCount} / {TotalItemCount} 件"
            : $"{TotalItemCount} 件";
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
            _itemViewModels.Remove(key);
        }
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
