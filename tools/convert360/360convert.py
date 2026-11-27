"""360convert: turns your own Steam copy of CloverPit into the data Clover360 reads on the Xbox 360.

Run it from the folder that holds (or will hold) the clover360 folder. It asks for CloverPit.exe in your Steam
CloverPit folder, converts the game's scenes, textures, sounds and intro videos, and writes them into
clover360\\GameData (making the clover360 folder if there isn't one). default.xex and GameData\\PLAYER.DAT come
from your own build (docs/BUILDING.md); 360convert does not touch them.

Built into 360convert.exe by tools/convert360/build_exe.py (PyInstaller, with ffmpeg inside). From a source checkout:
    python tools/convert360/360convert.py [--game <CloverPit folder>] [--out <folder>] [--keep-work]
"""
import argparse
import contextlib
import multiprocessing
import os
import shutil
import sys
import time
import traceback

FROZEN = getattr(sys, "frozen", False)
HERE = getattr(sys, "_MEIPASS", os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
if not FROZEN:
    sys.path.insert(0, HERE)   # tools/


def pick_game():
    """CloverPit.exe chosen in a file-open dialog: its folder (the one holding CloverPit_Data), or None."""
    import tkinter
    from tkinter import filedialog, messagebox
    root = tkinter.Tk()
    root.withdraw()
    root.attributes("-topmost", True)
    while True:
        path = filedialog.askopenfilename(
            parent=root, title="360convert: choose CloverPit.exe in your Steam CloverPit folder",
            filetypes=[("CloverPit", "CloverPit.exe"), ("All files", "*.*")])
        if not path:
            root.destroy()
            return None
        folder = path if os.path.isdir(path) else os.path.dirname(path)
        if os.path.isdir(os.path.join(folder, "CloverPit_Data")):
            root.destroy()
            return folder
        messagebox.showerror("360convert", "There is no CloverPit_Data folder next to that file.\n\n"
                             "Choose CloverPit.exe in the CloverPit folder of your Steam library "
                             "(Steam: right-click CloverPit, Manage, Browse local files).", parent=root)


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
    ap.add_argument("--game", help="the CloverPit folder (asked for in a dialog when left out)")
    ap.add_argument("--out", default=os.path.join(os.getcwd(), "clover360"), help="the clover360 folder (default: .\\clover360)")
    ap.add_argument("--keep-work", action="store_true", help="keep the intermediate files (a re-run reuses them)")
    a = ap.parse_args()

    print("360convert: Clover360's data from your own CloverPit\n", flush=True)
    game = a.game or pick_game()
    if not game:
        print("No game folder chosen: nothing done.")
        return 1
    if not os.path.isdir(os.path.join(game, "CloverPit_Data")):
        print("%s has no CloverPit_Data folder." % game)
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
    if FROZEN:
        os.environ["PATH"] = os.path.join(HERE, "ffmpeg") + os.pathsep + os.environ.get("PATH", "")
    elif not shutil.which("ffmpeg"):
        print("ffmpeg isn't on the PATH (360convert.exe carries its own).")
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
        print("Add default.xex and GameData\\PLAYER.DAT from your own build (docs/BUILDING.md), then copy the clover360\n"
              "folder to the console's drive.")
    return 0


if __name__ == "__main__":
    code = main()
    if FROZEN and not any(x.startswith("--game") for x in sys.argv[1:]):
        try:
            input("\nPress Enter to close.")
        except EOFError:
            pass
    sys.exit(code)
