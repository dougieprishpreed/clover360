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

## Console path

- `managed/Clover360.Player/ConsoleHost3D.cs`: per Scene3D view: draw_view, draw_env (lights/fog),
  draw_mesh per draw, then that camera's RenderList UI items; overlay canvases last. Every 3D draw is a
  mesh uploaded by mesh_data when its MeshData.Version changes: meshes, skinned meshes (bind pose +
  mesh_weights once; mesh_skin poses them in C each frame into the renderer's PosedSlot), sprites
  (Scene3D.SpritesAsMeshes: one MeshData per sprite and flips) and world-space canvas meshes.
- GPU path (default, `u360_gpu_meshes`): u360_draw3d.inc turns a draw into an item naming the mesh
  (item.mesh = id + 1, first/count its index range) and two constant blocks (U360_BLOCK3D per draw:
  MVP with the camera rect folded in, world rows, tint, lit/additive/blend alpha/no-normals;
  U360_ENV3D per view: ambient, fog, snap grid, 8 lights). main.cpp keeps a copy of each mesh in a
  24 MB heap (started over when full, after a GPU wait), meshes whose version changed twice are copied
  into the frame's 2 MB dynamic ring each frame they are drawn, constants go to the frame's 1 MB
  uniform ring (dynamic offsets, 256-aligned: the GPU loads them straight into its constants), drawn
  indexed by `u360_mesh.vert` (vertex lighting, fog, PS1 snap; xost rules: selects, unrolled 8
  lights, no NaN on the side a select drops). `cpu3d.txt` beside the .xex: the old CPU path.
- Checks: `U360_CHECK3D=1` host_native compares each GPU draw's shader arithmetic (gpu_vs_ref) with the
  CPU path (2026-11-18: 251M vertices, clip 8e-5 of w, colour 0.002, plus snap-step roundings).
  `python3 tools/sim_mesh.py console/xsdk/shaders/u360_mesh.vert 1500` (in CTR360-XSDK) runs the shader on xost's simulator
  against the same arithmetic (1500 cases exact; the simulator's fetch registers are r0 pos, r1 colour,
  r2 uv, r3 normal: its default order).
- Back + RB: the next frame's screen saved as game:\clover360_shot_NN.bmp (an offscreen copy of the
  screen pass; the pad hides Back and RB while Back is held and hands a lone Back over on release).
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

## Second console run (rp02, 2026-11-18; logs in work/rp02)

- rp01 was not a freeze: the room load just took long (the user waited this time). Boot 14 s to the
  loading scene, room load 32 s (scene build 21 s of which GC 10 s; ~10 s of the load is 112 MB of USB
  reads at ~11 MB/s), then gameplay at ~1.5 fps: list 467 ms + submit 217 ms a frame.
- list: RenderList made sprite and mesh items for every camera (all mesh vertices through managed
  matrices) that the 3D host never drew: RenderList.RenderersIn3D skips them. submit: the CPU vertex
  path (216k vertices a frame, mostly sprites and skinned meshes) replaced by the GPU path; Scene3D
  pools its draws and views (0.5 -> 0.03 MB allocated a frame). PC host_native frame 18 -> 4.6 ms.
- Mouse prompts on the warning screen: Controls.PlayersInit (Awake of the boot scene) found no joystick
  because the pads were first read in the host loop: ConsoleHost.InputBeforeBoot reads them first
  ("INPUT at boot: joysticks 1, the game starts on Joystick").
- The user saw a corrupted UI element on the first in-game text (unknown which; the menus' controller
  icons were fine): ask for a Back + RB shot.
- Load budgets tried on host_native (work/rp02/budgets.sh): tree/block budgets 16-32 MB and a 4 MB gen0
  don't cut the room's 3,500 reads / 126 MB, and add gen2s: the env defaults stay. Console managed code
  runs 13-16x the PC's (loading scene build 5.3 s vs 0.39); the ~6 s before the first scene is CPU work
  (RuntimeInitializeOnLoad, static constructors).
- Boot profile (host_native, `sample_native.py --after "PLAYERLOOP set" --pick 0.02`): 45% in Febucci's
  TAnimBuilder.InitializeGlobalDatabase (CardsInspectorScript's first text): GetAssemblyClasses<T> walks
  every assembly's GetTypes(), the runtime's too, twice. Next: a patcher replacement scoped to
  Febucci.UI.Core.TAnimBuilder* (AppDomain.GetAssemblies -> the Assembly-CSharp* ones, GetTypes cached).

## Third console run (rp03, 2026-11-19; logs and shots in work/rp03)

- The GPU mesh path drew nothing on hardware: the room black behind the HUD (shot 3), though ~300 mesh draws a
  frame went out (HOST meshes line) and the GPU spent 7 ms a frame in render textures. The user confirmed the
  CPU path (rp02) drew the room, slowly. Read through vulkan4xenon (uniform block loads c4/c16 rounded to groups
  of 4, literals from c36, dynamic offsets per set, 32-bit indices, FLOAT3 fetches, stride 36): no fault found.
  main.cpp's renderer never runs on PC, so the U360_CHECK3D/xost checks cover the arithmetic, not the Vulkan use.
  Bisect build: Back + LB cycles `3D test mode` 0 full shader, 1 u360_mesh_flat.vert (the draw block alone), 2
  u360_mesh_push.vert (MVP in push constants, no blocks), 3 the CPU path (u360_gpu_meshes 0 from the next frame;
  the 3 MB GPU-mode ring leaves big items out). The log names the mode at each change and in each shot's line.
- Corner boxes (shots 1-2): the dialogue's "Answer Prompt Text Yes/No" canvas renderers have a mesh but no
  material and no texture before their question; drawn white x tint, one grey box a letter. Unity draws nothing
  for them: RenderList and Scene3D's canvas walk skip such renderers (PC frame 940 checked).
- TextAnimator: Platform.GameAssemblies/TypesOf through the patcher's ScopedReplacements (TAnimBuilder and its
  nested types). The old scan also failed outright on PC (32 "Behavior Tag 'shake' is not recognized" -> 0).
- Screenshots took 9 s each (stdio's 1 KB writes): now built in memory and written in 256 KB pieces.
- Gameplay frame (CPU-path items aside): 72 ms, submit 47 ms (managed Draw3D + glue), update 12, present 29.
  Room load 27.7 s (pump 20 s, GC 7 s). Next after the 3D path: profile submit, then the loads.

## Fourth console run (rp04, 2026-11-19; logs and shots in work/rp04)

- All four Back + LB modes black, the CPU path too: the GPU mesh path was not the cause. The user saw the room
  briefly as it loaded. Cause: main.cpp began every render texture's pass with a colour CLEAR unless the view had
  flag 4 (a grab's resume), so a camera back on a texture drawn earlier in the frame wiped it. The room's frame:
  Camera Game -> RenderTexture, Camera Powerup Trigger Anim -> its own texture (from ~frame 1300, the passes
  going 2 -> 5), Camera Ui Global -> RenderTexture again with a depth clear: the HUD on black. Before the powerup
  camera ran, the two shared one pass. Now a target already drawn this frame begins with rt_pass_load_ unless the
  view clears all its colour (HOST line: "render texture passes a frame went on from earlier in the frame";
  host_native counts the same at exit: 321 in a 1400-frame room run).
- Depth is still cleared at each pass start (shared by size): a clear=Nothing camera resuming would lose it.

## Fifth console run (rp05, 2026-11-19; logs and shots in work/rp05)

The room drew (rp04's render texture fix held). Shots: the room pulsing dark/light, the HUD, the bet menu, a spin.
Compared with the Steam store's screenshots (the real game): HUD boxes are black in the original too, with a coin /
clover icon after the numbers; the slot screen is dark with a 5 x 3 grid; the 3D is point-sampled pixel art, brighter.

- Room pulsing: the scene's RenderSettings never loaded (SceneIcalls.Load, the synchronous path the game uses, never
  called Scene3D.LoadRenderSettings): ambient stayed the engine's 0.2 grey, fog off. The room's: flat ambient (0.565,
  0.565, 0.502), black linear fog 15-30. Its one directional light ("Room/Light", LightFlickerScript) is set to 0.2 +
  0.4 sin every frame and flickers to 0.1: below 0 it took light away. Unity keeps intensity at 0 or more (the setter
  clamps now). RENDERSETTINGS log line at each single load.
- Linear colour space (PlayerSettings m_ActiveColorSpace 1, lightsUseLinearIntensity off): draw_env's ambient and
  light colours are linear ((colour x intensity)^2.2, Scene3D.LightLinear/AmbientLinear), u360_mesh.vert sums them and
  encodes the lit vertex colour x light by 1/2.2 (the texture's gamma value then multiplies it as Unity's linear product
  would, encoded), the fog factor too (exact for black fog). Same in gpu_vs_ref, the CPU path and Preview3D.
- Point sampling: 562 of the game's 613 textures are FilterMode.Point. Icalls.PointFiltered (a script's filterMode,
  else the asset's m_TextureSettings; cached on NObject.Filter); 2D items carry it in the stencil word's bit 8, 3D
  draws as flags 64; u360_item.filter; main.cpp binds Tex.set_point (sampler_point_, made on first use).
- Slot screen 3 x 2 and white: (1) Canvas.renderingDisplaySize returned the screen: the reels' ScreenSpaceCamera
  canvas (CanvasScaler) under the slot camera (640x480 render texture) was scaled for 1280x720. It returns the camera
  target's size now. (2) "SlotMask" (Mask, showMaskGraphic off, a white Image) was drawn: Scene3D's world-canvas walk
  now leaves out stencil-only mask graphics (_ColorMask 0) and clips what tests the stencil (and RectMask2D clip rects)
  to the mask's rectangle on the CPU (Scene3D.ClipCanvasMesh; cached per renderer).
- HUD icons missing (shot 1-4 "13" / "2" without the coin / clover): TextMesh Pro makes its sprite sub-meshes as plain
  GameObjects, parents them, then adds a RectTransform. Lifecycle.SwapTransform kept the local position, so the new
  RectTransform's anchoredPosition was (100, 50) under the text's (1, 1) pivot: the icon off the view (RenderList's cull
  left it out). Unity starts it at anchoredPosition 0. Also the bet menu's icons (raised/overlapping in shot 3).
- PC checks: U360_DEBUG_GAMBLE=N (JIT player): _GotoGambling_Free at frame N, then Spin every 600 frames;
  U360_DEBUG_GAMBLE_MENU=1: the bet menu instead (the "not enough coins" dialogue intercepts it on a fresh save).
  --inspect cameras|lights|ppv2|tex:NAME|tmp:WORDS. U360_TRACE_CR=name (why a screen-space canvas renderer is left out).
- PPv2 profile on Camera Game: ColorGrading neutral, Bloom/ChromaticAberration 0 (CameraGame raises them on wins),
  AmbientOcclusion MSVO 0.5 always on: not drawn (Effects.Bypass). PSXEffects: colour depth 5 bits, dither 0.04: not drawn.
- Loads (console): boot ~14 s (5 s before the first scene, loading scene built 5.1 s + activated 2.3 s: unchanged since
  rp03, so the TextAnimator scan was not the boot's cost there); room 27 s (build 17.3 s of which ~9 s USB reads of
  108 MB and GC 6.4 s over 370 MB allocated; the first fixed step's RunStarts 3.7 s; the first submit 3.8 s); the new
  game's reload 6.2 s.
- Frame (room, console): 42-50 ms; update 11.8 (GameplayMaster re-sorts its symbol/pattern lists with BigInteger values
  every frame, 57 KB/frame on PC JIT), submit 17.5, list 4.2, ui 3.8, animators 2.4; a 12 ms gen0 GC every ~29 frames.
- Stale world-canvas meshes on the console: MeshData.CopyInto (CanvasRenderer.SetMesh) reused the renderer's mesh
  without bumping its Version, so ConsoleHost3D.Upload kept the first copy: the slot's top screen showed "7 7" for good
  (shots 3-4). CopyInto bumps it now (CRT texts change every frame: their small meshes go through the dynamic ring).
- Frame costs (host_native sampled in the room, tools/sample_native.py; PC ~2.4 ms a frame): DrawFrame3D 39% (Scene3D
  Build 25%, Draw3D 14% of which skinning 9%), scripts 26% (GameplayMaster 6%, DiegeticMenuElement 4%, the
  EventSystem's mouse raycasts 4%, TextAnimator 3%), RenderList 12%, TMP rebuilds 9% (CrtTextEffect sets text.alpha
  every frame: a full GenerateTextMesh each, kept), animators 7.5%, Enum.ToString 3.5%, ActiveInHierarchy 4.5%.
  Changes: the patcher's CacheEnumNames (PlatformDataMaster.EnumEntryToString -> Platform.EnumName: GameplayMaster's
  57 KB/frame of strings gone), RenderList.Build skips the sprite/mesh renderer lists under RenderersIn3D,
  NRenderer.FilterCache/StateOf + NMeshFilter.Data (Gather's lookups), MaterialState.QueueCached/HostFlags,
  NCamera.ViewportToWorld without inversions, NAnimator.TargetsOf (each clip's targets in an array), mesh_skin skipped
  when the bones match the slot's last pose (its GPU copy stays), Input.mousePresent false on the console (UGUI's
  mouse events off, as on Unity's Xbox players), Icalls.PointFiltered cached on NObject.Filter.
- GC: gen0 budget 1 MB stays: 4 and 16 MB made the room load's GCs gen2s (16-21 against 3) and paused longer
  (host_native U360_GUEST_ENV). The room load allocates 370 MB (ChobObject trees: Dictionary per object, boxed values).
- Loads not changed this round: the block cache is fixed at 8 MB by ConsoleHost (env ignored); the room reads 3,115
  32 KB blocks of a 44 MB file plus 4,587 trees parsed again. A bigger cache while a scene builds would cut the USB
  requests, but its 32 KB arrays survive into gen2 (copied): needs a measured design. Boot (14 s console, <1 s PC) did
  not resolve in PC samples.
- Result on host_native (PC, the room after these changes): 1.4 ms a frame (update 0.4, ui 0.2, list 0.1, submit 0.6)
  against ~2.4 ms; 567 fps against 418 over a 4,800-frame run; linear memory 142 MB against 159. CHECK3D: 414M vertices,
  clip 8e-5 of w, colour 0.002; tools/sim_mesh.py (reference updated for the linear light) 1500 cases, 0 bad.

## Load times (2026-11-20, before rp06; work/rp06pre)

Asked after rp05's build: work on the loads before the next test. Measured on host_native (the console C on PC; console
~15-20x slower) and the JIT player (dotnet-trace: sampled CPU, gc-verbose + cuphead360/work/t53/allocprof).

- Room (03GameScene) load before: 51 MB of sharedassets2 objects parsed (27 MB ParticleSystems the engine never
  uses, 19 MB meshes parsed for their name then again for their vertices), 3,115 32 KB block reads (97 MB) for them,
  369 MB allocated, GC 495 ms of the 1,368 ms load frame (console: build 17.3 s, GC 6.4 s, reads ~9 s).
- ChobObject.Head(key): a plain top-level field (m_Name, m_GameObject, m_Enabled, m_Script) from the object's first
  256 bytes (bounded walk, no parse; falls back to the tree). AssetDb names assets, finds components' GameObjects,
  script classes and m_Enabled with it. SceneBuild.Enabled: a class without m_Enabled (ParticleSystem) is learned
  from its first object and never parsed again. RectTransform layout read in FinishHierarchy's pass (not again in
  ApplyFields: the tree budget had let 551 go).
- FieldDecoder: a Plan per type (kind, element/underlying plans, field plans, constructor), primitive arrays filled
  without boxing, shared boxes for small ints/0f/1f/bools. U360_TRACE_FIELDS=1 (JIT): every decoded field; 852k lines
  identical before/after.
- ChobMap replaces Dictionary<string, object> for parsed maps (keys shared per shape per file, interned; last key
  wins as before). Read only through Tree.Get/TryGet/helpers (398 uses). Reader reused (Reader.For/Done), key stack
  static, object bytes read into a 256 KB scratch unless kept as `again`. Checks: two room previews and the frame
  700/1250 capture byte-identical.
- Files: the Scan's stream is kept as the file's stream (an open is ~110 ms on the console USB), 12 files open (was
  4), streams parked across AssetUnload's weak pass and given back to the files that stay (ChobFile.Reattach).
- Boot: PPv2's RuntimeUtilities.GetAllAssemblyTypes scoped (patcher ScopedReplacements -> Platform.PostProcessAssemblies:
  Assembly-CSharp* + Unity.Postprocessing.Runtime, 11 = 11 effect classes); RuntimeInit misses no longer go through
  Find.TypeByName's every-type scan (8 misses each boot); Serialization.Fields names each class once; Objects.Census
  counts by Type; message index (patcher GenerateMessageIndex: __U360Messages.Types()/Names() per assembly, 560
  classes; MessageSet.Find asks reflection only for declared names; U360_CHECK_MESSAGES=1 compares: 0 of 3,000 differ).
- Outline.SmoothNormals (Quick Outline, LINQ GroupBy) -> Platform.SmoothNormals (patcher BodyReplacements);
  U360_CHECK_SMOOTH=1: 170 meshes identical. MeshData.FromAsset reads each channel's layout once.
- EnumNames cache without a lock (5% of a room frame in host_native samples: thread-static lookups).
- New log lines: SCENE <name> costs (allocated, trees parsed, collections, object/block/first-field reads) and
  BOOT ms (set-up, self-check, asset index, runtime inits, pads, first scene, after-scene inits).
- Tried, no gain: tree budget 1/2/8 MB (4 stays), gen0 2/4 MB (1 MB stays: more gen1/gen2).
- Test artifact: JIT runs write the game's save to work/SaveData; a run past frame ~987 changes it (24 fewer objects
  spawned after). Compare runs from the same save.
- host_native sampling of the boot: U360_START_DELAY_MS=3000 makes host_native wait (prints "[host] waiting");
  `sample_native.py --leave-waiter --after "waiting 3000 ms" --delay 2.6 --pick 0.1` follows the guest thread
  (--leave-waiter moves off the main thread once it waits in srt_thread_join). Pool several runs (--save-stacks).
- Results (host_native, same press_a run): room load frame 1,368 -> 580 ms (build 808 -> 237, first submit 172 -> 31);
  the build's allocations ~290 -> 42 MB; block reads 3,115 -> 438; file opens through the room 53 -> 31; loading
  scene built 304 -> 175 ms, activated 153 -> 108. 2,400-frame check: 3 exceptions (PSXEffects' update check, as
  before), 0 bad lists, linear memory 142 MB. JIT spin check (U360_DEBUG_GAMBLE=1100): same draws and exceptions.
- What's left in the room load (host_native samples): GC ~45% of the build and ~58% of RunStarts (survivors copied;
  GameplayMaster.Start instantiates the powerups, whose Outline.Awake decodes their meshes), FieldDecoder/prefab
  building, the unload pass's full collection. Boot's first scene: FieldDecoder of the loading scene's data (Rewired's
  169 joystick maps, the CJK/Cyrillic fallback fonts, I2 languages 930 KB), Rewired init (Delegate.Method reverse
  lookups), GC ~39%. The console's ~5 s before the first scene was RuntimeInit's 8 every-type scans (fixed).

## Sixth console run (rp06, 2026-11-20; logs and shots in work/rp06, retail Steam shots in work/retail)

User report: slot play still slow; ticket sign dark and changing with distance (01/03/04), TOTAL blurry and the LED
line garbled (02), new charm unlocks invisible (05/06), alarm solid orange (07), ATM deposit stuck at 30 (08), phone
dark (09), computer solid white when hovered (10). Retail shots: logo intros, the title's 3D room, yellow hover
outline, slot icons' red glows and the orange LED text, TOTAL (yellow on a red box), "+2" pop-ups, cyan squares,
the orange screen frame and brown column dividers.

Fixed (PC previews checked against the retail shots; console unverified):
- Ticket sign: transparent draws sort by bounds centre (Unity's); a blended material with _ZWrite 1 writes depth
  (mode 45, kind 5 pipelines).
- Computer white: Quick Outline's "Custom/Outline Mask" (stencil only) skipped; "Custom/Outline Fill" drawn as an
  inverted hull (kind 4, front faces culled, a[39] cull 2) in _OutlineColor, width _OutlineWidth/1000 x view depth.
- Alarm orange: meshes' and canvas meshes' textures repeat by their wrap modes (Icalls.RepeatBits, samplers 2-7,
  u360_item.filter bits 1/2); canvas meshes too (the LED line's scanlines RawImage, uv height 2; SDF atlases clamp).
- Slot screen's frame, dividers, cyan squares, "+N" pop-ups: RenderList.DropUnseenTargets kept the ScreenCamera's UI
  view (it drops nothing when 3D renderers/world canvases sample targets); LineRenderer implemented (NLineRenderer:
  points, width curve, gradient, corner fans/bevels, caps, View/TransformZ; Scene3D kind 5, world-space quads, unlit,
  not culled). CloverFixes.RoomLines moves lines on layers 10-14 outside screen-space canvases (the frame "Square")
  to layer 0 so the camera-layer fix keeps drawing them.
- Red glows behind the symbols: Unity's linear-space RT composited by UI/Default ~= a premultiplied composite in
  gamma: UI items drawing a RenderTexture use mode 39 (premultex.frag), world canvases mode 46 (meshpremul.frag,
  flags 1024). The preview writes RT alpha as the console does.
- TOTAL / "+N" text: TextMesh Pro's Distance Field shading (TmpSdf): edge 0.5 - weight, sharpness = target pixels
  per texel x _GradientScale (from the widest of the first glyph quads), face colour, underlay as a draw of its own
  first (edge less _UnderlayDilate x ratio C / 2, uv offset, colour alone: flags 2048 / params 34). 3D: f[5] edge,
  f[40] sharpness, f[41/42] offset; 2D: values 32-36 (u360_imports.c sdf_item folds the tint into vertex colours).
  Mode 44 always takes the CPU vertex path. The TOTAL material alternates Yellow/Orange (the game's).
- Deposit stuck at 30 (console only): ConsoleHost3D.Upload kept converted uvs by array identity, but canvas meshes
  refill the same array (MeshData.CopyInto): a same-length text kept its old glyphs. UVs refilled each new version.
- Charm unlocks invisible: Renderer.bounds real (skinned m_AABB in root-bone space; mesh bounds x LocalToWorld).
- Title's black background: a full-screen RawImage of the charm-trigger camera's RT, that camera off at the title.
  Effects.MarkDrawn/WasDrawn: an RT never drawn into reads as transparent (skipped), as Unity's start.
- Slot frame cost: GameplayMaster.Update re-sorted symbols/patterns every frame calling the value getters n^2 times
  (patterns 37% of its time on PC); Clover360.Fixes computes each value once, same sort (same orders and quirks).
  JIT profile of the same 2,000-frame gamble run: GameplayMaster.Update 326 -> 152 ms, the three sorts 187 -> 29 ms.
  Next in it: PowerupScript.UpdateAllVisibles 63 ms, Music.IsPlaying 34 ms (clip.name per capsule). Elsewhere:
  Febucci TextAnimator.Update 455 ms (TMP UpdateVertexData every frame for animated texts), TMP GenerateTextMesh.
- host_native (rp06 code): 2,400 press_a frames, 3 exceptions (PSXEffects' update check), 0 bad lists, 142 MB;
  CHECK3D 2.5e-5 clip / 0.002 colour. Its guest does not see U360_DEBUG_* switches (slot checks: JIT).

New mechanism: managed/Clover360.Fixes (built in the engine stage against lib/public): static methods marked
[Replaces("Type", "Method")] take over game method bodies (patcher redirect --fixes; copied into lib/patched).
Public game API only (Assembly-CSharp keeps its visibility); private members by cached reflection. Note: after a new
DLL appears in lib/patched, rebuild the JIT player with --no-incremental (deps.json).

CloverPlusPlus (vanilla rules): BigInteger.ToString("E..") of >= 4,096-bit numbers from the top 64 bits
(Platform.BigIntegerToString, a BCL call replacement: 2 call sites; equal to .NET's for 2,700 random numbers; a
1.7-million-digit number 0.2 ms vs 63 s); clover tickets saturate at long.MaxValue (CloverTicketsAdd); the max-spins
division cached on (coins, cost, cap). Not needed here: camera clamp (Vector3.Lerp clamps; only Cloverclocked's
speeds past 4 need it), save XOR (StringBuilder in this version), menu raycasts (Physics3D shares them), Twitch.
Not done: the capsule-shop restock bound (StoreCapsuleScript's restock, the do-while drawing
list_NotBought until one is not forbidden: endless once every remaining charm is forbidden; a large method with
private state, to replace with a bounded copy).

AutoSpin: the game's own SlotMachineScript.AutoSpinToggle (sounds, "Auto Mode" LED text; nothing called it) on the
View button (the game's menuSocialButton, used only by Twitch polls) at the slot machine. Settings > Others'
keyboard layout line is "Auto Mode: Off / On / Kept" (Kept: on again each round). As the mod does by default, the red
button lighting up turns auto mode off (on again while lit: it keeps going). clover360_mods.ini in SaveRoot
(Clover360.Fixes.ModSettings, MenuFixes replace OptionsUpdate and MFunc_KeyboardLayout).

Still open: the logo intros (VideoPlayer has no frames: needs a converter + frame streaming), the phone's darkness
(need a retail phone-call shot), linear-space blending (TOTAL's back and other alpha UI look darker/less washed than
retail: the console blends in gamma; Xenos k_8_8_8_8_GAMMA targets would do it, not in xsdk/v4x yet), the clover
symbol's speckle in previews, TextAnimator (Febucci) per-frame mesh updates (8% of the PC run).

Debug switches added: U360_PREVIEW_DUMP_RT=1, U360_PREVIEW_ITEMS=1, U360_TRACE_LINES=1, U360_DEBUG_TOTAL=n (TOTAL
screen n frames after the gamble), U360_DEBUG_DEPOSIT=frame (10 coins every 60 frames), --inspect tree:@slot/@slotroot
lists every component; rp06/run_from_base.sh restores a save before each JIT run.

## Seventh console run (rp07, 2026-11-20; logs and shots in work/rp07)

User report: loads better; black screen where the logo videos play; low FPS, lower in slot spins (log: room ~40 ms,
slot ~57 ms a frame: update 11, animators 6, ui 4.5, list 5, submit 25 incl. the present's wait; GPU 8.7 ms);
everything dark on the TV though the captures look bright; polaroid (01) and patterns board (03) flicker as the view
moves; the computer solid black from some angles/distances (04), normal when outlined (05); outlines imperfect (05,
07, 09: the voicemail phone over its outline, the sign's letters missing); "Start round" prompt kept through the end
of a round, coins leaving the plate abruptly (06); the wall phone's ring not animating while its outline does (07);
alarm solid orange, the deposit warning icon wrong (08); lever pulled, then the charms, then again (10); one cyan
square of three (11). Cloverclocked: "All, each switchable", after these.

Done:
- PS1 snap in world space as CloverPit's PSXEffects does (WORLD_SPACE_SNAPPING, _VertexSnappingDetail 32 cells a
  unit), PSXEffects materials only: the clip position moved by VP x (snapped world - world). VP rides in the env block
  (U360_ENV3D 96, floats 80-95; draw_env args at byte 428), Camera.rect folded (fold_view_rect). The old screen-space
  grid snapped every vertex anew as the view moved (posters/photo against walls/desk). tools/sim_mesh.py updated:
  300 cases, 0 bad on xost.
- Quick Outline as Unity draws it: mask pass (mode 47: stencil 1 over the object, depth ignored, no colour) and fill
  pass (mode 48: blended where stencil != 1, ZTest Always, both faces), queues Transparent+100/+110 (Draw.Pass 1/2);
  the hull of old only for a non-Always _ZTest. Preview has a stencil.
- Skinned objects freezing while outlined (the ringing phone): PosedSlot shared Posed()'s MeshData, whose Version++
  hit the frame number; the host slot is its own MeshData now.
- 3D TMP text (MeshRenderer, kind 0) sharpness from its mesh (was the gradient scale: thin strokes dropped).
- Material back-face culling for PS1Shader BFC materials (_Cul) on the console's CPU path (the alarm siren).
- Brightness 0-5 (Settings > Video and Audio's fullscreen line; default 2, gamma 1 - step/10): the final image drawn
  to the screen through it (UI mode 49, premulgamma.frag). The framebuffer matched the PC (title compared with retail).
- Logo intro videos: tools/convert_video.py (ffmpeg: 320x180 at 20 fps, LZ4 RGBA frames in GameData/video/key.v360,
  soundtrack to audio/key.ogg); NVideoPlayer streams frames into a runtime texture drawn in place of its target RT
  (FrameFor) and plays the soundtrack (Audio.PlayVoice). Staged by stage_console (video/).
- inspect comp:TypeName (fields of every live component of a type); mat: prints non-default texture tiling.

Not reproduced on PC (console evidence wanted): the black computer (cpu3d.txt run to tell the GPU-mesh path apart),
the double lever pull with charm triggers, one cyan square of three, the Start round prompt, coins, alarm look
(retail close-up wanted; its dome UVs sit on an opaque orange block of Texture_AlarmSiren), the deposit icon.
Texture tiling (_MainTex_ST) is still ignored (only the cables use it, x64).

## Eighth round (rp08, 2026-11-20; retail shots work/retail/rp08_*.jpg, PC checks in work/rp08)

User report (retail Steam shots): the alarm is see-through (its inner bulb and reflector show), the phone call's
handset bright red, scoring squares on every scoring icon (rainbow cycling), no "Start round!" under the end of round's
"1 ROUND LEFT" memo, and a charm trigger (the toy train sliding in from the right) comes before a single lever pull.
Then frame rate before Cloverclocked.

Done:
- One-bone skinning (SkinWeights.OneBone): bone indices with no weight channel read as weight 1 (UI.cs mesh decode);
  such meshes were drawn unposed. The alarm siren's idle pose scales its light capsule to 0: its orange light covered
  the dome. Any other one-bone skinned mesh was unposed too.
- PS1Shader ZWrite [_ZWrite] 0 on an opaque/cut-out material: console mode 50 (depth tested, not written, meshcut.frag;
  pipelines index 9, main.cpp mode3d()); preview the same. Only Mat Alarm (siren) in the room. PS1Shader's CUTOUT drops
  alpha <= _CutoutThreshold (its DXBC: discard if threshold >= a), not _Cutoff: ConsoleHost.Cutoff (+0.5/255).
- Opaque draws under a camera's ScreenSpaceCamera canvas (the phone call's handset, Mesh_Cornetta) drawn amid the UI by
  depth: Scene3D.View.OverUi/OverUiDepth, RenderList.Item.ZDepth; UI items farther first, the meshes (same view again,
  nothing cleared), then the nearer items. The phone UI's BackShadow glow and 50% black Background drew over it.
- AnimatorClipInfo.clip (InstanceIDToAnimationClipPPtr icall): PowerupTriggerAnimController.MeshSet threw on the
  console (9 times in rp07's log) for animated charms (toy train): the trigger animation never played; the likely cause
  of the lever pulled, the charm, the lever again. PC: U360_DEBUG_TRIGGER=frame:Identifier plays one.
- Transparent sort as Unity: sorting layer, order in layer, queue, then distance; orthographic cameras by view depth
  (the slot screen's camera: the scoring squares, LineRenderers, sorted by straight distance came under other columns'
  draws: one of three shown). host_native showed three distinct square draws reaching the C (TRACE3D).
- Frame rate (host_native sampled in slot play, U360_GUEST_ENV=U360_DEBUG_GAMBLE): DrawFrame3D 51% (Draw3D 26%: the CPU
  path's vertex3d 15.5%, its pow() 9%; Scene3D.Build 24.5%: Live 5.4%), PlayerLoop 38%, RenderList 10.5% (canvas walk
  9.5%). Changes: BFC-culled meshes (modes 40/42/50) on the GPU path with culling pipelines (pipes_mesh_cull_: cull in
  u360_item.filter bits 4-5; Unity's back faces counter-clockwise on the screen, clockwise in render textures, as the
  vertex shader flips y only for the screen); Scene3D keeps the scene's mesh renderers (not assets) between frames
  (NGameObject.AssetVersion); RenderList keeps each canvas renderer's screen vertices while its mesh, matrix and camera
  stay (NCanvasRenderer.ScreenCache).
- Debug: U360_DEBUG_PHONE / U360_DEBUG_PHONE_UI (phone call), U360_TRACE_PROMPT (PC), console log "PROMPT on/off"
  lines with what decides the guide (CloverFixes.PromptTrace), U360_TRACE_LINES LINEDRAW lines, host_native
  U360_TRACE_3D=frame (CPU-path 3D items), mat: inspector prints scale in tree:.

Not reproduced: "Start round!" over the end-of-round memo (PC: no prompt through the same sequence; the console log's
PROMPT lines will say). Seen on PC: the slot's brown column dividers break around each symbol row (not the shadows).

## Ninth console run (rp09, 2026-11-21; log, 18 shots and the save in work/rp09, retail ATM shot work/retail/rp09_atm.jpg)

User report: lighting fine now; coin insert plays; FPS good walking, slot play still slow (log: room ~40 ms, slot 57-69 ms:
update 11, animators 7.5, ui 5, list 6.5, submit 28-35 of which the C host ~8); the lever pulled twice with charm
triggers; assets vanishing after long play; ~400 ms stall choosing the bet and opening the pause menu; the bet menu's
highlight blinking as it opens; flicker of decals/shadows/door handle (02/03/07/11/13/14), the table polaroid without its
picture (01), part of the computer's keyboard black unless hovered (04), Grandma's Purse / Golden Treasure turning
yellow (05/06/15/16/18), charms wobbling in their trigger animation (12), pause menu papers jumbled (08/09), the ATM
screen striped orange (10, Steam clean), "Start round!" over the end of round (17); the logo videos low-res. Goal set:
locked 60 (else 30 shown at 60), latency acceptable; a deep performance pass before each XEX; trim the 100 MB XEX.

Done:
- Double lever pull: GameplayMaster.FCall_SlotSpinTry's auto-spin branch (unused by the game; our Auto Mode) pressed the
  lever and played its sound, then the spin pressed it again after the charms' animations (Clover360.Fixes replaces it).
- Memory: the console GC (1 MB gen0) ran a full collection every ~30,000 frames: heap 78 -> 143 MB, the player's linear
  memory 158 -> 207 MB, textures "no memory, drawn without it". CloverFixes.HeapTrim: a full compacting collection when a
  round's gambling ends, once the heap grew 24 MB past the last full collection's.
- The save's 400 ms: PlatformDataMaster.EncryptCustom/DecryptCustom XOR'd the 120 KB save 8-16 times through a
  StringBuilder indexer, every pass the same result: one pass (Clover360.Fixes; old saves load). PC: save 2 ms.
- "Start round!" during the end of round: shown with the main menu not running (log PROMPT lines: phase cutscene, running
  False, hovered SlotMachine); CloverFixes.PromptHold closes the slot_Play guide while the menu doesn't run.
- Submeshes beyond a renderer's materials are not drawn (Unity): Grandma's Purse's third submesh (a coin-textured shell)
  fought the purse for depth; likely the keyboard and other charms too.
- PS1 snap exact (the DXBC): step = detail / 2048 (detail: the material's _VertexInaccuracy, else the global
  _VertexSnappingDetail: 64 cells a unit in the room, 128/256 for 231 materials), anchored at the camera (_CamPos,
  PSXEffects camSnapping): env floats 14/15/11 (snap.zw, fogColor.w), env args 492. Ours was 32 cells a unit, world-fixed.
- Logo videos 640x360 at 30 fps, frames XOR'd with the last (a full frame every 30), 27 MB (convert_video.py; the size's
  bit 31; NVideoPlayer decodes in order).
- Animator transform writes skipped when the value is the transform's (no Invalidate of everything below).
- Performance (host_native slot play 2.9 -> 2.0-2.3 ms a frame): culling and the mvp kept per renderer and view while
  the world matrix, the mesh and the camera stay (CullSlots); active renderer lists kept (ActiveList, NRenderer.Created);
  TextMesh Pro 3D text on the GPU path (block 36-40: edge, sharpness, uv offset, underlay; U360_BLOCK3D 44);
  a render thread on the console (main.cpp: the frame list copied, drawn on hardware thread 3 while the game makes the
  next; u360_plat_render_wait before mesh writes; game:\syncdraw.txt turns it off; HOST render thread lines);
  Unity's animator culling (all CloverPit's animators AlwaysAnimate: nothing culled); the XEX's rarely-run code at -Os
  (work/managed/hot_functions.txt from 32,000 host_native samples over boot, room and slot play).
- Debug: U360_DEBUG_OFF, U360_DEBUG_SAVE, U360_DEBUG_TRIGGER, tree: prints MeshFilter submeshes and all materials.

Not done: the ATM scanlines (a 32 px repeat 10x down the screen, aliasing without mipmaps: needs mips or a minified
fallback); pause menu papers (no retail reference); the bet menu highlight blink (script order suspected); the slot's
column dividers breaking per row.

## Tenth console run (rp10, 2026-11-22; log and shot in work/rp10, the prefab dumps in work/rp10/fx)

User report: ATM screen, pause menu and bet highlight fine now; the scoring tokens missing (Steam shot: small coin
symbols thrown from each scoring symbol, alternating colour like the outline squares); the table polaroids sometimes
black; performance paramount. Should textures be shrunk for 720p? Log: slot play 52-62 ms a frame (update 11-12,
animators 6-7.5, ui 4-5.6, list 5-6.5, submit 20-23; the render thread waited 0 ms; GPU 9.6 ms).

Done:
- Particle systems (Impl/Particles.cs; there were none): main module, emission (rate, bursts), shape (sphere, hemisphere,
  cone/volume, box, circle, edge, rectangle), size/rotation/colour/velocity/force over lifetime, texture sheet (grid and
  sprites), billboards as one kind-5 draw a system a view (quads kept at a capacity, unused ones degenerate), mesh
  particles as kind-0 draws, Play/Stop/Pause/Clear/IsAlive/Emit/isPlaying/particleCount/main.loop/GetMeshes. Modules
  are parsed at the first Play (the room has 1,471 systems). Unity's culling modes: a looping system out of every view is
  not simulated (the room's clouds, dust, charm shines: 2,200 particles -> 175, 8 of 9 systems paused). The scoring
  tokens are SlotMachineScript's "Effect Small Coin/Slot Stars/Coins" prefabs (a 2-sprite flipbook, 8 cycles a life).
  U360_TRACE_PARTICLES=1 logs plays and a live census every 300 frames.
- Off-screen skinned animators (Animators.OffScreenSkinned, U360_ANIM_OFFSCREEN=0 off): an AlwaysAnimate animator whose
  renderers are all skinned and none drawn last frame moves its states on but samples/writes nothing; one a view draws
  this frame is posed right after Scene3D.Build (PoseNewlySeen), before the host poses the meshes. 216 reel symbols, ~20 on
  screen: curves sampled a frame 12,900 -> 3,000.
- host_native_lhs (build_console.py --lhs-sim, w2c2_base.h U360_LHS_SIM): f32/f64 accesses of the wasm memory lfence-stall,
  so its profile ranks code as the console pays for it (plain host_native put animators/list at 60-70x).
- From its profile: MathX.Mul/MulAffine (in-place, Unity's sum order) for world matrices, mvps, skin matrices; Culled from
  the box's centre and half axes (92 multiplies, not 192); skinned culling kept per view slot (CullSlots.Frame/Center);
  PoseOnHost asks the bones' WorldVersions before making any matrix (NSkinnedMeshRenderer.BonesMoved); NTransform.WorldRef.
- TextMesh Pro: CrtTextEffect set text.alpha every frame and any colour change rebuilds the whole text: 7 room texts plus
  their TextAnimators (~25 full rebuilds a frame -> ~0). Clover360.Fixes replaces CrtTextEffect.OnEnable/Update: the same
  timers and alpha through the canvas renderers (text and TMP_SubMeshUI); the slot's LED line keeps the game's way
  (TopTextUpdate sets its colour again each frame, overwriting the flicker). U360_CRT_ALPHA=1: the game's way for all.
  Animated script fields holding the animated value are neither written nor told (OnDidApplyAnimationProperties).
- Raycasts: the ray cache holds until the physics sync (autoSyncTransforms off: Physics3D.SyncMoves at the fixed step and
  SyncTransforms), not each collider move; Camera.ViewportPointToRay kept per camera while nothing changes.
- PC tools: U360_TRACE_ANIM=1/2 (ANIM counts, ANIMCENSUS by object/clip), U360_TRACE_SETMESH=@count / @stack:NAME,
  U360_DEBUG_TMPWATCH=name; the CONSOLE line has animators updated/curves/writes.
- Stalled-float model (host_native_lhs) slot frame 4.7 -> 3.8 ms; plain host_native exact under CHECK3D.

Polaroids (01): the crosshair one is Mat Fogli Foto 2 (Texture_Decor_Foglio-Foto2, a dark photo of figures with a torn
corner), OPAQUE. PS1Shader's variants (all 3,120 pixel programs disassembled): OPAQUE discards only by draw distance,
TRANSPARENT alpha <= 0, CUTOUT alpha <= _CutoutThreshold. The torn corner's texels are (0,0,0,0): black in the original
too. No console-only fault found; asked the user for a Steam shot of it.

Not done: GPU skinning (meshX5Fskin + SkinMatrices ~8% of the lhs profile); EventSystem mouse raycasts (3%); world canvas
walk (3%).

## Eleventh console run (rp11, 2026-11-22; log and shot in work/rp11, Steam charm-table shot in the conversation)

User report: performance first; the slot symbols' sparkles drew black squares; Steam shot of the charm table (the
polaroid's torn notch and the paper's corners are black there too: matches); polaroids flicker as the camera moves in
the original as well. Log: slot play ~47 ms a frame (was ~55): update 11-12, animators 3.8 (was 7), ui 2-2.6 (was 5),
list 5, submit 20-21; room ~30-37 ms.

Done:
- Sparkle squares: Mat Shine Particles is Sprites/Default (ZWrite Off fixed) with a stray _ZWrite 1 from an earlier
  shader: ConsoleHost.BlendWritesDepth honours _ZWrite only for shaders that read it (not Sprites/, UI/, legacy
  particles, TextMesh Pro); the preview too. MaterialState: m_InvalidKeywords (not declared by the material's shader)
  left out for Unity's built-in shaders (the sparkles' _ALPHATEST_ON cut them at _Cutoff 1); the game's own shaders keep
  them (charm modifiers' CUTOUT on Custom/ShaderModdedPowerup, which the port reads).
- Canvas items (RenderList): ScreenCache keyed by ints (the transform's WorldVersion, CamXform.Stamp), keeping the
  off-view test and depth too (no matrix compares, no corners projected each frame).
- Line renderers: their strips kept per view slot while the transform and the view stay (no setter is ever called).
- World-space canvas renderers culled by their mesh boxes (Scene3D.WalkCanvas); NCanvasRenderer.DrawnFrame.
- PlayerLoop.OffScreen: a world-space text's TextAnimator not drawn last frame isn't updated (the room's posters
  behind the slot; U360_TEXT_OFFSCREEN=0 off; "texts paused" on the CONSOLE line).
- Console DRAW3D line every 300 frames: the submit split (views = Scene3D.Build, opaque, transparent, skinned poses, UI
  items, the glue's end) and draws by kind; CONSOLE line: rays a frame and how many came from the cache.
- host_native_lhs: submit 1.8 ms of which Scene3D.Build 1.3-1.4 (Gather 12%, canvases 7%); raycasts still 5% (every
  collider walked per uncached ray: needs a broad phase if the console's rays line shows misses).

## Release packaging (2026-11-26)

User: users build default.xex themselves (docs/BUILDING.md) and run 360convert.exe for the data; the user's own
builds keep diagnostics, and a release build must also be possible.
- Release build: `tools/build_console.py --stage xsdk --release` (CMake U360_RELEASE, only main.cpp and u360_imports.c
  see it): quiet from the start (U360_PROFILE=0: no phase timing), the periodic HOST/GPU/alive/frame/audio lines through
  diagf (u360_diag 0), the development switch files and env.txt not read (nolog.txt still is). Managed: ConsoleHost.Diag
  (U360_PROFILE != 0) gates FRAMES/TOP/ALLOC/HITCH/CONSOLE/DRAW3D and CloverFixes' PROMPT/HEAP lines. Development builds
  as before. Checked: both XEXes build; a quiet host_native run writes none of those lines.
- 360convert: tools/convert360/360convert.py (dialog for CloverPit.exe, the five converters in-process, stage_console
  --no-xex into .\clover360\GameData, work in .\360convert_work removed after, log .\360convert.log);
  tools/convert360/build_exe.py (PyInstaller one-file with ffmpeg: work\convert360\dist\360convert.exe, 84 MB).
  Its output matched the dev staging byte for byte (AUDIO0.PAK: only Ogg page serials/CRCs differ). The file dialog
  itself wasn't opened in testing (--game used, to keep focus).
- stage_console.py --xex-only: default.xex, GameData/PLAYER.DAT, licenses/ and save/ into a folder.

## Game update: Steam build 22785177 (rp12, 2026-11-27)

The user's CloverPit was out of date. The port now follows Steam build 22785177 (Unity 6000.0.37f1 -> 6000.2.6f2), in
game\CloverPit.Build.22785177 (the old one is still game\CloverPit, the default --game of build_managed.py: pass
--game game/CloverPit.Build.22785177 to every build and converter). Old converted data: work/GameData_build0937.
- Unity 6.2 engine calls (work/rp12/fix62.py): EntityId (a struct holding the old int instance id) in
  AnimatorClipInfo.InstanceIDToAnimationClipPPtr and Physics.GetCollider/GetBodyByInstanceID; a mesh LOD index added
  to Mesh's index calls (lod 0 is the mesh; the game has no mesh LODs); AnimationCurve.keys now get_keys/set_keys
  (+ GetKeysArray, GetKeysWithSpan): these didn't fail the redirect, the old names still exist; Texture2D.isReadable,
  Sprite/CanvasRenderer secondary texture counts. Physics.defaultPhysicsScene and Rigidbody.SetDensity are gone.
  New stubs the game's code reaches (work/rp12/reach.json): UI Toolkit text, consent, Android only.
- Publicize: a class laid out sequentially over an auto-layout base is made auto (TextCore's FontAsset in 6.2: .NET's
  type loader refused it, "format is invalid"; Mono takes it).
- The game now reads Steam leaderboards (PlatformAPI_Steam.SteamLeaderboard_Retrieve awaits .Result even after its
  own timeout): through the Steam stubs (SteamAPI_Init answering 0 = OK) the first spin froze. Fix: PlatformAPI.Initialize
  makes the game's own PlatformAPI_Noone (no leaderboards, no online achievements, the Unholy Fusion DLC owned:
  OwnsDlc1_UnholyFusion() true, as the game's storeless builds answer) and ApiKindGet answers Noone (TwitchMaster
  asked Steam about a Steam Deck every frame otherwise). No Steam stub runs any more.
- CrtTextEffect.Update replacement follows the game's new test (blink above 0.985, none with reduced flashing lights).
  PowerupIsForbiddenToRestock changed too (Weird Clock), but the fix keeps the original.
- Checked: census/selftest; JIT spin run on the rp09 save (renders, scoring tokens; 5 exceptions as before, all old);
  a fresh save through the intro into the room; host_native slot play (2.1-2.5 ms/frame, as before). DLC content
  itself (the fusion machine after 4 drawers, Fusion run modifiers) not played through.
- stage_console.py (and so 360convert) now removes objects/ and video/ files the data no longer has: the update renamed
  the intro videos (sharedassets1.assets_4/_5 -> _5/_6) and the old _4 stayed staged. 360convert.exe rebuilt and run
  on the new version: output = the dev staging (AUDIO0.PAK: Ogg serials only); over an old folder it removed the _4.
- Data: PLAYER.DAT 12.96 MB (26.7 MB of data segments), textures 742, sounds 335, the same shader set (Standard has
  10 materials now, some _ALPHATEST_ON: handled as cutout).

## Thirteenth console run (rp13, 2026-12-02; log, saves and the old shot in work/rp13)

User: frame rate falls as a run goes on (charms and corpse parts in the room), slot play first; the desk polaroid black
with the picture flashing in; a long black wait at boot and when a new run starts; the results screen's charms of mixed
sizes, overlapping. Steam reference: the polaroid on the newspaper, picture showing.
- Console log: slot frames 33 ms early in a run, 55-60 ms later (DRAW3D views 9 -> 18 ms, list 2.4 -> 8, update 10 -> 13).
- Profiled in host_native_lhs: rp09 save, U360_DEBUG_EQUIP=1100:all (the game's Equip for every charm: 13-68 take,
  the rest overflow its arrays), U360_DEBUG_GAMBLE=1200, sampled after "GAMBLE frame 1320: spin".
  - GameplayData._EnsurePowerupDataArray: every charm's MaterialRefresh/MaterialColorReset, every frame, names all 205
    charms (EnumEntryToString) and compares strings: 19% of the frame. Clover360.Fixes skips it while the array and its
    entries are those its last pass left (UnsafeAccessor for the private powerupsData); Platform.EnumNames keeps an
    int-sized enum's names in an array by value (the enum-keyed dictionary was 10%).
  - RenderList's canvas walk: NCanvas.FitRoot set every root canvas's pose and invalidated it every frame (only when it
    changed now); NTransform.CanvasRendererBelow (an active CanvasRenderer below, kept per object, marked dirty up the
    parents by ActiveSelf, ComponentsVersion and Parent changes) prunes RenderList's and Scene3D.WalkCanvas's walks. The
    slot screen's canvas holds 7,053 objects, 2,999 active, 4 active renderers of 1,910 (pooled score texts): 3,503 -> 84
    objects met a frame. --inspect canvases lists every root canvas.
  - Transform setters (position/rotation/scale, local and world, euler, SetLocalPositionAndRotation, RectTransform
    anchoredPosition) do nothing for exactly the same value: scripts setting a transform where it is every frame made its
    hierarchy new (world matrices, culling, the slot's outlined spin control's hull). The game reads no hasChanged.
  - Quick Outline hulls kept per view slot (world matrix compared by value, view stamp, mesh version, width).
  - LHS slot frames (13 charms, same windows): 4.8/4.4/5.0/8.5 -> 4.6/3.9/4.1/6.8 ms; canvas walk 16% -> 4%.
- Polaroid: the shelf's soft circle shadow (Room/SLOT TABLE/Shelf/Shadow: Standard, alpha blended, a 5 x 5 quad at
  y 3.752) covers the desk; the polaroid (Mesh_decor_Foglio-foto (1), y 3.749) snapped to 3.750, under it, so it showed
  dark. PS1Shader's DXBC anchors the world snap at (_WorldSpaceCameraPos + 100 * unity_CameraToWorld's z column) *
  _CamPos (cb2[20] = UnityPerCameraRare's camera-to-world column 2); ours had the camera position only, which never moves
  at the desk. With the forward term the grid moves as the view turns: the flicker the original has (rp11's report).
  work/rp13/ps1_dxbc.py extracts and disassembles the shader's programs (UnityPy can't export 6.2 shaders).
- Loads: each run's start makes 206 charms, 7 particle systems each, playing on awake: each read and parsed its whole
  ParticleSystem (27 MB). PConfig.Shared (one per serialized object, ConditionalWeakTable) and EnsureStarted (the delay
  and bursts read at the first step or emission, the random draws in the same order): the start reads 34.3 -> 7.5 MB,
  1,739 -> 323 objects (U360_TRACE_READS=1, U360_TRACE_READS_STACK=Type:n). The object table, the id map and the
  largest typed lists presized. Game scene load on LHS: allocated 178 -> 135 MB, collections 49/24/2 -> 33/20/2, paused
  669 -> ~340 ms. gen0 4 MB and 16 MB were slower (more gen1/gen2): 1 MB stays. Load timings on this PC swing 2x with
  the machine's load: compare counts. MEMORY census lines only at U360_PROFILE=2 (8% of the boot's first scene).
- Results screen: CharmUiRenderer.PoolSpawn sizes a charm by PowerupScript.GetBoundingBoxSizeNormalized (1 / the largest
  side of its cached world box) twice, on the MeshHolder clone (MeshSteal) and on its MeshRenderer: size ~ 1 / box^2,
  small boxes large. The decompiled code does the same under Unity's rules as far as found; nothing changed, a Steam
  shot of the screen asked for. U360_DEBUG_STATS=frame opens it (lists the charms' transforms).
- U360_DEBUG_DIE=frame (GameplayMaster.DieTry): the PC player restarts the room after the results screen; host_native
  went no further than the death in 1,900 frames (unchecked: U360_TRACE_PHASE now runs in the console loop too).

## Fourteenth round (rp14, 2026-12-02: no console run between; work/rp14)

User: work on the 3D views (25% of the LHS slot frame) and the charms' idle animations (14%) before the next test.
- Animators: U360_TRACE_ANIM=2's census (now with culling mode, skipped, skinned-only, seen, targets) in slot play with
  charms: ~57 of 69 animator kinds were the room's charms' idle animations (AlwaysAnimate, transforms only, off screen).
  Animators.OffScreenSkinned now also skips the writes of an animator whose targets are all Transform position/rotation/
  scale (NAnimator.TransformsOnly: no script field, activation, sprite or setter) while none of its renderers was drawn
  last frame; its states and events go on. PoseNewlySeen poses those a view draws this frame and Scene3D.RefreshWorlds
  gives this frame's mesh draws of their renderers the new world matrices (no frame drawn in an old pose).
  U360_ANIM_OFFSCREEN=0 turns both skips off.
- Scene3D: Gather returns at once for a renderer culled for this view slot last frame with the same world version, view
  stamp and mesh (before the type tests and the world matrix's copy; U360_GATHER_FAST=0 off); indexed loops in Build;
  root world canvases' root test kept (NCanvas.RootCheck*); WalkCanvas keeps each canvas renderer's cull per view slot
  (world version, view stamp, mesh box); OverCanvas keeps each renderer's canvas-holding parents (NRenderer.CanvasParents).
- NGameObject.ActiveInHierarchy: each object keeps "it and its parents active" (ActiveChain) for the same versions, so
  after an activation the asks walk only up to a parent already worked out (pooled symbols activate a frame in three).
- Checks (PC, U360_TRACE_BUILD=1: views built every frame as on the console): frames identical with the new code and with
  U360_GATHER_FAST=0 U360_ANIM_OFFSCREEN=0, including a skipped charm brought into view (U360_DEBUG_LOOK); Scene3D.
  StaleWorlds (mesh draws whose world matrix isn't their transform's, mesh particles left out) 0 every frame; the rp13
  spin and results-screen frames identical.
- LHS slot frames (13 charms, same windows as rp13's last): 4.6/3.9/4.1/6.8/6.2 -> 3.1/2.8/3.7/5.2/5.3 ms after the
  animator skip and the Gather fast path, 2.9/2.7/3.4/4.3/3.7 with the canvas and ActiveChain caches. CHECK3D exact.

## Fifteenth console run (rp15, 2026-12-03; log, shots and the save in work/rp15)

User: the charms no longer slide in from the right when they trigger in slot play; the desk polaroid black after a slight
camera move (two shots: shown, then dark); a long black wait at boot; pauses before almost everything (A to start a
round, the store's restock, a new run, the round's end); frame rate still falls over a run.
- Charms' slide-in: rp14's off-screen animator skip (transforms only, nothing drawn last frame) held
  PowerupTriggerAnimController's animator: its "play" clip moves the charm in from off screen, so it was never drawn and
  never written. NAnimator.Steady: skipped only while every weighted layer sits in one state, no transition or play
  pending, the clip the one last written, looping, or played once at a sampled time that hasn't moved (held at its
  end, or at speed 0: the reels' ~160 pooled symbols sit at 0.000 of their one-shot clips; the first rule, "held at
  its end", wrote all of them every frame on host_native_lhs: 1,850-3,000 writes a frame), or no motion; asked after the states move
  (UpdateNow), so a trigger set this frame is written this frame. Each skipped animator is written one frame in 16
  anyway (Stagger), for a loop that would bring it into view. U360_DEBUG_TRIGGER=frame:Id,... plays charms' trigger
  animations (PC check: 29 frames the same as U360_ANIM_OFFSCREEN=0, the charms in view).
- Polaroid: two looks of one quad. The shelf's soft shadow (Standard, Fade, 5 x 5, y 3.752, its texture 54-96% black
  there) lies 0.003 over the polaroid (PS1Shader, y 3.749, snapped within +-1/128): over it at ~69% of view angles.
  PS1Shader's pass has Offset [_Offset], 1 (_Offset = PSXEffects.polygonInaccuracy = 2; m_State offsetFactor/Units);
  the Steam shot (polaroid lit, the newspaper beside it shaded) and the user's "always shows" fit a pull toward the
  eye (~0.010 of height at the desk's angle: shown ~96%), not a push away (never shown). vulkan4xenon has no depth bias:
  u360_mesh.vert / vertex3d / gpu_vs_ref pull each PS1Shader pass-0 vertex toward the eye along its ray by
  factor x pixel angle x tan(normal to ray) of its distance (draw word 43 -> block 41; env 126-129 eye and pixel angle
  -> env block 96-103 with the eye's clip position; U360_ENV3D 104). U360_PS1_OFFSET=factor (0 off). Not confirmed on
  the console yet. Also: opaque draws now sorted queue, then nearer first, then gathered order (an unstable sort by
  queue alone before), as Unity's default opaque sort. U360_DEBUG_NEAR=x,y,z,r@frame, U360_DEBUG_FIELDS=Type@frame,
  U360_DEBUG_FACING=frame list what lies at a point, a script's fields, built-in-shader meshes' facing.
- Saves (Data.SaveGame at the slot's start, the phone, the deadline's coin, the round's end, death, new game): ~500 ms
  of update each on the console with ~1.7 MB allocated, under 24 ms on host_native_lhs: the USB write. File.WriteAllText
  and File.Copy (the launch's backup) redirected to Platform.WriteAllText / CopyFile: UTF-8 without BOM to the host's
  save thread (FileWriteLater; save_path now matches SaveData so opening one waits for the queue). Json.ToJson keeps a
  plan per type (field names quoted once: NativeAOT decoded FieldInfo.Name into a new string each ask, enough garbage
  to set off a collection in the save), numbers written in place, typed arrays unboxed; U360_DEBUG_JSONCHECK=1 compares
  with the old writer (the same 150,823 characters). The cipher writes straight into one string (one large object a
  save, not two). SAVE lines give each save's JSON and hand-over times.
- Collections: the log's full collections were 12 of 12.4 s of GC pause in 23 minutes (1.2 s each; host_native_lhs had
  one of 593 ms in the save frame). GCFULL lines now give each one's generation sizes before/after, promoted, compacted.
- Views: free look culled every renderer anew (10.7 ms of a late room frame): each renderer's bounds keep a world
  sphere (CullSlots.Sx..Sr, by world version and mesh) tested against the view's six planes first (View.SetPlanes,
  SphereOut with a margin: only what Culled would cull is left out). U360_SPHERE_CULL=0 off. U360_HITCH_MS lowers the
  HITCH threshold (PC).
- Boot: first scene 5.0 s (00LoadingScene built 3.4 s with 2 full collections, activated 1.5 s with 2 more), then 1.2 s
  in frame 4's fixed step (the launch's version, settings, save and backup files: the backup's copy and the version file
  now written off the frame). New run: 8.0 s (pump 2.8, fixed 4.9, GC 2.8 s). Not reduced further this round.

Second part (same round, before the console run): the user's TOTAL overlay missing (rp14 build) and the store's charm
descriptions slow and sloppy when browsing; and the xSDK findings from the other ports (isaac360's far-branch stubs).
- TOTAL ("Room/SLOT TABLE/SlotMachine/MeshHolder/Screens/MainSreen/Spin Total Coins Screen/Total Coins Text": a world
  canvas TMP text with TextAnimator, FontSlot - Yellow, UNDERLAY_ON) is not the slide-in bug: no animator; drawn on the
  PC (JIT preview) with the rp14 rule too (U360_ANIM_STEADY=0) and walked every frame on host_native_lhs (52 vertices,
  alpha 1, not culled). Not reproduced on PC; env.txt on the USB turns on U360_TRACE_DRAW / U360_TRACE_CANVAS3D
  ("Total Coins"): the draw as handed to the host (kind, queue, flags, texture, colour, cutoff, order), the canvas
  walk's cull, and TEXTPAUSE if its TextAnimator is paused. Natural TOTAL on PC: rp09 save, U360_DEBUG_GAMBLE=900,
  U360_DEBUG_EQUIP=1100:LuckyCat,Ankh,Stonks,Wallet,Calendar: frames 1527-1565.
- Store descriptions: InspectorScript.Open sets the texts; Febucci's TextAnimator keeps TMP from drawing (DontRender)
  and writes the letters in its Update, which on a change only parses the tags: the letters came a frame later and the
  box showed empty for that frame (JIT preview). Clover360.Fixes wraps TextAnimator.Update (KeepOriginal): after a
  change is synced it runs once more, the mesh written the same frame (U360_TEXT_SAMEFRAME=0 off). U360_DEBUG_INSPECT=
  frame[:Id,...] shows a charm every 12 frames. host_native_lhs in the room with the inspector: the UI list 19%
  (CamXform.Viewport per vertex: Matrix4x4 * Vector4 copying the matrix), TextAnimator 9%; RenderList.ProjectAll does
  the same operations with the matrices in locals (LISTCHECK: 921,004 vertices, 0 differ; U360_LIST_INLINE=0 off).
- xSDK audit (bd232c6's map, work/rp15/clover360_bd232c6.map, work/rp15/map_audit.txt): .text 86 MB; 327,561 far
  branches through ld's stubs (304,495 from the -Os cold files, 21,341 from the -O2 hot ones); the hot 6 MB lay over
  0x822904a8-0x876cd9a0 among the cold files. Top stub targets: ThrowNullReferenceException 57k, RhpNewFast 29k,
  RhpCheckedAssignRef 23k, RhpAssignRef 22k, Icall.Missing 11k, RhpResolveInterfaceDispatch 6k. Fix (isaac360's):
  console/xsdk/CMakeLists.txt writes clover360.ld from xsdk.ld with main.cpp, the runtime and glue, the player's
  non-cold files, vulkan4xenon and the C libraries ahead of *(.text .text.*) (U360_HOT_FIRST=OFF: the plain order).
  Library helpers: no libgcc 64-bit divide linked (divd inline); counted on host_native_lhs (w2c2_base.h under
  U360_LHS_SIM, a [host] line every 300 frames): newlib floorf/ceilf/truncf/nearbyintf ~115-160 a slot frame, ~3,000
  a load frame; double rounding ~1; not replaced (~15 us a frame). Float loads/stores: lwbrx+stw+lfs per float (a
  load-hit-store each, inherent to w2c2 on big endian: MulAffine 300 instructions, 24 such loads, 12 stores).
  Imports: the only trapping stubs are WASI HTTP and its streams (System.Net.Http; no game path reaches it).
  Applied too: a vectored fault handler (isaac360's, reports to default.log) and build.sh keeps each build's map
  (work/console/xsdk/default.map, work/maps/<commit>-default.map). Left for later: guest memory in 64 KB pages
  (isaac360: 2-7% less CPU; the GC gives back in 64 KB units already, but commits late in a run with ~27 MB free are a
  risk to test first); hot float loops (Culled, MulAffine, ClipData.Sample) into host C.

## Sixteenth console run (rp16, 2026-12-04; log and shots in work/rp16)

User: a large flickering shadow on the slot table and a flickering sign by the magazines as the view moves (two shots
each); charms' slide-in back; the TOTAL overlay drawn the first time only (later just the orange box); FPS better,
"let's improve it more"; pauses better; store charm descriptions still drawn roughly; on a lost run the trapdoor never
opens while the camera falls through; add the other mod features; 360convert as a .cmd like isaac360's.
- Console log: game-scene windows 38.5 ms/frame on average (worst 77.8); late slot play 25-31 ms (update 8.2,
  submit 10.5-15.7, animators 1.6).
- Flicker: rp15's PS1Shader depth offset pulled toward the eye; Unity's Offset pushes away. u360_mesh.vert, vertex3d
  and gpu_vs_ref now move the vertex away from the eye by the same amount: soft shadows and decals (Standard, no offset)
  over PS1 surfaces stay on top as the view moves. The desk polaroid under the shelf's shadow (rp15's reason for the
  pull) is the open check.
- TOTAL: the off-screen TextAnimator pause (PlayerLoop) judged a world text whose mesh was empty: the slot clears the
  TOTAL text when it hides, its animator writes the letters (TMP doesn't draw under it), so the second TOTAL stayed
  paused with no letters. A text with nothing on its mesh is no longer paused.
- Store descriptions: the inspector sets its texts in its own Update, after the TextAnimators' Updates: the text came a
  frame after the box. PlayerLoop.AfterUpdate (after Update, coroutines and the custom Update systems, before the
  animators) runs GameFixes.TextAnimatorLatePass: the TextAnimators that ran this frame and whose text changed since
  are updated again, the letters written the same frame.
- Trapdoor: no port bug found. The controller "Grata Animator" starts in trema (one shake at room load);
  DeathPhaseBehaviour.startFalling sets the camera's Falling position and the Open trigger together; the camera falls
  with gravity 24 x transitionSpeed from y 6. The halves (Grata1/Grata2) swing only ~0.42 s after "open", ~0.1 s before
  the camera passes the floor at transition speed 1 (the user's save; work/rp16/save_ts1 is the test save with 1): on the
  console's 57-68 ms death frames that is 1-2 frames. The port plays the game's own clip and controller (speed 1, no
  blend or offset). Frame rate is the lever. U360_TRACE_SKIN=name part: each frame a skinned draw is posed, whether its
  bones moved, the bones' translations.
- Mods (Clover360.Fixes/ModFeatures.cs, ModSettings.cs): all of Cloverclocked and AutoSpin's red-button choice, each
  switchable: Settings > Gameplay (a page the port adds: Red Button Pause/Keep/Press, Interest, Memory Packs, Safe
  Deposit (Y on the ATM's deposit button), Spin Speed, Pattern Speed, 666 slowdown, Pattern Pauses, Coin Plate, No More
  Spins, Debt Clear, Interest and Tickets, Transition Speeds X8/X16 in Settings > Others), clover360_mods.ini beside the
  save. The patcher's [IlEdit(type, method, pattern, At, Kind, After)] edits single IL spots (coroutines: their
  MoveNext; the build fails when a pattern is gone). Cloverclocked's pattern-pause skip flips "timer > 0" to "<= 0": the
  applause wait's timer is (1 - 1) / 2 = 0 in this build, so it would wait for ever after a jackpot of more than 15
  patterns; ours skips the wait (PauseGoesOn). PC checks (JIT, work/rp16/bet_*): spins 121-130 frames -> 65-70, a
  winning spin with TOTAL 465 -> 120 (same coins); the round end with all on: no "no more spins" screen, the interest
  and tickets scene 228 frames -> 7, the interest collected by itself (coins 40 -> 42), tickets +1 as in the original;
  the picture after it right. Not exercised on PC: the red button press, safe deposit, memory packs, debt clear skip.
- PC recipe for a real round: U360_DEBUG_GAMBLE=1800 U360_DEBUG_GAMBLE_MENU=1 and A at 1860 (work/rp16/bet2.txt): the
  debug spins now use the lever's own path (FCall_SlotSpinTry, a spin used up). Gambling before the intro's
  preparation phase (1302 on save_ts1) leaves the intro step pending, and the round end finishes it instead of the
  interest scene. U360_TRACE_PHASE=1 prints PHASE (with coins, deposit, interest, tickets), SLOT (state changes, the
  active diegetic menu) and TICKETS (the interest and tickets scene's steps, the camera) lines.
- Menu input scripts: the first Down after the pause menu opens is ignored (add a throwaway press); in submenus every
  press counts (work/rp16/menu3.txt reaches Settings > Gameplay).
- Views (host_native_lhs late run, work/rp16/prof_late.txt: Scene3D.Build 24.4% of the game thread, Gather self 5.1%):
  sprites keep a cull per view slot like meshes (SpriteCull: world version, sprite, flips, view stamp; the centre
  once); canvas renderers keep their uv and clip caches as fields (no ConditionalWeakTable lookups) and their inherited
  alpha once a frame (InheritedAlphaThisFrame); WalkCanvas and ActiveList.Of use indexed loops; root bones through
  Objects.Of (no Unity null compare). PC A/B: U360_GATHER_FAST=0 against default, 5 preview frames byte-identical.
  host_native_lhs, the same late run sampled again (work/rp16/prof_late2.txt): slot-play windows 1801-3900 went from
  3.7-5.6 ms/frame (mean 4.4) to 3.1-3.4 (mean 3.2), submit 1.5-2.2 -> 1.2 ms; Scene3D.Build 24.4% -> 21.3% of
  fewer samples (2,936 -> 1,980 in the same 20 s). Next candidates: Gather's fast path (CullSlots' eight arrays per
  renderer into one struct array), Animators 7-9%, TextAnimator ~5%, PowerupScript.UpdateAllVisibles ~4%, the
  EventSystem's mouse raycast ~3%, UI.WillRender ~4%.
- 360convert: shipped as a folder with 360convert.cmd (isaac360's way; its PyInstaller exe was flagged):
  tools/convert360/build_360convert.py (py -3.13) lays out python.org's signed embeddable Python, the PyPI packages,
  app\ and ffmpeg\ into work/convert360/release/360convert and 360convert.zip (68.8 MB); the build ends with a probe of
  the folder's Python (paths, imports, FMOD, ffmpeg, a worker process). Checked: 360convert.cmd --no-pause CloverPit.exe
  from a copy of the folder converted the game in 56 s; its GameData equals work/stage_pc's byte for byte but
  AUDIO0.PAK (same size, the Ogg serials). build_exe.py is gone.
- Staged to E:\Apps\clover360 (default.xex c345a4ac, PLAYER.DAT 155d822a); env.txt keeps the TOTAL traces
  (U360_TRACE_DRAW / U360_TRACE_CANVAS3D "Total Coins") until the console shows the second TOTAL.

## Seventeenth console run (rp17, 2026-12-04; log in work/rp17/clover360.txt)

User: mods off by default but the auto mode (each player turns on what they want); every mod tried works (fast spin,
safe deposit, interest, the red button press); TOTAL right after several patterns; the trapdoor opened; flicker gone;
in the store, going between two charms shows the last charm's icons briefly before the new description; jackpots and
long scoring lower FPS a lot, most with the fast spin: FPS in slot play with many charms is the main goal now.
- Console log (03GameScene): 25.4 fps, p50 39 ms; game 39.3 ms/frame (update 10.9, animators 3.7, submit 16.5, list
  1.6, ui 1.7, audio 1.5, physics 1.3); GPU 9.5 ms/frame; GC paused 16 s over 1134 s; DRAW3D views 10.5-12.6 ms/frame.
- Mods: ModSettings' Cloverclocked switches all start off (README says so); the player's clover360_mods.ini keeps what
  was chosen. Twitch: TwitchMaster.IsTwitchSupported is false (the game's own answer for Linux and the Steam Deck): no
  Twitch SDK on the console; the room's poll object asked for the login state every frame (a task, a callback and a
  caught exception each time, 3 MB a jackpot run's half minute), and Settings' Twitch Mode could never log in.
- Store descriptions (old icons): TMP's sub-meshes (the icon sprites) lost their OnDisable. The engine sent OnEnable
  and OnDisable on separate rules, so a behaviour disabled under an inactive parent could be re-enabled without the
  pair. NBehaviour.Live (Unity's "added to the manager") pairs them: Activate sends OnEnable only when not Live,
  Behaviours.Deactivate sends OnDisable only when Live (Graphic.OnDisable clears the canvas renderer; TMP's OnDisable
  disables its sub-meshes). U360_TRACE_LIVE=1 logs every place where the old rule and the pairing differ. The text
  then came a frame late on reopening (an animator enabled during Update gets its first Update the next frame):
  Behaviours.BecameLive adds TextAnimators enabled this frame to GameFixes' late pass (U360_TEXT_ENABLEDPASS=0 turns
  that off). PC (JIT, U360_DEBUG_INSPECT=1500 U360_DEBUG_INSPECT_GAP=2, work/rp16/room.txt): work/rp17/insp4_sheet.png
  right; U360_DEBUG_INSPECT_SUBS=1 logs each sub-mesh's state around a close and an open.
- FPS. From host_native_lhs samples of a jackpot run (work/rp17/prof_luck1, prof_spin1) and dotnet-trace allocation
  stacks (work/rp17/alloc1-3; the sizes below are per jackpot run's half minute):
  - Animator activation (each reel symbol at every spin): Rebind walks below the animator once for all its bindings
    (PathTarget continues the walk, CRC32 from a table carried along the path, no joined strings), and the Targets of
    the bind before last are reused for the same keys (4 MB a half minute).
  - Parked Vorbis decoders (u360_ogg.c): a streamed clip's decoder is parked at its close (8, own bytes up to 2 MB)
    and taken back, at its start, at the clip's next open: the slot's and charms' longer sounds set stb_vorbis up at
    each play. The "[host] ... audio memory" line counts them.
  - Allocations: Object.GetName through the engine's name (EngineBodyReplacements: the out-string binding copied it
    each ask, 11 MB), Rewired's axis names interned (Bind.Str), Particles.AnyAlive without a closure (6 MB), UI
    SetParent snapshots pooled, FitRoot's closure only on a change, mesh collider arrays kept, EnsureWorld scratch.
  - ActiveInHierarchy is cached per object and invalidated down the subtree (ActiveSelf, parent changes);
    U360_VERIFY_ACTIVE=1 compares each answer with a walk (0 mismatches on the jackpot run).
  - GameplayData._EnsurePowerupDataArray skips when the array is the same object and length (its entries are written
    only by that pass).
  - Roll-tolerant culling (Scene3D): CameraGame's shake only rolls the camera (SetLocalZAngle, mostly 1-2 degrees) and
    every roll re-culled every mesh. A view culls against a wider, upright frustum (CullVP: the view's half-extents
    grown to hold a roll of 3 degrees, 3% more) and culls again only when the view moves past it (CullHolds: same eye,
    forward and depth range, the rolled view inside) or a new reference is due; the MVPs still use the exact VP.
    Drawn sets are a superset of the exact cull (the GPU clips the rest). U360_ROLL_CULL=0 turns it off. JIT jackpot
    run: Camera Game's moved-frame mesh cost 4.2 -> ~1.1 ms; 1-4 re-culls per 300 frames.
  - JIT jackpot run (U360_SAVE_BASE=work/rp16/save_ts1 U360_DEBUG_EQUIP=1100:all U360_DEBUG_GAMBLE=1800
    U360_DEBUG_GAMBLE_EVERY=0 U360_DEBUG_LUCK=15, work/rp17/luck.txt): previews identical to the reference with the
    enabled-text pass off (it moves the RNG by a frame, as expected). U360_TRACE_BUILD=1 (per-camera BUILD3D moved/still
    costs and cull paths) changes the run itself: compare runs with it on both sides or neither.
  - Tree activation (Lifecycle.Collect, DeactivateTree): each object's components and children were copied into new
    arrays, and each activation made a new behaviour list (each reel symbol spawned at every spin, outlines turned on
    and off): pooled lists now (pools, since OnEnable/OnDisable nest other activations). JIT jackpot and store
    previews identical to the references after it.
- host_native_lhs, the jackpot run (work/rp17/run_lhs.sh, SAVE=work/rp16/save_ts1 INPUT=/luck.txt, the env above with
  U360_PROFILE=1 U360_HITCH_MS=9): base2 (10 ms/frame, before) was taken with the machine busy (every phase ~3x, the
  unchanged ones too): not comparable; after1 runs the same at ~3 ms/frame. Same-binary A/B with U360_DEBUG_LUCK=15
  (luck_on, luck_off, luck_on2): 6.6 / 6.8 / 6.6 ms/frame, views 1.9 / 2.0 / 1.9: the roll cull is a small gain on
  the PC (the console's views cost 10x more). Parked decoders: 116 of 252 opens took a parked one.
- Still open: the spin start. The lever's charms' trigger animations run first (~90 frames), then _SpinCoroutine's
  _SymbolsSpawn (Pool.GetEx; Instantiate when the pool runs short) in one frame: 14-35 ms and 0.5-2.2 MB on
  host_native_lhs (prof_spinend2: ~5 ms of it the spawn itself). The session's first spin: 230-260 ms, 14 MB (the
  pools filled). JIT slow-call lines: U360_PROFILE=1 U360_PROFILE_EVERY=1 U360_SLOW_MS=1 (the console build has no
  per-script timing; TOP lines stay empty there).
- The all-charms test (U360_DEBUG_EQUIP=1100:all) runs out of the 32 decoder handles at the jackpot ("audio: no
  decoder free", ScoredWithJackpot, JackpotBell and Jackpot not played; before the parking too). Not in the console
  logs (rp15-rp17).
- host_native (the new C) on the jackpot run: clean exit, the same 3 exceptions as before.
- Staged to E:\Apps\clover360 (default.xex 242e61d9, PLAYER.DAT a05f674a); env.txt (rp16's TOTAL traces) removed.
  The USB's save\clover360_mods.ini keeps the user's earlier choices (written with the old defaults on); a deleted
  ini comes back with the new defaults.
- Open checks for the next console run: the store's charm switching (no old icons, text with its box); FPS in
  jackpots and long scoring, with and without the fast spin; the spin-start hitch; the mods' defaults off on a fresh
  ini.

## Eighteenth console run (rp18, 2026-12-09; log, shots and the save in work/rp18)

User: no old icons when moving between two store charms now, but a slight loading pause for any description with
pattern icons; a memory leak on the console: over time assets disappear, the slot machine itself among them; FPS
still low in jackpots.
- Console log (four runs of the room, 2,182 s): 474 "no memory for a texture" lines from the fourth run on (the
  textures drawn without their images: the slot machine), free memory at the 24 MB floor. Player 192 -> 209 MB, host
  heap 24 -> 51 MB (47 in use), textures squeezed 66 -> 34 MB. Slot play ~40 ms frames: update 11-12, views
  (Scene3D.Build) 11-12, animators 3.5-4, the rest of the 3D draw 4-8 ms.
- Leak 1, the engine's: a destroyed object's NTransform kept its parent and children, so one reference kept to any
  destroyed object held its whole scene. CloverFixes.RoomLines' HashSet of the room's lines held every destroyed line:
  each run of the room kept the last one's ~2,800 objects (4 MB on the JIT heap; gcroot from a dotnet-dump of the
  third death). The set is a ConditionalWeakTable now, and Lifecycle.DestroyNow cuts a destroyed tree's links once all
  of it got its OnDestroy (Sever: destroyed nodes only; an object put under a dying one during the destroy is left).
  U360_SEVER=0 turns the cut off (PC A/B).
- Leak 2, the meshes': MeshData ids are never given again, and nothing let the host's copies (u360_draw3d.inc's
  meshes3d: positions, normals, uvs, colours, indices, bones) or ConsoleHost3D's upload records go. ConsoleHost3D keeps
  every hosted mesh weakly (mesh_data's and mesh_skin's posed slots); after each collection (GC.CollectionCount(0)
  moved; a scene load collects fully) the dead ones go through the new mesh_drop import (render wait + the GPU lock,
  for the replay thread's kept loading frames; a dead source's poses go with it). The CONSOLE line counts "meshes
  hosted (N let go)", the host's report "meshes N, KB, let go" (main.cpp's frame line, host_native's [host] line).
- Leak 3, destroyed meshes' data: MeshData hangs off the managed Mesh in a ConditionalWeakTable, so a destroyed Mesh
  the game still references (TextMesh Pro destroys its mesh with its text; CharmUiRenderer's static pools keep the
  destroyed renderers, as in Unity, where only the managed shell stays) kept its vertices. Objects.Release of a Mesh
  forgets its data (MeshData.Forget; U360_MESH_FORGET=0 off). JIT: live mesh data across four deaths 795, 874, 955,
  1,036 before; 779, 777, 777, 777 after. NGameObjects at deaths 1-4 (dotnet-gcdump): 17,186 / 17,213 / 17,161 /
  17,162 (were +2,800 a run). What still grows (~0.6 MB a run) is the game's own pooled texts' managed state, which
  Unity keeps too.
- PC checks: U360_DEBUG_DIE=frame U360_DEBUG_DIE_EVERY=frames (repeated deaths; each DIE line counts meshes made and,
  with U360_TRACE_MESHDATA=1, those alive after a full collection; =2 lists the run-before-last's survivors by where
  they were made); U360_DEBUG_DIE_PAUSE=seconds holds after each death for a heap dump (work/rp18/dumps.sh,
  dump1.sh; tools: dotnet-gcdump, dotnet-dump gcroot).
- Store pause: the pattern icons (Pt1, Pt3H, ...) are on prompts_sheet_game_new (640x640, with the coins and skulls),
  a fallback of TMP_Settings' default sprite asset. Its sheet is read with the scene's fonts and kept
  (RenderList.SpriteSheets; ConsoleHost.GameIconSprites picks the sprite assets holding a sprite the game's Strings
  constants name: game_new only, not the other platforms' prompt sheets, ~6 MB). U360_DEBUG_INSPECT_LIST=1 lists the
  charms whose descriptions hold pattern icons (YellowStar, Rorschach, Baphomet, CrystalSphere, PuppetFortuneTeller,
  AngelHand, EyeOfGod, PlatinumDisc) and the sheets kept. On the JIT the open itself costs ~0.5-3 ms (Rorschach's
  426 characters the most).
- FPS: Input.mousePresent false on the console at last (the Unity 6 icall answered true: UGUI's StandaloneInputModule
  raycast every canvas each frame, 2.5% of a jackpot frame); NTransform.Rotation kept with the world matrix (each ask
  multiplied up the parent chain; the charms' SetYAngle reads eulerAngles three times a frame; U360_ROT_CACHE=0 off).
- FPS, more (host_native_lhs jackpot profile, prof_luck2: views 28%, animators 13%, the charms' UpdateAllVisibles 6%
  (the game's own MaterialRefresh), TextAnimator 4%, host posing 4%): Scene3D's CullSlots keep each view slot's fields
  side by side inside the object ([InlineArray(8)] of CullSlot): Gather's "culled again" check read five arrays per
  renderer per camera (~1,650 checks a jackpot frame, ~2 MB of lines against Xenon's 1 MB L2). NAnimator.Apply's,
  SeenThisFrame/SeenLastFrame's and NCanvasRenderer.AlphaFrom's List foreach loops indexed (enumerator steps 0.8%).
- host_native (four deaths, U360_DEBUG_DIE=1500 U360_DEBUG_DIE_EVERY=1500): managed heap 111/109/109/120/106 MB;
  host meshes held 212, 262, 284, 285 at the deaths (107 let go by the fourth), exit 0 (work/rp18/hn_die1.log).
- JIT references: rp17's jit_luck6 predates rp17's last changes (the committed code differs from it the same way);
  new baselines from e6ad13f: work/rp18/base_luck, base_insp; work/rp18/jitcheck.sh compares (identical after).

## Nineteenth console run (rp19, 2026-12-10; log in work/rp19/clover360.txt)

User: still a memory leak, assets missing after playing long enough.
- Console log (five runs of the room, 77,688 frames): the managed heap back to ~107 MB at each reload and the host's
  meshes let go (2,689): rp18's leaks stayed fixed. But free memory sat at the 24 MB floor from the first run, 2,424
  texture evictions, and 390 "no memory for a texture" refusals ("drawn without it for now"), all in the last run
  (frames 72,000-74,400) as the heap peaked at 142-150 MB and the player's memory grew 192 -> 225 MB.
- Cause: the large object heap. GCFULL lines: gen2 let go ~6 MB a full collection, the large object heap ~24 MB
  (49.6 -> 25.2). Each of the 143 saves (Data.SaveGame -> JsonUtility.ToJson -> PlatformDataMaster.EncryptCustom)
  makes the ~157,000-character JSON, the cipher's StringBuilder of it and its result: ~1 MB of large objects that
  only a full collection (rare, ~1 s on the console) lets go. Gen2's own growth in a run (55 -> 87 MB live) is the
  game's state as charms are bought (JIT dumps within one run with every charm: 165/170/170 MB at frames
  4000/12000/20000, the game's pools filling).
- Fix: DOTNET_GCLOHThreshold=100000 (1 MB) in u360_prepare's environment: those strings live and die in gen0.
  U360_DEBUG_SAVE_EVERY=120 (90 saves): JIT heap at the end 109 MB (106 live) against 161 (105); host_native linear
  memory 176 MB against 225 (the console's figure), held 146 against 183, heap peak 113 against 142, GC pause 844
  against 937 ms, scene builds no slower; four deaths with saves: linear memory 177 MB throughout, exit 0.
  The quiet/verbose U360_PROFILE override indexes env from its end now (was list[8]).
- Debug: U360_DEBUG_SAVE_EVERY=frames (saves from frame 1500), U360_DEBUG_PAUSE_AT=frame,frame (a full collection
  and a PAUSE line, held U360_DEBUG_DIE_PAUSE seconds: work/rp19/dumps.sh takes gcdumps there); allocprof ALLOC_LARGE=1
  (work/rp17/allocprof) samples the large object heap only. host_native's U360_GUEST_ENV replaces u360_prepare's
  environment: add DOTNET_GCLOHThreshold=100000 to it (work/rp19/run_hn.sh runs).

## rp23 (2026-12-12): 360convert checked against the rp22 build

User: the rp22 build is in good shape; make sure 360convert.cmd is up to date.
- The release folder's app\ files equal tools/ (360convert.py with the CODE.PAK closing text). A copy of
  work/convert360/release/360convert ran hidden (360convert.cmd --no-pause CloverPit.exe, build 22785177) in 53 s;
  its clover360 tree equals E:\Apps\clover360's GameData byte for byte but AUDIO0.PAK (same size, the Ogg
  serials), as at rp15. Only the build's files (default.xex, PLAYER.DAT, CODE.PAK) and the game's own
  save\clover360_mods.ini (written from Settings; defaults when missing) are not its. No rebuild needed.

## rp22 (2026-12-12): restock pauses, the chastity belt, code paging (no console run yet)

User (after rp21's build): store moves and round ends fine now; cut the pause at every store restock (the refresh box
and restocks after a purchase); the Chastity Belt showed +0 after two skipped calls; then: look into code paging
(done in Cuphead360 and cult360) and decide whether it fits.
- Restock pause, cause: every restock and purchase saves (StoreCapsuleScript.RestockSave, Data.SaveGame), and on the
  console a 156 KB save takes 430-750 ms on the USB drive (rp20/rp21 "save: ... written off the frame" lines). The
  next frame draws the new charms and reads their objects (host_native U360_TRACE_READS: 3-4 small Texture2D / Mesh /
  AnimatorController reads), which waited behind the whole write: rp21c's 770-850 ms "submit" frames right after the
  store saves (4125, 4402, 7411, 14781, 14885, 17176), none after round-end saves. The PC never shows it (the draw of a
  restock is under 10 ms there).
- Fix (console/xsdk/main.cpp): the save writer gives way to reads. Every read passes __wrap_srt_plat_read (the game
  thread, the texture loader, the clip reader): a count of reads under way and the last one's end. The writer starts
  1 s after the hand-over and after 100 ms of drive quiet, writes 16 KB pieces with 30 ms of quiet before each, and
  after 5 s of giving way writes regardless. The first four saves' lines now split open / writes / close and the
  time given way (whether the open, the writes or the close's flush holds the drive is not known yet).
- U360_SLOW_DRAW_MS (default 100): a SLOWDRAW line for a slow draw-list frame: its DRAW3D parts, meshes and weights
  handed to the host, new textures, drive block/object reads, allocation. U360_DEBUG_RESTOCK=f,f: a reroll-style
  restock (with its save) at those frames.
- Chastity Belt: authentic. The game counts phoneEasyCounter_SkippedCalls_Evil in PhoneScript.ResetForDeadline (the
  deadline's end), only when that deadline's call was red (category evil, set when the phone is picked up and the
  call defined: special calls at the 666 debt steps or a booked one) and no ability was picked. A call never picked up
  counts as a normal skip. The text's [CAST_B_N] is filled for the inspected charm. U360_DEBUG_PHONE_SKIP=f,f runs a
  skipped red call's deadline end: JIT and host_native both "(Now +1)", "(Now +2)" and the bonus in the patterns
  multiplier. The user's save backups had no red call yet (special calls 0).
- HeapTrim compacts only above 20 MB of gaps (was 12): the first trim after a load compacted (1.44 s on rp21c) because
  a load's own compacting collection leaves ~15 MB. reg22: three trims, all swept (46-71 ms).
- Code paging (from Cuphead360's port of cult360's): a good fit. clover360's XEX held 85 MB of translated code, 6.2 MB
  of which ran in coverage, and console memory is the tight resource (27 MB free with textures evicted in rp21c).
  tools/paging.py, tools/coverage.py, console/xsdk/paging.c, paging_entry.S, page_pack.py; hooks in build_managed.py
  (RAN_LIST, --no-paged), build_console.py (--coverage, paged sources, link response file), host_native.c
  (U360_COVERAGE), CMakeLists.txt (8 MB region), build.sh (CODE.PAK, work/maps/paged_<build>.txt.gz), main.cpp
  (u360_paging_init before u360_start, CODEPAGE line per group's first load, "code pages:" line with each report),
  stage_console.py (copies CODE.PAK, never sweeps it), 360convert's closing text, docs/BUILDING.md.
- Coverage: work/rp22/cov_all.sh (host_native_cov, console env): a fresh save (title, new game), all charms + luck
  jackpots, the store (restocks, inspection, phone, deposits, stats, a death), the user's mod settings with auto
  mode, deaths and new runs, three random-press inputs (work/stage_pc/monkey1-3.txt) and one from a fresh save.
  10,889 of 255,952 functions ran (only 29 more after frame 7,200). paging: 169,210 functions paged (~72.7 MB) in 1,581
  groups, 162,581 stubs; resident ~12.4 MB. XEX 92.6 -> 19.8 MB (.text 16.1 MB + .jit 8 MB); CODE.PAK 74.4 MB.
  page_pack verify (work/rp22/verify_pak.sh in CTR360-XSDK): 300 of 1,581 groups, 0 differences.
  work/managed/ran_functions.txt is not in the repo: a user's own build without it pages nothing (as Cuphead360).
  After a console run: python tools/coverage.py --console-log <clover360.txt> (its CODEPAGE groups stay resident next
  build), then remake the list after big managed changes.
- Perf pass: reg22 (reg21's run) ran ~1.8x slower in every window, the first 1,800 frames included, while the user had
  GTA5 running: not comparable; the PC build links every function as before.
- Staged on E:\Apps\clover360: default.xex 139b012b2da91abd346b22f4923522f7, GameData\PLAYER.DAT
  d15cdce3def02106a641e45839543bc5, GameData\CODE.PAK bfd3cad4a90cf7153db68d08dad9726e (all three one build).

## rp21 (2026-12-11): a cheaper round's end trim, jackpot frame costs (no console run yet)

User: make the round-end memory clean-up cheaper; work on jackpot FPS more.
- Trim cost: a full collection's pause is set by the live heap (~1.03M objects with the console's tree budget, mostly
  the game's ~28K live GameObjects and their components/lists; JIT gcdump with U360_TREE_BUDGET_MB). Not a leak: the
  live object growth over a jackpot run is the game's Panik.Pool warming up (Effect Coins Jackpot 45, Slot Stars 75,
  symbols moving between columns and pool; level from ~frame 9000; U360_OBJECT_PATHS=frames:name|name lists live
  objects of those names by parent path). Saves don't feed gen2 (45 extra saves: same gen2).
- Why it compacted: DOTNET_GCLOHCompact=1 (console env, from Cuphead360) compacts the large object heap in every full
  collection, and that made every full one compact the small heap too; GC.Collect(..., compacting: false) still
  compacted. With it 0, a trim sweeps: host_native jackpot run trimmed every 1,500 frames, sweeps 49-63 ms against
  98-106 compacted; committed 118 MB against 113, level from frame 6,000; gaps 7-10 MB. Expect the console's 1.37-1.44 s
  to roughly halve. A higher trim threshold is not safe: the player holds 192 MB from the first rounds and only 36-41 MB
  stay free (floor 24); the next 16 MB step would come out of the textures.
- Now: console env DOTNET_GCLOHCompact=0 (u360_imports.c). Loads' and unloads' collections (SceneIcalls, Unload, the
  tree drop) go through Platform.FullCollect (CompactOnce + compacting): as before. HeapTrim sweeps unless the last
  full collection left > 12 MB of gaps, then compacts (U360_TRIM_COMPACT=1 always, 0 never asks); the HEAP line says
  compacted/swept. U360_DEBUG_TRIM_AT=f,f: a trim at those frames. reg21 (host_native, console env, saves every 300,
  trims at 2000/4000/6000): compacted 79/102 ms after 14-15 MB gaps, swept 59 ms; 21 saves, exit 0.
- run_hn.sh's U360_GUEST_ENV puts its defaults first and the first entry wins: appended overrides do nothing.
  work/rp21/run_env.sh TAG FRAMES "whole env" gives the whole list.
- Jackpot, console rp20 windows (~45 ms/frame): update 11, views 12 (of submit 19-20), animators 4.3, audio 2.4-3.7,
  ui 2, skinned poses 2-3. host_native_lhs profile (prof_luck3): Scene3D.Build 29% (Gather 20), NAnimator 10%,
  engine wrappers 16% (Renderer.GetSharedMaterial 2.7: every charm's MaterialRefresh; Component.gameObject 2.4: every
  SymbolScript.Update), audio 2.9 (mix_one 1.8).
- Views: Scene3D gathers renderer by renderer for all cameras (GatherByRenderer; curSlot replaces views.Count & 7 in
  the gather functions): the ~1,000 live renderers and their objects/transforms/cull caches were read three times a
  frame (Game, Powerup Trigger Anim, Screen cameras), each pass missing the cache again on the console. Each view gets
  its renderers in the same order: JIT previews identical (jitcheck), PC timing equal (big caches); the console's
  DRAW3D views figure is the check. U360_GATHER_BY_VIEW=1: the old order (U360_TRACE_BUILD's per-camera parts only
  there).
- Engine body replacements (patcher): Component.get_gameObject, Component.get_transform, Renderer.GetSharedMaterial
  call Platform (the record's object; was Objects.Ret's GCHandle, then Unmarshal's GCHandle.Target and a cast). Same
  answers and the same NullReferenceException for a destroyed object.
- Mixer: mix_one converts the source frames a stretch of the block reads to floats once (two/four short->float
  conversions per output sample before, a load-hit-store each on Xenon), falling back to the loop where it could wrap
  or end. host_native --audio-out over 2,700 jackpot frames: bit-identical WAV.
- Not done: charms' glow/material per frame (inflated by the all-charms test), animators, posing (already skip unmoved
  bones).
- Staged to E:\Apps\clover360: default.xex MD5 fe42ab26de43e7e6e442f5656a933ed8, GameData/PLAYER.DAT
  0a0256c591befdbe98ea47f29aefe859.

## Twentieth console run (rp20, 2026-12-11; log in work/rp20/clover360.txt)

User: played a long while to check the leak; is the pause at each round's end the save; still brief pauses moving
between store items; jackpot FPS still low in the effects; "quite playable"; add a reasonable dead zone to the sticks.
- Leak: gone. 72,995 frames, five GameScene loads, exit 0. Player memory 192 MB all session (rp19: 225 at the end),
  free 23-29 MB, host heap <= 45 MB, 3 refused textures (one 512x512 at frame 66,940; rp19: 390). Texture churn high
  late in the session (3,188 uploads, 3,033 evictions, most after frame 58,000) but nothing went missing.
- Round end: the save is a one-frame hitch, ~75-160 ms (JSON 6 ms, a gen1 collection 20-30 ms from its ~1.5 MB, the
  rest of the frame). The long one is CloverFixes.HeapTrim: a compacting full collection at a round's end once the heap
  grew 24 MB since the last full one, 1.37-1.44 s, 4 of the 11 round ends (129-133 -> 103-112 MB). Kept: it is what
  holds the heap down now; a non-compacting trim (cheaper?) not measured yet.
- Store pauses: a store box's hover frame 55-130 ms on the console (update 50-110). Reproduced on host_native_lhs with
  a right-stick sweep (work/stage_pc/storesweep.txt: RX 0.6 from frame 1520 passes Store Box 0 and 1 every ~137
  frames): box 0 (a pattern-icon charm) 9-14 ms update vs 2 normal. U360_HITCH_TOP (new: the frame's scripts on HITCH
  lines; on the JIT player a HITCHTOP line for frames whose scripts pass the given ms) named InspectorScript (12 ms).
  Not file reads (store windows read ~3 objects). The description's text was laid out four times in the frame:
  InspectorScript.Open's ForceMeshUpdate, then TextAnimator._SyncText's ForceMeshUpdate and GetTextInfo (which leaves
  the text marked changed and its render mode Render, so the animator's next Update made it a fourth time).
  Fix (GameFixes, IL edits): Open's ForceMeshUpdates note the text they made (freshText, this frame); _SyncText's
  ForceMeshUpdate and GetTextInfo use that mesh when it was made this frame from the same text with nothing marked
  changed and DontRender (U360_TEXT_REUSE=0: the game's way). Every TextAnimator text change also loses the
  GetTextInfo layout and the fourth one. host_native sweep A/B: box 0 hover update 7.2 -> 4.0 ms (normal ~1.2),
  box 1 3.0 -> 2.1. JIT previews identical (jitcheck: jackpot and store references; pattern-icon charms
  Rorschach/Baphomet/YellowStar/PuppetFortuneTeller with reuse off vs on). The rest of a hover: Open's own layout of
  the title and description, the prompt guide.
- Dead zone: ConsoleHost.Stick(x, y) now radial: nothing within 0.28 of the centre (U360_STICK_DEAD=percent), then
  rescaled from 0 at that edge to 1 at 0.95 of the travel, both sticks, console and PC XInput (LiveHost). Was XInput's
  per-axis 7849/8689 with no rescale (one axis let through while the other was pushed; a jump to a quarter at the edge).
- Debug: U360_DEBUG_LOOK takes several names split by '|' (U360_DEBUG_LOOK_EVERY frames each); it moves the camera
  but the game's aim raycast keeps the player's look, so store hovers need the stick script.
  U360_DEBUG_INSPECT_REPEAT=n (opens n more times a step, for profiles).
- Save profile (host_native_lhs, a save every 20 frames): ~3 ms a save there; JsonUtility 1.05%, SaveGameData 0.72%,
  the cipher 0.26%, Saving_Prepare 0.13% of samples.

## Next (after rp11)

1. Read rp11's DRAW3D and CONSOLE lines: where the console's ~20 ms submit goes, rays cached or not, texts paused.
1b. Performance, next: by those lines; candidates: Scene3D.Build's Gather (LocalToWorld copies, per-renderer draws kept
   while nothing changes), a broad phase for raycasts, GPU skinning, the EventSystem's mouse raycast; a locked 30 once
   frames are under 33 ms.
2. (Done in rp16: ModFeatures, Settings > Gameplay.) Cloverclocked, once play is in good shape (user: "All, each switchable"): speed options (double spin speed, exponential pattern speed, no 66/666
   slowdown, no pre-jackpot pauses), auto-collect interest, auto-flip memory cards, ATM "deposit what still buys max
   spins" (a pad button), auto red button, cutscene skips; experimental transition speeds 5-16 would need
   CloverPlusPlus's camera clamp. Settings: more menu lines need a page of their own (MainMenuScript's menuIndex) or
   clover360_mods.ini.
3. The slot's column dividers breaking around each row (PC preview; not the shadow sprites).
4. Linear-space blending (gamma render targets in xsdk/vulkan4xenon), or per-case looks if it stays gamma.
5. Frame (host_native slot play after rp08: PlayerLoop ~50% (behaviours 17%, animators 9%, UI.WillRender/TMP 7%),
   Scene3D.Build ~28% (Gather 11%, Live 5%), RenderList ~11% (canvas walk 9.7%), Draw3D 9.5%): TextAnimator's
   per-frame TMP updates, a render thread for the Vulkan record/submit/present.
6. Gaps: PSXEffects colour depth + dither, PPv2 ambient occlusion/bloom/chromatic aberration, particles, shadows.
