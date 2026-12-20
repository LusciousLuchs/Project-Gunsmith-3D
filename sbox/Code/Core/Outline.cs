// Gunsmith3D - combining two parts' side outlines: merge (union), keep the overlap (intersect), cut one away from the
// other (difference). Done on a fine grid (about a fifth of a millimetre for gun-sized parts), traced back into an
// outline and simplified to fit the corner limit. Robust for any shapes, at the cost of exact corners: the result is
// within a grid step or so of the true shape.
namespace PolyGun;

public static partial class G {

	public static bool combineOutlines(BodyDef A, BodyDef B, int op, List<V2> @out) {
		string why = null;
		return combineOutlines(A, B, op, @out, ref why, null);
	}

	public static bool combineOutlines(BodyDef A, BodyDef B, int op, List<V2> @out, ref string why, List<double> rad = null) {
		// Rounded corners are worked as sharp ones and handed back their rounding where they survive; curved edges (bulges)
		// are worked from the curve itself and come back as short straight pieces.
		bool bulged(BodyDef b) { foreach (double q in b.bulge) if (Math.Abs(q) > 0.01) return true; return false; }
		bool sharpA = rad != null && !bulged(A), sharpB = rad != null && !bulged(B);   // worked from the corners themselves
		List<V2> pa = sharpA ? copyList(A.pts) : outlineOf(A), pb = sharpB ? copyList(B.pts) : outlineOf(B);
		if (pa.Count < 3 || pb.Count < 3) { why = "a part has no shape"; return false; }
		double x0 = 1e18, y0 = 1e18, x1 = -1e18, y1 = -1e18;
		foreach (var P in new[] { pa, pb }) foreach (var p in P) { x0 = min(x0, p.x); y0 = min(y0, p.y); x1 = max(x1, p.x); y1 = max(y1, p.y); }
		double r = max(0.05, max(x1 - x0, y1 - y0) / 2500);
		x0 -= 2 * r; y0 -= 2 * r;
		int W = (int)Math.Ceiling((x1 - x0) / r) + 3, H = (int)Math.Ceiling((y1 - y0) / r) + 3;
		bool[] ga = L.fill(pa, x0, y0, r, W, H), gb = L.fill(pb, x0, y0, r, W, H);
		var g = new bool[(long)W * H];
		ulong both = 0, inA = 0;
		for (long k = 0; k < g.Length; k++) {
			both += (ga[k] && gb[k]) ? 1UL : 0UL; inA += ga[k] ? 1UL : 0UL;
			g[k] = op == 0 ? (ga[k] || gb[k]) : op == 1 ? (ga[k] && gb[k]) : (ga[k] && !gb[k]);
		}
		bool touch = both > 0;   // or edge to edge: a cell of one next to a cell of the other
		for (int j = 0; j < H && !touch; j++)
			for (int i = 0; i + 1 < W && !touch; i++) {
				long k = (long)j * W + i;
				if ((ga[k] && gb[k + 1]) || (gb[k] && ga[k + 1])) touch = true;
				if (j + 1 < H && ((ga[k] && gb[k + W]) || (gb[k] && ga[k + W]))) touch = true;
			}
		if (op == 0 && !touch) { why = "they don't touch"; return false; }
		if (op == 1 && both == 0) { why = "they don't overlap"; return false; }
		if (op == 2 && both == 0) { why = "the other part doesn't overlap it"; return false; }
		bool at(int i, int j) => i >= 0 && j >= 0 && i < W && j < H && g[(long)j * W + i];
		// the boundary between filled and empty cells, as directed edges round the filled ones (filled on the left),
		// corners on the grid; traced into loops, turning left first where two loops touch at a corner
		var from = new Dictionary<long, List<int>>();   // (C++ std::map: only looked up, never walked in order)
		var esL = new List<L.E>();
		long key(int x, int y) => (long)y * (W + 1) + x;
		for (int j = 0; j < H; j++)
			for (int i = 0; i < W; i++) {
				if (!at(i, j)) continue;
				// y grows downward here; counter-clockwise on screen with the cell on the left
				if (!at(i, j - 1)) esL.Add(new L.E(i + 1, j, i, j));
				if (!at(i - 1, j)) esL.Add(new L.E(i, j, i, j + 1));
				if (!at(i, j + 1)) esL.Add(new L.E(i, j + 1, i + 1, j + 1));
				if (!at(i + 1, j)) esL.Add(new L.E(i + 1, j + 1, i + 1, j));
			}
		L.E[] es = esL.ToArray();
		for (int k = 0; k < es.Length; k++) {
			long kk = key(es[k].ax, es[k].ay);
			if (!from.TryGetValue(kk, out var lst)) { lst = new List<int>(); from[kk] = lst; }
			lst.Add(k);
		}
		var loops = new List<List<V2>>();
		for (int st = 0; st < es.Length; st++) {   // (C++: s)
			if (es[st].used) continue;
			var loop = new List<V2>();
			int e = st;
			while (e >= 0 && !es[e].used) {
				es[e].used = true;
				loop.Add(new V2(x0 + es[e].ax * r, y0 + es[e].ay * r));
				int dx = es[e].bx - es[e].ax, dy = es[e].by - es[e].ay, next = -1, bestTurn = 9;
				if (from.TryGetValue(key(es[e].bx, es[e].by), out var outs))
					foreach (int c in outs) {
						if (es[c].used) continue;
						int cx = es[c].bx - es[c].ax, cy = es[c].by - es[c].ay;
						int cross = dx * cy - dy * cx, dot = dx * cx + dy * cy;
						int turn = cross < 0 ? 0 : dot > 0 ? 1 : 2;   // left first (y down: a negative cross is a left turn)
						if (turn < bestTurn) { bestTurn = turn; next = c; }
					}
				e = next;
			}
			if (loop.Count >= 4) loops.Add(loop);
		}
		if (loops.Count == 0) { why = "nothing is left"; return false; }
		// the outside of the biggest piece (holes and smaller pieces can't be one part's outline)
		int bi = 0; double ba = 0;
		for (int k = 0; k < loops.Count; k++) { double a = Math.Abs(L.area(loops[k])); if (a > ba) { ba = a; bi = k; } }
		List<V2> best = copyList(loops[bi]);
		int holes = 0, pieces = 0;   // loops wound against the outside are holes in a piece
		foreach (var l in loops) {
			if (Math.Abs(L.area(l)) <= 4 * r * r) continue;
			if (L.area(l) * L.area(best) < 0) holes++; else pieces++;
		}
		if (op == 2 && holes != 0 && pieces == 1 && loops.Count == 1 + holes && Math.Abs(L.area(best)) > 0.98 * inA * r * r) {
			why = "that would only make a hole in the middle, and an outline can't have one: use the Carve tool for holes";
			return false;
		}
		// The grid only finds the shape to within a cell. The true result's corners are the two outlines' own corners and
		// the points where their edges cross, and its edges lie on theirs: snap to those, so a mechanism keeps its exact
		// surfaces (a sear moved by a tenth of a millimetre stops a gun).
		var cand = new List<V2>(pa); cand.AddRange(pb);
		var edges = new List<(V2 first, V2 second)>();
		foreach (var P in new[] { pa, pb }) for (int i = 0; i < P.Count; i++) edges.Add((P[i], P[(i + 1) % P.Count]));
		for (int i = 0; i < pa.Count; i++)
			for (int k = 0; k < pb.Count; k++) {
				V2 p = pa[i], p2 = pa[(i + 1) % pa.Count], q = pb[k], q2 = pb[(k + 1) % pb.Count];
				double rx = p2.x - p.x, ry = p2.y - p.y, sx = q2.x - q.x, sy = q2.y - q.y, den = rx * sy - ry * sx;
				if (Math.Abs(den) < 1e-12) continue;
				double t = ((q.x - p.x) * sy - (q.y - p.y) * sx) / den, u = ((q.x - p.x) * ry - (q.y - p.y) * rx) / den;
				if (t >= -1e-9 && t <= 1 + 1e-9 && u >= -1e-9 && u <= 1 + 1e-9) cand.Add(new V2(p.x + rx * t, p.y + ry * t));
			}
		List<V2> snap(List<V2> sIn) {   // (C++: s, by value)
			var o = new List<V2>();
			foreach (V2 v in sIn) {
				double bd = 2.6 * r; V2 bv = v; bool hit = false;
				foreach (V2 c in cand) { double d = hypot(c.x - v.x, c.y - v.y); if (d < bd) { bd = d; bv = c; hit = true; } }
				if (!hit) {   // on an edge, not at a corner: onto the nearest true edge
					bd = 2.0 * r;
					foreach (var e in edges) {
						double dx = e.second.x - e.first.x, dy = e.second.y - e.first.y, l2 = dx * dx + dy * dy;
						if (l2 < 1e-12) continue;
						double t = clamp(((v.x - e.first.x) * dx + (v.y - e.first.y) * dy) / l2, 0.0, 1.0);
						V2 pr = new V2(e.first.x + dx * t, e.first.y + dy * t);
						double d = hypot(pr.x - v.x, pr.y - v.y);
						if (d < bd) { bd = d; bv = pr; }
					}
				}
				if (o.Count == 0 || hypot(back(o).x - bv.x, back(o).y - bv.y) > 1e-6) o.Add(bv);
			}
			while (o.Count > 1 && hypot(o[0].x - back(o).x, o[0].y - back(o).y) <= 1e-6) o.RemoveAt(o.Count - 1);
			for (bool again = true; again && o.Count > 3;) {   // points on a straight line between their neighbours go
				again = false;
				for (int i = 0; i < o.Count && o.Count > 3; i++) {
					V2 a = o[(i + o.Count - 1) % o.Count], b = o[i], c = o[(i + 1) % o.Count];
					double cr = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x), l = hypot(c.x - a.x, c.y - a.y);
					if (l < 1e-9 || Math.Abs(cr) / l < 1e-4) { o.RemoveAt(i); again = true; break; }
				}
			}
			return o;
		}
		// pin the true corners that lie on the traced edge (the grid passes within a cell and a half of them)
		var force = new List<bool>(); resize(force, best.Count, false);
		var fd = new List<double>(); resize(fd, best.Count, 1e18);
		foreach (V2 c in cand) {
			int bi2 = 0; double bd = 1e18;
			for (int i = 0; i < best.Count; i++) { double d = hypot(best[i].x - c.x, best[i].y - c.y); if (d < bd) { bd = d; bi2 = i; } }
			if (bd < 1.5 * r && bd < fd[bi2]) { fd[bi2] = bd; best[bi2] = c; force[bi2] = true; }
		}
		List<V2> s = snap(L.simplifyLoop(best, r * 1.2, force));
		if (s.Count > MAX_CORNERS) {   // too many: drop the corners that change the shape least
			var t = new BodyDef(); t.pts = s; fixShape(t);
			simplifyBody(t);
			s = t.pts;
		}
		if (s.Count < 3) { why = "nothing is left"; return false; }
		if (L.area(s) * L.area(pa) < 0) s.Reverse();   // the same way round as the part it replaces
		foreach (V2 first in pa) {   // and starting from the same corner, where its own corners survive
			int it = s.FindIndex(v => hypot(v.x - first.x, v.y - first.y) < 1e-9);
			if (it >= 0) {   // std::rotate(s.begin(), it, s.end())
				var rot = new List<V2>(s.Count);
				for (int k = it; k < s.Count; k++) rot.Add(s[k]);
				for (int k = 0; k < it; k++) rot.Add(s[k]);
				s = rot;
				break;
			}
		}
		@out.Clear(); @out.AddRange(s);
		if (rad != null) {
			rad.Clear(); resize(rad, s.Count, 0.0);
			for (int i = 0; i < s.Count; i++)
				for (int w = 0; w < 2; w++) {
					BodyDef P = w == 0 ? A : B;
					if (w == 0 ? sharpA : sharpB)
						for (int k = 0; k < P.pts.Count; k++)
							if (k < P.rad.Count && hypot(P.pts[k].x - s[i].x, P.pts[k].y - s[i].y) < 1e-6) rad[i] = max(rad[i], P.rad[k]);
				}
		}
		why = pieces > 1 ? "it came out in more than one piece: only the biggest is kept"
		    : holes != 0 ? "the gap left inside is filled in (an outline can't have a hole: use the Carve tool for holes)" : "";
		return true;
	}

	public static int chamferCorners(BodyDef b, double size, List<int> which = null) {
		fixShape(b);
		int n = b.pts.Count;
		if (n < 3 || size <= 0) return 0;
		bool none = which == null || which.Count == 0;
		var pick = new List<bool>(); resize(pick, n, none);
		if (which != null) foreach (int w in which) if (w >= 0 && w < n) pick[w] = true;
		int room = MAX_CORNERS - n, done = 0;
		var pts = new List<V2>(); List<double> rad = new(), bulge = new();
		for (int i = 0; i < n; i++) {
			V2 p = b.pts[i], a = b.pts[(i + n - 1) % n], q = b.pts[(i + 1) % n];
			double la = hypot(a.x - p.x, a.y - p.y), lb = hypot(q.x - p.x, q.y - p.y);
			double t = min(size, 0.45 * min(la, lb));
			double turn = la > 1e-6 && lb > 1e-6 ? ((a.x - p.x) * (q.x - p.x) + (a.y - p.y) * (q.y - p.y)) / (la * lb) : 1;
			if (pick[i] && room > 0 && t > 0.05 && turn > -0.995) {   // a straight-through corner has nothing to cut
				pts.Add(new V2(p.x + (a.x - p.x) / la * t, p.y + (a.y - p.y) / la * t));
				pts.Add(new V2(p.x + (q.x - p.x) / lb * t, p.y + (q.y - p.y) / lb * t));
				rad.Add(0); rad.Add(0);
				bulge.Add(0); bulge.Add(b.bulge[i]);   // the chamfer itself is straight
				room--; done++;
			} else { pts.Add(p); rad.Add(b.rad[i]); bulge.Add(b.bulge[i]); }
		}
		// bulge[k] belongs to the edge from corner k to k+1: the new short chamfer edge is straight, the edges either side keep theirs
		b.pts = pts; b.rad = rad; b.bulge = bulge;
		return done;
	}
}

file static class L {
	public static bool[] fill(List<V2> poly, double x0, double y0, double r, int W, int H) {
		var g = new bool[(long)W * H];
		var xs = new List<double>();
		for (int j = 0; j < H; j++) {
			double y = y0 + (j + 0.5) * r;
			xs.Clear();
			for (int i = 0; i < poly.Count; i++) {
				V2 a = poly[i], b = poly[(i + 1) % poly.Count];
				if ((a.y <= y) != (b.y <= y)) xs.Add(a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x));
			}
			xs.Sort();
			for (int k = 0; k + 1 < xs.Count; k += 2) {
				int i0 = max(0, (int)Math.Ceiling((xs[k] - x0) / r - 0.5)), i1 = min(W - 1, (int)Math.Floor((xs[k + 1] - x0) / r - 0.5));
				for (int i = i0; i <= i1; i++) g[(long)j * W + i] = true;
			}
		}
		return g;
	}
	public static double area(List<V2> p) {
		double a = 0;
		for (int i = 0; i < p.Count; i++) { V2 u = p[i], v = p[(i + 1) % p.Count]; a += u.x * v.y - v.x * u.y; }
		return a / 2;
	}
	public static double segDist(V2 p, V2 a, V2 b) {
		double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
		double t = l2 > 0 ? clamp(((p.x - a.x) * dx + (p.y - a.y) * dy) / l2, 0.0, 1.0) : 0;
		return hypot(p.x - a.x - dx * t, p.y - a.y - dy * t);
	}
	public static void dp(List<V2> p, int i0, int i1, double tol, List<bool> keep) {
		double best = -1; int bi = -1;
		for (int i = i0 + 1; i < i1; i++) { double d = segDist(p[i], p[i0], p[i1]); if (d > best) { best = d; bi = i; } }
		if (bi >= 0 && best > tol) { keep[bi] = true; dp(p, i0, bi, tol, keep); dp(p, bi, i1, tol, keep); }
	}
	// Douglas-Peucker on a closed loop, keeping the forced points (true corners) and simplifying between them
	public static List<V2> simplifyLoop(List<V2> p, double tol, List<bool> force) {
		int n = p.Count;
		if (n <= 4) return copyList(p);
		var anchors = new List<int>();
		for (int i = 0; i < n; i++) if (force[i]) anchors.Add(i);
		if (anchors.Count < 2) {   // none to go by: split at the point farthest from the first
			int b = 0; double far = -1;
			for (int i = 0; i < n; i++) { double d = hypot(p[i].x - p[0].x, p[i].y - p[0].y); if (d > far) { far = d; b = i; } }
			anchors = new List<int> { 0, b };
			if (b == 0) return copyList(p);
		}
		// walk from the first anchor round the loop
		int s0 = anchors[0];
		var q = new List<V2>(); var keep = new List<bool>();
		for (int k = 0; k <= n; k++) { int i = (s0 + k) % n; q.Add(p[i]); keep.Add(k == 0 || k == n || force[i] || (anchors.Count == 2 && i == anchors[1])); }
		int last = 0;
		for (int k = 1; k <= n; k++) if (keep[k]) { dp(q, last, k, tol, keep); last = k; }
		var @out = new List<V2>();
		for (int k = 0; k < n; k++) if (keep[k]) @out.Add(q[k]);
		return @out;
	}
	// a directed edge of the traced boundary
	public struct E {
		public int ax, ay, bx, by; public bool used;
		public E(int ax, int ay, int bx, int by) { this.ax = ax; this.ay = ay; this.bx = bx; this.by = by; used = false; }
	}
}
