# Clover360 handoff (running state)

Goal set by the user (2026-11-18): stage a candidate playable console build to `E:\Apps\clover360`.
Plan and approach: [PLAN.md](PLAN.md). Data survey: [INVESTIGATION.md](INVESTIGATION.md).

## Pipeline (works on PC, JIT)

```
python tools/build_managed.py --stage patcher,publicize,gen,engine,redirect,jit
python -I tools/convert_objects.py --game game/CloverPit --out work/GameData
copy game/CloverPit/CloverPit_Data/RuntimeInitializeOnLoads.json work/GameData/   (done by hand so far)
dotnet work/managed/jit/Clover360.Player.dll run --frames 900 --report 150
```

- `gen` must rerun after adding/renaming engine methods (it emits stubs for everything not implemented).
- `redirect` now refuses engine methods whose parameter types don't match the Unity 6 extern (SIGNATURE MISMATCH).
- `Unity360.Patcher reach --in game/.../Managed --out work/reach.json --types work/scripts_used.txt`:
  the reachable engine surface (2,435 methods); `work/reach_stubs.txt` = their stub signatures.
- `uobjects --in managed/lib/public --out work/uobject_types.txt`: Unity object class names (adapter aid).

## Engine layout (managed/Unity360.Engine)

- `Impl/` compiled. `Port/` = Cuphead360's Unity 2017 engine as forked (reference, not compiled).
- `Impl/U6*.cs`: hand-written Unity 6 glue (Bind helpers, core objects/transforms, values, app/system,
  render/camera/material/RT/command buffers, scenes/async/json, player loop + RuntimeInitializeOnLoad).
- `Impl/Legacy/L_*.cs`: Cuphead360's old glue renamed `L_<name>` (compiles; 39 members pruned);
  `Impl/Legacy/Adapters.g.cs`: generated Unity 6 adapters onto them (`python -I work/u6_adapt.py adapt`,
  then `dedupe` when a hand-written U6 file defines the same name, `prune-adapters <errors>` after a
  failed build). Hand-written always wins.
- Unity 6 conventions: object args = m_CachedPtr (`Objects.At`), object results = GCHandle
  (`Objects.Ret`), strings `ManagedSpanWrapper` (`Bind.Str` / `Bind.OutStr`), arrays out
  `Bind.OutArray`. Value classes (AnimationCurve, Gradient, RectOffset, CommandBuffer) = slot tables.

## Status (2026-11-18)

- census: 60,722 methods compile on .NET 10; 4 failures (TextCore FontAsset type load: IMGUI/UIToolkit only;
  Crosstales COM file dialog).
- run: 00LoadingScene -> game's async init (UniTask through the PlayerLoop hooks, saves via JsonUtility)
  -> "Game initialization finished!" -> 01IntroScene. Stays in the intro (input not wired yet).
- Known exceptions: TwitchUiScript/TwitchMaster.Update NRE every frame; PPv2 ColorGrading field decode
  (byte 444: a Spline/curve parameter layout); CardsInspectorScript ReflectionTypeLoadException;
  Unity job reflection data (GPUResidentDrawer, harmless).
- Rendering: nothing drawn yet (no 3D render list, no console renderer).

## Next

1. Intro -> game scene (input: Rewired on the Unity input fallback; check IntroScript).
2. Fix the exceptions above; mesh/sprite/texture glue (Mesh SetArrayForChannel, Texture filter/wrap).
3. 3D render list (MeshRenderer/SkinnedMesh/Sprite/Particles/UI) + PC preview capture.
4. Console: wasm/w2c2/xSDK build, Vulkan renderer with PS1 shader, staging to E:\Apps\clover360.
