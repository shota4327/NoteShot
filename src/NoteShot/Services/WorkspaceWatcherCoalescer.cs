using System.IO;

namespace NoteShot.Services;

/// <summary>
/// ワークスペース自身が行ったファイル操作（撮影保存・名前変更・削除）をディレクトリ監視へ通知するペイロードです。
/// </summary>
/// <param name="FilePaths">操作対象となったファイルパス一覧。</param>
/// <param name="ChangeTypes">抑制対象となる監視イベント種別。</param>
public sealed record WorkspaceFileChangeNotification(
    IReadOnlyList<string> FilePaths,
    WatcherChangeTypes ChangeTypes);

/// <summary>
/// <see cref="FileSystemWatcher"/> の変更イベントから自己操作による重複通知と非対応ファイルを除外し、
/// 外部変更のみをデバウンス更新対象として集約する純粋ロジッククラスです。
/// </summary>
public sealed class WorkspaceWatcherCoalescer
{
    /// <summary>自己操作による監視イベントを抑制する既定の時間幅。</summary>
    public static readonly TimeSpan DefaultSuppressionWindow = TimeSpan.FromMilliseconds(1500);

    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan _suppressionWindow;
    private readonly Lock _syncLock = new();
    private readonly Dictionary<string, (WatcherChangeTypes ChangeTypes, DateTimeOffset ExpiresAt)> _suppressedEntries =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WatcherChangeTypes> _pendingExternalChanges =
        new(StringComparer.OrdinalIgnoreCase);
    private bool _hasUnattributedChange;

    /// <summary>
    /// <see cref="WorkspaceWatcherCoalescer"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="clock">現在時刻取得関数（テスト差し替え用）。</param>
    /// <param name="suppressionWindow">自己操作の抑制ウィンドウ時間。</param>
    public WorkspaceWatcherCoalescer(Func<DateTimeOffset>? clock = null, TimeSpan? suppressionWindow = null)
    {
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _suppressionWindow = suppressionWindow is { TotalMilliseconds: > 0 } window
            ? window
            : DefaultSuppressionWindow;
    }

    /// <summary>
    /// リフレッシュが必要な保留中の外部変更が存在するかを取得します。
    /// </summary>
    public bool HasPendingExternalChanges
    {
        get
        {
            lock (_syncLock)
            {
                return _hasUnattributedChange || _pendingExternalChanges.Count > 0;
            }
        }
    }

    /// <summary>
    /// ワークスペースまたはキャプチャ処理が完了した自己操作パスを登録し、一定時間内の重複監視イベントを抑制します。
    /// </summary>
    /// <param name="filePaths">自己操作で作成・更新・削除・リネームされたファイルパス一覧。</param>
    /// <param name="changeTypes">抑制対象とする変更種別。</param>
    public void RecordSelfHandledPaths(IEnumerable<string?> filePaths, WatcherChangeTypes changeTypes)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (changeTypes == 0)
        {
            return;
        }

        DateTimeOffset now = _clock();
        DateTimeOffset expiresAt = now + _suppressionWindow;

        lock (_syncLock)
        {
            PruneExpiredSuppressionsLocked(now);

            foreach (string? rawPath in filePaths)
            {
                string? normalizedPath = NormalizePath(rawPath);
                if (normalizedPath is null)
                {
                    continue;
                }

                MergeSuppressionLocked(normalizedPath, changeTypes, expiresAt);
                SubtractPendingExternalChangeLocked(normalizedPath, changeTypes);
            }
        }
    }

    /// <summary>
    /// 単一パスに対する監視イベント（作成・削除・変更）を評価し、外部変更であれば保留キューへ記録します。
    /// </summary>
    /// <param name="fullPath">変更されたファイルパス。</param>
    /// <param name="changeType">変更種別。</param>
    /// <returns>リフレッシュが必要な保留中の外部変更が存在する場合は <see langword="true"/>。</returns>
    public bool RegisterWatcherEvent(string? fullPath, WatcherChangeTypes changeType)
    {
        if (!WorkspaceService.IsSupportedImageFile(fullPath))
        {
            return false;
        }

        string? normalizedPath = NormalizePath(fullPath);
        if (normalizedPath is null)
        {
            return false;
        }

        DateTimeOffset now = _clock();
        lock (_syncLock)
        {
            PruneExpiredSuppressionsLocked(now);
            RecordIfExternalLocked(normalizedPath, changeType, now);
            return _hasUnattributedChange || _pendingExternalChanges.Count > 0;
        }
    }

    /// <summary>
    /// リネーム監視イベントを評価し、対象拡張子の外部変更であれば保留キューへ記録します。
    /// </summary>
    /// <param name="oldFullPath">変更前パス。</param>
    /// <param name="newFullPath">変更後パス。</param>
    /// <returns>リフレッシュが必要な保留中の外部変更が存在する場合は <see langword="true"/>。</returns>
    public bool RegisterWatcherRenamedEvent(string? oldFullPath, string? newFullPath)
    {
        bool oldSupported = WorkspaceService.IsSupportedImageFile(oldFullPath);
        bool newSupported = WorkspaceService.IsSupportedImageFile(newFullPath);
        if (!oldSupported && !newSupported)
        {
            return false;
        }

        string? normalizedOld = oldSupported ? NormalizePath(oldFullPath) : null;
        string? normalizedNew = newSupported ? NormalizePath(newFullPath) : null;
        DateTimeOffset now = _clock();

        lock (_syncLock)
        {
            PruneExpiredSuppressionsLocked(now);

            if (normalizedOld is not null)
            {
                RecordIfExternalLocked(normalizedOld, WatcherChangeTypes.Renamed, now);
            }

            if (normalizedNew is not null && !string.Equals(normalizedOld, normalizedNew, StringComparison.OrdinalIgnoreCase))
            {
                RecordIfExternalLocked(normalizedNew, WatcherChangeTypes.Renamed, now);
            }

            return _hasUnattributedChange || _pendingExternalChanges.Count > 0;
        }
    }

    /// <summary>
    /// バッファオーバーフロー等によりパスが特定できないディレクトリ変更が発生したことを記録します。
    /// </summary>
    public void RegisterUnattributedChange()
    {
        lock (_syncLock)
        {
            _hasUnattributedChange = true;
        }
    }

    /// <summary>
    /// 保留中の外部変更状態をすべてクリアします。
    /// </summary>
    public void ClearPendingChanges()
    {
        lock (_syncLock)
        {
            _pendingExternalChanges.Clear();
            _hasUnattributedChange = false;
        }
    }

    private void MergeSuppressionLocked(string normalizedPath, WatcherChangeTypes changeTypes, DateTimeOffset expiresAt)
    {
        if (_suppressedEntries.TryGetValue(normalizedPath, out var existing))
        {
            DateTimeOffset mergedExpiry = existing.ExpiresAt > expiresAt ? existing.ExpiresAt : expiresAt;
            _suppressedEntries[normalizedPath] = (existing.ChangeTypes | changeTypes, mergedExpiry);
            return;
        }

        _suppressedEntries[normalizedPath] = (changeTypes, expiresAt);
    }

    private void SubtractPendingExternalChangeLocked(string normalizedPath, WatcherChangeTypes suppressedTypes)
    {
        if (!_pendingExternalChanges.TryGetValue(normalizedPath, out WatcherChangeTypes pendingTypes))
        {
            return;
        }

        WatcherChangeTypes remaining = pendingTypes & ~suppressedTypes;
        if (remaining == 0)
        {
            _pendingExternalChanges.Remove(normalizedPath);
            return;
        }

        _pendingExternalChanges[normalizedPath] = remaining;
    }

    private void RecordIfExternalLocked(string normalizedPath, WatcherChangeTypes changeType, DateTimeOffset now)
    {
        if (_suppressedEntries.TryGetValue(normalizedPath, out var entry)
            && entry.ExpiresAt >= now
            && (entry.ChangeTypes & changeType) == changeType)
        {
            return;
        }

        _pendingExternalChanges[normalizedPath] = _pendingExternalChanges.TryGetValue(normalizedPath, out WatcherChangeTypes existing)
            ? existing | changeType
            : changeType;
    }

    private void PruneExpiredSuppressionsLocked(DateTimeOffset now)
    {
        if (_suppressedEntries.Count == 0)
        {
            return;
        }

        string[] expiredKeys = _suppressedEntries
            .Where(pair => pair.Value.ExpiresAt < now)
            .Select(static pair => pair.Key)
            .ToArray();

        foreach (string key in expiredKeys)
        {
            _suppressedEntries.Remove(key);
        }
    }

    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim();
        }
    }
}
