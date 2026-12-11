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
        Assert.Equal(result, coordinator.LastCaptureResult);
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
        var coordinator = new CaptureCoordinator(captureService, saveService, clipboardService);

        CaptureResult? result = coordinator.ExecuteCapture(mode, AppSettings.CreateDefault());

        Assert.Null(result);
        Assert.Equal(0, saveService.CallCount);
        Assert.Equal(0, clipboardService.CallCount);
        Assert.Null(coordinator.LastCaptureResult);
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
        Assert.Equal(result, coordinator.LastCaptureResult);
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
        Assert.Null(coordinator.LastCaptureResult);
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
        public CaptureResult? FullScreenResult { get; init; }
        public CaptureResult? ActiveWindowResult { get; init; }

        public BitmapSource CaptureRegion(PixelRect region) => CreateDummyBitmap();

        public CaptureResult? CaptureFullScreen(FullScreenCaptureTarget target = FullScreenCaptureTarget.AllMonitors)
        {
            LastFullScreenTarget = target;
            return FullScreenResult;
        }

        public CaptureResult? CaptureActiveWindow() => ActiveWindowResult;
    }

    private sealed class FakeSaveService(string outputPath) : ICaptureSaveService
    {
        public int CallCount { get; private set; }
        public string? LastTitle { get; private set; }

        public string Save(BitmapSource image, AppSettings settings, DateTimeOffset capturedAt, string? windowTitle = null)
        {
            CallCount++;
            LastTitle = windowTitle;
            return outputPath;
        }
    }

    private sealed class FakeClipboardService(bool returnSuccess) : IClipboardService
    {
        public int CallCount { get; private set; }

        public bool TrySetImage(BitmapSource image)
        {
            CallCount++;
            return returnSuccess;
        }
    }

    private sealed class FakeRegionSelectionService(CaptureResult? result) : IRegionSelectionService
    {
        public int CallCount { get; private set; }

        public CaptureResult? CaptureRegionInteractive()
        {
            CallCount++;
            return result;
        }
    }
}
