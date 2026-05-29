# AudioDecoderExample2 与 AudioDecoderPullReader

本文档面向**完全不熟悉 FFmpeg API 的读者**，从零开始解释这两个类的设计、职责与协作方式。

在阅读之前，建议先了解 FFmpeg 的核心概念（容器、解码器、压缩包、原始帧、重采样器），参见 `FFmpeg/README.md` 的前置知识章节。

---

## 整体定位

`SidereFlow.Media.Audio` 命名空间提供了两层 API 来解码音频文件：

| 层级 | 类 | 可见性 | 定位 |
|---|---|---|---|
| 底层引擎 | `AudioDecoderPullReader` | `internal` | 直接操作 FFmpeg 包装类，实现"推-拉"解码循环 |
| 公开 API | `AudioDecoderExample2` | `public` | 对 PullReader 的封装，提供简洁的拉取式接口 + 内部缓冲区复用 |

`AudioDecoderExample2` 是应用层唯一需要关心的类。`AudioDecoderPullReader` 是内部实现细节。

---

## 辅助类型

在深入两个主要类之前，先理解它们共同使用的两个数据结构。

### `AudioDecoderOutputFormat` — 输出格式描述

```csharp
public readonly record struct AudioDecoderOutputFormat(
    int SampleRate,       // 采样率，如 48000（每秒钟 48000 个采样点）
    int Channels,         // 声道数，1 = 单声道，2 = 立体声
    AVSampleFormat SampleFormat,  // 采样格式，如 S16 = 16 位有符号整数
    int BytesPerSample)   // 每个采样点占用的字节数
```

这个结构体回答了"解码出来的音频数据长什么样"的问题。它由 `AudioDecoderOutputFormat` 在构造时计算并暴露，调用方可以查询它来分配正确大小的缓冲区。

**关键属性 `BlockAlign`**：

```csharp
public int BlockAlign => Channels * BytesPerSample;
```

这是"一个采样帧"的字节数——所谓"采样帧"是指在某一时刻，所有声道各取一个采样点的集合。例如立体声 16 位（2 声道 × 2 字节/采样）的 BlockAlign = 4。这意味着：
- 每次读取的字节数必须是 BlockAlign 的整数倍，否则数据将是不完整的采样帧。
- 想要读取 N 个采样帧，需要的字节数 = N × BlockAlign。

### `AudioDecoderChunk` — 解码结果块

```csharp
public readonly record struct AudioDecoderChunk(
    byte[] Buffer,        // 数据缓冲区
    int Offset,           // 有效数据起始位置
    int Length,           // 有效数据长度（字节）
    bool IsEndOfStream)   // 是否已到达流末尾
```

一次读取操作的结果。**重要**：`Buffer` 是共享的（在 `AudioDecoderExample2` 中会被复用），调用方不应长期持有它的引用。如果需要在多次读取之间保留数据，应该拷贝 `Memory`（`Buffer.AsMemory(Offset, Length)`）到自己的缓冲区中。

`EndOfStream` 是一个静态单例，表示流已结束：

```csharp
public static AudioDecoderChunk EndOfStream { get; } = new(Array.Empty<byte>(), 0, 0, true);
```

---

## `AudioDecoderPullReader` — 底层解码引擎

这是整个音频解码的**核心引擎**。它负责：

1. 创建并持有所有 FFmpeg 原生资源（`FFmpegFormatContext`、`FFmpegCodecContext`、`FFmpegPacket`、`FFmpegFrame`、`FFmpegSwrContext`）
2. 实现完整的 FFmpeg 推-拉解码循环
3. 通过 `ReadInto(Span<byte>)` 向调用方输出解码后的 PCM 数据
4. 管理解码器内部状态的有限状态机

### 构造过程

构造函数接收五个参数：文件路径、目标采样率、目标声道数、目标采样格式、可选的 FFmpeg 原生库路径。构造过程是一个**资源敏感的级联初始化**：

```
1. 设置 ffmpeg.RootPath（如果指定了原生库路径）
2. 验证输出采样格式是否被 FFmpeg 支持（av_get_bytes_per_sample）
3. 创建 FFmpegFormatContext（打开文件、读取流信息）
4. 从容器中找到最优音频流，获取解码器指针 AVCodec*
5. 创建 FFmpegCodecContext（分配解码器上下文、应用流参数、补全声道布局、打开解码器）
6. 创建 FFmpegPacket 和 FFmpegFrame（复用的压缩包和原始帧对象）
7. 创建 FFmpegSwrContext（重采样器，连接源格式和目标格式）
8. 构建 AudioDecoderOutputFormat 暴露给调用方
```

**异常安全**：如果任一步骤失败，已创建的资源会在 `catch` 块中按逆序释放（重采样器 → 帧 → 包 → 解码器 → 容器）。这是因为构造函数不完整时，`Dispose` 不会被调用（C# 的 `Dispose` 只在构造成功后生效），必须手动清理。

### `ReadInto` — 核心数据拉取

```csharp
public int ReadInto(Span<byte> destination)
```

这是 PullReader **唯一的数据出口**。它的语义是：

- **尽力而为**：尽量填满 `destination`，但不保证填满。实际读取的字节数通过返回值告知。
- **对齐约束**：`destination.Length` 必须是 `BlockAlign` 的整数倍。这个约束确保了调用方每次拿到的数据都是完整的采样帧，不会出现"半个声道"的尴尬情况。
- **幂等终止**：当流结束后，`ReadInto` 返回 0。可以安全地反复调用。

返回 0 且 `IsEndOfStream` 为 true → 流完全结束。返回 0 但 `IsEndOfStream` 为 false → 这只是当前循环没有拿到数据，应该重试（这种情况在 FFmpeg 的解码模型中很常见，因为解码器可能需要更多输入包才能输出帧）。

### 内部状态机

PullReader 内部维护了一个**状态机**来管理解码循环，核心字段如下：

| 字段 | 含义 |
|---|---|
| `pendingBuffer` / `pendingOffset` / `pendingLength` | 上次解码但未被完全消费的数据。`ReadInto` 优先从 `pendingBuffer` 拷贝，避免重复触发解码。 |
| `inputExhausted` | 文件中的压缩包已全部读完（`av_read_frame` 返回 `AVERROR_EOF`）。 |
| `flushPacketSent` | 是否已向解码器发送过 `null` 包（冲刷信号）。 |
| `endOfStream` | 解码器和重采样器都已完全排空，不会再有新数据。 |

解码循环的核心方法 `TryDecodeNextChunk` 的逻辑如下：

```
1. 尝试从解码器接收帧 (avcodec_receive_frame)
   ├── 成功 → 重采样 → 存入 pendingBuffer → 返回 true
   │
   └── 返回 AVERROR_EOF
       ├── Drain 重采样器
       │   ├── 有剩余数据 → 存入 pendingBuffer → 返回 true
       │   └── 无数据 → endOfStream = true → 返回 false
       │
       └── 返回 EAGAIN（需要更多输入）
           ├── 文件还没读完
           │   ├── 读下一个包 (av_read_frame)
           │   │   ├── 不是音频包 → 跳过，继续读
           │   │   └── 是音频包 → 送入解码器 (avcodec_send_packet)
           │   │       ├── 成功 → 回到第 1 步接收帧
           │   │       └── EAGAIN → 解码器吃饱了，让调用方先消费 pendingBuffer
           │   └── 返回 EOF → 文件读完了，标记 inputExhausted
           │
           └── 文件已读完但还没 flush
               ├── 向解码器发送 null 包（冲刷信号）
               ├── 回到第 1 步接收帧（解码器会吐出剩余帧）
               └── 如果还是 EAGAIN → Drain 重采样器 → endOfStream
```

这个状态机的关键在于**处理 FFmpeg 的异步语义**：`avcodec_send_packet` 可能返回 `EAGAIN`（解码器内部缓冲区已满，需要先消费输出），`avcodec_receive_frame` 可能返回 `EAGAIN`（需要更多输入才能产出帧）。调用方 `ReadInto` 的 while 循环会反复驱动这个状态机，直到满足请求的数据量或流结束。

---

## `AudioDecoderExample2` — 公开 API + 缓冲区复用

`AudioDecoderExample2` 是应用层使用的**唯一公开类**。它在 `AudioDecoderPullReader` 之上做了两件事：

1. **简化接口**——将 `ReadInto(Span<byte>)` 的语义封装为更符合直觉的 `ReadFrames(int requestedFrames)` 和 `ReadBytes(int requestedBytes)`。
2. **缓冲区复用**——内部维护一个 `readBuffer`，在多次读取之间复用，避免每次读取都分配新的托管数组。

### 与 `AudioDecoderExample` 的区别

命名空间中有两个 Example 类，它们的区别是核心设计决策的体现：

| | `AudioDecoderExample` | `AudioDecoderExample2` |
|---|---|---|
| 缓冲区策略 | **每次分配新 `byte[]`** | **预分配并复用一个 `byte[]`** |
| `ReadBytes` 行为 | `new byte[requestedBytes]` → `ReadInto` → 若不足则 `Array.Resize` | 复用 `readBuffer`，只在需要时扩容 |
| GC 压力 | 高（热路径上持续分配） | 低（只分配一次或少量扩容） |
| 内存使用 | 可能浪费（`Array.Resize` 会创建新数组） | 更可控（缓冲区只增不减） |

`Example` 是概念验证（API 更"纯"，每次返回独立数组），`Example2` 是性能优化版（减少 GC 压力）。项目选择以 `Example2` 为最终公开 API。

### 构造参数

```csharp
public AudioDecoderExample2(
    string filepath,                          // 音频文件路径
    int outputSampleRate = 48000,             // 目标采样率，默认 48000Hz
    int outputChannels = 2,                   // 目标声道数，默认 2（立体声）
    AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,  // 默认 16 位整型
    int initialFramesPerRead = 4096,          // 初始缓冲区大小（采样帧数），默认 4096
    string? ffmpegRootPath = null)            // 原生库路径，可选
```

**缓冲区初始大小的计算**：

```csharp
readBuffer = new byte[checked(initialFramesPerRead * OutputFormat.BlockAlign)];
```

使用 `checked` 确保乘法溢出会抛异常而不是静默截断。例如默认 4096 帧 × 立体声 16 位的 BlockAlign = 4 → 初始缓冲区为 16384 字节。

### 缓冲区扩容

`Example2` 的缓冲区是**惰性扩容且只增不减**的：

```csharp
private void EnsureBufferCapacity(int requestedBytes)
{
    if (readBuffer.Length >= requestedBytes)
        return;
    readBuffer = new byte[requestedBytes];
}
```

如果调用方某次请求的数据量超过当前缓冲区的容量，`readBuffer` 会被替换为一个更大的数组。旧的数组由 GC 回收。这种策略适合这样的使用模式：请求大小相对稳定（比如每次固定读 512 帧），偶尔需要更大块读取时扩容一次后就不再分配。

### `ReadBytes` — 与 PullReader 的桥接

```csharp
public AudioDecoderChunk ReadBytes(int requestedBytes)
{
    ThrowIfDisposed();
    ValidateRequestSize(requestedBytes);       // 检查 BlockAlign 对齐
    if (IsEndOfStream)
        return AudioDecoderChunk.EndOfStream;  // 已结束，快速返回

    EnsureBufferCapacity(requestedBytes);
    var bytesRead = reader.ReadInto(readBuffer.AsSpan(0, requestedBytes));

    if (bytesRead == 0 && IsEndOfStream)
        return AudioDecoderChunk.EndOfStream;

    return new AudioDecoderChunk(readBuffer, 0, bytesRead, IsEndOfStream);
}
```

这个方法展示了 `Example2` 的核心价值：
- `EnsureBufferCapacity` 保证缓冲区足够大（可能触发扩容）。
- `readBuffer.AsSpan(0, requestedBytes)` 将缓冲区的可用部分作为目标传给 PullReader，但 `ReadInto` 可能只填充一部分，所以返回值 `bytesRead` 可能小于 `requestedBytes`。
- 返回的 `AudioDecoderChunk` 直接引用内部 `readBuffer`，**不产生新的数组分配**。
- `IsEndOfStream` 在 `ReadInto` 后检查——因为 `ReadInto` 触发的解码循环可能在这一次调用中耗尽最后的内部数据。

### `ReadFrames` — 以采样帧为单位的便捷方法

```csharp
public AudioDecoderChunk ReadFrames(int requestedFrames)
{
    if (requestedFrames <= 0)
        throw new ArgumentOutOfRangeException(nameof(requestedFrames));
    return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
}
```

它只是把"帧数"转换为"字节数"后委托给 `ReadBytes`。使用 `checked` 确保乘法溢出不会产生静默错误。参数校验只做 `<= 0`，对齐交给 `ReadBytes` 的 `ValidateRequestSize` 统一处理。

---

## 典型使用方式

```csharp
using var decoder = new AudioDecoderExample2(
    "audio.mp3",
    outputSampleRate: 48000,
    outputChannels: 2);

// 查询输出格式
Console.WriteLine($"SampleRate: {decoder.OutputFormat.SampleRate}");
Console.WriteLine($"Channels: {decoder.OutputFormat.Channels}");
Console.WriteLine($"BlockAlign: {decoder.OutputFormat.BlockAlign}");

// 逐块读取直到流结束
while (!decoder.IsEndOfStream)
{
    var chunk = decoder.ReadFrames(512);   // 每次读 512 个采样帧
    if (chunk.IsEndOfStream)
        break;

    // 处理 chunk.Memory（ReadOnlyMemory<byte>）
    ProcessAudioData(chunk.Memory.Span);
}
```

**注意事项**：
- `chunk.Buffer` 是 `Example2` 的内部缓冲区，**不要**跨 `ReadFrames` 调用持有它的引用。如果需要保留数据，拷贝 `chunk.Memory`。
- `ReadFrames` / `ReadBytes` 即使在 `IsEndOfStream` 为 `false` 时也可能返回少于请求的数据（编码器内部可能有不可分割的帧边界）。
- `Dispose` 是幂等的，重复调用是安全的。

---

## 与 FFmpeg 命名空间的关系

```
应用层代码
    │
    ▼
AudioDecoderExample2  (public, 缓冲区管理 + 参数校验)
    │
    ▼
AudioDecoderPullReader  (internal, 解码循环状态机 + FFmpeg 资源管理)
    │
    ├── FFmpegFormatContext   (打开文件、读包)
    ├── FFmpegCodecContext    (解码器推-拉)
    ├── FFmpegPacket          (压缩包复用)
    ├── FFmpegFrame           (原始帧复用)
    ├── FFmpegSwrContext      (重采样)
    └── FfmpegError           (错误转换)
```

`Example2` 和 `PullReader` 都是 `IDisposable`，释放是级联的：`Example2.Dispose` 调用 `reader.Dispose`，`PullReader.Dispose` 再按逆序释放所有 FFmpeg 资源。

---

## 依赖

| 包 | 说明 |
|---|---|
| `FFmpeg.AutoGen` | 提供 `AVSampleFormat` 枚举类型的 C# 绑定 |
| `SidereFlow.Media.FFmpeg` | 本项目的 FFmpeg 包装命名空间（同程序集） |

这两个文件不需要直接引用 `FFmpeg.GPL` 原生库——那是由 FFmpeg 包装层负责的。
