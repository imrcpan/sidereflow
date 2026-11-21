# FFmpeg Test Review

## 覆盖率分析

### SidereFlow.Media.FFmpeg 命名空间

| 类 | 测试文件 | 覆盖情况 |
|---|---|---|
| `FfmpegError` | `FFmpegErrorTests.cs` | 完整 |
| `FFmpegException` | `FFmpegErrorTests.cs` | 完整 |
| `FFmpegPacket` | `FFmpegPacketFrameBufferTests.cs` | 完整 |
| `FFmpegFrame` | `FFmpegPacketFrameBufferTests.cs` | 完整 |
| `FFmpegAudioBuffer` | `FFmpegPacketFrameBufferTests.cs` | 部分 — 缺少 `GetBufferSize` 独立测试、负数 `sampleCount` 的 `CopyToManaged` 行为 |
| `FFmpegFormatContext` | `FFmpegFormatCodecTests.cs` | 部分 — 缺少 `ReadFrame` 直接测试、`Dispose` 幂等性 |
| `FFmpegCodecContext` | `FFmpegFormatCodecTests.cs` | 部分 — `SendPacket(null)` flush 路径未直接测试 |
| `FFmpegSwrContext` | `FFmpegSwrContextTests.cs` | 部分 — 只测了一种转换方向，缺少 same-format passthrough、`Drain` 在无数据时返回空 |

### SidereFlow.Media 命名空间

| 类 | 测试文件 | 覆盖情况 |
|---|---|---|
| `AudioDecoderCore` | `AudioDecoderCoreTests.cs` | 部分 — 见下 |
| `AudioDecoder` | `AudioDecoderTests.cs` | 部分 — 见下 |

**`AudioDecoderCore` 缺失场景：**
- 构造函数参数校验（空路径、非正 sampleRate/channels、不支持的 sampleFormat）
- `Dispose` 后调用 `ReadInto` 抛 `ObjectDisposedException`
- `Dispose` 幂等性
- 空 destination span 返回 0

**`AudioDecoder` 缺失场景：**
- `ReadBytes` 在 `IsEndOfStream` 时返回 `EndOfStream`（已到流末再调用）
- `Dispose` 幂等性
- `ReadBytes` 负数参数抛 `ArgumentOutOfRangeException`

---

## 测试代码规范问题

### 1. 格式问题（源自原始代码，非本次新增）

以下文件存在明显的格式错误，是代码被机械拼接的痕迹，不符合工程规范：

**`FFmpegPacketFrameBufferTests.cs`**
```csharp
// 两条语句挤在同一行，缺少换行
frame.Dispose();
frame.Dispose();packet.Dispose();  // ← 应换行
```

**`AudioDecoderCoreTests.cs`**
```csharp
if (bytesRead == 0)break;  // ← 应换行
```

**`FFmpegTestContext.cs`**
```csharp
"SidereFlow.Media.Tests",Guid.NewGuid().ToString("N"));  // ← 逗号后缺空格/换行
```

### 2. 测试命名不一致

- `FFmpegErrorTests.cs` 中类名为 `FFmpegErrorPureTests` / `FFmpegErrorNativeTests`，但文件名是 `FFmpegErrorTests.cs`，不对应。
- `AudioDecoderTests` 中 `ReadFrames_ReturnsDataWithCorrectAlignment` 同时断言了 buffer 复用（`Assert.Same`），将两个独立关注点混入一个测试，应拆分。

### 3. 测试结构问题

**`FFmpegFormatCodecTests.cs` — `CodecContext_CanApplyParametersRestoreChannelLayoutAndReceiveFrame`**

这个测试名称描述了三件事（apply parameters、restore channel layout、receive frame），实际上是三个独立场景被合并进一个测试。单个测试失败时无法快速定位是哪个步骤出了问题。

**`FFmpegSwrContextTests.cs` — `SwrContext_CanConvertDecodedMonoFrameToStereo48kS16`**

方法标注了 `unsafe` 但方法体内没有任何 unsafe 操作，`unsafe` 修饰符是多余的。

### 4. 魔法数字

`FFmpegPacketFrameBufferTests.cs` 中：
```csharp
var expected = Enumerable.Range(1, buffer.GetBufferSize(4))
    .Select(value => (byte)value)
    .ToArray();
```
`4`（sampleCount）和 `1`（Range 起始值）没有命名，意图不明确。

### 5. `OpenedAudioDecoder` 的职责边界

`OpenedAudioDecoder` 是测试辅助类，但它的 `TryReadNextFrame` 包含了完整的 packet 读取 + 发送 + 接收循环逻辑，实际上是在重复实现 `AudioDecoderCore` 的内部逻辑。这使得测试辅助类本身也需要被信任是正确的，增加了测试的间接性。对于 `FFmpegFormatCodecTests` 和 `FFmpegSwrContextTests` 这类针对底层 wrapper 的测试，直接操作 FFmpeg API 会更清晰。

### 6. `FFmpegTestContext.EnsureNativeLibrariesAvailable` 的 `static` 设计

该方法是 `static` 的，但 `FFmpegNativeCollection` fixture 的初始化已经在构造函数里调用了它。`FFmpegErrorNativeTests` 没有注入 `FFmpegTestContext`，却依赖 native 库已被初始化——这依赖了 xUnit collection fixture 的执行顺序，是隐式依赖，脆弱。`FFmpegErrorNativeTests` 应该也注入 `FFmpegTestContext`。

---

## 总结

| 维度 | 评价 |
|---|---|
| 覆盖率 | 主要路径覆盖，边界条件和错误路径有缺口 |
| 格式 | 多处格式错误（语句挤行、缺换行）|
| 测试粒度 | 部分测试混合了多个关注点 |
| 命名 | 基本清晰，少数不一致 |
| 辅助类设计 | `OpenedAudioDecoder` 逻辑过重 |
| 隐式依赖 | `FFmpegErrorNativeTests` 依赖 fixture 顺序 |
