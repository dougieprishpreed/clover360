using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Bindings;

namespace Unity360.Engine
{
    // 3D physics as far as games of this kind use it (CloverPit: one player rigidbody moved by its
    // velocity, ~90 static box and mesh colliders, sound trigger volumes, rays from the camera for the
    // aim cross and the mouse): static colliders of the four primitive kinds, rays against them
    // (Physics.Raycast*, PhysicsScene), rigidbodies integrated from their velocity and pushed out of
    // solid colliders (no rotational dynamics, no body-against-body solving), and OnTrigger* messages.
    // Rays from one frame with the same arguments share their answer (the game's menu elements each cast
    // the same camera ray every frame) while no collider has moved, changed or turned on or off.

    public enum Collider3DKind { Box, Sphere, Capsule, Mesh }

    public sealed class NCollider3D : NComponent
    {
        public Collider3DKind Kind;
        public Vector3 Center, Size = Vector3.one;
        public float Radius = 0.5f, Height = 2f, ContactOffset = 0.01f;
        public int Direction = 1;
        public bool IsTrigger, Convex;
        public Mesh Mesh;
        public UnityEngine.Object Material;

        int shapeVersion;
        /// <summary>Bumped by every change of the shape's own settings.</summary>
        public int ShapeVersion { get => shapeVersion; set { shapeVersion = value; Physics3D.Changed(); } }

        // The world shape (EnsureWorld), kept while the transform, the settings and the mesh hold.
        NTransform cachedT;
        int cachedWorld = -1, cachedShape = -1, cachedMesh = -1;
        public Matrix4x4 W, WInv;
        public Bounds WorldBounds;
        public Vector3 WCenter, WP0, WP1;
        public float WRadius;
        public Vector3[] Tris = Array.Empty<Vector3>();   // a mesh's triangles in world space, three points each
        public Bounds[] TriBounds = Array.Empty<Bounds>();

        // Its rigidbody (on its GameObject or above), found again when the hierarchy or components change.
        NRigidbody3D body;
        int bodyHierarchy = -1, bodyComponents = -1;

        public static Collider3DKind KindOf(Type t) =>
            typeof(SphereCollider).IsAssignableFrom(t) ? Collider3DKind.Sphere : typeof(CapsuleCollider).IsAssignableFrom(t) ? Collider3DKind.Capsule
            : typeof(MeshCollider).IsAssignableFrom(t) ? Collider3DKind.Mesh : Collider3DKind.Box;

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            IsTrigger = Tree.Bool(t, "m_IsTrigger");
            Enabled = Tree.Bool(t, "m_Enabled", true);
            Material = b.Resolve(Tree.Ptr(t, "m_Material"));
            switch (Kind)
            {
                case Collider3DKind.Box: Center = Tree.Vec3(t, "m_Center"); Size = Tree.Vec3(t, "m_Size"); break;
                case Collider3DKind.Sphere: Center = Tree.Vec3(t, "m_Center"); Radius = Tree.Float(t, "m_Radius", 0.5f); break;
                case Collider3DKind.Capsule:
                    Center = Tree.Vec3(t, "m_Center"); Radius = Tree.Float(t, "m_Radius", 0.5f);
                    Height = Tree.Float(t, "m_Height", 2f); Direction = (int)Tree.Int(t, "m_Direction", 1);
                    break;
                case Collider3DKind.Mesh: Mesh = b.Resolve(Tree.Ptr(t, "m_Mesh")) as Mesh; Convex = Tree.Bool(t, "m_Convex"); break;
            }
            ShapeVersion++;
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NCollider3D)src;
            Kind = s.Kind; Center = s.Center; Size = s.Size; Radius = s.Radius; Height = s.Height; Direction = s.Direction;
            IsTrigger = s.IsTrigger; Convex = s.Convex; Mesh = s.Mesh; Material = s.Material; ContactOffset = s.ContactOffset;
            ShapeVersion++;
        }

        public override void Added() => Physics3D.Track(this);
        public override void Activated(bool on) { Physics3D.Track(this); Physics3D.Changed(); }
        public override void Toggled(bool on) => Physics3D.Changed();
        public override void Removed() => Physics3D.Changed();

        public NRigidbody3D Body
        {
            get
            {
                var go = GameObject;
                if (go == null) return null;
                if (bodyHierarchy == NTransform.HierarchyVersion && bodyComponents == Physics3D.BodiesVersion) return body;
                bodyHierarchy = NTransform.HierarchyVersion; bodyComponents = Physics3D.BodiesVersion;
                body = null;
                for (var t = go.Transform; t != null && body == null; t = t.Parent)
                    if (t.GameObject != null)
                        foreach (var c in t.GameObject.Components)
                            if (c is NRigidbody3D r && !r.Destroyed) { body = r; break; }
                return body;
            }
        }

        static float Len(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);

        static Vector3[] worldScratch = Array.Empty<Vector3>();

        public void EnsureWorld()
        {
            var tr = GameObject.Transform;
            var m = tr.LocalToWorld;
            int mv = Kind == Collider3DKind.Mesh && Mesh != null ? MeshData.Of(Mesh).Version : 0;
            if (cachedT == tr && cachedWorld == tr.WorldVersion && cachedShape == shapeVersion && cachedMesh == mv) return;
            cachedT = tr; cachedWorld = tr.WorldVersion; cachedShape = shapeVersion; cachedMesh = mv;
            W = m;
            WInv = tr.WorldToLocal;
            float sx = Len(m.m00, m.m10, m.m20), sy = Len(m.m01, m.m11, m.m21), sz = Len(m.m02, m.m12, m.m22);
            switch (Kind)
            {
                case Collider3DKind.Box:
                {
                    var h = Size * 0.5f;
                    var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    var max = -min;
                    for (int i = 0; i < 8; i++)
                    {
                        var p = m.MultiplyPoint3x4(Center + new Vector3((i & 1) != 0 ? h.x : -h.x, (i & 2) != 0 ? h.y : -h.y, (i & 4) != 0 ? h.z : -h.z));
                        min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    }
                    WorldBounds = new Bounds((min + max) * 0.5f, max - min);
                    WCenter = m.MultiplyPoint3x4(Center);
                    break;
                }
                case Collider3DKind.Sphere:
                    WCenter = m.MultiplyPoint3x4(Center);
                    WRadius = Math.Abs(Radius) * Math.Max(sx, Math.Max(sy, sz));
                    WorldBounds = new Bounds(WCenter, Vector3.one * (2f * WRadius));
                    break;
                case Collider3DKind.Capsule:
                {
                    int d = Direction < 0 || Direction > 2 ? 1 : Direction;
                    float along = d == 0 ? sx : d == 1 ? sy : sz;
                    float across = d == 0 ? Math.Max(sy, sz) : d == 1 ? Math.Max(sx, sz) : Math.Max(sx, sy);
                    WRadius = Math.Abs(Radius) * across;
                    float half = Math.Max(0f, Math.Abs(Height) * along * 0.5f - WRadius);
                    var axis = d == 0 ? new Vector3(m.m00, m.m10, m.m20) : d == 1 ? new Vector3(m.m01, m.m11, m.m21) : new Vector3(m.m02, m.m12, m.m22);
                    axis = axis.sqrMagnitude > 1e-12f ? axis.normalized : Vector3.up;
                    WCenter = m.MultiplyPoint3x4(Center);
                    WP0 = WCenter - axis * half; WP1 = WCenter + axis * half;
                    var b = new Bounds(WP0, Vector3.one * (2f * WRadius));
                    b.Encapsulate(new Bounds(WP1, Vector3.one * (2f * WRadius)));
                    WorldBounds = b;
                    break;
                }
                case Collider3DKind.Mesh:
                {
                    var md = Mesh != null ? MeshData.Of(Mesh) : null;
                    int n = 0;
                    if (md != null)
                        for (int s = 0; s < md.SubMeshes.Count; s++)
                            if (s >= md.Topologies.Count || md.Topologies[s] == MeshTopology.Triangles) n += md.SubMeshes[s].Length / 3;
                    // the arrays kept while the triangle count stays (a moving mesh collider made them anew at each move)
                    if (Tris.Length != n * 3) Tris = new Vector3[n * 3];
                    if (TriBounds.Length != n) TriBounds = new Bounds[n];
                    var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    var max = -min;
                    int at = 0;
                    if (md != null)
                    {
                        if (worldScratch.Length < md.Vertices.Length) worldScratch = new Vector3[md.Vertices.Length];
                        var world = new Span<Vector3>(worldScratch, 0, md.Vertices.Length);
                        for (int i = 0; i < world.Length; i++) { world[i] = m.MultiplyPoint3x4(md.Vertices[i]); min = Vector3.Min(min, world[i]); max = Vector3.Max(max, world[i]); }
                        for (int s = 0; s < md.SubMeshes.Count; s++)
                        {
                            if (s < md.Topologies.Count && md.Topologies[s] != MeshTopology.Triangles) continue;
                            var idx = md.SubMeshes[s];
                            for (int i = 0; i + 2 < idx.Length; i += 3)
                            {
                                int a = idx[i], bb = idx[i + 1], c = idx[i + 2];
                                if ((uint)a >= (uint)world.Length || (uint)bb >= (uint)world.Length || (uint)c >= (uint)world.Length) a = bb = c = 0;
                                var pa = world.Length > 0 ? world[a] : default; var pb = world.Length > 0 ? world[bb] : default; var pc = world.Length > 0 ? world[c] : default;
                                Tris[at * 3] = pa; Tris[at * 3 + 1] = pb; Tris[at * 3 + 2] = pc;
                                var tb = new Bounds(pa, Vector3.zero); tb.Encapsulate(pb); tb.Encapsulate(pc);
                                TriBounds[at++] = tb;
                            }
                        }
                    }
                    WorldBounds = n > 0 ? new Bounds((min + max) * 0.5f, max - min) : new Bounds(m.MultiplyPoint3x4(Vector3.zero), Vector3.zero);
                    break;
                }
            }
        }

        /// <summary>A normal from the box's local space to the world's (the inverse's transpose).</summary>
        public Vector3 NormalToWorld(Vector3 n)
        {
            var w = new Vector3(WInv.m00 * n.x + WInv.m10 * n.y + WInv.m20 * n.z,
                                WInv.m01 * n.x + WInv.m11 * n.y + WInv.m21 * n.z,
                                WInv.m02 * n.x + WInv.m12 * n.y + WInv.m22 * n.z);
            return w.sqrMagnitude > 1e-20f ? w.normalized : n;
        }

        /// <summary>The point of the collider nearest to p (p itself when inside a box or sphere).</summary>
        public Vector3 Closest(Vector3 p)
        {
            EnsureWorld();
            switch (Kind)
            {
                case Collider3DKind.Box:
                {
                    var l = WInv.MultiplyPoint3x4(p);
                    var h = Size * 0.5f;
                    var q = new Vector3(Mathf.Clamp(l.x, Center.x - h.x, Center.x + h.x), Mathf.Clamp(l.y, Center.y - h.y, Center.y + h.y), Mathf.Clamp(l.z, Center.z - h.z, Center.z + h.z));
                    return W.MultiplyPoint3x4(q);
                }
                case Collider3DKind.Sphere:
                {
                    var d = p - WCenter;
                    return d.magnitude <= WRadius ? p : WCenter + d.normalized * WRadius;
                }
                case Collider3DKind.Capsule:
                {
                    var s = Geometry3D.ClosestOnSegment(WP0, WP1, p);
                    var d = p - s;
                    return d.magnitude <= WRadius ? p : s + d.normalized * WRadius;
                }
                default:
                {
                    Vector3 best = Geometry3D.ClosestOnBounds(WorldBounds, p);
                    float bd = float.MaxValue;
                    for (int i = 0; i < TriBounds.Length; i++)
                    {
                        var q = Geometry3D.ClosestOnTriangle(p, Tris[i * 3], Tris[i * 3 + 1], Tris[i * 3 + 2]);
                        float dd = (q - p).sqrMagnitude;
                        if (dd < bd) { bd = dd; best = q; }
                    }
                    return best;
                }
            }
        }
    }

    public sealed class NRigidbody3D : NComponent
    {
        public Vector3 Velocity, AngularVelocity, CenterOfMass, Inertia = Vector3.one;
        public float Mass = 1f, Drag, AngularDrag = 0.05f, MaxDepenetration = 1e10f, SleepThreshold = 0.005f, MaxAngular = 7f, MaxLinear = 1e16f;
        public bool UseGravity = true, IsKinematic, DetectCollisions = true, Sleeping;
        public RigidbodyConstraints Constraints;
        public RigidbodyInterpolation Interpolation;
        public CollisionDetectionMode Detection;
        public int SolverIterations = 6, VelocityIterations = 1;
        public Vector3? MoveTo;
        public Quaternion? RotateTo;
        public Vector3 Force;   // accumulated AddForce (Force/Acceleration modes) until the next step

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            Mass = Tree.Float(t, "m_Mass", 1f);
            Drag = Tree.Float(t, "m_LinearDamping", Tree.Float(t, "m_Drag"));
            AngularDrag = Tree.Float(t, "m_AngularDamping", Tree.Float(t, "m_AngularDrag", 0.05f));
            UseGravity = Tree.Bool(t, "m_UseGravity", true);
            IsKinematic = Tree.Bool(t, "m_IsKinematic");
            Constraints = (RigidbodyConstraints)Tree.Int(t, "m_Constraints");
            Interpolation = (RigidbodyInterpolation)Tree.Int(t, "m_Interpolate");
            Detection = (CollisionDetectionMode)Tree.Int(t, "m_CollisionDetection");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NRigidbody3D)src;
            Velocity = s.Velocity; AngularVelocity = s.AngularVelocity; Mass = s.Mass; Drag = s.Drag; AngularDrag = s.AngularDrag;
            UseGravity = s.UseGravity; IsKinematic = s.IsKinematic; Constraints = s.Constraints; Interpolation = s.Interpolation; Detection = s.Detection;
        }

        public override void Added() => Physics3D.Track(this);
        public override void Activated(bool on) => Physics3D.Track(this);
        public override void Removed() => Physics3D.BodiesVersion++;
    }

    public static class Geometry3D
    {
        // Bounds' own SqrDistance/ClosestPoint/Contains are engine calls (Icalls below): plain maths here.
        public static Vector3 ClosestOnBounds(Bounds b, Vector3 p)
        {
            var mn = b.min; var mx = b.max;
            return new Vector3(Mathf.Clamp(p.x, mn.x, mx.x), Mathf.Clamp(p.y, mn.y, mx.y), Mathf.Clamp(p.z, mn.z, mx.z));
        }

        public static float SqrDistance(Bounds b, Vector3 p) => (ClosestOnBounds(b, p) - p).sqrMagnitude;

        public static bool Contains(Bounds b, Vector3 p)
        {
            var mn = b.min; var mx = b.max;
            return p.x >= mn.x && p.x <= mx.x && p.y >= mn.y && p.y <= mx.y && p.z >= mn.z && p.z <= mx.z;
        }

        public static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            var ab = b - a;
            float l = Vector3.Dot(ab, ab);
            if (l < 1e-12f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / l);
            return a + ab * t;
        }

        /// <summary>Ericson's closest point on a triangle.</summary>
        public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            float v = vb * denom, w = vc * denom;
            return a + ab * v + ac * w;
        }

        public static bool RayAabb(Vector3 o, Vector3 d, Bounds b, float maxT, out float tEnter)
        {
            float tmin = 0f, tmax = maxT;
            var mn = b.min; var mx = b.max;
            for (int i = 0; i < 3; i++)
            {
                float oi = i == 0 ? o.x : i == 1 ? o.y : o.z, di = i == 0 ? d.x : i == 1 ? d.y : d.z;
                float lo = i == 0 ? mn.x : i == 1 ? mn.y : mn.z, hi = i == 0 ? mx.x : i == 1 ? mx.y : mx.z;
                if (Math.Abs(di) < 1e-12f) { if (oi < lo || oi > hi) { tEnter = 0; return false; } continue; }
                float inv = 1f / di, t1 = (lo - oi) * inv, t2 = (hi - oi) * inv;
                if (t1 > t2) { float s = t1; t1 = t2; t2 = s; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) { tEnter = 0; return false; }
            }
            tEnter = tmin;
            return true;
        }

        /// <summary>A ray against a local box (min..max) entered from outside: the entry distance and the local face normal.</summary>
        public static bool RayBoxLocal(Vector3 o, Vector3 d, Vector3 mn, Vector3 mx, float maxT, out float t, out Vector3 n)
        {
            float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
            int axis = -1; float sign = 0;
            t = 0; n = default;
            for (int i = 0; i < 3; i++)
            {
                float oi = i == 0 ? o.x : i == 1 ? o.y : o.z, di = i == 0 ? d.x : i == 1 ? d.y : d.z;
                float lo = i == 0 ? mn.x : i == 1 ? mn.y : mn.z, hi = i == 0 ? mx.x : i == 1 ? mx.y : mx.z;
                if (Math.Abs(di) < 1e-12f) { if (oi < lo || oi > hi) return false; continue; }
                float inv = 1f / di, t1 = (lo - oi) * inv, t2 = (hi - oi) * inv;
                float s = -1f;
                if (t1 > t2) { float sw = t1; t1 = t2; t2 = sw; s = 1f; }
                if (t1 > tmin) { tmin = t1; axis = i; sign = s; }
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return false;
            }
            if (axis < 0 || tmin < 0f || tmin > maxT) return false;   // starts inside, or out of reach
            t = tmin;
            n = axis == 0 ? new Vector3(sign, 0, 0) : axis == 1 ? new Vector3(0, sign, 0) : new Vector3(0, 0, sign);
            return true;
        }

        public static bool RaySphere(Vector3 o, Vector3 d, Vector3 c, float r, float maxT, out float t)
        {
            t = 0;
            var m = o - c;
            float c2 = Vector3.Dot(m, m) - r * r;
            if (c2 <= 0f) return false;   // inside
            float b = Vector3.Dot(m, d);
            if (b > 0f) return false;
            float disc = b * b - c2;
            if (disc < 0f) return false;
            t = -b - (float)Math.Sqrt(disc);
            return t >= 0f && t <= maxT;
        }

        public static bool RayCapsule(Vector3 o, Vector3 d, Vector3 p0, Vector3 p1, float r, float maxT, out float t, out Vector3 n)
        {
            t = 0; n = default;
            if ((ClosestOnSegment(p0, p1, o) - o).sqrMagnitude <= r * r) return false;   // inside
            float best = float.MaxValue;
            var axis = p1 - p0;
            float len = axis.magnitude;
            if (len > 1e-6f)
            {
                var u = axis / len;
                var m = o - p0;
                var dp = d - u * Vector3.Dot(d, u);
                var mp = m - u * Vector3.Dot(m, u);
                float a = Vector3.Dot(dp, dp), b = 2f * Vector3.Dot(dp, mp), c = Vector3.Dot(mp, mp) - r * r;
                float disc = b * b - 4f * a * c;
                if (a > 1e-12f && disc >= 0f)
                {
                    float tc = (-b - (float)Math.Sqrt(disc)) / (2f * a);
                    if (tc >= 0f)
                    {
                        float s = Vector3.Dot(o + d * tc - p0, u);
                        if (s >= 0f && s <= len) best = tc;
                    }
                }
            }
            if (RaySphere(o, d, p0, r, maxT, out float t0) && t0 < best) best = t0;
            if (RaySphere(o, d, p1, r, maxT, out float t1) && t1 < best) best = t1;
            if (best > maxT) return false;
            t = best;
            var hp = o + d * t;
            n = (hp - ClosestOnSegment(p0, p1, hp)).normalized;
            return true;
        }

        /// <summary>Möller-Trumbore; front faces only unless both sides (Unity's front faces wind clockwise).</summary>
        public static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, bool bothSides, float maxT, out float t, out Vector3 n)
        {
            t = 0;
            var e1 = b - a; var e2 = c - a;
            n = Vector3.Cross(e1, e2);
            float facing = Vector3.Dot(n, d);
            if (!bothSides && facing >= 0f) return false;
            var pv = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, pv);
            if (Math.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            var tv = o - a;
            float u = Vector3.Dot(tv, pv) * inv;
            if (u < 0f || u > 1f) return false;
            var qv = Vector3.Cross(tv, e1);
            float v = Vector3.Dot(d, qv) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, qv) * inv;
            if (t < 0f || t > maxT) return false;
            n = n.normalized;
            if (facing > 0f) n = -n;
            return true;
        }
    }

    public static class Physics3D
    {
        public static Vector3 Gravity = new Vector3(0, -9.81f, 0);
        public static bool QueriesHitTriggers = true, QueriesHitBackfaces, AutoSyncTransforms, ReuseCallbacks = true, InvokeCallbacks = true;
        public static float DefaultContactOffset = 0.01f, SleepThreshold = 0.005f, BounceThreshold = 2f, MaxDepenetration = 10f;
        public static int SolverIterations = 6, VelocityIterations = 1;
        public static SimulationMode Mode = SimulationMode.FixedUpdate;
        public static readonly uint[] LayerMatrix = NewMatrix();
        static uint[] NewMatrix() { var m = new uint[32]; for (int i = 0; i < 32; i++) m[i] = 0xFFFFFFFFu; return m; }

        static readonly List<NCollider3D> colliders = new List<NCollider3D>();
        static readonly HashSet<NCollider3D> colliderSet = new HashSet<NCollider3D>();
        static readonly List<NRigidbody3D> bodies = new List<NRigidbody3D>();
        static readonly HashSet<NRigidbody3D> bodySet = new HashSet<NRigidbody3D>();
        static readonly HashSet<long> ignored = new HashSet<long>();

        /// <summary>Bumped when a collider moves (NTransform.Invalidate), changes, or turns on or off.</summary>
        public static int Moved, Version;
        /// <summary>
        /// Moved as the queries see it: with autoSyncTransforms off (CloverPit's PhysicsManager), Unity moves colliders into
        /// its physics scene at the simulation step and Physics.SyncTransforms, not at each transform write; the ray cache
        /// then holds through a frame's Update (each running diegetic menu element casts the same aim ray while the reels'
        /// symbols move: 4% of a slot frame in host_native_lhs, rp10).
        /// </summary>
        static int syncedMoved;
        static int MovedForQueries => AutoSyncTransforms ? Moved : syncedMoved;
        public static void SyncMoves() => syncedMoved = Moved;
        /// <summary>Bumped when rigidbodies come or go (colliders find theirs again).</summary>
        public static int BodiesVersion;
        public static void Changed() => Version++;

        public static void Track(NCollider3D c)
        {
            if (c.GameObject != null) c.GameObject.HasColliders3D = true;
            if (colliderSet.Add(c)) colliders.Add(c);
            Version++;
        }

        public static void Track(NRigidbody3D b)
        {
            if (bodySet.Add(b)) bodies.Add(b);
            BodiesVersion++;
            Version++;
        }

        public static bool LayersCollide(int a, int b) => (LayerMatrix[a & 31] & (1u << (b & 31))) != 0;
        static long Key(NCollider3D a, NCollider3D b) { long x = a.InstanceId, y = b.InstanceId; return x < y ? (x << 32) ^ (uint)y : (y << 32) ^ (uint)x; }
        public static void Ignore(NCollider3D a, NCollider3D b, bool on) { if (a == null || b == null) return; if (on) ignored.Add(Key(a, b)); else ignored.Remove(Key(a, b)); }
        public static bool Ignored(NCollider3D a, NCollider3D b) => ignored.Count > 0 && ignored.Contains(Key(a, b));

        static bool Alive(NComponent c) => !c.Destroyed && c.GameObject != null && !c.GameObject.Destroyed && !c.GameObject.IsAsset;
        public static bool Live(NCollider3D c) => Alive(c) && c.Enabled && c.GameObject.ActiveInHierarchy;
        static bool LiveBody(NRigidbody3D b) => Alive(b) && b.GameObject.ActiveInHierarchy;

        /// <summary>Drops destroyed colliders and bodies (scene unloads).</summary>
        static void Sweep()
        {
            int keep = 0;
            for (int i = 0; i < colliders.Count; i++)
                if (!colliders[i].Destroyed && colliders[i].GameObject != null && !colliders[i].GameObject.Destroyed) colliders[keep++] = colliders[i];
                else colliderSet.Remove(colliders[i]);
            colliders.RemoveRange(keep, colliders.Count - keep);
            keep = 0;
            for (int i = 0; i < bodies.Count; i++)
                if (!bodies[i].Destroyed && bodies[i].GameObject != null && !bodies[i].GameObject.Destroyed) bodies[keep++] = bodies[i];
                else bodySet.Remove(bodies[i]);
            bodies.RemoveRange(keep, bodies.Count - keep);
        }

        static int sweptAt = -1;
        static void SweepOncePerFrame()
        {
            if (sweptAt == Clock.FrameCount) return;
            sweptAt = Clock.FrameCount;
            Sweep();
        }

        // ---------------------------------------------------------------- rays

        static bool HitsTriggers(QueryTriggerInteraction q) => q == QueryTriggerInteraction.Collide || (q == QueryTriggerInteraction.UseGlobal && QueriesHitTriggers);

        /// <summary>One collider against a ray (d normalized): the hit, if the ray starts outside it.</summary>
        public static bool RayCollider(NCollider3D c, Vector3 o, Vector3 d, float maxT, bool bothSides, out RaycastHit hit)
        {
            hit = default;
            c.EnsureWorld();
            if (!Geometry3D.RayAabb(o, d, c.WorldBounds, maxT, out _)) return false;
            float t; Vector3 n;
            switch (c.Kind)
            {
                case Collider3DKind.Box:
                {
                    var lo = c.WInv.MultiplyPoint3x4(o);
                    var ld = c.WInv.MultiplyVector(d);
                    var h = c.Size * 0.5f;
                    if (!Geometry3D.RayBoxLocal(lo, ld, c.Center - h, c.Center + h, maxT, out t, out var ln)) return false;
                    n = c.NormalToWorld(ln);
                    break;
                }
                case Collider3DKind.Sphere:
                    if (!Geometry3D.RaySphere(o, d, c.WCenter, c.WRadius, maxT, out t)) return false;
                    n = (o + d * t - c.WCenter).normalized;
                    break;
                case Collider3DKind.Capsule:
                    if (!Geometry3D.RayCapsule(o, d, c.WP0, c.WP1, c.WRadius, maxT, out t, out n)) return false;
                    break;
                default:
                {
                    float best = float.MaxValue; Vector3 bn = default; int face = -1;
                    var tris = c.Tris;
                    for (int i = 0; i < c.TriBounds.Length; i++)
                    {
                        if (!Geometry3D.RayAabb(o, d, c.TriBounds[i], Math.Min(maxT, best), out _)) continue;
                        if (Geometry3D.RayTriangle(o, d, tris[i * 3], tris[i * 3 + 1], tris[i * 3 + 2], bothSides || c.Convex, Math.Min(maxT, best), out float tt, out var tn) && tt < best)
                        { best = tt; bn = tn; face = i; }
                    }
                    if (face < 0) return false;
                    t = best; n = bn;
                    hit.m_FaceID = (uint)face;
                    break;
                }
            }
            hit.m_Point = o + d * t;
            hit.m_Normal = n;
            hit.m_Distance = t;
            hit.m_Collider = c.InstanceId;
            return true;
        }

        struct RayKey : IEquatable<RayKey>
        {
            public Vector3 O, D; public float Max; public int Mask, Q;
            public bool Equals(RayKey k) => O.x == k.O.x && O.y == k.O.y && O.z == k.O.z && D.x == k.D.x && D.y == k.D.y && D.z == k.D.z && Max == k.Max && Mask == k.Mask && Q == k.Q;
            public override bool Equals(object o) => o is RayKey k && Equals(k);
            public override int GetHashCode() => HashCode.Combine(O, D, Max, Mask, Q);
        }

        static readonly Dictionary<RayKey, RaycastHit[]> rayCache = new Dictionary<RayKey, RaycastHit[]>();
        static int cacheFrame = -1, cacheVersion = -1, cacheMoved = -1, cacheActive = -1;
        static readonly List<RaycastHit> scratch = new List<RaycastHit>();
        public static long Rays, RaysCached;

        /// <summary>Every collider the ray hits (unordered, as Unity's), shared by same-frame repeats.</summary>
        public static RaycastHit[] RayAll(Vector3 o, Vector3 d, float maxT, int mask, QueryTriggerInteraction q)
        {
            float dl = d.magnitude;
            if (dl < 1e-12f || float.IsNaN(dl)) return Array.Empty<RaycastHit>();
            d /= dl;
            if (float.IsNaN(maxT) || maxT < 0f) return Array.Empty<RaycastHit>();
            if (cacheFrame != Clock.FrameCount || cacheVersion != Version || cacheMoved != MovedForQueries || cacheActive != NGameObject.ActiveVersion)
            {
                rayCache.Clear();
                cacheFrame = Clock.FrameCount; cacheVersion = Version; cacheMoved = MovedForQueries; cacheActive = NGameObject.ActiveVersion;
            }
            var key = new RayKey { O = o, D = d, Max = maxT, Mask = mask, Q = (int)q };
            Rays++;
            if (rayCache.TryGetValue(key, out var cached)) { RaysCached++; return cached; }
            SweepOncePerFrame();
            bool triggers = HitsTriggers(q);
            scratch.Clear();
            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                if (!Live(c) || (mask & (1 << (c.GameObject.Layer & 31))) == 0 || (c.IsTrigger && !triggers)) continue;
                if (RayCollider(c, o, d, maxT, QueriesHitBackfaces, out var hit)) scratch.Add(hit);
            }
            var r = scratch.Count == 0 ? Array.Empty<RaycastHit>() : scratch.ToArray();
            if (rayCache.Count < 256) rayCache[key] = r;
            return r;
        }

        public static bool RayFirst(Vector3 o, Vector3 d, float maxT, int mask, QueryTriggerInteraction q, out RaycastHit hit)
        {
            var all = RayAll(o, d, maxT, mask, q);
            hit = default;
            if (all.Length == 0) return false;
            int best = 0;
            for (int i = 1; i < all.Length; i++) if (all[i].m_Distance < all[best].m_Distance) best = i;
            hit = all[best];
            return true;
        }

        public static List<NCollider3D> OverlapSphere(Vector3 p, float r, int mask, QueryTriggerInteraction q)
        {
            SweepOncePerFrame();
            bool triggers = HitsTriggers(q);
            var list = new List<NCollider3D>();
            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                if (!Live(c) || (mask & (1 << (c.GameObject.Layer & 31))) == 0 || (c.IsTrigger && !triggers)) continue;
                c.EnsureWorld();
                if (Geometry3D.SqrDistance(c.WorldBounds, p) > r * r) continue;
                if ((c.Closest(p) - p).sqrMagnitude <= r * r) list.Add(c);
            }
            return list;
        }

        // ---------------------------------------------------------------- bodies

        static readonly List<NCollider3D> own = new List<NCollider3D>();

        static void OwnColliders(NRigidbody3D b, List<NCollider3D> into)
        {
            into.Clear();
            for (int i = 0; i < colliders.Count; i++)
            {
                var c = colliders[i];
                if (Live(c) && c.Body == b) into.Add(c);
            }
        }

        /// <summary>A moving collider's sphere for contacts: its centre and radius (a capsule's nearest point on its axis to p).</summary>
        static void SphereOf(NCollider3D c, Vector3 toward, out Vector3 center, out float r)
        {
            c.EnsureWorld();
            switch (c.Kind)
            {
                case Collider3DKind.Sphere: center = c.WCenter; r = c.WRadius; return;
                case Collider3DKind.Capsule: center = Geometry3D.ClosestOnSegment(c.WP0, c.WP1, toward); r = c.WRadius; return;
                default:
                    center = c.WorldBounds.center;
                    var e = c.WorldBounds.extents;
                    r = Math.Min(e.x, Math.Min(e.y, e.z));
                    return;
            }
        }

        /// <summary>The way out of a solid collider for a sphere: the push (normal x depth), or false when apart.</summary>
        static bool Penetration(NCollider3D solid, Vector3 center, float r, out Vector3 normal, out float depth)
        {
            normal = default; depth = 0;
            solid.EnsureWorld();
            if (Geometry3D.SqrDistance(solid.WorldBounds, center) > r * r) return false;
            switch (solid.Kind)
            {
                case Collider3DKind.Box:
                {
                    var l = solid.WInv.MultiplyPoint3x4(center);
                    var h = solid.Size * 0.5f;
                    var mn = solid.Center - h; var mx = solid.Center + h;
                    bool inside = l.x > mn.x && l.x < mx.x && l.y > mn.y && l.y < mx.y && l.z > mn.z && l.z < mx.z;
                    if (!inside)
                    {
                        var q = solid.W.MultiplyPoint3x4(new Vector3(Mathf.Clamp(l.x, mn.x, mx.x), Mathf.Clamp(l.y, mn.y, mx.y), Mathf.Clamp(l.z, mn.z, mx.z)));
                        var d = center - q;
                        float dist = d.magnitude;
                        if (dist >= r || dist < 1e-7f) return false;
                        normal = d / dist; depth = r - dist;
                        return true;
                    }
                    // the centre inside: out through the nearest face
                    float[] gaps = { l.x - mn.x, mx.x - l.x, l.y - mn.y, mx.y - l.y, l.z - mn.z, mx.z - l.z };
                    int f = 0;
                    for (int i = 1; i < 6; i++) if (gaps[i] < gaps[f]) f = i;
                    var ln = f == 0 ? Vector3.left : f == 1 ? Vector3.right : f == 2 ? Vector3.down : f == 3 ? Vector3.up : f == 4 ? Vector3.back : Vector3.forward;
                    normal = solid.NormalToWorld(ln);
                    var face = l + ln * gaps[f];
                    depth = (solid.W.MultiplyPoint3x4(face) - center).magnitude + r;
                    return true;
                }
                case Collider3DKind.Sphere:
                {
                    var d = center - solid.WCenter;
                    float dist = d.magnitude, sum = r + solid.WRadius;
                    if (dist >= sum) return false;
                    normal = dist > 1e-7f ? d / dist : Vector3.up; depth = sum - dist;
                    return true;
                }
                case Collider3DKind.Capsule:
                {
                    var s = Geometry3D.ClosestOnSegment(solid.WP0, solid.WP1, center);
                    var d = center - s;
                    float dist = d.magnitude, sum = r + solid.WRadius;
                    if (dist >= sum) return false;
                    normal = dist > 1e-7f ? d / dist : Vector3.up; depth = sum - dist;
                    return true;
                }
                default:
                {
                    // the deepest triangle contact
                    bool any = false;
                    var sb = new Bounds(center, Vector3.one * (2f * r));
                    var tris = solid.Tris;
                    for (int i = 0; i < solid.TriBounds.Length; i++)
                    {
                        if (!solid.TriBounds[i].Intersects(sb)) continue;
                        var q = Geometry3D.ClosestOnTriangle(center, tris[i * 3], tris[i * 3 + 1], tris[i * 3 + 2]);
                        var d = center - q;
                        float dist = d.magnitude;
                        if (dist >= r) continue;
                        Vector3 n;
                        if (dist > 1e-7f) n = d / dist;
                        else
                        {
                            n = Vector3.Cross(tris[i * 3 + 1] - tris[i * 3], tris[i * 3 + 2] - tris[i * 3]).normalized;
                            if (n.sqrMagnitude < 0.5f) continue;
                        }
                        float dep = r - dist;
                        if (dep > depth) { depth = dep; normal = n; any = true; }
                    }
                    return any;
                }
            }
        }

        static Vector3 Frozen(NRigidbody3D b, Vector3 v)
        {
            var k = b.Constraints;
            if ((k & RigidbodyConstraints.FreezePositionX) != 0) v.x = 0;
            if ((k & RigidbodyConstraints.FreezePositionY) != 0) v.y = 0;
            if ((k & RigidbodyConstraints.FreezePositionZ) != 0) v.z = 0;
            return v;
        }

        public static long StepTicks;

        public static void Step(float dt)
        {
            SyncMoves();
            if (Mode != SimulationMode.FixedUpdate || dt <= 0f) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            SweepOncePerFrame();
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (!LiveBody(b)) continue;
                var tr = b.GameObject.Transform;
                if (b.IsKinematic)
                {
                    if (b.MoveTo.HasValue) Icalls.SetWorldPosition(tr, b.MoveTo.Value);
                    if (b.RotateTo.HasValue) Icalls.SetWorldRotation(tr, b.RotateTo.Value);
                    b.MoveTo = null; b.RotateTo = null; b.Force = default;
                    continue;
                }
                if (b.MoveTo.HasValue) { Icalls.SetWorldPosition(tr, b.MoveTo.Value); b.MoveTo = null; }
                if (b.RotateTo.HasValue) { Icalls.SetWorldRotation(tr, b.RotateTo.Value); b.RotateTo = null; }
                var v = b.Velocity;
                if (b.UseGravity) v += Gravity * dt;
                if (b.Force != default) { v += b.Force * dt; b.Force = default; }
                if (b.Drag > 0f) v *= 1f / (1f + dt * b.Drag);
                v = Frozen(b, v);
                if (v.sqrMagnitude > b.MaxLinear * b.MaxLinear) v = v.normalized * b.MaxLinear;
                var p = tr.Position + v * dt;
                if (v != Vector3.zero) Icalls.SetWorldPosition(tr, p);
                if (b.DetectCollisions) v = Resolve(b, v);
                b.Velocity = v;
            }
            Triggers();
            StepTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>The body's solid colliders pushed out of the static solid ones; velocity into a contact removed.</summary>
        static Vector3 Resolve(NRigidbody3D b, Vector3 v)
        {
            OwnColliders(b, own);
            if (own.Count == 0) return v;
            var tr = b.GameObject.Transform;
            for (int iter = 0; iter < 4; iter++)
            {
                Vector3 push = default;
                float deepest = 0f;
                Vector3 deepestN = default;
                foreach (var a in own)
                {
                    if (a.IsTrigger) continue;
                    a.EnsureWorld();
                    for (int i = 0; i < colliders.Count; i++)
                    {
                        var s = colliders[i];
                        if (s.IsTrigger || !Live(s)) continue;
                        var sb = s.Body;
                        if (sb == b || (sb != null && !sb.IsKinematic)) continue;
                        if (!LayersCollide(a.GameObject.Layer, s.GameObject.Layer) || Ignored(a, s)) continue;
                        s.EnsureWorld();
                        if (!s.WorldBounds.Intersects(a.WorldBounds)) continue;
                        SphereOf(a, s.WorldBounds.center, out var c, out float r);
                        if (Penetration(s, c, r, out var n, out float depth) && depth > deepest) { deepest = depth; deepestN = n; }
                    }
                }
                if (deepest <= 1e-5f) break;
                push = Frozen(b, deepestN * deepest);
                if (push.sqrMagnitude < 1e-12f) break;
                Icalls.SetWorldPosition(tr, tr.Position + push);
                var pn = push.normalized;
                float vn = Vector3.Dot(v, pn);
                if (vn < 0f) v -= pn * vn;
            }
            return v;
        }

        // ---------------------------------------------------------------- triggers

        static HashSet<long> touching = new HashSet<long>(), now = new HashSet<long>();
        static readonly Dictionary<long, (NCollider3D a, NCollider3D b)> pairs = new Dictionary<long, (NCollider3D, NCollider3D)>();
        static readonly List<long> gone = new List<long>();

        static bool Overlap(NCollider3D a, NCollider3D s)
        {
            if (!a.WorldBounds.Intersects(s.WorldBounds)) return false;
            if (s.Kind == Collider3DKind.Mesh && !s.Convex && s.IsTrigger) return true;   // a concave trigger: its bounds
            SphereOf(a, s.WorldBounds.center, out var c, out float r);
            if (s.Kind == Collider3DKind.Box)
            {
                var q = s.Closest(c);
                return (q - c).sqrMagnitude <= r * r;
            }
            return Penetration(s, c, r, out _, out _) || (s.Closest(c) - c).sqrMagnitude <= r * r;
        }

        static void Triggers()
        {
            now.Clear();
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (!LiveBody(b)) continue;
                OwnColliders(b, own);
                foreach (var a in own)
                {
                    a.EnsureWorld();
                    for (int j = 0; j < colliders.Count; j++)
                    {
                        var s = colliders[j];
                        if (s == a || !(a.IsTrigger || s.IsTrigger) || !Live(s) || s.Body == b) continue;
                        if (!LayersCollide(a.GameObject.Layer, s.GameObject.Layer) || Ignored(a, s)) continue;
                        s.EnsureWorld();
                        if (!Overlap(a, s)) continue;
                        long k = Key(a, s);
                        if (!now.Add(k)) continue;
                        pairs[k] = (a, s);
                    }
                }
            }
            foreach (var k in now)
            {
                var (a, s) = pairs[k];
                Send(a, s, touching.Contains(k) ? 1 : 0);
            }
            gone.Clear();
            foreach (var k in touching) if (!now.Contains(k)) gone.Add(k);
            foreach (var k in gone)
            {
                if (pairs.TryGetValue(k, out var p))
                {
                    if (Alive(p.a) && Alive(p.b)) Send(p.a, p.b, 2);
                    pairs.Remove(k);
                }
            }
            var swap = touching; touching = now; now = swap;
        }

        /// <summary>U360_TRACE_TRIGGERS=1: each trigger pair's enter and exit.</summary>
        static readonly bool traceTriggers = Environment.GetEnvironmentVariable("U360_TRACE_TRIGGERS") == "1";

        static void Send(NCollider3D a, NCollider3D b, int phase)
        {
            if (traceTriggers && phase != 1) Log.Line("TRIGGER " + (phase == 0 ? "enter " : "exit ") + a.GameObject?.Name + " / " + b.GameObject?.Name + " at frame " + Clock.FrameCount);
            Deliver(a, b, phase);
            Deliver(b, a, phase);
        }

        static readonly List<NComponent> deliverSnap = new List<NComponent>();

        static void Deliver(NCollider3D self, NCollider3D other, int phase)
        {
            if (!Alive(self) || !self.GameObject.ActiveInHierarchy) return;
            var first = self.GameObject;
            var rb = self.Body;
            var second = rb != null && rb.GameObject != first ? rb.GameObject : null;
            DeliverTo(first, phase, other.Managed);
            if (second != null) DeliverTo(second, phase, other.Managed);
        }

        static void DeliverTo(NGameObject go, int phase, object arg)
        {
            var snap = go.Components.ToArray();
            foreach (var c in snap)
            {
                if (!(c is NBehaviour b) || b.Destroyed) continue;
                var ms = b.Messages;
                var m = phase == 0 ? ms.OnTriggerEnter : phase == 1 ? ms.OnTriggerStay : ms.OnTriggerExit;
                if (m == null) continue;
                var r = Behaviours.Send(b, m, arg);
                if (r is System.Collections.IEnumerator e) Coroutines.Start(b, e);
            }
        }

        public static void ForgetScene()
        {
            Sweep();
            touching.Clear(); now.Clear(); pairs.Clear();
            rayCache.Clear();
        }
    }

    public static unsafe partial class Icalls
    {
        static NCollider3D C3(IntPtr p) => Objects.At(p) as NCollider3D;
        static NRigidbody3D R3(IntPtr p) => Objects.At(p) as NRigidbody3D;

        // ---- Physics / PhysicsScene

        public static bool UnityEngine_PhysicsScene__IsValid_Internal_Injected(ref PhysicsScene physicsScene) => true;
        public static bool UnityEngine_PhysicsScene__IsEmpty_Internal_Injected(ref PhysicsScene physicsScene) => false;
        public static void UnityEngine_Physics__get_gravity_Injected(out Vector3 ret) => ret = Physics3D.Gravity;
        public static void UnityEngine_Physics__set_gravity_Injected(ref Vector3 value) => Physics3D.Gravity = value;
        public static bool UnityEngine_Physics__get_queriesHitTriggers() => Physics3D.QueriesHitTriggers;
        public static void UnityEngine_Physics__set_queriesHitTriggers(bool value) { Physics3D.QueriesHitTriggers = value; Physics3D.Changed(); }
        public static bool UnityEngine_Physics__get_queriesHitBackfaces() => Physics3D.QueriesHitBackfaces;
        public static void UnityEngine_Physics__set_queriesHitBackfaces(bool value) { Physics3D.QueriesHitBackfaces = value; Physics3D.Changed(); }
        public static bool UnityEngine_Physics__get_autoSyncTransforms() => Physics3D.AutoSyncTransforms;
        public static void UnityEngine_Physics__set_autoSyncTransforms(bool value) => Physics3D.AutoSyncTransforms = value;
        public static void UnityEngine_Physics__SyncTransforms() => Physics3D.SyncMoves();
        public static bool UnityEngine_Physics__get_reuseCollisionCallbacks() => Physics3D.ReuseCallbacks;
        public static void UnityEngine_Physics__set_reuseCollisionCallbacks(bool value) => Physics3D.ReuseCallbacks = value;
        public static bool UnityEngine_Physics__get_invokeCollisionCallbacks() => Physics3D.InvokeCallbacks;
        public static void UnityEngine_Physics__set_invokeCollisionCallbacks(bool value) => Physics3D.InvokeCallbacks = value;
        public static float UnityEngine_Physics__get_defaultContactOffset() => Physics3D.DefaultContactOffset;
        public static void UnityEngine_Physics__set_defaultContactOffset(float value) => Physics3D.DefaultContactOffset = value;
        public static float UnityEngine_Physics__get_sleepThreshold() => Physics3D.SleepThreshold;
        public static void UnityEngine_Physics__set_sleepThreshold(float value) => Physics3D.SleepThreshold = value;
        public static float UnityEngine_Physics__get_bounceThreshold() => Physics3D.BounceThreshold;
        public static void UnityEngine_Physics__set_bounceThreshold(float value) => Physics3D.BounceThreshold = value;
        public static float UnityEngine_Physics__get_defaultMaxDepenetrationVelocity() => Physics3D.MaxDepenetration;
        public static void UnityEngine_Physics__set_defaultMaxDepenetrationVelocity(float value) => Physics3D.MaxDepenetration = value;
        public static int UnityEngine_Physics__get_defaultSolverIterations() => Physics3D.SolverIterations;
        public static void UnityEngine_Physics__set_defaultSolverIterations(int value) => Physics3D.SolverIterations = value;
        public static int UnityEngine_Physics__get_defaultSolverVelocityIterations() => Physics3D.VelocityIterations;
        public static void UnityEngine_Physics__set_defaultSolverVelocityIterations(int value) => Physics3D.VelocityIterations = value;
        public static SimulationMode UnityEngine_Physics__get_simulationMode() => Physics3D.Mode;
        public static void UnityEngine_Physics__set_simulationMode(SimulationMode value) => Physics3D.Mode = value;
        public static void UnityEngine_Physics__IgnoreLayerCollision(int layer1, int layer2, bool ignore)
        {
            if ((uint)layer1 > 31 || (uint)layer2 > 31) return;
            if (ignore) { Physics3D.LayerMatrix[layer1] &= ~(1u << layer2); Physics3D.LayerMatrix[layer2] &= ~(1u << layer1); }
            else { Physics3D.LayerMatrix[layer1] |= 1u << layer2; Physics3D.LayerMatrix[layer2] |= 1u << layer1; }
        }
        public static bool UnityEngine_Physics__GetIgnoreLayerCollision(int layer1, int layer2) => !Physics3D.LayersCollide(layer1, layer2);
        public static void UnityEngine_Physics__IgnoreCollision_Injected(IntPtr collider1, IntPtr collider2, bool ignore) => Physics3D.Ignore(C3(collider1), C3(collider2), ignore);
        public static bool UnityEngine_Physics__GetIgnoreCollision_Injected(IntPtr collider1, IntPtr collider2)
        {
            var a = C3(collider1); var b = C3(collider2);
            return a != null && b != null && Physics3D.Ignored(a, b);
        }
        public static IntPtr UnityEngine_Physics__GetColliderByInstanceID_Injected(ref EntityId instanceID) => Objects.Ret(Objects.ByInstanceId((int)instanceID)?.Managed as Collider);
        public static IntPtr UnityEngine_Physics__GetBodyByInstanceID_Injected(ref EntityId instanceID) => Objects.Ret(Objects.ByInstanceId((int)instanceID)?.Managed as Rigidbody);

        public static bool UnityEngine_PhysicsScene__Internal_RaycastTest_Injected(ref PhysicsScene physicsScene, ref Ray ray, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Physics3D.RayFirst(ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction, out _);

        public static bool UnityEngine_PhysicsScene__Internal_Raycast_Injected(ref PhysicsScene physicsScene, ref Ray ray, float maxDistance, ref RaycastHit hit, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            bool r = Physics3D.RayFirst(ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction, out var h);
            hit = h;
            return r;
        }

        public static int UnityEngine_PhysicsScene__Internal_RaycastNonAlloc_Injected(ref PhysicsScene physicsScene, ref Ray ray, ref ManagedSpanWrapper raycastHits, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction)
        {
            var all = Physics3D.RayAll(ray.origin, ray.direction, maxDistance, mask, queryTriggerInteraction);
            if (raycastHits.begin == null || raycastHits.length <= 0) return 0;
            var dst = new Span<RaycastHit>(raycastHits.begin, raycastHits.length);
            int n = Math.Min(all.Length, dst.Length);
            for (int i = 0; i < n; i++) dst[i] = all[i];
            return n;
        }

        public static void UnityEngine_Physics__Internal_RaycastAll_Injected(ref PhysicsScene physicsScene, ref Ray ray, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction, out BlittableArrayWrapper ret)
            => Bind.OutArray<RaycastHit>(Physics3D.RayAll(ray.origin, ray.direction, maxDistance, mask, queryTriggerInteraction), out ret);

        public static Collider[] UnityEngine_Physics__OverlapSphere_Internal_Injected(ref PhysicsScene physicsScene, ref Vector3 position, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            var l = Physics3D.OverlapSphere(position, radius, layerMask, queryTriggerInteraction);
            var r = new Collider[l.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (Collider)l[i].Managed;
            return r;
        }

        public static int UnityEngine_PhysicsScene__OverlapSphereNonAlloc_Internal_Injected(ref PhysicsScene physicsScene, ref Vector3 position, float radius, Collider[] results, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            if (results == null) return 0;
            var l = Physics3D.OverlapSphere(position, radius, layerMask, queryTriggerInteraction);
            int n = Math.Min(l.Count, results.Length);
            for (int i = 0; i < n; i++) results[i] = (Collider)l[i].Managed;
            return n;
        }

        public static bool UnityEngine_Physics__CheckSphere_Internal_Injected(ref PhysicsScene physicsScene, ref Vector3 position, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
            => Physics3D.OverlapSphere(position, radius, layerMask, queryTriggerInteraction).Count > 0;

        public static void UnityEngine_Physics__Simulate_Internal_Injected(ref PhysicsScene physicsScene, float step, SimulationStage stages, SimulationOption options) => Physics3D.Step(step);

        // ---- Bounds (UnityEngine.Bounds' engine-side methods)

        public static bool UnityEngine_Bounds__Contains_Injected(ref Bounds self, ref Vector3 point) => Geometry3D.Contains(self, point);
        public static float UnityEngine_Bounds__SqrDistance_Injected(ref Bounds self, ref Vector3 point) => Geometry3D.SqrDistance(self, point);
        public static void UnityEngine_Bounds__ClosestPoint_Injected(ref Bounds self, ref Vector3 point, out Vector3 ret) => ret = Geometry3D.ClosestOnBounds(self, point);
        public static bool UnityEngine_Bounds__IntersectRayAABB_Injected(ref Ray ray, ref Bounds bounds, out float dist)
        {
            // Unity's: true from inside too (distance 0), the ray's direction as given
            var o = ray.origin;
            if (Geometry3D.Contains(bounds, o)) { dist = 0f; return true; }
            bool hit = Geometry3D.RayAabb(o, ray.direction, bounds, float.PositiveInfinity, out dist);
            if (!hit) dist = 0f;
            return hit;
        }

        // ---- Collider

        public static bool UnityEngine_Collider__get_enabled_Injected(IntPtr self) => C3(self)?.Enabled ?? false;
        public static void UnityEngine_Collider__set_enabled_Injected(IntPtr self, bool value)
        {
            var c = C3(self); if (c == null || c.Enabled == value) return;
            c.Enabled = value; Physics3D.Changed();
        }
        public static IntPtr UnityEngine_Collider__get_attachedRigidbody_Injected(IntPtr self) => Objects.Ret(C3(self)?.Body?.Managed as Rigidbody);
        public static bool UnityEngine_Collider__get_isTrigger_Injected(IntPtr self) => C3(self)?.IsTrigger ?? false;
        public static void UnityEngine_Collider__set_isTrigger_Injected(IntPtr self, bool value) { var c = C3(self); if (c != null) { c.IsTrigger = value; Physics3D.Changed(); } }
        public static float UnityEngine_Collider__get_contactOffset_Injected(IntPtr self) => C3(self)?.ContactOffset ?? 0.01f;
        public static void UnityEngine_Collider__set_contactOffset_Injected(IntPtr self, float value) { var c = C3(self); if (c != null) c.ContactOffset = value; }
        public static void UnityEngine_Collider__get_bounds_Injected(IntPtr self, out Bounds ret)
        {
            var c = C3(self);
            if (c == null || c.GameObject == null || c.GameObject.Transform == null) { ret = default; return; }
            c.EnsureWorld(); ret = c.WorldBounds;
        }
        public static void UnityEngine_Collider__ClosestPoint_Injected(IntPtr self, ref Vector3 position, out Vector3 ret)
        {
            var c = C3(self);
            ret = c == null || c.GameObject?.Transform == null ? position : c.Closest(position);
        }
        public static void UnityEngine_Collider__Raycast_Injected(IntPtr self, ref Ray ray, float maxDistance, ref bool hasHit, out RaycastHit ret)
        {
            ret = default; hasHit = false;
            var c = C3(self);
            if (c == null || !Physics3D.Live(c)) return;
            var d = ray.direction;
            if (d.sqrMagnitude < 1e-20f) return;
            hasHit = Physics3D.RayCollider(c, ray.origin, d.normalized, maxDistance, true, out ret);
        }
        public static void UnityEngine_Collider__Internal_ClosestPointOnBounds_Injected(IntPtr self, ref Vector3 point, ref Vector3 outPos, ref float distance)
        {
            var c = C3(self);
            if (c == null) { outPos = point; distance = 0; return; }
            c.EnsureWorld();
            outPos = Geometry3D.ClosestOnBounds(c.WorldBounds, point);
            distance = (outPos - point).sqrMagnitude;
        }
        public static IntPtr UnityEngine_Collider__get_sharedMaterial_Injected(IntPtr self) => Objects.Ret(C3(self)?.Material);
        public static void UnityEngine_Collider__set_sharedMaterial_Injected(IntPtr self, IntPtr value) { var c = C3(self); if (c != null) c.Material = Objects.At(value)?.Managed; }
        public static IntPtr UnityEngine_Collider__get_material_Injected(IntPtr self) => Objects.Ret(C3(self)?.Material);
        public static void UnityEngine_Collider__set_material_Injected(IntPtr self, IntPtr value) { var c = C3(self); if (c != null) c.Material = Objects.At(value)?.Managed; }
        public static bool UnityEngine_Collider__get_providesContacts_Injected(IntPtr self) => false;
        public static void UnityEngine_Collider__set_providesContacts_Injected(IntPtr self, bool value) { }
        public static bool UnityEngine_Collider__get_hasModifiableContacts_Injected(IntPtr self) => false;
        public static void UnityEngine_Collider__set_hasModifiableContacts_Injected(IntPtr self, bool value) { }

        // ---- the four kinds

        public static void UnityEngine_BoxCollider__get_center_Injected(IntPtr self, out Vector3 ret) => ret = C3(self)?.Center ?? default;
        public static void UnityEngine_BoxCollider__set_center_Injected(IntPtr self, ref Vector3 value) { var c = C3(self); if (c != null) { c.Center = value; c.ShapeVersion++; } }
        public static void UnityEngine_BoxCollider__get_size_Injected(IntPtr self, out Vector3 ret) => ret = C3(self)?.Size ?? Vector3.one;
        public static void UnityEngine_BoxCollider__set_size_Injected(IntPtr self, ref Vector3 value) { var c = C3(self); if (c != null) { c.Size = value; c.ShapeVersion++; } }
        public static void UnityEngine_SphereCollider__get_center_Injected(IntPtr self, out Vector3 ret) => ret = C3(self)?.Center ?? default;
        public static void UnityEngine_SphereCollider__set_center_Injected(IntPtr self, ref Vector3 value) { var c = C3(self); if (c != null) { c.Center = value; c.ShapeVersion++; } }
        public static float UnityEngine_SphereCollider__get_radius_Injected(IntPtr self) => C3(self)?.Radius ?? 0.5f;
        public static void UnityEngine_SphereCollider__set_radius_Injected(IntPtr self, float value) { var c = C3(self); if (c != null) { c.Radius = value; c.ShapeVersion++; } }
        public static void UnityEngine_CapsuleCollider__get_center_Injected(IntPtr self, out Vector3 ret) => ret = C3(self)?.Center ?? default;
        public static void UnityEngine_CapsuleCollider__set_center_Injected(IntPtr self, ref Vector3 value) { var c = C3(self); if (c != null) { c.Center = value; c.ShapeVersion++; } }
        public static float UnityEngine_CapsuleCollider__get_radius_Injected(IntPtr self) => C3(self)?.Radius ?? 0.5f;
        public static void UnityEngine_CapsuleCollider__set_radius_Injected(IntPtr self, float value) { var c = C3(self); if (c != null) { c.Radius = value; c.ShapeVersion++; } }
        public static float UnityEngine_CapsuleCollider__get_height_Injected(IntPtr self) => C3(self)?.Height ?? 2f;
        public static void UnityEngine_CapsuleCollider__set_height_Injected(IntPtr self, float value) { var c = C3(self); if (c != null) { c.Height = value; c.ShapeVersion++; } }
        public static int UnityEngine_CapsuleCollider__get_direction_Injected(IntPtr self) => C3(self)?.Direction ?? 1;
        public static void UnityEngine_CapsuleCollider__set_direction_Injected(IntPtr self, int value) { var c = C3(self); if (c != null) { c.Direction = value; c.ShapeVersion++; } }
        public static IntPtr UnityEngine_MeshCollider__get_sharedMesh_Injected(IntPtr self) => Objects.Ret(C3(self)?.Mesh);
        public static void UnityEngine_MeshCollider__set_sharedMesh_Injected(IntPtr self, IntPtr value) { var c = C3(self); if (c != null) { c.Mesh = Objects.At(value)?.Managed as Mesh; c.ShapeVersion++; } }
        public static bool UnityEngine_MeshCollider__get_convex_Injected(IntPtr self) => C3(self)?.Convex ?? false;
        public static void UnityEngine_MeshCollider__set_convex_Injected(IntPtr self, bool value) { var c = C3(self); if (c != null) { c.Convex = value; c.ShapeVersion++; } }

        // ---- Rigidbody

        public static void UnityEngine_Rigidbody__get_linearVelocity_Injected(IntPtr self, out Vector3 ret) => ret = R3(self)?.Velocity ?? default;
        public static void UnityEngine_Rigidbody__set_linearVelocity_Injected(IntPtr self, ref Vector3 value) { var b = R3(self); if (b != null) { b.Velocity = value; b.Sleeping = false; } }
        public static void UnityEngine_Rigidbody__get_angularVelocity_Injected(IntPtr self, out Vector3 ret) => ret = R3(self)?.AngularVelocity ?? default;
        public static void UnityEngine_Rigidbody__set_angularVelocity_Injected(IntPtr self, ref Vector3 value) { var b = R3(self); if (b != null) b.AngularVelocity = value; }
        public static float UnityEngine_Rigidbody__get_linearDamping_Injected(IntPtr self) => R3(self)?.Drag ?? 0f;
        public static void UnityEngine_Rigidbody__set_linearDamping_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.Drag = value; }
        public static float UnityEngine_Rigidbody__get_angularDamping_Injected(IntPtr self) => R3(self)?.AngularDrag ?? 0.05f;
        public static void UnityEngine_Rigidbody__set_angularDamping_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.AngularDrag = value; }
        public static float UnityEngine_Rigidbody__get_mass_Injected(IntPtr self) => R3(self)?.Mass ?? 1f;
        public static void UnityEngine_Rigidbody__set_mass_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.Mass = Math.Max(1e-7f, value); }
        public static bool UnityEngine_Rigidbody__get_useGravity_Injected(IntPtr self) => R3(self)?.UseGravity ?? false;
        public static void UnityEngine_Rigidbody__set_useGravity_Injected(IntPtr self, bool value) { var b = R3(self); if (b != null) b.UseGravity = value; }
        public static bool UnityEngine_Rigidbody__get_isKinematic_Injected(IntPtr self) => R3(self)?.IsKinematic ?? false;
        public static void UnityEngine_Rigidbody__set_isKinematic_Injected(IntPtr self, bool value) { var b = R3(self); if (b != null) { b.IsKinematic = value; Physics3D.Changed(); } }
        public static RigidbodyConstraints UnityEngine_Rigidbody__get_constraints_Injected(IntPtr self) => R3(self)?.Constraints ?? RigidbodyConstraints.None;
        public static void UnityEngine_Rigidbody__set_constraints_Injected(IntPtr self, RigidbodyConstraints value) { var b = R3(self); if (b != null) b.Constraints = value; }
        public static CollisionDetectionMode UnityEngine_Rigidbody__get_collisionDetectionMode_Injected(IntPtr self) => R3(self)?.Detection ?? CollisionDetectionMode.Discrete;
        public static void UnityEngine_Rigidbody__set_collisionDetectionMode_Injected(IntPtr self, CollisionDetectionMode value) { var b = R3(self); if (b != null) b.Detection = value; }
        public static RigidbodyInterpolation UnityEngine_Rigidbody__get_interpolation_Injected(IntPtr self) => R3(self)?.Interpolation ?? RigidbodyInterpolation.None;
        public static void UnityEngine_Rigidbody__set_interpolation_Injected(IntPtr self, RigidbodyInterpolation value) { var b = R3(self); if (b != null) b.Interpolation = value; }
        public static bool UnityEngine_Rigidbody__get_detectCollisions_Injected(IntPtr self) => R3(self)?.DetectCollisions ?? true;
        public static void UnityEngine_Rigidbody__set_detectCollisions_Injected(IntPtr self, bool value) { var b = R3(self); if (b != null) b.DetectCollisions = value; }
        public static void UnityEngine_Rigidbody__get_centerOfMass_Injected(IntPtr self, out Vector3 ret) => ret = R3(self)?.CenterOfMass ?? default;
        public static void UnityEngine_Rigidbody__set_centerOfMass_Injected(IntPtr self, ref Vector3 value) { var b = R3(self); if (b != null) b.CenterOfMass = value; }
        public static void UnityEngine_Rigidbody__get_worldCenterOfMass_Injected(IntPtr self, out Vector3 ret)
        {
            var b = R3(self);
            ret = b?.GameObject?.Transform != null ? b.GameObject.Transform.LocalToWorld.MultiplyPoint3x4(b.CenterOfMass) : default;
        }
        public static void UnityEngine_Rigidbody__get_inertiaTensor_Injected(IntPtr self, out Vector3 ret) => ret = R3(self)?.Inertia ?? Vector3.one;
        public static void UnityEngine_Rigidbody__set_inertiaTensor_Injected(IntPtr self, ref Vector3 value) { var b = R3(self); if (b != null) b.Inertia = value; }
        public static void UnityEngine_Rigidbody__get_position_Injected(IntPtr self, out Vector3 ret) => ret = R3(self)?.GameObject?.Transform?.Position ?? default;
        public static void UnityEngine_Rigidbody__set_position_Injected(IntPtr self, ref Vector3 value) { var b = R3(self); if (b?.GameObject != null) SetWorldPosition(b.GameObject.Transform, value); }
        public static void UnityEngine_Rigidbody__get_rotation_Injected(IntPtr self, out Quaternion ret) => ret = R3(self)?.GameObject?.Transform?.Rotation ?? Quaternion.identity;
        public static void UnityEngine_Rigidbody__set_rotation_Injected(IntPtr self, ref Quaternion value) { var b = R3(self); if (b?.GameObject != null) SetWorldRotation(b.GameObject.Transform, value); }
        public static void UnityEngine_Rigidbody__MovePosition_Injected(IntPtr self, ref Vector3 position) { var b = R3(self); if (b != null) b.MoveTo = position; }
        public static void UnityEngine_Rigidbody__MoveRotation_Injected(IntPtr self, ref Quaternion rot) { var b = R3(self); if (b != null) b.RotateTo = rot; }
        public static void UnityEngine_Rigidbody__Move_Injected(IntPtr self, ref Vector3 position, ref Quaternion rotation) { var b = R3(self); if (b != null) { b.MoveTo = position; b.RotateTo = rotation; } }
        public static void UnityEngine_Rigidbody__Sleep_Injected(IntPtr self) { var b = R3(self); if (b != null) { b.Sleeping = true; b.Velocity = default; b.AngularVelocity = default; } }
        public static bool UnityEngine_Rigidbody__IsSleeping_Injected(IntPtr self) => R3(self)?.Sleeping ?? false;
        public static void UnityEngine_Rigidbody__WakeUp_Injected(IntPtr self) { var b = R3(self); if (b != null) b.Sleeping = false; }
        public static float UnityEngine_Rigidbody__get_sleepThreshold_Injected(IntPtr self) => R3(self)?.SleepThreshold ?? 0.005f;
        public static void UnityEngine_Rigidbody__set_sleepThreshold_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.SleepThreshold = value; }
        public static float UnityEngine_Rigidbody__get_maxAngularVelocity_Injected(IntPtr self) => R3(self)?.MaxAngular ?? 7f;
        public static void UnityEngine_Rigidbody__set_maxAngularVelocity_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.MaxAngular = value; }
        public static float UnityEngine_Rigidbody__get_maxLinearVelocity_Injected(IntPtr self) => R3(self)?.MaxLinear ?? 1e16f;
        public static void UnityEngine_Rigidbody__set_maxLinearVelocity_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.MaxLinear = value; }
        public static float UnityEngine_Rigidbody__get_maxDepenetrationVelocity_Injected(IntPtr self) => R3(self)?.MaxDepenetration ?? 1e10f;
        public static void UnityEngine_Rigidbody__set_maxDepenetrationVelocity_Injected(IntPtr self, float value) { var b = R3(self); if (b != null) b.MaxDepenetration = value; }
        public static int UnityEngine_Rigidbody__get_solverIterations_Injected(IntPtr self) => R3(self)?.SolverIterations ?? 6;
        public static void UnityEngine_Rigidbody__set_solverIterations_Injected(IntPtr self, int value) { var b = R3(self); if (b != null) b.SolverIterations = value; }
        public static int UnityEngine_Rigidbody__get_solverVelocityIterations_Injected(IntPtr self) => R3(self)?.VelocityIterations ?? 1;
        public static void UnityEngine_Rigidbody__set_solverVelocityIterations_Injected(IntPtr self, int value) { var b = R3(self); if (b != null) b.VelocityIterations = value; }
        public static void UnityEngine_Rigidbody__GetPointVelocity_Injected(IntPtr self, ref Vector3 worldPoint, out Vector3 ret) => ret = R3(self)?.Velocity ?? default;
        public static void UnityEngine_Rigidbody__GetRelativePointVelocity_Injected(IntPtr self, ref Vector3 relativePoint, out Vector3 ret) => ret = R3(self)?.Velocity ?? default;

        static void AddForce3(NRigidbody3D b, Vector3 f, ForceMode mode)
        {
            if (b == null || b.IsKinematic) return;
            switch (mode)
            {
                case ForceMode.Force: b.Force += f / Math.Max(1e-7f, b.Mass); break;
                case ForceMode.Acceleration: b.Force += f; break;
                case ForceMode.Impulse: b.Velocity += f / Math.Max(1e-7f, b.Mass); break;
                case ForceMode.VelocityChange: b.Velocity += f; break;
            }
            b.Sleeping = false;
        }
        public static void UnityEngine_Rigidbody__AddForce_Injected(IntPtr self, ref Vector3 force, ForceMode mode) => AddForce3(R3(self), force, mode);
        public static void UnityEngine_Rigidbody__AddRelativeForce_Injected(IntPtr self, ref Vector3 force, ForceMode mode)
        {
            var b = R3(self);
            if (b?.GameObject?.Transform != null) AddForce3(b, b.GameObject.Transform.Rotation * force, mode);
        }
        public static void UnityEngine_Rigidbody__AddForceAtPosition_Injected(IntPtr self, ref Vector3 force, ref Vector3 position, ForceMode mode) => AddForce3(R3(self), force, mode);
        public static void UnityEngine_Rigidbody__AddTorque_Injected(IntPtr self, ref Vector3 torque, ForceMode mode) { }
        public static void UnityEngine_Rigidbody__AddRelativeTorque_Injected(IntPtr self, ref Vector3 torque, ForceMode mode) { }
    }
}
