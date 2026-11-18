# CloverPit game data: findings (2026-11-18)

Source: Steam Windows build in `game/CloverPit` (CloverPit.exe, `CloverPit_Data`), folder
dated 2025-09-26, build-guid f02b057f2ea548fd915e561e69150adc. Target this version only.
368 MB on disk.

## Engine and build settings

| Item | Value |
| --- | --- |
| Unity | **6000.0.37f1** (Unity 6); `unity default resources` is 6000.0.30f1 |
| Scripting | Mono (MonoBleedingEdge, .NET 4.x profile), full IL in `Managed/` |
| Graphics API | Direct3D 11 only (`m_GraphicsAPIs [2]`) |
| Render pipeline | **Built-in** (no SRP asset), Forward rendering path, HDR off in tiers |
| Post-processing | Post Processing Stack v2 (`Unity.Postprocessing.Runtime`) + custom image effects |
| Scenes | `00LoadingScene` (level0), `01IntroScene` (level1), `03GameScene` (level2) |
| Type trees | **None** in any serialized file: script fields must be decoded by walking the managed types (as Cuphead360 does) |
| Quality | current level 2; vSync 1; shadows on (hasShadows) |
| Time | fixed step 0.02 s (141120000/2822399), max step 1/3 s |
| Audio | 32 real voices, 512 virtual, DSP buffer 1024 |
| Input | Rewired (Rewired_Core + Rewired_Windows), also legacy Input (OnMouse events used) |
| boot.config | gfx jobs, threading mode 6, gc-max-time-slice=3 (incremental GC) |

## Managed assemblies (37 MB)

- Game: `Assembly-CSharp.dll` (1.2 MB; 233 decompiled files, 82k lines),
  `Assembly-CSharp-firstpass.dll` (0.7 MB; Rewired glue, Febucci TextAnimator, Crosstales).
  Namespaces: global (gameplay scripts), `Panik` (studio framework: Controls, Data,
  PlatformDataMaster, VirtualCursors, Master, Pool, FrameAnimator, IntroScript),
  `I2.Loc` (I2 Localization), `Wilberforce` (colour-blind filter).
- Third-party: Rewired (3.3 MB), UniTask (+Linq/DOTween/TextMeshPro/Addressables shims),
  Facepunch.Steamworks, TwitchSDK, CustomInspector, Unity.Burst (+ `lib_burst_generated.dll`),
  Unity.Collections, Unity.Mathematics, ProBuilder, 2D packages, VisualScripting, Timeline.
- Unity modules: the full Unity 6 set (UnityEngine.*Module.dll), UGUI (`UnityEngine.UI`),
  TextMesh Pro, RenderPipelines.Core (always shipped by Unity 6; only its debug UI prefab is used).
- Mono class libraries: all but four (System.ComponentModel.Composition, System.EnterpriseServices,
  System.ServiceModel.Internals, Mono.Security) exist as .NET 10 facades.

## Engine surface the game can reach

`Unity360.Patcher reach` (call-graph walk from Assembly-CSharp(+firstpass), every
`[RequiredByNativeCode]` method and the 195 script classes the scenes use;
over-approximate): **2,435 of 11,554** engine methods (InternalCall/P/Invoke),
36,555 managed methods. By module: CoreModule 1,460, IMGUI 292 (debug OnGUI paths),
UIModule 187 (Canvas, CanvasRenderer, RectTransformUtility), TextCoreFontEngine 67,
InputLegacy 66, TextRendering 38, Physics 33, Animation 27, Audio 25, Video 6,
ParticleSystem 7. Full list: `work/reach.json`.

Unity 6 binding conventions (differ from Unity 2017's, which Cuphead360 targets):
- instance icalls are static `X_Injected(IntPtr _unity_self, ...)`; `_unity_self` is the
  object's `m_CachedPtr` (MarshalledUnityObject.MarshalNotNull);
- strings in: `ref ManagedSpanWrapper` (char*, length); strings out: `out ManagedSpanWrapper`
  freed through `BindingsAllocator.Free` (OutStringMarshaller.GetStringAndDispose);
- UnityEngine.Object results: an `IntPtr` **GCHandle** (Unmarshal.UnmarshalUnityObject reads
  `GCHandle.Target`); arrays through BlittableArrayWrapper / BindingsAllocator.

Base class library: BigInteger is used heavily (788 call sites: coins, debt, scores), plus
JsonUtility-based saves, File/Directory, Regex, XmlWriter/Reader (I2 Localization),
Tasks/UniTask, Threads (Rewired, Crosstales). No BinaryFormatter. Steam (Facepunch) and
Twitch need their "not available" paths.

## Scene content (object counts over all serialized files)

GameObject 8,977; Transform 6,054; RectTransform 2,923; MonoBehaviour 4,412;
**ParticleSystem 1,563** (11 MB of settings); SpriteRenderer 1,205; MeshRenderer 824;
MeshFilter 728; Mesh 296 (6.4 MB); SkinnedMeshRenderer 80; Animator 96;
AnimatorController 51; AnimationClip 67; Canvas 193; CanvasRenderer 1,487; LineRenderer 27;
BoxCollider 235, MeshCollider 20, SphereCollider 2, Rigidbody 1; Light 11; Camera 8;
RenderTexture 5; VideoPlayer 2 (+2 VideoClips); AudioSource-driven sound (AudioClip 314);
AudioReverbFilter 3; Font 4; Shader 103; Material 401.

Script classes most used by the scenes (`work/scripts_used.txt`): UGUI Image 712,
TextMeshProUGUI 513, Panik.BounceScript 498, Febucci TextAnimator 254,
TextAccessibilityController 250, Outline 211, GraphicRaycaster/CanvasScaler 193,
PowerupScript 164, Panik.FrameAnimator 128, RawImage 125, UGUI Text 116, TextMeshPro 96.

## Shaders (what has to be rewritten for the console)

| Materials | Shader |
| ---: | --- |
| **298** | `PSXEffects/PS1Shader` (keywords: OPAQUE/CUTOUT/TRANSPARENT, DIFF_VERTEX, SPEC_GOURAUD, BFC, DEPTH_WRITE) |
| 21 | Custom/ShaderCard |
| 18 + 4 | TextMeshPro/Distance Field (+ Mobile) |
| 9 | TextMeshPro/Sprite |
| 9 + 1 | Unlit/Color, Unlit/Texture |
| 7 + 1 | Custom/ShaderModdedPowerup, Custom/ShaderDiscardedPowerup |
| 5 + 2 | Sprites/Default; Particles/Standard Unlit, Legacy Particles/Alpha Blended |
| 5 | Standard (alpha-blended, emission) |
| 4 | GUI/Text Shader |
| 1 each | Custom/CustomCrtShader, Custom/Outline Fill + Mask, Skybox/Procedural, ProBuilder vertex colour, Legacy Diffuse |

Image effects without materials (made at run time): `Hidden/PS1PostProcessing`,
`Hidden/postVHSPro_*` (VHS Pro, 6 passes), PPv2 (`Uber`, `Bloom`, `FinalPass`, ...),
`Hidden/Wilberforce/Colorblind`, UI/Default, Sprites/Mask.

## Assets and sizes

- Textures: 614, **175 MB** as stored: RGBA32 450 (103 MB), Alpha8 83 (36 MB: font atlases),
  RGB24 57 (11 MB), DXT5 19 (25 MB), DXT1 5. Largest: a 1515x1503 RGBA shadow (9 MB),
  CJK/Korean/Japanese/Cyrillic font atlases (4-8 MB each), a 2816x2816 DXT5 sprite sheet.
  The PSX look is point-sampled 512-1024 textures: they fit without downscaling; only the
  current language's font atlas needs to be resident.
- Audio: 314 clips, all Vorbis, **51 MB**, 18.5 minutes, DecompressOnLoad (decode on demand
  or stream on the console; never decompress all).
- Meshes 6.4 MB, low-poly. Video: 2 VideoPlayers (VP8/H.264 clip content: check what plays).

## Feasibility notes

- Size and memory: textures ~150 MB resident at most (English), audio 51 MB compressed,
  meshes small: within the 360's 512 MB with the managed heap (expect 100-150 MB) and code
  (~60 MB resident in Cuphead360's comparable build).
- Performance risks: BigInteger maths in late-game scoring; 1,563 particle systems
  (most idle at any time); UGUI/TMP rebuilds (513 TMP texts); float-heavy managed loops
  pay load-hit-store stalls in w2c2 output on Xenon (move mixers/particle maths to C).
