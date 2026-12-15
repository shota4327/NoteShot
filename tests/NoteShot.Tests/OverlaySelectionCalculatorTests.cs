using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="OverlaySelectionCalculator"/> の純粋座標変換・配置計算・ヒットテスト・切り抜きに関する単体テストです。
/// </summary>
public sealed class OverlaySelectionCalculatorTests
{
    /// <summary>
    /// ドラッグ閾値（既定 4px）未満はクリック扱い、超過はドラッグ開始と判定されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(100, 100, 104, 104, false)]
    [InlineData(100, 100, 105, 100, true)]
    [InlineData(100, 100, 100, 95, true)]
    public void ExceedsDragThreshold_EvaluatesBoundaryAccurately(
        int startX,
        int startY,
        int currentX,
        int currentY,
        bool expected)
    {
        bool result = OverlaySelectionCalculator.ExceedsDragThreshold(startX, startY, currentX, currentY);

        Assert.Equal(expected, result);
    }

    /// <summary>
    /// 負座標と混在 DPI を含む仮想画面矩形からオーバーレイ論理座標（DIP）へ正確に変換されることを検証します。
    /// </summary>
    [Fact]
    public void PhysicalToOverlayDip_WithNegativeOriginAndScaling_ConvertsAccurately()
    {
        var virtualBounds = new PixelRect(-1920, -200, 3840, 1400);
        var physicalRect = new PixelRect(-1620, 100, 300, 150);

        WpfPoint pointDip = OverlaySelectionCalculator.PhysicalPointToOverlayDip(-1620, 100, virtualBounds, 1.5, 1.5);
        WpfRect rectDip = OverlaySelectionCalculator.PhysicalRectToOverlayDip(physicalRect, virtualBounds, 1.5, 1.5);

        Assert.Equal(200.0, pointDip.X, precision: 6);
        Assert.Equal(200.0, pointDip.Y, precision: 6);
        Assert.Equal(new WpfRect(200.0, 200.0, 200.0, 100.0), rectDip);
    }

    /// <summary>
    /// 拡大ルーペが通常時はモニター右下へ固定配置され、カーソルが右下付近へ接近したときのみ左下へ移動することを検証します。
    /// </summary>
    [Fact]
    public void CalculateLoupePosition_StaysBottomRightAndMovesBottomLeftWhenCursorApproaches()
    {
        var monitorDip = new WpfRect(0, 0, 1000, 600);
        const double width = 168;
        const double height = 190;
        double expectedRightX = 1000 - width - OverlaySelectionCalculator.DefaultLoupeMarginDip;
        double expectedLeftX = OverlaySelectionCalculator.DefaultLoupeMarginDip;
        double expectedBottomY = 600 - height - OverlaySelectionCalculator.DefaultLoupeMarginDip;

        // 左上・中央・右上・下中央では右下固定のまま
        Assert.Equal(
            new WpfPoint(expectedRightX, expectedBottomY),
            OverlaySelectionCalculator.CalculateLoupePosition(new WpfPoint(100, 100), width, height, monitorDip));
        Assert.Equal(
            new WpfPoint(expectedRightX, expectedBottomY),
            OverlaySelectionCalculator.CalculateLoupePosition(new WpfPoint(950, 100), width, height, monitorDip));
        Assert.Equal(
            new WpfPoint(expectedRightX, expectedBottomY),
            OverlaySelectionCalculator.CalculateLoupePosition(new WpfPoint(500, 560), width, height, monitorDip));

        // 右下ルーペ領域へ接近（退避余白内）または進入すると左下へ移動
        WpfPoint approaching = OverlaySelectionCalculator.CalculateLoupePosition(
            new WpfPoint(expectedRightX - 20, expectedBottomY - 10),
            width,
            height,
            monitorDip);
        WpfPoint inside = OverlaySelectionCalculator.CalculateLoupePosition(
            new WpfPoint(950, 560),
            width,
            height,
            monitorDip);

        Assert.Equal(new WpfPoint(expectedLeftX, expectedBottomY), approaching);
        Assert.Equal(new WpfPoint(expectedLeftX, expectedBottomY), inside);
    }

    /// <summary>
    /// 負座標を含むマルチモニター環境でも対象モニター境界内の右下／左下へ正しく配置されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateLoupePosition_WithNegativeMonitorBounds_ClampsWithinTargetMonitor()
    {
        var secondaryDip = new WpfRect(-1280, -100, 1280, 720);
        const double width = 168;
        const double height = 190;
        double margin = OverlaySelectionCalculator.DefaultLoupeMarginDip;

        WpfPoint normal = OverlaySelectionCalculator.CalculateLoupePosition(new WpfPoint(-640, 200), width, height, secondaryDip);
        WpfPoint shifted = OverlaySelectionCalculator.CalculateLoupePosition(new WpfPoint(-60, 580), width, height, secondaryDip);

        Assert.Equal(new WpfPoint(secondaryDip.Right - width - margin, secondaryDip.Bottom - height - margin), normal);
        Assert.Equal(new WpfPoint(secondaryDip.Left + margin, secondaryDip.Bottom - height - margin), shifted);
    }

    /// <summary>
    /// HUD バッジが上端で見切れる場合に下側や内側へ配置調整されることを検証します。
    /// </summary>
    [Fact]
    public void CalculateBadgePosition_RepositionsWhenNearTopOrFullscreen()
    {
        var monitorDip = new WpfRect(0, 0, 1000, 600);

        WpfPoint normal = OverlaySelectionCalculator.CalculateBadgePosition(new WpfRect(100, 120, 300, 200), 180, 40, monitorDip);
        WpfPoint nearTop = OverlaySelectionCalculator.CalculateBadgePosition(new WpfRect(100, 5, 300, 200), 180, 40, monitorDip);
        WpfPoint fullScreen = OverlaySelectionCalculator.CalculateBadgePosition(new WpfRect(0, 0, 1000, 600), 180, 40, monitorDip);

        Assert.Equal(new WpfPoint(100, 72), normal);
        Assert.Equal(new WpfPoint(100, 213), nearTop);
        Assert.Equal(new WpfPoint(8, 8), fullScreen);
    }

    /// <summary>
    /// Z オーダーを尊重し、背面ウィンドウの小さな子要素ではなく最前面ウィンドウ内の最小要素が選ばれることを検証します。
    /// </summary>
    [Fact]
    public void FindHitRegion_RespectsFrontmostWindowZOrderAndFallsBackToMonitor()
    {
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true)
        };

        var frontHwnd = new nint(100);
        var backHwnd = new nint(200);

        var candidates = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 600, 400), "FrontWindow", ZOrder: 0, Depth: 0, frontHwnd, IsTopLevelWindow: true),
            new(new PixelRect(120, 120, 200, 80), "FrontButton", ZOrder: 0, Depth: 2, frontHwnd, IsTopLevelWindow: false),
            new(new PixelRect(50, 50, 800, 600), "BackWindow", ZOrder: 1, Depth: 0, backHwnd, IsTopLevelWindow: true),
            // 背面ウィンドウに属する非常に小さな要素（前面ウィンドウの後ろに隠れている想定）
            new(new PixelRect(250, 250, 40, 20), "HiddenBackControl", ZOrder: 1, Depth: 2, backHwnd, IsTopLevelWindow: false)
        };

        DetectedRegion? frontChildHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 150, 150);
        DetectedRegion? hiddenOverlapHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 260, 260);
        DetectedRegion? emptySpaceHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 1500, 900);

        Assert.NotNull(frontChildHit);
        Assert.Equal("FrontButton", frontChildHit.Title);

        Assert.NotNull(hiddenOverlapHit);
        Assert.Equal("FrontWindow", hiddenOverlapHit.Title);

        Assert.NotNull(emptySpaceHit);
        Assert.Equal("Desktop", emptySpaceHit.Title);
        Assert.Equal(monitors[0].Bounds, emptySpaceHit.Bounds);
    }

    /// <summary>
    /// 仮想デスクトップ負座標原点のスナップショットから指定矩形を 1px ズレなく切り抜けることを検証します。
    /// </summary>
    [Fact]
    public void CropFromSnapshot_ExtractsExactPhysicalSubregionPixels()
    {
        var virtualBounds = new PixelRect(-100, 50, 10, 10);
        byte[] pixels = new byte[10 * 10 * 4];
        // 仮想座標 (-98, 53) に赤いピクセル（BGRA: 0, 0, 255, 255）を設定（相対座標 x=2, y=3）
        int targetIndex = ((3 * 10) + 2) * 4;
        pixels[targetIndex] = 0;
        pixels[targetIndex + 1] = 0;
        pixels[targetIndex + 2] = 255;
        pixels[targetIndex + 3] = 255;

        BitmapSource snapshot = BitmapSource.Create(10, 10, 96, 96, PixelFormats.Bgra32, null, pixels, 10 * 4);
        snapshot.Freeze();

        BitmapSource cropped = OverlaySelectionCalculator.CropFromSnapshot(
            snapshot,
            virtualBounds,
            new PixelRect(-98, 53, 4, 3));

        Assert.Equal(4, cropped.PixelWidth);
        Assert.Equal(3, cropped.PixelHeight);
        Assert.True(cropped.IsFrozen);

        byte[] croppedPixels = new byte[4 * 3 * 4];
        cropped.CopyPixels(croppedPixels, 4 * 4, 0);
        Assert.Equal(0, croppedPixels[0]);
        Assert.Equal(0, croppedPixels[1]);
        Assert.Equal(255, croppedPixels[2]);
        Assert.Equal(255, croppedPixels[3]);
    }

    /// <summary>
    /// 切り抜き後の画像が <see cref="CroppedBitmap"/> ではなく独立した <see cref="BitmapSource"/> であり、
    /// 元の全画面スナップショットへの参照を保持しないことを検証します。
    /// </summary>
    [Fact]
    public void CropFromSnapshot_DetachesSourceSnapshotReference()
    {
        (BitmapSource cropped, WeakReference<BitmapSource> snapshotRef) = CropWithWeakSnapshotReference();

        Assert.IsNotType<CroppedBitmap>(cropped);
        Assert.True(cropped.IsFrozen);
        Assert.Equal(20, cropped.PixelWidth);
        Assert.Equal(20, cropped.PixelHeight);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(snapshotRef.TryGetTarget(out _));
        GC.KeepAlive(cropped);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (BitmapSource Cropped, WeakReference<BitmapSource> SnapshotRef) CropWithWeakSnapshotReference()
    {
        var virtualBounds = new PixelRect(0, 0, 100, 100);
        byte[] pixels = new byte[100 * 100 * 4];
        BitmapSource snapshot = BitmapSource.Create(100, 100, 96, 96, PixelFormats.Bgra32, null, pixels, 100 * 4);
        snapshot.Freeze();

        BitmapSource cropped = OverlaySelectionCalculator.CropFromSnapshot(
            snapshot,
            virtualBounds,
            new PixelRect(10, 10, 20, 20));

        return (cropped, new WeakReference<BitmapSource>(snapshot));
    }

    /// <summary>
    /// 80×80 未満の細小要素および親面積の 85% を超える全面ラッパー子要素が除外され、ウィンドウ全体が選ばれることを検証します。
    /// </summary>
    [Fact]
    public void FindHitRegion_ExcludesTooSmallAndFullSizeWrapperSubRegions()
    {
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true)
        };
        var explorerHwnd = new nint(300);

        var candidates = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 1000, 700), "エクスプローラー", ZOrder: 0, Depth: 0, explorerHwnd, IsTopLevelWindow: true),
            new(new PixelRect(102, 102, 996, 696), "ShellTabWindowClass", ZOrder: 0, Depth: 1, explorerHwnd, IsTopLevelWindow: false),
            new(new PixelRect(200, 200, 60, 40), "SmallButton", ZOrder: 0, Depth: 2, explorerHwnd, IsTopLevelWindow: false)
        };

        DetectedRegion? hit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 220, 220);

        Assert.NotNull(hit);
        Assert.Equal("エクスプローラー", hit.Title);
        Assert.True(hit.IsTopLevelWindow);
    }

    /// <summary>
    /// タイトルバーおよび外周フレーム帯にカーソルがある場合、重なる子ペインよりウィンドウ全体が優先選択されることを検証します。
    /// </summary>
    [Fact]
    public void FindHitRegion_PrefersWholeWindowInTitleBarAndBorderZones()
    {
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true)
        };
        var explorerHwnd = new nint(301);

        var candidates = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 1000, 700), "エクスプローラー", ZOrder: 0, Depth: 0, explorerHwnd, IsTopLevelWindow: true),
            new(new PixelRect(100, 100, 400, 600), "NavPane", ZOrder: 0, Depth: 2, explorerHwnd, IsTopLevelWindow: false)
        };

        DetectedRegion? titleBarHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 300, 120);
        DetectedRegion? leftBorderHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 105, 400);
        DetectedRegion? clientPaneHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 250, 400);

        Assert.Equal("エクスプローラー", titleBarHit?.Title);
        Assert.Equal("エクスプローラー", leftBorderHit?.Title);
        Assert.Equal("NavPane", clientPaneHit?.Title);
    }

    /// <summary>
    /// 候補階層が重複を除外しつつ「有効ペイン → ウィンドウ全体 → デスクトップ」の順で返されることを検証します。
    /// </summary>
    [Fact]
    public void GetHitRegionHierarchy_ReturnsDeduplicatedPaneWindowDesktopOrder()
    {
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true)
        };
        var hwnd = new nint(302);

        var candidates = new List<DetectedRegion>
        {
            new(new PixelRect(100, 100, 1000, 700), "Explorer", ZOrder: 0, Depth: 0, hwnd, IsTopLevelWindow: true),
            new(new PixelRect(150, 200, 300, 300), "FilesPane", ZOrder: 0, Depth: 2, hwnd, IsTopLevelWindow: false),
            new(new PixelRect(148, 198, 304, 304), "DuplicatePane", ZOrder: 0, Depth: 1, hwnd, IsTopLevelWindow: false)
        };

        IReadOnlyList<DetectedRegion> hierarchy = OverlaySelectionCalculator.GetHitRegionHierarchy(
            candidates,
            monitors,
            250,
            300);

        Assert.Equal(3, hierarchy.Count);
        Assert.Equal("FilesPane", hierarchy[0].Title);
        Assert.Equal("Explorer", hierarchy[1].Title);
        Assert.Equal("Desktop", hierarchy[2].Title);
    }

    /// <summary>
    /// 面積比が 85% を超えていてもタイトルバーを除外したクライアント領域は例外的に検出され、
    /// タイトルバー上ではウィンドウ全体が優先されることを検証します。
    /// </summary>
    [Fact]
    public void FindHitRegion_AllowsTitleBarExcludedClientAreaAndPrefersWindowOnTitleBar()
    {
        var monitors = new List<MonitorInfo>
        {
            new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true)
        };
        var notepadHwnd = new nint(303);
        var windowBounds = new PixelRect(100, 100, 1000, 700);
        var clientBounds = new PixelRect(101, 132, 998, 667);

        var candidates = new List<DetectedRegion>
        {
            new(windowBounds, "メモ帳", ZOrder: 0, Depth: 0, notepadHwnd, IsTopLevelWindow: true),
            new(clientBounds, "メモ帳", ZOrder: 0, Depth: 1, notepadHwnd, IsTopLevelWindow: false)
        };

        DetectedRegion? clientHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 300, 300);
        DetectedRegion? titleBarHit = OverlaySelectionCalculator.FindHitRegion(candidates, monitors, 300, 115);
        IReadOnlyList<DetectedRegion> hierarchy = OverlaySelectionCalculator.GetHitRegionHierarchy(candidates, monitors, 300, 300);

        Assert.Equal(clientBounds, clientHit?.Bounds);
        Assert.Equal(windowBounds, titleBarHit?.Bounds);
        Assert.Equal(3, hierarchy.Count);
        Assert.Equal(clientBounds, hierarchy[0].Bounds);
        Assert.Equal(windowBounds, hierarchy[1].Bounds);
        Assert.Equal("Desktop", hierarchy[2].Title);
    }
}
