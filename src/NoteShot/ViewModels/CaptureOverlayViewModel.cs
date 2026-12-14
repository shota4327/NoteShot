using CommunityToolkit.Mvvm.ComponentModel;
using NoteShot.Models;
using NoteShot.Services;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace NoteShot.ViewModels;

/// <summary>
/// 領域選択オーバーレイのマウス／キーボード操作、自動検出ハイライト、拡大ルーペ配置、
/// および 4 枚暗幕・HUD 表示状態を管理する ViewModel です。
/// </summary>
public sealed class CaptureOverlayViewModel : ObservableObject
{
    /// <summary>
    /// 拡大ルーペパネルの固定幅（DIP）。
    /// </summary>
    public const double LoupePanelWidthDip = 168.0;

    /// <summary>
    /// 拡大ルーペパネルの固定高さ（DIP）。
    /// </summary>
    public const double LoupePanelHeightDip = 190.0;

    private const double DefaultBadgeWidthDip = 210.0;
    private const double DefaultBadgeHeightDip = 44.0;
    private const double DefaultHintBarWidthDip = 720.0;
    private const double DefaultHintBarHeightDip = 32.0;

    private readonly List<DetectedRegion> _candidates;
    private IReadOnlyList<DetectedRegion> _currentHoverHierarchy = [];
    private int _highlightCycleIndex;
    private int _dragStartX;
    private int _dragStartY;
    private double _badgeWidthDip = DefaultBadgeWidthDip;
    private double _badgeHeightDip = DefaultBadgeHeightDip;
    private double _hintBarWidthDip = DefaultHintBarWidthDip;
    private double _hintBarHeightDip = DefaultHintBarHeightDip;

    private OverlayInteractionState _state = OverlayInteractionState.Hovering;
    private bool _isPanningSelection;
    private PixelRect _selectionRect = PixelRect.Empty;
    private DetectedRegion? _highlightedRegion;
    private double _windowScaleX = 1.0;
    private double _windowScaleY = 1.0;
    private double _overlayWidthDip;
    private double _overlayHeightDip;
    private double _cursorDipX;
    private double _cursorDipY;
    private WpfRect _activeDipRect = new(0, 0, 0, 0);
    private WpfRect _topScrimRect = new(0, 0, 0, 0);
    private WpfRect _bottomScrimRect = new(0, 0, 0, 0);
    private WpfRect _leftScrimRect = new(0, 0, 0, 0);
    private WpfRect _rightScrimRect = new(0, 0, 0, 0);
    private bool _hasActiveRegion;
    private double _badgeLeftDip;
    private double _badgeTopDip;
    private double _loupeLeftDip;
    private double _loupeTopDip;
    private double _hintBarLeftDip;
    private double _hintBarTopDip;
    private string _hudText = string.Empty;
    private string _hudTitle = string.Empty;
    private string _loupeCoordinatesText = "X: 0, Y: 0";

    /// <summary>
    /// <see cref="CaptureOverlayViewModel"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public CaptureOverlayViewModel(
        PixelRect virtualBounds,
        IReadOnlyList<MonitorInfo> monitors,
        IReadOnlyList<DetectedRegion>? initialRegions = null)
    {
        if (virtualBounds.IsEmpty)
        {
            throw new ArgumentException("仮想デスクトップ境界が空です。", nameof(virtualBounds));
        }

        VirtualScreenBounds = virtualBounds;
        Monitors = monitors ?? throw new ArgumentNullException(nameof(monitors));
        _candidates = initialRegions is null ? [] : [.. initialRegions.Where(r => !r.Bounds.IsEmpty)];
        InitialTopLevelWindows = _candidates.Where(r => r.IsTopLevelWindow).ToList();

        CursorPhysicalX = virtualBounds.X + (virtualBounds.Width / 2);
        CursorPhysicalY = virtualBounds.Y + (virtualBounds.Height / 2);

        UpdateOverlayDipSize();
        UpdateHoverHighlight(CursorPhysicalX, CursorPhysicalY);
        RecalculateVisuals();
    }

    /// <summary>オーバーレイを閉じる要求が発生したときに発火します。</summary>
    public event EventHandler? CloseRequested;

    /// <summary>キーボード微調整に伴い OS カーソル位置の同期が必要なときに発火します。</summary>
    public event EventHandler<(int X, int Y)>? CursorMoveRequested;

    /// <summary>仮想デスクトップ全体の物理矩形を取得します。</summary>
    public PixelRect VirtualScreenBounds { get; }

    /// <summary>接続モニター情報一覧を取得します。</summary>
    public IReadOnlyList<MonitorInfo> Monitors { get; }

    /// <summary>オーバーレイ表示前に検出済みのトップレベルウィンドウ一覧を取得します。</summary>
    public IReadOnlyList<DetectedRegion> InitialTopLevelWindows { get; }

    /// <summary>現在の操作状態を取得します。</summary>
    public OverlayInteractionState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsDragging));
            }
        }
    }

    /// <summary>現在任意矩形ドラッグ中であるかを取得します。</summary>
    public bool IsDragging => State == OverlayInteractionState.Dragging;

    /// <summary>任意矩形ドラッグ中に Space キーで選択枠を平行移動しているかを取得します。</summary>
    public bool IsPanningSelection
    {
        get => _isPanningSelection;
        private set => SetProperty(ref _isPanningSelection, value);
    }

    /// <summary>現在選択またはハイライト中の有効な領域が存在するかを取得します。</summary>
    public bool HasActiveRegion
    {
        get => _hasActiveRegion;
        private set => SetProperty(ref _hasActiveRegion, value);
    }

    /// <summary>現在のカーソル物理 X 座標を取得します。</summary>
    public int CursorPhysicalX { get; private set; }

    /// <summary>現在のカーソル物理 Y 座標を取得します。</summary>
    public int CursorPhysicalY { get; private set; }

    /// <summary>ドラッグで確定中の物理矩形を取得します。</summary>
    public PixelRect SelectionRect
    {
        get => _selectionRect;
        private set => SetProperty(ref _selectionRect, value);
    }

    /// <summary>ホバー中に自動検出されたハイライト候補を取得します。</summary>
    public DetectedRegion? HighlightedRegion
    {
        get => _highlightedRegion;
        private set => SetProperty(ref _highlightedRegion, value);
    }

    /// <summary>確定された物理ピクセル矩形を取得します（未確定またはキャンセル時は <see langword="null"/>）。</summary>
    public PixelRect? ConfirmedRegion { get; private set; }

    /// <summary>確定された領域のタイトルまたはモード名を取得します。</summary>
    public string? ConfirmedWindowTitle { get; private set; }

    /// <summary>ユーザーによりキャンセルされたかを取得します。</summary>
    public bool IsCancelled { get; private set; }

    /// <summary>オーバーレイ全体の論理幅（DIP）を取得します。</summary>
    public double OverlayWidthDip
    {
        get => _overlayWidthDip;
        private set => SetProperty(ref _overlayWidthDip, value);
    }

    /// <summary>オーバーレイ全体の論理高さ（DIP）を取得します。</summary>
    public double OverlayHeightDip
    {
        get => _overlayHeightDip;
        private set => SetProperty(ref _overlayHeightDip, value);
    }

    /// <summary>カーソルのキャンバス論理 X 座標（DIP）を取得します。</summary>
    public double CursorDipX
    {
        get => _cursorDipX;
        private set => SetProperty(ref _cursorDipX, value);
    }

    /// <summary>カーソルのキャンバス論理 Y 座標（DIP）を取得します。</summary>
    public double CursorDipY
    {
        get => _cursorDipY;
        private set => SetProperty(ref _cursorDipY, value);
    }

    /// <summary>アクティブ選択／ハイライト枠のキャンバス論理矩形（DIP）を取得します。</summary>
    public WpfRect ActiveDipRect
    {
        get => _activeDipRect;
        private set => SetProperty(ref _activeDipRect, value);
    }

    /// <summary>上側暗幕のキャンバス論理矩形（DIP）を取得します。</summary>
    public WpfRect TopScrimRect
    {
        get => _topScrimRect;
        private set => SetProperty(ref _topScrimRect, value);
    }

    /// <summary>下側暗幕のキャンバス論理矩形（DIP）を取得します。</summary>
    public WpfRect BottomScrimRect
    {
        get => _bottomScrimRect;
        private set => SetProperty(ref _bottomScrimRect, value);
    }

    /// <summary>左側暗幕のキャンバス論理矩形（DIP）を取得します。</summary>
    public WpfRect LeftScrimRect
    {
        get => _leftScrimRect;
        private set => SetProperty(ref _leftScrimRect, value);
    }

    /// <summary>右側暗幕のキャンバス論理矩形（DIP）を取得します。</summary>
    public WpfRect RightScrimRect
    {
        get => _rightScrimRect;
        private set => SetProperty(ref _rightScrimRect, value);
    }

    /// <summary>座標・サイズ HUD バッジの左端位置（DIP）を取得します。</summary>
    public double BadgeLeftDip
    {
        get => _badgeLeftDip;
        private set => SetProperty(ref _badgeLeftDip, value);
    }

    /// <summary>座標・サイズ HUD バッジの上端位置（DIP）を取得します。</summary>
    public double BadgeTopDip
    {
        get => _badgeTopDip;
        private set => SetProperty(ref _badgeTopDip, value);
    }

    /// <summary>拡大ルーペパネルの左端位置（DIP）を取得します。</summary>
    public double LoupeLeftDip
    {
        get => _loupeLeftDip;
        private set => SetProperty(ref _loupeLeftDip, value);
    }

    /// <summary>拡大ルーペパネルの上端位置（DIP）を取得します。</summary>
    public double LoupeTopDip
    {
        get => _loupeTopDip;
        private set => SetProperty(ref _loupeTopDip, value);
    }

    /// <summary>操作ヒントバーの左端位置（DIP）を取得します。</summary>
    public double HintBarLeftDip
    {
        get => _hintBarLeftDip;
        private set => SetProperty(ref _hintBarLeftDip, value);
    }

    /// <summary>操作ヒントバーの上端位置（DIP）を取得します。</summary>
    public double HintBarTopDip
    {
        get => _hintBarTopDip;
        private set => SetProperty(ref _hintBarTopDip, value);
    }

    /// <summary>HUD バッジに表示するサイズ・座標文字列を取得します。</summary>
    public string HudText
    {
        get => _hudText;
        private set => SetProperty(ref _hudText, value);
    }

    /// <summary>HUD バッジに表示する対象ウィンドウまたは要素のタイトルを取得します。</summary>
    public string HudTitle
    {
        get => _hudTitle;
        private set => SetProperty(ref _hudTitle, value);
    }

    /// <summary>拡大ルーペに表示するカーソル物理座標文字列を取得します。</summary>
    public string LoupeCoordinatesText
    {
        get => _loupeCoordinatesText;
        private set => SetProperty(ref _loupeCoordinatesText, value);
    }

    /// <summary>
    /// オーバーレイウィンドウの DPI スケール倍率を更新し、すべての描画座標を再計算します。
    /// </summary>
    public void UpdateWindowDpiScale(double scaleX, double scaleY)
    {
        _windowScaleX = scaleX > 0 ? scaleX : 1.0;
        _windowScaleY = scaleY > 0 ? scaleY : 1.0;
        UpdateOverlayDipSize();
        RecalculateVisuals();
    }

    /// <summary>
    /// HUD バッジおよび操作ヒントバーの実測サイズ（DIP）を配置計算へ反映します。
    /// </summary>
    public void UpdateHudElementSizes(double badgeWidthDip, double badgeHeightDip, double hintBarWidthDip, double hintBarHeightDip)
    {
        bool changed = false;
        if (badgeWidthDip > 0 && badgeHeightDip > 0)
        {
            _badgeWidthDip = badgeWidthDip;
            _badgeHeightDip = badgeHeightDip;
            changed = true;
        }

        if (hintBarWidthDip > 0 && hintBarHeightDip > 0)
        {
            _hintBarWidthDip = hintBarWidthDip;
            _hintBarHeightDip = hintBarHeightDip;
            changed = true;
        }

        if (changed)
        {
            RecalculateVisuals();
        }
    }

    /// <summary>
    /// マウスカーソル移動（物理スクリーン座標）に応じてホバー検出またはドラッグ選択範囲を更新します。
    /// </summary>
    public void UpdatePointerPosition(int physicalX, int physicalY)
    {
        int previousX = CursorPhysicalX;
        int previousY = CursorPhysicalY;
        (int cx, int cy) = OverlaySelectionCalculator.ClampPointToBounds(physicalX, physicalY, VirtualScreenBounds);
        CursorPhysicalX = cx;
        CursorPhysicalY = cy;

        if (State == OverlayInteractionState.PendingDrag
            && OverlaySelectionCalculator.ExceedsDragThreshold(_dragStartX, _dragStartY, cx, cy))
        {
            State = OverlayInteractionState.Dragging;
        }

        if (State == OverlayInteractionState.Dragging)
        {
            if (IsPanningSelection && !SelectionRect.IsEmpty)
            {
                TranslateSelectionByDelta(cx - previousX, cy - previousY);
            }
            else
            {
                SelectionRect = PixelRect.FromPoints(_dragStartX, _dragStartY, cx, cy);
            }
        }
        else
        {
            UpdateHoverHighlight(cx, cy);
        }

        RecalculateVisuals();
    }

    /// <summary>
    /// 任意矩形のドラッグ選択中に、サイズを保ったまま選択枠を平行移動するモードを開始します。
    /// </summary>
    /// <returns>平行移動モード中である場合は <see langword="true"/>。</returns>
    public bool BeginSelectionPan()
    {
        if (State != OverlayInteractionState.Dragging || SelectionRect.IsEmpty)
        {
            return false;
        }

        if (IsPanningSelection)
        {
            return true;
        }

        IsPanningSelection = true;
        RecalculateVisuals();
        return true;
    }

    /// <summary>
    /// 選択枠の平行移動モードを終了し、通常のドラッグ範囲変更へ戻します。
    /// </summary>
    public void EndSelectionPan()
    {
        if (!IsPanningSelection)
        {
            return;
        }

        IsPanningSelection = false;
        RecalculateVisuals();
    }

    /// <summary>
    /// ホバー中にカーソル配下の候補階層（ペイン・ウィンドウ全体・デスクトップ）を循環切り替えします。
    /// </summary>
    /// <param name="delta">切り替え方向（正で次へ、負で前へ）。</param>
    public void CycleHighlightedRegion(int delta)
    {
        if (State != OverlayInteractionState.Hovering || delta == 0 || _currentHoverHierarchy.Count <= 1)
        {
            return;
        }

        int step = delta > 0 ? 1 : -1;
        int count = _currentHoverHierarchy.Count;
        _highlightCycleIndex = ((_highlightCycleIndex + step) % count + count) % count;
        HighlightedRegion = _currentHoverHierarchy[_highlightCycleIndex];
        RecalculateVisuals();
    }

    /// <summary>
    /// 左マウスボタン押下時にドラッグ開始基準点を記録します。
    /// </summary>
    public void BeginPointerPress(int physicalX, int physicalY)
    {
        (int cx, int cy) = OverlaySelectionCalculator.ClampPointToBounds(physicalX, physicalY, VirtualScreenBounds);
        CursorPhysicalX = cx;
        CursorPhysicalY = cy;
        _dragStartX = cx;
        _dragStartY = cy;
        IsPanningSelection = false;
        State = OverlayInteractionState.PendingDrag;
    }

    /// <summary>
    /// 左マウスボタン解放時にクリック即撮影またはドラッグ矩形確定を行います。
    /// </summary>
    public void CompletePointerRelease(int physicalX, int physicalY)
    {
        (int cx, int cy) = OverlaySelectionCalculator.ClampPointToBounds(physicalX, physicalY, VirtualScreenBounds);

        if (State == OverlayInteractionState.PendingDrag)
        {
            if (OverlaySelectionCalculator.ExceedsDragThreshold(_dragStartX, _dragStartY, cx, cy))
            {
                PixelRect dragged = PixelRect.FromPoints(_dragStartX, _dragStartY, cx, cy);
                ConfirmSelection(dragged, "Region");
                return;
            }

            State = OverlayInteractionState.Hovering;
            HighlightedRegion ??= OverlaySelectionCalculator.FindHitRegion(_candidates, Monitors, cx, cy);
            ConfirmCurrentHighlight();
            return;
        }

        if (State == OverlayInteractionState.Dragging)
        {
            if (IsPanningSelection)
            {
                if (cx != CursorPhysicalX || cy != CursorPhysicalY)
                {
                    TranslateSelectionByDelta(cx - CursorPhysicalX, cy - CursorPhysicalY);
                }

                IsPanningSelection = false;
            }
            else if (cx != CursorPhysicalX || cy != CursorPhysicalY)
            {
                SelectionRect = PixelRect.FromPoints(_dragStartX, _dragStartY, cx, cy);
            }

            ConfirmSelection(SelectionRect, "Region");
        }
    }

    /// <summary>
    /// 右クリック時の動作（ドラッグ中は再選択へ復帰、ホバー中はキャンセル）を実行します。
    /// </summary>
    public void HandleRightClick()
    {
        IsPanningSelection = false;
        if (State != OverlayInteractionState.Hovering)
        {
            State = OverlayInteractionState.Hovering;
            SelectionRect = PixelRect.Empty;
            UpdateHoverHighlight(CursorPhysicalX, CursorPhysicalY);
            RecalculateVisuals();
            return;
        }

        Cancel();
    }

    /// <summary>
    /// 領域選択をキャンセルしてオーバーレイを閉じます。
    /// </summary>
    public void Cancel()
    {
        IsPanningSelection = false;
        IsCancelled = true;
        ConfirmedRegion = null;
        ConfirmedWindowTitle = null;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 現在ハイライト中のウィンドウ／UI 要素（または現在選択中の矩形）を確定します。
    /// </summary>
    public void ConfirmCurrentHighlight()
    {
        if (State == OverlayInteractionState.Dragging && !SelectionRect.IsEmpty)
        {
            ConfirmSelection(SelectionRect, "Region");
            return;
        }

        DetectedRegion? target = HighlightedRegion
            ?? OverlaySelectionCalculator.FindHitRegion(_candidates, Monitors, CursorPhysicalX, CursorPhysicalY);
        if (target is null || target.Bounds.IsEmpty)
        {
            return;
        }

        ConfirmSelection(target.Bounds, target.Title);
    }

    /// <summary>
    /// 矢印キーによる 1px 単位のカーソル移動または選択矩形の位置・サイズ微調整を実行します。
    /// </summary>
    public void HandleArrowKey(int stepX, int stepY, bool isShiftPressed)
    {
        if (stepX == 0 && stepY == 0)
        {
            return;
        }

        if (State == OverlayInteractionState.Dragging && !SelectionRect.IsEmpty)
        {
            ApplySelectionNudge(stepX, stepY, isShiftPressed);
            return;
        }

        int multiplier = isShiftPressed ? 10 : 1;
        UpdatePointerPosition(CursorPhysicalX + (stepX * multiplier), CursorPhysicalY + (stepY * multiplier));
        CursorMoveRequested?.Invoke(this, (CursorPhysicalX, CursorPhysicalY));
    }

    /// <summary>
    /// 非同期の UI Automation 検出で追加された要素候補をマージし、ホバー中なら再ヒットテストを行います。
    /// </summary>
    public void MergeDetectedRegions(IReadOnlyList<DetectedRegion> additionalRegions)
    {
        if (additionalRegions is null || additionalRegions.Count == 0)
        {
            return;
        }

        foreach (DetectedRegion region in additionalRegions)
        {
            if (!region.Bounds.IsEmpty)
            {
                _candidates.Add(region);
            }
        }

        if (State == OverlayInteractionState.Hovering)
        {
            UpdateHoverHighlight(CursorPhysicalX, CursorPhysicalY);
            RecalculateVisuals();
        }
    }

    private void UpdateHoverHighlight(int physicalX, int physicalY)
    {
        DetectedRegion? previousPrimary = _currentHoverHierarchy.Count > 0 ? _currentHoverHierarchy[0] : null;
        _currentHoverHierarchy = OverlaySelectionCalculator.GetHitRegionHierarchy(_candidates, Monitors, physicalX, physicalY);

        if (_currentHoverHierarchy.Count == 0)
        {
            _highlightCycleIndex = 0;
            HighlightedRegion = null;
            return;
        }

        DetectedRegion nextPrimary = _currentHoverHierarchy[0];
        bool primaryChanged = previousPrimary is null
            || previousPrimary.OwnerWindowHandle != nextPrimary.OwnerWindowHandle
            || previousPrimary.Bounds != nextPrimary.Bounds;

        if (primaryChanged)
        {
            _highlightCycleIndex = 0;
        }
        else
        {
            _highlightCycleIndex = Math.Clamp(_highlightCycleIndex, 0, _currentHoverHierarchy.Count - 1);
        }

        HighlightedRegion = _currentHoverHierarchy[_highlightCycleIndex];
    }

    private void ApplySelectionNudge(int stepX, int stepY, bool isShiftPressed)
    {
        PixelRect updated = isShiftPressed
            ? SelectionRect.ResizeClamped(stepX, stepY, VirtualScreenBounds)
            : SelectionRect.TranslateClamped(stepX, stepY, VirtualScreenBounds);

        if (updated.IsEmpty)
        {
            return;
        }

        SelectionRect = updated;
        _dragStartX = updated.Left;
        _dragStartY = updated.Top;

        (int nextCursorX, int nextCursorY) = OverlaySelectionCalculator.ClampPointToBounds(
            updated.Right - 1,
            updated.Bottom - 1,
            VirtualScreenBounds);
        CursorPhysicalX = nextCursorX;
        CursorPhysicalY = nextCursorY;

        RecalculateVisuals();
        CursorMoveRequested?.Invoke(this, (nextCursorX, nextCursorY));
    }

    private void ConfirmSelection(PixelRect region, string title)
    {
        IsPanningSelection = false;
        PixelRect clamped = region.Intersect(VirtualScreenBounds);
        if (clamped.IsEmpty)
        {
            return;
        }

        IsCancelled = false;
        ConfirmedRegion = clamped;
        ConfirmedWindowTitle = string.IsNullOrWhiteSpace(title) ? "Region" : title;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void TranslateSelectionByDelta(int deltaX, int deltaY)
    {
        if (SelectionRect.IsEmpty || (deltaX == 0 && deltaY == 0))
        {
            return;
        }

        PixelRect translated = SelectionRect.TranslateClamped(deltaX, deltaY, VirtualScreenBounds);
        if (translated.IsEmpty)
        {
            return;
        }

        // 実際に境界クランプされた移動量のみ開始点へ反映し、Space 解放後の再拡大縮小で枠が飛ばないようにする
        _dragStartX += translated.X - SelectionRect.X;
        _dragStartY += translated.Y - SelectionRect.Y;
        SelectionRect = translated;
    }

    private void UpdateOverlayDipSize()
    {
        OverlayWidthDip = VirtualScreenBounds.Width / _windowScaleX;
        OverlayHeightDip = VirtualScreenBounds.Height / _windowScaleY;
    }

    private void RecalculateVisuals()
    {
        WpfPoint cursorDip = OverlaySelectionCalculator.PhysicalPointToOverlayDip(
            CursorPhysicalX,
            CursorPhysicalY,
            VirtualScreenBounds,
            _windowScaleX,
            _windowScaleY);
        CursorDipX = cursorDip.X;
        CursorDipY = cursorDip.Y;
        LoupeCoordinatesText = $"X: {CursorPhysicalX}, Y: {CursorPhysicalY}";

        PixelRect activePhysical = GetActivePhysicalRect();
        UpdateActiveRectAndScrims(activePhysical);

        WpfRect monitorDipBounds = ResolveCurrentMonitorDipBounds();
        UpdateHudAndLoupePositions(cursorDip, monitorDipBounds, activePhysical);
    }

    private PixelRect GetActivePhysicalRect()
    {
        if (State == OverlayInteractionState.Dragging && !SelectionRect.IsEmpty)
        {
            return SelectionRect.Intersect(VirtualScreenBounds);
        }

        if (HighlightedRegion is { Bounds.IsEmpty: false } region)
        {
            return region.Bounds.Intersect(VirtualScreenBounds);
        }

        return PixelRect.Empty;
    }

    private void UpdateActiveRectAndScrims(PixelRect activePhysical)
    {
        if (activePhysical.IsEmpty)
        {
            HasActiveRegion = false;
            ActiveDipRect = new WpfRect(0, 0, 0, 0);
            TopScrimRect = new WpfRect(0, 0, OverlayWidthDip, OverlayHeightDip);
            BottomScrimRect = new WpfRect(0, 0, 0, 0);
            LeftScrimRect = new WpfRect(0, 0, 0, 0);
            RightScrimRect = new WpfRect(0, 0, 0, 0);
            return;
        }

        WpfRect activeDip = OverlaySelectionCalculator.PhysicalRectToOverlayDip(
            activePhysical,
            VirtualScreenBounds,
            _windowScaleX,
            _windowScaleY);

        HasActiveRegion = true;
        ActiveDipRect = activeDip;

        double right = activeDip.Left + activeDip.Width;
        double bottom = activeDip.Top + activeDip.Height;

        TopScrimRect = new WpfRect(0, 0, OverlayWidthDip, Math.Max(0, activeDip.Top));
        BottomScrimRect = new WpfRect(0, bottom, OverlayWidthDip, Math.Max(0, OverlayHeightDip - bottom));
        LeftScrimRect = new WpfRect(0, activeDip.Top, Math.Max(0, activeDip.Left), activeDip.Height);
        RightScrimRect = new WpfRect(right, activeDip.Top, Math.Max(0, OverlayWidthDip - right), activeDip.Height);
    }

    private void UpdateHudAndLoupePositions(WpfPoint cursorDip, WpfRect monitorDipBounds, PixelRect activePhysical)
    {
        WpfPoint loupePos = OverlaySelectionCalculator.CalculateLoupePosition(
            cursorDip,
            LoupePanelWidthDip,
            LoupePanelHeightDip,
            monitorDipBounds);
        LoupeLeftDip = loupePos.X;
        LoupeTopDip = loupePos.Y;

        if (!activePhysical.IsEmpty)
        {
            HudText = $"{activePhysical.Width} × {activePhysical.Height} px  ({activePhysical.X}, {activePhysical.Y})";
            string baseTitle = HighlightedRegion?.Title ?? string.Empty;
            HudTitle = State == OverlayInteractionState.Dragging
                ? (IsPanningSelection ? "任意範囲 (移動中)" : "任意範囲")
                : _currentHoverHierarchy.Count > 1
                    ? $"{baseTitle}  ({_highlightCycleIndex + 1}/{_currentHoverHierarchy.Count})"
                    : baseTitle;

            WpfPoint badgePos = OverlaySelectionCalculator.CalculateBadgePosition(
                ActiveDipRect,
                _badgeWidthDip,
                _badgeHeightDip,
                monitorDipBounds);
            BadgeLeftDip = badgePos.X;
            BadgeTopDip = badgePos.Y;
        }
        else
        {
            HudText = string.Empty;
            HudTitle = string.Empty;
        }

        double hintLeft = monitorDipBounds.Left + Math.Max(8.0, (monitorDipBounds.Width - _hintBarWidthDip) / 2.0);
        double hintTop = Math.Max(monitorDipBounds.Top + 8.0, monitorDipBounds.Bottom - _hintBarHeightDip - 16.0);
        HintBarLeftDip = hintLeft;
        HintBarTopDip = hintTop;
    }

    private WpfRect ResolveCurrentMonitorDipBounds()
    {
        MonitorInfo? monitor = DpiCoordinateService.FindMonitorContainingPoint(
            Monitors,
            CursorPhysicalX,
            CursorPhysicalY);

        if (monitor is null || monitor.Bounds.IsEmpty)
        {
            return new WpfRect(0, 0, OverlayWidthDip, OverlayHeightDip);
        }

        return OverlaySelectionCalculator.PhysicalRectToOverlayDip(
            monitor.Bounds,
            VirtualScreenBounds,
            _windowScaleX,
            _windowScaleY);
    }
}
