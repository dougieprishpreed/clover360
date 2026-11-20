using System;
using UnityEngine;
using Unity360.Engine;

namespace Clover360.Player
{
    /// <summary>
    /// TextMesh Pro's Distance Field shading as the console draws it (meshsdf.frag, sdf.frag) and the PC preview copies:
    /// a face, and an underlay drawn first as a draw of its own (face over underlay is what the shader's one pass makes).
    /// From the material: the face and underlay colours, their edges (0.5 - weight; the underlay's less its dilation),
    /// the underlay's uv offset. Per draw: the sharpness, target pixels a unit of distance (the shader's screen-space
    /// scale: pixels a texel times _GradientScale). It was a fixed edge and width, blurry close up and the underlays
    /// left out: the slot's TOTAL text and score pop-ups had no red box (rp06).
    /// </summary>
    static class TmpSdf
    {
        public sealed class P
        {
            public Color Face = Color.white, Under = new Color(0f, 0f, 0f, 0.5f);
            public float FaceEdge = 0.5f, UnderEdge = 0.5f, Gradient = 5f;
            public bool Underlay;
            /// <summary>The underlay's offset in the atlas's uvs.</summary>
            public Vector2 UnderOffset;
            internal int Version = -1;
            internal Shader Shader;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MaterialState, P> cache = new System.Runtime.CompilerServices.ConditionalWeakTable<MaterialState, P>();
        static readonly P plain = new P();
        static readonly int faceColorId = ShaderProps.Id("_FaceColor"), underlayColorId = ShaderProps.Id("_UnderlayColor"),
            gradientId = ShaderProps.Id("_GradientScale"), ratioAId = ShaderProps.Id("_ScaleRatioA"), ratioCId = ShaderProps.Id("_ScaleRatioC"),
            dilateId = ShaderProps.Id("_FaceDilate"), weightId = ShaderProps.Id("_WeightNormal"), underDilateId = ShaderProps.Id("_UnderlayDilate"),
            underXId = ShaderProps.Id("_UnderlayOffsetX"), underYId = ShaderProps.Id("_UnderlayOffsetY"),
            texWId = ShaderProps.Id("_TextureWidth"), texHId = ShaderProps.Id("_TextureHeight");

        /// <summary>A material's face and underlay (kept while its state's version and shader stay).</summary>
        public static P Of(MaterialState ms)
        {
            if (ms == null) return plain;
            var p = cache.GetValue(ms, _ => new P());
            if (p.Version == ms.Version && ReferenceEquals(p.Shader, ms.Shader)) return p;
            p.Version = ms.Version; p.Shader = ms.Shader;
            float F(int id, float def) => ms.Floats.TryGetValue(id, out var v) ? v : def;
            Color C(int id, Color def) => ms.Vectors.TryGetValue(id, out var v) ? (Color)v : def;
            float ratioA = F(ratioAId, 1f), ratioC = F(ratioCId, 1f), grad = F(gradientId, 5f);
            // the shader's weight: (normal weight / 4 + face dilate) x ratio A / 2
            float weight = (F(weightId, 0f) / 4f + F(dilateId, 0f)) * ratioA * 0.5f;
            p.Face = C(faceColorId, Color.white);
            p.FaceEdge = 0.5f - weight;
            p.Gradient = grad;
            p.Underlay = ms.Keywords.Contains("UNDERLAY_ON");
            p.Under = C(underlayColorId, new Color(0f, 0f, 0f, 0.5f));
            p.UnderEdge = 0.5f - weight - F(underDilateId, 0f) * ratioC * 0.5f;
            float tw = Math.Max(1f, F(texWId, 512f)), th = Math.Max(1f, F(texHId, 512f));
            p.UnderOffset = new Vector2(-F(underXId, 0f) * ratioC * grad / tw, -F(underYId, 0f) * ratioC * grad / th);
            return p;
        }

        /// <summary>
        /// The glyph quad (4 vertices each, TextMesh Pro's order: its diagonal 0-2) the sharpness is measured on: the
        /// widest in texels of the first eight; -1 without one.
        /// </summary>
        public static int WidestQuad(Vector2[] uv, int n, int texW, int texH, out float texels)
        {
            texels = 0f;
            int at = -1;
            if (uv == null || texW <= 0 || texH <= 0) return -1;
            n = Math.Min(n, uv.Length);
            for (int q = 0; q + 3 < n && q < 32; q += 4)
            {
                float dx = (uv[q + 2].x - uv[q].x) * texW, dy = (uv[q + 2].y - uv[q].y) * texH;
                float t = (float)Math.Sqrt(dx * dx + dy * dy);
                if (t > texels) { texels = t; at = q; }
            }
            return texels < 1e-3f ? -1 : at;
        }

        /// <summary>The sharpness: target pixels a unit of distance (pixels over texels on the quad, times the gradient scale).</summary>
        public static float Sharpness(float pixels, float texels, float gradient) =>
            texels < 1e-3f || pixels < 1e-3f ? gradient : pixels / texels * gradient;

        /// <summary>A 2D item's sharpness: its quad's diagonal in target pixels (screen positions, or local ones through its map).</summary>
        public static float Sharpness2D(RenderList.Item it, Texture tex, P p)
        {
            var pos = it.Screen ?? it.Local;
            if (pos == null || tex == null) return p.Gradient;
            int q = WidestQuad(it.Uv, pos.Length, Icalls.TextureWidth(tex), Icalls.TextureHeight(tex), out float texels);
            if (q < 0) return p.Gradient;
            Vector2 a = pos[q], b = pos[q + 2];
            if (it.Screen == null)
            {
                a = new Vector2(it.A00 * a.x + it.A01 * a.y + it.B0, it.A10 * a.x + it.A11 * a.y + it.B1);
                b = new Vector2(it.A00 * b.x + it.A01 * b.y + it.B0, it.A10 * b.x + it.A11 * b.y + it.B1);
            }
            return Sharpness((b - a).magnitude, texels, p.Gradient);
        }

        /// <summary>
        /// A mesh's sharpness (TextMesh Pro's 3D text, a MeshRenderer): as Sharpness3D from its vertices and first uvs. It
        /// was the gradient scale (a pixel a texel): far too sharp for small signs, whose thin strokes then dropped out
        /// (the toy phone's "VOCE MI", rp07).
        /// </summary>
        public static float Sharpness3D(MeshData md, Texture tex, Matrix4x4 mvp, float w, float h, P p)
        {
            var u4 = md?.Uv[0];
            if (md == null || u4 == null || tex == null) return p.Gradient;
            int tw = Icalls.TextureWidth(tex), th = Icalls.TextureHeight(tex), at = -1, n = Math.Min(md.Vertices.Length, u4.Length);
            float texels = 0f;
            for (int q = 0; q + 3 < n && q < 32; q += 4)
            {
                float dx = (u4[q + 2].x - u4[q].x) * tw, dy = (u4[q + 2].y - u4[q].y) * th;
                float t = (float)Math.Sqrt(dx * dx + dy * dy);
                if (t > texels) { texels = t; at = q; }
            }
            if (at < 0 || texels < 1e-3f) return p.Gradient;
            var pa = md.Vertices[at]; var pb = md.Vertices[at + 2];
            Vector4 ca = mvp * new Vector4(pa.x, pa.y, pa.z, 1f), cb = mvp * new Vector4(pb.x, pb.y, pb.z, 1f);
            if (ca.w <= 1e-6f || cb.w <= 1e-6f) return p.Gradient;
            float ex = (cb.x / cb.w - ca.x / ca.w) * 0.5f * w, ey = (cb.y / cb.w - ca.y / ca.w) * 0.5f * h;
            return Sharpness((float)Math.Sqrt(ex * ex + ey * ey), texels, p.Gradient);
        }

        /// <summary>A 3D draw's sharpness: its quad's diagonal projected (mvp) into a target of w x h pixels.</summary>
        public static float Sharpness3D(Vector3[] pos, Vector2[] uv, Texture tex, Matrix4x4 mvp, float w, float h, P p)
        {
            if (pos == null || tex == null) return p.Gradient;
            int q = WidestQuad(uv, pos.Length, Icalls.TextureWidth(tex), Icalls.TextureHeight(tex), out float texels);
            if (q < 0) return p.Gradient;
            Vector4 ca = mvp * new Vector4(pos[q].x, pos[q].y, pos[q].z, 1f), cb = mvp * new Vector4(pos[q + 2].x, pos[q + 2].y, pos[q + 2].z, 1f);
            if (ca.w <= 1e-6f || cb.w <= 1e-6f) return p.Gradient;
            float dx = (cb.x / cb.w - ca.x / ca.w) * 0.5f * w, dy = (cb.y / cb.w - ca.y / ca.w) * 0.5f * h;
            return Sharpness((float)Math.Sqrt(dx * dx + dy * dy), texels, p.Gradient);
        }
    }
}
