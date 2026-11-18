# Clover360 handoff (running state)

Goal set by the user (2026-11-18): stage a candidate playable console build to `E:\Apps\clover360`.
Plan and approach: [PLAN.md](PLAN.md). Data survey: [INVESTIGATION.md](INVESTIGATION.md).

## Pipeline

```
python tools/build_managed.py --stage patcher,publicize,gen,engine,redirect,jit
python -I tools/convert_objects.py --game game/CloverPit --out work/GameData      # also copies RuntimeInitializeOnLoads.json
python -I tools/convert_textures.py --game game/CloverPit --out work/GameData     # .tex (PC preview, input to convert_console)
dotnet work/managed/jit/Clover360.Player.dll run --frames 1500 --input work/press_a.txt --preview 1000   # PNG in work/preview3d
python tools/build_managed.py --stage wasm,c                                      # console C (the trimmed _U360Roots list; no --noscan)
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

- host_native headless check (from Git Bash: MSYS_NO_PATHCONV=1, or the guest paths become C:/Program Files/Git/...;
  no program name before `run`):
  `MSYS_NO_PATHCONV=1 work/console/native/host_native.exe --root work/stage_pc --frames 2400 -- run --console 1 --data /GameData --save /save --input /press_a.txt`
  (work/stage_pc: `stage_console.py --to work/stage_pc --no-xex` plus press_a.txt).
- `U360_OWN_ONLY=1` build.sh: compiles only main.cpp and the u360/runtime C (a check while the player's C is rebuilt).
- host_native switches: U360_STACK_MB (guest stack, default 64; the console has 16), U360_STACK_REPORT=1 (deepest
  guest stack every 300 frames), U360_IO_REPORT=1 (MB read per loading frame), U360_IO_COUNTS=1 (opens, reads,
  bytes and seeks counted as the console's heartbeat counts them; each open), U360_IO_PARK=N (spin at read N for
  the sampler). The runtime's srt_plat_open/read/seek/close are renamed *_real in srt_plat_win32.c for this
  (build_console.py).

## AOT-only traps (JIT fine, wasm not)

- System.Security.Cryptography is a PlatformNotSupported stub on wasi (constructors throw too). Rewired hashes
  device names with SHA-1 at init; it failed and the game sat in the intro (Controls NRE every frame). The patcher's
  ReplaceHashes turns SHA1.Create()/new SHA256Managed() into null and ComputeHash into Impl/Hashes.cs (managed
  SHA-1/256; self-checked against the BCL once on Windows: "HASHES self-check ok").
- MemberInfo.MetadataToken throws under NativeAOT (PPv2's PostProcessEffectSettings orders parameters by it):
  CallReplacements -> Platform.MetadataToken (type depth, then declaration index; same on PC and console).
- Rewired's own input source fails on both (its DES-encrypted platform library): it falls back to Unity input,
  which is what the engine feeds (JIT: "INPUT Rewired ready=True joysticks=1").

## 3D physics (Impl/Physics3D.cs, reusable)

- Box/sphere/capsule/mesh colliders (NCollider3D), rigidbodies (NRigidbody3D): velocity integration, gravity,
  damping, freeze constraints, push-out against static or kinematic solids (sphere/capsule movers; a box mover uses
  its bounds' inner sphere), no rotation dynamics, no body-against-body solving, no OnCollision* (CloverPit has none).
- Rays: Physics.Raycast/RaycastNonAlloc/RaycastAll, PhysicsScene, Collider.Raycast; triggers obey queriesHitTriggers;
  a ray starting inside a collider misses it (Unity). Same-frame repeats with the same arguments share the answer
  while nothing moved (CloverPit: ~21 rays a frame, 95% shared).
- OnTriggerEnter/Stay/Exit(Collider) via thunk kind "D". Traces: U360_TRACE_TRIGGERS=1; U360_TRACE_PHASE=1
  (Clover360.Player: GameplayMaster phase changes, player position each second).
- CloverPit data: 1 rigidbody (player: no gravity, rotation + Y frozen), 71 boxes, 20 mesh colliders (2 meshes), 1 sphere.
- PC check: preparation phase (frame ~987 with press_a.txt), D-pad Right walks x 0 -> 2.61 into a wall
  (notes/room_preview_walk.png, local only like all renders).

## Status (2026-11-18)

- PC JIT: loading -> intro -> game scene with ~8 exceptions; the room, UI, wall text (SDF), slot machine
  screen (title logo via its RT camera + world canvas) render in the preview (notes/room_preview_slot.png).
- Fixed on the way: Unity 6 Texture.GetDataWidth/Height (RawImage UVs were 0), Sprite.GetOuterUVs, mesh
  channels, world canvases drawn in 3D (RenderList.WorldCanvasesIn3D), TMP texture from the material.
- Console C (host_native, 3600 frames, press_a.txt): game scene, 3 exceptions (PSXEffects CheckForUpdate: no
  network), 0 bad lists, linear memory 158 MB, physics 0.1 ms. PC host costs per frame: list 7 ms (Scene3D +
  draw list), submit 9 ms (u360_draw3d: CPU transform/light of ~213k 3D vertices a frame).
- First console candidate staged to E:\Apps\clover360 (XEX ~104 MB, PLAYER.DAT 12 MB, GameData 90 MB).

## First console run (rp01, 2026-11-18; logs in work/rp01)

- Loading scene, intro, language select, demo-import prompt (No) all ran at 60 fps on hardware (submit 12-14 ms of
  CPU 3D-free frames; GPU 1.3 ms). Then the room (03GameScene) load froze the console: the log simply ends 60 s in,
  ~15 s into the load, before "SCENE loaded 03GameScene" (no STALL lines after: a CPU fault, xSDK has no handler).
- Not the cause (checked): the guest stack (PC deepest 22 KB of 64; console has 16 MB), file slots (8 open at most),
  the fresh-save path (host_native with an empty save reaches "NEW game started!" and plays 3000 frames), the 3D
  renderer (never reached), the tree drop/re-parse counters (identical PC and console), host C (same as Cuphead360's
  but the 3D draw code).
- Where: the console's heartbeat counted 2361 reads / 91 MB / 6978 seeks at 60 s; host_native's counts match it to a
  few reads (U360_IO_COUNTS=1). The PC reads 2400-2700 are SceneBuild.ApplyFields building prefabs
  (NMeshFilter.Load, CreateComponent) from sharedassets2. The fault lies within ~2 s of read 2361.
- Diagnostic staged: `loadtrace.txt` beside the .xex logs a synced LOAD line every 100 ms while no frame comes
  (reads, bytes, seeks, last open, each thread's place). The audio thread no longer writes the game thread's stage
  (it made the load's heartbeats say "host: audio"). With the last LOAD line's read count R:
  `bash tools/park_stacks.sh R R+10 ...` (U360_IO_PARK=N: host_native spins at read N and
  tools/sample_native.py names the stack) shows what the game was doing there.
- CloverPit saves to Application.dataPath/../SaveData: on the console that is game:\SaveData (beside the .xex), not
  save\ (left as is).

## Next (after the user's first console run)

1. Console frame cost: the CPU vertex path will be several times slower on Xenon. Plan: meshes resident on the
   GPU (uploaded once by mesh_data), the MVP/world/lights per draw as push constants, transform + Lambert + fog
   in u360_3d.vert (xost: bare sin/cos, no float !=, few branches); CPU culling stays. Batch static meshes.
2. Read the console log (game:\clover360.txt) for load times, memory, texture set, frame parts.
3. Gaps: post effects (PSX dither, VHS, PPv2), particles, LineRenderer, video frames, CardsInspector's
   ReflectionTypeLoadException (TextCore FontAsset), Twitch/Steam stand-ins, PSXEffects update check.
4. Phase G (PLAN.md): the user's three mods, once the base game plays well.
