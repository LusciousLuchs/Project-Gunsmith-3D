"""Make the character maker's body shapes (src/core/bodyshape.inc) in Blender.

Run:  blender -b --python tools/make_body_shape.py -- <data folder> [src/core/bodyshape.inc]

The data folder is the one tools/make_head_shape.py uses (the MakeHuman base mesh, base.obj, and its six young adult
ethnic targets, all CC0: see licenses/makehuman-assets.txt); missing files are fetched the same way.

For each body (male, female) the three targets are mixed evenly onto the base mesh, smoothed (a subdivision surface)
and measured with Blender's ray caster from inside:

  the torso: rows by height, u = 0 at the hip joints .. 1 at the shoulder joints, from just above the crotch to the
             armpits (above them the arms are in the way: the game keeps its own round shoulders there); each row the
             distance from a straight line up the middle of the body, by angle (0 straight ahead .. pi straight back,
             the same either side). Written in mm with the measured half-width and half-depth (averaged over u 0..0.8),
             so the game sizes it to its own bones.
  the limbs: upper arm (shoulder to elbow), forearm (elbow to wrist), thigh (hip to knee), shin (knee to ankle) and
             neck (neck to skull) as rows along them (t 0..1) and angles round them (0 the front, + toward the outside
             of the body; the forearm's front is the thumb's side), each row divided by its own mean (the shape), and
             that mean against a straight line from end to end (the bulges: calf, biceps, the thigh's top).
Where a ray leaves the limb (into the body at the shoulder or the crotch) a row is filled from its neighbours.

The game reads them in npcTorsoPoint / npcLimbShape (core/npc.cpp); drawCharacterBody (app/npcedit.cpp) puts the
rings round the bones with them.
"""
import sys, os, math, gzip, urllib.request
import numpy as np

try:
    import bpy
    from mathutils.bvhtree import BVHTree
    from mathutils import Vector
except ImportError:
    sys.exit("Run this inside Blender: blender -b --python tools/make_body_shape.py -- <data folder> [out]")

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not args: sys.exit(__doc__)
DATA = args[0]
OUT = args[1] if len(args) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "core", "bodyshape.inc")
os.makedirs(DATA, exist_ok=True)

RAW = "https://raw.githubusercontent.com/makehumancommunity"
def fetch(name, url, gz=False):
    p = os.path.join(DATA, name)
    if not os.path.exists(p):
        print("fetching", url)
        data = urllib.request.urlopen(url).read()
        open(p, "wb").write(gzip.decompress(data) if gz else data)
    return p
fetch("base.obj", RAW + "/makehuman/master/makehuman/data/3dobjs/base.obj")
for e in ("african", "asian", "caucasian"):
    for g in ("male", "female"):
        fetch(f"{e}-{g}.target", f"{RAW}/mpfb2/master/src/mpfb/data/targets/macrodetails/{e}-{g}-young.target.gz", True)

V, F, G, g = [], [], [], "?"
for line in open(os.path.join(DATA, "base.obj")):
    if line.startswith("v "): V.append([float(a) for a in line.split()[1:4]])
    elif line.startswith("g "): g = line.split()[1]
    elif line.startswith("f "):
        F.append([int(p.split("/")[0]) - 1 for p in line.split()[1:]]); G.append(g)
V = np.array(V)

def mixed(gender):
    D = np.zeros_like(V)
    for e in ("african", "asian", "caucasian"):
        for line in open(os.path.join(DATA, f"{e}-{gender}.target")):
            if line[0] == "#" or not line.strip(): continue
            a = line.split(); D[int(a[0])] += np.array([float(x) for x in a[1:4]]) / 3
    return V + D

_gv = {}
def group_verts(grp):
    if grp not in _gv: _gv[grp] = sorted({i for f, gg in zip(F, G) if gg == grp for i in f})
    return _gv[grp]

T_ROWS, T_COLS, T_LO, T_HI = 47, 25, -0.15, 1.0      # torso rows u T_LO..T_HI, columns 0..pi
L_ROWS, L_COLS = 21, 24                               # limb rows t 0..1, columns round (0..2pi, not repeated)
LIMBS = [   # name, from joint, to joint, front (None: the thumb's side), rows trusted (t)
    ("UPPERARM", "l-shoulder", "l-elbow", (0, 0, 1), (0.18, 1.0)),
    ("FOREARM", "l-elbow", "l-hand", None, (0.05, 0.97)),
    ("THIGH", "l-upper-leg", "l-knee", (0, 0, 1), (0.16, 1.0)),
    ("SHIN", "l-knee", "l-ankle", (0, 0, 1), (0.0, 0.97)),
    ("NECK", "neck", "head", (0, 0, 1), (0.0, 0.45)),
]

def surface(P, name):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in P], [], [f for f, gg in zip(F, G) if gg == "body"])
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    sub = ob.modifiers.new("smooth", "SUBSURF")
    sub.levels = sub.render_levels = 2
    m2 = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    return BVHTree.FromPolygons([v.co.copy() for v in m2.vertices], [list(p.vertices) for p in m2.polygons])

def out_from(tree, o, d, far=4.0):
    h = tree.ray_cast(Vector(o), Vector(d), far)   # (from inside: the first surface on the way out)
    return float("nan") if h[0] is None else (h[0] - Vector(o)).length

def smooth_rows(A, n=1, wrap=True):
    for _ in range(n):
        B = A.copy()
        B[1:-1] = (A[:-2] + 2 * A[1:-1] + A[2:]) / 4
        A = B
        if wrap: A = (np.roll(A, 1, 1) + 2 * A + np.roll(A, -1, 1)) / 4
        else:
            B = A.copy(); B[:, 1:-1] = (A[:, :-2] + 2 * A[:, 1:-1] + A[:, 2:]) / 4; A = B
    return A

def torso(P, tree, gender):
    J = lambda j: P[group_verts("joint-" + j)].mean(0)
    yh, ys = J("l-upper-leg")[1], J("l-shoulder")[1]
    us = np.linspace(T_LO, T_HI, T_ROWS)
    # the middle line: straight through the middle of front and back over the trunk (u 0..0.8)
    mids = []
    for u in np.linspace(0, 0.8, 17):
        y = yh + u * (ys - yh)
        f = out_from(tree, (0, y, 0), (0, 0, 1)); b = out_from(tree, (0, y, 0), (0, 0, -1))
        mids.append((u, (f - b) / 2))
    mids = np.array(mids)
    zb, za = np.polyfit(mids[:, 0], mids[:, 1], 1)
    R = np.full((T_ROWS, T_COLS), np.nan)
    for r, u in enumerate(us):
        y = yh + u * (ys - yh)
        o = (0, y, za + zb * u)
        for k in range(T_COLS):
            ph = math.pi * k / (T_COLS - 1)
            a = out_from(tree, o, (math.sin(ph), 0, math.cos(ph)))
            b = out_from(tree, o, (-math.sin(ph), 0, math.cos(ph)))
            R[r, k] = np.nanmean([a, b])
    # (a ray that got out into an arm: far past its neighbours round the row) -> from the row below
    for r in range(1, T_ROWS):
        for k in range(T_COLS):
            side = 0.25 * math.pi < math.pi * k / (T_COLS - 1) < 0.8 * math.pi
            if us[r] > 0.6 and side and not (R[r, k] < 1.08 * R[r - 1, k] + 0.03): R[r, k] = R[r - 1, k]
    R = smooth_rows(R, 1, wrap=False)
    W = float(np.mean([R[r, T_COLS // 2] for r, u in enumerate(us) if 0 <= u <= 0.8]))
    D = float(np.mean([(R[r, 0] + R[r, -1]) / 2 for r, u in enumerate(us) if 0 <= u <= 0.8]))
    print(gender, f"torso: hips to shoulders {(ys - yh) * 100:.0f} mm, half-width {W * 100:.0f}, half-depth {D * 100:.0f}, middle line z {za * 100:.0f} + {zb * 100:.0f} u")
    for r in range(0, T_ROWS, 2):
        print(f"   u {us[r]:5.2f}: " + " ".join(f"{v * 100:5.1f}" for v in R[r, ::2]))
    return R * 100, W * 100, D * 100

def limb(P, tree, gender, spec):
    name, j0, j1, front, (lo, hi) = spec
    J = lambda j: P[group_verts("joint-" + j)].mean(0)
    A, B = J(j0), J(j1)
    ax = (B - A) / np.linalg.norm(B - A)
    if front is None:   # the forearm: the thumb's side
        front = J("l-finger-1-1") - J("l-finger-5-1")
    f = np.array(front, float); f -= f.dot(ax) * ax; f /= np.linalg.norm(f)
    l = np.cross(f, ax)   # (the outside of the body: +x is the figure's left; for the forearm the back of the hand)
    R = np.full((L_ROWS, L_COLS), np.nan)
    for r in range(L_ROWS):
        t = r / (L_ROWS - 1)
        o = A + (B - A) * t
        for k in range(L_COLS):
            ph = 2 * math.pi * k / L_COLS
            R[r, k] = out_from(tree, o, math.cos(ph) * f + math.sin(ph) * l)
    ts = np.arange(L_ROWS) / (L_ROWS - 1)
    good = (ts >= lo - 1e-9) & (ts <= hi + 1e-9)
    # rays that left the limb (into the body): far past the row's middle value
    for r in range(L_ROWS):
        med = np.nanmedian(R[r])
        bad = ~(R[r] < 1.5 * med)
        if bad.mean() > 0.25: good[r] = False
        elif bad.any():
            for k in np.where(bad)[0]:
                nb = [R[r, (k + d) % L_COLS] for d in (-2, -1, 1, 2) if not bad[(k + d) % L_COLS]]
                R[r, k] = np.mean(nb) if nb else med
    gi = np.where(good)[0]
    for r in range(L_ROWS):   # untrusted rows: the nearest trusted one's shape at its own size
        if not good[r]: R[r] = R[gi[np.argmin(abs(gi - r))]]
    R = smooth_rows(R, 1)
    m = R.mean(1)
    S = R / m[:, None]
    fit = np.polyfit(ts[good], m[good], 1)
    Pt = m / np.polyval(fit, ts)
    if name == "NECK": Pt[:] = 1
    Pt[~good] = np.interp(ts[~good], ts[good], Pt[good])
    print(gender, name, f"{np.linalg.norm(B - A) * 100:.0f} mm, mean radius {m[good].min() * 100:.0f}..{m[good].max() * 100:.0f}, bulge {Pt.min():.3f}..{Pt.max():.3f}, flat {S.min():.2f}..{S.max():.2f}")
    return S, Pt

data = {}
for gender in ("male", "female"):
    P = mixed(gender)
    tree = surface(P, "body_" + gender)
    data[gender] = (torso(P, tree, gender), {s[0]: limb(P, tree, gender, s) for s in LIMBS})

with open(OUT, "w") as o:
    o.write("// Generated by tools/make_body_shape.py (Blender) from the MakeHuman base mesh and targets (CC0): the\n")
    o.write("// character maker's torso and limbs as measured cross-sections. Don't edit by hand: run the tool again.\n")
    o.write(f"namespace bodyshape {{\nconstexpr int T_ROWS = {T_ROWS}, T_COLS = {T_COLS}, L_ROWS = {L_ROWS}, L_COLS = {L_COLS};\n")
    o.write(f"constexpr double T_LO = {T_LO}, T_HI = {T_HI};\n")
    o.write("enum { UPPERARM, FOREARM, THIGH, SHIN, NECK, LIMBS };\n")
    for g, ((R, W, D), L) in data.items():
        G_ = g.upper()
        o.write(f"constexpr double {G_}_W = {W:.2f}, {G_}_D = {D:.2f};   // half-width and half-depth, mm (u 0..0.8)\n")
        o.write(f"constexpr float {G_}_TORSO[T_ROWS][T_COLS] = {{   // mm from the middle line, u T_LO..T_HI by angle 0 (front) .. pi (back)\n")
        for r in range(T_ROWS): o.write("{" + ",".join(f"{v:.1f}f" for v in R[r]) + "},\n")
        o.write("};\n")
        o.write(f"constexpr float {G_}_LIMB[LIMBS][L_ROWS][L_COLS + 1] = {{   // each row: its shape round (x its mean), then the bulge along\n")
        for s in LIMBS:
            S, Pt = L[s[0]]
            o.write("{   // " + s[0].lower() + "\n")
            for r in range(L_ROWS): o.write("{" + ",".join(f"{v:.3f}f" for v in S[r]) + f",{Pt[r]:.3f}f}},\n")
            o.write("},\n")
        o.write("};\n")
    o.write("}  // namespace bodyshape\n")
print("wrote", OUT)
