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
2. Extract the `360convert` folder and run **360convert.cmd** in it (or drop `CloverPit.exe` on it). It asks for
   `CloverPit.exe` in your Steam folder and writes the game's converted data into `clover360\GameData` beside itself
   (it makes the `clover360` folder if there isn't one). It runs on the official Python from python.org, which it
   carries in its `python` folder, so there is nothing to install.
3. Copy the `clover360` folder to your console's drive and start `default.xex`.

## Options

Beyond the game's own settings:

- **Settings > Others > Auto Mode**: the View button turns the slot machine's auto mode on and off (Kept: it stays on
  between rounds).
- **Settings > Video and Audio > Brightness**: lifts the picture for TVs that show it dark.
- **Settings > Gameplay**: quality-of-life options, all off until you turn them on (More pages through them):
  - Red Button: the auto mode pauses when it lights up, keeps spinning, or presses it by itself.
  - Interest: collected by itself. Memory Packs: flipped by themselves.
  - Safe Deposit (Y): Y (or the right mouse button) on the ATM's deposit button deposits only what still buys the
    most spins next round.
  - Spin Speed X2, a pattern speed that rises with each pattern, no 666 slowdown, no pause after each pattern.
  - Skips: the coin plate, the no-more-spins notice, the debt clear scene, the interests and tickets scene.
  - Transition Speeds up to X16 (Settings > Others > Transition Speed).

They are kept in `clover360_mods.ini` next to the save.

## Layout

- `managed/Unity360.*`: the reusable Unity 6 layer (patcher and engine).
- `managed/Clover360.Player`, `managed/Clover360.Fixes`: the CloverPit host and its fixes.
- `console/`: the console's C glue and the xSDK build (vulkan4xenon renderer).
- `tools/`: the build and data conversion scripts; `tools/convert360`: 360convert.
- `notes/`: the investigation, the plan and the running handoff.

Keep what you build for yourself: your copy of the game is what it is made from.
