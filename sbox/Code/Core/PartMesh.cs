// Gunsmith3D - a part's solid as triangles (from app/render.cpp's partBase/partCutters/partFinish/buildPartMesh and
// renderList, and app/gfx.cpp's extrude/latheMesh/carveTris/depthMesh/freeMesh/smoothNormals/featureEdges), without
// graphics: the host (s&box) copies the numbers into its own mesh.
//
// The frame of a MeshData (as raylib's Mesh in the C++): world units, U = 0.1 per millimetre; x forward (the design's x),
// y UP (the design's y is down, so y is negated), z the design's z (+ toward the near side / the gun's right in the side
// view); centred on the part's outline middle (centroidOf) in x/y and on the part's own depth (BodyDef::z) in z.
// Triangles are plain vertex lists (three vertices each, no index buffer), wound counter-clockwise seen from outside
// (raylib's front faces), with outward normals. renderList's transforms take this frame to the gun's drawing frame
// (the same axes and units, the design's origin at 0).
//
// Floats: the C++ builds raylib meshes and matrices in float, and mixes in raylib's PI, a FLOAT
// (3.14159265358979323846f), and DEG2RAD = PI / 180.0f. Both are redefined here (they hide G.PI inside this class) so the
// numbers come out as the C++'s.
namespace PolyGun;

public static partial class partmesh {

	public const float U = 0.1f;                              // world units per millimetre (app.hpp)
	public const float PI = 3.14159265358979323846f;          // raylib's PI (a float)
	public const float DEG2RAD = PI / 180.0f;

	// ---------------------------------------------------------------- the mesh and raylib's small maths
	// Triangles as plain vertex lists, like raylib's Mesh arrays: v = xyz per vertex, n = its normal, uv = its picture
	// coordinates. vertexCount = v.Count / 3, three vertices a triangle.
	public sealed class MeshData {
		public List<float> v = new(), n = new(), uv = new();
		public int vertexCount => v.Count / 3;
		public int triangleCount => v.Count / 9;
		public MeshData Clone() => new MeshData { v = new List<float>(v), n = new List<float>(n), uv = new List<float>(uv) };
	}
	// Triangles (world units, mesh frame) and their normals: the cut solid (carveTris)
	public sealed class CarvedTris { public List<float> v = new(), n = new(); }

	// raylib's Vector3 (floats) and the raymath functions used here, line for line
	public struct Vector3 {
		public float x, y, z;
		public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	}
	public static Vector3 Vector3Add(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
	public static Vector3 Vector3Subtract(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
	public static Vector3 Vector3Scale(Vector3 v, float s) => new Vector3(v.x * s, v.y * s, v.z * s);
	public static Vector3 Vector3Negate(Vector3 v) => new Vector3(-v.x, -v.y, -v.z);
	public static Vector3 Vector3CrossProduct(Vector3 v1, Vector3 v2) => new Vector3(v1.y * v2.z - v1.z * v2.y, v1.z * v2.x - v1.x * v2.z, v1.x * v2.y - v1.y * v2.x);
	public static float Vector3DotProduct(Vector3 v1, Vector3 v2) => v1.x * v2.x + v1.y * v2.y + v1.z * v2.z;
	public static float Vector3LengthSqr(Vector3 v) => v.x * v.x + v.y * v.y + v.z * v.z;
	public static Vector3 Vector3Normalize(Vector3 v) {
		Vector3 result = v;
		float length = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
		if (length != 0.0f) {
			float ilength = 1.0f / length;
			result.x *= ilength; result.y *= ilength; result.z *= ilength;
		}
		return result;
	}
	public static Vector3 Vector3Transform(Vector3 v, Matrix mat) {
		float x = v.x, y = v.y, z = v.z;
		return new Vector3(mat.m0 * x + mat.m4 * y + mat.m8 * z + mat.m12,
		                   mat.m1 * x + mat.m5 * y + mat.m9 * z + mat.m13,
		                   mat.m2 * x + mat.m6 * y + mat.m10 * z + mat.m14);
	}

	// raylib's Matrix: floats named m0..m15 as raylib names them. A point goes to (m0 x + m4 y + m8 z + m12,
	// m1 x + m5 y + m9 z + m13, m2 x + m6 y + m10 z + m14) (Vector3Transform); MatrixMultiply(a, b) applies a, then b.
	// toArray() gives double[16] with [k] = m<k> (OpenGL's column-major order: the translation at 12, 13, 14).
	public struct Matrix {
		public float m0, m4, m8, m12, m1, m5, m9, m13, m2, m6, m10, m14, m3, m7, m11, m15;
		public double[] toArray() => new double[] { m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15 };
	}
	public static Matrix MatrixIdentity() => new Matrix { m0 = 1, m5 = 1, m10 = 1, m15 = 1 };
	public static Matrix MatrixMultiply(Matrix left, Matrix right) {
		Matrix result = new Matrix();
		result.m0 = left.m0 * right.m0 + left.m1 * right.m4 + left.m2 * right.m8 + left.m3 * right.m12;
		result.m1 = left.m0 * right.m1 + left.m1 * right.m5 + left.m2 * right.m9 + left.m3 * right.m13;
		result.m2 = left.m0 * right.m2 + left.m1 * right.m6 + left.m2 * right.m10 + left.m3 * right.m14;
		result.m3 = left.m0 * right.m3 + left.m1 * right.m7 + left.m2 * right.m11 + left.m3 * right.m15;
		result.m4 = left.m4 * right.m0 + left.m5 * right.m4 + left.m6 * right.m8 + left.m7 * right.m12;
		result.m5 = left.m4 * right.m1 + left.m5 * right.m5 + left.m6 * right.m9 + left.m7 * right.m13;
		result.m6 = left.m4 * right.m2 + left.m5 * right.m6 + left.m6 * right.m10 + left.m7 * right.m14;
		result.m7 = left.m4 * right.m3 + left.m5 * right.m7 + left.m6 * right.m11 + left.m7 * right.m15;
		result.m8 = left.m8 * right.m0 + left.m9 * right.m4 + left.m10 * right.m8 + left.m11 * right.m12;
		result.m9 = left.m8 * right.m1 + left.m9 * right.m5 + left.m10 * right.m9 + left.m11 * right.m13;
		result.m10 = left.m8 * right.m2 + left.m9 * right.m6 + left.m10 * right.m10 + left.m11 * right.m14;
		result.m11 = left.m8 * right.m3 + left.m9 * right.m7 + left.m10 * right.m11 + left.m11 * right.m15;
		result.m12 = left.m12 * right.m0 + left.m13 * right.m4 + left.m14 * right.m8 + left.m15 * right.m12;
		result.m13 = left.m12 * right.m1 + left.m13 * right.m5 + left.m14 * right.m9 + left.m15 * right.m13;
		result.m14 = left.m12 * right.m2 + left.m13 * right.m6 + left.m14 * right.m10 + left.m15 * right.m14;
		result.m15 = left.m12 * right.m3 + left.m13 * right.m7 + left.m14 * right.m11 + left.m15 * right.m15;
		return result;
	}
	public static Matrix MatrixTranslate(float x, float y, float z) {
		return new Matrix { m0 = 1, m4 = 0, m8 = 0, m12 = x, m1 = 0, m5 = 1, m9 = 0, m13 = y, m2 = 0, m6 = 0, m10 = 1, m14 = z, m3 = 0, m7 = 0, m11 = 0, m15 = 1 };
	}
	public static Matrix MatrixRotate(Vector3 axis, float angle) {   // angle in radians
		Matrix result = new Matrix();
		float x = axis.x, y = axis.y, z = axis.z;
		float lengthSquared = x * x + y * y + z * z;
		if ((lengthSquared != 1.0f) && (lengthSquared != 0.0f)) {
			float ilength = 1.0f / MathF.Sqrt(lengthSquared);
			x *= ilength; y *= ilength; z *= ilength;
		}
		float sinres = MathF.Sin(angle);
		float cosres = MathF.Cos(angle);
		float t = 1.0f - cosres;
		result.m0 = x * x * t + cosres;
		result.m1 = y * x * t + z * sinres;
		result.m2 = z * x * t - y * sinres;
		result.m3 = 0.0f;
		result.m4 = x * y * t - z * sinres;
		result.m5 = y * y * t + cosres;
		result.m6 = z * y * t + x * sinres;
		result.m7 = 0.0f;
		result.m8 = x * z * t + y * sinres;
		result.m9 = y * z * t - x * sinres;
		result.m10 = z * z * t + cosres;
		result.m11 = 0.0f;
		result.m12 = 0.0f; result.m13 = 0.0f; result.m14 = 0.0f; result.m15 = 1.0f;
		return result;
	}
	public static Matrix MatrixRotateX(float angle) {
		Matrix result = MatrixIdentity();
		float cosres = MathF.Cos(angle);
		float sinres = MathF.Sin(angle);
		result.m5 = cosres; result.m6 = sinres; result.m9 = -sinres; result.m10 = cosres;
		return result;
	}
	public static Matrix MatrixRotateZ(float angle) {
		Matrix result = MatrixIdentity();
		float cosres = MathF.Cos(angle);
		float sinres = MathF.Sin(angle);
		result.m0 = cosres; result.m1 = sinres; result.m4 = -sinres; result.m5 = cosres;
		return result;
	}

	// ---------------------------------------------------------------- app.cpp's helpers (the design passed in)
	public static Vector3 W3(V2 mm, float z) { return new Vector3((float)mm.x * U, -(float)mm.y * U, z); }
	public static float bodyDepth(BodyDef b) { return (float)max(1.0, b.thick) * U; }
	// a hair's nudge in depth so two parts with faces in the same plane don't flicker through each other. Kept tiny and
	// bounded, and none for round parts, whose curved sides never share a plane with anything
	public static float bodyBias(Design design, int i) {
		if (i < 0 || i >= design.bodies.Count || design.bodies[i].round) return 0.0f;
		return (float)(i % 4) * 0.004f;
	}
	public static float bodyZ(Design design, int i) { return (float)design.bodies[i].z * U + bodyBias(design, i); }   // centre in depth

	// ---------------------------------------------------------------- what to draw: design parts (Build) or live bodies (Test)
	// Each part to draw: the design part it is (tmpl), where (M: the mesh frame to the gun's drawing frame; M.toArray()
	// for double[16]), the bolt's roll it shows, and its live body (null in the designer).
	public sealed class RB {
		public int tmpl;
		public Matrix mat;
		public float roll;
		public sim.Body sb;
		public double[] M => mat.toArray();   // raylib's layout: [k] = m<k>
	}

	// (0.10.17) a part swung out across the gun: turned about its hinge (a line in the side view at a depth), so its
	// side away from the hinge comes toward you for a + swing
	public static Matrix swingMatrix(BodyDef d, double th) {
		var sg = d.swing;
		double ux = Math.Cos(sg.dir * PI / 180), uy = Math.Sin(sg.dir * PI / 180);
		Vector3 p = W3(sg.at, (float)(sg.z * U));
		Vector3 u = new Vector3((float)ux, (float)-uy, 0), n = new Vector3((float)-uy, (float)-ux, 0);   // the hinge's way and its normal, in drawing units (y up)
		Matrix R = MatrixRotate(u, (float)th);
		Vector3 t = Vector3Transform(n, R);
		if (t.z < 0) R = MatrixRotate(u, (float)-th);   // (the way that brings the normal's side toward you)
		return MatrixMultiply(MatrixMultiply(MatrixTranslate(-p.x, -p.y, -p.z), R), MatrixTranslate(p.x, p.y, p.z));
	}
	public static Matrix poseMatrix(Design design, int tmpl, double xmm, double ymm, double a, double roll) {
		return MatrixMultiply(MatrixMultiply(MatrixRotateX(-(float)roll), MatrixRotateZ(-(float)a)),
		                      MatrixTranslate((float)xmm * U, -(float)ymm * U, bodyZ(design, tmpl)));
	}
	// A revolving cylinder (BreechDef::cylinder): the breech's chamber part turns about its long middle line; the chamber
	// in line with the bore is at `face`, the others round the axis at the same distance (design mm)
	public struct CylGeo {
		public bool ok = false; public int part = -1, n = 6; public V2 foot, u, face; public double r = 0, len = 0;
		public CylGeo() { }
	}
	public static CylGeo cylGeo(Design design) {
		CylGeo g = new CylGeo();
		BreechDef br = design.breech;
		if (!br.on || !br.cylinder.on || !br.hasFace) return g;
		g.part = design.bodyIndex(br.chamber);
		if (g.part < 0) return g;
		BodyDef d = design.bodies[g.part];   // (C++ copies it; only read here)
		carve.RoundAxis ax = carve.roundAxis(d);
		g.u = ax.dir;
		double t = (br.face.x - ax.o.x) * g.u.x + (br.face.y - ax.o.y) * g.u.y;
		g.foot = new V2(ax.o.x + g.u.x * t, ax.o.y + g.u.y * t);
		g.r = hypot(br.face.x - g.foot.x, br.face.y - g.foot.y);
		double lo = 1e9, hi = -1e9;
		foreach (var p in d.pts) { double s = (p.x - g.foot.x) * g.u.x + (p.y - g.foot.y) * g.u.y; lo = min(lo, s); hi = max(hi, s); }
		g.len = max(1.0, hi - max(0.0, lo));
		g.face = br.face;
		g.n = clamp(br.cylinder.chambers, 2, 12);
		g.ok = g.r > 1;
		return g;
	}
	// how far round it's turned, in chambers, eased so it turns rather than jumps (the bench's own clock). frameTime is
	// raylib's GetFrameTime() (s). (The C++ eases on every call, and renderList is called several times a frame.)
	public static double cylShown(sim.Sim S, int n, float frameTime) {
		if (S == null || !sim.hasCylinder(S)) { L.gCylShown = 0; return 0; }
		double tgt = S.cylAt + S.cylFrac;
		double d = Math.IEEERemainder(tgt - L.gCylShown, (double)n);
		L.gCylShown += d * min(1.0, (double)frameTime * 20);
		if (Math.Abs(d) < 1e-3) L.gCylShown = tgt;
		return L.gCylShown;
	}
	public static double cylShownNow() => L.gCylShown;   // (the C++ reads gCylShown directly where it draws the rounds)

	// A magazine swung out to the side (BodyDef::sideways): its drawn shape turned a quarter round the top round's line
	// (along the bore), so it sticks out across the gun; identity for any other part
	public static Matrix sideSwing(Design design, int t) {
		BodyDef d = design.bodies[t];
		if (!d.magazine || d.sideways == 0) return MatrixIdentity();
		V2 mid = default, f = default;
		if (!magMouth(design, d, ref mid, ref f)) return MatrixIdentity();
		BreechDef br = design.breech;
		double gx = br.hasMuzzle && br.hasFace ? br.muzzle.x - br.face.x : 1, gy = br.hasMuzzle && br.hasFace ? br.muzzle.y - br.face.y : 0, gl = hypot(gx, gy);
		if (gl > 1e-9) f = new V2(gx / gl, gy / gl);
		Vector3 ax = Vector3Normalize(new Vector3((float)f.x, -(float)f.y, 0)), P = W3(mid, bodyZ(design, t));
		V2 c = centroidOf(d);
		Vector3 v = new Vector3((float)(c.x - mid.x) * U, -(float)(c.y - mid.y) * U, 0);
		float zc = ax.x * v.y - ax.y * v.x;   // (a x v).z: which way a quarter turn sends it
		float ang = (zc * d.sideways > 0 ? 1.0f : -1.0f) * (float)(PI / 2);
		return MatrixMultiply(MatrixMultiply(MatrixTranslate(-P.x, -P.y, -P.z), MatrixRotate(ax, ang)), MatrixTranslate(P.x, P.y, P.z));
	}
	public static bool swungMagazine(Design design, int t) { return t >= 0 && t < design.bodies.Count && design.bodies[t].magazine && design.bodies[t].sideways != 0; }
	public static Matrix swungMatrix(Design design, int t) {   // where a swung-out magazine sits on the gun as drawn in the designer
		V2 c = centroidOf(design.bodies[t]);
		return MatrixMultiply(poseMatrix(design, t, c.x, c.y, 0, 0), sideSwing(design, t));
	}
	// an energy weapon's battery: out of its socket while it's changed (looks only)
	// the battery during a swap: it and every part welded to it (unless it's welded into the gun's own frame) slide out
	public static bool batteryPiece(Design D, int t, int bi) {
		if (t == bi) return true;
		BodyDef b = D.bodies[bi];
		if (empty(b.weld) || D.bodies[t].weld != b.weld) return false;
		int ci = D.bodyIndex(D.breech.chamber);
		return !(ci >= 0 && D.bodies[ci].weld == b.weld);   // (welded to the frame: only the battery itself moves)
	}
	// batteryU: how far the battery is out of its socket, 0..1 (the app's energy::batteryOut: the swap's clock)
	public static void batteryOffset(Design D, int t, ref Matrix M, float batteryU) {
		if (!D.energy.on || empty(D.energy.battery)) return;
		int bi = D.bodyIndex(D.energy.battery);
		if (bi < 0 || !batteryPiece(D, t, bi)) return;
		float deg = (float)D.energy.socketDeg, u = batteryU;
		if (u <= 0) return;
		double dx = MathF.Cos(deg * DEG2RAD), dy = -MathF.Sin(deg * DEG2RAD), lo = 1e9, hi = -1e9;
		for (int i = 0; i < D.bodies.Count; i++)
			if (batteryPiece(D, i, bi)) foreach (var q in D.bodies[i].pts) { double s = q.x * dx + q.y * dy; lo = min(lo, s); hi = max(hi, s); }
		double dist = (hi - lo + 25) * u;
		M = MatrixMultiply(M, MatrixTranslate((float)(dx * dist) * U, -(float)(dy * dist) * U, 0));
	}
	// Each part to draw and where. No sim (S null): every design part where it's drawn (hideHidden: the designer's
	// Workshop screen, which leaves out parts on hidden editor layers). With a sim: each live body's part at its pose
	// (a swung-out magazine, a side magazine or a part slid across the gun, a swung-out piece, the revolving cylinder's
	// turn, a piece of a rotating bolt). frameTime eases the cylinder's turn (cylShown); batteryU is the energy weapon's
	// battery swap (0 = in its socket). magSwapped (optional): parts an extended magazine stands in for (the C++ leaves
	// them to drawAttachments).
	public static List<RB> renderList(Design design, sim.Sim S, float frameTime = 0, bool hideHidden = false, float batteryU = 0, Func<int, bool> magSwapped = null) {
		var @out = new List<RB>();
		if (S == null) {
			for (int i = 0; i < design.bodies.Count; i++) {
				if (hideHidden && !partShown(design, design.bodies[i])) continue;   // (a hidden editor layer)
				V2 c = centroidOf(design.bodies[i]);
				Matrix M = poseMatrix(design, i, c.x, c.y, 0, 0);
				batteryOffset(design, i, ref M, batteryU);
				@out.Add(new RB { tmpl = i, mat = M, roll = 0, sb = null });
			}
			return @out;
		}
		CylGeo cg = cylGeo(design);
		double shown = cg.ok ? cylShown(S, cg.n, frameTime) : 0;
		foreach (var b in S.bodies) {
			if (b.gone) continue;   // tidied away, or a round that went into the chamber
			int t = design.bodyIndex(empty(b.tmpl) ? b.id : b.tmpl);
			if (t < 0) continue;
			if (magSwapped != null && magSwapped(t)) continue;   // (an extended magazine in its place: drawAttachments draws it)
			Matrix M = poseMatrix(design, t, b.x * 1000, b.y * 1000, b.a, b.roll);
			if (swungMagazine(design, t)) {   // swung out to the side: its drawn shape, turned out, moved as the physics' mouth moves
				float dx = (float)((b.x - b.x0) * 1000) * U, dy = -(float)((b.y - b.y0) * 1000) * U, dz = (float)(b.z * 1000 - (b.d != null ? b.d.z : 0)) * U;
				M = MatrixMultiply(swungMatrix(design, t), MatrixTranslate(dx, dy, dz));
			} else if (b.isMag) {   // a side magazine sliding in or out across the gun
				float dz = (float)(b.z * 1000 - design.bodies[t].z) * U;
				if (MathF.Abs(dz) > 1e-5f) M = MatrixMultiply(M, MatrixTranslate(0, 0, dz));
			} else if (b.root != null ? b.root.zFree : b.zFree) {   // a part slid across the gun
				float dz = (float)((b.z - b.zBuilt) * 1000) * U;
				if (MathF.Abs(dz) > 1e-5f) M = MatrixMultiply(M, MatrixTranslate(0, 0, dz));
			}
			{ sim.Body sr = b.root ?? b; if (sr.swDef != null && Math.Abs(sr.sw) > 1e-6) M = MatrixMultiply(M, swingMatrix(sr.swDef, sr.sw)); }   // (0.10.17) swung out
			if (cg.ok && t == cg.part) {   // a revolving cylinder, turned about its axis
				V2 c = centroidOf(design.bodies[t]);
				Vector3 pl = new Vector3((float)((cg.foot.x - c.x) * U), -(float)((cg.foot.y - c.y) * U), 0), ax = new Vector3((float)cg.u.x, -(float)cg.u.y, 0);
				Matrix R = MatrixMultiply(MatrixMultiply(MatrixTranslate(-pl.x, -pl.y, -pl.z), MatrixRotate(Vector3Normalize(ax), -(float)(shown * 2 * PI / cg.n))), MatrixTranslate(pl.x, pl.y, pl.z));
				M = MatrixMultiply(R, M);
			}
			if (b.rollParent != null) {  // a piece of a rotating bolt turns about the bolt's axis, not its own centre
				float ay = (float)(b.axisDy * 1000) * U, az = -(float)(b.axisDz * 1000) * U;
				Matrix R = MatrixMultiply(MatrixMultiply(MatrixTranslate(0, -ay, -az), MatrixRotateX(-(float)b.rollParent.roll)), MatrixTranslate(0, ay, az));
				M = MatrixMultiply(R, M);
			}
			batteryOffset(design, t, ref M, batteryU);
			@out.Add(new RB { tmpl = t, mat = M, roll = (float)(b.rollParent != null ? b.rollParent.roll : b.roll), sb = b });
		}
		return @out;
	}

	// ---------------------------------------------------------------- a part's solid
	// A part's solid, centred on its outline's middle with y up (world units): its outline extruded (or turned, or shaped in
	// depth), its cuts made, its picture laid on, and leaned if tilted. Shared by the gun and attachments.
	// (in three steps, so the slow middle one, cutting the solid, can run on a worker thread while a part is edited)
	public static MeshData partBase(BodyDef d, V2 c) {   // the uncut solid (may bring a round part's thickness up to date)
		var local = new List<V2>();
		foreach (var p in outlineOf(d)) local.Add(new V2(p.x - c.x, p.y - c.y));
		if (d.round && !meshShaped(d)) {  // turned on a lathe about its long middle line
			carve.syncRound(d);
			carve.RoundAxis ax = carve.roundAxis(d);
			var sm = new List<bool>();
			List<V2> S = carve.roundShape(d, 48, sm);
			return latheMesh(carve.roundProfile(d, ax), new V2(ax.o.x - c.x, ax.o.y - c.y), ax.dir, S, sm);
		}
		if (meshShaped(d)) return freeMesh(d, c);     // a free 3D mesh
		if (depthShaped(d)) return depthMesh(d, c);   // shaped in depth: corners on both faces
		return extrude(local, bodyDepth(d), (float)(d.smooth * max(1.0, d.thick) / 2));
	}
	// its cuts as solids, in the mesh's frame (design: the gun it's on, for a revolving cylinder's chambers; the C++ read
	// A.design)
	public static List<List<csg.Poly>> partCutters(BodyDef d, V2 c, Design design) {
		List<CarveDef> cuts = copyList(d.carves);
		V2 rear = default, muz = default;
		if (barrelEnds(d, ref rear, ref muz)) {  // a barrel: its chamber, its bore, and the rifling's grooves (for the eye: the
			// chamber's walls are the cartridge physics' business, not the solid's)
			Cartridge ct = d.barrel.cart;
			double L = hypot(muz.x - rear.x, muz.y - rear.y);
			// (0.10.14) never wider than the barrel itself: a 12 gauge chamber cut in a 9 mm barrel took the whole part away.
			// (The panel refits the outline when the cartridge changes; this keeps older blueprints showing.)
			double most = 1e9, mostBore = 1e9;
			if (d.round) {
				carve.RoundAxis rx = carve.roundAxis(d);
				double rmin = rx.R;
				foreach (var p in outlineOf(d)) { double v = Math.Abs(rx.dir.x * (p.y - rx.o.y) - rx.dir.y * (p.x - rx.o.x)); if (v > 0.5) rmin = min(rmin, v); }
				most = max(0.5, 2 * rx.R - 1.0); mostBore = max(0.5, 2 * rmin - 1.0);
			}
			V2 u = new V2((muz.x - rear.x) / L, (muz.y - rear.y) / L);
			if (d.barrel.muzzle()) {   // (0.10.2) loaded from the muzzle: one bore, closed by the breech plug, no chamber
				V2 face = default, m2 = default;
				muzzle.boreEnds(d, ref face, ref m2);
				CarveDef bo = new CarveDef(); bo.shape = "circle"; bo.at = muz; bo.atZ = 0; bo.dx = -u.x; bo.dy = -u.y; bo.dz = 0;
				bo.w = bo.h = min(mostBore, d.barrel.bore); bo.depth = max(1.0, hypot(muz.x - face.x, muz.y - face.y));
				cuts.Add(bo);
				goto cylinder;
			}
			CarveDef ch = new CarveDef(); ch.shape = "circle"; ch.at = rear; ch.atZ = 0; ch.dx = u.x; ch.dy = u.y; ch.dz = 0;
			ch.w = ch.h = min(most, max(ct.baseDia, ct.shoulderDia) + 0.4); ch.depth = ct.caseLen;
			cuts.Add(ch);
			{
				CarveDef bo = ch; bo.at = muz; bo.dx = -u.x; bo.dy = -u.y; bo.w = bo.h = min(mostBore, ct.bulletDia); bo.depth = max(1.0, L - ct.caseLen + 0.5);
				cuts.Add(bo);
			}
			// (the rifling is drawn as a spiral along the bore: see drawRifling)
		}
		cylinder:
		{   // a revolving cylinder: its chambers bored right through it, round the axis
			BreechDef br = design.breech;
			CylGeo g = cylGeo(design);
			if (g.ok && d.id == br.chamber) {
				Cartridge ct = br.cart;
				V2 n0 = new V2(g.face.x - g.foot.x, g.face.y - g.foot.y);
				for (int k = 0; k < g.n; k++) {
					double th = k * 2 * 3.14159265358979 / g.n;
					CarveDef ch = new CarveDef(); ch.shape = "circle";
					ch.at = new V2(g.foot.x + n0.x * Math.Cos(th) - g.u.x * 0.5, g.foot.y + n0.y * Math.Cos(th) - g.u.y * 0.5);
					ch.atZ = g.r * Math.Sin(th);
					ch.dx = g.u.x; ch.dy = g.u.y; ch.dz = 0;
					ch.w = ch.h = max(ct.baseDia, ct.shoulderDia) + 0.4; ch.depth = g.len + 1;
					cuts.Add(ch);
				}
			}
		}
		var cut = new List<List<csg.Poly>>();
		if (carve.hollowOn(d)) {   // a hollow part: its inside, a prism per convex piece through the depth between its walls
			carve.hollowDepth(d, out double z0, out double z1);
			foreach (var pc in carve.hollowPieces(d)) {
				int n = pc.Count;
				var lo = new List<csg.P3>(); var hi = new List<csg.P3>();
				foreach (var p in pc) { lo.Add(new csg.P3(p.x - c.x, -(p.y - c.y), z0 - d.z)); hi.Add(new csg.P3(p.x - c.x, -(p.y - c.y), z1 - d.z)); }
				csg.P3 mid = new csg.P3(0, 0, 0);
				foreach (var v in lo) { mid.x += v.x / n; mid.y += v.y / n; }
				mid.z = (z0 + z1) / 2 - d.z;
				var ps = new List<csg.Poly>();
				void face(List<csg.P3> vs) {   // wound so its normal points away from the prism's middle (vs is the caller's copy)
					csg.P3 nn = new csg.P3(0, 0, 0), cen = new csg.P3(0, 0, 0);
					for (int i = 0; i < vs.Count; i++) {
						csg.P3 a = vs[i], bq = vs[(i + 1) % vs.Count];
						nn.x += (a.y - bq.y) * (a.z + bq.z); nn.y += (a.z - bq.z) * (a.x + bq.x); nn.z += (a.x - bq.x) * (a.y + bq.y);
						cen.x += a.x / vs.Count; cen.y += a.y / vs.Count; cen.z += a.z / vs.Count;
					}
					if (nn.x * (cen.x - mid.x) + nn.y * (cen.y - mid.y) + nn.z * (cen.z - mid.z) < 0) { vs.Reverse(); nn = new csg.P3(-nn.x, -nn.y, -nn.z); }
					double l = Math.Sqrt(nn.x * nn.x + nn.y * nn.y + nn.z * nn.z);
					if (l < 1e-12) return;
					var vv = new List<csg.Vert>();
					foreach (var v in vs) vv.Add(new csg.Vert(v, new csg.P3(nn.x / l, nn.y / l, nn.z / l)));
					ps.Add(csg.makePoly(vv));
				}
				face(new List<csg.P3>(lo)); face(new List<csg.P3>(hi));   // (by value in C++: lo and hi stay as they are)
				for (int i = 0; i < n; i++) face(new List<csg.P3> { lo[i], lo[(i + 1) % n], hi[(i + 1) % n], hi[i] });
				cut.Add(ps);
			}
		}
		foreach (var cv in cuts) {
			var ps = new List<csg.Poly>();
			foreach (var q in carve.cutPolys(cv, d)) {
				var vs = new List<csg.Vert>();
				for (int k = q.v.Count - 1; k >= 0; k--) {  // mirroring y turns the winding round
					csg.Vert it = q.v[k];
					vs.Add(new csg.Vert(new csg.P3(it.p.x - c.x, -(it.p.y - c.y), it.p.z - d.z), new csg.P3(it.n.x, -it.n.y, it.n.z)));
				}
				ps.Add(csg.makePoly(vs));
			}
			cut.Add(ps);
		}
		return cut;
	}
	public static void partFinish(MeshData mesh, BodyDef d) {   // smooth shading, its picture laid on, and leaned if tilted
		if (d.shade > 0) smoothNormals(mesh, d.shade);
		int vc = mesh.vertexCount;
		if (!empty(d.texture) || d.wear > 0) {  // lay the picture on every face from the side it faces (box mapping), in mm
			MeshData m = mesh;
			if (m.uv.Count != vc * 2) resize(m.uv, vc * 2, 0f);
			double sc = (empty(d.texture) ? 60.0 : max(1.0, d.texScale)) * U;   // (rust and grime alone: a 60 mm tile)
			double ta = d.texAngle * 3.14159265358979 / 180, tc = Math.Cos(ta), ts = Math.Sin(ta);   // (0.10.15: the picture turned)
			for (int v = 0; v < vc; v++) {
				float x = m.v[v * 3], y = m.v[v * 3 + 1], z = m.v[v * 3 + 2];
				float nx = MathF.Abs(m.n[v * 3]), ny = MathF.Abs(m.n[v * 3 + 1]), nz = MathF.Abs(m.n[v * 3 + 2]);
				float a, c;
				if (nz >= nx && nz >= ny) { a = x; c = -y; } else if (ny >= nx) { a = x; c = z; } else { a = z; c = -y; }
				double ra = a * tc - c * ts, rc = a * ts + c * tc;
				m.uv[v * 2] = (float)(ra / sc); m.uv[v * 2 + 1] = (float)(rc / sc);
			}
		}
		if (carve.tilted(d)) {  // leaned out of the side view: turn the solid about its middle (mesh axes have y up)
			double[][] R = carve.mat3(); carve.tiltMatrix(d, R);
			double[] f = { 1, -1, 1 };
			MeshData m = mesh;
			var p = new double[3]; var q = new double[3];
			for (int v = 0; v < vc; v++)
				foreach (var arr in new[] { m.v, m.n }) {
					if (arr.Count < vc * 3) continue;
					p[0] = arr[v * 3]; p[1] = arr[v * 3 + 1]; p[2] = arr[v * 3 + 2];
					for (int r = 0; r < 3; r++) { q[r] = 0; for (int c = 0; c < 3; c++) q[r] += f[r] * R[r][c] * f[c] * p[c]; }
					for (int r = 0; r < 3; r++) arr[v * 3 + r] = (float)q[r];
				}
		}
	}
	// A part's whole solid: base, cut, finish in line (the C++ also kept a disk cache and cut on worker threads while a
	// part was being edited; `rough` skipped the cuts). design: the gun it's on (a revolving cylinder's chambers).
	public static MeshData buildPartMesh(BodyDef dIn, Design design) {
		BodyDef d = dIn.Clone();   // (a round part's shape is brought up to date on the copy)
		V2 c = centroidOf(d);
		MeshData mesh = partBase(d, c);
		var cut = partCutters(d, c, design);
		if (cut.Count > 0) mesh = uploadTris(carveTris(mesh.v, mesh.n, cut));
		partFinish(mesh, d);
		return mesh;
	}

	// ---------------------------------------------------------------- gfx.cpp: extruding outlines into meshes
	// Extrude a polygon given in local mm (y down) into a flat-shaded prism centred on z=0.
	// `round` (mm) rounds the edges where the sides meet the front and back faces: a quarter circle in a few steps.
	public static MeshData extrude(List<V2> localMM, float depth, float roundMM = 0) {
		var q = new List<V2>();
		foreach (var p in localMM) q.Add(new V2(p.x * U, -p.y * U));
		if (sim.polyArea(q) < 0) q.Reverse();
		var tri = L.triangulate(q);
		int n = q.Count;
		float h = depth / 2;
		// outward normal of each edge
		var en = new V2[n];
		double perim = 0;
		for (int i = 0; i < n; i++) {
			V2 a = q[i], b = q[(i + 1) % n];
			double dx = b.x - a.x, dy = b.y - a.y, l = Math.Sqrt(dx * dx + dy * dy);
			en[i] = l > 0 ? new V2(dy / l, -dx / l) : new V2(0, 0);
			perim += l;
		}
		// how far the faces can be pulled in before the shape folds over: about half the part's narrowest width
		double r = max(0.0, (double)roundMM * U);
		if (r > 0) r = min(r, h * 0.95, 0.4 * 2 * Math.Abs(sim.polyArea(q)) / max(perim, 1e-9));
		int steps = r > 1e-4 ? 5 : 0;
		// inward offset direction at each corner (mitred, limited at sharp points)
		var mit = new V2[n];
		for (int i = 0; i < n; i++) {
			V2 a = en[(i + n - 1) % n], b = en[i];
			double d = 1 + a.x * b.x + a.y * b.y;
			V2 m0 = d > 1e-6 ? new V2((a.x + b.x) / d, (a.y + b.y) / d) : b;
			double l = Math.Sqrt(m0.x * m0.x + m0.y * m0.y);
			if (l > 2.5) m0 = new V2(m0.x / l * 2.5, m0.y / l * 2.5);
			mit[i] = m0;
		}
		var m = new MeshData();
		void put(float x, float y, float z, float nx, float ny, float nz) {
			m.v.Add(x); m.v.Add(y); m.v.Add(z);
			m.n.Add(nx); m.n.Add(ny); m.n.Add(nz);
			m.uv.Add(0); m.uv.Add(0);
		}
		// the outline pulled in by d: where tight corners would fold over, the points meet instead (as a true offset does)
		List<V2> insetRing(double d) {
			var o = new List<V2>(n);
			for (int i = 0; i < n; i++) o.Add(new V2(q[i].x - mit[i].x * d, q[i].y - mit[i].y * d));
			if (d <= 0) return o;
			for (int pass = 0; pass < 8; pass++) {
				bool any = false;
				for (int i = 0; i < n; i++) {
					int j = (i + 1) % n;
					double ox = q[j].x - q[i].x, oy = q[j].y - q[i].y, nx = o[j].x - o[i].x, ny = o[j].y - o[i].y;
					if (ox * nx + oy * ny < 0) {  // this edge turned back on itself: collapse it
						V2 cc = new V2((o[i].x + o[j].x) / 2, (o[i].y + o[j].y) / 2);
						o[i] = o[j] = cc; any = true;
					}
				}
				if (!any) break;
			}
			return o;
		}
		var rings = new List<List<V2>>();
		if (steps == 0) rings.Add(q);
		else for (int st = 0; st <= steps; st++) rings.Add(insetRing(r * (1 - MathF.Cos((PI / 2) * st / steps))));
		V2 inset(int i, double _) { return rings[rings.Count - 1][i]; }
		// front and back faces (pulled in by the rounding; the original triangulation still fits the inset outline)
		for (int t = 0; t < tri.Count; t += 3) {
			for (int s = 0; s < 3; s++) { V2 p = inset(tri[t + s], r); put((float)p.x, (float)p.y, h, 0, 0, 1); }
			for (int s = 2; s >= 0; s--) { V2 p = inset(tri[t + s], r); put((float)p.x, (float)p.y, -h, 0, 0, -1); }
		}
		// side walls: flat across sharp corners, smooth along curves (where the outline turns only a little per point)
		V2 vn(int edge, int vert) {  // normal at outline point `vert` for the wall of `edge`
			int other = vert == edge ? (edge + n - 1) % n : (edge + 1) % n;
			V2 e = en[edge], o = en[other];
			if (e.x * o.x + e.y * o.y < MathF.Cos(25 * DEG2RAD)) return e;
			double sx = e.x + o.x, sy = e.y + o.y, l = Math.Sqrt(sx * sx + sy * sy);
			return l > 0 ? new V2(sx / l, sy / l) : e;
		}
		float hw = (float)(h - r);
		for (int i = 0; i < n; i++) {
			int j = (i + 1) % n;
			V2 a = q[i], b = q[j], na = vn(i, i), nb = vn(i, j);
			put((float)a.x, (float)a.y, -hw, (float)na.x, (float)na.y, 0); put((float)b.x, (float)b.y, -hw, (float)nb.x, (float)nb.y, 0); put((float)b.x, (float)b.y, hw, (float)nb.x, (float)nb.y, 0);
			put((float)a.x, (float)a.y, -hw, (float)na.x, (float)na.y, 0); put((float)b.x, (float)b.y, hw, (float)nb.x, (float)nb.y, 0); put((float)a.x, (float)a.y, hw, (float)na.x, (float)na.y, 0);
		}
		// the rounded bands between the walls and the faces
		for (int side = -1; side <= 1; side += 2) {
			for (int st = 0; st < steps; st++) {
				double t0 = (PI / 2) * st / steps, t1 = (PI / 2) * (st + 1) / steps;
				for (int i = 0; i < n; i++) {
					int j = (i + 1) % n;
					V2 na = vn(i, i), nb = vn(i, j);
					V2 a0 = rings[st][i], b0 = rings[st][j], a1 = rings[st + 1][i], b1 = rings[st + 1][j];
					float z0 = side * (float)(hw + r * Math.Sin(t0)), z1 = side * (float)(hw + r * Math.Sin(t1));
					float c0 = (float)Math.Cos(t0), s0 = side * (float)Math.Sin(t0), c1 = (float)Math.Cos(t1), s1 = side * (float)Math.Sin(t1);
					var A0 = new L.P(a0, z0, (float)na.x * c0, (float)na.y * c0, s0); var B0 = new L.P(b0, z0, (float)nb.x * c0, (float)nb.y * c0, s0);
					var A1 = new L.P(a1, z1, (float)na.x * c1, (float)na.y * c1, s1); var B1 = new L.P(b1, z1, (float)nb.x * c1, (float)nb.y * c1, s1);
					void emit(L.P p) { put((float)p.p.x, (float)p.p.y, p.z, p.nx, p.ny, p.nz); }
					if (side > 0) { emit(A0); emit(B0); emit(B1); emit(A0); emit(B1); emit(A1); }
					else { emit(A0); emit(B1); emit(B0); emit(A0); emit(A1); emit(B1); }
				}
			}
		}
		return m;
	}

	// A part turned on a lathe: `st` is (along the axis, radius) in mm, front to back; the axis runs through `o` (mm, in the
	// mesh's frame but y down, as designs are) along `dir`. `S` is the cross-section for radius 1, as (up, toward the
	// near side), counter-clockwise; `smooth` marks its points on curves (shaded round, the rest flat).
	public static MeshData latheMesh(List<V2> st, V2 o, V2 dir, List<V2> S, List<bool> smooth) {
		var m = new MeshData();
		void put(Vector3 p, Vector3 nrm) { m.v.Add(p.x); m.v.Add(p.y); m.v.Add(p.z); m.n.Add(nrm.x); m.n.Add(nrm.y); m.n.Add(nrm.z); }
		Vector3 D = new Vector3((float)dir.x, (float)-dir.y, 0), UP = new Vector3((float)dir.y, (float)dir.x, 0), Z = new Vector3(0, 0, 1);
		Vector3 at(double u, double r, V2 s) {
			double ax = o.x + dir.x * u, ay = o.y + dir.y * u;
			Vector3 c = new Vector3((float)(ax * U), (float)(-ay * U), 0);
			return Vector3Add(c, Vector3Add(Vector3Scale(UP, (float)(r * s.x * U)), Vector3Scale(Z, (float)(r * s.y * U))));
		}
		void tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc) {
			Vector3 g = Vector3CrossProduct(Vector3Subtract(b, a), Vector3Subtract(c, a));
			if (Vector3LengthSqr(g) < 1e-14f) return;
			if (Vector3DotProduct(g, Vector3Add(Vector3Add(na, nb), nc)) < 0) { (b, c) = (c, b); (nb, nc) = (nc, nb); }
			put(a, na); put(b, nb); put(c, nc);
		}
		int n = S.Count;
		if (n < 3 || st.Count < 2) return new MeshData();
		// outward normal of each side of the cross-section, and at each point (for curves)
		var en = new V2[n]; var vn = new V2[n];
		for (int j = 0; j < n; j++) {
			V2 a = S[j], c = S[(j + 1) % n];
			double ex = c.x - a.x, ey = c.y - a.y, l = hypot(ex, ey);
			en[j] = l > 0 ? new V2(ey / l, -ex / l) : new V2(0, 0);
		}
		for (int j = 0; j < n; j++) {
			V2 a = en[(j + n - 1) % n], c = en[j];
			double x = a.x + c.x, y = a.y + c.y, l = hypot(x, y);
			vn[j] = l > 0 ? new V2(x / l, y / l) : c;
		}
		Vector3 normal(V2 n2, V2 s, double slope) {  // tilted back where the part tapers
			Vector3 v = Vector3Add(Vector3Scale(UP, (float)n2.x), Vector3Scale(Z, (float)n2.y));
			return Vector3Normalize(Vector3Subtract(v, Vector3Scale(D, (float)(slope * (n2.x * s.x + n2.y * s.y)))));
		}
		for (int i = 0; i + 1 < st.Count; i++) {
			double u0 = st[i].x, r0 = st[i].y, u1 = st[i + 1].x, r1 = st[i + 1].y, du = u1 - u0, dr = r1 - r0;
			if (r0 < 1e-6 && r1 < 1e-6) continue;
			if (Math.Abs(du) < 1e-9) {  // a shoulder: a flat ring facing along the axis
				Vector3 f = dr > 0 ? Vector3Negate(D) : D;
				for (int j = 0; j < n; j++) {
					V2 a = S[j], c = S[(j + 1) % n];
					tri(at(u0, r0, a), at(u1, r1, a), at(u1, r1, c), f, f, f);
					tri(at(u0, r0, a), at(u1, r1, c), at(u0, r0, c), f, f, f);
				}
				continue;
			}
			double slope = dr / du;
			for (int j = 0; j < n; j++) {
				int k = (j + 1) % n;
				V2 a = S[j], c = S[k];
				bool sm = smooth[j] && smooth[k];
				Vector3 na = normal(sm ? vn[j] : en[j], a, slope), nc = normal(sm ? vn[k] : en[j], c, slope);
				tri(at(u0, r0, a), at(u1, r1, a), at(u1, r1, c), na, na, nc);
				tri(at(u0, r0, a), at(u1, r1, c), at(u0, r0, c), na, nc, nc);
			}
		}
		for (int end = 0; end < 2; end++) {  // flat ends, fanned from the axis
			V2 e = end == 0 ? st[0] : st[st.Count - 1];
			if (e.y < 1e-6) continue;
			Vector3 cn = end == 0 ? Vector3Negate(D) : D, ctr = at(e.x, 0, new V2(0, 0));
			for (int j = 0; j < n; j++) tri(ctr, at(e.x, e.y, S[j]), at(e.x, e.y, S[(j + 1) % n]), cn, cn, cn);
		}
		resize(m.uv, m.vertexCount * 2, 0f);
		return m;
	}

	// Cut solids out of a part's mesh. `cutters` are closed solids in the mesh's own frame, in millimetres.
	public static CarvedTris carveTris(List<float> bv, List<float> bn, List<List<csg.Poly>> cutters) {
		var solid = new List<csg.Poly>();
		int count = bv.Count / 3;
		for (int t = 0; t < count / 3; t++) {
			var v = new List<csg.Vert>();
			csg.P3 ns = new csg.P3(0, 0, 0);
			for (int k = 0; k < 3; k++) {
				int i = t * 3 + k;
				csg.P3 p = new csg.P3(bv[i * 3] / U, bv[i * 3 + 1] / U, bv[i * 3 + 2] / U);   // (float / float, as the C++)
				csg.P3 nrm = new csg.P3(bn[i * 3], bn[i * 3 + 1], bn[i * 3 + 2]);
				v.Add(new csg.Vert(p, nrm)); ns = ns + nrm;
			}
			csg.Poly q = csg.makePoly(v);
			if (csg.dot(csg.cross(v[1].p - v[0].p, v[2].p - v[0].p), csg.cross(v[1].p - v[0].p, v[2].p - v[0].p)) < 1e-14) continue;  // sliver
			if (csg.dot(q.pn, ns) < 0) { (v[1], v[2]) = (v[2], v[1]); q = csg.makePoly(v); }  // keep every face pointing out
			solid.Add(q);
		}
		foreach (var c in cutters) solid = csg.subtract(solid, c);
		var @out = new CarvedTris();
		void put(csg.Vert v) {
			@out.v.Add((float)(v.p.x * U)); @out.v.Add((float)(v.p.y * U)); @out.v.Add((float)(v.p.z * U));
			csg.P3 nrm = csg.unit(v.n);
			@out.n.Add((float)nrm.x); @out.n.Add((float)nrm.y); @out.n.Add((float)nrm.z);
		}
		foreach (var q in solid)
			for (int i = 1; i + 1 < q.v.Count; i++) { put(q.v[0]); put(q.v[i]); put(q.v[i + 1]); }
		return @out;
	}
	public static MeshData uploadTris(CarvedTris t) {   // (no upload here: the triangles as a mesh, no picture coordinates)
		var m = new MeshData();
		int vc = t.v.Count / 3;
		m.v.AddRange(t.v); m.n.AddRange(t.n);
		resize(m.uv, vc * 2, 0f);
		return m;
	}
	public static MeshData carveMesh(MeshData @base, List<List<csg.Poly>> cutters) {  // base minus the cutters (mm, mesh frame)
		return uploadTris(carveTris(@base.v, @base.n, cutters));
	}

	// A part shaped in depth (BodyDef::depthOff): its solid, flat-shaded, in the mesh frame (centred on c and the part's
	// depth, y up)
	public static MeshData depthMesh(BodyDef d, V2 c) {
		var v = new List<P3d>(); var tri = new List<int>();
		depthTriangles(d, v, tri);
		return L.flatTris(v, tri, d, c);
	}
	public static MeshData freeMesh(BodyDef d, V2 c) {   // a free 3D mesh part's solid (BodyDef::mesh), centred on c, y up
		var tri = new List<int>();
		meshTriangles(d.mesh, tri);
		return L.flatTris(d.mesh.v, tri, d, c);
	}

	// ---------------------------------------------------------------- smooth shading and drawn edges
	// Smooth shading: each corner's normal becomes the average of the faces round it that meet its own face at less than
	// `deg` degrees (sharper corners stay crisp). The mesh is one triangle per three vertices.
	public static void smoothNormals(MeshData m, double deg) {
		if (m.v.Count == 0 || m.n.Count == 0 || m.vertexCount < 3) return;
		int nv = m.vertexCount, nt = nv / 3;
		var V = m.v; var N = m.n;
		var fu = new Vector3[nt];   // each face's unit normal (0 for a sliver)
		var ang = new float[nv];    // each corner's angle: a face counts at a corner by how wide it is there, not its
		                            // area, so long thin slivers (a fan across a curved outline) don't streak the shading
		for (int t = 0; t < nt; t++) {
			int[] P = { t * 9, t * 9 + 3, t * 9 + 6 };
			Vector3 n = L.faceN(V, P[0], P[1], P[2]);
			float l = MathF.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
			fu[t] = l > 1e-10f ? new Vector3(n.x / l, n.y / l, n.z / l) : new Vector3(0, 0, 0);
			if (l > 1e-10f) {   // (follow the way its built normals point)
				int n0 = t * 9;
				if (fu[t].x * N[n0] + fu[t].y * N[n0 + 1] + fu[t].z * N[n0 + 2] < 0) fu[t] = new Vector3(-fu[t].x, -fu[t].y, -fu[t].z);
			}
			for (int k = 0; k < 3; k++) {
				int a = P[k], b = P[(k + 1) % 3], c = P[(k + 2) % 3];
				Vector3 u = new Vector3(V[b] - V[a], V[b + 1] - V[a + 1], V[b + 2] - V[a + 2]), v = new Vector3(V[c] - V[a], V[c + 1] - V[a + 1], V[c + 2] - V[a + 2]);
				float lu = MathF.Sqrt(u.x * u.x + u.y * u.y + u.z * u.z), lv = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
				if (lu < 1e-9f || lv < 1e-9f) continue;
				float cs = (u.x * v.x + u.y * v.y + u.z * v.z) / (lu * lv);
				ang[t * 3 + k] = MathF.Acos(clamp(cs, -1.0f, 1.0f));
			}
		}
		var at = new Dictionary<(long, long, long), List<int>>(nv);   // the vertices at each place
		for (int i = 0; i < nv; i++) {
			var key = L.pkey(V, i * 3);
			if (!at.TryGetValue(key, out var lst)) { lst = new List<int>(); at[key] = lst; }
			lst.Add(i);
		}
		float cdeg = (float)Math.Cos(deg * 3.14159265358979 / 180);
		var @out = new List<float>(N);
		for (int i = 0; i < nv; i++) {
			int t = i / 3;
			if (fu[t].x == 0 && fu[t].y == 0 && fu[t].z == 0) continue;
			int n0 = i * 3;
			if (fu[t].x * N[n0] + fu[t].y * N[n0 + 1] + fu[t].z * N[n0 + 2] < 0.9998f) continue;   // (built smooth already: a turned part, a rounded edge)
			Vector3 s = new Vector3(0, 0, 0);
			int faces = 0;
			foreach (int j in at[L.pkey(V, i * 3)]) {
				int u = j / 3;
				if (fu[u].x * fu[t].x + fu[u].y * fu[t].y + fu[u].z * fu[t].z < cdeg) continue;
				float w = ang[j];
				s.x += fu[u].x * w; s.y += fu[u].y * w; s.z += fu[u].z * w;
				if (u != t) faces++;
			}
			if (faces < 1) continue;   // (nothing to blend with, as where a cut split the faces: keep the normal it was built with)
			float l = MathF.Sqrt(s.x * s.x + s.y * s.y + s.z * s.z);
			if (l > 1e-12f) { @out[i * 3] = s.x / l; @out[i * 3 + 1] = s.y / l; @out[i * 3 + 2] = s.z / l; }
		}
		for (int i = 0; i < nv * 3; i++) N[i] = @out[i];
	}
	// The edges worth drawing on a mesh: where two of its faces meet at more than `deg` degrees (pairs of points).
	// (C#: the C++ walks an unordered_map, so its pairs come in hash order; here in the order the edges were first met.
	// The same pairs either way.)
	public static List<Vector3> featureEdges(MeshData m, double deg) {
		var segs = new List<Vector3>();
		if (m.v.Count == 0 || m.vertexCount < 3) return segs;
		var V = m.v;
		int nt = m.vertexCount / 3;
		var edges = new Dictionary<(long, long, long, long, long, long), L.E>();
		for (int t = 0; t < nt; t++) {
			Vector3 n = L.faceN(V, t * 9, t * 9 + 3, t * 9 + 6);
			float l = MathF.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
			if (l < 1e-12f) continue;
			// (0.9.10, the owner's: circles and lines inside a cut's flat floor) a sliver the cutting left (its height under
			// 1% of its longest side) has a normal that's only noise: it doesn't say where an edge is
			{
				int v = t * 9;
				float e2 = 0;
				for (int k = 0; k < 3; k++) {
					int p = v + k * 3, q = v + ((k + 1) % 3) * 3;
					e2 = max(e2, (V[p] - V[q]) * (V[p] - V[q]) + (V[p + 1] - V[q + 1]) * (V[p + 1] - V[q + 1]) + (V[p + 2] - V[q + 2]) * (V[p + 2] - V[q + 2]));
				}
				if (l < 0.01f * e2) continue;   // (l = twice the area; height = l / longest side)
			}
			n = new Vector3(n.x / l, n.y / l, n.z / l);
			for (int k = 0; k < 3; k++) {
				int ia = t * 3 + k, ib = t * 3 + (k + 1) % 3;
				var a = L.pkey(V, ia * 3); var b = L.pkey(V, ib * 3);
				if (a == b) continue;
				var key = L.less(a, b) ? (a.Item1, a.Item2, a.Item3, b.Item1, b.Item2, b.Item3) : (b.Item1, b.Item2, b.Item3, a.Item1, a.Item2, a.Item3);
				if (!edges.TryGetValue(key, out var e)) { e = new L.E(); edges[key] = e; }
				if (e.n.Count == 0) { e.a = ia; e.b = ib; }
				e.n.Add(n);
			}
		}
		float c = (float)Math.Cos(deg * 3.14159265358979 / 180);
		foreach (var e in edges.Values) {
			// only real corners: two faces meeting at an angle. An edge with one face is where a cut split the surface into
			// pieces whose corners don't line up (not an edge you'd see): drawing those gave hairy lines round every cut
			bool draw = false;
			for (int i = 0; i < e.n.Count && !draw; i++)
				for (int j = i + 1; j < e.n.Count; j++) {
					float d = e.n[i].x * e.n[j].x + e.n[i].y * e.n[j].y + e.n[i].z * e.n[j].z;
					if (MathF.Abs(d) < c) { draw = true; break; }   // (faces wound either way: compare the lines they lie in)
				}
			if (!draw) continue;
			segs.Add(new Vector3(V[e.a * 3], V[e.a * 3 + 1], V[e.a * 3 + 2]));
			segs.Add(new Vector3(V[e.b * 3], V[e.b * 3 + 1], V[e.b * 3 + 2]));
		}
		return segs;
	}
}

file static class L {
	public static double gCylShown = 0;   // (render.cpp's gCylShown: the revolving cylinder's eased turn)

	// a band corner in extrude
	public struct P { public V2 p; public float z, nx, ny, nz; public P(V2 p, float z, float nx, float ny, float nz) { this.p = p; this.z = z; this.nx = nx; this.ny = ny; this.nz = nz; } }

	// polygon triangulation (ear clipping) for extruded parts
	public static bool pointInTri(V2 p, V2 a, V2 b, V2 c) {
		static double s(V2 p1, V2 p2, V2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
		double d1 = s(p, a, b), d2 = s(p, b, c), d3 = s(p, c, a);
		bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
		return !(neg && pos);
	}
	public static List<int> triangulate(List<V2> p) {  // p must be CCW
		var idx = new List<int>(p.Count); var @out = new List<int>();
		for (int i = 0; i < p.Count; i++) idx.Add(i);
		int guard = 0;
		while (idx.Count > 3 && guard++ < 5000) {
			bool cut = false;
			for (int i = 0; i < idx.Count; i++) {
				int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
				V2 a = p[i0], b = p[i1], c = p[i2];
				double cr = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
				if (cr <= 1e-12) continue;
				bool inside = false;
				foreach (int k in idx) {
					if (k == i0 || k == i1 || k == i2) continue;
					if (pointInTri(p[k], a, b, c)) { inside = true; break; }
				}
				if (inside) continue;
				@out.Add(i0); @out.Add(i1); @out.Add(i2);
				idx.RemoveAt(i);
				cut = true;
				break;
			}
			if (!cut) break;
		}
		if (idx.Count == 3) { @out.Add(idx[0]); @out.Add(idx[1]); @out.Add(idx[2]); }
		else for (int i = 1; i + 1 < idx.Count; i++) { @out.Add(idx[0]); @out.Add(idx[i]); @out.Add(idx[i + 1]); }  // fallback fan
		return @out;
	}

	// depthMesh and freeMesh: flat-shaded triangles from 3D corners (design mm) and index triples, in the mesh frame
	public static partmesh.MeshData flatTris(List<P3d> v, List<int> tri, BodyDef d, V2 c) {
		int nt = tri.Count / 3;
		var m = new partmesh.MeshData();
		partmesh.Vector3 at(int i) => new partmesh.Vector3((float)((v[i].x - c.x) * partmesh.U), (float)(-(v[i].y - c.y) * partmesh.U), (float)((v[i].z - d.z) * partmesh.U));
		for (int t = 0; t < nt; t++) {
			// turning y up mirrors the solid, so each triangle's order is turned round to keep it facing out
			partmesh.Vector3 a = at(tri[t * 3]), b = at(tri[t * 3 + 2]), cc = at(tri[t * 3 + 1]);
			partmesh.Vector3 n = partmesh.Vector3Normalize(partmesh.Vector3CrossProduct(partmesh.Vector3Subtract(b, a), partmesh.Vector3Subtract(cc, a)));
			foreach (var p in new[] { a, b, cc }) {
				m.v.Add(p.x); m.v.Add(p.y); m.v.Add(p.z);
				m.n.Add(n.x); m.n.Add(n.y); m.n.Add(n.z);
				m.uv.Add(p.x / partmesh.U / 40); m.uv.Add(p.y / partmesh.U / 40);
			}
		}
		return m;
	}

	// smooth shading and drawn edges: vertices welded by place (0.0001 world units)
	public static (long, long, long) pkey(List<float> v, int o) {
		const double q = 1e4;
		return (lround(v[o] * q), lround(v[o + 1] * q), lround(v[o + 2] * q));
	}
	public static bool less((long, long, long) p, (long, long, long) q) {
		return p.Item1 != q.Item1 ? p.Item1 < q.Item1 : p.Item2 != q.Item2 ? p.Item2 < q.Item2 : p.Item3 < q.Item3;
	}
	public static partmesh.Vector3 faceN(List<float> V, int a, int b, int c) {   // unnormalised: its length is twice the area
		partmesh.Vector3 u = new partmesh.Vector3(V[b] - V[a], V[b + 1] - V[a + 1], V[b + 2] - V[a + 2]), v = new partmesh.Vector3(V[c] - V[a], V[c + 1] - V[a + 1], V[c + 2] - V[a + 2]);
		return new partmesh.Vector3(u.y * v.z - u.z * v.y, u.z * v.x - u.x * v.z, u.x * v.y - u.y * v.x);
	}
	public sealed class E { public int a, b; public List<partmesh.Vector3> n = new(); }
}
