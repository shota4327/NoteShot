using System.IO;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="WorkspaceService"/> のファイル列挙・リネーム・削除・保持上限整理に関する単体テストです。
/// </summary>
public sealed class WorkspaceServiceTests : IDisposable
{
    private readonly string _tempDirectory;

    /// <summary>
    /// テスト用一時ディレクトリを作成します。
    /// </summary>
    public WorkspaceServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"NoteShotWorkspaceTests_{Guid.NewGuid():N}");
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
    /// 画像拡張子のみが抽出され、命名テンプレートから撮影日時とタイトルが復元されることを検証します。
    /// </summary>
    [Fact]
    public void LoadItems_LoadsOnlySupportedImagesWithExtractedMetadata()
    {
        File.WriteAllBytes(Path.Combine(_tempDirectory, "20261211_120000_EditorWindow.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_tempDirectory, "20261211_150000_Browser.jpg"), [1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(_tempDirectory, "notes.txt"), "ignored");
        var service = new WorkspaceService();

        IReadOnlyList<WorkspaceItem> items = service.LoadItems(_tempDirectory);

        Assert.Equal(2, items.Count);
        Assert.Equal("20261211_150000_Browser.jpg", items[0].FileName);
        Assert.Equal("Browser", items[0].ExtractedTitle);
        Assert.Equal("JPG", items[0].FormatLabel);
        Assert.Equal("20261211_120000_EditorWindow.png", items[1].FileName);
        Assert.Equal("EditorWindow", items[1].ExtractedTitle);
    }

    /// <summary>
    /// リネームが拡張子を保持して安全に行われ、禁止文字のサニタイズや重複・空文字の拒否が機能することを検証します。
    /// </summary>
    [Fact]
    public void RenameItem_ValidatesSanitizesAndPreventsOverwrite()
    {
        string file1 = Path.Combine(_tempDirectory, "20261211_100000_First.png");
        string file2 = Path.Combine(_tempDirectory, "Existing.png");
        File.WriteAllBytes(file1, [1]);
        File.WriteAllBytes(file2, [2]);
        var service = new WorkspaceService();
        WorkspaceItem target = service.LoadItems(_tempDirectory).Single(static x => x.FileName == "20261211_100000_First.png");

        WorkspaceRenameResult emptyResult = service.RenameItem(target, "   ");
        Assert.False(emptyResult.Succeeded);

        WorkspaceRenameResult duplicateResult = service.RenameItem(target, "Existing");
        Assert.False(duplicateResult.Succeeded);

        WorkspaceRenameResult renamed = service.RenameItem(target, "メモ:資料/確認");
        Assert.True(renamed.Succeeded);
        Assert.NotNull(renamed.RenamedItem);
        Assert.Equal("メモ_資料_確認.png", renamed.RenamedItem.FileName);
        Assert.False(File.Exists(file1));
        Assert.True(File.Exists(renamed.RenamedItem.FilePath));
    }

    /// <summary>
    /// 完全削除および保持上限（最大件数）による自動整理で実ファイルが削除されることを検証します。
    /// </summary>
    [Fact]
    public void DeleteAndPruneHistory_RemovesExpectedFiles()
    {
        string oldest = Path.Combine(_tempDirectory, "20261209_100000_Old.png");
        string middle = Path.Combine(_tempDirectory, "20261210_100000_Mid.png");
        string newest = Path.Combine(_tempDirectory, "20261211_100000_New.png");
        File.WriteAllBytes(oldest, [1]);
        File.WriteAllBytes(middle, [2]);
        File.WriteAllBytes(newest, [3]);
        var service = new WorkspaceService();

        var unlimitedSettings = new AppSettings();
        WorkspacePruneResult noOp = service.PruneHistory(_tempDirectory, unlimitedSettings, new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(9)));
        Assert.Equal(0, noOp.DeletedCount);

        var limitedSettings = new AppSettings
        {
            MaxHistoryCount = 2,
            DeleteToRecycleBin = false
        };
        WorkspacePruneResult pruned = service.PruneHistory(_tempDirectory, limitedSettings, new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(9)));

        Assert.Equal(1, pruned.DeletedCount);
        Assert.False(File.Exists(oldest));
        Assert.True(File.Exists(middle));
        Assert.True(File.Exists(newest));
        Assert.False(service.DeleteItem(oldest, moveToRecycleBin: false));
    }
}
