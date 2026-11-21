# Archive: SidereFlow.Media FFmpeg work log

## Session summary
This archive records the full context of the recent `SidereFlow.Media` FFmpeg work so it can be resumed later without re-discovery.

Date context:
- Session date: `2026-05-28` UTC
- Branch during work: `main`
- Remote used for sync: `xdm`

Repository sync performed before implementation:
- Ran `git pull xdm main` before the media implementation work.
- Ran `git pull xdm main` again before the FFmpeg-wrapper refactor work.

## Goals completed
### 1) Pull-based audio decoder example
Implemented a pull-based audio decoder example under `SidereFlow.Media` using `FFmpeg.AutoGen`.

Intent:
- Decoder must **not主动 push** data to output.
- Output side should call into decoder and request the next chunk.
- Decoder returns the requested PCM segment; caller copies it into its own output buffer.

Delivered behavior:
- `AudioDecoderExample` exposes a simple pull API.
- Supports `ReadFrames(...)` and `ReadBytes(...)`.
- Returns `AudioDecoderChunk` with `Buffer`, `Offset`, `Length`, `IsEndOfStream`.
- Exposes `AudioDecoderOutputFormat` with sample rate, channels, sample format, bytes per sample and `BlockAlign`.
- Uses `FFmpeg.AutoGen` for:
  - input open / demux
  - audio stream selection
  - decoder open
  - frame receive loop
  - resample to requested output format
  - decoder flush and resampler drain

Initial implementation commit:
- `e1c5b9d` `feat(media): add pull-based audio decoder example`

## 2) FFmpeg wrapper refactor + example2
User then requested alignment with the existing `SidereFlow.Media.FFmpeg` style and asked to complete all wrapper pieces needed by the example while minimizing unrelated changes.

Refactor result:
- The original example logic was split into reusable FFmpeg helper wrappers plus a shared pull-reader core.
- `AudioDecoderExample` became a thin wrapper over the shared reader.
- Added `AudioDecoder` as a second usage shape that reuses an internal managed buffer to reduce repeated allocations on the caller-facing path.

### Shared decoding core added
- `src/client/SidereFlow.Media/AudioDecoderPullReader.cs`

Responsibilities:
- open format and codec contexts
- own `FFmpegPacket`, `FFmpegFrame`, `FFmpegSwrContext`
- manage pending PCM buffer
- handle `EAGAIN`, EOF, decoder flush, resampler drain
- validate pull requests are aligned to output `BlockAlign`

### FFmpeg helper wrappers added
All of these were created to match the existing `SidereFlow.Media.FFmpeg` wrapper direction:
- `src/client/SidereFlow.Media/FFmpeg/FFmpegFormatContext.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegCodecContext.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegAudioBuffer.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegSwrContext.cs`

Already-existing FFmpeg support files in repo that these now work with:
- `src/client/SidereFlow.Media/FFmpeg/FFmpegError.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegExpection.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegFrame.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegPacket.cs`

### Example classes after refactor
- `src/client/SidereFlow.Media/AudioDecoderExample.cs`
  - allocates a fresh managed buffer per call
- `src/client/SidereFlow.Media/AudioDecoder.cs`
  - reuses an internal managed buffer and returns slices over it
  - better fit for callback/output-loop usage when caller immediately copies data out

Refactor commit:
- `7a3a2b3` `refactor(media): split ffmpeg decoder helpers`

## 3) Detailed FFmpeg namespace test project
User requested a new detailed test suite for the FFmpeg namespace.

### Planning decisions that were made
The chosen testing direction was:
- test scope: **internal FFmpeg wrapper layer** plus internal reader integration
- access strategy: add `InternalsVisibleTo` for direct testing of internal wrapper types
- framework: `xUnit`
- platform/runtime assumption: tests should depend on native FFmpeg availability rather than only pure-managed tests

### Production code change for testing
Added friend assembly access:
- `src/client/SidereFlow.Media/Properties/AssemblyInfo.cs`

Content:
- `[assembly: InternalsVisibleTo("SidereFlow.Media.Tests")]`

### Test project added
- `src/client/SidereFlow.Media.Tests/SidereFlow.Media.Tests.csproj`
- added to solution `src/client/SidereFlow.sln`

Important detail:
- Test project targets `net10.0` rather than `net9.0`.
- Reason: current machine has `.NET 10` runtime installed, but **does not have .NET 9 runtime**, so `dotnet test` with `net9.0` testhost could not run locally.
- The production library remains `net9.0`.

### Test infrastructure added
Files:
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegNativeCollection.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegTestContext.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/WaveTestFileFactory.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/OpenedAudioDecoder.cs`

Infrastructure behavior:
- Initializes FFmpeg.AutoGen bindings for test startup.
- Verifies native FFmpeg is loadable.
- Generates temporary PCM16 WAV sample files at runtime (no binary sample files committed to repo).
- Cleans temp directory on teardown.

### Test files added
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegErrorTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegPacketFrameBufferTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegFormatCodecTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegSwrContextTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/AudioDecoderPullReaderTests.cs`

### Test coverage intent
#### Pure managed / no native dependency
`FFmpegErrorPureTests` covers:
- `FfmpegError.ThrowIfError(0)` does not throw
- `FfmpegError.IsEndOfFile(...)`
- `FfmpegError.IsAgain(...)`
- `FFmpegException` preserves `ErrorCode`

#### Native-dependent tests
These require FFmpeg.AutoGen to successfully bind usable native FFmpeg libraries:
- packet/frame allocation and unref/dispose behavior
- audio buffer allocation and managed copy roundtrip
- format open and audio stream discovery
- codec parameter application and initial frame receive flow
- swr conversion / drain behavior
- `AudioDecoderPullReader` chunked and large reads, alignment enforcement, EOF progression

Test commit:
- `c10c8dd` `test(media): add ffmpeg integration tests`

## Files added or changed in this whole task chain
### Media implementation / refactor
- `src/client/SidereFlow.Media/AudioDecoderExample.cs`
- `src/client/SidereFlow.Media/AudioDecoder.cs`
- `src/client/SidereFlow.Media/AudioDecoderPullReader.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegFormatContext.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegCodecContext.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegAudioBuffer.cs`
- `src/client/SidereFlow.Media/FFmpeg/FFmpegSwrContext.cs`
- `src/client/SidereFlow.Media/SidereFlow.Media.csproj`

### Testing
- `src/client/SidereFlow.Media/Properties/AssemblyInfo.cs`
- `src/client/SidereFlow.Media.Tests/SidereFlow.Media.Tests.csproj`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegNativeCollection.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegTestContext.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/WaveTestFileFactory.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/OpenedAudioDecoder.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegErrorTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegPacketFrameBufferTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegFormatCodecTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/FFmpegSwrContextTests.cs`
- `src/client/SidereFlow.Media.Tests/FFmpeg/AudioDecoderPullReaderTests.cs`
- `src/client/SidereFlow.sln`

## Validation results
### Build
Successful builds achieved:
- `dotnet build src/client/SidereFlow.Media/SidereFlow.Media.csproj -v minimal`
- `dotnet build src/client/SidereFlow.sln -v minimal`

### Test execution result
`dotnet test src/client/SidereFlow.Media.Tests/SidereFlow.Media.Tests.csproj --no-build -v minimal`

Observed result on current machine:
- `3 passed`
- `12 failed`

Failure mode:
- Tests do not fail because of assertion logic in managed code.
- They fail because `FFmpeg.AutoGen` binding initialization succeeds, but the native call path still throws `System.NotSupportedException` when probing `ffmpeg.avutil_version()`.
- The test harness wraps that into a clear message:
  - system FFmpeg native libraries are required and must be compatible/discoverable for FFmpeg.AutoGen.

Interpretation:
- The current environment is **not usable for native FFmpeg integration tests** as-is.
- This is likely due to missing or incompatible system FFmpeg shared libraries for the binding layout expected by `FFmpeg.AutoGen 8.1.0` on this Linux environment.

## Important environment constraints discovered
### .NET runtime
- Installed SDK/runtime on machine: `.NET 10`
- Missing runtime needed for `net9.0` testhost execution
- Therefore tests were switched to `net10.0` while library remains `net9.0`

### FFmpeg native dependency
- `FFmpeg.GPL` package currently present in the repo only contains `win-x64` native runtime assets.
- On Linux, the package does **not** supply usable native `.so` libraries.
- Therefore Linux test execution depends on system-installed FFmpeg shared libraries.
- In this environment, those bindings are still not usable by `FFmpeg.AutoGen`.

## Current git state after this archive write
At the time this archive was generated, the repository had these relevant local commits:
- `c10c8dd` `test(media): add ffmpeg integration tests`
- `7a3a2b3` `refactor(media): split ffmpeg decoder helpers`
- `e1c5b9d` `feat(media): add pull-based audio decoder example`

State before writing this archive:
- local branch was `ahead 1` of `xdm/main`
- that ahead commit was `c10c8dd`

Note:
- This archive file itself will create an additional working tree change unless committed afterward.

## Recommended next steps for future continuation
### If continuing media implementation
- Hook `AudioDecoder` or `AudioDecoderPullReader` into `AudioOutput` / `AudioPlayer` once playback plumbing is ready.
- Prefer `AudioDecoder` if the caller consumes the returned chunk immediately and wants to reduce managed allocations.

### If continuing test enablement on Linux
- Verify actual native library names and versions expected by `FFmpeg.AutoGen 8.1.0`.
- Install compatible system packages for:
  - `libavutil`
  - `libavcodec`
  - `libavformat`
  - `libswresample`
- Confirm whether `ffmpeg.RootPath` should be pointed to a custom unpacked native library directory.
- Re-run:
  - `dotnet build src/client/SidereFlow.sln -v minimal`
  - `dotnet test src/client/SidereFlow.Media.Tests/SidereFlow.Media.Tests.csproj --no-build -v minimal`

### If standardizing cross-platform support
- Decide whether `SidereFlow.Media` should officially support Linux/macOS locally or only Windows first.
- If Linux support is desired, add a deterministic native library acquisition strategy rather than depending on ambient system installation.

## Short memory summary
If resuming later, the key memory is:
- A pull-based FFmpeg audio decoder pipeline now exists in `SidereFlow.Media`.
- The decoder logic is refactored into reusable FFmpeg wrappers and `AudioDecoderPullReader`.
- `AudioDecoder` is the more allocation-aware example for output-callback usage.
- A dedicated `SidereFlow.Media.Tests` xUnit project now exists with both pure and native-dependent tests.
- Native FFmpeg tests currently do not pass on this Linux machine because FFmpeg.AutoGen cannot successfully use a compatible native FFmpeg runtime here.
