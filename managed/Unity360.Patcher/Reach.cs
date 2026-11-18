// reach --in <dir> --out <json> [--roots A,B]
//   Which engine methods (InternalCall / P/Invoke) the game can reach: a call
//   graph walk from every method of the root assemblies through the managed IL
//   of all the others (Unity's modules, UI, TextMesh Pro, Rewired, ...).
//   Virtual and interface calls reach every override in the loaded set; a
//   reached MonoBehaviour or ScriptableObject class reaches its Unity messages
//   and static constructor. Also counts the base class library members the
//   reached code uses, by type. Over-approximate by design: a survey, not a
//   proof.
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Unity360.Patcher;

internal static class Reach
{
    static readonly HashSet<string> Messages = new(StringComparer.Ordinal)
    {
        "Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnEnable", "OnDisable", "OnDestroy", "OnValidate", "Reset",
        "OnApplicationQuit", "OnApplicationFocus", "OnApplicationPause", "OnBecameVisible", "OnBecameInvisible",
        "OnWillRenderObject", "OnPreRender", "OnPostRender", "OnPreCull", "OnRenderImage", "OnRenderObject", "OnGUI",
        "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit",
        "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D", "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D",
        "OnMouseDown", "OnMouseUp", "OnMouseEnter", "OnMouseExit", "OnMouseOver", "OnMouseDrag", "OnMouseUpAsButton",
        "OnTransformParentChanged", "OnTransformChildrenChanged", "OnRectTransformDimensionsChange", "OnCanvasGroupChanged",
        "OnDidApplyAnimationProperties", "OnBeforeTransformParentChanged", "OnCanvasHierarchyChanged", "OnAnimatorMove", "OnAnimatorIK",
        "OnParticleSystemStopped", "OnParticleCollision", "OnParticleTrigger", "OnAudioFilterRead", "OnControllerColliderHit",
        "OnJointBreak",
    };

    static string Key(MethodReference m)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(m.Name).Append('(');
        foreach (var p in m.Parameters) sb.Append(p.ParameterType.FullName).Append(',');
        return sb.Append(')').ToString();
    }

    static TypeDefinition? Res(TypeReference t) { try { return t.Resolve(); } catch { return null; } }
    static MethodDefinition? ResM(MethodReference m) { try { return m.Resolve(); } catch { return null; } }

    public static int Run(string dir, string outFile, string roots, string? typesFile)
    {
        var asms = new List<AssemblyDefinition>();
        foreach (var f in Program.Dlls(dir)) asms.Add(AssemblyDefinition.ReadAssembly(f, Program.ReadParams(dir)));
        var loaded = new HashSet<string>(asms.Select(a => a.Name.Name), StringComparer.Ordinal);
        var rootSet = new HashSet<string>(roots.Split(','), StringComparer.Ordinal);

        // overrides: base or interface method -> implementing methods
        var overrides = new Dictionary<MethodDefinition, List<MethodDefinition>>();
        void AddOv(MethodDefinition b, MethodDefinition m)
        {
            if (!overrides.TryGetValue(b, out var l)) overrides[b] = l = new List<MethodDefinition>();
            l.Add(m);
        }
        foreach (var a in asms)
            foreach (var t in Program.AllTypes(a.MainModule))
            {
                foreach (var m in t.Methods)
                {
                    if (!m.IsVirtual) continue;
                    foreach (var ov in m.Overrides) { var b = ResM(ov); if (b != null) AddOv(b, m); }
                    if (m.IsNewSlot) continue;
                    var k = Key(m);
                    for (var bt = t.BaseType == null ? null : Res(t.BaseType); bt != null; bt = bt.BaseType == null ? null : Res(bt.BaseType))
                    {
                        var b = bt.Methods.FirstOrDefault(x => x.IsVirtual && x.Name == m.Name && Key(x) == k);
                        if (b != null) { AddOv(b, m); break; }
                    }
                }
                // implicit interface implementations, by name (approximate)
                for (var ct = t; ct != null; ct = ct.BaseType == null ? null : Res(ct.BaseType))
                    foreach (var ii in ct.Interfaces)
                    {
                        var it = Res(ii.InterfaceType);
                        if (it == null) continue;
                        foreach (var im in it.Methods)
                        {
                            var impl = t.Methods.FirstOrDefault(x => x.Name == im.Name && x.Parameters.Count == im.Parameters.Count && !x.IsStatic);
                            if (impl != null) AddOv(im, impl);
                        }
                    }
            }

        var seen = new HashSet<MethodDefinition>();
        var seenTypes = new HashSet<TypeDefinition>();
        var work = new Stack<MethodDefinition>();
        var via = new Dictionary<MethodDefinition, string>();
        var bcl = new Dictionary<string, int>(StringComparer.Ordinal);

        bool IsA(TypeDefinition t, string full)
        {
            for (var c = t; c != null; c = c.BaseType == null ? null : Res(c.BaseType))
                if (c.FullName == full) return true;
            return false;
        }
        void Push(MethodDefinition m, string from)
        {
            if (!seen.Add(m)) return;
            via[m] = from;
            work.Push(m);
            TouchType(m.DeclaringType, from);
        }
        void TouchType(TypeDefinition t, string from)
        {
            if (!seenTypes.Add(t)) return;
            bool behaviour = IsA(t, "UnityEngine.MonoBehaviour") || IsA(t, "UnityEngine.ScriptableObject") || IsA(t, "UnityEngine.StateMachineBehaviour");
            foreach (var m in t.Methods)
            {
                if (m.IsConstructor && m.IsStatic) Push(m, from);
                else if (behaviour && !m.IsStatic && Messages.Contains(m.Name)) Push(m, from);
            }
            if (t.BaseType != null && Res(t.BaseType) is TypeDefinition bt && loaded.Contains(bt.Module.Assembly.Name.Name)) TouchType(bt, from);
        }
        foreach (var a in asms.Where(a => rootSet.Contains(a.Name.Name)))
            foreach (var t in Program.AllTypes(a.MainModule))
                foreach (var m in t.Methods) Push(m, a.Name.Name);
        // What the native player calls: [RequiredByNativeCode] methods (and their types' messages)
        foreach (var a in asms)
            foreach (var t in Program.AllTypes(a.MainModule))
                foreach (var m in t.Methods)
                    if (m.CustomAttributes.Any(c => c.AttributeType.Name == "RequiredByNativeCodeAttribute")
                        || t.CustomAttributes.Any(c => c.AttributeType.Name == "RequiredByNativeCodeAttribute" && m.IsConstructor))
                        Push(m, "native:" + a.Name.Name);
        // Script classes the serialized scenes and assets use (tools/survey_scripts.py)
        if (typesFile != null)
            foreach (var line in File.ReadAllLines(typesFile))
            {
                var parts = line.Split(' ');
                if (parts.Length < 3) continue;
                var a = asms.FirstOrDefault(x => x.Name.Name == parts[1]);
                var t = a == null ? null : Program.AllTypes(a.MainModule).FirstOrDefault(x => x.FullName == parts[2]);
                if (t == null) { Console.WriteLine("reach: script class not found: " + line); continue; }
                for (var c = t; c != null && loaded.Contains(c.Module.Assembly.Name.Name); c = c.BaseType == null ? null : Res(c.BaseType))
                    foreach (var m in c.Methods)
                        if (m.IsConstructor || Messages.Contains(m.Name) || m.IsVirtual) Push(m, "scene:" + parts[1]);
            }

        while (work.Count > 0)
        {
            var m = work.Pop();
            if (!m.HasBody) continue;
            string from = via[m];
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.Operand is MethodReference mr)
                {
                    var md = ResM(mr);
                    if (md == null || !loaded.Contains(md.Module.Assembly.Name.Name))
                    {
                        string scope = mr.DeclaringType.Scope is AssemblyNameReference anr ? anr.Name : "?";
                        string tn = scope + " " + mr.DeclaringType.GetElementType().FullName;
                        bcl[tn] = bcl.GetValueOrDefault(tn) + 1;
                        continue;
                    }
                    Push(md, from);
                    if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Ldvirtftn) && md.IsVirtual)
                    {
                        var q = new Stack<MethodDefinition>(); q.Push(md);
                        var done = new HashSet<MethodDefinition>();
                        while (q.Count > 0)
                        {
                            var b = q.Pop();
                            if (!done.Add(b)) continue;
                            if (overrides.TryGetValue(b, out var l)) foreach (var o in l) { Push(o, from); q.Push(o); }
                        }
                    }
                }
                else if (ins.Operand is TypeReference tr && Res(tr) is TypeDefinition td && loaded.Contains(td.Module.Assembly.Name.Name))
                    TouchType(td, from);
                else if (ins.Operand is FieldReference fr && Res(fr.DeclaringType) is TypeDefinition fd && loaded.Contains(fd.Module.Assembly.Name.Name))
                    TouchType(fd, from);
            }
        }

        var rows = seen.Where(m => Program.IsEngineMethod(m, out _)).Select(m => new
        {
            asm = m.Module.Assembly.Name.Name,
            type = m.DeclaringType.FullName,
            method = m.Name,
            sig = m.FullName,
            from = via[m],
        }).OrderBy(r => r.asm).ThenBy(r => r.type).ThenBy(r => r.method).ToList();
        var byAsm = rows.GroupBy(r => r.asm).Select(g => new { asm = g.Key, n = g.Count() }).OrderByDescending(x => x.n).ToList();
        var byType = rows.GroupBy(r => r.type).Select(g => new { type = g.Key, n = g.Count() }).OrderByDescending(x => x.n).ToList();
        var bclRows = bcl.OrderByDescending(kv => kv.Value).Select(kv => new { member = kv.Key, calls = kv.Value }).ToList();
        int total = asms.Sum(a => Program.AllTypes(a.MainModule).SelectMany(t => t.Methods).Count(m => Program.IsEngineMethod(m, out _)));
        File.WriteAllText(outFile, JsonSerializer.Serialize(new { reachedMethods = seen.Count, engineMethodsTotal = total, engineReached = rows.Count, byAsm, byType, engine = rows, bcl = bclRows },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"reach: {seen.Count} methods reached; {rows.Count} of {total} engine methods; {bcl.Count} BCL types used -> {outFile}");
        foreach (var x in byAsm) Console.WriteLine($"  {x.n,6}  {x.asm}");
        foreach (var a in asms) a.Dispose();
        return 0;
    }
}
