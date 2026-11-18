using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.U2D;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static void L_UnityEngine_Camera__INTERNAL_get_rect(Camera self, out Rect value) => value = Cam(self)?.Rect ?? new Rect(0, 0, 1, 1);

        public static void L_UnityEngine_Camera__INTERNAL_set_rect(Camera self, ref Rect value) { var c = Cam(self); if (c != null) c.Rect = value; }

        public static void L_UnityEngine_Camera__INTERNAL_get_pixelRect(Camera self, out Rect value) => value = Cam(self)?.PixelRect ?? default;

        public static void L_UnityEngine_Camera__INTERNAL_set_pixelRect(Camera self, ref Rect value)
        {
            var c = Cam(self);
            if (c == null) return;
            float w = ScreenWidth, h = ScreenHeight;
            c.Rect = new Rect(value.x / w, value.y / h, value.width / w, value.height / h);
        }

        public static int L_UnityEngine_Camera__get_pixelWidth(Camera self) => (int)(Cam(self)?.PixelRect.width ?? 0);

        public static int L_UnityEngine_Camera__get_pixelHeight(Camera self) => (int)(Cam(self)?.PixelRect.height ?? 0);

        public static int L_UnityEngine_Camera__get_scaledPixelWidth(Camera self) => L_UnityEngine_Camera__get_pixelWidth(self);

        public static int L_UnityEngine_Camera__get_scaledPixelHeight(Camera self) => L_UnityEngine_Camera__get_pixelHeight(self);

        public static float L_UnityEngine_Camera__get_aspect(Camera self) => Cam(self)?.Aspect ?? 1f;

        public static void L_UnityEngine_Camera__set_aspect(Camera self, float value) { var c = Cam(self); if (c != null) c.AspectOverride = value; }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ResetAspect(Camera self) { var c = Cam(self); if (c != null) c.AspectOverride = null; }

        public static CameraClearFlags L_UnityEngine_Camera__get_clearFlags(Camera self) => Cam(self)?.ClearFlags ?? CameraClearFlags.Skybox;

        public static void L_UnityEngine_Camera__set_clearFlags(Camera self, CameraClearFlags value) { var c = Cam(self); if (c != null) c.ClearFlags = value; }

        public static void L_UnityEngine_Camera__INTERNAL_get_backgroundColor(Camera self, out Color value) => value = Cam(self)?.Background ?? default;

        public static void L_UnityEngine_Camera__INTERNAL_set_backgroundColor(Camera self, ref Color value) { var c = Cam(self); if (c != null) c.Background = value; }

        public static bool L_UnityEngine_Camera__get_orthographic(Camera self) => Cam(self)?.Ortho ?? false;

        public static void L_UnityEngine_Camera__set_orthographic(Camera self, bool value) { var c = Cam(self); if (c != null) c.Ortho = value; }

        public static float L_UnityEngine_Camera__get_orthographicSize(Camera self) => Cam(self)?.OrthoSize ?? 5f;

        public static void L_UnityEngine_Camera__set_orthographicSize(Camera self, float value) { var c = Cam(self); if (c != null) c.OrthoSize = value; }

        public static float L_UnityEngine_Camera__get_fieldOfView(Camera self) => Cam(self)?.Fov ?? 60f;

        public static void L_UnityEngine_Camera__set_fieldOfView(Camera self, float value) { var c = Cam(self); if (c != null) c.Fov = value; }

        public static float L_UnityEngine_Camera__get_nearClipPlane(Camera self) => Cam(self)?.Near ?? 0.3f;

        public static void L_UnityEngine_Camera__set_nearClipPlane(Camera self, float value) { var c = Cam(self); if (c != null) c.Near = value; }

        public static float L_UnityEngine_Camera__get_farClipPlane(Camera self) => Cam(self)?.Far ?? 1000f;

        public static void L_UnityEngine_Camera__set_farClipPlane(Camera self, float value) { var c = Cam(self); if (c != null) c.Far = value; }

        public static float L_UnityEngine_Camera__get_depth(Camera self) => Cam(self)?.Depth ?? 0f;

        public static void L_UnityEngine_Camera__set_depth(Camera self, float value) { var c = Cam(self); if (c != null) c.Depth = value; }

        public static int L_UnityEngine_Camera__get_cullingMask(Camera self) => Cam(self)?.CullingMask ?? -1;

        public static void L_UnityEngine_Camera__set_cullingMask(Camera self, int value) { var c = Cam(self); if (c != null) c.CullingMask = value; }

        public static RenderTexture L_UnityEngine_Camera__get_targetTexture(Camera self) => Cam(self)?.Target;

        public static void L_UnityEngine_Camera__set_targetTexture(Camera self, RenderTexture value) { var c = Cam(self); if (c != null) c.Target = value; }

        public static void L_UnityEngine_Camera__INTERNAL_get_worldToCameraMatrix(Camera self, out Matrix4x4 value) => value = Cam(self)?.WorldToCamera ?? Matrix4x4.identity;

        public static void L_UnityEngine_Camera__INTERNAL_get_projectionMatrix(Camera self, out Matrix4x4 value) => value = Cam(self)?.Projection ?? Matrix4x4.identity;

        public static void L_UnityEngine_Camera__INTERNAL_get_cameraToWorldMatrix(Camera self, out Matrix4x4 value)
        {
            value = Matrix4x4.identity;
            var c = Cam(self);
            if (c != null) MathX.Invert(c.WorldToCamera, out value);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_WorldToViewportPoint(Camera self, ref Vector3 position, out Vector3 value)
            => value = Cam(self)?.WorldToViewport(position) ?? default;

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ViewportToWorldPoint(Camera self, ref Vector3 position, out Vector3 value)
            => value = Cam(self)?.ViewportToWorld(position) ?? default;

        public static void L_UnityEngine_Camera__INTERNAL_CALL_WorldToScreenPoint(Camera self, ref Vector3 position, out Vector3 value)
        {
            var c = Cam(self);
            if (c == null) { value = default; return; }
            var v = c.WorldToViewport(position);
            var p = c.PixelRect;
            value = new Vector3(p.x + v.x * p.width, p.y + v.y * p.height, v.z);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ScreenToWorldPoint(Camera self, ref Vector3 position, out Vector3 value)
        {
            var c = Cam(self);
            if (c == null) { value = default; return; }
            var p = c.PixelRect;
            var vp = new Vector3(p.width > 0 ? (position.x - p.x) / p.width : 0, p.height > 0 ? (position.y - p.y) / p.height : 0, position.z);
            value = c.ViewportToWorld(vp);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ViewportToScreenPoint(Camera self, ref Vector3 position, out Vector3 value)
        {
            var p = Cam(self)?.PixelRect ?? default;
            value = new Vector3(p.x + position.x * p.width, p.y + position.y * p.height, position.z);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ScreenToViewportPoint(Camera self, ref Vector3 position, out Vector3 value)
        {
            var p = Cam(self)?.PixelRect ?? default;
            value = new Vector3(p.width > 0 ? (position.x - p.x) / p.width : 0, p.height > 0 ? (position.y - p.y) / p.height : 0, position.z);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ScreenPointToRay(Camera self, ref Vector3 position, out Ray value)
        {
            var c = Cam(self);
            if (c == null) { value = default; return; }
            var p = c.PixelRect;
            float vx = p.width > 0 ? (position.x - p.x) / p.width : 0, vy = p.height > 0 ? (position.y - p.y) / p.height : 0;
            var a = c.ViewportToWorld(new Vector3(vx, vy, c.Near));
            var b = c.ViewportToWorld(new Vector3(vx, vy, c.Near + 1f));
            value = new Ray(a, (b - a).normalized);
        }

        public static void L_UnityEngine_Camera__INTERNAL_CALL_ViewportPointToRay(Camera self, ref Vector3 position, out Ray value)
        {
            var c = Cam(self);
            if (c == null) { value = default; return; }
            var a = c.ViewportToWorld(new Vector3(position.x, position.y, c.Near));
            var b = c.ViewportToWorld(new Vector3(position.x, position.y, c.Near + 1f));
            value = new Ray(a, (b - a).normalized);
        }

        public static Camera L_UnityEngine_Camera__get_main()
        {
            // No list: game code asks for Camera.main many times a frame.
            foreach (var c in Typed.Cameras)
                if (c.Enabled && c.GameObject != null && c.GameObject.ActiveInHierarchy && c.GameObject.Tag == "MainCamera") return (Camera)c.Managed;
            return null;
        }

        public static Camera L_UnityEngine_Camera__get_current() => RenderList.Current;

        public static int L_UnityEngine_Camera__get_allCamerasCount() => LiveCameras().Count;

        public static Camera[] L_UnityEngine_Camera__get_allCameras() => LiveCameras().ConvertAll(c => (Camera)c.Managed).ToArray();

        public static int L_UnityEngine_Camera__GetAllCameras(Camera[] cameras)
        {
            var live = LiveCameras();
            int n = Math.Min(live.Count, cameras?.Length ?? 0);
            for (int i = 0; i < n; i++) cameras[i] = (Camera)live[i].Managed;
            return n;
        }

        public static void L_UnityEngine_Camera__CopyFrom(Camera self, Camera other)
        {
            var d = Cam(self); var s = Cam(other);
            if (d != null && s != null) d.CopyFrom(s, null);
        }

        public static void L_UnityEngine_Camera__Render(Camera self) { }

        public static bool L_UnityEngine_Renderer__get_enabled(Renderer self) => Objects.Comp(self)?.Enabled ?? false;

        public static void L_UnityEngine_Renderer__set_enabled(Renderer self, bool value) { var c = Objects.Comp(self); if (c != null) c.Enabled = value; }

        public static bool L_UnityEngine_Renderer__get_isVisible(Renderer self) => RenderList.IsVisible(Rend(self));

        public static int L_UnityEngine_Renderer__get_sortingOrder(Renderer self) => Rend(self)?.SortingOrder ?? 0;

        public static void L_UnityEngine_Renderer__set_sortingOrder(Renderer self, int value) { var r = Rend(self); if (r != null) r.SortingOrder = (short)value; }

        public static int L_UnityEngine_Renderer__get_sortingLayerID(Renderer self) => Rend(self)?.SortingLayerID ?? 0;

        public static void L_UnityEngine_Renderer__set_sortingLayerID(Renderer self, int value)
        {
            var r = Rend(self);
            if (r != null && SortingLayers.Index(value) >= 0) r.SortingLayerID = value;
        }

        public static string L_UnityEngine_Renderer__get_sortingLayerName(Renderer self) => SortingLayers.Name(Rend(self)?.SortingLayerID ?? 0);

        public static void L_UnityEngine_Renderer__set_sortingLayerName(Renderer self, string value)
        {
            var r = Rend(self);
            if (r != null && SortingLayers.TryId(value, out int id)) r.SortingLayerID = id;
        }

        public static Material L_UnityEngine_Renderer__GetSharedMaterial(Renderer self)
        {
            var r = Rend(self);
            return r != null && r.Materials.Length > 0 ? r.Materials[0] : null;
        }

        public static Material[] L_UnityEngine_Renderer__GetSharedMaterialArray(Renderer self) => (Material[])(Rend(self)?.Materials.Clone() ?? new Material[0]);

        public static void L_UnityEngine_Renderer__SetMaterial(Renderer self, Material m)
        {
            var r = Rend(self);
            if (r == null) return;
            if (r.Materials.Length == 0) { r.Materials = new Material[1]; r.Instanced = new bool[1]; }
            r.Materials[0] = m; r.Instanced[0] = false;
        }

        public static void L_UnityEngine_Renderer__SetMaterialArrayImpl(Renderer self, Material[] m)
        {
            var r = Rend(self);
            if (r == null) return;
            r.Materials = (Material[])(m?.Clone() ?? new Material[0]);
            r.Instanced = new bool[r.Materials.Length];
        }

        public static Material L_UnityEngine_Renderer__GetMaterial(Renderer self)
        {
            var r = Rend(self);
            if (r == null || r.Materials.Length == 0 || r.Materials[0] == null) return null;
            if (!r.Instanced[0]) { r.Materials[0] = InstanceMaterial(r.Materials[0]); r.Instanced[0] = true; }
            return r.Materials[0];
        }

        public static Material[] L_UnityEngine_Renderer__GetMaterialArray(Renderer self)
        {
            var r = Rend(self);
            if (r == null) return new Material[0];
            for (int i = 0; i < r.Materials.Length; i++)
                if (r.Materials[i] != null && !r.Instanced[i]) { r.Materials[i] = InstanceMaterial(r.Materials[i]); r.Instanced[i] = true; }
            return (Material[])r.Materials.Clone();
        }

        public static Sprite L_UnityEngine_SpriteRenderer__GetSprite_INTERNAL(SpriteRenderer self) => SR(self)?.Sprite;

        public static void L_UnityEngine_SpriteRenderer__SetSprite_INTERNAL(SpriteRenderer self, Sprite sprite)
        {
            var r = SR(self);
            if (r == null) return;
            r.Sprite = sprite;
            if (sprite != null) Atlases.Touch(sprite);
        }

        public static void L_UnityEngine_SpriteRenderer__INTERNAL_get_color(SpriteRenderer self, out Color value) => value = SR(self)?.Color ?? Color.white;

        public static void L_UnityEngine_SpriteRenderer__INTERNAL_set_color(SpriteRenderer self, ref Color value) { var r = SR(self); if (r != null) r.Color = value; }

        public static bool L_UnityEngine_SpriteRenderer__get_flipX(SpriteRenderer self) => SR(self)?.FlipX ?? false;

        public static void L_UnityEngine_SpriteRenderer__set_flipX(SpriteRenderer self, bool value) { var r = SR(self); if (r != null) r.FlipX = value; }

        public static bool L_UnityEngine_SpriteRenderer__get_flipY(SpriteRenderer self) => SR(self)?.FlipY ?? false;

        public static void L_UnityEngine_SpriteRenderer__set_flipY(SpriteRenderer self, bool value) { var r = SR(self); if (r != null) r.FlipY = value; }

        public static SpriteDrawMode L_UnityEngine_SpriteRenderer__get_drawMode(SpriteRenderer self) => SR(self)?.DrawMode ?? 0;

        public static void L_UnityEngine_SpriteRenderer__set_drawMode(SpriteRenderer self, SpriteDrawMode value) { var r = SR(self); if (r != null) r.DrawMode = value; }

        public static void L_UnityEngine_SpriteRenderer__INTERNAL_get_size(SpriteRenderer self, out Vector2 value) => value = SR(self)?.Size ?? Vector2.one;

        public static void L_UnityEngine_SpriteRenderer__INTERNAL_set_size(SpriteRenderer self, ref Vector2 value) { var r = SR(self); if (r != null) r.Size = value; }

        public static SpriteMaskInteraction L_UnityEngine_SpriteRenderer__get_maskInteraction(SpriteRenderer self) => SR(self)?.MaskInteraction ?? 0;

        public static void L_UnityEngine_SpriteRenderer__set_maskInteraction(SpriteRenderer self, SpriteMaskInteraction value) { var r = SR(self); if (r != null) r.MaskInteraction = value; }

        public static SpriteTileMode L_UnityEngine_SpriteRenderer__get_tileMode(SpriteRenderer self) => SR(self)?.TileMode ?? 0;

        public static void L_UnityEngine_SpriteRenderer__set_tileMode(SpriteRenderer self, SpriteTileMode value) { var r = SR(self); if (r != null) r.TileMode = value; }

        public static float L_UnityEngine_SpriteRenderer__get_adaptiveModeThreshold(SpriteRenderer self) => SR(self)?.AdaptiveThreshold ?? 0.5f;

        public static void L_UnityEngine_SpriteRenderer__set_adaptiveModeThreshold(SpriteRenderer self, float value) { var r = SR(self); if (r != null) r.AdaptiveThreshold = value; }

        public static bool L_UnityEngine_SpriteRenderer__get_shouldSupportTiling(SpriteRenderer self) => (SR(self)?.DrawMode ?? 0) != SpriteDrawMode.Simple;

        public static void L_UnityEngine_SpriteRenderer__INTERNAL_CALL_GetSpriteBounds(SpriteRenderer self, out Bounds value)
            => value = Sprites.LocalBounds(Sprites.Of(SR(self)?.Sprite));

        public static Sprite L_UnityEngine_SpriteMask__get_sprite(SpriteMask self) => SM(self)?.Sprite;

        public static void L_UnityEngine_SpriteMask__set_sprite(SpriteMask self, Sprite value)
        {
            var m = SM(self);
            if (m == null) return;
            m.Sprite = value;
            if (value != null) Atlases.Touch(value);
        }

        public static float L_UnityEngine_SpriteMask__get_alphaCutoff(SpriteMask self) => SM(self)?.AlphaCutoff ?? 0.2f;

        public static void L_UnityEngine_SpriteMask__set_alphaCutoff(SpriteMask self, float value) { var m = SM(self); if (m != null) m.AlphaCutoff = value; }

        public static bool L_UnityEngine_SpriteMask__get_isCustomRangeActive(SpriteMask self) => SM(self)?.CustomRange ?? false;

        public static void L_UnityEngine_SpriteMask__set_isCustomRangeActive(SpriteMask self, bool value) { var m = SM(self); if (m != null) m.CustomRange = value; }

        public static int L_UnityEngine_SpriteMask__get_frontSortingLayerID(SpriteMask self) => LayerId(SM(self)?.FrontLayer ?? -1);

        public static void L_UnityEngine_SpriteMask__set_frontSortingLayerID(SpriteMask self, int value) { var m = SM(self); if (m != null) m.FrontLayer = SortingLayers.Index(value); }

        public static int L_UnityEngine_SpriteMask__get_frontSortingOrder(SpriteMask self) => SM(self)?.FrontOrder ?? 0;

        public static void L_UnityEngine_SpriteMask__set_frontSortingOrder(SpriteMask self, int value) { var m = SM(self); if (m != null) m.FrontOrder = value; }

        public static int L_UnityEngine_SpriteMask__get_backSortingLayerID(SpriteMask self) => LayerId(SM(self)?.BackLayer ?? -1);

        public static void L_UnityEngine_SpriteMask__set_backSortingLayerID(SpriteMask self, int value) { var m = SM(self); if (m != null) m.BackLayer = SortingLayers.Index(value); }

        public static int L_UnityEngine_SpriteMask__get_backSortingOrder(SpriteMask self) => SM(self)?.BackOrder ?? 0;

        public static void L_UnityEngine_SpriteMask__set_backSortingOrder(SpriteMask self, int value) { var m = SM(self); if (m != null) m.BackOrder = value; }

        public static void L_UnityEngine_SpriteMask__INTERNAL_CALL_GetSpriteBounds(SpriteMask self, out Bounds value)
            => value = Sprites.LocalBounds(Sprites.Of(SM(self)?.Sprite));

        public static Mesh L_UnityEngine_MeshFilter__get_sharedMesh(MeshFilter self) => MF(self)?.Mesh;

        public static void L_UnityEngine_MeshFilter__set_sharedMesh(MeshFilter self, Mesh value) { var f = MF(self); if (f != null) { f.Mesh = value; f.Owned = false; } }

        public static Mesh L_UnityEngine_MeshFilter__get_mesh(MeshFilter self)
        {
            var f = MF(self);
            if (f == null) return null;
            if (f.Owned && f.Mesh != null) return f.Mesh;
            if (f.Mesh == null) { f.Mesh = Lifecycle.NewManaged<Mesh>(); Objects.Register(f.Mesh, new NObject(), ""); }
            else { var src = f.Mesh; f.Mesh = (Mesh)Clone.Instantiate(src, null, false, null, null); f.Mesh.name = src.name + " Instance"; }
            f.Owned = true;
            return f.Mesh;
        }

        public static void L_UnityEngine_MeshFilter__set_mesh(MeshFilter self, Mesh value) { var f = MF(self); if (f != null) { f.Mesh = value; f.Owned = value != null; } }

        public static void L_UnityEngine_Sprite__INTERNAL_get_rect(Sprite self, out Rect value) => value = Sprites.Of(self)?.Rect ?? default;

        public static void L_UnityEngine_Sprite__INTERNAL_get_bounds(Sprite self, out Bounds value) => value = Sprites.LocalBounds(Sprites.Of(self));

        public static float L_UnityEngine_Sprite__get_pixelsPerUnit(Sprite self) => Sprites.Of(self)?.PixelsPerUnit ?? 100f;

        public static void L_UnityEngine_Sprite__INTERNAL_get_border(Sprite self, out Vector4 value) => value = Sprites.Of(self)?.Border ?? default;

        public static void L_UnityEngine_Sprite__Internal_GetPivot(Sprite sprite, out Vector2 output)
        {
            var i = Sprites.Of(sprite);
            output = i == null ? default : new Vector2(i.Pivot.x * i.Rect.width, i.Pivot.y * i.Rect.height);
        }

        public static Texture2D L_UnityEngine_Sprite__get_texture(Sprite self) => Sprites.Binding(self, out var t, out _, out _) ? t : null;

        public static Texture2D L_UnityEngine_Sprite__get_associatedAlphaSplitTexture(Sprite self) => null;

        public static void L_UnityEngine_Sprite__INTERNAL_get_textureRect(Sprite self, out Rect value) => value = Sprites.Binding(self, out _, out var r, out _) ? r : default;

        public static void L_UnityEngine_Sprite__Internal_GetTextureRectOffset(Sprite sprite, out Vector2 output) => output = Sprites.Of(sprite)?.TextureRectOffset ?? default;

        public static bool L_UnityEngine_Sprite__get_packed(Sprite self) => ((Sprites.Of(self)?.SettingsRaw ?? 0) & 1) != 0;

        public static SpritePackingMode L_UnityEngine_Sprite__get_packingMode(Sprite self) => (SpritePackingMode)(((Sprites.Of(self)?.SettingsRaw ?? 0) >> 1) & 1);

        public static SpritePackingRotation L_UnityEngine_Sprite__get_packingRotation(Sprite self) => (SpritePackingRotation)(((Sprites.Of(self)?.SettingsRaw ?? 0) >> 2) & 0xF);

        public static Vector2[] L_UnityEngine_Sprite__get_vertices(Sprite self) => (Vector2[])(Sprites.Of(self)?.Vertices.Clone() ?? new Vector2[0]);

        public static ushort[] L_UnityEngine_Sprite__get_triangles(Sprite self) => (ushort[])(Sprites.Of(self)?.Triangles.Clone() ?? new ushort[0]);

        public static Vector2[] L_UnityEngine_Sprite__get_uv(Sprite self) => Sprites.Uvs(self);

        public static Sprite L_UnityEngine_Sprite__INTERNAL_CALL_Create(Texture2D texture, ref Rect rect, ref Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType, ref Vector4 border, bool generateFallbackPhysicsShape)
        {
            if (texture == null) return null;
            var s = Lifecycle.NewManaged<Sprite>();
            Objects.Register(s, new NAsset(), "");
            float w = rect.width / pixelsPerUnit, h = rect.height / pixelsPerUnit;
            float x0 = -pivot.x * w, y0 = -pivot.y * h;
            var i = new Sprites.Info
            {
                Rect = rect, Pivot = pivot, PixelsPerUnit = pixelsPerUnit, Border = border, Texture = texture, TextureRect = rect,
                Vertices = new[] { new Vector2(x0, y0 + h), new Vector2(x0 + w, y0), new Vector2(x0 + w, y0 + h), new Vector2(x0, y0) },
                Triangles = new ushort[] { 0, 1, 2, 1, 0, 3 },
                UvTransform = new Vector4(pixelsPerUnit, rect.x + pivot.x * rect.width, pixelsPerUnit, rect.y + pivot.y * rect.height),
            };
            Sprites.Set(s, i);
            return s;
        }

        public static GameObject L_UnityEngine_GameObject__CreatePrimitive(PrimitiveType type)
        {
            var managed = Lifecycle.NewManaged<GameObject>();
            var go = Lifecycle.CreateGameObject(managed, type.ToString());
            Lifecycle.AddComponent(go, typeof(MeshFilter));
            Lifecycle.AddComponent(go, typeof(MeshRenderer));
            var col = type == PrimitiveType.Sphere ? typeof(SphereCollider) : type == PrimitiveType.Capsule ? typeof(CapsuleCollider)
                : type == PrimitiveType.Quad || type == PrimitiveType.Plane ? typeof(MeshCollider) : typeof(BoxCollider);
            Lifecycle.AddComponent(go, col);
            Scenes.AddRoot(go);
            return managed;
        }

        public static void L_UnityEngine_U2D_SpriteAtlasManager__Register(SpriteAtlas spriteAtlas) { if (spriteAtlas != null) Atlases.Register(spriteAtlas); }

        public static string L_UnityEngine_U2D_SpriteAtlas__get_tag(SpriteAtlas self) => Atlases.Tag(self);

        public static bool L_UnityEngine_U2D_SpriteAtlas__get_isVariant(SpriteAtlas self) => Tree.Bool((Objects.Of(self) as NAsset)?.Source?.Tree, "m_IsVariant");

        public static int L_UnityEngine_U2D_SpriteAtlas__get_spriteCount(SpriteAtlas self) => Atlases.Packed(self).Count;

        public static Sprite L_UnityEngine_U2D_SpriteAtlas__GetSprite(SpriteAtlas self, string name)
        {
            foreach (var s in Atlases.Packed(self)) if (Objects.Of(s)?.Name == name) return CloneSprite(s);
            return null;
        }

        public static int L_UnityEngine_U2D_SpriteAtlas__GetSprites(SpriteAtlas self, Sprite[] sprites)
        {
            var list = Atlases.Packed(self);
            int n = Math.Min(list.Count, sprites?.Length ?? 0);
            for (int i = 0; i < n; i++) sprites[i] = CloneSprite(list[i]);
            return n;
        }

        public static int L_UnityEngine_U2D_SpriteAtlas__GetSpritesByName(SpriteAtlas self, Sprite[] sprites, string name)
        {
            int n = 0;
            foreach (var s in Atlases.Packed(self))
                if (Objects.Of(s)?.Name == name && sprites != null && n < sprites.Length) sprites[n++] = CloneSprite(s);
            return n;
        }

        public static int L_UnityEngine_Texture__Internal_GetWidth(Texture t) => TextureWidth(t);

        public static int L_UnityEngine_Texture__Internal_GetHeight(Texture t) => TextureHeight(t);

        public static UnityEngine.Rendering.TextureDimension L_UnityEngine_Texture__Internal_GetDimension(Texture t) => UnityEngine.Rendering.TextureDimension.Tex2D;

        public static void L_UnityEngine_Texture__INTERNAL_get_texelSize(Texture self, out Vector2 value)
        {
            int w = TextureWidth(self), h = TextureHeight(self);
            value = new Vector2(w > 0 ? 1f / w : 0f, h > 0 ? 1f / h : 0f);
        }

        public static void L_UnityEngine_Texture2D__INTERNAL_CALL_SetPixel(Texture2D self, int x, int y, ref Color color)
        {
            int w = TextureWidth(self), h = TextureHeight(self);
            if (w <= 0 || h <= 0) return;
            x = ((x % w) + w) % w; y = ((y % h) + h) % h;   // Unity wraps out-of-range coordinates
            var e = RuntimePixels.Get(self);
            if (e == null || e.Data == null || e.W != w || e.H != h || e.Channels != 4)
            {
                RuntimePixels.Set(self, new byte[w * h * 4], w, h, 4, e?.Version ?? 0);
                e = RuntimePixels.Get(self);
            }
            Color32 c = color;
            int i = ((h - 1 - y) * w + x) * 4;
            e.Data[i] = c.r; e.Data[i + 1] = c.g; e.Data[i + 2] = c.b; e.Data[i + 3] = c.a;
        }

        public static void L_UnityEngine_Texture2D__Apply(Texture2D self, bool updateMipmaps, bool makeNoLongerReadable)
        {
            var e = RuntimePixels.Get(self);
            if (e != null) e.Version++;
        }

        public static int L_UnityEngine_RenderTexture__Internal_GetWidth(RenderTexture mono)
            => Props.TryGet<int>(mono, "rt.width", out int w) ? w : (int)Tree.Int((Objects.Of(mono) as NAsset)?.Source?.Tree, "m_Width", ScreenWidth);

        public static int L_UnityEngine_RenderTexture__Internal_GetHeight(RenderTexture mono)
            => Props.TryGet<int>(mono, "rt.height", out int h) ? h : (int)Tree.Int((Objects.Of(mono) as NAsset)?.Source?.Tree, "m_Height", ScreenHeight);

        public static void L_UnityEngine_RenderTexture__Internal_SetWidth(RenderTexture mono, int width) => Props.Set(mono, "rt.width", width, "engine RenderTexture.width");

        public static void L_UnityEngine_RenderTexture__Internal_SetHeight(RenderTexture mono, int width) => Props.Set(mono, "rt.height", width, "engine RenderTexture.height");

        public static int L_UnityEngine_SortingLayer__NameToID(string name) => SortingLayers.TryId(name, out int id) ? id : 0;

        public static TextureFormat L_UnityEngine_Texture2D__get_format(Texture2D self)
            => runtimeTextures.TryGetValue(self, out var d) ? (TextureFormat)d[2] : (TextureFormat)Tree.Int((Objects.Of(self) as NAsset)?.Source?.Tree, "m_TextureFormat", 4);

        public static int L_UnityEngine_Texture2D__get_mipmapCount(Texture2D self) => (int)Tree.Int((Objects.Of(self) as NAsset)?.Source?.Tree, "m_MipCount", 1);

        public static Texture2D L_UnityEngine_Texture2D__get_whiteTexture() => white ??= SolidTexture("UnityWhite", 255, 255);

        public static Texture2D L_UnityEngine_Texture2D__get_blackTexture() => black ??= SolidTexture("UnityBlack", 0, 255);

        public static void L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetOuterUV(Sprite sprite, out Vector4 value)
        {
            value = new Vector4(0, 0, 1, 1);
            if (!Sprites.Binding(sprite, out var tex, out var tr, out _) || tex == null) return;
            float w = TextureWidth(tex), h = TextureHeight(tex);
            if (w > 0 && h > 0) value = new Vector4(tr.xMin / w, tr.yMin / h, tr.xMax / w, tr.yMax / h);
        }

        public static void L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetInnerUV(Sprite sprite, out Vector4 value)
        {
            L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetOuterUV(sprite, out var o);
            var i = Sprites.Of(sprite);
            value = o;
            if (i == null || !Sprites.Binding(sprite, out var tex, out var tr, out _) || tex == null) return;
            float w = TextureWidth(tex), h = TextureHeight(tex);
            var b = i.Border;   // left, bottom, right, top (pixels)
            value = new Vector4((tr.xMin + b.x) / w, (tr.yMin + b.y) / h, (tr.xMax - b.z) / w, (tr.yMax - b.w) / h);
        }

        public static void L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetPadding(Sprite sprite, out Vector4 value)
        {
            value = default;
            var i = Sprites.Of(sprite);
            if (i == null || !Sprites.Binding(sprite, out _, out var tr, out _)) return;
            // Transparent margins trimmed by tight packing: left, bottom, right, top.
            var off = i.TextureRectOffset;
            value = new Vector4(off.x, off.y, i.Rect.width - tr.width - off.x, i.Rect.height - tr.height - off.y);
        }

        public static void L_UnityEngine_Sprites_DataUtility__Internal_GetMinSize(Sprite sprite, out Vector2 output)
        {
            var b = Sprites.Of(sprite)?.Border ?? default;
            output = new Vector2(b.x + b.z, b.y + b.w);
        }

        public static void L_UnityEngine_Matrix4x4__INTERNAL_CALL_Perspective(float fov, float aspect, float zNear, float zFar, out Matrix4x4 value)
        {
            float f = 1f / (float)Math.Tan(fov * Math.PI / 360.0);
            value = new Matrix4x4();
            value.m00 = f / aspect; value.m11 = f;
            value.m22 = (zFar + zNear) / (zNear - zFar); value.m23 = 2f * zFar * zNear / (zNear - zFar);
            value.m32 = -1f;
        }

        public static void L_UnityEngine_Texture2D__Internal_Create(Texture2D mono, int width, int height, TextureFormat format, bool mipmap, bool linear, IntPtr nativeTex)
        {
            if (Objects.Of(mono) == null) Objects.Register(mono, new NAsset(), "");
            RuntimeTexture(mono, width, height, (int)format);
        }

        public static int L_UnityEngine_Shader__PropertyToID(string name) => ShaderProps.Id(name);

        public static bool L_UnityEngine_Shader__get_isSupported(Shader self) => true;

        public static Shader L_UnityEngine_Shader__Find(string name) => Shaders.Find(name);

        public static Shader L_UnityEngine_Shader__FindBuiltin(string name) => Shaders.Find(name);

        public static void L_UnityEngine_Shader__INTERNAL_CALL_SetGlobalVectorImpl(int nameID, ref Vector4 value) => ShaderProps.Globals.Vectors[nameID] = value;

        public static void L_UnityEngine_Shader__INTERNAL_CALL_SetGlobalColorImpl(int nameID, ref Color value) => ShaderProps.Globals.Vectors[nameID] = value;

        public static void L_UnityEngine_Shader__SetGlobalTextureImpl(int nameID, Texture value) => ShaderProps.Globals.Textures[nameID] = value;

        public static void L_UnityEngine_Shader__INTERNAL_CALL_GetGlobalVectorImpl(int nameID, out Vector4 value) => ShaderProps.Globals.Vectors.TryGetValue(nameID, out value);

        public static void L_UnityEngine_Shader__INTERNAL_CALL_GetGlobalColorImpl(int nameID, out Color value) => value = ShaderProps.Globals.Vectors.TryGetValue(nameID, out var v) ? (Color)v : default;

        public static Texture L_UnityEngine_Shader__GetGlobalTextureImpl(int nameID) => ShaderProps.Globals.Textures.TryGetValue(nameID, out var t) ? t : null;

        public static void L_UnityEngine_Material__Internal_CreateWithShader(Material mono, Shader shader)
        {
            if (Objects.Of(mono) == null) Objects.Register(mono, new NObject(), Objects.Of(shader)?.Name ?? "");
            MaterialState.Set(mono, new MaterialState { Shader = shader });
        }

        public static void L_UnityEngine_Material__Internal_CreateWithMaterial(Material mono, Material source)
        {
            if (Objects.Of(mono) == null) Objects.Register(mono, new NObject(), Objects.Of(source)?.Name ?? "");
            MaterialState.Set(mono, source != null ? Mat(source).Clone() : new MaterialState());
        }

        public static void L_UnityEngine_Material__Internal_CreateWithString(Material mono, string contents)
        {
            if (Objects.Of(mono) == null) Objects.Register(mono, new NObject(), "");
            MaterialState.Set(mono, new MaterialState());
        }

        public static void L_UnityEngine_Material__CopyPropertiesFromMaterial(Material self, Material mat)
        {
            if (self == null || mat == null) return;
            var s = Mat(mat).Clone();
            s.Shader = Mat(self).Shader;
            MaterialState.Set(self, s);
        }

        public static Shader L_UnityEngine_Material__get_shader(Material self) => Mat(self)?.Shader;

        public static void L_UnityEngine_Material__set_shader(Material self, Shader value) { var s = Mat(self); if (s != null) s.Shader = value; }

        public static int L_UnityEngine_Material__get_renderQueue(Material self) => Mat(self)?.RenderQueue is int q && q >= 0 ? q : 3000;

        public static void L_UnityEngine_Material__set_renderQueue(Material self, int value) { var s = Mat(self); if (s != null) s.RenderQueue = value; }

        public static bool L_UnityEngine_Material__HasProperty(Material self, int nameID) => Mat(self)?.Has(nameID) ?? false;

        public static void L_UnityEngine_Material__SetFloatImpl(Material self, int nameID, float value) { var s = Mat(self); if (s != null) s.Floats[nameID] = value; }

        public static void L_UnityEngine_Material__SetIntImpl(Material self, int nameID, int value) { var s = Mat(self); if (s != null) s.Floats[nameID] = value; }

        public static float L_UnityEngine_Material__GetFloatImpl(Material self, int nameID) => Mat(self) is MaterialState s && s.Floats.TryGetValue(nameID, out var v) ? v : 0f;

        public static int L_UnityEngine_Material__GetIntImpl(Material self, int nameID) => (int)L_UnityEngine_Material__GetFloatImpl(self, nameID);

        public static void L_UnityEngine_Material__INTERNAL_CALL_SetColorImpl(Material self, int nameID, ref Color value) { var s = Mat(self); if (s != null) s.Vectors[nameID] = value; }

        public static void L_UnityEngine_Material__INTERNAL_CALL_SetVectorImpl(Material self, int nameID, ref Vector4 value) { var s = Mat(self); if (s != null) s.Vectors[nameID] = value; }

        public static void L_UnityEngine_Material__INTERNAL_CALL_GetColorImpl(Material self, int nameID, out Color value) => value = Mat(self) is MaterialState s && s.Vectors.TryGetValue(nameID, out var v) ? (Color)v : default;

        public static void L_UnityEngine_Material__INTERNAL_CALL_GetVectorImpl(Material self, int nameID, out Vector4 value) { value = default; Mat(self)?.Vectors.TryGetValue(nameID, out value); }

        public static void L_UnityEngine_Material__SetTextureImpl(Material self, int nameID, Texture value) { var s = Mat(self); if (s != null) s.Textures[nameID] = value; }

        public static Texture L_UnityEngine_Material__GetTextureImpl(Material self, int nameID) => Mat(self) is MaterialState s && s.Textures.TryGetValue(nameID, out var t) ? t : null;

        public static void L_UnityEngine_Material__INTERNAL_CALL_GetTextureScaleAndOffsetImpl(Material self, int nameID, out Vector4 value)
            => value = Mat(self) is MaterialState s && s.TexST.TryGetValue(nameID, out var v) ? v : new Vector4(1, 1, 0, 0);

        public static void L_UnityEngine_Material__INTERNAL_CALL_SetTextureOffsetImpl(Material self, int nameID, ref Vector2 offset)
        {
            var s = Mat(self);
            if (s == null) return;
            var v = s.TexST.TryGetValue(nameID, out var o) ? o : new Vector4(1, 1, 0, 0);
            s.TexST[nameID] = new Vector4(v.x, v.y, offset.x, offset.y);
        }

        public static void L_UnityEngine_Material__INTERNAL_CALL_SetTextureScaleImpl(Material self, int nameID, ref Vector2 scale)
        {
            var s = Mat(self);
            if (s == null) return;
            var v = s.TexST.TryGetValue(nameID, out var o) ? o : new Vector4(1, 1, 0, 0);
            s.TexST[nameID] = new Vector4(scale.x, scale.y, v.z, v.w);
        }

        public static void L_UnityEngine_Material__EnableKeyword(Material self, string keyword) { var s = Mat(self); if (s != null && !s.Keywords.Contains(keyword)) s.Keywords.Add(keyword); }

        public static void L_UnityEngine_Material__DisableKeyword(Material self, string keyword) => Mat(self)?.Keywords.Remove(keyword);

        public static bool L_UnityEngine_Material__IsKeywordEnabled(Material self, string keyword) => Mat(self)?.Keywords.Contains(keyword) ?? false;

        public static string[] L_UnityEngine_Material__get_shaderKeywords(Material self) => Mat(self)?.Keywords.ToArray() ?? new string[0];

        public static void L_UnityEngine_Material__set_shaderKeywords(Material self, string[] value)
        {
            var s = Mat(self);
            if (s == null) return;
            s.Keywords.Clear();
            if (value != null) s.Keywords.AddRange(value);
        }

        public static string L_UnityEngine_Material__GetTag(Material self, string tag, bool searchFallbacks, string defaultValue) => defaultValue;

        public static int L_UnityEngine_Material__get_passCount(Material self) => 1;

    }
}
