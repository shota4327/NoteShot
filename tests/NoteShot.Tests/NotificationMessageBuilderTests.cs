using System.ComponentModel;
using System.IO;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="NotificationMessageBuilder"/> の警告・エラー通知メッセージ構築に関する単体テストです。
/// </summary>
public sealed class NotificationMessageBuilderTests
{
    /// <summary>
    /// 起動時サマリが null または問題なしの場合に null を返すことを検証します。
    /// </summary>
    [Fact]
    public void BuildStartupHotkeyWarning_WhenNullOrNoIssues_ReturnsNull()
    {
        Assert.Null(NotificationMessageBuilder.BuildStartupHotkeyWarning(null));

        var cleanSummary = new HotkeyRegistrationSummary(6, [], [], true);
        Assert.Null(NotificationMessageBuilder.BuildStartupHotkeyWarning(cleanSummary));
    }

    /// <summary>
    /// 単一のホットキー登録失敗時に警告通知とアクションボタンが構築されることを検証します。
    /// </summary>
    [Fact]
    public void BuildStartupHotkeyWarning_SingleFailure_BuildsWarningWithOptionalAction()
    {
        var summary = new HotkeyRegistrationSummary(
            5,
            [new HotkeyRegistrationFailure(CaptureMode.Region, "PrintScreen", HotkeyFailureReason.RegistrationFailed, 1409)],
            [],
            false);

        int actionCount = 0;
        AlertNotification? withAction = NotificationMessageBuilder.BuildStartupHotkeyWarning(
            summary,
            () => actionCount++);

        Assert.NotNull(withAction);
        Assert.Equal(AlertSeverity.Warning, withAction.Severity);
        Assert.Equal("一部のショートカットキーを登録できませんでした", withAction.Title);
        Assert.Contains("領域指定 (PrintScreen)", withAction.Message);
        Assert.Equal("設定を開く", withAction.ActionLabel);
        Assert.NotNull(withAction.ActionCallback);

        withAction.ActionCallback();
        Assert.Equal(1, actionCount);

        AlertNotification? withoutAction = NotificationMessageBuilder.BuildStartupHotkeyWarning(summary);
        Assert.NotNull(withoutAction);
        Assert.Null(withoutAction.ActionLabel);
        Assert.Null(withoutAction.ActionCallback);
    }

    /// <summary>
    /// 4 件以上の失敗がある場合に先頭 3 件と「ほかN件」で簡潔に省略されることを検証します。
    /// </summary>
    [Fact]
    public void BuildStartupHotkeyWarning_MoreThanThreeFailures_TruncatesSummary()
    {
        var summary = new HotkeyRegistrationSummary(
            2,
            [
                new HotkeyRegistrationFailure(CaptureMode.Region, "PrintScreen", HotkeyFailureReason.RegistrationFailed),
                new HotkeyRegistrationFailure(CaptureMode.ActiveWindow, "Alt+PrintScreen", HotkeyFailureReason.RegistrationFailed),
                new HotkeyRegistrationFailure(CaptureMode.FullScreen, "Shift+PrintScreen", HotkeyFailureReason.RegistrationFailed),
                new HotkeyRegistrationFailure(CaptureMode.LastRegion, "Ctrl+PrintScreen", HotkeyFailureReason.HookInstallationFailed)
            ],
            [],
            false);

        AlertNotification? alert = NotificationMessageBuilder.BuildStartupHotkeyWarning(summary);

        Assert.NotNull(alert);
        Assert.Contains("領域指定 (PrintScreen)", alert.Message);
        Assert.Contains("アクティブウィンドウ (Alt+PrintScreen)", alert.Message);
        Assert.Contains("全画面 (Shift+PrintScreen)", alert.Message);
        Assert.DoesNotContain("Ctrl+PrintScreen", alert.Message);
        Assert.Contains("ほか1件", alert.Message);
    }

    /// <summary>
    /// Failures が空で Conflicts のみ存在する場合でも競合モード表記へフォールバックすることを検証します。
    /// </summary>
    [Fact]
    public void BuildStartupHotkeyWarning_ConflictsOnly_FallsBackToConflicts()
    {
        var summary = new HotkeyRegistrationSummary(
            5,
            [],
            [new HotkeyConflict(CaptureMode.Region, CaptureMode.FullScreen, new HotkeyGesture(HotkeyModifiers.Control, 0x41))],
            false);

        AlertNotification? alert = NotificationMessageBuilder.BuildStartupHotkeyWarning(summary);

        Assert.NotNull(alert);
        Assert.Contains("全画面", alert.Message);
    }

    /// <summary>
    /// 設定画面保存時の警告メッセージ構築が問題なし時に null、失敗時に箇条書き文言を返すことを検証します。
    /// </summary>
    [Fact]
    public void BuildSettingsHotkeyWarningMessage_FormatsExpectedLines()
    {
        Assert.Null(NotificationMessageBuilder.BuildSettingsHotkeyWarningMessage(null));
        Assert.Null(NotificationMessageBuilder.BuildSettingsHotkeyWarningMessage(
            new HotkeyRegistrationSummary(6, [], [], true)));

        var summary = new HotkeyRegistrationSummary(
            5,
            [new HotkeyRegistrationFailure(CaptureMode.OpenWorkspace, "Ctrl+Alt+H", HotkeyFailureReason.RegistrationFailed)],
            [],
            false);

        string? message = NotificationMessageBuilder.BuildSettingsHotkeyWarningMessage(summary);

        Assert.NotNull(message);
        Assert.Contains("設定は保存されましたが", message);
        Assert.Contains("ショートカットキー", message);
        Assert.Contains("・ワークスペース開閉 (Ctrl+Alt+H)", message);
    }

    /// <summary>
    /// 保存系例外の種類に応じて分かりやすいエラーメッセージと設定ボタンが付与されることを検証します。
    /// </summary>
    [Theory]
    [InlineData("unauthorized", "書き込み権限")]
    [InlineData("notfound", "見つかりません")]
    [InlineData("toolong", "長すぎます")]
    [InlineData("diskfull70", "空き容量が不足")]
    [InlineData("diskfull27", "空き容量が不足")]
    [InlineData("io", "I/O エラー")]
    [InlineData("arg", "正しくありません")]
    [InlineData("notsupported", "正しくありません")]
    public void BuildCaptureFailureAlert_SaveExceptions_ReturnExpectedMessagesAndSettingsAction(
        string kind,
        string expectedFragment)
    {
        Exception ex = kind switch
        {
            "unauthorized" => new UnauthorizedAccessException("Access denied"),
            "notfound" => new DirectoryNotFoundException("Missing dir"),
            "toolong" => new PathTooLongException("Path too long"),
            "diskfull70" => new IOException("Disk full", unchecked((int)0x80070070)),
            "diskfull27" => new IOException("Disk full", unchecked((int)0x80070027)),
            "io" => new IOException(string.Empty),
            "arg" => new ArgumentException("Invalid path"),
            "notsupported" => new NotSupportedException("Unsupported path"),
            _ => throw new InvalidOperationException()
        };

        int invoked = 0;
        AlertNotification alert = NotificationMessageBuilder.BuildCaptureFailureAlert(
            CaptureMode.Region,
            ex,
            () => invoked++);

        Assert.Equal(AlertSeverity.Error, alert.Severity);
        Assert.Equal("キャプチャの保存に失敗しました", alert.Title);
        Assert.Contains(expectedFragment, alert.Message);
        Assert.Equal("設定を開く", alert.ActionLabel);
        Assert.NotNull(alert.ActionCallback);
        alert.ActionCallback();
        Assert.Equal(1, invoked);
    }

    /// <summary>
    /// 一般 IOException や撮影時例外で改行除去・長文省略が行われ、撮影系エラー時は保存設定ボタンが付かないことを検証します。
    /// </summary>
    [Fact]
    public void BuildCaptureFailureAlert_SanitizesAndTruncatesMessage()
    {
        string longDetail = "Line1\r\nLine2\n" + new string('X', 140);
        var ioAlert = NotificationMessageBuilder.BuildCaptureFailureAlert(
            CaptureMode.FullScreen,
            new IOException(longDetail),
            () => { });

        Assert.DoesNotContain('\r', ioAlert.Message);
        Assert.DoesNotContain('\n', ioAlert.Message);
        Assert.EndsWith("…", ioAlert.Message);
        Assert.Equal("設定を開く", ioAlert.ActionLabel);

        var captureEx = new Win32Exception(5, "BitBlt failed\r\nAccess denied");
        AlertNotification captureAlert = NotificationMessageBuilder.BuildCaptureFailureAlert(
            CaptureMode.ActiveWindow,
            captureEx,
            () => { });

        Assert.Equal(AlertSeverity.Error, captureAlert.Severity);
        Assert.Equal("アクティブウィンドウの撮影に失敗しました", captureAlert.Title);
        Assert.Contains("BitBlt failed Access denied", captureAlert.Message);
        Assert.Null(captureAlert.ActionLabel);
        Assert.Null(captureAlert.ActionCallback);
    }
}
