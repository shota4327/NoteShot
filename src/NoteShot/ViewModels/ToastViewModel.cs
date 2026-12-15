using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NoteShot.Models;
using NoteShot.Services;

namespace NoteShot.ViewModels;

/// <summary>
/// 撮影完了通知トーストの表示内容とユーザー操作コマンドを管理する ViewModel です。
/// </summary>
public sealed class ToastViewModel : ObservableObject
{
    /// <summary>
    /// 通常撮影時の自動クローズ待機時間（秒）。
    /// </summary>
    public const int DefaultAutoCloseSeconds = 4;

    /// <summary>
    /// QR コード検出時の自動クローズ待機時間（秒）。
    /// </summary>
    public const int QrAutoCloseSeconds = 6;

    /// <summary>
    /// QR コード読み取り結果プレビューの最大文字数。
    /// </summary>
    public const int MaxQrPreviewLength = 120;

    /// <summary>
    /// 警告・エラー通知時の自動クローズ待機時間（秒）。
    /// </summary>
    public const int AlertAutoCloseSeconds = 8;

    private readonly CaptureResult? _result;
    private readonly IClipboardService? _clipboardService;
    private readonly IExternalLauncherService? _externalLauncherService;
    private readonly Action? _customActionCallback;
    private string _statusFeedback = string.Empty;

    /// <summary>
    /// キャプチャ完了通知用の <see cref="ToastViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="result">完了したキャプチャ結果。</param>
    /// <param name="clipboardService">クリップボード操作サービス。</param>
    /// <param name="externalLauncherService">ブラウザ・ビューアー起動サービス。</param>
    public ToastViewModel(
        CaptureResult result,
        IClipboardService clipboardService,
        IExternalLauncherService externalLauncherService)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _externalLauncherService = externalLauncherService ?? throw new ArgumentNullException(nameof(externalLauncherService));

        Title = BuildTitle(result);
        Subtitle = BuildSubtitle(result);
        AlertMessage = string.Empty;
        QrCodePreviewText = BuildQrPreviewText(result.QrCode?.Text);
        ActionLabel = string.Empty;
        AutoCloseDuration = TimeSpan.FromSeconds(HasQrCode ? QrAutoCloseSeconds : DefaultAutoCloseSeconds);

        OpenUrlCommand = new RelayCommand(ExecuteOpenUrl, () => CanOpenUrl);
        CopyImageCommand = new RelayCommand(ExecuteCopyImage, () => CanCopyImage);
        OpenFileCommand = new RelayCommand(ExecuteOpenFile, () => CanOpenFile);
        CustomActionCommand = new RelayCommand(ExecuteCustomAction, () => CanExecuteCustomAction);
        CloseCommand = new RelayCommand(RequestClose);
    }

    /// <summary>
    /// 警告・エラー通知用の <see cref="ToastViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="alert">表示する警告またはエラー通知。</param>
    public ToastViewModel(AlertNotification alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        IsAlert = true;
        IsWarning = alert.Severity == AlertSeverity.Warning;
        IsError = alert.Severity == AlertSeverity.Error;
        Title = alert.Title;
        Subtitle = string.Empty;
        AlertMessage = alert.Message;
        QrCodePreviewText = string.Empty;
        ActionLabel = alert.ActionLabel ?? string.Empty;
        _customActionCallback = alert.ActionCallback;

        int closeSeconds = alert.AutoCloseSeconds is > 0
            ? alert.AutoCloseSeconds.Value
            : AlertAutoCloseSeconds;
        AutoCloseDuration = TimeSpan.FromSeconds(closeSeconds);

        OpenUrlCommand = new RelayCommand(ExecuteOpenUrl, () => CanOpenUrl);
        CopyImageCommand = new RelayCommand(ExecuteCopyImage, () => CanCopyImage);
        OpenFileCommand = new RelayCommand(ExecuteOpenFile, () => CanOpenFile);
        CustomActionCommand = new RelayCommand(ExecuteCustomAction, () => CanExecuteCustomAction);
        CloseCommand = new RelayCommand(RequestClose);
    }

    /// <summary>
    /// トーストを閉じるべきタイミングを通知するイベントです。
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// 通知ヘッダーに表示するタイトル文字列を取得します。
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 画像サイズやファイル名などの補足テキストを取得します。
    /// </summary>
    public string Subtitle { get; }

    /// <summary>
    /// プレビュー表示する撮影サムネイル画像を取得します（アラート通知時は <see langword="null"/>）。
    /// </summary>
    public BitmapSource? Thumbnail => _result?.Image;

    /// <summary>
    /// プレビュー表示するサムネイル画像を保持しているかを取得します。
    /// </summary>
    public bool HasThumbnail => _result?.Image is not null;

    /// <summary>
    /// 警告またはエラーのアラート通知モードであるかを取得します。
    /// </summary>
    public bool IsAlert { get; }

    /// <summary>
    /// 警告通知であるかを取得します。
    /// </summary>
    public bool IsWarning { get; }

    /// <summary>
    /// エラー通知であるかを取得します。
    /// </summary>
    public bool IsError { get; }

    /// <summary>
    /// 警告・エラー通知の本文メッセージを取得します。
    /// </summary>
    public string AlertMessage { get; }

    /// <summary>
    /// 警告・エラー通知の本文メッセージを表示対象とするかを取得します。
    /// </summary>
    public bool HasAlertMessage => !string.IsNullOrWhiteSpace(AlertMessage);

    /// <summary>
    /// 補足テキストを表示対象とするかを取得します。
    /// </summary>
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    /// <summary>
    /// 撮影画像から QR コードが検出されたかを取得します。
    /// </summary>
    public bool HasQrCode => _result?.QrCode is not null;

    /// <summary>
    /// 検出された QR コードの全文（ツールチップ表示用）を取得します。
    /// </summary>
    public string QrCodeText => _result?.QrCode?.Text ?? string.Empty;

    /// <summary>
    /// カード表示用に整形・短縮された QR コード読み取り結果プレビューを取得します。
    /// </summary>
    public string QrCodePreviewText { get; }

    /// <summary>
    /// 有効な HTTP/HTTPS URL としてブラウザで開けるかを取得します。
    /// </summary>
    public bool CanOpenUrl => _result?.QrCode is { IsUrl: true, Url: not null };

    /// <summary>
    /// 保存された画像ファイルを既定ビューアーで開けるかを取得します。
    /// </summary>
    public bool CanOpenFile => !string.IsNullOrWhiteSpace(_result?.SavedFilePath);

    /// <summary>
    /// QR コード検出時に画像自体をクリップボードへコピーするボタンを表示できるかを取得します。
    /// </summary>
    public bool CanCopyImage => HasQrCode;

    /// <summary>
    /// 汎用アクションボタンのラベル文字列を取得します。
    /// </summary>
    public string ActionLabel { get; }

    /// <summary>
    /// 汎用アクションボタンが実行可能であるかを取得します。
    /// </summary>
    public bool CanExecuteCustomAction => !string.IsNullOrWhiteSpace(ActionLabel) && _customActionCallback is not null;

    /// <summary>
    /// トースト下部に表示可能なアクションボタンが 1 つ以上存在するかを取得します。
    /// </summary>
    public bool HasActionButtons => CanOpenUrl || CanCopyImage || CanOpenFile || CanExecuteCustomAction;

    /// <summary>
    /// アクション操作の結果として表示する一時的なフィードバック文字列を取得します。
    /// </summary>
    public string StatusFeedback
    {
        get => _statusFeedback;
        private set
        {
            if (SetProperty(ref _statusFeedback, value))
            {
                OnPropertyChanged(nameof(HasStatusFeedback));
            }
        }
    }

    /// <summary>
    /// 一時的なフィードバック文字列が表示対象であるかを取得します。
    /// </summary>
    public bool HasStatusFeedback => !string.IsNullOrEmpty(_statusFeedback);

    /// <summary>
    /// トーストを自動で閉じるまでの待機時間を取得します。
    /// </summary>
    public TimeSpan AutoCloseDuration { get; }

    /// <summary>
    /// 検出した URL を既定ブラウザで開くコマンドを取得します。
    /// </summary>
    public IRelayCommand OpenUrlCommand { get; }

    /// <summary>
    /// 撮影画像そのものをクリップボードへコピーするコマンドを取得します。
    /// </summary>
    public IRelayCommand CopyImageCommand { get; }

    /// <summary>
    /// 保存された画像ファイルを既定ビューアーで開くコマンドを取得します。
    /// </summary>
    public IRelayCommand OpenFileCommand { get; }

    /// <summary>
    /// 警告・エラー通知上の汎用アクション（設定画面を開く等）を実行するコマンドを取得します。
    /// </summary>
    public IRelayCommand CustomActionCommand { get; }

    /// <summary>
    /// トーストを閉じるコマンドを取得します。
    /// </summary>
    public IRelayCommand CloseCommand { get; }

    private static string BuildTitle(CaptureResult result)
    {
        if (result.QrCode is null)
        {
            return "キャプチャを保存しました";
        }

        return result.QrCodeCopiedToClipboard
            ? "QRコードを読み取り・コピーしました"
            : "QRコードを読み取りました";
    }

    private static string BuildSubtitle(CaptureResult result)
    {
        var parts = new List<string>
        {
            $"{result.Bounds.Width} × {result.Bounds.Height} px"
        };

        if (!string.IsNullOrWhiteSpace(result.SavedFilePath))
        {
            parts.Add(Path.GetFileName(result.SavedFilePath));
        }

        if (result.QrCode is null && result.CopiedToClipboard)
        {
            parts.Add("コピー済み");
        }

        return string.Join(" ・ ", parts);
    }

    private static string BuildQrPreviewText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        string normalized = rawText
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        if (normalized.Length <= MaxQrPreviewLength)
        {
            return normalized;
        }

        return $"{normalized[..(MaxQrPreviewLength - 1)]}…";
    }

    private void ExecuteOpenUrl()
    {
        if (_result?.QrCode is not { IsUrl: true, Url: { } url } || _externalLauncherService is null)
        {
            return;
        }

        if (_externalLauncherService.TryOpenUrl(url))
        {
            RequestClose();
            return;
        }

        StatusFeedback = "ブラウザを起動できませんでした";
    }

    private void ExecuteCopyImage()
    {
        if (_result is null || _clipboardService is null)
        {
            return;
        }

        StatusFeedback = _clipboardService.TrySetImage(_result.Image)
            ? "画像をクリップボードにコピーしました"
            : "画像のコピーに失敗しました";
    }

    private void ExecuteOpenFile()
    {
        if (_result is null || string.IsNullOrWhiteSpace(_result.SavedFilePath) || _externalLauncherService is null)
        {
            return;
        }

        if (_externalLauncherService.TryOpenFile(_result.SavedFilePath))
        {
            RequestClose();
            return;
        }

        StatusFeedback = "画像ファイルを開けませんでした";
    }

    private void ExecuteCustomAction()
    {
        _customActionCallback?.Invoke();
        RequestClose();
    }

    private void RequestClose()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
