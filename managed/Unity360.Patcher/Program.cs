// Unity360.Patcher - static edits to the player's own Cuphead assemblies,
// made once on their PC before the managed code is compiled ahead of time.
//
// Unity's managed assemblies are kept exactly as shipped except at the engine
// boundary: every method whose body lives in the native Unity player
// ([MethodImpl(InternalCall)]) or in a native library (P/Invoke) gets a body
// that calls Unity360.Engine.Icalls.<mangled name>. Everything above that
// boundary - Unity's own C# (Vector3, Mathf, MonoBehaviour, UI) and all game
// code - runs as the original IL.
//
//   publicize --in <dir> --out <dir>
//       copy every .dll; in the engine-side assemblies (UnityEngine*, Rewired*,
//       GalaxyCSharp) make types, fields and non-virtual methods public so the
//       engine can be written against them in C#.
//   gen --in <public dir> --impl <dir> --out <Icalls.g.cs> [--list <json>]
//       one default stub per engine method that <impl> does not implement yet.
//   redirect --in <public dir> --engine <Unity360.Engine.dll> --out <dir> [--report <json>]
//       write the patched set: engine method bodies call the engine.
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Unity360.Patcher;

internal static class Program
{
    const string EngineNamespace = "Unity360.Engine";
    const string IcallsType = "Icalls";

    static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("usage: publicize|gen|redirect ..."); return 2; }
        var opt = new Dictionary<string, string>();
        for (int i = 1; i + 1 < args.Length; i += 2) opt[args[i].TrimStart('-')] = args[i + 1];
        string Need(string k) => opt.TryGetValue(k, out var v) ? v : throw new ArgumentException("--" + k + " is required");
        try
        {
            switch (args[0])
            {
                case "publicize": return Publicize(Need("in"), Need("out"));
                case "gen": return Gen(Need("in"), Need("impl"), Need("out"), opt.GetValueOrDefault("list"));
                case "dump": return Dump(Need("in"), Need("type"), Need("method"));
                case "redirect": return Redirect(Need("in"), Need("engine"), Need("out"), opt.GetValueOrDefault("report"), opt.GetValueOrDefault("fixes"));
                case "uobjects":
                    {
                        // short names of every UnityEngine.Object class (porting aids)
                        var names = new SortedSet<string>(StringComparer.Ordinal);
                        foreach (var f in Dlls(Need("in")))
                        {
                            using var asm = AssemblyDefinition.ReadAssembly(f, ReadParams(Need("in")));
                            foreach (var t in AllTypes(asm.MainModule)) if (IsUnityObject(t)) names.Add(t.Name);
                        }
                        File.WriteAllLines(Need("out"), names);
                        Console.WriteLine("uobjects: " + names.Count);
                        return 0;
                    }
                case "reach": return Reach.Run(Need("in"), Need("out"), opt.GetValueOrDefault("roots") ?? "Assembly-CSharp,Assembly-CSharp-firstpass", opt.GetValueOrDefault("types"));
            }
        }
        catch (Exception e) { Console.Error.WriteLine("PATCHER FAILED: " + e); return 1; }
        Console.Error.WriteLine("unknown command " + args[0]);
        return 2;
    }

    static bool EngineSide(string file)
    {
        string n = Path.GetFileNameWithoutExtension(file);
        // UnityEngine.dll itself is Unity 6's facade (type forwards plus internal copies of
        // binding helpers such as ManagedSpanWrapper): made public, those would clash with
        // CoreModule's, so it stays as shipped.
        if (n == "UnityEngine") return false;
        return n.StartsWith("UnityEngine", StringComparison.Ordinal) || n.StartsWith("Rewired", StringComparison.Ordinal)
            || n is "Unity.TextMeshPro" or "Unity.Postprocessing.Runtime" or "Unity.Timeline"
            // their P/Invoke signatures use private types (engine stubs must name them)
            or "Assembly-CSharp-firstpass" or "Facepunch.Steamworks.Win64" or "TwitchSDK";
    }

    // Unity's own Mono class libraries are replaced by the .NET runtime's: a
    // Mono profile assembly whose name the running .NET has (mscorlib 4.0,
    // System, System.Core, netstandard, ...) binds to its facade. The few it
    // lacks (System.ComponentModel.Composition, Mono.Security, ...) stay.
    static readonly string RuntimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
    static bool MonoFramework(string file) =>
        File.Exists(Path.Combine(RuntimeDir, Path.GetFileName(file)));

    internal static IEnumerable<string> Dlls(string dir) =>
        Directory.GetFiles(dir, "*.dll")
            .Where(f => !MonoFramework(f))
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal);

    internal static ReaderParameters ReadParams(string dir)
    {
        var res = new DefaultAssemblyResolver();
        res.AddSearchDirectory(dir);
        return new ReaderParameters { AssemblyResolver = res, ReadingMode = ReadingMode.Immediate, InMemory = true };
    }

    internal static IEnumerable<TypeDefinition> AllTypes(ModuleDefinition m)
    {
        foreach (var t in m.Types)
            foreach (var x in WithNested(t)) yield return x;
    }

    static IEnumerable<TypeDefinition> WithNested(TypeDefinition t)
    {
        yield return t;
        foreach (var n in t.NestedTypes)
            foreach (var x in WithNested(n)) yield return x;
    }

    // ---------------------------------------------------------------- publicize

    static int Publicize(string inDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        int types = 0, fields = 0, methods = 0;
        // Fields that were not public: Unity serializes those only with
        // [SerializeField], so the engine needs their original visibility.
        var widened = new List<string>();
        var relaid = new List<string>();
        foreach (var f in Dlls(inDir))
        {
            string dst = Path.Combine(outDir, Path.GetFileName(f));
            if (!EngineSide(f)) { File.Copy(f, dst, true); continue; }
            using var asm = AssemblyDefinition.ReadAssembly(f, ReadParams(inDir));
            foreach (var t in AllTypes(asm.MainModule))
            {
                if (t.Name == "<Module>") continue;
                if (t.IsNested) { if (!t.IsNestedPublic) { t.IsNestedPublic = true; types++; } }
                else if (!t.IsPublic) { t.IsPublic = true; types++; }
                foreach (var fd in t.Fields)
                    if (!fd.IsPublic) { widened.Add(t.FullName.Replace('/', '+') + "::" + fd.Name); fd.IsPublic = true; fields++; }
                // Virtual methods keep their access: widening one could change
                // which overrides in other assemblies the runtime accepts.
                foreach (var md in t.Methods)
                    if (!md.IsPublic && !md.IsVirtual) { md.IsPublic = true; methods++; }
                // A class laid out in sequence over a base laid out automatically: Mono takes it, .NET's type loader
                // doesn't ("the format is invalid"; Unity 6.2's TextCore FontAsset over its auto TextAsset). The order
                // means nothing here, nothing native reads these fields.
                if (t.IsClass && !t.IsValueType && !t.IsInterface && !t.IsAutoLayout && t.BaseType != null
                    && t.BaseType.FullName != "System.Object")
                {
                    TypeDefinition? bt = null;
                    try { bt = t.BaseType.Resolve(); } catch (AssemblyResolutionException) { }
                    if (bt != null && bt.IsAutoLayout) { t.IsAutoLayout = true; relaid.Add(t.FullName); }
                }
            }
            // Rewired finds members by name as non-public (ReflectionTools' Get/SetPrivateField, ...Property,
            // CallPrivateMethod: Instance | NonPublic); widened above, they're public and the lookups came back
            // null (its control mapper's Selectable.m_GroupsAllowInteraction: the controls screen threw on every
            // move on the console). They look for public members too.
            var reflectionTools = asm.MainModule.GetType("Rewired.Utils.ReflectionTools");
            if (reflectionTools != null)
            {
                int widenedLookups = 0;
                foreach (var md in reflectionTools.Methods)
                    if (md.HasBody && md.Name.Contains("Private"))
                        foreach (var ins in md.Body.Instructions)
                        {
                            if (ins.OpCode == OpCodes.Ldc_I4_S && (sbyte)ins.Operand == 36) { ins.Operand = (sbyte)52; widenedLookups++; }
                            else if (ins.OpCode == OpCodes.Ldc_I4 && (int)ins.Operand == 36) { ins.Operand = 52; widenedLookups++; }
                        }
                Console.WriteLine($"publicize: Rewired's private-member lookups widened to public members too ({widenedLookups})");
            }
            asm.Write(dst);
        }
        File.WriteAllLines(Path.Combine(outDir, "publicized_fields.txt"), widened);
        if (relaid.Count > 0) Console.WriteLine($"publicize: {relaid.Count} sequential classes over auto-layout bases made auto: {string.Join(", ", relaid)}");
        Console.WriteLine($"publicize: {types} types, {fields} fields, {methods} methods made public -> {outDir}");
        return 0;
    }

    // ---------------------------------------------------------------- engine methods

    sealed class EngineMethod
    {
        public MethodDefinition Method = null!;
        public string Assembly = "";
        public string Id = "";      // Type::Method, for logs
        public string Name = "";    // mangled C# name in Icalls
        public string Kind = "";    // icall | pinvoke
    }

    internal static bool IsEngineMethod(MethodDefinition m, out string kind)
    {
        kind = m.IsPInvokeImpl ? "pinvoke" : m.IsInternalCall ? "icall" : "";
        if (kind == "" && m.IsRuntime && !m.DeclaringType.IsDelegate()) kind = "icall";
        return kind != "" && !m.HasBody;
    }

    static string Mangle(string s) => Regex.Replace(s, @"[^A-Za-z0-9_]", "_");

    static List<EngineMethod> FindEngineMethods(string dir, List<AssemblyDefinition> keep)
    {
        var list = new List<EngineMethod>();
        foreach (var f in Dlls(dir))
        {
            var asm = AssemblyDefinition.ReadAssembly(f, ReadParams(dir));
            keep.Add(asm);
            var found = new List<EngineMethod>();
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                    // [ComImport] classes' methods are COM calls the runtime makes: not engine methods
                    if (!t.IsImport && IsEngineMethod(m, out var kind))
                        found.Add(new EngineMethod
                        {
                            Method = m, Assembly = asm.Name.Name, Kind = kind,
                            Id = t.FullName + "::" + m.Name + (m.IsPInvokeImpl && m.PInvokeInfo != null
                                ? " [" + m.PInvokeInfo.Module.Name + "!" + (string.IsNullOrEmpty(m.PInvokeInfo.EntryPoint) ? m.Name : m.PInvokeInfo.EntryPoint) + "]" : ""),
                            Name = Mangle(t.FullName) + "__" + Mangle(m.Name),
                        });
            list.AddRange(found);
        }
        // Overloads: number them in metadata order, so names stay stable for a
        // given set of assemblies.
        foreach (var g in list.GroupBy(e => e.Name).Where(g => g.Count() > 1))
        {
            int i = 0;
            foreach (var e in g) e.Name += "_" + (i++);
        }
        return list;
    }

    static bool IsDelegate(this TypeDefinition t) =>
        t.BaseType != null && (t.BaseType.FullName == "System.MulticastDelegate" || t.BaseType.FullName == "System.Delegate");

    // ---------------------------------------------------------------- gen

    static string CsType(TypeReference t)
    {
        switch (t)
        {
            case ArrayType a: return CsType(a.ElementType) + "[" + new string(',', a.Rank - 1) + "]";
            case PointerType p: return CsType(p.ElementType) + "*";
            case ByReferenceType b: return CsType(b.ElementType);
            case RequiredModifierType r: return CsType(r.ElementType);
            case OptionalModifierType o: return CsType(o.ElementType);
            case GenericParameter g: return g.Name;
            case GenericInstanceType gi:
                {
                    string baseName = CsType(gi.ElementType);
                    int tick = baseName.LastIndexOf('`');
                    if (tick >= 0) baseName = baseName.Substring(0, tick);
                    return baseName + "<" + string.Join(", ", gi.GenericArguments.Select(CsType)) + ">";
                }
        }
        if (t.FullName == "System.Void") return "void";
        if (t.IsNested) return CsType(t.DeclaringType) + "." + StripTick(t.Name);
        return "global::" + (t.Namespace.Length > 0 ? t.Namespace + "." : "") + StripTick(t.Name);
    }

    static string StripTick(string n) { int i = n.IndexOf('`'); return i < 0 ? n : n.Substring(0, i); }

    static bool Unsupported(EngineMethod e, out string why)
    {
        why = "";
        if (e.Method.DeclaringType.HasGenericParameters) { why = "generic declaring type"; return true; }
        // A stub must name every type of its signature: types still private (assemblies kept as
        // shipped, such as Mono's System.ServiceModel.Internals) or obsolete as errors can't be.
        var types = new List<TypeReference> { e.Method.ReturnType };
        if (e.Method.HasThis) types.Add(e.Method.DeclaringType);
        types.AddRange(e.Method.Parameters.Select(p => p.ParameterType));
        foreach (var t in types)
        {
            var bad = Unnameable(t);
            if (bad != null) { why = bad; return true; }
        }
        return false;
    }

    static string? Unnameable(TypeReference t)
    {
        switch (t)
        {
            case TypeSpecification ts when t is not GenericInstanceType: return Unnameable(ts.ElementType);
            case GenericInstanceType gi:
                foreach (var a in gi.GenericArguments) { var r = Unnameable(a); if (r != null) return r; }
                return Unnameable(gi.ElementType);
            case GenericParameter: return null;
        }
        TypeDefinition? d;
        try { d = t.Resolve(); } catch { return null; }
        if (d == null) return null;
        for (var c = d; c != null; c = c.DeclaringType)
            if (c.IsNested ? !c.IsNestedPublic : !c.IsPublic) return "inaccessible type " + d.FullName;
        // ref structs carry a compiler-made [Obsolete(error)] for old compilers; current ones ignore it
        bool byRefLike = d.CustomAttributes.Any(ca => ca.AttributeType.FullName == "System.Runtime.CompilerServices.IsByRefLikeAttribute");
        foreach (var ca in d.CustomAttributes)
            if (!byRefLike && ca.AttributeType.FullName == "System.ObsoleteAttribute" && ca.ConstructorArguments.Count == 2 && ca.ConstructorArguments[1].Value is true)
                return "obsolete type " + d.FullName;
        return null;
    }

    /// <summary>"get"/"set" for an instance property accessor of a UnityEngine.Object class, else null.</summary>
    static string? PropertyAccessor(EngineMethod e)
    {
        var m = e.Method;
        if (e.Kind != "icall" || !m.HasThis || m.HasGenericParameters || m.DeclaringType.IsValueType) return null;
        if (!(m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) || m.Name.Length <= 4) return null;
        if (m.Parameters.Any(p => p.ParameterType is ByReferenceType || p.ParameterType is PointerType)) return null;
        if (m.ReturnType is PointerType || m.ReturnType is ByReferenceType) return null;
        bool get = m.Name[0] == 'g';
        if (get ? (m.Parameters.Count != 0 || m.ReturnType.FullName == "System.Void") : (m.Parameters.Count != 1 || m.ReturnType.FullName != "System.Void")) return null;
        // Only classes derived from UnityEngine.Object (components, assets).
        for (TypeReference? t = m.DeclaringType; t != null;)
        {
            if (t.FullName == "UnityEngine.Object") return get ? "get" : "set";
            TypeDefinition? d;
            try { d = t.Resolve(); } catch { return null; }
            t = d?.BaseType;
        }
        return null;
    }

    static string Ident(string n) => "@" + Regex.Replace(n.Length == 0 ? "arg" : n, @"[^A-Za-z0-9_]", "_");

    static (string sig, List<string> outs) Signature(EngineMethod e)
    {
        var m = e.Method;
        var ps = new List<string>();
        var outs = new List<string>();
        if (m.HasThis)
            ps.Add((m.DeclaringType.IsValueType ? "ref " : "") + CsType(m.DeclaringType) + " self");
        int i = 0;
        foreach (var p in m.Parameters)
        {
            string name = Ident(p.Name.Length == 0 ? "a" + i : p.Name);
            string mod = "";
            if (p.ParameterType is ByReferenceType)
            {
                mod = p.IsOut && !p.IsIn ? "out " : "ref ";
                if (mod == "out ") outs.Add(name);
            }
            ps.Add(mod + CsType(p.ParameterType) + " " + name);
            i++;
        }
        string gen = m.HasGenericParameters ? "<" + string.Join(", ", m.GenericParameters.Select(g => g.Name)) + ">" : "";
        return (CsType(m.ReturnType) + " " + e.Name + gen + "(" + string.Join(", ", ps) + ")", outs);
    }

    static int Gen(string inDir, string implDir, string outFile, string? listFile)
    {
        var keep = new List<AssemblyDefinition>();
        var all = FindEngineMethods(inDir, keep);
        // Names the hand-written engine already defines.
        var implemented = new HashSet<string>();
        if (Directory.Exists(implDir))
            foreach (var f in Directory.GetFiles(implDir, "*.cs", SearchOption.AllDirectories))
                foreach (Match mt in Regex.Matches(File.ReadAllText(f), @"\bstatic\s+[^;{=()]*?\b([A-Za-z0-9_]+__[A-Za-z0-9_]+)\s*(<[^>]*>)?\s*\("))
                    implemented.Add(mt.Groups[1].Value);

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated> by Unity360.Patcher gen from the player's own assemblies.");
        sb.AppendLine("// One default stub per engine method not yet implemented under Impl/.");
        sb.AppendLine("// Do not edit: implement a method in Impl/ (same name) and rerun gen.");
        sb.AppendLine("#pragma warning disable CS0108, CS0162, CS0618, CS8981, CS0169, CS1591");
        sb.AppendLine("namespace " + EngineNamespace + "\n{");
        sb.AppendLine("    public static unsafe partial class " + IcallsType + "\n    {");
        int stubs = 0, skipped = 0, props = 0;
        var listing = new List<object>();
        foreach (var e in all)
        {
            bool unsup = Unsupported(e, out var why);
            listing.Add(new { e.Assembly, e.Kind, e.Id, e.Name, implemented = implemented.Contains(e.Name), unsupported = unsup ? why : null });
            if (unsup) { skipped++; continue; }
            if (implemented.Contains(e.Name)) continue;
            var (sig, outs) = Signature(e);
            // Plain property accessors of Unity objects keep state in the
            // engine's property bag (seeded from converted data) until an
            // engine module implements them.
            var prop = PropertyAccessor(e);
            if (prop != null)
            {
                string pname = e.Method.Name.Substring(4);
                if (prop == "get")
                    sb.Append("        public static ").Append(sig).Append(" => Props.Get<").Append(CsType(e.Method.ReturnType))
                      .Append(">(self, \"").Append(pname).Append("\", \"").Append(e.Id).AppendLine("\");");
                else
                    sb.Append("        public static ").Append(sig).Append(" => Props.Set(self, \"").Append(pname).Append("\", ")
                      .Append(Ident(e.Method.Parameters[0].Name.Length == 0 ? "a0" : e.Method.Parameters[0].Name)).Append(", \"").Append(e.Id).AppendLine("\");");
                props++;
                continue;
            }
            sb.Append("        public static ").Append(sig).Append(" { ");
            foreach (var o in outs) sb.Append(o).Append(" = default; ");
            sb.Append("Icall.Missing(\"").Append(e.Kind).Append(' ').Append(e.Id.Replace("\"", "\\\"")).Append("\"); ");
            if (e.Method.ReturnType.FullName != "System.Void") sb.Append("return default; ");
            sb.AppendLine("}");
            stubs++;
        }
        sb.AppendLine("    }\n}");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
        File.WriteAllText(outFile, sb.ToString());
        if (listFile != null)
            File.WriteAllText(listFile, JsonSerializer.Serialize(listing, new JsonSerializerOptions { WriteIndented = true }));
        // The fields publicize widened, for the engine's serialization rules.
        var widenedFile = Path.Combine(inDir, "publicized_fields.txt");
        var pf = new StringBuilder();
        pf.AppendLine("// <auto-generated> by Unity360.Patcher gen: fields that were not public before publicize.");
        pf.AppendLine("namespace " + EngineNamespace + "\n{\n    public static partial class Publicized\n    {");
        pf.AppendLine("        public static readonly System.Collections.Generic.HashSet<string> Fields = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal)\n        {");
        if (File.Exists(widenedFile))
            foreach (var line in File.ReadAllLines(widenedFile))
                pf.AppendLine("            \"" + line.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\",");
        pf.AppendLine("        };\n    }\n}");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outFile))!, "Publicized.g.cs"), pf.ToString());
        int impl = all.Count(e => implemented.Contains(e.Name));
        Console.WriteLine($"gen: {all.Count} engine methods ({all.Count(e => e.Kind == "icall")} icall, {all.Count(e => e.Kind == "pinvoke")} pinvoke): {impl} implemented, {props} property-bag accessors, {stubs} stubs, {skipped} unsupported -> {outFile}");
        foreach (var a in keep) a.Dispose();
        return 0;
    }

    static int Dump(string file, string type, string method)
    {
        using var asm = AssemblyDefinition.ReadAssembly(file, ReadParams(Path.GetDirectoryName(Path.GetFullPath(file))!));
        foreach (var t in AllTypes(asm.MainModule).Where(t => t.FullName == type))
            foreach (var m in t.Methods.Where(m => m.Name == method))
            {
                Console.WriteLine($"{m.FullName} attrs={m.Attributes} impl={m.ImplAttributes} rva={m.RVA} hasBody={m.HasBody} sec={m.HasSecurityDeclarations} ca={string.Join(",", m.CustomAttributes.Select(c => c.AttributeType.Name))}");
                Console.WriteLine($"  return marshal={m.MethodReturnType.MarshalInfo?.NativeType}");
                foreach (var p in m.Parameters) Console.WriteLine($"  param {p.Name} {p.ParameterType} attrs={p.Attributes} marshal={p.MarshalInfo?.NativeType}");
                if (m.HasBody) foreach (var i in m.Body.Instructions) Console.WriteLine("  " + i);
            }
        return 0;
    }

    // ---------------------------------------------------------------- redirect

    static int Redirect(string inDir, string enginePath, string outDir, string? reportFile, string? fixesPath = null)
    {
        Directory.CreateDirectory(outDir);
        var keep = new List<AssemblyDefinition>();
        var all = FindEngineMethods(inDir, keep);
        using var engine = AssemblyDefinition.ReadAssembly(enginePath, ReadParams(Path.GetDirectoryName(Path.GetFullPath(enginePath))!));
        var icalls = engine.MainModule.GetType(EngineNamespace + "." + IcallsType)
            ?? throw new InvalidOperationException("no " + IcallsType + " in " + enginePath);
        var byName = icalls.Methods.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First());

        int patched = 0;
        var missing = new List<string>();
        var mismatched = new List<string>();
        foreach (var e in all)
        {
            if (Unsupported(e, out var why)) { missing.Add(e.Id + " (" + why + ")"); continue; }
            if (!byName.TryGetValue(e.Name, out var target)) { missing.Add(e.Id + " (no " + e.Name + ")"); continue; }
            var m = e.Method;
            // The engine method must take what the original passes (a name kept from an older Unity
            // with other parameter types would make invalid IL).
            var want = new List<string>();
            if (m.HasThis) want.Add(m.DeclaringType.IsValueType ? m.DeclaringType.FullName + "&" : m.DeclaringType.FullName);
            want.AddRange(m.Parameters.Select(p => p.ParameterType.FullName));
            var have = target.Parameters.Select(p => p.ParameterType.FullName).ToList();
            bool genericOk = m.HasGenericParameters || target.HasGenericParameters;
            if (!genericOk && (!want.SequenceEqual(have) || m.ReturnType.FullName != target.ReturnType.FullName))
            {
                mismatched.Add(e.Id + ": wants (" + string.Join(", ", want) + ") -> " + m.ReturnType.FullName
                    + "; engine has (" + string.Join(", ", have) + ") -> " + target.ReturnType.FullName);
                continue;
            }
            var mod = m.Module;
            MethodReference callee = mod.ImportReference(target);
            if (m.HasGenericParameters)
            {
                var gi = new GenericInstanceMethod(callee);
                foreach (var gp in m.GenericParameters) gi.GenericArguments.Add(gp);
                callee = gi;
            }
            // Cecil's PInvokeInfo setter sets the flag again: clear the info first.
            if (m.IsPInvokeImpl) { m.PInvokeInfo = null; m.IsPInvokeImpl = false; }
            m.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
            m.Body = new MethodBody(m);
            var il = m.Body.GetILProcessor();
            int argc = m.Parameters.Count + (m.HasThis ? 1 : 0);
            for (int i = 0; i < argc; i++) il.Append(il.Create(OpCodes.Ldarg, i < 0 ? null! : ArgAt(m, i)));
            il.Append(il.Create(OpCodes.Call, callee));
            il.Append(il.Create(OpCodes.Ret));
            patched++;
        }
        int replaced = ReplaceCalls(keep, engine);
        ReplaceHashes(keep, engine);
        CacheEnumNames(keep, engine);
        ReplaceBodies(keep, engine);
        if (fixesPath != null) ApplyFixes(keep, fixesPath, inDir, outDir);
        var publicized = File.Exists(Path.Combine(inDir, "publicized_fields.txt"))
            ? new HashSet<string>(File.ReadAllLines(Path.Combine(inDir, "publicized_fields.txt")), StringComparer.Ordinal) : new HashSet<string>();
        GenerateCopies(keep, engine, publicized);
        GenerateThunks(keep);
        GenerateMessageIndex(keep);
        foreach (var asm in keep)
            asm.Write(Path.Combine(outDir, asm.MainModule.Name));
        foreach (var a in keep) a.Dispose();
        if (reportFile != null)
            File.WriteAllText(reportFile, JsonSerializer.Serialize(new { patched, missing }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"redirect: {patched} engine methods now call the engine, {missing.Count} left native -> {outDir}");
        foreach (var x in missing.Take(20)) Console.WriteLine("  left native: " + x);
        foreach (var x in mismatched) Console.WriteLine("  SIGNATURE MISMATCH " + x);
        if (mismatched.Count > 0) return 4;
        // Methods gen could not give a stub (unnameable types) stay native: fine while nothing calls them.
        return missing.All(x => x.Contains("(inaccessible type") || x.Contains("(obsolete type")) ? 0 : 3;
    }

    // Calls from game code into the BCL that would reach the PC's own folders
    // (the installed game's saves): they go to Unity360.Engine.Platform,
    // which answers with port-local folders.
    static readonly Dictionary<string, string> CallReplacements = new()
    {
        ["System.String System.Environment::GetFolderPath(System.Environment/SpecialFolder)"] = "GetFolderPath",
        ["System.String System.Environment::GetFolderPath(System.Environment/SpecialFolder,System.Environment/SpecialFolderOption)"] = "GetFolderPathOption",
        // Rewired decrypts its platform assembly and loads it from bytes; the
        // port loads the patched copy instead (and AOT can't load bytes at all).
        ["System.Reflection.Assembly System.Reflection.Assembly::Load(System.Byte[])"] = "LoadAssembly",
        // The game's GC.Collect() (opening the pause and equip menus, starting a load): a full
        // collection is ~0.5 s on the console, so the engine decides (AssetUnload collects at loads).
        ["System.Void System.GC::Collect()"] = "GameCollect",
        // Exponent formats of huge numbers from their top bits, not every digit (CloverPit's ToStringSmart deep in a run)
        ["System.String System.Numerics.BigInteger::ToString(System.String)"] = "BigIntegerToString",
        // The save (PlayerData.Save, at every death): its XmlSerializer built once a type and Dialoguer's variables'
        // text kept while they don't change; its file written whole when its writer closes (Platform, "the game's save").
        ["System.Void System.Xml.Serialization.XmlSerializer::.ctor(System.Type)"] = "XmlSerializerFor",
        ["System.Void System.Xml.Serialization.XmlSerializer::Serialize(System.IO.TextWriter,System.Object)"] = "XmlSerialize",
        ["System.Void System.IO.StreamWriter::.ctor(System.String)"] = "FileWriter",
        // CloverPit's saves (PlatformDataMaster._Save_Desktop): the whole file handed to the host, written off the frame
        ["System.Void System.IO.File::WriteAllText(System.String,System.String)"] = "WriteAllText",
        // and its save backup at every launch (PlatformMaster): the copy written off the frame as well
        ["System.Void System.IO.File::Copy(System.String,System.String)"] = "CopyFile",
        // NativeAOT keeps no metadata tokens (InvalidOperationException): PPv2 orders its parameters by them.
        ["System.Int32 System.Reflection.MemberInfo::get_MetadataToken()"] = "MetadataToken",
    };

    // Replacements in some types alone (the type's full name, nested types under it too): TextAnimator's effect
    // database scans the game's assemblies, not the runtime's, with each assembly's types worked out once.
    static readonly (string type, string call, string platform)[] ScopedReplacements =
    {
        ("Febucci.UI.Core.TAnimBuilder", "System.Reflection.Assembly[] System.AppDomain::GetAssemblies()", "GameAssemblies"),
        ("Febucci.UI.Core.TAnimBuilder", "System.Type[] System.Reflection.Assembly::GetTypes()", "TypesOf"),
        // PPv2's effect classes (PostProcessManager.ReloadBaseTypes, at the first PostProcessVolume's OnEnable)
        ("UnityEngine.Rendering.PostProcessing.RuntimeUtilities", "System.Reflection.Assembly[] System.AppDomain::GetAssemblies()", "PostProcessAssemblies"),
        ("UnityEngine.Rendering.PostProcessing.RuntimeUtilities", "System.Type[] System.Reflection.Assembly::GetTypes()", "TypesOf"),
    };

    static bool Scoped(TypeDefinition t, MethodReference mr, out string name)
    {
        name = null!;
        var full = t.FullName;
        foreach (var (type, call, platform) in ScopedReplacements)
            if ((full == type || full.StartsWith(type + "/", StringComparison.Ordinal)) && mr.FullName == call)
            {
                name = platform;
                return true;
            }
        return false;
    }

    // System.Security.Cryptography is a PlatformNotSupported stub on wasi (even its constructors throw):
    // Rewired hashes device names with SHA-1 at start (its input never initialized). In each method that
    // makes one of these, the maker becomes ldnull and HashAlgorithm.ComputeHash(byte[]) a call to the
    // engine's managed hash of that kind (the receiver, null, is its first argument; using's Dispose is
    // null-guarded).
    static readonly Dictionary<string, string> HashMakers = new()
    {
        ["System.Security.Cryptography.SHA1 System.Security.Cryptography.SHA1::Create()"] = "Sha1",
        ["System.Void System.Security.Cryptography.SHA1Managed::.ctor()"] = "Sha1",
        ["System.Void System.Security.Cryptography.SHA1CryptoServiceProvider::.ctor()"] = "Sha1",
        ["System.Security.Cryptography.SHA256 System.Security.Cryptography.SHA256::Create()"] = "Sha256",
        ["System.Void System.Security.Cryptography.SHA256Managed::.ctor()"] = "Sha256",
    };
    const string ComputeHashCall = "System.Byte[] System.Security.Cryptography.HashAlgorithm::ComputeHash(System.Byte[])";

    static int ReplaceHashes(List<AssemblyDefinition> assemblies, AssemblyDefinition engine)
    {
        var hashes = engine.MainModule.GetType(EngineNamespace + ".Hashes")
            ?? throw new InvalidOperationException("no Hashes type in the engine");
        int n = 0;
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody) continue;
                    string? algo = null;
                    bool mixed = false, computes = false;
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (!(ins.Operand is MethodReference mr)) continue;
                        if (HashMakers.TryGetValue(mr.FullName, out var a)) { mixed |= algo != null && algo != a; algo = a; }
                        else if (mr.FullName == ComputeHashCall) computes = true;
                    }
                    if (algo == null)
                    {
                        // Mono's own framework copies (Mono.Security, System.*) never run on .NET: not worth a line.
                        if (computes && !asm.Name.Name.StartsWith("Mono.", StringComparison.Ordinal) && !asm.Name.Name.StartsWith("System", StringComparison.Ordinal))
                            Console.WriteLine("  hash: " + m.FullName + " computes a hash it did not make; left as is");
                        continue;
                    }
                    if (mixed) { Console.WriteLine("  hash: " + m.FullName + " makes two kinds of hash; left as is"); continue; }
                    var target = m.Module.ImportReference(hashes.Methods.First(x => x.Name == algo));
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (!(ins.Operand is MethodReference mr)) continue;
                        if (HashMakers.ContainsKey(mr.FullName)) { ins.OpCode = OpCodes.Ldnull; ins.Operand = null; }
                        else if (mr.FullName == ComputeHashCall) { ins.OpCode = OpCodes.Call; ins.Operand = target; n++; }
                    }
                }
        Console.WriteLine($"redirect: {n} hash computations now call Unity360.Engine.Hashes");
        return n;
    }

    // CloverPit's PlatformDataMaster.EnumEntryToString<T>(T) is enumEntry.ToString(): under NativeAOT each one reads the
    // enum's metadata (3.5% of host_native's room frame: GameplayData's _Ensure*Array check 40 names a frame). Its body
    // becomes Platform.EnumName<T> (each value's ToString kept: the same strings).
    static readonly (string type, string method)[] EnumNameMethods = { ("Panik.PlatformDataMaster", "EnumEntryToString") };

    // Game methods whose whole body becomes a call to the engine's Platform method of the same name and result
    // (an instance method's arguments without its receiver): the same answers, cheaper on the console.
    static readonly (string type, string method)[] BodyReplacements =
    {
        ("Outline", "SmoothNormals"),   // Quick Outline: LINQ grouping of every vertex at each outlined object's Awake
    };

    // Unity's own managed methods whose whole body becomes a call to the engine's Platform method named (an instance
    // method's receiver first, then its arguments): the same answers without the bindings' copies.
    static readonly (string type, string method, string target)[] EngineBodyReplacements =
    {
        // the name through the out-string binding: a native copy, a new string from it and the copy freed, every ask
        // (CloverPit asks each frame by name: SurgeryMachine, FanScript, Sound.Find; 11 MB a jackpot run's half minute)
        ("UnityEngine.Object", "GetName", "ObjectGetName"),
        // the engine record's object without the GCHandle round trip (Platform.ComponentGameObject's note)
        ("UnityEngine.Component", "get_gameObject", "ComponentGameObject"),
        ("UnityEngine.Component", "get_transform", "ComponentTransform"),
        ("UnityEngine.Renderer", "GetSharedMaterial", "RendererSharedMaterial"),
    };

    static int ReplaceBodies(List<AssemblyDefinition> assemblies, AssemblyDefinition engine)
    {
        var platform = engine.MainModule.GetType(EngineNamespace + ".Platform")
            ?? throw new InvalidOperationException("no Platform type in the engine");
        int done = 0;
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody || m.HasGenericParameters) continue;
                    var entry = EngineBodyReplacements.FirstOrDefault(e => e.type == t.FullName && e.method == m.Name);
                    if (entry.target == null) continue;
                    var want = (m.HasThis ? new[] { t.FullName } : Array.Empty<string>()).Concat(m.Parameters.Select(q => q.ParameterType.FullName)).ToList();
                    var target = platform.Methods.FirstOrDefault(x => x.Name == entry.target && x.IsStatic && x.ReturnType.FullName == m.ReturnType.FullName
                        && x.Parameters.Select(q => q.ParameterType.FullName).SequenceEqual(want));
                    if (target == null) throw new InvalidOperationException("no Platform." + entry.target + " matching " + m.FullName);
                    m.Body = new MethodBody(m);
                    var il = m.Body.GetILProcessor();
                    for (int i = 0; i < want.Count; i++) il.Append(il.Create(OpCodes.Ldarg, ArgAt(m, i)));
                    il.Append(il.Create(OpCodes.Call, m.Module.ImportReference(target)));
                    il.Append(il.Create(OpCodes.Ret));
                    done++;
                }
        Console.WriteLine($"engine body replacements: {done} of {EngineBodyReplacements.Length} methods call Platform");
        if (done != EngineBodyReplacements.Length) throw new InvalidOperationException("an engine body replacement found no method");
        int n = 0;
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody || m.HasGenericParameters || !BodyReplacements.Any(e => e.type == t.FullName && e.method == m.Name)) continue;
                    var target = platform.Methods.FirstOrDefault(x => x.Name == m.Name && x.IsStatic && x.Parameters.Count == m.Parameters.Count
                        && x.ReturnType.FullName == m.ReturnType.FullName
                        && x.Parameters.Select(q => q.ParameterType.FullName).SequenceEqual(m.Parameters.Select(q => q.ParameterType.FullName)));
                    if (target == null) throw new InvalidOperationException("no Platform." + m.Name + " matching " + m.FullName);
                    m.Body = new MethodBody(m);
                    var il = m.Body.GetILProcessor();
                    for (int i = 0; i < m.Parameters.Count; i++) il.Append(il.Create(OpCodes.Ldarg, m.Parameters[i]));
                    il.Append(il.Create(OpCodes.Call, m.Module.ImportReference(target)));
                    il.Append(il.Create(OpCodes.Ret));
                    n++;
                }
        Console.WriteLine($"body replacements: {n} of {BodyReplacements.Length} methods call Platform");
        if (n != BodyReplacements.Length) throw new InvalidOperationException("a body replacement found no method");
        return n;
    }

    // A game's own fixes (--fixes: an assembly built against lib/public, e.g. Clover360.Fixes): each static method marked
    // [Replaces("Type", "Method")] (an attribute of that name, the fixes' own) takes over that game method's body: the
    // game method calls it with its arguments (an instance method's receiver first) and returns what it returns. The
    // engine stays game-neutral; the fixes assembly is copied beside the patched game (the player references the set).
    static int ApplyFixes(List<AssemblyDefinition> assemblies, string fixesPath, string inDir, string outDir)
    {
        using var fixes = AssemblyDefinition.ReadAssembly(fixesPath, ReadParams(inDir));
        var types = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule)) types.TryAdd(t.FullName, t);
        int n = 0;
        foreach (var ft in AllTypes(fixes.MainModule))
            foreach (var fm in ft.Methods)
            {
                var attr = fm.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "ReplacesAttribute");
                if (attr == null) continue;
                if (!fm.IsStatic) throw new InvalidOperationException("fix " + fm.FullName + " must be static");
                string typeName = (string)attr.ConstructorArguments[0].Value, methodName = (string)attr.ConstructorArguments[1].Value;
                if (!types.TryGetValue(typeName, out var t)) throw new InvalidOperationException("fix " + fm.FullName + ": no type " + typeName);
                var have = fm.Parameters.Select(p => p.ParameterType.FullName).ToList();
                var m = t.Methods.FirstOrDefault(x => x.Name == methodName && x.HasBody && !x.HasGenericParameters
                    && x.ReturnType.FullName == fm.ReturnType.FullName
                    && (x.HasThis ? new[] { t.IsValueType ? t.FullName + "&" : t.FullName } : Array.Empty<string>())
                        .Concat(x.Parameters.Select(p => p.ParameterType.FullName)).SequenceEqual(have));
                if (m == null) throw new InvalidOperationException("fix " + fm.FullName + ": no " + typeName + "::" + methodName + " taking (" + string.Join(", ", have) + ")");
                if (attr.Properties.Any(p => p.Name == "KeepOriginal" && p.Argument.Value is bool keep && keep))
                {
                    // KeepOriginal: the game's body stays, as <name>__u360_original (the fix finds it by reflection and
                    // calls it); a new method of the original's name and signature calls the fix, and the module's
                    // own calls to the original are pointed at it (other modules call by name).
                    var orig = m;
                    var fresh = new MethodDefinition(orig.Name, orig.Attributes & ~(MethodAttributes.Virtual | MethodAttributes.NewSlot | MethodAttributes.Abstract), orig.ReturnType);
                    foreach (var p in orig.Parameters)
                    {
                        var np = new ParameterDefinition(p.Name, p.Attributes, p.ParameterType);
                        if (p.HasConstant) np.Constant = p.Constant;   // (an optional parameter's default)
                        fresh.Parameters.Add(np);
                    }
                    orig.Name += "__u360_original";
                    orig.IsPublic = true;
                    t.Methods.Add(fresh);
                    foreach (var other in AllTypes(t.Module))
                        foreach (var om in other.Methods)
                        {
                            if (!om.HasBody || om == orig) continue;
                            foreach (var ins in om.Body.Instructions)
                                if (ins.Operand == orig) ins.Operand = fresh;
                        }
                    m = fresh;
                }
                m.Body = new MethodBody(m);
                var il = m.Body.GetILProcessor();
                int argc = m.Parameters.Count + (m.HasThis ? 1 : 0);
                for (int i = 0; i < argc; i++) il.Append(il.Create(OpCodes.Ldarg, ArgAt(m, i)));
                il.Append(il.Create(OpCodes.Call, m.Module.ImportReference(fm)));
                il.Append(il.Create(OpCodes.Ret));
                n++;
            }
        int edits = ApplyIlEdits(fixes, types);
        File.Copy(fixesPath, Path.Combine(outDir, Path.GetFileName(fixesPath)), true);
        Console.WriteLine($"fixes: {n} game methods call {Path.GetFileNameWithoutExtension(fixesPath)}, {edits} IL edits");
        return n;
    }

    // [IlEdit("Type", "Method", "pattern", ...)] on a static fix method (an attribute of that name, the fixes' own): a
    // small edit inside a game method's IL (an iterator's or async method's MoveNext when Method is one), where a whole
    // [Replaces] body would mean copying a long method. The pattern is instructions separated by ';', each an opcode
    // name (a trailing '*': any opcode starting so) and optionally an operand: a number or a string compared whole, a
    // member found in its full name ('*' around it allowed). The edit applies at the pattern's instruction At:
    //   Replace (the default): that instruction becomes a call of the fix (an ldc or a call: the fix takes and gives the
    //     same stack values); a conditional branch becomes a call of the fix (the branch's values in, bool out) and a
    //     brtrue to the same place;
    //   InsertBefore / InsertAfter: a call of the fix before or after it (the fix takes nothing and gives nothing, or
    //     takes the top value and gives one of the same type). Branches to the instruction still reach it, not the call.
    // After: a pattern found first, the search starting past it. All: every match, else the first. A pattern that
    // finds nothing fails the build (the game changed).
    static int ApplyIlEdits(AssemblyDefinition fixes, Dictionary<string, TypeDefinition> types)
    {
        var byMethod = new Dictionary<MethodDefinition, List<(MethodDefinition Fix, CustomAttribute Attr)>>();
        foreach (var ft in AllTypes(fixes.MainModule))
            foreach (var fm in ft.Methods)
                foreach (var attr in fm.CustomAttributes.Where(a => a.AttributeType.Name == "IlEditAttribute"))
                {
                    if (!fm.IsStatic) throw new InvalidOperationException("IL edit " + fm.FullName + " must be static");
                    string typeName = (string)attr.ConstructorArguments[0].Value, methodName = (string)attr.ConstructorArguments[1].Value;
                    if (!types.TryGetValue(typeName, out var t)) throw new InvalidOperationException("IL edit " + fm.FullName + ": no type " + typeName);
                    var m = t.Methods.FirstOrDefault(x => x.Name == methodName && x.HasBody)
                        ?? throw new InvalidOperationException("IL edit " + fm.FullName + ": no " + typeName + "::" + methodName);
                    var sm = m.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name is "IteratorStateMachineAttribute" or "AsyncStateMachineAttribute");
                    if (sm != null) m = ((TypeReference)sm.ConstructorArguments[0].Value).Resolve().Methods.First(x => x.Name == "MoveNext");
                    if (!byMethod.TryGetValue(m, out var list)) byMethod[m] = list = new();
                    list.Add((fm, attr));
                }
        int n = 0;
        foreach (var (m, edits) in byMethod)
        {
            // every pattern is found in the game's own IL first, then the edits are made
            var code = m.Body.Instructions.ToList();
            var plan = new List<(Instruction At, string Kind, MethodDefinition Fix)>();
            foreach (var (fix, attr) in edits)
            {
                string pattern = (string)attr.ConstructorArguments[2].Value;
                string where = $"IL edit {fix.Name} in {m.DeclaringType.FullName}::{m.Name} ({pattern})";
                int at = attr.Properties.Where(p => p.Name == "At").Select(p => (int)p.Argument.Value).FirstOrDefault();
                string kind = attr.Properties.Where(p => p.Name == "Kind").Select(p => (string)p.Argument.Value).FirstOrDefault() ?? "Replace";
                string? after = attr.Properties.Where(p => p.Name == "After").Select(p => (string)p.Argument.Value).FirstOrDefault();
                bool all = attr.Properties.Any(p => p.Name == "All" && p.Argument.Value is bool b && b);
                int from = 0;
                if (after != null)
                {
                    var a = IlMatches(code, after, 0);
                    if (a.Count == 0) throw new InvalidOperationException(where + ": After pattern not found: " + after);
                    from = a[0] + after.Split(';', StringSplitOptions.RemoveEmptyEntries).Length;
                }
                var found = IlMatches(code, pattern, from);
                if (found.Count == 0) throw new InvalidOperationException(where + ": not found");
                foreach (int i in all ? found : found.Take(1)) plan.Add((code[i + at], kind, fix));
            }
            var body = m.Body;
            var il = body.GetILProcessor();
            Mono.Cecil.Rocks.MethodBodyRocks.SimplifyMacros(body);
            foreach (var (ins, kind, fix) in plan)
            {
                string where = $"IL edit {fix.Name} at {ins} in {m.DeclaringType.FullName}::{m.Name}";
                var call = m.Module.ImportReference(fix);
                string ret = fix.ReturnType.FullName;
                switch (kind)
                {
                    case "Replace" when ins.OpCode.FlowControl == FlowControl.Cond_Branch && ins.OpCode.Code != Code.Switch:
                    {
                        int pops = ins.OpCode.Code is Code.Brtrue or Code.Brfalse ? 1 : 2;
                        if (fix.Parameters.Count != pops || ret != "System.Boolean") throw new InvalidOperationException(where + ": the fix must take " + pops + " values and give bool");
                        var target = (Instruction)ins.Operand;
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = call;
                        il.InsertAfter(ins, il.Create(OpCodes.Brtrue, target));
                        break;
                    }
                    case "Replace":
                    {
                        (int pops, string push) = ins.Operand is MethodReference mr && ins.OpCode.Code is Code.Call or Code.Callvirt
                            ? (mr.Parameters.Count + (mr.HasThis ? 1 : 0), mr.ReturnType.FullName)
                            : ins.OpCode.Code switch
                            {
                                Code.Ldc_R4 => (0, "System.Single"), Code.Ldc_R8 => (0, "System.Double"),
                                Code.Ldc_I4 => (0, "System.Int32"), Code.Ldc_I8 => (0, "System.Int64"),
                                _ => throw new InvalidOperationException(where + ": only an ldc, a call or a branch can be replaced"),
                            };
                        if (fix.Parameters.Count != pops || ret != push) throw new InvalidOperationException(where + $": the fix must take {pops} values and give {push}");
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = call;
                        break;
                    }
                    case "InsertBefore":
                    case "InsertAfter":
                    {
                        bool same = fix.Parameters.Count == 1 && fix.Parameters[0].ParameterType.FullName == ret;
                        if (!(fix.Parameters.Count == 0 && ret == "System.Void") && !same)
                            throw new InvalidOperationException(where + ": the fix must take and give nothing, or take and give one value of a type");
                        if (kind == "InsertBefore") il.InsertBefore(ins, il.Create(OpCodes.Call, call));
                        else il.InsertAfter(ins, il.Create(OpCodes.Call, call));
                        break;
                    }
                    default: throw new InvalidOperationException(where + ": no edit kind " + kind);
                }
                n++;
            }
            Mono.Cecil.Rocks.MethodBodyRocks.OptimizeMacros(body);
            Console.WriteLine($"IL edits: {m.DeclaringType.FullName}::{m.Name}: {string.Join(", ", plan.Select(p => p.Fix.Name).Distinct())}");
        }
        return n;
    }

    static List<int> IlMatches(List<Instruction> code, string pattern, int from)
    {
        var tokens = pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<int>();
        for (int i = from; i + tokens.Length <= code.Count; i++)
        {
            int k = 0;
            while (k < tokens.Length && IlTokenMatches(code[i + k], tokens[k])) k++;
            if (k == tokens.Length) found.Add(i);
        }
        return found;
    }

    static bool IlTokenMatches(Instruction ins, string token)
    {
        int sp = token.IndexOf(' ');
        string op = sp < 0 ? token : token[..sp], name = ins.OpCode.Name;
        if (op.EndsWith('*') ? !name.StartsWith(op[..^1], StringComparison.Ordinal) : name != op) return false;
        if (sp < 0) return true;
        string want = token[(sp + 1)..].Trim();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return ins.Operand switch
        {
            MemberReference mr => mr.FullName.Contains(want.Trim('*'), StringComparison.Ordinal),
            string s => s == want,
            float f => f.ToString(inv) == want,
            double d => d.ToString(inv) == want,
            int v => v.ToString(inv) == want,
            sbyte v => v.ToString(inv) == want,
            long v => v.ToString(inv) == want,
            _ => false,
        };
    }

    static int CacheEnumNames(List<AssemblyDefinition> assemblies, AssemblyDefinition engine)
    {
        var platform = engine.MainModule.GetType(EngineNamespace + ".Platform")
            ?? throw new InvalidOperationException("no Platform type in the engine");
        var name = platform.Methods.First(x => x.Name == "EnumName" && x.HasGenericParameters);
        int n = 0;
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody || !m.HasGenericParameters || m.GenericParameters.Count != 1 || m.Parameters.Count != 1 || m.HasThis) continue;
                    if (!EnumNameMethods.Any(e => e.type == t.FullName && e.method == m.Name)) continue;
                    if (m.ReturnType.FullName != "System.String" || m.Parameters[0].ParameterType != m.GenericParameters[0]) continue;
                    var call = new GenericInstanceMethod(m.Module.ImportReference(name));
                    call.GenericArguments.Add(m.GenericParameters[0]);
                    m.Body = new MethodBody(m);
                    var il = m.Body.GetILProcessor();
                    il.Append(il.Create(OpCodes.Ldarg_0));
                    il.Append(il.Create(OpCodes.Call, call));
                    il.Append(il.Create(OpCodes.Ret));
                    n++;
                }
        Console.WriteLine($"enum names: {n} methods take their names from Platform.EnumName");
        return n;
    }

    static int ReplaceCalls(List<AssemblyDefinition> assemblies, AssemblyDefinition engine)
    {
        var platform = engine.MainModule.GetType(EngineNamespace + ".Platform")
            ?? throw new InvalidOperationException("no Platform type in the engine");
        int n = 0;
        foreach (var asm in assemblies)
            foreach (var t in AllTypes(asm.MainModule))
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody) continue;
                    foreach (var ins in m.Body.Instructions)
                    {
                        // newobj of a replaced constructor becomes a call that returns the object
                        if ((ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Newobj) || !(ins.Operand is MethodReference mr)) continue;
                        if (!CallReplacements.TryGetValue(mr.FullName, out var name) && !Scoped(t, mr, out name)) continue;
                        if ((ins.OpCode == OpCodes.Newobj) != (mr.Name == ".ctor")) continue;
                        var target = platform.Methods.First(x => x.Name == name);
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = m.Module.ImportReference(target);
                        n++;
                    }
                }
        Console.WriteLine($"redirect: {n} BCL calls (PC folders, assembly loads, GC.Collect, BigInteger formats) now call Unity360.Engine.Platform");
        return n;
    }

    // ---------------------------------------------------------------- field copies

    // Instantiate copied each script's serialized fields by reflection (FieldInfo.GetValue and
    // SetValue, a box per value): slow under NativeAOT, and activation instantiates thousands.
    // Each non-generic class that is a UnityEngine.Object or [Serializable] gets
    //   static void __u360_copy(object src, object dst, object map, int depth)
    // copying the serialized fields it declares (base classes have their own), and
    //   static string __u360_fields()
    // naming them; the engine (Serialization.PlanOf) uses a copy only when those names are the
    // fields its own rules pick (Serialization.Fields), so the rules below only decide what is
    // fast. Values copied directly: primitives, enums, strings, UnityEngine structs; objects go
    // through Serialization.CloneRef (references into the copied hierarchy remapped); anything
    // else (arrays, lists, nested serializable classes, curves) through Serialization.CloneValue.
    const string CopyMethod = "__u360_copy", FieldsMethod = "__u360_fields";

    enum CopyKind { Skip, Direct, Ref, Value, Unknown }

    static void GenerateCopies(List<AssemblyDefinition> assemblies, AssemblyDefinition engine, HashSet<string> publicized)
    {
        var ser = engine.MainModule.GetType(EngineNamespace + ".Serialization")
            ?? throw new InvalidOperationException("no Serialization type in the engine");
        var cloneRef = ser.Methods.First(m => m.Name == "CloneRef");
        var cloneValue = ser.Methods.First(m => m.Name == "CloneValue");
        int types = 0, fields = 0, unknown = 0;
        foreach (var asm in assemblies)
        {
            var mod = asm.MainModule;
            MethodReference? typeFromHandle = null, refCall = null, valueCall = null;
            foreach (var t in AllTypes(mod).ToList())
            {
                if (t.Name == "<Module>" || !t.IsClass || t.IsValueType || t.IsInterface || HasGenerics(t)) continue;
                if (!IsUnityObject(t) && !t.IsSerializable) continue;
                if (t.Methods.Any(m => m.Name == CopyMethod)) continue;
                var plan = new List<(FieldDefinition f, CopyKind k)>();
                bool ok = true;
                foreach (var fd in t.Fields)
                {
                    var k = Kind(t, fd, publicized);
                    if (k == CopyKind.Unknown) { ok = false; break; }
                    if (k != CopyKind.Skip) plan.Add((fd, k));
                }
                if (!ok) { unknown++; continue; }
                if (plan.Count == 0) continue;
                typeFromHandle ??= TypeFromHandle(mod);
                refCall ??= mod.ImportReference(cloneRef);
                valueCall ??= mod.ImportReference(cloneValue);

                var copy = new MethodDefinition(CopyMethod, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mod.TypeSystem.Void);
                copy.Parameters.Add(new ParameterDefinition("src", ParameterAttributes.None, mod.TypeSystem.Object));
                copy.Parameters.Add(new ParameterDefinition("dst", ParameterAttributes.None, mod.TypeSystem.Object));
                copy.Parameters.Add(new ParameterDefinition("map", ParameterAttributes.None, mod.TypeSystem.Object));
                copy.Parameters.Add(new ParameterDefinition("depth", ParameterAttributes.None, mod.TypeSystem.Int32));
                var s = new VariableDefinition(t);
                var d = new VariableDefinition(t);
                copy.Body.Variables.Add(s);
                copy.Body.Variables.Add(d);
                copy.Body.InitLocals = true;
                var il = copy.Body.GetILProcessor();
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, t); il.Emit(OpCodes.Stloc, s);
                il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Castclass, t); il.Emit(OpCodes.Stloc, d);
                foreach (var (fd, k) in plan)
                {
                    il.Emit(OpCodes.Ldloc, d);
                    il.Emit(OpCodes.Ldloc, s);
                    il.Emit(OpCodes.Ldfld, fd);
                    if (k == CopyKind.Ref)
                    {
                        il.Emit(OpCodes.Ldarg_2);
                        il.Emit(OpCodes.Call, refCall);
                        il.Emit(OpCodes.Castclass, fd.FieldType);
                    }
                    else if (k == CopyKind.Value)
                    {
                        if (fd.FieldType.IsValueType) il.Emit(OpCodes.Box, fd.FieldType);
                        il.Emit(OpCodes.Ldtoken, fd.FieldType);
                        il.Emit(OpCodes.Call, typeFromHandle);
                        il.Emit(OpCodes.Ldarg_2);
                        il.Emit(OpCodes.Ldarg_3);
                        il.Emit(OpCodes.Call, valueCall);
                        il.Emit(fd.FieldType.IsValueType ? OpCodes.Unbox_Any : OpCodes.Castclass, fd.FieldType);
                    }
                    il.Emit(OpCodes.Stfld, fd);
                }
                il.Emit(OpCodes.Ret);
                t.Methods.Add(copy);

                var names = new MethodDefinition(FieldsMethod, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mod.TypeSystem.String);
                var nil = names.Body.GetILProcessor();
                nil.Emit(OpCodes.Ldstr, string.Join(",", plan.Select(p => p.f.Name)));
                nil.Emit(OpCodes.Ret);
                t.Methods.Add(names);
                types++;
                fields += plan.Count;
            }
        }
        Console.WriteLine($"redirect: field copies for {types} classes ({fields} fields); {unknown} classes left to reflection (a field type not classified here)");
    }

    // ---------------------------------------------------------------- message thunks

    // The engine called each behaviour's messages through a delegate it made for that object
    // (MethodInfo.CreateDelegate, a reflection call per object and message: thousands as a scene
    // activates). Each Unity message a non-generic MonoBehaviour class declares gets
    //   static void __u360_m_<name>_<kind>(object self, object arg)
    // calling it on self (callvirt, as the delegate did); kind 0 takes no argument, C a Collider2D,
    // K a Collision2D. The engine (Behaviours.Thunk) makes one delegate per method, for all objects.
    static readonly HashSet<string> NoArgMessages = new(StringComparer.Ordinal)
    {
        "Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnEnable", "OnDisable", "OnDestroy",
        "OnApplicationQuit", "OnBecameVisible", "OnBecameInvisible", "OnWillRenderObject",
    };
    static readonly HashSet<string> ColliderMessages = new(StringComparer.Ordinal) { "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D" };
    static readonly HashSet<string> CollisionMessages = new(StringComparer.Ordinal) { "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D" };
    static readonly HashSet<string> Collider3DMessages = new(StringComparer.Ordinal) { "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" };

    static bool IsMonoBehaviour(TypeDefinition t)
    {
        for (var c = t; c != null;)
        {
            if (c.FullName == "UnityEngine.MonoBehaviour") return true;
            if (c.BaseType == null || c.BaseType.FullName == "System.Object") return false;
            c = TryResolve(c.BaseType);
        }
        return false;
    }

    static void GenerateThunks(List<AssemblyDefinition> assemblies)
    {
        int n = 0;
        foreach (var asm in assemblies)
        {
            var mod = asm.MainModule;
            foreach (var t in AllTypes(mod).ToList())
            {
                if (t.Name == "<Module>" || !t.IsClass || t.IsValueType || HasGenerics(t) || !IsMonoBehaviour(t)) continue;
                foreach (var m in t.Methods.ToList())
                {
                    if (m.IsStatic || m.HasGenericParameters || m.ReturnType.MetadataType != MetadataType.Void) continue;
                    string? kind = null;
                    if (m.Parameters.Count == 0 && NoArgMessages.Contains(m.Name)) kind = "0";
                    else if (m.Parameters.Count == 1 && ColliderMessages.Contains(m.Name) && m.Parameters[0].ParameterType.FullName == "UnityEngine.Collider2D") kind = "C";
                    else if (m.Parameters.Count == 1 && CollisionMessages.Contains(m.Name) && m.Parameters[0].ParameterType.FullName == "UnityEngine.Collision2D") kind = "K";
                    else if (m.Parameters.Count == 1 && Collider3DMessages.Contains(m.Name) && m.Parameters[0].ParameterType.FullName == "UnityEngine.Collider") kind = "D";
                    if (kind == null) continue;
                    string name = "__u360_m_" + m.Name + "_" + kind;
                    if (t.Methods.Any(x => x.Name == name)) continue;
                    var th = new MethodDefinition(name, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mod.TypeSystem.Void);
                    th.Parameters.Add(new ParameterDefinition("self", ParameterAttributes.None, mod.TypeSystem.Object));
                    th.Parameters.Add(new ParameterDefinition("arg", ParameterAttributes.None, mod.TypeSystem.Object));
                    var il = th.Body.GetILProcessor();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, t);
                    if (kind != "0")
                    {
                        il.Emit(OpCodes.Ldarg_1);
                        il.Emit(OpCodes.Isinst, m.Parameters[0].ParameterType);
                    }
                    il.Emit(OpCodes.Callvirt, m);
                    il.Emit(OpCodes.Ret);
                    t.Methods.Add(th);
                    n++;
                }
            }
        }
        Console.WriteLine($"redirect: {n} message thunks");
    }

    /// <summary>A name MessageSet.Find may look up: Unity's messages are these five and On*.</summary>
    static bool MessageLike(string name) =>
        name.StartsWith("On", StringComparison.Ordinal) || name == "Awake" || name == "Start" || name == "Update" || name == "FixedUpdate" || name == "LateUpdate";

    // Each assembly's MonoBehaviour classes and the message-like instance methods each declares (__U360Messages.Types()
    // and .Names(), '|'-separated): MessageSet.Find asks reflection only about a class that declares the name. It asked
    // for 25 names on every class of every behaviour's chain, each a pass over the class's methods in NativeAOT's
    // metadata: 11% of the room's build in host_native samples.
    static void GenerateMessageIndex(List<AssemblyDefinition> assemblies)
    {
        int classes = 0, files = 0;
        foreach (var asm in assemblies)
        {
            var mod = asm.MainModule;
            if (mod.GetType("__U360Messages") != null) continue;
            var list = new List<(TypeDefinition t, string names)>();
            foreach (var t in AllTypes(mod))
            {
                if (t.Name == "<Module>" || !t.IsClass || t.IsValueType || HasGenerics(t) || !IsMonoBehaviour(t)) continue;
                var names = t.Methods.Where(m => !m.IsStatic && MessageLike(m.Name)).Select(m => m.Name).Distinct().OrderBy(x => x, StringComparer.Ordinal);
                list.Add((t, string.Join("|", names)));
            }
            if (list.Count == 0) continue;
            var core = mod.TypeSystem.CoreLibrary;
            var typeRef = new TypeReference("System", "Type", mod, core);
            var handleRef = new TypeReference("System", "RuntimeTypeHandle", mod, core) { IsValueType = true };
            var fromHandle = new MethodReference("GetTypeFromHandle", typeRef, typeRef) { HasThis = false };
            fromHandle.Parameters.Add(new ParameterDefinition(handleRef));
            var reg = new TypeDefinition("", "__U360Messages", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.Class
                | TypeAttributes.BeforeFieldInit, mod.TypeSystem.Object);
            var types = new MethodDefinition("Types", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, new ArrayType(typeRef));
            var il = types.Body.GetILProcessor();
            il.Emit(OpCodes.Ldc_I4, list.Count);
            il.Emit(OpCodes.Newarr, typeRef);
            for (int i = 0; i < list.Count; i++)
            {
                il.Emit(OpCodes.Dup);
                il.Emit(OpCodes.Ldc_I4, i);
                il.Emit(OpCodes.Ldtoken, list[i].t);
                il.Emit(OpCodes.Call, fromHandle);
                il.Emit(OpCodes.Stelem_Ref);
            }
            il.Emit(OpCodes.Ret);
            var namesM = new MethodDefinition("Names", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, new ArrayType(mod.TypeSystem.String));
            il = namesM.Body.GetILProcessor();
            il.Emit(OpCodes.Ldc_I4, list.Count);
            il.Emit(OpCodes.Newarr, mod.TypeSystem.String);
            for (int i = 0; i < list.Count; i++)
            {
                il.Emit(OpCodes.Dup);
                il.Emit(OpCodes.Ldc_I4, i);
                il.Emit(OpCodes.Ldstr, list[i].names);
                il.Emit(OpCodes.Stelem_Ref);
            }
            il.Emit(OpCodes.Ret);
            reg.Methods.Add(types);
            reg.Methods.Add(namesM);
            mod.Types.Add(reg);
            classes += list.Count;
            files++;
        }
        Console.WriteLine($"redirect: message index of {classes} classes in {files} assemblies");
    }

    static bool HasGenerics(TypeDefinition t)
    {
        for (var c = t; c != null; c = c.DeclaringType) if (c.HasGenericParameters) return true;
        return false;
    }

    static TypeDefinition? TryResolve(TypeReference t)
    {
        try { return t.Resolve(); } catch (AssemblyResolutionException) { return null; }
    }

    static bool IsUnityObject(TypeDefinition t)
    {
        for (var c = t; c != null;)
        {
            if (c.FullName == "UnityEngine.Object") return true;
            if (c.BaseType == null || c.BaseType.FullName == "System.Object") return false;
            c = TryResolve(c.BaseType);
        }
        return false;
    }

    // The namespace reflection gives a nested type: its outermost declaring type's.
    static string NamespaceOf(TypeReference t)
    {
        while (t.DeclaringType != null) t = t.DeclaringType;
        return t.Namespace;
    }

    // Serialization.IsSerialized, then what the copy does with the field.
    static CopyKind Kind(TypeDefinition owner, FieldDefinition fd, HashSet<string> publicized)
    {
        if (fd.IsStatic || fd.IsInitOnly || fd.IsLiteral || fd.IsNotSerialized) return CopyKind.Skip;
        bool wasPublic = fd.IsPublic && !publicized.Contains(owner.FullName.Replace('/', '+') + "::" + fd.Name);
        if (!wasPublic && !fd.CustomAttributes.Any(a => a.AttributeType.FullName == "UnityEngine.SerializeField")) return CopyKind.Skip;
        var s = Serializable(fd.FieldType);
        if (s == null) return CopyKind.Unknown;
        if (s == false) return CopyKind.Skip;
        var ft = fd.FieldType;
        if (IsPrimitiveOrString(ft)) return CopyKind.Direct;
        if (ft is not ArrayType && ft is not GenericInstanceType)
        {
            var td = TryResolve(ft);
            if (td == null) return CopyKind.Unknown;
            if (td.IsEnum) return CopyKind.Direct;
            if (IsUnityObject(td)) return CopyKind.Ref;
            if (ft.IsValueType && NamespaceOf(ft) == "UnityEngine") return CopyKind.Direct;
        }
        return CopyKind.Value;
    }

    static bool IsPrimitiveOrString(TypeReference t) => t.MetadataType switch
    {
        MetadataType.Boolean or MetadataType.Char or MetadataType.SByte or MetadataType.Byte or MetadataType.Int16 or MetadataType.UInt16
            or MetadataType.Int32 or MetadataType.UInt32 or MetadataType.Int64 or MetadataType.UInt64 or MetadataType.Single
            or MetadataType.Double or MetadataType.String => true,
        _ => false,
    };

    // Serialization.IsSerializableType: true, false, or null when a type can't be looked at here.
    static bool? Serializable(TypeReference t)
    {
        if (t.MetadataType == MetadataType.IntPtr || t.MetadataType == MetadataType.UIntPtr) return false;
        if (IsPrimitiveOrString(t)) return true;
        if (t.MetadataType == MetadataType.Object) return false;
        if (t.IsGenericParameter || t.IsPointer || t.IsByReference || t.IsFunctionPointer) return null;
        if (t is ArrayType at) return at.Rank != 1 ? false : ElementSerializable(at.ElementType);
        if (t is GenericInstanceType gi)
        {
            if (gi.ElementType.FullName == "System.Collections.Generic.List`1") return ElementSerializable(gi.GenericArguments[0]);
            var gtd = TryResolve(gi.ElementType);
            if (gtd == null) return null;
            if (IsUnityObject(gtd)) return true;
            // Unity 2020.1+: [Serializable] generic classes and structs (not the class libraries' own)
            if (gtd.Namespace == "System" || gtd.Namespace.StartsWith("System.", StringComparison.Ordinal)) return false;
            return !gtd.IsAbstract && !gtd.IsInterface && gtd.IsSerializable;
        }
        if (t.FullName is "UnityEngine.AnimationCurve" or "UnityEngine.Gradient" or "UnityEngine.RectOffset") return true;
        var td = TryResolve(t);
        if (td == null) return null;
        if (td.IsEnum) return true;
        if (IsUnityObject(td)) return true;
        for (var c = td; c != null;)
        {
            if (c.BaseType == null) break;
            if (c.BaseType.FullName is "System.Delegate" or "System.MulticastDelegate") return false;
            if (c.BaseType.FullName == "System.Object" || c.BaseType.FullName == "System.ValueType") break;
            c = TryResolve(c.BaseType);
            if (c == null) return null;
        }
        if (td.IsValueType && NamespaceOf(td) == "UnityEngine") return true;
        if (td.HasGenericParameters || td.IsAbstract || td.IsInterface) return false;
        var tns = NamespaceOf(td);
        if (tns == "System" || tns.StartsWith("System.", StringComparison.Ordinal)) return false;
        return td.IsSerializable;
    }

    static bool? ElementSerializable(TypeReference e)
    {
        if (e is ArrayType) return false;
        if (e is GenericInstanceType gi && gi.ElementType.FullName == "System.Collections.Generic.List`1") return false;
        return Serializable(e);
    }

    // Type.GetTypeFromHandle from the module's own core library.
    static MethodReference TypeFromHandle(ModuleDefinition mod)
    {
        var type = new TypeReference("System", "Type", mod, mod.TypeSystem.CoreLibrary);
        var handle = new TypeReference("System", "RuntimeTypeHandle", mod, mod.TypeSystem.CoreLibrary, true);
        var m = new MethodReference("GetTypeFromHandle", type, type) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(handle));
        return m;
    }

    // Ldarg with an index the ILProcessor understands: 'this' is the method
    // body's ThisParameter, the rest are ParameterDefinitions.
    static ParameterDefinition ArgAt(MethodDefinition m, int i)
    {
        if (m.HasThis) return i == 0 ? m.Body.ThisParameter : m.Parameters[i - 1];
        return m.Parameters[i];
    }
}
