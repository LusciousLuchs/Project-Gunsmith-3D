// Gunsmith3D - round (turned) parts: the side outline spun about its long middle line, like bar stock turned down
// on a lathe. The cross-section is a circle, or a polygon with flats touching the drawn outline (4 sides is the bar
// as drawn, 8 an octagon), turned to any angle, and it can go only part of the way round (a wedge: a lug).
// The display builds the solid; the physics sees it as slabs through its depth (see carve.hpp, slices()).
namespace PolyGun;

public static partial class carve {

	public static RoundAxis roundAxis(BodyDef b) {
		var ax = new RoundAxis();
		ax.dir = new V2(1, 0);
		List<V2> o = outlineOf(b);
		if (o.Count < 3) return ax;
		ax.o = L.centroid2(o);
		double sxx = 0, syy = 0, sxy = 0;  // the outline's spread, by edge length: its long direction is the axis
		for (int i = 0; i < o.Count; i++) {
			V2 p = o[i], q = o[(i + 1) % o.Count];
			double l = hypot(q.x - p.x, q.y - p.y), mx = (p.x + q.x) / 2 - ax.o.x, my = (p.y + q.y) / 2 - ax.o.y;
			sxx += l * mx * mx; syy += l * my * my; sxy += l * mx * my;
		}
		double th = 0.5 * Math.Atan2(2 * sxy, sxx - syy), deg = th * 180 / L.PI_R;
		if (Math.Abs(deg) < 2) th = 0;                                    // drawn level: keep it exactly level
		else if (Math.Abs(Math.Abs(deg) - 90) < 2) th = L.PI_R / 2;
		if (b.roundAxis == 0) th = 0;                                     // level, front to back (most parts)
		else if (b.roundAxis == 1) th = L.PI_R / 2;                       // upright
		else if (b.roundAxis == 3) th = L.rad(b.roundAxisDeg);            // turned with the part
		ax.dir = new V2(Math.Cos(th), Math.Sin(th));
		if (b.barrel.on) {   // a barrel: its bore runs down the middle of its outline (not its centre of area, which a
			double v0 = 1e9, v1 = -1e9;   // thicker chamber end or an uneven edit pulls to one side)
			foreach (var p in o) { double v = ax.dir.x * (p.y - ax.o.y) - ax.dir.y * (p.x - ax.o.x); v0 = min(v0, v); v1 = max(v1, v); }
			double mid = (v0 + v1) / 2;
			ax.o = new V2(ax.o.x - ax.dir.y * mid, ax.o.y + ax.dir.x * mid);
		}
		foreach (var p in o) ax.R = max(ax.R, Math.Abs(ax.dir.x * (p.y - ax.o.y) - ax.dir.y * (p.x - ax.o.x)));
		return ax;
	}

	public static List<V2> roundProfile(BodyDef b, RoundAxis ax) {
		List<V2> q = L.toUV(outlineOf(b), ax);
		var us = new List<double>();
		foreach (var p in q) us.Add(p.x);
		us.Sort();
		var u2 = new List<double>();
		foreach (double u in us) if (u2.Count == 0 || u - back(u2) > 1e-6) u2.Add(u);
		var st = new List<V2>();
		const double e = 1e-5;
		void add(double u, double r) {
			if (st.Count == 0 || Math.Abs(back(st).x - u) > 1e-9 || Math.Abs(back(st).y - r) > 1e-6) st.Add(new V2(u, r));
		}
		void fill(double ua, double ra, double ub, double rb, int depth) {
			double um = (ua + ub) / 2, rm = L.radiusAt(q, um);  // where the radius bends between corners, add stations
			if (depth < 7 && ub - ua > 0.2 && Math.Abs(rm - (ra + rb) / 2) > 0.01) {
				fill(ua, ra, um, rm, depth + 1); add(um, rm); fill(um, rm, ub, rb, depth + 1);
			}
		}
		for (int k = 0; k < u2.Count; k++) {
			double u = u2[k];
			double before = k == 0 ? 0 : L.radiusAt(q, u - e), after = k + 1 == u2.Count ? 0 : L.radiusAt(q, u + e);
			if (k > 0) { V2 last = back(st); fill(last.x, last.y, u, before, 0); add(u, before); }
			if (k + 1 < u2.Count) add(u, after);
		}
		return st;
	}

	public static List<V2> roundShape(BodyDef b, int segs, List<bool> smooth = null) {
		bool poly = b.roundSides >= 3;
		int N = poly ? b.roundSides : max(8, segs);
		double turn = b.roundTurn, sweep = clamp(b.roundSweep, 1.0, 360.0), step = 360.0 / N;
		// distance to the edge at angle a (deg, from up toward the near side): flats sit at 1 from the axis
		double rho(double a) {
			if (!poly) return 1.0;
			double d = Math.IEEERemainder(a - turn, step);  // (std::remainder) from the nearest flat's middle
			return 1 / Math.Cos(L.rad(d));
		}
		var o = new List<V2>();
		var sm = new List<bool>();
		void put(double a, bool s) { double r = rho(a); o.Add(new V2(r * Math.Cos(L.rad(a)), r * Math.Sin(L.rad(a)))); sm.Add(s); }
		double first = poly ? turn + step / 2 : turn;  // polygons: corners between the flats
		if (sweep >= 359.999) {
			for (int k = 0; k < N; k++) put(first + k * step, !poly);
		} else {
			double a0 = turn - sweep / 2, a1 = turn + sweep / 2;
			o.Add(new V2(0, 0)); sm.Add(false);  // the axis: a wedge comes to a point there
			put(a0, !poly);
			double k0 = Math.Ceiling((a0 - first) / step + 1e-9);
			for (double a = first + k0 * step; a < a1 - 1e-9; a += step) put(a, !poly);
			put(a1, !poly);
		}
		if (smooth != null) { smooth.Clear(); smooth.AddRange(sm); }
		return o;
	}

	public static void syncRound(BodyDef b) {
		if (!b.round) return;
		double zmax = 0;
		foreach (var p in roundShape(b, 64)) zmax = max(zmax, Math.Abs(p.y));
		double d = round(roundAxis(b).R * zmax * 2 * 100) / 100;
		if (d > 0.1) b.thick = d;
	}

	public static List<List<V2>> roundSection(BodyDef b, double dz) {
		RoundAxis ax = roundAxis(b);
		List<V2> st = roundProfile(b, ax), S = roundShape(b, 48);
		// the spans across the axis (in v) the part has at station radius r, at this depth
		List<V2> spans(double r) {
			var o = new List<V2>();
			if (r < 1e-6) return o;
			foreach (var c in L.chords(S, dz / r)) {
				double lo = -c.y * r, hi = -c.x * r;  // up is -v
				if (hi - lo > 0.04) o.Add(new V2(lo, hi));
			}
			o.Sort((p, q) => p.x < q.x ? -1 : q.x < p.x ? 1 : 0);   // (std::sort by x: spans don't share a start)
			return o;
		}
		var @out = new List<List<V2>>();
		var runs = new List<L.Run>();
		void flush() {
			foreach (var rn in runs) {
				if (rn.top.Count < 2) continue;
				var poly = new List<V2>();
				foreach (var p in rn.top) poly.Add(L.fromUV(ax, p.x, p.y));
				for (int i = rn.bot.Count; i-- > 0;) poly.Add(L.fromUV(ax, rn.bot[i].x, rn.bot[i].y));
				var clean = new List<V2>();  // drop corners on a straight line, and repeats
				for (int i = 0; i < poly.Count; i++) {
					V2 c = poly[i];
					V2 p = clean.Count == 0 ? poly[(i + poly.Count - 1) % poly.Count] : back(clean);
					V2 n = poly[(i + 1) % poly.Count];
					if (hypot(c.x - p.x, c.y - p.y) < 1e-6) continue;
					double cr = (c.x - p.x) * (n.y - c.y) - (c.y - p.y) * (n.x - c.x), l = hypot(n.x - p.x, n.y - p.y);
					if (l < 1e-9 || Math.Abs(cr) > 0.005 * l) clean.Add(c);
				}
				if (clean.Count >= 3) @out.Add(clean);
			}
			runs.Clear();
		}
		void extend(double u, List<V2> sp) {
			if (runs.Count != sp.Count) { flush(); resize(runs, sp.Count, () => new L.Run()); }
			for (int k = 0; k < sp.Count; k++) { runs[k].top.Add(new V2(u, sp[k].x)); runs[k].bot.Add(new V2(u, sp[k].y)); }
		}
		// walk along the part; where the number of spans changes, find the place and start new pieces there
		void walk(double ua, double ra, List<V2> A, double ub, double rb, List<V2> B) {
			if (A.Count == B.Count) { extend(ub, B); return; }
			if (ub - ua < 0.02) { flush(); if (B.Count != 0) extend(ub, B); return; }
			double um = (ua + ub) / 2, rm = (ra + rb) / 2;
			List<V2> M = spans(rm);
			walk(ua, ra, A, um, rm, M);
			walk(um, rm, M, ub, rb, B);
		}
		if (st.Count == 0) return @out;
		List<V2> prev = spans(st[0].y);
		if (prev.Count != 0) extend(st[0].x, prev);
		for (int i = 1; i < st.Count; i++) {
			List<V2> cur = spans(st[i].y);
			walk(st[i - 1].x, st[i - 1].y, prev, st[i].x, st[i].y, cur);
			prev = cur;
		}
		flush();
		return @out;
	}
}

file static class L {
	public const double PI_R = 3.14159265358979323846;
	public static double rad(double deg) { return deg * PI_R / 180; }

	public static V2 centroid2(List<V2> q) {
		double a = 0, cx = 0, cy = 0;
		for (int i = 0; i < q.Count; i++) {
			V2 p = q[i], r = q[(i + 1) % q.Count];
			double c = p.x * r.y - r.x * p.y;
			a += c; cx += (p.x + r.x) * c; cy += (p.y + r.y) * c;
		}
		if (Math.Abs(a) < 1e-12) return q.Count == 0 ? new V2() : q[0];
		return new V2(cx / (3 * a), cy / (3 * a));
	}

	// The outline in the axis's own terms: u along it, v across it (v points down the side view when the axis is level).
	public static List<V2> toUV(List<V2> o, carve.RoundAxis ax) {
		var q = new List<V2>();
		foreach (var p in o) {
			double dx = p.x - ax.o.x, dy = p.y - ax.o.y;
			q.Add(new V2(ax.dir.x * dx + ax.dir.y * dy, ax.dir.x * dy - ax.dir.y * dx));
		}
		return q;
	}
	public static V2 fromUV(carve.RoundAxis ax, double u, double v) {
		return new V2(ax.o.x + ax.dir.x * u - ax.dir.y * v, ax.o.y + ax.dir.y * u + ax.dir.x * v);
	}
	public static double radiusAt(List<V2> q, double u) {  // the furthest the outline reaches from the axis, at u
		double r = 0;
		for (int i = 0; i < q.Count; i++) {
			V2 a = q[i], b = q[(i + 1) % q.Count];
			if ((a.x <= u && u < b.x) || (b.x <= u && u < a.x)) r = max(r, Math.Abs(a.y + (u - a.x) * (b.y - a.y) / (b.x - a.x)));
		}
		return r;
	}

	// Where a line at depth z (unit shape) crosses the cross-section: spans in "up", low to high.
	public static List<V2> chords(List<V2> S, double z) {
		var xs = new List<double>();
		for (int i = 0; i < S.Count; i++) {
			V2 a = S[i], c = S[(i + 1) % S.Count];
			if ((a.y <= z && z < c.y) || (c.y <= z && z < a.y)) xs.Add(a.x + (z - a.y) * (c.x - a.x) / (c.y - a.y));
		}
		xs.Sort();
		var @out = new List<V2>();
		for (int i = 0; i + 1 < xs.Count; i += 2) if (xs[i + 1] - xs[i] > 1e-9) @out.Add(new V2(xs[i], xs[i + 1]));
		return @out;
	}

	public sealed class Run { public List<V2> top = new(), bot = new(); }  // (u, v) along the low and high edge of one span
}
