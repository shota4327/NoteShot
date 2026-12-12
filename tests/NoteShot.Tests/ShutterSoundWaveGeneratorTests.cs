using System.Buffers.Binary;
using System.Text;
using NoteShot.Services;
using Xunit;

namespace NoteShot.Tests;

/// <summary>
/// <see cref="ShutterSoundWaveGenerator"/> の PCM WAV バイナリ生成に関する単体テストです。
/// </summary>
public sealed class ShutterSoundWaveGeneratorTests
{
    /// <summary>
    /// 生成されたバイト列が有効な RIFF/WAVE PCM ヘッダー、期待再生長、および非無音サンプルを持つことを検証します。
    /// </summary>
    [Fact]
    public void GenerateShutterWav_ReturnsValidPcmWaveWithNonSilentAudio()
    {
        byte[] wav = ShutterSoundWaveGenerator.GenerateShutterWav();

        int expectedSamples = (ShutterSoundWaveGenerator.SampleRate * ShutterSoundWaveGenerator.DurationMilliseconds) / 1000;
        int expectedDataSize = expectedSamples * ShutterSoundWaveGenerator.Channels * (ShutterSoundWaveGenerator.BitsPerSample / 8);

        Assert.Equal(ShutterSoundWaveGenerator.WavHeaderSize + expectedDataSize, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(36 + expectedDataSize, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4, 4)));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2)));
        Assert.Equal(ShutterSoundWaveGenerator.Channels, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2)));
        Assert.Equal(ShutterSoundWaveGenerator.SampleRate, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4)));
        Assert.Equal(ShutterSoundWaveGenerator.BitsPerSample, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34, 2)));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(expectedDataSize, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40, 4)));

        bool hasNonZeroSample = false;
        for (int offset = ShutterSoundWaveGenerator.WavHeaderSize; offset < wav.Length; offset += 2)
        {
            if (BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(offset, 2)) != 0)
            {
                hasNonZeroSample = true;
                break;
            }
        }

        Assert.True(hasNonZeroSample);
    }
}
