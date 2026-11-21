# AudioDecoder 架构详解

本文档逐字段、逐函数解读 `AudioDecoderCore`（解码引擎）和 `AudioDecoder`（高层封装），作为正式版开发的参考。

---

## 目录

1. [整体架构](#整体架构)
2. [数据类型](#数据类型)
3. [AudioDecoderCore — 解码引擎](#audiodecoderpullreader--解码引擎)
   - [FFmpeg 包装器字段](#ffmpeg-包装器字段)
   - [状态字段](#状态字段)
   - [构造函数](#构造函数)
   - [ReadInto](#readinto)
   - [CopyFromPending](#copyfrompending)
   - [TryDecodeNextChunk](#trydecodenextchunk)
   - [TryReadAndSendPacket](#tryreadandsendpacket)
   - [Dispose](#dispose)
4. [AudioDecoder — 高层封装](#audiodecoderexample2--高层封装)
   - [字段与构造](#字段与构造)
   - [ReadFrames / ReadBytes](#readframes--readbytes)
   - [EnsureBufferCapacity](#ensurebuffercapacity)
5. [调用关系图](#调用关系图)
6. [完整解码管线（FFmpeg 视角）](#完整解码管线ffmpeg-视角)
7. [正式版开发注意事项](#正式版开发注意事项)

---

## 整体架构

```
AudioDecoder (public, 高层 API)
  └─ AudioDecoderCore (internal, 解码引擎)
       ├─ FFmpegFormatContext   →  avformat_open_input / av_read_frame
       ├─ FFmpegCodecContext    →  avcodec_send_packet / avcodec_receive_frame
       ├─ FFmpegPacket          →  AVPacket 包装
       ├─ FFmpegFrame           →  AVFrame 包装
       └─ FFmpegSwrContext      →  swr_convert (重采样)
```

`AudioDecoderCore` 是**拉模型（Pull Model）**：调用方按需调用 `ReadInto(Span<byte>)` 拉取指定字节数的 PCM 数据，内部自动处理解封装、解码、重采样。

---

## 数据类型

### AudioDecoderOutputFormat

```csharp
public readonly record struct AudioDecoderOutputFormat(
    int SampleRate,         // 输出采样率，如 48000
    int Channels,           // 输出通道数，如 2
    AVSampleFormat SampleFormat,  // 输出采样格式，如 AV_SAMPLE_FMT_S16
    int BytesPerSample)     // 单样本字节数（按单通道计），av_get_bytes_per_sample 计算
{
    public int BlockAlign => Channels * BytesPerSample;
    // BlockAlign = 帧对齐单位。例如 48000Hz / stereo / S16 → 2 × 2 = 4 bytes
}
```

**作用**：描述解码输出的 PCM 格式。`BlockAlign` 是所有读取操作的字节对齐单位——每次 `ReadInto` 的 `destination` 长度必须是 `BlockAlign` 的整数倍。

### AudioDecoderChunk

```csharp
public readonly record struct AudioDecoderChunk(
    byte[] Buffer,          // 数据缓冲区（可能被复用，见 Example2）
    int Offset,             // 有效数据在 Buffer 中的起始偏移
    int Length,             // 有效数据长度（字节）
    bool IsEndOfStream)     // 是否已到达流末尾
{
    public ReadOnlyMemory<byte> Memory => Buffer.AsMemory(Offset, Length);
    public static AudioDecoderChunk EndOfStream { get; } = new(Array.Empty<byte>(), 0, 0, true);
}
```

**作用**：一次解码读取的结果。注意 `Buffer` 可能被下次调用复用（`Example2` 的行为），消费者如需要长期持有应拷贝。

---

## AudioDecoderCore — 解码引擎

`internal sealed unsafe class`，实现 `IDisposable`。整个类的核心职责：将任意格式的音频文件解码并重采样为指定的 PCM 格式，以拉模型对外提供 `ReadInto`。

### FFmpeg 包装器字段

| 字段 | 类型 | 作用 |
|------|------|------|
| `formatContext` | `FFmpegFormatContext` | 封装 `AVFormatContext*`，负责文件打开、读取 packet |
| `codecContext` | `FFmpegCodecContext` | 封装 `AVCodecContext*`，负责解码器初始化、send/receive |
| `packet` | `FFmpegPacket` | 封装 `AVPacket*`，复用同一实例读包 |
| `frame` | `FFmpegFrame` | 封装 `AVFrame*`，复用同一实例接收解码帧 |
| `resampleContext` | `FFmpegSwrContext` | 封装 `SwrContext*`，将解码帧转为目标格式 |
| `audioStreamIndex` | `int` | 文件中音频流的 index，用于过滤非音频 packet |

设计要点：
- 所有 FFmpeg 对象在构造时**一次性创建**，`Dispose` 时统一释放。
- `packet` 和 `frame` **复用同一实例**——每次 `av_read_frame`/`avcodec_receive_frame` 覆盖写入，而不是每次 new。这是 FFmpeg 的标准用法以避免频繁分配。

### 状态字段

| 字段 | 类型 | 初始值 | 含义 |
|------|------|--------|------|
| `pendingBuffer` | `byte[]` | `Array.Empty<byte>()` | 已解码但尚未被调用方取走的 PCM 缓冲 |
| `pendingOffset` | `int` | `0` | 下次读取在 `pendingBuffer` 中的起始位置 |
| `pendingLength` | `int` | `0` | `pendingBuffer` 中有效数据的长度 |
| `inputExhausted` | `bool` | `false` | 文件中所有 packet 已读完并送入解码器 |
| `flushPacketSent` | `bool` | `false` | 已向解码器发送过 flush 信号（null packet） |
| `endOfStream` | `bool` | `false` | 文件已读完且解码器已排空 |
| `disposed` | `bool` | `false` | 是否已释放 |

**pending buffer 机制**：

```
解码器产出 4096 bytes → pendingBuffer
调用方第一次 ReadInto(1024) → 返回 1024，pendingOffset=1024，还有 3072
调用方第二次 ReadInto(1024) → 返回 1024，pendingOffset=2048，还有 2048
...
消耗完后 pendingOffset >= pendingLength → 重置为空，触发下次解码
```

这是典型的生产者-消费者模式：解码器是生产者，`ReadInto` 是消费者。pending buffer 起到缓冲解耦作用。

### 构造函数

```csharp
public AudioDecoderCore(
    string filepath,           // 音频文件路径
    int outputSampleRate,      // 目标采样率
    int outputChannels,        // 目标通道数
    AVSampleFormat outputSampleFormat,  // 目标采样格式
    string? ffmpegRootPath)    // FFmpeg 原生库路径，null 则依赖系统默认
```

**执行流程**：

```
1. 参数校验
   ├─ filepath 非空
   ├─ outputSampleRate > 0
   └─ outputChannels > 0

2. FFmpeg 库路径设置
   └─ 非空时设置 ffmpeg.RootPath

3. 输出格式校验
   └─ av_get_bytes_per_sample(outputSampleFormat) > 0

4. 初始化（临时变量 + try-catch，保证失败时正确清理）
   ├─ new FFmpegFormatContext(filepath)
   │   ├─ avformat_open_input     → 打开文件
   │   └─ avformat_find_stream_info → 读取流信息
   │
   ├─ FindBestAudioStream(out codec)
   │   └─ av_find_best_stream(..., AVMEDIA_TYPE_AUDIO, ...)
   │
   ├─ new FFmpegCodecContext(codec)
   │   ├─ avcodec_alloc_context3       → 分配解码上下文
   │   ├─ ApplyCodecParameters           → avcodec_parameters_to_context
   │   ├─ EnsureAudioChannelLayout       → 补全声道布局
   │   └─ Open                           → avcodec_open2
   │
   ├─ new FFmpegPacket()             → av_packet_alloc
   ├─ new FFmpegFrame()              → av_frame_alloc
   ├─ new FFmpegSwrContext(...)       → swr_alloc_set_opts2 + swr_init
   │
   └─ OutputFormat = new AudioDecoderOutputFormat(...)

5. catch 块：清理已创建的部分，重抛异常
```

**关键设计 — 临时变量 + 所有权转移**：

```csharp
FFmpegFormatContext? createdFormatContext = null;  // 临时变量
// ...
createdFormatContext = new FFmpegFormatContext(filepath);  // 逐步构造
// ... 只有全部成功后：
formatContext = createdFormatContext;  // 一次性转移给 readonly 字段
```

这保证了：要么全部初始化成功，要么 `catch` 块清理所有已创建对象，不会出现半初始化状态。

### ReadInto

```csharp
public int ReadInto(Span<byte> destination)
```

**作用**：将解码后的 PCM 数据填入 `destination`，返回实际填入的字节数。返回值可能小于 `destination.Length`（已到流末尾），也可能为 0。

**执行流程**：

```
1. ThrowIfDisposed()
2. destination.Length == 0 → return 0
3. 校验 destination.Length % BlockAlign == 0（帧对齐）
4. 循环填充：
   while (totalWritten < destination.Length)
   {
       // 步骤1: 先消耗 pending buffer
       totalWritten += CopyFromPending(destination[totalWritten..]);
       if (够用了) break;

       // 步骤2: pending 不够，解码下一块
       if (!TryDecodeNextChunk())
           break;  // 解不出更多数据
   }
5. return totalWritten
```

**帧对齐约束**：`destination.Length` 必须是 `BlockAlign` 的整数倍。这保证每次读取的数据正好包含完整采样，不会有"半帧"数据。

### CopyFromPending

```csharp
private int CopyFromPending(Span<byte> destination)
```

**作用**：将 `pendingBuffer` 中未消耗的数据拷贝到 `destination`，更新 `pendingOffset`。如果 pending 消耗完毕，重置 `pendingBuffer` 为空数组（释放引用）。

**实现细节**：

```csharp
// 1. 无 pending → 返回 0
if (PendingBytes <= 0) return 0;

// 2. 拷贝 min(目标容量, pending剩余量)
var bytesToCopy = Math.Min(destination.Length, PendingBytes);
pendingBuffer.AsSpan(pendingOffset, bytesToCopy).CopyTo(destination);
pendingOffset += bytesToCopy;

// 3. pending 耗尽 → 复位
if (pendingOffset >= pendingLength)
{
    pendingBuffer = Array.Empty<byte>();  // 释放对 byte[] 的引用
    pendingOffset = 0;
    pendingLength = 0;
}
```

### TryDecodeNextChunk

```csharp
private bool TryDecodeNextChunk()
```

**作用**：从解码器拉取并重采样下一帧数据，写入 `pendingBuffer`。返回 `true` 表示有新数据可用，`false` 表示流已耗尽。

**这是整个解码引擎最复杂的函数**，逻辑如下：

```
while (true)
{
    // ========== 分支1: 尝试从解码器接收帧 ==========
    receiveResult = codecContext.ReceiveFrame(frame);
    //               └─ ffmpeg.avcodec_receive_frame

    if (receiveResult >= 0)  // 成功接收到一帧
    {
        try
        {
            pendingBuffer = resampleContext.Convert(frame);
            //              └─ swr_convert → 重采样为 PCM
            pendingOffset = 0;
            pendingLength = pendingBuffer.Length;
        }
        finally
        {
            frame.Unref();  // ★ 必须释放帧内部引用，否则内存泄漏
            // └─ av_frame_unref
        }

        if (pendingLength > 0) return true;  // 有数据
        continue;  // 帧数据为空（罕见），继续尝试
    }

    // ========== 分支2: 解码器已排空 (EOF) ==========
    if (IsEndOfFile(receiveResult))
    {
        pendingBuffer = resampleContext.Drain();
        //              └─ swr_convert(null, ...) → 冲刷重采样器内部缓冲
        pendingOffset = 0;
        pendingLength = pendingBuffer.Length;

        if (pendingLength > 0) return true;  // 冲刷出最后的数据
        endOfStream = true;
        return false;  // 彻底结束
    }

    // ========== 分支3: 解码器需要新输入 (EAGAIN) ==========
    if (!IsAgain(receiveResult))
        FfmpegError.ThrowIfError(...);  // 非预期错误，直接抛

    // --- 解码器需要输入，尝试供给 packet ---

    // 3a. 文件还有数据 → 读包送入
    if (!inputExhausted)
    {
        if (TryReadAndSendPacket()) continue;  // 成功送入，重试接收
        inputExhausted = true;  // 文件读完
    }

    // 3b. 文件已读完，发送 flush 信号
    if (!flushPacketSent)
    {
        codecContext.SendPacket(null);  // ★ null = flush 信号
        flushPacketSent = true;
        continue;  // 重试接收（解码器可能还有缓存帧）
    }

    // 3c. flush 也发过了，冲刷重采样器
    pendingBuffer = resampleContext.Drain();
    pendingOffset = 0;
    pendingLength = pendingBuffer.Length;

    if (pendingLength > 0) return true;
    endOfStream = true;
    return false;
}
```

**三个关键 FFmpeg 概念**：

1. **EAGAIN**：解码器需要新的输入数据才能继续产出。正常状态，不是错误。

2. **AVERROR_EOF**：解码器内部已排空。注意区分两个层面：
   - 文件层面 EOF：`av_read_frame` 返回 EOF（由 `TryReadAndSendPacket` 处理）
   - 解码器层面 EOF：`avcodec_receive_frame` 返回 EOF（由此处处理）

3. **Flush 机制**：向解码器 `avcodec_send_packet(null)` 后，解码器会将内部缓冲的帧产出（可能有延迟帧），之后 `avcodec_receive_frame` 才返回 EOF。类似地，重采样器 `swr_convert` 在 flush 后调用 `Drain` 来冲刷内部延迟采样。

**解码器状态机**：

```
                      ┌─────────────┐
                      │  ReceiveFrame │
                      └──┬───┬───┬──┘
              >=0 /     │   │   │  EAGAIN
           return true  │   │   │
                        │   │   └────────────┐
                   EOF  │   │                │
                        │   │     inputExhausted? ── no ──→ TryReadAndSendPacket
                        │   │         │ yes
                        │   │    flushPacketSent? ── no ──→ SendPacket(null)
                        │   │         │ yes
                        │   │    resampleContext.Drain()
                        │   │         │
                        │   │    endOfStream = true
                        │   │    return false
                        │   │
                        │   └── 非预期 error → throw
```

**frame.Unref() 为什么在 finally 中**：

`avcodec_receive_frame` 会给 frame 内部 buffer 增加引用。如果 `resampleContext.Convert` 抛异常，不调用 `av_frame_unref` 将导致帧缓冲区引用泄漏。`finally` 保证了无论 Convert 是否成功，帧都被正确释放。

### TryReadAndSendPacket

```csharp
private bool TryReadAndSendPacket()
```

**作用**：从文件读取一个 packet，过滤出音频流，送入解码器。返回 `true` 表示成功送入一个 packet，`false` 表示文件读完了。

```
while (true)
{
    // 1. 读取一个 packet
    readResult = formatContext.ReadFrame(packet);
    //           └─ ffmpeg.av_read_frame

    if (readResult < 0)
    {
        if (IsEndOfFile(readResult))
        {
            packet.Unref();  // ★ EOF 时仍需要 Unref（最后一个 packet 可能为空但已分配）
            return false;
        }
        FfmpegError.ThrowIfError(...);  // 非预期错误
    }

    try
    {
        // 2. 过滤非音频流
        if (packet.pointer->stream_index != audioStreamIndex)
            continue;  // ★ 跳过视频/字幕等非音频 packet

        // 3. 送入解码器
        sendResult = codecContext.SendPacket(packet);
        //           └─ ffmpeg.avcodec_send_packet

        if (IsAgain(sendResult))
            return true;  // 解码器暂时不能接收，上层重试接收端

        FfmpegError.ThrowIfError(...);
        return true;
    }
    finally
    {
        packet.Unref();  // ★ 无论成功与否都释放 packet 内部引用
    }
}
```

**关键点**：

- `av_read_frame` 为每个 packet **分配内部缓冲区**，必须用 `av_packet_unref` 释放，否则泄漏。`finally` 确保无论什么路径（跳过非音频流、SendPacket 抛异常等）都会 Unref。
- **流过滤**：`packet.pointer->stream_index != audioStreamIndex` 跳过非音频 packet。在有视频轨的文件中，会读到视频 packet，必须丢弃。

**SendPacket 为何返回 EAGAIN**：

解码器内部有输入缓冲区限制。如果发送过快超出内部缓冲容量，`avcodec_send_packet` 返回 EAGAIN。此时应先去接收端消费一些帧，腾出空间后再重试发送。这里 `return true` 告诉 `TryDecodeNextChunk`"我成功送了一个 packet 但可能没被接受"，由上层继续循环。

### Dispose

```csharp
public void Dispose()
```

```csharp
// 1. 幂等检查
if (disposed) return;
disposed = true;

// 2. 清空 pending 状态
pendingBuffer = Array.Empty<byte>();
pendingOffset = 0;
pendingLength = 0;

// 3. 逆序释放 FFmpeg 对象（后依赖先释放）
resampleContext.Dispose();  // SwrContext → swr_free
frame.Dispose();            // AVFrame → av_frame_free
packet.Dispose();           // AVPacket → av_packet_free
codecContext.Dispose();     // AVCodecContext → avcodec_free_context
formatContext.Dispose();    // AVFormatContext → avformat_close_input

// 4. 抑制终结器
GC.SuppressFinalize(this);
```

释放顺序：重采样器 → 帧 → 包 → 解码器 → 格式上下文。顺序严格：如果先释放 formatContext 而后再有 packet 使用它，会导致 use-after-free。

---

## AudioDecoder — 高层封装

`public sealed class`，实现 `IDisposable`。在 `AudioDecoderCore` 之上提供**复用缓冲区**的读取方式，减少 GC 压力。

### 字段与构造

| 字段 | 类型 | 作用 |
|------|------|------|
| `reader` | `AudioDecoderCore` | 底层解码引擎 |
| `readBuffer` | `byte[]` | 复用的读取缓冲区，按需增长 |
| `disposed` | `bool` | 释放标记 |

```csharp
public AudioDecoder(
    string filepath,
    int outputSampleRate = 48000,       // 默认 48kHz
    int outputChannels = 2,             // 默认立体声
    AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,  // 默认 16-bit
    int initBufferFrames = 4096,    // 初始缓冲区大小（帧数）
    string? ffmpegRootPath = null)
```

构造流程：

```
1. new AudioDecoderCore(...)  → 初始化整个解码管线
2. 校验 initBufferFrames > 0
3. readBuffer = new byte[initBufferFrames × OutputFormat.BlockAlign]
```

### ReadFrames / ReadBytes

```csharp
public AudioDecoderChunk ReadFrames(int requestedFrames)
{
    // 帧数 → 字节数 → ReadBytes
    return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
    //                ↑ checked: 防止整数溢出
}

public AudioDecoderChunk ReadBytes(int requestedBytes)
{
    ThrowIfDisposed();
    ValidateRequestSize(requestedBytes);  // >0 且 BlockAlign 对齐

    if (IsEndOfStream)
        return AudioDecoderChunk.EndOfStream;

    EnsureBufferCapacity(requestedBytes);  // readBuffer 不够就扩容

    var bytesRead = reader.ReadInto(readBuffer.AsSpan(0, requestedBytes));

    // ReadInto 返回 0 且确实结束了 → EndOfStream
    if (bytesRead == 0 && IsEndOfStream)
        return AudioDecoderChunk.EndOfStream;

    // ★ 注意：返回的 Chunk.Buffer 是 this.readBuffer
    // 下次调用会覆盖！调用方不要长期持有引用
    return new AudioDecoderChunk(readBuffer, 0, bytesRead, IsEndOfStream);
}
```

**数据覆盖风险**：

```csharp
// 危险用法：
var chunk1 = decoder.ReadFrames(256);
var chunk2 = decoder.ReadFrames(256);
Process(chunk1.Buffer);  // ← 此时 Buffer 里是 chunk2 的数据！
```

### EnsureBufferCapacity

```csharp
private void EnsureBufferCapacity(int requestedBytes)
{
    if (readBuffer.Length >= requestedBytes) return;
    readBuffer = new byte[requestedBytes];  // 只扩不缩
}
```

**设计要点**：只扩容不收缩。这样随着调用方逐渐增加请求大小，buffer 会增长到稳态大小，之后不再分配。

---

## 调用关系图

```
外部调用方
  │
  ├─ new AudioDecoder(filepath, ...)
  │   └─ new AudioDecoderCore(filepath, ...)
  │       ├─ new FFmpegFormatContext(filepath)
  │       │   ├─ avformat_open_input
  │       │   └─ avformat_find_stream_info
  │       ├─ FindBestAudioStream → av_find_best_stream
  │       ├─ new FFmpegCodecContext(codec)
  │       │   ├─ avcodec_alloc_context3
  │       │   ├─ ApplyCodecParameters → avcodec_parameters_to_context
  │       │   ├─ EnsureAudioChannelLayout → av_channel_layout_default
  │       │   └─ Open → avcodec_open2
  │       ├─ new FFmpegPacket  → av_packet_alloc
  │       ├─ new FFmpegFrame   → av_frame_alloc
  │       └─ new FFmpegSwrContext → swr_alloc_set_opts2 + swr_init
  │
  ├─ ReadFrames(256)  /  ReadBytes(...)
  │   └─ reader.ReadInto(readBuffer)
  │       └─ while (未填满)
  │           ├─ CopyFromPending(dest)    ← 先消耗缓冲
  │           └─ TryDecodeNextChunk()     ← 不够就解码
  │               └─ while (true)
  │                   ├─ codecContext.ReceiveFrame(frame)
  │                   │   └─ 成功 → resampleContext.Convert(frame)
  │                   │           └─ swr_convert + FFmpegAudioBuffer
  │                   │   └─ EAGAIN → TryReadAndSendPacket()
  │                   │       └─ formatContext.ReadFrame(packet)
  │                   │           └─ av_read_frame
  │                   │           └─ codecContext.SendPacket(packet)
  │                   │               └─ avcodec_send_packet
  │                   │   └─ EOF → resampleContext.Drain()
  │                   │           └─ swr_convert(null, ...)
  │                   └─ ...
  │
  └─ Dispose()
      └─ reader.Dispose()
          ├─ resampleContext.Dispose() → swr_free
          ├─ frame.Dispose()           → av_frame_free
          ├─ packet.Dispose()          → av_packet_free
          ├─ codecContext.Dispose()    → avcodec_free_context
          └─ formatContext.Dispose()   → avformat_close_input
```

---

## 完整解码管线（FFmpeg 视角）

按 FFmpeg 原生 API 调用顺序：

```
┌─────────────────────────────────────────────────────┐
│  阶段1: 文件打开（FFmpegFormatContext 构造）          │
│                                                      │
│  avformat_open_input(&ctx, filepath, ...)            │
│  avformat_find_stream_info(ctx, ...)                 │
│  av_find_best_stream(ctx, AVMEDIA_TYPE_AUDIO, ...)   │
└─────────────────────────────────────────────────────┘
                           │
┌─────────────────────────────────────────────────────┐
│  阶段2: 解码器初始化（FFmpegCodecContext 构造）        │
│                                                      │
│  avcodec_alloc_context3(codec)                       │
│  avcodec_parameters_to_context(ctx, codecpar)        │
│  av_channel_layout_default(&ctx->ch_layout, ...)     │
│  avcodec_open2(ctx, codec, ...)                      │
└─────────────────────────────────────────────────────┘
                           │
┌─────────────────────────────────────────────────────┐
│  阶段3: 重采样器初始化（FFmpegSwrContext 构造）        │
│                                                      │
│  av_channel_layout_default(&out_layout, out_ch)      │
│  swr_alloc_set_opts2(&swr, &out_layout, ...)         │
│  swr_init(swr)                                       │
│  av_channel_layout_uninit(&out_layout)               │
└─────────────────────────────────────────────────────┘
                           │
┌─────────────────────────────────────────────────────┐
│  阶段4: 解码循环（ReadInto → TryDecodeNextChunk）      │
│                                                      │
│  ┌─ 外循环: 供给 packet                               │
│  │  av_read_frame(fmt_ctx, packet)                   │
│  │  if (packet->stream_index != audio_idx) continue  │
│  │  avcodec_send_packet(codec_ctx, packet)           │
│  │  av_packet_unref(packet)                          │
│  │                                                    │
│  └─ 内循环: 接收 frame                                │
│     avcodec_receive_frame(codec_ctx, frame)          │
│     swr_convert(swr, out_buf, ..., frame->data, ...) │
│     av_frame_unref(frame)                            │
│                                                      │
│  ── 文件 EOF 后 ──                                    │
│  avcodec_send_packet(codec_ctx, NULL)  ← flush       │
│  avcodec_receive_frame(...)              ← 收延迟帧    │
│  swr_convert(swr, ..., NULL, 0)         ← drain SWR  │
└─────────────────────────────────────────────────────┘
                           │
┌─────────────────────────────────────────────────────┐
│  阶段5: 释放（Dispose）                               │
│                                                      │
│  swr_free(&swr)                                      │
│  av_frame_free(&frame)                               │
│  av_packet_free(&packet)                             │
│  avcodec_free_context(&codec_ctx)                    │
│  avformat_close_input(&fmt_ctx)                      │
└─────────────────────────────────────────────────────┘
```

---

## 正式版开发注意事项

### 应保留的设计

1. **临时变量 + 所有权转移**：构造时用局部变量逐步构建，全部成功后再转移给 `readonly` 字段。这是防止半初始化对象的最干净方案。

2. **frame/packet 实例复用**：不要每帧 `new FFmpegFrame()`，复用同一实例即可。FFmpeg 内部管理内存分配。

3. **pending buffer 机制**：作为生产者和消费者之间的缓冲，允许调用方自由控制读取粒度。

4. **`finally { Unref() }`**：所有 `av_read_frame` 和 `avcodec_receive_frame` 成功后都必须配对 Unref，用 try-finally 保障。

5. **三层 EOF 处理**：文件 EOF → flush 解码器 → drain 重采样器。顺序不能错，且每层都可能产出最后的数据。

### 可改进的方向

1. **错误恢复**：当前遇到错误直接抛异常。正式版可考虑对某些可恢复错误（如个别帧损坏）跳过继续，而非终止整个流。

2. **Seek 支持**：当前只有顺序读取。添加 `Seek(TimeSpan)` 需要：
   - `av_seek_frame` 跳转
   - `avcodec_flush_buffers` 清空解码器内部缓冲
   - 重置 pending buffer 和状态标记

3. **多流支持**：当前假定最佳音频流。可扩展为让调用方选择特定流（如多音轨文件）。

4. **音量/变速控制**：可在 `FFmpegSwrContext` 层支持设置重采样参数（如 `swr_set_compensation` 做变速）。

5. **BufferPool / ArrayPool**：`AudioDecoder` 的 `readBuffer` 可使用 `ArrayPool<byte>` 替代 `new byte[]`，进一步减少 GC。

6. **取消令牌**：为 `ReadInto` 添加 `CancellationToken` 支持，允许中断长时间解码。

7. **格式探测**：当前输出格式由调用方硬编码。可增加从文件自动推断合适输出格式的能力。
