using NoteShot.Models;

namespace NoteShot.ViewModels;

/// <summary>
/// ワークスペースの仮想化リストに表示される 1 行分の基底型です。
/// </summary>
public abstract class WorkspaceDisplayRow;

/// <summary>
/// 日付グループの見出し（今日・昨日・今月・以前）を表す行モデルです。
/// </summary>
/// <param name="Group">日付グループ区分。</param>
/// <param name="Title">見出し表示文字列。</param>
/// <param name="ItemCount">グループ内のアイテム件数。</param>
public sealed class WorkspaceGroupHeaderRow(
    WorkspaceDateGroup Group,
    string Title,
    int ItemCount) : WorkspaceDisplayRow
{
    /// <summary>日付グループ区分を取得します。</summary>
    public WorkspaceDateGroup Group { get; } = Group;

    /// <summary>見出し表示文字列を取得します。</summary>
    public string Title { get; } = Title;

    /// <summary>グループ内のアイテム件数を取得します。</summary>
    public int ItemCount { get; } = ItemCount;

    /// <summary>件数バッジ用テキストを取得します。</summary>
    public string CountText => $"{ItemCount} 件";
}

/// <summary>
/// 複数列のサムネイルカードを 1 行に束ねる仮想化対応行モデルです。
/// </summary>
/// <param name="Items">この行に含まれるサムネイルアイテム一覧。</param>
public sealed class WorkspaceThumbnailRow(
    IReadOnlyList<WorkspaceItemViewModel> Items) : WorkspaceDisplayRow
{
    /// <summary>この行に含まれるサムネイルアイテム一覧を取得します。</summary>
    public IReadOnlyList<WorkspaceItemViewModel> Items { get; } = Items;
}
