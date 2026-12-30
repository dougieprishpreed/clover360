#!/usr/bin/env bash
# Checks console/xsdk/patches' display patches on the host (Linux gcc): builds xsdk's display.c from BASE (a commit
# without them) and from the checkout's working tree, each with display_check.c, and compares every display register
# after open, show and close on progressive outputs (1080p, 720p, 480p 16:9 and 4:3), which must come out identical, then
# prints what the patched SDK plans for 1080i. 480i and 576i need the kernel's scaler and the output's stop conditions,
# which this doesn't have: Balatro360's display simulator (its out/480i_kit) checks those.
#
#   console/xsdk/patches/display_check.sh <xsdk checkout> <base commit>
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
X="$1"
BASE="$2"
H="$(mktemp -d)"
trap 'rm -rf "$H"' EXIT
for v in old new; do
  mkdir -p "$H/$v/src"
  if [ $v = old ]; then
    git -C "$X" archive "$BASE" include src/display.c src/gpu_private.h | tar -x -C "$H/$v"
  else
    cp -r "$X/include" "$H/$v/"
    cp "$X/src/display.c" "$X/src/gpu_private.h" "$H/$v/src/"
  fi
  sed -i 's|^static volatile uint32_t \*const gpu_registers = .*|extern volatile uint32_t *gpu_registers;|' "$H/$v/src/gpu_private.h"
  def=""
  [ $v = new ] && def=-DNEW
  grep -q VdInitializeScaler "$H/$v/include/xsdk/kernel.h" && def="$def -DKERNEL_SCALER"
  gcc -O1 -w $def -I"$H/$v/include" -I"$H/$v/src" -o "$H/$v/check" "$H/$v/src/display.c" "$HERE/display_check.c" -lpthread
done
bad=0
for m in "1920 1080 0 1" "1280 720 0 1" "640 480 0 0" "640 480 0 1"; do
  "$H/old/check" $m > "$H/old.out" 2>&1
  "$H/new/check" $m > "$H/new.out" 2>&1
  if cmp -s "$H/old.out" "$H/new.out"; then
    echo "progressive $m: identical"
  else
    echo "progressive $m: DIFFERENT"
    diff "$H/old.out" "$H/new.out" || true
    bad=1
  fi
done
for args in "1920 1080 1 1 540"; do
  echo "== interlaced $args (the kernel's factor over that many lines)"
  "$H/new/check" $args | grep "log: display\|open \|show "
done
exit $bad
