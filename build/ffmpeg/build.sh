#!/usr/bin/env bash
# Tottepeta に同梱する ffmpeg を、書き出しに使う機能だけで Windows x64 向けにクロスビルドする（Ubuntu + mingw-w64）。
#
#   build/ffmpeg/build.sh lgpl  … libx264 なし。GPU（NVENC / QSV / AMF）と Windows 標準（Media Foundation）のエンコーダ
#   build/ffmpeg/build.sh gpl   … 上に加えて libx264
#
# 出力（out/）:
#   ffmpeg-<variant>-win64.zip     ffmpeg.exe（静的リンク）+ LICENSE + README（版・configure・ソースの入手先）
#   ffmpeg-<variant>-sources.tar   この ffmpeg.exe を作ったソース一式とこのスクリプト（GPL / LGPL のソース提供用）
#
# 必要なもの: mingw-w64 nasm pkg-config make cmake git curl xz-utils zip
set -euo pipefail

VARIANT="${1:?usage: build.sh lgpl|gpl}"
[[ "$VARIANT" == lgpl || "$VARIANT" == gpl ]] || { echo "variant must be lgpl or gpl" >&2; exit 2; }

HERE="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=versions.env
source "$HERE/versions.env"

WORK="${WORK:-$PWD/work-$VARIANT}"
OUT="${OUT:-$PWD/out}"
PREFIX="$WORK/prefix"
SRC="$WORK/src"
HOST=x86_64-w64-mingw32
JOBS="$(nproc)"
LOGS="$WORK/logs"
mkdir -p "$PREFIX" "$SRC" "$OUT" "$LOGS"
export PKG_CONFIG_PATH="$PREFIX/lib/pkgconfig"
export PKG_CONFIG_LIBDIR="$PREFIX/lib/pkgconfig"

# 各段階の出力はログファイルに残し、失敗したらどの段階かとログの末尾を出す（CI で原因が分かるように）。
STEP=""
run() { # name command...
  STEP="$1"; shift
  echo "::group::$STEP"
  echo "+ $*"
  if ! "$@" >"$LOGS/$STEP.log" 2>&1; then
    echo "::endgroup::"
    echo "::error::$STEP failed（$LOGS/$STEP.log）"
    tail -n 80 "$LOGS/$STEP.log"
    [[ "$STEP" == ffmpeg-configure && -f "$SRC/ffmpeg/ffbuild/config.log" ]] && { echo "--- ffbuild/config.log"; tail -n 80 "$SRC/ffmpeg/ffbuild/config.log"; }
    exit 1
  fi
  echo "::endgroup::"
}

fetch_git() { # name url ref
  local dir="$SRC/$1"
  if [[ ! -d "$dir" ]]; then
    git init -q "$dir"
    git -C "$dir" remote add origin "$2"
  fi
  git -C "$dir" fetch -q --depth 1 origin "$3"
  git -C "$dir" checkout -q FETCH_HEAD
}

# --- ffmpeg 本体（公式のリリース tarball。SHA256 で照合）
if [[ ! -d "$SRC/ffmpeg" ]]; then
  curl -sSfL -o "$SRC/ffmpeg-$FFMPEG_VERSION.tar.xz" "https://ffmpeg.org/releases/ffmpeg-$FFMPEG_VERSION.tar.xz"
  echo "$FFMPEG_SHA256  $SRC/ffmpeg-$FFMPEG_VERSION.tar.xz" | sha256sum -c -
  mkdir -p "$SRC/ffmpeg"
  tar -xJf "$SRC/ffmpeg-$FFMPEG_VERSION.tar.xz" -C "$SRC/ffmpeg" --strip-components=1
fi

# --- NVENC のヘッダ（ヘッダのみ。実行時にドライバの DLL を読み込む）
fetch_git nv-codec-headers https://github.com/FFmpeg/nv-codec-headers.git "refs/tags/$NV_CODEC_HEADERS_TAG"
run nv-codec-headers make -C "$SRC/nv-codec-headers" PREFIX="$PREFIX" install

# --- AMF のヘッダ（ヘッダのみ。実行時にドライバの DLL を読み込む）
fetch_git AMF https://github.com/GPUOpen-LibrariesAndSDKs/AMF.git "refs/tags/$AMF_TAG"
mkdir -p "$PREFIX/include/AMF"
cp -r "$SRC/AMF/amf/public/include/." "$PREFIX/include/AMF/"

# --- Quick Sync のディスパッチャ（静的ライブラリ。実行時に Intel の DLL を読み込む）
fetch_git libvpl https://github.com/intel/libvpl.git "refs/tags/$LIBVPL_TAG"
run libvpl-configure cmake -S "$SRC/libvpl" -B "$WORK/libvpl-build" -G "Unix Makefiles" \
  -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_C_COMPILER=$HOST-gcc -DCMAKE_CXX_COMPILER=$HOST-g++ -DCMAKE_RC_COMPILER=$HOST-windres \
  -DCMAKE_INSTALL_PREFIX="$PREFIX" -DCMAKE_INSTALL_LIBDIR=lib -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF \
  -DBUILD_TESTS=OFF -DBUILD_EXAMPLES=OFF -DINSTALL_EXAMPLES=OFF -DINSTALL_DEV=ON
run libvpl-build cmake --build "$WORK/libvpl-build" -j "$JOBS"
run libvpl-install cmake --install "$WORK/libvpl-build"
# 静的リンクでは、ディスパッチャ（C++）が使う標準ライブラリと COM のライブラリも ffmpeg にリンクする必要があるが、
# vpl.pc の Libs.private に入っていないため、ffmpeg の configure の検出（pkg-config --static）で失敗する。足しておく。
VPL_PC="$PREFIX/lib/pkgconfig/vpl.pc"
[[ -f "$VPL_PC" ]] || { echo "::error::vpl.pc が見つかりません"; find "$PREFIX" -name '*.pc'; exit 1; }
if grep -q '^Libs.private:' "$VPL_PC"; then sed -i 's/^Libs.private:.*/& -lstdc++ -lole32 -luuid -ladvapi32/' "$VPL_PC"
else echo 'Libs.private: -lstdc++ -lole32 -luuid -ladvapi32' >>"$VPL_PC"; fi

# --- x264（GPL 版のみ）
ENABLE_GPL=()
if [[ "$VARIANT" == gpl ]]; then
  fetch_git x264 https://code.videolan.org/videolan/x264.git "$X264_COMMIT"
  cd "$SRC/x264"
  run x264-configure ./configure --host=$HOST --cross-prefix=$HOST- --prefix="$PREFIX" \
      --enable-static --disable-cli --disable-opencl --enable-strip
  run x264-build make -j "$JOBS"
  run x264-install make install
  cd - >/dev/null
  ENABLE_GPL=(--enable-gpl --enable-libx264 --enable-encoder=libx264)
fi

# --- ffmpeg。書き出し・解析・機能確認（FfmpegProbe）で使うものだけを有効にする。
#     --disable-autodetect で、意図しない（nonfree や GPL の）部品が紛れ込まないようにする。--enable-nonfree は絶対に付けない。
#     録画（H.264 / MP4）は ffmpeg に読ませない。アプリが Media Foundation でデコードし、rawvideo（NV12）をパイプで渡す
#     （ffmpeg 自身の H.264 デコーダは特許の都合で同梱しない。docs/implementation-plan.md §5.2-14）。
#     そのため読み込みに要るのは、映像とカーソルのパイプの rawvideo と、音声（入力ごとの WAV）の wav / pcm_s16le だけ。
#     h264_mf（mfenc.c）は D3D11 の型を前提にしているため、自動検出を止めた分 d3d11va を明示的に有効にする。
cd "$SRC/ffmpeg"
make distclean >/dev/null 2>&1 || true
run ffmpeg-configure ./configure \
  --prefix="$PREFIX" --arch=x86_64 --target-os=mingw32 --cross-prefix=$HOST- \
  --pkg-config=pkg-config --pkg-config-flags=--static \
  --extra-cflags="-I$PREFIX/include" --extra-ldflags="-L$PREFIX/lib -static" \
  --enable-static --disable-shared --disable-debug --disable-doc \
  --disable-autodetect --disable-network --disable-everything \
  --disable-ffplay --disable-ffprobe \
  --enable-w32threads \
  --enable-protocol=file,pipe \
  --enable-demuxer=wav,rawvideo \
  --enable-decoder=pcm_s16le,rawvideo \
  --enable-muxer=mp4,null \
  --enable-bsf=h264_metadata \
  --enable-encoder=aac_mf,h264_mf,h264_amf,h264_nvenc,h264_qsv \
  --enable-mediafoundation --enable-amf --enable-ffnvcodec --enable-nvenc --enable-libvpl \
  --enable-d3d11va \
  --enable-filter=fps,crop,scale,overlay,sendcmd,format,pan,amix,aresample,aformat,null,anull \
  "${ENABLE_GPL[@]}" \
  --extra-version="tottepeta-$VARIANT"
run ffmpeg-build make -j "$JOBS"
$HOST-strip ffmpeg.exe

# --- 配布用の zip
PKG="$WORK/pkg"
rm -rf "$PKG" && mkdir -p "$PKG"
cp ffmpeg.exe "$PKG/"
if [[ "$VARIANT" == gpl ]]; then cp COPYING.GPLv3 "$PKG/LICENSE.txt"; LICENSE_NAME="GPL v3 以降（x264 は GPL v2 以降）"
else cp COPYING.LGPLv2.1 "$PKG/LICENSE.txt"; LICENSE_NAME="LGPL v2.1 以降"; fi
# Linux 上では ffmpeg.exe を実行できないので、configure の引数はビルド時の config.h から取る。
CONFIGURE_LINE="$(sed -n 's/^#define FFMPEG_CONFIGURATION "\(.*\)"$/\1/p' config.h)"
{
  echo "FFmpeg $FFMPEG_VERSION（Tottepeta 同梱版: $VARIANT）"
  echo
  echo "ライセンス: $LICENSE_NAME（LICENSE.txt）"
  echo "Tottepeta 本体とは別の実行ファイルで、Tottepeta は子プロセスとして起動するだけです。"
  echo
  echo "この ffmpeg.exe を作ったソースコード一式（ffmpeg、同梱した部品、ビルドスクリプト）は、"
  echo "この ffmpeg を作った ffmpeg-deps の GitHub Release にある ffmpeg-$VARIANT-sources.tar から入手できます（入手先の URL は末尾に記載）。"
  echo
  echo "部品: ffmpeg $FFMPEG_VERSION / nv-codec-headers $NV_CODEC_HEADERS_TAG / AMF $AMF_TAG / libvpl $LIBVPL_TAG"
  [[ "$VARIANT" == gpl ]] && echo "      x264 $X264_COMMIT"
  echo
  echo "configure: $CONFIGURE_LINE"
} >"$PKG/README.txt"
(cd "$PKG" && zip -q -r "$OUT/ffmpeg-$VARIANT-win64.zip" .)

# --- ソース一式（ソース提供の義務のため。配布した ffmpeg.exe と同じものを再現できること）
SRCPKG="$WORK/srcpkg/ffmpeg-$VARIANT-sources"
rm -rf "$WORK/srcpkg" && mkdir -p "$SRCPKG"
cp "$SRC/ffmpeg-$FFMPEG_VERSION.tar.xz" "$SRCPKG/"
for d in nv-codec-headers libvpl $([[ "$VARIANT" == gpl ]] && echo x264); do
  git -C "$SRC/$d" archive --format=tar --prefix="$d/" HEAD | xz -T0 >"$SRCPKG/$d.tar.xz"
done
# AMF はリポジトリ全体（サンプル・バイナリ込みで約 260MB）ではなく、ビルドに使うヘッダ（MIT）だけを入れる。
git -C "$SRC/AMF" archive --format=tar --prefix="AMF/" HEAD LICENSE.txt amf/public/include | xz -T0 >"$SRCPKG/AMF-headers.tar.xz"
cp "$HERE/build.sh" "$HERE/versions.env" "$SRCPKG/"
tar -C "$WORK/srcpkg" -cf "$OUT/ffmpeg-$VARIANT-sources.tar" "ffmpeg-$VARIANT-sources"

echo "built: $OUT/ffmpeg-$VARIANT-win64.zip ($(du -h "$OUT/ffmpeg-$VARIANT-win64.zip" | cut -f1))"
