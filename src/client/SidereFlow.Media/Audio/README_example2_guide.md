# AudioDecoderExample2 参考迁移指南

本文档说明如何将 `AudioDecoderExample2` 的设计逻辑**迁移到实际工程上下文**中。

**前提**：`AudioDecoderExample2` 不是拿来直接用的成品代码，它的设计混合了三种成分：

1. **通用模式**——在任何音频解码场景都应该保留的设计决策。
2. **通用模式的具体实现**——模式本身是对的，但实现需要根据上下文调整。
3. **仅为跑通示例的临时决策**——在实际工程中应该替换。

迁移时，需要区分这三种成分，以下逐层拆解。

---

## 一、整体架构：两层分离

```
AudioDecoderExample2  ←── 公开 API（应用层直接使用）
        │
        ▼
AudioDecoderPullReader  ←── 内部引擎（持有 FFmpeg 资源 + 解码状态机）
        │
        ▼
SidereFlow.Media.FFmpeg 命名空间  ←── 原生包装层
```

**这是必须保留的核心架构**，理由见下节。

---

## 二、PullReader 层：必须保留的设计

`AudioDecoderPullReader` 是整个设计中最值得参考的部分。它解决了 FFmpeg 解码中最复杂的问题：**将异步的推-拉模型封装为同步的拉取式 API**。

### 2.1 内部缓冲 + 状态机

PullReader 的 `pendingBuffer` 机制解决了"解码器产出数据量 ≠ 调用方请求数据量"的不匹配：

```
调用方要 512 帧  →  解码器可能一次产出 1024 帧  →  512 帧返回，512 帧留在 pendingBuffer
调用方要 512 帧  →  直接从 pendingBuffer 取，不触发解码
```

这个模式**无需改动**，它是所有音频解码消费者的基础。

### 2.2 pendingBuffer 的数据结构

当前用 `byte[] + offset + length` 三元组。在实际工程中，可考虑的替代方案：

| 方案 | 适用场景 |
|---|---|
| `byte[] + offset + length`（当前方案） | 保留，最简单直接 |
| `ArrayPool<byte>` 租用 | 如果缓冲区较大（> 1MB），减少 GC 压力 |
| `Memory<byte>` + 手动管理 | 如果需要与 Pipeline / Channels 集成 |
| 环形缓冲区（RingBuffer） | 如果改为生产者-消费者多线程模型 |

**迁移建议**：如果解码和消费在同一个线程（当前假设），保持当前方案。如果引入多线程（解码线程 + 消费线程），改为环形缓冲区。

### 2.3 FFmpeg 错误码的三路处理

PullReader 中对 `avcodec_receive_frame` 返回值的三路分支是**不可简化的最小正确实现**：

```
>= 0       → 成功，重采样后输出
AVERROR_EOF → 冲刷解码器 + 冲刷重采样器 → endOfStream
EAGAIN     → 需要更多输入，尝试读包再送入
其他负数    → 抛异常
```

**迁移时必须保留这个三路分支**。常见的错误是忽略 `EAGAIN` 或不对 EOF 做冲刷——这会导致音频末尾丢失几百毫秒的数据。FFmpeg 的音频编码器使用有内部帧重叠（如 MP3 的 primming/padding），不冲刷就意味着丢弃尾部采样。

### 2.4 非目标流的跳过逻辑

```csharp
if (packet.pointer->stream_index != audioStreamIndex)
    continue;
```

媒体文件可能包含多条流（视频、字幕、多音轨），`av_read_frame` 会吐出所有类型的包。必须检查 `stream_index` 过滤非目标流。

**迁移时要改的是**：`stream_index` 的选择策略。当前用 `av_find_best_stream(..., AVMEDIA_TYPE_AUDIO, -1, -1, ...)` 自动选择"最佳"音频流。实际工程中可能需要：
- 让用户选择音轨（暴露音轨列表，而不是自动选）
- 如果不存在音频流，决定是报错还是静默跳过
- 某些格式（如多语言 MP4）可能有多个同类型音频流，"最佳"并不总是"用户想要的"

### 2.5 构造函数的异常安全

PullReader 在构造函数中创建多个 FFmpeg 资源，并在 `catch` 块中手动释放：

```csharp
try { ... }
catch
{
    createdResampleContext?.Dispose();
    createdFrame?.Dispose();
    ...
    throw;
}
```

**这是必须保留的**。C# 的析构函数 / `Dispose` 只在构造成功后才工作，如果构造中途抛异常，`Dispose` 不会被调用。资源泄漏在 FFmpeg 场景下尤其危险——原生内存和文件句柄不受 GC 管理。

### 2.6 委托构造 vs 直接构造

当前 PullReader 的构造函数直接 `new` 所有 FFmpeg 包装类。在实际工程中，可能要考虑：

- **可测试性**：如果需要对 PullReader 做单元测试而不依赖真实文件，应该注入工厂接口（`IFFmpegFactory`），在测试中替换为 mock。
- **资源池化**：如果频繁打开/关闭短音频文件，可以考虑复用解码器上下文。

但在 PullReader 是 `internal` 的前提下，当前直接构造的方式是合理的——它本来就不可被外部测试。如果未来需要将 PullReader 提升为 `public`，再考虑注入。

---

## 三、Example2 层：需要根据上下文调整的设计

### 3.1 缓冲区复用策略

Example2 的 `readBuffer` 复用是**正确的方向**，但实现策略需要根据场景选择：

**当前策略**：惰性扩容，只增不减
```csharp
if (readBuffer.Length >= requestedBytes) return;
readBuffer = new byte[requestedBytes];
```

**优点**：简单，减少分配。
**缺点**：一旦碰到一次大请求，缓冲区就永久膨胀（例如：大部分时候读 512 帧 = 2KB，某次读 65536 帧 = 256KB，之后永远占用 256KB，即使后续又回到每次 512 帧）。

**迁移时需要决策**：

| 场景 | 推荐策略 |
|---|---|
| 请求大小稳定（如固定帧数消费） | 当前策略，足够好 |
| 请求大小波动剧烈 | 使用 `ArrayPool<byte>.Shared`，借出 + 归还 |
| 有最大传输单元限制（如网络包） | 上限截断 + 循环读取 |
| 长生命周期 + 偶尔大请求后恢复小请求 | 加入收缩策略（例如空闲超过 N 次读取后，重建一个小缓冲区） |

### 3.2 对齐校验

```csharp
if (requestedBytes % OutputFormat.BlockAlign != 0)
    throw new ArgumentException(...);
```

**保留这个校验**。BlockAlign 对齐是 PCM 音频数据的基本约束——不对齐意味着请求了"半个采样"，结果无法被播放器消费。不同场景的区别在于如何处理不对齐：

- **同步 API**（当前）：抛异常。让调用方修正参数后重试。
- **异步 / 流式 API**：可能需要在日志中告警并使用 `floor` 对齐（截断到最近的对齐值），避免中断流水线。
- **高可靠性场景**：同时记录告警指标，便于排查上游 bug。

### 3.3 公开 API 的形状

当前 API：
```csharp
public AudioDecoderChunk ReadBytes(int requestedBytes)
public AudioDecoderChunk ReadFrames(int requestedFrames)
public bool IsEndOfStream { get; }
```

这是**示例性质的最小可用接口**。在实际工程中，常见的扩展方向：

| 需求 | 扩展方式 |
|---|---|
| 异步解码 | `ValueTask<AudioDecoderChunk> ReadFramesAsync(int frames, CancellationToken ct)` |
| 管道模式 | `Task CopyToAsync(PipeWriter writer, CancellationToken ct)` |
| 流式播放 | 不暴露 ReadBytes，内部用定时器驱动解码 → 送入音频输出设备 |
| 精确 seek | 增加 `Seek(TimeSpan position)` 方法，调用 `av_seek_frame` |
| 元数据暴露 | 暴露 `IReadOnlyDictionary<string, string> Metadata { get; }`（从 `AVFormatContext->metadata` 提取） |
| 进度报告 | `double Progress { get; }`（基于已读包数 / 文件大小或时间基） |

### 3.4 构造参数的来源

当前构造参数（`outputSampleRate`、`outputChannels`、`outputSampleFormat`）是直接传参。在实际工程中，这些值通常不是调用方手动指定的，而是来自：

| 来源 | 场景 |
|---|---|
| 音频输出设备的格式 | 播放场景——设备只支持特定采样率/格式，解码参数由设备能力决定 |
| 业务配置文件 | 转码/处理场景——通过 JSON/YAML 配置目标格式 |
| 下游管道的约定 | 流式处理——Pipeline 中每个阶段都约定好数据格式 |
| 保留源格式 | 分析场景——不需要重采样，output=source，此时可跳过 `FFmpegSwrContext`（性能提升） |

**迁移建议**：保留输出格式的灵活性，但构造参数的来源要解耦。例如：

```csharp
// 示例模式的参数（不适合生产）
new AudioDecoderExample2(filepath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16);

// 生产模式：目标格式作为独立对象传入
var targetFormat = AudioOutputDevice.GetPreferredFormat();
var decoder = new AudioDecoder(filepath, targetFormat);
```

### 3.5 `AudioDecoderChunk` 的 Buffer 共享语义

当前 `AudioDecoderChunk` 直接引用 `Example2` 的内部 `readBuffer`，调用方拿到 `chunk.Buffer` 后，下一次 `ReadFrames` 调用会覆盖它。

**这是有意的设计（避免分配）**，但它强制调用方必须同步消费——拿到 chunk 后立刻拷贝或处理，不能把 `chunk.Buffer` 存到队列中稍后处理。

**迁移时**：如果调用方是同步的（播放器回调、当前线程处理），保持共享语义。如果调用方是异步的（队列、Pipeline），有两个选择：

- 拷贝语义：`ReadFrames` 返回新的 `byte[]`（退化为 `AudioDecoderExample` 的行为）。
- 双缓冲 + 交换：维护两个内部缓冲区，正在消费的和正在写入的互换，类似于图形编程中的 front buffer / back buffer。

### 3.6 `ffmpegRootPath` 的全局性

当前 `ffmpegRootPath` 是构造参数。但 FFmpeg 的原生库路径在进程生命周期内通常只设置一次。迁移时建议：

```csharp
// 应用启动时一次性设置
FFmpegConfiguration.Initialize(nativeLibraryPath);

// 后续构造不需要再传路径
var decoder = new AudioDecoder(filepath, targetFormat);
```

或者从 DI 容器注入，例如：
```csharp
services.AddSingleton<FFmpegConfiguration>();
services.AddTransient<IAudioDecoder, AudioDecoder>();
```

---

## 四、错误处理：当前 vs 生产

当前 Example2 的异常处理是最小化的——参数校验抛 `ArgumentException`，已释放抛 `ObjectDisposedException`，所有 FFmpeg 错误都转为 `FFmpegException`。

生产环境需要考虑的额外维度：

| 维度 | 当前做法 | 生产建议 |
|---|---|---|
| 文件不存在 | FFmpeg 内部返回负数 → `FFmpegException` | 前置检查 `File.Exists`，给出更友好的错误信息 |
| 文件格式不支持 | `FFmpegException` | 捕获并转为 `UnsupportedFormatException`（业务异常），便于 UI 层展示 |
| 解码中途文件损坏 | `FFmpegException` | 评估是否应该"尽力而为"——记录告警但继续输出已解码的部分，而不是中断 |
| 重试 | 无 | 不支持重试；打开文件失败通常不值得重试（文件不存在不会变存在），但网络文件系统可能不同 |
| 资源清理 | 正常 | 考虑在 `finally` / `DisposeAsync` 中使用 `GC.SuppressFinalize` |
| 日志 | 无 | 在生产环境中，至少记录文件路径、输出格式、解码时长。通过 `ILogger` 注入 |

---

## 五、Example vs Example2：如何选择起点

两个 Example 类的核心差异就是**缓冲区分配策略**：

| | Example | Example2 |
|---|---|---|
| 每次 ReadBytes 的分配 | 1 次 `new byte[]` | 0 次（复用），扩容时才分配 |
| Array.Resize | 可能触发 | 不触发 |
| 返回的 Buffer 所有权 | 调用方独占（独立数组） | Example2 内部共享 |
| 适用场景 | 原型验证、一次性批量读取 | 持续流式读取、热路径 |

**迁移建议**：始终从 Example2 出发。Example 的"每次返回独立数组"虽然在异步场景下更安全，但它的 GC 压力是固有缺陷。如果异步消费是刚需，在 Example2 基础上加双缓冲，而不是退回 Example。

---

## 六、迁移检查清单

在实际迁移前，确认以下问题都有明确答案：

### 架构层面

- [ ] 目标格式（采样率/声道/格式）从哪里来？（设备、配置、保留源格式？）
- [ ] 需要保留源格式吗？（如果可以，跳过 SwrContext，提升性能）
- [ ] 解码和消费是否在同一线程？
  - 同线程 → 保持 pendingBuffer + 同步 ReadInto
  - 多线程 → 改为环形缓冲区 + 生产者-消费者队列
- [ ] 是否需要 seek？（拖动进度条、分段处理）

### API 层面

- [ ] 同步还是异步？（`ReadFrames` vs `ReadFramesAsync`）
- [ ] 消费者是同步处理还是异步排队？
  - 同步消费 → 保持 Buffer 共享语义
  - 异步排队 → 拷贝 Buffer 或双缓冲
- [ ] 是否需要进度回调？
- [ ] 是否需要暴露音轨选择？

### 资源管理

- [ ] 单个解码器实例的生命周期多长？（短：一次播放，长：播放器全局复用）
- [ ] 是否需要对象池？（高频打开/关闭场景）
- [ ] FFmpeg 原生库路径如何管理？（应用启动一次性设置 vs 每次构造传入）

### 错误处理

- [ ] 文件损坏时"尽力而为"还是"快速失败"？
- [ ] 不支持的格式是否需要专门的业务异常类型？
- [ ] 哪些边界需要日志？（至少：打开成功/失败、解码完成/中断）
- [ ] 是否需要诊断指标？（总解码帧数、平均延迟、缓冲区水位）

---

## 七、最小可行迁移示例

以下是一个在生产环境中最小可行的解码器骨架（伪代码），展示 Example2 逻辑在生产上下文中的落地：

```csharp
public sealed class ProductionAudioDecoder : IDisposable
{
    private readonly AudioDecoderPullReader reader;
    private byte[] readBuffer;
    private bool disposed;

    // 生产环境：目标格式从 AudioOutputDevice 获取，而非手动传入 magic number
    public ProductionAudioDecoder(string filepath, AudioFormat targetFormat)
    {
        reader = new AudioDecoderPullReader(
            filepath,
            targetFormat.SampleRate,
            targetFormat.Channels,
            targetFormat.SampleFormat,
            ffmpegRootPath: null);  // 生产环境：由全局初始化设置，不传参

        // 初始缓冲区根据"典型消费速率"设定，而非随意选 4096
        readBuffer = new byte[targetFormat.BlockAlign * TypicalFramesPerRead];
    }

    // 生产环境：不暴露 ReadBytes 的参数校验细节，
    // 而是将 BlockAlign 对齐内化
    public AudioBuffer ReadNext(int maxFrames)
    {
        var bytes = checked(maxFrames * OutputFormat.BlockAlign);
        EnsureBufferCapacity(bytes);
        var n = reader.ReadInto(readBuffer.AsSpan(0, bytes));

        if (n == 0 && reader.IsEndOfStream)
            return AudioBuffer.EndOfStream;

        // 生产环境：拷贝语义，避免 Buffer 共享的陷阱
        var copy = new byte[n];
        Array.Copy(readBuffer, copy, n);
        return new AudioBuffer(copy, reader.IsEndOfStream);
    }

    // ... 其余逻辑参考 Example2
}
```

核心改动只有三处：
1. 构造参数从"裸值"变为"格式对象"。
2. 初始缓冲区从 `initialFramesPerRead` 变为基于业务常量。
3. 返回拷贝语义的 `AudioBuffer`，避免内部缓冲区共享带来的并发陷阱。
