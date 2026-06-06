using SidereFlow.Media.Audio;

namespace SidereFlow.Core;

public class SidereFlowCore
{
    public async Task Init()
    {
        AudioPlayer.SetFFmpegPath();
        AudioPlayer.SubsystemInit();
    }

    public void Dispose()
    {
        AudioPlayer.SubsystemQuit();
    }
}
