using SidereFlow.Media.Audio;

var devices = AudioPlayer.ScanDevices();

var index = 0;

foreach (var device in devices)
{
    Console.WriteLine($"audio device {index}: {device}");
    index++;
}
