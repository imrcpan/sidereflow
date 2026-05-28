#!/usr/bin/env bash
set -e

FFMPEG_LIB_DIR="/tmp/ffmpeg-n8.1-latest-linux64-gpl-shared-8.1/lib"
FFMPEG_URL="https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-n8.1-latest-linux64-gpl-shared-8.1.tar.xz"

if [ ! -d "$FFMPEG_LIB_DIR" ]; then
  echo "Downloading FFmpeg n8.1 Linux shared libs..."
  curl -L "$FFMPEG_URL" -o /tmp/ffmpeg-linux.tar.xz
  tar -xf /tmp/ffmpeg-linux.tar.xz -C /tmp/
fi

dotnet test "$(dirname "$0")/client/SidereFlow.Media.Tests/SidereFlow.Media.Tests.csproj" \
  -p:FFmpegLinuxLibDir="$FFMPEG_LIB_DIR"
