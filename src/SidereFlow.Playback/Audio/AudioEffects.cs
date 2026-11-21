using SidereFlow.Effects;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Audio;

internal class AudioEffects
{
    private readonly AudioDecoder decoder;

    private PcmFormat PcmFormat
        => decoder.PcmOutputFormat;

    public bool IsEndOfStream
        => decoder.IsEndOfStream;

    private readonly byte[] tailBuffer;
    private int tailBufferBytes = 0;

    private readonly int blockAlign;

    private readonly EffectManager effectManager;
    public EffectManager EffectManager => effectManager;

    private static readonly Logger logger = Logger.GetDefault();

    public AudioEffects(AudioDecoder decoder)
    {
        if (decoder.PcmOutputFormat.SampleFormat != PcmSampleFormat.F32)
            throw new ArgumentException("AudioEffect only supports F32 PCM format.");
        this.decoder = decoder;
        blockAlign = decoder.PcmOutputFormat.BlockAlign;
        tailBuffer = new byte[decoder.PcmOutputFormat.BlockAlign];
        effectManager = new EffectManager(PcmFormat.SampleRate, PcmFormat.Channels);
    }

    private readonly PerfItem perfDecoderReadAligned = PerfMeasurer.Get(
        "SidereFlow.Playback.Audio.DecoderReadAligned");

    private int DecoderReadAligned(Span<byte> dest)
    {
        var returnBytes = 0;
        perfDecoderReadAligned.Start();
        try
        {
            tailBuffer.AsSpan(0, tailBufferBytes).CopyTo(dest);
            var destRemain = dest.Slice(tailBufferBytes);
            var decoderReadBytes = decoder.Read(destRemain);
            var totalBytes = tailBufferBytes + decoderReadBytes;
            if (totalBytes < blockAlign)
            {
                returnBytes = 0;
                return 0;
            }
            var newTailBytes = totalBytes % blockAlign;
            if (newTailBytes == 0)
            {
                tailBufferBytes = 0;
                returnBytes = totalBytes;
                return totalBytes;
            }
            tailBufferBytes = newTailBytes;
            var bodyBytes = totalBytes - newTailBytes;
            dest.Slice(bodyBytes, newTailBytes)
                .CopyTo(tailBuffer.AsSpan(0, newTailBytes));
            returnBytes = bodyBytes;
            return bodyBytes;
        }
        finally
        {
            perfDecoderReadAligned.End();
            if (returnBytes % blockAlign != 0)
                throw new Exception("DecoderReadAligned unexpected get unaligned return.");
        }
    }

    private bool effectManagerDisabled = false;
    private int effectManagerErrorCount = 0;

    public int ReadAligned(Span<byte> dest)
    {
        if (dest.Length < blockAlign)
            throw new ArgumentException();
        var length = DecoderReadAligned(dest);
        if (effectManagerDisabled)
            return length;
        try
        {
            effectManager.ProcessAligned(dest.Slice(0, length));
        }
        catch (Exception ex)
        {
            logger.Fatal($"EffectManager Error: {ex}");
            effectManagerErrorCount += 1;
            if (effectManagerErrorCount >= 3)
            {
                effectManagerDisabled = true;
                logger.Fatal("EffectManager Error: Too many errors. Effects is disabled.");
            }
        }
        return length;
    }

    public void Seek(TimeSpan time)
    {
        effectManager.Seek(time);
        decoder.Seek(time);
    }

    public void Dispose()
    {
        decoder.Dispose();
    }
}
