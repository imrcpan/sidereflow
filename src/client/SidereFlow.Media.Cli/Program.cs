using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

AudioPlayer.SetFFmpegPath();
AudioPlayer.SubsystemInit();

var devices = AudioPlayer.ScanDevices();

var index = 0;

foreach (var device in devices)
{
    Console.WriteLine($"audio device {index}: {device}");
    index++;
}

if (devices.Length < 1 || devices[0] == null)
{
    throw new Exception("No audio devices found.");
}

var useDevice = devices[0] ?? throw new Exception("No audio devices found.");

const string testAudioPath = "D:/Music/Music Dev Test/《Scarborough Fair》斯卡布罗集市.flac";

Console.WriteLine($"use audio device 0: {devices[0]}");
Console.WriteLine($"use test audio: {testAudioPath}");

var player = new AudioPlayer(testAudioPath, null, useDevice);

player.Start();

while (true)
{
    Task.Delay(100).Wait();
}
