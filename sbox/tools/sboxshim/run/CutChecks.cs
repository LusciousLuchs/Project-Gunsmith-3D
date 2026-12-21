// Holes cut only where they are (csg.nearOnly) must give exactly the shape the whole cut gives: the same volume, surface
// area and area facing each way, on every part of every example gun and on random parts with random holes (blocks,
// L shapes, rounded and wedged blocks, rods; circles, half circles, rectangles, triangles, round-overs; straight in,
// from the sides, slanted; through, part way, at edges and corners).
using System;
using System.Collections.Generic;
using System.IO;
using PolyGun;
using static PolyGun.G;
using static PolyGun.partmesh;

static partial class Run {
	struct Measure { public double vol, area, ax, ay, az; public int tris; public double ms; }
	static Measure MeasureCut(BodyDef b, Design D, bool nearOnly) {
		var d = b.Clone();
		var c = centroidOf(d);
		var mb = partBase(d, c);
		var cut = partCutters(d, c, D);
		bool was = csg.nearOnly;
		csg.nearOnly = nearOnly;
		var sw = System.Diagnostics.Stopwatch.StartNew();
		var t = cut.Count > 0 ? carveTris(mb.v, mb.n, cut) : null;
		double ms = sw.Elapsed.TotalMilliseconds;
		csg.nearOnly = was;
		var m = new Measure { ms = ms };
		if (t == null) return m;
		var v = t.v;
		for (int i = 0; i + 8 < v.Count; i += 9) {
			double x0 = v[i], y0 = v[i + 1], z0 = v[i + 2], x1 = v[i + 3], y1 = v[i + 4], z1 = v[i + 5], x2 = v[i + 6], y2 = v[i + 7], z2 = v[i + 8];
			double ux = x1 - x0, uy = y1 - y0, uz = z1 - z0, wx = x2 - x0, wy = y2 - y0, wz = z2 - z0;
			double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
			m.vol += (x0 * (y1 * z2 - z1 * y2) - y0 * (x1 * z2 - z1 * x2) + z0 * (x1 * y2 - y1 * x2)) / 6;
			m.area += Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
			m.ax += Math.Abs(nx) / 2; m.ay += Math.Abs(ny) / 2; m.az += Math.Abs(nz) / 2;
			m.tris++;
		}
		return m;
	}
	// the worst share by which the two cuts differ (volume against the volume; areas against the whole area)
	static double CutDiff(Measure a, Measure b) {
		double A = Math.Max(1e-9, Math.Max(a.area, b.area)), V = Math.Max(1e-9, Math.Max(Math.Abs(a.vol), Math.Abs(b.vol)));
		double d = Math.Abs(a.vol - b.vol) / V;
		d = Math.Max(d, Math.Abs(a.area - b.area) / A);
		d = Math.Max(d, Math.Abs(a.ax - b.ax) / A);
		d = Math.Max(d, Math.Abs(a.ay - b.ay) / A);
		d = Math.Max(d, Math.Abs(a.az - b.az) / A);
		return d;
	}

	static BodyDef RandomCutPart(Random r, Design D) {
		double L = 20 + r.NextDouble() * 80, H = 10 + r.NextDouble() * 40;
		int kind = r.Next(5);
		BodyDef b;
		if (kind == 4) b = Building.Rod(D, new V2(0, 0), new V2(L, H * 0.6), r.Next(3) == 0);
		else {
			b = Building.Block(D, new V2(0, 0), new V2(L, H), kind == 3 ? 0 : kind);
			if (kind == 3) {   // an L: concave corner
				double a = L * (0.3 + 0.4 * r.NextDouble()), h2 = H * (0.3 + 0.4 * r.NextDouble());
				b.pts = new List<V2> { new(0, 0), new(L, 0), new(L, h2), new(a, h2), new(a, H), new(0, H) };
				b.rad = new List<double>();
				G.fixShape(b);
			}
			b.thick = 4 + r.NextDouble() * 26;
		}
		double T = b.thick;
		if (!b.round && r.Next(4) == 0) {   // hollow: sealed (walls all round) or open at the sides
			b.hollow.on = true; b.hollow.wall = 1 + r.NextDouble() * 3; b.hollow.sides = r.Next(2) == 0 ? -1 : 0;
			b.thick = T = Math.Max(T, 10);
		}
		string[] shapes = { "circle", "half", "rect", "tri", "cove" };
		int n = 1 + r.Next(4);
		for (int k = 0; k < n; k++) {
			var c = new CarveDef();
			c.shape = shapes[r.Next(shapes.Length)];
			c.w = 1.5 + r.NextDouble() * Math.Min(L, H) * 0.6; c.h = 1.5 + r.NextDouble() * Math.Min(L, H) * 0.6;
			c.spin = r.Next(3) == 0 ? 0 : r.NextDouble() * 360;
			c.depth = r.Next(3) == 0 ? 0 : 1 + r.NextDouble() * Math.Max(L, T);
			int dir = r.Next(8);
			double x = -0.1 * L + r.NextDouble() * 1.2 * L, y = -0.1 * H + r.NextDouble() * 1.2 * H, z = (r.NextDouble() - 0.5) * T;
			switch (dir) {
				case 0: c.dx = 0; c.dy = 0; c.dz = -1; z = T / 2; break;                 // into the near face
				case 1: c.dx = 0; c.dy = 0; c.dz = 1; z = -T / 2; break;                 // into the far face
				case 2: c.dx = 1; c.dy = 0; c.dz = 0; x = 0; break;                      // from the back
				case 3: c.dx = -1; c.dy = 0; c.dz = 0; x = L; break;                     // from the front
				case 4: c.dx = 0; c.dy = 1; c.dz = 0; y = 0; break;                      // from the top (y down)
				case 5: c.dx = 0; c.dy = -1; c.dz = 0; y = H; break;                     // from the bottom
				default: {                                                              // slanted, from anywhere
					double ax = r.NextDouble() - 0.5, ay = r.NextDouble() - 0.5, az = r.NextDouble() - 0.5, l = Math.Sqrt(ax * ax + ay * ay + az * az) + 1e-9;
					c.dx = ax / l; c.dy = ay / l; c.dz = az / l; break;
				}
			}
			if (r.Next(4) == 0) { x = Math.Round(x / 5) * 5; y = Math.Round(y / 5) * 5; }   // on a grid: lined up with edges
			c.at = new V2(x, y); c.atZ = z;
			b.carves.Add(c);
		}
		return b;
	}

	// ray parity: is p inside the closed triangle soup t (x y z per corner)?
	static bool InsideTris(List<float> t, double px, double py, double pz) {
		// a slightly slanted ray, so it doesn't run along edges
		double dx = 0.5773, dy = 0.5774, dz = 0.5775;
		int hits = 0;
		for (int i = 0; i + 8 < t.Count; i += 9) {
			double ax = t[i], ay = t[i + 1], az = t[i + 2];
			double e1x = t[i + 3] - ax, e1y = t[i + 4] - ay, e1z = t[i + 5] - az, e2x = t[i + 6] - ax, e2y = t[i + 7] - ay, e2z = t[i + 8] - az;
			double hx = dy * e2z - dz * e2y, hy = dz * e2x - dx * e2z, hz = dx * e2y - dy * e2x;
			double det = e1x * hx + e1y * hy + e1z * hz;
			if (Math.Abs(det) < 1e-14) continue;
			double f = 1 / det, sx = px - ax, sy = py - ay, sz = pz - az;
			double u = f * (sx * hx + sy * hy + sz * hz);
			if (u < 0 || u > 1) continue;
			double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
			double v = f * (dx * qx + dy * qy + dz * qz);
			if (v < 0 || u + v > 1) continue;
			if (f * (e2x * qx + e2y * qy + e2z * qz) > 0) hits++;
		}
		return (hits & 1) == 1;
	}
	static List<float> PolyTris(List<csg.Poly> ps) {
		var o = new List<float>();
		foreach (var q in ps) for (int i = 1; i + 1 < q.v.Count; i++) foreach (var v in new[] { q.v[0], q.v[i], q.v[i + 1] }) { o.Add((float)(v.p.x * U)); o.Add((float)(v.p.y * U)); o.Add((float)(v.p.z * U)); }
		return o;
	}
	static void CutDebug(BodyDef b, Design D) {
		foreach (var c in b.carves) Console.WriteLine($"   carve {c.shape} at {c.at.x:0.##},{c.at.y:0.##} z {c.atZ:0.##} dir {c.dx:0.###},{c.dy:0.###},{c.dz:0.###} {c.w:0.##}x{c.h:0.##} spin {c.spin:0.#} depth {c.depth:0.##}");
		Console.WriteLine($"   part {b.pts.Count} corners thick {b.thick:0.##}");
		var d = b.Clone(); var cc = centroidOf(d);
		var mb = partBase(d, cc); var cut = partCutters(d, cc, D);
		var cutT = new List<List<float>>(); foreach (var c in cut) cutT.Add(PolyTris(c));
		for (int k = 1; k <= cut.Count; k++) {
			var some = cut.GetRange(0, k);
			csg.nearOnly = true; var a = carveTris(mb.v, mb.n, some);
			csg.nearOnly = false; var w = carveTris(mb.v, mb.n, some);
			csg.nearOnly = true;
			double va = 0, vw = 0;
			for (int pass = 0; pass < 2; pass++) {
				var t = pass == 0 ? a.v : w.v; double s = 0;
				for (int i = 0; i + 8 < t.Count; i += 9) s += (t[i] * (t[i + 4] * t[i + 8] - t[i + 5] * t[i + 7]) - t[i + 1] * (t[i + 3] * t[i + 8] - t[i + 5] * t[i + 6]) + t[i + 2] * (t[i + 3] * t[i + 7] - t[i + 4] * t[i + 6])) / 6;
				if (pass == 0) va = s; else vw = s;
			}
			// where they disagree, which is right: inside the uncut part and in none of the cutters so far
			double lx = 1e9, ly = 1e9, lz = 1e9, hx = -1e9, hy = -1e9, hz = -1e9;
			for (int i = 0; i + 2 < mb.v.Count; i += 3) { lx = Math.Min(lx, mb.v[i]); hx = Math.Max(hx, mb.v[i]); ly = Math.Min(ly, mb.v[i + 1]); hy = Math.Max(hy, mb.v[i + 1]); lz = Math.Min(lz, mb.v[i + 2]); hz = Math.Max(hz, mb.v[i + 2]); }
			var r = new Random(5); int disagree = 0, fastWrong = 0, wholeWrong = 0;
			for (int s = 0; s < 20000; s++) {
				double px = lx + r.NextDouble() * (hx - lx), py = ly + r.NextDouble() * (hy - ly), pz = lz + r.NextDouble() * (hz - lz);
				bool ia = InsideTris(a.v, px, py, pz), iw = InsideTris(w.v, px, py, pz);
				if (ia == iw) continue;
				disagree++;
				bool truth = InsideTris(mb.v, px, py, pz);
				for (int c = 0; c < k && truth; c++) if (InsideTris(cutT[c], px, py, pz)) truth = false;
				if (ia != truth) fastWrong++; if (iw != truth) wholeWrong++;
				if (disagree <= 3) Console.WriteLine($"     differ at {px:0.####},{py:0.####},{pz:0.####}: near-only {ia}, whole {iw}, truth {truth}");
			}
			Console.WriteLine($"   after {k} cut(s): near-only {va:0.#####} ({a.v.Count / 9} tris), whole {vw:0.#####} ({w.v.Count / 9} tris); of 20000 points {disagree} differ, near-only wrong {fastWrong}, whole wrong {wholeWrong}");
		}
	}

	static partial void CutChecks() {
		// every part of every example gun and old blueprint
		var files = new List<string>(Directory.GetFiles("../../../Tests/ref", "*.json"));
		files.AddRange(Directory.GetFiles("../../../Tests/ref/blueprints", "*.in.json"));
		int parts = 0; double worst = 0; string worstAt = "";
		double tFast = 0, tWhole = 0; int trisFast = 0, trisWhole = 0;
		foreach (var f in files) {
			if (!Doc.Parse(File.ReadAllText(f), out var g, out _)) continue;
			foreach (var b in g.bodies) {
				var bd = b.Clone(); var cc = centroidOf(bd);
				partBase(bd, cc);
				if (partCutters(bd, cc, g).Count == 0) continue;
				var a = MeasureCut(b, g, true); var w = MeasureCut(b, g, false);
				parts++; tFast += a.ms; tWhole += w.ms; trisFast += a.tris; trisWhole += w.tris;
				double dd = CutDiff(a, w);
				if (dd > worst) { worst = dd; worstAt = $"{Path.GetFileName(f)} {b.name} ({a.vol:0.###} / {w.vol:0.###} mm3)"; }
			}
		}
		CHECK(parts >= 7 && worst < 1e-5, $"holes cut only where they are: the same shape as the whole cut on {parts} example parts (worst {worst:0.0e0}{(worstAt != "" ? " at " + worstAt : "")})");
		CHECK(tFast < tWhole * 0.5, $"...and quicker: {tFast:0} ms against {tWhole:0} ms, {trisFast} triangles against {trisWhole}");

		// random parts and holes
		int seed = int.TryParse(Environment.GetEnvironmentVariable("GAMERUN_CUTSEED"), out int sd) ? sd : 20261221;   // (other batches by hand)
		int many = int.TryParse(Environment.GetEnvironmentVariable("GAMERUN_CUTN"), out int nn) ? nn : 120;
		var rnd = new Random(seed);
		var D = loadPreset("blank");
		int n = 0, bad = 0; worst = 0; worstAt = "";
		for (int i = 0; i < many; i++) {
			var b = RandomCutPart(rnd, D);
			if (b == null) continue;
			var a = MeasureCut(b, D, true); var w = MeasureCut(b, D, false);
			double dd = CutDiff(a, w);
			if (Environment.GetEnvironmentVariable("GAMERUN_CUTDBG") == i.ToString()) CutDebug(b, D);
			n++;
			if (dd > 1e-5) bad++;
			if (dd > worst) { worst = dd; worstAt = $"part {i} ({b.carves.Count} holes, {(b.round ? "round" : b.pts.Count + " corners")}{(b.hollow.on ? ", hollow" : "")}, {a.vol:0.###} / {w.vol:0.###} mm3)"; }
		}
		CHECK(n >= many * 5 / 6 && bad == 0, $"...and on {n} random parts with random holes: {bad} differ (worst {worst:0.0e0}{(worstAt != "" ? " at " + worstAt : "")})");

		// the revolver's cylinder: the part that froze the game for 3.5 s
		if (Doc.Parse(File.ReadAllText("../../../Tests/ref/revolver.json"), out var rv, out _)) {
			var cy = rv.bodies.Find(b => b.name.StartsWith("Cylinder"));
			var m = MeasureCut(cy, rv, true);
			CHECK(m.ms < 400 && m.tris < 15000, $"the revolver's cylinder is cut in {m.ms:0} ms ({m.tris} triangles)");
		}
	}
}
