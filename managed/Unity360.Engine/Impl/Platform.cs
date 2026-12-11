using System;
using System.Collections.Generic;
using System.IO;

namespace Unity360.Engine
{
    /// <summary>
    /// The port's own folders. Game code that asks the BCL for the PC's
    /// special folders (the installed game keeps its saves under
    /// %APPDATA%\Cuphead) is patched to ask here instead, so the port never
    /// reads or writes the installed game's saves.
    /// </summary>
    public static class Platform
    {
        /// <summary>
        /// UnityEngine.Object.GetName (the patcher's engine body replacements): Unity's checks (a destroyed or never made
        /// object throws as there), then the engine object's own name string, where Unity's binding copied it out to native
        /// memory and made a new string of the copy at each ask.
        /// </summary>
        public static string ObjectGetName(UnityEngine.Object obj)
        {
            IntPtr p = obj.m_CachedPtr;
            if (p == IntPtr.Zero) throw new NullReferenceException();
            return Objects.At(p)?.Name ?? "";
        }

        /// <summary>
        /// Component.gameObject, Component.transform and Renderer.GetSharedMaterial (the patcher's engine body replacements):
        /// Unity's null check, then the engine record's object, where the binding turned the answer into a GCHandle and
        /// back (Objects.Ret, then Unmarshal's GCHandle.Target and cast) at each ask. Same answers: a destroyed object
        /// (m_CachedPtr 0, its handle freed) is null either way. Symbols ask gameObject each frame and every charm its
        /// material twice (MaterialRefresh): 5% of a jackpot frame's samples on host_native_lhs (rp21).
        /// </summary>
        public static UnityEngine.GameObject ComponentGameObject(UnityEngine.Component c)
        {
            IntPtr p = c.m_CachedPtr;
            if (p == IntPtr.Zero) throw new NullReferenceException();
            var go = (Objects.At(p) as NComponent)?.GameObject;
            return go == null || go.Destroyed ? null : (UnityEngine.GameObject)go.Managed;
        }

        public static UnityEngine.Transform ComponentTransform(UnityEngine.Component c)
        {
            IntPtr p = c.m_CachedPtr;
            if (p == IntPtr.Zero) throw new NullReferenceException();
            var tr = (Objects.At(p) as NComponent)?.GameObject.Transform;
            return tr == null || tr.Destroyed ? null : (UnityEngine.Transform)tr.Managed;
        }

        public static UnityEngine.Material RendererSharedMaterial(UnityEngine.Renderer r)
        {
            IntPtr p = r.m_CachedPtr;
            if (p == IntPtr.Zero) throw new NullReferenceException();
            var mats = (Objects.At(p) as NRenderer)?.Materials;
            if (mats == null || mats.Length == 0) return null;
            var m = mats[0];
            return (object)m == null || m.m_CachedPtr == IntPtr.Zero ? null : m;
        }

        /// <summary>
        /// Quick Outline's Outline.SmoothNormals (the patcher's body replacements): each vertex's normal averaged with
        /// those of the vertices at the same position (Vector3.Equals, as LINQ's GroupBy compared them), summed in the
        /// same order, without a box and an enumerator per vertex. A mesh without normals throws as the original did.
        /// </summary>
        public static List<UnityEngine.Vector3> SmoothNormals(UnityEngine.Mesh mesh)
        {
            var verts = mesh.vertices;
            var list = new List<UnityEngine.Vector3>(mesh.normals);
            int n = verts.Length;
            var groupOf = new Dictionary<UnityEngine.Vector3, int>(n);
            var first = new List<int>();
            var last = new List<int>();
            var count = new List<int>();
            var next = new int[n];
            for (int i = 0; i < n; i++)
            {
                next[i] = -1;
                if (groupOf.TryGetValue(verts[i], out int g))
                {
                    next[last[g]] = i;
                    last[g] = i;
                    count[g]++;
                }
                else
                {
                    groupOf[verts[i]] = first.Count;
                    first.Add(i); last.Add(i); count.Add(1);
                }
            }
            for (int g = 0; g < first.Count; g++)
            {
                if (count[g] == 1) continue;
                var sum = UnityEngine.Vector3.zero;
                for (int i = first[g]; i >= 0; i = next[i]) sum += list[i];
                sum.Normalize();
                for (int i = first[g]; i >= 0; i = next[i]) list[i] = sum;
            }
            if (checkSmooth) CheckSmooth(mesh, verts, list);
            return list;
        }

        /// <summary>U360_CHECK_SMOOTH=1: each SmoothNormals answer compared with the original's LINQ grouping.</summary>
        static readonly bool checkSmooth = Environment.GetEnvironmentVariable("U360_CHECK_SMOOTH") == "1";

        static void CheckSmooth(UnityEngine.Mesh mesh, UnityEngine.Vector3[] verts, List<UnityEngine.Vector3> got)
        {
            var groups = System.Linq.Enumerable.GroupBy(System.Linq.Enumerable.Select(verts, (v, i) => new KeyValuePair<UnityEngine.Vector3, int>(v, i)), p => p.Key);
            var want = new List<UnityEngine.Vector3>(mesh.normals);
            foreach (var item in groups)
            {
                if (System.Linq.Enumerable.Count(item) == 1) continue;
                var zero = UnityEngine.Vector3.zero;
                foreach (var p in item) zero += want[p.Value];
                zero.Normalize();
                foreach (var p in item) want[p.Value] = zero;
            }
            int bad = 0;
            for (int i = 0; i < want.Count; i++) if (!want[i].Equals(got[i])) bad++;
            Log.Line($"SMOOTH {mesh.name}: {verts.Length} vertices, {(bad == 0 && want.Count == got.Count ? "same" : bad + " differ")}");
        }

        /// <summary>A value's ToString, worked out once a value (the patcher's CacheEnumNames: CloverPit's EnumEntryToString).</summary>
        public static string EnumName<T>(T value) => EnumNames<T>.Of(value);

        static class EnumNames<T>
        {
            // No lock: game code runs on the game thread only, and a lock here (a thread-static lookup to take it in
            // the console's translated code) was 5% of the room's frame in host_native samples.
            static readonly Dictionary<T, string> names = new Dictionary<T, string>();
            // An int-sized enum's names by value in an array: the dictionary's enum-keyed lookup was 10% of a slot frame
            // with many charms (rp13: GameplayData._EnsurePowerupDataArray names all 205 charms on every charm's
            // MaterialRefresh/MaterialColorReset, each frame).
            static readonly bool byValue = typeof(T).IsEnum && System.Runtime.CompilerServices.Unsafe.SizeOf<T>() == 4;
            static string[] byIndex = Array.Empty<string>();
            public static string Of(T value)
            {
                if (byValue)
                {
                    int i = System.Runtime.CompilerServices.Unsafe.As<T, int>(ref value);
                    if ((uint)i < (uint)byIndex.Length && byIndex[i] is string known) return known;
                    if ((uint)i < 4096u)
                    {
                        if (i >= byIndex.Length) Array.Resize(ref byIndex, Math.Max(i + 1, Math.Max(16, byIndex.Length * 2)));
                        return byIndex[i] = value.ToString();
                    }
                }
                if (!names.TryGetValue(value, out var s)) names[value] = s = value?.ToString();
                return s;
            }
        }

        /// <summary>Root of the port's saves and settings; set by the host before the game starts.</summary>
        public static string SaveRoot;

        public static string GetFolderPath(Environment.SpecialFolder folder)
        {
            if (string.IsNullOrEmpty(SaveRoot)) throw new InvalidOperationException("Platform.SaveRoot is not set");
            string dir = Path.Combine(SaveRoot, folder.ToString());
            Directory.CreateDirectory(dir);
            Guard(dir);
            return dir;
        }

        /// <summary>Where Assembly.Load(byte[]) payloads are written the first time they are seen (build input).</summary>
        public static string AssemblyDumpDir;

        /// <summary>
        /// Assembly.Load(byte[]) from game code (Rewired's platform library,
        /// decrypted at run time). The patched copy built from an earlier dump
        /// is loaded by name; without one the payload is dumped for the build
        /// and loaded as is (its native calls are then unpatched).
        /// </summary>
        public static System.Reflection.Assembly LoadAssembly(byte[] raw)
        {
            Log.Line("PLATFORM Assembly.Load(byte[" + (raw?.Length ?? -1) + "])");
            string name;
            using (var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(raw)))
                name = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe).GetString(
                    System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe).GetAssemblyDefinition().Name);
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name && !a.IsDynamic && a.Location.Length > 0) return a;
            // The patched copy ships next to the player (JIT) or is compiled in (AOT).
            string local = Path.Combine(AppContext.BaseDirectory, name + ".dll");
            if (File.Exists(local)) return System.Reflection.Assembly.LoadFrom(local);
            try { return System.Reflection.Assembly.Load(new System.Reflection.AssemblyName(name)); }
            catch (FileNotFoundException) { }
            if (AssemblyDumpDir != null)
            {
                Directory.CreateDirectory(AssemblyDumpDir);
                File.WriteAllBytes(Path.Combine(AssemblyDumpDir, name + ".dll"), raw);
                Log.Line("PLATFORM dumped " + name + " (" + raw.Length + " bytes) for the build; loaded unpatched this run");
            }
            return System.Reflection.Assembly.Load(raw);
        }

        public static string GetFolderPathOption(Environment.SpecialFolder folder, Environment.SpecialFolderOption option) => GetFolderPath(folder);

        static System.Reflection.Assembly[] gameAssemblies;
        static readonly System.Collections.Generic.Dictionary<System.Reflection.Assembly, Type[]> assemblyTypes =
            new System.Collections.Generic.Dictionary<System.Reflection.Assembly, Type[]>();

        /// <summary>
        /// AppDomain.GetAssemblies() in TextAnimator's effect database (Febucci.UI.Core.TAnimBuilder, the patcher's
        /// scoped replacements): the game's own assemblies, where every effect class is. Its scan of every assembly's
        /// types, the runtime's too, twice, was 45% of the boot on PC.
        /// </summary>
        public static System.Reflection.Assembly[] GameAssemblies(AppDomain domain)
        {
            if (gameAssemblies != null) return gameAssemblies;
            var list = new System.Collections.Generic.List<System.Reflection.Assembly>();
            foreach (var a in domain.GetAssemblies())
            {
                var n = a.GetName().Name;
                if (n != null && n.StartsWith("Assembly-CSharp", StringComparison.Ordinal)) list.Add(a);
            }
            return gameAssemblies = list.ToArray();
        }

        static System.Reflection.Assembly[] postProcessAssemblies;

        /// <summary>
        /// AppDomain.GetAssemblies() in PPv2's RuntimeUtilities.GetAllAssemblyTypes (the patcher's scoped replacements),
        /// which PostProcessManager scans for PostProcessEffectSettings classes when the first volume wakes: the
        /// game's assemblies and PPv2's own, the only ones that name that class. Its scan of every type of every
        /// assembly took 296 ms of the PC's boot (JIT).
        /// </summary>
        public static System.Reflection.Assembly[] PostProcessAssemblies(AppDomain domain)
        {
            if (postProcessAssemblies != null) return postProcessAssemblies;
            var list = new System.Collections.Generic.List<System.Reflection.Assembly>(GameAssemblies(domain));
            foreach (var a in domain.GetAssemblies())
                if (a.GetName().Name == "Unity.Postprocessing.Runtime") list.Add(a);
            return postProcessAssemblies = list.ToArray();
        }

        /// <summary>Assembly.GetTypes() in the same scans: worked out once an assembly.</summary>
        public static Type[] TypesOf(System.Reflection.Assembly a)
        {
            if (!assemblyTypes.TryGetValue(a, out var t)) assemblyTypes[a] = t = a.GetTypes();
            return t;
        }

        static readonly System.Collections.Generic.Dictionary<System.Reflection.MemberInfo, int> tokens =
            new System.Collections.Generic.Dictionary<System.Reflection.MemberInfo, int>();

        /// <summary>
        /// MemberInfo.MetadataToken in game code (NativeAOT keeps none): an order that stands in for it, the same
        /// on PC and console: the declaring type's depth below object (base classes' members first), then the
        /// member's place among the members of its kind the type declares (declaration order, as tokens are).
        /// </summary>
        public static int MetadataToken(System.Reflection.MemberInfo m)
        {
            if (m == null) throw new NullReferenceException();
            if (tokens.TryGetValue(m, out int tok)) return tok;
            var t = m.DeclaringType;
            int depth = 0;
            for (var b = t; b != null; b = b.BaseType) depth++;
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
            System.Reflection.MemberInfo[] members = t == null ? Array.Empty<System.Reflection.MemberInfo>()
                : m is System.Reflection.FieldInfo ? t.GetFields(all)
                : m is System.Reflection.PropertyInfo ? t.GetProperties(all)
                : m is System.Reflection.MethodBase ? (System.Reflection.MemberInfo[])t.GetMethods(all)
                : t.GetMembers(all);
            int at = 0;
            for (; at < members.Length; at++)
                if (members[at].Name == m.Name && members[at].MemberType == m.MemberType) break;
            tok = (depth << 16) | (at & 0xFFFF);
            tokens[m] = tok;
            return tok;
        }

        /// <summary>
        /// A full collection that compacts, the large object heap too: the loads' and unloads' collections. The console's
        /// runtime compacted the large object heap in every full collection (DOTNET_GCLOHCompact=1) until rp21, which made
        /// each full collection compact the small object heap as well (a round's end trim too: 1.4 s); the loads keep that.
        /// </summary>
        public static void FullCollect()
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
        }

        /// <summary>
        /// The game's GC.Collect(): nothing. Unity's collector made it cheap; here a full collection
        /// of a ~100 MB heap pauses the console for about half a second, and the game asks for one each
        /// time the pause or equip menu opens and at every load's start (where AssetUnload's pass, a
        /// few frames later with the old scene gone, collects anyway).
        /// </summary>
        public static void GameCollect() { }

        /// <summary>
        /// Game code's BigInteger.ToString(format) (the patcher's call replacements). An exponent format ("E4": CloverPit's
        /// ToStringSmart past 999,999,999,999) of a number of 4,096 bits or more is worked out from its top 64 bits and its
        /// length: .NET formats every digit first, O(digits^2) (a 1.7-million-digit number: 63 s on the PC, the 10-30 s
        /// freezes deep in a run that CloverPlusPlus fixes, far worse on Xenon), this 0.2 ms. The same text as .NET's for
        /// 2,700 random numbers of 13 to 6,000 digits; smaller numbers and other formats go to .NET.
        /// </summary>
        public static string BigIntegerToString(ref System.Numerics.BigInteger n, string format)
        {
            if (format == null || format.Length < 1 || (format[0] != 'E' && format[0] != 'e') || n.IsZero) return n.ToString(format);
            var abs = System.Numerics.BigInteger.Abs(n);
            long bits = (long)abs.GetBitLength();
            if (bits < 4096) return n.ToString(format);
            int prec = format.Length > 1 && int.TryParse(format.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int p) ? p : 6;
            if (prec > 15) return n.ToString(format);   // past a double's digits: .NET's
            long shift = bits - 64;
            ulong top = (ulong)(abs >> (int)Math.Min(shift, int.MaxValue));
            double log10 = Math.Log10(top) + shift * 0.30102999566398119521;
            long e = (long)Math.Floor(log10);
            double mant = Math.Pow(10, log10 - e), scale = Math.Pow(10, prec);
            double m = Math.Round(mant * scale, MidpointRounding.AwayFromZero) / scale;
            if (m >= 10) { m /= 10; e++; }
            if (m < 1) { m *= 10; e--; }
            var nfi = System.Globalization.NumberFormatInfo.CurrentInfo;
            string s = m.ToString("F" + prec, nfi) + format[0] + (e >= 0 ? nfi.PositiveSign : nfi.NegativeSign) + Math.Abs(e).ToString("D3", nfi);
            return n.Sign < 0 ? nfi.NegativeSign + s : s;
        }

        // ---- the game's save (PlayerData.Save: at every death, win and map event) ----
        // On the console a death's frame took 150-270 ms (the forty-first run: update 80-140 of it): the save builds
        // an XmlSerializer for Dialoguer's variables each time (the type's mapping worked out by reflection, 43
        // floats written), then opens and writes its file on the drive, all in the frame the player dies in.

        // U360_SAVE_PLAIN=1: the save as the game wrote it (a serializer each time, the file written in the frame): a PC
        // measure of what the rest saves.
        static readonly bool savePlain = Environment.GetEnvironmentVariable("U360_SAVE_PLAIN") == "1";

        static readonly System.Collections.Generic.Dictionary<Type, System.Xml.Serialization.XmlSerializer> xmlSerializers =
            new System.Collections.Generic.Dictionary<Type, System.Xml.Serialization.XmlSerializer>();

        /// <summary>The game's new XmlSerializer(type): one per type, kept (they hold no state between calls).</summary>
        public static System.Xml.Serialization.XmlSerializer XmlSerializerFor(Type type)
        {
            if (savePlain) return new System.Xml.Serialization.XmlSerializer(type);
            if (!xmlSerializers.TryGetValue(type, out var s)) xmlSerializers[type] = s = new System.Xml.Serialization.XmlSerializer(type);
            return s;
        }

        static string dialoguerKey, dialoguerXml;
        static System.Reflection.FieldInfo dialoguerBools, dialoguerFloats, dialoguerStrings;
        static Type dialoguerType;
        static bool dialoguerKnown;

        /// <summary>
        /// The game's XmlSerializer.Serialize(TextWriter, object). Dialoguer's variables (what every save writes)
        /// come out as the text the serializer gave for the same values last time; anything else, and any change,
        /// goes through the serializer as before, so the text is always its own.
        /// </summary>
        public static void XmlSerialize(System.Xml.Serialization.XmlSerializer serializer, TextWriter writer, object o)
        {
            if (!savePlain && o != null && writer is StringWriter && o.GetType().FullName == "DialoguerCore.DialoguerGlobalVariables")
            {
                string key = DialoguerKey(o);
                if (key != null)
                {
                    if (key != dialoguerKey)
                    {
                        var sw = new StringWriter();
                        serializer.Serialize(sw, o);
                        dialoguerXml = sw.ToString();
                        dialoguerKey = key;
                    }
                    writer.Write(dialoguerXml);
                    return;
                }
            }
            serializer.Serialize(writer, o);
        }

        /// <summary>Every value of Dialoguer's variables in one string (null if the class is not the one known).</summary>
        static string DialoguerKey(object o)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var t = o.GetType();
            if (dialoguerType != t)
            {
                dialoguerType = t;
                dialoguerBools = t.GetField("booleans", all); dialoguerFloats = t.GetField("floats", all); dialoguerStrings = t.GetField("strings", all);
                dialoguerKnown = dialoguerBools != null && dialoguerFloats != null && dialoguerStrings != null && t.GetFields(all).Length == 3;
                dialoguerKey = null;
            }
            if (!dialoguerKnown) return null;
            var sb = new System.Text.StringBuilder(512);
            if (dialoguerBools.GetValue(o) is System.Collections.Generic.List<bool> bools) { foreach (bool b in bools) sb.Append(b ? '1' : '0'); sb.Append('|'); }
            else sb.Append("-|");
            if (dialoguerFloats.GetValue(o) is System.Collections.Generic.List<float> floats) { foreach (float v in floats) sb.Append(BitConverter.SingleToInt32Bits(v).ToString("x")).Append(','); sb.Append('|'); }
            else sb.Append("-|");
            if (dialoguerStrings.GetValue(o) is System.Collections.Generic.List<string> strings)
                foreach (string v in strings) { if (v == null) sb.Append("n,"); else sb.Append(v.Length).Append(':').Append(v).Append(','); }
            else sb.Append('-');
            return sb.ToString();
        }

        /// <summary>
        /// The host's way of writing a whole file without holding the game up (the console: its bytes copied and
        /// written by another thread; a read of the file waits for it). Null, or false from it (the host could not
        /// write the last one): written here, through the runtime's files as the game always did.
        /// </summary>
        public static Func<string, byte[], int, bool> WriteFileLater;

        /// <summary>
        /// The game's new StreamWriter(path) (its save files): the text gathers in memory and the whole file is
        /// written when the writer closes, by the host where it can (WriteFileLater).
        /// </summary>
        public static StreamWriter FileWriter(string path) => new StreamWriter(new WholeFileStream(path));

        static byte[] writeAllBuf;
        /// <summary>Saves timed (SAVE line): the last game save's JSON, cipher and hand-over, for the console's log.</summary>
        public static double LastWriteMs;
        /// <summary>
        /// The game's File.Copy(from, to) (CloverPit's save backup at every launch, PlatformMaster): read here, the copy
        /// handed whole to the host to write (WriteFileLater) as File.WriteAllText's are. As File.Copy, an existing
        /// destination is an IOException (the game moves the older backups away first).
        /// </summary>
        public static void CopyFile(string sourceFileName, string destFileName)
        {
            if (WriteFileLater == null || savePlain || sourceFileName == null || destFileName == null) { File.Copy(sourceFileName, destFileName); return; }
            if (File.Exists(destFileName)) throw new IOException("The file '" + destFileName + "' already exists.");
            byte[] bytes = File.ReadAllBytes(sourceFileName);
            if (!WriteFileLater(Path.GetFullPath(destFileName), bytes, bytes.Length)) File.WriteAllBytes(destFileName, bytes);
        }

        /// <summary>
        /// The game's File.WriteAllText(path, text) (CloverPit's saves, Data.SaveGame through PlatformDataMaster): the
        /// text as UTF-8 without a byte order mark, as File.WriteAllText writes it, handed whole to the host
        /// (WriteFileLater: on the console another thread writes it; opening it again waits for that). The console's
        /// USB writes of each 150 KB save were part of a ~500 ms stall at every save: starting the slot, the phone, the
        /// deadline's coin, the round's end (rp15).
        /// </summary>
        public static void WriteAllText(string path, string contents)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                if (WriteFileLater != null && !savePlain && path != null)
                {
                    contents ??= "";
                    var enc = new System.Text.UTF8Encoding(false);
                    int max = enc.GetMaxByteCount(contents.Length);
                    if (writeAllBuf == null || writeAllBuf.Length < max) writeAllBuf = new byte[Math.Max(max, 64 * 1024)];
                    int n = enc.GetBytes(contents, 0, contents.Length, writeAllBuf, 0);
                    if (WriteFileLater(Path.GetFullPath(path), writeAllBuf, n)) return;
                }
                File.WriteAllText(path, contents);
            }
            finally
            {
                LastWriteMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                // the JSON's time when this text is it (the save's cipher keeps the length)
                string json = Json.LastChars == (contents?.Length ?? -1) ? $"its JSON written in {Json.LastMs:0.0} ms, " : "";
                Log.Line($"SAVE {Path.GetFileName(path)}: {contents?.Length ?? 0} characters; {json}handed over in {LastWriteMs:0.0} ms (frame {Clock.FrameCount})");
            }
        }

        sealed class WholeFileStream : MemoryStream
        {
            readonly string path;
            bool done;
            public WholeFileStream(string path) { this.path = path; }
            protected override void Dispose(bool disposing)
            {
                if (disposing && !done)
                {
                    done = true;
                    if (WriteFileLater == null || savePlain || !WriteFileLater(path, GetBuffer(), (int)Length))
                        using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read)) f.Write(GetBuffer(), 0, (int)Length);
                }
                base.Dispose(disposing);
            }
        }

        /// <summary>Refuses any port folder that is (or is inside) a real special folder of this PC.</summary>
        public static void Guard(string dir)
        {
            string full = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (Environment.SpecialFolder f in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
                                                            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.CommonApplicationData })
            {
                string real = Environment.GetFolderPath(f);
                if (string.IsNullOrEmpty(real)) continue;
                string r = Path.GetFullPath(real).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (full.StartsWith(r, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("port save folder " + dir + " is inside the PC's " + f + " folder");
            }
        }
    }
}
