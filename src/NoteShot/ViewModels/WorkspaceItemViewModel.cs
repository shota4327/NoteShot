using System.Globalization;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NoteShot.Models;
using NoteShot.Services;
using WpfApplication = System.Windows.Application;

namespace NoteShot.ViewModels;

/// <summary>
/// ワークスペース一覧に表示される 1 件のサムネイルカードの表現状態と非同期サムネイル読み込みを管理します。
/// </summary>
public sealed partial class WorkspaceItemViewModel : ObservableObject
{
    private readonly IThumbnailLoaderService _thumbnailLoader;
    private readonly Lock _thumbnailStateLock = new();
    private CancellationTokenSource? _loadCts;
    private int _loadVersion;
    private bool _isLoading;

    [ObservableProperty]
    private BitmapSource? _thumbnail;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isRenaming;

    [ObservableProperty]
    private string _editingName = string.Empty;

    /// <summary>
    /// <see cref="WorkspaceItemViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="item">対象のワークスペースアイテム。</param>
    /// <param name="thumbnailLoader">サムネイル非同期ローダー。</param>
    public WorkspaceItemViewModel(WorkspaceItem item, IThumbnailLoaderService thumbnailLoader)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        _thumbnailLoader = thumbnailLoader ?? throw new ArgumentNullException(nameof(thumbnailLoader));
    }

    /// <summary>
    /// 基になる履歴アイテムを取得します。
    /// </summary>
    public WorkspaceItem Item { get; }

    /// <summary>
    /// カード上に表示するタイトル（抽出タイトル）を取得します。
    /// </summary>
    public string DisplayTitle => Item.ExtractedTitle;

    /// <summary>
    /// 拡張子を含むファイル名を取得します。
    /// </summary>
    public string FileName => Item.FileName;

    /// <summary>
    /// 時刻・形式を表す補助テキストを取得します。
    /// </summary>
    public string TimeAndFormatText
    {
        get
        {
            string timeText = Item.CapturedAt.ToLocalTime().ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(Item.FormatLabel)
                ? timeText
                : $"{timeText} · {Item.FormatLabel}";
        }
    }

    /// <summary>
    /// ツールチップ表示用の詳細テキストを取得します。
    /// </summary>
    public string ToolTipText =>
        $"{Item.FileName}\n撮影日時: {Item.CapturedAt.ToLocalTime():yyyy/MM/dd HH:mm:ss}\nサイズ: {Item.FormattedFileSize}";

    /// <summary>
    /// ファイルサイズ表記を取得します。
    /// </summary>
    public string FileSizeText => Item.FormattedFileSize;

    /// <summary>
    /// サムネイルが未読み込みの場合にバックグラウンドで非同期読み込みを開始します。
    /// </summary>
    public void EnsureThumbnailLoaded()
    {
        _ = EnsureThumbnailLoadedAsync();
    }

    /// <summary>
    /// サムネイルが未読み込みの場合に非同期読み込みを開始し、完了まで待機します。
    /// </summary>
    /// <returns>読み込み処理の完了を表すタスク。</returns>
    public Task EnsureThumbnailLoadedAsync()
    {
        CancellationTokenSource cts;
        int version;

        lock (_thumbnailStateLock)
        {
            if (Thumbnail is not null || _isLoading)
            {
                return Task.CompletedTask;
            }

            _isLoading = true;
            version = ++_loadVersion;
            cts = new CancellationTokenSource();
            _loadCts = cts;
        }

        return LoadThumbnailCoreAsync(version, cts);
    }

    /// <summary>
    /// 保持しているサムネイル参照を解放し、進行中の読み込みがあればキャンセルします。
    /// </summary>
    public void ReleaseThumbnail()
    {
        CancellationTokenSource? ctsToCancel;
        lock (_thumbnailStateLock)
        {
            _loadVersion++;
            _isLoading = false;
            ctsToCancel = _loadCts;
            _loadCts = null;
        }

        if (ctsToCancel is not null)
        {
            try
            {
                ctsToCancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 破棄競合時は無視する
            }
        }

        if (Thumbnail is not null)
        {
            Thumbnail = null;
        }
    }

    private async Task LoadThumbnailCoreAsync(int version, CancellationTokenSource cts)
    {
        try
        {
            BitmapSource? loaded = await TryDecodeThumbnailAsync(cts.Token).ConfigureAwait(false);
            if (loaded is null || !IsCurrentVersion(version))
            {
                ResetLoadingStateIfCurrent(version);
                return;
            }

            Dispatcher? dispatcher = WpfApplication.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
            {
                try
                {
                    await dispatcher.InvokeAsync(() => CompleteThumbnailLoad(loaded, version));
                }
                catch (TaskCanceledException)
                {
                    ResetLoadingStateIfCurrent(version);
                }

                return;
            }

            CompleteThumbnailLoad(loaded, version);
        }
        finally
        {
            lock (_thumbnailStateLock)
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loadCts = null;
                }
            }

            cts.Dispose();
        }
    }

    private async Task<BitmapSource?> TryDecodeThumbnailAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _thumbnailLoader.LoadThumbnailAsync(Item, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool IsCurrentVersion(int version)
    {
        lock (_thumbnailStateLock)
        {
            return _loadVersion == version;
        }
    }

    private void ResetLoadingStateIfCurrent(int version)
    {
        lock (_thumbnailStateLock)
        {
            if (_loadVersion == version)
            {
                _isLoading = false;
            }
        }
    }

    private void CompleteThumbnailLoad(BitmapSource loaded, int version)
    {
        lock (_thumbnailStateLock)
        {
            if (_loadVersion != version)
            {
                return;
            }

            _isLoading = false;
        }

        Thumbnail = loaded;

        // UI スレッド反映直前に解放が要求された場合は、再代入による参照残留を打ち消す
        if (!IsCurrentVersion(version) && Thumbnail is not null)
        {
            Thumbnail = null;
        }
    }
}
