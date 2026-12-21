// The designer's building operations (editor.cpp, faces.cpp, carvetool.cpp) as plain functions on the design: pushing
// and pulling faces (and pulling out new ones), the new-part shapes (block, rod or tube, round plate, barrel), holes,
// and the joint tools (pin, track, spring, weld). No s&box here: Workshop.Tools.cs turns the mouse into these, and the
// checks run them outside s&box too.
namespace PolyGun;

public static class Building {
	// ---------------------------------------------------------------- new ids and new parts
	static readonly Random rng = new();
	static int uidN;
	public static string Uid(Design d = null) {   // app.cpp uid(): "p" and six hex digits, never one the design has
		for (;;) {
			string id = "p" + ((uint)rng.Next(0, 0x1000000) ^ (uint)(++uidN * 7919)).ToString("x6");
			if (d == null || d.bodyIndex(id) < 0) return id;
		}
	}
	static readonly string[] PAL = { "#3f7fe0", "#c9ccd2", "#f0a43a", "#5cb85c", "#d9534f", "#9b7fd4", "#e8d44d" };
	public static BodyDef NewPart(Design D) {
		var b = new BodyDef();
		b.id = Uid(D); b.name = "Part " + (D.bodies.Count + 1);
		b.layer = "ABC"; b.thick = 12; b.color = PAL[D.bodies.Count % 7];
		return b;
	}

	// The Block tool: a box dragged out in the side view (kind 0 plain, 1 rounded corners, 2 a wedge, 3 a slot through it)
	public static BodyDef Block(Design D, V2 a, V2 w, int kind) {
		double x0 = Math.Min(a.x, w.x), x1 = Math.Max(a.x, w.x), y0 = Math.Min(a.y, w.y), y1 = Math.Max(a.y, w.y);
		if (x1 - x0 < 1 || y1 - y0 < 1) return null;
		var b = NewPart(D);
		double L = x1 - x0, H = y1 - y0;
		b.pts = new List<V2> { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
		if (kind == 1) { double r = Math.Round(Math.Min(L, H) * 0.25 * 2) / 2; b.rad = new List<double> { r, r, r, r }; b.name = "Rounded block " + (D.bodies.Count + 1); }
		if (kind == 2) { b.pts = new List<V2> { new(x0, y0 + H * 0.6), new(x1, y0), new(x1, y1), new(x0, y1) }; b.name = "Wedge " + (D.bodies.Count + 1); }
		if (kind == 3) {   // a slot right through it, side to side, in the middle
			var cv = new CarveDef();
			cv.shape = "rect"; cv.at = new V2((x0 + x1) / 2, (y0 + y1) / 2); cv.atZ = b.thick / 2; cv.dx = 0; cv.dy = 0; cv.dz = -1;
			cv.w = Math.Round(L * 0.6 * 2) / 2; cv.h = Math.Max(1.0, Math.Round(H * 0.3 * 2) / 2); cv.depth = 0; cv.name = "Slot";
			b.carves.Add(cv); b.name = "Slotted block " + (D.bodies.Count + 1);
		}
		fixShape(b);
		return b;
	}
	// The Circle tool lengthwise: its side view dragged out, round along the longer side (a tube: a hole down its middle)
	public static BodyDef Rod(Design D, V2 a, V2 w, bool tube) {
		double x0 = Math.Min(a.x, w.x), x1 = Math.Max(a.x, w.x), y0 = Math.Min(a.y, w.y), y1 = Math.Max(a.y, w.y);
		if (x1 - x0 < 1 || y1 - y0 < 1) return null;
		var b = NewPart(D);
		b.pts = new List<V2> { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
		b.round = true;
		b.roundAxis = x1 - x0 >= y1 - y0 ? 0 : 1;
		b.thick = Math.Min(x1 - x0, y1 - y0);
		b.name = "Rod " + (D.bodies.Count + 1);
		if (tube) {
			bool lev = b.roundAxis == 0;
			var cv = new CarveDef();
			cv.shape = "circle"; cv.at = lev ? new V2(x0, (y0 + y1) / 2) : new V2((x0 + x1) / 2, y0);
			cv.atZ = 0; cv.dx = lev ? 1 : 0; cv.dy = lev ? 0 : 1; cv.dz = 0;
			cv.w = cv.h = Math.Max(0.5, Math.Round(b.thick * 0.6 * 2) / 2); cv.depth = 0; cv.name = "Bore";
			b.carves.Add(cv); b.name = "Tube " + (D.bodies.Count + 1);
		}
		fixShape(b);
		return b;
	}
	// The Circle tool across the gun: a round plate, centre and radius
	public static BodyDef Disc(Design D, V2 c, V2 w) {
		double r = Math.Sqrt((w.x - c.x) * (w.x - c.x) + (w.y - c.y) * (w.y - c.y));
		if (r < 1) return null;
		var b = NewPart(D);
		b.bulge = new List<double>();
		b.pts = circlePts(c, r, b.bulge);
		fixShape(b);
		return b;
	}
	// The Barrel tool: from the breech end to the muzzle, chambered for the gun's cartridge
	public static BodyDef Barrel(Design D, V2 a, V2 w, int kind) {
		if (Math.Sqrt((w.x - a.x) * (w.x - a.x) + (w.y - a.y) * (w.y - a.y)) < 10) return null;
		Cartridge cart = D.breech.on ? D.breech.cart : cartridgePresets()[0];
		BodyDef br = makeBarrelPart(a, w, cart, kind);
		br.id = Uid(D);
		int n = barrelCount(D);
		br.name = n > 0 ? "Barrel " + (n + 1) : "Barrel";
		br.nameAuto = true;
		return br;
	}

	// ---------------------------------------------------------------- joints
	// a pin through every part listed (one per welded piece, the nearest first), at p
	public static JointDef Pin(Design D, List<int> under, V2 p) {
		var ids = new List<string>();
		var taken = new HashSet<int>();
		foreach (int h in under) {
			if (taken.Contains(h)) continue;
			foreach (int k in weldedWith(D, h)) taken.Add(k);
			taken.Add(h);
			ids.Add(D.bodies[h].id);
		}
		if (ids.Count == 0) return null;
		var j = new JointDef { type = "pin", a = ids[0], b = ids.Count > 1 ? ids[1] : "world", p = p };
		for (int k = 2; k < ids.Count; k++) j.more.Add(ids[k]);
		return j;
	}
	public static JointDef Spring(string a, V2 pa, string b, V2 pb) {
		var j = new JointDef { type = "spring", a = a, pa = pa, pb = pb, b = string.IsNullOrEmpty(b) ? "world" : b };
		j.rest = Math.Round(Math.Sqrt((pb.x - pa.x) * (pb.x - pa.x) + (pb.y - pa.y) * (pb.y - pa.y)) * 1.15); j.k = 1;
		j.kind = "coil"; j.coilDia = 6; j.wire = 0.8; j.turns = Math.Max(4.0, Math.Round(j.rest / 5));
		return j;
	}
	// the part a new track's slot is cut in: the topmost one under the path's first point, never one welded to the rider
	public static int TrackHolderAt(Design D, string rider, V2 w) {
		var group = new HashSet<string>();
		int ri = D.bodyIndex(rider);
		if (ri >= 0) foreach (int k in weldedWith(D, ri)) group.Add(D.bodies[k].id);
		group.Add(rider);
		for (int i = D.bodies.Count - 1; i >= 0; i--) {
			var d = D.bodies[i];
			if (!group.Contains(d.id) && sim.inPoly(w.x, w.y, d.pts)) return i;
		}
		return -1;   // nothing there: the slot is fixed to the ground
	}
	public static JointDef Track(Design D, string rider, V2 p, List<V2> path) {
		if (path.Count < 2) return null;
		var j = new JointDef { type = "track", a = rider, p = p, path = new List<V2>(path), b = "world" };
		int h = TrackHolderAt(D, rider, path[0]);
		if (h >= 0) j.b = D.bodies[h].id;
		// the frame picked as the slider and a moving part as the track: the moving part slides along the drawn path
		int ia = D.bodyIndex(j.a);
		if (ia >= 0 && h >= 0 && D.bodies[ia].@fixed && !D.bodies[h].@fixed) (j.a, j.b) = (j.b, j.a);
		return j;
	}

	// every part (that can be picked) whose side view covers a point, the one clicked first, then from the near side back
	public static List<int> PartsAt(Design D, double x, double y, int first = -1) {
		var o = new List<int>();
		for (int i = 0; i < D.bodies.Count; i++) {
			var b = D.bodies[i];
			if (i == first || !partPickable(D, b)) continue;
			if (sim.inPoly(x, y, outlineOf(b))) o.Add(i);
		}
		o.Sort((a, b) => (D.bodies[b].z + D.bodies[b].thick / 2).CompareTo(D.bodies[a].z + D.bodies[a].thick / 2));
		if (first >= 0) o.Insert(0, first);
		return o;
	}

	// ---------------------------------------------------------------- faces (faces.cpp)
	// kind 0 a side wall along drawn edge `edge`, 1 the near face, 2 the far face, 3 a round part's end (edge 0 back,
	// 1 front), 4 a round part's round side
	public struct Face {
		public int body, kind, edge;
		public Face(int body, int kind, int edge) { this.body = body; this.kind = kind; this.edge = edge; }
		public bool Ok => body >= 0;
		public static Face None => new Face(-1, 0, -1);
	}
	public static bool Flat(BodyDef d) => !d.round && !meshShaped(d) && d.pts.Count >= 3 && !carve.tilted(d);   // (shaped in depth too, as faces.cpp editable)
	public static bool RoundPushable(BodyDef d) => d.round && !carve.tilted(d) && !meshShaped(d) && d.pts.Count >= 3 && d.roundSweep >= 359.9;
	public static bool Pushable(BodyDef d) => Flat(d) || RoundPushable(d);
	public static bool CircleLike(BodyDef d) {   // a flat part drawn as a circle (every edge curved): its edge pushes as one
		if (d.round || d.bulge.Count != d.pts.Count || d.pts.Count < 3) return false;
		foreach (double b in d.bulge) if (Math.Abs(b) < 1e-9) return false;
		return true;
	}
	public static V2 Outward(BodyDef d, int e) {   // a side wall's outward direction in the side view (design mm)
		var P = d.pts;
		V2 a = P[e], b = P[(e + 1) % P.Count];
		double dx = b.x - a.x, dy = b.y - a.y, l = Math.Sqrt(dx * dx + dy * dy);
		if (l < 1e-9) return new V2(0, 0);
		V2 n = new V2(dy / l, -dx / l), mid = new V2((a.x + b.x) / 2, (a.y + b.y) / 2);
		if (sim.inPoly(mid.x + n.x * 0.05, mid.y + n.y * 0.05, P)) n = new V2(-n.x, -n.y);
		return n;
	}
	sealed class RoundFrame { public carve.RoundAxis ax; public double u0 = 1e9, u1 = -1e9; }
	static RoundFrame Frame(BodyDef d) {
		var f = new RoundFrame { ax = carve.roundAxis(d) };
		foreach (var p in outlineOf(d)) {
			double u = f.ax.dir.x * (p.x - f.ax.o.x) + f.ax.dir.y * (p.y - f.ax.o.y);
			f.u0 = Math.Min(f.u0, u); f.u1 = Math.Max(f.u1, u);
		}
		return f;
	}
	// Which face of part i a point on its surface is on (design mm, z across), and the surface's normal there (design
	// frame: x along, y down, z toward the near side)
	public static Face FaceAt(Design D, int i, double x, double y, double z, double nx, double ny, double nz) {
		if (i < 0 || i >= D.bodies.Count) return Face.None;
		var d = D.bodies[i];
		if (RoundPushable(d)) {
			var f = Frame(d);
			double along = nx * f.ax.dir.x + ny * f.ax.dir.y;
			if (Math.Abs(along) > 0.8) {
				double u = f.ax.dir.x * (x - f.ax.o.x) + f.ax.dir.y * (y - f.ax.o.y);
				return new Face(i, 3, u > (f.u0 + f.u1) / 2 ? 1 : 0);
			}
			return new Face(i, 4, -1);
		}
		if (!Flat(d)) return Face.None;
		if (Math.Abs(nz) > 0.7) return new Face(i, nz > 0 ? 1 : 2, -1);
		int best = -1; double bd = 1e30;
		int n = d.pts.Count;
		for (int e = 0; e < n; e++) {
			V2 a = d.pts[e], b = d.pts[(e + 1) % n];
			double ex = b.x - a.x, ey = b.y - a.y, l2 = ex * ex + ey * ey;
			double s = l2 > 1e-12 ? Math.Clamp(((x - a.x) * ex + (y - a.y) * ey) / l2, 0, 1) : 0;
			double qx = a.x + ex * s - x, qy = a.y + ey * s - y;
			V2 o = Outward(d, e);
			double score = Math.Sqrt(qx * qx + qy * qy) - 0.3 * (o.x * nx + o.y * ny);   // (nearest, and facing the way the surface does)
			if (score < bd) { bd = score; best = e; }
		}
		return best >= 0 ? new Face(i, 0, best) : Face.None;
	}
	// the face's outward direction (design frame)
	public static (double x, double y, double z) Normal(Design D, Face f) {
		var d = D.bodies[f.body];
		if (f.kind == 1) return (0, 0, 1);
		if (f.kind == 2) return (0, 0, -1);
		if (f.kind == 0) { V2 n = Outward(d, f.edge); return (n.x, n.y, 0); }
		var fr = Frame(d);
		if (f.kind == 3) return f.edge == 1 ? (fr.ax.dir.x, fr.ax.dir.y, 0) : (-fr.ax.dir.x, -fr.ax.dir.y, 0);
		return (-fr.ax.dir.y, fr.ax.dir.x, 0);   // (the round side: across the axis, as the original's "up is out")
	}
	public static string FaceName(Design D, Face f) =>
		f.kind == 1 ? "near face" : f.kind == 2 ? "far face" : f.kind == 3 ? (f.edge == 1 ? "front end" : "back end") : f.kind == 4 ? "round side" : "side";

	// A push or pull under way: the part as it was when it began; Apply(p) sets it p mm out from there
	public sealed class Push {
		public Face face, began;
		public List<V2> origPts;
		public double origThick, origZ;
		public List<CarveDef> origCarves;
		public bool extruded, extrudedWall, beganExtrude;

		public static Push Begin(Design D, Face f, bool extrude, out string note) {
			note = null;
			var P = new Push { face = f, began = f, beganExtrude = extrude };
			BodyDef d0 = D.bodies[f.body];
			if (f.kind >= 3) extrude = false;   // (a round part's faces push and pull; they don't pull out new pieces)
			if (extrude && f.kind == 0 && CircleLike(d0)) extrude = false;
			if (extrude && f.kind == 0) {   // a side wall: two new corners where the edge was, drawn out as a new wall
				fixShape(d0);
				int n = d0.pts.Count;
				if (n + 2 > MAX_CORNERS) note = $"{MAX_CORNERS} corners is the most a part can have.";
				else if (d0.magazine && d0.gen.on) note = "This magazine's shape comes from its settings: turn off its generated shape to extrude it.";
				else {
					int v = f.edge, at = v + 1;
					V2 a = d0.pts[v], b = d0.pts[(v + 1) % n];
					d0.pts.InsertRange(at, new[] { a, b });
					d0.rad.InsertRange(at, new[] { 0.0, 0.0 });
					d0.bulge.InsertRange(at, new[] { 0.0, 0.0 });
					d0.bulge[v] = 0;
					P.face.edge = at;
					P.extrudedWall = true;
				}
			} else if (extrude) {   // the near or far face: a new piece grows out of it, welded on
				BodyDef c = d0.Clone();
				if (string.IsNullOrEmpty(d0.weld)) d0.weld = "w-" + Uid();
				c.id = Uid(D); c.name = d0.name + " (extruded)"; c.weld = d0.weld;
				c.carves.Clear(); c.mirror = ""; c.magazine = false; c.magFixed = false; c.gen.on = false; c.barrel.on = false;
				c.depthOff.Clear(); c.depthZn.Clear(); c.depthZf.Clear(); c.depthRef.Clear();
				c.mass = 0; c.ctrl = "none"; c.ghost = false;
				double faceZ = f.kind == 1 ? d0.z + d0.thick / 2 : d0.z - d0.thick / 2;
				c.thick = 0.5; c.z = faceZ + (f.kind == 1 ? 0.25 : -0.25);
				D.bodies.Add(c);
				P.face.body = D.bodies.Count - 1;
				P.extruded = true;
				P.origZ = faceZ;
			}
			BodyDef d = D.bodies[P.face.body];
			P.origPts = new List<V2>(d.pts); P.origThick = d.thick; P.origCarves = new List<CarveDef>(d.carves);
			if (!P.extruded) P.origZ = d.z;
			return P;
		}

		public void Apply(Design D, double p) {
			var f = face;
			if (f.body < 0 || f.body >= D.bodies.Count) return;
			BodyDef d = D.bodies[f.body];
			if (f.kind >= 3) {   // a round part
				BodyDef was = d.Clone(); was.pts = new List<V2>(origPts);
				var fr = Frame(was);
				d.pts = new List<V2>(origPts);
				var ax = fr.ax;
				if (f.kind == 3) {   // an end: its corners along the axis (never shorter than 0.5 mm)
					double ue = f.edge == 1 ? fr.u1 : fr.u0, len = fr.u1 - fr.u0;
					double pp = Math.Max(p, 0.5 - len);
					double tol = Math.Max(0.01, 1e-4 * len);
					for (int k = 0; k < d.pts.Count; k++) {
						V2 pt = d.pts[k];
						double u = ax.dir.x * (pt.x - ax.o.x) + ax.dir.y * (pt.y - ax.o.y);
						if (Math.Abs(u - ue) <= tol) { double s = f.edge == 1 ? pp : -pp; d.pts[k] = new V2(pt.x + ax.dir.x * s, pt.y + ax.dir.y * s); }
					}
				} else {   // the round side: every corner out from the middle line, so the radius grows by p
					double R = ax.R;
					if (R < 1e-6) return;
					double k = Math.Max(0.25, R + p) / R;
					for (int q = 0; q < d.pts.Count; q++) {
						V2 pt = d.pts[q];
						double dx = pt.x - ax.o.x, dy = pt.y - ax.o.y;
						double u = ax.dir.x * dx + ax.dir.y * dy, v = (ax.dir.x * dy - ax.dir.y * dx) * k;
						d.pts[q] = new V2(ax.o.x + ax.dir.x * u - ax.dir.y * v, ax.o.y + ax.dir.y * u + ax.dir.x * v);
					}
					d.thick = Math.Max(0.5, origThick * k);
				}
				return;
			}
			if (f.kind == 0 && CircleLike(d) && origPts.Count == d.pts.Count) {   // a circle's edge: bigger or smaller all round
				double cx = 0, cy = 0;
				foreach (var q in origPts) { cx += q.x; cy += q.y; }
				cx /= origPts.Count; cy /= origPts.Count;
				double R = Math.Sqrt((origPts[0].x - cx) * (origPts[0].x - cx) + (origPts[0].y - cy) * (origPts[0].y - cy));
				if (R < 1e-6) return;
				double k = Math.Max(0.25, R + p) / R;
				for (int v = 0; v < d.pts.Count; v++) d.pts[v] = new V2(cx + (origPts[v].x - cx) * k, cy + (origPts[v].y - cy) * k);
				return;
			}
			if (f.kind == 0) {
				int n = d.pts.Count;
				if (origPts.Count != n) return;
				BodyDef was = d.Clone(); was.pts = new List<V2>(origPts);   // the wall's direction as it was when the push began
				V2 nn = Outward(was, f.edge);
				d.pts = new List<V2>(origPts);
				foreach (int v in new[] { f.edge, (f.edge + 1) % n }) d.pts[v] = new V2(d.pts[v].x + nn.x * p, d.pts[v].y + nn.y * p);
			} else {
				double t0 = extruded ? 0 : origThick;
				double t = Math.Max(0.5, t0 + p);
				d.thick = t;
				if (extruded) d.z = origZ + (f.kind == 1 ? t / 2 : -t / 2);   // grows out from the face it started on
				else d.z = origZ + (f.kind == 1 ? (t - t0) / 2 : -(t - t0) / 2);
				d.carves = new List<CarveDef>(origCarves);
				carve.rethick(d, origThick);
			}
		}

		// the push lined up with other parts (within tolMM): a wall or end with their corners along its way out, the near
		// or far face with their near and far faces; `what` names what it lined up with
		public double Snap(Design D, double p, double tolMM, out string what) {
			what = null;
			var f = face;
			if (f.body < 0 || f.body >= D.bodies.Count || tolMM <= 0) return p;
			double best = tolMM, got = p;
			var mine = new HashSet<int>(weldedWith(D, f.body)) { f.body };
			BodyDef was = D.bodies[f.body].Clone(); was.pts = new List<V2>(origPts);
			if (f.kind == 0 || f.kind == 3) {
				V2 at, @out;
				double s0 = 0, s1 = 0;
				if (f.kind == 0) {
					int n = origPts.Count;
					if (f.edge < 0 || f.edge >= n || CircleLike(was)) return p;
					at = origPts[f.edge]; @out = Outward(was, f.edge);
					V2 bq = origPts[(f.edge + 1) % n];
					V2 side0 = new V2(-@out.y, @out.x);
					s1 = (bq.x - at.x) * side0.x + (bq.y - at.y) * side0.y;
				} else {
					var fr = Frame(was);
					double ue = f.edge == 1 ? fr.u1 : fr.u0;
					at = new V2(fr.ax.o.x + fr.ax.dir.x * ue, fr.ax.o.y + fr.ax.dir.y * ue);
					@out = f.edge == 1 ? fr.ax.dir : new V2(-fr.ax.dir.x, -fr.ax.dir.y);
					s0 = -fr.ax.R; s1 = fr.ax.R;
				}
				V2 side = new V2(-@out.y, @out.x);
				double lo = Math.Min(s0, s1) - 30, hi = Math.Max(s0, s1) + 30;   // only corners near the face's own span
				for (int k = 0; k < D.bodies.Count; k++) {
					if (mine.Contains(k)) continue;
					var o = D.bodies[k];
					if (!partShown(D, o)) continue;
					foreach (var q in o.pts) {
						double across = (q.x - at.x) * side.x + (q.y - at.y) * side.y;
						if (across < lo || across > hi) continue;
						double sv = (q.x - at.x) * @out.x + (q.y - at.y) * @out.y;
						if (Math.Abs(sv - p) < best) { best = Math.Abs(sv - p); got = sv; what = o.name; }
					}
				}
			} else if (f.kind == 1 || f.kind == 2) {
				double sgn = f.kind == 1 ? 1 : -1;
				double face0 = extruded ? origZ : origZ + sgn * origThick / 2;
				double ax0 = 1e9, ax1 = -1e9, ay0 = 1e9, ay1 = -1e9;
				foreach (var q in origPts) { ax0 = Math.Min(ax0, q.x); ax1 = Math.Max(ax1, q.x); ay0 = Math.Min(ay0, q.y); ay1 = Math.Max(ay1, q.y); }
				for (int k = 0; k < D.bodies.Count; k++) {
					if (mine.Contains(k)) continue;
					var o = D.bodies[k];
					if (!partShown(D, o)) continue;
					double bx0 = 1e9, bx1 = -1e9, by0 = 1e9, by1 = -1e9;
					foreach (var q in o.pts) { bx0 = Math.Min(bx0, q.x); bx1 = Math.Max(bx1, q.x); by0 = Math.Min(by0, q.y); by1 = Math.Max(by1, q.y); }
					if (bx0 > ax1 + 10 || bx1 < ax0 - 10 || by0 > ay1 + 10 || by1 < ay0 - 10) continue;   // only parts beside it
					foreach (double zf in new[] { o.z + o.thick / 2, o.z - o.thick / 2 }) {
						double pv = (zf - face0) * sgn;
						if (Math.Abs(pv - p) < best) { best = Math.Abs(pv - p); got = pv; what = o.name + (zf > o.z ? " (near face)" : " (far face)"); }
					}
				}
			}
			return got;
		}

		public string Label(Design D, double amount) {
			var pb = D.bodies[face.body];
			string nm = string.IsNullOrEmpty(pb.name) ? "a part" : pb.name;
			string what = beganExtrude ? "Pulled out " : began.kind == 1 || began.kind == 2 ? "Thickened " : began.kind == 3 ? "Lengthened " : began.kind == 4 ? "Widened " : "Pushed ";
			return what + nm + $" {amount:0.##} mm";
		}
	}

	// A face's edges to draw it lit up: loops of design points (x, y, z)
	public static List<List<(double x, double y, double z)>> FaceLoops(Design D, Face f) {
		var o = new List<List<(double, double, double)>>();
		if (!f.Ok || f.body >= D.bodies.Count) return o;
		var d = D.bodies[f.body];
		double zn = d.z + d.thick / 2, zf = d.z - d.thick / 2;
		if (f.kind == 1 || f.kind == 2) {
			var l = new List<(double, double, double)>();
			foreach (var p in outlineOf(d)) l.Add((p.x, p.y, f.kind == 1 ? zn : zf));
			o.Add(l);
		} else if (f.kind == 0) {
			int n = d.pts.Count;
			if (f.edge < 0 || f.edge >= n) return o;
			V2 a = d.pts[f.edge], b = d.pts[(f.edge + 1) % n];
			o.Add(new List<(double, double, double)> { (a.x, a.y, zn), (b.x, b.y, zn), (b.x, b.y, zf), (a.x, a.y, zf) });
		} else {
			var fr = Frame(d);
			var ax = fr.ax;
			foreach (double u in f.kind == 3 ? new[] { f.edge == 1 ? fr.u1 : fr.u0 } : new[] { fr.u0, fr.u1 }) {
				var l = new List<(double, double, double)>();
				for (int k = 0; k < 32; k++) {
					double t = Math.PI * 2 * k / 32, v = Math.Cos(t) * ax.R, w = Math.Sin(t) * ax.R;
					l.Add((ax.o.x + ax.dir.x * u - ax.dir.y * v, ax.o.y + ax.dir.y * u + ax.dir.x * v, d.z + w));
				}
				o.Add(l);
			}
		}
		return o;
	}
	// a hole's mouth on the surface (design points, z across), to draw it while it's sized
	public static List<(double x, double y, double z)> HoleLoop(BodyDef d, CarveDef c) {
		carve.frame(c, out csg.P3 u, out csg.P3 v, out _);
		var l = new List<(double, double, double)>();
		double ox = c.at.x, oy = c.at.y, oz = d.z + c.atZ;
		if (c.shape == "circle") {
			for (int k = 0; k < 32; k++) {
				double t = Math.PI * 2 * k / 32, a = Math.Cos(t) * c.w / 2, b = Math.Sin(t) * c.h / 2;
				l.Add((ox + u.x * a + v.x * b, oy + u.y * a + v.y * b, oz + u.z * a + v.z * b));
			}
		} else {
			foreach (var (a, b) in new[] { (-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0) }) {
				double A = a * c.w / 2, B = b * c.h / 2;
				l.Add((ox + u.x * A + v.x * B, oy + u.y * A + v.y * B, oz + u.z * A + v.z * B));
			}
		}
		return l;
	}

	// ---------------------------------------------------------------- holes (carvetool.cpp carveAt, snapCarve)
	// A cut straight into the face at (x, y, z) whose outward normal is n (design frame), the shape and size given;
	// depth 0 goes right through. Its entry point lines up (within tolMM) with the part's middle, its other cuts and
	// its corners, else the 0.5 mm grid.
	public static CarveDef Hole(BodyDef d, double x, double y, double z, double nx, double ny, double nz, string shape, double w, double h, double depth, double tolMM, out string what) {
		var c = new CarveDef();
		c.shape = shape; c.w = w; c.h = shape == "circle" ? w : h;
		c.at = new V2(x, y);
		c.atZ = z - d.z;
		c.dx = -nx; c.dy = -ny; c.dz = -nz;   // into the surface
		static double r3(double v) => Math.Abs(v) < 1e-4 ? 0 : v;
		c.dx = r3(c.dx); c.dy = r3(c.dy); c.dz = r3(c.dz);
		c.depth = depth;
		if (d.round) {   // into the end of a round part close to its middle: right on its centre line, so a bore lines up
			var ax = carve.roundAxis(d);
			double l = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
			if (l > 0 && Math.Abs((c.dx * ax.dir.x + c.dy * ax.dir.y) / l) > 0.95) {
				double s = (c.at.x - ax.o.x) * ax.dir.x + (c.at.y - ax.o.y) * ax.dir.y;
				V2 onAxis = new V2(ax.o.x + ax.dir.x * s, ax.o.y + ax.dir.y * s);
				double dd = Math.Sqrt((c.at.x - onAxis.x) * (c.at.x - onAxis.x) + (c.at.y - onAxis.y) * (c.at.y - onAxis.y));
				double off = Math.Sqrt(dd * dd + c.atZ * c.atZ);
				if (off < Math.Max(1.5, ax.R * 0.35)) {
					double sgn = c.dx * ax.dir.x + c.dy * ax.dir.y > 0 ? 1 : -1;
					c.at = onAxis; c.atZ = 0; c.dx = ax.dir.x * sgn; c.dy = ax.dir.y * sgn; c.dz = 0;
				}
			}
		}
		what = SnapHole(d, ref c, tolMM);
		return c;
	}
	static double Coord(CarveDef c, int k) => k == 0 ? c.at.x : k == 1 ? c.at.y : c.atZ;
	static void SetCoord(ref CarveDef c, int k, double v) { if (k == 0) c.at = new V2(v, c.at.y); else if (k == 1) c.at = new V2(c.at.x, v); else c.atZ = v; }
	static string SnapHole(BodyDef b, ref CarveDef c, double tol) {
		double[] dv = { c.dx, c.dy, c.dz };
		double L = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
		if (L < 1e-9) return null;
		string said = null;
		for (int k = 0; k < 3; k++) {
			if (Math.Abs(dv[k] / L) > 0.15) continue;   // (this axis runs into the part, not across the face)
			double v = Coord(c, k), best = v, bd = tol;
			string what = null;
			void Consider(double t, string w) { if (Math.Abs(t - v) < bd) { bd = Math.Abs(t - v); best = t; what = w; } }
			double lo = 1e30, hi = -1e30;
			if (k == 2) { lo = -b.thick / 2; hi = b.thick / 2; }
			else foreach (var p in b.pts) { double q = k == 0 ? p.x : p.y; lo = Math.Min(lo, q); hi = Math.Max(hi, q); }
			if (hi >= lo) Consider((lo + hi) / 2, "the middle");
			if (b.round && k < 2) { var ax = carve.roundAxis(b); if (Math.Abs(k == 0 ? ax.dir.x : ax.dir.y) < 0.2) Consider(k == 0 ? ax.o.x : ax.o.y, "the middle"); }
			foreach (var o in b.carves) Consider(Coord(o, k), "in line with a cut");
			if (k < 2) foreach (var p in b.pts) Consider(k == 0 ? p.x : p.y, "in line with a corner");
			if (what != null) { SetCoord(ref c, k, best); said ??= what; }
			else SetCoord(ref c, k, Math.Round(v / 0.5) * 0.5);
		}
		return said;
	}
	// the hole's size from how far the mouse is from its middle across the face (u and v: the cut's own frame)
	public static void SizeHole(ref CarveDef c, double offX, double offY, double offZ, bool free) {
		carve.frame(c, out csg.P3 u, out csg.P3 v, out _);
		var off = new csg.P3(offX, offY, offZ);
		double du = Math.Abs(csg.dot(off, u)), dvv = Math.Abs(csg.dot(off, v));
		double step = free ? 0.1 : 0.5;
		double Snap(double x) => Math.Max(step, Math.Round(x / step) * step);
		if (c.shape == "circle") c.w = c.h = Snap(2 * Math.Sqrt(du * du + dvv * dvv));
		else { c.w = Snap(2 * du); c.h = Snap(2 * dvv); }
	}
}
