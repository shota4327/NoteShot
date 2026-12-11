using System.IO;
using System.Windows.Media.Imaging;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// キャプチャ実行から自動保存・QRコード解析・クリップボード自動コピー・完了通知までの一連のフローを統合制御するコーディネーターです。
/// </summary>
public sealed class CaptureCoordinator
{
    private readonly ICaptureService _captureService;
    private readonly ICaptureSaveService _saveService;
    private readonly IClipboardService _clipboardService;
    private readonly IRegionSelectionService? _regionSelectionService;
    private readonly IQrCodeService? _qrCodeService;
    private readonly INotificationService? _notificationService;
    private readonly IWorkspaceService? _workspaceService;
    private readonly Func<AppSettings, string>? _saveDirectoryResolver;

    /// <summary>
    /// <see cref="CaptureCoordinator"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="captureService">画面キャプチャサービス。</param>
    /// <param name="saveService">画像保存サービス。</param>
    /// <param name="clipboardService">クリップボードコピーサービス。</param>
    /// <param name="regionSelectionService">領域選択オーバーレイサービス（省略可）。</param>
    /// <param name="qrCodeService">QR コード解析サービス（省略可）。</param>
    /// <param name="notificationService">完了通知サービス（省略可）。</param>
    /// <param name="workspaceService">履歴自動整理用ワークスペースサービス（省略可）。</param>
    /// <param name="saveDirectoryResolver">保存先ディレクトリ解決関数（省略可）。</param>
    public CaptureCoordinator(
        ICaptureService captureService,
        ICaptureSaveService saveService,
        IClipboardService clipboardService,
        IRegionSelectionService? regionSelectionService = null,
        IQrCodeService? qrCodeService = null,
        INotificationService? notificationService = null,
        IWorkspaceService? workspaceService = null,
        Func<AppSettings, string>? saveDirectoryResolver = null)
    {
        _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        _saveService = saveService ?? throw new ArgumentNullException(nameof(saveService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _regionSelectionService = regionSelectionService;
        _qrCodeService = qrCodeService;
        _notificationService = notificationService;
        _workspaceService = workspaceService;
        _saveDirectoryResolver = saveDirectoryResolver;
    }

    /// <summary>
    /// キャプチャおよび保存処理が正常に完了したときに発生します。
    /// </summary>
    public event EventHandler<CaptureResult>? CaptureCompleted;

    /// <summary>
    /// 直近で成功したキャプチャ結果を取得します。
    /// </summary>
    public CaptureResult? LastCaptureResult { get; private set; }

    /// <summary>
    /// 指定されたモードで画面を撮影し、設定に従って自動保存・QRコード解析・クリップボードコピー・通知を実行します。
    /// </summary>
    /// <param name="mode">実行するキャプチャモード。</param>
    /// <param name="settings">参照するアプリケーション設定。</param>
    /// <returns>処理完了後のキャプチャ結果。対象外モードまたは撮影キャンセル時は <see langword="null"/>。</returns>
    public CaptureResult? ExecuteCapture(CaptureMode mode, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        CaptureResult? captured = CaptureByMode(mode, settings);
        if (captured is null)
        {
            return null;
        }

        string savedFilePath = _saveService.Save(
            captured.Image,
            settings,
            captured.CapturedAt,
            captured.WindowTitle);

        QrCodeResult? qrCode = settings.EnableQrAutoRead
            ? _qrCodeService?.Decode(captured.Image)
            : null;

        (bool copiedImage, bool qrCodeCopied) = CopyResultToClipboard(captured.Image, qrCode, settings);

        CaptureResult completedResult = captured with
        {
            SavedFilePath = savedFilePath,
            CopiedToClipboard = copiedImage,
            QrCode = qrCode,
            QrCodeCopiedToClipboard = qrCodeCopied
        };

        LastCaptureResult = completedResult;

        PruneHistoryIfConfigured(savedFilePath, settings);

        if (settings.ShowCompletionNotification)
        {
            _notificationService?.ShowCaptureCompleted(completedResult);
        }

        CaptureCompleted?.Invoke(this, completedResult);
        return completedResult;
    }

    private void PruneHistoryIfConfigured(string savedFilePath, AppSettings settings)
    {
        if (_workspaceService is null)
        {
            return;
        }

        if (settings.MaxHistoryCount is not > 0 && settings.MaxHistoryDays is not > 0)
        {
            return;
        }

        try
        {
            string? directory = _saveDirectoryResolver?.Invoke(settings) ?? Path.GetDirectoryName(savedFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                _workspaceService.PruneHistory(directory, settings);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 自動整理の単発失敗で撮影完了フローを中断しない
        }
    }

    private CaptureResult? CaptureByMode(CaptureMode mode, AppSettings settings)
    {
        return mode switch
        {
            CaptureMode.FullScreen => _captureService.CaptureFullScreen(settings.FullScreenTarget),
            CaptureMode.ActiveWindow => _captureService.CaptureActiveWindow(),
            CaptureMode.Region => _regionSelectionService?.CaptureRegionInteractive(),
            _ => null
        };
    }

    private (bool CopiedImage, bool QrCodeCopied) CopyResultToClipboard(
        BitmapSource image,
        QrCodeResult? qrCode,
        AppSettings settings)
    {
        if (qrCode is not null)
        {
            // QR コード検出時はテキストの自動コピーを優先し、画像コピーによる上書きを行わない
            bool qrCopied = _clipboardService.TrySetText(qrCode.Text);
            return (false, qrCopied);
        }

        bool imageCopied = settings.CopyImageToClipboard
            && _clipboardService.TrySetImage(image);
        return (imageCopied, false);
    }
}
