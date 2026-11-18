# Clover360

CloverPit on the Xbox 360: a native homebrew build of the Steam Windows release, for a console that runs
homebrew (such as with ABadAvatar).

The game's own compiled code runs as it is. Unity's engine is replaced by Unity360, a Unity 6 engine layer written
for the console, which loads the game's own scenes, textures and sounds. Everything is built on your PC from your
copy of the game; nothing of the game is included here.

## Status

Early. On the PC the port plays through the intro into the room: the slot machine, the wall boards and their
text, walking and aiming in the preparation phase. The first console build is ready for hardware testing. Not done
yet: the post-processing look (PSX dither, VHS), particles, line renderers and video playback, and work on the
frame rate.

## Building

See [docs/BUILDING.md](docs/BUILDING.md). You need your own CloverPit from Steam.

## Layout

- `managed/Unity360.*`: the reusable Unity 6 layer (patcher and engine).
- `managed/Clover360.Player`: the CloverPit host.
- `console/`: the console's C glue and the xSDK build (vulkan4xenon renderer).
- `tools/`: the build and data conversion scripts.
- `notes/`: the investigation, the plan and the running handoff.

Keep the build you made for yourself: your copy of the game is what it is made from.
