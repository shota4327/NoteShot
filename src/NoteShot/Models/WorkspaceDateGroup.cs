namespace NoteShot.Models;

/// <summary>
/// ワークスペース履歴一覧における日付グループ区分を表します。
/// </summary>
public enum WorkspaceDateGroup
{
    /// <summary>今日撮影・作成された画像。</summary>
    Today,

    /// <summary>昨日撮影・作成された画像。</summary>
    Yesterday,

    /// <summary>今月（今日・昨日を除く）に撮影・作成された画像。</summary>
    ThisMonth,

    /// <summary>先月以前に撮影・作成された画像。</summary>
    Earlier
}

/// <summary>
/// <see cref="WorkspaceDateGroup"/> の表示ラベル変換などの補助機能を提供します。
/// </summary>
public static class WorkspaceDateGroupExtensions
{
    /// <summary>
    /// 日付グループに対応する日本語表示ラベルを取得します。
    /// </summary>
    /// <param name="group">対象の日付グループ。</param>
    /// <returns>グループ見出し文字列。</returns>
    public static string ToDisplayLabel(this WorkspaceDateGroup group)
    {
        return group switch
        {
            WorkspaceDateGroup.Today => "今日",
            WorkspaceDateGroup.Yesterday => "昨日",
            WorkspaceDateGroup.ThisMonth => "今月",
            _ => "以前"
        };
    }
}
