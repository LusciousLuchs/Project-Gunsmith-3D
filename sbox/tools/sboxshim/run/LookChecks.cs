// How parts look in s&box, checked the way the shader reads them (standard.shader: HemiOctahedron, the roughness raised
// to RoughnessScaleFactor; vertex_processing / surface.slang: bitangent = cross(normal, tangent) x w and the normal map's
// y turned against it). A finish's bumps must come out raised whichever way its picture is laid on a face, a level
// finish must give the part exactly its own roughness, and the hollows must be rougher than the tops.
using System;
using System.Collections.Generic;
using System.IO;
using PolyGun;
using static PolyGun.G;
using V = global::Vector3;

static partial class Run {
	// what the shader makes of a packed texel on a surface with this normal and tangent (world)
	static V ShaderNormal(byte r, byte g, V n, global::Vector4 t) {
		var (x, y, z) = Relief.Decode(r, g);
		var tu = new V(t.x, t.y, t.z);
		var tv = V.Cross(n, tu) * t.w;
		return (tu * x + tv * (-y) + n * z).Normal;
	}
	static partial void LookChecks() {
		// 1. the packing: level is 128,128; normals survive the round trip
		CHECK(Relief.Encode(0, 0, 1) == ((byte)128, (byte)128), "a level texel packs as 128,128");
		double worst = 0;
		foreach (var (x, y) in new[] { (0.3f, 0f), (0f, -0.3f), (0.2f, 0.25f), (-0.5f, 0.1f), (0.05f, -0.02f) }) {
			float l = MathF.Sqrt(x * x + y * y + 1);
			var (r, g) = Relief.Encode(x / l, y / l, 1 / l);
			var (dx, dy, dz) = Relief.Decode(r, g);
			double ang = Math.Acos(Math.Clamp((dx * x + dy * y + dz) / l, -1, 1)) * 180 / Math.PI;
			worst = Math.Max(worst, ang);
		}
		CHECK(worst < 1.0, sprintf("normals packed and read back within %.2f degrees", worst));

		// 2. the roughness: the material's exponent takes the level texel to the part's own roughness, within the
		// shader's 0..2 range for every material
		double rworst = 0; bool inRange = true;
		foreach (float rough in new[] { 0.06f, 0.1f, 0.28f, 0.3f, 0.4f, 0.55f, 0.62f, 0.9f, 1f }) {
			float e = Relief.Exponent(rough);
			inRange &= e >= 0 && e <= 2;
			float got = MathF.Pow(Relief.PackRough(rough, rough) / 255f, e);
			rworst = Math.Max(rworst, Math.Abs(got - rough));
		}
		CHECK(rworst < 0.012 && inRange, sprintf("every material's roughness comes out as set (worst %.4f off), exponents within 0..2", rworst));
		{
			float rough = 0.4f, e = Relief.Exponent(rough);
			float hollow = MathF.Pow(Relief.PackRough(rough + 0.5f * 0.3f, rough) / 255f, e);
			float top = MathF.Pow(Relief.PackRough(rough - 0.5f * 0.3f, rough) / 255f, e);
			CHECK(hollow > 0.53f && top < 0.27f, sprintf("steel's hollows rougher (%.2f) and tops shinier (%.2f) than its own 0.40", hollow, top));
		}

		// 3. bumps raised: a hill in the middle of a finish, laid on a face both ways round (v down the world and v up it:
		// a mirrored picture), its sides' normals lean away from the top
		int n = 32;
		var h = new float[n * n];
		for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) {
			float dx = x - 16, dy = y - 16;
			h[y * n + x] = MathF.Exp(-(dx * dx + dy * dy) / 30f);
		}
		var data = Relief.Pack(h, n, 0.05f, 0.4f, 0.3f);
		int expect = 0;
		for (int s = n; s >= 1; s >>= 1) expect += s * s * 4;
		CHECK(data.Length == expect, $"the texture carries every mip level ({data.Length} bytes)");
		var N = new V(0, 0, 1);
		foreach (float vy in new[] { -1f, 1f }) {
			// a picture laid on the XY plane: u along +X, v along vy Y
			var t = Models.UvTangent(new V(0, 0, 0), new V(1, 0, 0), new V(0, vy, 0), 0, 0, 1, 0, 0, 1, N);
			bool ok = true;
			foreach (var (px, py, away) in new[] { (20, 16, new V(1, 0, 0)), (12, 16, new V(-1, 0, 0)), (16, 20, new V(0, vy, 0)), (16, 12, new V(0, -vy, 0)) }) {
				int i = (py * n + px) * 4;
				var wn = ShaderNormal(data[i], data[i + 1], N, t);
				ok &= V.Dot(wn, away) > 0.05f && wn.z > 0.5f;
			}
			var top = ShaderNormal(data[(16 * n + 16) * 4], data[(16 * n + 16) * 4 + 1], N, t);
			ok &= top.z > 0.999f;
			CHECK(ok, $"a bump comes out raised with the picture's v running {(vy < 0 ? "down" : "up")} the face (its sides lean away from the top)");
		}

		// 4. every part's tangents: across its normal and along the picture's u (a knurled frame and a turned barrel)
		var d = loadPreset("blowback");
		int tris = 0, bad = 0;
		foreach (var b in d.bodies) b.texture = "builtin:metal_knurled";
		foreach (var b in d.bodies) {
			var m = partmesh.buildPartMesh(b, d);
			for (int t0 = 0; t0 + 2 < m.vertexCount; t0 += 3) {
				var p = new V[3]; float[] u = new float[3], v = new float[3];
				for (int k = 0; k < 3; k++) {
					int i = t0 + k;
					p[k] = Space.FromDraw(m.v[i * 3], m.v[i * 3 + 1], m.v[i * 3 + 2]);
					u[k] = m.uv[i * 2]; v[k] = m.uv[i * 2 + 1];
				}
				var nr = V.Cross(p[1] - p[0], p[2] - p[0]);
				if (nr.Length < 1e-6f) continue;
				nr = nr.Normal;
				float det = (u[1] - u[0]) * (v[2] - v[0]) - (u[2] - u[0]) * (v[1] - v[0]);
				if (MathF.Abs(det) < 1e-9f) continue;
				var tg = Models.UvTangent(p[0], p[1], p[2], u[0], v[0], u[1], v[1], u[2], v[2], nr);
				var tu = new V(tg.x, tg.y, tg.z);
				var dPdu = ((p[1] - p[0]) * (v[2] - v[0]) - (p[2] - p[0]) * (v[1] - v[0])) / det;
				tris++;
				if (MathF.Abs(V.Dot(tu, nr)) > 1e-3f || V.Dot(tu, dPdu.Normal) < 0.999f || MathF.Abs(MathF.Abs(tg.w) - 1) > 1e-6f) bad++;
			}
		}
		CHECK(tris > 500 && bad == 0, $"every textured triangle's tangent lies along its picture ({tris} triangles, {bad} off)");

		// 5. the height pictures are in the game for every built-in finish but the owner's three (which use brightness)
		string dir = "../../../Assets/textures/finishes";
		int have = 0, need = 0;
		foreach (var f in Looks.FINISHES) {
			if (f.id == "stained_wood" || f.id == "black_polymer" || f.id == "blued_steel") continue;
			need++;
			if (File.Exists(Path.Combine(dir, f.id + "_h.png"))) have++;
		}
		CHECK(need > 30 && have == need, $"{have} of {need} finishes have their height picture");
		bool depths = true;
		foreach (var f in Looks.FINISHES) depths &= Relief.DepthOf("builtin:" + f.id) != Relief.DepthOf("player.png");
		CHECK(depths, "every built-in finish has its own relief depth");

		// 6. brightness to height: stretched to 0..1, a level picture stays level
		var grey = new float[16 * 16];
		for (int i = 0; i < grey.Length; i++) grey[i] = (i % 16) * 10;
		var bh = Relief.FromBrightness(Relief.Resample(grey, 16, 16, 8), 8);
		float lo = 1, hi = 0; foreach (var x in bh) { lo = MathF.Min(lo, x); hi = MathF.Max(hi, x); }
		CHECK(lo < 0.02f && hi > 0.98f, sprintf("a picture's brightness stretched to heights %.2f..%.2f", lo, hi));
		CHECK(Relief.SizeFor(1024, 700) == 512 && Relief.SizeFor(300, 200) == 128, "pictures go to a square power of two, 512 at most");

		// 7. (measured, not checked) how long a gun's parts take to build, and a finish's relief texture
		if (Environment.GetEnvironmentVariable("GAMERUN_TIMES") != null) {
			foreach (var f in Directory.GetFiles("../../../Tests/ref", "*.json")) {
				if (!Doc.Parse(File.ReadAllText(f), out var g, out _)) continue;
				var sw = System.Diagnostics.Stopwatch.StartNew();
				double worstMs = 0; string worstName = "";
				foreach (var b in g.bodies) {
					var one = System.Diagnostics.Stopwatch.StartNew();
					partmesh.buildPartMesh(b, g);
					if (one.Elapsed.TotalMilliseconds > worstMs) { worstMs = one.Elapsed.TotalMilliseconds; worstName = b.name; }
				}
				Console.WriteLine($"   {Path.GetFileName(f),-24} {g.bodies.Count,3} parts {sw.Elapsed.TotalMilliseconds,8:0} ms, slowest {worstName} {worstMs:0} ms");
			}
			if (Doc.Parse(File.ReadAllText("../../../Tests/ref/revolver.json"), out var rv, out _)) {
				var cy = rv.bodies.Find(b => b.name.StartsWith("Cylinder"));
				var dd = cy.Clone();
				var cc = centroidOf(dd);
				var sw = System.Diagnostics.Stopwatch.StartNew();
				var mb = partmesh.partBase(dd, cc);
				double tb = sw.Elapsed.TotalMilliseconds; sw.Restart();
				var cut = partmesh.partCutters(dd, cc, rv);
				double tc = sw.Elapsed.TotalMilliseconds; sw.Restart();
				int polys = 0; foreach (var c in cut) polys += c.Count;
				var ct = partmesh.carveTris(mb.v, mb.n, cut);
				Console.WriteLine($"   cylinder: base {mb.vertexCount / 3} triangles {tb:0} ms, {cut.Count} cutters ({polys} faces) {tc:0} ms, cut {sw.Elapsed.TotalMilliseconds:0} ms -> {ct.v.Count / 9} triangles");
			}
			if (Doc.Parse(File.ReadAllText("../../../Tests/ref/blowback.json"), out var bb, out _)) {   // 40 holes in the slide
				var sl = bb.bodies.Find(b => b.name.StartsWith("Slide")) ?? bb.bodies[0];
				var r2 = new Random(3);
				double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
				foreach (var p in sl.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
				for (int i = 0; i < 40; i++) {
					var cv = new CarveDef(); cv.shape = i % 3 == 0 ? "rect" : "circle"; cv.w = cv.h = 2 + r2.NextDouble() * 3;
					cv.at = new V2(x0 + (x1 - x0) * r2.NextDouble(), y0 + (y1 - y0) * r2.NextDouble()); cv.atZ = sl.thick / 2; cv.dz = -1; cv.depth = 0;
					sl.carves.Add(cv);
				}
				var sw = System.Diagnostics.Stopwatch.StartNew();
				var mm = partmesh.buildPartMesh(sl, bb);
				Console.WriteLine($"   {sl.name} with 40 holes: {sw.Elapsed.TotalMilliseconds:0} ms, {mm.vertexCount / 3} triangles");
			}
			var hh = new float[512 * 512];
			var rnd = new Random(1);
			for (int i = 0; i < hh.Length; i++) hh[i] = (float)rnd.NextDouble();
			var s2 = System.Diagnostics.Stopwatch.StartNew();
			Relief.Pack(hh, 512, 0.01f, 0.4f, 0.15f);
			Console.WriteLine($"   relief texture 512: {s2.Elapsed.TotalMilliseconds:0} ms");
		}
	}
}
