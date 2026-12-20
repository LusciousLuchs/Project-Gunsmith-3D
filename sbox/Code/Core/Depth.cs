// Gunsmith3D - parts shaped in depth (see BodyDef::depthOff): every corner a point on the near face and one on the far
// face, flat pieces between. The display builds its solid from depthTriangles; the physics cuts it into slabs through
// its depth with depthSection, the way it does carved and tilted parts.
namespace PolyGun;

public static partial class G {

	public static bool depthShaped(BodyDef b) {
		int n = b.pts.Count;
		return n >= 3 && b.depthOff.Count == n && b.depthZn.Count == n && b.depthZf.Count == n;
	}

	public static void normalizeDepth(BodyDef b) {
		int n = b.pts.Count;
		if (b.depthOff.Count == 0 && b.depthZn.Count == 0 && b.depthZf.Count == 0) { b.depthRef.Clear(); return; }
		void clear() { b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); b.depthRef.Clear(); }
		int m = b.depthOff.Count;
		if (b.depthZn.Count != m || b.depthZf.Count != m) { clear(); return; }
		if (m != n) {
			// corners were added or removed: each new corner takes the shape of where it lies on the old outline
			if (b.depthRef.Count != m || m < 2) { clear(); return; }
			var off = new List<V2>(); resize(off, n, new V2()); List<double> zn = new(), zf = new(); resize(zn, n, 0.0); resize(zf, n, 0.0);
			for (int i = 0; i < n; i++) {
				V2 p = b.pts[i];
				double best = 1e18; int be = 0; double bt = 0;
				for (int e = 0; e < m; e++) {
					V2 a = b.depthRef[e], c = b.depthRef[(e + 1) % m];
					double dx = c.x - a.x, dy = c.y - a.y, l2 = dx * dx + dy * dy;
					double t = l2 > 0 ? clamp(((p.x - a.x) * dx + (p.y - a.y) * dy) / l2, 0.0, 1.0) : 0;
					double d = hypot(p.x - a.x - dx * t, p.y - a.y - dy * t);
					if (d < best) { best = d; be = e; bt = t; }
				}
				int e2 = (be + 1) % m;
				off[i] = new V2(b.depthOff[be].x + (b.depthOff[e2].x - b.depthOff[be].x) * bt, b.depthOff[be].y + (b.depthOff[e2].y - b.depthOff[be].y) * bt);
				zn[i] = b.depthZn[be] + (b.depthZn[e2] - b.depthZn[be]) * bt;
				zf[i] = b.depthZf[be] + (b.depthZf[e2] - b.depthZf[be]) * bt;
			}
			b.depthOff = off; b.depthZn = zn; b.depthZf = zf;
		}
		bool any = false;   // nothing left to shape: straight through again
		for (int i = 0; i < n; i++)
			if (hypot(b.depthOff[i].x, b.depthOff[i].y) > 1e-6 || Math.Abs(b.depthZn[i]) > 1e-6 || Math.Abs(b.depthZf[i]) > 1e-6) any = true;
		if (!any) { clear(); return; }
		b.depthRef = copyList(b.pts);
	}

	public static void depthRings(BodyDef b, List<P3d> nearR, List<P3d> farR) {
		nearR.Clear(); farR.Clear();
		double t = max(0.5, b.thick) / 2;
		bool s = depthShaped(b);
		for (int i = 0; i < b.pts.Count; i++) {
			V2 p = b.pts[i], o = s ? b.depthOff[i] : new V2(0, 0);
			nearR.Add(new P3d(p.x, p.y, b.z + t + (s ? b.depthZn[i] : 0)));
			farR.Add(new P3d(p.x + o.x, p.y + o.y, b.z - t + (s ? b.depthZf[i] : 0)));
		}
	}

	public static void depthSpan(BodyDef b, out double z0, out double z1) {
		List<P3d> N = new(), F = new();
		depthRings(b, N, F);
		z0 = 1e18; z1 = -1e18;
		foreach (var R in new[] { N, F }) foreach (var p in R) { z0 = min(z0, p.z); z1 = max(z1, p.z); }
		if (z0 > z1) { z0 = b.z - b.thick / 2; z1 = b.z + b.thick / 2; }
	}

	public static List<int> triangulateOutline(List<V2> p0) {
		List<V2> p = copyList(p0);
		bool flip = L.area2(p) < 0;   // worked counter-clockwise, handed back in the outline's own order
		if (flip) p.Reverse();
		int n = p.Count;
		var idx = new List<int>(n); var @out = new List<int>();
		for (int i = 0; i < n; i++) idx.Add(i);
		int guard = 0;
		while (idx.Count > 3 && guard++ < 20000) {
			bool cut = false;
			for (int i = 0; i < idx.Count; i++) {
				int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
				V2 a = p[i0], b = p[i1], c = p[i2];
				if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 1e-12) continue;
				bool inside = false;
				foreach (int k in idx) if (k != i0 && k != i1 && k != i2 && L.inTri(p[k], a, b, c)) { inside = true; break; }
				if (inside) continue;
				@out.Add(i0); @out.Add(i1); @out.Add(i2);
				idx.RemoveAt(i);
				cut = true;
				break;
			}
			if (!cut) break;
		}
		if (idx.Count == 3) { @out.Add(idx[0]); @out.Add(idx[1]); @out.Add(idx[2]); }
		else for (int i = 1; i + 1 < idx.Count; i++) { @out.Add(idx[0]); @out.Add(idx[i]); @out.Add(idx[i + 1]); }
		if (flip) for (int k = 0; k < @out.Count; k++) @out[k] = n - 1 - @out[k];   // back to the original numbering
		return @out;
	}

	public static void depthTriangles(BodyDef b, List<P3d> v, List<int> tri, List<int> tag = null) {
		List<P3d> N = new(), F = new();
		depthRings(b, N, F);
		int n = N.Count;
		v.Clear(); v.AddRange(N); v.AddRange(F);
		tri.Clear();
		if (tag != null) tag.Clear();
		if (n < 3) return;
		// wound outward in these very coordinates (x, y, z as stored): the cap triangles come out counter-clockwise in x-y,
		// which faces +z; the side walls follow the outline's own direction
		var pn = new List<V2>();
		foreach (var p in N) pn.Add(new V2(p.x, p.y));
		bool ccw = L.area2(pn) > 0;
		var cap = triangulateOutline(pn);
		for (int t = 0; t < cap.Count; t += 3) {
			int a = cap[t], c1 = cap[t + 1], c2 = cap[t + 2];
			tri.Add(a); tri.Add(c1); tri.Add(c2);                 // near face, out toward +z
			if (tag != null) tag.Add(-1);
			tri.Add(n + a); tri.Add(n + c2); tri.Add(n + c1);     // far face, out toward -z
			if (tag != null) tag.Add(-2);
		}
		for (int i = 0; i < n; i++) {   // the side walls: two triangles each, between the corners of edge i on both faces
			int j = (i + 1) % n;
			int a = i, b2 = j, c = n + j, d = n + i;
			if (ccw) { tri.Add(a); tri.Add(d); tri.Add(c); tri.Add(a); tri.Add(c); tri.Add(b2); }
			else { tri.Add(a); tri.Add(b2); tri.Add(c); tri.Add(a); tri.Add(c); tri.Add(d); }
			if (tag != null) { tag.Add(i); tag.Add(i); }
		}
	}

	public static List<List<V2>> depthSection(BodyDef b, double z) {
		List<P3d> v = new(); List<int> tri = new();
		depthTriangles(b, v, tri);
		// each triangle the plane crosses leaves a segment; the points are worked out per edge of the solid, the same
		// way from both triangles that share it, so the segments join up exactly
		var edgePt = new Dictionary<(int, int), int>();   // (C++ std::map: only looked up)
		var pts = new List<V2>();
		int cut(int a, int c) {
			int lo = min(a, c), hi = max(a, c);
			var key = (lo, hi);
			if (edgePt.TryGetValue(key, out int it)) return it;
			P3d A = v[lo], C = v[hi];
			double t = (z - A.z) / (C.z - A.z);
			pts.Add(new V2(A.x + (C.x - A.x) * t, A.y + (C.y - A.y) * t));
			edgePt[key] = pts.Count - 1;
			return pts.Count - 1;
		}
		var next = new SortedDictionary<int, int>();   // segment start -> end, going round each loop
		var k = new int[3];
		var above = new bool[3];
		for (int t = 0; t < tri.Count; t += 3) {
			k[0] = tri[t]; k[1] = tri[t + 1]; k[2] = tri[t + 2];
			for (int s = 0; s < 3; s++) above[s] = v[k[s]].z > z;
			int ups = (above[0] ? 1 : 0) + (above[1] ? 1 : 0) + (above[2] ? 1 : 0);
			if (ups == 0 || ups == 3) continue;
			// the lone corner on its side of the plane; the segment runs between its two edges, in a consistent direction
			int lone = 0;
			for (int s = 0; s < 3; s++) if ((ups == 1) == above[s]) lone = s;
			int p1 = k[(lone + 1) % 3], p2 = k[(lone + 2) % 3], L = k[lone];
			int s1 = cut(L, p1), s2 = cut(L, p2);
			if (ups == 1) next[s1] = s2; else next[s2] = s1;
		}
		var loops = new List<List<V2>>();
		var used = new HashSet<int>();   // (C++ std::map<int, bool>)
		foreach (var (st, en) in next) {
			if (used.Contains(st)) continue;
			var loop = new List<V2>();
			int cur = st, guard = 0;
			while (!used.Contains(cur) && next.ContainsKey(cur) && guard++ < 100000) { used.Add(cur); loop.Add(pts[cur]); cur = next[cur]; }
			if (loop.Count >= 3 && Math.Abs(L.area2(loop)) > 1e-4) loops.Add(loop);
		}
		// the outside of each piece (a hole would be wound the other way: an outline can't have one, so it's dropped)
		if (loops.Count > 1) {
			double big = 0; int bi = 0;
			for (int i = 0; i < loops.Count; i++) if (Math.Abs(L.area2(loops[i])) > big) { big = Math.Abs(L.area2(loops[i])); bi = i; }
			double s = L.area2(loops[bi]);
			var keep = new List<List<V2>>();
			foreach (var l in loops) if (L.area2(l) * s > 0) keep.Add(l);
			loops = keep;
		}
		return loops;
	}
}

file static class L {
	public static bool inTri(V2 p, V2 a, V2 b, V2 c) {
		static double s(V2 p1, V2 p2, V2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
		double d1 = s(p, a, b), d2 = s(p, b, c), d3 = s(p, c, a);
		return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
	}
	public static double area2(List<V2> p) {
		double a = 0;
		for (int i = 0; i < p.Count; i++) { V2 u = p[i], v = p[(i + 1) % p.Count]; a += u.x * v.y - v.x * u.y; }
		return a;
	}
}
