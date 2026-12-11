using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="SingleInstanceService"/> の単体テストです。
/// </summary>
public sealed class SingleInstanceServiceTests
{
    private static (string MutexName, string PipeName) CreateUniqueIdentifiers()
    {
        string id = Guid.NewGuid().ToString("N");
        return ($@"Local\NoteShot_Test_Mutex_{id}", $"NoteShot_Test_Pipe_{id}");
    }

    /// <summary>
    /// 1 つ目のインスタンスはプライマリ取得に成功し、同一 Mutex 名の 2 つ目は失敗することを検証します。
    /// </summary>
    [Fact]
    public void TryAcquirePrimaryInstance_FirstInstanceSucceeds_SecondInstanceFails()
    {
        (string mutexName, string pipeName) = CreateUniqueIdentifiers();
        using var primary = new SingleInstanceService(mutexName, pipeName);
        using var secondary = new SingleInstanceService(mutexName, pipeName);

        bool firstResult = primary.TryAcquirePrimaryInstance();
        bool secondResult = secondary.TryAcquirePrimaryInstance();

        Assert.True(firstResult);
        Assert.True(primary.IsPrimaryInstance);
        Assert.False(secondResult);
        Assert.False(secondary.IsPrimaryInstance);
    }

    /// <summary>
    /// 2 つ目のインスタンスから送信したコマンドが名前付きパイプ経由でプライマリに受信されることを検証します。
    /// </summary>
    [Fact]
    public async Task NotifyPrimaryInstance_SendsCommandOverNamedPipe_PrimaryReceivesMessage()
    {
        (string mutexName, string pipeName) = CreateUniqueIdentifiers();
        using var primary = new SingleInstanceService(mutexName, pipeName);
        using var secondary = new SingleInstanceService(mutexName, pipeName);

        Assert.True(primary.TryAcquirePrimaryInstance());
        Assert.False(secondary.TryAcquirePrimaryInstance());

        var receivedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        primary.StartListening(message => receivedTcs.TrySetResult(message));

        bool sent = secondary.NotifyPrimaryInstance(SingleInstanceService.ShowWindowCommand, timeoutMs: 2000);
        string received = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(sent);
        Assert.Equal(SingleInstanceService.ShowWindowCommand, received);
    }

    /// <summary>
    /// プライマリインスタンスの破棄後、新しいインスタンスがプライマリを再取得できることを検証します。
    /// </summary>
    [Fact]
    public void Dispose_ReleasesMutex_AllowsNewInstanceToAcquire()
    {
        (string mutexName, string pipeName) = CreateUniqueIdentifiers();

        using (var first = new SingleInstanceService(mutexName, pipeName))
        {
            Assert.True(first.TryAcquirePrimaryInstance());
        }

        using var second = new SingleInstanceService(mutexName, pipeName);
        bool acquiredAfterDispose = second.TryAcquirePrimaryInstance();

        Assert.True(acquiredAfterDispose);
        Assert.True(second.IsPrimaryInstance);
    }

    /// <summary>
    /// 待機中のパイプサーバーが存在しない場合に例外を送出せず false を返すことを検証します。
    /// </summary>
    [Fact]
    public void NotifyPrimaryInstance_WhenNoServerListening_ReturnsFalseWithoutThrowing()
    {
        (string mutexName, string pipeName) = CreateUniqueIdentifiers();
        using var secondary = new SingleInstanceService(mutexName, pipeName);

        bool sent = secondary.NotifyPrimaryInstance(SingleInstanceService.ShowWindowCommand, timeoutMs: 150);

        Assert.False(sent);
    }
}
