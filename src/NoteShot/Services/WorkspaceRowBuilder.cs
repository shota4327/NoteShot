using NoteShot.Models;
using NoteShot.ViewModels;

namespace NoteShot.Services;

/// <summary>
/// 日付グループ化された履歴一覧を、UI 仮想化（<c>VirtualizingStackPanel</c>）対応の
/// グループ見出し行＋複数列サムネイル行へ変換する純粋ロジッククラスです。
/// </summary>
public static class WorkspaceRowBuilder
{
    /// <summary>サムネイルカード 1 枚あたりの基準最小幅（DIP）。</summary>
    public const double DefaultCardMinWidthDip = 184.0;

    /// <summary>リスト左右の余白合計（スクロールバー含む概算 DIP）。</summary>
    public const double HorizontalChromeDip = 28.0;

    /// <summary>カード間の横方向ギャップ（DIP）。</summary>
    public const double CardSpacingDip = 10.0;

    /// <summary>1 行あたりの最大列数。</summary>
    public const int MaxColumns = 8;

    /// <summary>
    /// ビューポート幅（DIP）から 1 行あたりに配置するサムネイル列数を算出します。
    /// </summary>
    /// <param name="viewportWidthDip">リスト表示領域の幅（DIP）。</param>
    /// <returns>1 以上 <see cref="MaxColumns"/> 以下の列数。</returns>
    public static int CalculateColumnsPerRow(double viewportWidthDip)
    {
        if (!double.IsFinite(viewportWidthDip) || viewportWidthDip <= 0)
        {
            return 1;
        }

        double usableWidth = Math.Max(0.0, viewportWidthDip - HorizontalChromeDip);
        int columns = (int)Math.Floor((usableWidth + CardSpacingDip) / (DefaultCardMinWidthDip + CardSpacingDip));
        return Math.Clamp(columns, 1, MaxColumns);
    }

    /// <summary>
    /// グループ化された履歴一覧から、仮想化リスト用のフラットな行コレクションを構築します。
    /// </summary>
    /// <param name="groups">日付グループ一覧。</param>
    /// <param name="itemViewModelFactory">アイテムからカード ViewModel を生成または再利用するファクトリ。</param>
    /// <param name="columnsPerRow">1 行あたりの列数。</param>
    /// <returns>見出し行とカード行が並んだ行リスト。</returns>
    public static IReadOnlyList<WorkspaceDisplayRow> BuildRows(
        IReadOnlyList<WorkspaceGroup> groups,
        Func<WorkspaceItem, WorkspaceItemViewModel> itemViewModelFactory,
        int columnsPerRow)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(itemViewModelFactory);

        if (groups.Count == 0)
        {
            return [];
        }

        int safeColumns = Math.Max(1, columnsPerRow);
        var rows = new List<WorkspaceDisplayRow>();

        foreach (WorkspaceGroup group in groups)
        {
            if (group.Items.Count == 0)
            {
                continue;
            }

            rows.Add(new WorkspaceGroupHeaderRow(group.Group, group.Title, group.Items.Count));

            for (int index = 0; index < group.Items.Count; index += safeColumns)
            {
                int count = Math.Min(safeColumns, group.Items.Count - index);
                var rowItems = new WorkspaceItemViewModel[count];
                for (int offset = 0; offset < count; offset++)
                {
                    rowItems[offset] = itemViewModelFactory(group.Items[index + offset]);
                }

                rows.Add(new WorkspaceThumbnailRow(rowItems));
            }
        }

        return rows;
    }
}
