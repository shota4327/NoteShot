using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="HotkeyConflictDetector"/> の単体テストです。
/// </summary>
public sealed class HotkeyConflictDetectorTests
{
    /// <summary>
    /// 既定のショートカットキー設定では領域指定とアクティブウィンドウのみ有効となり、競合や構文エラーがないことを検証します。
    /// </summary>
    [Fact]
    public void BuildBindings_DefaultSettings_HasNoFailuresOrConflicts()
    {
        HotkeySettings settings = HotkeySettings.CreateDefault();

        IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings =
            HotkeyConflictDetector.BuildBindings(
                settings,
                out IReadOnlyList<HotkeyRegistrationFailure> failures,
                out IReadOnlyList<HotkeyConflict> conflicts);

        Assert.Equal(2, bindings.Count);
        Assert.True(bindings.ContainsKey(CaptureMode.Region));
        Assert.True(bindings.ContainsKey(CaptureMode.ActiveWindow));
        Assert.False(bindings.ContainsKey(CaptureMode.FullScreen));
        Assert.False(bindings.ContainsKey(CaptureMode.LastRegion));
        Assert.False(bindings.ContainsKey(CaptureMode.DelayedCapture));
        Assert.False(bindings.ContainsKey(CaptureMode.OpenWorkspace));
        Assert.Empty(failures);
        Assert.Empty(conflicts);
        Assert.Empty(HotkeyConflictDetector.DetectConflicts(bindings));
    }

    /// <summary>
    /// 完全一致および表記ゆれ（エイリアス・修飾キー順違い）による重複を競合として検出することを検証します。
    /// </summary>
    [Fact]
    public void BuildBindings_WithAliasDuplicate_DetectsConflictAndPreservesHigherPriorityMode()
    {
        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "Ctrl+Shift+PrintScreen",
            ActiveWindowEnabled = true,
            ActiveWindow = "Alt+PrintScreen",
            FullScreenEnabled = true,
            FullScreen = "Shift+Control+PrtSc",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+Alt+L",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Alt+L",
            OpenWorkspaceEnabled = true
        };

        IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings =
            HotkeyConflictDetector.BuildBindings(
                settings,
                out IReadOnlyList<HotkeyRegistrationFailure> failures,
                out IReadOnlyList<HotkeyConflict> conflicts);

        Assert.Equal(4, bindings.Count);
        Assert.True(bindings.ContainsKey(CaptureMode.Region));
        Assert.True(bindings.ContainsKey(CaptureMode.ActiveWindow));
        Assert.True(bindings.ContainsKey(CaptureMode.LastRegion));
        Assert.True(bindings.ContainsKey(CaptureMode.OpenWorkspace));
        Assert.False(bindings.ContainsKey(CaptureMode.FullScreen));
        Assert.False(bindings.ContainsKey(CaptureMode.DelayedCapture));

        Assert.Equal(2, conflicts.Count);
        Assert.Contains(conflicts, c => c.FirstMode == CaptureMode.Region && c.SecondMode == CaptureMode.FullScreen);
        Assert.Contains(conflicts, c => c.FirstMode == CaptureMode.LastRegion && c.SecondMode == CaptureMode.DelayedCapture);

        Assert.Equal(2, failures.Count);
        Assert.All(failures, f => Assert.Equal(HotkeyFailureReason.DuplicateGesture, f.Reason));
    }

    /// <summary>
    /// 不正構文と重複設定が混在した場合に、それぞれ正しい失敗理由で分類されることを検証します。
    /// </summary>
    [Fact]
    public void BuildBindings_WithInvalidAndDuplicateExpressions_ReportsDistinctReasons()
    {
        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "Invalid++Key",
            ActiveWindowEnabled = true,
            ActiveWindow = "Alt+PrintScreen",
            FullScreenEnabled = true,
            FullScreen = "Alt+PrtSc",
            LastRegionEnabled = true,
            LastRegion = "Ctrl+PrintScreen",
            DelayedCaptureEnabled = true,
            DelayedCapture = "Ctrl+Shift",
            OpenWorkspaceEnabled = true
        };

        IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings =
            HotkeyConflictDetector.BuildBindings(
                settings,
                out IReadOnlyList<HotkeyRegistrationFailure> failures,
                out IReadOnlyList<HotkeyConflict> conflicts);

        Assert.Equal(3, bindings.Count);
        Assert.Single(conflicts);
        Assert.Equal(3, failures.Count);
        Assert.Contains(failures, f => f.Mode == CaptureMode.Region && f.Reason == HotkeyFailureReason.InvalidFormat);
        Assert.Contains(failures, f => f.Mode == CaptureMode.FullScreen && f.Reason == HotkeyFailureReason.DuplicateGesture);
        Assert.Contains(failures, f => f.Mode == CaptureMode.DelayedCapture && f.Reason == HotkeyFailureReason.InvalidFormat);
    }

    /// <summary>
    /// <see cref="HotkeyConflictDetector.HasConflict"/> が編集対象モード自身を除外しつつ他モードとの重複のみを検出することを検証します。
    /// </summary>
    [Fact]
    public void HasConflict_IgnoresTargetModeAndDetectsOtherModes()
    {
        Assert.True(HotkeyParser.TryParse("PrintScreen", out HotkeyGesture printScreen));
        Assert.True(HotkeyParser.TryParse("Alt+PrintScreen", out HotkeyGesture altPrintScreen));
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F", out HotkeyGesture custom));

        var current = new Dictionary<CaptureMode, HotkeyGesture>
        {
            [CaptureMode.Region] = printScreen,
            [CaptureMode.ActiveWindow] = altPrintScreen
        };

        Assert.False(HotkeyConflictDetector.HasConflict(current, CaptureMode.Region, printScreen, out _));
        Assert.False(HotkeyConflictDetector.HasConflict(current, CaptureMode.FullScreen, custom, out _));

        bool hasConflict = HotkeyConflictDetector.HasConflict(
            current,
            CaptureMode.FullScreen,
            altPrintScreen,
            out CaptureMode conflictingMode);

        Assert.True(hasConflict);
        Assert.Equal(CaptureMode.ActiveWindow, conflictingMode);
    }

    /// <summary>
    /// 無効化されたモードに重複や不正書式が含まれていても、登録対象・失敗・競合から除外されることを検証します。
    /// </summary>
    [Fact]
    public void BuildBindings_DisabledModes_AreExcludedFromBindingsConflictsAndFailures()
    {
        var settings = new HotkeySettings
        {
            RegionEnabled = true,
            Region = "PrintScreen",
            ActiveWindowEnabled = false,
            ActiveWindow = "PrintScreen",
            FullScreenEnabled = false,
            FullScreen = "Invalid++Key",
            LastRegionEnabled = false,
            LastRegion = "PrintScreen",
            DelayedCaptureEnabled = false,
            DelayedCapture = "BadKey",
            OpenWorkspaceEnabled = false,
            OpenWorkspace = "PrintScreen"
        };

        IReadOnlyDictionary<CaptureMode, HotkeyGesture> bindings =
            HotkeyConflictDetector.BuildBindings(
                settings,
                out IReadOnlyList<HotkeyRegistrationFailure> failures,
                out IReadOnlyList<HotkeyConflict> conflicts);

        Assert.Single(bindings);
        Assert.True(bindings.ContainsKey(CaptureMode.Region));
        Assert.Empty(failures);
        Assert.Empty(conflicts);
    }
}
