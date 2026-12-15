using System.IO;
using System.Text;
using NoteShot.Models;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="SettingsService"/> および設定モデルの単体テストです。
/// </summary>
public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _settingsFilePath;

    /// <summary>
    /// テスト用の一時ディレクトリを初期化します。
    /// </summary>
    public SettingsServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"NoteShotTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
        _settingsFilePath = Path.Combine(_tempDirectory, SettingsService.DefaultFileName);
    }

    /// <summary>
    /// テスト用の一時ディレクトリを削除します。
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 一時ファイル削除失敗時は無視する
        }
    }

    /// <summary>
    /// 設定ファイルが存在しない場合に既定値が返されることを検証します。
    /// </summary>
    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsDefaultSettings()
    {
        var service = new SettingsService(_settingsFilePath);

        AppSettings settings = service.Load();

        Assert.Equal(AppSettings.DefaultSaveDirectory, settings.SaveDirectory);
        Assert.Equal(ImageSaveFormat.Png, settings.ImageFormat);
        Assert.Equal(AppSettings.DefaultJpegQuality, settings.JpegQuality);
        Assert.Equal(AppSettings.DefaultFileNameTemplate, settings.FileNameTemplate);
        Assert.Equal(FullScreenCaptureTarget.AllMonitors, settings.FullScreenTarget);
        Assert.True(settings.EnableQrAutoRead);
        Assert.True(settings.CopyImageToClipboard);
        Assert.False(settings.IncludeMouseCursor);
        Assert.True(settings.ShowCompletionNotification);
        Assert.False(settings.PlayShutterSound);
        Assert.Equal(AppSettings.DefaultDelaySeconds, settings.DelaySeconds);
        Assert.False(settings.StartMinimizedToTray);
        Assert.False(settings.RunAtStartup);
        Assert.Null(settings.MaxHistoryCount);
        Assert.Null(settings.MaxHistoryDays);
        Assert.True(settings.DeleteToRecycleBin);
        Assert.True(settings.EnableWorkspaceAutoHide);
        Assert.True(settings.Hotkeys.RegionEnabled);
        Assert.Equal(HotkeySettings.DefaultRegion, settings.Hotkeys.Region);
        Assert.True(settings.Hotkeys.ActiveWindowEnabled);
        Assert.False(settings.Hotkeys.FullScreenEnabled);
        Assert.False(settings.Hotkeys.LastRegionEnabled);
        Assert.False(settings.Hotkeys.DelayedCaptureEnabled);
        Assert.False(settings.Hotkeys.OpenWorkspaceEnabled);
        Assert.Equal(HotkeySettings.DefaultOpenWorkspace, settings.Hotkeys.OpenWorkspace);
        Assert.True(settings.Hotkeys.UseLowLevelKeyboardHook);
    }

    /// <summary>
    /// すべての設定項目およびホットキー設定の保存・再読込で値が完全に保持されることを検証します。
    /// </summary>
    [Fact]
    public void SaveAndLoad_RoundTrip_PreservesAllProperties()
    {
        var service = new SettingsService(_settingsFilePath);
        var original = new AppSettings
        {
            SaveDirectory = @"D:\Screenshots\NoteShot",
            ImageFormat = ImageSaveFormat.Jpeg,
            JpegQuality = 75,
            FileNameTemplate = "{Date}_{Title}",
            FullScreenTarget = FullScreenCaptureTarget.CursorMonitor,
            EnableQrAutoRead = false,
            CopyImageToClipboard = false,
            IncludeMouseCursor = true,
            ShowCompletionNotification = false,
            PlayShutterSound = true,
            DelaySeconds = 5,
            StartMinimizedToTray = true,
            RunAtStartup = true,
            MaxHistoryCount = 250,
            MaxHistoryDays = 30,
            DeleteToRecycleBin = false,
            EnableWorkspaceAutoHide = false,
            Hotkeys = new HotkeySettings
            {
                RegionEnabled = false,
                Region = "Ctrl+Alt+R",
                ActiveWindowEnabled = false,
                ActiveWindow = "Ctrl+Alt+W",
                FullScreenEnabled = true,
                FullScreen = "Ctrl+Alt+F",
                LastRegionEnabled = true,
                LastRegion = "Ctrl+Alt+L",
                DelayedCaptureEnabled = true,
                DelayedCapture = "Ctrl+Alt+D",
                OpenWorkspaceEnabled = true,
                OpenWorkspace = "Ctrl+Alt+W",
                UseLowLevelKeyboardHook = false
            }
        };

        service.Save(original);
        AppSettings loaded = service.Load();

        Assert.Equal(original.SaveDirectory, loaded.SaveDirectory);
        Assert.Equal(original.ImageFormat, loaded.ImageFormat);
        Assert.Equal(original.JpegQuality, loaded.JpegQuality);
        Assert.Equal(original.FileNameTemplate, loaded.FileNameTemplate);
        Assert.Equal(original.FullScreenTarget, loaded.FullScreenTarget);
        Assert.Equal(original.EnableQrAutoRead, loaded.EnableQrAutoRead);
        Assert.Equal(original.CopyImageToClipboard, loaded.CopyImageToClipboard);
        Assert.Equal(original.IncludeMouseCursor, loaded.IncludeMouseCursor);
        Assert.Equal(original.ShowCompletionNotification, loaded.ShowCompletionNotification);
        Assert.Equal(original.PlayShutterSound, loaded.PlayShutterSound);
        Assert.Equal(original.DelaySeconds, loaded.DelaySeconds);
        Assert.Equal(original.StartMinimizedToTray, loaded.StartMinimizedToTray);
        Assert.Equal(original.RunAtStartup, loaded.RunAtStartup);
        Assert.Equal(original.MaxHistoryCount, loaded.MaxHistoryCount);
        Assert.Equal(original.MaxHistoryDays, loaded.MaxHistoryDays);
        Assert.Equal(original.DeleteToRecycleBin, loaded.DeleteToRecycleBin);
        Assert.Equal(original.EnableWorkspaceAutoHide, loaded.EnableWorkspaceAutoHide);
        Assert.Equal(original.Hotkeys.RegionEnabled, loaded.Hotkeys.RegionEnabled);
        Assert.Equal(original.Hotkeys.Region, loaded.Hotkeys.Region);
        Assert.Equal(original.Hotkeys.ActiveWindowEnabled, loaded.Hotkeys.ActiveWindowEnabled);
        Assert.Equal(original.Hotkeys.ActiveWindow, loaded.Hotkeys.ActiveWindow);
        Assert.Equal(original.Hotkeys.FullScreenEnabled, loaded.Hotkeys.FullScreenEnabled);
        Assert.Equal(original.Hotkeys.FullScreen, loaded.Hotkeys.FullScreen);
        Assert.Equal(original.Hotkeys.LastRegionEnabled, loaded.Hotkeys.LastRegionEnabled);
        Assert.Equal(original.Hotkeys.LastRegion, loaded.Hotkeys.LastRegion);
        Assert.Equal(original.Hotkeys.DelayedCaptureEnabled, loaded.Hotkeys.DelayedCaptureEnabled);
        Assert.Equal(original.Hotkeys.DelayedCapture, loaded.Hotkeys.DelayedCapture);
        Assert.Equal(original.Hotkeys.OpenWorkspaceEnabled, loaded.Hotkeys.OpenWorkspaceEnabled);
        Assert.Equal(original.Hotkeys.OpenWorkspace, loaded.Hotkeys.OpenWorkspace);
        Assert.Equal(original.Hotkeys.UseLowLevelKeyboardHook, loaded.Hotkeys.UseLowLevelKeyboardHook);
    }

    /// <summary>
    /// 破損した JSON ファイルが配置されている場合でも例外を送出せず既定値へフォールバックすることを検証します。
    /// </summary>
    [Fact]
    public void Load_WhenJsonIsCorrupted_FallsBackToDefaultSettings()
    {
        File.WriteAllText(_settingsFilePath, "{ \"ImageFormat\": \"Png\", broken json", Encoding.UTF8);
        var service = new SettingsService(_settingsFilePath);

        AppSettings settings = service.Load();

        Assert.Equal(AppSettings.DefaultSaveDirectory, settings.SaveDirectory);
        Assert.Equal(ImageSaveFormat.Png, settings.ImageFormat);
        Assert.Equal(AppSettings.DefaultJpegQuality, settings.JpegQuality);
    }

    /// <summary>
    /// 空ファイルや null リテラルの JSON の場合に既定値へフォールバックすることを検証します。
    /// </summary>
    /// <param name="content">設定ファイルへ書き込む不正な内容。</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    public void Load_WhenFileIsEmptyOrNullJson_FallsBackToDefaultSettings(string content)
    {
        File.WriteAllText(_settingsFilePath, content, Encoding.UTF8);
        var service = new SettingsService(_settingsFilePath);

        AppSettings settings = service.Load();

        Assert.Equal(AppSettings.DefaultSaveDirectory, settings.SaveDirectory);
        Assert.Equal(AppSettings.DefaultFileNameTemplate, settings.FileNameTemplate);
        Assert.NotNull(settings.Hotkeys);
    }

    /// <summary>
    /// 範囲外の数値や空のテンプレート・ホットキーが読み込み時に安全な範囲・許可値（遅延秒数は 3 / 5 / 10 秒）へ正規化されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(0, 1, 0, 3)]
    [InlineData(200, 100, 1, 3)]
    [InlineData(90, 90, 7, 3)]
    [InlineData(90, 90, 30, 3)]
    [InlineData(90, 90, 99, 3)]
    public void Load_WhenValuesAreOutOfRange_NormalizesSettings(
        int rawJpegQuality,
        int expectedJpegQuality,
        int rawDelaySeconds,
        int expectedDelaySeconds)
    {
        string json = $$"""
            {
              "SaveDirectory": "   ",
              "JpegQuality": {{rawJpegQuality}},
              "FileNameTemplate": "  ",
              "DelaySeconds": {{rawDelaySeconds}},
              "MaxHistoryCount": 0,
              "MaxHistoryDays": -5,
              "Hotkeys": {
                "Region": "",
                "OpenWorkspace": "   "
              }
            }
            """;
        File.WriteAllText(_settingsFilePath, json, Encoding.UTF8);
        var service = new SettingsService(_settingsFilePath);

        AppSettings settings = service.Load();

        Assert.Equal(AppSettings.DefaultSaveDirectory, settings.SaveDirectory);
        Assert.Equal(expectedJpegQuality, settings.JpegQuality);
        Assert.Equal(AppSettings.DefaultFileNameTemplate, settings.FileNameTemplate);
        Assert.Equal(expectedDelaySeconds, settings.DelaySeconds);
        Assert.Null(settings.MaxHistoryCount);
        Assert.Null(settings.MaxHistoryDays);
        Assert.Equal(HotkeySettings.DefaultRegion, settings.Hotkeys.Region);
        Assert.Equal(HotkeySettings.DefaultOpenWorkspace, settings.Hotkeys.OpenWorkspace);
    }

    /// <summary>
    /// 遅延キャプチャの許可秒数（3 / 5 / 10 秒）が読み込み時にそのまま保持されることを検証します。
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void Load_WhenDelaySecondsIsAllowedValue_PreservesValue(int allowedDelaySeconds)
    {
        string json = $$"""
            {
              "DelaySeconds": {{allowedDelaySeconds}}
            }
            """;
        File.WriteAllText(_settingsFilePath, json, Encoding.UTF8);
        var service = new SettingsService(_settingsFilePath);

        AppSettings settings = service.Load();

        Assert.Equal(allowedDelaySeconds, settings.DelaySeconds);
    }

    /// <summary>
    /// 相対パス・空文字・絶対パスに対して保存先ディレクトリが正しく解決されることを検証します。
    /// </summary>
    [Fact]
    public void ResolveSaveDirectory_ResolvesRelativeEmptyAndAbsolutePaths()
    {
        var service = new SettingsService(_settingsFilePath);

        string relativeResolved = service.ResolveSaveDirectory(new AppSettings { SaveDirectory = "Captures" });
        string emptyResolved = service.ResolveSaveDirectory(new AppSettings { SaveDirectory = "   " });
        string absoluteInput = Path.Combine(_tempDirectory, "CustomOutput");
        string absoluteResolved = service.ResolveSaveDirectory(new AppSettings { SaveDirectory = absoluteInput });

        string expectedDefaultPath = Path.GetFullPath(Path.Combine(_tempDirectory, AppSettings.DefaultSaveDirectory));
        Assert.Equal(expectedDefaultPath, relativeResolved);
        Assert.Equal(expectedDefaultPath, emptyResolved);
        Assert.Equal(Path.GetFullPath(absoluteInput), absoluteResolved);
    }

    /// <summary>
    /// 保存先の親ディレクトリが存在しない場合でも自動作成して保存できることを検証します。
    /// </summary>
    [Fact]
    public void Save_WhenParentDirectoryDoesNotExist_CreatesDirectoryAndSavesFile()
    {
        string nestedPath = Path.Combine(_tempDirectory, "Nested", "Config", SettingsService.DefaultFileName);
        var service = new SettingsService(nestedPath);
        var settings = AppSettings.CreateDefault();

        service.Save(settings);

        Assert.True(File.Exists(nestedPath));
    }

    /// <summary>
    /// PC 名から安全な PC 別設定ファイル名が生成され、使用不可文字や空文字が適切にサニタイズされることを検証します。
    /// </summary>
    [Theory]
    [InlineData("DESKTOP-ABC123", "settings.DESKTOP-ABC123.json")]
    [InlineData("  WORK-PC.. ", "settings.WORK-PC.json")]
    [InlineData("PC:01/A*?", "settings.PC_01_A__.json")]
    [InlineData("", "settings.default.json")]
    [InlineData("   ", "settings.default.json")]
    [InlineData("...", "settings.default.json")]
    public void BuildMachineSettingsFileName_SanitizesMachineName(string machineName, string expectedFileName)
    {
        string actual = SettingsService.BuildMachineSettingsFileName(machineName);

        Assert.Equal(expectedFileName, actual);
    }

    /// <summary>
    /// 同一の共有ディレクトリ配下でも異なる PC 名では設定ファイルが分離され、互いに上書き干渉しないことを検証します。
    /// </summary>
    [Fact]
    public void PerMachineSettings_InSameSharedDirectory_RemainIsolated()
    {
        string pcAPath = SettingsService.GetDefaultSettingsFilePath(_tempDirectory, "PC-ALPHA");
        string pcBPath = SettingsService.GetDefaultSettingsFilePath(_tempDirectory, "PC-BETA");
        var serviceA = new SettingsService(pcAPath);
        var serviceB = new SettingsService(pcBPath);

        serviceA.Save(new AppSettings { SaveDirectory = @"D:\CapturesA", EnableQrAutoRead = false });
        serviceB.Save(new AppSettings { SaveDirectory = @"E:\CapturesB", EnableQrAutoRead = true });

        AppSettings loadedA = serviceA.Load();
        AppSettings loadedB = serviceB.Load();

        Assert.Equal(@"D:\CapturesA", loadedA.SaveDirectory);
        Assert.False(loadedA.EnableQrAutoRead);
        Assert.Equal(@"E:\CapturesB", loadedB.SaveDirectory);
        Assert.True(loadedB.EnableQrAutoRead);
    }

    /// <summary>
    /// PC 別設定ファイルが未作成の状態で旧 <c>settings.json</c> が存在する場合に初回のみ設定を引き継ぎ、
    /// 保存後は旧ファイルを残したまま PC 専用ファイルが優先参照されることを検証します。
    /// </summary>
    [Fact]
    public void Load_WhenMachineFileMissingAndLegacyExists_MigratesWithoutDeletingLegacy()
    {
        string legacyPath = Path.Combine(_tempDirectory, SettingsService.DefaultFileName);
        string machinePath = SettingsService.GetDefaultSettingsFilePath(_tempDirectory, "PC-MIGRATE");

        var legacyWriter = new SettingsService(legacyPath);
        legacyWriter.Save(new AppSettings { SaveDirectory = "SharedCaptures", DelaySeconds = 10 });

        var machineService = new SettingsService(machinePath, legacyPath);
        AppSettings migrated = machineService.Load();
        Assert.Equal("SharedCaptures", migrated.SaveDirectory);
        Assert.Equal(10, migrated.DelaySeconds);

        migrated.SaveDirectory = "LocalCaptures";
        machineService.Save(migrated);

        Assert.True(File.Exists(machinePath));
        Assert.True(File.Exists(legacyPath));
        Assert.Equal("SharedCaptures", legacyWriter.Load().SaveDirectory);
        Assert.Equal("LocalCaptures", machineService.Load().SaveDirectory);
    }
}
