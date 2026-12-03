using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.U2D;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Render state of cameras, renderers, sprites, sprite atlases, materials and
    // shaders: what the native player keeps for drawing. Drawing itself is done
    // by a backend from RenderList (Windows preview, later the console).

    public sealed class NCamera : NComponent
    {
        public CameraClearFlags ClearFlags = CameraClearFlags.Skybox;
        public Color Background = new Color(0.19f, 0.3f, 0.47f, 0f);
        public Rect Rect = new Rect(0, 0, 1, 1);
        public float Near = 0.3f, Far = 1000f, Fov = 60f, OrthoSize = 5f, Depth;
        public bool Ortho;
        // ViewportPointToRay's last answer and what it was worked out from
        internal int RayVer = -1; internal Vector2 RayPos; internal float RayFov, RayNear, RayAspect, RaySize; internal bool RayOrtho; internal Ray RayLast;
        public int CullingMask = -1;
        public RenderTexture Target;
        public float? AspectOverride;
        public Matrix4x4? ProjectionOverride;
        public DepthTextureMode DepthMode;
        /// <summary>Command buffers attached with Camera.AddCommandBuffer (post-processing stacks), by event.</summary>
        public readonly List<(UnityEngine.Rendering.CameraEvent evt, Icalls.CmdBuffer buffer)> CommandBuffers = new List<(UnityEngine.Rendering.CameraEvent, Icalls.CmdBuffer)>();

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            ClearFlags = (CameraClearFlags)Tree.Int(t, "m_ClearFlags", 1);
            Background = Tree.Color(t, "m_BackGroundColor");
            var r = Tree.Get(t, "m_NormalizedViewPortRect");
            Rect = new Rect(Tree.Float(r, "x"), Tree.Float(r, "y"), Tree.Float(r, "width", 1), Tree.Float(r, "height", 1));
            Near = Tree.Float(t, "near clip plane", 0.3f);
            Far = Tree.Float(t, "far clip plane", 1000f);
            Fov = Tree.Float(t, "field of view", 60f);
            Ortho = Tree.Bool(t, "orthographic");
            OrthoSize = Tree.Float(t, "orthographic size", 5f);
            Depth = Tree.Float(t, "m_Depth");
            CullingMask = (int)Tree.Int(Tree.Get(t, "m_CullingMask"), "m_Bits", -1);
            Target = b.Resolve(Tree.Ptr(t, "m_TargetTexture")) as RenderTexture;
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NCamera)src;
            ClearFlags = s.ClearFlags; Background = s.Background; Rect = s.Rect; Near = s.Near; Far = s.Far; Fov = s.Fov;
            OrthoSize = s.OrthoSize; Depth = s.Depth; Ortho = s.Ortho; CullingMask = s.CullingMask; Target = s.Target; AspectOverride = s.AspectOverride;
        }

        public Rect PixelRect
        {
            get
            {
                // A camera drawing into a render texture: that texture's pixels.
                float w = Target != null ? Icalls.RtWidth(Target) : Icalls.ScreenWidth;
                float h = Target != null ? Icalls.RtHeight(Target) : Icalls.ScreenHeight;
                float x0 = Mathf.Clamp01(Rect.xMin), y0 = Mathf.Clamp01(Rect.yMin), x1 = Mathf.Clamp01(Rect.xMax), y1 = Mathf.Clamp01(Rect.yMax);
                return new Rect(x0 * w, y0 * h, (x1 - x0) * w, (y1 - y0) * h);
            }
        }

        public float Aspect
        {
            get
            {
                if (AspectOverride.HasValue) return AspectOverride.Value;
                var p = PixelRect;
                return p.height > 0 ? p.width / p.height : 1f;
            }
        }

        /// <summary>Unity's view matrix: the camera transform without scale, z flipped (camera looks down -z in view space).</summary>
        public Matrix4x4 WorldToCamera
        {
            get
            {
                var t = GameObject.Transform;
                var m = MathX.TRS(t.Position, t.Rotation, new Vector3(1, 1, -1));
                MathX.Invert(m, out var inv);
                return inv;
            }
        }

        public Matrix4x4 Projection
        {
            get
            {
                if (ProjectionOverride.HasValue) return ProjectionOverride.Value;
                if (Ortho)
                {
                    float h = OrthoSize, w = OrthoSize * Aspect;
                    return Matrix4x4.Ortho(-w, w, -h, h, Near, Far);
                }
                return Matrix4x4.Perspective(Fov, Aspect, Near, Far);
            }
        }

        /// <summary>World point -> viewport (0..1, z = distance along the view direction).</summary>
        public Vector3 WorldToViewport(Vector3 p)
        {
            var v = WorldToCamera.MultiplyPoint3x4(p);   // view space, camera looks down -z
            float depth = -v.z;
            var clip = Projection * new Vector4(v.x, v.y, v.z, 1f);
            if (clip.w == 0f) return new Vector3(0.5f, 0.5f, depth);
            return new Vector3((clip.x / clip.w + 1f) * 0.5f, (clip.y / clip.w + 1f) * 0.5f, depth);
        }

        public Vector3 ViewportToWorld(Vector3 vp)
        {
            // Unity: z is the distance from the camera along its forward axis. Camera to world is the transform
            // WorldToCamera inverts (no inversions here: CloverPit's menu elements ask for the aim ray each frame,
            // three 4x4 inversions a call were 3% of host_native's frame).
            var t = GameObject.Transform;
            var c2w = MathX.TRS(t.Position, t.Rotation, new Vector3(1, 1, -1));
            float nx = vp.x * 2f - 1f, ny = vp.y * 2f - 1f;
            if (Ortho)
            {
                MathX.Invert(Projection, out var pinv);
                var vs = pinv.MultiplyPoint(new Vector3(nx, ny, 0f));
                return c2w.MultiplyPoint3x4(new Vector3(vs.x, vs.y, -vp.z));
            }
            float tan = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            var view = new Vector3(nx * tan * Aspect * vp.z, ny * tan * vp.z, -vp.z);
            return c2w.MultiplyPoint3x4(view);
        }
    }

    public class NRenderer : NComponent
    {
        /// <summary>Renderers made so far (Scene3D's kept lists of active renderers see a new one at once).</summary>
        public static int Created;
        public NRenderer() { Created++; }
        /// <summary>The last frame a camera drew it (Scene3D: inside a view); animators that cull look at it.</summary>
        public int VisibleFrame = int.MinValue / 2;
        public Material[] Materials = new Material[0];
        public int SortingLayerID, SortingOrder;
        /// <summary>Materials made by Renderer.material (instances owned by this renderer).</summary>
        public bool[] Instanced = new bool[0];
        // Scene3D's per-frame lookups, kept: the MeshFilter beside it (while its GameObject's components stay) and each
        // material's state (while that slot holds the same material). 600 renderers a frame in CloverPit's room.
        internal NMeshFilter FilterCache;
        internal int FilterAt = -1;
        /// <summary>Scene3D's culling of this renderer by each view slot, kept while its world matrix, its mesh and the
        /// view's camera stay (Scene3D.CullSlots).</summary>
        internal object CullCache;
        /// <summary>Scene3D.OverCanvas: its parents that hold a canvas, and the versions they were found for.</summary>
        internal NTransform[] CanvasParents;
        internal int CanvasParentsHier = -1, CanvasParentsComps = -1;
        internal Material[] StateKeys = new Material[0];
        internal MaterialState[] States = new MaterialState[0];
        int statesAt = -1;
        public MaterialState StateOf(int slot, Material m)
        {
            if (statesAt != MaterialState.Replaced) { Array.Clear(States); statesAt = MaterialState.Replaced; }
            if (slot >= States.Length) { Array.Resize(ref States, slot + 1); Array.Resize(ref StateKeys, slot + 1); }
            if (!ReferenceEquals(StateKeys[slot], m) || States[slot] == null) { States[slot] = MaterialState.Of(m); StateKeys[slot] = m; }
            return States[slot];
        }

        public override void Load(ChobObject co, SceneBuild b)
        {
            var list = Tree.List(co.Tree, "m_Materials");
            Materials = new Material[list.Count];
            Instanced = new bool[list.Count];
            for (int i = 0; i < list.Count; i++)
                if (list[i] is PPtr p) Materials[i] = b.Resolve(p) as Material;
            SortingLayerID = (int)Tree.Int(co.Tree, "m_SortingLayerID");
            SortingOrder = (int)Tree.Int(co.Tree, "m_SortingOrder");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NRenderer)src;
            Materials = (Material[])s.Materials.Clone();
            Instanced = new bool[Materials.Length];
            SortingLayerID = s.SortingLayerID; SortingOrder = s.SortingOrder;
        }
    }

    public sealed class NSpriteRenderer : NRenderer
    {
        public Sprite Sprite;
        public ClipData Clip;   // the animation clip that set the sprite last, if any
        public Color Color = Color.white;
        public bool FlipX, FlipY;
        public SpriteDrawMode DrawMode;
        public Vector2 Size = Vector2.one;
        public SpriteMaskInteraction MaskInteraction;
        public SpriteTileMode TileMode;
        public float AdaptiveThreshold = 0.5f;

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            Sprite = b.Resolve(Tree.Ptr(t, "m_Sprite")) as Sprite;
            Color = Tree.Color(t, "m_Color");
            FlipX = Tree.Bool(t, "m_FlipX"); FlipY = Tree.Bool(t, "m_FlipY");
            DrawMode = (SpriteDrawMode)Tree.Int(t, "m_DrawMode");
            Size = Tree.Vec2(t, "m_Size");
            MaskInteraction = (SpriteMaskInteraction)Tree.Int(t, "m_MaskInteraction");
            TileMode = (SpriteTileMode)Tree.Int(t, "m_SpriteTileMode");
            AdaptiveThreshold = Tree.Float(t, "m_AdaptiveModeThreshold", 0.5f);
            if (Sprite != null) Atlases.Touch(Sprite);
        }

        public override void Activated(bool on) { if (on && Sprite != null) Atlases.Touch(Sprite); }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            base.CopyFrom(src, map);
            var s = (NSpriteRenderer)src;
            Sprite = s.Sprite; Color = s.Color; FlipX = s.FlipX; FlipY = s.FlipY; DrawMode = s.DrawMode; Size = s.Size;
            MaskInteraction = s.MaskInteraction; TileMode = s.TileMode; AdaptiveThreshold = s.AdaptiveThreshold;
        }
    }

    /// <summary>
    /// A SpriteMask: its sprite's pixels at or above the alpha cutoff mark the
    /// stencil for sprites that interact with masks. With a custom range it
    /// applies to sprites sorted after its back point and up to its front
    /// point (layers kept as list indexes; Unity serializes their values,
    /// Default 0); without one, to every sprite the camera draws.
    /// </summary>
    public sealed class NSpriteMask : NRenderer
    {
        public Sprite Sprite;
        public float AlphaCutoff = 0.2f;
        public bool CustomRange;
        public int FrontLayer, BackLayer, FrontOrder, BackOrder;

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            Sprite = b.Resolve(Tree.Ptr(t, "m_Sprite")) as Sprite;
            AlphaCutoff = Tree.Float(t, "m_MaskAlphaCutoff", 0.2f);
            CustomRange = Tree.Bool(t, "m_IsCustomRangeActive");
            int def = SortingLayers.Index(0);
            FrontLayer = (int)Tree.Int(t, "m_FrontSortingLayer") + def; BackLayer = (int)Tree.Int(t, "m_BackSortingLayer") + def;
            FrontOrder = (int)Tree.Int(t, "m_FrontSortingOrder"); BackOrder = (int)Tree.Int(t, "m_BackSortingOrder");
            if (Sprite != null) Atlases.Touch(Sprite);
        }

        public override void Activated(bool on) { if (on && Sprite != null) Atlases.Touch(Sprite); }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            base.CopyFrom(src, map);
            var s = (NSpriteMask)src;
            Sprite = s.Sprite; AlphaCutoff = s.AlphaCutoff; CustomRange = s.CustomRange;
            FrontLayer = s.FrontLayer; BackLayer = s.BackLayer; FrontOrder = s.FrontOrder; BackOrder = s.BackOrder;
        }
    }

    /// <summary>A MeshRenderer: draws its MeshFilter's mesh with its materials (TextMesh Pro text, textured quads).</summary>
    public sealed class NMeshRenderer : NRenderer { }

    public sealed class NMeshFilter : NComponent
    {
        public Mesh Mesh;
        /// <summary>Mesh is this filter's own copy (MeshFilter.mesh made it, or it was set through mesh).</summary>
        public bool Owned;

        public override void Load(ChobObject co, SceneBuild b) => Mesh = b.Resolve(Tree.Ptr(co.Tree, "m_Mesh")) as Mesh;

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map) { Mesh = ((NMeshFilter)src).Mesh; Owned = false; }

        Mesh dataOf;
        MeshData data;
        /// <summary>MeshData.Of(Mesh), kept while Mesh is the same object (a weak table lookup a renderer a frame).</summary>
        public MeshData Data
        {
            get
            {
                if (!ReferenceEquals(dataOf, Mesh) || data == null) { data = MeshData.Of(Mesh); dataOf = Mesh; }
                return data;
            }
        }
    }

    /// <summary>Geometry and texture binding of Sprite assets.</summary>
    public static class Sprites
    {
        public sealed class Info
        {
            public string Name = "";
            public int AheadFrame = int.MinValue / 2;   // last asked to be read ahead (RenderList.ReadAhead)
            internal Vector2[] BoxOf;                    // the uvs UvBox was worked out from
            internal Vector4 Box;
            public Rect Rect;
            public Vector2 Pivot = new Vector2(0.5f, 0.5f);   // normalized
            public float PixelsPerUnit = 100f;
            public Vector4 Border;
            public Vector2[] Vertices = new Vector2[0];        // local units, pivot at origin
            public ushort[] Triangles = new ushort[0];
            ushort[] tris32From; int[] tris32;
            // Atlases.Bound's result while its atlas table is unchanged.
            internal int BoundVersion;
            internal SpriteAtlas BoundAtlas;
            internal Texture2D BoundTex;
            internal Rect BoundRect;
            internal Vector4 BoundUv;
            internal int BoundSettings;
            // Sprites.RenderUvs' cache and what it was worked out from.
            internal Vector2[] UvCache, UvVertices;
            internal Texture UvTex;
            internal Rect UvRect;
            internal Vector4 UvMap;
            internal int UvSettings;
            internal float UvW, UvH;
            // the size came from a texture file (fixed), as of Icalls.RuntimeVersion: kept without asking again
            internal int UvSizeVersion = -1;
            /// <summary>Triangles as ints for the render list (made once, not per frame).</summary>
            public int[] Triangles32
            {
                get
                {
                    if (tris32From != Triangles) { tris32 = Array.ConvertAll(Triangles, t => (int)t); tris32From = Triangles; }
                    return tris32;
                }
            }
            Vector2[] boundsFrom; Vector4 bounds;
            /// <summary>The vertices' box (x0, y0, x1, y1), for the render list's culling (worked out once per mesh).</summary>
            public Vector4 LocalBounds
            {
                get
                {
                    if (boundsFrom != Vertices)
                    {
                        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                        foreach (var v in Vertices)
                        {
                            if (v.x < x0) x0 = v.x;
                            if (v.x > x1) x1 = v.x;
                            if (v.y < y0) y0 = v.y;
                            if (v.y > y1) y1 = v.y;
                        }
                        bounds = new Vector4(x0, y0, x1, y1);
                        boundsFrom = Vertices;
                    }
                    return bounds;
                }
            }
            // StripsOf's split and the triangles it was made from.
            internal Strip[] Strips;
            internal ushort[] StripsFrom;
            public string[] AtlasTags = new string[0];
            public string RenderKey;                           // GUID + local id, matches SpriteAtlas render data
            public Texture2D Texture;                          // own texture (not late-bound)
            public Rect TextureRect;
            public Vector2 TextureRectOffset;
            public Vector4 UvTransform;                        // texel = vertex * (x, z) + (y, w)
            public int SettingsRaw;
            public SpriteAtlas IncludedAtlas;                  // atlas shipped in the build (no late binding)
            public ChobFile AtlasFile; public PPtr AtlasPtr;
        }

        static readonly ConditionalWeakTable<Sprite, Info> infos = new ConditionalWeakTable<Sprite, Info>();

        /// <summary>A part of a large sprite mesh (StripsOf): its own vertices, triangles and box.</summary>
        internal sealed class Strip
        {
            public Vector2[] Vertices;
            public int[] Triangles;
            public int[] From;          // each vertex's index in the whole mesh
            public Vector4 Bounds;      // x0, y0, x1, y1 in the sprite's units
            public Vector2[] Uv, UvFrom;   // the render uvs' share, and the whole array it was taken from
        }

        /// <summary>Corners (three a triangle) from which a sprite mesh is drawn in strips, and a strip's.</summary>
        public const int StripCorners = 3000, StripPart = 1200;
        // U360_NO_STRIPS=1: large meshes drawn whole (a check against the strips)
        static readonly bool noStrips = Environment.GetEnvironmentVariable("U360_NO_STRIPS") == "1";

        /// <summary>
        /// A sprite mesh this large split once into strips across its longer side (its triangles in order of
        /// their middles, StripPart corners each), or null. The render list leaves out the strips off its view
        /// before the console's glue reads them: the glue moved every vertex of a mesh before culling its
        /// triangles, ~10 ms a frame for Hilda Berg's star layers (37-44,000 vertices, wider than the screen;
        /// the twenty-eighth run's moon). Any sprite this large in the game is split, not a list of known ones
        /// (tools/simplify_meshes.py --strips reports them by level). The triangles keep their winding, and
        /// a sprite's triangles don't overlap, so the strips draw the same pixels in any order.
        /// </summary>
        internal static Strip[] StripsOf(Info i)
        {
            if (noStrips || i.Triangles.Length < StripCorners) return null;
            if (ReferenceEquals(i.StripsFrom, i.Triangles)) return i.Strips;
            var tris = i.Triangles;
            var verts = i.Vertices;
            int nt = tris.Length / 3;
            var b = i.LocalBounds;
            bool across = b.z - b.x >= b.w - b.y;
            var keys = new float[nt];
            var order = new int[nt];
            for (int t = 0; t < nt; t++)
            {
                Vector2 p0 = verts[tris[3 * t]], p1 = verts[tris[3 * t + 1]], p2 = verts[tris[3 * t + 2]];
                keys[t] = across ? p0.x + p1.x + p2.x : p0.y + p1.y + p2.y;
                order[t] = t;
            }
            Array.Sort(keys, order);
            int per = StripPart / 3, count = (nt + per - 1) / per;
            var strips = new Strip[count];
            var map = new int[verts.Length];
            for (int k = 0; k < map.Length; k++) map[k] = -1;
            var from = new List<int>();
            for (int s = 0; s < count; s++)
            {
                int t0 = s * per, t1 = Math.Min(nt, t0 + per);
                var st = new int[(t1 - t0) * 3];
                from.Clear();
                for (int t = t0; t < t1; t++)
                    for (int q = 0; q < 3; q++)
                    {
                        int v = tris[3 * order[t] + q];
                        if (map[v] < 0) { map[v] = from.Count; from.Add(v); }
                        st[(t - t0) * 3 + q] = map[v];
                    }
                var sv = new Vector2[from.Count];
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int k = 0; k < sv.Length; k++)
                {
                    var p = verts[from[k]];
                    sv[k] = p;
                    if (p.x < x0) x0 = p.x;
                    if (p.x > x1) x1 = p.x;
                    if (p.y < y0) y0 = p.y;
                    if (p.y > y1) y1 = p.y;
                    map[from[k]] = -1;
                }
                strips[s] = new Strip { Vertices = sv, Triangles = st, From = from.ToArray(), Bounds = new Vector4(x0, y0, x1, y1) };
            }
            i.Strips = strips;
            i.StripsFrom = tris;
            return strips;
        }

        /// <summary>A strip's share of the sprite's render uvs (taken again when they change).</summary>
        internal static Vector2[] StripUvs(Strip s, Vector2[] uv)
        {
            if (ReferenceEquals(s.UvFrom, uv) && s.Uv != null) return s.Uv;
            var su = s.Uv != null && s.Uv.Length == s.From.Length ? s.Uv : new Vector2[s.From.Length];
            for (int k = 0; k < su.Length; k++) su[k] = s.From[k] < uv.Length ? uv[s.From[k]] : default;
            s.Uv = su;
            s.UvFrom = uv;
            return su;
        }

        public static Info Of(Sprite s)
        {
            // The last sprite asked again (SpriteItem, Binding and RenderUvs ask for the same one in turn): its
            // managed object's own field says it is still alive (Unity's fake null: no native pointer).
            if (ReferenceEquals(s, lastSprite) && (object)s != null && s.m_CachedPtr != IntPtr.Zero) return lastInfo;
            // Kept on the sprite's native object after the first ask (Objects.Of: a field and an index; the weak
            // table's lookup was 6.5% of Glumstone's first phase on host_native, from the animators' writes, the
            // draw list, Binding and RenderUvs, several a sprite a frame). No native object: Unity's fake null.
            var n = Objects.Of(s);
            if (n == null) return null;
            if (n.Cache is Info hit) { lastSprite = s; lastInfo = hit; return hit; }
            if (!infos.TryGetValue(s, out var i))
            {
                i = FromData((n as NAsset)?.Source) ?? new Info();
                infos.Add(s, i);
            }
            n.Cache = i;
            lastSprite = s; lastInfo = i;
            return i;
        }
        static Sprite lastSprite;
        static Info lastInfo;

        public static void Set(Sprite s, Info i)
        {
            infos.Remove(s); infos.Add(s, i);
            var n = Objects.Of(s);
            if (n != null) n.Cache = i;
            if (ReferenceEquals(s, lastSprite)) lastInfo = i;
        }

        public static string Key(object renderDataKey)
        {
            if (!(renderDataKey is List<object> k) || k.Count < 2) return null;
            var g = k[0];
            return Tree.Int(g, "data[0]") + "-" + Tree.Int(g, "data[1]") + "-" + Tree.Int(g, "data[2]") + "-" + Tree.Int(g, "data[3]") + ":" + (k[1] is long l ? l : 0);
        }

        static Info FromData(ChobObject co)
        {
            if (co == null) return null;
            var t = co.Tree;
            var i = new Info
            {
                Name = Tree.Str(t, "m_Name"),
                PixelsPerUnit = Tree.Float(t, "m_PixelsToUnits", 100f),
                RenderKey = Key(Tree.Get(t, "m_RenderDataKey")),
            };
            var r = Tree.Get(t, "m_Rect");
            i.Rect = new Rect(Tree.Float(r, "x"), Tree.Float(r, "y"), Tree.Float(r, "width"), Tree.Float(r, "height"));
            i.Pivot = Tree.Vec2(t, "m_Pivot");
            var bo = Tree.Get(t, "m_Border");
            i.Border = new Vector4(Tree.Float(bo, "x"), Tree.Float(bo, "y"), Tree.Float(bo, "z"), Tree.Float(bo, "w"));
            var tags = Tree.List(t, "m_AtlasTags");
            i.AtlasTags = new string[tags.Count];
            for (int k = 0; k < tags.Count; k++) i.AtlasTags[k] = tags[k] as string ?? "";
            var rd = Tree.Get(t, "m_RD");
            i.Texture = AssetDb.Resolve(co.File, Tree.Ptr(rd, "texture")) as Texture2D;
            var atlasPtr = Tree.Ptr(t, "m_SpriteAtlas");
            if (!atlasPtr.IsNull) { i.AtlasFile = co.File; i.AtlasPtr = atlasPtr; i.IncludedAtlas = AssetDb.Resolve(co.File, atlasPtr) as SpriteAtlas; }
            ReadBinding(rd, out i.TextureRect, out i.TextureRectOffset, out i.UvTransform, out i.SettingsRaw);
            ReadMesh(rd, i);
            Simplified(i);
            return i;
        }

        // Simplified meshes by render key (tools/simplify_meshes.py: the largest tight meshes as rectangles where
        // their atlas page is clear, the same pixels drawn): Hilda Berg's star layers went from ~40,000 corners
        // each to ~4,600, which the console's glue writes every frame. U360_NO_MESHES=1: the meshes as they were.
        static Dictionary<string, (Vector2[] v, ushort[] t)> simplified;
        static readonly bool noSimplified = Environment.GetEnvironmentVariable("U360_NO_MESHES") == "1";

        static void Simplified(Info i)
        {
            if (noSimplified || i.RenderKey == null) return;
            if (simplified == null)
            {
                simplified = new Dictionary<string, (Vector2[], ushort[])>(StringComparer.Ordinal);
                string path = System.IO.Path.Combine(AssetDb.Root ?? "", "objects", "meshes.bin");
                if (System.IO.File.Exists(path))
                {
                    var b = System.IO.File.ReadAllBytes(path);
                    if (b.Length >= 12 && b[0] == 'C' && b[1] == 'H' && b[2] == 'M' && b[3] == 'S' && BitConverter.ToInt32(b, 4) == 2)
                    {
                        int n = BitConverter.ToInt32(b, 8), at = 12;
                        for (int e = 0; e < n && at + 2 <= b.Length; e++)
                        {
                            int kl = BitConverter.ToUInt16(b, at); at += 2;
                            string key = System.Text.Encoding.ASCII.GetString(b, at, kl); at += kl;
                            int nv = BitConverter.ToInt32(b, at); at += 4;
                            var v = new Vector2[nv];
                            for (int k = 0; k < nv; k++, at += 8) v[k] = new Vector2(BitConverter.ToSingle(b, at), BitConverter.ToSingle(b, at + 4));
                            int ni = BitConverter.ToInt32(b, at); at += 4;
                            var t = new ushort[ni];
                            for (int k = 0; k < ni; k++, at += 2) t[k] = BitConverter.ToUInt16(b, at);
                            simplified[key] = (v, t);
                        }
                    }
                }
            }
            if (simplified.TryGetValue(i.RenderKey, out var m)) { i.Vertices = m.v; i.Triangles = m.t; }
        }

        public static void ReadBinding(object rd, out Rect textureRect, out Vector2 rectOffset, out Vector4 uvTransform, out int settings)
        {
            var tr = Tree.Get(rd, "textureRect");
            textureRect = new Rect(Tree.Float(tr, "x"), Tree.Float(tr, "y"), Tree.Float(tr, "width"), Tree.Float(tr, "height"));
            rectOffset = Tree.Vec2(rd, "textureRectOffset");
            var u = Tree.Get(rd, "uvTransform");
            uvTransform = new Vector4(Tree.Float(u, "x"), Tree.Float(u, "y"), Tree.Float(u, "z"), Tree.Float(u, "w"));
            settings = (int)Tree.Int(rd, "settingsRaw");
        }

        // Unity 2017 vertex channel formats: 0 float32, 1 float16, 2 unorm8, ...
        static readonly int[] formatSize = { 4, 2, 1, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };

        static void ReadMesh(object rd, Info i)
        {
            var vd = Tree.Get(rd, "m_VertexData");
            int count = (int)Tree.Int(vd, "m_VertexCount");
            var data = Tree.Get(vd, "m_DataSize") as byte[];
            var channels = Tree.List(vd, "m_Channels");
            if (data == null || count == 0 || channels.Count == 0) return;
            // Streams are laid out one after another; channels of a stream interleave.
            int streams = 0;
            foreach (var c in channels) if (Tree.Int(c, "dimension") > 0) streams = Math.Max(streams, (int)Tree.Int(c, "stream") + 1);
            var stride = new int[streams];
            foreach (var c in channels)
            {
                int dim = (int)(Tree.Int(c, "dimension") & 0xF);
                if (dim == 0) continue;
                int s = (int)Tree.Int(c, "stream");
                stride[s] = Math.Max(stride[s], (int)Tree.Int(c, "offset") + dim * formatSize[Math.Min(12, (int)Tree.Int(c, "format"))]);
            }
            var start = new int[streams];
            for (int s = 1; s < streams; s++) start[s] = (start[s - 1] + stride[s - 1] * count + 15) & ~15;
            var pos = channels[0];
            int ps = (int)Tree.Int(pos, "stream"), po = (int)Tree.Int(pos, "offset");
            i.Vertices = new Vector2[count];
            for (int v = 0; v < count; v++)
            {
                int at = start[ps] + v * stride[ps] + po;
                if (at + 8 > data.Length) break;
                i.Vertices[v] = new Vector2(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4));
            }
            var bytes = Tree.Get(rd, "m_IndexBuffer") as byte[];
            if (bytes == null)
            {
                var ib = Tree.List(rd, "m_IndexBuffer");
                bytes = new byte[ib.Count];
                for (int k = 0; k < ib.Count; k++) bytes[k] = (byte)(ib[k] is long l ? l : 0);
            }
            i.Triangles = new ushort[bytes.Length / 2];
            for (int k = 0; k < i.Triangles.Length; k++) i.Triangles[k] = BitConverter.ToUInt16(bytes, k * 2);
        }

        /// <summary>The texture a sprite draws from now: its own, or its registered SpriteAtlas's.</summary>
        public static bool Binding(Sprite s, out Texture2D tex, out Rect textureRect, out Vector4 uvTransform) => Binding(s, out tex, out textureRect, out uvTransform, out _);

        public static bool Binding(Sprite s, out Texture2D tex, out Rect textureRect, out Vector4 uvTransform, out int settings)
        {
            var i = Of(s);
            tex = null; textureRect = default; uvTransform = default; settings = 0;
            if (i == null) return false;
            if (i.Texture != null) { tex = i.Texture; textureRect = i.TextureRect; uvTransform = i.UvTransform; settings = i.SettingsRaw; return true; }
            if (Atlases.Bound(i, out tex, out textureRect, out uvTransform, out settings)) return true;
            // Unity loads a late-bound sprite again with whatever uses it next, and asks for its atlas then.
            // Built sprites stay here, so one drawn after a scene change destroyed its atlas (a UI Image whose
            // sprite the UI code set: the map's ingredient cards) asks when it's drawn.
            Atlases.Touch(s);
            return false;
        }

        /// <summary>The box of a sprite's uvs (min u, min v, max u, max v), kept until its uvs change.</summary>
        public static Vector4 UvBox(Sprite s)
        {
            var info = Of(s);
            if (info == null) return default;
            var uv = RenderUvs(s);
            if (ReferenceEquals(info.BoxOf, uv)) return info.Box;
            var box = uv.Length > 0 ? new Vector4(uv[0].x, uv[0].y, uv[0].x, uv[0].y) : default;
            for (int i = 1; i < uv.Length; i++)
            {
                if (uv[i].x < box.x) box.x = uv[i].x; else if (uv[i].x > box.z) box.z = uv[i].x;
                if (uv[i].y < box.y) box.y = uv[i].y; else if (uv[i].y > box.w) box.w = uv[i].y;
            }
            info.BoxOf = uv;
            info.Box = box;
            return box;
        }

        /// <summary>The texture a sprite draws from now, if it has one, without asking for its atlas (read-ahead).</summary>
        public static Texture2D BoundTexture(Sprite s)
        {
            var i = Of(s);
            if (i == null) return null;
            if (i.Texture != null) return i.Texture;
            return Atlases.Bound(i, out var tex, out _, out _, out _) ? tex : null;
        }

        /// <summary>Texture coordinates (0..1, Unity orientation) of a sprite's vertices.</summary>
        /// <summary>A sprite's UVs, the game's own copy (Sprite.uv).</summary>
        public static Vector2[] Uvs(Sprite s) => (Vector2[])RenderUvs(s).Clone();

        /// <summary>
        /// A sprite's UVs for the render list: kept on its Info until its
        /// binding, texture size or mesh changes (worked out and allocated for
        /// every sprite every frame before). Callers don't change it.
        /// </summary>
        internal static Vector2[] RenderUvs(Sprite s)
        {
            var i = Of(s);
            if (i == null) return new Vector2[0];
            if (!Binding(s, out var tex, out var tr, out var u, out int settings) || tex == null) return new Vector2[i.Vertices.Length];
            // The size kept with the cache while the texture is the same file texture (two weak-table lookups
            // each for its width and height, per sprite drawn a frame).
            float w, h;
            if (i.UvCache != null && ReferenceEquals(i.UvTex, tex) && i.UvSizeVersion == Icalls.RuntimeVersion) { w = i.UvW; h = i.UvH; }
            else { w = Icalls.TextureWidth(tex); h = Icalls.TextureHeight(tex); }
            if (w <= 0 || h <= 0) return new Vector2[i.Vertices.Length];
            // Field by field (float.Equals, as Rect's and Vector4's Equals do): their Equals(object)
            // boxed the argument, an allocation per sprite drawn each frame.
            if (i.UvCache != null && ReferenceEquals(i.UvTex, tex) && i.UvSettings == settings && i.UvW == w && i.UvH == h
                && i.UvRect.x.Equals(tr.x) && i.UvRect.y.Equals(tr.y) && i.UvRect.width.Equals(tr.width) && i.UvRect.height.Equals(tr.height)
                && i.UvMap.x.Equals(u.x) && i.UvMap.y.Equals(u.y) && i.UvMap.z.Equals(u.z) && i.UvMap.w.Equals(u.w)
                && ReferenceEquals(i.UvVertices, i.Vertices))
                return i.UvCache;
            var uv = new Vector2[i.Vertices.Length];
            // Packing rotation: the sprite is stored flipped/rotated inside its packed rect.
            int rot = (settings >> 2) & 0xF;
            float cx = tr.x + tr.width * 0.5f, cy = tr.y + tr.height * 0.5f;
            for (int k = 0; k < uv.Length; k++)
            {
                float tx = i.Vertices[k].x * u.x + u.y, ty = i.Vertices[k].y * u.z + u.w;
                switch (rot)
                {
                    case 1: tx = 2 * cx - tx; break;                          // FlipHorizontal
                    case 2: ty = 2 * cy - ty; break;                          // FlipVertical
                    case 3: tx = 2 * cx - tx; ty = 2 * cy - ty; break;        // Rotate180
                    case 4: { float dx = tx - cx, dy = ty - cy; tx = cx + dy; ty = cy - dx; break; }   // Rotate90 (unverified)
                }
                uv[k] = new Vector2(tx / w, ty / h);
            }
            if (rot == 4) AssetDb.Problem("sprite packed with Rotate90 (UV mapping unverified): " + i.Name);
            i.UvCache = uv; i.UvTex = tex; i.UvRect = tr; i.UvMap = u; i.UvSettings = settings; i.UvW = w; i.UvH = h; i.UvVertices = i.Vertices;
            i.UvSizeVersion = Icalls.FixedSize(tex) ? Icalls.RuntimeVersion : -1;
            return uv;
        }

        public static Bounds LocalBounds(Info i)
        {
            if (i == null || i.Vertices.Length == 0) return default;
            Vector2 min = i.Vertices[0], max = i.Vertices[0];
            foreach (var v in i.Vertices) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
            // Unity's sprite bounds are its rect, not the tight mesh.
            float w = i.Rect.width / i.PixelsPerUnit, h = i.Rect.height / i.PixelsPerUnit;
            var center = new Vector3((0.5f - i.Pivot.x) * w, (0.5f - i.Pivot.y) * h, 0);
            return new Bounds(center, new Vector3(w, h, 0.2f));
        }
    }

    /// <summary>
    /// Late-bound SpriteAtlases. A sprite packed into an atlas that isn't
    /// included in the build asks for it by tag through
    /// SpriteAtlasManager.RequestAtlas (the game's SpriteAtlasLoader answers,
    /// loading the atlas bundle); the atlas arrives through Register.
    /// </summary>
    public static class Atlases
    {
        // Atlases are held weakly here: the game keeps those it wants (its loader's cache); held strongly
        // they could never be unloaded, nor the files they came from.
        static readonly Dictionary<string, WeakReference> byTag = new Dictionary<string, WeakReference>(StringComparer.Ordinal);
        // A sprite's binding in an atlas: what Bound reads (the render data's tree was held here before,
        // every atlas ever loaded: 10 MB of trees by Forest Follies).
        sealed class Binding
        {
            public WeakReference Atlas;
            public PPtr Texture;
            public Rect TextureRect;
            public Vector4 UvTransform;
            public int Settings;
        }
        static readonly Dictionary<string, Binding> byKey = new Dictionary<string, Binding>(StringComparer.Ordinal);
        // Bumped whenever byKey changes: a sprite's Bound result is kept until then (it read the tree each frame).
        static int version = 1;
        static readonly bool noBoundCache = Environment.GetEnvironmentVariable("U360_NO_BOUND_CACHE") == "1";
        static readonly HashSet<string> requested = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Atlases asked for (SpriteAtlasManager.atlasRequested) and not registered yet.</summary>
        public static int Outstanding => requested.Count + pending.Count;
        static readonly List<string> pending = new List<string>();
        static readonly HashSet<string> unheard = new HashSet<string>(StringComparer.Ordinal);
        static readonly bool Trace = Environment.GetEnvironmentVariable("U360_TRACE_ATLAS") == "1";

        /// <summary>A sprite was loaded or assigned: request its atlas if it isn't here.</summary>
        public static void Touch(Sprite s)
        {
            var i = Sprites.Of(s);
            if (i == null || i.Texture != null) return;
            // An atlas included in the build binds its sprites when it loads.
            if (i.IncludedAtlas != null)
            {
                // Unloaded since: the next load is a new atlas object.
                if (!(Objects.Of(i.IncludedAtlas) is NAsset ia) || ia.Destroyed) i.IncludedAtlas = AssetDb.Resolve(i.AtlasFile, i.AtlasPtr) as SpriteAtlas;
                if (i.IncludedAtlas != null && (!byKey.TryGetValue(i.RenderKey ?? "", out var cur) || cur.Atlas.Target != i.IncludedAtlas)) Register(i.IncludedAtlas);
                return;
            }
            foreach (var tag in i.AtlasTags)
                if (!Live(tag) && requested.Add(tag)) pending.Add(tag);
        }

        static bool Live(string tag) => byTag.TryGetValue(tag, out var w) && w.Target is SpriteAtlas a && Objects.Of(a) is NObject o && !o.Destroyed;

        /// <summary>Send queued atlas requests (main thread, outside object construction).</summary>
        public static void Flush()
        {
            if (pending.Count == 0) return;
            var tags = pending.ToArray();
            pending.Clear();
            foreach (var tag in tags)
            {
                if (Live(tag)) continue;
                bool heard;
                if (Trace) Log.Line($"TRACE atlas request {tag} frame {Clock.FrameCount}");
                try { heard = SpriteAtlasManager.RequestAtlas(tag); }
                catch (Exception e) { Exceptions.Report(e, null, "SpriteAtlasManager.atlasRequested"); heard = true; }
                if (!heard)
                {
                    if (unheard.Add(tag)) Log.Line("UNITY Warning: SpriteAtlasManager.atlasRequested wasn't listened to while " + tag + " requested.");
                    requested.Remove(tag);   // asked again when a sprite needs it next
                }
            }
        }

        public static void Register(SpriteAtlas atlas)
        {
            var src = (Objects.Of(atlas) as NAsset)?.Source;
            if (src == null) return;
            string tag = Tree.Str(src.Tree, "m_Tag");
            if (Trace) Log.Line($"TRACE atlas register {tag} id={Objects.Of(atlas)?.InstanceId} destroyed={Objects.Of(atlas)?.Destroyed} frame {Clock.FrameCount}");
            bool fresh = !(byTag.TryGetValue(tag, out var was) && was.Target == atlas);
            var weak = new WeakReference(atlas);
            byTag[tag] = weak;
            requested.Remove(tag);   // answered: if this atlas is unloaded later, sprites ask again
            HashSet<(int, long)> pages = fresh && Prefetch != null ? new HashSet<(int, long)>() : null;
            foreach (var e in Tree.List(src.Tree, "m_RenderDataMap"))
                if (e is List<object> pair && pair.Count == 2)
                {
                    string key = Sprites.Key(pair[0]);
                    if (key == null) continue;
                    Sprites.ReadBinding(pair[1], out var rect, out _, out var uv, out int settings);
                    var texture = Tree.Ptr(pair[1], "texture");
                    byKey[key] = new Binding { Atlas = weak, Texture = texture, TextureRect = rect, UvTransform = uv, Settings = settings };
                    version++;
                    pages?.Add((texture.FileId, texture.PathId));
                }
            // Unity's atlas load uploads its pages: the host reads them ahead (the logo's pages were read as its
            // first frames reached them, each frame waiting).
            if (pages != null)
                foreach (var (f, p) in pages)
                    if (AssetDb.Lookup(src.File, new PPtr(f, p)) is ChobObject page && page.Type == "Texture2D")
                    {
                        Prefetch(page);
                        // its record and size now (as the atlas loads), not as the first sprite drawn from it binds:
                        // that read it from the drive in the frame (Forest Follies' first visit, as its parts came
                        // into view), and kept while the atlas is (nothing else held it: the load's own unload pass
                        // let it go again)
                        if (AssetDb.Resolve(src.File, new PPtr(f, p)) is Texture t)
                        {
                            Icalls.FileSize(t);
                            atlasPages.GetOrCreateValue(atlas).Add(t);
                        }
                    }
        }

        static readonly ConditionalWeakTable<SpriteAtlas, List<Texture>> atlasPages = new ConditionalWeakTable<SpriteAtlas, List<Texture>>();

        /// <summary>The host's read-ahead of a texture an atlas the game loaded holds (the console host's), by its converted object (no Texture2D built).</summary>
        public static Action<ChobObject> Prefetch;

        /// <summary>Bindings of atlases that were destroyed (unloaded) go (AssetUnload's pass).</summary>
        public static void Prune()
        {
            var gone = new List<string>();
            foreach (var kv in byKey) if (!(kv.Value.Atlas.Target is SpriteAtlas sa) || !(Objects.Of(sa) is NAsset a) || a.Destroyed) gone.Add(kv.Key);
            foreach (var k in gone) byKey.Remove(k);
            if (gone.Count > 0) version++;
            var tags = new List<string>();
            foreach (var kv in byTag) if (!(kv.Value.Target is SpriteAtlas sa) || !(Objects.Of(sa) is NAsset a) || a.Destroyed) tags.Add(kv.Key);
            foreach (var t in tags) byTag.Remove(t);
        }

        public static bool Bound(Sprites.Info i, out Texture2D tex, out Rect textureRect, out Vector4 uvTransform, out int settings)
        {
            // Kept while the atlas table is unchanged and the atlas and texture are alive (a
            // destroyed texture is resolved again, as before).
            if (i.BoundVersion == version && !noBoundCache
                && (i.BoundAtlas == null || (Objects.Of(i.BoundAtlas) is NAsset live && !live.Destroyed))
                && (i.BoundTex == null || (Objects.Of(i.BoundTex) is NObject lt && !lt.Destroyed)))
            {
                tex = i.BoundTex; textureRect = i.BoundRect; uvTransform = i.BoundUv; settings = i.BoundSettings;
                return tex != null;
            }
            tex = null; textureRect = default; uvTransform = default; settings = 0;
            i.BoundVersion = version; i.BoundAtlas = null; i.BoundTex = null;
            if (i.RenderKey == null || !byKey.TryGetValue(i.RenderKey, out var b)) return false;
            if (!(b.Atlas.Target is SpriteAtlas atlas) || !(Objects.Of(atlas) is NAsset a) || a.Destroyed) { i.BoundVersion = 0; return false; }
            tex = AssetDb.Resolve(a.Source.File, b.Texture) as Texture2D;
            textureRect = b.TextureRect; uvTransform = b.UvTransform; settings = b.Settings;
            i.BoundAtlas = atlas; i.BoundTex = tex; i.BoundRect = textureRect; i.BoundUv = uvTransform; i.BoundSettings = settings;
            return tex != null;
        }

        public static string Tag(SpriteAtlas a) => Tree.Str((Objects.Of(a) as NAsset)?.Source?.Tree, "m_Tag");

        public static List<Sprite> Packed(SpriteAtlas a)
        {
            var list = new List<Sprite>();
            var src = (Objects.Of(a) as NAsset)?.Source;
            if (src == null) return list;
            foreach (var p in Tree.List(src.Tree, "m_PackedSprites"))
                if (p is PPtr pp && AssetDb.Resolve(src.File, pp) is Sprite s) list.Add(s);
            return list;
        }
    }

    /// <summary>Material property state (from the asset's saved properties, then set at run time).</summary>
    public sealed class MaterialState
    {
        public Shader Shader;
        public readonly Dictionary<int, float> Floats = new Dictionary<int, float>();
        public readonly Dictionary<int, Vector4> Vectors = new Dictionary<int, Vector4>();   // colors and vectors
        public readonly Dictionary<int, Texture> Textures = new Dictionary<int, Texture>();
        public readonly Dictionary<int, Vector4> TexST = new Dictionary<int, Vector4>();     // scale xy, offset zw
        public readonly List<string> Keywords = new List<string>();
        public readonly Dictionary<int, Matrix4x4> Matrices = new Dictionary<int, Matrix4x4>();
        public int RenderQueue = -1;
        /// <summary>Bumped by keyword and matrix changes (render caches key on it).</summary>
        public int Version;
        /// <summary>Scene3D's render queue for it, kept while Version and Shader stay (string tests per draw a frame).</summary>
        public int QueueCached, QueueKeyVersion = -1;
        public Shader QueueKeyShader;
        /// <summary>The console host's draw flags for it (ConsoleHost3D), kept the same way.</summary>
        public int HostFlags, HostFlagsVersion = -1;
        public Shader HostFlagsShader;

        static readonly ConditionalWeakTable<Material, MaterialState> states = new ConditionalWeakTable<Material, MaterialState>();

        public static MaterialState Of(Material m)
        {
            if (m == null) return null;
            if (states.TryGetValue(m, out var s)) return s;
            s = new MaterialState();
            var src = (Objects.Of(m) as NAsset)?.Source;
            if (src != null) s.LoadFrom(src);
            states.Add(m, s);
            return s;
        }

        /// <summary>Bumped when a material's state is replaced (caches of MaterialState.Of results check it).</summary>
        public static int Replaced;
        public static void Set(Material m, MaterialState s) { states.Remove(m); states.Add(m, s); Replaced++; }

        void LoadFrom(ChobObject co)
        {
            var t = co.Tree;
            Shader = AssetDb.Resolve(co.File, Tree.Ptr(t, "m_Shader")) as Shader;
            RenderQueue = (int)Tree.Int(t, "m_CustomRenderQueue", -1);
            foreach (var k in (Tree.Str(t, "m_ShaderKeywords") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) Keywords.Add(k);
            // Unity 2021+: the material's keywords as two lists
            foreach (var k in Tree.List(t, "m_ValidKeywords")) if (k is string ks && !Keywords.Contains(ks)) Keywords.Add(ks);
            // m_InvalidKeywords: ones the material's shader doesn't declare (kept from an earlier shader). Unity's built-in
            // shaders, drawn here by their names, never see them: the slot's sparkles (Sprites/Default) carried a stray
            // _ALPHATEST_ON and were cut at _Cutoff 1 (rp11). The game's own shaders keep them (the port reads their looks
            // partly from these: the charm modifiers' CUTOUT).
            string shaderName = Shader != null ? Objects.Of(Shader)?.Name ?? "" : "";
            bool builtin = shaderName.StartsWith("Sprites/", StringComparison.Ordinal) || shaderName.StartsWith("UI/", StringComparison.Ordinal)
                || shaderName.StartsWith("Particles/", StringComparison.Ordinal) || shaderName.StartsWith("Legacy Shaders/", StringComparison.Ordinal)
                || shaderName.StartsWith("Unlit/", StringComparison.Ordinal) || shaderName.StartsWith("Standard", StringComparison.Ordinal)
                || shaderName.StartsWith("TextMeshPro", StringComparison.Ordinal) || shaderName.StartsWith("Mobile/", StringComparison.Ordinal);
            if (!builtin)
                foreach (var k in Tree.List(t, "m_InvalidKeywords")) if (k is string ks && !Keywords.Contains(ks)) Keywords.Add(ks);
            foreach (var e in Tree.List(Tree.Get(t, "m_SavedProperties"), "m_Ints"))
                if (e is List<object> p && p.Count == 2 && p[0] is string name)
                    Floats[ShaderProps.Id(name)] = p[1] switch { long l => l, int i => i, float f => f, _ => 0f };
            var sp = Tree.Get(t, "m_SavedProperties");
            foreach (var e in Tree.List(sp, "m_TexEnvs"))
                if (e is List<object> p && p.Count == 2 && p[0] is string name)
                {
                    int id = ShaderProps.Id(name);
                    Textures[id] = AssetDb.Resolve(co.File, Tree.Ptr(p[1], "m_Texture")) as Texture;
                    var sc = Tree.Vec2(p[1], "m_Scale"); var of = Tree.Vec2(p[1], "m_Offset");
                    TexST[id] = new Vector4(sc.x, sc.y, of.x, of.y);
                }
            foreach (var e in Tree.List(sp, "m_Floats"))
                if (e is List<object> p && p.Count == 2 && p[0] is string name)
                    Floats[ShaderProps.Id(name)] = p[1] switch { float f => f, double d => (float)d, long l => l, _ => 0f };
            foreach (var e in Tree.List(sp, "m_Colors"))
                if (e is List<object> p && p.Count == 2 && p[0] is string name)
                    Vectors[ShaderProps.Id(name)] = new Vector4(Tree.Float(p[1], "r"), Tree.Float(p[1], "g"), Tree.Float(p[1], "b"), Tree.Float(p[1], "a"));
        }

        public MaterialState Clone()
        {
            var c = new MaterialState { Shader = Shader, RenderQueue = RenderQueue };
            foreach (var kv in Floats) c.Floats[kv.Key] = kv.Value;
            foreach (var kv in Vectors) c.Vectors[kv.Key] = kv.Value;
            foreach (var kv in Textures) c.Textures[kv.Key] = kv.Value;
            foreach (var kv in TexST) c.TexST[kv.Key] = kv.Value;
            c.Keywords.AddRange(Keywords);
            return c;
        }

        public bool Has(int id) => Floats.ContainsKey(id) || Vectors.ContainsKey(id) || Textures.ContainsKey(id) || ShaderDeclares(id);

        // The shaders ship as name-only stubs, so the built-in UI shaders' property
        // blocks are listed here (UGUI's masking checks HasProperty("_Stencil") etc.).
        static readonly HashSet<int> uiProps = new HashSet<int>();
        bool ShaderDeclares(int id)
        {
            string n = Objects.Of(Shader)?.Name;
            if (n == null || !n.StartsWith("UI/", StringComparison.Ordinal)) return false;
            if (uiProps.Count == 0)
                foreach (var p in new[] { "_MainTex", "_Color", "_StencilComp", "_Stencil", "_StencilOp", "_StencilWriteMask", "_StencilReadMask", "_ColorMask", "_ClipRect", "_UseUIAlphaClip" })
                    uiProps.Add(ShaderProps.Id(p));
            return uiProps.Contains(id);
        }
    }

    /// <summary>Shader property names and ids (Shader.PropertyToID), global shader state.</summary>
    public static class ShaderProps
    {
        static readonly Dictionary<string, int> ids = new Dictionary<string, int>(StringComparer.Ordinal);
        static readonly List<string> names = new List<string>();
        public static readonly MaterialState Globals = new MaterialState();

        public static int Id(string name)
        {
            name = name ?? "";
            if (ids.TryGetValue(name, out int id)) return id;
            id = names.Count;
            names.Add(name);
            ids[name] = id;
            return id;
        }

        public static string Name(int id) => id >= 0 && id < names.Count ? names[id] : "";
    }

    public static partial class Icalls
    {
        // ------------------------------------------------------------ Camera

        static NCamera Cam(Camera c) => Objects.Of(c) as NCamera;



        /// <summary>Enabled cameras in active GameObjects, in creation order (Unity's list).</summary>
        /// <summary>The enabled cameras on active GameObjects, in creation order (a list of its own: callers keep or sort it).</summary>
        public static List<NCamera> LiveCameras()
        {
            var list = new List<NCamera>();
            foreach (var c in Typed.Cameras)
                if (c.Enabled && c.GameObject != null && c.GameObject.ActiveInHierarchy) list.Add(c);
            return list;
        }


        // ------------------------------------------------------------ Renderer

        static NRenderer Rend(Renderer r) => Objects.Of(r) as NRenderer;

        static Material InstanceMaterial(Material m)
        {
            var copy = Lifecycle.NewManaged<Material>();
            Objects.Register(copy, new NObject(), (Objects.Of(m)?.Name ?? "") + " (Instance)");
            MaterialState.Set(copy, MaterialState.Of(m).Clone());
            return copy;
        }
        public static void UnityEngine_Renderer__get_bounds_Injected(IntPtr selfPtr, out Bounds ret)
        {
            var self = Bind.Obj<Renderer>(selfPtr);
            ret = default;
            if (Objects.Of(self) is NSpriteRenderer sr && sr.Sprite != null)
            {
                var lb = Sprites.LocalBounds(Sprites.Of(sr.Sprite));
                ret = TransformBounds(sr.GameObject.Transform.LocalToWorld, lb);
            }
            // A skinned mesh's m_AABB in its root bone's space (the renderer's without one), a mesh's own box in the
            // renderer's: their world boxes. CloverPit sizes a charm for its unlock and trigger animations by 1 / the
            // box's largest side; a zero box made it infinitely large and invisible (rp06's new-charm unlocks).
            else if (Objects.Of(self) is NSkinnedMeshRenderer sk)
            {
                var lb = sk.LocalBounds;
                if (lb.extents == Vector3.zero && MeshData.Of(sk.Mesh) is MeshData skd) lb = skd.Bounds;
                var frame = sk.RootBone != null && Objects.Of(sk.RootBone) is NTransform rb ? rb.LocalToWorld : sk.GameObject.Transform.LocalToWorld;
                ret = TransformBounds(frame, lb);
            }
            else if (Objects.Of(self) is NRenderer nr && nr.GameObject != null)
            {
                NMeshFilter mf = null;
                foreach (var c in nr.GameObject.Components) if (c is NMeshFilter f) { mf = f; break; }
                if (mf?.Data is MeshData md) ret = TransformBounds(nr.GameObject.Transform.LocalToWorld, md.Bounds);
                else ret = new Bounds(nr.GameObject.Transform.Position, Vector3.zero);
            }
            else if (Objects.Comp(self) is NComponent c) ret = new Bounds(c.GameObject.Transform.Position, Vector3.zero);
        }
        static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            var c = m.MultiplyPoint3x4(b.center);
            var e = b.extents;
            var ext = new Vector3(
                Math.Abs(m.m00) * e.x + Math.Abs(m.m01) * e.y + Math.Abs(m.m02) * e.z,
                Math.Abs(m.m10) * e.x + Math.Abs(m.m11) * e.y + Math.Abs(m.m12) * e.z,
                Math.Abs(m.m20) * e.x + Math.Abs(m.m21) * e.y + Math.Abs(m.m22) * e.z);
            return new Bounds(c, ext * 2f);
        }
        public static void UnityEngine_Renderer__get_localToWorldMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = (Objects.At(self) as NComponent)?.GameObject.Transform.LocalToWorld ?? Matrix4x4.identity;
        public static void UnityEngine_Renderer__get_worldToLocalMatrix_Injected(IntPtr selfPtr, out Matrix4x4 ret)
        {
            ret = Matrix4x4.identity;
            var c = Objects.At(selfPtr) as NComponent;
            if (c != null) MathX.Invert(c.GameObject.Transform.LocalToWorld, out ret);
        }

        // ------------------------------------------------------------ SpriteRenderer

        static NSpriteRenderer SR(SpriteRenderer r) => Objects.Of(r) as NSpriteRenderer;


        // ------------------------------------------------------------ SpriteMask

        static NSpriteMask SM(SpriteMask m) => Objects.Of(m) as NSpriteMask;
        static int LayerId(int index) => index >= 0 && index < SortingLayers.Layers.Count ? SortingLayers.Layers[index].id : 0;


        // ------------------------------------------------------------ MeshFilter

        static NMeshFilter MF(MeshFilter f) => Objects.Of(f) as NMeshFilter;


        // ------------------------------------------------------------ Sprite




        // ------------------------------------------------------------ SpriteAtlas

        // SpriteAtlas.GetSprite(s) returns clones of the packed sprites.
        static Sprite CloneSprite(Sprite s)
        {
            var c = Lifecycle.NewManaged<Sprite>();
            Objects.Register(c, new NAsset { Source = (Objects.Of(s) as NAsset)?.Source }, (Objects.Of(s)?.Name ?? "") + "(Clone)");
            // the original's info, as an instantiated sprite's (Lifecycle): worked out again from the tree at the clone's
            // first draw, the tree was let go by then and read from the drive (the map's atlas sprites, five reads
            // as each visit began)
            Sprites.Set(c, Sprites.Of(s));
            return c;
        }

        // ------------------------------------------------------------ Texture

        static readonly ConditionalWeakTable<Texture, int[]> runtimeTextures = new ConditionalWeakTable<Texture, int[]>();

        // A converted texture's size, read from its tree once: the tree goes under the parsed-tree budget, and
        // reading it again as a sprite first bound to the texture read its block from the drive in that frame
        // (Forest Follies' first visit, eight times as its parts came into view). Filled at load (FileSize: the
        // atlases' pages as they register, the warm-up's sprites' textures).
        static readonly ConditionalWeakTable<Texture, int[]> fileSizes = new ConditionalWeakTable<Texture, int[]>();

        internal static int[] FileSize(Texture t)
        {
            if (fileSizes.TryGetValue(t, out var s)) return s;
            var tree = (Objects.Of(t) as NAsset)?.Source?.Tree;
            s = new[] { (int)Tree.Int(tree, "m_Width"), (int)Tree.Int(tree, "m_Height") };
            if (tree != null) fileSizes.AddOrUpdate(t, s);
            return s;
        }

        /// <summary>
        /// Whether a texture samples its nearest texel (FilterMode.Point): a script's filterMode (RenderingMaster's
        /// render texture), else the asset's import setting (562 of CloverPit's 613 textures), else bilinear.
        /// </summary>
        public static bool PointFiltered(Texture t)
        {
            var no = Objects.Of(t);
            if (no == null) return false;
            if (no.Filter < 0)
            {
                // worked out once (the set_filterMode icall resets it): ~300 draws ask every frame
                if (Props.TryGet<FilterMode>(t, "filterMode", out var fm)) no.Filter = (sbyte)(fm == FilterMode.Point ? 1 : 0);
                else
                {
                    var tree = (no as NAsset)?.Source?.Tree;
                    no.Filter = (sbyte)(tree != null && Tree.Int(Tree.Get(tree, "m_TextureSettings"), "m_FilterMode", 1) == 0 ? 1 : 0);
                }
            }
            return no.Filter == 1;
        }

        /// <summary>
        /// A texture's wrap modes for 3D meshes: bit 0 U repeats, bit 1 V repeats (Unity's Repeat and Mirror; Clamp and
        /// MirrorOnce clamp). A script's wrapMode, else the asset's m_TextureSettings; render textures clamp, other
        /// textures made at run time repeat (Unity's defaults). Cached on NObject.Wrap.
        /// </summary>
        public static int RepeatBits(Texture t)
        {
            var no = Objects.Of(t);
            if (no == null) return 0;
            if (no.Wrap < 0)
            {
                static bool Repeats(TextureWrapMode m) => m == TextureWrapMode.Repeat || m == TextureWrapMode.Mirror;
                int bits;
                if (Props.TryGet<TextureWrapMode>(t, "wrapMode", out var wm)) bits = Repeats(wm) ? 3 : 0;
                else
                {
                    var ts = Tree.Get((no as NAsset)?.Source?.Tree, "m_TextureSettings");
                    if (ts != null) bits = (Repeats((TextureWrapMode)Tree.Int(ts, "m_WrapU")) ? 1 : 0) | (Repeats((TextureWrapMode)Tree.Int(ts, "m_WrapV")) ? 2 : 0);
                    else bits = t is RenderTexture ? 0 : 3;
                }
                no.Wrap = (sbyte)bits;
            }
            return no.Wrap;
        }

        public static int TextureWidth(Texture t)
        {
            if (t == null) return 0;
            if (t is RenderTexture rt) return RtWidth(rt);
            if (runtimeTextures.TryGetValue(t, out var d)) return d[0];
            return FileSize(t)[0];
        }
        public static int TextureHeight(Texture t)
        {
            if (t == null) return 0;
            if (t is RenderTexture rt) return RtHeight(rt);
            if (runtimeTextures.TryGetValue(t, out var d)) return d[1];
            return FileSize(t)[1];
        }
        public static void RuntimeTexture(Texture t, int w, int h, int format) { runtimeTextures.Remove(t); runtimeTextures.Add(t, new[] { w, h, format }); RuntimeVersion++; }
        /// <summary>Changes whenever a texture gets a run-time size (Sprites.RenderUvs keeps a file texture's size until then).</summary>
        public static int RuntimeVersion;
        /// <summary>The texture's size is its file's: not a render texture or one sized at run time.</summary>
        public static bool FixedSize(Texture t) => t != null && !(t is RenderTexture) && !runtimeTextures.TryGetValue(t, out _);


        // Render textures' sizes: set by scripts and temporaries (Effects.GetTemporary), else the asset's.



        static Texture2D white, black;
        static Texture2D SolidTexture(string name, byte v, byte a)
        {
            var t = Lifecycle.NewManaged<Texture2D>();
            Objects.Register(t, new NAsset(), name, persistent: true);
            RuntimeTexture(t, 4, 4, (int)TextureFormat.RGBA32);
            var px = new byte[4 * 4 * 4];
            for (int i = 0; i < 16; i++) { px[i * 4] = v; px[i * 4 + 1] = v; px[i * 4 + 2] = v; px[i * 4 + 3] = a; }
            RuntimePixels.Set(t, px, 4, 4, 4, 1);
            return t;
        }

        // UI.Image geometry helpers (Sprites.DataUtility).

        // ------------------------------------------------------------ Material / Shader

        public static void UnityEngine_Shader__SetGlobalFloatImpl(int nameID, float value) => ShaderProps.Globals.Floats[nameID] = value;
        public static void UnityEngine_Shader__SetGlobalIntImpl(int nameID, int value) => ShaderProps.Globals.Floats[nameID] = value;
        public static float UnityEngine_Shader__GetGlobalFloatImpl(int nameID) => ShaderProps.Globals.Floats.TryGetValue(nameID, out var v) ? v : 0f;
        public static int UnityEngine_Shader__GetGlobalIntImpl(int nameID) => (int)UnityEngine_Shader__GetGlobalFloatImpl(nameID);

        static MaterialState Mat(Material m) => MaterialState.Of(m);

        /// <summary>QualitySettings.vSyncCount: kept for the presenter (the console presents at vblank anyway).</summary>
        public static int VSyncCount = 1;
        public static int UnityEngine_QualitySettings__get_vSyncCount() => VSyncCount;
        public static void UnityEngine_QualitySettings__set_vSyncCount(int value) => VSyncCount = value;

    }

    /// <summary>TagManager sorting layers: id -> order.</summary>
    public static class SortingLayers
    {
        public static readonly List<(string name, int id)> Layers = new List<(string, int)> { ("Default", 0) };

        public static int Index(int id)
        {
            for (int i = 0; i < Layers.Count; i++) if (Layers[i].id == id) return i;
            return -1;
        }
        public static string Name(int id) { int i = Index(id); return i >= 0 ? Layers[i].name : ""; }
        public static bool TryId(string name, out int id)
        {
            foreach (var l in Layers) if (l.name == name) { id = l.id; return true; }
            id = 0;
            return false;
        }
    }

    /// <summary>Shader.Find over the shaders the build ships (name-only stubs from the converter).</summary>
    public static class Shaders
    {
        static Dictionary<string, (ChobFile file, long pathId)> index;
        static readonly string[] files = { "globalgamemanagers.assets", "resources.assets", "unity default resources", "unity_builtin_extra" };

        public static Shader Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (index == null)
            {
                index = new Dictionary<string, (ChobFile, long)>(StringComparer.Ordinal);
                foreach (var fn in files)
                {
                    var f = AssetDb.File(fn);
                    if (f == null) continue;
                    foreach (var o in f.Ordered)
                        if (o.Type == "Shader")
                        {
                            string n = Tree.Str(o.Tree, "m_Name");
                            if (n.Length > 0 && !index.ContainsKey(n)) index[n] = (f, o.PathId);
                        }
                }
            }
            if (!index.TryGetValue(name, out var e)) return null;
            return AssetDb.Resolve(e.file, new PPtr(0, e.pathId)) as Shader;
        }
    
    }
}
