"""Make the characters' low-poly models (src/core/charmodels.inc) in Blender.

Run:  blender -b --python tools/make_character_models.py -- <data folder> [src/core/charmodels.inc]

The data folder is the one tools/make_head_shape.py uses (the MakeHuman base mesh, base.obj, and its six young adult
ethnic targets, all CC0: see licenses/makehuman-assets.txt); missing files are fetched the same way.

For each body (male, female) the three targets are mixed evenly onto the base mesh and Blender makes:

  body    the skin from the head to the feet, hands cut off at the wrists, rigged to the game's bones (Pelvis, Chest,
          Neck, Head, Upper arm, Forearm, Hand, Thigh, Shin, Foot) with Blender's automatic (bone heat) weights, then
          decimated (collapse, symmetric) to a few thousand triangles; the head's faces are written as their own mesh
          ("head"), its texture coordinates the head paint's (u round the head, v up it), the rest smart-UV-unwrapped
          for the clothes' paint
  hand    one hand (the figure's left, the game's hand space: x along the fingers, y out of the palm, z from the index
          finger to the little one, mm), rigged to the game's hand bones (core/hand.cpp) and a wrist bone
  hair    short, long, ponytail and bun, built round the measured head in its own units (x and z by the head's half
          width and half depth, y as t up it), so they fit any head the game sizes
  clothes shells over the body, rigged like it: a jacket, a shop coat, a collar, boots (ankle and tall), aprons (shop,
          bib, leather), a belt and tool belts; each face tagged with a part number (cloth, trim, metal, ...)

The game skins them on the CPU (app/charmesh.cpp) and paints the body and clothes for each look.
"""
import sys, os, math, gzip, re, time, urllib.request
import numpy as np

try:
    import bpy, bmesh
    from mathutils import Vector, Matrix
    from mathutils.bvhtree import BVHTree
except ImportError:
    sys.exit("Run this inside Blender: blender -b --python tools/make_character_models.py -- <data folder> [out]")

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not args: sys.exit(__doc__)
DATA = args[0]
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = args[1] if len(args) > 1 else os.path.join(HERE, "..", "src", "core", "charmodels.inc")
DEBUG_OBJ = os.environ.get("CHARMODEL_OBJ")   # (a folder: each mesh also written as .obj there, to look at)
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
# MakeHuman's own skin weights for its standard rig (CC0): which corners are arm, used only to lengthen the arms
fetch("weights.default.json", RAW + "/mpfb2/master/src/mpfb/data/rigs/standard/weights.default.json")

V, F, G, g = [], [], [], "?"
for line in open(os.path.join(DATA, "base.obj")):
    if line.startswith("v "): V.append([float(a) for a in line.split()[1:4]])
    elif line.startswith("g "): g = line.split()[1]
    elif line.startswith("f "):
        F.append([int(p.split("/")[0]) - 1 for p in line.split()[1:]]); G.append(g)
V = np.array(V)
GROUPS = {}
for f, gg in zip(F, G): GROUPS.setdefault(gg, set()).update(f)

def mixed(gender):
    D = np.zeros_like(V)
    for e in ("african", "asian", "caucasian"):
        for line in open(os.path.join(DATA, f"{e}-{gender}.target")):
            if line[0] == "#" or not line.strip(): continue
            a = line.split(); D[int(a[0])] += np.array([float(x) for x in a[1:4]]) / 3
    return V + D

# the measured head's landmarks (tools/make_head_shape.py): its size comes from them, so the game's head bone and the
# measured shape it draws the face, eyes and glasses by fit this mesh exactly
HS = open(os.path.join(HERE, "..", "src", "core", "headshape.inc")).read()
def landmarks(which):
    m = re.search(which + r"_AT = \{([^}]*)\}", HS)
    v = [float(x) for x in m.group(1).split(",")]
    return dict(zip(["eyeT", "eyeAx", "eyeR", "mouthT", "noseT", "browT", "earT", "earA", "hdw"], v))

SCALE = 0.001   # (Blender works in metres; everything written is mm)
def clear_scene():
    for ob in list(bpy.data.objects): bpy.data.objects.remove(ob, do_unlink=True)
    for me in list(bpy.data.meshes): bpy.data.meshes.remove(me)
    for a in list(bpy.data.armatures): bpy.data.armatures.remove(a)

def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

def norm(v):
    v = np.asarray(v, float); l = np.linalg.norm(v)
    return v / l if l > 1e-12 else v

def soften_nipples(P, gender):
    """(0.10.23, the owner's: "the nipples on the female model are exaggerated and huge"; "the bust size isn't the
    problem, it's that the nipples are extremely visible") the breast's own curve is fitted from the skin round each
    nipple (a ring 20-45 mm out), and the nipple and areola inside it are laid down onto that curve: the bust keeps its
    size and shape, the point on it goes. (Smoothing alone hardly touched it: on this mesh the nipple is a bump about
    as wide as the gaps between its corners.)"""
    faces = [f for f, gg in zip(F, G) if gg == "body"]
    nb = {}
    for f in faces:
        for i in range(len(f)):
            a, b = f[i], f[(i + 1) % len(f)]
            nb.setdefault(a, set()).add(b); nb.setdefault(b, set()).add(a)
    idx = np.array(sorted(nb))
    Q = P[idx]
    H = Q[:, 1].max() - Q[:, 1].min()
    y0 = Q[:, 1].min()
    R0, R1 = (16.0, 24.0) if gender == "female" else (10.0, 16.0)   # (laid flat inside R0, blended out to R1)
    P = P.copy()
    for side in (-1, 1):
        m = (Q[:, 1] > y0 + 0.64 * H) & (Q[:, 1] < y0 + 0.80 * H) & (Q[:, 0] * side > 40) & (Q[:, 0] * side < 160)
        if not m.any(): continue
        ti = idx[m][np.argmax(Q[m][:, 2])]
        tip = P[ti].copy()
        front = P[idx][:, 2] > tip[2] - 45                    # (the front of the chest only: not the back behind it)
        d = np.where(front, np.linalg.norm(P[idx][:, :2] - tip[:2], axis=1), 1e9)   # (across the front: x and y)
        ann = idx[(d > R1 - 2) & (d < R1 + 22)]
        X = P[ann][:, 0] - tip[0]; Y = P[ann][:, 1] - tip[1]
        A = np.stack([np.ones_like(X), X, Y, X * X, X * Y, Y * Y], 1)
        coef, *_ = np.linalg.lstsq(A, P[ann][:, 2], rcond=None)
        def curve(x, y):
            x -= tip[0]; y -= tip[1]
            return coef @ np.array([1, x, y, x * x, x * y, y * y])
        before = tip[2] - curve(tip[0], tip[1])
        near = idx[d < R1]
        for v in near:
            r = float(np.hypot(P[v][0] - tip[0], P[v][1] - tip[1]))
            w = 1.0 - smoothstep(R0, R1, r)
            z = curve(P[v][0], P[v][1])
            if P[v][2] > z: P[v][2] += (z - P[v][2]) * w
        for _ in range(4):   # (a light blend over the edge of the patch)
            upd = {}
            for v in idx[d < R1 + 6]:
                c = P[list(nb[v])].mean(0)
                upd[v] = P[v] + (c - P[v]) * 0.3
            for v, q in upd.items(): P[v] = q
        after = P[ti][2] - curve(P[ti][0], P[ti][1])
        print(gender, f"nipple at {tip[0]:.0f},{tip[1]:.0f}: stood {before:.1f} mm off the breast's curve -> {after:.1f} "
              f"(tip {tip[2]:.1f} -> {P[ti][2]:.1f}, {len(near)} corners)")
    return P

# (0.10.29) The base mesh's arms are short for its height (shoulder to wrist 519 mm on a 1.73 m man, 443 on a 1.59 m
# woman; a real arm is about 0.18 and 0.145 of the height from the shoulder joint to the elbow and on to the wrist,
# ~560 / ~515), which left the characters reaching for every gun. Each arm is stretched along its own bones: a corner
# moves by the share of it that is upper arm (or forearm) times how far down that bone it is, and everything past the
# elbow (or wrist) by the whole stretch; the chest and the armpit, weighted to the trunk, stay put.
ARM_UPPER, ARM_FORE = 0.178, 0.145
import json
MHW = json.load(open(os.path.join(DATA, "weights.default.json")))["weights"]
def lengthen_arms(P, J, gender, stature):
    total = np.zeros(len(P))
    for nm, lst in MHW.items():
        for i, w in lst:
            if i < len(P): total[i] += w
    total[total <= 0] = 1
    for side, S in (("l", "L"), ("r", "R")):
        def share(match):
            a = np.zeros(len(P))
            for nm, lst in MHW.items():
                if nm.endswith("." + S) and match(nm[:-2]):
                    for i, w in lst:
                        if i < len(P): a[i] += w
            return np.minimum(1.0, a / total)
        hand = lambda n: n.startswith(("wrist", "finger", "metacarpal"))
        fore = lambda n: n.startswith("lowerarm") or hand(n)
        arm = lambda n: n.startswith("upperarm") or fore(n)
        A, B, C = share(arm), share(fore), share(hand)
        Sh, E, W = J[side + "-shoulder"], J[side + "-elbow"], J[side + "-hand"]
        Lu, Lf = np.linalg.norm(E - Sh), np.linalg.norm(W - E)
        dU, dF = max(0.0, ARM_UPPER * stature - Lu), max(0.0, ARM_FORE * stature - Lf)
        u, f = (E - Sh) / Lu, (W - E) / Lf
        su = np.clip(((P - Sh) @ u) / Lu, 0, 1)
        sf = np.clip(((P - E) @ f) / Lf, 0, 1)
        move = (((A - B) * su + B) * dU)[:, None] * u + (((B - C) * sf + C) * dF)[:, None] * f
        P = P + move
        for k in list(J):   # the elbow, the wrist and everything on the hand ride along
            if k.startswith(side + "-") and (k[2:] in ("elbow",) or k[2:].startswith(("hand", "finger"))):
                J[k] = J[k] + dU * u + (0 if k[2:] == "elbow" else dF) * f
        print(gender, side, f"arm: upper {Lu:.0f} -> {np.linalg.norm(J[side + '-elbow'] - Sh):.0f}, forearm {Lf:.0f} -> "
              f"{np.linalg.norm(J[side + '-hand'] - J[side + '-elbow']):.0f} mm (height {stature:.0f})")
    return P

# ------------------------------------------------------------------------------------------------ one body's frame
class Body:
    def __init__(self, gender):
        self.gender = gender
        P = mixed(gender) * 100.0                     # mm, y up, z forward, x to the figure's left
        J = {gg[6:]: P[sorted(GROUPS[gg])].mean(0) for gg in GROUPS if gg.startswith("joint-")}
        ground = J["ground"][1]
        hipz = (J["l-upper-leg"][2] + J["r-upper-leg"][2]) / 2
        self.mhz = hipz                               # (MakeHuman's z of our z = 0)
        P = P - np.array([0, ground, hipz])
        for k in J: J[k] = J[k] - np.array([0, ground, hipz])
        P = lengthen_arms(P, J, gender, P[sorted(GROUPS["body"])][:, 1].max())
        P = soften_nipples(P, gender)
        self.P, self.J = P, J
        body = sorted(GROUPS["body"])
        B = P[body]
        # the head: as tools/make_head_shape.py measured it
        lm = landmarks("FEMALE" if gender == "female" else "MALE")
        E = P[sorted(GROUPS["helper-l-eye"])].mean(0)
        hw = abs(E[0]) / lm["eyeAx"]
        hd = lm["hdw"] * hw
        mid = B[np.abs(B[:, 0]) < 12]
        y1 = mid[:, 1].max()
        Hh = (y1 - E[1]) / (1 - lm["eyeT"])
        y0 = E[1] - lm["eyeT"] * Hh
        zabs = mid[:, 2] + hipz                       # (MakeHuman's own z, as make_head_shape measured)
        rel = mid[:, 1] - E[1]
        gz = (mid[:, 2][(zabs > 60) & (rel > 5) & (rel < 35)]).max()
        bz = (mid[:, 2][(zabs < 60) & (rel > -30)]).min()
        zc = (gz + bz) / 2
        print(gender, f"head: chin {y0:.1f} crown {y1:.1f} long {Hh:.1f} half-width {hw:.1f} half-depth {hd:.1f} "
              f"(brow to back {(gz - bz) / 2:.1f}) axis z {zc:.1f}")
        self.head = dict(y0=y0, y1=y1, Hh=Hh, hw=hw, hd=hd, zc=zc, E=E)
        # the game's bones, in this frame
        hipC = np.array([0, (J["l-upper-leg"][1] + J["r-upper-leg"][1]) / 2, 0.0])
        shY = (J["l-shoulder"][1] + J["r-shoulder"][1]) / 2
        cs = hipC[1] + 0.335 * (shY - hipC[1])
        ce = cs + (shY - cs) / 0.9
        # the trunk's bones stand straight up through the hip joints (as the game's do), the head's through the middle of
        # the skull, in front of them
        chestS = np.array([0, cs, 0.0])
        chestE = np.array([0, ce, 0.0])
        headS = np.array([0, y0, zc]); headE = np.array([0, y0 + Hh, zc])
        bones = [("Pelvis", hipC, chestS, None), ("Chest", chestS, chestE, "Pelvis"), ("Neck", chestE, np.array([0, y0, 0.0]), "Chest"),
                 ("Head", headS, headE, "Neck")]
        # (the game's "left" bones are on its -x side: the figure's right, MakeHuman's r-)
        for side, mh in (("left", "r"), ("right", "l")):
            s = f" ({side})"
            bones += [("Upper arm" + s, J[mh + "-shoulder"], J[mh + "-elbow"], "Chest"),
                      ("Forearm" + s, J[mh + "-elbow"], J[mh + "-hand"], "Upper arm" + s),
                      ("Hand" + s, J[mh + "-hand"], J[mh + "-finger-3-1"], "Forearm" + s),
                      ("Thigh" + s, J[mh + "-upper-leg"], J[mh + "-knee"], "Pelvis"),
                      ("Shin" + s, J[mh + "-knee"], J[mh + "-ankle"], "Thigh" + s),
                      ("Foot" + s, J[mh + "-ankle"], J[mh + "-foot-2"], "Shin" + s)]
        self.bones = bones
        self.bone = {n: (a, b) for n, a, b, _ in bones}
        for n, a, b, _ in bones: print(f"  {n:18s} {a[0]:7.1f} {a[1]:7.1f} {a[2]:7.1f} -> {b[0]:7.1f} {b[1]:7.1f} {b[2]:7.1f}  ({np.linalg.norm(b - a):.1f})")

    def head_side(self, p):   # above a line from under the chin to the nape (make_head_shape's cut): the head
        E, y0 = self.head["E"], self.head["y0"]
        za, ya = 90 - self.mhz, y0 - 13
        zb, yb = -25 - self.mhz, E[1] - 62
        u = min(1.0, max(0.0, (p[2] - za) / (zb - za)))   # (level past the chin and the nape: carried on, the line ran
        yl = ya + (yb - ya) * u                            # down the back of the neck, and the head's skin showed through
        return p[1] > yl                                   # shirts as a V)

    def head_uv(self, p):   # the head paint's coordinates: u round (0.5 straight ahead), v = t up the head
        h = self.head
        a = math.atan2(p[0], p[2] - h["zc"])
        return a / (2 * math.pi) + 0.5, max(0.0, (p[1] - h["y0"]) / h["Hh"])

# ------------------------------------------------------------------------------------------------ Blender helpers
def make_object(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(Vector(v) * SCALE) for v in verts], [], faces)
    me.update()
    for p in me.polygons: p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob

def select_only(*obs, active=None):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = active or obs[0]

def make_rig(name, bones):
    arm = bpy.data.armatures.new(name)
    ao = bpy.data.objects.new(name, arm)
    bpy.context.scene.collection.objects.link(ao)
    select_only(ao)
    bpy.ops.object.mode_set(mode="EDIT")
    eb = {}
    for n, a, b, parent in bones:
        e = arm.edit_bones.new(n)
        e.head = Vector(a) * SCALE; e.tail = Vector(b) * SCALE
        if parent: e.parent = eb[parent]
        e.use_connect = False
        eb[n] = e
    bpy.ops.object.mode_set(mode="OBJECT")
    return ao

def auto_weights(ob, rig):
    select_only(ob, rig, active=rig)
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    missing = [v.index for v in ob.data.vertices if not v.groups]
    if missing: print(f"  {ob.name}: {len(missing)} corners without weights (taken from the nearest)")
    return missing

def decimate(ob, tris, keep_group=None, keep_factor=0.0, symmetric=True):
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    m = ob.modifiers.new("lowpoly", "DECIMATE")
    m.decimate_type = "COLLAPSE"
    m.ratio = min(1.0, tris / max(1, n))
    m.use_symmetry = symmetric; m.symmetry_axis = "X"
    m.use_collapse_triangulate = True
    if keep_group: m.vertex_group = keep_group; m.vertex_group_factor = keep_factor; m.invert_vertex_group = True
    select_only(ob)
    for mod in list(ob.modifiers):
        if mod.type != "ARMATURE": ob.modifiers.remove(mod) if mod != m else None
    bpy.ops.object.modifier_apply(modifier=m.name)

def smart_uv(ob, margin=0.02, pack_margin=0.0, angle=60.0):
    select_only(ob)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=1.0, correct_aspect=True, scale_to_bounds=True)
    # (packed again tightly: smart project's own packing left three quarters of the picture empty)
    if pack_margin > 0:
        t0 = time.time()
        bpy.ops.uv.select_all(action="SELECT")
        try:
            bpy.ops.uv.pack_islands(rotate=True, margin_method="FRACTION", margin=pack_margin, shape_method=os.environ.get("CHARMODEL_PACK", "CONCAVE"))
        except TypeError:
            bpy.ops.uv.pack_islands(rotate=True, margin=pack_margin)
        print(f"  packed {ob.name} in {time.time() - t0:.1f} s")
    bpy.ops.object.mode_set(mode="OBJECT")

def fill_weights(ob):
    # corners the bone heat missed take their nearest weighted neighbour's
    vs = ob.data.vertices
    bad = [v.index for v in vs if not v.groups]
    if not bad: return
    good = [v.index for v in vs if v.groups]
    co = np.array([vs[i].co for i in good])
    for i in bad:
        j = good[int(np.argmin(((co - np.array(vs[i].co)) ** 2).sum(1)))]
        for gr in vs[j].groups: ob.vertex_groups[gr.group].add([i], gr.weight, "REPLACE")

# ------------------------------------------------------------------------------------------------ writing
MESHES = []   # (name, dict) in the order written
def collect(name, ob, uv_of=None, mat_of=None, scale=10.0, bone_names=None, transform=None, normal_of=None):
    """Triangles of ob as indexed corners: position (mm, or units x 1/scale), normal, uv, bones and weights (up to 4),
    part number. uv_of(p) -> (u, v) for positions instead of the mesh's own uv map; mat_of(face) -> part number."""
    me = ob.data
    me.calc_loop_triangles()
    if hasattr(me, "calc_normals_split"): me.calc_normals_split()
    uvl = me.uv_layers.active.data if me.uv_layers.active and not uv_of else None
    names = [vg.name for vg in ob.vertex_groups]
    bones = bone_names or sorted({n for n in names})
    bi = {n: i for i, n in enumerate(bones)}
    key_index, P, N, UV, BW, M, I = {}, [], [], [], [], [], []
    for tri in me.loop_triangles:
        poly = me.polygons[tri.polygon_index]
        mat = mat_of(poly) if mat_of else 0
        pts = [np.array(me.vertices[me.loops[l].vertex_index].co) / SCALE for l in tri.loops]
        uvs = None
        if uv_of:
            uvs = [uv_of(p) for p in pts]
            us = [u for u, _ in uvs]
            if max(us) - min(us) > 0.5: uvs = [(u + 1 if u < 0.5 else u, v) for u, v in uvs]   # (across the back: no seam)
        for c, l in enumerate(tri.loops):
            vi = me.loops[l].vertex_index
            p = pts[c]
            n = np.array(me.loops[l].normal) if hasattr(me.loops[l], "normal") else np.array(me.vertices[vi].normal)
            if normal_of is not None:
                n0 = normal_of(p)
                if n0 is not None: n = n0
            if transform: p, n = transform(p, n)
            uv = uvs[c] if uvs else ((uvl[l].uv[0], uvl[l].uv[1]) if uvl else (0.0, 0.0))
            ws = sorted(((gr.weight, names[gr.group]) for gr in me.vertices[vi].groups if gr.weight > 0.01 and names[gr.group] in bi), reverse=True)[:4]
            tot = sum(w for w, _ in ws) or 1.0
            wq = [int(round(255 * w / tot)) for w, _ in ws]
            if wq: wq[0] += 255 - sum(wq)
            bw = tuple((bi[n], wq[k]) for k, (_, n) in enumerate(ws))
            key = (vi, round(uv[0], 5), round(uv[1], 5), mat, round(float(n[0]), 3), round(float(n[1]), 3), round(float(n[2]), 3))
            if key not in key_index:
                key_index[key] = len(P)
                P.append(p); N.append(n / (np.linalg.norm(n) or 1)); UV.append(uv); BW.append(bw); M.append(mat)
            I.append(key_index[key])
    d = dict(P=np.array(P), N=np.array(N), UV=np.array(UV), BW=BW, M=M, I=I, bones=bones, scale=scale)
    MESHES.append((name, d))
    print(f"  {name}: {len(P)} corners, {len(I) // 3} triangles, bones {len(bones)}")
    if DEBUG_OBJ:
        os.makedirs(DEBUG_OBJ, exist_ok=True)
        with open(os.path.join(DEBUG_OBJ, name + ".obj"), "w") as o:
            for p in P: o.write(f"v {p[0]:.3f} {p[1]:.3f} {p[2]:.3f}\n")
            for i in range(0, len(I), 3): o.write(f"f {I[i] + 1} {I[i + 1] + 1} {I[i + 2] + 1}\n")
    return d

SKELETONS = {}
HANDBONES = []
HANDFRAMES = {}   # body -> (W, X, Y, Z, s): hand space from this body's right hand (the figure's left, MakeHuman's l-hand)

def write(out):
    with open(out, "w") as o:
        o.write("// Gunsmith3D - the characters' low-poly models, made in Blender by tools/make_character_models.py from the\n")
        o.write("// MakeHuman base mesh and targets (CC0, see licenses/makehuman-assets.txt). Generated: don't edit by hand.\n")
        o.write("// Each mesh: corners (position x 1/scale mm, normal x 127, uv x 32768, up to 4 bones and weights /255, a part\n")
        o.write("// number), triangles; its bones by name. Skeletons: the game's bones as Blender rigged them (mm, y up from the\n")
        o.write("// ground, z forward, x to the figure's left), and the head's measured size.\n")
        o.write("namespace charmodels {\n")
        o.write("struct BoneAt { const char* name; float a[3], b[3], up[3]; };\n")
        o.write("struct MeshData { const char* name; float scale; int nv, ni, nb; const short* pos; const signed char* nrm; const unsigned short* uv;\n"
                "                  const unsigned char* bone; const unsigned char* wt; const unsigned char* part; const unsigned short* idx; const char* const* bones; };\n")
        o.write("struct Skeleton { const char* body; float headHw, headHd, headLen; int nb; const BoneAt* bones; };\n")
        for name, d in MESHES:
            c = name.replace("-", "_")
            P = np.round(d["P"] * d["scale"]).astype(int)
            assert np.abs(P).max() < 32767, name
            o.write(f"const short {c}_pos[] = {{" + ",".join(str(x) for x in P.flatten()) + "};\n")
            Nq = np.clip(np.round(d["N"] * 127), -127, 127).astype(int)
            o.write(f"const signed char {c}_nrm[] = {{" + ",".join(str(x) for x in Nq.flatten()) + "};\n")
            UVq = np.clip(np.round(np.array(d["UV"]) * 32768), 0, 65535).astype(int)
            o.write(f"const unsigned short {c}_uv[] = {{" + ",".join(str(x) for x in UVq.flatten()) + "};\n")
            bb, ww = [], []
            for bw in d["BW"]:
                bw = list(bw) + [(0, 0)] * (4 - len(bw))
                bb += [b for b, _ in bw]; ww += [w for _, w in bw]
            o.write(f"const unsigned char {c}_bone[] = {{" + ",".join(map(str, bb)) + "};\n")
            o.write(f"const unsigned char {c}_wt[] = {{" + ",".join(map(str, ww)) + "};\n")
            o.write(f"const unsigned char {c}_part[] = {{" + ",".join(map(str, d["M"])) + "};\n")
            assert len(d["P"]) < 65536
            o.write(f"const unsigned short {c}_idx[] = {{" + ",".join(map(str, d["I"])) + "};\n")
            o.write(f"const char* const {c}_bones[] = {{" + ",".join(f'"{b}"' for b in d["bones"]) + "};\n")
        o.write("const MeshData MESHES[] = {\n")
        for name, d in MESHES:
            c = name.replace("-", "_")
            o.write(f'    {{"{name}", {d["scale"]}f, {len(d["P"])}, {len(d["I"])}, {len(d["bones"])}, {c}_pos, {c}_nrm, {c}_uv, {c}_bone, {c}_wt, {c}_part, {c}_idx, {c}_bones}},\n')
        o.write("};\n")
        o.write(f"constexpr int MESH_COUNT = {len(MESHES)};\n")
        def f3(v): return "{" + ",".join(f"{x:.3f}f" for x in v) + "}"
        for gender, sk in SKELETONS.items():
            o.write(f"const BoneAt {gender.upper()}_BONES[] = {{\n")
            for n, a, b, up in sk["bones"]: o.write(f'    {{"{n}", {f3(a)}, {f3(b)}, {f3(up)}}},\n')
            o.write("};\n")
        o.write("const Skeleton SKELETONS[] = {\n")
        for gender, sk in SKELETONS.items():
            h = sk["head"]
            o.write(f'    {{"{gender}", {h["hw"]:.3f}f, {h["hd"]:.3f}f, {h["Hh"]:.3f}f, {len(sk["bones"])}, {gender.upper()}_BONES}},\n')
        o.write("};\n")
        o.write("const BoneAt HAND_BONES[] = {\n")
        for n, a, b, up in HANDBONES: o.write(f'    {{"{n}", {f3(a)}, {f3(b)}, {f3(up)}}},\n')
        o.write("};\n")
        o.write(f"constexpr int HAND_BONE_COUNT = {len(HANDBONES)};\n")
        o.write("// hand space from each body's right hand (the game's \"(right)\", at +x): p_hand = (-48, 0, 0) + s (X.q, Y.q, Z.q), q = p - w\n")
        o.write("struct HandFrame { const char* body; float w[3], x[3], y[3], z[3], s; };\n")
        o.write("const HandFrame HAND_FRAMES[] = {\n")
        for gender, (W, X, Y, Z, sc) in HANDFRAMES.items(): o.write(f'    {{"{gender}", {f3(W)}, {f3(X)}, {f3(Y)}, {f3(Z)}, {sc:.5f}f}},\n')
        o.write("};\n")
        o.write(f"constexpr int HAND_FRAME_COUNT = {len(HANDFRAMES)};\n")
        o.write("}  // namespace charmodels\n")
    print("wrote", out, os.path.getsize(out) // 1024, "KB")

# ------------------------------------------------------------------------------------------------ the body and head
def body_object(B, name="body"):
    P = B.P
    faces = [f for f, gg in zip(F, G) if gg == "body"]
    used = sorted({i for f in faces for i in f})
    remap = {v: k for k, v in enumerate(used)}
    ob = make_object(name, [P[i] for i in used], [[remap[i] for i in f] for f in faces])
    return ob

def cut_hands(ob, B, keep_stub=0.0):
    """The hands off at the wrists (keep_stub mm of the hand past the wrist kept)."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for mh in ("l", "r"):
        W, El = B.J[mh + "-hand"], B.J[mh + "-elbow"]
        d = norm(W - El)
        def nearArm(f):   # (only the forearm and hand: the legs are below the wrist too)
            c = np.array(f.calc_center_median()) / SCALE
            if np.sign(c[0]) != np.sign(W[0]): return False
            t = np.dot(c - El, d)
            if t < 0 or t > np.linalg.norm(W - El) + 260: return False
            return np.linalg.norm(c - (El + d * t)) < 110
        region = [f for f in bm.faces if nearArm(f)]
        vs = {v for f in region for v in f.verts}; es = {e for f in region for e in f.edges}
        bmesh.ops.bisect_plane(bm, geom=list(vs) + list(es) + region, plane_co=Vector(W + d * keep_stub) * SCALE,
                               plane_no=Vector(d), clear_outer=True)
    bm.to_mesh(ob.data); bm.free()

FOOT_CUT = 55.0   # (mm up from the ground: the shoes cover the feet, so the body stops a little under the ankles)
def cut_feet(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=Vector((0, FOOT_CUT * SCALE, 0)),
                           plane_no=Vector((0, -1, 0)), clear_outer=True)
    bm.to_mesh(ob.data); bm.free()

def build_body(B):
    print("== body", B.gender)
    ob = body_object(B)
    cut_hands(ob, B)
    cut_feet(ob)
    rig = make_rig("rig_" + B.gender, B.bones)
    auto_weights(ob, rig)
    fill_weights(ob)
    decimate(ob, int(os.environ.get("CHARMODEL_TRIS", "6000")))
    fill_weights(ob)
    bones = [n for n, _, _, _ in B.bones]
    def is_head(poly):
        c = np.array(poly.center) / SCALE
        return B.head_side(c)
    MESHES_FILTER[id(ob)] = None
    collect_split(B.gender + "_body", ob, lambda poly: not is_head(poly), bones, unwrap=True)   # (the head has its own picture)
    collect_split(B.gender + "_head", ob, is_head, bones, uv_of=B.head_uv)
    return ob

MESHES_FILTER = {}
def collect_split(name, ob, keep_face, bones, uv_of=None, unwrap=False):
    # a copy of ob with only the faces keep_face says yes to; its corners keep the whole mesh's normals, so the two
    # sides of a split shade alike where they meet (worked out apart, the seam showed as a zigzag of light and shade)
    whole = {tuple(np.round(np.array(v.co) / SCALE, 3)): np.array(v.normal) for v in ob.data.vertices}
    me = ob.data.copy()
    bm = bmesh.new(); bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    gone = [f for f in bm.faces if not keep_face(me.polygons[f.index])]
    bmesh.ops.delete(bm, geom=gone, context="FACES")
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    part = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(part)
    for vg in ob.vertex_groups: part.vertex_groups.new(name=vg.name)
    if unwrap: smart_uv(part, 0.01, pack_margin=0.008, angle=float(os.environ.get("CHARMODEL_UVANGLE", "50")))
    return collect(name, part, uv_of=uv_of, bone_names=bones, normal_of=lambda p: whole.get(tuple(np.round(p, 3))))

# ------------------------------------------------------------------------------------------------ the hand
# core/hand.cpp's hand space: the wrist at (-48, 0, 0), the middle finger's knuckle 91 mm ahead of it
HAND_WRIST = np.array([-48.0, 0, 0])
HAND_PALM = math.hypot(43 + 48, 8)
def hand_frame(B, ob=None):
    """This body's right hand (MakeHuman's l-hand) as hand space: the wrist, along the fingers, out of the palm, index to
    little finger, and the scale that makes the whole hand as long as the game's."""
    J = B.J
    W = J["l-hand"]
    K = {k: J[f"l-finger-{k}"] for k in [f"{a}-{b}" for a in range(1, 6) for b in range(1, 5)]}
    X = norm(K["3-1"] - W)
    n = norm(np.cross(K["3-1"] - W, K["5-1"] - K["2-1"]))
    if np.dot(K["1-1"] - W, n) < 0: n = -n
    Y = norm(n - X * np.dot(n, X))
    Z = np.cross(X, Y)
    assert np.dot(K["2-1"] - W, Z) < 0, "the index finger should be on -z"
    pts = np.array([v.co for v in ob.data.vertices]) / SCALE if ob is not None else B.P[sorted(GROUPS["body"])]
    near = pts[np.linalg.norm(pts - K["3-4"], axis=1) < 40]
    tipK = max(np.dot(p - K["3-4"], norm(K["3-4"] - K["3-3"])) for p in near)
    s = (HAND_PALM + 101 + 6) / (np.linalg.norm(K["3-1"] - W) + sum(np.linalg.norm(K[f"3-{i + 1}"] - K[f"3-{i}"]) for i in range(1, 4)) + tipK)
    HANDFRAMES[B.gender] = (W, X, Y, Z, s)
    return W, X, Y, Z, s, K, tipK

def build_hand(B):
    print("== hand")
    J = B.J
    W, El = J["l-hand"], J["l-elbow"]
    d = norm(W - El)
    ob = body_object(B, "hand_src")
    bm = bmesh.new(); bm.from_mesh(ob.data)
    def near(f):
        c = np.array(f.calc_center_median()) / SCALE
        return c[0] > 0 and np.dot(c - W, d) > -40 and np.linalg.norm(c - W) < 260
    keep = [f for f in bm.faces if near(f)]
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in set(keep)], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    vs = list(bm.verts); es = list(bm.edges); fs = list(bm.faces)
    bmesh.ops.bisect_plane(bm, geom=vs + es + fs, plane_co=Vector(W - d * 26) * SCALE, plane_no=Vector(d), clear_inner=True)
    bm.to_mesh(ob.data); bm.free()
    # the hand's frame: along the fingers, out of the palm (the thumb's side of the knuckles' plane), index to little;
    # sized so the whole hand, wrist to the middle finger's tip, is as long as the game's (its palm is a little longer
    # than the game's and its fingers shorter: the bones stretch them to fit)
    W, X, Y, Z, s, K, tipK = hand_frame(B, ob)
    def hs(p): q = np.asarray(p) - W; return HAND_WRIST + s * np.array([q @ X, q @ Y, q @ Z])
    def hsn(nrm): return np.array([nrm @ X, nrm @ Y, nrm @ Z])
    names = {2: "index", 3: "middle", 4: "ring", 5: "pinky"}
    bones = [("wrist", W, W - d * 40, None)]
    for k, nm in names.items(): bones.append((f"palm_{nm}", W, K[f"{k}-1"], "wrist"))
    for k, nm in [(1, "thumb")] + list(names.items()):
        for seg in range(3):
            bones.append((f"{nm}_0{seg + 1}", K[f"{k}-{seg + 1}"], K[f"{k}-{seg + 2}"], (f"{nm}_0{seg}" if seg else ("wrist" if k == 1 else f"palm_{nm}"))))
    rig = make_rig("rig_hand", bones)
    auto_weights(ob, rig)
    fill_weights(ob)
    decimate(ob, 1100, symmetric=False)
    fill_weights(ob)
    # the bones in hand space, with an up (the back of the finger) for each
    tdir = norm([0.84, 0.26, -0.48]); curl = norm(np.array([0, 0.45, 0.89]) - tdir * np.dot([0, 0.45, 0.89], tdir))
    for nm, a, b, _ in bones:
        A, Bb = hs(a), hs(b)
        if nm == "wrist": A, Bb = HAND_WRIST, HAND_WRIST + np.array([-40.0, 0, 0])
        if nm.startswith("palm_"): A = HAND_WRIST + np.array([0, 0, Bb[2] * 0.55])
        up = -curl if nm.startswith("thumb") else np.array([0, -1.0, 0])
        dd = norm(Bb - A); up = norm(up - dd * np.dot(up, dd))
        HANDBONES.append((nm, A, Bb, up))
    print("  scale", round(s, 3), "tip past the last joint", round(tipK, 1))
    for nm, A, Bb, up in HANDBONES: print(f"  {nm:12s} {A.round(1)} -> {Bb.round(1)}")
    return collect("hand", ob, bone_names=[b[0] for b in bones], transform=lambda p, nrm: (hs(p), hsn(nrm)))

# ------------------------------------------------------------------------------------------------ hair and clothes
# Each piece is built in model mm round the whole, high-resolution body (bone heat weighted), low poly from the start,
# and takes its weights from the body under it (the nearest few corners, by distance), or rides on one bone.
def hi_body(B, ob=None):
    """The whole body, high resolution, bone heat weighted (or ob: the low-poly one as drawn): its corners, weights and
    a ray tree."""
    if ob is None:
        ob = body_object(B, "hi_" + B.gender)
        rig = make_rig("rig_hi_" + B.gender, B.bones)
        auto_weights(ob, rig)
        fill_weights(ob)
    names = [vg.name for vg in ob.vertex_groups]
    bones = [n for n, _, _, _ in B.bones]
    bi = {n: i for i, n in enumerate(bones)}
    P = np.array([v.co for v in ob.data.vertices]) / SCALE
    W = np.zeros((len(P), len(bones)))
    for v in ob.data.vertices:
        for g in v.groups:
            nm = names[g.group]
            if nm in bi: W[v.index, bi[nm]] = g.weight
    W /= W.sum(1, keepdims=True).clip(1e-9)
    bvh = BVHTree.FromPolygons([tuple(v.co) for v in ob.data.vertices], [tuple(p.vertices) for p in ob.data.polygons])
    faces = [tuple(p.vertices) for p in ob.data.polygons]
    return dict(ob=ob, P=P, W=W, bvh=bvh, bones=bones, bi=bi, faces=faces)

def weights_from(hi, pts, k=8):
    out = np.zeros((len(pts), len(hi["bones"])))
    for a in range(0, len(pts), 256):
        q = pts[a:a + 256]
        d2 = ((hi["P"][None, :, :] - q[:, None, :]) ** 2).sum(-1)
        nn = np.argpartition(d2, k, axis=1)[:, :k]
        for r in range(len(q)):
            w = 1.0 / (d2[r, nn[r]] + 4.0)
            out[a + r] = (hi["W"][nn[r]] * w[:, None]).sum(0) / w.sum()
    return out

def cast(hi, o, d, skip=(), dist=1500.0):
    """The first body surface from o along d (mm), passing through faces whose corners mostly belong to bones in skip."""
    if "cast" in hi: hi = hi["cast"]
    o = np.asarray(o, float); d = norm(d)
    for _ in range(6):
        loc, nrm, idx, dd = hi["bvh"].ray_cast(Vector(o * SCALE), Vector(d), dist * SCALE)
        if loc is None: return None, None
        p = np.array(loc) / SCALE
        if skip:
            w = hi["W"][list(hi["faces"][idx])].sum(0)
            if hi["bones"][int(np.argmax(w))].startswith(skip):
                o = p + d * 0.5; continue
        n = np.array(nrm)
        return p, (n if np.dot(n, d) < 0 else -n)
    return None, None

class Piece:
    def __init__(self): self.V, self.F, self.part, self.smooth = [], [], [], []
    def v(self, p): self.V.append(np.asarray(p, float)); return len(self.V) - 1
    def face(self, idx, part=0, smooth=True): self.F.append(list(idx)); self.part.append(part); self.smooth.append(smooth)
    def grid(self, G, part_of=lambda i, j: 0, closed=False, smooth=True, skip=lambda i, j: False):
        """G: rows x cols x 3 points; quads between them (closed: the last column joins the first)."""
        R, C = len(G), len(G[0])
        ids = [[self.v(G[i][j]) for j in range(C)] for i in range(R)]
        for i in range(R - 1):
            for j in range(C if closed else C - 1):
                j2 = (j + 1) % C
                if skip(i, j): continue
                q = [ids[i][j], ids[i][j2], ids[i + 1][j2], ids[i + 1][j]]
                pts = [self.V[x] for x in q]
                if np.linalg.norm(pts[0] - pts[3]) + np.linalg.norm(pts[1] - pts[2]) < 0.2: continue
                if len({tuple(np.round(p, 3)) for p in pts}) < 3: continue
                if len({tuple(np.round(p, 3)) for p in pts}) == 3:   # (a pole: one triangle)
                    seen, tri = set(), []
                    for x, p in zip(q, pts):
                        kk = tuple(np.round(p, 3))
                        if kk not in seen: seen.add(kk); tri.append(x)
                    self.face(tri, part_of(i, j), smooth)
                else: self.face(q, part_of(i, j), smooth)
        return ids
    def box(self, c, ax, ay, az, part=0):
        """A box at c with half-size vectors ax, ay, az (flat faces)."""
        c = np.asarray(c, float); ax, ay, az = (np.asarray(a, float) for a in (ax, ay, az))
        ids = [self.v(c + sx * ax + sy * ay + sz * az) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        I = lambda sx, sy, sz: ids[(sx > 0) * 4 + (sy > 0) * 2 + (sz > 0)]
        for q in ([I(-1, -1, -1), I(-1, -1, 1), I(-1, 1, 1), I(-1, 1, -1)], [I(1, -1, -1), I(1, 1, -1), I(1, 1, 1), I(1, -1, 1)],
                  [I(-1, -1, -1), I(1, -1, -1), I(1, -1, 1), I(-1, -1, 1)], [I(-1, 1, -1), I(-1, 1, 1), I(1, 1, 1), I(1, 1, -1)],
                  [I(-1, -1, -1), I(-1, 1, -1), I(1, 1, -1), I(1, -1, -1)], [I(-1, -1, 1), I(1, -1, 1), I(1, 1, 1), I(-1, 1, 1)]):
            self.face(q, part, False)
    def tube(self, path, radii, sides=8, part=0, caps=True, up=(0, 1, 0)):
        path = [np.asarray(p, float) for p in path]
        G = []
        prevx = None
        for i, p in enumerate(path):
            t = norm(path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)])
            x = np.cross(t, np.asarray(up, float)) if prevx is None else prevx - t * np.dot(prevx, t)
            if np.linalg.norm(x) < 1e-6: x = np.cross(t, [1.0, 0, 0])
            x = norm(x); y = np.cross(t, x); prevx = x
            G.append([p + radii[i] * (math.cos(2 * math.pi * k / sides) * x + math.sin(2 * math.pi * k / sides) * y) for k in range(sides)])
        ids = self.grid(G, lambda i, j: part, closed=True)
        if caps:
            for row, end in ((ids[0], path[0]), (ids[-1], path[-1])):
                c = self.v(end)
                for j in range(sides): self.face([row[j], row[(j + 1) % sides], c], part, False)
    def mirrored(self):
        """A copy reflected across the body's middle (x -> -x), faces turned round."""
        m = Piece()
        m.V = [np.array([-p[0], p[1], p[2]]) for p in self.V]
        m.F = [list(reversed(f)) for f in self.F]; m.part = list(self.part); m.smooth = list(self.smooth)
        return m
    def add(self, other):
        o = len(self.V)
        self.V += other.V; self.F += [[i + o for i in f] for f in other.F]; self.part += other.part; self.smooth += other.smooth

def make_piece(name, pc, hi, rigid=None, outward=None, uv=True, weights=None):
    V = np.array(pc.V)
    ob = make_object(name, V, pc.F)
    for p, sm in zip(ob.data.polygons, pc.smooth): p.use_smooth = sm
    if outward is not None:   # (every face turned to face away from a point or a line: the body's middle)
        me = ob.data
        flips = []
        for p in me.polygons:
            c = np.array(p.center) / SCALE
            o = outward(c)
            if np.dot(np.array(p.normal), c - o) < 0: flips.append(p.index)
        if flips:
            bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
            bmesh.ops.reverse_faces(bm, faces=[bm.faces[i] for i in flips])
            bm.to_mesh(me); bm.free()
    bones = hi["bones"]
    for b in bones: ob.vertex_groups.new(name=b)
    if rigid: W = np.zeros((len(V), len(bones))); W[:, hi["bi"][rigid]] = 1
    else: W = weights_from(hi, V)
    if weights: W = weights(V, W)
    for i, row in enumerate(W):
        for j in np.nonzero(row > 0.01)[0]: ob.vertex_groups[int(j)].add([i], float(row[j]), "REPLACE")
    if uv: smart_uv(ob, 0.03)
    parts = list(pc.part)
    return collect(name, ob, mat_of=lambda poly: parts[poly.index], bone_names=bones)

def hairline(a):   # (as the game's head paint: how far up the head the hair starts, all the way round)
    F = [0.0, 0.16, 0.42, 0.62, 0.75, 1.0]; T = [0.82, 0.80, 0.62, 0.585, 0.26, 0.22]
    f = min(1.0, abs(a) / math.pi)
    for i in range(5):
        if f <= F[i + 1]:
            u = (f - F[i]) / (F[i + 1] - F[i]); u = u * u * (3 - 2 * u)
            return T[i] + (T[i + 1] - T[i]) * u
    return T[5]

def hair_shell(B, hi, style, pc):
    h = B.head
    C = np.array([0, h["y0"] + 0.55 * h["Hh"], h["zc"]])
    NA = 18 if style != "long" else 20
    NR = 6
    thick0 = {"short": 9.0, "long": 10.0, "ponytail": 5.0, "bun": 5.0}[style]
    rows, edge = [], []
    for k in range(NR + 1):
        rows.append([])
    for j in range(NA):
        a = -math.pi + 2 * math.pi * j / NA
        th = hairline(a)
        if style == "long" and abs(a) < 0.9: th -= 0.03   # (a fringe)
        dh = np.array([math.sin(a), 0, math.cos(a)])   # (from outside in: from the head's axis low down, a ray can start in the mouth)
        ph, _ = cast(hi, np.array([0, h["y0"] + th * h["Hh"], h["zc"]]) + dh * 400, -dh, skip=("Upper arm", "Forearm", "Hand"))
        if ph is None: ph = C + np.array([math.sin(a), 0, math.cos(a)]) * h["hw"]
        v = ph - C
        pmax = math.acos(max(-1.0, min(1.0, v[1] / np.linalg.norm(v))))
        for k in range(NR + 1):
            phi = pmax * (k / NR) ** 0.85
            d = np.array([math.sin(phi) * math.sin(a), math.cos(phi), math.sin(phi) * math.cos(a)])
            p, n = cast(hi, C, d)
            if p is None: p, n = C + d * h["hw"], d
            u = k / NR
            t = thick0 * (1 - 0.55 * u * u) + 1.5
            rows[k].append(p - n * t)   # (cast's normal faces where the ray came from: inward here)
        edge.append((rows[NR][-1], a))
    G = rows
    # the edge: tucked under, so it reads as a thickness of hair, not a paper shell
    lip = []
    for j in range(NA):
        p = rows[NR][j]
        a = -math.pi + 2 * math.pi * j / NA
        q, n = cast(hi, C, p - C)
        lip.append(q + n * 1.5 if q is not None else p)   # (1.5 mm under the skin)
    G = rows + [lip]
    return pc.grid(G, closed=True), NA

def build_hair(B, hi):
    h = B.head
    out = {}
    for style in ("short", "long", "ponytail", "bun"):
        pc = Piece()
        ids, NA = hair_shell(B, hi, style, pc)
        if style == "long":   # locks falling from the back and sides to the shoulders, resting on them
            C = np.array([0, h["y0"] + 0.55 * h["Hh"], h["zc"]])
            M = 7
            G = []
            order = sorted(range(NA), key=lambda j: (-math.pi + 2 * math.pi * j / NA) % (2 * math.pi))
            for j in order:
                a = -math.pi + 2 * math.pi * j / NA
                f = abs(a)
                if f < 0.95: continue
                start = pc.V[ids[-2][j]]
                endY = h["y0"] + (0.25 if f < 1.6 else -0.35 if f < 2.3 else -0.55) * h["Hh"]
                endY += 12 * math.sin(7.3 * a)   # (ragged ends)
                col = [start]
                # (it falls straight down from the widest of the hair round the head, not hugging the neck)
                r0 = max(np.hypot(pc.V[ids[k][j]][0], pc.V[ids[k][j]][2] - h["zc"]) for k in range(len(ids) - 1))
                r_prev = r0
                for m in range(1, M + 1):
                    y = start[1] + (endY - start[1]) * m / M
                    d = np.array([math.sin(a), 0, math.cos(a)])
                    p, _ = cast(hi, np.array([0, y, h["zc"]]) + d * 600, -d, skip=("Upper arm", "Forearm", "Hand"))
                    r = np.hypot(p[0], p[2] - h["zc"]) + 7 if p is not None else 0
                    r = max(r, r0 * (0.97 - 0.05 * m / M))
                    r = max(r, r_prev * 0.96)
                    r_prev = r
                    col.append(np.array([0, y, h["zc"]]) + d * r * (0.97 if m == M else 1))
                G.append(col)
            if G:
                G = [list(x) for x in zip(*G)]   # (rows down, columns round the back)
                pc.grid(G)
        if style == "ponytail":
            C = np.array([0, h["y0"] + 0.6 * h["Hh"], h["zc"]])
            p, n = cast(hi, C, [0, -0.2, -1])
            base = p - n * 4
            path = [base, base + np.array([0, -10, -30]), base + np.array([0, -60, -55]), base + np.array([0, -130, -62]), base + np.array([0, -200, -58])]
            pc.tube(path, [20, 19, 16, 12, 5], 8, 0, caps=True)
            pc.tube([base + np.array([0, -4, -14]), base + np.array([0, -12, -36])], [15, 15], 8, 1, caps=False)
        if style == "bun":
            C = np.array([0, h["y0"] + 0.55 * h["Hh"], h["zc"]])
            p, n = cast(hi, C, [0, 0.75, -1])
            c = p - n * 26
            G = []
            for i in range(7):
                e = -math.pi / 2 + math.pi * i / 6
                G.append([c + np.array([34 * math.cos(e) * math.sin(2 * math.pi * k / 10), 28 * math.sin(e), 32 * math.cos(e) * math.cos(2 * math.pi * k / 10)]) for k in range(10)])
            pc.grid(G, closed=True)
        cy_ = h["y0"] + 0.45 * h["Hh"]   # (away from the head's middle; below it, away from the line down through it: the falling hair)
        out[style] = make_piece(f"{B.gender}_hair_{style}", pc, hi, rigid="Head", outward=lambda c: np.array([0, min(c[1], cy_), h["zc"]]))
    return out

def ring_at(hi, y, centre, n=24, off=3.0, skip=("Upper arm", "Forearm", "Hand"), inside=True, a0=-math.pi, a1=math.pi, closed=True):
    """Points round the body at height y: from inside (the first skin out from centre) or from outside (the outermost)."""
    pts = []
    for k in range(n + (0 if closed else 1)):
        a = a0 + (a1 - a0) * k / (n if closed else n)
        d = np.array([math.sin(a), 0, math.cos(a)])
        o = np.array([centre[0], y, centre[1]])
        if inside: p, nn = cast(hi, o, d, skip=skip)
        else: p, nn = cast(hi, o + d * 700, -d, skip=skip)
        if p is None: p = o + d * 120
        pts.append(p + d * off)
    return pts

def mid_at(hi, y, xmax=200):
    sel = hi["P"][(np.abs(hi["P"][:, 1] - y) < 8) & (np.abs(hi["P"][:, 0]) < xmax)]
    return (0.0, float((sel[:, 2].min() + sel[:, 2].max()) / 2)) if len(sel) else (0.0, 0.0)

def hull_piece(hi, sel_pts, offset, tris, top):
    """A closed hull round points (mm), pushed out by offset, decimated; its top opening left out."""
    me = bpy.data.meshes.new("hull")
    bm = bmesh.new()
    vs = [bm.verts.new(Vector(p * SCALE)) for p in sel_pts]
    r = bmesh.ops.convex_hull(bm, input=vs)
    bmesh.ops.delete(bm, geom=list(set(r["geom_interior"]) | set(r["geom_unused"])), context="VERTS")
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("hull", me); bpy.context.scene.collection.objects.link(ob)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    m = ob.modifiers.new("d", "DECIMATE"); m.ratio = min(1.0, tris / max(1, len(me.polygons))); m.use_collapse_triangulate = True
    select_only(ob); bpy.ops.object.modifier_apply(modifier=m.name)
    me = ob.data
    me.update()
    V = np.array([v.co for v in me.vertices]) / SCALE
    Nv = np.array([v.normal for v in me.vertices])
    V = V + Nv * offset
    V[:, 1] = np.maximum(V[:, 1], -0.5)
    pc = Piece()
    for p in V: pc.v(p)
    for p in me.polygons:
        c = V[list(p.vertices)].mean(0)
        if p.normal[1] > 0.55 and c[1] > top - 25: continue
        pc.face(list(p.vertices))
    bpy.data.objects.remove(ob, do_unlink=True)
    return pc

def shoe_loft(hi, B, top, off, toe_round=True):
    """A shoe round the right foot: sections across it from the heel to the toes, each as wide as the foot there and as
    high (up to `top` where the leg is), a flat sole under it; rounded at the heel and toes."""
    P = hi["P"]
    ankle = np.array(B.bone["Foot (right)"][0]); tip = np.array(B.bone["Foot (right)"][1])
    f = tip - ankle; f[1] = 0; f = norm(f)
    side = np.array([f[2], 0, -f[0]])
    sel = P[(P[:, 0] > 25) & (P[:, 1] < top)]
    u = (sel - ankle) @ f
    u0, u1 = u.min(), u.max()
    NS, K = 11, 14
    G = []
    for i in range(NS + 1):
        uu = u0 + (u1 - u0) * (0.5 - 0.5 * math.cos(math.pi * i / NS))   # (closer together at the ends)
        band = sel[np.abs(u - uu) < max(5.0, (u1 - u0) / NS * 0.7)]
        if len(band) < 3: band = sel[np.argsort(np.abs(u - uu))[:12]]
        s = (band - ankle) @ side
        smin, smax, ytop = s.min(), s.max(), band[:, 1].max()
        cen = ankle + f * uu + side * (smin + smax) / 2
        hw = (smax - smin) / 2 + off
        y0, y1 = -0.5, ytop + off * 0.8
        end = min(i, NS - i) / 2.0   # (the heel and toe rounded off)
        k = 1.0 if end >= 1 else 0.55 + 0.45 * end
        ring = []
        for kk in range(K):
            th = 2 * math.pi * kk / K
            cx, cy = math.cos(th), math.sin(th)
            px = math.copysign(abs(cx) ** 0.55, cx) * hw * k
            py = (y0 + y1) / 2 + math.copysign(abs(cy) ** (0.45 if cy < 0 else 0.8), cy) * (y1 - y0) / 2 * (k if cy > 0 else 1)
            ring.append(np.array([cen[0], 0, cen[2]]) + side * px + np.array([0, py, 0]))
        G.append(ring)
    pc = Piece()
    ids = pc.grid(G, closed=True)
    for row, cen, back in ((ids[0], np.mean(G[0], 0), True), (ids[-1], np.mean(G[-1], 0), False)):
        c = pc.v(cen)
        for j in range(K): pc.face([row[(j + 1) % K], row[j], c] if back else [row[j], row[(j + 1) % K], c])
    return pc, ankle, f

def shaft(hi, B, y0, y1, off, rows=4, n=14, flare=0.0):
    """A boot's leg: rings round the right shin from y0 up to y1 (off mm out, flare more at the top)."""
    G = []
    knee, ankle = np.array(B.bone["Shin (right)"][0]), np.array(B.bone["Shin (right)"][1])
    lo = hi["cast"] if "cast" in hi else hi
    for i in range(rows + 1):
        y = y0 + (y1 - y0) * i / rows
        o_ = off + flare * (i / rows) ** 1.5
        # the leg's middle at this height: the shin's bone line there, then the middle of the drawn leg's corners round it
        # (only those within 110 mm of the line: a plain average of everything on that side had one ring 50 mm off the
        # leg, and the rubber boots' shafts folded in to the middle of the shins)
        u = min(1.0, max(0.0, (y - knee[1]) / (ankle[1] - knee[1])))
        bl = knee + (ankle - knee) * u
        P = lo["P"]
        sel = P[(np.abs(P[:, 1] - y) < 25) & (P[:, 0] > 8) & (np.hypot(P[:, 0] - bl[0], P[:, 2] - bl[2]) < 110)]
        c = ((float(sel[:, 0].min() + sel[:, 0].max()) / 2, float(sel[:, 2].min() + sel[:, 2].max()) / 2) if len(sel) >= 4 else (bl[0], bl[2]))
        o = np.array([c[0], y, c[1]])
        hits = []
        for k in range(n):
            a = 2 * math.pi * k / n
            d = np.array([math.sin(a), 0, math.cos(a)])
            p, _ = cast(lo, o, d)
            hits.append(np.linalg.norm(p - o) if p is not None and np.linalg.norm(p - o) < 110 else None)
        good = [h for h in hits if h is not None]
        med = float(np.median(good)) if good else 50.0
        r = []
        for k in range(n):
            a = 2 * math.pi * k / n
            d = np.array([math.sin(a), 0, math.cos(a)])
            r.append(o + d * ((hits[k] if hits[k] is not None else med) + o_))
        G.append(r)
    pc = Piece(); pc.grid(G, closed=True)
    return pc

def build_footwear(B, hi, kinds=("shoes", "boots", "wellies")):
    out = {}
    ankle = B.bone["Foot (right)"][0]
    knee = B.bone["Shin (right)"][0]
    for kind, top, off, shaftTop in (("shoes", ankle[1] + 28, 3.0, None), ("boots", ankle[1] + 40, 4.0, ankle[1] + 125), ("wellies", ankle[1] + 40, 5.5, knee[1] - 80)):
        if kind not in kinds: continue
        pc, a, f = shoe_loft(hi, B, top, off)
        for i, fc in enumerate(pc.F):
            c = np.mean([pc.V[x] for x in fc], 0)
            nrm = norm(np.cross(pc.V[fc[1]] - pc.V[fc[0]], pc.V[fc[2]] - pc.V[fc[0]]))
            if c[1] < (11 if kind != "wellies" else 16): pc.part[i] = 1   # the sole
            elif kind != "wellies" and abs(nrm[1]) > 0.5 and c[1] > 30 and np.dot(c - a, f) > 15 and np.dot(c - a, f) < 95: pc.part[i] = 2   # the laces
        if shaftTop:
            # (boots under the trousers; wellies over them, wider at the top)
            sh = shaft(hi, B, ankle[1] - 10, shaftTop, off + (5 if kind == "wellies" else 1), 4 if kind == "boots" else 6, flare=6.0 if kind == "wellies" else 0.0)
            if kind == "wellies": sh.part = [0] * len(sh.part)
            pc.add(sh)
        both = Piece(); both.add(pc); both.add(pc.mirrored())
        out[kind] = make_piece(f"{B.gender}_{kind}", both, hi)
    return out

def apron_sheet(B, hi, top, bottom, wtop, wmid, off, rows=16, cols=13):
    """A sheet hanging in front of the body from height top to bottom: half-width wtop at the top, wmid from the waist
    down. Over the chest it lies on the body (a rounded envelope across, bridging any dip); at the waist the ties pull
    its sides round the hips; below that it hangs straight down and flat across from the frontmost point above it, as
    cloth does, instead of wrapping each leg."""
    waist = B.bone["Pelvis"][0][1] + 0.55 * (B.bone["Chest"][0][1] - B.bone["Pelvis"][0][1])
    R = []
    for i in range(rows + 1):
        y = top + (bottom - top) * i / rows
        w = wmid if y < waist else wtop + (wmid - wtop) * ss_(0.0, 1.0, (top - y) / max(1.0, top - waist))
        xs = np.linspace(-w, w, cols)
        zf = []
        for x in np.linspace(-w * 1.1, w * 1.1, 41):
            p, _ = cast(hi, np.array([x, y, 500.0]), np.array([0, 0, -1.0]), skip=("Upper arm", "Forearm", "Hand"))
            zf.append((x, p[2] if p is not None else -1e9))
        env = [max(zz - 0.0025 * (x - xx) ** 2 for xx, zz in zf) + off for x in xs]   # (a rounded envelope: no dip between the legs)
        R.append((y, xs, env, max(zz for _, zz in zf) + off))
    G, P = [], None
    for y, xs, env, F in R:
        if y < waist: P = F if P is None else max(P, F)   # (hanging plumb: never back in under something it has passed)
        # how flat across: a bib lies fairly flat over the chest and the ties only round its sides a little at the
        # waist (pulled in any further it read as a pot belly from the front); below it's flat
        flat = 0.6 if y >= waist else 0.6 + 0.4 * ss_(0.0, 1.0, (waist - y) / 110.0)
        if y >= waist: Fz = F
        else: Fz = P
        G.append([np.array([x, y, e + (Fz - e) * flat]) for x, e in zip(xs, env)])
    # (a little smoothing down the sheet over the chest and into the waist, never back into the body; below the
    # waist it's already straight)
    for _ in range(3):
        H = [list(r) for r in G]
        for i in range(1, rows):
            if G[i][0][1] < waist - 110: continue
            for j in range(cols):
                H[i][j] = G[i][j].copy(); H[i][j][2] = max(G[i][j][2], (G[i - 1][j][2] + G[i + 1][j][2]) / 2)
        G = H
    return G

def ss_(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)

def strap(pc, pts, width, part, out_of):
    """A flat band along pts, width across, its face away from out_of(p)."""
    G0, G1 = [], []
    for i, p in enumerate(pts):
        t = norm(pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])
        o = norm(p - out_of(p)); s = norm(np.cross(t, o))
        G0.append(p - s * width / 2); G1.append(p + s * width / 2)
    pc.grid([G0, G1], lambda i, j: part)

def build_aprons(B, hi):
    out = {}
    neck = B.bone["Neck"][0][1]; hip = B.bone["Pelvis"][0][1]; knee = B.bone["Shin (right)"][0][1]
    waist = hip + 0.55 * (B.bone["Chest"][0][1] - hip)
    chestTop = neck - 95
    for kind in ("shop", "leather", "half"):
        pc = Piece()
        if kind == "half":
            top, bottom, wt, wm, off = waist + 8, hip - 230, 175, 175, 6.0
        elif kind == "shop":
            top, bottom, wt, wm, off = chestTop, knee + 40, 125, 185, 9.0
        else:
            top, bottom, wt, wm, off = chestTop + 15, knee - 120, 135, 200, 11.0
        G = apron_sheet(B, hi, top, bottom, wt, wm, off)
        rows, cols = len(G) - 1, len(G[0])
        def part_of(i, j):
            y = (G[i][j][1] + G[i + 1][j][1]) / 2; x = (G[i][j][0] + G[i][j + 1][0]) / 2
            if kind == "shop" and hip - 170 < y < hip - 40 and abs(x) < 150 and abs(x) > 8: return 2
            if kind == "shop" and neck - 210 < y < neck - 130 and -20 < x < 70: return 2
            if kind == "half" and y < hip - 50 and y > hip - 180: return 2
            if kind == "half" and y > waist - 18: return 1
            if kind == "leather" and neck - 230 < y < neck - 150 and -60 < x < 60: return 2
            return 0
        pc.grid(G, part_of)
        cz = lambda p: np.array([0, p[1], -60.0])
        if kind != "half":   # the neck strap: from the bib's top corners round the back of the neck
            for s in (-1, 1):
                c0 = G[0][0 if s < 0 else -1]
                nz = mid_at(hi, neck + 10, 90)[1]
                pts = [c0 + np.array([-s * 8, -4, 0])]
                for f in np.linspace(0, 1, 6)[1:]:
                    a = s * (0.5 + 2.1 * f) * (1 if True else 1)
                    yy = c0[1] + (neck + 18 - c0[1]) * min(1.0, f * 1.6)
                    d = np.array([math.sin(a), 0, math.cos(a)])
                    p, n = cast(hi, np.array([0, yy, nz]) + d * 400, -d, skip=("Upper arm", "Forearm", "Hand"))
                    pts.append((p if p is not None else np.array([0, yy, nz]) + d * 70) + d * 4)
                pts.append(np.array([0, neck + 24, pts[-1][2] - 2]))
                strap(pc, pts, 22, 1, lambda p: np.array([0, p[1], nz]))
        # the waist ties: round the back at the waist
        wz = mid_at(hi, waist + 10)[1]
        ring = ring_at(hi, waist + 10, (0, wz), 20, 5.0, inside=False, a0=0.55 * math.pi, a1=1.45 * math.pi, closed=False)
        ring = [np.array([-p[0], p[1], p[2]]) if False else p for p in ring]
        strap(pc, [G[min(rows, 2) if kind != "half" else 0][-1]] + ring[::-1] + [G[0][0]] if kind == "half" else ring, 24, 1, lambda p: np.array([0, p[1], wz]))
        if kind == "leather":   # rivets where the straps meet the bib
            for s in (-1, 1):
                c = G[0][0 if s < 0 else -1] + np.array([-s * 8, -10, 2])
                pc.box(c, [4, 0, 0], [0, 4, 0], [0, 0, 2], 3)
        out[kind] = make_piece(f"{B.gender}_apron_{kind}", pc, hi, weights=apron_weights(B, hi))
    return out

def apron_weights(B, hi):
    """Below the hips an apron hangs from the waist: its corners go with the pelvis alone, so its front stays flat
    however the legs stand (tied to the thighs, the game's stance pulled its hem in); the game pushes it forward
    where a leg comes through (charmesh::clearLegs), and never with the shins (the knee bending back would fold the
    hem)."""
    bi = hi["bi"]; hipY = B.bone["Thigh (right)"][0][1]
    def f(V, W):
        W = W.copy()
        for i, p in enumerate(V):
            u = ss_(0.0, 1.0, (hipY + 40 - p[1]) / 140.0)
            if u <= 0: continue
            low = np.zeros(W.shape[1])
            low[bi["Pelvis"]] = 1.0
            W[i] = (1 - u) * W[i] + u * low
        return W
    return f

def build_belts(B, hi):
    out = {}
    hip = B.bone["Pelvis"][0][1]
    waist = hip + 0.55 * (B.bone["Chest"][0][1] - hip)
    wz = mid_at(hi, waist)[1]
    def band(pc, y, h, off, part, n=28):
        lo = ring_at(hi, y - h / 2, (0, wz), n, off)
        hi_ = ring_at(hi, y + h / 2, (0, wz), n, off)
        lo_in = ring_at(hi, y - h / 2, (0, wz), n, off - 4)
        hi_in = ring_at(hi, y + h / 2, (0, wz), n, off - 4)
        pc.grid([lo_in, lo, hi_, hi_in], lambda i, j: part, closed=True)
        return lo, hi_
    def frame_at(a, y, off):
        d = np.array([math.sin(a), 0, math.cos(a)])
        p, n = cast(hi, np.array([0, y, wz]), d, skip=("Upper arm", "Forearm", "Hand"))
        p = (p if p is not None else np.array([0, y, wz]) + d * 150) + d * off
        tng = np.array([math.cos(a), 0, -math.sin(a)])
        return p, d, tng
    # the plain belt
    pc = Piece()
    band(pc, waist + 5, 34, 5.0, 0)
    p, d, t = frame_at(0, waist + 5, 7.5)
    pc.box(p, t * 19, [0, 15, 0], d * 2.5, 1)
    out["belt"] = make_piece(f"{B.gender}_belt", pc, hi)
    # tool belts
    for kind in ("leather", "utility"):
        pc = Piece()
        y = waist - 6
        band(pc, y, 48 if kind == "leather" else 42, 8.0, 0)
        p, d, t = frame_at(0, y, 11)
        pc.box(p, t * 26, [0, 22, 0], d * 3.5, 2)
        def pouch(a, w, h, dp, part=1, tools=()):
            p, d, t = frame_at(a, y, 8)
            c = p + d * dp / 2 - np.array([0, h / 2 - 14, 0])
            pc.box(c, t * w / 2, [0, h / 2, 0], d * dp / 2, part)
            pc.box(c + d * (dp / 2 + 3) - np.array([0, h * 0.15, 0]), t * w * 0.42, [0, h * 0.3, 0], d * 3, part)   # (its front pocket)
            for (u, lift, r, part2, ln) in tools:   # handles standing out of the top
                b = c + t * (u * w / 2) + np.array([0, h / 2 - 10, 0]) + d * (dp * 0.1)
                pc.tube([b, b + np.array([0, lift, 0])], [r, r * 0.9], 6, part2)
        if kind == "leather":
            pouch(0.85, 120, 150, 55, 1, ((-0.5, 60, 6, 3, 0), (-0.1, 75, 3, 4, 0), (0.3, 55, 7, 6, 0)))
            pouch(-0.85, 120, 150, 55, 1, ((-0.3, 70, 4, 4, 0), (0.25, 50, 6, 3, 0)))
            # the hammer: through a loop at the side, its head up
            p, d, t = frame_at(-1.6, y, 12)
            hb = p + d * 14
            pc.box(hb, t * 14, [0, 10, 0], d * 10, 1)   # (the loop)
            pc.tube([hb + np.array([0, -230, 0]), hb + np.array([0, 40, 0])], [11, 13], 8, 3)
            pc.box(hb + np.array([0, 50, 0]), t * 14, [0, 14, 0], d * 55, 4)
        else:
            pouch(0.9, 70, 115, 32, 1)
            pouch(1.5, 55, 95, 30, 6)
            p, d, t = frame_at(-1.2, y, 9)
            pc.box(p + d * 20 - np.array([0, 20, 0]), t * 34, [0, 34, 0], d * 18, 5)   # (a tape measure)
            p, d, t = frame_at(-2.2, y, 9)
            pc.box(p + d * 14 - np.array([0, 45, 0]), t * 18, [0, 55, 0], d * 9, 6)   # (a knife's sheath)
        out[kind] = make_piece(f"{B.gender}_toolbelt_{kind}", pc, hi)
    return out

def build_coat(B, hi):
    hip = B.bone["Pelvis"][0][1]; knee = B.bone["Shin (right)"][0][1]
    waist = hip + 0.55 * (B.bone["Chest"][0][1] - hip)
    top, bottom = waist - 40, knee + 70
    rows = 9
    G = []
    gap = 0.16
    # (0.10.23) the skirt hangs like cloth: each row goes round the outside of everything at that height (the support
    # function of the body's corners there: both legs inside one smooth loop), and never comes in below the row above it.
    # It used to be cast in toward the middle, which dipped between the legs and left the coat showing through them.
    lo = hi["cast"] if "cast" in hi else hi
    arms = [k for k, nm in enumerate(lo["bones"]) if nm.startswith(("Upper arm", "Forearm", "Hand"))]
    notArm = lo["W"][:, arms].sum(1) < 0.3 if arms else np.ones(len(lo["P"]), bool)
    c0 = mid_at(hi, top, 260)
    n = 26
    prev = None
    for i in range(rows + 1):
        y = top + (bottom - top) * i / rows
        P = lo["P"][(np.abs(lo["P"][:, 1] - y) < 22) & notArm]
        c = np.array([0.0, c0[1]])
        h = []
        for k in range(n + 1):
            a = gap + (2 * math.pi - 2 * gap) * k / n
            d = np.array([math.sin(a), math.cos(a)])
            h.append(float(((P[:, [0, 2]] - c) @ d).max()) if len(P) else 120.0)
        h = np.array(h)
        for _ in range(2):   # (smoothed round, never pulled in: the loop stays outside the body)
            h = np.maximum(h, (np.roll(h, 1) + 2 * h + np.roll(h, -1)) / 4)
        if prev is not None: h = np.maximum(h, prev)   # (hanging: no narrower than the row above)
        prev = h
        off = 4.0 + 10 * i / rows   # (round the body as clothed: the shirt and trousers under it)
        G.append([np.array([c[0] + math.sin(gap + (2 * math.pi - 2 * gap) * k / n) * (h[k] + off), y,
                            c[1] + math.cos(gap + (2 * math.pi - 2 * gap) * k / n) * (h[k] + off)]) for k in range(n + 1)])
    pc = Piece()
    def part_of(i, j):
        y = (G[i][j][1] + G[i + 1][j][1]) / 2; a = gap + (2 * math.pi - 2 * gap) * (j + 0.5) / 26
        return 2 if hip - 170 < y < hip - 50 and (0.7 < a < 1.3 or 2 * math.pi - 1.3 < a < 2 * math.pi - 0.7) else 0
    pc.grid(G, part_of)
    return make_piece(f"{B.gender}_coat", pc, hi, outward=lambda c: np.array([0, c[1], mid_at(hi, c[1], 260)[1]]))

# ------------------------------------------------------------------------------------------------ clothes as layers
# (0.10.23, the owner's: "model the clothing so that it doesn't apply at the skin level but as a layer") Shirts and
# trousers are loose shells of their own over the body. Each starts as the body's own high-resolution surface, cut out
# where the garment goes along smooth curves through the triangles (level sets: the same necklines, V and arm holes the
# game paints on the skin, so the skin under them matches), pushed off the skin, then draped: round the trunk each level
# goes round the outside of everything there (the cloth bridges between the breasts, over the small of the back and
# between the buttocks) and comes in no faster than cloth falls below that (a shirt hangs from the chest and the
# shoulder blades, trouser legs from the seat and the calves). It's kept clear of the body as drawn (and a shirt of the
# trousers, trousers of the boots), then made low poly. Every shirt has long sleeves and a long hem, and the trousers
# long legs: the game cuts each to the look (core charmesh::clip), so one shirt is a T-shirt or long sleeves, tucked in
# or hanging out.
ARMS = ("Upper arm", "Forearm", "Hand")

class Shell:
    """A triangle mesh in model mm with the body's bone weights at each corner."""
    def __init__(self, V, W, T):
        self.V = np.asarray(V, float); self.W = np.asarray(W, float); self.T = np.asarray(T, int).reshape(-1, 3)
    def copy(self): return Shell(self.V.copy(), self.W.copy(), self.T.copy())

def body_shell(hi):
    T = []
    for f in hi["faces"]:
        for k in range(1, len(f) - 1): T.append((f[0], f[k], f[k + 1]))
    return Shell(hi["P"], hi["W"], T)

def compact(V, W, T):
    T = np.asarray(T, int).reshape(-1, 3)
    used = np.unique(T)
    remap = -np.ones(len(V), int); remap[used] = np.arange(len(used))
    return Shell(np.asarray(V)[used], np.asarray(W)[used], remap[T])

def level_cut(S, f, eps=0.02):
    """S less everything where f > 0, cut along f = 0 through the triangles (f(V, W) -> one value per corner, mm)."""
    fv = np.asarray(f(S.V, S.W), float)
    fv = np.where(np.abs(fv) < eps, 0.0, fv)
    pos = (fv > 0)[S.T].sum(1)
    out = [S.T[pos == 0]]
    V, W = [S.V], [S.W]
    extraV, extraW, cache = [], [], {}
    n0 = len(S.V)
    def cross(i, j):
        k = (min(i, j), max(i, j))
        if k not in cache:
            a, b = k
            t = fv[a] / (fv[a] - fv[b])
            extraV.append(S.V[a] + (S.V[b] - S.V[a]) * t); extraW.append(S.W[a] + (S.W[b] - S.W[a]) * t)
            cache[k] = n0 + len(extraV) - 1
        return cache[k]
    add = []
    for tri in S.T[(pos > 0) & (pos < 3)]:
        poly = []
        for e in range(3):
            i, j = int(tri[e]), int(tri[(e + 1) % 3])
            if fv[i] <= 0: poly.append(i)
            if (fv[i] < 0 < fv[j]) or (fv[j] < 0 < fv[i]): poly.append(cross(i, j))
        for k in range(1, len(poly) - 1): add.append((poly[0], poly[k], poly[k + 1]))
    if extraV: V.append(np.array(extraV)); W.append(np.array(extraW))
    if add: out.append(np.array(add, int))
    return compact(np.vstack(V), np.vstack(W), np.vstack(out))

def largest_part(S):
    parent = list(range(len(S.V)))
    def find(a):
        while parent[a] != a: parent[a] = parent[parent[a]]; a = parent[a]
        return a
    for a, b, c in S.T:
        ra, rb, rc = find(a), find(b), find(c)
        parent[rb] = ra; parent[find(rc)] = ra
    roots = np.array([find(i) for i in range(len(S.V))])
    tr = roots[S.T[:, 0]]
    vals, cnt = np.unique(tr, return_counts=True)
    keep = vals[np.argmax(cnt)]
    return compact(S.V, S.W, S.T[tr == keep])

def vnormals(V, T):
    a, b, c = V[T[:, 0]], V[T[:, 1]], V[T[:, 2]]
    fn = np.cross(b - a, c - a)
    N = np.zeros_like(V)
    for k in range(3): np.add.at(N, T[:, k], fn)
    return N / np.linalg.norm(N, axis=1, keepdims=True).clip(1e-9)

def edges_of(T):
    E = np.sort(np.vstack([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), 1)
    u, cnt = np.unique(E, axis=0, return_counts=True)
    return u, u[cnt == 1]

def smooth(V, E, mask, iters, lam=0.5, mu=-0.53):
    n = len(V)
    deg = np.zeros(n); np.add.at(deg, E[:, 0], 1); np.add.at(deg, E[:, 1], 1)
    V = V.copy()
    for _ in range(iters):
        for k in (lam, mu):
            acc = np.zeros_like(V)
            np.add.at(acc, E[:, 0], V[E[:, 1]]); np.add.at(acc, E[:, 1], V[E[:, 0]])
            V = V + k * (acc / deg[:, None].clip(1) - V) * mask[:, None]
    return V

def fill_dips(V, T, E, mask, iters, step=0.5):
    """Dips filled, bumps left: each corner moved toward its neighbours' middle only when that is outward (along its
    normal). Cloth bridges a navel, the grooves between muscles and the steps between drape rings, where plain smoothing
    also shrank it back onto the skin."""
    n = len(V)
    deg = np.zeros(n); np.add.at(deg, E[:, 0], 1); np.add.at(deg, E[:, 1], 1)
    V = V.copy()
    for _ in range(iters):
        N = vnormals(V, T)
        acc = np.zeros_like(V)
        np.add.at(acc, E[:, 0], V[E[:, 1]]); np.add.at(acc, E[:, 1], V[E[:, 0]])
        L = acc / deg[:, None].clip(1) - V
        d = np.maximum((L * N).sum(1), 0) * mask
        V = V + N * (d * step)[:, None]
    return V

def tree_of(V, T):
    return BVHTree.FromPolygons([tuple(Vector(p) * SCALE) for p in V], [tuple(int(i) for i in t) for t in T])

def keep_outside(V, obstacles, mask=None):
    """Each corner at least `gap` mm outside each obstacle: (a ray tree whose faces face outward, the gap[, open]). An
    open one (a shirt, trousers: they have edges) only counts where the nearest point is inside a face, not on its
    edge (a corner above the trousers' top edge would be pulled down onto it)."""
    V = V.copy()
    for i in range(len(V)):
        if mask is not None and not mask[i]: continue
        q = V[i]
        for ob in obstacles:
            tree, gap = ob[0], ob[1]
            if np.ndim(gap): gap = gap[i]   # (a gap for each corner)
            loc, nrm, idx, dist = tree.find_nearest(Vector(q * SCALE), 120 * SCALE)
            if loc is None: continue
            l = np.array(loc) / SCALE; n = np.array(nrm)
            s = float(np.dot(q - l, n))
            if len(ob) > 2 and ob[2] and np.linalg.norm(q - l - n * s) > 0.5: continue
            if s < gap: q = l + n * gap
        V[i] = q
    return V

def hull2d(pts):
    pts = sorted(set(map(tuple, np.round(pts, 2))))
    if len(pts) < 3: return np.array(pts)
    def cr(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for p in pts:
        while len(lo) >= 2 and cr(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) >= 2 and cr(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return np.array(lo[:-1] + up[:-1])

def hull_radius(P2, angles):
    """How far out the convex hull of points (x, z about the middle) reaches at each angle (0 ahead, + toward +x)."""
    H = hull2d(P2)
    if len(H) < 3: return None
    E = np.roll(H, -1, 0) - H
    out = np.zeros(len(angles))
    for i, a in enumerate(angles):
        d = np.array([math.sin(a), math.cos(a)])
        det = -d[0] * E[:, 1] + E[:, 0] * d[1]
        ok = np.abs(det) > 1e-9
        t = np.where(ok, (-H[:, 0] * E[:, 1] + E[:, 0] * H[:, 1]) / np.where(ok, det, 1), -1)
        sp = np.where(ok, (d[0] * H[:, 1] - d[1] * H[:, 0]) / np.where(ok, det, 1), -1)
        good = ok & (sp >= -1e-6) & (sp <= 1 + 1e-6) & (t > 0)
        out[i] = t[good].max() if good.any() else np.linalg.norm(H, axis=1).max()
    return out

class Marks:
    """The body's landmarks as the game's paint (core charpaint Ctx) measures them from the body as drawn."""
    def __init__(self, B, lo, dense=None):
        bn = B.bone
        self.hip = bn["Pelvis"][0][1]; self.chestA = bn["Chest"][0][1]; self.neck = bn["Neck"][0][1]
        self.shoulderY = bn["Upper arm (right)"][0][1]; self.shoulderX = abs(bn["Upper arm (right)"][0][0])
        self.knee = bn["Shin (right)"][0][1]; self.ankle = bn["Foot (right)"][0][1]
        self.waist = self.hip + 0.55 * (self.chestA - self.hip)
        P = lo["P"]; self.P = P
        # (the middle line from the dense body: the low one's corners are too few in a narrow band down the middle, and
        # a band with no corner behind put the "middle" on the front: it jumped 100 mm between heights, and the shirts'
        # drape, measured round it, stood 30 mm off a woman's belly)
        D = dense["P"] if dense is not None else P
        def midZ(y):
            sel = D[(np.abs(D[:, 1] - y) < 12) & (np.abs(D[:, 0]) < 30)]
            return float((sel[:, 2].min() + sel[:, 2].max()) / 2) if len(sel) else None
        self.hipZ = midZ(self.hip + 40) or 0.0; self.neckZ = midZ(self.neck + 45) or 0.0
        mid = [(y, z) for y in np.arange(self.hip - 120, self.neck + 100.1, 20) for z in [midZ(y)] if z is not None]
        zs = np.array([z for _, z in mid])
        for _ in range(2): zs[1:-1] = (zs[:-2] + 2 * zs[1:-1] + zs[2:]) / 4
        self.mid = [(y, float(z)) for (y, _), z in zip(mid, zs)]
        h = np.hypot(P[:, 0], P[:, 2] - self.neckZ)
        sel = (np.abs(P[:, 1] - (self.neck + 45)) < 12) & (h < 95)
        self.neckR = float(np.sort(h[sel])[sel.sum() // 2]) if sel.sum() > 8 else 58.0
        at = -np.ones(36)
        sel = (np.abs(P[:, 1] - (self.neck + 40)) <= 16) & (h <= 1.35 * self.neckR)
        for q, hh in zip(P[sel], h[sel]):
            k = int(math.floor((math.atan2(q[0], q[2] - self.neckZ) + math.pi) / (2 * math.pi) * 36 + 18)) % 36
            at[k] = max(at[k], hh)
        for _ in range(36):
            for k in range(36):
                if at[k] < 0:
                    a_, b_ = at[(k + 35) % 36], at[(k + 1) % 36]
                    if a_ > 0 or b_ > 0: at[k] = (a_ + b_) / 2 if a_ > 0 and b_ > 0 else max(a_, b_)
        sm = np.where(at > 0, at, self.neckR)
        for _ in range(2): sm = 0.25 * np.roll(sm, 1) + 0.5 * sm + 0.25 * np.roll(sm, -1)
        self.neckAt = sm
    def midAt(self, y):
        y = np.asarray(y, float)
        ys = np.array([a for a, _ in self.mid]); zs = np.array([b for _, b in self.mid])
        return np.interp(y, ys, zs)
    def frontOf(self, V):
        mz = self.midAt(V[:, 1])
        zc = mz + (self.neckZ - mz) * ssv(self.neck - 50, self.neck, V[:, 1])
        dx, dz = V[:, 0] * 0.55, V[:, 2] - zc
        l = np.hypot(dx, dz)
        return np.where(l > 1e-6, dz / np.where(l > 1e-6, l, 1), 0)
    def neckRadius(self, V):
        f = (np.arctan2(V[:, 0], V[:, 2] - self.neckZ) + math.pi) / (2 * math.pi) * 36 + 17.5
        k = np.floor(f).astype(int); u = f - k
        return self.neckAt[k % 36] * (1 - u) + self.neckAt[(k + 1) % 36] * u
    def neckline(self, V, kind, margin=2.0):
        """> 0 where the neck shows above the top (kind crew, collar or tank), as the game paints the skin."""
        fr = self.frontOf(V)
        front = np.clip((fr + 1) / 2, 0, 1) ** 2
        dy = V[:, 1] - (self.neck - 6)
        h = np.hypot(V[:, 0], V[:, 2] - self.neckZ)
        w = ssv(-0.45, 0.15, fr)
        d = np.where(dy >= 0, h, np.hypot(h, dy))
        rn = self.neckRadius(V) * (1 - w) + self.neckR * w
        R = {"collar": rn + 3 + 10 * front, "crew": rn + 5 + 24 * front, "tank": rn + 14 + 44 * front}[kind]
        return R - d - margin

def ssv(a, b, x):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def bone_cols(hi, prefixes):
    return [k for k, nm in enumerate(hi["bones"]) if nm.startswith(prefixes)]

def drape_table(P, keep, ys, zc_of, A=72, slope=0.3, hang_from=None):
    """For each height a ring: how far out the body's hull reaches at each angle round the middle (zc_of(y)); below
    hang_from no faster in than `slope` mm per mm down (a number, or one for each height)."""
    angles = np.linspace(-math.pi, math.pi, A, endpoint=False)
    R = np.full((len(ys), A), np.nan)
    for i, y in enumerate(ys):
        sel = P[(np.abs(P[:, 1] - y) < 10) & keep]
        if len(sel) < 6: continue
        r = hull_radius(sel[:, [0, 2]] - np.array([0.0, zc_of(y)]), angles)
        if r is not None: R[i] = r
    good = ~np.isnan(R[:, 0])
    if not good.any(): return angles, None
    for i in range(len(ys)):
        if not good[i]:
            j = np.argmin(np.where(good, np.abs(np.arange(len(ys)) - i), 1e9)); R[i] = R[j]
    for _ in range(2): R = np.maximum(R, (np.roll(R, 1, 1) + 2 * R + np.roll(R, -1, 1)) / 4)
    for _ in range(3):   # (smoothed up and down too, never in: rings 10 mm apart caught different corners: ridges)
        Rs = R.copy(); Rs[1:-1] = (R[:-2] + 2 * R[1:-1] + R[2:]) / 4
        R = np.maximum(R, Rs)
    dy = ys[1] - ys[0]
    for i in range(len(ys) - 2, -1, -1):
        sl = slope(ys[i]) if callable(slope) else slope
        if hang_from is None or ys[i] < hang_from: R[i] = np.maximum(R[i], R[i + 1] - sl * dy)
    return angles, R

def table_at(ys, angles, R, y, a):
    fi = np.clip((y - ys[0]) / (ys[1] - ys[0]), 0, len(ys) - 1.001)
    i = int(fi); u = fi - i
    A = len(angles)
    fa = (a + math.pi) / (2 * math.pi) * A
    k = int(math.floor(fa)) % A; v = fa - math.floor(fa)
    r0 = R[i, k] * (1 - v) + R[i, (k + 1) % A] * v
    r1 = R[i + 1, k] * (1 - v) + R[i + 1, (k + 1) % A] * v
    return r0 * (1 - u) + r1 * u

def drape(V, w, ys, angles, R, centre_of, off, reach=(70.0, 35.0)):
    """Each corner with weight w > 0 moved out (round centre_of(y)) to the table's ring + off; corners far inside it
    (a fold the cloth doesn't reach into, as the crotch) are left."""
    V = V.copy()
    for i in np.nonzero(w > 0)[0]:
        y = V[i, 1]
        cx, cz = centre_of(y)
        dx, dz = V[i, 0] - cx, V[i, 2] - cz
        r = math.hypot(dx, dz)
        if r < 1e-6: continue
        a = math.atan2(dx, dz)
        t = table_at(ys, angles, R, y, a) + off[i]
        gap = t - r
        if gap <= 0: continue
        k = w[i] * float(ssv(reach[0], reach[1], gap))
        V[i, 0] = cx + dx / r * (r + gap * k); V[i, 2] = cz + dz / r * (r + gap * k)
    return V

def finish_shell(name, S, hi, tris, obstacles, part_of, keep_edges=True):
    """S made low poly in Blender (its edges kept), kept clear of the obstacles, rigged from the body, unwrapped and
    written; returns the final corners and triangles."""
    ob = make_object(name, S.V, [tuple(int(i) for i in t) for t in S.T])
    _, bE = edges_of(S.T)
    if keep_edges and len(bE):
        g = ob.vertex_groups.new(name="edge")
        g.add([int(i) for i in np.unique(bE)], 1.0, "REPLACE")
    decimate(ob, tris, keep_group="edge" if keep_edges and len(bE) else None, keep_factor=8.0)
    me = ob.data
    V = np.array([v.co for v in me.vertices]) / SCALE
    T = []
    for p in me.polygons:
        vs = list(p.vertices)
        for k in range(1, len(vs) - 1): T.append((vs[0], vs[k], vs[k + 1]))
    T = np.array(T, int)
    V = keep_outside(V, obstacles)
    for v, p in zip(me.vertices, V): v.co = Vector(p * SCALE)
    me.update()
    for vg in list(ob.vertex_groups): ob.vertex_groups.remove(vg)
    bones = hi["bones"]
    for b in bones: ob.vertex_groups.new(name=b)
    Wt = weights_from(hi, V)
    for i, row in enumerate(Wt):
        for j in np.nonzero(row > 0.01)[0]: ob.vertex_groups[int(j)].add([i], float(row[j]), "REPLACE")
    for p in me.polygons: p.use_smooth = True
    smart_uv(ob, 0.02, pack_margin=0.01, angle=55.0)
    parts = [part_of(V[list(p.vertices)].mean(0), Wt[list(p.vertices)].mean(0)) for p in me.polygons]
    collect(name, ob, mat_of=lambda poly: parts[poly.index], bone_names=bones)
    return V, T, Wt

def garment_offsets(S, M, full, snug_from=None, snug=1.2, reach=30.0):
    """How far each corner stands off the skin: `full`, easing to `snug` near the edges snug_from picks (necklines)."""
    off = np.full(len(S.V), full)
    if snug_from is not None:
        _, bE = edges_of(S.T)
        bv = np.unique(bE)
        bv = bv[snug_from(S.V[bv], S.W[bv])]
        if len(bv):
            d = np.full(len(S.V), 1e9)
            for a in range(0, len(bv), 64):
                d = np.minimum(d, np.linalg.norm(S.V[:, None, :] - S.V[bv[a:a + 64]][None, :, :], axis=2).min(1))
            off = snug + (full - snug) * ssv(0, reach, d)
    return off

def shirt_shell(B, hi, M, kind, trousers_tree, over=None):
    """A top: kind crew, v (a collar's V), tank or open (the V, open down the front)."""
    S = body_shell(hi)
    arm = S.W[:, bone_cols(hi, ARMS)].sum(1)
    hand = bone_cols(hi, ("Hand",))
    vb = M.neck - 75
    cuts = [lambda V, W: V[:, 1] - (M.neck + 70),                        # (the head)
            lambda V, W: W[:, hand].sum(1) - 0.35,                      # (the hands: sleeves long to the wrists)
            lambda V, W: (M.waist - 110) - V[:, 1]]                     # (the legs: the longest hem)
    if kind == "crew": cuts.append(lambda V, W: M.neckline(V, "crew"))
    if kind in ("v", "open"):
        def vcut(V, W):
            fr = M.frontOf(V)
            front = np.clip((fr + 1) / 2, 0, 1) ** 2
            inV = (V[:, 2] > 0) & (front > 0.3)
            hw = (V[:, 1] - vb) * 0.42
            if kind == "open":   # (open down the front, wider toward the hem)
                hw = np.where(V[:, 1] > vb + 20, hw, 8.4 + 0.12 * (vb + 20 - V[:, 1]))
            return np.maximum(M.neckline(V, "collar"), np.where(inV, hw - np.abs(V[:, 0]) - 2.0, -50.0))
        cuts.append(vcut)
    if kind == "tank":
        sx = M.shoulderX
        def tank(V, W):
            ax = np.abs(V[:, 0])
            strap = np.minimum(ax - 0.36 * sx, 0.58 * sx - ax)
            neck = np.minimum(M.neckline(V, "tank"), -strap)
            hole = np.minimum(V[:, 1] - (M.shoulderY - 140), ax - sx * (0.58 + 0.36 * ssv(M.shoulderY - 40, M.shoulderY - 140, V[:, 1])) - 2.0)
            arms = W[:, bone_cols(hi, ARMS)].sum(1) - 0.5
            return np.maximum(np.maximum(neck, hole), arms * 60)
        cuts.append(tank)
    for f in cuts: S = level_cut(S, f)
    S = largest_part(S)
    armw = S.W[:, bone_cols(hi, ARMS)].sum(1)
    N = vnormals(S.V, S.T)
    def neck_edge(Vb, Wb):
        return (Vb[:, 1] > M.shoulderY - 170) & (Wb[:, bone_cols(hi, ARMS)].sum(1) < 0.5) & (np.abs(Vb[:, 0]) < M.shoulderX * 0.75)
    off = garment_offsets(S, M, 5.0, neck_edge)
    if kind == "open": off = off + 1.0
    # (snug at the wrists: a long sleeve's cuff)
    fore = bone_cols(hi, ("Forearm",))
    V = S.V + N * off[:, None]
    # the drape round the trunk: hull rings from the hips to the arm pits, hanging below the chest
    lo = hi["cast"]
    keep = hi["W"][:, bone_cols(hi, ARMS)].sum(1) < 0.3
    # (up to the shoulders: the arms are left out of the rings by their weights; a fade by height alone stopped under
    # a woman's bust)
    top = M.shoulderY - 20
    ys = np.arange(M.waist - 130, top + 1, 10.0)
    # (one centre for every ring: the trunk's middle moves 40 mm forward from a man's chest to his belly, and rings round
    # moving centres, hung one from the next, stood his shirt 27 mm off his belly)
    zmid = float(np.mean(M.midAt(ys)))
    zc = lambda y: zmid
    # (it falls from the chest, then comes in to the waist: worn tucked in, or under a belt, it isn't a tent there)
    # (a shirt falls nearly straight from the chest; it comes in to the waist below)
    angles, R = drape_table(hi["P"], keep, ys, zc, slope=lambda y: 0.18 if y > M.waist + 80 else 0.9)
    w = (1 - np.clip(armw * 2, 0, 1)) * (1 - ssv(top - 70, top - 10, V[:, 1]))
    V = drape(V, w, ys, angles, R, lambda y: (0.0, zc(y)), off)
    _, bE = edges_of(S.T)
    E, _ = edges_of(S.T)
    mask = np.ones(len(V)); mask[np.unique(bE)] = 0
    lotree = tree_of(lo["P"], np.array([t for f in lo["faces"] for t in [(f[0], f[k], f[k + 1]) for k in range(1, len(f) - 1)]]))
    obst = [(lotree, 3.0)]
    # (the cloth's own stand-off held through the smoothing: smoothing alone shrank it back onto the skin, 3 mm off a
    # man's navel; and the drape again after each round, so dips under the hull stay bridged)
    stand = [(lotree, np.clip(off - 1.0, 1.0, 4.0))]
    if over is not None: stand.append(over)
    T0 = np.asarray(S.T)
    fillm = mask * (armw < 0.3)   # (not round the arm pits: that would web the sleeve to the side)
    Vd = V.copy()
    for it in range(3):   # (cloth doesn't follow every dip of the skin: the navel, the ribs)
        V = fill_dips(V, T0, E, fillm, 15)
        d = V - Vd; l = np.linalg.norm(d, axis=1, keepdims=True)   # (bridging dips, not blowing the shirt up)
        V = Vd + d * np.minimum(1.0, 6.0 / np.maximum(l, 1e-9))
        V = smooth(V, E, mask, 4)
        V = keep_outside(V, stand)
        if trousers_tree is not None: V = keep_outside(V, [(trousers_tree, 2.5, True)])
    S.V = V
    allobst = obst + ([(trousers_tree, 2.0, True)] if trousers_tree is not None else []) + ([over] if over is not None else [])
    def part_of(c, wt):   # 1: a sleeve (the game cuts sleeves on these only)
        return 1 if wt[bone_cols(hi, ARMS)].sum() > 0.5 else 0
    return finish_shell(f"{B.gender}_top_{kind}", S, hi, 2600 if kind != "tank" else 1800, allobst, part_of)

def trousers_shell(B, hi, M, boots_tree):
    S = body_shell(hi)
    foot = bone_cols(hi, ("Foot",))
    cuts = [lambda V, W: V[:, 1] - (M.waist + 12), lambda V, W: np.maximum(45.0 - V[:, 1], (W[:, foot].sum(1) - 0.5) * 60),
            lambda V, W: W[:, bone_cols(hi, ARMS)].sum(1) - 0.5]
    for f in cuts: S = level_cut(S, f)
    S = largest_part(S)
    N = vnormals(S.V, S.T)
    # (the waistband snug: a shirt worn over it has to clear its edge, which keep_outside can't push past)
    off = garment_offsets(S, M, 4.0, lambda V, W: V[:, 1] > M.waist - 30, snug=1.0, reach=40.0)
    V = S.V + N * off[:, None]
    P = hi["P"]
    noarm = hi["W"][:, bone_cols(hi, ARMS)].sum(1) < 0.3
    # where the legs part
    cr = P[(np.abs(P[:, 0]) < 8) & noarm & (P[:, 1] < M.hip) & (P[:, 1] > M.knee)]
    crotch = float(cr[:, 1].min()) if len(cr) else M.hip - 80
    zmid = float(np.mean(M.midAt(np.arange(crotch - 20, M.waist + 21, 10.0))))
    zc = lambda y: zmid
    # the seat and hips: round the trunk's middle (no hanging)
    ys = np.arange(crotch - 20, M.waist + 21, 10.0)
    angles, R = drape_table(P, noarm, ys, zc, slope=0.0, hang_from=-1e9)
    w = ssv(crotch - 40, crotch + 10, V[:, 1])
    V = drape(V, w, ys, angles, R, lambda y: (0.0, zc(y)), off, reach=(45.0, 25.0))
    # the legs: round each leg's middle, hanging from the seat down
    for side in (-1, 1):
        th = B.bone["Thigh (right)"]; sh = B.bone["Shin (right)"]
        def bone_line(y):
            a, b = (th if y > sh[0][1] else sh)
            u = min(1.0, max(0.0, (y - a[1]) / (b[1] - a[1])))
            p = a + (b - a) * u
            return np.array([side * abs(p[0]), p[1], p[2]])
        legP = P[noarm & (P[:, 0] * side > 0) & (hi["W"][:, bone_cols(hi, ("Foot",))].sum(1) < 0.4)]
        cache = {}
        def centre(y):
            k = round(y / 10)
            if k not in cache:
                bl = bone_line(y)
                sel = legP[(np.abs(legP[:, 1] - y) < 15) & (np.hypot(legP[:, 0] - bl[0], legP[:, 2] - bl[2]) < 120)]
                cache[k] = ((float(sel[:, 0].min() + sel[:, 0].max()) / 2, float(sel[:, 2].min() + sel[:, 2].max()) / 2) if len(sel) >= 4 else (bl[0], bl[2]))
            return cache[k]
        ys2 = np.arange(40.0, crotch + 1, 10.0)
        Ang = np.linspace(-math.pi, math.pi, 48, endpoint=False)
        R2 = np.zeros((len(ys2), 48))
        for i, y in enumerate(ys2):
            c = centre(y); bl = bone_line(y)
            sel = legP[(np.abs(legP[:, 1] - y) < 10) & (np.hypot(legP[:, 0] - bl[0], legP[:, 2] - bl[2]) < 120)]
            r = hull_radius(sel[:, [0, 2]] - np.array(c), Ang) if len(sel) >= 6 else None
            R2[i] = r if r is not None else (R2[i - 1] if i else 50.0)
        for _ in range(2): R2 = np.maximum(R2, (np.roll(R2, 1, 1) + 2 * R2 + np.roll(R2, -1, 1)) / 4)
        for i in range(len(ys2) - 2, -1, -1): R2[i] = np.maximum(R2[i], R2[i + 1] - 0.07 * 10)
        w2 = (1 - ssv(crotch - 60, crotch - 10, V[:, 1])) * (V[:, 0] * side > 0)
        V = drape(V, w2, ys2, Ang, R2, centre, off, reach=(60.0, 30.0))
    lo = hi["cast"]
    E, bE = edges_of(S.T)
    mask = np.ones(len(V)); mask[np.unique(bE)] = 0
    obst = [(tree_of(lo["P"], np.array([t for f in lo["faces"] for t in [(f[0], f[k], f[k + 1]) for k in range(1, len(f) - 1)]])), 3.0)]
    if boots_tree is not None: obst.append((boots_tree, 3.0, True))
    for it in range(4):
        V = smooth(V, E, mask, 12)
        V = keep_outside(V, obst)
    S.V = V
    print(B.gender, f"trousers: crotch at {crotch:.0f}")
    return finish_shell(f"{B.gender}_trousers", S, hi, 2200, obst, lambda c, wt: 0)

def piece_tree(d):
    P = d["P"]; I = np.array(d["I"]).reshape(-1, 3)
    return tree_of(P, I)

def build_collars(B, hi, M, shells):
    """Collars on the shirts' necklines: a band standing round the back of the neck and folded down over the shirt."""
    for kind, src in (("v", "v"), ("crew", "crew")):
        V, T, Wt = shells[src]
        _, bE = edges_of(T)
        bv = np.unique(bE)
        near = bv[(V[bv, 1] > M.neck - (40 if kind == "v" else 120)) & (np.hypot(V[bv, 0], V[bv, 2] - M.neckZ) < 130)]
        a = np.arctan2(V[near, 0], V[near, 2] - M.neckZ)
        u = np.mod(a, 2 * math.pi)
        gap = 0.45 if kind == "v" else 0.22
        sel = (u > gap) & (u < 2 * math.pi - gap)
        pts, u = V[near][sel], u[sel]
        order = np.argsort(u); pts, u = pts[order], u[order]
        n = 26
        U = np.linspace(u.min(), u.max(), n)
        base = np.stack([np.interp(U, u, pts[:, k]) for k in range(3)], 1)
        for _ in range(3): base[1:-1] = (base[:-2] + 2 * base[1:-1] + base[2:]) / 4
        out = np.stack([np.sin(U), np.zeros(n), np.cos(U)], 1)
        up = np.array([0, 1.0, 0])
        tree = tree_of(V, T)
        rows = [base + out * 0.8, base + up * 20 + out * 1.6, base + up * 30 + out * 3.5, base + up * 27 + out * 7.5]
        flap = base + up * 4 + out * 16
        flap = keep_outside(flap, [(tree, 2.0)])
        rows.append(flap)
        pc = Piece()
        pc.grid([list(r) for r in rows], lambda i, j: 1 if i == 0 else 0)
        make_piece(f"{B.gender}_collar_{kind}", pc, hi, outward=lambda c: np.array([0, c[1], M.neckZ]))

def outer_body(lo, shells, push=2.0):
    """The body as drawn, each corner pushed out along its normal to the outermost layer over it (+ push): what later
    pieces (boots over trousers, aprons, belts, the coat, long hair) are fitted round."""
    trees = [tree_of(V, T) for V, T in shells]
    P = lo["P"].copy()
    ob = lo["ob"]
    N = np.array([v.normal for v in ob.data.vertices])
    for i in range(len(P)):
        best = 0.0
        for tr in trees:
            loc, nrm, idx, dist = tr.ray_cast(Vector((P[i] + N[i] * 0.2) * SCALE), Vector(N[i]), 60 * SCALE)
            if loc is not None: best = max(best, dist / SCALE + push)
        P[i] = P[i] + N[i] * best
    faces = lo["faces"]
    bvh = BVHTree.FromPolygons([tuple(Vector(p) * SCALE) for p in P], faces)
    return dict(lo, P=P, bvh=bvh)

def build_layers(B, hi):
    """Trousers (over the boots), then the tops (over the trousers), then their collars; returns the outer body."""
    M = Marks(B, hi["cast"], hi)
    boots = [d for n, d in MESHES if n == f"{B.gender}_boots"]
    boots_tree = piece_tree(boots[0]) if boots else None
    tV, tT, tW = trousers_shell(B, hi, M, boots_tree)
    ttree = tree_of(tV, tT)
    shells = {"trousers": (tV, tT, tW)}
    for kind in ("crew", "v", "tank", "open"):
        # (the open shirt is worn over a tee: kept clear of it)
        over = (tree_of(*shells["crew"][:2]), 2.5, True) if kind == "open" else None
        shells[kind] = shirt_shell(B, hi, M, kind, ttree, over)
    build_collars(B, hi, M, shells)
    return outer_body(hi["cast"], [shells["trousers"][:2], shells["crew"][:2]])

def build_extras(B, low):
    print("== hair and clothes", B.gender)
    hi = hi_body(B)
    lo = hi_body(B, low)
    hi["cast"] = lo   # (fitted round the body as it's drawn, low poly: the high one's surface is up to a few mm inside it)
    build_footwear(B, hi, ("shoes", "boots"))   # (shoes and boots under the trousers' legs)
    hi["cast"] = build_layers(B, hi)            # (the rest goes over the clothes: the body pushed out to them)
    build_footwear(B, hi, ("wellies",))         # (rubber boots over the trousers)
    build_hair(B, hi)
    build_aprons(B, hi)
    build_belts(B, hi)
    build_coat(B, hi)


# ------------------------------------------------------------------------------------------------ main
for gender in ("male", "female"):
    clear_scene()
    B = Body(gender)
    SKELETONS[gender] = {"bones": [(n, a, b, np.array([0, 0, 1.0])) for n, a, b, _ in B.bones], "head": B.head}
    low = build_body(B)
    if gender == "male": build_hand(B)
    else: hand_frame(B)
    if "build_extras" in globals(): build_extras(B, low)
write(OUT)
