#!/usr/bin/env bash
# park_stacks.sh N...: what the game was doing at the runtime's N-th file read, on PC.
#
# For each N, host_native (relinked with a map as work/console/native/host_native_map.exe) runs from a fresh save in
# work/stage_fresh with U360_IO_PARK=N: its N-th read spins, and tools/sample_native.py names that thread's stack by
# .NET method. The console's heartbeat and loadtrace.txt LOAD lines count reads the same way, so the last line of a
# frozen console's log gives the N to look at. Output: work/rp01/park_N.{log,stacks,prof}; the stack is printed.
#
# Set up once (from the repository's root):
#   python tools/build_console.py --stage native
#   (cd work/console/native && clang -o host_native_map.exe obj/*.o -Wl,/STACK:16777216 -Wl,/MAP:host_native_map.map)
#   python tools/stage_console.py --to work/stage_fresh --no-xex; cp work/press_a.txt work/stage_fresh/
cd "$(dirname "$0")/.." || exit 1
LM=managed/Clover360.Player/obj/Release/net10.0/wasi-wasm/native/Clover360.Player.linkmap
EXE="$(cygpath -w "$PWD/work/console/native/host_native_map.exe")"
OUT=${PARK_OUT:-work/rp01}
mkdir -p "$OUT"
for n in "$@"; do
  rm -rf work/stage_fresh/SaveData work/stage_fresh/save && mkdir work/stage_fresh/save
  U360_IO_PARK=$n MSYS_NO_PATHCONV=1 python tools/sample_native.py --wasm-map $LM --exe-map work/console/native/host_native_map.map \
    --log "$OUT/park_$n.log" --after "\[io\] parked" --delay 0.3 --seconds 0.5 --hz 20 --save-stacks "$OUT/park_$n.stacks" \
    --out "$OUT/park_$n.prof" -- "$EXE" --root work/stage_fresh --frames 900 -- run --console 1 --data /GameData --save /save \
    --input /press_a.txt > "$OUT/park_$n.out" 2>&1
  echo "== read $n"
  grep -a "parked" "$OUT/park_$n.log"
  head -1 "$OUT/park_$n.stacks" | tr ';' '\n' | head -45
done
