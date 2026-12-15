using System.IO;
using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// 設定画面で編集された入力値を検証するための入力パラメータを表します。
/// </summary>
/// <param name="SaveDirectory">保存先フォルダ入力値。</param>
/// <param name="JpegQuality">JPEG 保存品質（1〜100）。</param>
/// <param name="FileNameTemplate">保存ファイル名テンプレート。</param>
/// <param name="DelaySeconds">遅延キャプチャ待機秒数。</param>
/// <param name="LimitHistoryCount">最大保存件数を制限するかどうか。</param>
/// <param name="MaxHistoryCountText">最大保存件数の入力文字列。</param>
/// <param name="LimitHistoryDays">最大保存日数を制限するかどうか。</param>
/// <param name="MaxHistoryDaysText">最大保存日数の入力文字列。</param>
/// <param name="Hotkeys">編集されたホットキー設定。</param>
public sealed record SettingsValidationInput(
    string? SaveDirectory,
    int JpegQuality,
    string? FileNameTemplate,
    int DelaySeconds,
    bool LimitHistoryCount,
    string? MaxHistoryCountText,
    bool LimitHistoryDays,
    string? MaxHistoryDaysText,
    HotkeySettings Hotkeys);

/// <summary>
/// 設定バリデーションの検証結果を表します。
/// </summary>
/// <param name="IsValid">すべての項目が有効である場合は <see langword="true"/>。</param>
/// <param name="Errors">検出されたエラーメッセージ一覧。</param>
/// <param name="ParsedMaxHistoryCount">パース済みの最大保存件数（無制限時は <see langword="null"/>）。</param>
/// <param name="ParsedMaxHistoryDays">パース済みの最大保存日数（無制限時は <see langword="null"/>）。</param>
public sealed record SettingsValidationResult(
    bool IsValid,
    IReadOnlyList<string> Errors,
    int? ParsedMaxHistoryCount,
    int? ParsedMaxHistoryDays);

/// <summary>
/// 設定画面から送信された各種設定値の妥当性・範囲・ホットキー重複を検証する純粋ロジッククラスです。
/// </summary>
public static class SettingsValidator
{
    /// <summary>
    /// 最大保存件数として指定可能な上限値。
    /// </summary>
    public const int MaxAllowedHistoryCount = 100000;

    /// <summary>
    /// 最大保存日数として指定可能な上限値。
    /// </summary>
    public const int MaxAllowedHistoryDays = 3650;

    private static readonly char[] ExtraInvalidPathChars = ['*', '?', '<', '>', '|', '"'];

    /// <summary>
    /// 入力設定値全体を検証し、エラー一覧およびパース済み保持上限値を返します。
    /// </summary>
    /// <param name="input">検証対象の入力パラメータ。</param>
    /// <returns>検証結果。</returns>
    public static SettingsValidationResult Validate(SettingsValidationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<string>();
        ValidateSaveDirectory(input.SaveDirectory, errors);
        ValidateImageAndNaming(input.JpegQuality, input.FileNameTemplate, input.DelaySeconds, errors);

        int? parsedCount = ValidateHistoryLimit(
            input.LimitHistoryCount,
            input.MaxHistoryCountText,
            MaxAllowedHistoryCount,
            "最大保存件数",
            errors);
        int? parsedDays = ValidateHistoryLimit(
            input.LimitHistoryDays,
            input.MaxHistoryDaysText,
            MaxAllowedHistoryDays,
            "最大保存日数",
            errors);

        ValidateHotkeys(input.Hotkeys, errors);

        return new SettingsValidationResult(errors.Count == 0, errors, parsedCount, parsedDays);
    }

    /// <summary>
    /// キャプチャモードに対応する日本語表示名を返します。
    /// </summary>
    /// <param name="mode">キャプチャモード。</param>
    /// <returns>UI およびエラーメッセージ用の日本語名称。</returns>
    public static string GetCaptureModeDisplayName(CaptureMode mode)
    {
        return mode switch
        {
            CaptureMode.Region => "領域指定",
            CaptureMode.ActiveWindow => "アクティブウィンドウ",
            CaptureMode.FullScreen => "全画面",
            CaptureMode.LastRegion => "前回と同じ領域",
            CaptureMode.DelayedCapture => "遅延キャプチャ",
            CaptureMode.OpenWorkspace => "ワークスペース開閉",
            _ => mode.ToString()
        };
    }

    private static void ValidateSaveDirectory(string? saveDirectory, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            errors.Add("保存先フォルダを入力してください。");
            return;
        }

        string trimmed = saveDirectory.Trim();
        if (HasInvalidPathCharacters(trimmed))
        {
            errors.Add("保存先フォルダに使用できない文字が含まれています。");
            return;
        }

        try
        {
            _ = Path.GetFullPath(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            errors.Add("保存先フォルダのパス形式が正しくありません。");
        }
    }

    private static bool HasInvalidPathCharacters(string path)
    {
        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.IndexOfAny(ExtraInvalidPathChars) >= 0)
        {
            return true;
        }

        // ドライブ指定（例: C:\...）以外の位置にあるコロンは不正パスとみなす
        int colonIndex = path.IndexOf(':');
        while (colonIndex >= 0)
        {
            bool isDriveColon = colonIndex == 1 && char.IsLetter(path[0]);
            if (!isDriveColon)
            {
                return true;
            }

            colonIndex = path.IndexOf(':', colonIndex + 1);
        }

        return false;
    }

    private static void ValidateImageAndNaming(
        int jpegQuality,
        string? template,
        int delaySeconds,
        List<string> errors)
    {
        if (jpegQuality < AppSettings.MinJpegQuality || jpegQuality > AppSettings.MaxJpegQuality)
        {
            errors.Add($"JPEG 品質は {AppSettings.MinJpegQuality} 〜 {AppSettings.MaxJpegQuality} の範囲で指定してください。");
        }

        if (string.IsNullOrWhiteSpace(template))
        {
            errors.Add("ファイル名テンプレートを入力してください。");
        }

        if (delaySeconds is not (3 or 5 or 10))
        {
            errors.Add("遅延キャプチャの待機秒数は 3秒・5秒・10秒 のいずれかを選択してください。");
        }
    }

    private static int? ValidateHistoryLimit(
        bool enabled,
        string? rawText,
        int maxAllowed,
        string label,
        List<string> errors)
    {
        if (!enabled)
        {
            return null;
        }

        if (!int.TryParse(rawText?.Trim(), out int parsed) || parsed < 1 || parsed > maxAllowed)
        {
            errors.Add($"{label}は 1 〜 {maxAllowed} の整数で入力してください。");
            return null;
        }

        return parsed;
    }

    private static void ValidateHotkeys(HotkeySettings? hotkeys, List<string> errors)
    {
        if (hotkeys is null)
        {
            errors.Add("ショートカットキー設定が指定されていません。");
            return;
        }

        _ = HotkeyConflictDetector.BuildBindings(
            hotkeys,
            out IReadOnlyList<HotkeyRegistrationFailure> failures,
            out IReadOnlyList<HotkeyConflict> conflicts);

        foreach (HotkeyRegistrationFailure failure in failures)
        {
            if (failure.Reason == HotkeyFailureReason.InvalidFormat)
            {
                string modeName = GetCaptureModeDisplayName(failure.Mode);
                errors.Add($"「{modeName}」のショートカットキー形式（{failure.RawExpression}）が正しくありません。");
            }
        }

        foreach (HotkeyConflict conflict in conflicts)
        {
            string first = GetCaptureModeDisplayName(conflict.FirstMode);
            string second = GetCaptureModeDisplayName(conflict.SecondMode);
            errors.Add($"ショートカットキー「{conflict.Gesture}」が「{first}」と「{second}」で重複しています。");
        }
    }
}
