using System.IO;
using NoteShot.Models;
using NoteShot.Services;
using NoteShot.ViewModels;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="SettingsViewModel"/> および設定モデルの複製機能の単体テストです。
/// </summary>
public sealed class SettingsViewModelTests
{
    private static SettingsViewModel CreateViewModel(
        AppSettings? initialSettings = null,
        bool isStartupRegistered = false,
        Func<AppSettings, SettingsApplyResult>? applyCallback = null)
    {
        AppSettings settings = initialSettings ?? AppSettings.CreateDefault();
        return new SettingsViewModel(
            settings,
            isStartupRegistered,
            s => Path.GetFullPath(Path.Combine(@"C:\NoteShot", s.SaveDirectory)),
            applyCallback ?? (_ => new SettingsApplyResult(true)),
            () => new DateTimeOffset(2026, 12, 13, 14, 30, 0, TimeSpan.FromHours(9)));
    }

    /// <summary>
    /// 初期設定および実際のスタートアップ状態がプロパティへ正しく展開され、プレビューが生成されることを検証します。
    /// </summary>
    [Fact]
    public void Constructor_LoadsInitialSettingsAndPreviews()
    {
        var initial = new AppSettings
        {
            SaveDirectory = "MyShots",
            ImageFormat = ImageSaveFormat.Jpeg,
            JpegQuality = 82,
            FileNameTemplate = "{Date}_{Title}",
            DelaySeconds = 5,
            MaxHistoryCount = 50,
            EnableQrAutoRead = false,
            EnableWorkspaceAutoHide = false,
            RunAtStartup = false
        };

        SettingsViewModel vm = CreateViewModel(initial, isStartupRegistered: true);

        Assert.True(vm.RunAtStartup);
        Assert.Equal("MyShots", vm.SaveDirectory);
        Assert.True(vm.IsJpegSelected);
        Assert.Equal(82, vm.JpegQuality);
        Assert.True(vm.IsDelay5SecondsSelected);
        Assert.True(vm.LimitHistoryCount);
        Assert.Equal("50", vm.MaxHistoryCountText);
        Assert.False(vm.LimitHistoryDays);
        Assert.False(vm.EnableQrAutoRead);
        Assert.False(vm.EnableWorkspaceAutoHide);
        Assert.Equal("20261213_NoteShot.jpg", vm.FileNamePreview);
        Assert.Equal(Path.GetFullPath(@"C:\NoteShot\MyShots"), vm.ResolvedSaveDirectoryPreview);
        Assert.True(vm.HotkeyRegionEnabled);
        Assert.True(vm.HotkeyActiveWindowEnabled);
        Assert.False(vm.HotkeyFullScreenEnabled);
        Assert.False(vm.HotkeyLastRegionEnabled);
        Assert.False(vm.HotkeyDelayedCaptureEnabled);
        Assert.False(vm.HotkeyOpenWorkspaceEnabled);
    }

    /// <summary>
    /// バリデーションエラーがある場合に保存コールバックが呼ばれず、エラーが表示されることを検証します。
    /// </summary>
    [Fact]
    public void Save_WhenValidationFails_SetsErrorAndDoesNotInvokeApplyCallback()
    {
        bool callbackCalled = false;
        SettingsViewModel vm = CreateViewModel(applyCallback: _ =>
        {
            callbackCalled = true;
            return new SettingsApplyResult(true);
        });

        bool closeRaised = false;
        vm.CloseRequested += (_, _) => closeRaised = true;

        vm.SaveDirectory = "   ";
        vm.LimitHistoryCount = true;
        vm.MaxHistoryCountText = "0";
        vm.SaveCommand.Execute(null);

        Assert.False(callbackCalled);
        Assert.False(closeRaised);
        Assert.True(vm.HasError);
        Assert.Contains("保存先フォルダ", vm.ErrorMessage);
    }

    /// <summary>
    /// 有効な設定で保存を実行すると適用コールバックへ新設定が渡り、クローズ要求が通知されることを検証します。
    /// </summary>
    [Fact]
    public void Save_WhenValid_InvokesApplyCallbackAndRequestsClose()
    {
        AppSettings? appliedSettings = null;
        SettingsViewModel vm = CreateViewModel(applyCallback: updated =>
        {
            appliedSettings = updated;
            return new SettingsApplyResult(true, null, "警告テスト");
        });

        bool? closedWithSaved = null;
        vm.CloseRequested += (_, saved) => closedWithSaved = saved;

        vm.RunAtStartup = true;
        vm.ImageFormat = ImageSaveFormat.Jpeg;
        vm.JpegQuality = 77;
        vm.DelaySeconds = 10;
        vm.IncludeMouseCursor = true;
        vm.PlayShutterSound = true;
        vm.LimitHistoryCount = true;
        vm.MaxHistoryCountText = "120";
        vm.EnableWorkspaceAutoHide = false;
        vm.HotkeyRegionEnabled = false;
        vm.HotkeyFullScreenEnabled = true;
        vm.HotkeyOpenWorkspaceEnabled = true;
        vm.UpdateHotkey(CaptureMode.Region, "Ctrl+Alt+R");

        vm.SaveCommand.Execute(null);

        Assert.NotNull(appliedSettings);
        Assert.True(appliedSettings.RunAtStartup);
        Assert.Equal(ImageSaveFormat.Jpeg, appliedSettings.ImageFormat);
        Assert.Equal(77, appliedSettings.JpegQuality);
        Assert.Equal(10, appliedSettings.DelaySeconds);
        Assert.True(appliedSettings.IncludeMouseCursor);
        Assert.True(appliedSettings.PlayShutterSound);
        Assert.Equal(120, appliedSettings.MaxHistoryCount);
        Assert.Null(appliedSettings.MaxHistoryDays);
        Assert.False(appliedSettings.EnableWorkspaceAutoHide);
        Assert.False(appliedSettings.Hotkeys.RegionEnabled);
        Assert.True(appliedSettings.Hotkeys.ActiveWindowEnabled);
        Assert.True(appliedSettings.Hotkeys.FullScreenEnabled);
        Assert.False(appliedSettings.Hotkeys.LastRegionEnabled);
        Assert.False(appliedSettings.Hotkeys.DelayedCaptureEnabled);
        Assert.True(appliedSettings.Hotkeys.OpenWorkspaceEnabled);
        Assert.Equal("Ctrl+Alt+R", appliedSettings.Hotkeys.Region);
        Assert.False(vm.HasError);
        Assert.Equal("警告テスト", vm.WarningMessage);
        Assert.True(closedWithSaved);
    }

    /// <summary>
    /// 適用コールバックが失敗を返した場合に画面を閉じずエラーを表示することを検証します。
    /// </summary>
    [Fact]
    public void Save_WhenApplyCallbackFails_SetsErrorAndDoesNotClose()
    {
        SettingsViewModel vm = CreateViewModel(
            applyCallback: _ => new SettingsApplyResult(false, "保存先への書き込みに失敗しました。"));

        bool closeRaised = false;
        vm.CloseRequested += (_, _) => closeRaised = true;

        vm.SaveCommand.Execute(null);

        Assert.False(closeRaised);
        Assert.True(vm.HasError);
        Assert.Equal("保存先への書き込みに失敗しました。", vm.ErrorMessage);
    }

    /// <summary>
    /// 既定値リセットおよび個別ホットキーリセットが期待通りに動作することを検証します。
    /// </summary>
    [Fact]
    public void ResetCommands_RestoreDefaults()
    {
        var custom = new AppSettings
        {
            SaveDirectory = @"D:\Custom",
            ImageFormat = ImageSaveFormat.Jpeg,
            DelaySeconds = 10,
            IncludeMouseCursor = true,
            EnableQrAutoRead = false,
            EnableWorkspaceAutoHide = false,
            MaxHistoryCount = 30,
            Hotkeys = new HotkeySettings
            {
                RegionEnabled = false,
                Region = "Ctrl+Alt+1",
                FullScreenEnabled = true,
                OpenWorkspaceEnabled = true,
                OpenWorkspace = "Ctrl+Alt+2"
            }
        };

        SettingsViewModel vm = CreateViewModel(custom, isStartupRegistered: true);
        vm.ErrorMessage = "ダミーエラー";

        vm.ResetHotkeyCommand.Execute(CaptureMode.Region);
        Assert.Equal(HotkeySettings.DefaultRegion, vm.HotkeyRegion);
        Assert.Equal("Ctrl+Alt+2", vm.HotkeyOpenWorkspace);

        vm.ResetToDefaultsCommand.Execute(null);
        Assert.False(vm.RunAtStartup);
        Assert.Equal(AppSettings.DefaultSaveDirectory, vm.SaveDirectory);
        Assert.Equal(ImageSaveFormat.Png, vm.ImageFormat);
        Assert.Equal(AppSettings.DefaultDelaySeconds, vm.DelaySeconds);
        Assert.False(vm.IncludeMouseCursor);
        Assert.True(vm.EnableQrAutoRead);
        Assert.True(vm.EnableWorkspaceAutoHide);
        Assert.False(vm.LimitHistoryCount);
        Assert.False(vm.LimitHistoryDays);
        Assert.True(vm.HotkeyRegionEnabled);
        Assert.True(vm.HotkeyActiveWindowEnabled);
        Assert.False(vm.HotkeyFullScreenEnabled);
        Assert.False(vm.HotkeyLastRegionEnabled);
        Assert.False(vm.HotkeyDelayedCaptureEnabled);
        Assert.False(vm.HotkeyOpenWorkspaceEnabled);
        Assert.Equal(HotkeySettings.DefaultOpenWorkspace, vm.HotkeyOpenWorkspace);
        Assert.False(vm.HasError);
    }

    /// <summary>
    /// キャンセルコマンドで保存せずにクローズ要求が通知されることを検証します。
    /// </summary>
    [Fact]
    public void Cancel_RequestsCloseWithFalse()
    {
        bool callbackCalled = false;
        SettingsViewModel vm = CreateViewModel(applyCallback: _ =>
        {
            callbackCalled = true;
            return new SettingsApplyResult(true);
        });

        bool? closedWithSaved = null;
        vm.CloseRequested += (_, saved) => closedWithSaved = saved;

        vm.CancelCommand.Execute(null);

        Assert.False(callbackCalled);
        Assert.False(closedWithSaved);
    }

    /// <summary>
    /// <see cref="AppSettings.Clone"/> がネストされたホットキー設定を独立して複製することを検証します。
    /// </summary>
    [Fact]
    public void AppSettingsClone_CreatesIndependentDeepCopy()
    {
        var original = new AppSettings
        {
            SaveDirectory = "TestDir",
            EnableWorkspaceAutoHide = false,
            Hotkeys = new HotkeySettings { Region = "Ctrl+Alt+R" }
        };

        AppSettings copy = original.Clone();
        copy.SaveDirectory = "Changed";
        copy.EnableWorkspaceAutoHide = true;
        copy.Hotkeys.Region = "Shift+F1";

        Assert.Equal("TestDir", original.SaveDirectory);
        Assert.False(original.EnableWorkspaceAutoHide);
        Assert.Equal("Ctrl+Alt+R", original.Hotkeys.Region);
        Assert.NotSame(original.Hotkeys, copy.Hotkeys);
    }

    /// <summary>
    /// 設定画面に表示するバージョン文字列と使用中設定ファイル名が正しく公開されることを検証します。
    /// </summary>
    [Fact]
    public void VersionAndSettingsFileProperties_ExposeExpectedValues()
    {
        SettingsViewModel explicitVm = new(
            AppSettings.CreateDefault(),
            isStartupRegistered: false,
            s => s.SaveDirectory,
            _ => new SettingsApplyResult(true),
            appVersionText: "v1.0.0",
            settingsFileName: "settings.TEST-PC.json");

        Assert.Equal("v1.0.0", explicitVm.AppVersionText);
        Assert.Equal("settings.TEST-PC.json", explicitVm.SettingsFileNameText);

        SettingsViewModel defaultVm = CreateViewModel();
        Assert.Equal(AppVersionProvider.GetDisplayVersion(), defaultVm.AppVersionText);
        Assert.Equal(SettingsService.BuildMachineSettingsFileName(), defaultVm.SettingsFileNameText);
    }
}
