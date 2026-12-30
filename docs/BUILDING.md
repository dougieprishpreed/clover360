# Building Clover360

Clover360 runs your own copy of CloverPit (Steam, Windows) on an Xbox 360 that runs homebrew
(such as with ABadAvatar). Everything is built on your PC from your game's files; nothing of the
game is downloaded or shared, and nothing built here may be redistributed.

The game's own compiled code (its .NET assemblies) runs unchanged; Unity's engine is replaced by
Unity360.Engine (C#). Both are compiled ahead of time to WebAssembly (NativeAOT-LLVM), translated to
C (w2c2) and built for the console with the open xSDK.

A playable folder needs two things, made separately:

1. **The program** (`default.xex` and `GameData\PLAYER.DAT`): built from this source with your game's
   assemblies, by the steps below.
2. **The game's data** (scenes, textures, sounds, intro videos): converted from your game by
   **360convert** (`360convert.cmd` in the `360convert` folder).

## What you need

- Windows 10/11 with 16 GB of memory, ~10 GB free.
- CloverPit from Steam, up to date (this port follows Steam build 22785177, made with Unity
  6000.2.6): the folder holding `CloverPit.exe` and `CloverPit_Data`, linked or copied to
  `clover360\game\CloverPit` (or named with `--game`). Build the program and run 360convert from the
  same copy: the program and the data must come from the same version of the game.
- Python 3.13 with `UnityPy==1.25.4 numpy Pillow texture2ddecoder lz4`; ffmpeg on PATH.
- The .NET 10 SDK; wasi-sdk 29 at `C:\wasi-sdk-29.0-x86_64-windows`; clang (LLVM) for the PC check.
- Spire360 beside this folder (its wasm runtime and w2c2 build at `spire360\out\logic\w2c2-build`).
- The CTR360-XSDK WSL distro with xsdk, vulkan4xenon and glslang built in `/opt/ctr360-xsdk`. The build links its own copy
  of xsdk with `console/xsdk/patches` applied (`console/xsdk/deps.sh` makes it in `/opt/clover360-xsdk/deps/xsdk`
  the first time): `xsdk-interlaced-output` scales the game's 1280x720 onto a 1080i output, and
  `xsdk-sd-interlaced-output`, on top of it, onto 480i and 576i ones (letterboxed on a 4:3 screen; not
  seen on such a screen yet). Without them a console set to an interlaced mode goes straight back to the
  dashboard. 720p, 1080p and widescreen 480p outputs write the same scaler settings with and without them.
  `default.log` says what the console set and what the game chose (its `display:` lines).

## The program

```
python tools\build_managed.py                                   # patch, engine, JIT player, checks
python tools\build_managed.py --stage wasm,c                    # about 20 minutes
python tools\build_console.py --stage xsdk --release            # default.xex + PLAYER.DAT
python -I tools\stage_console.py --xex-only --to D:\Xbox\clover360
```

`--release` builds the release program: its log (`clover360.txt`) holds the start-up, loads, saves and
errors only. Without it you get the development build, which also writes the timing lines (frames,
draw list, GPU, memory) every few seconds and reads the development switch files next to
`default.xex` (`profile.txt`, `quiet.txt`, `cpu3d.txt`, `env.txt`, `invincible.txt`...). Both builds
read `nolog.txt` (no log at all).

`--xex-only` puts `default.xex`, `GameData\PLAYER.DAT` and `licenses\` into the folder you name.

The C stage can also page code out (`tools/paging.py`): the functions that never ran in coverage runs, listed in
`work\managed\ran_functions.txt`, move to `work\managed\c\paged` in groups the console loads when one is first
called. The XEX then keeps far less code, which leaves more of the console's memory for the game, and the build
writes `GameData\CODE.PAK` beside `PLAYER.DAT` (`--xex-only` copies it too). Without the list, or with
`build_managed.py --no-paged`, every function stays in the XEX. To make the list: `build_console.py --stage native
--coverage`, run `work\console\native\host_native_cov.exe` over as much of the game as you can (`U360_COVERAGE_OUT`
names its file), then `python tools\coverage.py <files> --out work\managed\ran_functions.txt`. The XEX,
`PLAYER.DAT` and `CODE.PAK` must come from the same build.

## The game's data: 360convert

Extract the `360convert` folder, for example to `D:\Xbox\360convert`, and run `360convert.cmd` in it
(double-click it, or drop `CloverPit.exe` on it). It asks for `CloverPit.exe` in your Steam folder
(Steam: right-click CloverPit, Manage, Browse local files), converts the game, and writes
`clover360\GameData` beside itself, making the `clover360` folder if there isn't one. It takes several
minutes; its log is `360convert.log` next to it. It never touches `default.xex` or `PLAYER.DAT`, so it
can run before or after the build. It runs on the official Python from python.org, which it carries in
its `python` folder: there is nothing to install.

Copy the `clover360` folder to the console's drive (for example `Apps\clover360` on a USB drive) and
start `default.xex`. Saves go to `save\` beside it.

### Building the 360convert folder

```
py -3.13 tools\convert360\build_360convert.py     # work\convert360\release\360convert (and 360convert.zip)
```

Run it with the 64-bit Python 3.13 from python.org that has the packages above. The folder holds no
program of ours, so antivirus engines have nothing new to flag (a PyInstaller `360convert.exe` is a new,
unsigned program, and some engines and browsers flag those): `360convert.cmd`; `python\`, that Python
laid out as python.org's embeddable package (`python.exe` and its DLLs, signed by the Python Software
Foundation; the standard library compiled into `python313.zip`; a `._pth` that keeps it to the folder);
`packages\`, the converter's packages as pip installed them from PyPI; `app\`, `360convert.py` and the
converter steps; and `ffmpeg\`, the `ffmpeg.exe` from the PATH (or `--ffmpeg <path>`) with its licence
notice and source link (ffmpeg is LGPL or GPL, depending on the build). The build ends with a probe of
the folder's Python (its paths, every import, a worker process, FMOD, ffmpeg). From a source checkout
the same converter runs as `python tools\convert360\360convert.py`.

## Development

The data steps one by one (360convert runs these, then packs them):

```
python -I tools\convert_objects.py --game game\CloverPit --out work\GameData
python -I tools\convert_textures.py --game game\CloverPit --out work\GameData
python -I tools\convert_console.py --data work\GameData
python -I tools\convert_audio.py --game game\CloverPit --out work\GameData
python -I tools\convert_video.py --game game\CloverPit --out work\GameData
python -I tools\stage_console.py --to E:\Apps\clover360         # the data packs, default.xex, PLAYER.DAT
```

Check on the PC first: `dotnet work\managed\jit\Clover360.Player.dll run --frames 1500 --input
work\press_a.txt --preview 1000` writes a picture of frame 1000 to `work\preview3d`; `python
tools\build_console.py --stage native` builds the console's own code as `host_native.exe`, and
`--stage native --lhs-sim` a version whose float memory accesses stall as the console's do (for
profiling).
