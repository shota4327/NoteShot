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
    private int _loadRequested;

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
        if (Thumbnail is not null || Interlocked.Exchange(ref _loadRequested, 1) != 0)
        {
            return;
        }

        _ = LoadThumbnailCoreAsync();
    }

    private async Task LoadThumbnailCoreAsync()
    {
        BitmapSource? loaded = await _thumbnailLoader.LoadThumbnailAsync(Item).ConfigureAwait(false);
        if (loaded is null)
        {
            return;
        }

        Dispatcher? dispatcher = WpfApplication.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            await dispatcher.BeginInvoke(() => Thumbnail = loaded);
            return;
        }

        Thumbnail = loaded;
    }
}
