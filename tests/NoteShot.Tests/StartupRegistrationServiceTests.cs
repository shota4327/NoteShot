using System.IO;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="StartupRegistrationService"/> の単体テストです。
/// </summary>
public sealed class StartupRegistrationServiceTests
{
    private sealed class FakeRegistryStore : IStartupRegistryStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? ExceptionToThrowOnRead { get; set; }

        public Exception? ExceptionToThrowOnWrite { get; set; }

        public string? GetValue(string valueName)
        {
            if (ExceptionToThrowOnRead is not null)
            {
                throw ExceptionToThrowOnRead;
            }

            return Values.GetValueOrDefault(valueName);
        }

        public void SetValue(string valueName, string value)
        {
            if (ExceptionToThrowOnWrite is not null)
            {
                throw ExceptionToThrowOnWrite;
            }

            Values[valueName] = value;
        }

        public void DeleteValue(string valueName)
        {
            if (ExceptionToThrowOnWrite is not null)
            {
                throw ExceptionToThrowOnWrite;
            }

            Values.Remove(valueName);
        }
    }

    /// <summary>
    /// スペースを含む実行ファイルパスがダブルクォートで囲まれたコマンド文字列へ整形されることを検証します。
    /// </summary>
    [Fact]
    public void FormatRegistryCommand_WrapsPathWithSpacesInQuotes()
    {
        string command = StartupRegistrationService.FormatRegistryCommand(@"  C:\Program Files\NoteShot\NoteShot.exe  ");

        Assert.Equal("\"C:\\Program Files\\NoteShot\\NoteShot.exe\"", command);
    }

    /// <summary>
    /// スタートアップ有効化でレジストリストアへ登録され、無効化で削除されることを検証します。
    /// </summary>
    [Fact]
    public void TrySetEnabled_EnableAndDisable_UpdatesStoreAndIsEnabledState()
    {
        var store = new FakeRegistryStore();
        var service = new StartupRegistrationService(store, () => @"C:\Apps\NoteShot\NoteShot.exe");

        Assert.False(service.IsEnabled());

        bool enabledResult = service.TrySetEnabled(true, out string? enableError);
        Assert.True(enabledResult);
        Assert.Null(enableError);
        Assert.True(service.IsEnabled());
        Assert.Equal("\"C:\\Apps\\NoteShot\\NoteShot.exe\"", store.Values[StartupRegistrationService.RegistryValueName]);

        bool disabledResult = service.TrySetEnabled(false, out string? disableError);
        Assert.True(disabledResult);
        Assert.Null(disableError);
        Assert.False(service.IsEnabled());
        Assert.DoesNotContain(StartupRegistrationService.RegistryValueName, store.Values.Keys);
    }

    /// <summary>
    /// 実行ファイルパスが取得できない場合に有効化が失敗しエラーメッセージが返されることを検証します。
    /// </summary>
    [Fact]
    public void TrySetEnabled_WhenExecutablePathIsMissing_ReturnsFalseWithError()
    {
        var store = new FakeRegistryStore();
        var service = new StartupRegistrationService(store, () => null);

        bool result = service.TrySetEnabled(true, out string? errorMessage);

        Assert.False(result);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
        Assert.False(service.IsEnabled());
    }

    /// <summary>
    /// レジストリアクセス例外発生時に安全にエラーハンドリングされることを検証します。
    /// </summary>
    [Fact]
    public void TrySetEnabled_WhenStoreThrowsUnauthorizedAccess_ReturnsFalseWithError()
    {
        var store = new FakeRegistryStore
        {
            ExceptionToThrowOnWrite = new UnauthorizedAccessException("アクセス拒否")
        };
        var service = new StartupRegistrationService(store, () => @"C:\Apps\NoteShot\NoteShot.exe");

        bool result = service.TrySetEnabled(true, out string? errorMessage);

        Assert.False(result);
        Assert.Contains("スタートアップ設定の更新に失敗しました", errorMessage);
    }

    /// <summary>
    /// 読み取り時に例外が発生しても <see cref="StartupRegistrationService.IsEnabled"/> が false を返すことを検証します。
    /// </summary>
    [Fact]
    public void IsEnabled_WhenStoreThrowsIOException_ReturnsFalse()
    {
        var store = new FakeRegistryStore
        {
            ExceptionToThrowOnRead = new IOException("読み取り失敗")
        };
        var service = new StartupRegistrationService(store, () => @"C:\Apps\NoteShot\NoteShot.exe");

        Assert.False(service.IsEnabled());
    }
}
