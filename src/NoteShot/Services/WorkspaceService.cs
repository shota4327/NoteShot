using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NoteShot.Models;
using NoteShot.Native;

namespace NoteShot.Services;

/// <summary>
/// ワークスペース上のファイル名前変更操作の結果を表します。
/// </summary>
/// <param name="Succeeded">リネームに成功した場合は <see langword="true"/>。</param>
/// <param name="RenamedItem">成功時に構築された新しい <see cref="WorkspaceItem"/>。</param>
/// <param name="ErrorMessage">失敗時の理由メッセージ。</param>
public sealed record WorkspaceRenameResult(
    bool Succeeded,
    WorkspaceItem? RenamedItem,
    string? ErrorMessage);

/// <summary>
/// 保持上限による履歴自動整理の実行結果を表します。
/// </summary>
/// <param name="DeletedCount">実際に削除されたファイル件数。</param>
/// <param name="DeletedFilePaths">削除されたファイルパスの配列。</param>
public sealed record WorkspacePruneResult(
    int DeletedCount,
    IReadOnlyList<string> DeletedFilePaths);

/// <summary>
/// 保存先フォルダ内のスクリーンショット履歴の読み込み、リネーム、削除、および自動整理を提供するサービスインターフェースです。
/// </summary>
public interface IWorkspaceService
{
    /// <summary>
    /// 指定された保存先ディレクトリからサポート対象の画像履歴を読み込みます。
    /// </summary>
    /// <param name="directoryPath">保存先ディレクトリパス。</param>
    /// <returns>新しい順に整列された履歴アイテム一覧。</returns>
    IReadOnlyList<WorkspaceItem> LoadItems(string directoryPath);

    /// <summary>
    /// 指定された単一画像ファイルから <see cref="WorkspaceItem"/> のメタデータを読み込みます。
    /// </summary>
    /// <param name="filePath">対象の画像ファイルパス。</param>
    /// <returns>読み込みに成功した <see cref="WorkspaceItem"/>。対象外拡張子・非存在・アクセス不能時は <see langword="null"/>。</returns>
    WorkspaceItem? TryLoadItem(string filePath);

    /// <summary>
    /// 指定された履歴アイテムのファイル名（拡張子を除く部分）を安全に変更します。
    /// </summary>
    /// <param name="item">リネーム対象の履歴アイテム。</param>
    /// <param name="newDisplayName">新しい表示名（拡張子なし）。</param>
    /// <returns>リネーム結果。</returns>
    WorkspaceRenameResult RenameItem(WorkspaceItem item, string newDisplayName);

    /// <summary>
    /// 指定された画像ファイルを削除（ごみ箱移動または完全削除）します。
    /// </summary>
    /// <param name="filePath">削除対象のファイルパス。</param>
    /// <param name="moveToRecycleBin">ごみ箱へ移動する場合は <see langword="true"/>、完全削除する場合は <see langword="false"/>。</param>
    /// <returns>削除に成功した場合は <see langword="true"/>。</returns>
    bool DeleteItem(string filePath, bool moveToRecycleBin);

    /// <summary>
    /// 設定された保持上限（最大件数／最大日数）を超過した古い履歴を自動整理します。
    /// </summary>
    /// <param name="directoryPath">保存先ディレクトリパス。</param>
    /// <param name="settings">参照するアプリケーション設定。</param>
    /// <param name="now">経過日数判定の基準日時（省略時は現在時刻）。</param>
    /// <returns>自動整理の結果。</returns>
    WorkspacePruneResult PruneHistory(string directoryPath, AppSettings settings, DateTimeOffset? now = null);
}

/// <summary>
/// ローカルファイルシステム上のスクリーンショット画像を管理する <see cref="IWorkspaceService"/> 実装です。
/// </summary>
public sealed partial class WorkspaceService : IWorkspaceService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".webp"
    };

    [GeneratedRegex(@"^(?<date>\d{8})_(?<time>\d{6})(?:_(?<title>.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex StandardFileNameRegex();

    /// <summary>
    /// 指定されたファイルパスがワークスペースでサポート対象の画像拡張子かを判定します。
    /// </summary>
    /// <param name="filePath">判定対象のファイルパス。</param>
    /// <returns>サポート対象の画像ファイル拡張子であれば <see langword="true"/>。</returns>
    public static bool IsSupportedImageFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        string extension = Path.GetExtension(filePath);
        return !string.IsNullOrEmpty(extension) && SupportedExtensions.Contains(extension);
    }

    /// <inheritdoc />
    public IReadOnlyList<WorkspaceItem> LoadItems(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return [];
        }

        var items = new List<WorkspaceItem>();
        try
        {
            var directoryInfo = new DirectoryInfo(directoryPath);
            foreach (FileInfo file in directoryInfo.EnumerateFiles())
            {
                if (!IsSupportedImageFile(file.Name))
                {
                    continue;
                }

                items.Add(CreateWorkspaceItem(file));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ディレクトリ列挙不能時は読み込めた分または空一覧を返す
        }

        return items
            .OrderByDescending(static item => item.CapturedAt)
            .ThenByDescending(static item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public WorkspaceItem? TryLoadItem(string filePath)
    {
        if (!IsSupportedImageFile(filePath))
        {
            return null;
        }

        try
        {
            var file = new FileInfo(filePath);
            if (!file.Exists)
            {
                return null;
            }

            return CreateWorkspaceItem(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public WorkspaceRenameResult RenameItem(WorkspaceItem item, string newDisplayName)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrWhiteSpace(newDisplayName))
        {
            return new WorkspaceRenameResult(false, null, "ファイル名を入力してください。");
        }

        if (!File.Exists(item.FilePath))
        {
            return new WorkspaceRenameResult(false, null, "元のファイルが見つかりません。");
        }

        string? directory = Path.GetDirectoryName(item.FilePath);
        if (string.IsNullOrEmpty(directory))
        {
            return new WorkspaceRenameResult(false, null, "保存先フォルダを特定できません。");
        }

        string sanitizedBaseName = CaptureFileNameBuilder.SanitizeFileName(newDisplayName, string.Empty);
        if (string.IsNullOrWhiteSpace(sanitizedBaseName))
        {
            return new WorkspaceRenameResult(false, null, "使用できる文字が含まれていません。");
        }

        string targetPath = Path.Combine(directory, $"{sanitizedBaseName}{item.Extension}");
        if (string.Equals(targetPath, item.FilePath, StringComparison.Ordinal))
        {
            return new WorkspaceRenameResult(true, item, null);
        }

        bool isCaseOnlyRename = string.Equals(targetPath, item.FilePath, StringComparison.OrdinalIgnoreCase);
        if (!isCaseOnlyRename && File.Exists(targetPath))
        {
            return new WorkspaceRenameResult(false, null, "同じ名前のファイルが既に存在します。");
        }

        return ExecuteFileMove(item.FilePath, targetPath);
    }

    /// <inheritdoc />
    public bool DeleteItem(string filePath, bool moveToRecycleBin)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        try
        {
            if (moveToRecycleBin)
            {
                return ShellNativeMethods.TryMoveToRecycleBin(filePath);
            }

            File.Delete(filePath);
            return !File.Exists(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public WorkspacePruneResult PruneHistory(string directoryPath, AppSettings settings, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.MaxHistoryCount is not > 0 && settings.MaxHistoryDays is not > 0)
        {
            return new WorkspacePruneResult(0, []);
        }

        IReadOnlyList<WorkspaceItem> items = LoadItems(directoryPath);
        IReadOnlyList<WorkspaceItem> targets = WorkspaceQueryService.SelectItemsToPrune(
            items,
            settings.MaxHistoryCount,
            settings.MaxHistoryDays,
            now ?? DateTimeOffset.Now);

        if (targets.Count == 0)
        {
            return new WorkspacePruneResult(0, []);
        }

        var deletedPaths = new List<string>(targets.Count);
        foreach (WorkspaceItem target in targets)
        {
            if (DeleteItem(target.FilePath, settings.DeleteToRecycleBin))
            {
                deletedPaths.Add(target.FilePath);
            }
        }

        return new WorkspacePruneResult(deletedPaths.Count, deletedPaths);
    }

    private static WorkspaceRenameResult ExecuteFileMove(string sourcePath, string targetPath)
    {
        try
        {
            File.Move(sourcePath, targetPath);
            var updatedInfo = new FileInfo(targetPath);
            return new WorkspaceRenameResult(true, CreateWorkspaceItem(updatedInfo), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new WorkspaceRenameResult(false, null, "ファイル名を変更できませんでした（他アプリで使用中の可能性があります）。");
        }
    }

    private static WorkspaceItem CreateWorkspaceItem(FileInfo file)
    {
        string displayName = Path.GetFileNameWithoutExtension(file.Name);
        (DateTimeOffset capturedAt, string extractedTitle) = ExtractMetadata(displayName, file.LastWriteTime);

        return new WorkspaceItem(
            file.FullName,
            file.Name,
            displayName,
            extractedTitle,
            file.Extension,
            capturedAt,
            file.Length,
            file.LastWriteTimeUtc);
    }

    private static (DateTimeOffset CapturedAt, string ExtractedTitle) ExtractMetadata(
        string displayName,
        DateTime fallbackLocalTime)
    {
        Match match = StandardFileNameRegex().Match(displayName);
        if (!match.Success)
        {
            return (new DateTimeOffset(fallbackLocalTime), displayName);
        }

        string dateTimeText = $"{match.Groups["date"].Value}{match.Groups["time"].Value}";
        bool parsedDate = DateTime.TryParseExact(
            dateTimeText,
            "yyyyMMddHHmmss",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal,
            out DateTime parsedLocal);

        DateTimeOffset timestamp = parsedDate
            ? new DateTimeOffset(parsedLocal)
            : new DateTimeOffset(fallbackLocalTime);

        string title = match.Groups["title"].Success && !string.IsNullOrWhiteSpace(match.Groups["title"].Value)
            ? match.Groups["title"].Value
            : displayName;

        return (timestamp, title);
    }
}
