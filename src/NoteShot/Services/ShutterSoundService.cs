using System.IO;
using System.Media;

namespace NoteShot.Services;

/// <summary>
/// スクリーンショット撮影時のシャッター音再生を提供するサービスインターフェースです。
/// </summary>
public interface IShutterSoundService : IDisposable
{
    /// <summary>
    /// 撮影シャッター音を非同期再生します。
    /// </summary>
    void Play();
}

/// <summary>
/// メモリ生成した WAV 音声を <see cref="SoundPlayer"/> 経由でオフライン再生するシャッター音サービスです。
/// </summary>
public sealed class ShutterSoundService : IShutterSoundService
{
    private readonly object _syncRoot = new();
    private readonly MemoryStream _waveStream;
    private readonly SoundPlayer _soundPlayer;
    private bool _disposed;

    /// <summary>
    /// <see cref="ShutterSoundService"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public ShutterSoundService()
    {
        byte[] wavBytes = ShutterSoundWaveGenerator.GenerateShutterWav();
        _waveStream = new MemoryStream(wavBytes, writable: false);
        _soundPlayer = new SoundPlayer(_waveStream);
    }

    /// <inheritdoc />
    public void Play()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                _waveStream.Position = 0;
                _soundPlayer.Play();
            }
            catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException or TimeoutException)
            {
                // オーディオデバイス不在環境等でもキャプチャ処理を妨げない
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _soundPlayer.Dispose();
            _waveStream.Dispose();
        }
    }
}
