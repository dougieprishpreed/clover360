"""Count the MonoBehaviour classes used by the game's serialized files.

Writes work/scripts_used.txt: "<count> <assembly> <namespace.class>" per script class.
usage: python -I tools/survey_scripts.py
"""
import os, collections, UnityPy
D = os.path.join("game", "CloverPit", "CloverPit_Data")
files = ["globalgamemanagers.assets", "level0", "level1", "level2", "resources.assets",
         "sharedassets0.assets", "sharedassets1.assets", "sharedassets2.assets",
         os.path.join("Resources", "unity_builtin_extra")]
env = UnityPy.load(*[os.path.join(D, f) for f in files])
scripts = {}
for o in env.objects:
    if o.type.name == "MonoScript":
        t = o.read_typetree()
        scripts[(o.assets_file.name, o.path_id)] = (t["m_AssemblyName"].replace(".dll", ""), (t["m_Namespace"] + "." if t["m_Namespace"] else "") + t["m_ClassName"])
use = collections.Counter()
import struct
for o in env.objects:
    if o.type.name != "MonoBehaviour":
        continue
    r = o.reader
    r.Position = o.byte_start
    # GameObject PPtr, Enabled (aligned), Script PPtr
    gf, gp = r.read_int(), r.read_long()
    en = r.read_byte(); r.align_stream()
    sf, sp = r.read_int(), r.read_long()
    f = o.assets_file
    key = (f.name, sp) if sf == 0 else (os.path.basename(f.externals[sf - 1].path), sp)
    use[scripts.get(key, ("?", str(key)))] += 1
os.makedirs("work", exist_ok=True)
with open(os.path.join("work", "scripts_used.txt"), "w") as fp:
    for (asm, cls), n in use.most_common():
        fp.write(f"{n} {asm} {cls}\n")
by = collections.Counter()
for (asm, cls), n in use.items():
    by[asm] += n
print(len(use), "script classes in use;", by.most_common())
