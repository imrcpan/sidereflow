namespace SidereFlow.Playback.Decode;

internal class DecoderState
{
    public bool InputExhausted { get; set; }
    public bool FlushPacketSent { get; set; }
    public bool EndOfStream { get; set; }
    
    public void Reset()
    {
        InputExhausted = false;
        FlushPacketSent = false;
        EndOfStream = false;
    }
}
