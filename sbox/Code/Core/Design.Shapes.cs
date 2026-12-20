// design.cpp, first half, part 2 (C++ lines 833-1642): shapes (the outline actually used, centroids, circles), the knife,
// mirroring and flipping, splitting and simplifying, the magazine maker, side magazines for the physics, welding, the
// ready-made mechanisms and the mechanism check. Part 1 (cartridges, holds, barrels, names) is Design.cs.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- shapes
	public static void fixShape(BodyDef b) {
		resize(b.rad, b.pts.Count, 0.0);
		resize(b.bulge, b.pts.Count, 0.0);
	}
	// (C++ returns a copy: so does this, always, so a caller can change what it gets)
	public static List<V2> outlineOf(BodyDef b) {
		var P = b.pts;
		int n = P.Count;
		if (n < 3) return copyList(P);
		bool any = false;
		for (int i = 0; i < n; i++) {
			if (i < b.rad.Count && b.rad[i] > 0.01) any = true;
			if (i < b.bulge.Count && Math.Abs(b.bulge[i]) > 0.01) any = true;
		}
		if (!any) return copyList(P);
		var C = new L.Corner[n];
		for (int i = 0; i < n; i++) {
			V2 p = P[i], a = P[(i + n - 1) % n], q = P[(i + 1) % n];
			double r = i < b.rad.Count ? b.rad[i] : 0;
			C[i].t1 = C[i].t2 = p;
			if (r <= 0.01) continue;
			double la = hypot(a.x - p.x, a.y - p.y), lb = hypot(q.x - p.x, q.y - p.y);
			if (la < 1e-6 || lb < 1e-6) continue;
			V2 u1 = new V2((a.x - p.x) / la, (a.y - p.y) / la), u2 = new V2((q.x - p.x) / lb, (q.y - p.y) / lb);
			double ang = Math.Acos(clamp(u1.x * u2.x + u1.y * u2.y, -1.0, 1.0)), half = ang / 2;
			if (half < 1e-3 || half > PI / 2 - 1e-3) continue;
			double t = r / Math.Tan(half), maxT = 0.48 * min(la, lb);
			if (t > maxT) { t = maxT; r = t * Math.Tan(half); }
			V2 bis = new V2(u1.x + u2.x, u1.y + u2.y);
			double bl = hypot(bis.x, bis.y);
			bis = new V2(bis.x / bl, bis.y / bl);
			double d = r / Math.Sin(half);
			C[i] = new L.Corner { t1 = new V2(p.x + u1.x * t, p.y + u1.y * t), t2 = new V2(p.x + u2.x * t, p.y + u2.y * t), c = new V2(p.x + bis.x * d, p.y + bis.y * d), r = r, arc = true };
		}
		var @out = new List<V2>();
		for (int i = 0; i < n; i++) {
			L.Corner c = C[i];
			@out.Add(c.t1);
			if (c.arc) {
				double a0 = Math.Atan2(c.t1.y - c.c.y, c.t1.x - c.c.x), a1 = Math.Atan2(c.t2.y - c.c.y, c.t2.x - c.c.x);
				double da = Math.IEEERemainder(a1 - a0, 2 * PI);
				int m = max(2, (int)Math.Ceiling(Math.Abs(da) / (10 * PI / 180)));
				for (int k = 1; k <= m; k++) { double aa = a0 + da * k / m; @out.Add(new V2(c.c.x + c.r * Math.Cos(aa), c.c.y + c.r * Math.Sin(aa))); }
			}
			// edge to the next corner, optionally bowed
			double s = i < b.bulge.Count ? b.bulge[i] : 0;
			if (Math.Abs(s) > 0.01) {
				V2 st = c.t2, en = C[(i + 1) % n].t1;
				double ex = en.x - st.x, ey = en.y - st.y, len = hypot(ex, ey);
				if (len > 1e-6) {
					V2 nn = new V2(ey / len, -ex / len);
					V2 mid = new V2((st.x + en.x) / 2, (st.y + en.y) / 2);
					if (L.inside(mid.x + nn.x * 0.01 * len, mid.y + nn.y * 0.01 * len, P)) nn = new V2(-nn.x, -nn.y);  // make nn point outward
					double @as = min(Math.Abs(s), len * 0.5);
					double R = (len * len / 4 + @as * @as) / (2 * @as), sg = s > 0 ? 1 : -1;
					double sweep = 2 * Math.Asin(min(1.0, len / (2 * R)));
					int m = max(4, (int)Math.Ceiling(sweep / (8 * PI / 180)));
					for (int k = 1; k < m; k++) {
						double tt = (double)k / m, x = (tt - 0.5) * len, y = Math.Sqrt(max(0.0, R * R - x * x)) - (R - @as);
						@out.Add(new V2(st.x + ex * tt + nn.x * y * sg, st.y + ey * tt + nn.y * y * sg));
					}
				}
			}
		}
		// drop near-duplicate points
		var clean = new List<V2>();
		foreach (var p in @out)
			if (clean.Count == 0 || hypot(p.x - back(clean).x, p.y - back(clean).y) > 0.05) clean.Add(p);
		if (clean.Count > 3 && hypot(clean[0].x - back(clean).x, clean[0].y - back(clean).y) < 0.05) clean.RemoveAt(clean.Count - 1);
		return clean.Count >= 3 ? clean : copyList(P);
	}
	public static V2 centroidOf(BodyDef b) {
		var p = outlineOf(b);
		double a = 0, cx = 0, cy = 0;
		for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) {
			double f = p[j].x * p[i].y - p[i].x * p[j].y;
			a += f; cx += (p[j].x + p[i].x) * f; cy += (p[j].y + p[i].y) * f;
		}
		if (Math.Abs(a) < 1e-12) { V2 s = new V2(); foreach (var q in p) { s.x += q.x; s.y += q.y; } return new V2(s.x / p.Count, s.y / p.Count); }
		a /= 2;
		return new V2(cx / (6 * a), cy / (6 * a));
	}
	public static List<V2> circlePts(V2 c, double r, List<double> bulge) {
		if (bulge != null) L.assign(bulge, 4, r * (1 - Math.Cos(PI / 4)));
		return new List<V2> { new V2(c.x + r, c.y), new V2(c.x, c.y + r), new V2(c.x - r, c.y), new V2(c.x, c.y - r) };
	}

	// ---------------------------------------------------------------- knife, mirror, subdivide
	public static List<BodyDef> splitBody(BodyDef b0, V2 a, V2 c) {
		BodyDef b = b0.Clone();
		fixShape(b);
		bool curved = false;
		foreach (double q in b.bulge) if (Math.Abs(q) > 0.01) curved = true;
		if (curved) {  // bake curved edges into vertices first so the cut keeps their shape
			BodyDef flat = b.Clone();
			flat.pts = outlineOf(b);  // fillets and curves both become real vertices
			L.assign(flat.rad, flat.pts.Count, 0.0); L.assign(flat.bulge, flat.pts.Count, 0.0);
			b = flat;
		}
		var P = new List<L.VR>();
		for (int i = 0; i < b.pts.Count; i++) P.Add(new L.VR(b.pts[i], b.rad[i], b.bulge[i]));
		var pieces = new List<List<L.VR>>();
		L.splitRec(P, a, c, 0, pieces);
		var @out = new List<BodyDef>();
		foreach (var pc in pieces) {
			BodyDef nb = b.Clone();
			nb.pts.Clear(); nb.rad.Clear(); nb.bulge.Clear();
			foreach (var v in pc) {
				nb.pts.Add(new V2(round(v.p.x * 100) / 100, round(v.p.y * 100) / 100));
				nb.rad.Add(v.rad); nb.bulge.Add(v.bulge);
			}
			nb.gen.on = false;
			@out.Add(nb);
		}
		return @out;
	}
	public static double roundAxisAngle(BodyDef b) {
		carve.RoundAxis ax = carve.roundAxis(b);
		return Math.Atan2(ax.dir.y, ax.dir.x) * 180 / PI;
	}
	public static void turnRoundAxis(BodyDef b, double deg) {
		if (!b.round) return;
		L.setRoundAxisAngle(b, roundAxisAngle(b) + deg);
	}
	public static void mirrorBody(BodyDef b, V2 a, V2 c) {
		fixShape(b);
		double dx = c.x - a.x, dy = c.y - a.y, l2 = dx * dx + dy * dy;
		if (l2 < 1e-12) return;
		if (b.round && b.roundAxis != 2) L.setRoundAxisAngle(b, 2 * Math.Atan2(dy, dx) * 180 / PI - roundAxisAngle(b));   // (its axis mirrored too)
		carve.mirrorCarves(b, a, c);
		V2 refl(V2 p) {
			double t = ((p.x - a.x) * dx + (p.y - a.y) * dy) / l2;
			V2 f = new V2(a.x + dx * t, a.y + dy * t);
			return new V2(2 * f.x - p.x, 2 * f.y - p.y);
		}
		int n = b.pts.Count;
		var pts = listOf(n, new V2());
		var rad = listOf(n, 0.0); var bulge = listOf(n, 0.0);
		for (int j = 0; j < n; j++) {  // reflect and reverse so the outline keeps its winding
			pts[j] = refl(b.pts[n - 1 - j]);
			rad[j] = b.rad[n - 1 - j];
			bulge[j] = b.bulge[(2 * n - 2 - j) % n];
		}
		if (depthShaped(b)) {   // the far face, and the depths, go with their corners
			V2 o0 = refl(new V2(0, 0));
			var off = listOf(n, new V2()); var zn = listOf(n, 0.0); var zf = listOf(n, 0.0);
			for (int j = 0; j < n; j++) {
				V2 e = refl(b.depthOff[n - 1 - j]);
				off[j] = new V2(e.x - o0.x, e.y - o0.y);
				zn[j] = b.depthZn[n - 1 - j]; zf[j] = b.depthZf[n - 1 - j];
			}
			b.depthOff = off; b.depthZn = zn; b.depthZf = zf;
		}
		for (int j = 0; j < n; j++) { V2 p = pts[j]; p.x = round(p.x * 100) / 100; p.y = round(p.y * 100) / 100; pts[j] = p; }
		b.pts = pts; b.rad = rad; b.bulge = bulge;
		if (b.depthRef.Count != 0) b.depthRef = copyList(b.pts);
		if (meshShaped(b)) {   // a free 3D mesh: every corner reflected, every face turned round
			for (int k = 0; k < b.mesh.v.Count; k++) { P3d v = b.mesh.v[k]; V2 q = refl(new V2(v.x, v.y)); v.x = q.x; v.y = q.y; b.mesh.v[k] = v; }
			foreach (var f in b.mesh.f) f.Reverse();
			b.meshRef = copyList(b.pts); b.meshRefZ = b.z; b.meshRefThick = b.thick;
		}
		if (b.ctrl != "none") {
			b.ctrlPt = refl(b.ctrlPt);
			V2 d0 = new V2(Math.Cos(b.ctrlDir * PI / 180), Math.Sin(b.ctrlDir * PI / 180)), o = refl(new V2(0, 0)), e = refl(d0);
			b.ctrlDir = Math.Atan2(e.y - o.y, e.x - o.x) * 180 / PI;
		}
		b.gen.on = false;
	}
	public static void flipBody(BodyDef b, bool horizontal) {
		V2 c = centroidOf(b);
		if (horizontal) mirrorBody(b, c, new V2(c.x, c.y + 1));
		else mirrorBody(b, c, new V2(c.x + 1, c.y));
	}
	public static int splitEdge(BodyDef b, int e) {
		fixShape(b);
		int n = b.pts.Count;
		if (n < 2 || e < 0 || e >= n || n >= MAX_CORNERS) return -1;
		V2 p = b.pts[e], q = b.pts[(e + 1) % n];
		double ex = q.x - p.x, ey = q.y - p.y, len = hypot(ex, ey);
		V2 mid = new V2((p.x + q.x) / 2, (p.y + q.y) / 2);
		double s = b.bulge[e], s2 = 0;
		if (Math.Abs(s) > 0.01 && len > 1e-6) {  // a bowed edge: the new corner goes on the curve, and each half keeps the same arc
			V2 nn = new V2(ey / len, -ex / len);
			if (L.inside(mid.x + nn.x * 0.01 * len, mid.y + nn.y * 0.01 * len, b.pts)) nn = new V2(-nn.x, -nn.y);  // outward, as outlineOf does
			double @as = min(Math.Abs(s), len * 0.5), c = len / 2;
			double R = (c * c + @as * @as) / (2 * @as), c2 = Math.Sqrt(c * c + @as * @as) / 2;
			s2 = (R - Math.Sqrt(max(0.0, R * R - c2 * c2))) * (s > 0 ? 1 : -1);
			mid = new V2(mid.x + nn.x * @as * (s > 0 ? 1 : -1), mid.y + nn.y * @as * (s > 0 ? 1 : -1));
		}
		mid = new V2(round(mid.x * 100) / 100, round(mid.y * 100) / 100);
		b.pts.Insert(e + 1, mid);
		b.rad.Insert(e + 1, 0.0);
		b.bulge[e] = s2;
		b.bulge.Insert(e + 1, s2);
		return e + 1;
	}
	public static void simplifyBody(BodyDef b, int maxCorners = MAX_CORNERS) {
		fixShape(b);
		while (b.pts.Count > max(3, maxCorners)) {
			int n = b.pts.Count, best = 0;
			double ba = 1e300;
			for (int i = 0; i < n; i++) {  // the corner whose triangle with its neighbours is smallest
				V2 a = b.pts[(i + n - 1) % n], p = b.pts[i], c = b.pts[(i + 1) % n];
				double ar = Math.Abs((p.x - a.x) * (c.y - a.y) - (p.y - a.y) * (c.x - a.x)) + b.rad[i] * b.rad[i];
				if (ar < ba) { ba = ar; best = i; }
			}
			int prev = (best + n - 1) % n;
			b.bulge[prev] = (b.bulge[prev] + b.bulge[best]) / 2;
			b.pts.RemoveAt(best); b.rad.RemoveAt(best); b.bulge.RemoveAt(best);
		}
	}
	public static int subdivideBody(BodyDef b) {
		fixShape(b);
		int n = b.pts.Count, room = max(0, MAX_CORNERS - n);
		var order = new List<int>(n);
		for (int i = 0; i < n; i++) order.Add(i);
		double len(int i) { V2 p = b.pts[i], q = b.pts[(i + 1) % n]; return hypot(q.x - p.x, q.y - p.y); }
		order = order.OrderByDescending(i => len(i)).ToList();   // (std::stable_sort, longest first; ties keep their order)
		resize(order, min(n, room));                 // the longest edges, if they can't all be split
		order.Sort((x, y) => y.CompareTo(x));        // from the end, so earlier indices stay put
		int made = 0;
		foreach (int e in order) if (splitEdge(b, e) >= 0) made++;
		return made;
	}

	// ---------------------------------------------------------------- magazine maker
	public static V2 magCentre(MagGen g, double s) => magCentre(g, s, out _);
	public static V2 magCentre(MagGen g, double s, out double phiDeg) {
		V2 p = g.top;
		int N = 40;
		double H = g.H > 1 ? g.H : 1, du = s / N;
		double phi = g.angle;
		for (int k = 0; k < N; k++) {
			double u = (k + 0.5) * du;
			phi = g.angle + g.curve * (u / H);
			p.x += Math.Sin(phi * PI / 180) * du;
			p.y += Math.Cos(phi * PI / 180) * du;
		}
		phiDeg = g.angle + g.curve * (s / H);
		return p;
	}
	public static List<V2> autoRoundPath(BodyDef b, Cartridge c) {
		double dia = c.headDia() * 1.02;
		MagGen g = b.gen;
		if (g.on && g.side == 0) {   // down the fitted magazine's middle, from the top round to the last
			double s0 = 3 + dia / 2, s1 = max(s0 + dia, g.H - 17);
			int n = Math.Abs(g.curve) > 3 ? 6 : 1;
			var p = new List<V2>();
			for (int k = 0; k <= n; k++) {
				V2 q = magCentre(g, s0 + (s1 - s0) * k / n);
				p.Add(new V2(round(q.x * 100) / 100, round(q.y * 100) / 100));
			}
			return p;
		}
		if (g.on) return new List<V2>();   // (across the gun: not in the side view)
		// a magazine you drew: the top round just under its top, the rest below it
		var o = outlineOf(b);
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
		if (x0 > x1) return new List<V2>();
		V2 top = new V2((x0 + x1) / 2, y0 + 1.5 + c.headDia() / 2);
		return new List<V2> { top, new V2(top.x, max(top.y + dia, y1 - 2)) };
	}
	public static void freezeMagazine(BodyDef b, Cartridge c) {
		if (!b.gen.on || b.gen.byHand) return;
		if (b.roundPath.Count < 2) { var p = autoRoundPath(b, c); if (p.Count >= 2) b.roundPath = p; }
		b.gen.byHand = true;
	}
	public static void generateMagazine(Design D, int bi) {
		if (bi < 0 || bi >= D.bodies.Count) return;
		BodyDef b = D.bodies[bi];
		MagGen g = b.gen;
		Cartridge c = D.breech.cart;
		if (g.on && g.byHand) { b.magCap = clamp(b.magCap, 1, 250); g.pts0 = copyList(b.pts); return; }   // shaped by hand: left as it is
		int wi = -1;
		for (int i = 0; i < D.joints.Count; i++) if (D.joints[i].type == "magwell" && D.joints[i].a == b.id) wi = i;
		bool wasOn = g.on;
		if (!g.on) {  // first time: keep the top of the existing part where it is
			var o = outlineOf(b);
			double x0 = 1e9, x1 = -1e9, y0 = 1e9;
			foreach (var p in o) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); }
			g.top = new V2((x0 + x1) / 2, y0);
			g.on = true;
		}
		if (wi >= 0 && D.joints[wi].path.Count >= 2) {  // it follows the well's tilt, but never turns itself over: which way
			JointDef jw = D.joints[wi];                    // up it goes is set by the Well angle (a top magazine: 180)
			double pa = Math.Atan2(back(jw.path).x - jw.path[0].x, back(jw.path).y - jw.path[0].y) * 180 / PI;
			if (!wasOn || Math.Abs(Math.IEEERemainder(pa - g.angle, 360.0)) <= 90) g.angle = pa;
		}
		b.magCap = clamp(b.magCap, 1, 250);
		double dia = c.headDia() * 1.02;
		double pitch = g.stack == 2 ? dia * 0.56 : dia * 0.98;
		double stackH = g.stack == 2 ? b.magCap * pitch + dia * 0.5 : b.magCap * pitch;
		g.H = max(10.0, 3 + stackH + 12 + 5 + g.extraH);  // lips, rounds, follower and spring, floorplate
		g.W = max(c.oal * 0.5, c.oal + 2 * g.wall + 3 + g.extraW);
		if (g.side != 0) {   // across the gun: the side view sees only its mouth, a box round the top round
			double yc = g.top.y + 3 + dia / 2, half = dia * (g.stack == 2 ? 0.9 : 0.55) + g.wall;
			double x0 = g.top.x - g.W / 2, x1 = g.top.x + g.W / 2;
			b.pts = new List<V2> { new V2(x0, yc - half), new V2(x1, yc - half), new V2(x1, yc + half), new V2(x0, yc + half) };
			for (int k = 0; k < b.pts.Count; k++) { V2 q = b.pts[k]; q.x = round(q.x * 100) / 100; q.y = round(q.y * 100) / 100; b.pts[k] = q; }
			L.assign(b.rad, 4, 1.0);
			L.assign(b.bulge, 4, 0.0);
			b.mass = round(45 + 0.35 * g.H);
			b.thick = round(g.H);
			b.z = (g.side > 0 ? 1 : -1) * (dia / 2 + 0.5 + b.thick / 2);   // its mouth right beside the top round
			b.magazine = true;
			b.ghost = true;
			g.pts0 = copyList(b.pts);
			if (b.magFixed) {
				if (wi >= 0) D.joints.RemoveAt(wi);
				return;
			}
			// the well holds it in the side view; it slides in and out across the gun (the simulation does that part)
			V2 p0 = new V2(g.top.x, g.top.y + 10);
			if (wi < 0) {
				var jn = new JointDef(); jn.type = "magwell"; jn.a = b.id; jn.b = "world";
				for (int i = D.bodies.Count - 1; i >= 0; i--)
					if (D.bodies[i].@fixed && L.inside(g.top.x, g.top.y + 2, outlineOf(D.bodies[i]))) { jn.b = D.bodies[i].id; break; }
				if (jn.b == "world") foreach (var o in D.bodies) if (o.@fixed) { jn.b = o.id; break; }
				D.joints.Add(jn);
				wi = D.joints.Count - 1;
			}
			JointDef j0 = D.joints[wi];
			j0.p = p0;
			j0.path = new List<V2> { p0, new V2(p0.x, p0.y + 1) };
			j0.pathAng = new List<double> { 0.0, 0.0 };
			return;
		}
		int N = max(4, (int)Math.Ceiling(Math.Abs(g.curve) / 6) + 4);
		var rear = new List<V2>(); var front = new List<V2>();
		for (int k = 0; k <= N; k++) {
			double s = g.H * k / N, phi;
			V2 m = magCentre(g, s, out phi);
			V2 nrm = new V2(Math.Cos(phi * PI / 180), -Math.Sin(phi * PI / 180));  // points forward
			rear.Add(new V2(m.x - nrm.x * g.W / 2, m.y - nrm.y * g.W / 2));
			front.Add(new V2(m.x + nrm.x * g.W / 2, m.y + nrm.y * g.W / 2));
		}
		b.pts.Clear();
		foreach (var p in rear) b.pts.Add(p);
		for (int k = N; k >= 0; k--) b.pts.Add(front[k]);
		for (int k = 0; k < b.pts.Count; k++) { V2 p = b.pts[k]; p.x = round(p.x * 100) / 100; p.y = round(p.y * 100) / 100; b.pts[k] = p; }
		L.assign(b.rad, b.pts.Count, 0.0);
		L.assign(b.bulge, b.pts.Count, 0.0);
		b.rad[N] = 2.5; b.rad[N + 1] = 2.5;  // rounded floorplate corners
		b.mass = round(45 + 0.35 * g.H);
		b.thick = round(max(12.0, c.headDia() * (g.stack == 2 ? 1.75 : 1.15) + 2));
		b.magazine = true;
		b.ghost = true;
		g.pts0 = copyList(b.pts);
		if (b.magFixed) {   // built in: no well to slide along
			if (wi >= 0) D.joints.RemoveAt(wi);
			return;
		}
		// the well: straight, along the top of the magazine, long enough for it to drop clear
		double a = g.angle * PI / 180;
		V2 d0 = new V2(Math.Sin(a), Math.Cos(a));
		V2 pw = new V2(g.top.x + d0.x * 10, g.top.y + d0.y * 10);
		double travel = g.H + 6;
		if (wi < 0) {
			var jn = new JointDef(); jn.type = "magwell"; jn.a = b.id; jn.b = "world";
			for (int i = D.bodies.Count - 1; i >= 0; i--)
				if (D.bodies[i].@fixed && L.inside(g.top.x, g.top.y + 2, outlineOf(D.bodies[i]))) { jn.b = D.bodies[i].id; break; }
			if (jn.b == "world") foreach (var o in D.bodies) if (o.@fixed) { jn.b = o.id; break; }
			D.joints.Add(jn);
			wi = D.joints.Count - 1;
		}
		JointDef j = D.joints[wi];
		if (j.path.Count > 2) {   // a shaped insertion path (bends, rock-in): keep its shape, moved to the new seat
			double dx = pw.x - j.path[0].x, dy = pw.y - j.path[0].y;
			for (int k = 0; k < j.path.Count; k++) { V2 q = j.path[k]; q.x += dx; q.y += dy; j.path[k] = q; }
			j.p = pw;
			return;
		}
		j.p = pw;
		j.path = new List<V2> { pw, new V2(pw.x + d0.x * travel, pw.y + d0.y * travel) };
		if (j.pathAng.Count != 2) resize(j.pathAng, 2, 0.0);   // (a tilt at the mouth is kept)
	}


	public static int magSideOf(BodyDef b) {
		if (!b.magazine) return 0;
		if (b.sideways != 0) return b.sideways > 0 ? 1 : -1;
		if (b.gen.on && b.gen.side != 0) return b.gen.side > 0 ? 1 : -1;
		return 0;
	}
	public static void sideMagsForSim(Design D) {
		Cartridge c = D.breech.cart;
		for (int i = 0; i < D.bodies.Count; i++) {
			BodyDef b = D.bodies[i];
			if (!b.magazine || b.sideways == 0) continue;
			V2 mid = new V2(), f = new V2();
			if (!magMouth(D, b, ref mid, ref f)) continue;
			int side = b.sideways > 0 ? 1 : -1;
			double dia = c.headDia() * 1.02;
			// as drawn: how far along the bore it spans, and how far from the top round's line it reaches (that's how
			// far it sticks out once swung)
			V2 n = new V2(-f.y, f.x);
			double p0 = 1e9, p1 = -1e9, reach = 0;
			var outline = outlineOf(b);
			foreach (var q in outline) {
				double s = (q.x - mid.x) * f.x + (q.y - mid.y) * f.y, t = (q.x - mid.x) * n.x + (q.y - mid.y) * n.y;
				p0 = min(p0, s); p1 = max(p1, s); reach = max(reach, Math.Abs(t));
			}
			if (p1 - p0 < c.oal * 0.5) { p0 = -c.oal / 2 - 2; p1 = c.oal / 2 + 2; }
			if (b.mass <= 0) b.mass = max(1.0, Math.Abs(L.areaOf(outline)) * max(1.0, b.thick) * densityOf(b) * 1000);   // (its weight as drawn)
			int stack = magStackOf(b);
			double half = dia * (stack == 2 ? 0.9 : 0.55) + 1.2;
			// only its mouth in the side view: a box round the top round
			b.pts = new List<V2> { new V2(mid.x + f.x * p0 - n.x * half, mid.y + f.y * p0 - n.y * half), new V2(mid.x + f.x * p1 - n.x * half, mid.y + f.y * p1 - n.y * half),
			                       new V2(mid.x + f.x * p1 + n.x * half, mid.y + f.y * p1 + n.y * half), new V2(mid.x + f.x * p0 + n.x * half, mid.y + f.y * p0 + n.y * half) };
			if (L.areaOf(b.pts) < 0) b.pts.Reverse();
			L.assign(b.rad, 4, 0.0); L.assign(b.bulge, 4, 0.0);
			b.carves.Clear(); b.mesh = new MeshDef(); b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); b.hollow.on = false;
			b.round = false; b.tiltX = b.tiltY = 0;
			b.thick = max(10.0, reach - dia / 2 - 0.5);
			b.z = side * (dia / 2 + 0.5 + b.thick / 2);
			b.roundPath.Clear(); b.roundSet = b.feedSet = false;
			b.gen.on = true; b.gen.byHand = false; b.gen.side = side; b.gen.stack = stack;
			b.gen.top = new V2(mid.x, mid.y - 3 - dia / 2 + b.lipHeight);   // (where the side magazine's lips put the top round's middle)
			b.ghost = true;
			b.sideways = 0;
			for (int k = 0; k < D.joints.Count; k++) {
				JointDef j = D.joints[k];
				if (j.type != "magwell" || j.a != b.id) continue;
				if (b.magFixed) { D.joints.RemoveAt(k); break; }
				V2 p = new V2(b.gen.top.x, b.gen.top.y + 10);   // the well holds it at the mouth; it slides out across the gun
				j.p = p; j.path = new List<V2> { p, new V2(p.x, p.y + 1) }; j.pathAng = new List<double> { 0.0, 0.0 };
				break;
			}
		}
	}

	// ---------------------------------------------------------------- welding: parts that are one piece
	public static List<int> weldedWith(Design d, int i) {
		var @out = new List<int>();
		if (i < 0 || i >= d.bodies.Count) return @out;
		if (empty(d.bodies[i].weld)) return new List<int> { i };
		for (int k = 0; k < d.bodies.Count; k++) if (d.bodies[k].weld == d.bodies[i].weld) @out.Add(k);
		return @out;
	}

	public static List<string> addMechanism(Design d, string kind, V2 at) {
		var made = new List<string>();
		string uid(string @base) {
			for (int n = 1; ; n++) { string id = @base + toStr(n); if (d.bodyIndex(id) < 0) return id; }
		}
		string frame = "world";
		for (int i = d.bodies.Count - 1; i >= 0; i--) if (d.bodies[i].@fixed && L.mpInPoly(outlineOf(d.bodies[i]), at)) { frame = d.bodies[i].id; break; }
		if (frame == "world") foreach (var b in d.bodies) if (b.@fixed) { frame = b.id; break; }
		string part(string name, List<V2> pts, string color, double thick = 6) {
			var b = new BodyDef();
			b.id = uid("mech"); b.name = name; b.pts = copyList(pts); b.color = color; b.thick = thick; b.layer = "none";
			L.assign(b.rad, pts.Count, 0.0); L.assign(b.bulge, pts.Count, 0.0);
			d.bodies.Add(b); made.Add(b.id);
			return b.id;
		}
		List<V2> bar(V2 a, V2 b, double w) {   // a bar from a to b, w wide, its ends past the pins by half its width
			double dx = b.x - a.x, dy = b.y - a.y, l = hypot(dx, dy);
			if (l < 1e-9) { dx = 1; dy = 0; l = 1; }
			double ux = dx / l, uy = dy / l, nx = -uy * w / 2, ny = ux * w / 2, e = w / 2;
			V2 a2 = new V2(a.x - ux * e, a.y - uy * e), b2 = new V2(b.x + ux * e, b.y + uy * e);
			return new List<V2> { new V2(a2.x + nx, a2.y + ny), new V2(b2.x + nx, b2.y + ny), new V2(b2.x - nx, b2.y - ny), new V2(a2.x - nx, a2.y - ny) };
		}
		List<V2> box(V2 c, double w, double h) => new List<V2> { new V2(c.x - w / 2, c.y - h / 2), new V2(c.x + w / 2, c.y - h / 2), new V2(c.x + w / 2, c.y + h / 2), new V2(c.x - w / 2, c.y + h / 2) };
		void pin(string a, string b, V2 p) { var j = new JointDef(); j.type = "pin"; j.a = a; j.b = b; j.p = p; d.joints.Add(j); }
		void track(string rider, string holder, V2 p, V2 to) { var j = new JointDef(); j.type = "track"; j.a = rider; j.b = holder; j.p = p; j.path = new List<V2> { p, to }; j.lockRot = true; d.joints.Add(j); }
		void spring(string a, string b, V2 pa, V2 pb, double rest, double k) {
			var j = new JointDef(); j.type = "spring"; j.a = a; j.b = b; j.pa = pa; j.pb = pb; j.rest = rest; j.k = k; j.kind = "coil"; j.coilDia = 5; j.wire = 0.7; j.turns = 6;
			d.joints.Add(j);
		}
		if (kind == "toggle") {
			V2 p0 = new V2(at.x - 35, at.y), p1 = new V2(at.x, at.y - 3), p2 = new V2(at.x + 35, at.y);
			string l1 = part("Toggle link (rear)", bar(p0, p1, 9), "#6b7280");
			string l2 = part("Toggle link (front)", bar(p1, p2, 9), "#7b8594");
			V2 bc = new V2(p2.x + 16, p2.y);
			string bolt = part("Toggle bolt", box(bc, 32, 16), "#4b5563", 10);
			pin(l1, frame, p0); pin(l1, l2, p1); pin(l2, bolt, p2);
			track(bolt, frame, bc, new V2(bc.x - 30, bc.y));
			// a coil from under the bolt's back to the frame behind the rear pin, a little squeezed: it pushes the bolt home
			V2 sa = new V2(bc.x - 16, bc.y + 6), sb = new V2(p0.x - 10, bc.y + 6);
			spring(bolt, frame, sa, sb, Math.Abs(sa.x - sb.x) + 8, 0.6);
		} else if (kind == "lever") {
			string lv = part("Lever", bar(new V2(at.x - 35, at.y), new V2(at.x + 35, at.y), 8), "#6b7280");
			pin(lv, frame, at);
			// under its front end, at its drawn length: the lever rests level, and pressing that end down squeezes it
			spring(lv, frame, new V2(at.x + 28, at.y + 4), new V2(at.x + 28, at.y + 20), 16, 0.4);
		} else if (kind == "cam") {
			V2 sc = at;   // the slide, with a slot running back and up; the follower rides in it and in an upright slot in the frame
			string sl = part("Cam slide", box(sc, 56, 14), "#4b5563", 10);
			V2 fp = new V2(sc.x + 14, sc.y - 2);
			string fo = part("Cam follower", box(new V2(fp.x, fp.y - 10), 10, 20), "#7b8594", 8);
			track(sl, frame, sc, new V2(sc.x - 30, sc.y));
			track(fo, sl, fp, new V2(fp.x + 30, fp.y - 12));   // (the slot in the slide: as it goes back, the follower climbs it)
			track(fo, frame, fp, new V2(fp.x, fp.y - 12));     // (straight up in the frame)
			spring(sl, frame, new V2(sc.x - 28, sc.y), new V2(sc.x - 46, sc.y), 22, 0.5);
		}
		return made;
	}

	public static List<MechProblem> mechanismProblems(Design d) {
		var @out = new List<MechProblem>();
		if (d.energy.on) return @out;   // (an energy weapon's parts are all held still)
		int n = d.bodies.Count;
		// pieces: each part's welded piece, named by its first part
		var piece = new int[n];
		for (int i = 0; i < n; i++) piece[i] = -1;
		for (int i = 0; i < n; i++) if (piece[i] < 0) foreach (int k in weldedWith(d, i)) piece[k] = i;
		for (bool again = true; again;) {   // (weld joints join pieces too, as in older blueprints)
			again = false;
			foreach (var j in d.joints) {
				if (j.type != "weld") continue;
				int a = d.bodyIndex(j.a), b = d.bodyIndex(j.b);
				if (a < 0 || b < 0 || piece[a] == piece[b]) continue;
				int from = max(piece[a], piece[b]), to = min(piece[a], piece[b]);
				for (int i = 0; i < n; i++) if (piece[i] == from) piece[i] = to;
				again = true;
			}
		}
		int pieceOf(string id) { int k = d.bodyIndex(id); return k >= 0 ? piece[k] : -1; }   // -1: the ground
		bool fixedPiece(int p) { if (p < 0) return true; for (int i = 0; i < n; i++) if (piece[i] == p && d.bodies[i].@fixed) return true; return false; }
		string name(int i) => empty(d.bodies[i].name) ? d.bodies[i].id : d.bodies[i].name;
		string pname(int p) => p < 0 ? "the ground" : name(p);
		bool solidOk(BodyDef b) => !b.magazine && b.layer != "none" && !b.ghost;
		// 1. moving pieces held by nothing (or only by a spring)
		for (int p = 0; p < n; p++) {
			if (piece[p] != p || fixedPiece(p)) continue;
			bool mag = false;
			for (int i = 0; i < n; i++) if (piece[i] == p && d.bodies[i].magazine) mag = true;
			if (mag) continue;
			int held = 0, springs = 0;
			foreach (var j in d.joints) {
				if (j.type == "weld") continue;
				bool on = false;
				foreach (var id in jointParts(j)) if (pieceOf(id) == p) on = true;
				if (j.type == "latch" && pieceOf(j.rel) == p) continue;
				if (!on) continue;
				if (j.type == "spring") springs++; else held++;
			}
			if (held == 0) {
				// held by its shape? (a tilting barrel rides in its slide with no pin or track): any of its corners or its middle
				// inside another solid part, or another's inside it, and they share a layer
				string rests = "";
				for (int i = 0; i < n && empty(rests); i++) {
					if (piece[i] != p || !solidOk(d.bodies[i])) continue;
					var oi = outlineOf(d.bodies[i]);
					for (int k = 0; k < n && empty(rests); k++) {
						if (piece[k] == p || !solidOk(d.bodies[k]) || d.bodies[k].layer != d.bodies[i].layer) continue;
						var ok = outlineOf(d.bodies[k]);
						if (oi.Count < 3 || ok.Count < 3) continue;
						bool touch = L.mpInPoly(ok, centroidOf(d.bodies[i])) || L.mpInPoly(oi, centroidOf(d.bodies[k]));
						foreach (var q in oi) if (!touch && (L.mpInPoly(ok, q) || L.mpEdgeDist(ok, q) < 0.3)) touch = true;
						foreach (var q in ok) if (!touch && L.mpInPoly(oi, q)) touch = true;
						if (touch) rests = name(k);
					}
				}
				var m = new MechProblem(); m.part = p; m.serious = empty(rests);
				if (!empty(rests)) {
					m.text = name(p) + " has no pin or track: only its shape against " + rests + " holds it. Fine if it's meant to ride there (like a tilting barrel); try it in Wiggle.";
					@out.Add(m);
					continue;
				}
				m.text = springs != 0 ? name(p) + " is only held by a spring: it will swing about. Give it a track or a pin."
				                      : name(p) + " can move but nothing holds it: it will fall. Give it a track or a pin, or make it part of the frame.";
				@out.Add(m);
			}
		}
		// 2. pins and tracks, joint by joint
		for (int ji = 0; ji < d.joints.Count; ji++) {
			JointDef j = d.joints[ji];
			if (j.type == "pin") {
				foreach (var id in jointParts(j)) {
					int k = d.bodyIndex(id);
					if (k < 0) continue;
					var o = outlineOf(d.bodies[k]);
					if (o.Count >= 3 && !L.mpInPoly(o, j.p) && L.mpEdgeDist(o, j.p) > 0.5) {
						var m = new MechProblem(); m.joint = ji; m.part = k;
						m.text = "A pin sits outside " + name(k) + " (" + toStr((int)lround(L.mpEdgeDist(o, j.p))) +
						         " mm away): it holds it like an invisible arm. Drag the pin's dot onto the part.";
						@out.Add(m);
					}
				}
			} else if (j.type == "track" && j.path.Count >= 2) {
				double m0 = 1e18;
				for (int k = 1; k < j.path.Count; k++) m0 = min(m0, L.mpSegDist(j.p, j.path[k - 1], j.path[k]));
				int ka = d.bodyIndex(j.a);
				if (m0 > 0.5) {
					var m = new MechProblem(); m.joint = ji; m.part = ka; m.serious = m0 > 3;
					m.text = (ka >= 0 ? name(ka) : "A part") + "'s slot doesn't start where it is (" + toStr((int)lround(m0)) +
					         " mm off): it will jump onto it. Drag the slot's dots to its dot.";
					@out.Add(m);
				}
				int pa = pieceOf(j.a), pb = pieceOf(j.b);
				if (ka >= 0 && fixedPiece(pa) && !fixedPiece(pb)) {
					var m = new MechProblem(); m.joint = ji; m.part = d.bodyIndex(j.b); m.serious = true;
					m.text = "The frame rides in a slot in " + pname(pb) + ", so " + pname(pb) + " moves the opposite way along it from how it's drawn. Pick the track: Make the moving part the rider.";
					@out.Add(m);
				}
			}
		}
		// 3. a piece held to the same other piece twice
		var holds = new List<L.Hold>();
		for (int ji = 0; ji < d.joints.Count; ji++) {
			JointDef j = d.joints[ji];
			if (j.type != "pin" && j.type != "track") continue;
			var parts = jointParts(j);
			if (j.type == "track") parts = new List<string> { j.a, j.b };
			if (j.b == "world") parts.Add("world");
			for (int x = 0; x < parts.Count; x++)
				for (int y = x + 1; y < parts.Count; y++) {
					int a = parts[x] == "world" ? -1 : pieceOf(parts[x]), b = parts[y] == "world" ? -1 : pieceOf(parts[y]);
					if (a == b) continue;
					if (j.type == "pin" && x > 0 && y > 0) continue;   // (further parts each hang on the first)
					holds.Add(new L.Hold { a = min(a, b), b = max(a, b), ji = ji, pin = j.type == "pin", p = j.p });
				}
		}
		for (int x = 0; x < holds.Count; x++)
			for (int y = x + 1; y < holds.Count; y++) {
				L.Hold h = holds[x], g = holds[y];
				if (h.a != g.a || h.b != g.b || h.ji == g.ji) continue;
				if (fixedPiece(h.a) && fixedPiece(h.b)) continue;
				var m = new MechProblem(); m.joint = g.ji; m.serious = true;
				m.part = h.b >= 0 && !fixedPiece(h.b) ? h.b : h.a;
				if (h.pin && g.pin) {
					if (hypot(h.p.x - g.p.x, h.p.y - g.p.y) < 0.3) continue;   // (the same spot: one pin drawn twice)
					m.text = pname(h.a) + " and " + pname(h.b) + " are pinned together at two spots: they can't turn, and the pins fight. Take one off, or weld them.";
				} else if (h.pin != g.pin) {
					m.text = pname(h.a) + " and " + pname(h.b) + " are pinned and slide in each other: the pin stops the slide. Take one off.";
				} else {
					m.text = pname(h.a) + " slides in " + pname(h.b) + " on two tracks: unless they run exactly together they fight. Take one off.";
				}
				@out.Add(m);
			}
		// 4. moving parts drawn into other parts they aren't joined to (they push apart and shake from the start)
		bool plain(BodyDef b) => b.carves.Count == 0 && !b.hollow.on && b.mesh.v.Count == 0 && !b.round && b.depthZn.Count == 0 && b.tiltX == 0 && b.tiltY == 0;
		bool layersMeet(string x, string y) { foreach (char c in x) if (c >= 'A' && c <= 'C' && y.IndexOf(c) >= 0) return true; return false; }
		var joined = new HashSet<(int, int)>();
		foreach (var j in d.joints) {
			var ps = jointParts(j);
			foreach (var u in ps) foreach (var v in ps) { int a = pieceOf(u), b = pieceOf(v); if (a >= 0 && b >= 0) joined.Add((a, b)); }
		}
		int rubs = 0;
		for (int i = 0; i < n && rubs < 6; i++)
			for (int k = i + 1; k < n && rubs < 6; k++) {
				BodyDef A = d.bodies[i], B = d.bodies[k];
				if (piece[i] == piece[k] || (fixedPiece(piece[i]) && fixedPiece(piece[k]))) continue;
				if (!solidOk(A) || !solidOk(B) || !plain(A) || !plain(B) || !layersMeet(A.layer, B.layer)) continue;
				if (Math.Abs(A.z - B.z) >= (A.thick + B.thick) / 2 - 0.05) continue;
				if (joined.Contains((piece[i], piece[k]))) continue;
				var oa = outlineOf(A); var ob = outlineOf(B);
				if (oa.Count < 3 || ob.Count < 3) continue;
				double deep = 0;
				foreach (var q in oa) if (L.mpInPoly(ob, q)) deep = max(deep, L.mpEdgeDist(ob, q));
				foreach (var q in ob) if (L.mpInPoly(oa, q)) deep = max(deep, L.mpEdgeDist(oa, q));
				if (deep < 0.3) continue;
				var m = new MechProblem(); m.part = fixedPiece(piece[i]) ? k : i; m.serious = deep > 1;
				string buf = sprintf("%.1f", deep);
				m.text = name(i) + " and " + name(k) + " are drawn " + buf + " mm into each other: they push apart and shake. Move one, thin one, or put one on layer none.";
				@out.Add(m); rubs++;
			}
		return @out;
	}

	public static List<string> jointParts(JointDef j) {
		var r = new List<string>();
		foreach (string id in new[] { j.a, j.b }) if (!empty(id) && id != "world") r.Add(id);
		if (j.type == "pin") foreach (var m in j.more) if (!empty(m) && m != "world") r.Add(m);
		return r;
	}

	public static void dropPartJoints(Design d, string id) {
		foreach (var j in d.joints) {
			if (j.type != "pin" || j.more.Count == 0) continue;
			j.more.RemoveAll(m => m == id);
			if (j.more.Count == 0) continue;
			if (j.a == id) { j.a = j.more[0]; j.more.RemoveAt(0); }
			else if (j.b == id) { j.b = j.more[0]; j.more.RemoveAt(0); }
		}
		d.joints.RemoveAll(j => j.a == id || j.b == id || j.rel == id);
	}

	public static void weldParts(Design d, string a, string b) {
		int ia = d.bodyIndex(a), ib = d.bodyIndex(b);
		if (ia < 0 || ib < 0 || ia == ib) return;
		string tag = !empty(d.bodies[ia].weld) ? d.bodies[ia].weld : !empty(d.bodies[ib].weld) ? d.bodies[ib].weld : "w-" + d.bodies[ia].id;
		string other = d.bodies[ib].weld;
		foreach (var x in d.bodies) if (!empty(other) && x.weld == other) x.weld = tag;  // b's whole piece joins
		d.bodies[ia].weld = tag; d.bodies[ib].weld = tag;
	}
	public static void unweld(Design d, string id) {
		int i = d.bodyIndex(id);
		if (i < 0 || empty(d.bodies[i].weld)) return;
		string tag = d.bodies[i].weld;
		d.bodies[i].weld = "";
		var rest = new List<int>();
		for (int k = 0; k < d.bodies.Count; k++) if (d.bodies[k].weld == tag) rest.Add(k);
		if (rest.Count == 1) d.bodies[rest[0]].weld = "";  // one part left on its own: not welded to anything
	}
	public static void weldJointsToTags(Design d) {
		var keep = new List<JointDef>();
		foreach (var j in d.joints) {
			if (j.type != "weld") { keep.Add(j); continue; }
			int ia = d.bodyIndex(j.a), ib = d.bodyIndex(j.b);
			if (ia >= 0 && (j.b == "world" || empty(j.b))) d.bodies[ia].@fixed = true;  // welded to the ground: it doesn't move
			else if (ib >= 0 && j.a == "world") d.bodies[ib].@fixed = true;
			else if (ia >= 0 && ib >= 0) weldParts(d, j.a, j.b);
		}
		d.joints = keep;
	}
}

file static class L {
	// ---- shapes
	public static bool inside(double x, double y, List<V2> p) {
		bool c = false;
		for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) {
			double xi = p[i].x, yi = p[i].y, xj = p[j].x, yj = p[j].y;
			if (((yi > y) != (yj > y)) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) c = !c;
		}
		return c;
	}
	public struct Corner { public V2 t1, t2, c; public double r; public bool arc; }   // (r 0, arc false by default, as in C++)
	// vector::assign(n, v): the same list, its contents replaced
	public static void assign<T>(List<T> l, int n, T v) { l.Clear(); for (int i = 0; i < n; i++) l.Add(v); }

	// ---- the knife
	public struct VR { public V2 p; public double rad, bulge; public VR(V2 p, double rad, double bulge) { this.p = p; this.rad = rad; this.bulge = bulge; } }  // a vertex with its corner radius and the curve of the edge after it
	public struct Hit { public double t; public int e; public V2 p; public Hit(double t, int e, V2 p) { this.t = t; this.e = e; this.p = p; } }
	public static double distToBoundary(V2 q, List<VR> P) {
		double best = 1e18;
		for (int i = 0; i < P.Count; i++) {
			V2 a = P[i].p, b = P[(i + 1) % P.Count].p;
			double dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy;
			double t = l > 0 ? clamp(((q.x - a.x) * dx + (q.y - a.y) * dy) / l, 0.0, 1.0) : 0;
			best = min(best, hypot(q.x - a.x - t * dx, q.y - a.y - t * dy));
		}
		return best;
	}
	public static void splitRec(List<VR> P, V2 a, V2 c, int depth, List<List<VR>> @out) {
		int n = P.Count;
		var hits = new List<Hit>();
		double sx = c.x - a.x, sy = c.y - a.y;
		for (int i = 0; i < n && depth < 10; i++) {
			V2 p = P[i].p, q = P[(i + 1) % n].p;
			double ex = q.x - p.x, ey = q.y - p.y, den = sx * ey - sy * ex;
			if (Math.Abs(den) < 1e-12) continue;
			double t = ((p.x - a.x) * ey - (p.y - a.y) * ex) / den, u = ((p.x - a.x) * sy - (p.y - a.y) * sx) / den;
			if (t < -1e-9 || t > 1 + 1e-9 || u < -1e-9 || u >= 1 - 1e-9) continue;
			hits.Add(new Hit(t, i, new V2(a.x + sx * t, a.y + sy * t)));
		}
		// (std::sort: with these few hits libstdc++ sorts by insertion, so hits at the same t keep their order: so does this)
		stableSort(hits, (x, y) => x.t < y.t);
		var poly = new List<V2>();
		foreach (var v in P) poly.Add(v.p);
		for (int k = 0; k + 1 < hits.Count; k++) {
			Hit h1 = hits[k], h2 = hits[k + 1];
			if (h1.e == h2.e || hypot(h1.p.x - h2.p.x, h1.p.y - h2.p.y) < 0.05) continue;
			V2 mid = new V2((h1.p.x + h2.p.x) / 2, (h1.p.y + h2.p.y) / 2);
			if (!inside(mid.x, mid.y, poly) || distToBoundary(mid, P) < 0.01) continue;
			// cut along the chord h1-h2: walk the outline both ways round
			List<VR> piece(Hit from, Hit to) {
				var r = new List<VR>();
				r.Add(new VR(from.p, 0, 0));
				int i = (from.e + 1) % n;
				for (int guard = 0; guard < n; guard++) {
					VR v = P[i];
					if (i == to.e) v.bulge = 0;  // this edge is cut short
					r.Add(v);
					if (i == to.e) break;
					i = (i + 1) % n;
				}
				r.Add(new VR(to.p, 0, 0));
				var clean = new List<VR>();
				foreach (var v in r)
					if (clean.Count == 0 || hypot(v.p.x - back(clean).p.x, v.p.y - back(clean).p.y) > 1e-3) clean.Add(v);
				if (clean.Count > 2 && hypot(clean[0].p.x - back(clean).p.x, clean[0].p.y - back(clean).p.y) < 1e-3) clean.RemoveAt(clean.Count - 1);
				return clean;
			}
			var A1 = piece(h1, h2); var A2 = piece(h2, h1);
			if (A1.Count >= 3 && A2.Count >= 3) {
				splitRec(A1, a, c, depth + 1, @out);
				splitRec(A2, a, c, depth + 1, @out);
				return;
			}
		}
		@out.Add(new List<VR>(P));
	}
	// a stable sort by `less` (an insertion sort, as libstdc++'s std::sort is up to 16 items)
	public static void stableSort<T>(List<T> a, Func<T, T, bool> less) {
		for (int i = 1; i < a.Count; i++) {
			T v = a[i]; int k = i;
			while (k > 0 && less(v, a[k - 1])) { a[k] = a[k - 1]; k--; }
			a[k] = v;
		}
	}

	// ---- turned parts
	// an axis angle as the plainest setting that gives it (level, upright, or turned)
	public static void setRoundAxisAngle(BodyDef b, double deg) {
		double d = Math.IEEERemainder(deg, 180.0);   // (an axis has no direction: -180..180 folds to -90..90)
		if (Math.Abs(d) < 0.01) { b.roundAxis = 0; b.roundAxisDeg = 0; }
		else if (Math.Abs(Math.Abs(d) - 90) < 0.01) { b.roundAxis = 1; b.roundAxisDeg = 90; }
		else { b.roundAxis = 3; b.roundAxisDeg = d; }
	}

	// ---- side magazines
	public static double areaOf(List<V2> p) {
		double a = 0;
		for (int i = 0; i < p.Count; i++) { V2 u = p[i]; V2 v = p[(i + 1) % p.Count]; a += u.x * v.y - v.x * u.y; }
		return a / 2;
	}

	// ---- the mechanism check
	public static bool mpInPoly(List<V2> p, V2 q) {
		bool @in = false;
		for (int a = 0, b = p.Count - 1; a < p.Count; b = a++)
			if ((p[a].y > q.y) != (p[b].y > q.y) && q.x < (p[b].x - p[a].x) * (q.y - p[a].y) / (p[b].y - p[a].y) + p[a].x) @in = !@in;
		return @in;
	}
	public static double mpSegDist(V2 q, V2 a, V2 b) {
		double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
		double t = l2 > 1e-12 ? clamp(((q.x - a.x) * dx + (q.y - a.y) * dy) / l2, 0.0, 1.0) : 0;
		return hypot(q.x - a.x - dx * t, q.y - a.y - dy * t);
	}
	public static double mpEdgeDist(List<V2> p, V2 q) {
		double m = 1e18;
		for (int a = 0, b = p.Count - 1; a < p.Count; b = a++) m = min(m, mpSegDist(q, p[b], p[a]));
		return m;
	}
	public struct Hold { public int a, b, ji; public bool pin; public V2 p; }
}
