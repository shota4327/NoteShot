using System.Buffers.Binary;
using System.Text;

namespace NoteShot.Services;

/// <summary>
/// 外部音声ファイルに依存せず、オフラインでカメラシャッター風の PCM WAV バイナリを生成する純粋クラスです。
/// </summary>
public static class ShutterSoundWaveGenerator
{
    /// <summary>WAV 音声のサンプリング周波数（Hz）。</summary>
    public const int SampleRate = 44100;

    /// <summary>WAV 音声の量子化ビット数。</summary>
    public const short BitsPerSample = 16;

    /// <summary>WAV 音声のチャンネル数（モノラル）。</summary>
    public const short Channels = 1;

    /// <summary>生成するシャッター音の再生時間（ミリ秒）。</summary>
    public const int DurationMilliseconds = 80;

    /// <summary>標準 PCM WAV ヘッダーサイズ（バイト）。</summary>
    public const int WavHeaderSize = 44;

    /// <summary>
    /// カメラの機械式シャッター（先幕・後幕の 2 段クリック）を模した WAV バイト配列を生成します。
    /// </summary>
    /// <returns>RIFF/WAVE 形式の有効な WAV データ。</returns>
    public static byte[] GenerateShutterWav()
    {
        int sampleCount = (SampleRate * DurationMilliseconds) / 1000;
        int dataSize = sampleCount * Channels * (BitsPerSample / 8);
        byte[] buffer = new byte[WavHeaderSize + dataSize];

        WriteWavHeader(buffer, dataSize);
        WriteShutterSamples(buffer, sampleCount);
        return buffer;
    }

    private static void WriteWavHeader(byte[] buffer, int dataSize)
    {
        int byteRate = SampleRate * Channels * (BitsPerSample / 8);
        short blockAlign = (short)(Channels * (BitsPerSample / 8));

        Encoding.ASCII.GetBytes("RIFF", buffer.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4, 4), 36 + dataSize);
        Encoding.ASCII.GetBytes("WAVE", buffer.AsSpan(8, 4));
        Encoding.ASCII.GetBytes("fmt ", buffer.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(20, 2), 1);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(22, 2), Channels);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(24, 4), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(28, 4), byteRate);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(32, 2), blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(34, 2), BitsPerSample);
        Encoding.ASCII.GetBytes("data", buffer.AsSpan(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(40, 4), dataSize);
    }

    private static void WriteShutterSamples(byte[] buffer, int sampleCount)
    {
        // 決定的な擬似乱数シードを用いて安定したシャッタークリック音を生成する
        uint seed = 0x5EED1234u;
        int secondClickStartSample = (SampleRate * 28) / 1000;

        for (int i = 0; i < sampleCount; i++)
        {
            double noise = NextPseudoRandomSigned(ref seed);
            double sampleValue = ComputeFirstClick(i, noise) + ComputeSecondClick(i - secondClickStartSample, noise);
            double clamped = Math.Clamp(sampleValue * 0.45, -1.0, 1.0);
            short pcm = (short)Math.Round(clamped * short.MaxValue);

            BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(WavHeaderSize + (i * 2), 2), pcm);
        }
    }

    private static double ComputeFirstClick(int sampleIndex, double noise)
    {
        double t = sampleIndex / (double)SampleRate;
        double envelope = Math.Exp(-t * 240.0);
        double body = Math.Sin(2.0 * Math.PI * 1900.0 * t) * 0.4 + Math.Sin(2.0 * Math.PI * 420.0 * t) * 0.25;
        return envelope * ((noise * 0.65) + body);
    }

    private static double ComputeSecondClick(int offsetSample, double noise)
    {
        if (offsetSample < 0)
        {
            return 0.0;
        }

        double t = offsetSample / (double)SampleRate;
        double envelope = Math.Exp(-t * 170.0);
        double body = Math.Sin(2.0 * Math.PI * 1450.0 * t) * 0.35 + Math.Sin(2.0 * Math.PI * 310.0 * t) * 0.2;
        return envelope * ((noise * 0.55) + body) * 0.8;
    }

    private static double NextPseudoRandomSigned(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return ((state & 0xFFFFu) / 32767.5) - 1.0;
    }
}
