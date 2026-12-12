using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="LastCaptureRegionStore"/> の前回撮影領域保持・更新・画面境界解決に関する単体テストです。
/// </summary>
public sealed class LastCaptureRegionStoreTests
{
    /// <summary>
    /// 初期状態では前回領域が未設定であり、解決結果も null になることを検証します。
    /// </summary>
    [Fact]
    public void InitialState_ReturnsNull()
    {
        var store = new LastCaptureRegionStore();

        Assert.Null(store.LastRegion);
        Assert.Null(store.ResolveTargetRegion(new PixelRect(0, 0, 1920, 1080)));
    }

    /// <summary>
    /// 有効な矩形のみが保持・上書きされ、空矩形の更新および Clear が正しく振る舞うことを検証します。
    /// </summary>
    [Fact]
    public void UpdateAndClear_StoresValidRegionAndIgnoresEmpty()
    {
        var store = new LastCaptureRegionStore();
        var first = new PixelRect(10, 20, 300, 200);
        var second = new PixelRect(-500, 100, 800, 600);

        store.Update(PixelRect.Empty);
        Assert.Null(store.LastRegion);

        store.Update(first);
        Assert.Equal(first, store.LastRegion);

        store.Update(PixelRect.Empty);
        Assert.Equal(first, store.LastRegion);

        store.Update(second);
        Assert.Equal(second, store.LastRegion);

        store.Clear();
        Assert.Null(store.LastRegion);
    }

    /// <summary>
    /// 現在の仮想スクリーン境界との交差状態に応じてそのまま返却・クランプ・null 返却が行われることを検証します。
    /// </summary>
    [Fact]
    public void ResolveTargetRegion_ClampsOrReturnsNullBasedOnVirtualScreen()
    {
        var store = new LastCaptureRegionStore();
        var virtualBounds = new PixelRect(0, 0, 1920, 1080);

        // 完全に収まる場合
        var inside = new PixelRect(100, 100, 400, 300);
        store.Update(inside);
        Assert.Equal(inside, store.ResolveTargetRegion(virtualBounds));
        Assert.Equal(inside, store.ResolveTargetRegion(null));

        // 一部はみ出す場合は交差範囲へクランプ
        var partiallyOutside = new PixelRect(1800, 900, 400, 300);
        store.Update(partiallyOutside);
        Assert.Equal(new PixelRect(1800, 900, 120, 180), store.ResolveTargetRegion(virtualBounds));

        // 完全に画面外の場合は null
        var completelyOutside = new PixelRect(2500, 100, 300, 200);
        store.Update(completelyOutside);
        Assert.Null(store.ResolveTargetRegion(virtualBounds));
    }
}
