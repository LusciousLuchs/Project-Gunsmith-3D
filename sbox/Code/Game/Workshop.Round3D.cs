// The round designer in 3D (round3d.cpp, 0.10.17, the owner's: "a more advanced 3D cartridge designer, not replacing
// the 2D one, for making new round types"). The same cartridge as the flat designer (CartDesign.edit), turned in 3D:
// orbit it, cut it in half to see what's inside (case wall, powder, the projectile's core, explosive and fuze, a
// rocket's motor grain), and drag handles on its outline (rim, base, shoulder, neck, case mouth, bullet, nose, tip,
// fins, a drawn nose's corners).
//
// The original drew it into a picture in its own window. Here the view itself shows it: the camera goes to the round,
// which stands well away from the gun (past the far plane, so nothing of the gun shows), and comes back to where it
// was when the round designer closes. The left button turns it (or drags a handle), the wheel zooms; the fields are
// in the panel on the right (Round3DPanel).
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public static class Round3D {
	public struct Handle { public int id; public double x, r; public string name; public Handle(int id, double x, double r, string name) { this.id = id; this.x = x; this.r = r; this.name = name; } }
	public struct FinBox { public double x, r, len, h, th, ang; }

	// (render.cpp roundFinBoxes) a round's fins: thin plates round its tail (a rocket's motor, or the base of a
	// fin-stabilised projectile)
	public static List<FinBox> FinBoxes(Cartridge c) {
		var o = new List<FinBox>();
		if (c.fins <= 0) return o;
		double span = c.finSpanMM() / 2;
		double rBody = (c.rocket() ? c.baseDia : c.bulletDia) / 2;
		double chord = c.finChord > 0 ? c.finChord : Math.Max(rBody * 2.4, 4.0);
		double x0 = c.rocket() ? Math.Min(c.caseLen * 0.25, rBody * 1.1) : bulletBase(c);
		double hgt = Math.Max(0.5, span - rBody * 0.9), th = Math.Max(0.6, span * 0.05);
		for (int i = 0; i < c.fins; i++) o.Add(new FinBox { x = x0 + chord / 2, r = rBody * 0.9 + hgt / 2, len = chord, h = hgt, th = th, ang = 2 * Math.PI * i / c.fins });
		return o;
	}

	public static List<Handle> HandlesOf(Cartridge c) {
		var v = new List<Handle>();
		bool shell = c.kind == "shotshell", block = c.burnsAway();
		double R = c.bulletDia / 2;
		if (!block) v.Add(new Handle(0, c.rimThick * 0.5, c.rimDia / 2, "Rim"));
		v.Add(new Handle(1, Math.Max(c.rimThick + 1, c.shoulderAt * 0.35), c.baseDia / 2, c.rocket() ? "Motor diameter" : "Base"));
		if (!shell && !c.rocket()) {
			v.Add(new Handle(2, c.shoulderAt, c.shoulderDia / 2, "Shoulder"));
			if (c.shoulderAt < c.caseLen - 1) v.Add(new Handle(3, c.shoulderAt + (c.caseLen - c.shoulderAt) * 0.7, c.neckDia / 2, "Neck"));
		}
		v.Add(new Handle(4, c.caseLen, (shell || c.rocket() ? c.baseDia : c.neckDia) / 2 + 0.01, shell ? "Length" : c.rocket() ? "Motor length" : "Case mouth"));
		if (shell) return v;
		double nose = c.nose == "custom" || c.nose == "ball" || c.nose == "wadcutter" ? 0 : c.noseLen;
		v.Add(new Handle(5, c.oal, 0, "Tip (overall length)"));
		v.Add(new Handle(6, Math.Max(c.caseLen, c.oal - Math.Max(nose, R * 0.2)), R, c.rocket() ? "Warhead diameter" : "Diameter"));
		if (nose > 0) v.Add(new Handle(7, c.oal - nose * 0.5, R * 0.8, "Nose length"));
		if (c.fins > 0) {
			var f = FinBoxes(c);
			if (f.Count > 0) v.Add(new Handle(8, f[0].x + f[0].len / 2, c.finSpanMM() / 2, "Fins (length, span)"));
		}
		if (c.nose == "custom") {
			double xb = bulletBase(c);
			for (int i = 0; i < c.custom.Count; i++) v.Add(new Handle(100 + i, xb + c.custom[i].x, c.custom[i].y, "Nose corner"));
		}
		return v;
	}
	public static void ApplyDrag(Cartridge c, int id, double x, double r) {
		r = Math.Max(0.0, r);
		switch (id) {
			case 0: c.rimDia = Math.Max(1.0, 2 * r); break;
			case 1: c.baseDia = Math.Max(1.0, 2 * r); if (c.burnsAway()) c.rimDia = c.baseDia; if (c.rocket()) c.shoulderDia = c.neckDia = c.baseDia; break;
			case 2: c.shoulderAt = Math.Clamp(x, 1.0, Math.Max(1.0, c.caseLen)); c.shoulderDia = Math.Max(1.0, 2 * r); break;
			case 3: c.neckDia = Math.Max(c.bulletDia * 0.5, 2 * r); break;
			case 4: c.caseLen = Math.Max(3.0, x); c.shoulderAt = Math.Min(c.shoulderAt, c.caseLen); if (c.rocket() || c.kind == "shotshell") { c.shoulderAt = c.caseLen; c.oal = Math.Max(c.oal, c.caseLen + 1); } break;
			case 5: c.oal = Math.Max(c.caseLen + 1, x); break;
			case 6: c.bulletDia = Math.Max(0.5, 2 * r); break;
			case 7: c.noseLen = Math.Clamp(2 * (c.oal - x), 0.5, Math.Max(0.5, c.oal - c.caseLen + 2)); break;
			case 8: {
				var f = FinBoxes(c);
				double x0 = f.Count == 0 ? 0 : f[0].x - f[0].len / 2;
				c.finSpan = Math.Max(1.0, 2 * r); c.finChord = Math.Max(0.5, x - x0); break;
			}
			default:
				if (id >= 100 && id - 100 < c.custom.Count) {
					V2 q = c.custom[id - 100];
					double xb = bulletBase(c);
					q.y = Math.Clamp(r, 0.0, c.bulletDia * 0.75);
					if (id > 100) q.x = Math.Clamp(x - xb, 0.0, Math.Max(0.0, c.oal - xb + 2));
					c.custom[id - 100] = q;
				}
				break;
		}
		if (c.massFromShape && c.nose != "auto") c.bulletMass = Math.Round(bulletShapeMass(c) * 100) / 100;
	}
	public static double Len(Cartridge c) => Math.Max(c.oal, c.caseLen);
	public static double Rad(Cartridge c) {
		double r = Math.Max(Math.Max(c.rimDia, c.baseDia), c.bulletDia) / 2;
		if (c.fins > 0) r = Math.Max(r, c.finSpanMM() / 2);
		return r;
	}

	// ---------------------------------------------------------------- the round's pieces as models (render.cpp drawRoundModel)
	public sealed class Piece { public PartModel pm; public Color tint; }
	static readonly Dictionary<string, List<Piece>> made = new();
	static readonly List<string> madeOrder = new();
	const float U = partmesh.U;

	static double SampleR(List<V2> p, double x) {   // the profile's widest radius at x (0 outside it)
		double r = 0; bool any = false;
		for (int i = 0; i + 1 < p.Count; i++) {
			double xa = p[i].x, xb = p[i + 1].x;
			if (x < Math.Min(xa, xb) - 1e-9 || x > Math.Max(xa, xb) + 1e-9) continue;
			double t = Math.Abs(xb - xa) < 1e-9 ? 1 : (x - xa) / (xb - xa);
			double rr = Math.Abs(xb - xa) < 1e-9 ? Math.Max(p[i].y, p[i + 1].y) : p[i].y + (p[i + 1].y - p[i].y) * t;
			r = any ? Math.Max(r, rr) : rr; any = true;
		}
		return any ? r : 0;
	}
	static void Tri(partmesh.MeshData m, (float x, float y, float z) a, (float x, float y, float z) b, (float x, float y, float z) c) {
		float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
		float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx, l = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
		if (l < 1e-12f) return;
		nx /= l; ny /= l; nz /= l;
		foreach (var p in new[] { a, b, c }) { m.v.Add(p.x); m.v.Add(p.y); m.v.Add(p.z); m.n.Add(nx); m.n.Add(ny); m.n.Add(nz); m.uv.Add(0); m.uv.Add(0); }
	}
	// a band of the cut face between x0 and x1: the profile's radius less inset (at most rMax), at depth z toward the eye
	static partmesh.MeshData Strip(List<V2> prof, double x0, double x1, double inset, double rMax, float z) {
		var m = new partmesh.MeshData();
		if (x1 <= x0 + 1e-6) return m;
		const int N = 32;
		for (int i = 0; i < N; i++) {
			double xa = x0 + (x1 - x0) * i / N, xb = x0 + (x1 - x0) * (i + 1) / N;
			double ra = Math.Clamp(SampleR(prof, xa + 1e-6) - inset, 0.0, rMax), rb = Math.Clamp(SampleR(prof, xb - 1e-6) - inset, 0.0, rMax);
			if (ra <= 0 && rb <= 0) continue;
			var a = ((float)(xa * U), (float)(ra * U), z); var b = ((float)(xb * U), (float)(rb * U), z);
			var c = ((float)(xb * U), (float)(-rb * U), z); var d = ((float)(xa * U), (float)(-ra * U), z);
			Tri(m, a, d, c); Tri(m, a, c, b);
			Tri(m, a, c, d); Tri(m, a, b, c);
		}
		return m;
	}
	// a profile turned through half a turn (the half away from the eye), 12 sides (render.cpp lathe(prof, PI, 2 PI, 12))
	static partmesh.MeshData HalfLathe(List<V2> prof, int N = 12) {
		var m = new partmesh.MeshData();
		for (int s = 0; s + 1 < prof.Count; s++) {
			V2 a = prof[s], b = prof[s + 1];
			double dx = b.x - a.x, dr = b.y - a.y, l = Math.Sqrt(dx * dx + dr * dr);
			double nx = l > 0 ? -dr / l : 0, nr = l > 0 ? dx / l : 1;
			for (int i = 0; i < N; i++) {
				double t0 = Math.PI + Math.PI * i / N, t1 = Math.PI + Math.PI * (i + 1) / N;
				(V2 p, double th)[] q = { (a, t0), (b, t1), (b, t0), (a, t0), (a, t1), (b, t1) };
				foreach (var (p, th) in q) {
					m.v.Add((float)(p.x * U)); m.v.Add((float)(p.y * Math.Cos(th) * U)); m.v.Add((float)(p.y * Math.Sin(th) * U));
					m.n.Add((float)nx); m.n.Add((float)(nr * Math.Cos(th))); m.n.Add((float)(nr * Math.Sin(th)));
					m.uv.Add(0); m.uv.Add(0);
				}
			}
		}
		return m;
	}
	static partmesh.MeshData Fins(Cartridge c) {
		var m = new partmesh.MeshData();
		foreach (var f in FinBoxes(c)) {
			float hx = (float)(f.len / 2 * U), hy = (float)(f.h / 2 * U), hz = (float)(f.th / 2 * U), cx = (float)(f.x * U), cy = (float)(f.r * U);
			float ca = (float)Math.Cos(f.ang), sa = (float)Math.Sin(f.ang);
			(float, float, float) P(int k) {   // a corner, turned about the round's axis
				float x = cx + ((k & 4) != 0 ? hx : -hx), y = cy + ((k & 2) != 0 ? hy : -hy), z = (k & 1) != 0 ? hz : -hz;
				return (x, y * ca - z * sa, y * sa + z * ca);
			}
			int[][] faces = { new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 } };
			foreach (var q in faces) { Tri(m, P(q[0]), P(q[1]), P(q[2])); Tri(m, P(q[0]), P(q[2]), P(q[3])); }
		}
		return m;
	}
	static Color Shade(Color c, float k) => new Color(Math.Min(1f, c.r * k), Math.Min(1f, c.g * k), Math.Min(1f, c.b * k), c.a);
	static Color B(int r, int g, int b) => Color.FromBytes(r, g, b);

	// the round's pieces, uncut or cut, each with its colour (made once per shape)
	public static List<Piece> Pieces(Cartridge c, bool cut) {
		string key = (cut ? "cut|" : "whole|") + cartToJson(c).dump();
		if (made.TryGetValue(key, out var have)) return have;
		var o = new List<Piece>();
		void Add(partmesh.MeshData m, Color col, Material mat) {
			if (m == null || m.vertexCount < 3) return;
			var pm = Models.FromMesh(m, mat);
			if (pm.model != null) o.Add(new Piece { pm = pm, tint = col });
		}
		bool lead = c.kind == "paper" || c.kind == "muzzle";
		Color caseCol = c.kind == "paper" ? B(226, 214, 186) : c.kind == "caseless" ? B(122, 98, 70) : c.rocket() ? B(110, 116, 104) : B(214, 168, 78);
		if (c.rocket() && c.bodyColor != 0) caseCol = Shade(Models.Rgba(c.bodyColor), 0.85f);
		Color pc = lead ? B(128, 130, 136) : B(184, 102, 62);
		if (c.bodyColor != 0) pc = Models.Rgba(c.bodyColor); else if (c.explosive()) pc = B(88, 94, 62);
		var cp = Rounds.CaseProfile(c);
		var bp = Rounds.BulletProfile(c);
		Material caseLook = c.burnsAway() && !c.rocket() ? Looks.Shine(0f, 0.85f) : Looks.Shine(c.rocket() ? 0.5f : 1f, c.rocket() ? 0.45f : 0.3f);
		Material projLook = c.bodyColor != 0 || c.explosive() ? Looks.Shine(0.25f, 0.5f) : Looks.Shine(1f, 0.3f);
		Add(cut ? HalfLathe(cp) : Rounds.Lathe(cp), caseCol, caseLook);
		if (bp.Count >= 2) Add(cut ? HalfLathe(bp) : Rounds.Lathe(bp), pc, projLook);
		if (c.kind == "shotshell") { var hp = Rounds.HullProfile(c, false); Add(cut ? HalfLathe(hp) : Rounds.Lathe(hp), Rounds.HullColor(c), Looks.Shine(0f, 0.64f)); }
		if (c.fins > 0) Add(Fins(c), c.bodyColor != 0 ? Models.Rgba(c.bodyColor) : B(70, 74, 66), Looks.Shine(0.4f, 0.5f));
		if (cut) {   // the cut face, in layers toward the eye: case, what's in it, the projectile, what's in that
			double L = Math.Max(c.oal, c.caseLen);
			float e = (float)(L * U * 0.003);
			var flat = Looks.Shine(0f, 0.8f);
			double xb = c.kind == "shotshell" ? c.caseLen : (bp.Count == 0 ? c.caseLen : bp[0].x);
			double wall = Math.Max(0.25, c.baseDia * (c.rocket() ? 0.03 : 0.045)), head = c.burnsAway() ? 0 : c.rimThick + Math.Max(1.2, c.baseDia * 0.12);
			Color cutCase = c.rocket() ? B(150, 154, 146) : c.kind == "paper" ? B(236, 226, 200) : B(236, 196, 110);
			if (c.kind == "caseless") Add(Strip(cp, 0, c.caseLen, 0, 1e9, e), B(140, 112, 80), flat);   // all propellant
			else if (c.kind == "shotshell") {
				Add(Strip(Rounds.HullProfile(c, false), 0, c.caseLen, 0, 1e9, e), Rounds.HullColor(c), flat);
				Add(Strip(cp, 0, c.caseLen, 0, 1e9, 2 * e), cutCase, flat);
				Add(Strip(Rounds.HullProfile(c, false), c.headLen, c.caseLen - 3, 0.7, 1e9, 3 * e), B(58, 60, 56), flat);   // powder, wad, shot
			} else {
				Add(Strip(cp, 0, c.caseLen, 0, 1e9, e), cutCase, flat);
				if (c.rocket()) {   // the motor: its propellant grain round a hollow core, the nozzle behind
					double nz = Math.Min(c.caseLen * 0.25, c.baseDia / 2 * 1.1);
					Add(Strip(cp, nz + 0.5, c.caseLen - wall * 2, wall, 1e9, 2 * e), B(96, 92, 84), flat);
					Add(Strip(cp, nz + 0.5, c.caseLen - wall * 2, wall, c.baseDia * 0.16, 3 * e), B(26, 26, 30), flat);
				} else Add(Strip(cp, head, xb, wall, 1e9, 2 * e), c.burnsAway() ? B(58, 60, 56) : B(70, 74, 64), flat);   // powder
			}
			if (bp.Count >= 2) {
				double x0 = bp[0].x, x1 = x0;
				foreach (var q in bp) x1 = Math.Max(x1, q.x);
				double R = c.bulletDia / 2, len = x1 - x0;
				if (c.explosive()) {   // a steel body, the fill, the fuze in the nose
					Add(Strip(bp, x0, x1, 0, 1e9, 4 * e), Shade(pc, 1.15f), flat);
					double fx0 = x0 + Math.Max(1.0, R * 0.25), fx1 = x1 - len * 0.16;
					Add(Strip(bp, fx0, fx1, Math.Max(0.6, R * 0.18), 1e9, 5 * e), c.fill == "heat" ? B(214, 196, 120) : B(222, 200, 96), flat);
					Add(Strip(bp, x1 - len * 0.15, x1, Math.Max(0.4, R * 0.12), 1e9, 5 * e), B(52, 52, 58), flat);
					if (c.fill == "heat") {   // the copper cone that becomes the jet
						double ca = fx0 + (fx1 - fx0) * 0.25, cb = fx1;
						(float, float, float) P(double x, double y) => ((float)(x * U), (float)(y * U), 6 * e);
						double rr = Math.Max(0.5, SampleR(bp, cb) - Math.Max(0.6, R * 0.18));
						var cone = new partmesh.MeshData();
						foreach (int sd in new[] { -1, 1 }) {
							var a = P(ca, 0); var b = P(cb, sd * rr); var b2 = P(cb, sd * rr * 0.86); var a2 = P(ca + len * 0.04, 0);
							Tri(cone, a, b, b2); Tri(cone, a, b2, b); Tri(cone, a, b2, a2); Tri(cone, a, a2, b2);
						}
						Add(cone, B(196, 112, 64), flat);
					}
				} else if (!lead) {   // a jacket round a lead core
					Add(Strip(bp, x0, x1, 0, 1e9, 4 * e), B(204, 122, 74), flat);
					Add(Strip(bp, x0 + 0.4, x1 - Math.Min(len * 0.25, R), Math.Max(0.3, R * 0.14), 1e9, 5 * e), B(150, 152, 158), flat);
				} else Add(Strip(bp, x0, x1, 0, 1e9, 4 * e), B(150, 152, 158), flat);
				if (c.tracer) Add(Strip(bp, x0, x0 + len * 0.18, 0, R * 0.35, 7 * e), B(214, 70, 44), flat);
			}
		}
		made[key] = o;
		madeOrder.Add(key);
		while (madeOrder.Count > 24) { made.Remove(madeOrder[0]); madeOrder.RemoveAt(0); }
		return o;
	}
}

public sealed partial class Workshop {
	public bool round3d;                                     // the view shows the round being designed, not the gun
	public bool r3Cut = true, r3Compare = true;
	public int r3Hot = -1, r3Drag = -1;                     // (indices in r3Handles: the one under the mouse, the one dragged)
	int r3DragId = -1;                                       // the dragged handle's id (a drag can add or take away others: a neck appears)
	bool r3Orbit;
	(Vector3 t, float y, float p, float d) r3Was;
	public static readonly Vector3 R3_AT = new Vector3(0, 0, -6000);   // where the round stands (inches): far past the gun's far plane
	public float r3Phi;                                      // the round's turn about its axis (radians): its cut faces the eye
	public List<Round3D.Handle> r3Handles = new();
	public List<Vector2?> r3Screen = new();
	GameObject r3Main, r3Cmp;
	readonly List<GameObject> r3Go = new();
	readonly List<ModelRenderer> r3R = new();
	readonly List<int> r3Root = new();
	int r3Used;

	public void OpenRound3D() {
		if (mode != Mode.Build) SetMode(Mode.Build);
		if (mode != Mode.Build) return;
		CartDesign.show3D = true;
		if (!round3d) {
			r3Was = (target, yaw, pitch, dist);
			round3d = true;
			CancelTool();
			if (tool != Tool.Move) SetTool(Tool.Move);
			SelectPart(-1); selJoint = -1;   // (nothing of the gun's drawn over the round)
		}
		Round3DReset();
	}
	public void CloseRound3D() {
		CartDesign.show3D = false;
		if (!round3d) return;
		round3d = false;
		(target, yaw, pitch, dist) = r3Was;
		r3Drag = r3Hot = r3DragId = -1; r3Orbit = false;
		if (dragKind == 13) dragKind = 0;
		R3Hide();
	}
	public void Round3DReset() { yaw = 90 + 0.55f * 180 / MathF.PI; pitch = 0.32f * 180 / MathF.PI; Round3DFit(); }
	public void Round3DSideOn() { yaw = 90; pitch = 0; }
	// the whole round across the view, with room (and the panel on the right)
	public void Round3DFit() {
		var c = CartDesign.edit;
		double L = Round3D.Len(c), R = Round3D.Rad(c);
		target = R3_AT + new Vector3((float)(L / 2 * Space.MM), 0, 0);
		float aspect = Screen.Height > 1 ? Screen.Width / Screen.Height : 1.6f;
		double span = Math.Max(L * 1.15, R * 2 * 3.0 * aspect) / 0.6;
		float fov = Cam != null ? Cam.FieldOfView : 60;
		dist = (float)(span * Space.MM / (2 * Math.Tan(Math.PI / 180 * fov / 2)));
		dist = Math.Clamp(dist, 0.5f, 400f);
	}

	// the round's frame (world): along its axis, and the two across it (its cut's plane holds fwd and up)
	(Vector3 fwd, Vector3 left, Vector3 up) R3Frame() {
		float c = MathF.Cos(r3Phi), s = MathF.Sin(r3Phi);
		return (new Vector3(1, 0, 0), new Vector3(0, c, s), new Vector3(0, -s, c));
	}
	public Vector3 R3World(double xmm, double rmm) {   // a point in the cut's plane: along the axis, out from it (mm)
		var (f, _, u) = R3Frame();
		return R3_AT + f * (float)(xmm * Space.MM) + u * (float)(rmm * Space.MM);
	}
	// turn the round about its axis so its cut faces the eye (the camera's yaw and pitch, as s&box's angles: pitch down)
	void R3Turn() {
		float p = pitch * MathF.PI / 180, y = yaw * MathF.PI / 180;
		Vector3 fwd = new Vector3(MathF.Cos(p) * MathF.Cos(y), MathF.Cos(p) * MathF.Sin(y), -MathF.Sin(p));
		float ny = -fwd.y, nz = -fwd.z, l = MathF.Sqrt(ny * ny + nz * nz);
		if (l < 1e-4f) { ny = -1; nz = 0; } else { ny /= l; nz /= l; }
		r3Phi = MathF.Atan2(-nz, -ny);   // the cut's side (the frame's -left) toward the eye
	}

	// every frame (OnUpdate): the round, its ruler and its handles
	public void Round3DUpdate() {
		if (!round3d) { if (r3Used > 0 || (r3Go.Count > 0 && r3Go[0].Enabled)) R3Hide(); return; }
		if (mode != Mode.Build || !CartDesign.show3D) { CloseRound3D(); return; }
		var c = CartDesign.edit;
		R3Turn();
		var (f, lf, u) = R3Frame();
		var rot = Rotation.LookAt(f, u);
		double L = Round3D.Len(c), Rr = Round3D.Rad(c);
		r3Used = 0;
		r3Main ??= new GameObject(GameObject, true, "Round designer");
		r3Main.WorldPosition = R3_AT; r3Main.WorldRotation = rot;
		foreach (var pc in Round3D.Pieces(c, r3Cut)) R3Take(pc, 0);
		var p0 = cartridgePresets()[0];
		if (r3Compare && c.name != p0.name) {   // a 9 mm round beside it, for size
			r3Cmp ??= new GameObject(GameObject, true, "Round designer (beside it)");
			r3Cmp.WorldPosition = R3World(0, -(Rr + p0.rimDia / 2 + Math.Max(4.0, Rr * 0.4)));   // (below it in the cut's plane)
			r3Cmp.WorldRotation = rot;
			foreach (var pc in Round3D.Pieces(p0, false)) R3Take(pc, 1);
		}
		for (int i = r3Used; i < r3Go.Count; i++) if (r3Go[i].Enabled) r3Go[i].Enabled = false;
		{   // a ruler under it: a tick every round number of mm
			double step = L > 600 ? 100 : L > 160 ? 50 : L > 60 ? 10 : 5;
			double y = -(Rr + (r3Compare ? 26 + Rr * 0.4 : 4));
			var col = Color.FromBytes(150, 158, 172, 200);
			DebugOverlay.Line(R3World(0, y), R3World(L, y), col);
			for (double x = 0; x <= L + 1e-6; x += step) DebugOverlay.Line(R3World(x, y), R3World(x, y - Rr * 0.12 - 0.5), col);
		}
		r3Handles = Round3D.HandlesOf(c);
		r3Drag = r3DragId < 0 ? -1 : r3Handles.FindIndex(h => h.id == r3DragId);
		r3Screen.Clear();
		foreach (var h in r3Handles) r3Screen.Add(Project(R3World(h.x, h.r), out var s) ? s : null);
		if (dragKind != 13) {   // which handle is under the mouse
			r3Hot = -1;
			float best = 10;
			if (hud == null || hud.MouseInView)
				for (int i = 0; i < r3Screen.Count; i++) {
					if (r3Screen[i] is not Vector2 s) continue;
					float d = (s - Mouse.Position).Length;
					if (d < best) { best = d; r3Hot = i; }
				}
		}
		for (int i = 0; i < r3Screen.Count && i < r3Handles.Count; i++) {   // the handles over the view
			if (r3Screen[i] is not Vector2 s) continue;
			bool on = i == r3Hot || i == r3Drag;
			float r = on ? 6.5f : 5f;
			var fill = on ? Color.FromBytes(255, 205, 60) : Color.FromBytes(238, 122, 32, 230);
			for (float k = 1; k < r; k += 1) SCircle(s, k, fill);
			SCircle(s, r, Color.FromBytes(20, 22, 28));
		}
		int show = r3Drag >= 0 ? r3Drag : r3Hot;
		if (show >= 0 && show < r3Handles.Count && r3Screen[show] is Vector2 sh) {
			var hd = r3Handles[show];
			SText(sh + new Vector2(10, -22), sprintf("%s  %.1f mm along, %.2f mm across", hd.name, hd.x, hd.r * 2), 13, Color.FromBytes(240, 240, 240));
		}
	}
	void R3Take(Round3D.Piece pc, int root) {
		if (r3Used >= r3Go.Count) {
			var go = new GameObject(root == 0 ? r3Main : r3Cmp, true, "round piece");
			r3Go.Add(go); r3R.Add(go.AddComponent<ModelRenderer>()); r3Root.Add(root);
		}
		if (r3Root[r3Used] != root) {   // (a pooled piece under the other root: make a new one in its place)
			var go = new GameObject(root == 0 ? r3Main : r3Cmp, true, "round piece");
			r3Go[r3Used].Enabled = false;
			r3Go[r3Used] = go; r3R[r3Used] = go.AddComponent<ModelRenderer>(); r3Root[r3Used] = root;
		}
		var g = r3Go[r3Used];
		var rr = r3R[r3Used];
		r3Used++;
		if (!g.Enabled) g.Enabled = true;
		g.LocalPosition = Vector3.Zero;
		g.LocalRotation = Rotation.Identity;
		if (rr.Model != pc.pm.model) rr.Model = pc.pm.model;
		rr.Tint = pc.tint;
		rr.RenderType = ModelRenderer.ShadowRenderType.On;
	}
	void R3Hide() {
		for (int i = 0; i < r3Go.Count; i++) if (r3Go[i].Enabled) r3Go[i].Enabled = false;
		r3Used = 0;
	}

	// the left button in the view: a handle under it is dragged, else the round turns
	public bool Round3DPressed(int button) {
		if (!round3d || button != 0) return false;
		r3Drag = r3Hot;
		r3DragId = r3Hot >= 0 && r3Hot < r3Handles.Count ? r3Handles[r3Hot].id : -1;
		r3Orbit = r3Hot < 0;
		dragKind = 13;
		return true;
	}
	public void Round3DDrag(Vector2 delta) {
		if (r3Orbit) {
			yaw -= delta.x * 0.008f * 180 / MathF.PI;
			pitch = Math.Clamp(pitch + delta.y * 0.008f * 180 / MathF.PI, -83f, 83f);
			return;
		}
		if (r3DragId < 0 || !RayAt(Mouse.Position, out var ray)) return;
		R3DragAlong(ray);
	}
	// the mouse onto the plane through the round's axis that faces the eye (the cut's plane)
	public bool R3DragAlong(Ray ray) {
		if (r3DragId < 0) return false;
		var (f, lf, u) = R3Frame();
		float dn = Vector3.Dot(ray.Forward, lf);
		if (MathF.Abs(dn) < 1e-5f) return false;
		float t = Vector3.Dot(R3_AT - ray.Position, lf) / dn;
		var d = ray.Position + ray.Forward * t - R3_AT;
		Round3D.ApplyDrag(CartDesign.edit, r3DragId, Vector3.Dot(d, f) / Space.MM, MathF.Abs(Vector3.Dot(d, u)) / Space.MM);
		r3Handles = Round3D.HandlesOf(CartDesign.edit);
		r3Drag = r3Handles.FindIndex(h => h.id == r3DragId);
		return true;
	}
	public bool R3Held => dragKind == 13;   // (a handle or the round being dragged)
	public void Round3DReleased() { r3Drag = r3DragId = -1; r3Orbit = false; if (dragKind == 13) dragKind = 0; }
}

// the round designer's panel (round3dWindow's right side and its view's switches), in place of the part's card
public sealed class Round3DPanel : Panel {
	readonly Workshop w;
	readonly Panel body;
	public readonly Im im = new();
	public Round3DPanel(Workshop w) {
		this.w = w;
		AddClass("r3panel");
		body = AddChild(new Panel(this, "im"));
	}
	public void Update() {
		bool on = w.round3d;
		SetClass("hidden", !on);
		if (!on) { im.Clear(); return; }
		im.Begin(body);
		im.Heading("Round designer (3D)");
		im.BeginRow("r3view");
		im.Check("Cut away", ref w.r3Cut, "Half of it taken away to show what's inside: case wall, powder, the projectile's core, explosive and fuze, a rocket's motor.");
		im.Check("A 9 mm round beside it", ref w.r3Compare);
		im.EndRow();
		im.BeginRow("r3cam");
		if (im.SmallButton("Side on")) w.Round3DSideOn();
		if (im.SmallButton("Reset view")) w.Round3DReset();
		if (im.SmallButton("Back to the gun", "Close the round designer: the view goes back to your gun.")) w.CloseRound3D();
		im.EndRow();
		var c = CartDesign.edit;
		Blast b = blastOf(c);
		im.Muted(sprintf("%s   %.1f mm long   %.0f J, %.2f g", c.name, Round3D.Len(c), c.energy(), cartridgeMass(c)) + (b.radius > 0 ? sprintf("   deadly within %.1f m", b.radius) : ""));
		im.Tip("Drag the round to turn it, the wheel to zoom. Drag the orange dots to reshape it.");
		CartDesign.StartFrom(im, ref CartDesign.edit, "Choose a round...", "r3from");
		CartDesign.Fields(im, ref CartDesign.edit);
		CartDesign.AmmoFields(im, w, ref CartDesign.edit);
		CartDesign.HeavyRoundFields(im, ref CartDesign.edit);
		CartDesign.Buttons(im, w, ref CartDesign.edit);
		if (im.Button("The flat designer", null, false, true)) CartDesign.show2D = true;
		im.End();
	}
}
