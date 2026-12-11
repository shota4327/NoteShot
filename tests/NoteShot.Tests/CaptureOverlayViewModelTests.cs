using NoteShot.Models;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="CaptureOverlayViewModel"/> のホバー検出・ドラッグ選択・1px微調整・キャンセル操作に関する単体テストです。
/// </summary>
public sealed class CaptureOverlayViewModelTests
{
    private static readonly PixelRect DefaultVirtualBounds = new(0, 0, 1920, 1080);

    private static IReadOnlyList<MonitorInfo> CreateDefaultMonitors() =>
    [
        new MonitorInfo(DefaultVirtualBounds, new PixelRect(0, 0, 1920, 1040), 96, 96, IsPrimary: true)
    ];

    /// <summary>
    /// ホバー中に最小要素がハイライトされ、ドラッグ閾値以内のクリックで即座に確定撮影されることを検証します。
    /// </summary>
    [Fact]
    public void ClickWithinThreshold_ConfirmsHighlightedRegionImmediately()
    {
        var hwnd = new nint(10);
        var regions = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 500, 400), "MainWindow", 0, 0, hwnd, true),
            new(new PixelRect(120, 120, 150, 60), "SaveButton", 0, 2, hwnd, false)
        };
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors(), regions);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.UpdatePointerPosition(150, 150);
        Assert.Equal("SaveButton", vm.HighlightedRegion?.Title);

        vm.BeginPointerPress(150, 150);
        vm.UpdatePointerPosition(152, 152);
        vm.CompletePointerRelease(152, 152);

        Assert.True(closed);
        Assert.False(vm.IsCancelled);
        Assert.Equal(new PixelRect(120, 120, 150, 60), vm.ConfirmedRegion);
        Assert.Equal("SaveButton", vm.ConfirmedWindowTitle);
    }

    /// <summary>
    /// 逆方向ドラッグ時に正規化された任意矩形が確定されることを検証します。
    /// </summary>
    [Fact]
    public void ReverseDragPastThreshold_NormalizesAndConfirmsSelection()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.BeginPointerPress(300, 250);
        vm.UpdatePointerPosition(200, 150);

        Assert.Equal(OverlayInteractionState.Dragging, vm.State);
        Assert.True(vm.IsDragging);
        Assert.Equal(new PixelRect(200, 150, 101, 101), vm.SelectionRect);

        vm.CompletePointerRelease(200, 150);

        Assert.True(closed);
        Assert.False(vm.IsCancelled);
        Assert.Equal(new PixelRect(200, 150, 101, 101), vm.ConfirmedRegion);
        Assert.Equal("Region", vm.ConfirmedWindowTitle);
    }

    /// <summary>
    /// ドラッグ中の右クリックでホバー状態へ復帰し、ホバー中の右クリックおよび Esc でキャンセルされることを検証します。
    /// </summary>
    [Fact]
    public void RightClickAndCancel_RespectsCurrentInteractionState()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());
        int closeCount = 0;
        vm.CloseRequested += (_, _) => closeCount++;

        vm.BeginPointerPress(100, 100);
        vm.UpdatePointerPosition(220, 220);
        Assert.Equal(OverlayInteractionState.Dragging, vm.State);

        // ドラッグ中右クリック: 選択を破棄して再選択状態へ戻る
        vm.HandleRightClick();
        Assert.Equal(OverlayInteractionState.Hovering, vm.State);
        Assert.Equal(PixelRect.Empty, vm.SelectionRect);
        Assert.Equal(0, closeCount);

        // ホバー中右クリック: オーバーレイをキャンセル終了する
        vm.HandleRightClick();
        Assert.True(vm.IsCancelled);
        Assert.Null(vm.ConfirmedRegion);
        Assert.Equal(1, closeCount);
    }

    /// <summary>
    /// 矢印キーによるホバー時のカーソル 1px/10px 移動、およびドラッグ時の 1px 位置移動・サイズ変更を検証します。
    /// </summary>
    [Fact]
    public void ArrowKeys_NudgeCursorInHoverAndTranslateOrResizeSelectionInDragging()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());
        var cursorRequests = new List<(int X, int Y)>();
        vm.CursorMoveRequested += (_, pos) => cursorRequests.Add(pos);

        vm.UpdatePointerPosition(500, 400);
        vm.HandleArrowKey(1, 0, isShiftPressed: false);
        Assert.Equal(501, vm.CursorPhysicalX);
        Assert.Equal((501, 400), cursorRequests[^1]);

        vm.HandleArrowKey(0, -1, isShiftPressed: true);
        Assert.Equal(390, vm.CursorPhysicalY);

        // ドラッグ開始後: 矢印キーで位置 1px 移動、Shift + 矢印でサイズ 1px 変更
        vm.BeginPointerPress(100, 100);
        vm.UpdatePointerPosition(199, 199);
        Assert.Equal(new PixelRect(100, 100, 100, 100), vm.SelectionRect);

        vm.HandleArrowKey(1, 1, isShiftPressed: false);
        Assert.Equal(new PixelRect(101, 101, 100, 100), vm.SelectionRect);

        vm.HandleArrowKey(-1, 1, isShiftPressed: true);
        Assert.Equal(new PixelRect(101, 101, 99, 101), vm.SelectionRect);
    }

    /// <summary>
    /// 非同期の UI Automation 候補マージ後に、現在のホバー位置でより小さい UI 要素へ再ヒットすることを検証します。
    /// </summary>
    [Fact]
    public void MergeDetectedRegions_UpdatesHoverHighlightToSmallerUiElement()
    {
        var hwnd = new nint(55);
        var initial = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 800, 600), "Browser", 0, 0, hwnd, true)
        };
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors(), initial);
        vm.UpdatePointerPosition(150, 150);
        Assert.Equal("Browser", vm.HighlightedRegion?.Title);

        vm.MergeDetectedRegions(
        [
            new DetectedRegion(new PixelRect(130, 130, 100, 36), "AddressBar", 0, 2, hwnd, false)
        ]);

        Assert.Equal("AddressBar", vm.HighlightedRegion?.Title);
        Assert.Equal(new PixelRect(130, 130, 100, 36), vm.HighlightedRegion?.Bounds);
    }
}
