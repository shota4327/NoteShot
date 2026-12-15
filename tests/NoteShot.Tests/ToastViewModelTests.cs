using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="ToastViewModel"/> の表示状態構築および各種アクションコマンドに関する単体テストです。
/// </summary>
public sealed class ToastViewModelTests
{
    /// <summary>
    /// 通常キャプチャ時に保存済みタイトル・サイズ・コピー済み表記と既定自動クローズ時間が設定されることを検証します。
    /// </summary>
    [Fact]
    public void Constructor_NormalCapture_ConfiguresNormalToastState()
    {
        var result = CreateCaptureResult(
            savedPath: @"C:\Captures\20261211_120000_Editor.png",
            copiedImage: true);
        var viewModel = new ToastViewModel(result, new FakeClipboardService(), new FakeExternalLauncherService());

        Assert.Equal("キャプチャを保存しました", viewModel.Title);
        Assert.Contains("800 × 600 px", viewModel.Subtitle);
        Assert.Contains("20261211_120000_Editor.png", viewModel.Subtitle);
        Assert.Contains("コピー済み", viewModel.Subtitle);
        Assert.False(viewModel.IsAlert);
        Assert.True(viewModel.HasThumbnail);
        Assert.True(viewModel.HasSubtitle);
        Assert.False(viewModel.HasQrCode);
        Assert.False(viewModel.CanOpenUrl);
        Assert.False(viewModel.CanCopyImage);
        Assert.True(viewModel.CanOpenFile);
        Assert.True(viewModel.HasActionButtons);
        Assert.Equal(TimeSpan.FromSeconds(ToastViewModel.DefaultAutoCloseSeconds), viewModel.AutoCloseDuration);
    }

    /// <summary>
    /// URL を含む QR コード検出・コピー成功時に専用タイトル・URL 起動可否・延長クローズ時間が設定されることを検証します。
    /// </summary>
    [Fact]
    public void Constructor_QrUrlCopied_ConfiguresQrUrlState()
    {
        var qr = new QrCodeResult("https://example.com/qr", IsUrl: true, new Uri("https://example.com/qr"));
        var result = CreateCaptureResult(qrCode: qr, qrCopied: true);
        var viewModel = new ToastViewModel(result, new FakeClipboardService(), new FakeExternalLauncherService());

        Assert.Equal("QRコードを読み取り・コピーしました", viewModel.Title);
        Assert.True(viewModel.HasQrCode);
        Assert.Equal("https://example.com/qr", viewModel.QrCodeText);
        Assert.Equal("https://example.com/qr", viewModel.QrCodePreviewText);
        Assert.True(viewModel.CanOpenUrl);
        Assert.True(viewModel.CanCopyImage);
        Assert.Equal(TimeSpan.FromSeconds(ToastViewModel.QrAutoCloseSeconds), viewModel.AutoCloseDuration);
    }

    /// <summary>
    /// 非 URL の長文 QR コードでコピー失敗した場合のタイトル・省略プレビュー・URL ボタン非表示を検証します。
    /// </summary>
    [Fact]
    public void Constructor_LongNonUrlQrNotCopied_TruncatesPreviewAndDisablesUrlButton()
    {
        string longText = new string('A', ToastViewModel.MaxQrPreviewLength + 25);
        var qr = new QrCodeResult(longText, IsUrl: false, Url: null);
        var result = CreateCaptureResult(qrCode: qr, qrCopied: false);
        var viewModel = new ToastViewModel(result, new FakeClipboardService(), new FakeExternalLauncherService());

        Assert.Equal("QRコードを読み取りました", viewModel.Title);
        Assert.False(viewModel.CanOpenUrl);
        Assert.Equal(ToastViewModel.MaxQrPreviewLength, viewModel.QrCodePreviewText.Length);
        Assert.EndsWith("…", viewModel.QrCodePreviewText);
    }

    /// <summary>
    /// 「ブラウザで開く」コマンドが URL 起動成功時に外部ランチャーを呼び出し、クローズ要求を発火することを検証します。
    /// </summary>
    [Fact]
    public void OpenUrlCommand_WhenLaunchSucceeds_OpensUrlAndRequestsClose()
    {
        var targetUri = new Uri("https://example.com/docs");
        var qr = new QrCodeResult(targetUri.AbsoluteUri, IsUrl: true, targetUri);
        var launcher = new FakeExternalLauncherService { OpenUrlResult = true };
        var viewModel = new ToastViewModel(CreateCaptureResult(qrCode: qr, qrCopied: true), new FakeClipboardService(), launcher);

        bool closed = false;
        viewModel.CloseRequested += (_, _) => closed = true;

        viewModel.OpenUrlCommand.Execute(null);

        Assert.Equal(targetUri, launcher.LastOpenedUrl);
        Assert.True(closed);
    }

    /// <summary>
    /// 「画像をコピー」コマンド実行時にクリップボードへ画像コピーを試行し、結果フィードバックを更新することを検証します。
    /// </summary>
    [Fact]
    public void CopyImageCommand_CopiesImageAndUpdatesFeedback()
    {
        var qr = new QrCodeResult("text", IsUrl: false, null);
        var clipboard = new FakeClipboardService { ReturnImageSuccess = true };
        var viewModel = new ToastViewModel(CreateCaptureResult(qrCode: qr, qrCopied: true), clipboard, new FakeExternalLauncherService());

        viewModel.CopyImageCommand.Execute(null);

        Assert.Equal(1, clipboard.SetImageCallCount);
        Assert.True(viewModel.HasStatusFeedback);
        Assert.Contains("コピー", viewModel.StatusFeedback);
    }

    /// <summary>
    /// 「開く」および「閉じる」コマンドが期待通りに外部ファイル起動とクローズ要求を行うことを検証します。
    /// </summary>
    [Fact]
    public void OpenFileAndCloseCommands_TriggerExpectedActions()
    {
        var launcher = new FakeExternalLauncherService { OpenFileResult = true };
        var result = CreateCaptureResult(savedPath: @"C:\Captures\shot.png");
        var viewModel = new ToastViewModel(result, new FakeClipboardService(), launcher);

        int closeCount = 0;
        viewModel.CloseRequested += (_, _) => closeCount++;

        viewModel.OpenFileCommand.Execute(null);
        viewModel.CloseCommand.Execute(null);

        Assert.Equal(@"C:\Captures\shot.png", launcher.LastOpenedFile);
        Assert.Equal(2, closeCount);
    }

    /// <summary>
    /// 警告アラート通知用コンストラクタが重要度・本文・アクション状態・既定自動クローズ時間を設定することを検証します。
    /// </summary>
    [Fact]
    public void Constructor_WarningAlertWithAction_ConfiguresAlertStateAndActionCommand()
    {
        int actionInvoked = 0;
        var alert = new AlertNotification(
            AlertSeverity.Warning,
            "一部のホットキーを登録できませんでした",
            "他アプリとの競合等により使用できません: 領域指定 (PrintScreen)",
            "設定を開く",
            () => actionInvoked++);
        var viewModel = new ToastViewModel(alert);

        int closeCount = 0;
        viewModel.CloseRequested += (_, _) => closeCount++;

        Assert.True(viewModel.IsAlert);
        Assert.True(viewModel.IsWarning);
        Assert.False(viewModel.IsError);
        Assert.False(viewModel.HasThumbnail);
        Assert.Null(viewModel.Thumbnail);
        Assert.False(viewModel.HasSubtitle);
        Assert.True(viewModel.HasAlertMessage);
        Assert.Equal(alert.Title, viewModel.Title);
        Assert.Equal(alert.Message, viewModel.AlertMessage);
        Assert.Equal("設定を開く", viewModel.ActionLabel);
        Assert.True(viewModel.CanExecuteCustomAction);
        Assert.True(viewModel.HasActionButtons);
        Assert.Equal(TimeSpan.FromSeconds(ToastViewModel.AlertAutoCloseSeconds), viewModel.AutoCloseDuration);

        viewModel.CustomActionCommand.Execute(null);

        Assert.Equal(1, actionInvoked);
        Assert.Equal(1, closeCount);
    }

    /// <summary>
    /// アクションなしのエラーアラート通知およびカスタム自動クローズ秒数が正しく反映されることを検証します。
    /// </summary>
    [Fact]
    public void Constructor_ErrorAlertWithoutAction_ConfiguresErrorStateAndCustomDuration()
    {
        var alert = new AlertNotification(
            AlertSeverity.Error,
            "全画面の撮影に失敗しました",
            "撮影処理中にエラーが発生しました",
            AutoCloseSeconds: 12);
        var viewModel = new ToastViewModel(alert);

        Assert.True(viewModel.IsAlert);
        Assert.False(viewModel.IsWarning);
        Assert.True(viewModel.IsError);
        Assert.False(viewModel.CanExecuteCustomAction);
        Assert.False(viewModel.HasActionButtons);
        Assert.Equal(TimeSpan.FromSeconds(12), viewModel.AutoCloseDuration);
    }

    private static CaptureResult CreateCaptureResult(
        string? savedPath = @"C:\Captures\sample.png",
        bool copiedImage = false,
        QrCodeResult? qrCode = null,
        bool qrCopied = false)
    {
        byte[] pixels = [255, 255, 255, 255];
        BitmapSource image = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 4);
        image.Freeze();

        return new CaptureResult(
            image,
            new PixelRect(0, 0, 800, 600),
            CaptureMode.Region,
            "Sample",
            new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.FromHours(9)),
            savedPath,
            copiedImage,
            qrCode,
            qrCopied);
    }

    private sealed class FakeClipboardService : IClipboardService
    {
        public bool ReturnImageSuccess { get; init; } = true;
        public int SetImageCallCount { get; private set; }

        public bool TrySetImage(BitmapSource image)
        {
            SetImageCallCount++;
            return ReturnImageSuccess;
        }

        public bool TrySetText(string text) => true;

        public bool TrySetImageFile(string filePath) => ReturnImageSuccess;
    }

    private sealed class FakeExternalLauncherService : IExternalLauncherService
    {
        public bool OpenUrlResult { get; init; } = true;
        public bool OpenFileResult { get; init; } = true;
        public Uri? LastOpenedUrl { get; private set; }
        public string? LastOpenedFile { get; private set; }

        public bool TryOpenUrl(Uri url)
        {
            LastOpenedUrl = url;
            return OpenUrlResult;
        }

        public bool TryOpenFile(string filePath)
        {
            LastOpenedFile = filePath;
            return OpenFileResult;
        }

        public bool TryOpenDirectory(string directoryPath) => true;

        public bool TryRevealInExplorer(string filePath) => true;
    }
}
