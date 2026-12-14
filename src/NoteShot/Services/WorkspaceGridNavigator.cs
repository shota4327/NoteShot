using NoteShot.ViewModels;

namespace NoteShot.Services;

/// <summary>
/// ワークスペース一覧における矢印キー選択移動の方向を表します。
/// </summary>
public enum WorkspaceNavigationDirection
{
    /// <summary>左方向へ移動。</summary>
    Left,

    /// <summary>右方向へ移動。</summary>
    Right,

    /// <summary>上方向へ移動。</summary>
    Up,

    /// <summary>下方向へ移動。</summary>
    Down
}

/// <summary>
/// ワークスペース一覧のサムネイルグリッドにおける矢印キー選択移動および行インデックス解決の純粋ロジックを提供します。
/// </summary>
public static class WorkspaceGridNavigator
{
    /// <summary>
    /// 現在の表示行一覧と選択中アイテムから、指定方向への次の選択アイテムを算出します。
    /// </summary>
    /// <param name="rows">仮想化リストへ表示中の行コレクション。</param>
    /// <param name="currentSelection">現在選択中のアイテム（未選択時は <see langword="null"/>）。</param>
    /// <param name="direction">移動方向。</param>
    /// <returns>移動先のアイテム。一覧が空の場合は <see langword="null"/>。</returns>
    public static WorkspaceItemViewModel? FindNextSelection(
        IReadOnlyList<WorkspaceDisplayRow> rows,
        WorkspaceItemViewModel? currentSelection,
        WorkspaceNavigationDirection direction)
    {
        ArgumentNullException.ThrowIfNull(rows);

        List<WorkspaceThumbnailRow> thumbnailRows = CollectThumbnailRows(rows);
        if (thumbnailRows.Count == 0)
        {
            return null;
        }

        if (!TryFindPosition(thumbnailRows, currentSelection, out int rowIndex, out int columnIndex))
        {
            return thumbnailRows[0].Items[0];
        }

        (int nextRow, int nextColumn) = ComputeNextPosition(thumbnailRows, rowIndex, columnIndex, direction);
        return thumbnailRows[nextRow].Items[nextColumn];
    }

    /// <summary>
    /// 指定されたアイテムが属する <paramref name="rows"/> 上の行インデックスを返します。
    /// </summary>
    /// <param name="rows">仮想化リストへ表示中の行コレクション。</param>
    /// <param name="item">検索対象のアイテム。</param>
    /// <returns>見つかった場合は 0 始まりの行インデックス。見つからない場合は -1。</returns>
    public static int FindDisplayRowIndex(
        IReadOnlyList<WorkspaceDisplayRow> rows,
        WorkspaceItemViewModel? item)
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (item is null)
        {
            return -1;
        }

        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            if (rows[rowIndex] is not WorkspaceThumbnailRow thumbnailRow)
            {
                continue;
            }

            foreach (WorkspaceItemViewModel candidate in thumbnailRow.Items)
            {
                if (IsSameItem(candidate, item))
                {
                    return rowIndex;
                }
            }
        }

        return -1;
    }

    private static List<WorkspaceThumbnailRow> CollectThumbnailRows(IReadOnlyList<WorkspaceDisplayRow> rows)
    {
        var thumbnailRows = new List<WorkspaceThumbnailRow>();
        foreach (WorkspaceDisplayRow row in rows)
        {
            if (row is WorkspaceThumbnailRow thumbnailRow && thumbnailRow.Items.Count > 0)
            {
                thumbnailRows.Add(thumbnailRow);
            }
        }

        return thumbnailRows;
    }

    private static bool TryFindPosition(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        WorkspaceItemViewModel? target,
        out int rowIndex,
        out int columnIndex)
    {
        if (target is not null)
        {
            for (int r = 0; r < thumbnailRows.Count; r++)
            {
                IReadOnlyList<WorkspaceItemViewModel> items = thumbnailRows[r].Items;
                for (int c = 0; c < items.Count; c++)
                {
                    if (IsSameItem(items[c], target))
                    {
                        rowIndex = r;
                        columnIndex = c;
                        return true;
                    }
                }
            }
        }

        rowIndex = -1;
        columnIndex = -1;
        return false;
    }

    private static (int RowIndex, int ColumnIndex) ComputeNextPosition(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        int rowIndex,
        int columnIndex,
        WorkspaceNavigationDirection direction)
    {
        return direction switch
        {
            WorkspaceNavigationDirection.Right => MoveRight(thumbnailRows, rowIndex, columnIndex),
            WorkspaceNavigationDirection.Left => MoveLeft(thumbnailRows, rowIndex, columnIndex),
            WorkspaceNavigationDirection.Down => MoveDown(thumbnailRows, rowIndex, columnIndex),
            WorkspaceNavigationDirection.Up => MoveUp(thumbnailRows, rowIndex, columnIndex),
            _ => (rowIndex, columnIndex)
        };
    }

    private static (int RowIndex, int ColumnIndex) MoveRight(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        int rowIndex,
        int columnIndex)
    {
        if (columnIndex + 1 < thumbnailRows[rowIndex].Items.Count)
        {
            return (rowIndex, columnIndex + 1);
        }

        return rowIndex + 1 < thumbnailRows.Count
            ? (rowIndex + 1, 0)
            : (rowIndex, columnIndex);
    }

    private static (int RowIndex, int ColumnIndex) MoveLeft(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        int rowIndex,
        int columnIndex)
    {
        if (columnIndex - 1 >= 0)
        {
            return (rowIndex, columnIndex - 1);
        }

        return rowIndex - 1 >= 0
            ? (rowIndex - 1, thumbnailRows[rowIndex - 1].Items.Count - 1)
            : (rowIndex, columnIndex);
    }

    private static (int RowIndex, int ColumnIndex) MoveDown(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        int rowIndex,
        int columnIndex)
    {
        if (rowIndex + 1 >= thumbnailRows.Count)
        {
            return (rowIndex, columnIndex);
        }

        int nextColumn = Math.Min(columnIndex, thumbnailRows[rowIndex + 1].Items.Count - 1);
        return (rowIndex + 1, nextColumn);
    }

    private static (int RowIndex, int ColumnIndex) MoveUp(
        IReadOnlyList<WorkspaceThumbnailRow> thumbnailRows,
        int rowIndex,
        int columnIndex)
    {
        if (rowIndex - 1 < 0)
        {
            return (rowIndex, columnIndex);
        }

        int nextColumn = Math.Min(columnIndex, thumbnailRows[rowIndex - 1].Items.Count - 1);
        return (rowIndex - 1, nextColumn);
    }

    private static bool IsSameItem(WorkspaceItemViewModel candidate, WorkspaceItemViewModel target)
    {
        return ReferenceEquals(candidate, target)
            || string.Equals(candidate.Item.FilePath, target.Item.FilePath, StringComparison.OrdinalIgnoreCase);
    }
}
