using System.IO;
using System.IO.Pipes;
using System.Text;

namespace NoteShot.Services;

/// <summary>
/// 名前付き Mutex および名前付きパイプを用いてアプリケーションの単一インスタンス実行を制御します。
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    /// <summary>
    /// 既定の名前付き Mutex 名。
    /// </summary>
    public const string DefaultMutexName = @"Local\NoteShot_SingleInstance_Mutex";

    /// <summary>
    /// 既定の名前付きパイプ名。
    /// </summary>
    public const string DefaultPipeName = "NoteShot_SingleInstance_Pipe";

    /// <summary>
    /// 既存インスタンスへメインウィンドウの表示を要求する標準コマンド文字列。
    /// </summary>
    public const string ShowWindowCommand = "SHOW";

    private readonly string _mutexName;
    private readonly string _pipeName;
    private Mutex? _mutex;
    private bool _ownsMutex;
    private CancellationTokenSource? _listenCts;
    private Task? _listenTask;
    private bool _disposed;

    /// <summary>
    /// 既定の Mutex 名およびパイプ名を使用して <see cref="SingleInstanceService"/> を初期化します。
    /// </summary>
    public SingleInstanceService()
        : this(DefaultMutexName, DefaultPipeName)
    {
    }

    /// <summary>
    /// 指定された Mutex 名およびパイプ名を使用して <see cref="SingleInstanceService"/> を初期化します。
    /// </summary>
    /// <param name="mutexName">多重起動判定に使用する名前付き Mutex 名。</param>
    /// <param name="pipeName">インスタンス間通信に使用する名前付きパイプ名。</param>
    public SingleInstanceService(string mutexName, string pipeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);

        _mutexName = mutexName;
        _pipeName = pipeName;
    }

    /// <summary>
    /// 現在のインスタンスがプライマリインスタンス（Mutex 所有中）かどうかを取得します。
    /// </summary>
    public bool IsPrimaryInstance => _ownsMutex;

    /// <summary>
    /// プライマリインスタンスとしての Mutex 取得を試行します。
    /// </summary>
    /// <returns>初回起動（プライマリ）であれば true、既存インスタンスが存在する場合は false。</returns>
    public bool TryAcquirePrimaryInstance()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_mutex is not null)
        {
            return _ownsMutex;
        }

        var mutex = new Mutex(initiallyOwned: true, _mutexName, out bool createdNew);
        if (!createdNew)
        {
            // 既存インスタンスが存在するため即座にハンドルを破棄する
            mutex.Dispose();
            _ownsMutex = false;
            return false;
        }

        _mutex = mutex;
        _ownsMutex = true;
        return true;
    }

    /// <summary>
    /// 後続インスタンスからの通知を受信する名前付きパイプサーバーの待機を開始します。
    /// </summary>
    /// <param name="onMessageReceived">コマンド受信時に呼び出されるコールバック。</param>
    public void StartListening(Action<string> onMessageReceived)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onMessageReceived);

        if (!_ownsMutex)
        {
            throw new InvalidOperationException("プライマリインスタンスのみパイプ待機を開始できます。");
        }

        if (_listenCts is not null)
        {
            return;
        }

        _listenCts = new CancellationTokenSource();
        _listenTask = Task.Run(() => ListenLoopAsync(onMessageReceived, _listenCts.Token));
    }

    /// <summary>
    /// 既に起動中のプライマリインスタンスへ名前付きパイプ経由でコマンドを送信します。
    /// </summary>
    /// <param name="command">送信するコマンド文字列。</param>
    /// <param name="timeoutMs">パイプ接続待機タイムアウト（ミリ秒）。</param>
    /// <returns>送信に成功した場合は true、接続失敗またはタイムアウト時は false。</returns>
    public bool NotifyPrimaryInstance(string command = ShowWindowCommand, int timeoutMs = 1500)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(command);

        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(timeoutMs);

            using var writer = new StreamWriter(
                client,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                leaveOpen: true)
            {
                AutoFlush = true
            };
            writer.WriteLine(command);
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // 既存プロセスが終了直前などで接続できない場合でも後続プロセスは安全に終了させる
            return false;
        }
    }

    /// <summary>
    /// パイプ待機ループの停止および Mutex リソースの解放を行います。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_listenCts is not null)
        {
            _listenCts.Cancel();
            _listenCts.Dispose();
            _listenCts = null;
        }

        if (_mutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // 取得元と異なるスレッドから Dispose された場合も安全にハンドルクローズへ進む
                }
            }

            _mutex.Dispose();
            _mutex = null;
            _ownsMutex = false;
        }
    }

    private async Task ListenLoopAsync(Action<string> onMessageReceived, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                string? message = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(message))
                {
                    SafeInvokeCallback(onMessageReceived, message.Trim());
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private static void SafeInvokeCallback(Action<string> onMessageReceived, string message)
    {
        try
        {
            onMessageReceived(message);
        }
        catch
        {
            // コールバック側の例外によってパイプ待機ループを停止させない
        }
    }
}
