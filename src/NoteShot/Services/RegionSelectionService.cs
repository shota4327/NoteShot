using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.ViewModels;
using NoteShot.Views;

namespace NoteShot.Services;

/// <summary>
/// 画面凍結オーバーレイを表示し、ユーザーに対話的な領域選択を実行させるサービスインターフェースです。
/// </summary>
public interface IRegionSelectionService
{
    /// <summary>
    /// 領域選択オーバーレイを起動し、確定された領域のキャプチャ結果を返します。キャンセル時は <see langword="null"/> を返します。
    /// </summary>
    /// <param name="includeMouseCursor">撮影画像へマウスカーソルを合成する場合は <see langword="true"/>。</param>
    /// <returns>確定されたキャプチャ結果。キャンセルまたは多重起動時は <see langword="null"/>。</returns>
    CaptureResult? CaptureRegionInteractive(bool includeMouseCursor = false);
}

/// <summary>
/// 仮想デスクトップの瞬間スナップショット取得、ウィンドウ/UI 要素検出、
/// および <see cref="CaptureOverlayWindow"/> のモーダル表示を統合制御するサービスです。
/// </summary>
public sealed class RegionSelectionService : IRegionSelectionService
{
    private readonly ICaptureService _captureService;
    private readonly DpiCoordinateService _dpiCoordinateService;
    private readonly IWindowRegionDetector _windowRegionDetector;
    private bool _isSelecting;

    /// <summary>
    /// <see cref="RegionSelectionService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public RegionSelectionService(
        ICaptureService captureService,
        DpiCoordinateService dpiCoordinateService,
        IWindowRegionDetector windowRegionDetector)
    {
        _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        _dpiCoordinateService = dpiCoordinateService ?? throw new ArgumentNullException(nameof(dpiCoordinateService));
        _windowRegionDetector = windowRegionDetector ?? throw new ArgumentNullException(nameof(windowRegionDetector));
    }

    /// <inheritdoc />
    public CaptureResult? CaptureRegionInteractive(bool includeMouseCursor = false)
    {
        if (_isSelecting)
        {
            return null;
        }

        _isSelecting = true;
        try
        {
            return ExecuteSelectionFlow(includeMouseCursor);
        }
        finally
        {
            _isSelecting = false;
        }
    }

    private CaptureResult? ExecuteSelectionFlow(bool includeMouseCursor)
    {
        IReadOnlyList<MonitorInfo> monitors = _dpiCoordinateService.GetMonitors();
        PixelRect virtualBounds = _dpiCoordinateService.GetVirtualScreenBounds();
        if (virtualBounds.IsEmpty)
        {
            virtualBounds = DpiCoordinateService.GetVirtualScreenBounds(monitors);
        }

        if (virtualBounds.IsEmpty)
        {
            return null;
        }

        // オーバーレイ自身やフォーカス移動によるメニュー消失を防ぐため、表示直前に静止画とウィンドウ矩形を取得する
        DateTimeOffset capturedAt = DateTimeOffset.Now;
        BitmapSource snapshot = _captureService.CaptureRegion(virtualBounds, includeMouseCursor);
        IReadOnlyList<DetectedRegion> initialRegions = _windowRegionDetector.DetectWindowRegions(virtualBounds);

        var viewModel = new CaptureOverlayViewModel(virtualBounds, monitors, initialRegions);
        var magnifierBuilder = new MagnifierImageBuilder(snapshot, virtualBounds);

        var overlayWindow = new CaptureOverlayWindow(
            snapshot,
            viewModel,
            magnifierBuilder,
            _windowRegionDetector);

        bool? dialogResult = overlayWindow.ShowDialog();
        if (dialogResult != true || viewModel.ConfirmedRegion is not { IsEmpty: false } selectedBounds)
        {
            return null;
        }

        BitmapSource cropped = OverlaySelectionCalculator.CropFromSnapshot(snapshot, virtualBounds, selectedBounds);
        string title = string.IsNullOrWhiteSpace(viewModel.ConfirmedWindowTitle)
            ? "Region"
            : viewModel.ConfirmedWindowTitle;

        return new CaptureResult(
            cropped,
            selectedBounds,
            CaptureMode.Region,
            title,
            capturedAt);
    }
}
