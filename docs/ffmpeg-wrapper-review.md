# SidereFlow.Media.FFmpeg 工程实践分析

设计前提：最大性能，边界检查和指针释放检查尽可能交给上游，只保留上游难以检查的绝对必要检查。

---

## 问题

### 1. `FFmpegAudioBuffer` — `disposed` 字段是 `public` ✅ 已修复

**文件：** `FFmpegAudioBuffer.cs:13`

`disposed` 已改为 `private`，并新增 `public bool Disposed => disposed;` 只读属性。同样适用于 `FFmpegPacket`、`FFmpegFrame`、`FFmpegCodecContext`、`FFmpegSwrContext`、`FFmpegFormatContext`。

---

### 2. `FFmpegAudioBuffer.Dispose` — 双重释放风险

**文件：** `FFmpegAudioBuffer.cs:71-77`

```csharp
if (pointer != null)
{
    if (pointer[0] != null)
        ffmpeg.av_free(pointer[0]);   // 手动释放 pointer[0]
    var ptr = pointer;
    ffmpeg.av_freep(&ptr);            // 再释放 pointer 本身（pointer array）
}
```

`av_samples_alloc_array_and_samples` 分配的内存布局是：`pointer` 是一个指针数组，`pointer[0]` 是实际的样本数据，`pointer` 本身是数组容器。`av_freep` 只释放传入的指针（即 pointer array 本身），不会递归释放 `pointer[0]`，所以手动 `av_free(pointer[0])` 是必要的。

但问题在于：`av_freep(&ptr)` 传入的是局部变量 `ptr` 的地址，而不是 `pointer` 字段的地址，所以 `av_freep` 将 `ptr` 置零，但 `pointer` 字段本身不变（它是 `readonly`，也无法改变）。这是正确的——`readonly` 字段本来就不能被置零。但这意味着 `pointer` 字段在 `Dispose` 后仍然指向已释放的内存，如果 `disposed` 字段被外部篡改（见问题 1），会导致 use-after-free。

这个问题在 `disposed` 改为 `private` 后风险大幅降低，但仍值得记录。

---

### 3. `FFmpegAudioBuffer.CopyToManaged` — `sampleCount <= 0` 检查 ✅ 保留（必要）

**文件：** `FFmpegAudioBuffer.cs`

经验证，`swr_convert` 在 drain 路径下可以合法返回 0（resampler 内部无积压样本），此时 `av_samples_get_buffer_size(0)` 返回 `EINVAL`。这是 FFmpeg API 的正常行为，不是上游逻辑错误，检查属于"上游难以防御的绝对必要"情形，应保留。

---

### 4. `FFmpegSwrContext` — `Convert` 和 `Drain` 每次调用都分配托管数组

**文件：** `FFmpegSwrContext.cs:56-98`

`Convert` 和 `Drain` 每次都 `new byte[]`，在音频解码的热路径上会产生持续的 GC 压力。这是当前架构的固有问题（`AudioDecoderCore` 的 `pendingBuffer` 字段接收这个数组），但值得记录为已知的性能权衡点。

如果未来需要优化，可以让调用方传入 `Span<byte>` 目标缓冲区，完全消除这里的分配。

---

### 5. `FFmpegException` — `public` 可见性与命名空间不一致

**文件：** `FFmpegExpection.cs:3`

`FFmpegException` 是 `public`，但同命名空间下的所有其他类型都是 `internal`。如果这是有意为之（让上游可以 catch 具体类型），则合理；但如果上游只需要 catch `Exception` 或通过 `FfmpegError` 的返回值判断，则 `public` 是不必要的暴露。

另外，文件名是 `FFmpegExpection.cs`（拼写错误，少了 `i`），与类名 `FFmpegException` 不一致。

---

### 6. `FFmpegError.GetErrorMessage` — `stackalloc` 大小

**文件：** `FFmpegError.cs:31`

```csharp
Span<byte> buffer = stackalloc byte[1024];
```

FFmpeg 的 `av_strerror` 文档建议缓冲区大小为 `AV_ERROR_MAX_STRING_SIZE`（64 字节）。1024 字节是 16 倍过大，在错误路径上浪费栈空间。错误路径不是热路径，影响有限，但仍是不必要的。

---

## 无问题项

- `FFmpegPacket`、`FFmpegFrame`：结构简洁，`Unref`/`Dispose` 分离正确。
- `FFmpegFormatContext`：构造函数的异常安全（`find_stream_info` 失败时 `close_input`）处理正确。
- `FFmpegCodecContext.EnsureAudioChannelLayout`：fallback 逻辑合理，是上游难以处理的边界情况。
- `FFmpegSwrContext` 构造函数的 `finally` 块正确释放了 `outputChannelLayout`。
- 所有 `Dispose` 使用局部变量传指针给 `av_*_free`，符合 FFmpeg 的 `av_freep` 语义。
