// Gunsmith3D - carves (see carve.hpp).
using P3 = PolyGun.csg.P3;   // (using csg::P3)
using static PolyGun.csg;    // (using csg::cross, csg::dot, csg::unit)

namespace PolyGun;

public static partial class carve {

	public static void frame(CarveDef c, out P3 u, out P3 v, out P3 d) {
		d = unit(new P3(c.dx, c.dy, c.dz));
		P3 u0 = new P3(1, 0, 0) - d * d.x;          // forward, laid flat across the cutter
		if (dot(u0, u0) < 0.01) u0 = new P3(0, 0, 1) - d * d.z;  // cutting along the bore: use the depth axis
		u0 = unit(u0);
		P3 v0 = cross(d, u0);
		double s = c.spin * L.PI_ / 180, cs = Math.Cos(s), sn = Math.Sin(s);
		u = u0 * cs + v0 * sn;
		v = v0 * cs - u0 * sn;
	}

	// (0.10.12, the owner's: "it's not possible to mirror parts with their cuts and it not be messed up") a cut reflected
	// across any plane (through o, facing n; in design mm, with z = atZ), exactly: where it goes in, its direction and the
	// shape's frame. A reflection turns a frame inside out, so the shape comes out flipped along u: every shape but the
	// round-over (cove) is the same flipped that way; a cove is turned a quarter and its width and height swapped.
	public static CarveDef reflected(CarveDef c, P3 o, P3 n) {
		n = unit(n);
		P3 R(P3 q) => q - n * (2 * dot(q, n));
		frame(c, out P3 u, out P3 v, out P3 d);
		P3 at = new P3(c.at.x, c.at.y, c.atZ);
		P3 at2 = o + R(at - o);
		CarveDef m = c;
		m.at = new V2(at2.x, at2.y); m.atZ = at2.z;
		P3 d2 = R(d), v2 = R(v);
		m.dx = d2.x; m.dy = d2.y; m.dz = d2.z;
		m.spin = 0;
		frame(m, out P3 u0, out P3 v0, out P3 dd);   // the frame at spin 0 for the new direction
		m.spin = Math.Atan2(-dot(v2, u0), dot(v2, v0)) * 180 / L.PI_;
		if (m.shape == "cove") { m.spin += 90; swap(ref m.w, ref m.h); }
		m.spin = Math.IEEERemainder(m.spin, 360.0);   // (std::remainder)
		if (Math.Abs(m.spin) < 1e-9) m.spin = 0;
		return m;
	}
	public static CarveDef mirrored(CarveDef c, int axis, double mid) {
		P3 o = new P3(axis == 0 ? mid : 0, axis == 1 ? mid : 0, axis == 2 ? mid : 0), n = new P3(axis == 0 ? 1.0 : 0, axis == 1 ? 1.0 : 0, axis == 2 ? 1.0 : 0);
		return reflected(c, o, n);
	}

	public static List<V2> shape2D(CarveDef c, int segs = 32) {
		double a = max(0.1, c.w) / 2, b = max(0.1, c.h) / 2;
		var o = new List<V2>();
		if (c.shape == "rect") o = new List<V2> { new V2(-a, -b), new V2(a, -b), new V2(a, b), new V2(-a, b) };
		else if (c.shape == "tri") o = new List<V2> { new V2(-a, -b), new V2(a, -b), new V2(0, b) };
		else if (c.shape == "cove") {  // (0.9.8) the space between a corner of the square and the circle through it: cut into an
			// edge it rounds it over. The square's corner is at +u +v; the arc is the circle round the opposite corner.
			int n = max(6, segs / 3);
			o.Add(new V2(a, b));
			for (int i = 0; i <= n; i++) { double t = L.PI_ / 2 * i / n; o.Add(new V2(-a + 2 * a * Math.Cos(t), -b + 2 * b * Math.Sin(t))); }
		}
		else if (c.shape == "half") {  // flat side along u at the bottom, round over the top
			int n = max(4, segs / 2);
			for (int i = 0; i <= n; i++) { double t = L.PI_ * i / n; o.Add(new V2(a * Math.Cos(t), -b + 2 * b * Math.Sin(t))); }
		} else {
			for (int i = 0; i < segs; i++) { double t = 2 * L.PI_ * i / segs; o.Add(new V2(a * Math.Cos(t), b * Math.Sin(t))); }
		}
		return o;
	}

	public static double leadIn(CarveDef c) { return 0.3 + 0.5 * max(c.w, c.h); }

	public static Prism prism(CarveDef c, BodyDef b) { return L.prismOf(c, b, shape2D(c)); }
	public static List<Prism> prisms(CarveDef c, BodyDef b) {
		if (c.shape != "cove") return new List<Prism> { prism(c, b) };
		// (concave: cut as convex wedges fanned from the square's corner, each a prism the cutting and the physics take as is)
		var o = shape2D(c);
		var @out = new List<Prism>();
		for (int i = 1; i + 1 < o.Count; i++) @out.Add(L.prismOf(c, b, new List<V2> { o[0], o[i], o[i + 1] }));
		return @out;
	}

	public static List<Poly> prismPolys(Prism p, CarveDef c, bool fanCaps = false) {
		frame(c, out P3 u, out P3 v, out P3 d);
		int n = p.lo.Count;
		var @out = new List<Poly>();
		void add(List<Vert> vs, P3 want) {   // faced along `want` (outward)
			Poly q = makePoly(copyList(vs));
			if (dot(q.pn, want) < 0) {
				vs = copyList(vs); vs.Reverse();
				q = makePoly(vs);
			}
			@out.Add(q);
		}
		List<Vert> lo = new(), hi = new();
		for (int i = 0; i < n; i++) { lo.Add(new Vert(p.lo[i], d * -1)); hi.Add(new Vert(p.hi[i], d)); }
		if (fanCaps)   // a concave outline that is star-shaped from its first corner (the cove): the ends as fans from it
			for (int i = 1; i + 1 < n; i++) { add(new List<Vert> { lo[0], lo[i], lo[i + 1] }, d * -1); add(new List<Vert> { hi[0], hi[i], hi[i + 1] }, d); }
		else { add(lo, d * -1); add(hi, d); }
		// side walls: outward from the outline's winding in the cutter's own plane (0.9.37: the old test against the middle
		// point turned a concave cove's arc walls inward), smooth where the outline turns only a little (round cutters),
		// flat across corners
		double area2 = 0;
		for (int i = 0; i < n; i++) {
			P3 a = p.lo[i], b = p.lo[(i + 1) % n];
			area2 += dot(a, u) * dot(b, v) - dot(b, u) * dot(a, v);
		}
		var fn = new P3[n];
		for (int i = 0; i < n; i++) {
			P3 e = p.lo[(i + 1) % n] - p.lo[i];
			double eu = dot(e, u), ev = dot(e, v);
			P3 nn = u * ev - v * eu;   // right of the edge: outward when the outline runs counter-clockwise
			if (area2 < 0) nn = nn * -1;
			fn[i] = unit(nn);
		}
		P3 vn(int edge, int vert) {
			int other = vert == edge ? (edge + n - 1) % n : (edge + 1) % n;  // the wall on the other side of that corner
			P3 e = fn[edge], o = fn[other];
			if (dot(e, o) < Math.Cos(25 * L.PI_ / 180)) return e;
			return unit(e + o);
		}
		for (int i = 0; i < n; i++) {
			int j = (i + 1) % n;
			add(new List<Vert> { new Vert(p.lo[i], vn(i, i)), new Vert(p.lo[j], vn(i, j)), new Vert(p.hi[j], vn(i, j)), new Vert(p.hi[i], vn(i, i)) }, fn[i]);
		}
		return @out;
	}

	public static List<Poly> cutPolys(CarveDef c, BodyDef b) {
		// (0.9.37) a cove is cut as one solid: cutting it as fanned wedges one after another left slivers and teeth along
		// the rounded edge where the wedges' shared faces met the part
		return prismPolys(prism(c, b), c, c.shape == "cove");
	}

	public static List<V2> section(Prism p, double z) {
		var pts = new List<V2>();
		void edge(P3 a, P3 b) {
			double da = a.z - z, db = b.z - z;
			if (Math.Abs(da) < 1e-9) pts.Add(new V2(a.x, a.y));
			if (da * db < 0) { double t = da / (da - db); pts.Add(new V2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t)); }
		}
		int n = p.lo.Count;
		for (int i = 0; i < n; i++) {
			int j = (i + 1) % n;
			edge(p.lo[i], p.lo[j]); edge(p.hi[i], p.hi[j]); edge(p.lo[i], p.hi[i]);
			if (Math.Abs(p.hi[i].z - z) < 1e-9) pts.Add(new V2(p.hi[i].x, p.hi[i].y));
		}
		return L.hull2(pts);
	}

	public static bool inConvex(List<V2> q, V2 p) {
		if (q.Count < 3) return false;
		bool pos = false, neg = false;
		for (int i = 0; i < q.Count; i++) {
			V2 a = q[i], b = q[(i + 1) % q.Count];
			double c = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
			if (c > 0) pos = true; else if (c < 0) neg = true;
			if (pos && neg) return false;
		}
		return true;
	}

	public static bool tilted(BodyDef b) { return Math.Abs(b.tiltX) > 1e-6 || Math.Abs(b.tiltY) > 1e-6; }
	public static void tiltMatrix(BodyDef b, double[][] R) {
		// + X leans the top (-y) toward the near side (+z); + Y swings the front (+x) toward the near side
		double ax = -b.tiltX * L.PI_ / 180, ay = -b.tiltY * L.PI_ / 180;
		double cx = Math.Cos(ax), sx = Math.Sin(ax), cy = Math.Cos(ay), sy = Math.Sin(ay);
		double[,] Rx = { { 1, 0, 0 }, { 0, cx, -sx }, { 0, sx, cx } };
		double[,] Ry = { { cy, 0, sy }, { 0, 1, 0 }, { -sy, 0, cy } };
		for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { R[i][j] = 0; for (int k = 0; k < 3; k++) R[i][j] += Ry[i, k] * Rx[k, j]; }
	}
	public static void tiltDepth(BodyDef b, out double z0, out double z1) {
		var R = mat3(); tiltMatrix(b, R);
		V2 c = centroidOf(b);
		double t = max(0.5, b.thick) / 2;
		z0 = 1e9; z1 = -1e9;
		foreach (var p in outlineOf(b)) foreach (double dz in new[] { -t, t }) {
			double z = R[2][0] * (p.x - c.x) + R[2][1] * (p.y - c.y) + R[2][2] * dz;
			z0 = min(z0, b.z + z); z1 = max(z1, b.z + z);
		}
	}
	public static List<List<V2>> tiltSection(BodyDef b, double z) {
		// a point (x, y) at depth z is in the part when R^T (its offset from the middle) lies in the outline, within the thickness
		var R = mat3(); tiltMatrix(b, R);
		V2 c = centroidOf(b);
		double t = max(0.5, b.thick) / 2, qz = z - b.z;
		// R^T rows: part.x = R[0][0] qx + R[1][0] qy + R[2][0] qz, part.y = R[0][1] qx + R[1][1] qy + R[2][1] qz, part.z = R[0][2] ...
		double m00 = R[0][0], m01 = R[1][0], m10 = R[0][1], m11 = R[1][1], det = m00 * m11 - m01 * m10;
		if (Math.Abs(det) < 0.25) {
			// (0.9.39) nearly edge on (leaned toward 90 degrees or past it): the old way divides by almost nothing, so the
			// part had no physics past 85 and the lean was capped there. Slice the turned solid itself instead.
			BodyDef f = b.Clone();
			f.tiltX = f.tiltY = 0; f.mesh = new MeshDef();
			meshFromPart(f);
			for (int pi = 0; pi < f.mesh.v.Count; pi++) {
				P3d p = f.mesh.v[pi];
				double[] q = { p.x - c.x, p.y - c.y, p.z - b.z }, r = new double[3];
				for (int i = 0; i < 3; i++) r[i] = R[i][0] * q[0] + R[i][1] * q[1] + R[i][2] * q[2];
				f.mesh.v[pi] = new P3d(c.x + r[0], c.y + r[1], b.z + r[2]);
			}
			return meshSection(f.mesh, z);
		}
		var poly = new List<V2>();
		foreach (var p in outlineOf(b)) {
			double px = p.x - c.x - R[2][0] * qz, py = p.y - c.y - R[2][1] * qz;
			double qx = (m11 * px - m01 * py) / det, qy = (-m10 * px + m00 * py) / det;
			poly.Add(new V2(qx, qy));
		}
		// within the thickness: -t <= R[0][2] qx + R[1][2] qy + R[2][2] qz <= t
		double a = R[0][2], bb = R[1][2], k = R[2][2] * qz;
		poly = L.clipHalf(poly, a, bb, t - k);
		if (poly.Count >= 3) poly = L.clipHalf(poly, -a, -bb, t + k);
		if (poly.Count < 3) return new List<List<V2>>();
		for (int i = 0; i < poly.Count; i++) { var p = poly[i]; p.x += c.x; p.y += c.y; poly[i] = p; }
		return new List<List<V2>> { poly };
	}

	// ---------------------------------------------------------------- hollow parts
	public static bool hollowOn(BodyDef b) { return b.hollow.on && !b.round && !tilted(b) && b.pts.Count >= 3; }
	public static List<V2> hollowInside(BodyDef b) {
		var P = b.pts;
		int n = P.Count;
		double a2 = 0;
		for (int i = 0; i < n; i++) a2 += P[i].x * P[(i + 1) % n].y - P[(i + 1) % n].x * P[i].y;
		double s = a2 > 0 ? 1 : -1;   // which side is inside
		// each edge moved in by its wall (an open edge: pushed 3 mm out, so the inside breaks through it)
		var ls = new List<(V2 p, V2 d)>();   // (C++: struct L { V2 p, d; })
		for (int i = 0; i < n; i++) {
			V2 a = P[i], c = P[(i + 1) % n];
			double dx = c.x - a.x, dy = c.y - a.y, l = hypot(dx, dy);
			if (l < 1e-9) { ls.Add((a, new V2(1, 0))); continue; }
			dx /= l; dy /= l;
			V2 @in = new V2(-dy * s, dx * s);   // the inward normal
			double w = L.edgeWall(b, i);
			double off = w > 0 ? w : -3;
			ls.Add((new V2(a.x + @in.x * off, a.y + @in.y * off), new V2(dx, dy)));
		}
		var @out = new List<V2>();
		for (int i = 0; i < n; i++) {   // the corner between edge i-1 and edge i
			var A = ls[(i + n - 1) % n]; var B = ls[i];
			double den = A.d.x * B.d.y - A.d.y * B.d.x;
			if (Math.Abs(den) < 1e-9) { @out.Add(B.p); continue; }
			double t = ((B.p.x - A.p.x) * B.d.y - (B.p.y - A.p.y) * B.d.x) / den;
			@out.Add(new V2(A.p.x + A.d.x * t, A.p.y + A.d.y * t));
		}
		double b2 = 0;
		for (int i = 0; i < n; i++) b2 += @out[i].x * @out[(i + 1) % n].y - @out[(i + 1) % n].x * @out[i].y;
		if (b2 * a2 <= 0 || Math.Abs(b2) < 1e-6) return new List<V2>();   // walls thicker than the part: nothing inside
		return @out;
	}
	public static List<List<V2>> hollowPieces(BodyDef b) {
		if (!hollowOn(b)) return new List<List<V2>>();
		return convexPieces(hollowInside(b));
	}
	// (0.10.17) a 3D part's cross-section: the loops that lie inside another loop an odd number of times are holes, not
	// solid. The holes go to the slab's cuts (in convex pieces, as the physics wants them); the rest stay its outlines.
	public static void splitHoles(List<List<V2>> loops, List<List<V2>> cav) {
		if (loops.Count < 2) return;
		static bool inside(List<V2> poly, V2 p) {
			bool @in = false;
			for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
				if (((poly[i].y > p.y) != (poly[j].y > p.y)) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) @in = !@in;
			return @in;
		}
		var solid = new List<List<V2>>();
		for (int i = 0; i < loops.Count; i++) {
			if (loops[i].Count < 3) continue;
			V2 m = new V2(0, 0);   // (a point just inside this loop's first edge, so a loop sharing corners with another still counts right)
			foreach (var q in loops[i]) { m.x += q.x; m.y += q.y; }
			m.x /= loops[i].Count; m.y /= loops[i].Count;
			V2 probe = loops[i][0];
			probe = new V2(probe.x + (m.x - probe.x) * 1e-3, probe.y + (m.y - probe.y) * 1e-3);
			int depth = 0;
			for (int j = 0; j < loops.Count; j++) if (j != i && loops[j].Count >= 3 && inside(loops[j], probe)) depth++;
			if (depth % 2 == 0) solid.Add(loops[i]);
			else foreach (var piece in convexPieces(loops[i])) cav.Add(piece);
		}
		if (solid.Count != 0) { loops.Clear(); loops.AddRange(solid); }
	}
	public static List<List<V2>> convexPieces(List<V2> @in) {
		if (@in.Count < 3) return new List<List<V2>>();
		if (L.convexLoop(@in)) return new List<List<V2>> { copyList(@in) };
		// ear clipping into triangles, then neighbours merged while they stay convex (Hertel-Mehlhorn)
		double a2 = 0;
		for (int i = 0; i < @in.Count; i++) a2 += @in[i].x * @in[(i + 1) % @in.Count].y - @in[(i + 1) % @in.Count].x * @in[i].y;
		var idx = new List<int>(@in.Count);
		for (int i = 0; i < @in.Count; i++) idx.Add(i);
		if (a2 < 0) idx.Reverse();
		var tris = new List<int[]>();
		int guard = 0;
		while (idx.Count > 3 && guard++ < 10000) {
			bool cut = false;
			for (int k = 0; k < idx.Count; k++) {
				int ia = idx[(k + idx.Count - 1) % idx.Count], ib = idx[k], ic = idx[(k + 1) % idx.Count];
				if (L.cross3(@in[ia], @in[ib], @in[ic]) <= 1e-9) continue;
				bool inside = false;
				foreach (int q in idx) {
					if (q == ia || q == ib || q == ic) continue;
					if (L.cross3(@in[ia], @in[ib], @in[q]) >= 0 && L.cross3(@in[ib], @in[ic], @in[q]) >= 0 && L.cross3(@in[ic], @in[ia], @in[q]) >= 0) { inside = true; break; }
				}
				if (inside) continue;
				tris.Add(new[] { ia, ib, ic });
				idx.RemoveAt(k);
				cut = true;
				break;
			}
			if (!cut) break;
		}
		if (idx.Count == 3) tris.Add(new[] { idx[0], idx[1], idx[2] });
		var polys = new List<List<int>>();
		foreach (var t in tris) polys.Add(new List<int> { t[0], t[1], t[2] });
		bool merged = true;
		while (merged) {
			merged = false;
			for (int i = 0; i < polys.Count && !merged; i++)
				for (int j = i + 1; j < polys.Count && !merged; j++) {
					var A = polys[i]; var B = polys[j];
					for (int a = 0; a < A.Count && !merged; a++) {
						int u = A[a], v = A[(a + 1) % A.Count];
						for (int bb = 0; bb < B.Count; bb++) {
							if (B[bb] != v || B[(bb + 1) % B.Count] != u) continue;   // the shared edge, the other way round
							var m = new List<int>();
							for (int q = 0; q < A.Count; q++) { m.Add(A[(a + 1 + q) % A.Count]); if (q == A.Count - 1) break; }
							// A from v round to u, then B's other corners from after u back to before v
							for (int q = 2; q < B.Count; q++) m.Add(B[(bb + q) % B.Count]);
							var pp = new List<V2>(); foreach (int q in m) pp.Add(@in[q]);
							if (L.convexLoop(pp)) { polys[i] = m; A = m; polys.RemoveAt(j); merged = true; }
							break;
						}
					}
				}
		}
		var @out = new List<List<V2>>();
		foreach (var p in polys) { var pp = new List<V2>(); foreach (int q in p) pp.Add(@in[q]); @out.Add(pp); }
		return @out;
	}
	public static void hollowDepth(BodyDef b, out double z0, out double z1) {
		double t = max(0.5, b.thick), sd = b.hollow.sides < 0 ? b.hollow.wall : b.hollow.sides;
		z0 = b.z - t / 2 + sd; z1 = b.z + t / 2 - sd;
		if (sd <= 0) { z0 -= 1; z1 += 1; }   // (open right through)
	}

	public static List<Slice> slices(BodyDef b, int maxSlices = 16) {
		bool meshed = meshShaped(b);   // a free 3D mesh: neither round nor tilted, whatever it says
		bool shaped = (depthShaped(b) && !b.round && !tilted(b)) || meshed;
		bool hol = hollowOn(b);
		if (b.carves.Count == 0 && !b.round && !tilted(b) && !shaped && !hol) return new List<Slice>();
		if (tilted(b) && !b.round && !meshed) {  // even slabs through the depth the tilted part spans (its carves show, but don't collide yet)
			tiltDepth(b, out double tz0, out double tz1);
			int tn = clamp((int)Math.Ceiling((tz1 - tz0) / 1.5), 3, max(3, maxSlices));
			var tout = new List<Slice>();
			for (int k = 0; k < tn; k++) {
				var sl = new Slice(); sl.z0 = tz0 + (tz1 - tz0) * k / tn; sl.z1 = tz0 + (tz1 - tz0) * (k + 1) / tn;
				sl.outlines = tiltSection(b, (sl.z0 + sl.z1) / 2);
				if (sl.outlines.Count != 0) tout.Add(sl);
			}
			return tout;
		}
		var P = new List<Prism>();
		foreach (var c in b.carves) foreach (var q in prisms(c, b)) P.Add(q);
		double t = max(0.5, b.thick), zA = b.z - t / 2, zB = b.z + t / 2;
		double ox0 = 1e9, oy0 = 1e9, ox1 = -1e9, oy1 = -1e9;
		foreach (var p in b.pts) { ox0 = min(ox0, p.x); oy0 = min(oy0, p.y); ox1 = max(ox1, p.x); oy1 = max(oy1, p.y); }
		if (meshed) foreach (var p in b.mesh.v) { ox0 = min(ox0, p.x); oy0 = min(oy0, p.y); ox1 = max(ox1, p.x); oy1 = max(oy1, p.y); }
		ox0 -= 20; oy0 -= 20; ox1 += 20; oy1 += 20;  // (bowed edges reach a little outside the control points)
		List<List<V2>> hp = hol ? hollowPieces(b) : new List<List<V2>>();
		double hz0 = 0, hz1 = 0;
		if (hol) hollowDepth(b, out hz0, out hz1);
		List<List<V2>> cutsAt(double z) {
			var cav = new List<List<V2>>();
			if (z > hz0 && z < hz1) foreach (var q in hp) cav.Add(copyList(q));   // the hollow inside
			foreach (var p in P) {
				var s = section(p, z);
				if (s.Count == 0) continue;
				L.Sig g = L.sigOf(s);
				if (g.a < 1e-4 || g.x1 < ox0 || g.x0 > ox1 || g.y1 < oy0 || g.y0 > oy1) continue;
				cav.Add(s);
			}
			return cav;
		}
		if (shaped) {   // shaped in depth: even slabs through all it spans, each its outline at that depth (less any cuts there)
			double z0, z1;
			if (meshed) meshSpan(b.mesh, out z0, out z1); else depthSpan(b, out z0, out z1);
			int sn = clamp((int)Math.Ceiling((z1 - z0) / 1.0), 3, max(3, maxSlices));
			var sout = new List<Slice>();
			for (int k = 0; k < sn; k++) {
				var sl = new Slice(); sl.z0 = z0 + (z1 - z0) * k / sn; sl.z1 = z0 + (z1 - z0) * (k + 1) / sn;
				double zm = (sl.z0 + sl.z1) / 2;
				sl.outlines = meshed ? meshSection(b.mesh, zm) : depthSection(b, zm);
				sl.cav = cutsAt(zm);
				if (meshed) splitHoles(sl.outlines, sl.cav);   // (0.10.17) a hole through the mesh is a hole in the physics too
				if (sl.outlines.Count == 0) continue;
				// (0.8.57) the same shape as the slab before it (a straight-sided stretch, no cut changing): one slab, not
				// several identical ones: the physics checks every slab against every part it meets
				if (sout.Count != 0 && Math.Abs(back(sout).z1 - sl.z0) < 1e-6 && L.sameCorners(back(sout).outlines, sl.outlines, 0.02) && L.same(back(sout).cav, sl.cav, 0.02))
					back(sout).z1 = sl.z1;
				else sout.Add(sl);
			}
			return sout;
		}
		var br = new List<double> { zA, zB };
		if (hol) { if (hz0 > zA && hz0 < zB) br.Add(hz0); if (hz1 > zA && hz1 < zB) br.Add(hz1); }
		if (b.round) {  // a round part changes all the way through: even slabs
			int rn = clamp((int)Math.Ceiling(t / 1.5), 4, 10);
			for (int k = 1; k < rn; k++) br.Add(zA + t * k / rn);
		}
		void shapeAt(Slice sl) {
			sl.cav = cutsAt((sl.z0 + sl.z1) / 2);
			if (b.round) sl.outlines = roundSection(b, (sl.z0 + sl.z1) / 2 - b.z);
		}
		foreach (var p in P)
			foreach (var ring in new[] { p.lo, p.hi })
				foreach (var q in ring) if (q.z > zA && q.z < zB) br.Add(q.z);
		br.Sort();
		var bp = new List<double>();
		foreach (double z in br) if (bp.Count == 0 || z - back(bp) > 1e-4) bp.Add(z);
		if (back(bp) < zB - 1e-9) bp[bp.Count - 1] = zB;
		var @out = new List<Slice>();
		for (int i = 0; i + 1 < bp.Count; i++) {
			double p = bp[i], q = bp[i + 1], e = min(1e-4, (q - p) / 4);
			bool vary = !L.same(cutsAt(p + e), cutsAt((p + q) / 2), 0.03) || !L.same(cutsAt(q - e), cutsAt((p + q) / 2), 0.03);
			int n = vary ? max(1, (int)Math.Ceiling((q - p) / 0.5)) : 1;
			for (int k = 0; k < n; k++) {
				var sl = new Slice(); sl.z0 = p + (q - p) * k / n; sl.z1 = p + (q - p) * (k + 1) / n;
				shapeAt(sl);
				if (!b.round && @out.Count != 0 && L.same(back(@out).cav, sl.cav, 0.05)) back(@out).z1 = sl.z1;  // no change: one slice
				else @out.Add(sl);
			}
		}
		// too many: merge the neighbours that differ least, weighted by how thick they are
		static double diff(Slice SA, Slice SB) {
			var A = SA.cav; var B = SB.cav;
			double d = 0, oa = 0, ob = 0;
			foreach (var q in SA.outlines) oa += L.sigOf(q).a;
			foreach (var q in SB.outlines) ob += L.sigOf(q).a;
			d += Math.Abs(oa - ob);
			if (A.Count != B.Count) { foreach (var q in A) d += L.sigOf(q).a; foreach (var q in B) d += L.sigOf(q).a; return d + 1; }
			for (int i = 0; i < A.Count; i++) {
				L.Sig a = L.sigOf(A[i]), b = L.sigOf(B[i]);
				d += Math.Abs(a.a - b.a) + Math.Abs(a.x0 - b.x0) + Math.Abs(a.x1 - b.x1) + Math.Abs(a.y0 - b.y0) + Math.Abs(a.y1 - b.y1);
			}
			return d;
		}
		while (@out.Count > max(1, maxSlices)) {
			int best = 0; double bc = 1e18;
			for (int i = 0; i + 1 < @out.Count; i++) {
				double c = diff(@out[i], @out[i + 1]) * (@out[i + 1].z1 - @out[i].z0);
				if (c < bc) { bc = c; best = i; }
			}
			@out[best].z1 = @out[best + 1].z1;
			shapeAt(@out[best]);
			@out.RemoveAt(best + 1);
		}
		if (b.round)  // depths the round part doesn't reach
			@out.RemoveAll(x => x.outlines.Count == 0);
		return @out;
	}

	public static bool material(List<V2> o, List<List<V2>> cav, ref double area, ref V2 cen, ref double J) {
		double y0 = 1e9, y1 = -1e9;
		foreach (var p in o) { y0 = min(y0, p.y); y1 = max(y1, p.y); }
		if (o.Count < 3 || y1 <= y0) return false;
		int rows = clamp((int)((y1 - y0) / 0.05), 200, 4000);
		double dy = (y1 - y0) / rows, A = 0, Sx = 0, Sy = 0, Sxx = 0, Syy = 0;
		var xs = new List<double>();
		var @in = new List<(double first, double second)>(); var cut = new List<(double first, double second)>();
		void crossings(List<V2> q, double y) {
			xs.Clear();
			for (int i = 0; i < q.Count; i++) {
				V2 a = q[i], b = q[(i + 1) % q.Count];
				if ((a.y <= y && y < b.y) || (b.y <= y && y < a.y)) xs.Add(a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y));
			}
			xs.Sort();
		}
		for (int r = 0; r < rows; r++) {
			double y = y0 + (r + 0.5) * dy;
			crossings(o, y);
			@in.Clear();
			for (int i = 0; i + 1 < xs.Count; i += 2) @in.Add((xs[i], xs[i + 1]));
			cut.Clear();
			foreach (var c in cav) { crossings(c, y); if (xs.Count >= 2) cut.Add((xs[0], back(xs))); }
			foreach (var c in cut) {  // take each cut out of the solid spans
				var nx = new List<(double first, double second)>();
				foreach (var s in @in) {
					if (c.second <= s.first || c.first >= s.second) { nx.Add(s); continue; }
					if (c.first > s.first) nx.Add((s.first, c.first));
					if (c.second < s.second) nx.Add((c.second, s.second));
				}
				@in = nx;
			}
			foreach (var s in @in) {
				double a = s.first, b = s.second, L = b - a;
				A += L * dy; Sx += (b * b - a * a) / 2 * dy; Sy += y * L * dy;
				Sxx += (b * b * b - a * a * a) / 3 * dy; Syy += (y * y * L + L * dy * dy / 12) * dy;
			}
		}
		if (A < 1e-6) return false;
		area = A; cen = new V2(Sx / A, Sy / A);
		J = max(0.0, Sxx + Syy - A * (cen.x * cen.x + cen.y * cen.y));
		return true;
	}

	public static double volume(BodyDef b) {
		List<V2> o = outlineOf(b);
		double a = 0;
		for (int i = 0; i < o.Count; i++) { V2 p = o[i], r = o[(i + 1) % o.Count]; a += p.x * r.y - r.x * p.y; }
		if (b.carves.Count == 0 && !b.round) return Math.Abs(a / 2) * b.thick;
		double v = 0;
		foreach (var s in slices(b)) {
			double ar = 0, J = 0; V2 c = new V2();
			if (s.outlines.Count == 0) { if (material(o, s.cav, ref ar, ref c, ref J)) v += ar * (s.z1 - s.z0); }
			else foreach (var q in s.outlines) if (material(q, s.cav, ref ar, ref c, ref J)) v += ar * (s.z1 - s.z0);
		}
		return v;
	}
	public static void moveCarves(BodyDef b, double dx, double dy) { for (int i = 0; i < b.carves.Count; i++) { var c = b.carves[i]; c.at.x += dx; c.at.y += dy; b.carves[i] = c; } }
	public static void mirrorCarves(BodyDef b, V2 a, V2 c) {   // across the side-view line a-c (the plane through it, straight across the gun)
		double lx = c.x - a.x, ly = c.y - a.y, l = hypot(lx, ly);
		if (l < 1e-12) return;
		for (int i = 0; i < b.carves.Count; i++) b.carves[i] = reflected(b.carves[i], new P3(a.x, a.y, 0), new P3(-ly / l, lx / l, 0));
	}
	public static void flipCarvesZ(BodyDef b) { for (int i = 0; i < b.carves.Count; i++) b.carves[i] = reflected(b.carves[i], new P3(0, 0, 0), new P3(0, 0, 1)); }   // across the part's middle plane (z)
	public static void rethick(BodyDef b, double oldThick) {
		double o = max(0.5, oldThick) / 2, n = max(0.5, b.thick) / 2;
		for (int i = 0; i < b.carves.Count; i++) {
			var c = b.carves[i];
			if (Math.Abs(c.atZ - o) < 0.05) c.atZ = n;
			else if (Math.Abs(c.atZ + o) < 0.05) c.atZ = -n;
			b.carves[i] = c;
		}
	}
}

file static class L {
	public const double PI_ = 3.14159265358979323846;

	public static carve.Prism prismOf(CarveDef c, BodyDef b, List<V2> shape) {
		carve.frame(c, out P3 u, out P3 v, out P3 d);
		double lead = carve.leadIn(c), deep = c.depth > 0 ? c.depth : 2000.0;
		P3 s = new P3(c.at.x, c.at.y, b.z + c.atZ) - d * lead;
		var p = new carve.Prism();
		foreach (var q in shape) {
			P3 a = s + u * q.x + v * q.y;
			p.lo.Add(a);
			p.hi.Add(a + d * (lead + deep));
		}
		return p;
	}

	public static List<V2> hull2(List<V2> p) {   // (C++ takes p by value: the caller's list is sorted here, it's not used again)
		p.Sort((a, b) => (a.x < b.x || (a.x == b.x && a.y < b.y)) ? -1 : (b.x < a.x || (b.x == a.x && b.y < a.y)) ? 1 : 0);
		if (p.Count < 3) return new List<V2>();
		static double cr(V2 o, V2 a, V2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
		var h = new V2[2 * p.Count];
		int k = 0;
		for (int i = 0; i < p.Count; i++) { while (k >= 2 && cr(h[k - 2], h[k - 1], p[i]) <= 1e-12) k--; h[k++] = p[i]; }
		for (int i = p.Count - 1, t = k + 1; i-- > 0;) { while (k >= t && cr(h[k - 2], h[k - 1], p[i]) <= 1e-12) k--; h[k++] = p[i]; }
		var r = new List<V2>(k - 1);
		for (int i = 0; i < k - 1; i++) r.Add(h[i]);   // h.resize(k - 1)
		return r.Count >= 3 ? r : new List<V2>();
	}

	public static double area2(List<V2> q) {
		double a = 0;
		for (int i = 0; i < q.Count; i++) { V2 p = q[i], r = q[(i + 1) % q.Count]; a += p.x * r.y - r.x * p.y; }
		return a / 2;
	}

	// A cut's fingerprint, to tell whether the cuts change between two depths.
	public struct Sig { public double a, x0, y0, x1, y1; public Sig(double a, double x0, double y0, double x1, double y1) { this.a = a; this.x0 = x0; this.y0 = y0; this.x1 = x1; this.y1 = y1; } }
	public static Sig sigOf(List<V2> q) {
		Sig s = new Sig(Math.Abs(area2(q)), 1e9, 1e9, -1e9, -1e9);
		foreach (var p in q) { s.x0 = min(s.x0, p.x); s.y0 = min(s.y0, p.y); s.x1 = max(s.x1, p.x); s.y1 = max(s.y1, p.y); }
		if (q.Count == 0) s = new Sig(0, 0, 0, 0, 0);
		return s;
	}
	public static bool same(List<List<V2>> A, List<List<V2>> B, double tol) {
		if (A.Count != B.Count) return false;
		for (int i = 0; i < A.Count; i++) {
			Sig a = sigOf(A[i]), b = sigOf(B[i]);
			if (Math.Abs(a.x0 - b.x0) > tol || Math.Abs(a.y0 - b.y0) > tol || Math.Abs(a.x1 - b.x1) > tol || Math.Abs(a.y1 - b.y1) > tol) return false;
			if (Math.Abs(a.a - b.a) > max(0.02, 0.02 * max(a.a, b.a))) return false;
		}
		return true;
	}

	// two sets of outlines with the same corners (within tol mm, in any order): a straight-sided stretch of a 3D shape
	public static bool sameCorners(List<List<V2>> A, List<List<V2>> B, double tol) {
		if (A.Count != B.Count) return false;
		for (int i = 0; i < A.Count; i++) {
			if (A[i].Count != B[i].Count) return false;
			for (int pass = 0; pass < 2; pass++) {
				var P = pass != 0 ? B[i] : A[i]; var Q = pass != 0 ? A[i] : B[i];
				foreach (var p in P) {
					bool hit = false;
					foreach (var q in Q) if (Math.Abs(p.x - q.x) <= tol && Math.Abs(p.y - q.y) <= tol) { hit = true; break; }
					if (!hit) return false;
				}
			}
		}
		return true;
	}

	public static List<V2> clipHalf(List<V2> poly, double a, double bb, double c) {  // keep a*x + b*y <= c
		var @out = new List<V2>();
		for (int i = 0; i < poly.Count; i++) {
			V2 p = poly[i], q = poly[(i + 1) % poly.Count];
			double fp = a * p.x + bb * p.y - c, fq = a * q.x + bb * q.y - c;
			if (fp <= 0) @out.Add(p);
			if ((fp < 0) != (fq < 0) && Math.Abs(fp - fq) > 1e-12) { double t = fp / (fp - fq); @out.Add(new V2(p.x + (q.x - p.x) * t, p.y + (q.y - p.y) * t)); }
		}
		return @out;
	}

	public static double edgeWall(BodyDef b, int i) {
		double e = i < b.hollow.edges.Count ? b.hollow.edges[i] : -1;
		return e < 0 ? b.hollow.wall : e;
	}

	public static double cross3(V2 a, V2 b, V2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }
	public static bool convexLoop(List<V2> p) {
		double sg = 0;
		for (int i = 0; i < p.Count; i++) {
			double c = cross3(p[i], p[(i + 1) % p.Count], p[(i + 2) % p.Count]);
			if (Math.Abs(c) < 1e-9) continue;
			if (sg == 0) sg = c; else if ((c > 0) != (sg > 0)) return false;
		}
		return true;
	}
}
