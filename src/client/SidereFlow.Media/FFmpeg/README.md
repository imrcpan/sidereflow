# SidereFlow.Media.FFmpeg

FFmpeg 原生 C API 的 C# 托管包装层，专门用于**音频解码与重采样**。基于 `FFmpeg.AutoGen` 8.1.0（C# 绑定）和 `FFmpeg.GPL`（原生动态库）。

---

## 前置知识：FFmpeg 核心概念

在理解本命名空间之前，需要先了解 FFmpeg 提供的几个核心 C 语言数据结构及其用途。如果你已经熟悉 FFmpeg，可以跳过本节。

### 媒体文件是一个"容器"

一个 `.mp4`、`.mp3` 或 `.wav` 文件并不是一个单一的数据块，而是一个**容器（container）**——它内部封装了多条**流（stream）**。比如一个 `.mp4` 通常包含一条视频流和一条音频流，每条流都有自己的**编解码器（codec）**来压缩和解压数据。

FFmpeg 用 `AVFormatContext` 来表示这个容器。打开文件后，可以通过它读取每一条流的信息，也可以从文件中逐个读取**压缩数据包**。

### 压缩包 vs 原始帧

编解码器的工作方式是将原始音频采样压缩成一个个**数据包（packet）**。反过来，解码时再把每个数据包还原为**原始帧（frame）**。

- **`AVPacket`**（压缩包）——从文件中读出的编码数据，是压缩后的字节块。一个包解码后可能产生一个或多个原始帧。
- **`AVFrame`**（原始帧）——解码后的无压缩数据。对于音频来说，一帧包含：实际采样值、采样数量、采样格式（如 16 位整型 / 32 位浮点）、声道布局和采样率。

### 解码流程

FFmpeg 的解码 API 是**推-拉模型**（push-pull）：

1. `avcodec_send_packet` 把一个压缩包**推送**给解码器。
2. `avcodec_receive_frame` 从解码器**拉取**一个或多个解码后的原始帧。

解码器内部有缓冲区，所以一个包可能不立即产出帧（返回 `EAGAIN`），也可能一个包产出多帧。推和拉需要配合循环使用。

FFmpeg 用 `AVCodecContext` 来表示解码器实例，它持有解码器的状态、参数和缓冲区。

### 音频重采样

解码后得到的原始音频数据，其采样率（如 44100Hz）、声道数（如单声道/立体声）和采样格式（如 16 位整型）取决于源文件，不一定符合程序的使用需求。**重采样**就是将这些参数转换为目标格式的过程。

FFmpeg 用 `SwrContext`（Software Resample Context）来执行重采样。它接收一帧原始音频，输出另一帧参数不同的原始音频。

---

## 设计原则

### 1. 优先性能

所有类直接持有原生指针（`unsafe`），热路径（解码循环）中没有中间抽象层。每个托管包装对象本质上是一个围绕 C 指针的 RAII 句柄。

### 2. 最小化校验

参数边界检查和空指针判断优先由调用方负责。本层只保留**调用方无法合理检查**的校验（例如 FFmpeg API 的返回值错误码）。

具体来说：
- `FFmpegFormatContext` 不检查 `filepath` 是否为空——调用方 `AudioDecoderPullReader` 在构造时就做了参数校验。
- `FFmpegAudioBuffer.CopyToManaged` 检查 `sampleCount <= 0`——因为 `swr_convert` 在 drain 路径下可以合法返回 0（重采样器内无积压数据），此时若不加判断直接调用 `av_samples_get_buffer_size(0)` 将返回 `EINVAL`。这不是上游错误，而是 FFmpeg API 的正常行为，必须在此处防御。

### 3. 幂等释放

每个持有原生资源的类型都实现 `IDisposable`。`Dispose` 方法由 `private bool disposed` 保护，可被多次安全调用。对外通过只读属性 `Disposed` 暴露释放状态。

### 4. 统一错误处理

所有 FFmpeg 返回值通过 `FfmpegError` 静态工具类处理。负数返回值被翻译为 `FFmpegException`，其中包含 `av_strerror` 获取的人类可读错误信息。

---

## 类型详解

### `FFmpegFormatContext` — 容器/文件上下文

**包装对象**：`AVFormatContext*`

这是音频解码的入口。它负责：

1. **打开媒体文件**——调用 `avformat_open_input`，FFmpeg 自动检测文件格式（MP3、WAV、AAC 等）并读取文件头。
2. **读取流信息**——调用 `avformat_find_stream_info`，扫描文件以获取每条流的编码参数（采样率、声道数、码率等）。此步骤可能读取一部分文件内容来探测流的属性。
3. **寻找最佳音频流**——通过 `FindBestAudioStream` 调用 `av_find_best_stream`，让 FFmpeg 自动选择文件中质量最好的音频流，同时返回对应的解码器指针。
4. **读取压缩包**——通过 `ReadFrame` 调用 `av_read_frame`，从文件中读取下一个压缩数据包。

**异常安全**：构造函数中，若 `avformat_find_stream_info` 失败（例如文件损坏），会在异常传播前调用 `avformat_close_input` 关闭已打开的文件句柄，防止句柄泄漏。

### `FFmpegCodecContext` — 解码器上下文

**包装对象**：`AVCodecContext*`

代表一个已配置的音频解码器实例。它负责：

1. **分配解码器上下文**——`avcodec_alloc_context3` 为指定解码器分配并初始化上下文结构体。
2. **应用流参数**——通过 `ApplyCodecParameters` 调用 `avcodec_parameters_to_context`，将容器中读到的编码参数（采样格式、采样率、声道布局等）复制到解码器上下文中。
3. **补充声道布局**——`EnsureAudioChannelLayout` 检查解码器的声道布局是否有效。如果 `av_channel_layout_check` 返回无效（例如某些格式不会在流中显式写下声道布局），则通过 `av_channel_layout_default` 根据声道数给出默认布局。这是上游调用方无法预知的边界情况。
4. **打开解码器**——`Open` 调用 `avcodec_open2`，初始化解码器内部状态并分配工作缓冲区。
5. **推包**——`SendPacket` 将压缩包送入解码器。传入 `null` 表示冲刷（flush）信号，通知解码器不再有新数据，使其输出内部缓冲的剩余帧。
6. **拉帧**——`ReceiveFrame` 从解码器取出一个解码后的原始帧。

**关键属性**：`ChannelLayout`、`SampleFormat`、`SampleRate` 直接读取解码器上下文结构体中的字段，供下游重采样器使用。

### `FFmpegPacket` — 压缩数据包

**包装对象**：`AVPacket*`

最简单也最关键的包装类之一。它负责：

1. **分配包**——`av_packet_alloc` 分配一个空的 `AVPacket` 结构体。
2. **释放内部缓冲区**——`Unref` 调用 `av_packet_unref`，释放包中持有的压缩数据缓冲区引用。在每次 `ReadFrame` 和 `SendPacket` 之间需要 `Unref`，否则会造成内部缓冲区的内存泄漏。
3. **释放包本身**——`Dispose` 调用 `av_packet_free`，先 `Unref` 再释放 `AVPacket` 结构体本身。参数传递局部变量 `ptr` 的地址，`av_packet_free` 会将其置零（该字段为 `readonly`，不能被改变，但局部变量可以被清零，从而在 `Dispose` 后避免意外重用）。

### `FFmpegFrame` — 解码后的原始音频帧

**包装对象**：`AVFrame*`

持有解码器输出的无压缩音频数据。它负责：

1. **分配帧**——`av_frame_alloc` 分配一个空的 `AVFrame`。
2. **释放数据缓冲区**——`Unref` 调用 `av_frame_unref`，释放帧中持有的原始音频数据缓冲区。每帧处理完后必须 `Unref`。
3. **释放帧本身**——`Dispose` 调用 `av_frame_free`，先 `Unref` 再释放 `AVFrame` 结构体本身。

**关键属性**：`SampleCount`（本帧包含的每声道采样数）、`SampleFormat`（采样格式枚举）、`SampleRate`（采样率）、`ChannelLayout`（声道布局）——这些信息供重采样器确定输入格式。

### `FFmpegSwrContext` — 音频重采样器

**包装对象**：`SwrContext*`

这是连接"解码器输出"和"应用层消费"之间的桥梁。它负责：

1. **创建重采样上下文**——构造函数中先通过 `av_channel_layout_default` 构建目标的声道布局，然后调用 `swr_alloc_set_opts2` 创建重采样上下文并一次性设置全部转换参数（输入/输出的声道布局、采样格式、采样率）。
2. **初始化**——`swr_init` 初始化重采样器内部状态，分配必要的缓冲区。
3. **逐帧转换**——`Convert` 接收解码后的 `FFmpegFrame`，先通过 `swr_get_out_samples` 估算输出的采样数量，再分配一个原生音频缓冲区（`FFmpegAudioBuffer`），然后调用 `swr_convert` 执行重采样，最后将结果拷贝为托管 `byte[]`。
4. **冲刷尾帧**——`Drain` 在到达流末尾时调用，以 `null` 作为输入调用 `swr_convert`，让重采样器输出其内部缓冲区中的剩余数据。用于处理重采样器内部滤波延迟，确保不丢失末尾的几个采样。
5. **资源清理**——构造函数的 `finally` 块通过 `av_channel_layout_uninit` 释放临时创建的声道布局结构体。`Dispose` 调用 `swr_free` 释放重采样上下文。

> **已知性能权衡**：`Convert` 和 `Drain` 每次都分配新的 `byte[]` 返回给调用方，在解码热路径上会产生持续的 GC 压力。这是当前架构为了接口简洁所做的取舍。未来若需优化，可让调用方传入 `Span<byte>` 目标缓冲区以消除分配。

### `FFmpegAudioBuffer` — 原生音频样本缓冲区

**包装对象**：`byte**`（指向样本数据指针数组）

这是一个内部辅助类，负责管理 FFmpeg 原生分配的音频样本缓冲区。它负责：

1. **分配**——调用 `av_samples_alloc_array_and_samples`，一次性分配**指针数组**和**实际样本数据缓冲区**。分配后的内存布局为：`pointer` 是一个指针数组，`pointer[0]` 指向实际的连续样本数据。
2. **测量缓冲区大小**——`GetBufferSize` 调用 `av_samples_get_buffer_size`，根据声道数、采样数和采样格式计算实际占用的字节数，同时更新内部的 `lineSize`。
3. **拷贝到托管内存**——`CopyToManaged` 将原生缓冲区中的数据通过 `Marshal.Copy` 复制为一个托管 `byte[]`。**特别注意**：`sampleCount <= 0` 时直接返回空数组——因为 `swr_convert` 在 drain 阶段可能返回 0（表示重采样器内无剩余数据），若直接传入 0 给 `av_samples_get_buffer_size` 会导致 `EINVAL` 错误。
4. **释放**——`Dispose` 先手动 `av_free(pointer[0])` 释放实际数据缓冲区，再 `av_freep(&ptr)` 释放指针数组本身。两步释放的原因是 `av_samples_alloc_array_and_samples` 使用了**两级分配**（外层是指针数组，内层是数据缓冲区），而 `av_freep` 只释放传入的指针，不会递归释放指针指向的内容。

> **关于 `readonly` 指针字段**：`pointer` 字段是 `readonly`，`Dispose` 中将 `ptr`（局部变量）传给 `av_freep`，`av_freep` 将 `ptr` 清零但不影响原始的 `pointer` 字段。`pointer` 在释放后仍指向已释放的内存地址，但这是安全的，因为 `disposed` 标志会阻止任何后续操作访问该指针。

### `FfmpegError` — 错误码处理工具

**核心职责**：将 FFmpeg 的整数错误码体系映射为 .NET 的异常体系。

FFmpeg 的大部分函数返回 `int`，负数表示错误，非负数表示成功。这个类的三个关键方法：

| 方法 | 作用 |
|---|---|
| `ThrowIfError` | 如果 `errorCode < 0`，构造 `FFmpegException` 并抛出，错误信息通过 `av_strerror` 获取。可选附加上下文（如 "open audio source 'path/to/file'"）。 |
| `IsEndOfFile` | 判断错误码是否等于 `AVERROR_EOF`，表示文件流已读完。 |
| `IsAgain` | 判断错误码是否等于 `EAGAIN`，表示当前操作需要更多输入数据才能继续。 |

`GetErrorMessage` 使用 `stackalloc` 在栈上分配 1024 字节的缓冲区，调用 `av_strerror` 获取错误码的可读描述。需要注意的是 FFmpeg 官方建议的缓冲区大小是 `AV_ERROR_MAX_STRING_SIZE`（64 字节），1024 是远大于此值的设计。

### `FFmpegException` — 异常类型

命名空间中**唯一 `public` 的类型**（其余均为 `internal`），这使得上游可以精确捕获 FFmpeg 相关的异常。它携带 `ErrorCode`（FFmpeg 原始错误码），并具有四个构造函数重载以覆盖常见的异常场景。

> **已知问题**：文件名是 `FFmpegExpection.cs`（拼写缺少 `i`），与类名 `FFmpegException` 不一致。

---

## 完整数据流

下图展示了一次音频解码的完整路径：

```
文件路径 ──► FFmpegFormatContext
                 │
                 │ avformat_open_input + avformat_find_stream_info（打开文件，读取流信息）
                 │ av_find_best_stream（定位最佳音频流 + 获取解码器）
                 ▼
          AVCodec* ──────► FFmpegCodecContext
                               │
                               │ avcodec_alloc_context3（分配解码器上下文）
                               │ ApplyCodecParameters（复制流参数到解码器）
                               │ EnsureAudioChannelLayout（补全声道布局）
                               │ avcodec_open2（打开解码器）
                               ▼
                         【解码循环开始】
                               │
                  ┌────────────┼────────────┐
                  ▼            ▼            ▼
          FFmpegFormatContext  FFmpegPacket  FFmpegFrame
           .ReadFrame           (复用)        (复用)
                  │
                  │ av_read_frame 读出一个压缩包
                  ▼
            FFmpegPacket ──► FFmpegCodecContext.SendPacket（送入解码器）
                                  │
                                  │ avcodec_receive_frame
                                  ▼
                            FFmpegFrame ──► FFmpegSwrContext.Convert
                                                │
                                                │ swr_get_out_samples（估算输出大小）
                                                │ FFmpegAudioBuffer（分配原生缓冲区）
                                                │ swr_convert（执行重采样）
                                                │ CopyToManaged（拷贝为 byte[]）
                                                ▼
                                             byte[]（交付给调用方）
```

### 步骤详解

1. **打开文件并定位流**——`FFmpegFormatContext` 构造时打开媒体文件、扫描流信息。调用方通过 `FindBestAudioStream` 获取"文件中最优音频流"的索引以及对应的解码器指针 `AVCodec*`。

2. **初始化解码器**——用上一步得到的解码器指针创建 `FFmpegCodecContext`，应用流参数，补全声道布局，打开解码器。

3. **解码循环**（由上层 `AudioDecoderPullReader` 驱动）：
   - `formatContext.ReadFrame(packet)` —— 从文件中读出一个压缩包。
   - `codecContext.SendPacket(packet)` —— 将压缩包推入解码器。
   - `codecContext.ReceiveFrame(frame)` —— 从解码器拉取一个解码后的原始帧。
   - `resampleContext.Convert(frame)` —— 将原始帧重采样为目标的采样率/声道/格式，输出托管 `byte[]`。

4. **流结束处理**——当 `ReadFrame` 返回 `AVERROR_EOF` 时，表示文件已读完。此时需要向解码器发送 `null` 包（冲刷信号），解码器会输出内部缓冲的剩余帧。之后调用 `resampleContext.Drain()` 将重采样器内部缓冲的剩余采样也输出完毕。

---

## 消费者

本命名空间的主要消费者是 `AudioDecoderPullReader`（位于 `SidereFlow.Media.Audio` 命名空间），它将 FFmpeg 的**推-拉解码模型**封装为一个简洁的**拉取式 API**（`ReadInto(Span<byte>)`），供应用层直接使用。

测试代码位于 `SidereFlow.Media.Tests.FFmpeg` 命名空间，覆盖了各个 wrapper 类的关键路径。

---

## 依赖

| 包 | 版本 | 说明 |
|---|---|---|
| `FFmpeg.AutoGen` | 8.1.0 | FFmpeg C API 的 C# 自动生成绑定，提供 `ffmpeg.*` 函数入口 |
| `FFmpeg.GPL` | 20260528.1.0 | FFmpeg 原生动态库（Linux `.so` / Windows `.dll`） |

原生库路径可在运行时通过 `ffmpeg.RootPath` 指定，由上层 `AudioDecoderPullReader` 在构造时设置。

项目通过 `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` 启用 `unsafe` 代码编译，目标框架为 `net9.0`。
