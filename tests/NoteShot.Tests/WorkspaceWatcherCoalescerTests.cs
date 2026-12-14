using System.IO;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceWatcherCoalescer"/> の自己操作重複抑制・外部変更検知・拡張子フィルタに関する単体テストです。
/// </summary>
public sealed class WorkspaceWatcherCoalescerTests
{
    /// <summary>
    /// 自己操作（撮影保存・リネーム・削除）が監視イベントより先に登録された場合、抑制ウィンドウ内の重複通知が除外されることを検証します。
    /// </summary>
    [Fact]
    public void RecordSelfHandledPaths_BeforeWatcherEvents_SuppressesDuplicateSelfChanges()
    {
        DateTimeOffset now = new(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(9));
        var coalescer = new WorkspaceWatcherCoalescer(() => now, TimeSpan.FromMilliseconds(1500));
        string capturedPath = @"C:\Captures\20261214_120000_Shot.png";
        string oldPath = @"C:\Captures\Old.png";
        string newPath = @"C:\Captures\New.png";
        string deletedPath = @"C:\Captures\Deleted.png";

        coalescer.RecordSelfHandledPaths([capturedPath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed);
        coalescer.RecordSelfHandledPaths([oldPath, newPath], WatcherChangeTypes.Renamed | WatcherChangeTypes.Created | WatcherChangeTypes.Deleted | WatcherChangeTypes.Changed);
        coalescer.RecordSelfHandledPaths([deletedPath], WatcherChangeTypes.Deleted);

        Assert.False(coalescer.RegisterWatcherEvent(capturedPath, WatcherChangeTypes.Created));
        Assert.False(coalescer.RegisterWatcherEvent(capturedPath, WatcherChangeTypes.Changed));
        Assert.False(coalescer.RegisterWatcherRenamedEvent(oldPath, newPath));
        Assert.False(coalescer.RegisterWatcherEvent(deletedPath, WatcherChangeTypes.Deleted));
        Assert.False(coalescer.HasPendingExternalChanges);
    }

    /// <summary>
    /// 監視イベントが先行到着した後に自己操作通知が到着した場合でも、該当パスが保留キューから取り消されることを検証します。
    /// </summary>
    [Fact]
    public void RecordSelfHandledPaths_AfterWatcherEvents_RemovesPendingSelfChanges()
    {
        DateTimeOffset now = new(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(9));
        var coalescer = new WorkspaceWatcherCoalescer(() => now);
        string capturedPath = @"C:\Captures\20261214_120000_Shot.png";

        Assert.True(coalescer.RegisterWatcherEvent(capturedPath, WatcherChangeTypes.Created));
        Assert.True(coalescer.HasPendingExternalChanges);

        coalescer.RecordSelfHandledPaths([capturedPath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed);

        Assert.False(coalescer.HasPendingExternalChanges);
    }

    /// <summary>
    /// 撮影直後の外部削除（異なる変更種別）やウィンドウ期限切れ後の変更、外部ファイルの混在は正しく検知されることを検証します。
    /// </summary>
    [Fact]
    public void RegisterWatcherEvent_DetectsDifferentChangeTypeExternalFileAndExpiredWindow()
    {
        DateTimeOffset now = new(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(9));
        var coalescer = new WorkspaceWatcherCoalescer(() => now, TimeSpan.FromMilliseconds(1500));
        string capturedPath = @"C:\Captures\20261214_120000_Shot.png";
        string externalPath = @"C:\Captures\External.png";

        coalescer.RecordSelfHandledPaths([capturedPath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed);

        // 撮影直後の外部削除は変更種別が異なるため抑制されない
        Assert.True(coalescer.RegisterWatcherEvent(capturedPath, WatcherChangeTypes.Deleted));
        coalescer.ClearPendingChanges();

        // 外部変更と自己操作が混在しても外部変更は残る
        Assert.True(coalescer.RegisterWatcherEvent(externalPath, WatcherChangeTypes.Created));
        coalescer.RecordSelfHandledPaths([capturedPath], WatcherChangeTypes.Created | WatcherChangeTypes.Changed);
        Assert.True(coalescer.HasPendingExternalChanges);
        coalescer.ClearPendingChanges();

        // ウィンドウ経過後は同一種別でも再検知される
        now = now.AddSeconds(2);
        Assert.True(coalescer.RegisterWatcherEvent(capturedPath, WatcherChangeTypes.Changed));
    }

    /// <summary>
    /// 非対応拡張子のイベントが無視され、バッファ溢れ等の未特定変更とクリアが正しく機能することを検証します。
    /// </summary>
    [Fact]
    public void RegisterWatcherEvent_IgnoresUnsupportedExtensionsAndTracksUnattributedChanges()
    {
        var coalescer = new WorkspaceWatcherCoalescer();

        Assert.False(coalescer.RegisterWatcherEvent(@"C:\Captures\notes.txt", WatcherChangeTypes.Created));
        Assert.False(coalescer.RegisterWatcherEvent(@"C:\Captures\temp.tmp", WatcherChangeTypes.Changed));
        Assert.False(coalescer.RegisterWatcherRenamedEvent(@"C:\Captures\a.tmp", @"C:\Captures\b.txt"));
        Assert.False(coalescer.HasPendingExternalChanges);

        coalescer.RegisterUnattributedChange();
        Assert.True(coalescer.HasPendingExternalChanges);

        coalescer.ClearPendingChanges();
        Assert.False(coalescer.HasPendingExternalChanges);
    }
}
