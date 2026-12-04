"""build_360convert: the 360convert folder players run, the official signed Python beside the converter's sources.

    work/convert360/release/360convert/
      360convert.cmd    what players run: double-click it, or drop CloverPit.exe on it (the clover360 folder is made
                        beside it)
      python/           the Python that runs this script, laid out as python.org's embeddable package: python.exe,
                        python3XY.dll, python3.dll, the C runtime, the standard library's extension modules (as the
                        embeddable package has them; no Tcl/Tk), the standard library compiled into python3XY.zip,
                        python3XY._pth (its paths; no installed Python, PYTHONPATH or user folder is looked at) and
                        Python's LICENSE.txt
      packages/         the converter's packages as pip installed them from PyPI (UnityPy and what it needs, numpy,
                        Pillow, texture2ddecoder, lz4): their modules, extension modules and metadata, no launchers
      app/              360convert.py and the converter steps it runs (tools/convert_*.py, stage_console.py, chob.py)
      ffmpeg/           ffmpeg.exe (the sounds' and the videos' encoder), its licence notice and where its source is
    work/convert360/release/360convert.zip   that folder, zipped

Antivirus engines and browsers flag PyInstaller programs (isaac360's 360convert.exe: VirusTotal, Chrome): a new,
unsigned program, whatever its bootloader. Here no program of ours is in the folder: python.exe, its DLLs and modules
carry the Python Software Foundation's signature and the C runtime Microsoft's; the packages are PyPI's own files and
ffmpeg.exe the ffmpeg build it was given, files antivirus engines see everywhere (isaac360 did the same on 2026-12-01).

    py -3.13 tools\\convert360\\build_360convert.py [--ffmpeg C:\\ffmpeg\\ffmpeg.exe]

The Python running it needs the converter's packages (docs/BUILDING.md): they are copied from its site-packages.
"""
import argparse
import importlib.metadata
import os
import py_compile
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.dirname(HERE)
ROOT = os.path.dirname(TOOLS)
OUT = os.path.join(ROOT, 'work', 'convert360', 'release', '360convert')
TAG = 'python%d%d' % sys.version_info[:2]

# The converter: 360convert.py and the steps it runs (each imported by name)
APP = [os.path.join(HERE, '360convert.py')] + [os.path.join(TOOLS, m + '.py') for m in
       ('convert_objects', 'convert_textures', 'convert_console', 'convert_audio', 'convert_video', 'stage_console',
        'chob')]
# The packages the steps import; what they require is added (requirements without an extra, markers that hold here)
PACKAGES = ['UnityPy', 'numpy', 'Pillow', 'texture2ddecoder', 'lz4']

# Python's own files: the program, its DLLs, and every extension module of the embeddable package (the converter's
# imports reach ctypes, multiprocessing's _multiprocessing, _socket, select and _overlapped, _queue, _bz2, _lzma...)
CORE = ['python.exe', TAG + '.dll', 'python3.dll', 'vcruntime140.dll', 'vcruntime140_1.dll', 'LICENSE.txt']
NOT_EMBEDDED = {'_tkinter.pyd', 'tcl86t.dll', 'tk86t.dll', 'zlib1.dll'}   # Tcl/Tk: the file dialog is the Windows one
# standard library folders no converter run uses (the embeddable package leaves out the same, and the tests)
SKIP_DIRS = {'site-packages', 'test', 'tests', 'idle_test', 'idlelib', 'tkinter', 'turtledemo', 'ensurepip', 'venv',
             '__pycache__', 'pydoc_data', '__phello__'}
# package files nothing imports at run time: C headers and libraries, type stubs, tests
SKIP_EXT = ('.h', '.hpp', '.c', '.cpp', '.pxd', '.pyx', '.pyi', '.lib', '.a', '.pyc')


def stdlib_zip(lib, dst):
    """The standard library's modules compiled (sourceless .pyc, as in the embeddable package) into dst."""
    count = 0
    tmp = tempfile.mkdtemp()
    try:
        with zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED) as z:
            for dirpath, dirnames, filenames in os.walk(lib):
                dirnames[:] = sorted(d for d in dirnames if d not in SKIP_DIRS)
                for name in sorted(filenames):
                    if not name.endswith('.py'):
                        continue
                    src = os.path.join(dirpath, name)
                    rel = os.path.relpath(src, lib).replace(os.sep, '/')
                    pyc = os.path.join(tmp, 'm.pyc')
                    try:
                        py_compile.compile(src, cfile=pyc, dfile=rel, doraise=True,
                                           invalidation_mode=py_compile.PycInvalidationMode.UNCHECKED_HASH)
                    except py_compile.PyCompileError:
                        continue                    # a file meant not to compile (none outside the tests)
                    z.write(pyc, rel[:-3] + '.pyc')
                    count += 1
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    return count


def norm(name):
    return re.sub(r'[-_.]+', '-', name).lower()


def requirements(dist):
    """dist's requirements that hold here: no extra, and a marker (if any) true for this Python."""
    out = []
    for req in dist.requires or []:
        name = re.match(r'\s*([A-Za-z0-9][A-Za-z0-9._-]*)', req).group(1)
        marker = req.split(';', 1)[1] if ';' in req else ''
        if 'extra' in marker:
            continue
        if marker:
            try:
                from packaging.markers import Marker
                if not Marker(marker).evaluate():
                    continue
            except ImportError:
                if 'python_version <' in marker:   # without packaging: the old-Python backports are the only kind
                    continue
        out.append(name)
    return out


def closure(names):
    """The distributions names need, each once, in a stable order."""
    seen, order, todo = set(), [], list(names)
    while todo:
        n = todo.pop(0)
        if norm(n) in seen:
            continue
        seen.add(norm(n))
        d = importlib.metadata.distribution(n)
        order.append(d)
        todo += requirements(d)
    return order


def copy_dist(dist, site, dst):
    """dist's installed files (its RECORD) under site into dst: modules, extension modules, its DLLs, its metadata.
    Not the launchers pip made in Scripts (f2py.exe and the like: programs, and none is run) nor what SKIP_EXT names."""
    n = size = 0
    for f in dist.files or []:
        src = os.path.normpath(os.path.join(site, str(f)))
        if not src.lower().startswith(site.lower() + os.sep) or not os.path.isfile(src):
            continue                                # Scripts\*.exe and the like (outside site-packages)
        rel = os.path.relpath(src, site)
        parts = rel.lower().split(os.sep)
        if any(p in ('__pycache__', 'tests', 'testing') for p in parts[:-1]) or rel.lower().endswith(SKIP_EXT):
            continue
        out = os.path.join(dst, rel)
        os.makedirs(os.path.dirname(out), exist_ok=True)
        shutil.copy2(src, out)
        n += 1
        size += os.path.getsize(src)
    return n, size


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--ffmpeg', default=shutil.which('ffmpeg'), help='ffmpeg.exe (from the PATH unless given)')
    a = ap.parse_args()
    base = sys.base_prefix
    if os.name != 'nt' or sys.maxsize <= 2 ** 32:
        raise SystemExit('build_360convert: a 64-bit Windows Python from python.org runs this')
    if not a.ffmpeg or not os.path.isfile(a.ffmpeg):
        raise SystemExit('build_360convert: no ffmpeg.exe (put it on the PATH or pass --ffmpeg)')
    release = os.path.dirname(OUT)
    if os.path.isdir(release):
        shutil.rmtree(release)
    py = os.path.join(OUT, 'python')
    app = os.path.join(OUT, 'app')
    pkgs = os.path.join(OUT, 'packages')
    ff = os.path.join(OUT, 'ffmpeg')
    for d in (py, app, pkgs, ff):
        os.makedirs(d)
    for name in CORE:
        shutil.copy2(os.path.join(base, name), py)
    for name in sorted(os.listdir(os.path.join(base, 'DLLs'))):
        if (name.endswith('.pyd') or name.endswith('.dll')) and name not in NOT_EMBEDDED:
            shutil.copy2(os.path.join(base, 'DLLs', name), py)
    modules = stdlib_zip(os.path.join(base, 'Lib'), os.path.join(py, TAG + '.zip'))
    with open(os.path.join(py, TAG + '._pth'), 'w', newline='\r\n') as f:
        f.write('%s.zip\n.\n..\\app\n..\\packages\n' % TAG)
    for src in APP:
        shutil.copy2(src, app)

    site = os.path.join(base, 'Lib', 'site-packages')
    dists = closure(PACKAGES)
    for d in dists:
        n, size = copy_dist(d, site, pkgs)
        print('  %-20s %-10s %4d files, %5.1f MB' % (d.metadata['Name'], d.version, n, size / 1048576.0))

    shutil.copy2(a.ffmpeg, os.path.join(ff, 'ffmpeg.exe'))
    version = subprocess.run([a.ffmpeg, '-hide_banner', '-version'], capture_output=True, text=True).stdout
    notice = subprocess.run([a.ffmpeg, '-hide_banner', '-L'], capture_output=True, text=True).stdout
    with open(os.path.join(ff, 'README.txt'), 'w', newline='\r\n', encoding='utf-8') as f:
        f.write('ffmpeg.exe is FFmpeg (https://ffmpeg.org), distributed here unchanged under its own licence, below.\n'
                'Its source: https://ffmpeg.org/download.html; this build\'s configuration is in the version text below\n'
                '(Windows builds of this kind: https://www.gyan.dev/ffmpeg/builds/). 360convert runs it to encode the\n'
                'sounds and decode the intro videos.\n\n' + version + '\n' + notice)

    with open(os.path.join(OUT, '360convert.cmd'), 'w', newline='\r\n') as f:
        f.write('@echo off\n'
                'rem 360convert: converts your Steam copy of CloverPit for the Clover360 Xbox 360 port. It runs\n'
                'rem app\\360convert.py on the official Python in python\\ (signed by the Python Software Foundation), and\n'
                'rem makes the clover360 folder beside this file. Double-click it, or drop CloverPit.exe on it.\n'
                'cd /d "%~dp0"\n'
                '"%~dp0python\\python.exe" "%~dp0app\\360convert.py" %*\n')

    # the folder's Python looks only inside the folder, and finds everything the converter imports; a worker process
    # starts (the texture and pack steps run a pool); FMOD loads (UnityPy decodes the sounds with it); ffmpeg runs
    probe = ('import sys, os;'
             'assert all(p.lower().startswith(sys.argv[1].lower()) for p in sys.path), sys.path;'
             'import ctypes, multiprocessing, concurrent.futures, zlib, struct, subprocess, tempfile;'
             'import numpy, PIL.Image, texture2ddecoder, lz4.block, UnityPy, UnityPy.export.AudioClipConverter;'
             'import convert_objects, convert_textures, convert_console, convert_audio, convert_video, stage_console, chob;'
             'import fmod_toolkit.importer as fi; fi.import_pyfmodex();'
             'assert os.environ["PYFMODEX_DLL_PATH"].lower().startswith(sys.argv[1].lower()), os.environ["PYFMODEX_DLL_PATH"];'
             'import pyfmodex; pyfmodex.System().init(2);'
             'assert all(m.__file__.lower().startswith(sys.argv[1].lower()) for m in (numpy, PIL.Image, UnityPy, convert_objects));'
             'p = multiprocessing.get_context("spawn").Pool(2); assert p.map(abs, [-1, -2]) == [1, 2]; p.close(); p.join();'
             'print("probe ok", sys.version.split()[0], "numpy", numpy.__version__, "UnityPy", UnityPy.__version__)')
    env = dict(os.environ, PYTHONPATH='', PYTHONHOME='')
    r = subprocess.run([os.path.join(py, 'python.exe'), '-c', probe, OUT], cwd=OUT, env=env,
                       capture_output=True, text=True)
    if r.returncode:
        raise SystemExit('build_360convert: the folder\'s Python failed its probe:\n%s%s' % (r.stdout, r.stderr))
    r2 = subprocess.run([os.path.join(ff, 'ffmpeg.exe'), '-hide_banner', '-version'], capture_output=True, text=True)
    if r2.returncode or 'libvorbis' not in r2.stdout:
        raise SystemExit('build_360convert: the folder\'s ffmpeg.exe does not run or has no libvorbis')
    size = sum(os.path.getsize(os.path.join(d, n)) for d, _, ns in os.walk(OUT) for n in ns)
    print('%s (%d standard library modules, %.1f MB in all)' % (r.stdout.strip(), modules, size / 1048576.0))

    zpath = os.path.join(release, '360convert.zip')
    with zipfile.ZipFile(zpath, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for d, dirnames, names in os.walk(OUT):
            dirnames.sort()
            for n in sorted(names):
                full = os.path.join(d, n)
                z.write(full, os.path.relpath(full, release))
    print('built %s (ship that folder whole; players run 360convert.cmd)' % OUT)
    print('zipped %s (%.1f MB)' % (zpath, os.path.getsize(zpath) / 1048576.0))


if __name__ == '__main__':
    main()
