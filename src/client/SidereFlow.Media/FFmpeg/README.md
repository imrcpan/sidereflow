# SidereFlow.Media.FFmpeg

Managed wrapper layer around FFmpeg's native C API for audio decoding and resampling. Built on `FFmpeg.AutoGen` 8.1.0 and `FFmpeg.GPL` native libraries.

## Design principles

- **Maximum performance** — all classes use `unsafe` pointers directly, no intermediate abstractions in hot paths.
- **Minimal validation** — bounds checks and null-pointer guards are deferred to the caller when the caller is better positioned to enforce them. Only checks that the caller cannot reasonably perform are kept.
- **Dispose once** — every type that holds native resources implements `IDisposable` with an idempotent `Dispose` guarded by a `private bool disposed` field. Public inspection is via a read-only `Disposed` property.
- **Error wrapping** — all FFmpeg return codes flow through `FfmpegError`, which translates negative return codes into `FFmpegException` with a human-readable error message from `av_strerror`.

## Classes

| Class | Wraps | Responsibility |
|---|---|---|
| `FFmpegFormatContext` | `AVFormatContext` | Opens a media file, reads stream info, finds the best audio stream, and reads packets via `av_read_frame`. |
| `FFmpegCodecContext` | `AVCodecContext` | Allocates a codec context for a given codec, applies codec parameters from a stream, opens the decoder, and runs the send-packet / receive-frame decode loop. |
| `FFmpegPacket` | `AVPacket` | Allocates an `AVPacket` used for reading compressed data from the format context and feeding it into the decoder. Callers must `Unref` between uses. |
| `FFmpegFrame` | `AVFrame` | Allocates an `AVFrame` that receives decoded (uncompressed) audio data from the decoder. Callers must `Unref` between uses. |
| `FFmpegSwrContext` | `SwrContext` | Audio resampler — converts decoded frames from the source sample rate / channel layout / sample format to a desired output format. Provides `Convert` (per-frame) and `Drain` (flush remaining samples at end of stream). |
| `FFmpegAudioBuffer` | native sample buffer | Allocates a planar audio buffer via `av_samples_alloc_array_and_samples` and copies data into a managed `byte[]` for consumption by managed code. |
| `FfmpegError` | — | Static utility: translates FFmpeg error codes into exceptions (`ThrowIfError`), checks for sentinel codes (`IsEndOfFile`, `IsAgain`), and formats error messages (`GetErrorMessage`). |
| `FFmpegException` | — | Public exception type carrying the FFmpeg error code. The only `public` type in this namespace; everything else is `internal`. |

## Data flow

```
filepath ──► FFmpegFormatContext ──► av_read_frame ──► FFmpegPacket
                  │                                       │
                  │ FindBestAudioStream                   │ codecContext.SendPacket
                  ▼                                       ▼
           AVCodec* ──────► FFmpegCodecContext ◄──────────┘
                                    │
                                    │ codecContext.ReceiveFrame
                                    ▼
                              FFmpegFrame ──► FFmpegSwrContext.Convert ──► byte[]
                                                                              │
                                    FFmpegAudioBuffer ◄──────────────────────┘
```

1. `FFmpegFormatContext` opens the media file and locates the best audio stream.
2. `FFmpegCodecContext` is created from the stream's codec and opened.
3. In a loop: `FFmpegFormatContext.ReadFrame` reads a compressed `FFmpegPacket`, `FFmpegCodecContext.SendPacket` feeds it to the decoder, and `FFmpegCodecContext.ReceiveFrame` produces a decoded `FFmpegFrame`.
4. `FFmpegSwrContext.Convert` resamples the frame into a managed `byte[]`.
5. At end of stream, a null packet is sent to flush the decoder, and `FFmpegSwrContext.Drain` retrieves any remaining resampled samples.

The primary consumer of this namespace is `AudioDecoderPullReader` in `SidereFlow.Media.Audio`, which implements a pull-based API (`ReadInto(Span<byte>)`) on top of this push-API decode loop.

## Dependencies

- `FFmpeg.AutoGen` 8.1.0 — C# bindings for FFmpeg's C API.
- `FFmpeg.GPL` — native FFmpeg shared libraries (`.so` / `.dll`).
- `ffmpeg.RootPath` can be set at runtime to point to native library location.
