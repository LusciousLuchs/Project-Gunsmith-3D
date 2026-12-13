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

def make_piece(name, pc, hi, rigid=None, outward=None, uv=True):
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

def build_collar(B, hi):
    J = B.J
    neck = B.bone["Neck"][0][1]
    y0 = neck - 4
    c0 = mid_at(hi, y0 + 25, 90)
    n, gap = 22, 0.42   # (round the neck, open at the front)
    # (0.10.23: the collar was built from level rings cast out from inside the neck at its base, but below the top of
    #  the shoulders those rays come out far out on the shoulder (124 mm at the sides): flat tabs. Now the neck's
    #  own radius is taken higher up, where it's a clean column, and the collar sits where the neck meets the
    #  shoulders and chest, found by looking down from above just outside the neck.)
    rings = [ring_at(hi, y0 + h, c0, n, 0.0, a0=gap, a1=2 * math.pi - gap, closed=False) for h in (45, 55, 65)]
    dirs, rn = [], []
    for k in range(n + 1):
        a = gap + (2 * math.pi - 2 * gap) * k / n
        dirs.append(np.array([math.sin(a), 0, math.cos(a)]))
        rn.append(min(math.hypot(r[k][0] - c0[0], r[k][2] - c0[1]) for r in rings))
    def on_skin(k, r, lift, floor=None):   # (a point r mm from the neck's middle, lift mm above the skin under it)
        p = np.array([c0[0], y0 + 160, c0[1]]) + dirs[k] * r
        q, _ = cast(hi, p, np.array([0, -1, 0]), skip=("Upper arm", "Forearm", "Hand", "Head"))
        y = (q[1] if q is not None else y0) + lift
        return np.array([p[0], y if floor is None else max(y, floor), p[2]])
    base = [on_skin(k, rn[k] + 2.0, 1.0) for k in range(n + 1)]
    print(B.gender, "neck r", " ".join(f"{r:.0f}" for r in rn))
    print(B.gender, "base y", " ".join(f"{p[1]-y0:.0f}" for p in base))
    rows = [base,
            [b + dirs[k] * 2.0 + np.array([0, 22, 0]) for k, b in enumerate(base)],
            [b + dirs[k] * 4.0 + np.array([0, 32, 0]) for k, b in enumerate(base)],
            [b + dirs[k] * 8.5 + np.array([0, 29, 0]) for k, b in enumerate(base)],
            [on_skin(k, rn[k] + 17.0, 2.5, base[k][1] + 8) for k in range(n + 1)]]
    for i, r in enumerate(rows):
        rr = [math.hypot(p[0] - c0[0], p[2] - c0[1]) for p in r]
        print(B.gender, "collar row", i, f"y {min(p[1] for p in r) - y0:.0f}..{max(p[1] for p in r) - y0:.0f}", f"r {min(rr):.0f}..{max(rr):.0f}")
    pc = Piece()
    pc.grid(rows, lambda i, j: 1 if i == 0 else 0)
    return make_piece(f"{B.gender}_collar", pc, hi, outward=lambda c: np.array([0, c[1], c0[1]]))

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

def build_footwear(B, hi):
    out = {}
    ankle = B.bone["Foot (right)"][0]
    knee = B.bone["Shin (right)"][0]
    for kind, top, off, shaftTop in (("shoes", ankle[1] + 28, 3.0, None), ("boots", ankle[1] + 40, 4.0, ankle[1] + 125), ("wellies", ankle[1] + 40, 5.5, knee[1] - 80)):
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
    down; bridging the gap between the legs (each row's front a rounded envelope)."""
    waist = B.bone["Pelvis"][0][1] + 0.55 * (B.bone["Chest"][0][1] - B.bone["Pelvis"][0][1])
    G = []
    for i in range(rows + 1):
        y = top + (bottom - top) * i / rows
        w = wmid if y < waist else wtop + (wmid - wtop) * ss_(0.0, 1.0, (top - y) / max(1.0, top - waist))
        xs = np.linspace(-w, w, cols)
        zf = []
        for x in np.linspace(-w * 1.1, w * 1.1, 41):
            p, _ = cast(hi, np.array([x, y, 500.0]), np.array([0, 0, -1.0]), skip=("Upper arm", "Forearm", "Hand"))
            zf.append((x, p[2] if p is not None else -1e9))
        row = []
        for x in xs:
            z = max(zz - 0.0025 * (x - xx) ** 2 for xx, zz in zf)   # (a rounded envelope: no dip between the legs)
            row.append(np.array([x, y, z + off]))
        G.append(row)
    # (a little smoothing down the sheet, never back into the body)
    for _ in range(3):
        H = [list(r) for r in G]
        for i in range(1, rows):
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
        out[kind] = make_piece(f"{B.gender}_apron_{kind}", pc, hi)
    return out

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
        off = 12.0 + 8 * i / rows
        G.append([np.array([c[0] + math.sin(gap + (2 * math.pi - 2 * gap) * k / n) * (h[k] + off), y,
                            c[1] + math.cos(gap + (2 * math.pi - 2 * gap) * k / n) * (h[k] + off)]) for k in range(n + 1)])
    pc = Piece()
    def part_of(i, j):
        y = (G[i][j][1] + G[i + 1][j][1]) / 2; a = gap + (2 * math.pi - 2 * gap) * (j + 0.5) / 26
        return 2 if hip - 170 < y < hip - 50 and (0.7 < a < 1.3 or 2 * math.pi - 1.3 < a < 2 * math.pi - 0.7) else 0
    pc.grid(G, part_of)
    return make_piece(f"{B.gender}_coat", pc, hi, outward=lambda c: np.array([0, c[1], mid_at(hi, c[1], 260)[1]]))

def build_extras(B, low):
    print("== hair and clothes", B.gender)
    hi = hi_body(B)
    lo = hi_body(B, low)
    hi["cast"] = lo   # (fitted round the body as it's drawn, low poly: the high one's surface is up to a few mm inside it)
    build_hair(B, hi)
    build_collar(B, hi)
    build_footwear(B, hi)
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
