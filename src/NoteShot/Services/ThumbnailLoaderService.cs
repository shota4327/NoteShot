using System.IO;
using System.Windows.Media.Imaging;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// ワークスペースのサムネイル画像を縮小デコードおよびキャッシュ付きで非同期読み込みするサービスインターフェースです。
/// </summary>
public interface IThumbnailLoaderService : IDisposable
{
    /// <summary>
    /// 指定された履歴アイテムの縮小サムネイル画像を非同期で取得します。
    /// </summary>
    /// <param name="item">読み込み対象の履歴アイテム。</param>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>読み込まれた凍結済み <see cref="BitmapSource"/>。失敗時は <see langword="null"/>。</returns>
    Task<BitmapSource?> LoadThumbnailAsync(WorkspaceItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// 指定されたファイルパスに紐づくサムネイルキャッシュを無効化します。
    /// </summary>
    /// <param name="filePath">無効化対象のファイルパス。</param>
    void Invalidate(string filePath);

    /// <summary>
    /// キャッシュされているすべてのサムネイル画像を破棄します。
    /// </summary>
    void ClearCache();
}

/// <summary>
/// <see cref="BitmapCacheOption.OnLoad"/> と <c>DecodePixelWidth</c> を用いて
/// ファイルロックなしで高速にサムネイルを生成・キャッシュするサービスです。
/// </summary>
public sealed class ThumbnailLoaderService : IThumbnailLoaderService
{
    /// <summary>既定のサムネイルデコード幅（px）。</summary>
    public const int DefaultDecodePixelWidth = 320;

    /// <summary>既定のメモリキャッシュ上限件数。</summary>
    public const int DefaultMaxCacheEntries = 250;

    private const int MaxConcurrentDecodes = 4;

    private readonly int _decodePixelWidth;
    private readonly int _maxCacheEntries;
    private readonly SemaphoreSlim _decodeGate = new(MaxConcurrentDecodes, MaxConcurrentDecodes);
    private readonly Lock _cacheLock = new();
    private readonly Dictionary<string, (BitmapSource Image, LinkedListNode<string> OrderNode)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _lruOrder = [];
    private bool _disposed;

    /// <summary>
    /// 既定の設定で <see cref="ThumbnailLoaderService"/> を初期化します。
    /// </summary>
    public ThumbnailLoaderService()
        : this(DefaultDecodePixelWidth, DefaultMaxCacheEntries)
    {
    }

    /// <summary>
    /// デコード幅とキャッシュ上限を指定して <see cref="ThumbnailLoaderService"/> を初期化します。
    /// </summary>
    /// <param name="decodePixelWidth">サムネイルのデコード幅（px）。</param>
    /// <param name="maxCacheEntries">キャッシュ保持上限件数。</param>
    public ThumbnailLoaderService(int decodePixelWidth, int maxCacheEntries)
    {
        _decodePixelWidth = Math.Max(32, decodePixelWidth);
        _maxCacheEntries = Math.Max(16, maxCacheEntries);
    }

    /// <summary>
    /// 現在のメモリキャッシュ保持件数を取得します（テスト検証用）。
    /// </summary>
    internal int CachedEntryCount
    {
        get
        {
            lock (_cacheLock)
            {
                return _cache.Count;
            }
        }
    }

    /// <inheritdoc />
    public async Task<BitmapSource?> LoadThumbnailAsync(WorkspaceItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_disposed || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        if (TryGetFromCache(item.CacheKey, out BitmapSource? cached))
        {
            return cached;
        }

        try
        {
            return await Task.Run(() => DecodeAndCacheAsync(item, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Invalidate(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        string prefix = $"{filePath}|";
        lock (_cacheLock)
        {
            string[] keysToRemove = _cache.Keys
                .Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            foreach (string key in keysToRemove)
            {
                if (_cache.Remove(key, out var entry))
                {
                    _lruOrder.Remove(entry.OrderNode);
                }
            }
        }
    }

    /// <inheritdoc />
    public void ClearCache()
    {
        lock (_cacheLock)
        {
            _cache.Clear();
            _lruOrder.Clear();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ClearCache();
        _decodeGate.Dispose();
    }

    private async Task<BitmapSource?> DecodeAndCacheAsync(WorkspaceItem item, CancellationToken cancellationToken)
    {
        bool acquired = false;
        try
        {
            await _decodeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquired = true;

            if (_disposed || cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            if (TryGetFromCache(item.CacheKey, out BitmapSource? cached))
            {
                return cached;
            }

            BitmapSource? decoded = DecodeThumbnail(item.FilePath, _decodePixelWidth);
            if (decoded is null || _disposed || cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            AddToCache(item.CacheKey, decoded);
            return decoded;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
        finally
        {
            if (acquired)
            {
                try
                {
                    _decodeGate.Release();
                }
                catch (ObjectDisposedException)
                {
                    // 破棄競合時は無視する
                }
            }
        }
    }

    private static BitmapSource? DecodeThumbnail(string filePath, int decodePixelWidth)
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private bool TryGetFromCache(string cacheKey, out BitmapSource? bitmap)
    {
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(cacheKey, out var entry))
            {
                _lruOrder.Remove(entry.OrderNode);
                _lruOrder.AddFirst(entry.OrderNode);
                bitmap = entry.Image;
                return true;
            }
        }

        bitmap = null;
        return false;
    }

    private void AddToCache(string cacheKey, BitmapSource bitmap)
    {
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(cacheKey, out var existing))
            {
                _lruOrder.Remove(existing.OrderNode);
                _lruOrder.AddFirst(existing.OrderNode);
                _cache[cacheKey] = (bitmap, existing.OrderNode);
                return;
            }

            while (_cache.Count >= _maxCacheEntries && _lruOrder.Last is { } oldest)
            {
                _lruOrder.RemoveLast();
                _cache.Remove(oldest.Value);
            }

            var node = _lruOrder.AddFirst(cacheKey);
            _cache[cacheKey] = (bitmap, node);
        }
    }
}
