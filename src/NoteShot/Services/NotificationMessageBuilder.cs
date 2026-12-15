using System.IO;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// ホットキー競合警告および撮影・保存失敗エラーのユーザー向け通知メッセージを構築する純粋ロジッククラスです。
/// </summary>
public static class NotificationMessageBuilder
{
    private const int ErrorDiskFullHResult = unchecked((int)0x80070070);
    private const int ErrorHandleDiskFullHResult = unchecked((int)0x80070027);
    private const int MaxDetailLength = 100;
    private const int MaxStartupFailureItemsInToast = 3;

    /// <summary>
    /// 起動時のホットキー登録結果から、警告トースト通知を構築します。問題がない場合は <see langword="null"/> を返します。
    /// </summary>
    /// <param name="summary">ホットキー一括登録の結果サマリ。</param>
    /// <param name="openSettingsAction">「設定を開く」ボタン押下時のコールバック（省略可）。</param>
    /// <returns>通知が必要な場合は <see cref="AlertNotification"/>、問題がない場合は <see langword="null"/>。</returns>
    public static AlertNotification? BuildStartupHotkeyWarning(
        HotkeyRegistrationSummary? summary,
        Action? openSettingsAction = null)
    {
        if (summary is null || !summary.HasIssues)
        {
            return null;
        }

        IReadOnlyList<string> items = CollectHotkeyIssueLabels(summary);
        if (items.Count == 0)
        {
            return null;
        }

        string itemsSummary = items.Count <= MaxStartupFailureItemsInToast
            ? string.Join("、", items)
            : $"{string.Join("、", items.Take(MaxStartupFailureItemsInToast))} ほか{items.Count - MaxStartupFailureItemsInToast}件";

        return new AlertNotification(
            AlertSeverity.Warning,
            "一部のショートカットキーを登録できませんでした",
            $"他アプリとの競合等により使用できません: {itemsSummary}",
            openSettingsAction is not null ? "設定を開く" : null,
            openSettingsAction);
    }

    /// <summary>
    /// 設定保存時の警告ダイアログ向けに、登録に失敗したホットキー一覧メッセージを構築します。
    /// </summary>
    /// <param name="summary">ホットキー一括登録の結果サマリ。</param>
    /// <returns>警告メッセージ。問題がない場合は <see langword="null"/>。</returns>
    public static string? BuildSettingsHotkeyWarningMessage(HotkeyRegistrationSummary? summary)
    {
        if (summary is null || !summary.HasIssues)
        {
            return null;
        }

        IReadOnlyList<string> items = CollectHotkeyIssueLabels(summary);
        if (items.Count == 0)
        {
            return null;
        }

        var lines = new List<string>(items.Count + 1)
        {
            "設定は保存されましたが、一部のショートカットキーを登録できませんでした（他アプリと競合している可能性があります）。"
        };

        foreach (string item in items)
        {
            lines.Add($"・{item}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// キャプチャまたは画像保存の例外情報から、ユーザー向けのエラー通知を構築します。
    /// </summary>
    /// <param name="mode">失敗したキャプチャモード。</param>
    /// <param name="exception">発生した例外。</param>
    /// <param name="openSaveSettingsAction">保存設定を開くためのコールバック（保存系エラー時に使用、省略可）。</param>
    /// <returns>構築されたエラー通知。</returns>
    public static AlertNotification BuildCaptureFailureAlert(
        CaptureMode mode,
        Exception exception,
        Action? openSaveSettingsAction = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        string? actionLabel = openSaveSettingsAction is not null ? "設定を開く" : null;

        if (exception is UnauthorizedAccessException)
        {
            return new AlertNotification(
                AlertSeverity.Error,
                "キャプチャの保存に失敗しました",
                "保存先フォルダへの書き込み権限がありません。設定から保存先を確認してください。",
                actionLabel,
                openSaveSettingsAction);
        }

        if (exception is DirectoryNotFoundException)
        {
            return new AlertNotification(
                AlertSeverity.Error,
                "キャプチャの保存に失敗しました",
                "保存先フォルダが見つかりません。設定から保存先を確認してください。",
                actionLabel,
                openSaveSettingsAction);
        }

        if (exception is PathTooLongException)
        {
            return new AlertNotification(
                AlertSeverity.Error,
                "キャプチャの保存に失敗しました",
                "保存先パスまたはファイル名が長すぎます。保存先や命名テンプレートを確認してください。",
                actionLabel,
                openSaveSettingsAction);
        }

        if (exception is IOException ioEx)
        {
            if (IsDiskFull(ioEx))
            {
                return new AlertNotification(
                    AlertSeverity.Error,
                    "キャプチャの保存に失敗しました",
                    "ディスクの空き容量が不足しているため画像を保存できませんでした。",
                    actionLabel,
                    openSaveSettingsAction);
            }

            string ioDetail = SanitizeMessage(ioEx.Message);
            string ioMessage = string.IsNullOrEmpty(ioDetail)
                ? "ファイルの保存中に I/O エラーが発生しました。"
                : $"ファイルの保存中にエラーが発生しました: {ioDetail}";

            return new AlertNotification(
                AlertSeverity.Error,
                "キャプチャの保存に失敗しました",
                ioMessage,
                actionLabel,
                openSaveSettingsAction);
        }

        if (exception is ArgumentException or NotSupportedException)
        {
            return new AlertNotification(
                AlertSeverity.Error,
                "キャプチャの保存に失敗しました",
                "保存先パスまたは設定内容が正しくありません。設定を確認してください。",
                actionLabel,
                openSaveSettingsAction);
        }

        string modeName = SettingsValidator.GetCaptureModeDisplayName(mode);
        string detail = SanitizeMessage(exception.Message);
        string message = string.IsNullOrEmpty(detail)
            ? "撮影処理中に予期しないエラーが発生しました。"
            : $"撮影処理中にエラーが発生しました: {detail}";

        return new AlertNotification(
            AlertSeverity.Error,
            $"{modeName}の撮影に失敗しました",
            message);
    }

    private static IReadOnlyList<string> CollectHotkeyIssueLabels(HotkeyRegistrationSummary summary)
    {
        if (summary.Failures.Count > 0)
        {
            return summary.Failures
                .Select(static f => $"{SettingsValidator.GetCaptureModeDisplayName(f.Mode)} ({f.RawExpression})")
                .ToList();
        }

        return summary.Conflicts
            .Select(static c => $"{SettingsValidator.GetCaptureModeDisplayName(c.SecondMode)} ({c.Gesture})")
            .ToList();
    }

    private static bool IsDiskFull(IOException exception)
    {
        return exception.HResult == ErrorDiskFullHResult
            || exception.HResult == ErrorHandleDiskFullHResult;
    }

    private static string SanitizeMessage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string singleLine = raw
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();

        if (singleLine.Length <= MaxDetailLength)
        {
            return singleLine;
        }

        return $"{singleLine[..(MaxDetailLength - 1)]}…";
    }
}
