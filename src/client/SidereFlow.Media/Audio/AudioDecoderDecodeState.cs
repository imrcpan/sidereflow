namespace SidereFlow.Media.Audio;

internal sealed class AudioDecoderDecodeState
{
    public bool InputExhausted { get; set; }

    public bool FlushPacketSent { get; set; }

    public bool EndOfStream { get; set; }
}
