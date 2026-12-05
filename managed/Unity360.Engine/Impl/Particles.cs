using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unity360.Engine
{
    /// <summary>
    /// A ParticleSystem's MinMaxCurve as serialized: minMaxState 0 a constant (scalar), 1 a curve (times scalar), 2
    /// random between two curves (both times scalar), 3 random between two constants (minScalar, scalar).
    /// </summary>
    public sealed class PCurve
    {
        public int State;
        public float Scalar, MinScalar;
        List<Keyframe> max, min;
        WrapMode maxPre, maxPost, minPre, minPost;

        public static PCurve Read(object t, float def = 0f)
        {
            var c = new PCurve { Scalar = def, MinScalar = def };
            if (t == null) return c;
            c.State = (int)Tree.Int(t, "minMaxState");
            c.Scalar = Tree.Float(t, "scalar", def);
            c.MinScalar = Tree.Float(t, "minScalar", def);
            if (c.State == 1 || c.State == 2) c.max = Keys(Tree.Get(t, "maxCurve"), out c.maxPre, out c.maxPost);
            if (c.State == 2) c.min = Keys(Tree.Get(t, "minCurve"), out c.minPre, out c.minPost);
            return c;
        }

        static List<Keyframe> Keys(object curve, out WrapMode pre, out WrapMode post)
        {
            var keys = new List<Keyframe>();
            pre = Icalls.CurveWrapFromInternal((int)Tree.Int(curve, "m_PreInfinity", 2));
            post = Icalls.CurveWrapFromInternal((int)Tree.Int(curve, "m_PostInfinity", 2));
            if (curve == null) return keys;
            foreach (var k in Tree.List(curve, "m_Curve"))
                keys.Add(new Keyframe(Tree.Float(k, "time"), Tree.Float(k, "value"), Tree.Float(k, "inSlope"), Tree.Float(k, "outSlope")));
            return keys;
        }

        /// <summary>The value at t (0-1 along the particle's life or the system's duration), rnd the particle's own 0-1.</summary>
        public float Eval(float t, float rnd)
        {
            switch (State)
            {
                case 0: return Scalar;
                case 1: return Scalar * Icalls.EvaluateCurve(max, maxPre, maxPost, t);
                case 2:
                    {
                        float a = Icalls.EvaluateCurve(min, minPre, minPost, t), b = Icalls.EvaluateCurve(max, maxPre, maxPost, t);
                        return Scalar * (a + (b - a) * rnd);
                    }
                default: return MinScalar + (Scalar - MinScalar) * rnd;
            }
        }

        /// <summary>Whether it is a constant (no per-particle work in the update).</summary>
        public bool Constant => State == 0 || (State == 3 && MinScalar == Scalar);
    }

    /// <summary>A Gradient as serialized (key0-7, ctime0-7 and atime0-7 in 1/65535, m_Mode 1 fixed steps).</summary>
    public sealed class PGrad
    {
        Color[] c = { Color.white };
        float[] ct = { 0f }, a = { 1f }, at = { 0f };
        bool steps;

        public static PGrad Read(object g)
        {
            var r = new PGrad();
            if (g == null) return r;
            int nc = Math.Clamp((int)Tree.Int(g, "m_NumColorKeys", 2), 1, 8), na = Math.Clamp((int)Tree.Int(g, "m_NumAlphaKeys", 2), 1, 8);
            r.c = new Color[nc]; r.ct = new float[nc]; r.a = new float[na]; r.at = new float[na];
            for (int i = 0; i < nc; i++) { r.c[i] = Tree.Color(g, "key" + i); r.ct[i] = Tree.Int(g, "ctime" + i) / 65535f; }
            for (int i = 0; i < na; i++) { r.a[i] = Tree.Color(g, "key" + i).a; r.at[i] = Tree.Int(g, "atime" + i) / 65535f; }
            r.steps = Tree.Int(g, "m_Mode") == 1;
            return r;
        }

        static void Keyed(float[] times, float t, bool step, out int lo, out float k)
        {
            lo = 0; k = 0f;
            int n = times.Length;
            if (n <= 1 || t <= times[0]) return;
            for (int i = 1; i < n; i++)
                if (t <= times[i])
                {
                    lo = i - 1;
                    float span = times[i] - times[i - 1];
                    k = step ? 1f : span > 1e-6f ? (t - times[i - 1]) / span : 1f;
                    return;
                }
            lo = n - 1;
        }

        public Color At(float t)
        {
            Keyed(ct, t, steps, out int ci, out float ck);
            var col = ci + 1 < c.Length ? Color.Lerp(c[ci], c[ci + 1], ck) : c[ci];
            Keyed(at, t, steps, out int ai, out float ak);
            col.a = ai + 1 < a.Length ? a[ai] + (a[ai + 1] - a[ai]) * ak : a[ai];
            return col;
        }
    }

    /// <summary>A MinMaxGradient: 0 a colour, 1 a gradient, 2 random between two colours, 3 between two gradients, 4 a random colour of the gradient.</summary>
    public sealed class PColor
    {
        public int State;
        public Color MaxColor = Color.white, MinColor = Color.white;
        PGrad max, min;

        public static PColor Read(object t)
        {
            var r = new PColor();
            if (t == null) return r;
            r.State = (int)Tree.Int(t, "minMaxState");
            r.MaxColor = Tree.Color(t, "maxColor");
            r.MinColor = Tree.Color(t, "minColor");
            if (r.State == 1 || r.State == 3 || r.State == 4) r.max = PGrad.Read(Tree.Get(t, "maxGradient"));
            if (r.State == 3) r.min = PGrad.Read(Tree.Get(t, "minGradient"));
            return r;
        }

        public Color Eval(float t, float rnd) => State switch
        {
            0 => MaxColor,
            1 => max.At(t),
            2 => Color.Lerp(MinColor, MaxColor, rnd),
            3 => Color.Lerp(min.At(t), max.At(t), rnd),
            4 => max.At(rnd),
            _ => MaxColor,
        };
    }

    /// <summary>
    /// A ParticleSystem's modules as serialized, read once a prefab or scene object (instances share it): the main
    /// module, emission (rate and bursts), shape, size / rotation / colour / velocity / force over lifetime and the
    /// texture sheet (grid or sprites). Noise, collision, sub-emitters, trails and lights are left out.
    /// </summary>
    public sealed class PConfig
    {
        public float Duration = 5f, SimSpeed = 1f;
        public bool Looping, PlayOnAwake, Unscaled;
        /// <summary>moveWithTransform: 0 local, 1 world. scalingMode: 0 hierarchy, 1 local, 2 shape.</summary>
        public int Space, Scaling;
        public int MaxParticles = 1000;
        /// <summary>cullingMode: 0 automatic (looping systems pause off screen), 1 pause and catch up, 2 pause, 3 always simulate.</summary>
        public int Culling;
        /// <summary>The largest a particle's size can grow over its life (its start size's bound times the size curve's).</summary>
        public float SizeBound = 1f;
        public PCurve StartDelay, Lifetime, Speed, Size, SizeY, SizeZ, RotX, RotY, Rot, Gravity;
        public bool Size3D, Rotation3D;
        public PColor StartColor;
        public bool Emission;
        public PCurve Rate;
        public struct Burst { public float Time, Interval, Probability; public int Cycles; public PCurve Count; }
        public Burst[] Bursts = Array.Empty<Burst>();
        public bool Shape;
        public int ShapeType;
        public float Angle, Length, Radius, RadiusThickness = 1f, Arc = 360f, RandomDir, SphericalDir;
        public Vector3 ShapePos, ShapeScale = Vector3.one;
        public Quaternion ShapeRot = Quaternion.identity;
        public bool SizeOn, ColorOn, RotOn, VelOn, ForceOn, VelWorld, ForceWorld;
        public PCurve SizeCurve, RotCurve, VelX, VelY, VelZ, SpeedModifier, FX, FY, FZ;
        public PColor ColorOver;
        public bool UvOn;
        public int UvMode, TilesX = 1, TilesY = 1, AnimType, RowMode, RowIndex;
        public float Cycles = 1f;
        public PCurve FrameOverTime, StartFrame;
        public Sprite[] Sprites = Array.Empty<Sprite>();

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ChobObject, PConfig> shared =
            new System.Runtime.CompilerServices.ConditionalWeakTable<ChobObject, PConfig>();
        /// <summary>The settings of a serialized system, read once while the object lives.</summary>
        public static PConfig Shared(ChobObject co) => co == null ? Read(null) : shared.GetValue(co, Read);

        public static PConfig Read(ChobObject co)
        {
            var c = new PConfig();
            var t = co?.Tree;
            if (t == null) return c;
            c.Duration = Math.Max(0.05f, Tree.Float(t, "lengthInSec", 5f));
            c.SimSpeed = Tree.Float(t, "simulationSpeed", 1f);
            c.Looping = Tree.Bool(t, "looping");
            c.PlayOnAwake = Tree.Bool(t, "playOnAwake", true);
            c.Unscaled = Tree.Bool(t, "useUnscaledTime");
            c.Space = (int)Tree.Int(t, "moveWithTransform");
            c.Scaling = (int)Tree.Int(t, "scalingMode", 1);
            c.Culling = (int)Tree.Int(t, "cullingMode");
            c.StartDelay = PCurve.Read(Tree.Get(t, "startDelay"));
            var im = Tree.Get(t, "InitialModule");
            c.Lifetime = PCurve.Read(Tree.Get(im, "startLifetime"), 5f);
            c.Speed = PCurve.Read(Tree.Get(im, "startSpeed"), 5f);
            c.Size = PCurve.Read(Tree.Get(im, "startSize"), 1f);
            c.SizeY = PCurve.Read(Tree.Get(im, "startSizeY"), 1f);
            c.SizeZ = PCurve.Read(Tree.Get(im, "startSizeZ"), 1f);
            c.RotX = PCurve.Read(Tree.Get(im, "startRotationX"));
            c.RotY = PCurve.Read(Tree.Get(im, "startRotationY"));
            c.Rot = PCurve.Read(Tree.Get(im, "startRotation"));
            c.Gravity = PCurve.Read(Tree.Get(im, "gravityModifier"));
            c.Size3D = Tree.Bool(im, "size3D");
            c.Rotation3D = Tree.Bool(im, "rotation3D");
            float Bound(PCurve k) => Math.Max(Math.Abs(k.Scalar), Math.Abs(k.MinScalar));
            c.StartColor = PColor.Read(Tree.Get(im, "startColor"));
            c.MaxParticles = Math.Clamp((int)Tree.Int(im, "maxNumParticles", 1000), 0, 4096);

            var em = Tree.Get(t, "EmissionModule");
            c.Emission = Tree.Bool(em, "enabled");
            c.Rate = PCurve.Read(Tree.Get(em, "rateOverTime"));
            var bl = Tree.List(em, "m_Bursts");
            int nb = Math.Min(bl.Count, (int)Tree.Int(em, "m_BurstCount", bl.Count));
            c.Bursts = new Burst[Math.Max(0, nb)];
            for (int i = 0; i < c.Bursts.Length; i++)
                c.Bursts[i] = new Burst
                {
                    Time = Tree.Float(bl[i], "time"), Interval = Math.Max(0.0001f, Tree.Float(bl[i], "repeatInterval", 0.01f)),
                    Probability = Tree.Float(bl[i], "probability", 1f), Cycles = (int)Tree.Int(bl[i], "cycleCount", 1),
                    Count = PCurve.Read(Tree.Get(bl[i], "countCurve"), 30f),
                };

            var sh = Tree.Get(t, "ShapeModule");
            c.Shape = Tree.Bool(sh, "enabled");
            c.ShapeType = (int)Tree.Int(sh, "type", 4);
            c.Angle = Tree.Float(sh, "angle", 25f);
            c.Length = Tree.Float(sh, "length", 5f);
            c.RadiusThickness = Tree.Float(sh, "radiusThickness", 1f);
            c.Radius = Tree.Float(Tree.Get(sh, "radius"), "value", 1f);
            c.Arc = Tree.Float(Tree.Get(sh, "arc"), "value", 360f);
            c.RandomDir = Tree.Float(sh, "randomDirectionAmount");
            c.SphericalDir = Tree.Float(sh, "sphericalDirectionAmount");
            c.ShapePos = Tree.Vec3(sh, "m_Position");
            c.ShapeScale = Tree.Get(sh, "m_Scale") != null ? Tree.Vec3(sh, "m_Scale") : Vector3.one;
            c.ShapeRot = Quaternion.Euler(Tree.Vec3(sh, "m_Rotation"));

            var sz = Tree.Get(t, "SizeModule");
            c.SizeOn = Tree.Bool(sz, "enabled"); c.SizeCurve = PCurve.Read(Tree.Get(sz, "curve"), 1f);
            c.SizeBound = Math.Max(Bound(c.Size), c.Size3D ? Math.Max(Bound(c.SizeY), Bound(c.SizeZ)) : 0f) * (c.SizeOn ? Math.Max(1f, Bound(c.SizeCurve)) : 1f);
            var ro = Tree.Get(t, "RotationModule");
            c.RotOn = Tree.Bool(ro, "enabled"); c.RotCurve = PCurve.Read(Tree.Get(ro, "curve"));
            var co2 = Tree.Get(t, "ColorModule");
            c.ColorOn = Tree.Bool(co2, "enabled"); c.ColorOver = PColor.Read(Tree.Get(co2, "gradient"));
            var ve = Tree.Get(t, "VelocityModule");
            c.VelOn = Tree.Bool(ve, "enabled");
            c.VelX = PCurve.Read(Tree.Get(ve, "x")); c.VelY = PCurve.Read(Tree.Get(ve, "y")); c.VelZ = PCurve.Read(Tree.Get(ve, "z"));
            c.SpeedModifier = PCurve.Read(Tree.Get(ve, "speedModifier"), 1f);
            c.VelWorld = Tree.Bool(ve, "inWorldSpace");
            var fo = Tree.Get(t, "ForceModule");
            c.ForceOn = Tree.Bool(fo, "enabled");
            c.FX = PCurve.Read(Tree.Get(fo, "x")); c.FY = PCurve.Read(Tree.Get(fo, "y")); c.FZ = PCurve.Read(Tree.Get(fo, "z"));
            c.ForceWorld = Tree.Bool(fo, "inWorldSpace");

            var uv = Tree.Get(t, "UVModule");
            c.UvOn = Tree.Bool(uv, "enabled");
            c.UvMode = (int)Tree.Int(uv, "mode");
            c.TilesX = Math.Max(1, (int)Tree.Int(uv, "tilesX", 1));
            c.TilesY = Math.Max(1, (int)Tree.Int(uv, "tilesY", 1));
            c.AnimType = (int)Tree.Int(uv, "animationType");
            c.RowMode = (int)Tree.Int(uv, "rowMode");
            c.RowIndex = (int)Tree.Int(uv, "rowIndex");
            c.Cycles = Tree.Float(uv, "cycles", 1f);
            c.FrameOverTime = PCurve.Read(Tree.Get(uv, "frameOverTime"));
            c.StartFrame = PCurve.Read(Tree.Get(uv, "startFrame"));
            if (c.UvOn && c.UvMode == 1)
            {
                var list = new List<Sprite>();
                foreach (var e in Tree.List(uv, "sprites"))
                    if (Tree.Get(e, "sprite") is PPtr p && AssetDb.Resolve(co.File, p) is Sprite s) list.Add(s);
                c.Sprites = list.ToArray();
                if (c.Sprites.Length == 0) c.UvOn = false;
            }
            return c;
        }

        /// <summary>The frames the texture sheet cycles through.</summary>
        public int Frames => UvMode == 1 ? Sprites.Length : AnimType == 1 ? TilesX : TilesX * TilesY;
    }

    public struct PParticle
    {
        public Vector3 Pos, Vel, Rot3;
        public float Age, Life, Size, SizeY, SizeZ, Rot, Rnd, Rnd2;
        public Color Color;
        public int Row;
    }

    /// <summary>
    /// ParticleSystem: plays, emits (rate over time, bursts) from its shape, moves its particles (start speed, gravity,
    /// velocity and force over lifetime) and ages them; its ParticleSystemRenderer draws them (Scene3D.GatherParticles).
    /// CloverPit's slot screen throws coin and star tokens from each scoring symbol (SlotMachineScript's "Effect Small
    /// Coin" / "Effect Slot Stars" / "Effect Coins" prefabs): missing until rp10. A system parses its modules when it
    /// first plays (the room holds 1,471, most never played).
    /// </summary>
    public sealed class NParticleSystem : NComponent
    {
        PConfig cfg;
        ChobObject src;
        /// <summary>
        /// Its settings, read the first time a system plays (a PConfig is never written after): shared by every system made
        /// from the same serialized object (a prefab's copies). Each copy read them again: a run's start made 206 charms,
        /// 1,422 particle systems playing on awake, 27 MB of serialized systems read and parsed on the console (rp13).
        /// </summary>
        public PConfig Config => cfg ??= PConfig.Shared(src ?? Data);
        public bool Playing, Emitting, Paused;
        public float Time;
        float delay, rateAcc;
        int[] burstsDone = Array.Empty<int>();
        public PParticle[] P = new PParticle[4];
        public int Count;
        uint seed;
        static uint seeds = 0x9E3779B9u;
        internal NParticleSystemRenderer rendererCache;
        internal bool Listed;
        /// <summary>Its particles' positions' box (simulation space), from the last update; the last frame a view drew it.</summary>
        public Vector3 Lo, Hi;
        public int SeenFrame = int.MinValue / 2;

        public override void Load(ChobObject co, SceneBuild b) { src = co; }

        public override void CopyFrom(NComponent s, Dictionary<NObject, NObject> map)
        {
            var o = (NParticleSystem)s;
            cfg = o.cfg; src = o.src ?? o.Data;
        }

        bool PlayOnAwake()
        {
            if (cfg != null) return cfg.PlayOnAwake;
            var co = src ?? Data;
            if (co == null) return false;
            return co.Head("playOnAwake") switch { bool b => b, long l => l != 0, _ => Config.PlayOnAwake };
        }

        public override void Activated(bool on)
        {
            if (on) { if (PlayOnAwake()) Restart(); }
            else { Count = 0; Playing = Emitting = Paused = false; }
        }

        public override void Removed() { Count = 0; Playing = Emitting = false; }

        public NParticleSystemRenderer Renderer
        {
            get
            {
                if (rendererCache != null && !rendererCache.Destroyed && ReferenceEquals(rendererCache.GameObject, GameObject)) return rendererCache;
                rendererCache = null;
                if (GameObject != null) foreach (var c in GameObject.Components) if (c is NParticleSystemRenderer r) { rendererCache = r; break; }
                return rendererCache;
            }
        }

        // The start's settings (its delay, its bursts) taken from Config at its first step or emission, not as it starts
        // playing: the charms' effects, playing on awake as each charm is made and switched off by the game before a frame
        // passes, never read their settings (rp13).
        bool startPending;
        void EnsureStarted()
        {
            if (!startPending) return;
            startPending = false;
            var c = Config;
            if (burstsDone.Length != c.Bursts.Length) burstsDone = new int[c.Bursts.Length]; else Array.Clear(burstsDone);
            delay = c.StartDelay.Eval(0f, Rand());
        }

        void Restart()
        {
            Count = 0; Time = 0f; rateAcc = 0f;
            seed = seeds += 0x6D2B79F5u;
            if (seed == 0) seed = 1;
            startPending = true;
            Playing = Emitting = true; Paused = false;
            Particles.List(this);
            if (Particles.Trace)
                Log.Line($"PARTICLES f{Clock.FrameCount} play {GameObject?.Transform.Parent?.GameObject.Name}/{GameObject?.Name} at {GameObject?.Transform.Position} layer {GameObject?.Layer} live {Particles.Live.Count}");
        }

        public void Play()
        {
            if (Paused) { Paused = false; return; }
            if (Playing && Emitting) return;
            if (Playing) { Emitting = true; return; }   // stopped emitting, particles still alive: emits again
            Restart();
        }

        public void Stop(bool clear)
        {
            Emitting = false;
            if (clear) { Count = 0; Playing = false; }
            Paused = false;
        }

        public bool Alive => Count > 0 || (Playing && Emitting);

        public float Rand()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xFFFFFF) / 16777216f;
        }

        /// <summary>The matrix local-space particles are drawn through (the scaling mode: hierarchy, the transform's own
        /// scale, or none).</summary>
        public Matrix4x4 SimMatrix()
        {
            var tr = GameObject.Transform;
            var c = Config;
            if (c.Scaling == 0) return tr.LocalToWorld;
            return Matrix4x4.TRS(tr.Position, tr.Rotation, c.Scaling == 1 ? tr.LocalScale : Vector3.one);
        }

        public void Step(float dt)
        {
            EnsureStarted();
            var c = Config;
            dt *= c.SimSpeed;
            if (dt <= 0f) return;
            if (delay > 0f)
            {
                delay -= dt;
                if (delay > 0f) { Age(c, dt); return; }
            }
            if (Emitting && c.Emission)
            {
                float t0 = Time, t1 = Time + dt;
                float nt = Math.Clamp(t0 / c.Duration, 0f, 1f);
                rateAcc += Math.Max(0f, c.Rate.Eval(nt, Rand())) * dt;
                int n = (int)rateAcc;
                rateAcc -= n;
                if (n > 0) Emit(n, nt);
                for (int i = 0; i < c.Bursts.Length; i++)
                {
                    ref var b = ref c.Bursts[i];
                    while ((b.Cycles <= 0 || burstsDone[i] < b.Cycles) && b.Time + burstsDone[i] * b.Interval <= t1 && burstsDone[i] < 10000)
                    {
                        burstsDone[i]++;
                        if (b.Probability < 1f && Rand() >= b.Probability) continue;
                        Emit(Math.Max(0, (int)Math.Round(b.Count.Eval(nt, Rand()))), nt);
                    }
                }
            }
            if (Emitting)
            {
                Time += dt;
                if (Time >= c.Duration)
                {
                    if (c.Looping) { Time -= c.Duration; Array.Clear(burstsDone); }
                    else { Time = c.Duration; Emitting = false; }
                }
            }
            Age(c, dt);
            if (!Emitting && Count == 0) Playing = false;
        }

        void Age(PConfig c, float dt)
        {
            if (Count == 0) return;
            var tr = GameObject.Transform;
            Vector3 g = Physics3D.Gravity;
            if (c.Space == 0) g = Quaternion.Inverse(tr.Rotation) * g;
            float gm = c.Gravity.Eval(Math.Clamp(Time / c.Duration, 0f, 1f), 0.5f);
            Quaternion toLocal = c.Space == 0 ? Quaternion.Inverse(tr.Rotation) : Quaternion.identity, toWorld = c.Space == 0 ? Quaternion.identity : tr.Rotation;
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref P[i];
                p.Age += dt;
                if (p.Age >= p.Life) { P[i] = P[Count - 1]; Count--; i--; continue; }
                float f = p.Age / p.Life;
                p.Vel += g * (gm * dt);
                if (c.ForceOn)
                {
                    var fv = new Vector3(c.FX.Eval(f, p.Rnd2), c.FY.Eval(f, p.Rnd2), c.FZ.Eval(f, p.Rnd2));
                    p.Vel += (c.ForceWorld ? toLocal * fv : toWorld * fv) * dt;
                }
                var vel = p.Vel;
                if (c.VelOn)
                {
                    var vv = new Vector3(c.VelX.Eval(f, p.Rnd2), c.VelY.Eval(f, p.Rnd2), c.VelZ.Eval(f, p.Rnd2));
                    vel += c.VelWorld ? toLocal * vv : toWorld * vv;
                    vel *= c.SpeedModifier.Eval(f, p.Rnd2);
                }
                p.Pos += vel * dt;
                if (c.RotOn) p.Rot += c.RotCurve.Eval(f, p.Rnd) * dt;
                if (p.Pos.x < lo.x) lo.x = p.Pos.x; if (p.Pos.x > hi.x) hi.x = p.Pos.x;
                if (p.Pos.y < lo.y) lo.y = p.Pos.y; if (p.Pos.y > hi.y) hi.y = p.Pos.y;
                if (p.Pos.z < lo.z) lo.z = p.Pos.z; if (p.Pos.z > hi.z) hi.z = p.Pos.z;
            }
            Lo = lo; Hi = hi;
        }

        /// <summary>
        /// Unity's culling modes: a looping system (Automatic) or one set to pause is not simulated while no view drew it
        /// last frame (its box out of every view). The room's clouds, dust and charm shines (2,200 particles, most never on
        /// screen) cost the console's frame nothing then.
        /// </summary>
        public bool PausedOffScreen
        {
            get
            {
                var c = Config;
                if (Count == 0 || c.Culling == 3 || (c.Culling == 0 && !c.Looping)) return false;
                return SeenFrame < Clock.FrameCount - 1;
            }
        }

        public void Emit(int n, float nt)
        {
            EnsureStarted();
            var c = Config;
            if (GameObject == null) return;
            var tr = GameObject.Transform;
            Matrix4x4 m = c.Space == 1 ? SimMatrix() : default;
            Quaternion rot = tr.Rotation;
            Playing = true;
            Particles.List(this);
            for (int k = 0; k < n && Count < c.MaxParticles; k++)
            {
                var p = new PParticle();
                p.Life = c.Lifetime.Eval(nt, Rand());
                if (p.Life <= 0f) continue;
                ShapeSample(c, out var pos, out var dir);
                float speed = c.Speed.Eval(nt, Rand());
                p.Pos = pos; p.Vel = dir * speed;
                if (c.Space == 1) { p.Pos = m.MultiplyPoint3x4(pos); p.Vel = rot * p.Vel; }
                p.Size = c.Size.Eval(nt, Rand());
                if (c.Size3D) { p.SizeY = c.SizeY.Eval(nt, Rand()); p.SizeZ = c.SizeZ.Eval(nt, Rand()); }
                else p.SizeY = p.SizeZ = p.Size;
                p.Rot = c.Rot.Eval(nt, Rand());
                if (c.Rotation3D) p.Rot3 = new Vector3(c.RotX.Eval(nt, Rand()), c.RotY.Eval(nt, Rand()), 0f);
                p.Color = c.StartColor.Eval(nt, Rand());
                p.Rnd = Rand(); p.Rnd2 = Rand();
                if (c.UvOn && c.UvMode == 0 && c.AnimType == 1) p.Row = c.RowMode == 0 ? c.RowIndex : (int)(Rand() * c.TilesY);
                if (Count == P.Length) Array.Resize(ref P, P.Length * 2);
                if (Count == 0) { Lo = Hi = p.Pos; }
                else { Lo = Vector3.Min(Lo, p.Pos); Hi = Vector3.Max(Hi, p.Pos); }
                P[Count++] = p;
            }
        }

        Vector3 RandomUnit()
        {
            float z = Rand() * 2f - 1f, a = Rand() * 6.2831853f, r = (float)Math.Sqrt(Math.Max(0f, 1f - z * z));
            return new Vector3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), z);
        }

        void ShapeSample(PConfig c, out Vector3 pos, out Vector3 dir)
        {
            pos = Vector3.zero; dir = Vector3.forward;
            if (!c.Shape) return;
            float thick = Math.Clamp(c.RadiusThickness, 0f, 1f);
            switch (c.ShapeType)
            {
                case 0: case 1: case 2: case 3:   // sphere, hemisphere (and their shells)
                    {
                        dir = RandomUnit();
                        if (c.ShapeType >= 2) dir.z = Math.Abs(dir.z);
                        float r = c.ShapeType == 1 || c.ShapeType == 3 ? 1f : 1f - thick + thick * (float)Math.Cbrt(Rand());
                        pos = dir * (c.Radius * r);
                        break;
                    }
                case 4: case 7: case 8: case 9:   // cone: from its base disc, tilted out toward its angle at the edge
                    {
                        float a = Rand() * c.Arc * (float)(Math.PI / 180.0);
                        float r = c.ShapeType == 7 || c.ShapeType == 9 ? 1f : 1f - thick + thick * (float)Math.Sqrt(Rand());
                        var xy = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        float tan = (float)Math.Tan(Math.Clamp(c.Angle, 0f, 89.9f) * (Math.PI / 180.0));
                        pos = new Vector3(xy.x * c.Radius * r, xy.y * c.Radius * r, 0f);
                        dir = new Vector3(xy.x * r * tan, xy.y * r * tan, 1f).normalized;
                        if (c.ShapeType >= 8) pos += dir / Math.Max(1e-4f, dir.z) * (c.Length * Rand());
                        break;
                    }
                case 5: case 15: case 16:   // box
                    pos = new Vector3(Rand() - 0.5f, Rand() - 0.5f, Rand() - 0.5f);
                    break;
                case 10: case 11: case 17:   // circle, its edge, a donut's ring
                    {
                        float a = Rand() * c.Arc * (float)(Math.PI / 180.0);
                        float r = c.ShapeType == 10 ? 1f - thick + thick * (float)Math.Sqrt(Rand()) : 1f;
                        dir = new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f);
                        pos = dir * (c.Radius * r);
                        break;
                    }
                case 12:   // an edge along x
                    pos = new Vector3((Rand() * 2f - 1f) * c.Radius, 0f, 0f);
                    dir = Vector3.up;
                    break;
                case 18:   // a rectangle in xy
                    pos = new Vector3(Rand() - 0.5f, Rand() - 0.5f, 0f);
                    break;
            }
            if (c.SphericalDir > 0f && pos.sqrMagnitude > 1e-12f) dir = Vector3.Lerp(dir, pos.normalized, c.SphericalDir).normalized;
            if (c.RandomDir > 0f) dir = Vector3.Lerp(dir, RandomUnit(), c.RandomDir).normalized;
            pos = c.ShapeRot * Vector3.Scale(pos, c.ShapeScale) + c.ShapePos;
            dir = c.ShapeRot * dir;
        }
    }

    /// <summary>ParticleSystemRenderer: billboards (render mode 0; stretched, horizontal and vertical drawn as billboards
    /// too) or a mesh per particle (4), its first material, its size limits on screen.</summary>
    public sealed class NParticleSystemRenderer : NRendererBase
    {
        public int RenderMode;
        public Mesh Mesh;
        public float MinSize, MaxSize = 0.5f;
        public int Alignment;

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            RenderMode = (int)Tree.Int(t, "m_RenderMode");
            if (Tree.Get(t, "m_Mesh") is PPtr p && !p.IsNull) Mesh = b.Resolve(p) as Mesh;
            MinSize = Tree.Float(t, "m_MinParticleSize");
            MaxSize = Tree.Float(t, "m_MaxParticleSize", 0.5f);
            Alignment = (int)Tree.Int(t, "m_RenderAlignment");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            base.CopyFrom(src, map);
            var s = (NParticleSystemRenderer)src;
            RenderMode = s.RenderMode; Mesh = s.Mesh; MinSize = s.MinSize; MaxSize = s.MaxSize; Alignment = s.Alignment;
        }
    }

    /// <summary>The playing particle systems, stepped once a frame after LateUpdate (Unity's PreLateUpdate particle update).</summary>
    public static class Particles
    {
        public static readonly List<NParticleSystem> Live = new List<NParticleSystem>();
        /// <summary>U360_TRACE_PARTICLES=1: a PARTICLES line as each system starts playing.</summary>
        public static readonly bool Trace = Environment.GetEnvironmentVariable("U360_TRACE_PARTICLES") == "1";

        internal static void List(NParticleSystem ps)
        {
            if (ps.Listed) return;
            ps.Listed = true;
            Live.Add(ps);
        }

        public static void Step()
        {
            if (Trace && Clock.FrameCount % 300 == 0)
            {
                int parts = 0, drawn = 0, paused = 0;
                var names = new Dictionary<string, int>();
                foreach (var ps in Live)
                {
                    parts += ps.Count;
                    if (ps.PausedOffScreen) paused++;
                    if (ps.Count > 0) { drawn++; string k = ps.GameObject?.Name ?? "?"; names[k] = names.TryGetValue(k, out int c) ? c + 1 : 1; }
                }
                var sb = new System.Text.StringBuilder();
                foreach (var kv in names) sb.Append(' ').Append(kv.Key).Append('x').Append(kv.Value);
                Log.Line($"PARTICLES f{Clock.FrameCount} live {Live.Count}, {drawn} with particles, {paused} paused off screen, {parts} particles:{sb}");
            }
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                var ps = Live[i];
                if (ps.Destroyed || ps.GameObject == null || !ps.GameObject.ActiveInHierarchy || ps.GameObject.IsAsset || (!ps.Playing && ps.Count == 0))
                {
                    ps.Listed = false;
                    Live[i] = Live[Live.Count - 1];
                    Live.RemoveAt(Live.Count - 1);
                    continue;
                }
                if (ps.Paused || ps.PausedOffScreen) continue;
                ps.Step(ps.Config.Unscaled ? Clock.UnscaledDeltaTime : Clock.DeltaTime);
            }
        }

        static NParticleSystem Ps(IntPtr self) => Objects.At(self) as NParticleSystem;

        /// <summary>The system and, withChildren, the ones on objects below it.</summary>
        internal static void Each(IntPtr self, bool withChildren, Action<NParticleSystem> act)
        {
            var ps = Ps(self);
            if (ps == null) return;
            act(ps);
            if (withChildren && ps.GameObject != null) Below(ps.GameObject.Transform, act);
        }

        static void Below(NTransform t, Action<NParticleSystem> act)
        {
            foreach (var ch in t.Children)
            {
                if (ch.GameObject == null) continue;
                foreach (var c in ch.GameObject.Components) if (c is NParticleSystem p) act(p);
                Below(ch, act);
            }
        }

        // Without a closure and its delegate per call (each charm's EffectScript asks every frame: 6 MB a jackpot run's
        // half minute, rp17), and done at the first system alive (Alive only reads).
        internal static bool AnyAlive(IntPtr self, bool withChildren)
        {
            var ps = Ps(self);
            if (ps == null) return false;
            if (ps.Alive) return true;
            return withChildren && ps.GameObject != null && AliveBelow(ps.GameObject.Transform);
        }

        static bool AliveBelow(NTransform t)
        {
            var children = t.Children;
            for (int i = 0; i < children.Count; i++)
            {
                var ch = children[i];
                if (ch.GameObject == null) continue;
                var comps = ch.GameObject.Components;
                for (int k = 0; k < comps.Count; k++) if (comps[k] is NParticleSystem p && p.Alive) return true;
                if (AliveBelow(ch)) return true;
            }
            return false;
        }
    }

    public static unsafe partial class Icalls
    {
        static NParticleSystem Ps7(IntPtr self) => Objects.At(self) as NParticleSystem;

        public static void UnityEngine_ParticleSystem__Play_Injected(IntPtr self, bool withChildren) =>
            Particles.Each(self, withChildren, p => { if (p.GameObject != null && p.GameObject.ActiveInHierarchy) p.Play(); });
        public static void UnityEngine_ParticleSystem__Stop_Injected(IntPtr self, bool withChildren, ParticleSystemStopBehavior stopBehavior) =>
            Particles.Each(self, withChildren, p => p.Stop(stopBehavior == ParticleSystemStopBehavior.StopEmittingAndClear));
        public static void UnityEngine_ParticleSystem__Pause_Injected(IntPtr self, bool withChildren) =>
            Particles.Each(self, withChildren, p => { if (p.Playing) p.Paused = true; });
        public static void UnityEngine_ParticleSystem__Clear_Injected(IntPtr self, bool withChildren) =>
            Particles.Each(self, withChildren, p => p.Count = 0);
        public static bool UnityEngine_ParticleSystem__IsAlive_Injected(IntPtr self, bool withChildren) => Particles.AnyAlive(self, withChildren);
        public static void UnityEngine_ParticleSystem__Emit_Internal_Injected(IntPtr self, int count)
        {
            var p = Ps7(self);
            if (p != null && p.GameObject != null) p.Emit(count, 0f);
        }
        public static bool UnityEngine_ParticleSystem__get_isPlaying_Injected(IntPtr self) { var p = Ps7(self); return p != null && p.Playing && !p.Paused; }
        public static bool UnityEngine_ParticleSystem__get_isEmitting_Injected(IntPtr self) { var p = Ps7(self); return p != null && p.Emitting; }
        public static bool UnityEngine_ParticleSystem__get_isStopped_Injected(IntPtr self) { var p = Ps7(self); return p == null || (!p.Playing && !p.Paused); }
        public static bool UnityEngine_ParticleSystem__get_isPaused_Injected(IntPtr self) { var p = Ps7(self); return p != null && p.Paused; }
        public static int UnityEngine_ParticleSystem__get_particleCount_Injected(IntPtr self) => Ps7(self)?.Count ?? 0;
        public static float UnityEngine_ParticleSystem__get_time_Injected(IntPtr self) => Ps7(self)?.Time ?? 0f;
        public static bool UnityEngine_ParticleSystem_MainModule__get_loop(ref ParticleSystem.MainModule self) =>
            Objects.Of(self.m_ParticleSystem) is NParticleSystem p && p.Config.Looping;
        public static int UnityEngine_ParticleSystemRenderer__GetMeshes_Injected(IntPtr self, Mesh[] meshes)
        {
            var r = Objects.At(self) as NParticleSystemRenderer;
            if (r?.Mesh == null || meshes == null || meshes.Length == 0) return r?.Mesh != null ? 1 : 0;
            meshes[0] = r.Mesh;
            return 1;
        }
    }

    public static partial class Scene3D
    {
        // A system's billboards for one view slot: arrays kept at a capacity (unused quads degenerate), filled each frame.
        sealed class Quads
        {
            public Vector3[] V = Array.Empty<Vector3>();
            public Vector2[] U = Array.Empty<Vector2>();
            public Color32[] C = Array.Empty<Color32>();
            public int[] T = Array.Empty<int>();
            public int Used;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NParticleSystemRenderer, Quads[]> quads =
            new System.Runtime.CompilerServices.ConditionalWeakTable<NParticleSystemRenderer, Quads[]>();

        static void GatherParticles(View v, NParticleSystemRenderer r)
        {
            NParticleSystem ps = null;
            foreach (var c in r.GameObject.Components) if (c is NParticleSystem p) { ps = p; break; }
            if (ps == null || ps.Count == 0) return;
            var cfg = ps.Config;
            var mat = r.Materials.Length > 0 ? r.Materials[0] : null;
            if (mat == null) return;
            var m = cfg.Space == 1 ? Matrix4x4.identity : ps.SimMatrix();
            // particle sizes scale with the transform as the scaling mode says (PowerupTriggerAnimController grows its
            // particles' objects from 0)
            var str = ps.GameObject.Transform;
            float scale = cfg.Scaling == 2 ? 1f : cfg.Scaling == 1 ? Math.Abs(str.LocalScale.x) : ((Vector3)str.LocalToWorld.GetColumn(0)).magnitude;
            if (scale <= 1e-6f) return;
            // the whole system culled by its particles' box (grown by their largest size), before any particle is looked at
            // (in simulation space: a local system's matrix carries the scale already; a mesh particle is its mesh times its size)
            float meshK = r.RenderMode == 4 && r.Mesh != null ? (MeshData.Of(r.Mesh)?.Bounds.extents.magnitude ?? 0.5f) * 2f : 1f;
            float margin = cfg.SizeBound * meshK * (cfg.Space == 1 ? scale : 1f);
            var box = new Bounds((ps.Lo + ps.Hi) * 0.5f, ps.Hi - ps.Lo + Vector3.one * (margin * 1.5f));
            if (Culled(v.VP, m, box)) { CulledDraws++; return; }
            ps.SeenFrame = Clock.FrameCount;
            r.VisibleFrame = Clock.FrameCount;
            if (r.RenderMode == 4) { GatherParticleMeshes(v, r, ps, m, scale); return; }
            var center = m.MultiplyPoint3x4(box.center);

            var list = quads.GetValue(r, _ => new Quads[8]);
            var q = list[views.Count & 7] ??= new Quads();
            int n = ps.Count;
            if (q.V.Length < n * 4)
            {
                int cap = 4;
                while (cap < n) cap *= 2;
                q.V = new Vector3[cap * 4]; q.U = new Vector2[cap * 4]; q.C = new Color32[cap * 4]; q.T = new int[cap * 6];
                q.Used = cap;   // all of the new triangles to be written
            }
            // the camera's plane (View alignment; Local/World/Facing drawn so too)
            var vm = v.ViewM;
            var right = new Vector3(vm.m00, vm.m01, vm.m02);
            var up = new Vector3(vm.m10, vm.m11, vm.m12);
            bool ortho = v.Camera != null && v.Camera.Ortho;
            float p11 = Math.Abs(v.Proj.m11) > 1e-6f ? Math.Abs(v.Proj.m11) : 1f;
            Texture tex = null;
            int frames = cfg.UvOn ? Math.Max(1, cfg.Frames) : 1;
            for (int i = 0; i < n; i++)
            {
                ref var p = ref ps.P[i];
                float f = p.Age / p.Life;
                var c = cfg.Space == 1 ? p.Pos : m.MultiplyPoint3x4(p.Pos);
                float size = p.Size * scale * (cfg.SizeOn ? cfg.SizeCurve.Eval(f, p.Rnd) : 1f);
                // the size limits: fractions of the view's height at the particle
                float viewH = ortho ? 2f / p11 : 2f * Math.Max(1e-4f, -vm.MultiplyPoint3x4(c).z) / p11;
                if (r.MaxSize > 0f && size > r.MaxSize * viewH) size = r.MaxSize * viewH;
                if (size < r.MinSize * viewH) size = r.MinSize * viewH;
                float h = size * 0.5f, cs = (float)Math.Cos(-p.Rot), sn = (float)Math.Sin(-p.Rot);
                Vector3 ax = (right * cs + up * sn) * h, ay = (up * cs - right * sn) * h;
                int b = i * 4;
                q.V[b] = c - ax - ay; q.V[b + 1] = c + ax - ay; q.V[b + 2] = c - ax + ay; q.V[b + 3] = c + ax + ay;
                Vector4 uvb = new Vector4(0f, 0f, 1f, 1f);
                if (cfg.UvOn)
                {
                    float fr = cfg.FrameOverTime.Eval(Frac(f * cfg.Cycles), p.Rnd) * frames + cfg.StartFrame.Eval(0f, p.Rnd);
                    int k = Math.Clamp((int)fr, 0, frames - 1);
                    if (cfg.UvMode == 1)
                    {
                        var sp = cfg.Sprites[k];
                        uvb = Sprites.UvBox(sp);
                        tex ??= Sprites.BoundTexture(sp);
                    }
                    else
                    {
                        int col, row;
                        if (cfg.AnimType == 1) { col = k; row = p.Row; } else { col = k % cfg.TilesX; row = k / cfg.TilesX; }
                        float tw = 1f / cfg.TilesX, th = 1f / cfg.TilesY;
                        uvb = new Vector4(col * tw, 1f - (row + 1) * th, (col + 1) * tw, 1f - row * th);
                    }
                }
                q.U[b] = new Vector2(uvb.x, uvb.y); q.U[b + 1] = new Vector2(uvb.z, uvb.y); q.U[b + 2] = new Vector2(uvb.x, uvb.w); q.U[b + 3] = new Vector2(uvb.z, uvb.w);
                var col32 = (Color32)(cfg.ColorOn ? p.Color * cfg.ColorOver.Eval(f, p.Rnd) : p.Color);
                q.C[b] = q.C[b + 1] = q.C[b + 2] = q.C[b + 3] = col32;
                int t = i * 6;
                q.T[t] = b; q.T[t + 1] = b + 2; q.T[t + 2] = b + 1; q.T[t + 3] = b + 1; q.T[t + 4] = b + 2; q.T[t + 5] = b + 3;
            }
            // the quads no particle uses now: degenerate
            for (int i = n; i < q.Used && i * 6 < q.T.Length; i++)
            {
                int t = i * 6;
                q.T[t] = q.T[t + 1] = q.T[t + 2] = q.T[t + 3] = q.T[t + 4] = q.T[t + 5] = 0;
            }
            q.Used = n;
            var ms = r.StateOf(0, mat);
            var d = NewDraw();
            d.Kind = 5; d.World = Matrix4x4.identity; d.Material = mat; d.Mat = ms;
            d.Texture = tex ?? (ms != null && ms.Textures.TryGetValue(mainTexId, out var tx) ? tx : null);
            d.Color = ms != null && ms.Vectors.TryGetValue(colorId, out var tint) ? (Color)tint : Color.white;
            d.Vertices = q.V; d.Uv = q.U; d.Colors = q.C; d.Triangles = q.T;
            d.Queue = QueueOf(ms, mat); d.Renderer = (Renderer)r.Managed; d.Name = r.Name;
            d.Centered = true; d.Center = center;
            Add(v, d);
        }

        static float Frac(float x) => x - (float)Math.Floor(x);

        /// <summary>Render mode Mesh: the renderer's mesh per particle (its 3D rotation, turned with the camera for View
        /// alignment), each material on its submesh.</summary>
        static void GatherParticleMeshes(View v, NParticleSystemRenderer r, NParticleSystem ps, Matrix4x4 m, float scale)
        {
            var md = r.Mesh != null ? MeshData.Of(r.Mesh) : null;
            if (md == null || md.Vertices.Length == 0) return;
            var cfg = ps.Config;
            var camRot = r.Alignment == 0 && v.Camera?.GameObject != null ? v.Camera.GameObject.Transform.Rotation : Quaternion.identity;
            for (int i = 0; i < ps.Count; i++)
            {
                ref var p = ref ps.P[i];
                float f = p.Age / p.Life;
                float k = scale * (cfg.SizeOn ? cfg.SizeCurve.Eval(f, p.Rnd) : 1f);
                var pos = cfg.Space == 1 ? p.Pos : m.MultiplyPoint3x4(p.Pos);
                var rot = camRot * Quaternion.Euler(p.Rot3.x * Mathf.Rad2Deg, p.Rot3.y * Mathf.Rad2Deg, p.Rot * Mathf.Rad2Deg);
                if (cfg.Space != 1) rot = ps.GameObject.Transform.Rotation * rot;
                var world = Matrix4x4.TRS(pos, rot, new Vector3(p.Size * k, p.SizeY * k, p.SizeZ * k));
                var tint = cfg.ColorOn ? p.Color * cfg.ColorOver.Eval(f, p.Rnd) : p.Color;
                int subs = md.SubMeshes.Count;
                for (int s = 0; s < r.Materials.Length; s++)
                {
                    int sub = Math.Min(s, subs - 1);
                    var mat = r.Materials[s];
                    if (sub < 0 || mat == null || md.Topologies[sub] != MeshTopology.Triangles || md.SubMeshes[sub].Length == 0) continue;
                    var ms = r.StateOf(s, mat);
                    var d = NewDraw();
                    d.Mesh = md; d.SubMesh = sub; d.World = world; d.Material = mat; d.Mat = ms; d.Kind = 0; d.Renderer = (Renderer)r.Managed;
                    d.Texture = ms != null && ms.Textures.TryGetValue(mainTexId, out var tx) ? tx : null;
                    d.Color = (ms != null && ms.Vectors.TryGetValue(colorId, out var col) ? (Color)col : Color.white) * tint;
                    d.Queue = QueueOf(ms, mat); d.Name = r.Name;
                    d.Centered = true; d.Center = world.MultiplyPoint3x4(md.Bounds.center);
                    Add(v, d);
                }
            }
        }
    }
}
