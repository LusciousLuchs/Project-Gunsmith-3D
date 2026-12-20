// Gunsmith3D - parts made as free 3D meshes (see MeshDef): building one from a part, its triangles, where a plane at a
// depth cuts it (the physics' slabs), keeping the part's outline in step, and the editing operations (ring cuts,
// extrusions, removing corners).
// (meshpart.cpp. C++ locals named `L` (a face's loop) are `Lf` here: `L` is this file's helper class.)
namespace PolyGun;

public static partial class G {
	public static bool meshShaped(BodyDef b) => b.mesh.v.Count >= 4 && b.mesh.f.Count >= 4;

	public static P3d meshFaceNormal(MeshDef m, int f) {
		P3d n = L.newell(m, m.f[f]);
		double l = L.len(n);
		return l > 1e-12 ? L.mul(n, 1 / l) : new P3d(0, 0, 1);
	}
	public static P3d meshFaceCentre(MeshDef m, int f) {
		P3d c = new P3d(0, 0, 0);
		foreach (int i in m.f[f]) c = L.add(c, m.v[i]);
		return m.f[f].Count == 0 ? c : L.mul(c, 1.0 / m.f[f].Count);
	}

	public static void meshOrient(MeshDef m) {
		// neighbours agree: two faces sharing an edge run along it opposite ways; then the whole is turned outward
		var byEdge = new Dictionary<(int, int), List<int>>();   // (std::map: only looked up)
		for (int f = 0; f < m.f.Count; f++)
			for (int i = 0; i < m.f[f].Count; i++) L.at(byEdge, L.key(m.f[f][i], m.f[f][(i + 1) % m.f[f].Count])).Add(f);
		bool runs(int f, int a, int b) {   // does face f go a -> b?
			var Lf = m.f[f];
			for (int i = 0; i < Lf.Count; i++) if (Lf[i] == a && Lf[(i + 1) % Lf.Count] == b) return true;
			return false;
		}
		var seen = new bool[m.f.Count];
		for (int s = 0; s < m.f.Count; s++) {
			if (seen[s]) continue;
			var todo = new List<int> { s }; seen[s] = true;
			while (todo.Count > 0) {
				int f = popBack(todo);
				var Lf = new List<int>(m.f[f]);
				for (int i = 0; i < Lf.Count; i++) {
					int a = Lf[i], b = Lf[(i + 1) % Lf.Count];
					foreach (int g in L.at(byEdge, L.key(a, b))) {
						if (g == f || seen[g]) continue;
						if (runs(g, a, b)) m.f[g].Reverse();
						seen[g] = true; todo.Add(g);
					}
				}
			}
		}
		double vol = 0;   // (signed: positive when the faces wind outward)
		var tri = new List<int>();
		meshTriangles(m, tri);
		for (int t = 0; t + 2 < tri.Count; t += 3) vol += L.dot(m.v[tri[t]], L.cross(m.v[tri[t + 1]], m.v[tri[t + 2]]));
		if (vol < 0) foreach (var f in m.f) f.Reverse();
	}

	public static void meshTriangles(MeshDef m, List<int> tri, List<int> faceOf = null) {
		tri.Clear();
		faceOf?.Clear();
		for (int f = 0; f < m.f.Count; f++) {
			var Lf = m.f[f];
			if (Lf.Count < 3) continue;
			P3d n = L.newell(m, Lf);
			void push(int a, int b, int c) {
				P3d tn = L.cross(L.sub(m.v[b], m.v[a]), L.sub(m.v[c], m.v[a]));
				if (L.dot(tn, n) < 0) swap(ref b, ref c);
				tri.Add(a); tri.Add(b); tri.Add(c);
				faceOf?.Add(f);
			}
			if (Lf.Count == 3) { push(Lf[0], Lf[1], Lf[2]); continue; }
			// flatten it onto the plane it faces most, and cut it into triangles there (it may be concave)
			double ax = Math.Abs(n.x), ay = Math.Abs(n.y), az = Math.Abs(n.z);
			var p = new List<V2>();
			foreach (int i in Lf) {
				P3d q = m.v[i];
				p.Add(az >= ax && az >= ay ? new V2(q.x, q.y) : ay >= ax ? new V2(q.x, q.z) : new V2(q.y, q.z));
			}
			List<int> t = triangulateOutline(p);
			if (t.Count < 3) { for (int i = 1; i + 1 < Lf.Count; i++) push(Lf[0], Lf[i], Lf[i + 1]); continue; }
			for (int k = 0; k + 2 < t.Count; k += 3) push(Lf[t[k]], Lf[t[k + 1]], Lf[t[k + 2]]);
		}
	}

	public static void meshSpan(MeshDef m, out double z0, out double z1) {
		z0 = 1e18; z1 = -1e18;
		foreach (var p in m.v) { z0 = min(z0, p.z); z1 = max(z1, p.z); }
		if (z0 > z1) z0 = z1 = 0;
	}

	public static List<List<V2>> meshSection(MeshDef m, double z) {
		var tri = new List<int>();
		meshTriangles(m, tri);
		// every triangle the plane crosses gives a piece of line between two of its edges; the pieces join up edge to edge
		double side(int i) { double s = m.v[i].z - z; return s >= 0 ? (s < 1e-9 ? 1e-9 : s) : s; }
		var link = new SortedDictionary<(int, int), List<(int, int)>>();   // (std::map: walked in key order)
		var at = new Dictionary<(int, int), V2>();
		for (int t = 0; t + 2 < tri.Count; t += 3) {
			int[] id = { tri[t], tri[t + 1], tri[t + 2] };
			var cross = new List<(int, int)>();
			for (int k = 0; k < 3; k++) {
				int a = id[k], b = id[(k + 1) % 3];
				double sa = side(a), sb = side(b);
				if ((sa > 0) == (sb > 0)) continue;
				var e = L.key(a, b);
				if (!at.ContainsKey(e)) {
					double u = sa / (sa - sb);
					P3d A = m.v[a], B = m.v[b];
					at[e] = new V2(A.x + (B.x - A.x) * u, A.y + (B.y - A.y) * u);
				}
				cross.Add(e);
			}
			if (cross.Count == 2) { L.at(link, cross[0]).Add(cross[1]); L.at(link, cross[1]).Add(cross[0]); }
		}
		var @out = new List<List<V2>>();
		var used = new HashSet<(int, int)>();
		foreach (var e0 in link.Keys) {
			if (used.Contains(e0)) continue;
			var loop = new List<V2>();
			(int, int) prev = (-1, -1), cur = e0;
			bool closed = false;
			for (int guard = 0; guard < 100000; guard++) {
				used.Add(cur);
				loop.Add(at[cur]);
				var n = link[cur];
				(int, int) nx = (-1, -1);
				foreach (var c in n) if (c != prev && (!used.Contains(c) || (c == e0 && loop.Count > 2))) { nx = c; break; }
				if (nx.Item1 < 0) break;
				if (nx == e0) { closed = true; break; }
				prev = cur; cur = nx;
			}
			if (!closed || loop.Count < 3) continue;
			// drop corners that lie on a straight line (the triangles' own edges cross the plane there)
			var clean = new List<V2>();
			for (int i = 0; i < loop.Count; i++) {
				V2 a = loop[(i + loop.Count - 1) % loop.Count], b = loop[i], c = loop[(i + 1) % loop.Count];
				double cr = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
				double l = hypot(b.x - a.x, b.y - a.y) * hypot(c.x - b.x, c.y - b.y);
				if (l < 1e-12 || Math.Abs(cr) > 1e-6 * l) clean.Add(b);
			}
			if (clean.Count >= 3 && Math.Abs(L.area2(clean)) > 0.02) @out.Add(clean);
		}
		return @out;
	}

	public static void meshFromPart(BodyDef b) {
		if (meshShaped(b) || b.pts.Count < 3) return;
		var N = new List<P3d>();
		var F = new List<P3d>();
		if (depthShaped(b)) depthRings(b, N, F);
		else {
			double t = max(0.5, b.thick) / 2;
			foreach (var p in outlineOf(b)) { N.Add(new P3d(p.x, p.y, b.z + t)); F.Add(new P3d(p.x, p.y, b.z - t)); }
		}
		int n = N.Count;
		if (n < 3) return;
		var m = new MeshDef();
		m.v = new List<P3d>(N);
		m.v.AddRange(F);
		var nearF = new List<int>();
		var farF = new List<int>();
		for (int i = 0; i < n; i++) { nearF.Add(i); farF.Add(2 * n - 1 - i); }
		m.f.Add(nearF); m.f.Add(farF);
		for (int i = 0; i < n; i++) { int j = (i + 1) % n; m.f.Add(new List<int> { i, j, n + j, n + i }); }
		meshOrient(m);
		b.mesh = m;
		b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); b.depthRef.Clear();
		b.meshRef.Clear();
		meshSync(b);
	}

	public static void meshSync(BodyDef b) {
		if (!meshShaped(b)) { b.mesh = new MeshDef(); b.meshRef.Clear(); return; }
		MeshDef m = b.mesh;
		{   // nothing changed since last time (it's called every frame): nothing to do
			bool same = b.meshSig != 0 && b.meshRef.Count == b.pts.Count && b.z == b.meshRefZ && b.thick == b.meshRefThick && !carve.tilted(b);
			for (int i = 0; same && i < b.pts.Count; i++) same = b.pts[i].x == b.meshRef[i].x && b.pts[i].y == b.meshRef[i].y;
			if (same && L.meshFingerprint(m) == b.meshSig) return;
		}
		// the outline moved, turned or flipped as a whole: the mesh goes with it (reshaping the outline does nothing)
		var A = b.meshRef; var B = b.pts;
		bool moved = A.Count == B.Count && A.Count >= 2;
		if (moved) { moved = false; for (int i = 0; i < A.Count && !moved; i++) moved = A[i].x != B[i].x || A[i].y != B[i].y; }
		if (moved) {
			V2 ca = new V2(0, 0), cb = new V2(0, 0);
			for (int i = 0; i < A.Count; i++) { ca.x += A[i].x; ca.y += A[i].y; cb.x += B[i].x; cb.y += B[i].y; }
			ca.x /= A.Count; ca.y /= A.Count; cb.x /= B.Count; cb.y /= B.Count;
			double best = 1e30, bc = 1, bs = 0; int bflip = 1;
			foreach (int flip in new[] { 1, -1 }) {
				double sxx = 0, sxy = 0;
				for (int i = 0; i < A.Count; i++) {
					double ax = (A[i].x - ca.x) * flip, ay = A[i].y - ca.y, bx = B[i].x - cb.x, by = B[i].y - cb.y;
					sxx += ax * bx + ay * by; sxy += ax * by - ay * bx;
				}
				double th = Math.Atan2(sxy, sxx), c = Math.Cos(th), s = Math.Sin(th), worst = 0;
				for (int i = 0; i < A.Count; i++) {
					double ax = (A[i].x - ca.x) * flip, ay = A[i].y - ca.y;
					worst = L.fmax(worst, hypot(c * ax - s * ay + cb.x - B[i].x, s * ax + c * ay + cb.y - B[i].y));
				}
				if (worst < best) { best = worst; bc = c; bs = s; bflip = flip; }
			}
			if (best < 0.01) {
				for (int k = 0; k < m.v.Count; k++) {
					var p = m.v[k];
					double ax = (p.x - ca.x) * bflip, ay = p.y - ca.y; p.x = bc * ax - bs * ay + cb.x; p.y = bs * ax + bc * ay + cb.y;
					m.v[k] = p;
				}
				if (bflip < 0) foreach (var f in m.f) f.Reverse();
			}
		}
		if (carve.tilted(b)) {   // leaned (the rotation rings): the lean goes into the corners themselves
			double[][] R = carve.mat3(); carve.tiltMatrix(b, R);
			V2 c = centroidOf(b);
			for (int k = 0; k < m.v.Count; k++) {
				var p = m.v[k];
				double[] q = { p.x - c.x, p.y - c.y, p.z - b.z }, r = new double[3];
				for (int i = 0; i < 3; i++) r[i] = R[i][0] * q[0] + R[i][1] * q[1] + R[i][2] * q[2];
				m.v[k] = new P3d(c.x + r[0], c.y + r[1], b.z + r[2]);
			}
			b.tiltX = b.tiltY = 0;
		}
		if (b.meshRef.Count > 0 && b.meshRefThick > 0 && (b.z != b.meshRefZ || b.thick != b.meshRefThick)) {   // moved in depth, or made thicker
			double k = max(0.5, b.thick) / b.meshRefThick;
			for (int i = 0; i < m.v.Count; i++) { var p = m.v[i]; p.z = b.z + (p.z - b.meshRefZ) * k; m.v[i] = p; }
		}
		// then the outline from the mesh: its depth, its thickness, and its biggest cross-section for the side view
		meshSpan(m, out double z0, out double z1);
		b.z = (z0 + z1) / 2;
		b.thick = max(0.5, z1 - z0);
		{
			var best = new List<V2>();
			double ba = 0;
			for (int k = 1; k <= 11; k++) {
				double z = z0 + (z1 - z0) * k / 12.0;
				foreach (var s in meshSection(m, z)) { double a = Math.Abs(L.area2(s)); if (a > ba) { ba = a; best = s; } }
			}
			if (best.Count >= 3) {
				if (best.Count > MAX_CORNERS) resize(best, MAX_CORNERS);
				b.pts = best;
			}
		}
		b.rad = listOf(b.pts.Count, 0.0);
		b.bulge = listOf(b.pts.Count, 0.0);
		b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); b.depthRef.Clear();
		b.meshRef = copyList(b.pts); b.meshRefZ = b.z; b.meshRefThick = b.thick;
		b.meshSig = L.meshFingerprint(m);
	}

	public static List<int> meshCut(MeshDef m, int axis, double at) {
		var made = new Dictionary<(int, int), int>();   // (std::map: only looked up)
		var added = new List<int>();
		double off(int i) => L.coord(m.v[i], axis) - at;
		const double EPS = 1e-6;
		int cutAt(int a, int b) {
			var e = L.key(a, b);
			if (made.TryGetValue(e, out int was)) return was;
			double sa = off(a), sb = off(b), u = sa / (sa - sb);
			m.v.Add(L.add(m.v[a], L.mul(L.sub(m.v[b], m.v[a]), u)));
			int id = m.v.Count - 1;
			made[e] = id; added.Add(id);
			return id;
		}
		var @out = new List<List<int>>();
		foreach (var Lf in m.f) {
			var R = new List<int>();
			var onAt = new List<int>();   // positions in R that lie on the plane
			for (int i = 0; i < Lf.Count; i++) {
				int a = Lf[i], b = Lf[(i + 1) % Lf.Count];
				if (Math.Abs(off(a)) < EPS) onAt.Add(R.Count);
				R.Add(a);
				double sa = off(a), sb = off(b);
				if (Math.Abs(sa) >= EPS && Math.Abs(sb) >= EPS && (sa > 0) != (sb > 0)) { onAt.Add(R.Count); R.Add(cutAt(a, b)); }
			}
			int k = R.Count;
			if (onAt.Count == 2 && (onAt[1] - onAt[0]) > 1 && (onAt[1] - onAt[0]) < k - 1) {   // split in two along the cut
				var P = new List<int>();
				var Q = new List<int>();
				for (int i = onAt[0]; i <= onAt[1]; i++) P.Add(R[i]);
				for (int i = onAt[1]; i != onAt[0]; i = (i + 1) % k) Q.Add(R[i]);
				Q.Add(R[onAt[0]]);
				@out.Add(P); @out.Add(Q);
			} else @out.Add(R);
		}
		m.f = @out;
		return added;
	}

	public static List<int> meshExtrude(MeshDef m, int face, double dist) {
		if (face < 0 || face >= m.f.Count) return new List<int>();
		var Lf = new List<int>(m.f[face]);
		P3d n = meshFaceNormal(m, face);
		var top = new List<int>();
		foreach (int i in Lf) { m.v.Add(L.add(m.v[i], L.mul(n, dist))); top.Add(m.v.Count - 1); }
		for (int i = 0; i < Lf.Count; i++) {
			int j = (i + 1) % Lf.Count;
			m.f.Add(new List<int> { Lf[i], Lf[j], top[j], top[i] });
		}
		m.f[face] = new List<int>(top);   // (a copy, as C++'s assignment: meshOrient may turn the face round, not `top`)
		meshOrient(m);
		return top;
	}

	public static List<int> meshExtrudeFaces(MeshDef m, List<int> facesIn, double dist) {
		var faces = new List<int>();
		foreach (int f in facesIn) if (f >= 0 && f < m.f.Count && !faces.Contains(f)) faces.Add(f);
		if (faces.Count == 0) return new List<int>();
		if (faces.Count == 1) return meshExtrude(m, faces[0], dist);
		// each corner of the picked faces: its outward direction (the picked faces round it, averaged) and its copy
		var dir = new SortedDictionary<int, P3d>();
		foreach (int f in faces) {
			P3d n = meshFaceNormal(m, f);
			foreach (int v in m.f[f]) { dir.TryGetValue(v, out P3d d); dir[v] = L.add(d, n); }
		}
		var copy = new SortedDictionary<int, int>();
		foreach (var kv in dir) {
			int v = kv.Key; P3d d = kv.Value;
			double l = Math.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
			P3d n = l > 1e-12 ? L.mul(d, 1 / l) : new P3d(0, 0, 0);
			m.v.Add(L.add(m.v[v], L.mul(n, dist)));
			copy[v] = m.v.Count - 1;
		}
		// the outside edges of the picked block: an edge whose other face isn't picked
		var inside = new HashSet<(int, int)>();
		foreach (int f in faces) { var Lf = m.f[f]; for (int i = 0; i < Lf.Count; i++) inside.Add((Lf[i], Lf[(i + 1) % Lf.Count])); }
		var sides = new List<List<int>>();
		foreach (int f in faces) {
			var Lf = m.f[f];
			for (int i = 0; i < Lf.Count; i++) {
				int a = Lf[i], b = Lf[(i + 1) % Lf.Count];
				if (inside.Contains((b, a))) continue;   // (shared with another picked face: no wall there)
				sides.Add(new List<int> { a, b, copy[b], copy[a] });
			}
		}
		foreach (int f in faces) { var Lf = m.f[f]; for (int i = 0; i < Lf.Count; i++) Lf[i] = copy[Lf[i]]; }
		foreach (var q in sides) m.f.Add(q);
		meshOrient(m);
		var moved = new List<int>();
		foreach (var kv in copy) moved.Add(kv.Value);
		return moved;
	}

	public static int meshMergeVerts(MeshDef m, List<int> vertsIn, P3d at) {
		var join = new SortedSet<int>();
		foreach (int v in vertsIn) if (v >= 0 && v < m.v.Count) join.Add(v);
		if (join.Count < 2) return -1;
		int keep = join.Min;
		var r = new MeshDef();
		var remap = listOf(m.v.Count, -1);
		for (int i = 0; i < m.v.Count; i++) {
			if (join.Contains(i) && i != keep) continue;
			remap[i] = r.v.Count;
			r.v.Add(i == keep ? at : m.v[i]);
		}
		foreach (int v in join) remap[v] = remap[keep];
		foreach (var f in m.f) {
			var Lf = new List<int>();
			foreach (int v in f) { int w = remap[v]; if (Lf.Count == 0 || back(Lf) != w) Lf.Add(w); }
			while (Lf.Count > 1 && Lf[0] == back(Lf)) popBack(Lf);
			if (Lf.Count >= 3) r.f.Add(Lf);
		}
		// corners left on no face go
		var used = new bool[r.v.Count];
		foreach (var f in r.f) foreach (int v in f) used[v] = true;
		var c = new MeshDef(); var re = listOf(r.v.Count, -1);
		for (int i = 0; i < r.v.Count; i++) if (used[i]) { re[i] = c.v.Count; c.v.Add(r.v[i]); }
		foreach (var f in r.f) { var Lf = new List<int>(); foreach (int v in f) Lf.Add(re[v]); c.f.Add(Lf); }
		if (c.v.Count < 4 || c.f.Count < 4) return -1;
		meshOrient(c);
		int joined = re[remap[keep]];
		L.assign(m, c);   // m = c
		return joined;
	}

	public static bool meshConnect(MeshDef m, int a, int b) {
		if (a == b || a < 0 || b < 0 || a >= m.v.Count || b >= m.v.Count) return false;
		for (int f = 0; f < m.f.Count; f++) {
			var Lf = new List<int>(m.f[f]);
			int ia = -1, ib = -1;
			for (int k = 0; k < Lf.Count; k++) { if (Lf[k] == a) ia = k; if (Lf[k] == b) ib = k; }
			if (ia < 0 || ib < 0) continue;
			int n = Lf.Count;
			if ((ia + 1) % n == ib || (ib + 1) % n == ia) return false;   // (already an edge)
			var one = new List<int>();
			var two = new List<int>();
			for (int k = ia; ; k = (k + 1) % n) { one.Add(Lf[k]); if (k == ib) break; }
			for (int k = ib; ; k = (k + 1) % n) { two.Add(Lf[k]); if (k == ia) break; }
			m.f[f] = one;
			m.f.Add(two);
			return true;
		}
		return false;
	}

	public static int meshSplitEdge(MeshDef m, int a, int b, double t = 0.5) {
		if (a == b || a < 0 || b < 0 || a >= m.v.Count || b >= m.v.Count) return -1;
		t = clamp(t, 0.01, 0.99);
		int nv = -1;
		foreach (var Lf in m.f) {
			int n = Lf.Count;
			for (int k = 0; k < n; k++) {
				int p = Lf[k], q = Lf[(k + 1) % n];
				if (!((p == a && q == b) || (p == b && q == a))) continue;
				if (nv < 0) {
					P3d A = m.v[a], B = m.v[b];
					m.v.Add(new P3d(A.x + (B.x - A.x) * t, A.y + (B.y - A.y) * t, A.z + (B.z - A.z) * t));
					nv = m.v.Count - 1;
				}
				Lf.Insert(k + 1, nv);
				break;
			}
		}
		return nv;
	}

	public static int splitSideEdge(BodyDef b, int v, double t = 0.5) {
		int na = 0, nb = 0;
		if (!L.sideEdgeEnds(b, v, ref na, ref nb)) return -1;
		int r = meshSplitEdge(b.mesh, na, nb, t);
		if (r >= 0) meshSync(b);
		return r;
	}
	public static List<int> splitAllSideEdges(BodyDef b) {
		if (b.round || carve.tilted(b) || b.pts.Count < 3) return new List<int>();
		if (!meshShaped(b)) meshFromPart(b);
		if (!meshShaped(b)) return new List<int>();
		meshSpan(b.mesh, out double z0, out double z1);
		List<int> r = meshCut(b.mesh, 2, (z0 + z1) / 2);
		if (r.Count > 0) meshSync(b);
		return r;
	}

	public static bool meshRemoveVerts(MeshDef m, List<int> verts) {
		var gone = new HashSet<int>(verts);
		if (gone.Count == 0 || (ulong)m.v.Count - (ulong)gone.Count < 4) return false;   // (size_t: wraps as in C++)
		var r = new MeshDef();
		var remap = listOf(m.v.Count, -1);
		for (int i = 0; i < m.v.Count; i++) if (!gone.Contains(i)) { remap[i] = r.v.Count; r.v.Add(m.v[i]); }
		foreach (var f in m.f) {
			var Lf = new List<int>();
			foreach (int i in f) if (remap[i] >= 0) Lf.Add(remap[i]);
			if (Lf.Count >= 3) r.f.Add(Lf);
		}
		L.fillHoles(r);
		if (r.f.Count < 4) return false;
		meshOrient(r);
		L.assign(m, r);   // m = r
		return true;
	}
}

file static class L {
	public static P3d sub(P3d a, P3d b) => new P3d(a.x - b.x, a.y - b.y, a.z - b.z);
	public static P3d add(P3d a, P3d b) => new P3d(a.x + b.x, a.y + b.y, a.z + b.z);
	public static P3d mul(P3d a, double s) => new P3d(a.x * s, a.y * s, a.z * s);
	public static double dot(P3d a, P3d b) => a.x * b.x + a.y * b.y + a.z * b.z;
	public static P3d cross(P3d a, P3d b) => new P3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	public static double len(P3d a) => Math.Sqrt(dot(a, a));
	public static double coord(P3d p, int axis) => axis == 0 ? p.x : axis == 1 ? p.y : p.z;
	// using Edge = std::pair<int, int>
	public static (int, int) key(int a, int b) => a < b ? (a, b) : (b, a);
	// std::fmax (a NaN loses)
	public static double fmax(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : a < b ? b : a;
	// map[k] (made if it isn't there)
	public static V at<K, V>(IDictionary<K, V> d, K k) where V : new() {
		if (!d.TryGetValue(k, out V v)) { v = new V(); d[k] = v; }
		return v;
	}
	// `m = c` for a MeshDef passed by reference (it holds only these)
	public static void assign(MeshDef to, MeshDef from) { to.v = from.v; to.f = from.f; }

	public static P3d newell(MeshDef m, List<int> Lf) {
		P3d n = new P3d(0, 0, 0);
		for (int i = 0; i < Lf.Count; i++) {
			P3d a = m.v[Lf[i]]; P3d b = m.v[Lf[(i + 1) % Lf.Count]];
			n.x += (a.y - b.y) * (a.z + b.z); n.y += (a.z - b.z) * (a.x + b.x); n.z += (a.x - b.x) * (a.y + b.y);
		}
		return n;
	}
	public static double area2(List<V2> p) {
		double a = 0;
		for (int i = 0; i < p.Count; i++) { V2 u = p[i], v = p[(i + 1) % p.Count]; a += u.x * v.y - v.x * u.y; }
		return a;
	}
	// close every hole in the surface (edges only one face uses) with a new face round it
	public static void fillHoles(MeshDef m) {
		var uses = new Dictionary<(int, int), int>();               // (std::map: only looked up)
		var next = new SortedDictionary<int, List<int>>();           // a hole's edge, the way its loop goes (against the face beside it)
		foreach (var f in m.f) for (int i = 0; i < f.Count; i++) { var k = key(f[i], f[(i + 1) % f.Count]); uses.TryGetValue(k, out int u); uses[k] = u + 1; }
		foreach (var f in m.f)
			for (int i = 0; i < f.Count; i++) {
				int a = f[i], b = f[(i + 1) % f.Count];
				if (uses[key(a, b)] == 1) at(next, b).Add(a);
			}
		var done = new HashSet<(int, int)>();
		foreach (var kv in next) {
			int start = kv.Key; var outs = kv.Value;
			foreach (int o in outs) {
				if (done.Contains((start, o))) continue;
				var loop = new List<int> { start };
				int cur = start, nx = o;
				done.Add((start, o));
				for (int guard = 0; guard < 4096 && nx != start; guard++) {
					loop.Add(nx);
					if (!next.TryGetValue(nx, out var it) || it.Count == 0) { loop.Clear(); break; }
					int pick = -1;
					foreach (int c in it) if (!done.Contains((nx, c))) { pick = c; break; }
					if (pick < 0) { loop.Clear(); break; }
					done.Add((nx, pick));
					cur = nx; nx = pick;
				}
				_ = cur;
				if (loop.Count >= 3) m.f.Add(loop);
			}
		}
	}

	// FNV-1a over the mesh's bytes as C++ lays them out (each corner's three doubles; each face's size_t count, then its ints)
	public static ulong meshFingerprint(MeshDef m) {
		ulong h = 1469598103934665603UL;
		void mix(ulong v, int bytes) { for (int i = 0; i < bytes; i++) { h ^= (v >> (8 * i)) & 0xff; h *= 1099511628211UL; } }
		foreach (var v in m.v) { mix((ulong)BitConverter.DoubleToInt64Bits(v.x), 8); mix((ulong)BitConverter.DoubleToInt64Bits(v.y), 8); mix((ulong)BitConverter.DoubleToInt64Bits(v.z), 8); }
		foreach (var f in m.f) { mix((ulong)f.Count, 8); foreach (int i in f) mix((uint)i, 4); }
		return h;
	}

	// the mesh corners at the two ends of corner v's side edge (near, far), the part made a mesh first
	public static bool sideEdgeEnds(BodyDef b, int v, ref int na, ref int nb) {
		if (b.round || carve.tilted(b) || v < 0 || v >= b.pts.Count) return false;
		if (!meshShaped(b)) {
			List<V2> o;
			if (depthShaped(b)) o = copyList(b.pts); else o = outlineOf(b);
			int n = o.Count, k = -1;
			double bd = 1e30;
			for (int i = 0; i < n; i++) { double d = hypot(o[i].x - b.pts[v].x, o[i].y - b.pts[v].y); if (d < bd) { bd = d; k = i; } }
			meshFromPart(b);
			if (!meshShaped(b) || k < 0 || b.mesh.v.Count != 2 * n) return false;
			na = k; nb = n + k;
			return true;
		}
		// already a mesh: the edge whose ends sit nearest the corner in the side view and are furthest apart in depth
		MeshDef m = b.mesh;
		double best = 1e30;
		na = nb = -1;
		foreach (var Lf in m.f)
			for (int k = 0; k < Lf.Count; k++) {
				int p = Lf[k], q = Lf[(k + 1) % Lf.Count];
				P3d P = m.v[p], Q = m.v[q];
				double dz = Math.Abs(P.z - Q.z);
				if (dz < 0.1) continue;
				double side = hypot(P.x - b.pts[v].x, P.y - b.pts[v].y) + hypot(Q.x - b.pts[v].x, Q.y - b.pts[v].y);
				double score = side - dz * 0.01;
				if (score < best) { best = score; na = p; nb = q; }
			}
		return na >= 0 && best < 2.0;
	}
}
