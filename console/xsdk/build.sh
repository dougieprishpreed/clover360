#!/usr/bin/env bash
# Builds default.xex with the open xSDK toolchain (Linux, or WSL on Windows).
# Defaults: the CTR360-XSDK distro's shared checkouts in /opt/ctr360-xsdk
# (read only: their libraries must be built already) but xsdk, which is
# clover360's own patched copy (console/xsdk/deps.sh, run first), and this
# project's output in /opt/clover360-xsdk. The translated player comes from work/managed/c
# (tools/build_managed.py --stage wasm,c); the wasm runtime from Spire360
# next to this repository.
#
#   [XSDK=... VULKAN4XENON=... GLSLANG=... XSDK_TOOLCHAIN=... U360_RUNTIME=...] console/xsdk/build.sh
#
# JOBS compilers at once (default 2; GCC takes over 1 GB on each of the
# player's large files). Output: $U360_XSDK_BUILD/default.xex (default
# /opt/clover360-xsdk/output), copied to work/console/xsdk/ with the
# licences it ships under. U360_TEST64=1: the 64-bit test build instead
# (clover360_test.xex beside default.xex, reading GameData/PLAYER_TEST.DAT;
# the C stage's --cold-os code; U360_TEST_NAME names another, and
# U360_COLD_OPTIONS replaces -Os for the rarely-run files). U360_PLAYER_C: the
# translated player from another folder than work/managed/c.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
DEPS=/opt/ctr360-xsdk
# xsdk with console/xsdk/patches applied (interlaced outputs), unless XSDK names another.
if [ -z "${XSDK:-}" ]; then
  XSDK=/opt/clover360-xsdk/deps/xsdk
  XSDK="$XSDK" bash "$ROOT/console/xsdk/deps.sh"
fi
VULKAN4XENON="${VULKAN4XENON:-$DEPS/vulkan4xenon}"
GLSLANG="${GLSLANG:-$DEPS/glslang/build-host/StandAlone/glslang}"
XSDK_TOOLCHAIN="${XSDK_TOOLCHAIN:-$DEPS/toolchain}"
U360_RUNTIME="${U360_RUNTIME:-$(cd "$ROOT/.." && pwd)/spire360}"
OUT="${U360_XSDK_BUILD:-/opt/clover360-xsdk/output}"
PLAYER="${U360_PLAYER_C:-$ROOT/work/managed/c}"
JOBS="${JOBS:-2}"
TEST_NAME="${U360_TEST_NAME:-clover360_test}"
if [ "${U360_TEST64:-0}" = 1 ]; then TEST64=ON; NAME="$TEST_NAME.xex"; DAT=PLAYER_TEST.DAT; else TEST64=OFF; NAME=default.xex; DAT=PLAYER.DAT; fi
mkdir -p "$OUT"
for f in "$XSDK/build/libxsdk.a" "$XSDK/build/host/libxsc.so" "$VULKAN4XENON/build/libvulkan4xenon.a" "$GLSLANG" \
  "$PLAYER/player.h" "$U360_RUNTIME/runtime/src/srt_core.c"; do
  [ -e "$f" ] || { echo "missing $f" >&2; exit 1; }
done
echo "xsdk $(git -C "$XSDK" rev-parse --short HEAD), vulkan4xenon $(git -C "$VULKAN4XENON" rev-parse --short HEAD)"

# Shaders: GLSL -> SPIR-V -> Xenos microcode (glslang, then xost), into a C
# source the XEX embeds. Compiled again when a shader changes.
SH="$OUT/shaders"
mkdir -p "$SH"
cp "$ROOT"/console/xsdk/shaders/*.vert "$ROOT"/console/xsdk/shaders/*.frag "$SH/"
(
  cd "$SH"
  files="u360.vert u360_3d.vert u360_mesh.vert u360_mesh_flat.vert u360_mesh_push.vert mesh.frag meshcut.frag meshsdf.frag sprite.frag screen.frag multiply.frag overlay.frag sdf.frag lightray.frag mask.frag knightglow.frag darkness.frag blursprite.frag copy.frag down4.frag blur7.frag blur7g.frag twostrip.frag bw.frag filmgrain.frag blur7a.frag am_inv.frag am_straight.frag am_sq.frag am_a.frag am_clear.frag am_screen.frag stencilmask.frag blendk.frag blendm.frag blendn.frag coloroverlay.frag mono.frag band.frag capped.frag honey.frag ice.frag grabovl.frag premultex.frag meshpremul.frag premulgamma.frag"
  stamp="$(cat $files "$VULKAN4XENON/tools/build_shaders.py" | sha256sum)"
  if [ ! -f u360_shaders.c ] || [ "$(cat stamp 2>/dev/null)" != "$stamp" ]; then
    python3 "$VULKAN4XENON/tools/build_shaders.py" --xost "$XSDK/xenos-toolchain" --glslang "$GLSLANG" \
      --output u360_shaders --optimize $files
    echo "$stamp" > stamp
  fi
)

COMMIT="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || true)"
if [ -n "$COMMIT" ] &&
  [ -n "$(git -C "$ROOT" -c core.autocrlf=input status --porcelain --untracked-files=no 2>/dev/null)" ]; then
  COMMIT="$COMMIT+"
fi

# The toolchain file (and with it xsdk's headers, linker script and library) is cached at the first configure: a build
# folder configured with another xsdk is configured again (its objects stay; changed command lines rebuild them).
if [ -f "$OUT/cmake/CMakeCache.txt" ] && ! grep -q "^CMAKE_EXE_LINKER_FLAGS:STRING=.* $XSDK/src/xsdk.ld" "$OUT/cmake/CMakeCache.txt"; then
  echo "the build folder was configured with another xsdk: configuring again with $XSDK"
  rm -f "$OUT/cmake/CMakeCache.txt"
fi
cmake -S "$ROOT/console/xsdk" -B "$OUT/cmake" -G Ninja \
  -DCMAKE_TOOLCHAIN_FILE="$XSDK/cmake/xsdk.cmake" -DXSDK_TOOLCHAIN="$XSDK_TOOLCHAIN" -DCMAKE_BUILD_TYPE=Release \
  -DVULKAN4XENON="$VULKAN4XENON" -DU360_SHADERS="$SH" -DU360_PLAYER_C="$PLAYER" -DU360_RUNTIME="$U360_RUNTIME" \
  -DU360_GIT_COMMIT="$COMMIT" -DU360_TEST64="$TEST64" -DU360_TEST_NAME="$TEST_NAME" \
  -DU360_RELEASE="$( [ "${U360_RELEASE:-0}" = 1 ] && echo ON || echo OFF )" \
  -DU360_COLD_OPTIONS="${U360_COLD_OPTIONS:--Os}"
# U360_OWN_ONLY=1: only the console's own sources (main.cpp, the u360 C, shaders), not the player's C: a compile
# check while the player is translated again.
if [ "${U360_OWN_ONLY:-0}" = 1 ]; then
  objs="$(cd "$OUT/cmake" && ninja -t targets all | grep -oE '^[^:]*/(main\.cpp|big_alloc\.c|probe64\.c|probe64_raw\.S|u360_shaders\.c|u360_imports\.c|u360_ogg\.c|u360_pack\.c|srt_[a-z0-9_]*\.c)\.(o|obj):' | sed 's/:$//' | sort -u)"
  (cd "$OUT/cmake" && ninja -j"$JOBS" $objs)
  echo "own sources compiled"
  exit 0
fi
cmake --build "$OUT/cmake" -j"$JOBS"

cp "$OUT/cmake/clover360.xex" "$OUT/$NAME"
DST="$ROOT/work/console/xsdk"
mkdir -p "$DST/licenses"
cp "$OUT/$NAME" "$DST/$NAME"
# The module's data segments, which the XEX reads from GameData at start (the C stage's file: this build's).
[ ! -f "$PLAYER/PLAYER.DAT" ] || cp "$PLAYER/PLAYER.DAT" "$DST/$DAT"
# The paged code (console/xsdk/paging.c), packed for this XEX: beside PLAYER.DAT in GameData. An old one goes.
if [ -f "$PLAYER/paged/stubs.S" ] && [ "$TEST64" = OFF ]; then cp "$OUT/cmake/CODE.PAK" "$DST/CODE.PAK"; else rm -f "$DST/CODE.PAK"; fi
# Its groups' method names by paging build (the console's CODEPAGE lines name groups: tools/coverage.py --console-log).
if [ -f "$PLAYER/paged/names.txt.gz" ]; then
  mkdir -p "$ROOT/work/maps"
  PID=$(head -1 "$PLAYER/paged/paged.txt" | cut -d' ' -f2)
  cp "$PLAYER/paged/names.txt.gz" "$ROOT/work/maps/paged_$PID.txt.gz"
fi
# The link map, kept beside the XEX (and by commit in work/maps): a fault's address in default.log names its function.
mkdir -p "$ROOT/work/maps"
cp "$OUT/cmake/clover360.map" "$DST/${NAME%.xex}.map"
cp "$OUT/cmake/clover360.map" "$ROOT/work/maps/${COMMIT}-${NAME%.xex}.map"
cp "$XSDK/LICENSE" "$DST/licenses/xsdk.txt"
cp "$XSDK/THIRD_PARTY_NOTICES.md" "$DST/licenses/xsdk-third-party.md" 2>/dev/null || true
cp "$VULKAN4XENON/LICENSE" "$DST/licenses/vulkan4xenon.txt"
cp "$XSDK_TOOLCHAIN"/share/*-licenses/* "$DST/licenses/" 2>/dev/null || true
echo "Built $DST/$NAME ($(stat -c %s "$OUT/$NAME") bytes, source $COMMIT)"
