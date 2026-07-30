
- 默认音频封面
- playlist
- 自动播放选项 单曲循环/...
- 配置
- 小窗
- 左下角
- colorful mode
- webdav playlist
- webdav sync
- MV play
- MV 小窗歌词截取
- bin ffmpeg pack
- bin sdl pack
- win close hide 逻辑 (托盘图标)

| 文件               | 是否需要 | 用途                                                          |
|------------------|------|-------------------------------------------------------------|
| avcodec-62.dll   | ✔    | 编码/解码，几乎所有音视频都依赖                                            |
| avformat-62.dll  | ✔    | 打开 MP3、FLAC、MP4、MKV 等容器                                     |
| avutil-60.dll    | ✔    | 基础工具库，所有模块都会依赖                                              |
| swresample-6.dll | ✔    | 音频重采样、格式转换（例如 float→s16、48k→44.1k）                          |
| swscale-9.dll    | △    | 视频缩放、像素格式转换。纯音频播放器一般不用                                      |
| avfilter-11.dll  | △    | 使用 filter graph（如 loudnorm、equalizer、volume、aresample 等）才需要 |
| avdevice-62.dll  | △    | 摄像头、麦克风、桌面采集等输入输出设备。播放本地音乐通常不用                              |
| ffmpeg.exe       | ✘    | 命令行工具，不是运行库                                                 |
| ffplay.exe       | ✘    | 播放器示例程序                                                     |
| ffprobe.exe      | ✘    | 元数据分析工具                                                     |

