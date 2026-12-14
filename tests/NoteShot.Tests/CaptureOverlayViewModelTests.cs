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
            new(new PixelRect(150, 150, 200, 120), "SidePanel", 0, 2, hwnd, false)
        };
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors(), regions);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.UpdatePointerPosition(200, 200);
        Assert.Equal("SidePanel", vm.HighlightedRegion?.Title);

        vm.BeginPointerPress(200, 200);
        vm.UpdatePointerPosition(202, 202);
        vm.CompletePointerRelease(202, 202);

        Assert.True(closed);
        Assert.False(vm.IsCancelled);
        Assert.Equal(new PixelRect(150, 150, 200, 120), vm.ConfirmedRegion);
        Assert.Equal("SidePanel", vm.ConfirmedWindowTitle);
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
        vm.UpdatePointerPosition(200, 200);
        Assert.Equal("Browser", vm.HighlightedRegion?.Title);

        vm.MergeDetectedRegions(
        [
            new DetectedRegion(new PixelRect(150, 150, 240, 140), "ContentPane", 0, 2, hwnd, false)
        ]);

        Assert.Equal("ContentPane", vm.HighlightedRegion?.Title);
        Assert.Equal(new PixelRect(150, 150, 240, 140), vm.HighlightedRegion?.Bounds);
    }

    /// <summary>
    /// ホイール／Tab による候補階層の循環切り替えと、確定時に階層表示なしのタイトルが維持されることを検証します。
    /// </summary>
    [Fact]
    public void CycleHighlightedRegion_SwitchesBetweenPaneWindowAndDesktop()
    {
        var hwnd = new nint(77);
        var regions = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 800, 600), "Explorer", 0, 0, hwnd, true),
            new(new PixelRect(150, 180, 280, 240), "FilesPane", 0, 2, hwnd, false)
        };
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors(), regions);

        vm.UpdatePointerPosition(250, 250);
        Assert.Equal("FilesPane", vm.HighlightedRegion?.Title);
        Assert.Equal("FilesPane  (1/3)", vm.HudTitle);

        vm.CycleHighlightedRegion(1);
        Assert.Equal("Explorer", vm.HighlightedRegion?.Title);
        Assert.Equal("Explorer  (2/3)", vm.HudTitle);

        vm.CycleHighlightedRegion(1);
        Assert.Equal("Desktop", vm.HighlightedRegion?.Title);
        Assert.Equal("Desktop  (3/3)", vm.HudTitle);

        vm.CycleHighlightedRegion(-1);
        Assert.Equal("Explorer", vm.HighlightedRegion?.Title);

        vm.ConfirmCurrentHighlight();
        Assert.Equal(new PixelRect(100, 100, 800, 600), vm.ConfirmedRegion);
        Assert.Equal("Explorer", vm.ConfirmedWindowTitle);
    }

    /// <summary>
    /// 通常ドラッグおよび逆方向ドラッグ中に Space 平行移動を行うとサイズを保ったまま移動し、
    /// 解放後も元の枠を基準に滑らかにサイズ変更を継続できることを検証します。
    /// </summary>
    [Fact]
    public void SelectionPan_NormalAndReverseDrag_PreservesSizeAndResumesResizingSmoothly()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());

        // 通常方向ドラッグ (100, 100) -> (199, 199): 100x100
        vm.BeginPointerPress(100, 100);
        vm.UpdatePointerPosition(199, 199);
        Assert.Equal(new PixelRect(100, 100, 100, 100), vm.SelectionRect);
        Assert.Equal("任意範囲", vm.HudTitle);

        Assert.True(vm.BeginSelectionPan());
        Assert.True(vm.IsPanningSelection);
        Assert.Equal("任意範囲 (移動中)", vm.HudTitle);

        vm.UpdatePointerPosition(249, 229);
        Assert.Equal(new PixelRect(150, 130, 100, 100), vm.SelectionRect);

        // Space 解放後は新しい基準位置からリサイズ継続できる
        vm.EndSelectionPan();
        Assert.False(vm.IsPanningSelection);
        Assert.Equal("任意範囲", vm.HudTitle);

        vm.UpdatePointerPosition(269, 249);
        Assert.Equal(new PixelRect(150, 130, 120, 120), vm.SelectionRect);

        // 右クリックで初期化し、逆方向ドラッグ (400, 350) -> (301, 251) でも同様に平行移動・リサイズできる
        vm.HandleRightClick();
        vm.BeginPointerPress(400, 350);
        vm.UpdatePointerPosition(301, 251);
        Assert.Equal(new PixelRect(301, 251, 100, 100), vm.SelectionRect);

        Assert.True(vm.BeginSelectionPan());
        vm.UpdatePointerPosition(261, 211);
        Assert.Equal(new PixelRect(261, 211, 100, 100), vm.SelectionRect);

        vm.EndSelectionPan();
        vm.UpdatePointerPosition(251, 201);
        Assert.Equal(new PixelRect(251, 201, 110, 110), vm.SelectionRect);
    }

    /// <summary>
    /// 負座標を含む仮想デスクトップ境界を超えて平行移動しようとしても、サイズを縮めずに境界内へ安全にクランプされることを検証します。
    /// </summary>
    [Fact]
    public void SelectionPan_ClampsSafelyWithinNegativeVirtualBounds_WithoutShrinkingSize()
    {
        var negativeBounds = new PixelRect(-1920, -200, 3840, 1400);
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(-1920, -200, 1920, 1080), new PixelRect(-1920, -200, 1920, 1040), 96, 96, IsPrimary: false),
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, IsPrimary: true)
        };
        var vm = new CaptureOverlayViewModel(negativeBounds, monitors);

        vm.BeginPointerPress(-1800, -100);
        vm.UpdatePointerPosition(-1601, 99);
        Assert.Equal(new PixelRect(-1800, -100, 200, 200), vm.SelectionRect);

        Assert.True(vm.BeginSelectionPan());
        vm.UpdatePointerPosition(-2500, -600);
        Assert.Equal(new PixelRect(-1920, -200, 200, 200), vm.SelectionRect);

        // 右下端を超えて移動した場合も 200x200 のサイズを維持してクランプされる
        vm.UpdatePointerPosition(5000, 5000);
        Assert.Equal(new PixelRect(1720, 1000, 200, 200), vm.SelectionRect);
    }

    /// <summary>
    /// 平行移動中に左マウスボタンを解放した場合、最終移動差分を適用したうえで選択が確定されることを検証します。
    /// </summary>
    [Fact]
    public void SelectionPan_LeftButtonReleaseWhilePanning_AppliesFinalDeltaAndConfirms()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.BeginPointerPress(100, 100);
        vm.UpdatePointerPosition(199, 199);
        Assert.True(vm.BeginSelectionPan());

        vm.CompletePointerRelease(219, 209);

        Assert.True(closed);
        Assert.False(vm.IsPanningSelection);
        Assert.Equal(new PixelRect(120, 110, 100, 100), vm.ConfirmedRegion);
        Assert.Equal("Region", vm.ConfirmedWindowTitle);
    }

    /// <summary>
    /// ドラッグ以外の状態では平行移動を開始できず、右クリックおよびキャンセルで平行移動状態が確実に解除されることを検証します。
    /// </summary>
    [Fact]
    public void SelectionPan_IgnoredOutsideDraggingAndResetOnRightClickOrCancel()
    {
        var vm = new CaptureOverlayViewModel(DefaultVirtualBounds, CreateDefaultMonitors());

        // Hovering 中は無視される
        Assert.False(vm.BeginSelectionPan());
        Assert.False(vm.IsPanningSelection);

        // PendingDrag 中も無視される
        vm.BeginPointerPress(100, 100);
        Assert.False(vm.BeginSelectionPan());
        Assert.False(vm.IsPanningSelection);

        // Dragging 中に開始後、右クリックで解除される
        vm.UpdatePointerPosition(180, 180);
        Assert.True(vm.BeginSelectionPan());
        Assert.True(vm.IsPanningSelection);
        vm.HandleRightClick();
        Assert.False(vm.IsPanningSelection);

        // 再度 Dragging 中に開始後、Cancel で解除される
        vm.BeginPointerPress(100, 100);
        vm.UpdatePointerPosition(180, 180);
        Assert.True(vm.BeginSelectionPan());
        vm.Cancel();
        Assert.False(vm.IsPanningSelection);
        Assert.True(vm.IsCancelled);
    }
}
