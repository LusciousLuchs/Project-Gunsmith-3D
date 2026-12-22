// What the bench shows besides the gun (bench.cpp stepEffects, render.cpp): the muzzle flash (a white-hot core, a
// flame, petals of fire turned a new way each shot, a soft halo, and the light it throws), the smoke, cases thrown out
// by guns that feed the simple way, and the bench top the gun stands over. Everything is worked out in the original's
// drawing frame (0.1 units a millimetre, x toward the muzzle, y up) and turned into the world by Space.
using Sandbox;

namespace PolyGun;

public sealed class BenchFx {
	readonly GameObject root;
	readonly List<GameObject> pool = new();
	readonly List<ModelRenderer> poolR = new();
	int used;
	GameObject lightGo, tableGo;
	PointLight light;
	ModelRenderer tableR;
	string tableKey = "";

	static PartModel flashBall, flashCone, smokeBall, slab;
	static Material flashMat, smokeMat;

	public float flash;           // seconds of flash left
	float flashLen = 0.12f;
	int flashShot;                // which shot (the petals turn with it)
	readonly Random rng = new();

	struct P3 { public float x, y, z; public P3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
	sealed class Puff { public P3 p, v; public float r, life, max; }
	sealed class Shell { public P3 p, v, dir, spinAx; public float life, len, r; public Cartridge cart; }
	readonly List<Puff> puffs = new();
	readonly List<Shell> shells = new();

	// on the range the gun moves about in your hands: no bench top, the range throws the cases itself, and the smoke stays
	// where it was made (a place in the gun's frame -> its place in the world)
	public Func<Vector3, Vector3> toWorld;
	P3 Out(P3 p) {
		if (toWorld == null) return p;
		var q = Space.ToDraw(toWorld(W(p)));
		return new P3(q.x, q.y, q.z);
	}
	void Smoke(Puff p) {
		if (toWorld != null) { P3 a = Out(p.p), b = Out(Add(p.p, p.v)); p.p = a; p.v = Add(b, a, -1); }
		puffs.Add(p);
	}

	public BenchFx(GameObject parent) {
		root = new GameObject(parent, true, "Bench effects");
		lightGo = new GameObject(root, true, "Muzzle flash light");
		light = lightGo.AddComponent<PointLight>();
		light.Shadows = false;
		light.Radius = 60;
		lightGo.Enabled = false;
		tableGo = new GameObject(root, true, "Bench top");
		tableR = tableGo.AddComponent<ModelRenderer>();
	}

	// ---------------------------------------------------------------- models
	static void Make() {
		if (flashBall != null) return;
		flashMat = Material.Load("materials/polygun/flash.vmat");
		smokeMat = Material.Load("materials/polygun/smoke.vmat");
		var ball = new List<V2>();   // a ball 1 unit across its radius (10 mm: the lathe takes millimetres)
		for (int i = 0; i <= 10; i++) { double a = Math.PI * i / 10; ball.Add(new V2(-10 * Math.Cos(a), 10 * Math.Sin(a))); }
		var cone = new List<V2> { new(0, 0), new(0, 10), new(10, 0) };   // 1 unit long, 1 unit radius at its base, along +x
		flashBall = Models.FromMesh(Rounds.Lathe(ball, 14), flashMat);
		flashCone = Models.FromMesh(Rounds.Lathe(cone, 12), flashMat);
		smokeBall = Models.FromMesh(Rounds.Lathe(ball, 12), smokeMat);
		slab = Models.FromMesh(Box(), null);
	}
	static partmesh.MeshData Box() {   // a unit box from (0,0,0) to (1,1,1), drawing frame
		var m = new partmesh.MeshData();
		int[][] faces = {
			new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 },   // x = 0, x = 1
			new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 },   // y = 0, y = 1
			new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 },   // z = 0, z = 1
		};
		float[][] normals = { new[] { -1f, 0, 0 }, new[] { 1f, 0, 0 }, new[] { 0, -1f, 0 }, new[] { 0, 1f, 0 }, new[] { 0, 0, -1f }, new[] { 0, 0, 1f } };
		for (int f = 0; f < 6; f++) {
			int[] q = faces[f];
			foreach (int k in new[] { q[0], q[1], q[2], q[0], q[2], q[3] }) {
				m.v.Add(k >> 2 & 1); m.v.Add(k >> 1 & 1); m.v.Add(k & 1);
				m.n.Add(normals[f][0]); m.n.Add(normals[f][1]); m.n.Add(normals[f][2]);
				m.uv.Add(0); m.uv.Add(0);
			}
		}
		return m;
	}

	GameObject Take(PartModel pm, Color tint, bool shadows) {
		if (used >= pool.Count) {
			var go = new GameObject(root, true, "fx");
			var r = go.AddComponent<ModelRenderer>();
			pool.Add(go);
			poolR.Add(r);
		}
		var g = pool[used];
		var rr = poolR[used];
		used++;
		if (!g.Enabled) g.Enabled = true;
		if (rr.Model != pm.model) rr.Model = pm.model;
		rr.Tint = tint;
		rr.RenderType = shadows ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
		return g;
	}
	static Vector3 W(P3 p) => Space.FromDraw(p.x, p.y, p.z);
	static Vector3 Dir(P3 p) => Space.DirFromDraw(p.x, p.y, p.z);
	static P3 Add(P3 a, P3 b, float k = 1) => new P3(a.x + b.x * k, a.y + b.y * k, a.z + b.z * k);
	static float Len(P3 a) => MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
	static P3 Norm(P3 a) { float l = Len(a); return l > 1e-9f ? new P3(a.x / l, a.y / l, a.z / l) : new P3(1, 0, 0); }
	static P3 Cross(P3 a, P3 b) => new P3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	static P3 Turn(P3 v, P3 ax, float ang) {   // v turned about the unit axis ax (Rodrigues)
		float c = MathF.Cos(ang), s = MathF.Sin(ang), d = v.x * ax.x + v.y * ax.y + v.z * ax.z;
		P3 x = Cross(ax, v);
		return new P3(v.x * c + x.x * s + ax.x * d * (1 - c), v.y * c + x.y * s + ax.y * d * (1 - c), v.z * c + x.z * s + ax.z * d * (1 - c));
	}
	static P3 Draw(V2 mm, double zmm = 0) => new P3((float)(mm.x * partmesh.U), (float)(-mm.y * partmesh.U), (float)(zmm * partmesh.U));

	// a ball (radius in drawing units)
	void Ball(PartModel pm, P3 at, float r, Color c, bool shadows = false, bool world = false) {
		var g = Take(pm, c, shadows);
		if (world) g.WorldPosition = W(at); else g.LocalPosition = W(at);
		g.LocalRotation = Rotation.LookAt(new Vector3(1, 0, 0), new Vector3(0, 0, 1));
		g.LocalScale = new Vector3(r, r, r);
	}
	// a cone from `from` to `to`, its base radius r there (it narrows to a point)
	void Cone(P3 from, P3 to, float r, Color c) {
		P3 d = new P3(to.x - from.x, to.y - from.y, to.z - from.z);
		float l = Len(d);
		if (l < 1e-5f) return;
		var g = Take(flashCone, c, false);
		var dir = Dir(d).Normal;
		var up = MathF.Abs(dir.z) < 0.95f ? new Vector3(0, 0, 1) : new Vector3(0, 1, 0);
		g.LocalPosition = W(from);
		g.LocalRotation = Rotation.LookAt(dir, up);
		g.LocalScale = new Vector3(l, r, r);
	}

	// ---------------------------------------------------------------- what the bench tells it
	public void Shot(Design d, sim.Sim S, int k) {   // chamber k fired: a flash (not for a squib) and smoke
		Make();
		if (!S.squibShot) { flash = flashLen = 0.12f; flashShot = S.shots; }
		var br = d.breech;
		bool has = k == 0 ? br.hasMuzzle : k - 1 < br.more.Count && br.more[k - 1].hasMuzzle;
		if (!has) return;
		string chb = k == 0 ? br.chamber : br.more[k - 1].chamber;
		V2 mz = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
		P3 m = Draw(sim.designToWorld(S, chb, mz));
		float R(int lo, int hi) => rng.Next(lo, hi + 1) / 10f;
		for (int i = 0; i < 6; i++)
			Smoke(new Puff { p = Add(m, new P3(1.5f + i * 0.9f, 0, 0)), v = new P3(2.5f + R(0, 30), 0.8f + R(0, 10), R(-10, 10)), r = 0.35f + i * 0.08f, life = 1.3f, max = 1.3f });
		float smoke = (float)ammo.powderOf(br.cart.powder).smoke;   // black powder: a white cloud, rolling out and hanging
		for (int i = 0; i < (int)(smoke * 22); i++) {
			float life = 3.2f + R(0, 15);
			Smoke(new Puff { p = Add(m, new P3(1.0f + i * 0.6f, R(-10, 10), R(-10, 10))), v = new P3(1.5f + R(0, 50), 0.3f + R(0, 12), R(-15, 15)), r = 0.8f + i * 0.12f, life = life, max = 3.2f });
		}
	}
	public void Broke() { Make(); flash = flashLen = 0.2f; }
	public void ThrowCase(Design d, sim.Sim S) {   // a gun that feeds the simple way has no case part: one flies out of the port
		if (toWorld != null) return;
		Make();
		var br = d.breech;
		if (!br.hasFace) return;
		V2 f = sim.designToWorld(S, br.breech, br.face);
		float R(int lo, int hi) => rng.Next(lo, hi + 1) / 10f;
		var s = new Shell {
			p = Draw(new V2(f.x + br.roundLen * 0.4, f.y - br.roundDia), 5),
			v = new P3(R(-30, 10), 14 + R(0, 40), 9 + R(0, 40)),
			dir = new P3(1, 0, 0), life = 6, cart = br.cart,
			len = (float)(br.roundLen * 0.62 * partmesh.U), r = (float)(br.roundDia / 2 * partmesh.U),
			spinAx = Norm(new P3(rng.Next(-10, 11), rng.Next(-10, 11), 10)),
		};
		shells.Add(s);
	}
	public void Clear() { flash = 0; puffs.Clear(); shells.Clear(); }

	// ---------------------------------------------------------------- every frame
	public void Update(Design d, sim.Sim S, bool show, float dt) {
		used = 0;
		Make();
		if (toWorld == null) Table(d);
		if (!show) { Clear(); Finish(); return; }
		flash = MathF.Max(0, flash - dt);
		float py = (float)(-groundLevelMM(d) * partmesh.U);
		foreach (var s in shells) {
			s.v.y -= 60 * dt;
			s.p = Add(s.p, s.v, dt);
			s.dir = Norm(Turn(s.dir, s.spinAx, 14 * dt * MathF.Min(1, Len(s.v) / 5)));
			if (s.p.y < py + s.r) { s.p.y = py + s.r; s.v.y = -s.v.y * 0.35f; s.v.x *= 0.6f; s.v.z *= 0.6f; s.dir.y = 0; s.dir = Norm(s.dir); }
			s.life -= dt;
		}
		shells.RemoveAll(s => s.life <= 0);
		foreach (var p in puffs) { p.p = Add(p.p, p.v, dt); p.r += dt * 0.8f; p.life -= dt; }
		puffs.RemoveAll(p => p.life <= 0);

		foreach (var s in shells) {   // the case, drawn from its head
			var rm = Rounds.Of(s.cart);
			if (rm.@case?.model == null) continue;
			var g = Take(rm.@case, Rounds.CaseColor(s.cart), true);
			var dir = Dir(s.dir).Normal;
			var up = MathF.Abs(dir.z) < 0.95f ? new Vector3(0, 0, 1) : new Vector3(0, 1, 0);
			g.LocalPosition = W(Add(s.p, s.dir, -s.len / 2));
			g.LocalRotation = Rotation.LookAt(dir, up);
			g.LocalScale = new Vector3(1, 1, 1);
		}
		foreach (var p in puffs)
			Ball(smokeBall, p.p, p.r, Color.FromBytes(215, 215, 220, (int)(Math.Clamp(p.life / p.max, 0, 1) * 0.28f * 255)), false, toWorld != null);
		Flash(d, S);
		Finish();
	}

	void Finish() {
		for (int i = used; i < pool.Count; i++) if (pool[i].Enabled) pool[i].Enabled = false;
	}

	void Flash(Design d, sim.Sim S) {
		var br = d.breech;
		string fc = br.chamber; V2 fm = br.muzzle; bool fh = br.hasMuzzle;
		if (S != null && br.on) {   // the chamber that fired last
			double last = S.chambers.Count == 0 ? -1e9 : S.chambers[0].shotT;
			for (int c = 0; c < br.more.Count && c + 1 < S.chambers.Count; c++)
				if (S.chambers[c + 1].shotT > last) { last = S.chambers[c + 1].shotT; fc = br.more[c].chamber; fm = br.more[c].muzzle; fh = br.more[c].hasMuzzle; }
		}
		if (flash <= 0 || S == null || !br.on || !fh || S.squibShot) { if (lightGo.Enabled) lightGo.Enabled = false; return; }
		P3 m = Draw(sim.designToWorld(S, fc, fm));
		P3 m2 = Draw(sim.designToWorld(S, fc, new V2(fm.x + 1, fm.y)));
		P3 ax = Norm(new P3(m2.x - m.x, m2.y - m.y, 0));   // along the bore as it points now
		float k = MathF.Min(1, flash / 0.08f);
		float e = (float)Math.Clamp(Math.Sqrt(Math.Max(1.0, br.cart.energy()) / 500.0), 0.7, 2.2);
		{   // the powder: black powder and slow powder still burning as it leaves flash more
			double L = Math.Sqrt((fm.x - br.face.x) * (fm.x - br.face.x) + (fm.y - br.face.y) * (fm.y - br.face.y));
			e *= (float)Math.Clamp(ammo.flashK(br.cart, L), 0.5, 3.0);
		}
		uint seed = (uint)flashShot * 2654435761u;
		float spin = (seed >> 8) % 1000 / 1000f * 6.2832f;
		P3 p1 = Norm(Cross(ax, new P3(0, 0, 1))), p2 = Cross(ax, p1);
		Ball(flashBall, Add(m, ax, 1.2f * e), (1.3f * k + 0.4f) * e, Color.FromBytes(255, 240, 200, 255));
		Cone(m, Add(m, ax, (7f * k + 1.5f) * e), (1.3f * k + 0.3f) * e, Color.FromBytes(255, 170, 70, 190));
		for (int q = 0; q < 4; q++) {
			float a = spin + q * 1.5708f;
			P3 side = Add(new P3(p1.x * MathF.Cos(a), p1.y * MathF.Cos(a), p1.z * MathF.Cos(a)), p2, MathF.Sin(a));
			P3 tip = Add(m, Add(new P3(ax.x * 0.8f, ax.y * 0.8f, ax.z * 0.8f), side, 0.6f), (3.6f * k + 0.6f) * e);
			Cone(Add(m, ax, 0.5f * e), tip, 0.45f * k * e + 0.1f, Color.FromBytes(255, 140, 50, 150));
		}
		float[] rs = { 2.0f, 3.0f, 4.2f, 5.4f, 6.8f };   // layers of halo, each fainter, so it fades softly
		int[] al = { 48, 30, 20, 13, 8 };
		for (int q = 0; q < 5; q++) Ball(flashBall, Add(m, ax, 2.5f * e), (rs[q] * k + 0.3f * (q + 1)) * e, Color.FromBytes(255, 130 - q * 8, 40, al[q]));
		// the light it throws on the gun and the bench
		if (!lightGo.Enabled) lightGo.Enabled = true;
		lightGo.LocalPosition = W(Add(m, ax, 2.5f * e));
		float s = 3.5f * k * e;
		light.LightColor = new Color(1f * s, 0.62f * s, 0.28f * s, 1);
		light.Radius = 40 + 30 * e;
	}

	// the bench top: a slab under the gun, at the height loose rounds and cases lie on
	void Table(Design d) {
		double x0 = 1e9, x1 = -1e9;
		foreach (var b in d.bodies) foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); }
		if (x0 > x1) { x0 = -100; x1 = 100; }
		double ground = groundLevelMM(d);
		string key = $"{Math.Round(x0)}/{Math.Round(x1)}/{Math.Round(ground)}";
		if (key == tableKey) return;
		tableKey = key;
		if (slab?.model == null) return;
		tableR.Model = slab.model;
		tableR.Tint = Color.FromBytes(58, 62, 70);
		double a = x0 - 120, len = (x1 - x0) + 240, thick = 18, depth = 320;
		// the unit box (0..1 drawing units: the model itself is already in inches) scaled: x along, its top at the ground, across the middle
		tableGo.LocalPosition = Space.FromDraw((float)(a * partmesh.U), (float)(-(ground + thick) * partmesh.U), (float)(-depth / 2 * partmesh.U));
		tableGo.LocalRotation = Rotation.LookAt(new Vector3(1, 0, 0), new Vector3(0, 0, 1));
		tableGo.LocalScale = new Vector3((float)(len * partmesh.U), (float)(depth * partmesh.U), (float)(thick * partmesh.U));
	}
}
