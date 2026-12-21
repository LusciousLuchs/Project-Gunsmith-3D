// Gunsmith3D - solid geometry by BSP trees (see csg.hpp). Coordinates in millimetres.
// (C#: the C++ copies polygons by value as they move between lists. Here a polygon object is never in two places that
// are both used later: the inputs are cloned first, a polygon cut in two becomes new objects, and flip() replaces a
// polygon's corner list instead of changing it. The one object shared, B's polygons put into A at the end, is only
// flipped after B is done with.)
namespace PolyGun;

public static partial class csg {

	public static double dot(P3 a, P3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
	public static P3 cross(P3 a, P3 b) { return new P3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
	public static P3 unit(P3 a) { double l = Math.Sqrt(dot(a, a)); return l > 1e-15 ? a * (1 / l) : new P3(0, 0, 1); }
	public static P3 lerp(P3 a, P3 b, double t) { return a + (b - a) * t; }

	public static Poly makePoly(List<Vert> v) {
		var p = new Poly(); p.v = v;
		P3 n = new P3(0, 0, 0);  // Newell's method: robust for slightly non-planar or sliver polygons
		for (int i = 0; i < p.v.Count; i++) {
			P3 a = p.v[i].p; P3 b = p.v[(i + 1) % p.v.Count].p;
			n.x += (a.y - b.y) * (a.z + b.z); n.y += (a.z - b.z) * (a.x + b.x); n.z += (a.x - b.x) * (a.y + b.y);
		}
		p.pn = unit(n);
		p.pw = p.v.Count == 0 ? 0 : dot(p.pn, p.v[0].p);
		return p;
	}

	// A minus B. Both must be closed solids with outward-facing polygons.
	// (C#, not in the C++: only A's surface inside B's box takes part. Each of A's polygons is cut at the box's faces
	// (0.01 mm out); the pieces outside it lie outside B and come through unchanged, and the cut works on the pieces
	// inside. The C++ split every polygon of the part along every plane of the hole: a revolver cylinder's six chambers
	// made 39,700 triangles of 3,300 and took 3.5 s here. Why it gives the same shape: B's polygons are all in the box,
	// and a point there is judged by the BSP of A's pieces in the box. The empty cell it lands in, cut down to the box,
	// is convex, holds none of A's surface (all of A's surface in the box is in the tree) and touches the piece that
	// decides it, so it is wholly inside or outside A just as that piece says. Using whole polygons instead was wrong
	// when one ran out of the box past other surface: a slanted hole at a block's corner took 0.04% too little. Checked
	// against the whole cut (volume, area, area facing each way) on every example part and 80 random parts and holes:
	// GameRun's `cuts` group.)
	public static bool nearOnly = true;
	public static List<Poly> subtract(List<Poly> a, List<Poly> b) {
		List<Poly> pa = new(), pb = new();
		foreach (var p in a) if (p.v.Count >= 3) pa.Add(p.Clone());
		foreach (var p in b) if (p.v.Count >= 3) pb.Add(p.Clone());
		if (pa.Count == 0 || pb.Count == 0) return pa;
		if (!nearOnly) return whole(pa, pb);
		P3 lo = new P3(1e300, 1e300, 1e300), hi = new P3(-1e300, -1e300, -1e300);
		foreach (var p in pb) foreach (var v in p.v) { lo = min3(lo, v.p); hi = max3(hi, v.p); }
		const double PAD = 0.01;
		var box = new L.Plane[] {
			new L.Plane(new P3(1, 0, 0), hi.x + PAD), new L.Plane(new P3(-1, 0, 0), -(lo.x - PAD)),
			new L.Plane(new P3(0, 1, 0), hi.y + PAD), new L.Plane(new P3(0, -1, 0), -(lo.y - PAD)),
			new L.Plane(new P3(0, 0, 1), hi.z + PAD), new L.Plane(new P3(0, 0, -1), -(lo.z - PAD)) };
		List<Poly> near = new(), far = new();
		foreach (var p in pa) {
			P3 l = p.v[0].p, h = p.v[0].p;
			foreach (var v in p.v) { l = min3(l, v.p); h = max3(h, v.p); }
			bool overlap = l.x <= hi.x + PAD && h.x >= lo.x - PAD && l.y <= hi.y + PAD && h.y >= lo.y - PAD && l.z <= hi.z + PAD && h.z >= lo.z - PAD;
			if (!overlap) { far.Add(p); continue; }
			Poly cur = p;
			foreach (var pl in box) {
				List<Poly> f = new(), k = new();
				L.split(pl, cur, k, k, f, k);   // (lying on the box's face counts as in it)
				far.AddRange(f);
				cur = k.Count > 0 ? k[0] : null;
				if (cur == null) break;
			}
			if (cur != null) near.Add(cur);
		}
		if (near.Count == 0) {
			// none of A's surface in B's box: B is wholly outside A (nothing changes) or sealed inside it (a hollow: its
			// walls turned inward)
			if (!insideOf(pa, (lo + hi) * 0.5)) return pa;
			foreach (var p in pb) L.flip(p);
			pa.AddRange(pb);
			return pa;
		}
		var @out = whole(near, pb);
		@out.AddRange(far);
		return @out;
	}
	// is p inside the closed surface? (ray parity along three slanted directions, the majority)
	static bool insideOf(List<Poly> ps, P3 p) {
		int votes = 0;
		foreach (var d in new[] { new P3(0.5773, 0.5774, 0.5775), new P3(-0.6402, 0.3187, 0.6990), new P3(0.2311, -0.8763, 0.4228) }) {
			int hits = 0;
			foreach (var q in ps) {
				double dn = dot(q.pn, d);
				if (Math.Abs(dn) < 1e-12) continue;
				double t = (q.pw - dot(q.pn, p)) / dn;
				if (t <= 0) continue;
				P3 x = p + d * t;
				bool inPoly = true;   // convex: x on the inner side of every edge
				for (int i = 0; i < q.v.Count && inPoly; i++) {
					P3 e0 = q.v[i].p, e1 = q.v[(i + 1) % q.v.Count].p;
					if (dot(cross(e1 - e0, x - e0), q.pn) < 0) inPoly = false;
				}
				if (inPoly) hits++;
			}
			if ((hits & 1) == 1) votes++;
		}
		return votes >= 2;
	}
	static P3 min3(P3 a, P3 b) => new P3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
	static P3 max3(P3 a, P3 b) => new P3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
	static List<Poly> whole(List<Poly> pa, List<Poly> pb) {
		var A = new L.Node(); var B = new L.Node();
		A.build(pa); B.build(pb);
		A.invert(); A.clipTo(B);
		B.clipTo(A); B.invert(); B.clipTo(A); B.invert();
		var bp = new List<Poly>(); B.all(bp);
		A.build(bp);
		A.invert();
		var @out = new List<Poly>(); A.all(@out);
		return @out;
	}
}

file static class L {
	public const double EPS = 1e-6;  // mm: points this close to a plane are on it

	public static void flip(csg.Poly p) {
		var r = new List<csg.Vert>(p.v.Count);
		for (int i = p.v.Count - 1; i >= 0; i--) r.Add(p.v[i]);
		for (int i = 0; i < r.Count; i++) { var v = r[i]; v.n = v.n * -1; r[i] = v; }
		p.v = r;
		p.pn = p.pn * -1; p.pw = -p.pw;
	}

	public struct Plane { public csg.P3 n; public double w; public Plane(csg.P3 n, double w) { this.n = n; this.w = w; } }
	public const int COPLANAR = 0, FRONT = 1, BACK = 2, SPANNING = 3;

	// Sort a polygon against a plane, cutting it in two where it spans.
	public static void split(Plane pl, csg.Poly poly, List<csg.Poly> cf, List<csg.Poly> cb, List<csg.Poly> f, List<csg.Poly> b) {
		int type = 0;
		var types = new int[poly.v.Count];
		var ds = new double[poly.v.Count];
		for (int i = 0; i < poly.v.Count; i++) {
			double t = csg.dot(pl.n, poly.v[i].p) - pl.w;
			ds[i] = t;
			int ty = t < -EPS ? BACK : t > EPS ? FRONT : COPLANAR;
			type |= ty; types[i] = ty;
		}
		switch (type) {
			case COPLANAR: (csg.dot(pl.n, poly.pn) > 0 ? cf : cb).Add(poly); break;
			case FRONT: f.Add(poly); break;
			case BACK: b.Add(poly); break;
			default: {
				List<csg.Vert> fv = new(), bv = new();
				int n = poly.v.Count;
				for (int i = 0; i < n; i++) {
					int j = (i + 1) % n;
					int ti = types[i], tj = types[j];
					csg.Vert vi = poly.v[i], vj = poly.v[j];
					if (ti != BACK) fv.Add(vi);
					if (ti != FRONT) bv.Add(vi);
					if ((ti | tj) == SPANNING) {
						double t = ds[i] / (ds[i] - ds[j]);
						var v = new csg.Vert(csg.lerp(vi.p, vj.p, t), csg.unit(csg.lerp(vi.n, vj.n, t)));
						fv.Add(v); bv.Add(v);
					}
				}
				if (fv.Count >= 3) { var q = poly with { v = fv }; f.Add(q); }   // Poly q = poly; q.v = fv;
				if (bv.Count >= 3) { var q = poly with { v = bv }; b.Add(q); }
				break;
			}
		}
	}

	public sealed class Node {
		public bool hasPlane = false;
		public Plane plane;
		public Node front, back;
		public List<csg.Poly> polys = new();

		public void invert() {
			foreach (var p in polys) flip(p);
			plane.n = plane.n * -1; plane.w = -plane.w;
			if (front != null) front.invert();
			if (back != null) back.invert();
			(front, back) = (back, front);
		}
		// the parts of `ps` outside this solid
		public List<csg.Poly> clip(List<csg.Poly> ps) {
			if (!hasPlane) return new List<csg.Poly>(ps);
			List<csg.Poly> f = new(), b = new();
			foreach (var p in ps) split(plane, p, f, b, f, b);
			if (front != null) f = front.clip(f);
			if (back != null) b = back.clip(b);
			else b.Clear();
			f.AddRange(b);
			return f;
		}
		public void clipTo(Node o) {
			polys = o.clip(polys);
			if (front != null) front.clipTo(o);
			if (back != null) back.clipTo(o);
		}
		public void all(List<csg.Poly> @out) {
			@out.AddRange(polys);
			if (front != null) front.all(@out);
			if (back != null) back.all(@out);
		}
		public void build(List<csg.Poly> ps) {
			if (ps.Count == 0) return;
			if (!hasPlane) { hasPlane = true; plane = new Plane(ps[0].pn, ps[0].pw); }
			List<csg.Poly> f = new(), b = new();
			foreach (var p in ps) split(plane, p, polys, polys, f, b);
			if (f.Count != 0) { if (front == null) front = new Node(); front.build(f); }
			if (b.Count != 0) { if (back == null) back = new Node(); back.build(b); }
		}
	}
}
