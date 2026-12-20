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
	public static List<Poly> subtract(List<Poly> a, List<Poly> b) {
		List<Poly> pa = new(), pb = new();
		foreach (var p in a) if (p.v.Count >= 3) pa.Add(p.Clone());
		foreach (var p in b) if (p.v.Count >= 3) pb.Add(p.Clone());
		if (pa.Count == 0 || pb.Count == 0) return pa;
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
