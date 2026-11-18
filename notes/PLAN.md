# Clover360: approach and plan (2026-11-18)

## Approach

Run CloverPit's own compiled code (Assembly-CSharp and everything it uses, including
Unity 6's own managed modules) as its original IL, and supply only what the native Unity
player does, as a C# engine. Compile the whole thing ahead of time for the console with
the pipeline the user's Spire360 and Cuphead360 ports already run on Xbox 360 hardware:

```
CloverPit_Data/Managed/*.dll
  -> Unity360.Patcher publicize / gen / redirect   (Cecil; every InternalCall/P/Invoke body calls the engine)
  -> Unity360.Engine (C#: object table, lifecycle, player loop, scenes, assets, render list, audio, ...)
  -> Clover360.Player host
       .NET JIT on Windows         the oracle: fast, debuggable
       NativeAOT-LLVM -> wasm32 -> w2c2 -> C -> xSDK GCC -> default.xex (vulkan4xenon renderer)
```

Why this and not the alternatives:
- **A PowerPC Mono runtime** would need Mono itself ported to xSDK (no JIT-friendly memory
  model proven there, big-endian Mono interpreter speed unknown) and the engine half in
  C/C++ anyway. Nothing of it is proven on hardware.
- **An IL-to-C++ translator of our own** is Unity's IL2CPP rebuilt: generics, exceptions, GC
  and the BCL are years of work. NativeAOT already does all of it, and its wasm output
  becomes portable C through w2c2: proven on the console by Spire360 (Slay the Spire 2)
  and Cuphead360 (Unity 2017 Mono, the same managed-player design).
- Unity's managed code (Vector3, Mathf, MonoBehaviour, UGUI, TextMesh Pro, PPv2's C#) runs
  unchanged, so its semantics are exact by construction; only the engine boundary is ours.

Reuse: forked from Cuphead360 (patcher, engine internals, player host, C runtime, xSDK
host, tools). The reusable Unity layer is kept apart from CloverPit-specific code:

| Path | Reusable? | What |
| --- | --- | --- |
| `managed/Unity360.Patcher` | yes | publicize, gen, redirect, reach (engine-surface survey) |
| `managed/Unity360.Engine` | yes | the Unity 6 player in C# (`Impl/`); `Port/` = Cuphead360's Unity 2017 engine kept as the source to port from, not compiled |
| `managed/Clover360.Player` | no | the host: boot config, bot, console host glue for CloverPit |
| `console/` | yes | u360 imports (WASI runtime glue), host_native PC build of the C, xSDK host + renderer, shaders |
| `tools/` | mostly | survey, build, convert, stage scripts |

Cult of the Lamb (also Unity Mono) would reuse Unity360.* and console/ with its own player.

## Key decisions

1. **Unity 6 binding layer**: engine icalls take `IntPtr self` = m_CachedPtr -> an 8-byte
   native block (slot, instance id) -> the engine record; Object results return a
   per-object GCHandle kept by the engine; strings via ManagedSpanWrapper. Implemented by
   hand per module in `Impl/`, porting Cuphead360's internals (`Port/`).
2. **Data**: no type trees, so built-in classes come from UnityPy's 6000.0 class database
   and script fields are decoded from raw bytes against the managed types (Cuphead360's
   FieldDecoder rules). `tools/convert_objects.py` -> CHOB files in `work/GameData`.
3. **Rendering**: an engine render list (cameras, meshes, skinned meshes, sprites,
   particles, lines, UI/TMP canvas meshes, render textures, post effects), drawn by a PC
   preview/host and by the console's Vulkan renderer. Shaders are rewritten in GLSL for
   xost: PS1Shader first (298 materials), then TMP SDF, UI/Sprites, unlit, particles, card
   and powerup shaders, then image effects (PS1 post, VHS, PPv2 bloom/grading, CRT).
4. **Input**: Rewired on its Unity-input path fed from XInput (as in Cuphead360); the
   virtual cursor (Panik.VirtualCursors) on the pad.
5. **Audio**: AudioSource voices mixed in host C (w2c2 float stalls), clips decoded from
   Vorbis on demand.
6. **Saves**: JsonUtility + File under the port's own save folder (never the PC's real one).
7. **Platform services**: Steam (Facepunch) and Twitch run their original "unavailable" paths.

## Phases

| Phase | Done when |
| --- | --- |
| A. Investigation, approach | this file + INVESTIGATION.md (done 2026-11-18) |
| B. Managed player boots on PC | `census` passes; `run` loads 00LoadingScene -> 01IntroScene -> 03GameScene through the original scene code with 0 exceptions |
| C. PC look and play | render capture shows the room, slot machine, UI/TMP; pad and scripted bot can spin, buy charms, pay the deadline; audio plays |
| D. Console C | wasm + w2c2 C build; host_native (PC build of the console C) plays the same route |
| E. Console build | xSDK XEX + PLAYER.DAT + packed data staged to `E:\Apps\clover360`; candidate for the user's hardware test |
| F. Fidelity and speed | user reports; late-game scoring cost (BigInteger) and particle cost on Xenon |

Testing on the user's PC follows ~/.claude/CLAUDE.md: hidden, muted, scripted input.
