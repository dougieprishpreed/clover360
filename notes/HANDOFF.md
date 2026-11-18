# Clover360 handoff (running state)

Goal set by the user (2026-11-18): stage a candidate playable console build to `E:\Apps\clover360`.
Plan and approach: [PLAN.md](PLAN.md). Data survey: [INVESTIGATION.md](INVESTIGATION.md).

## Pipeline

```
python tools/build_managed.py --stage patcher,publicize,gen,engine,redirect,jit
python -I tools/convert_objects.py --game game/CloverPit --out work/GameData      # also copies RuntimeInitializeOnLoads.json
python -I tools/convert_textures.py --game game/CloverPit --out work/GameData     # .tex (PC preview, input to convert_console)
dotnet work/managed/jit/Clover360.Player.dll run --frames 1500 --input work/press_a.txt --preview 1000   # PNG in work/preview3d
python tools/build_managed.py --stage wasm,c                                      # console C (wasm needs --noscan, in the csproj)
python -I tools/convert_console.py --data work/GameData                           # ctex (BGRA8 up to 1024 px, DXT above, fonts DXT5)
python -I tools/convert_audio.py --game game/CloverPit --out work/GameData        # ogg (ffmpeg at C:\ffmpeg)
```

- `gen` must rerun after adding/renaming engine methods. `redirect` refuses mismatched signatures.
- Adapters: `python -I work/u6_adapt.py adapt|dedupe|prune-adapters <errors>` (hand-written U6*.cs wins).
- `work/press_a.txt`: scripted pad (Right then A every 60 frames) that walks the intro into the game scene.

## Engine layout (managed/Unity360.Engine)

- `Impl/` compiled; `Port/` = Cuphead360's Unity 2017 engine (reference only).
- `Impl/U6*.cs`: Unity 6 glue (Bind, core, values, app, render, scene, audio, video, mesh, player loop).
- `Impl/Legacy/L_*.cs` + `Adapters.g.cs`: old glue behind generated Unity 6 adapters.
- `Impl/Scene3D.cs`: lights, skinned meshes (CPU skinning), the 3D draw list per camera; RenderSettings fog.
- `Impl/SteamStandIn.cs`: Facepunch interface accessors return a non-null pointer (offline Steam).
- `Effects.Bypass = true` (Program.cs): cameras draw straight into their targets; no OnRenderImage temps.

## Console path (in progress)

- `managed/Clover360.Player/ConsoleHost3D.cs`: per Scene3D view: draw_view, draw_env (lights/fog),
  draw_mesh per draw (meshes uploaded once via mesh_data, sprites with their own vertices), then that
  camera's RenderList UI items; overlay canvases last.
- `console/u360_draw3d.inc` (included by u360_imports.c): transforms, lights, fogs, snaps (PS1),
  culls on the CPU into `u360_vertex3d` (clip space). Items modes 40 opaque, 41 blend, 42 cutout, 43 add.
- `console/xsdk/main.cpp`: `make_pipeline3d`, 3D ring (12 MB/frame), modes 40-43 in the item loop;
  shaders `u360_3d.vert`, `mesh.frag`, `meshcut.frag` (build.sh list updated). Not compiled yet.
- Imports are `i4_u360...` (module name length 4), not `i5_`.
- build.sh output: /opt/clover360-xsdk (shared CTR360-XSDK distro: never terminate it).

## Console build steps (in order; never run a JIT build during the wasm publish's C# compile)

```
python tools/build_managed.py --stage wasm,c        # ~20 min; wasm 80 MB, 125 C files, PLAYER.DAT 12 MB
python tools/build_console.py --stage native --jobs 3   # host_native.exe (headless PC check of the console C)
python tools/build_console.py --stage xsdk --jobs 2     # WSL CTR360-XSDK -> work/console/xsdk/default.xex
python tools/stage_console.py --to E:/Apps/clover360
```
XEX title ID 'CL60' (0x434C3630); log game:\clover360.txt.

## Status (2026-11-18)

- PC JIT: loading -> intro -> game scene with ~8 exceptions; the room, UI, wall text (SDF), slot machine
  screen (title logo via its RT camera + world canvas) render in the preview (notes/room_preview_slot.png).
- Fixed on the way: Unity 6 Texture.GetDataWidth/Height (RawImage UVs were 0), Sprite.GetOuterUVs, mesh
  channels, world canvases drawn in 3D (RenderList.WorldCanvasesIn3D), TMP texture from the material.
- Not done: wasm/C build passing, host_native check, xSDK build, staging; post effects (PSX dither, VHS,
  PPv2), particles, LineRenderer, video frames, audio on console unverified.
