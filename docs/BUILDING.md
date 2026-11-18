# Building Clover360

Clover360 runs your own copy of CloverPit (Steam, Windows) on an Xbox 360 that runs homebrew
(such as with ABadAvatar). Everything is built on your PC from your game's files; nothing of the
game is downloaded or shared, and nothing built here may be redistributed.

The game's own compiled code (its .NET assemblies) runs unchanged; Unity's engine is replaced by
Unity360.Engine (C#). Both are compiled ahead of time to WebAssembly (NativeAOT-LLVM), translated to
C (w2c2) and built for the console with the open xSDK.

## What you need

- Windows 10/11 with 16 GB of memory, ~10 GB free.
- CloverPit from Steam: the folder holding `CloverPit.exe` and `CloverPit_Data`, linked or copied to
  `clover360\game\CloverPit`.
- Python 3.13 with `UnityPy==1.25.4 numpy Pillow texture2ddecoder lz4`; ffmpeg on PATH.
- The .NET 10 SDK; wasi-sdk 29 at `C:\wasi-sdk-29.0-x86_64-windows`; clang (LLVM) for the PC check.
- Spire360 beside this folder (its wasm runtime and w2c2 build at `spire360\out\logic\w2c2-build`).
- The CTR360-XSDK WSL distro with xsdk, vulkan4xenon and glslang built in `/opt/ctr360-xsdk`.

## Steps

```
python tools\build_managed.py                                   # patch, engine, JIT player, checks
python -I tools\convert_objects.py --game game\CloverPit --out work\GameData
python -I tools\convert_textures.py --game game\CloverPit --out work\GameData
python -I tools\convert_console.py --data work\GameData
python -I tools\convert_audio.py --game game\CloverPit --out work\GameData
python tools\build_managed.py --stage wasm,c                    # about 20 minutes
python tools\build_console.py --stage xsdk                      # default.xex + PLAYER.DAT
python -I tools\stage_console.py --to E:\Apps\clover360         # the USB drive
```

Check on the PC first: `dotnet work\managed\jit\Clover360.Player.dll run --frames 1500 --input
work\press_a.txt --preview 1000` writes a picture of frame 1000 to `work\preview3d`; `python
tools\build_console.py --stage native` builds the console's own code as `host_native.exe`.

Start `default.xex` from the staged folder on the console. Its log is `clover360.txt` beside it; saves
go to `save\`.
