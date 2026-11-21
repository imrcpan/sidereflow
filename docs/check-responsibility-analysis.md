# AudioDecoderCore / AudioDecoder 校验职责分析

> **状态：已处理完成（Archive）**
>
> 处理结果：移除 ⑪（Example2 的 BlockAlign 重复校验），其余全部保留。
> 详见 commit 历史。

按"只检查上层无法检查的，不为上层兜底"原则，逐条审查两个文件中所有校验的归属。

---

## 判定维度

每条校验从三个维度分析：

| 维度 | 含义 |
|---|---|
| **上层能否检查** | 调用方是否有能力在调用前自行判断该条件 |
| **失败后果** | 若不做此检查，最坏情况是什么（抛原生异常 / segfault / 静默数据损坏 / 无害） |
| **所在路径** | 位于初始化/单次执行路径，还是位于连续重复执行的热路径 |

第三条尤其重要：**热路径上的冗余校验有直接的性能代价**（每次读取都触发），而初始化路径上的冗余校验至少只执行一次。

---

## 逐条分析

### Core 构造函数

#### ① `filepath` 空值检查（Core:93-94）

```
if (string.IsNullOrWhiteSpace(filepath))
    throw new ArgumentException("File path cannot be empty.", nameof(filepath));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **能。** filepath 是调用方传入的自己的参数 |
| 失败后果 | FFmpeg 可能返回错误码；取决于 `avformat_open_input` 对 null 的处理 |
| 所在路径 | **初始化路径**（构造时执行一次） |

**判定：可移除，属于兜底。** 调用方在传入之前就应校验自己的参数。此检查即使移除，也只在初始化路径上省一条分支——性能收益可忽略，收益纯粹是架构清晰度。

#### ② `outputSampleRate <= 0`（Core:95-96）

```csharp
if (outputSampleRate <= 0)
    throw new ArgumentOutOfRangeException(nameof(outputSampleRate));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **能。** 调用方传的值 |
| 失败后果 | 重采样器以无意义参数初始化，结果不可预测 |
| 所在路径 | **初始化路径** |

**判定：可移除，属于兜底。**

#### ③ `outputChannels <= 0`（Core:97-98）

```csharp
if (outputChannels <= 0)
    throw new ArgumentOutOfRangeException(nameof(outputChannels));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **能。** 同② |
| 失败后果 | 同② |
| 所在路径 | **初始化路径** |

**判定：可移除，属于兜底。**

#### ④ `bytesPerSample <= 0`（Core:106-108）

```csharp
var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
if (bytesPerSample <= 0)
    throw new InvalidOperationException($"Unsupported output sample format: {outputSampleFormat}.");
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **不能。** 上层传入的是 `AVSampleFormat` 枚举值，该值本身是合法的 C# 枚举成员，但 FFmpeg 是否支持此格式，上层不调用 `av_get_bytes_per_sample` 就无法知晓。如果要求上层也调用同一 API 来判断，等于把 Core 的实现细节泄漏给调用方 |
| 失败后果 | 后续 `av_samples_get_buffer_size` 返回 `EINVAL`，错误信息晦涩 |
| 所在路径 | **初始化路径** |

**判定：必须保留。** 这是上层**无法**合理检查的——检查本身需要调用 FFmpeg API。

#### ⑤ `codec == null`（Core:131-133）

```csharp
if (codec == null)
    throw new InvalidOperationException($"No decoder found for '{filepath}'.");
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **完全不能。** `codec` 是 `FindBestAudioStream` 通过 `out` 参数返回的内部中间值，上层拿不到 |
| 失败后果 | 下一行 `new FFmpegCodecContext(null)` 抛 NPE |
| 所在路径 | **初始化路径** |

**判定：必须保留。** 内部不变量断言。

---

### Core.ReadInto

#### ⑥ `disposed` 检查（Core:211-212）

```csharp
if (disposed)
    throw new ObjectDisposedException(nameof(AudioDecoderCore));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **不能。** 上层知道自己调用了 `Dispose()`，但不知道 `Dispose` 之后 Core 内部五个原生指针已悬空，继续调用会触发什么底层行为完全不在上层的知识范围内 |
| 失败后果 | native access violation / segfault，进程崩溃 |
| 所在路径 | **热路径**（每次 `ReadInto` 都执行） |

**判定：必须保留。** 但注意它是热路径上的一个分支。如果未来追求极致性能，可以用 `[MethodImpl(MethodImplOptions.AggressiveInlining)]` 或 Debug-only assert 替代。当前保留，因为安全性优先。

#### ⑦ `destination.Length == 0`（Core:214-216）

```csharp
if (destination.Length == 0)
    return 0;
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | 能（调用方知道自己的 Span 是否为空）。但这不是"校验"——是零成本快速路径 |
| 失败后果 | 即使去掉，后续 while 循环也不会进入（条件为 false），返回 0。逻辑上等价 |
| 所在路径 | **热路径** |

**判定：保留。** 语义清晰，且 Length 读取是零成本的（Span 的内联字段访问）。

#### ⑧ `destination.Length % BlockAlign != 0`（Core:220-223）

```csharp
if (destination.Length % OutputFormat.BlockAlign != 0)
    throw new ArgumentException(
        $"Destination length must align with block size {OutputFormat.BlockAlign}.",
        nameof(destination));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | **能。** Example2 有 `OutputFormat.BlockAlign`，也确实在 `ValidateRequestSize` 中做了同样的检查。但 `BlockAlign` 是 Core 自己定义的值（`OutputFormat` 由 Core 构造），所以这是 Core **执行自身接口契约**，不是替上层检查参数 |
| 失败后果 | 不会崩溃，但产生半个采样帧的垃圾数据 → 音频播放时有爆音或错位。无声损坏，极难排查 |
| 所在路径 | **热路径**（每次 `ReadInto` 都执行） |

**判定：保留在 Core。** 这是 Core 自身接口契约的执行。但 Example2 中的重复检查（⑪）是冗余的，见下文。

---

### Example2.ReadFrames

#### ⑨ `requestedFrames <= 0`（Example2:38-39）

```csharp
if (requestedFrames <= 0)
    throw new ArgumentOutOfRangeException(nameof(requestedFrames));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | 这是 Example2 自身的公开 API 参数，和其他层无关 |
| 失败后果 | 若不检查，传入 0 或负数到 `checked(requestedFrames * BlockAlign)` 会溢出或产生 ≤0 的字节数，下游 `ValidateRequestSize` 会接到非法值 |
| 所在路径 | **热路径**（每次 `ReadFrames` 都执行） |

**判定：正确位置。** 公开 API 校验自身参数。

---

### Example2.ReadBytes（ValidateRequestSize）

#### ⑩ `requestedBytes <= 0`（Example2:80-81）

```csharp
if (requestedBytes <= 0)
    throw new ArgumentOutOfRangeException(nameof(requestedBytes));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | Example2 自身的公开 API 参数 |
| 失败后果 | 传入 ≤0 给 `EnsureBufferCapacity` 和 `ReadInto` 无意义 |
| 所在路径 | **热路径** |

**判定：正确位置。**

#### ⑪ `requestedBytes % BlockAlign != 0`（Example2:82-84）

```csharp
if (requestedBytes % OutputFormat.BlockAlign != 0)
    throw new ArgumentException(...);
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | — |
| 失败后果 | — |
| 所在路径 | **热路径**（每次 `ReadBytes` 都执行） |

**判定：可移除。** 与 Core 的 ⑧ 完全重复——同一调用链上，Core 已保证对不齐的输入抛异常。Example2 的检查是纯冗余。**尤其是它在热路径上**——每次 `ReadBytes` 多做一次取模和分支，而紧接其后的 `reader.ReadInto` 会立即再做一次同样的取模和分支。

#### ⑫ `IsEndOfStream` 提前返回（Example2:48-49）

```csharp
if (IsEndOfStream)
    return AudioDecoderChunk.EndOfStream;
```

| 维度 | 分析 |
|---|---|
| 所在路径 | **热路径** |

**判定：保留。** 不是校验，是快速路径优化——流结束后跳过 `EnsureBufferCapacity` 和 `ReadInto`，直接返回。

---

### Example2 构造函数

#### ⑬ `initBufferFrames <= 0`（Example2:26-27）

```csharp
if (initBufferFrames <= 0)
    throw new ArgumentOutOfRangeException(nameof(initBufferFrames));
```

| 维度 | 分析 |
|---|---|
| 上层能否检查 | 这是 Example2 自身的构造参数，不传给 Core |
| 所在路径 | **初始化路径** |

**判定：正确位置。**

---

## 汇总表

| # | 位置 | 检查 | 路径类型 | 判定 |
|---|------|------|----------|------|
| ① | Core ctor | `filepath` 非空 | 初始化 | **可移除** — 上层兜底，上层有能力检查 |
| ② | Core ctor | `sampleRate > 0` | 初始化 | **可移除** — 上层兜底 |
| ③ | Core ctor | `channels > 0` | 初始化 | **可移除** — 上层兜底 |
| ④ | Core ctor | `bytesPerSample > 0` | 初始化 | **保留** — 上层无法检查（需调用 FFmpeg API） |
| ⑤ | Core ctor | `codec != null` | 初始化 | **保留** — 内部不变量 |
| ⑥ | Core ReadInto | `disposed` | **热路径** | **保留** — 上层无法感知原生指针状态 |
| ⑦ | Core ReadInto | `length == 0` | **热路径** | **保留** — 零成本快速路径 |
| ⑧ | Core ReadInto | BlockAlign | **热路径** | **保留** — Core 自身接口契约 |
| ⑨ | Example2 ReadFrames | `frames <= 0` | **热路径** | **保留** — 自身 API |
| ⑩ | Example2 ReadBytes | `bytes <= 0` | **热路径** | **保留** — 自身 API |
| ⑪ | Example2 ReadBytes | BlockAlign | **热路径** | ✅ **已移除** — 与 ⑧ 重复 |
| ⑫ | Example2 ReadBytes | IsEndOfStream | **热路径** | **保留** — 快速路径优化 |
| ⑬ | Example2 ctor | `initBufferFrames > 0` | 初始化 | **保留** — 自身参数 |

---

## 路径维度的额外观察

将可移除项按路径类型分开看：

### 初始化路径上的"兜底"（①②③）

移除的收益是架构纯净性，几乎没有性能收益（构造只执行一次）。移除的风险是：如果某个未来调用方忘了校验这些参数，Core 会带着无效参数继续执行直到 FFmpeg 在某处失败——错误信息将不如显式 ArgumentException 友好。

**建议**：如果 Core 的调用方是可控的（同一个 assembly 内的 internal 类），移除。如果未来 Core 提升为 public，再加回来。

### 热路径上的"冗余"（⑪）

移除的收益是**每次 ReadBytes 调用省一次取模运算和一次分支**。在音频解码场景下（每秒可能调用数十到数百次 ReadBytes），累积效果不可忽略。

**建议**：移除 Example2 的 BlockAlign 检查，同时确认 Core 的 ⑧ 检查抛出的 ArgumentException 消息对调用方足够清晰。

### 热路径上的"必须保留"（⑥⑦⑧）

⑥（disposed 检查）是热路径上最"贵"的检查之一（字段读取 + 分支），但无法移除。如果未来做性能剖析发现它是瓶颈，可考虑：
- Debug 构建保留检查，Release 构建用 `Debug.Assert`
- 或将 disposed 检查提升到调用方（在 Example2 层检查一次，Core 层信任调用方）。但这又回到了之前讨论过的问题——未来有多个调用方时，每个都需要记住检查。

当前阶段不建议做此优化，安全性优先。
