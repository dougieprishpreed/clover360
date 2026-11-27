# Clover360

CloverPit on the Xbox 360: a native homebrew build of the Steam Windows release, for a console that runs
homebrew (such as with ABadAvatar).

The game's own compiled code runs as it is. Unity's engine is replaced by Unity360, a Unity 6 engine layer written
for the console, which loads the game's own scenes, textures and sounds. Everything is made on your PC from your
copy of the game; nothing of the game is included here.

## Status

In development and playable: the intro, the room, the slot machine, charms, the ATM, the phone and the menus. Slot
play doesn't reach a steady 30 fps yet, and you may meet some visual or logic bugs: please report them in Issues
(the log `clover360.txt` next to `default.xex` and a screenshot help a lot).

## Getting it running

You need your own CloverPit from Steam.

1. Build the program (`default.xex` and `GameData\PLAYER.DAT`) by following [docs/BUILDING.md](docs/BUILDING.md).
2. Run **360convert.exe** in the folder that holds your `clover360` folder. It asks for `CloverPit.exe` in your
   Steam folder and writes the game's converted data into `clover360\GameData` (it makes the `clover360` folder if
   there isn't one).
3. Copy the `clover360` folder to your console's drive and start `default.xex`.

## Layout

- `managed/Unity360.*`: the reusable Unity 6 layer (patcher and engine).
- `managed/Clover360.Player`, `managed/Clover360.Fixes`: the CloverPit host and its fixes.
- `console/`: the console's C glue and the xSDK build (vulkan4xenon renderer).
- `tools/`: the build and data conversion scripts; `tools/convert360`: 360convert.
- `notes/`: the investigation, the plan and the running handoff.

Keep what you build for yourself: your copy of the game is what it is made from.
