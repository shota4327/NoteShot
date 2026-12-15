using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="CaptureCoordinator"/> の撮影・保存・クリップボード連携フローに関する単体テストです。
/// </summary>
public sealed class CaptureCoordinatorTests
{
    /// <summary>
    /// 全画面キャプチャ時に設定された対象範囲・自動保存・クリップボードコピーが正しく連携することを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_FullScreen_SavesAndCopiesImageWhenEnabled()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 1920, 1080),
                CaptureMode.FullScreen,
                "FullScreen",
                new DateTimeOffset(2026, 12, 11, 16, 0, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\test.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService);
        var settings = new AppSettings
        {
            FullScreenTarget = FullScreenCaptureTarget.CursorMonitor,
            CopyImageToClipboard = true
        };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.FullScreen, settings);

        Assert.NotNull(result);
        Assert.Equal(FullScreenCaptureTarget.CursorMonitor, captureService.LastFullScreenTarget);
        Assert.Equal(1, saveService.CallCount);
        Assert.Equal(1, clipboardService.CallCount);
        Assert.Equal(@"C:\Captures\test.png", result.SavedFilePath);
        Assert.True(result.CopiedToClipboard);
        Assert.Equal(CaptureSummary.FromResult(result), coordinator.LastCaptureSummary);
    }

    /// <summary>
    /// クリップボード自動コピー設定が OFF の場合、保存のみ実行されクリップボードサービスが呼ばれないことを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_ActiveWindowWithClipboardDisabled_SkipsClipboardCopy()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            ActiveWindowResult = new CaptureResult(
                image,
                new PixelRect(100, 100, 800, 600),
                CaptureMode.ActiveWindow,
                "Editor",
                new DateTimeOffset(2026, 12, 11, 16, 5, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\window.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService);
        var settings = new AppSettings { CopyImageToClipboard = false };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.ActiveWindow, settings);

        Assert.NotNull(result);
        Assert.Equal(1, saveService.CallCount);
        Assert.Equal("Editor", saveService.LastTitle);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.False(result.CopiedToClipboard);
    }

    /// <summary>
    /// 撮影結果が null の場合および未接続モードの場合に保存・クリップボード処理が実行されないことを検証します。
    /// </summary>
    [Theory]
    [InlineData(CaptureMode.ActiveWindow)]
    [InlineData(CaptureMode.Region)]
    [InlineData(CaptureMode.LastRegion)]
    [InlineData(CaptureMode.DelayedCapture)]
    public void ExecuteCapture_WhenCaptureReturnsNullOrUnsupportedMode_ReturnsNullWithoutSideEffects(CaptureMode mode)
    {
        var captureService = new FakeCaptureService { ActiveWindowResult = null };
        var saveService = new FakeSaveService(@"C:\Captures\unused.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var notificationService = new FakeNotificationService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            notificationService: notificationService);

        CaptureResult? result = coordinator.ExecuteCapture(mode, AppSettings.CreateDefault());

        Assert.Null(result);
        Assert.Equal(0, saveService.CallCount);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.Equal(0, clipboardService.SetTextCallCount);
        Assert.Equal(0, notificationService.CallCount);
        Assert.Null(coordinator.LastCaptureSummary);
    }

    /// <summary>
    /// QR コード自動読み取りが有効でも QR が未検出の場合は、従来通り画像をクリップボードへコピーして通知することを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_QrAutoReadEnabledWhenNoQrDetected_CopiesImageAndShowsNotification()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 1920, 1080),
                CaptureMode.FullScreen,
                "FullScreen",
                new DateTimeOffset(2026, 12, 11, 21, 10, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\noqr.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var qrService = new FakeQrCodeService(result: null);
        var notificationService = new FakeNotificationService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            qrCodeService: qrService,
            notificationService: notificationService);
        var settings = new AppSettings
        {
            EnableQrAutoRead = true,
            CopyImageToClipboard = true,
            ShowCompletionNotification = true
        };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.FullScreen, settings);

        Assert.NotNull(result);
        Assert.Equal(1, qrService.CallCount);
        Assert.Equal(0, clipboardService.SetTextCallCount);
        Assert.Equal(1, clipboardService.CallCount);
        Assert.True(result.CopiedToClipboard);
        Assert.False(result.QrCodeCopiedToClipboard);
        Assert.Null(result.QrCode);
        Assert.Equal(1, notificationService.CallCount);
    }

    /// <summary>
    /// 領域選択モードで範囲が確定された場合に自動保存とクリップボードコピーが連携することを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_Region_SavesAndCopiesWhenConfirmed()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\region.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var regionService = new FakeRegionSelectionService(
            new CaptureResult(
                image,
                new PixelRect(50, 60, 300, 200),
                CaptureMode.Region,
                "Button",
                new DateTimeOffset(2026, 12, 11, 16, 10, 0, TimeSpan.FromHours(9))));
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService, regionService);
        var settings = new AppSettings { CopyImageToClipboard = true };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.Region, settings);

        Assert.NotNull(result);
        Assert.Equal(1, regionService.CallCount);
        Assert.Equal(1, saveService.CallCount);
        Assert.Equal("Button", saveService.LastTitle);
        Assert.Equal(1, clipboardService.CallCount);
        Assert.Equal(@"C:\Captures\region.png", result.SavedFilePath);
        Assert.True(result.CopiedToClipboard);
        Assert.Equal(CaptureSummary.FromResult(result), coordinator.LastCaptureSummary);
    }

    /// <summary>
    /// 領域選択モードがキャンセルされた場合に保存やクリップボードコピーが実行されないことを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_RegionWhenCancelled_ReturnsNullWithoutSideEffects()
    {
        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\unused.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var regionService = new FakeRegionSelectionService(result: null);
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService, regionService);

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.Region, AppSettings.CreateDefault());

        Assert.Null(result);
        Assert.Equal(1, regionService.CallCount);
        Assert.Equal(0, saveService.CallCount);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.Null(coordinator.LastCaptureSummary);
    }

    /// <summary>
    /// QR コード自動読み取りが有効かつ QR が検出された場合、画像を保存しつつテキストコピーを優先し画像コピーを抑止することを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_QrDetected_SavesImageAndPrioritizesTextClipboardCopy()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 1280, 720),
                CaptureMode.FullScreen,
                "FullScreen",
                new DateTimeOffset(2026, 12, 11, 21, 0, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\qr.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var qrResult = new QrCodeResult("https://example.com", IsUrl: true, new Uri("https://example.com"));
        var qrService = new FakeQrCodeService(qrResult);
        var notificationService = new FakeNotificationService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            qrCodeService: qrService,
            notificationService: notificationService);
        var settings = new AppSettings
        {
            EnableQrAutoRead = true,
            CopyImageToClipboard = true,
            ShowCompletionNotification = true
        };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.FullScreen, settings);

        Assert.NotNull(result);
        Assert.Equal(1, saveService.CallCount);
        Assert.Equal(1, qrService.CallCount);
        Assert.Equal(1, clipboardService.SetTextCallCount);
        Assert.Equal("https://example.com", clipboardService.LastCopiedText);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.False(result.CopiedToClipboard);
        Assert.True(result.QrCodeCopiedToClipboard);
        Assert.Equal(qrResult, result.QrCode);
        Assert.Equal(1, notificationService.CallCount);
        Assert.Equal(result, notificationService.LastResult);
    }

    /// <summary>
    /// QR コード自動読み取りが無効の場合、QR 解析を行わず従来通り画像コピーおよび通知設定に従うことを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_QrAutoReadDisabledAndNotificationDisabled_SkipsQrAndNotification()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            ActiveWindowResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 800, 600),
                CaptureMode.ActiveWindow,
                "Window",
                new DateTimeOffset(2026, 12, 11, 21, 5, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\normal.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var qrService = new FakeQrCodeService(new QrCodeResult("ignored", IsUrl: false));
        var notificationService = new FakeNotificationService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            qrCodeService: qrService,
            notificationService: notificationService);
        var settings = new AppSettings
        {
            EnableQrAutoRead = false,
            CopyImageToClipboard = true,
            ShowCompletionNotification = false
        };

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.ActiveWindow, settings);

        Assert.NotNull(result);
        Assert.Equal(0, qrService.CallCount);
        Assert.Equal(0, clipboardService.SetTextCallCount);
        Assert.Equal(1, clipboardService.CallCount);
        Assert.True(result.CopiedToClipboard);
        Assert.False(result.QrCodeCopiedToClipboard);
        Assert.Null(result.QrCode);
        Assert.Equal(0, notificationService.CallCount);
    }

    /// <summary>
    /// 保持上限設定時に撮影完了後に自動整理が実行され、完了イベントが発火されることを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_WithRetentionLimit_PrunesHistoryAndRaisesCaptureCompleted()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 1280, 720),
                CaptureMode.FullScreen,
                "FullScreen",
                new DateTimeOffset(2026, 12, 11, 21, 30, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\latest.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var workspaceService = new FakeWorkspaceService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            workspaceService: workspaceService,
            saveDirectoryResolver: _ => @"C:\Captures");
        var settings = new AppSettings { MaxHistoryCount = 10 };

        CaptureResult? eventResult = null;
        coordinator.CaptureCompleted += (_, r) => eventResult = r;

        CaptureResult? result = coordinator.ExecuteCapture(CaptureMode.FullScreen, settings);

        Assert.NotNull(result);
        Assert.Equal(result, eventResult);
        Assert.Equal(1, workspaceService.PruneCallCount);
        Assert.Equal(@"C:\Captures", workspaceService.LastPrunedDirectory);
    }

    /// <summary>
    /// 前回撮影領域が記録されている場合に LastRegion モードで同一矩形を繰り返し再撮影できることを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_LastRegion_ReusesStoredBoundsAndRepeatsCapture()
    {
        var storedBounds = new PixelRect(120, 240, 640, 480);
        var regionStore = new LastCaptureRegionStore();
        regionStore.Update(storedBounds);

        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\last_region.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            lastRegionStore: regionStore,
            virtualScreenBoundsProvider: () => new PixelRect(0, 0, 1920, 1080));

        CaptureResult? first = coordinator.ExecuteCapture(CaptureMode.LastRegion, AppSettings.CreateDefault());
        CaptureResult? second = coordinator.ExecuteCapture(CaptureMode.LastRegion, AppSettings.CreateDefault());

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(CaptureMode.LastRegion, first.Mode);
        Assert.Equal(storedBounds, first.Bounds);
        Assert.Equal(storedBounds, second.Bounds);
        Assert.Equal(2, captureService.CaptureRegionCallCount);
        Assert.Equal(storedBounds, captureService.LastCaptureRegionArgument);
        Assert.Equal(storedBounds, coordinator.LastCapturedRegion);
    }

    /// <summary>
    /// 前回領域が未設定または仮想画面外にある場合、LastRegion モードが領域選択モードへフォールバックすることを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_LastRegionWhenUnsetOrOffScreen_FallsBackToRegionSelection()
    {
        BitmapSource image = CreateDummyBitmap();
        var fallbackBounds = new PixelRect(40, 50, 320, 180);
        var regionStore = new LastCaptureRegionStore();
        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\fallback.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var regionService = new FakeRegionSelectionService(
            new CaptureResult(
                image,
                fallbackBounds,
                CaptureMode.Region,
                "Region",
                new DateTimeOffset(2026, 12, 12, 20, 0, 0, TimeSpan.FromHours(9))));
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            regionService,
            lastRegionStore: regionStore,
            virtualScreenBoundsProvider: () => new PixelRect(0, 0, 1920, 1080));

        // 未設定時のフォールバック
        CaptureResult? firstResult = coordinator.ExecuteCapture(CaptureMode.LastRegion, AppSettings.CreateDefault());

        Assert.NotNull(firstResult);
        Assert.Equal(1, regionService.CallCount);
        Assert.Equal(0, captureService.CaptureRegionCallCount);
        Assert.Equal(fallbackBounds, coordinator.LastCapturedRegion);

        // 画面外領域を保持している場合のフォールバック
        regionStore.Update(new PixelRect(3000, 3000, 400, 300));
        CaptureResult? secondResult = coordinator.ExecuteCapture(CaptureMode.LastRegion, AppSettings.CreateDefault());

        Assert.NotNull(secondResult);
        Assert.Equal(2, regionService.CallCount);
        Assert.Equal(0, captureService.CaptureRegionCallCount);
    }

    /// <summary>
    /// IncludeMouseCursor 設定が各キャプチャモードのサービス呼び出しへ正しく伝搬されることを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_IncludeMouseCursor_PropagatesSettingToServices()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(image, new PixelRect(0, 0, 1920, 1080), CaptureMode.FullScreen, "FullScreen", DateTimeOffset.Now),
            ActiveWindowResult = new CaptureResult(image, new PixelRect(10, 10, 400, 300), CaptureMode.ActiveWindow, "Window", DateTimeOffset.Now)
        };
        var regionService = new FakeRegionSelectionService(
            new CaptureResult(image, new PixelRect(20, 30, 200, 150), CaptureMode.Region, "Region", DateTimeOffset.Now));
        var coordinator = new CaptureCoordinator(
            captureService,
            new FakeSaveService(@"C:\Captures\cursor.png"),
            new FakeClipboardService(true),
            regionService);

        var enabledSettings = new AppSettings { IncludeMouseCursor = true };
        coordinator.ExecuteCapture(CaptureMode.FullScreen, enabledSettings);
        Assert.True(captureService.LastIncludeMouseCursor);

        coordinator.ExecuteCapture(CaptureMode.ActiveWindow, enabledSettings);
        Assert.True(captureService.LastIncludeMouseCursor);

        coordinator.ExecuteCapture(CaptureMode.Region, enabledSettings);
        Assert.True(regionService.LastIncludeMouseCursor);

        var disabledSettings = new AppSettings { IncludeMouseCursor = false };
        coordinator.ExecuteCapture(CaptureMode.LastRegion, disabledSettings);
        Assert.False(captureService.LastIncludeMouseCursor);
    }

    /// <summary>
    /// PlayShutterSound 設定が ON の場合のみ撮影確定時にシャッター音が再生され、OFF またはキャンセル時は再生されないことを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_PlayShutterSound_PlaysOnlyWhenEnabledAndConfirmed()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(image, new PixelRect(0, 0, 1920, 1080), CaptureMode.FullScreen, "FullScreen", DateTimeOffset.Now)
        };
        var regionService = new FakeRegionSelectionService(result: null);
        var shutterService = new FakeShutterSoundService();
        var coordinator = new CaptureCoordinator(
            captureService,
            new FakeSaveService(@"C:\Captures\sound.png"),
            new FakeClipboardService(true),
            regionService,
            shutterSoundService: shutterService);

        coordinator.ExecuteCapture(CaptureMode.FullScreen, new AppSettings { PlayShutterSound = false });
        Assert.Equal(0, shutterService.PlayCallCount);

        coordinator.ExecuteCapture(CaptureMode.Region, new AppSettings { PlayShutterSound = true });
        Assert.Equal(0, shutterService.PlayCallCount);

        coordinator.ExecuteCapture(CaptureMode.FullScreen, new AppSettings { PlayShutterSound = true });
        Assert.Equal(1, shutterService.PlayCallCount);
    }

    /// <summary>
    /// 撮影完了後に <see cref="CaptureCoordinator.LastCaptureSummary"/> が元画像への強参照を保持せず GC 回収可能であることを検証します。
    /// </summary>
    [Fact]
    public void ExecuteCapture_LastCaptureSummaryDoesNotRetainBitmapReference()
    {
        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\summary.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService);

        WeakReference<BitmapSource> imageRef = ExecuteWithWeakBitmapReference(coordinator, captureService);

        Assert.NotNull(coordinator.LastCaptureSummary);
        Assert.Equal(@"C:\Captures\summary.png", coordinator.LastCaptureSummary.SavedFilePath);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(imageRef.TryGetTarget(out _));
        GC.KeepAlive(coordinator);
    }

    /// <summary>
    /// <see cref="CaptureCoordinator.ExecuteCaptureAsync"/> が保存・QR 解析・履歴整理をバックグラウンドスレッドで非同期実行することを検証します。
    /// </summary>
    [Fact]
    public async Task ExecuteCaptureAsync_RunsPostProcessingOnBackgroundThreadAndUpdatesSummary()
    {
        BitmapSource image = CreateDummyBitmap();
        var captureService = new FakeCaptureService
        {
            FullScreenResult = new CaptureResult(
                image,
                new PixelRect(0, 0, 1920, 1080),
                CaptureMode.FullScreen,
                "FullScreen",
                new DateTimeOffset(2026, 12, 14, 11, 30, 0, TimeSpan.FromHours(9)))
        };
        var saveService = new FakeSaveService(@"C:\Captures\async.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var qrResult = new QrCodeResult("https://example.com/async", IsUrl: true, new Uri("https://example.com/async"));
        var qrService = new FakeQrCodeService(qrResult);
        var notificationService = new FakeNotificationService();
        var workspaceService = new FakeWorkspaceService();
        var coordinator = new CaptureCoordinator(
            captureService,
            saveService,
            clipboardService,
            qrCodeService: qrService,
            notificationService: notificationService,
            workspaceService: workspaceService,
            saveDirectoryResolver: _ => @"C:\Captures");
        var settings = new AppSettings
        {
            EnableQrAutoRead = true,
            ShowCompletionNotification = true,
            MaxHistoryCount = 20
        };

        CaptureResult? eventResult = null;
        coordinator.CaptureCompleted += (_, r) => eventResult = r;

        // 呼び出し元を非 ThreadPool の専用スレッドに固定し、ThreadPool スレッド再利用による不安定な ID 一致を排除する
        int callerThreadId = -1;
        Task<CaptureResult?>? executionTask = null;
        var callerThread = new Thread(() =>
        {
            callerThreadId = Environment.CurrentManagedThreadId;
            executionTask = coordinator.ExecuteCaptureAsync(CaptureMode.FullScreen, settings);
        });
        callerThread.Start();
        callerThread.Join();

        Assert.NotNull(executionTask);
        CaptureResult? result = await executionTask;

        Assert.NotNull(result);
        Assert.Equal(@"C:\Captures\async.png", result.SavedFilePath);
        Assert.True(result.QrCodeCopiedToClipboard);
        Assert.Equal(CaptureSummary.FromResult(result), coordinator.LastCaptureSummary);
        Assert.Equal(result, eventResult);
        Assert.Equal(1, notificationService.CallCount);
        Assert.Equal(1, workspaceService.PruneCallCount);
        Assert.True(saveService.ExecutedOnThreadPool);
        Assert.True(qrService.ExecutedOnThreadPool);
        Assert.True(workspaceService.ExecutedOnThreadPool);
        Assert.NotEqual(callerThreadId, saveService.LastThreadId);
    }

    /// <summary>
    /// <see cref="CaptureCoordinator.ExecuteCaptureAsync"/> で撮影キャンセル時は後処理を実行せず <see langword="null"/> を返すことを検証します。
    /// </summary>
    [Fact]
    public async Task ExecuteCaptureAsync_WhenCaptureCancelled_ReturnsNullWithoutSideEffects()
    {
        var captureService = new FakeCaptureService();
        var saveService = new FakeSaveService(@"C:\Captures\unused.png");
        var clipboardService = new FakeClipboardService(returnSuccess: true);
        var regionService = new FakeRegionSelectionService(result: null);
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService, regionService);

        CaptureResult? result = await coordinator.ExecuteCaptureAsync(CaptureMode.Region, AppSettings.CreateDefault());

        Assert.Null(result);
        Assert.Equal(0, saveService.CallCount);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.Null(coordinator.LastCaptureSummary);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<BitmapSource> ExecuteWithWeakBitmapReference(
        CaptureCoordinator coordinator,
        FakeCaptureService captureService)
    {
        BitmapSource image = CreateDummyBitmap();
        captureService.FullScreenResult = new CaptureResult(
            image,
            new PixelRect(0, 0, 1280, 720),
            CaptureMode.FullScreen,
            "FullScreen",
            new DateTimeOffset(2026, 12, 14, 11, 30, 0, TimeSpan.FromHours(9)));

        coordinator.ExecuteCapture(
            CaptureMode.FullScreen,
            new AppSettings
            {
                CopyImageToClipboard = false,
                EnableQrAutoRead = false,
                ShowCompletionNotification = false
            });

        captureService.FullScreenResult = null;
        return new WeakReference<BitmapSource>(image);
    }

    private static BitmapSource CreateDummyBitmap()
    {
        byte[] pixels = [255, 255, 255, 255];
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 4);
        bitmap.Freeze();
        return bitmap;
    }

    private sealed class FakeCaptureService : ICaptureService
    {
        public FullScreenCaptureTarget? LastFullScreenTarget { get; private set; }
        public bool LastIncludeMouseCursor { get; private set; }
        public int CaptureRegionCallCount { get; private set; }
        public PixelRect? LastCaptureRegionArgument { get; private set; }
        public CaptureResult? FullScreenResult { get; set; }
        public CaptureResult? ActiveWindowResult { get; init; }

        public BitmapSource CaptureRegion(PixelRect region, bool includeMouseCursor = false)
        {
            CaptureRegionCallCount++;
            LastCaptureRegionArgument = region;
            LastIncludeMouseCursor = includeMouseCursor;
            return CreateDummyBitmap();
        }

        public CaptureResult? CaptureFullScreen(
            FullScreenCaptureTarget target = FullScreenCaptureTarget.AllMonitors,
            bool includeMouseCursor = false)
        {
            LastFullScreenTarget = target;
            LastIncludeMouseCursor = includeMouseCursor;
            return FullScreenResult;
        }

        public CaptureResult? CaptureActiveWindow(bool includeMouseCursor = false)
        {
            LastIncludeMouseCursor = includeMouseCursor;
            return ActiveWindowResult;
        }
    }

    private sealed class FakeSaveService(string outputPath) : ICaptureSaveService
    {
        public int CallCount { get; private set; }
        public string? LastTitle { get; private set; }
        public bool ExecutedOnThreadPool { get; private set; }
        public int LastThreadId { get; private set; }

        public string Save(BitmapSource image, AppSettings settings, DateTimeOffset capturedAt, string? windowTitle = null)
        {
            CallCount++;
            LastTitle = windowTitle;
            ExecutedOnThreadPool = Thread.CurrentThread.IsThreadPoolThread;
            LastThreadId = Environment.CurrentManagedThreadId;
            return outputPath;
        }
    }

    private sealed class FakeClipboardService(bool returnSuccess) : IClipboardService
    {
        public int CallCount { get; private set; }
        public int SetTextCallCount { get; private set; }
        public string? LastCopiedText { get; private set; }

        public bool TrySetImage(BitmapSource image)
        {
            CallCount++;
            return returnSuccess;
        }

        public bool TrySetText(string text)
        {
            SetTextCallCount++;
            LastCopiedText = text;
            return returnSuccess;
        }

        public bool TrySetImageFile(string filePath) => returnSuccess;
    }

    private sealed class FakeWorkspaceService : IWorkspaceService
    {
        public int PruneCallCount { get; private set; }
        public string? LastPrunedDirectory { get; private set; }
        public bool ExecutedOnThreadPool { get; private set; }

        public IReadOnlyList<WorkspaceItem> LoadItems(string directoryPath) => [];

        public WorkspaceItem? TryLoadItem(string filePath) => null;

        public WorkspaceRenameResult RenameItem(WorkspaceItem item, string newDisplayName) =>
            new(false, null, "unused");

        public bool DeleteItem(string filePath, bool moveToRecycleBin) => false;

        public WorkspacePruneResult PruneHistory(string directoryPath, AppSettings settings, DateTimeOffset? now = null)
        {
            PruneCallCount++;
            LastPrunedDirectory = directoryPath;
            ExecutedOnThreadPool = Thread.CurrentThread.IsThreadPoolThread;
            return new WorkspacePruneResult(0, []);
        }
    }

    private sealed class FakeQrCodeService(QrCodeResult? result) : IQrCodeService
    {
        public int CallCount { get; private set; }
        public bool ExecutedOnThreadPool { get; private set; }

        public QrCodeResult? Decode(BitmapSource image)
        {
            CallCount++;
            ExecutedOnThreadPool = Thread.CurrentThread.IsThreadPoolThread;
            return result;
        }
    }

    private sealed class FakeNotificationService : INotificationService
    {
        public int CallCount { get; private set; }
        public CaptureResult? LastResult { get; private set; }
        public int AlertCallCount { get; private set; }
        public AlertNotification? LastAlert { get; private set; }

        public void ShowCaptureCompleted(CaptureResult result)
        {
            CallCount++;
            LastResult = result;
        }

        public void ShowAlert(AlertNotification notification)
        {
            AlertCallCount++;
            LastAlert = notification;
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeRegionSelectionService(CaptureResult? result) : IRegionSelectionService
    {
        public int CallCount { get; private set; }
        public bool LastIncludeMouseCursor { get; private set; }

        public CaptureResult? CaptureRegionInteractive(bool includeMouseCursor = false)
        {
            CallCount++;
            LastIncludeMouseCursor = includeMouseCursor;
            return result;
        }
    }

    private sealed class FakeShutterSoundService : IShutterSoundService
    {
        public int PlayCallCount { get; private set; }

        public void Play() => PlayCallCount++;

        public void Dispose()
        {
        }
    }
}
