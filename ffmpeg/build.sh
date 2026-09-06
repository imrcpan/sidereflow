#!/bin/bash -e

TARGET_PLATFROM=$TARGET_PLATFROM

ROOTDIR=$PWD

ROOTDIR_SRC=$ROOTDIR/ffmpeg-src
ROOTDIR_BUILD=$ROOTDIR/ffmpeg-build

rm -rf $ROOTDIR_SRC
rm -rf $ROOTDIR_BUILD

apt update -qq && apt -y upgrade
apt install -y git make gcc g++ pkg-config

apt install -y \
    nasm \
    libx264-dev \
    libx265-dev libnuma-dev \
    libvpx-dev \
    libopus-dev \
    libdav1d-dev \
    autoconf \
    automake \
    build-essential \
    cmake \
    libass-dev \
    libfreetype6-dev \
    libgnutls28-dev \
    libmp3lame-dev \
    libsdl2-dev \
    libtool \
    libva-dev \
    libvdpau-dev \
    libvorbis-dev \
    libxcb1-dev \
    libxcb-shm0-dev \
    libxcb-xfixes0-dev \
    meson \
    ninja-build \
    pkg-config \
    texinfo \
    wget \
    yasm \
    zlib1g-dev

git clone --branch release/9.0 --depth 1 https://git.ffmpeg.org/ffmpeg.git $ROOTDIR_SRC

cd ffmpeg-src

CONFIGURE_ARGS=(
    # disable
    --disable-autodetect
    --disable-everything
    # artifact
    --enable-shared
    --disable-static
    --disable-ffmpeg
    --disable-ffplay
    --disable-ffprobe
    # basic
    --enable-gpl
    --enable-nonfree
    # protocol
    --enable-protocol=file
    # audio demuxer
    --enable-demuxer=flac
    --enable-demuxer=mp3
    --enable-demuxer=aac
    --enable-demuxer=wav
    --enable-demuxer=w64
    --enable-demuxer=ogg
    --enable-demuxer=asf
    --enable-demuxer=aiff
    --enable-demuxer=au
    --enable-demuxer=amr
    # video demuxer
    --enable-demuxer=mov
    --enable-demuxer=matroska
    --enable-demuxer=avi
    --enable-demuxer=flv
    --enable-demuxer=mpegts
    --enable-demuxer=hls
    # parser
    --enable-parser=flac
    --enable-parser=aac
    --enable-parser=mpegaudio
    # audio decoder
    --enable-decoder=aac
    --enable-decoder=mp3
    --enable-decoder=opus
    --enable-decoder=vorbis
    --enable-decoder=flac
    --enable-decoder=pcm_s16le
    --enable-decoder=ac3
    --enable-decoder=eac3
    # video decoder
    --enable-decoder=h264
    --enable-decoder=hevc
    --enable-decoder=vp8
    --enable-decoder=vp9
    --enable-decoder=av1
    --enable-decoder=mpeg4
    --enable-decoder=mpeg2video
    --enable-decoder=h263
    --enable-decoder=mjpeg
    # filter
    --enable-filter=scale
    --enable-filter=volume
    --enable-filter=aresample
    # other
    --enable-network
    --enable-swscale
    --enable-swresample
    --enable-avfilter
    --enable-hwaccels
)

echo
echo "Build args: ${CONFIGURE_ARGS[@]}"

PLATFORM=windows_x86_64

if [ -z "$TARGET_PLATFROM" ] || [ "$TARGET_PLATFROM" = "$PLATFORM" ]; then
    echo
    echo "Building platform $PLATFORM."

    git clean -xfd

    apt install -y \
        mingw-w64 \
        gcc-mingw-w64-x86-64 \
        g++-mingw-w64-x86-64

    echo "Running configure..."
    ./configure --prefix=$ROOTDIR_BUILD/$PLATFORM \
        --target-os=mingw32 \
        --arch=x86_64 \
        --enable-cross-compile \
        --cross-prefix=x86_64-w64-mingw32- \
        --cc=x86_64-w64-mingw32-gcc \
        --cxx=x86_64-w64-mingw32-g++ \
        --ar=x86_64-w64-mingw32-ar \
        --nm=x86_64-w64-mingw32-nm \
        --ranlib=x86_64-w64-mingw32-ranlib \
        --strip=x86_64-w64-mingw32-strip \
        "${CONFIGURE_ARGS[@]}"

    make -j$(nproc)
    make install

    PLATFORM_BIN="$ROOTDIR_BUILD/$PLATFORM/bin/"

    dll_libgcc_s_seh=$(x86_64-w64-mingw32-gcc -print-file-name=libgcc_s_seh-1.dll)
    cp -v "$dll_libgcc_s_seh" $PLATFORM_BIN
fi

PLATFORM=linux_x86_64

if [ -z "$TARGET_PLATFROM" ] || [ "$TARGET_PLATFROM" = "$PLATFORM" ]; then
    echo
    echo "Building platform $PLATFORM."

    git clean -xfd

    echo "Running configure..."
    ./configure --prefix=$ROOTDIR_BUILD/$PLATFORM \
        --target-os=linux \
        --arch=x86_64 \
        "${CONFIGURE_ARGS[@]}"

    make -j$(nproc)
    make install
fi

echo
echo "All build complete."
