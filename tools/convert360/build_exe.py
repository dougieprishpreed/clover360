"""Build 360convert.exe: tools/convert360/360convert.py with Python, the converters and ffmpeg in one file.

    python tools/convert360/build_exe.py [--ffmpeg C:\\path\\ffmpeg.exe] [--out work\\convert360]

Needs PyInstaller and the converters' packages (UnityPy==1.25.4 numpy Pillow texture2ddecoder lz4) in the Python
running it, and an ffmpeg.exe with libvorbis and the VP8/VP9 decoders (found on the PATH unless given). The exe holds
no game data: it converts the player's own copy where it runs. ffmpeg goes inside under its own licence: ship its
licence and source link (docs/BUILDING.md, "360convert") with the exe.
"""
import argparse
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.dirname(HERE)
ROOT = os.path.dirname(TOOLS)

MODULES = ["convert_objects", "convert_textures", "convert_console", "convert_audio", "convert_video", "stage_console",
           "chob"]
PACKAGES = ["UnityPy", "fmod_toolkit", "pyfmodex", "texture2ddecoder", "etcpak", "lz4", "archspec", "astc_encoder", "brotli"]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--ffmpeg", default=shutil.which("ffmpeg"))
    ap.add_argument("--out", default=os.path.join(ROOT, "work", "convert360"))
    a = ap.parse_args()
    if not a.ffmpeg or not os.path.exists(a.ffmpeg):
        sys.exit("no ffmpeg.exe (put it on the PATH or pass --ffmpeg)")
    cmd = [sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--onefile", "--console", "--name", "360convert",
           "--distpath", os.path.join(a.out, "dist"), "--workpath", os.path.join(a.out, "build"), "--specpath", a.out,
           "--paths", TOOLS, "--add-binary", "%s%sffmpeg" % (os.path.abspath(a.ffmpeg), os.pathsep)]
    for m in MODULES:
        cmd += ["--hidden-import", m]
    for p in PACKAGES:
        try:
            __import__(p)
        except ImportError:
            continue
        cmd += ["--collect-all", p]
    cmd.append(os.path.join(HERE, "360convert.py"))
    print(" ".join(cmd), flush=True)
    subprocess.check_call(cmd)
    exe = os.path.join(a.out, "dist", "360convert.exe")
    print("%s (%d MB)" % (exe, os.path.getsize(exe) >> 20))
    return 0


if __name__ == "__main__":
    sys.exit(main())
