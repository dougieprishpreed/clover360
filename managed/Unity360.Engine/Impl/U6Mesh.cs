using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Bindings;
using UnityEngine.Rendering;

namespace Unity360.Engine
{
    // Unity 6 Mesh channel and index methods (VertexAttribute channels: 0 position, 1 normal,
    // 2 tangent, 3 colour, 4-11 uvs, 12 blend weights, 13 blend indices).
    public static unsafe partial class Icalls
    {
        static MeshData MD6(IntPtr p) => MeshData.Of(Bind.Obj<Mesh>(p));

        static Vector4 Elem(Array values, int i)
        {
            switch (values)
            {
                case Vector3[] a3: return a3[i];
                case Vector2[] a2: return a2[i];
                case Vector4[] a4: return a4[i];
                case Color[] c: { var x = c[i]; return new Vector4(x.r, x.g, x.b, x.a); }
                case Color32[] c32: { Color x = c32[i]; return new Vector4(x.r, x.g, x.b, x.a); }
                case float[] f: return new Vector4(f[i], 0, 0, 0);
            }
            return default;
        }

        public static void UnityEngine_Mesh__SetArrayForChannelImpl_Injected(IntPtr self, VertexAttribute channel, VertexAttributeFormat format, int dim, Array values, int arraySize, int valuesStart, int valuesCount, MeshUpdateFlags flags)
        {
            var d = MD6(self);
            if (d == null) return;
            int n = values == null ? 0 : Math.Max(0, Math.Min(valuesCount, values.Length - valuesStart));
            int s0 = valuesStart;
            switch (channel)
            {
                case VertexAttribute.Position:
                    {
                        var a = MeshData.Take(d.Vertices, ref d.SpareVertices, n);
                        if (values is Vector3[] v3) Array.Copy(v3, s0, a, 0, n);
                        else for (int i = 0; i < n; i++) { var v = Elem(values, s0 + i); a[i] = new Vector3(v.x, v.y, v.z); }
                        d.Vertices = a;
                        break;
                    }
                case VertexAttribute.Normal:
                    {
                        var a = MeshData.Take(d.Normals, ref d.SpareNormals, n);
                        if (values is Vector3[] v3) Array.Copy(v3, s0, a, 0, n);
                        else for (int i = 0; i < n; i++) { var v = Elem(values, s0 + i); a[i] = new Vector3(v.x, v.y, v.z); }
                        d.Normals = n > 0 ? a : null;
                        break;
                    }
                case VertexAttribute.Tangent:
                    {
                        var a = MeshData.Take(d.Tangents, ref d.SpareTangents, n);
                        for (int i = 0; i < n; i++) a[i] = Elem(values, s0 + i);
                        d.Tangents = n > 0 ? a : null;
                        break;
                    }
                case VertexAttribute.Color:
                    {
                        var a = MeshData.Take(d.Colors, ref d.SpareColors, n);
                        if (values is Color32[] c32) Array.Copy(c32, s0, a, 0, n);
                        else if (values is Color[] cc) for (int i = 0; i < n; i++) a[i] = cc[s0 + i];
                        else for (int i = 0; i < n; i++) a[i] = new Color32(255, 255, 255, 255);
                        d.Colors = n > 0 ? a : null;
                        break;
                    }
                default:
                    {
                        int uv = (int)channel - (int)VertexAttribute.TexCoord0;
                        if (uv < 0 || uv > 3) break;
                        var a = MeshData.Take(d.Uv[uv], ref d.SpareUv[uv], n);
                        for (int i = 0; i < n; i++) a[i] = Elem(values, s0 + i);
                        d.Uv[uv] = n > 0 ? a : null;
                        break;
                    }
            }
            d.Version++;
        }

        public static Array UnityEngine_Mesh__GetAllocArrayFromChannelImpl_Injected(IntPtr self, VertexAttribute channel, VertexAttributeFormat format, int dim)
        {
            var d = MD6(self);
            int n = d?.Vertices.Length ?? 0;
            Array r = channel == VertexAttribute.Color ? (format == VertexAttributeFormat.UNorm8 ? (Array)new Color32[n] : new Color[n])
                : dim == 2 ? new Vector2[n] : dim == 3 ? new Vector3[n] : dim == 4 ? (Array)new Vector4[n] : new float[n];
            UnityEngine_Mesh__GetArrayFromChannelImpl_Injected(self, channel, format, dim, r);
            return r;
        }

        public static void UnityEngine_Mesh__GetArrayFromChannelImpl_Injected(IntPtr self, VertexAttribute channel, VertexAttributeFormat format, int dim, Array values)
        {
            var d = MD6(self);
            if (d == null || values == null) return;
            for (int i = 0; i < values.Length; i++)
            {
                Vector4 v;
                switch (channel)
                {
                    case VertexAttribute.Position: v = i < d.Vertices.Length ? (Vector4)d.Vertices[i] : default; break;
                    case VertexAttribute.Normal: v = d.Normals != null && i < d.Normals.Length ? (Vector4)d.Normals[i] : default; break;
                    case VertexAttribute.Tangent: v = d.Tangents != null && i < d.Tangents.Length ? d.Tangents[i] : default; break;
                    case VertexAttribute.Color:
                        {
                            var c = d.Colors != null && i < d.Colors.Length ? d.Colors[i] : new Color32(255, 255, 255, 255);
                            if (values is Color32[] c32) c32[i] = c; else if (values is Color[] cc) cc[i] = c;
                            continue;
                        }
                    default:
                        {
                            int k = (int)channel - (int)VertexAttribute.TexCoord0;
                            var uv = k >= 0 && k < 4 ? d.Uv[k] : null;
                            v = uv != null && i < uv.Length ? uv[i] : default;
                            break;
                        }
                }
                if (values is Vector2[] a2) a2[i] = v; else if (values is Vector3[] a3) a3[i] = v; else if (values is Vector4[] a4) a4[i] = v; else if (values is float[] f) f[i] = v.x;
            }
        }

        public static bool UnityEngine_Mesh__HasVertexAttribute_Injected(IntPtr self, VertexAttribute attr)
        {
            var d = MD6(self);
            if (d == null) return false;
            switch (attr)
            {
                case VertexAttribute.Position: return d.Vertices.Length > 0;
                case VertexAttribute.Normal: return d.Normals != null;
                case VertexAttribute.Tangent: return d.Tangents != null;
                case VertexAttribute.Color: return d.Colors != null;
                case VertexAttribute.BlendWeight: case VertexAttribute.BlendIndices: return d.BoneWeights != null;
                default: { int k = (int)attr - (int)VertexAttribute.TexCoord0; return k >= 0 && k < 4 && d.Uv[k] != null; }
            }
        }
        public static int UnityEngine_Mesh__GetVertexAttributeDimension_Injected(IntPtr self, VertexAttribute attr)
            => !UnityEngine_Mesh__HasVertexAttribute_Injected(self, attr) ? 0 : attr == VertexAttribute.Position || attr == VertexAttribute.Normal ? 3 : attr == VertexAttribute.Tangent || attr == VertexAttribute.Color ? 4 : 2;
        public static VertexAttributeFormat UnityEngine_Mesh__GetVertexAttributeFormat_Injected(IntPtr self, VertexAttribute attr)
            => attr == VertexAttribute.Color ? VertexAttributeFormat.UNorm8 : VertexAttributeFormat.Float32;
        public static int UnityEngine_Mesh__GetVertexAttributeStream_Injected(IntPtr self, VertexAttribute attr) => 0;
        public static int UnityEngine_Mesh__GetVertexAttributeOffset_Injected(IntPtr self, VertexAttribute attr) => 0;
        public static void UnityEngine_Mesh__PrintErrorCantAccessChannel_Injected(IntPtr self, VertexAttribute ch) => Log.Line("Mesh: can't access channel " + ch);

        public static void UnityEngine_Mesh__SetIndicesImpl_Injected(IntPtr self, int submesh, MeshTopology topology, IndexFormat indicesFormat, Array indices, int arrayStart, int arraySize, bool calculateBounds, int baseVertex, int meshlod)
        {
            var mesh = Bind.Obj<Mesh>(self);
            var d = MeshData.Of(mesh);
            if (d == null) return;
            if (submesh < 0) { L_UnityEngine_Mesh__set_subMeshCount(mesh, 1); submesh = 0; }
            if (submesh >= d.SubMeshes.Count) L_UnityEngine_Mesh__set_subMeshCount(mesh, submesh + 1);
            int n = indices == null ? 0 : Math.Max(0, Math.Min(arraySize, indices.Length - arrayStart));
            var old = submesh < d.SubMeshes.Count ? d.SubMeshes[submesh] : null;
            var a = MeshData.Take(old, ref d.SpareIndices, n);
            if (indices is int[] ii) for (int i = 0; i < n; i++) a[i] = ii[arrayStart + i] + baseVertex;
            else if (indices is ushort[] us) for (int i = 0; i < n; i++) a[i] = us[arrayStart + i] + baseVertex;
            else for (int i = 0; i < n; i++) a[i] = Convert.ToInt32(indices.GetValue(arrayStart + i)) + baseVertex;
            d.SubMeshes[submesh] = a;
            d.Topologies[submesh] = topology;
            if (calculateBounds) d.RecalculateBounds();
            d.Version++;
        }
        public static void UnityEngine_Mesh__RecalculateBoundsImpl_Injected(IntPtr self, MeshUpdateFlags flags) => MD6(self)?.RecalculateBounds();
        public static void UnityEngine_Mesh__RecalculateNormalsImpl_Injected(IntPtr self, MeshUpdateFlags flags) { }
        public static void UnityEngine_Mesh__RecalculateTangentsImpl_Injected(IntPtr self, MeshUpdateFlags flags) { }
        public static void UnityEngine_Mesh__MarkModified_Injected(IntPtr self) { var d = MD6(self); if (d != null) d.Version++; }
        public static uint UnityEngine_Mesh__GetTrianglesCountImpl_Injected(IntPtr self, int submesh, int meshlod)
        {
            var d = MD6(self);
            return d != null && submesh >= 0 && submesh < d.SubMeshes.Count ? (uint)d.SubMeshes[submesh].Length : 0;
        }
        public static uint UnityEngine_Mesh__GetTotalIndexCount_Injected(IntPtr self)
        {
            var d = MD6(self); uint n = 0;
            if (d != null) foreach (var s in d.SubMeshes) n += (uint)s.Length;
            return n;
        }
        public static IndexFormat UnityEngine_Mesh__get_indexFormat_Injected(IntPtr self) => IndexFormat.UInt32;
        public static void UnityEngine_Mesh__set_indexFormat_Injected(IntPtr self, IndexFormat value) { }
        static int[] Indices6(IntPtr self, int submesh)
        {
            var d = MD6(self);
            if (d != null && submesh < 0) { var all = new List<int>(); foreach (var sm in d.SubMeshes) all.AddRange(sm); return all.ToArray(); }
            return d != null && submesh >= 0 && submesh < d.SubMeshes.Count ? d.SubMeshes[submesh] : Array.Empty<int>();
        }
        public static void UnityEngine_Mesh__GetTrianglesNonAllocImpl_Injected(IntPtr self, out BlittableArrayWrapper values, int submesh, bool applyBaseVertex, int meshlod) => Bind.OutArray<int>(Indices6(self, submesh), out values);
        public static void UnityEngine_Mesh__GetIndicesNonAllocImpl_Injected(IntPtr self, out BlittableArrayWrapper values, int submesh, bool applyBaseVertex, int meshlod) => Bind.OutArray<int>(Indices6(self, submesh), out values);
        public static void UnityEngine_Mesh__GetTrianglesNonAllocImpl16_Injected(IntPtr self, out BlittableArrayWrapper values, int submesh, bool applyBaseVertex, int meshlod)
        {
            var s = Indices6(self, submesh); var u = new ushort[s.Length];
            for (int i = 0; i < s.Length; i++) u[i] = (ushort)s[i];
            Bind.OutArray<ushort>(u, out values);
        }
        public static void UnityEngine_Mesh__GetIndicesNonAllocImpl16_Injected(IntPtr self, out BlittableArrayWrapper values, int submesh, bool applyBaseVertex, int meshlod) => UnityEngine_Mesh__GetTrianglesNonAllocImpl16_Injected(self, out values, submesh, applyBaseVertex, meshlod);
        public static int UnityEngine_Mesh__get_bindposeCount_Injected(IntPtr self) => MD6(self)?.BindPoses?.Length ?? 0;
        public static void UnityEngine_Mesh__get_bindposes_Injected(IntPtr self, out BlittableArrayWrapper ret) => Bind.OutArray<Matrix4x4>(MD6(self)?.BindPoses ?? Array.Empty<Matrix4x4>(), out ret);
        public static bool UnityEngine_Mesh__HasBoneWeights_Injected(IntPtr self) => MD6(self)?.BoneWeights != null;
    }
}
