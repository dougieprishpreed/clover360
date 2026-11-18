"""List shaders and the materials using them (count of materials, renderers by class)."""
import os, sys, collections, UnityPy
D = os.path.join("game", "CloverPit", "CloverPit_Data")
files = ["globalgamemanagers.assets", "level0", "level1", "level2", "resources.assets",
         "sharedassets0.assets", "sharedassets1.assets", "sharedassets2.assets",
         os.path.join("Resources", "unity_builtin_extra"), os.path.join("Resources", "unity default resources")]
env = UnityPy.load(*[os.path.join(D, f) for f in files])
shaders = {}
for o in env.objects:
    if o.type.name == "Shader":
        try:
            t = o.read_typetree()
            n = t.get("m_ParsedForm", {}).get("m_Name") or t.get("m_Name")
        except Exception as e:
            n = "?" + str(e)[:40]
        shaders[(o.assets_file.name, o.path_id)] = n
mats = collections.Counter(); props = {}
for o in env.objects:
    if o.type.name == "Material":
        t = o.read_typetree()
        s = t["m_Shader"]
        f = o.assets_file
        key = None
        if s["m_FileID"] == 0:
            key = (f.name, s["m_PathID"])
        elif s["m_FileID"] > 0:
            ext = f.externals[s["m_FileID"] - 1].path
            key = (os.path.basename(ext), s["m_PathID"])
        nm = shaders.get(key, f"{key}")
        mats[nm] += 1
        kw = t.get("m_ValidKeywords") or t.get("m_ShaderKeywords")
        props.setdefault(nm, set()).update(kw if isinstance(kw, list) else str(kw).split())
for n, c in mats.most_common():
    print(f"{c:4d}  {n}  kw={sorted(props[n])[:8]}")
print("-- shaders without materials:")
for k, n in sorted(shaders.items(), key=lambda x: str(x[1])):
    if n not in mats:
        print("     ", k[0], n)
