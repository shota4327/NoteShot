using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceItemViewModel"/> のサムネイル読込リトライ・参照解放・キャンセル競合防止に関する単体テストです。
/// </summary>
public sealed class WorkspaceItemViewModelTests
{
    /// <summary>
    /// 読み込みが null 返却または例外で一時失敗した後も、再試行時にサムネイルを正しく読み込めることを検証します。
    /// </summary>
    [Fact]
    public async Task EnsureThumbnailLoadedAsync_AfterNullAndExceptionFailures_RetriesAndLoads()
    {
        BitmapSource expectedBitmap = CreateFrozenBitmap();
        var loader = new StubThumbnailLoader(
        [
            _ => Task.FromResult<BitmapSource?>(null),
            _ => Task.FromException<BitmapSource?>(new InvalidOperationException("一時的な読込失敗")),
            _ => Task.FromResult<BitmapSource?>(expectedBitmap)
        ]);
        var vm = new WorkspaceItemViewModel(CreateItem(), loader);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Null(vm.Thumbnail);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Null(vm.Thumbnail);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Same(expectedBitmap, vm.Thumbnail);
        Assert.Equal(3, loader.CallCount);
    }

    /// <summary>
    /// ReleaseThumbnail 呼び出しで読み込み中トークンがキャンセルされ、遅延完了した結果も再代入されないことを検証します。
    /// </summary>
    [Fact]
    public async Task ReleaseThumbnail_CancelsInFlightLoadAndPreventsStaleAssignment()
    {
        var loadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool observedCancellation = false;
        BitmapSource staleBitmap = CreateFrozenBitmap();
        BitmapSource reloadedBitmap = CreateFrozenBitmap();
        int attempt = 0;

        var loader = new StubThumbnailLoader(async ct =>
        {
            attempt++;
            if (attempt == 1)
            {
                using CancellationTokenRegistration reg = ct.Register(() => observedCancellation = true);
                loadStarted.TrySetResult();
                await allowCompletion.Task;
                return staleBitmap;
            }

            return reloadedBitmap;
        });

        var vm = new WorkspaceItemViewModel(CreateItem(), loader);
        Task firstLoadTask = vm.EnsureThumbnailLoadedAsync();
        await loadStarted.Task;

        vm.ReleaseThumbnail();
        Assert.True(observedCancellation);
        Assert.Null(vm.Thumbnail);

        allowCompletion.TrySetResult();
        await firstLoadTask;
        Assert.Null(vm.Thumbnail);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Same(reloadedBitmap, vm.Thumbnail);
    }

    /// <summary>
    /// 読み込み済みのサムネイルを ReleaseThumbnail で解放した後、再度読み込めることを検証します。
    /// </summary>
    [Fact]
    public async Task ReleaseThumbnail_ClearsLoadedThumbnailAndAllowsReload()
    {
        BitmapSource firstBitmap = CreateFrozenBitmap();
        BitmapSource secondBitmap = CreateFrozenBitmap();
        var loader = new StubThumbnailLoader(
        [
            _ => Task.FromResult<BitmapSource?>(firstBitmap),
            _ => Task.FromResult<BitmapSource?>(secondBitmap)
        ]);
        var vm = new WorkspaceItemViewModel(CreateItem(), loader);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Same(firstBitmap, vm.Thumbnail);

        vm.ReleaseThumbnail();
        Assert.Null(vm.Thumbnail);

        await vm.EnsureThumbnailLoadedAsync();
        Assert.Same(secondBitmap, vm.Thumbnail);
    }

    private static WorkspaceItem CreateItem()
    {
        var capturedAt = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(9));
        return new WorkspaceItem(
            @"C:\Captures\20261214_120000_Test.png",
            "20261214_120000_Test.png",
            "20261214_120000_Test",
            "Test",
            ".png",
            capturedAt,
            1024,
            capturedAt.UtcDateTime);
    }

    private static BitmapSource CreateFrozenBitmap()
    {
        byte[] pixels = new byte[2 * 2 * 4];
        BitmapSource bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
        bitmap.Freeze();
        return bitmap;
    }

    private sealed class StubThumbnailLoader : IThumbnailLoaderService
    {
        private readonly Queue<Func<CancellationToken, Task<BitmapSource?>>> _handlers;

        public StubThumbnailLoader(IEnumerable<Func<CancellationToken, Task<BitmapSource?>>> handlers)
        {
            _handlers = new Queue<Func<CancellationToken, Task<BitmapSource?>>>(handlers);
        }

        public StubThumbnailLoader(Func<CancellationToken, Task<BitmapSource?>> singleHandler)
        {
            _handlers = new Queue<Func<CancellationToken, Task<BitmapSource?>>>([singleHandler]);
        }

        public int CallCount { get; private set; }

        public Task<BitmapSource?> LoadThumbnailAsync(WorkspaceItem item, CancellationToken cancellationToken = default)
        {
            CallCount++;
            Func<CancellationToken, Task<BitmapSource?>> handler = _handlers.Count > 1
                ? _handlers.Dequeue()
                : _handlers.Peek();
            return handler(cancellationToken);
        }

        public void Invalidate(string filePath)
        {
        }

        public void ClearCache()
        {
        }

        public void Dispose()
        {
        }
    }
}
