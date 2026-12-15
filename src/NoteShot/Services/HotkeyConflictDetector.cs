using NoteShot.Models;

namespace NoteShot.Services;

/// <summary>
/// ホットキー設定のパース結果からモード間のキー重複（競合）を検出します。
/// </summary>
public static class HotkeyConflictDetector
{
    /// <summary>
    /// 競合チェックおよび登録優先順位を表すキャプチャモード列挙順です。
    /// </summary>
    private static readonly CaptureMode[] CaptureModeOrder =
    [
        CaptureMode.Region,
        CaptureMode.ActiveWindow,
        CaptureMode.FullScreen,
        CaptureMode.LastRegion,
        CaptureMode.DelayedCapture,
        CaptureMode.OpenWorkspace
    ];

    /// <summary>
    /// <see cref="HotkeySettings"/> から各モードの生ホットキー文字列を抽出します。
    /// </summary>
    /// <param name="settings">ホットキー設定。</param>
    /// <returns>モードごとのホットキー文字列マップ。</returns>
    public static IReadOnlyDictionary<CaptureMode, string> ExtractRawBindings(HotkeySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return new Dictionary<CaptureMode, string>
        {
            [CaptureMode.Region] = settings.Region,
            [CaptureMode.ActiveWindow] = settings.ActiveWindow,
            [CaptureMode.FullScreen] = settings.FullScreen,
            [CaptureMode.LastRegion] = settings.LastRegion,
            [CaptureMode.DelayedCapture] = settings.DelayedCapture,
            [CaptureMode.OpenWorkspace] = settings.OpenWorkspace
        };
    }

    /// <summary>
    /// 登録候補のホットキーマップから同一ジェスチャーの重複をすべて検出します。
    /// </summary>
    /// <param name="bindings">検証対象のモード別ジェスチャーマップ。</param>
    /// <returns>検出された競合一覧。</returns>
    public static IReadOnlyList<HotkeyConflict> DetectConflicts(
        IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);

        var seen = new Dictionary<HotkeyGesture, CaptureMode>();
        var conflicts = new List<HotkeyConflict>();

        foreach (CaptureMode mode in CaptureModeOrder)
        {
            if (!bindings.TryGetValue(mode, out HotkeyGesture gesture))
            {
                continue;
            }

            if (seen.TryGetValue(gesture, out CaptureMode existingMode))
            {
                conflicts.Add(new HotkeyConflict(existingMode, mode, gesture));
            }
            else
            {
                seen[gesture] = mode;
            }
        }

        return conflicts;
    }

    /// <summary>
    /// 指定されたモードに新しいジェスチャーを割り当てた際、他のモードと競合するかを判定します。
    /// </summary>
    /// <param name="existingBindings">現在の割り当て一覧。</param>
    /// <param name="targetMode">変更対象のモード（自分自身は競合対象から除外）。</param>
    /// <param name="candidate">割り当て候補のジェスチャー。</param>
    /// <param name="conflictingMode">競合が発生した場合の相手モード。</param>
    /// <returns>他モードと競合する場合は <see langword="true"/>。</returns>
    public static bool HasConflict(
        IReadOnlyDictionary<CaptureMode, HotkeyGesture> existingBindings,
        CaptureMode targetMode,
        HotkeyGesture candidate,
        out CaptureMode conflictingMode)
    {
        ArgumentNullException.ThrowIfNull(existingBindings);

        foreach (CaptureMode mode in CaptureModeOrder)
        {
            if (mode == targetMode)
            {
                continue;
            }

            if (existingBindings.TryGetValue(mode, out HotkeyGesture existing) && existing == candidate)
            {
                conflictingMode = mode;
                return true;
            }
        }

        conflictingMode = default;
        return false;
    }

    /// <summary>
    /// <see cref="HotkeySettings"/> を解析し、有効なバインド一覧・不正構文・競合一覧を構築します。
    /// 重複時は先行モード（<see cref="CaptureModeOrder"/> 順）を優先採用します。
    /// </summary>
    /// <param name="settings">ホットキー設定。</param>
    /// <param name="failures">構文不正または重複による失敗情報一覧。</param>
    /// <param name="conflicts">検出されたモード間重複一覧。</param>
    /// <returns>登録可能なモード別ジェスチャーマップ。</returns>
    public static IReadOnlyDictionary<CaptureMode, HotkeyGesture> BuildBindings(
        HotkeySettings settings,
        out IReadOnlyList<HotkeyRegistrationFailure> failures,
        out IReadOnlyList<HotkeyConflict> conflicts)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IReadOnlyDictionary<CaptureMode, string> rawBindings = ExtractRawBindings(settings);
        var validBindings = new Dictionary<CaptureMode, HotkeyGesture>();
        var gestureOwners = new Dictionary<HotkeyGesture, CaptureMode>();
        var failureList = new List<HotkeyRegistrationFailure>();
        var conflictList = new List<HotkeyConflict>();

        foreach (CaptureMode mode in CaptureModeOrder)
        {
            if (!settings.IsModeEnabled(mode))
            {
                continue;
            }

            string raw = rawBindings[mode];
            if (!HotkeyParser.TryParse(raw, out HotkeyGesture gesture))
            {
                failureList.Add(new HotkeyRegistrationFailure(mode, raw, HotkeyFailureReason.InvalidFormat));
                continue;
            }

            if (gestureOwners.TryGetValue(gesture, out CaptureMode ownerMode))
            {
                conflictList.Add(new HotkeyConflict(ownerMode, mode, gesture));
                failureList.Add(new HotkeyRegistrationFailure(mode, raw, HotkeyFailureReason.DuplicateGesture));
                continue;
            }

            gestureOwners[gesture] = mode;
            validBindings[mode] = gesture;
        }

        failures = failureList;
        conflicts = conflictList;
        return validBindings;
    }
}
