using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 日付グループ別に整理されたワークスペース履歴グループを表します。
/// </summary>
/// <param name="Group">日付グループ区分。</param>
/// <param name="Title">表示用グループ見出し。</param>
/// <param name="Items">グループに属する履歴アイテム一覧（新しい順）。</param>
public sealed record WorkspaceGroup(
    WorkspaceDateGroup Group,
    string Title,
    IReadOnlyList<WorkspaceItem> Items);

/// <summary>
/// ワークスペース履歴の検索フィルタリング、日付グループ分類、および保持上限による整理対象の抽出を行う純粋ロジッククラスです。
/// </summary>
public static class WorkspaceQueryService
{
    private static readonly WorkspaceDateGroup[] OrderedGroups =
    [
        WorkspaceDateGroup.Today,
        WorkspaceDateGroup.Yesterday,
        WorkspaceDateGroup.ThisMonth,
        WorkspaceDateGroup.Earlier
    ];

    /// <summary>
    /// 指定された日時が基準日時のローカル日付に対してどの日付グループに属するかを判定します。
    /// </summary>
    /// <param name="itemTimestamp">アイテムの撮影・作成日時。</param>
    /// <param name="now">判定基準となる現在日時。</param>
    /// <returns>該当する日付グループ区分。</returns>
    public static WorkspaceDateGroup ClassifyDateGroup(DateTimeOffset itemTimestamp, DateTimeOffset now)
    {
        DateTime itemDate = itemTimestamp.ToLocalTime().Date;
        DateTime today = now.ToLocalTime().Date;

        if (itemDate >= today)
        {
            return WorkspaceDateGroup.Today;
        }

        if (itemDate == today.AddDays(-1))
        {
            return WorkspaceDateGroup.Yesterday;
        }

        if (itemDate.Year == today.Year && itemDate.Month == today.Month)
        {
            return WorkspaceDateGroup.ThisMonth;
        }

        return WorkspaceDateGroup.Earlier;
    }

    /// <summary>
    /// 検索クエリ（スペース区切り複数キーワード AND）で履歴アイテムを絞り込み、撮影日時の新しい順に整列します。
    /// </summary>
    /// <param name="items">絞り込み対象の履歴アイテム一覧。</param>
    /// <param name="searchQuery">検索クエリ文字列。</param>
    /// <returns>一致したアイテム一覧（新しい順）。</returns>
    public static IReadOnlyList<WorkspaceItem> FilterItems(
        IEnumerable<WorkspaceItem> items,
        string? searchQuery)
    {
        ArgumentNullException.ThrowIfNull(items);

        string[] tokens = TokenizeQuery(searchQuery);
        IEnumerable<WorkspaceItem> filtered = tokens.Length == 0
            ? items
            : items.Where(item => MatchesAllTokens(item, tokens));

        return filtered
            .OrderByDescending(static item => item.CapturedAt)
            .ThenByDescending(static item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// 履歴アイテムを検索クエリで絞り込み、空でない日付グループ単位へまとめて返します。
    /// </summary>
    /// <param name="items">対象の履歴アイテム一覧。</param>
    /// <param name="searchQuery">検索クエリ文字列。</param>
    /// <param name="now">日付グループ分類の基準日時。</param>
    /// <returns>日付グループ順（今日→昨日→今月→以前）のグループ一覧。</returns>
    public static IReadOnlyList<WorkspaceGroup> FilterAndGroup(
        IEnumerable<WorkspaceItem> items,
        string? searchQuery,
        DateTimeOffset now)
    {
        IReadOnlyList<WorkspaceItem> filtered = FilterItems(items, searchQuery);
        if (filtered.Count == 0)
        {
            return [];
        }

        var buckets = new Dictionary<WorkspaceDateGroup, List<WorkspaceItem>>();
        foreach (WorkspaceItem item in filtered)
        {
            WorkspaceDateGroup group = ClassifyDateGroup(item.CapturedAt, now);
            if (!buckets.TryGetValue(group, out List<WorkspaceItem>? list))
            {
                list = [];
                buckets[group] = list;
            }

            list.Add(item);
        }

        var groups = new List<WorkspaceGroup>(buckets.Count);
        foreach (WorkspaceDateGroup group in OrderedGroups)
        {
            if (buckets.TryGetValue(group, out List<WorkspaceItem>? list) && list.Count > 0)
            {
                groups.Add(new WorkspaceGroup(group, group.ToDisplayLabel(), list));
            }
        }

        return groups;
    }

    /// <summary>
    /// 最大保存件数および最大保存日数に基づき、自動整理で削除対象となる古いアイテムを抽出します。
    /// </summary>
    /// <param name="items">現在の履歴アイテム一覧。</param>
    /// <param name="maxHistoryCount">最大保存件数（<see langword="null"/> または 0 以下は無制限）。</param>
    /// <param name="maxHistoryDays">最大保存日数（<see langword="null"/> または 0 以下は無制限）。</param>
    /// <param name="now">経過日数判定の基準日時。</param>
    /// <returns>削除対象として選定されたアイテム一覧（古い順）。</returns>
    public static IReadOnlyList<WorkspaceItem> SelectItemsToPrune(
        IEnumerable<WorkspaceItem> items,
        int? maxHistoryCount,
        int? maxHistoryDays,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(items);

        bool hasCountLimit = maxHistoryCount is > 0;
        bool hasDaysLimit = maxHistoryDays is > 0;
        if (!hasCountLimit && !hasDaysLimit)
        {
            return [];
        }

        WorkspaceItem[] ordered = items
            .OrderByDescending(static item => item.CapturedAt)
            .ThenByDescending(static item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (ordered.Length == 0)
        {
            return [];
        }

        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTimeOffset cutoff = hasDaysLimit
            ? now.AddDays(-maxHistoryDays!.Value)
            : DateTimeOffset.MinValue;

        for (int i = 0; i < ordered.Length; i++)
        {
            WorkspaceItem item = ordered[i];
            bool exceedsCount = hasCountLimit && i >= maxHistoryCount!.Value;
            bool exceedsAge = hasDaysLimit && item.CapturedAt < cutoff;

            if (exceedsCount || exceedsAge)
            {
                targets.Add(item.FilePath);
            }
        }

        if (targets.Count == 0)
        {
            return [];
        }

        return ordered
            .Where(item => targets.Contains(item.FilePath))
            .OrderBy(static item => item.CapturedAt)
            .ThenBy(static item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string[] TokenizeQuery(string? searchQuery)
    {
        if (string.IsNullOrWhiteSpace(searchQuery))
        {
            return [];
        }

        return searchQuery.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static bool MatchesAllTokens(WorkspaceItem item, string[] tokens)
    {
        foreach (string token in tokens)
        {
            bool matched =
                item.FileName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                item.DisplayName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                item.ExtractedTitle.Contains(token, StringComparison.OrdinalIgnoreCase);

            if (!matched)
            {
                return false;
            }
        }

        return true;
    }
}
