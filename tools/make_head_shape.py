"""Make the character maker's head shapes (src/core/headshape.inc) in Blender.

Run:  blender -b --python tools/make_head_shape.py -- <data folder> [src/core/headshape.inc]

The data folder holds the MakeHuman base mesh (base.obj, hm08) and its six young adult ethnic targets
(<african|asian|caucasian>-<male|female>.target), all released as CC0 by the MakeHuman project (see
licenses/makehuman-assets.txt). Missing files are fetched from the project's repositories:
  makehuman/data/3dobjs/base.obj (makehumancommunity/makehuman)
  src/mpfb/data/targets/macrodetails/<ethnic>-<gender>-young.target.gz (makehumancommunity/mpfb2)

For each body (male, female) the three targets are mixed evenly onto the base mesh, the head is cut from the neck,
and Blender's ray caster (mathutils.bvhtree) measures the head's surface on a grid: rows by height (t: 0 the chin's
underside .. 1 the crown), columns by angle round a vertical axis through the middle of the skull (0 straight ahead,
+pi/2 the +x side). Each cell is the distance from that axis, from outside in (the face, lips, nose, the eyeballs in
their lids), except over the ears, which the game draws itself: there it's the head under them (from the axis out).
Where the neck was cut away the bottom is closed in smoothly. The faces are made symmetric.

The game reads it in npcHeadPoint (core/npc.cpp): x = sin(a) r R width, z = cos(a) r (hw/hd) R depth, so a head
bone's own size and proportions still apply. Landmarks (eyes, mouth, nose, brow, ears) are written too: the eyes,
paint and glasses are placed by them.
"""
import sys, os, math, gzip, urllib.request
import numpy as np

try:
    from mathutils.bvhtree import BVHTree
    from mathutils import Vector
except ImportError:
    sys.exit("Run this inside Blender: blender -b --python tools/make_head_shape.py -- <data folder> [out]")

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not args: sys.exit(__doc__)
DATA = args[0]
OUT = args[1] if len(args) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "core", "headshape.inc")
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

def group_verts(grp): return sorted({i for f, gg in zip(F, G) if gg == grp for i in f})

CUT = False   # (True: the neck left out below a line from under the chin to the nape; False: kept down to the chin's height)
NECK_R, NECK_BACK, NECK_TOP = 0.48, 0.0, 0.25   # (the game's neck, as a share of the head's half-width; drawn in below t NECK_TOP)
ROWS, COLS, APOW = 97, 128, 1.45     # COLS columns round (the first again at the end), denser at the front
def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

def ang_of(k):
    u = -1 + 2.0 * k / COLS
    return math.pi * math.copysign(abs(u) ** APOW, u)

def shape(gender):
    P = mixed(gender)   # decimetres, y up, z forward, x to the figure's left
    E = P[group_verts("helper-l-eye")].mean(0)
    body = group_verts("body")
    mid = [i for i in body if abs(P[i, 0]) < 0.012 and P[i, 1] > E[1] - 2.6]
    prof = np.array([(P[i, 1] - E[1], P[i, 2]) for i in mid])            # (height above the eyes, forward)
    front = prof[prof[:, 1] > 0.6]
    # the chin's underside: the lowest front point before the neck turns down and back (the face is forward of z 1.0)
    chin = front[(front[:, 1] > 1.0) & (front[:, 0] < -0.6) & (front[:, 0] > -1.6)]
    y0 = chin[:, 0].min()
    y1 = prof[:, 0].max()                                                  # the crown
    Hh = y1 - y0
    nose = front[(front[:, 0] > -0.7) & (front[:, 0] < 0.0)]
    tip = nose[nose[:, 1].argmax()]                                        # the nose's tip
    lips = front[(front[:, 0] > tip[0] - 0.5) & (front[:, 0] < tip[0] - 0.15)]
    # where the lips meet: the deepest point between the upper lip's fullest and the lower lip's
    order = lips[lips[:, 0].argsort()]
    zs = order[:, 1]
    best = None
    for i in range(2, len(order) - 2):
        if zs[i] < zs[:i].max() - 0.01 and zs[i] < zs[i + 1:].max() - 0.01 and (best is None or zs[i] < best[1]): best = order[i]
    stomion = best if best is not None else order[len(order) // 2]
    glab = front[(front[:, 0] > 0.05) & (front[:, 0] < 0.35)]
    gz = glab[:, 1].max()                                                  # the brow's front
    back = prof[prof[:, 1] < 0.6]
    bz = back[(back[:, 0] > -0.3)][:, 1].min()                             # the back of the skull
    zc = (gz + bz) / 2                                                      # the axis: the middle of the skull, front to back
    print(gender, f"head {Hh*100:.0f} mm, eyes {-y0*100:.0f} mm above the chin, axis z {zc:.3f}")

    # the surface, smoothed: the body and the eyeballs as a Blender mesh under a subdivision surface (the base mesh's
    # flat faces made the skin look lumpy), the eyeballs marked by their material
    import bpy
    kept = [(f, gg) for f, gg in zip(F, G) if gg in ("body", "helper-l-eye", "helper-r-eye")]
    me = bpy.data.meshes.new("head_" + gender)
    me.from_pydata([tuple(p) for p in P], [], [f for f, _ in kept])
    for nm in ("skin", "eye"): me.materials.append(bpy.data.materials.get(nm) or bpy.data.materials.new(nm))
    me.polygons.foreach_set("material_index", [0 if gg == "body" else 1 for _, gg in kept])
    me.update()
    ob = bpy.data.objects.new("head_" + gender, me)
    bpy.context.scene.collection.objects.link(ob)
    sub = ob.modifiers.new("smooth", "SUBSURF")
    sub.levels = sub.render_levels = 2
    ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    m2 = ev.to_mesh()
    isEye = [p.material_index == 1 for p in m2.polygons]
    tree = BVHTree.FromPolygons([v.co.copy() for v in m2.vertices], [list(p.vertices) for p in m2.polygons])
    print(gender, "smoothed surface:", len(m2.polygons), "faces")

    # the neck is left out: a hit below a line from under the chin to the nape doesn't count
    def above(p):
        za, ya = 0.9, y0 - 0.13   # (under the chin, where the neck starts)
        zb, yb = -0.25, -0.62     # (the nape)
        yl = ya + (yb - ya) * (p[2] - za) / (zb - za)
        return p[1] - E[1] > yl

    R = np.full((ROWS, COLS + 1), np.nan)
    eye = np.zeros((ROWS, COLS + 1), bool)   # (the eyeball showing between the lids: painted white)
    for r in range(ROWS):
        t = r / (ROWS - 1)
        y = E[1] + y0 + t * Hh
        for k in range(COLS + 1):
            a = ang_of(k)
            d = Vector((-math.sin(a), 0, math.cos(a)))   # (the figure's x is to its left: the game's +x is its right)
            axis = Vector((0, y, zc))
            hit = tree.ray_cast(axis + d * 4.0, -d, 4.0)
            if hit[0] is None or (CUT and not above(hit[0])): continue
            R[r, k] = (hit[0] - axis).length
            eye[r, k] = isEye[hit[2]]
    # symmetric
    for k in range(COLS + 1):
        k2 = COLS - k
        a, b = R[:, k], R[:, k2]
        R[:, k] = np.where(np.isnan(a), b, np.where(np.isnan(b), a, (a + b) / 2))
        eye[:, k] = eye[:, k] | eye[:, k2]
    rE = int(round(-y0 / Hh * (ROWS - 1)))
    hw0 = max(R[rE, k] for k in range(COLS + 1) if abs(abs(ang_of(k)) - math.pi / 2) < 0.04 and not np.isnan(R[rE, k]))
    # the ears are the game's own: over where they were, the side of the head is filled in smoothly from round it
    # (each cell the average of its neighbours, many times over: the smoothest surface meeting its edge)
    ts = np.arange(ROWS) / (ROWS - 1)
    earTop = (0.12 - y0) / Hh                                  # (a little above the eyes)
    earBot = (tip[0] - 0.25 - y0) / Hh                         # (well under the nose's tip: the lobe)
    zone = np.zeros((ROWS, COLS + 1), bool)
    for r in range(ROWS):
        for k in range(COLS + 1):
            zone[r, k] = earBot < ts[r] < earTop and 1.0 < abs(ang_of(k)) < 2.3 and not np.isnan(R[r, k])
    for _ in range(600):
        S = R.copy()
        for r, k in zip(*np.where(zone)):
            nb = [R[r + 1, k], R[r - 1, k], R[r, k + 1 if k < COLS else 1], R[r, k - 1 if k > 0 else COLS - 1]]
            nb = [x for x in nb if not np.isnan(x)]
            S[r, k] = sum(nb) / len(nb)
        R = S
    ear = zone
    # the bottom closed in where the neck was cut: from the lowest row measured, down to the axis at t 0
    for k in range(COLS + 1):
        col = R[:, k]
        ok = np.where(~np.isnan(col))[0]
        if len(ok) == 0: continue
        i0 = ok[0]
        r0 = col[i0]
        for r in range(i0):   # (a quarter ellipse: round, not a cone)
            t, t0 = r / (ROWS - 1), i0 / (ROWS - 1)
            col[r] = r0 * math.sqrt(max(0.0, 1 - ((t0 - t) / max(t0, 1e-6)) ** 2)) if t0 > 0 else r0
        for r in range(i0, ROWS):   # (holes above: from below)
            if np.isnan(col[r]): col[r] = col[r - 1]
        R[:, k] = col
    def smooth(mask, n):   # each marked cell the average of itself and its four neighbours, n times
        nonlocal R
        for _ in range(n):
            S = R.copy()
            for r, k in zip(*np.where(mask)):
                if r == 0 or r == ROWS - 1: continue
                nb = [R[r + 1, k], R[r - 1, k], R[r, k + 1 if k < COLS else 1], R[r, k - 1 if k > 0 else COLS - 1]]
                S[r, k] = (R[r, k] * 2 + sum(nb)) / 6
            R = S
    # where the filled-in ear patch meets the measured side of the head: blended, no crease
    grown = zone.copy()
    for _ in range(4):
        g2 = grown.copy()
        g2[1:, :] |= grown[:-1, :]; g2[:-1, :] |= grown[1:, :]; g2[:, 1:] |= grown[:, :-1]; g2[:, :-1] |= grown[:, 1:]
        grown = g2
    smooth(grown & ~zone, 12)
    # below the jaw, at the sides and back, the base mesh's neck is thicker than the game's own neck: drawn in toward a
    # neck-sized circle behind the middle (NECK_R half-widths across, NECK_BACK behind), more the lower it is, never out
    if not CUT:
        for r in range(ROWS):
            w = smoothstep(NECK_TOP, 0.0, ts[r])
            if w <= 0: continue
            for k in range(COLS + 1):
                a = ang_of(k)
                side = smoothstep(0.55, 1.2, abs(a))
                c = NECK_BACK * hw0
                neck = -c * math.cos(a) + math.sqrt(max(0.0, (NECK_R * hw0) ** 2 - (c * math.sin(a)) ** 2))
                if R[r, k] > neck: R[r, k] += (neck - R[r, k]) * w * side
    # the jaw's underside and the back of the neck, where the cut was: smoothed (the cut's edge was ragged)
    low = np.zeros_like(zone)
    for r in range(1, ROWS):
        for k in range(COLS + 1):
            low[r, k] = ts[r] < 0.34 and abs(ang_of(k)) > 0.75
    smooth(low, 60)
    # no pits: the mouth's corners and the gap between the lips (a ray went in between them) filled to 1.2 mm deep
    for _ in range(3):
        for r in range(2, ROWS - 2):
            for k in range(COLS + 1):
                if abs(ang_of(k)) > 1.0: continue
                m = 0.5 * (R[r - 2, k] + R[r + 2, k]) - 0.012
                if R[r, k] < m: R[r, k] = m
    R[-1, :] = 0   # (the crown: one point)
    R[0, :] = 0   # (the underside of the chin: closed, flat)
    # sizes for the game: half the width (the widest at the sides) and half the depth (brow to back)
    kside = [k for k in range(COLS + 1) if abs(abs(ang_of(k)) - math.pi / 2) < 0.04]
    hw = max(R[r, k] for r in range(ROWS) for k in kside)
    hd = (gz - bz) / 2
    # the profile straight ahead, as measured: the nose's tip is the furthest forward below the eyes, the lips the two
    # fullest points below it and where they meet the deepest between them
    ts = np.arange(ROWS) / (ROWS - 1)
    c = R[:, COLS // 2]
    eyeT = -y0 / Hh
    nr = [r for r in range(ROWS) if 0.2 < ts[r] < eyeT - 0.05]
    nose_r = max(nr, key=lambda r: c[r])
    below = [r for r in range(ROWS) if 0.08 < ts[r] < ts[nose_r] - 0.06]
    peaks = [r for r in below if c[r] >= c[r - 1] and c[r] >= c[r + 1]]
    peaks = sorted(peaks, key=lambda r: -c[r])[:2]
    if len(peaks) == 2:
        lo, hi = sorted(peaks)
        mouth_r = min(range(lo, hi + 1), key=lambda r: c[r])
    else:
        mouth_r = below[len(below) // 2]
    print(gender, "profile", [(round(ts[r], 3), round(c[r], 3)) for r in below])
    lm = {
        "eyeT": (-y0) / Hh,
        "eyeAx": E[0] / hw,
        "eyeR": float(np.ptp(P[group_verts("helper-l-eye")][:, 1]) / 2 / Hh),
        "mouthT": ts[mouth_r],
        "noseT": ts[nose_r],
        "browT": (0.18 - y0) / Hh,
        "earT": 0.0,
        "earA": 0.0,
        "hdw": hd / hw,
    }
    # the eye's opening (the eyeball showing between the lids), on the game's +x side: inner and outer corners across
    # (half-widths), bottom and top (t)
    pts = [(R[r, k] * math.sin(ang_of(k)) / hw, ts[r]) for r in range(ROWS) for k in range(COLS + 1) if eye[r, k] and ang_of(k) > 0]
    if pts:
        pa = np.array(pts)
        lm["eyeIn"], lm["eyeOut"] = float(pa[:, 0].min()), float(pa[:, 0].max())
        lm["eyeBot"], lm["eyeTop"] = float(pa[:, 1].min()), float(pa[:, 1].max())
    # the ear: the middle of the cells it covered
    er = [(r, abs(ang_of(k))) for r in range(ROWS) for k in range(COLS + 1) if ear[r, k]]
    if er:
        lm["earT"] = float(np.mean([r for r, _ in er])) / (ROWS - 1)
        lm["earA"] = float(np.mean([a for _, a in er]))
    # how far forward the mouth's corners reach (the lips' width): the lip line's width where it's still in front
    print(gender, {k: round(v, 4) for k, v in lm.items()}, "cells over the ears", len(er))
    return R / hw, lm, eye

shapes = {g: shape(g) for g in ("male", "female")}

with open(OUT, "w") as o:
    o.write("// Generated by tools/make_head_shape.py (Blender) from the MakeHuman base mesh and targets (CC0): the\n")
    o.write("// character maker's head, as distances from its middle line (x half-widths) on a grid of heights and angles.\n")
    o.write("// Don't edit by hand: run the tool again.\n")
    o.write(f"namespace headshape {{\nconstexpr int ROWS = {ROWS}, COLS = {COLS};\nconstexpr double APOW = {APOW};\n")
    o.write("struct Landmarks { double eyeT, eyeAx, eyeR, mouthT, noseT, browT, earT, earA, hdw, eyeIn, eyeOut, eyeBot, eyeTop; };\n")
    for g, (R, lm, eye) in shapes.items():
        o.write(f"constexpr Landmarks {g.upper()}_AT = {{{lm['eyeT']:.4f}, {lm['eyeAx']:.4f}, {lm['eyeR']:.4f}, {lm['mouthT']:.4f}, "
                f"{lm['noseT']:.4f}, {lm['browT']:.4f}, {lm['earT']:.4f}, {lm['earA']:.4f}, {lm['hdw']:.4f}, "
                f"{lm['eyeIn']:.4f}, {lm['eyeOut']:.4f}, {lm['eyeBot']:.4f}, {lm['eyeTop']:.4f}}};\n")
        o.write(f"constexpr unsigned short {g.upper()}[ROWS][COLS + 1] = {{   // x 1/20000\n")
        for r in range(ROWS):
            o.write("{" + ",".join(str(int(round(min(3.2, max(0.0, v)) * 20000))) for v in R[r]) + "},\n")
        o.write("};\n")
    o.write("}  // namespace headshape\n")
print("wrote", OUT)
