namespace SidereFlow.Media.Audio;

internal class DecodeState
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
