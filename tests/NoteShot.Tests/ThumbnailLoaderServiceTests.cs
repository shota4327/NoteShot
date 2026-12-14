using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="ThumbnailLoaderService"/> の LRU 上限、メモリ解放、ファイルロック時リトライおよびキャンセル処理に関する単体テストです。
/// </summary>
public sealed class ThumbnailLoaderServiceTests : IDisposable
{
    private readonly string _tempDirectory;

    /// <summary>
    /// テスト用一時ディレクトリを作成します。
    /// </summary>
    public ThumbnailLoaderServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"NoteShotThumbTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    /// <summary>
    /// テスト用一時ディレクトリを削除します。
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 一時削除失敗は無視する
        }
    }

    /// <summary>
    /// キャッシュ上限を超えて読み込んだ際に LRU 上限件数が維持され、ViewModel 側解放後に退避済み画像が GC 回収可能であることを検証します。
    /// </summary>
    [Fact]
    public async Task LoadThumbnailAsync_EnforcesLruLimitAndAllowsGcAfterViewModelRelease()
    {
        using var loader = new ThumbnailLoaderService(decodePixelWidth: 64, maxCacheEntries: 16);
        List<WorkspaceItem> items = [];
        for (int i = 0; i < 20; i++)
        {
            string filePath = Path.Combine(_tempDirectory, $"20261214_1200{i:D2}_Shot{i}.png");
            CreateTinyPngFile(filePath);
            items.Add(CreateWorkspaceItem(filePath));
        }

        WeakReference<BitmapSource> evictedRef = await LoadIntoViewModelAndReleaseAsync(items[0], loader);

        for (int i = 1; i < items.Count; i++)
        {
            BitmapSource? loaded = await loader.LoadThumbnailAsync(items[i]);
            Assert.NotNull(loaded);
        }

        Assert.True(loader.CachedEntryCount <= 16);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(evictedRef.TryGetTarget(out _));
    }

    /// <summary>
    /// ファイルが排他ロックされている間に読み込みが失敗しても、ロック解除後の再試行で正常にデコードされることを検証します。
    /// </summary>
    [Fact]
    public async Task LoadThumbnailAsync_WhenFileLockedThenUnlocked_RetriesSuccessfully()
    {
        string filePath = Path.Combine(_tempDirectory, "20261214_120000_Locked.png");
        CreateTinyPngFile(filePath);
        WorkspaceItem item = CreateWorkspaceItem(filePath);
        using var loader = new ThumbnailLoaderService(decodePixelWidth: 64, maxCacheEntries: 16);
        var itemVm = new WorkspaceItemViewModel(item, loader);

        using (var lockStream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await itemVm.EnsureThumbnailLoadedAsync();
            Assert.Null(itemVm.Thumbnail);
        }

        await itemVm.EnsureThumbnailLoadedAsync();
        Assert.NotNull(itemVm.Thumbnail);
    }

    /// <summary>
    /// キャンセル済みトークンで呼び出した場合に例外を送出せず null を返すことを検証します。
    /// </summary>
    [Fact]
    public async Task LoadThumbnailAsync_WhenCancelled_ReturnsNullWithoutThrowing()
    {
        string filePath = Path.Combine(_tempDirectory, "20261214_120000_Cancelled.png");
        CreateTinyPngFile(filePath);
        WorkspaceItem item = CreateWorkspaceItem(filePath);
        using var loader = new ThumbnailLoaderService(decodePixelWidth: 64, maxCacheEntries: 16);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        BitmapSource? result = await loader.LoadThumbnailAsync(item, cts.Token);

        Assert.Null(result);
        Assert.Equal(0, loader.CachedEntryCount);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference<BitmapSource>> LoadIntoViewModelAndReleaseAsync(
        WorkspaceItem item,
        IThumbnailLoaderService loader)
    {
        var itemVm = new WorkspaceItemViewModel(item, loader);
        await itemVm.EnsureThumbnailLoadedAsync();
        Assert.NotNull(itemVm.Thumbnail);

        var weakRef = new WeakReference<BitmapSource>(itemVm.Thumbnail);
        itemVm.ReleaseThumbnail();
        Assert.Null(itemVm.Thumbnail);
        return weakRef;
    }

    private static void CreateTinyPngFile(string filePath)
    {
        byte[] pixels = new byte[2 * 2 * 4];
        pixels[0] = 255;
        pixels[3] = 255;
        BitmapSource bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
        bitmap.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(filePath);
        encoder.Save(stream);
    }

    private static WorkspaceItem CreateWorkspaceItem(string filePath)
    {
        var info = new FileInfo(filePath);
        return new WorkspaceItem(
            info.FullName,
            info.Name,
            Path.GetFileNameWithoutExtension(info.Name),
            Path.GetFileNameWithoutExtension(info.Name),
            info.Extension,
            new DateTimeOffset(info.LastWriteTime),
            info.Length,
            info.LastWriteTimeUtc);
    }
}
