"""Survey the Unity serialized files of the CloverPit data folder.

Prints, per serialized file: Unity version, whether type trees are present,
object counts and byte sizes by class; then totals by class across the game.
Read-only: never writes into the game folder.

usage: python -I tools/survey_assets.py [--game game/CloverPit/CloverPit_Data] [--json out.json]
"""
import argparse, json, os, sys, collections

import UnityPy
from UnityPy.files import SerializedFile


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--game", default=os.path.join("game", "CloverPit", "CloverPit_Data"))
    ap.add_argument("--json")
    a = ap.parse_args()
    names = sorted(os.listdir(a.game))
    files = [n for n in names if n in ("globalgamemanagers", "globalgamemanagers.assets")
             or n.startswith("level") or (n.endswith(".assets"))]
    files += [os.path.join("Resources", "unity default resources"), os.path.join("Resources", "unity_builtin_extra")]
    total = collections.Counter(); total_bytes = collections.Counter()
    out = {}
    for n in files:
        p = os.path.join(a.game, n)
        env = UnityPy.load(p)
        for fname, f in env.files.items():
            if not isinstance(f, SerializedFile):
                continue
            cnt = collections.Counter(); byt = collections.Counter()
            for o in f.objects.values():
                cn = o.type.name
                cnt[cn] += 1; byt[cn] += o.byte_size
            total.update(cnt); total_bytes.update(byt)
            tt = getattr(f, "_enable_type_tree", None)
            if tt is None:
                tt = getattr(f, "enable_type_tree", None)
            print(f"== {n}  unity={f.unity_version} typetree={tt} objects={len(f.objects)} externals={[e.path for e in f.externals]}")
            for cn, c in cnt.most_common():
                print(f"   {cn:32s} {c:6d} {byt[cn]/1024:10.1f} KB")
            out[n] = {"unity": f.unity_version, "typetree": tt, "classes": {k: [cnt[k], byt[k]] for k in cnt}}
    print("== TOTAL")
    for cn, c in total.most_common():
        print(f"   {cn:32s} {c:6d} {total_bytes[cn]/1024:10.1f} KB")
    if a.json:
        with open(a.json, "w") as fp:
            json.dump(out, fp, indent=1)


if __name__ == "__main__":
    main()
