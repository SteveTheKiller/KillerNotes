#!/bin/bash
# Builds what the Linux app records, stores and transcribes with, for the Linux packages:
#   third_party/audio/linux/make-audio.sh <output folder>
# That is libFLAC.so, libmp3lame.so and libkn_speech.so with whisper.cpp. They are not kept in git. The
# sources are the tarballs one folder up, and each has to match the SHA-256 in README.md there.
# Needs tar, xz, make, gcc, g++ and CMake 3.22 or later.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the libraries.}")
here=$(cd "$(dirname "$0")" && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$output"

unpack() {
    echo "$2  $here/../$1" | sha256sum -c --status || { echo "$1 does not match its pinned SHA-256. Refusing to build." >&2; exit 1; }
    mkdir -p "$work/$3"
    tar -xf "$here/../$1" -C "$work/$3" --strip-components 1
}
run() { "$@" > "$work/log" 2>&1 || { tail -30 "$work/log" >&2; exit 1; }; }

unpack flac-1.5.0.tar.xz f2c1c76592a82ffff8413ba3c4a1299b6c7ab06c734dee03fd88630485c2b920 flac
unpack lame-3.100.tar.gz ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e lame
unpack whisper.cpp-1.9.5.tar.gz 645445da884df6dbd52b30f82d7be7c01d1767c938714e477e786b88d529e9f4 whisper

# The header keeps the libraries loading on distributions older than this one.
older="-include $(realpath "$here/../../sqlcipher/glibc-compat.h")"
flags="-O2 -std=gnu17 $older"
hardened="-Wl,-z,relro,-z,now -Wl,-z,noexecstack"

cd "$work/flac"
run ./configure --enable-shared --disable-static --disable-ogg --disable-programs --disable-examples \
    --disable-cpplibs --disable-doxygen-docs --disable-multithreading "LDFLAGS=$hardened"
run make -j"$(nproc)" "CFLAGS=$flags"
install -m 644 "$(realpath src/libFLAC/.libs/libFLAC.so)" "$output/libFLAC.so"

# LAME lists this old symbol for export and no longer has it, so linking fails with it there.
cd "$work/lame"
sed -i '/lame_init_old/d' include/libmp3lame.sym
run ./configure --enable-shared --disable-static --disable-frontend "CFLAGS=-O2 -std=gnu17" "LDFLAGS=$hardened"
run make -j"$(nproc)" "CFLAGS=$flags"
install -m 644 "$(realpath libmp3lame/.libs/libmp3lame.so)" "$output/libmp3lame.so"

# The C++ library goes inside, because an older system has an older one.
run cmake -S "$here" -B "$work/speech" -DCMAKE_BUILD_TYPE=Release "-DWHISPER_SOURCE=$work/whisper" \
    "-DCMAKE_C_FLAGS=$older" "-DCMAKE_CXX_FLAGS=$older" \
    "-DCMAKE_SHARED_LINKER_FLAGS=-static-libgcc -static-libstdc++ $hardened" \
    "-DCMAKE_MODULE_LINKER_FLAGS=-static-libgcc -static-libstdc++ $hardened"
run cmake --build "$work/speech" --target kn_speech -j"$(nproc)"
# Each library is taken under the name the others ask for. whisper.cpp builds for more processors than the four
# that CMakeLists.txt names, and the others stay behind.
find "$work/speech" -name 'lib*.so*' -type f | while read -r file; do
    name=$(objdump -p "$file" | awk '$1 == "SONAME" { print $2 }')
    name=${name:-$(basename "$file")}
    case "$name" in
        libggml-cpu-x64.so|libggml-cpu-sse42.so|libggml-cpu-sandybridge.so|libggml-cpu-haswell.so) ;;
        libggml-cpu-*) continue ;;
    esac
    install -m 644 "$file" "$output/$name"
done

strip --strip-unneeded "$output"/*.so*
ls -l "$output"
newest=$(objdump -T "$output"/*.so* | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -1)
echo "Newest glibc needed: $newest"
# Ubuntu 22.04 has 2.35.
[ "$(printf '%s\n2.35\n' "$newest" | sort -V | tail -1)" = 2.35 ] || { echo "That is too new for Ubuntu 22.04." >&2; exit 1; }
