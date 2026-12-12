"""360convert: turns your own Steam copy of CloverPit into the data Clover360 reads on the Xbox 360.

360convert.cmd runs it in its own folder, which holds (or will hold) the clover360 folder. It asks for CloverPit.exe
in your Steam CloverPit folder (a file open dialog; or drop CloverPit.exe on 360convert.cmd), converts the game's
scenes, textures, sounds and intro videos, and writes them into clover360\\GameData (making the clover360 folder if
there isn't one). default.xex and GameData\\PLAYER.DAT come from your own build (docs/BUILDING.md); 360convert does
not touch them.

    360convert.cmd [path to CloverPit.exe or the CloverPit folder] [--out <folder>] [--keep-work] [--no-pause]

The 360convert folder is made by tools/convert360/build_360convert.py: 360convert.cmd, which runs this script on the
official Python from python.org in python/ (no program of ours, nothing for antivirus engines to take for one), app/
with this script and the converter steps, packages/ with the packages they import (from PyPI) and ffmpeg/. From a
source checkout the same converter runs as
    python tools/convert360/360convert.py [--game <CloverPit folder>] [--out <folder>] [--keep-work]
"""
import argparse
import contextlib
import ctypes
import multiprocessing
import os
import shutil
import sys
import time
import traceback

# the converter steps: beside this script in the 360convert folder (app/), in tools/ in a source checkout
HERE = os.path.dirname(os.path.abspath(__file__))
if not os.path.exists(os.path.join(HERE, "convert_objects.py")):
    HERE = os.path.dirname(HERE)
sys.path.insert(0, HERE)
# the 360convert folder's ffmpeg (ffmpeg/ beside app/)
FFMPEG_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "ffmpeg")

STEAM_HINT = ("Choose CloverPit.exe in the CloverPit folder of your Steam library "
              "(Steam: right-click CloverPit, Manage, Browse local files).")


def choose_file():
    """A path from the Windows file open dialog (CloverPit.exe), or None."""
    class OPENFILENAMEW(ctypes.Structure):
        _fields_ = [("lStructSize", ctypes.c_uint32), ("hwndOwner", ctypes.c_void_p), ("hInstance", ctypes.c_void_p),
                    ("lpstrFilter", ctypes.c_wchar_p), ("lpstrCustomFilter", ctypes.c_wchar_p),
                    ("nMaxCustFilter", ctypes.c_uint32), ("nFilterIndex", ctypes.c_uint32),
                    ("lpstrFile", ctypes.c_wchar_p), ("nMaxFile", ctypes.c_uint32),
                    ("lpstrFileTitle", ctypes.c_wchar_p), ("nMaxFileTitle", ctypes.c_uint32),
                    ("lpstrInitialDir", ctypes.c_wchar_p), ("lpstrTitle", ctypes.c_wchar_p),
                    ("Flags", ctypes.c_uint32), ("nFileOffset", ctypes.c_uint16), ("nFileExtension", ctypes.c_uint16),
                    ("lpstrDefExt", ctypes.c_wchar_p), ("lCustData", ctypes.c_void_p), ("lpfnHook", ctypes.c_void_p),
                    ("lpTemplateName", ctypes.c_wchar_p), ("pvReserved", ctypes.c_void_p),
                    ("dwReserved", ctypes.c_uint32), ("FlagsEx", ctypes.c_uint32)]
    buf = ctypes.create_unicode_buffer(1024)
    ofn = OPENFILENAMEW()
    ofn.lStructSize = ctypes.sizeof(OPENFILENAMEW)
    ofn.lpstrFilter = "CloverPit (CloverPit.exe)\0CloverPit.exe\0All files\0*.*\0\0"
    ofn.nFilterIndex = 1
    ofn.lpstrFile = ctypes.cast(buf, ctypes.c_wchar_p)
    ofn.nMaxFile = len(buf)
    steam = r"C:\Program Files (x86)\Steam\steamapps\common\CloverPit"
    if os.path.isdir(steam):
        ofn.lpstrInitialDir = steam
    ofn.lpstrTitle = "360convert: choose CloverPit.exe in your Steam CloverPit folder"
    ofn.Flags = 0x00001000 | 0x00000800 | 0x00080000 | 0x00000008   # file and path must exist, explorer, keep cwd
    if not ctypes.windll.comdlg32.GetOpenFileNameW(ctypes.byref(ofn)):
        return None
    return buf.value


def pick_game():
    """CloverPit.exe chosen in a file-open dialog: its folder (the one holding CloverPit_Data), or None."""
    while True:
        path = choose_file()
        if not path:
            return None
        folder = path if os.path.isdir(path) else os.path.dirname(path)
        if os.path.isdir(os.path.join(folder, "CloverPit_Data")):
            return folder
        ctypes.windll.user32.MessageBoxW(None, "There is no CloverPit_Data folder next to that file.\n\n" + STEAM_HINT,
                                         "360convert", 0x10)


def run_step(log, title, module, argv):
    """One converter's main() with its own arguments, its output into the log."""
    print(title, flush=True)
    t0 = time.time()
    mod = __import__(module)
    log.write("\n==== %s: %s %s\n" % (title, module, " ".join(argv)))
    log.flush()
    old = sys.argv
    sys.argv = [module + ".py"] + argv
    try:
        with contextlib.redirect_stdout(log), contextlib.redirect_stderr(log):
            rc = mod.main()
    except SystemExit as e:
        rc = e.code
    finally:
        sys.argv = old
    log.flush()
    if isinstance(rc, str):   # sys.exit("message"): the converter couldn't go on
        raise RuntimeError("%s: %s" % (module, rc))
    # 1: done, with objects it couldn't read listed in the log (CloverPit's PlayerSettings, which the port doesn't use)
    note = "" if rc in (None, 0) else " (some items noted in 360convert.log)"
    print("    done in %d s%s" % (time.time() - t0, note), flush=True)


def main():
    multiprocessing.freeze_support()
    ap = argparse.ArgumentParser(description="Convert your Steam copy of CloverPit for Clover360.")
    ap.add_argument("path", nargs="?", help="CloverPit.exe or its folder (dropped on 360convert.cmd)")
    ap.add_argument("--game", help="the CloverPit folder (asked for in a dialog when left out)")
    ap.add_argument("--out", default=os.path.join(os.getcwd(), "clover360"), help="the clover360 folder (default: .\\clover360)")
    ap.add_argument("--keep-work", action="store_true", help="keep the intermediate files (a re-run reuses them)")
    ap.add_argument("--no-pause", action="store_true", help="no \"Press Enter to close\" at the end")
    a = ap.parse_args()

    print("360convert: Clover360's data from your own CloverPit\n", flush=True)
    game = a.game or a.path or pick_game()
    if game and os.path.isfile(game):
        game = os.path.dirname(os.path.abspath(game))   # CloverPit.exe: its folder
    if not game:
        print("No game folder chosen: nothing done.")
        return 1
    if not os.path.isdir(os.path.join(game, "CloverPit_Data")):
        print("%s has no CloverPit_Data folder. %s" % (game, STEAM_HINT))
        return 1
    out = os.path.abspath(a.out)
    base = os.path.dirname(out)
    work = os.path.join(base, "360convert_work")
    data = os.path.join(work, "GameData")
    os.makedirs(out, exist_ok=True)
    os.makedirs(data, exist_ok=True)
    free = shutil.disk_usage(base).free
    if free < (2 << 30):
        print("%s has %.1f GB free; 360convert needs about 2 GB while it works." % (base, free / 2**30))
        return 1
    print("Game:   %s\nOutput: %s\n" % (game, out), flush=True)

    # the bundled ffmpeg (the sounds' and the videos' encoder) first on the PATH
    if os.path.isfile(os.path.join(FFMPEG_DIR, "ffmpeg.exe")):
        os.environ["PATH"] = os.path.abspath(FFMPEG_DIR) + os.pathsep + os.environ.get("PATH", "")
    elif not shutil.which("ffmpeg"):
        print("ffmpeg isn't on the PATH (the 360convert folder carries its own).")
        return 1

    workers = max(1, min(4, (os.cpu_count() or 2) // 2))
    log_path = os.path.join(base, "360convert.log")
    t0 = time.time()
    with open(log_path, "w", encoding="utf-8", errors="replace") as log:
        try:
            run_step(log, "[1/6] Scenes and objects", "convert_objects", ["--game", game, "--out", data])
            run_step(log, "[2/6] Textures", "convert_textures", ["--game", game, "--out", data])
            run_step(log, "[3/6] Textures for the console", "convert_console", ["--data", data, "--workers", str(workers)])
            run_step(log, "[4/6] Sounds", "convert_audio", ["--game", game, "--out", data])
            run_step(log, "[5/6] Intro videos", "convert_video", ["--game", game, "--out", data])
            import stage_console
            stage_console.PACKS = os.path.join(work, "packs")   # the packs are made beside the work, not in a checkout
            run_step(log, "[6/6] Packing into %s" % out, "stage_console",
                     ["--to", out, "--data", data, "--no-xex", "--workers", str(workers)])
            os.makedirs(os.path.join(out, "save"), exist_ok=True)
        except Exception as e:
            log.write("\n" + traceback.format_exc())
            print("\nFailed: %s\nThe details are in %s." % (e, log_path))
            return 1
    if not a.keep_work:
        shutil.rmtree(work, ignore_errors=True)
    print("\nDone in %d min. %s\\GameData holds your game's converted data." % ((time.time() - t0 + 59) // 60, out))
    if not os.path.exists(os.path.join(out, "default.xex")):
        print("Add default.xex and GameData\\PLAYER.DAT (and GameData\\CODE.PAK, if your build made one) from your own\n"
              "build (docs/BUILDING.md), then copy the clover360 folder to the console's drive.")
    return 0


if __name__ == "__main__":
    code = main()
    if "--no-pause" not in sys.argv[1:]:   # double-clicked: the window stays until it is read
        try:
            input("\nPress Enter to close.")
        except EOFError:
            pass
    sys.exit(code)
