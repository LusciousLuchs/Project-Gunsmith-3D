// PolyGun (s&box port) - bolt handles and a turning bolt's lugs as designed (render.cpp handleGeo, boltHandle,
// drawHandle, drawLugs): a handle's shaft out from the bolt's middle (straight, bent down or swept back) and its knob
// (a ball, a pear or a flat paddle), turning with the bolt; and the one drag that lifts and pulls it on the bench
// (bench.cpp handleTarget: the mouse ray meets the cylinder the knob sweeps round the bore).
using Sandbox;
using P = PolyGun.partmesh;
using PV = PolyGun.partmesh.Vector3;

namespace PolyGun;

public sealed class BoltHandles {
	// where a handle is, in the drawing frame: for picking it and for the drag
	public struct Handle { public double localMM; public float restDeg; public PV at, tip, axis; public float radius; }
	sealed class Geo { public readonly List<PV> pts = new(); public float knobR; public PV knobDir = new PV(0, 0, 1); }

	static PV Add(PV a, PV b) => P.Vector3Add(a, b);
	static PV Scale(PV a, float k) => P.Vector3Scale(a, k);
	static PV Sub(PV a, PV b) => P.Vector3Subtract(a, b);
	static void Span(BodyDef d, out double x0, out double x1) {
		x0 = 1e9; x1 = -1e9;
		foreach (var p in d.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); }
	}
	// the handle in the part's own frame (drawing units, round its middle): the shaft's points from the axis out to the
	// knob, and the knob's size
	static Geo GeoOf(BodyDef d) {
		if (d.handle <= 0) return null;
		var g = new Geo();
		V2 c = centroidOf(d);
		Span(d, out double x0, out double x1);
		float R = P.bodyDepth(d) / 2, L = (float)d.handle * P.U;
		float hx = (float)(x0 + (x1 - x0) * d.handleAt - c.x) * P.U;
		float rest = (float)(d.handleRest * Math.PI / 180);
		var @out = new PV(0, -MathF.Sin(rest), MathF.Cos(rest));   // straight out to your side, tipped down by its rest angle
		var o = new PV(hx, 0, 0);
		g.pts.Add(o);
		if (d.handleShape == "bent") {   // out, then turned down (a sporter's bent handle)
			PV p1 = Add(o, Scale(@out, R + L * 0.55f));
			PV d2 = P.Vector3Normalize(Add(Scale(@out, 0.45f), new PV(0, -1, 0)));
			g.pts.Add(p1); g.pts.Add(Add(p1, Scale(d2, L * 0.45f))); g.knobDir = d2;
		} else if (d.handleShape == "swept") {   // out and back toward the stock
			PV p1 = Add(o, Scale(@out, R + L * 0.4f));
			PV d2 = P.Vector3Normalize(Add(@out, new PV(-0.9f, -0.25f, 0)));
			g.pts.Add(p1); g.pts.Add(Add(p1, Scale(d2, L * 0.6f))); g.knobDir = d2;
		} else {
			g.pts.Add(Add(o, Scale(@out, R + L))); g.knobDir = @out;
		}
		g.knobR = d.knobSize > 0 ? (float)d.knobSize / 2 * P.U : Math.Clamp((float)d.handle * 0.2f, 5f, 9f) * P.U;
		return g;
	}
	// a turning bolt's handle where the part is drawn now (r: its render entry)
	public static bool Find(Design D, P.RB r, out Handle h) {
		h = default;
		if (r.tmpl < 0 || r.tmpl >= D.bodies.Count) return false;
		var d = D.bodies[r.tmpl];
		if (!d.rollOn || d.handle <= 0) return false;
		var g = GeoOf(d);
		if (g == null) return false;
		V2 c = centroidOf(d);
		Span(d, out double x0, out double x1);
		h.localMM = x0 + (x1 - x0) * d.handleAt - c.x;
		h.restDeg = (float)d.handleRest;
		h.at = P.Vector3Transform(g.pts[0], r.mat);
		h.tip = P.Vector3Transform(g.pts[^1], r.mat);
		h.radius = P.Vector3Length(new PV(0, g.pts[^1].y, g.pts[^1].z));
		h.axis = P.Vector3Normalize(Sub(P.Vector3Transform(Add(g.pts[0], new PV(1, 0, 0)), r.mat), h.at));
		return true;
	}
	// Where the mouse ray (drawing frame) puts the knob: how far to turn the bolt, and the foot on the bore (design mm)
	public static void Target(Handle h, PV ro, PV rd, out double roll, out V2 axialMM) {
		PV X = h.axis, o = Sub(ro, h.at), d = rd;
		PV op = Sub(o, Scale(X, P.Vector3DotProduct(o, X)));
		PV dp = Sub(d, Scale(X, P.Vector3DotProduct(d, X)));
		float A2 = P.Vector3DotProduct(dp, dp), B2 = 2 * P.Vector3DotProduct(op, dp), C2 = P.Vector3DotProduct(op, op) - h.radius * h.radius;
		float disc = B2 * B2 - 4 * A2 * C2, t;
		if (A2 < 1e-9f) t = 0;
		else if (disc >= 0) t = (-B2 - MathF.Sqrt(disc)) / (2 * A2);  // the near side of the cylinder
		else t = -B2 / (2 * A2);                                      // outside it: the closest approach
		PV Pp = Add(o, Scale(d, t));
		float along = P.Vector3DotProduct(Pp, X);
		PV rad = Sub(Pp, Scale(X, along));
		PV Z = new PV(0, 0, 1), Y = P.Vector3CrossProduct(Z, X);
		roll = Math.Atan2(P.Vector3DotProduct(rad, Y), P.Vector3DotProduct(rad, Z)) + h.restDeg * Math.PI / 180;
		PV foot = Add(h.at, Scale(X, along));
		axialMM = new V2(foot.x / P.U, -foot.y / P.U);
	}

	// ---------------------------------------------------------------- drawing
	readonly GameObject root;
	readonly List<GameObject> pool = new();
	readonly List<ModelRenderer> poolR = new();
	int used;
	static PartModel cyl, ball, cube;
	static readonly Color HANDLE = Color.FromBytes(226, 196, 124);

	public BoltHandles(GameObject parent) { root = new GameObject(parent, true, "Bolt handles"); }

	static void Make() {
		if (cyl != null) return;
		cyl = Models.FromMesh(Rounds.Lathe(new List<V2> { new(0, 0), new(0, 10), new(10, 10), new(10, 0) }, 12));   // 1 unit long, 1 unit radius, along +x
		var b = new List<V2>();
		for (int i = 0; i <= 10; i++) { double a = Math.PI * i / 10; b.Add(new V2(-10 * Math.Cos(a), 10 * Math.Sin(a))); }
		ball = Models.FromMesh(Rounds.Lathe(b, 14));
		cube = Models.FromMesh(UnitCube());
	}
	static P.MeshData UnitCube() {   // a unit box round the origin (raylib's cube), drawing frame
		var m = new P.MeshData();
		int[][] faces = { new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 } };
		float[][] normals = { new[] { -1f, 0, 0 }, new[] { 1f, 0, 0 }, new[] { 0, -1f, 0 }, new[] { 0, 1f, 0 }, new[] { 0, 0, -1f }, new[] { 0, 0, 1f } };
		for (int f = 0; f < 6; f++) {
			int[] q = faces[f];
			foreach (int k in new[] { q[0], q[1], q[2], q[0], q[2], q[3] }) {
				m.v.Add((k >> 2 & 1) - 0.5f); m.v.Add((k >> 1 & 1) - 0.5f); m.v.Add((k & 1) - 0.5f);
				m.n.Add(normals[f][0]); m.n.Add(normals[f][1]); m.n.Add(normals[f][2]);
				m.uv.Add(0); m.uv.Add(0);
			}
		}
		return m;
	}
	GameObject Take(PartModel pm, Color tint) {
		if (used >= pool.Count) {
			var go = new GameObject(root, true, "piece");
			pool.Add(go);
			poolR.Add(go.AddComponent<ModelRenderer>());
		}
		var g = pool[used];
		var r = poolR[used];
		used++;
		if (!g.Enabled) g.Enabled = true;
		if (r.Model != pm.model) r.Model = pm.model;
		r.Tint = tint;
		return g;
	}
	static Vector3 W(PV p) => Space.FromDraw(p.x, p.y, p.z);
	void Cyl(PV a, PV b, float r, Color c) {
		PV d = Sub(b, a);
		float l = P.Vector3Length(d);
		if (l < 1e-5f) return;
		var g = Take(cyl, c);
		var dir = Space.DirFromDraw(d.x, d.y, d.z).Normal;
		var up = MathF.Abs(dir.z) < 0.95f ? new Vector3(0, 0, 1) : new Vector3(0, 1, 0);
		g.LocalPosition = W(a);
		g.LocalRotation = Rotation.LookAt(dir, up);
		g.LocalScale = new Vector3(l, r, r);
	}
	void Ball(PV at, float r, Color c) {
		var g = Take(ball, c);
		g.LocalPosition = W(at);
		g.LocalRotation = Rotation.Identity;
		g.LocalScale = new Vector3(r, r, r);
	}
	// a unit cube put by a drawing-frame matrix that may stretch it (scale, then turns and moves)
	void Box(P.Matrix M, Color c) {
		PV o = P.Vector3Transform(new PV(0, 0, 0), M);
		PV ex = Sub(P.Vector3Transform(new PV(1, 0, 0), M), o), ey = Sub(P.Vector3Transform(new PV(0, 1, 0), M), o), ez = Sub(P.Vector3Transform(new PV(0, 0, 1), M), o);
		float lx = P.Vector3Length(ex), ly = P.Vector3Length(ey), lz = P.Vector3Length(ez);
		if (lx < 1e-6f || ly < 1e-6f || lz < 1e-6f) return;
		var g = Take(cube, c);
		g.LocalPosition = W(o);
		g.LocalRotation = Rotation.LookAt(Space.DirFromDraw(ex.x, ex.y, ex.z).Normal, Space.DirFromDraw(ey.x, ey.y, ey.z).Normal);
		g.LocalScale = new Vector3(lx, lz, ly);   // (world x = drawing x, world y = drawing -z, world z = drawing y)
	}
	static Color Shade(Color c, float k) => new Color(MathF.Min(1, c.r * k), MathF.Min(1, c.g * k), MathF.Min(1, c.b * k), c.a);

	// turning bolts' lugs, and bolt handles (a turning bolt's, or a straight pull's on its bolt body). hotBody: the
	// bench's part whose handle is worked or hovered
	public void Update(Design D, List<P.RB> list, bool building, Func<P.RB, bool> hot) {
		Make();
		used = 0;
		foreach (var r in list) {
			if (r.tmpl < 0 || r.tmpl >= D.bodies.Count) continue;
			var d = D.bodies[r.tmpl];
			if (building && !partShown(D, d)) continue;
			if (d.rollOn && d.lugs.on) Lugs(d, r.mat);
			else if (d.rollOn && d.handle > 0) {   // (older designs: the two small lugs it was always drawn with)
				V2 c = centroidOf(d);
				Span(d, out _, out double x1);
				float hd = P.bodyDepth(d) / 2, lx = (float)(x1 - 7 - c.x) * P.U;
				foreach (float sgn in new[] { 1f, -1f }) {
					var L = P.MatrixMultiply(Scaled(0.7f, 0.9f, 0.55f), P.MatrixTranslate(lx, 0, sgn * (hd + 0.25f)));
					Box(P.MatrixMultiply(L, r.mat), Shade(Models.Hex(d.color, Color.Gray), 0.8f));
				}
			}
			if (d.handle > 0 && (d.rollOn || d.ctrl == "handle")) Draw(d, r.mat, !building && hot != null && hot(r));
		}
		for (int i = used; i < pool.Count; i++) if (pool[i].Enabled) pool[i].Enabled = false;
	}
	static P.Matrix Scaled(float x, float y, float z) => new P.Matrix { m0 = x, m5 = y, m10 = z, m15 = 1 };
	void Draw(BodyDef d, P.Matrix M, bool hot) {
		var g = GeoOf(d);
		if (g == null) return;
		Color hc = empty(d.handleColor) ? HANDLE : Models.Hex(d.handleColor, HANDLE);
		if (hot) hc = Shade(hc, 1.18f);
		float shaft = Math.Clamp((float)d.handle * 0.07f, 1.8f, 3.4f) * P.U;
		var w = new List<PV>();
		foreach (var p in g.pts) w.Add(P.Vector3Transform(p, M));
		for (int i = 0; i + 1 < w.Count; i++) {
			Cyl(w[i], w[i + 1], shaft, hc);
			if (i + 2 < w.Count) Ball(w[i + 1], shaft, hc);   // (the bend)
		}
		PV tip = w[^1], dir = P.Vector3Normalize(Sub(P.Vector3Transform(Add(g.pts[^1], g.knobDir), M), tip));
		float k = g.knobR;
		string kn = d.handleShape == "flat" ? "flat" : d.handleKnob;
		if (kn == "ball") Ball(tip, k, hc);
		else if (kn == "pear") {   // swelling out toward the end
			Cyl(Sub(tip, Scale(dir, k * 1.6f)), tip, k * 0.62f, hc);
			Ball(Sub(tip, Scale(dir, k * 1.4f)), k * 0.62f, hc);
			Ball(tip, k, hc);
		} else if (kn == "flat") {   // a flat paddle, broad face up and down
			PV x = dir, up = new PV(0, 1, 0);
			PV z = P.Vector3Normalize(P.Vector3CrossProduct(x, up)), y = P.Vector3CrossProduct(z, x);
			var B = new P.Matrix { m0 = x.x, m1 = x.y, m2 = x.z, m4 = y.x, m5 = y.y, m6 = y.z, m8 = z.x, m9 = z.y, m10 = z.z, m15 = 1 };
			PV mid = Sub(tip, Scale(dir, k * 0.6f));
			Box(P.MatrixMultiply(P.MatrixMultiply(Scaled(k * 2.6f, k * 0.55f, k * 1.7f), B), P.MatrixTranslate(mid.x, mid.y, mid.z)), hc);
		}
	}
	// a turning bolt's designed lugs: blocks standing out round it, turning with it
	void Lugs(BodyDef d, P.Matrix M) {
		var L = d.lugs;
		V2 c = centroidOf(d);
		Span(d, out double x0, out double x1);
		float R = P.bodyDepth(d) / 2, h = (float)L.height * P.U, len = (float)L.length * P.U;
		float wide = (float)((d.thick / 2 + L.height / 2) * L.width * Math.PI / 180) * P.U;
		float lx = (float)((L.rear ? x0 + L.at + L.length / 2 : x1 - L.at - L.length / 2) - c.x) * P.U;
		Color col = empty(L.color) ? Shade(Models.Hex(d.color, Color.Gray), 0.92f) : Models.Hex(L.color, Color.Gray);
		for (int k = 0; k < L.count; k++) {
			float ang = (float)((L.angle + k * 360.0 / L.count) * Math.PI / 180);
			var B = P.MatrixMultiply(P.MatrixMultiply(Scaled(len, wide, h + 0.05f), P.MatrixTranslate(0, 0, R + h / 2 - 0.025f)), P.MatrixRotateX(-ang));
			Box(P.MatrixMultiply(P.MatrixMultiply(B, P.MatrixTranslate(lx, 0, 0)), M), col);
		}
	}
}
