using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// キャプチャ実行から自動保存・クリップボード自動コピーまでの一連のフローを統合制御するコーディネーターです。
/// </summary>
public sealed class CaptureCoordinator
{
    private readonly ICaptureService _captureService;
    private readonly ICaptureSaveService _saveService;
    private readonly IClipboardService _clipboardService;
    private readonly IRegionSelectionService? _regionSelectionService;

    /// <summary>
    /// <see cref="CaptureCoordinator"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="captureService">画面キャプチャサービス。</param>
    /// <param name="saveService">画像保存サービス。</param>
    /// <param name="clipboardService">クリップボードコピーサービス。</param>
    /// <param name="regionSelectionService">領域選択オーバーレイサービス（省略可）。</param>
    public CaptureCoordinator(
        ICaptureService captureService,
        ICaptureSaveService saveService,
        IClipboardService clipboardService,
        IRegionSelectionService? regionSelectionService = null)
    {
        _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        _saveService = saveService ?? throw new ArgumentNullException(nameof(saveService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _regionSelectionService = regionSelectionService;
    }

    /// <summary>
    /// 直近で成功したキャプチャ結果を取得します。
    /// </summary>
    public CaptureResult? LastCaptureResult { get; private set; }

    /// <summary>
    /// 指定されたモードで画面を撮影し、設定に従って自動保存およびクリップボードコピーを実行します。
    /// </summary>
    /// <param name="mode">実行するキャプチャモード。</param>
    /// <param name="settings">参照するアプリケーション設定。</param>
    /// <returns>処理完了後のキャプチャ結果。対象外モードまたは撮影キャンセル時は <see langword="null"/>。</returns>
    public CaptureResult? ExecuteCapture(CaptureMode mode, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        CaptureResult? captured = mode switch
        {
            CaptureMode.FullScreen => _captureService.CaptureFullScreen(settings.FullScreenTarget),
            CaptureMode.ActiveWindow => _captureService.CaptureActiveWindow(),
            CaptureMode.Region => _regionSelectionService?.CaptureRegionInteractive(),
            _ => null
        };

        if (captured is null)
        {
            return null;
        }

        string savedFilePath = _saveService.Save(
            captured.Image,
            settings,
            captured.CapturedAt,
            captured.WindowTitle);

        bool copiedToClipboard = settings.CopyImageToClipboard
            && _clipboardService.TrySetImage(captured.Image);

        CaptureResult completedResult = captured with
        {
            SavedFilePath = savedFilePath,
            CopiedToClipboard = copiedToClipboard
        };

        LastCaptureResult = completedResult;
        return completedResult;
    }
}
