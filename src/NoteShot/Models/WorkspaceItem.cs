using System.Globalization;

namespace NoteShot.Models;

/// <summary>
/// ワークスペース上で管理される 1 件のスクリーンショット履歴アイテムを表します。
/// </summary>
/// <param name="FilePath">画像ファイルの絶対パス。</param>
/// <param name="FileName">拡張子を含むファイル名。</param>
/// <param name="DisplayName">拡張子を除いた表示用ファイル名。</param>
/// <param name="ExtractedTitle">ファイル名から抽出されたタイトル文字列。</param>
/// <param name="Extension">ドット付きの拡張子（例: <c>.png</c>）。</param>
/// <param name="CapturedAt">撮影またはファイル作成日時。</param>
/// <param name="FileSizeBytes">ファイルサイズ（バイト）。</param>
/// <param name="LastWriteTimeUtc">サムネイルキャッシュ無効化判定に使用する最終更新日時（UTC）。</param>
public sealed record WorkspaceItem(
    string FilePath,
    string FileName,
    string DisplayName,
    string ExtractedTitle,
    string Extension,
    DateTimeOffset CapturedAt,
    long FileSizeBytes,
    DateTime LastWriteTimeUtc)
{
    /// <summary>
    /// ファイルパスと最終更新日時を組み合わせたサムネイルキャッシュキーを取得します。
    /// </summary>
    public string CacheKey => $"{FilePath}|{LastWriteTimeUtc.Ticks}";

    /// <summary>
    /// 人間が読みやすい形式のファイルサイズ表記（B / KB / MB）を取得します。
    /// </summary>
    public string FormattedFileSize
    {
        get
        {
            if (FileSizeBytes < 1024)
            {
                return $"{FileSizeBytes} B";
            }

            if (FileSizeBytes < 1024 * 1024)
            {
                return $"{FileSizeBytes / 1024.0:F1} KB";
            }

            return $"{FileSizeBytes / (1024.0 * 1024.0):F2} MB";
        }
    }

    /// <summary>
    /// 拡張子を除いた大文字形式のフォーマット表記（例: <c>PNG</c>）を取得します。
    /// </summary>
    public string FormatLabel => string.IsNullOrWhiteSpace(Extension)
        ? string.Empty
        : Extension.TrimStart('.').ToUpper(CultureInfo.InvariantCulture);
}
