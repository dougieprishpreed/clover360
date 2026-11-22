"""Run console/xsdk/shaders/u360_mesh.vert on xost's simulator (optimised and plain builds) for random vertices and
draws, against the same arithmetic in Python (u360_draw3d.inc's gpu_vs_ref, which U360_CHECK3D compares with the
CPU path). Run in the CTR360-XSDK distro, from any folder (it writes probe.spv there):
    python3 tools/sim_mesh.py console/xsdk/shaders/u360_mesh.vert [count] [x 0321]
0321: the simulator fetches into r0 position, r1 colour, r2 uv, r3 normal (the order that matches)."""
import math, random, struct, subprocess, sys
sys.path.insert(0, "/opt/ctr360-xsdk/xsdk/xenos-toolchain")
from xasm.program import XSDK_REGISTERS
from xsc import native
from xdis import simulate

src = sys.argv[1]
count = int(sys.argv[2]) if len(sys.argv) > 2 else 300
probe = len(sys.argv) > 3 and sys.argv[3] == "probe"
PERM = [int(c) for c in (sys.argv[4] if len(sys.argv) > 4 else "0321")]
spv_path = "probe.spv"
subprocess.run(["/opt/ctr360-xsdk/glslang/build-host/StandAlone/glslang", "-V", src, "-o", spv_path], check=True,
               stdout=subprocess.DEVNULL)
spv = open(spv_path, "rb").read()
ENV_FLOATS = 84 if "lightCount" in open(src).read() else 96 if "mat4 vp" in open(src).read() else 80
rng = random.Random(7)


def build(optimize):
    container, manifest, resources = native.compile_spirv(spv, XSDK_REGISTERS.pixel, XSDK_REGISTERS.vertex, optimize)
    consts = {m[0]: list(m[1]) for m in manifest if isinstance(m, tuple) and isinstance(m[0], int)}
    loops = [m for m in manifest if isinstance(m, tuple) and m and isinstance(m[0], str)]
    return container, consts, resources, loops


def perspective(fov, aspect, near, far):
    f = 1.0 / math.tan(math.radians(fov) / 2)
    return [[f / aspect, 0, 0, 0], [0, f, 0, 0], [0, 0, (far + near) / (near - far), 2 * far * near / (near - far)], [0, 0, -1, 0]]


def mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def rand_world():
    # rotation about a random axis, scale, translation in front of a camera looking down -z
    ax = [rng.uniform(-1, 1) for _ in range(3)]
    l = math.sqrt(sum(v * v for v in ax)) or 1
    x, y, z = (v / l for v in ax)
    t = rng.uniform(0, 2 * math.pi)
    c, s = math.cos(t), math.sin(t)
    k = rng.uniform(0.3, 3)
    r = [[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s],
         [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s],
         [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]]
    tx = [rng.uniform(-6, 6), rng.uniform(-4, 4), rng.uniform(-30, 2)]
    return [[r[i][0] * k, r[i][1] * k, r[i][2] * k, tx[i]] for i in range(3)] + [[0, 0, 0, 1]]


def f32(v):
    return struct.unpack("<f", struct.pack("<f", v))[0]


def ref(D, E, pos, nrm, col, flip):
    """gpu_vs_ref: the shader's arithmetic (out: gl_Position, v_color, v_blend.a)."""
    px, py, pz = pos
    ax, ay, az = nrm
    cx = D[0] * px + D[4] * py + D[8] * pz + D[12]
    cy = D[1] * px + D[5] * py + D[9] * pz + D[13]
    cz = D[2] * px + D[6] * py + D[10] * pz + D[14]
    cw = D[3] * px + D[7] * py + D[11] * pz + D[15]
    wx = D[16] * px + D[17] * py + D[18] * pz + D[19]
    wy = D[20] * px + D[21] * py + D[22] * pz + D[23]
    wz = D[24] * px + D[25] * py + D[26] * pz + D[27]
    nx = D[16] * ax + D[17] * ay + D[18] * az
    ny = D[20] * ax + D[21] * ay + D[22] * az
    nz = D[24] * ax + D[25] * ay + D[26] * az
    inv = 1 / math.sqrt(max(nx * nx + ny * ny + nz * nz, 1e-12))
    nx, ny, nz = nx * inv, ny * inv, nz * inv
    nx, ny, nz = nx + (0 - nx) * D[35], ny + (1 - ny) * D[35], nz + (0 - nz) * D[35]
    lr, lg, lb = E[0], E[1], E[2]
    lp0, lc0 = (20, 52) if ENV_FLOATS == 84 else (16, 48)
    n_lights = struct.unpack("<i", struct.pack("<f", E[16]))[0] if ENV_FLOATS == 84 else 8
    for i in range(n_lights):
        lp = E[lp0 + i * 4: lp0 + i * 4 + 4]
        lc = E[lc0 + i * 4: lc0 + i * 4 + 4]
        dx, dy, dz = lp[0] - wx, lp[1] - wy, lp[2] - wz
        d2 = dx * dx + dy * dy + dz * dz
        r2 = lc[3] * lc[3]
        in_range = 0.0 if d2 >= r2 else 1.0
        kp = (nx * dx + ny * dy + nz * dz) / math.sqrt(max(d2, 1e-12)) / (1 + 25 * d2 / max(r2, 1e-12)) * in_range
        kd = nx * lp[0] + ny * lp[1] + nz * lp[2]
        k = max(kp + (kd - kp) * lp[3], 0.0)
        lr += lc[0] * k; lg += lc[1] * k; lb += lc[2] * k
    # linear light: the vertex colour x light encoded by 1/2.2 for a lit draw, the colour as it is unlit
    enc = lambda v: 2.0 ** (math.log2(max(v, 1e-6)) * 0.45454545)
    vc = [1.0, 1.0, 1.0] if D[40] >= 0.5 else col[:3]   # an underlay: the vertex colour's alpha alone
    c = [D[28 + i] * (vc[i] + (enc(vc[i] * l) - vc[i]) * D[32]) for i, l in enumerate((lr, lg, lb))] + [D[31] * col[3]]
    wf = max(cw, 0.0)
    fl = E[4] * wf + E[5]
    fe = 2.0 ** (-E[6] * wf * 1.4426950)
    fe2 = 2.0 ** (-(E[6] * wf) ** 2 * 1.4426950)
    m = E[3]
    f = 1 + (fl - 1) * (1.0 if m >= 0.5 else 0.0)
    f = f + (fe - f) * (1.0 if m >= 1.5 else 0.0)
    f = f + (fe2 - f) * (1.0 if m >= 2.5 else 0.0)
    f = min(max(f, 0.0), 1.0)
    f = 1 + (f - 1) * (1.0 if cw >= 1e-20 else 0.0)
    f = 2.0 ** (math.log2(max(f, 1e-6)) * 0.45454545)
    for i in range(3):
        fogged = E[8 + i] + (c[i] - E[8 + i]) * f
        faded = c[i] * f
        c[i] = fogged + (faded - fogged) * D[33]
    if ENV_FLOATS == 96:
        # the world snap: the world position to the grid, the clip position moved by the view-projection (E 80-95)
        on = 1.0 if E[12] >= 0.5 else 0.0
        V = E[80:96]
        ax, ay, az = wx + E[14], wy + E[15], wz + E[11]   # the grid's anchor (the camera)
        dx = math.floor(ax * E[12] + 0.5) * E[13] - ax
        dy = math.floor(ay * E[12] + 0.5) * E[13] - ay
        dz = math.floor(az * E[12] + 0.5) * E[13] - az
        cx += (V[0] * dx + V[4] * dy + V[8] * dz) * on
        cy += (V[1] * dx + V[5] * dy + V[9] * dz) * on
        cz += (V[2] * dx + V[6] * dy + V[10] * dz) * on
        cw += (V[3] * dx + V[7] * dy + V[11] * dz) * on
    else:
        on = (1.0 if E[12] >= 0.5 else 0.0) * (1.0 if cw >= 1e-6 else 0.0)
        t = 1 / max(cw, 1e-6)
        sx = math.floor(cx * t * E[12] + 0.5) * E[13] * cw
        sy = math.floor(cy * t * E[12] + 0.5) * E[13] * cw
        cx = cx + (sx - cx) * on
        cy = cy + (sy - cy) * on
    pos_out = [cx, cy * flip, (cz + cw) * 0.5, cw]
    return pos_out, [min(max(v, 0.0), 1.0) for v in c], D[34]


def random_case():
    proj = perspective(rng.uniform(40, 80), 16 / 9, 0.3, 100)
    view = [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]]
    world = rand_world()
    mvp = mul(mul(proj, view), world)
    D = [0.0] * 44
    for col in range(4):
        for row in range(4):
            D[col * 4 + row] = mvp[row][col]
    for r in range(3):
        for c in range(4):
            D[16 + r * 4 + c] = world[r][c]
    D[28:32] = [rng.uniform(0, 1.5) for _ in range(3)] + [rng.uniform(0, 1)]
    D[32] = float(rng.random() < 0.7)
    D[33] = float(rng.random() < 0.2)
    D[34] = rng.choice([1.0, 0.5, 128 / 255])
    D[35] = float(rng.random() < 0.2)
    sdf = rng.random() < 0.3   # TextMesh Pro: edge, sharpness, uv offset, underlay
    D[36], D[37] = (rng.random(), rng.random()) if sdf else (1.0, 1.0)
    D[38], D[39] = (rng.uniform(-0.01, 0.01), rng.uniform(-0.01, 0.01)) if sdf else (0.0, 0.0)
    D[40] = float(sdf and rng.random() < 0.5)
    E = [0.0] * ENV_FLOATS
    E[0:3] = [rng.uniform(0, 0.6) for _ in range(3)]
    mode = rng.choice([0, 1, 2, 3])
    E[3] = float(mode)
    fs, fe = rng.uniform(0, 10), rng.uniform(5, 60)
    E[4], E[5] = (-1 / (fe - fs), fe / (fe - fs)) if fe > fs else (0.0, 1.0)
    E[6] = rng.uniform(0, 0.2)
    E[8:11] = [rng.uniform(0, 1) for _ in range(3)]
    snap = rng.choice([0.0, 64.0, 128.0]) if ENV_FLOATS == 96 else rng.choice([0.0, 160.0, 160.0])
    E[12], E[13] = snap, (1 / snap if snap else 0.0)
    if ENV_FLOATS == 96:
        E[14], E[15], E[11] = rng.uniform(-20, 20), rng.uniform(-20, 20), rng.uniform(-20, 20)
    if ENV_FLOATS == 96:
        vp = mul(proj, view)
        for col_ in range(4):
            for row in range(4):
                E[80 + col_ * 4 + row] = vp[row][col_]
    n = rng.randint(0, 8)
    lp0, lc0 = (20, 52) if ENV_FLOATS == 84 else (16, 48)
    if ENV_FLOATS == 84:
        E[16] = struct.unpack("<f", struct.pack("<i", n))[0]
    for i in range(n):
        directional = rng.random() < 0.3
        if directional:
            d = [rng.uniform(-1, 1) for _ in range(3)]
            l = math.sqrt(sum(v * v for v in d)) or 1
            E[lp0 + i * 4: lp0 + i * 4 + 4] = [v / l for v in d] + [1.0]
        else:
            E[lp0 + i * 4: lp0 + i * 4 + 4] = [rng.uniform(-8, 8), rng.uniform(-5, 5), rng.uniform(-30, 2), 0.0]
        E[lc0 + i * 4: lc0 + i * 4 + 4] = [rng.uniform(0, 2) for _ in range(3)] + [rng.uniform(0, 25)]
    pos = [rng.uniform(-2, 2) for _ in range(3)]
    nrm = [0.0, 0.0, 0.0] if D[35] else [rng.uniform(-1, 1) for _ in range(3)]
    uv = [rng.uniform(0, 1), rng.uniform(0, 1)]
    col = [rng.randint(0, 255) / 255 for _ in range(4)]
    return [f32(v) for v in D], [f32(v) if not (ENV_FLOATS == 84 and k == 16) else v for k, v in enumerate(E)], pos, nrm, uv, col


builds = [build(True), build(False)]
worst = {"pos": 0.0, "color": 0.0, "blend": 0.0, "opt_vs_plain": 0.0}
bad = 0
for case in range(count):
    D, E, pos, nrm, uv, col = random_case()
    flip = -1.0 if rng.random() < 0.5 else 1.0
    push = [2 / 1280, flip * 2 / 720, -1.0, -flip]
    outs = []
    for container, consts, resources, loops in builds:
        k = dict(consts)
        for kind, _set, _binding, reg, regs in resources:
            if kind == "push":
                k[reg] = list(push)
            elif kind == "uniform":
                block = D if _set == 1 else E
                raw = struct.pack("<%df" % len(block), *[v if not isinstance(v, int) else v for v in block])
                if _set == 2 and ENV_FLOATS == 84:
                    raw = bytearray(raw)
                    struct.pack_into("<i", raw, 64, struct.unpack("<i", struct.pack("<f", E[16]))[0])
                    raw = bytes(raw)
                raw = raw + b"\0" * (16 * regs - len(raw))
                for r in range(regs):
                    k[reg + r] = list(struct.unpack_from("<4f", raw, 16 * r))
        fetched = []

        def fetch(n, f, index, fetched=fetched):
            fetched.append((n, f))
            loc = {0: pos + [1.0], 1: nrm + [0.0], 2: uv + [0.0, 1.0], 3: col}
            return loc[PERM[(f.dword_0 >> 12) & 63]]   # the fetch's destination register -> its location
        lp = {}
        n_lights = struct.unpack("<i", struct.pack("<f", E[16]))[0] if ENV_FLOATS == 84 else 8
        for m in loops:
            if m[0] == "block_loop":
                lp[m[1]] = n_lights
            elif m[0] == "fixed_loop":
                lp[m[1]] = m[2]
        r = simulate.run(container, registers={0: [0.0] * 4}, constants=k, loops=lp, vertex_fetch=fetch)
        if probe and case == 0:
            print("fetches", fetched)
            print("exports", {kk: [round(v, 4) for v in vv] for kk, vv in r.exports.items()})
            print("loops manifest", loops)
        outs.append(r.exports)
    want_pos, want_col, want_blend = ref(D, E, pos, nrm, col, flip)
    got = outs[0]
    gp = got.get(62, [0] * 4)
    scale = max(1e-6, abs(want_pos[3]))
    dp = max(abs(a - b) for a, b in zip(gp, want_pos)) / scale
    snap_step = (1.5 / E[12] if E[12] else 0) if ENV_FLOATS != 96 else 0
    if snap_step and dp <= snap_step * 2:
        dp = min(dp, max(abs(gp[2] - want_pos[2]), abs(gp[3] - want_pos[3])) / scale)
    gc = got.get(0, [0] * 4)
    dc = max(abs(a - b) for a, b in zip(gc, want_col))
    gb = got.get(2, [0] * 4)
    db = max(abs(gb[3] - want_blend), abs(gb[0] - D[36]), abs(gb[1] - D[37]))
    gu = got.get(1, [0] * 4)
    db = max(db, abs(gu[0] - (uv[0] + D[38])), abs(gu[1] - (uv[1] + D[39])))
    do = max(abs(a - b) for kk in (62, 0, 1, 2) for a, b in zip(outs[0].get(kk, [0] * 4), outs[1].get(kk, [0] * 4)))
    if any(not math.isfinite(v) for kk in (62, 0, 1, 2) for v in got.get(kk, [0] * 4)):
        bad += 1
        print("NaN/inf in case", case, {kk: got.get(kk) for kk in (62, 0, 1, 2)})
    worst["pos"] = max(worst["pos"], dp)
    worst["color"] = max(worst["color"], dc)
    worst["blend"] = max(worst["blend"], db)
    worst["opt_vs_plain"] = max(worst["opt_vs_plain"], do)
    if dc > 2 / 255 or dp > 1e-3:
        bad += 1
        if bad <= 5:
            print("case", case, "pos", [round(v, 5) for v in gp], "want", [round(v, 5) for v in want_pos],
                  "col", [round(v, 4) for v in gc], "want", [round(v, 4) for v in want_col], "D35", D[35], "mode", E[3])
print("cases", count, "bad", bad, "worst", {k: float("%.3g" % v) for k, v in worst.items()},
      "container bytes", len(builds[0][0]), "plain", len(builds[1][0]))
