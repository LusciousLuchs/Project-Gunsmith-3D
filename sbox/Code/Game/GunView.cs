// The gun in the scene: one object per part the core says to draw (partmesh.renderList: the design's parts as drawn, or
// the live bodies on the bench), each with its part's model, colour and place; and the rounds (chambered, in transit,
// fired cases, loose on the bench). Objects are kept and reused, so a frame only moves them.
using Sandbox;

namespace PolyGun;

public sealed class GunView {
	public sealed class Shown {
		public int tmpl = -1;          // the design part (-1: a round or case)
		public sim.Body sb;            // its live body on the bench (null in the designer)
		public GameObject go;
		public PartModel pm;
	}

	readonly GameObject root;
	readonly List<GameObject> pool = new();
	readonly List<ModelRenderer> poolR = new();
	int used = 0;
	public readonly List<Shown> shown = new();

	// part models by design index, built again when the design changes (Workshop.version)
	PartModel[] byPart = Array.Empty<PartModel>();
	int builtFor = -1;

	public static readonly Color Accent = Color.FromBytes(238, 122, 32);

	public GameObject Root => root;   // (Pose turns the whole gun as the hold has it)
	public float batteryU;                              // an energy weapon's battery out of its socket in a swap (Workshop.Bench)
	public Func<int, bool> magSwapped;                  // parts an extended magazine stands in for (drawn by AttachView)
	public List<partmesh.RB> list = new();              // what was drawn this frame (bolt handles and attachments ride on it)

	public GunView(GameObject parent) {
		root = new GameObject(parent, true, "Gun");
	}

	GameObject Take(out ModelRenderer r) {
		if (used >= pool.Count) {
			var go = new GameObject(root, true, "piece");
			pool.Add(go);
			poolR.Add(go.AddComponent<ModelRenderer>());
		}
		var g = pool[used];
		r = poolR[used];
		used++;
		if (!g.Enabled) g.Enabled = true;
		return g;
	}

	void Models_(Design d, int version, bool freeze) {
		if (byPart.Length == d.bodies.Count && (builtFor == version || freeze)) return;   // (freeze: a part being dragged keeps its model)
		var next = new PartModel[d.bodies.Count];
		for (int i = 0; i < d.bodies.Count; i++) {
			try { next[i] = Models.Part(d, i); }
			catch (Exception e) { Log.Warning($"Part {d.bodies[i].name} couldn't be built: {e.Message}"); next[i] = new PartModel(); }
		}
		byPart = next;
		builtFor = version;
	}

	// Draw the design (S null: as drawn) or the bench's live gun. sel/hover: design parts to light up. freeze: keep the
	// models while a part is dragged about (moving a part doesn't change its solid, only where it is)
	public void Update(Design d, int version, bool freeze, sim.Sim S, bool hideHidden, int sel, int hover, sim.Body hoverBody) {
		Models_(d, version, freeze);
		used = 0;
		shown.Clear();
		list = partmesh.renderList(d, S, Time.Delta, hideHidden, batteryU, magSwapped);
		foreach (var rb in list) {
			if (rb.tmpl < 0 || rb.tmpl >= byPart.Length) continue;
			var pm = byPart[rb.tmpl];
			if (pm?.model == null) continue;
			var go = Take(out var r);
			if (r.Model != pm.model) r.Model = pm.model;
			var b = d.bodies[rb.tmpl];
			Color c = Looks.Tint(b);
			float a = Workshop.Current?.GhostAlpha(d, rb.tmpl, c.a, rb.sb != null && rb.sb == hoverBody) ?? c.a;   // (Workshop.View.cs: X-ray, cutaway)
			if (rb.tmpl == sel) c = Color.Lerp(c, Accent, 0.45f);
			else if (rb.tmpl == hover || (rb.sb != null && rb.sb == hoverBody)) c = Color.Lerp(c, Color.White, 0.25f);
			r.Tint = new Color(c.r, c.g, c.b, a);
			var mat = a < 0.99f && b.opacity >= 0.99 ? Looks.Clear : Looks.For(b);
			if (r.MaterialOverride != mat) r.MaterialOverride = mat;
			Space.Place(go, rb.mat);
			shown.Add(new Shown { tmpl = rb.tmpl, sb = rb.sb, go = go, pm = pm });
		}
		if (!d.energy.on) DrawRounds(d, S, hoverBody);
		for (int i = used; i < pool.Count; i++) if (pool[i].Enabled) pool[i].Enabled = false;
	}

	// ---------------------------------------------------------------- rounds
	void Piece(PartModel pm, Color c, Material look, Vector3 at, Rotation rot, sim.Body sb) {
		if (pm?.model == null) return;
		var go = Take(out var r);
		if (r.Model != pm.model) r.Model = pm.model;
		r.Tint = c;
		if (r.MaterialOverride != look) r.MaterialOverride = look;   // (a pooled renderer may have drawn a part before)
		go.LocalPosition = at;
		go.LocalRotation = rot;
		shown.Add(new Shown { tmpl = -1, sb = sb, go = go, pm = pm });
	}
	void Round(Cartridge c, Vector3 at, Vector3 dir, bool caseOnly, float bright, sim.Body sb) {
		var rm = Rounds.Of(c);
		dir = dir.Length > 1e-6f ? dir.Normal : new Vector3(1, 0, 0);
		var up = MathF.Abs(dir.z) < 0.95f ? new Vector3(0, 0, 1) : new Vector3(0, 1, 0);
		var rot = Rotation.LookAt(dir, up);
		Color Shade(Color k) => bright == 1 ? k : new Color(MathF.Min(1, k.r * bright), MathF.Min(1, k.g * bright), MathF.Min(1, k.b * bright), 1);
		if (!(c.burnsAway() && caseOnly)) Piece(rm.@case, Shade(Rounds.CaseColor(c)), Rounds.CaseLook(c), at, rot, sb);
		if (!caseOnly && rm.bullet != null) Piece(rm.bullet, Shade(Rounds.BulletColor(c)), Rounds.BulletLook(c), at, rot, sb);
		if (rm.hull != null) Piece(caseOnly ? rm.hullFired : rm.hull, Shade(Rounds.HullColor(c)), Rounds.HullLook(c), at, rot, sb);
	}
	// a round in a chamber: its head at the face, pointing toward the muzzle, carried by the part (design ids)
	void Chambered(sim.Sim S, string bodyId, V2 face, bool caseOnly, Cartridge cart, V2? muzzle) {
		V2 to = new V2(face.x + 1, face.y);
		if (muzzle is V2 mz) { double dx = mz.x - face.x, dy = mz.y - face.y, l = Math.Sqrt(dx * dx + dy * dy); if (l > 1) to = new V2(face.x + dx / l, face.y + dy / l); }
		V2 f = S != null ? sim.designToWorld(S, bodyId, face) : face, ax = S != null ? sim.designToWorld(S, bodyId, to) : to;
		var o = Space.FromDesign(f.x, f.y, 0);
		var o2 = Space.FromDesign(ax.x, ax.y, 0);
		Round(cart, o, o2 - o, caseOnly, 1, null);
	}
	void DrawRounds(Design d, sim.Sim S, sim.Body hoverBody) {
		var br = d.breech;
		if (br.on && br.hasFace && !br.cylinder.on) {
			V2? mz = br.hasMuzzle ? br.muzzle : null;
			if (S != null) {
				if (S.chambered) Chambered(S, br.chamber, br.face, false, br.cart, mz);
				if (S.inTransit) Chambered(S, br.breech, br.face, false, br.cart, mz);
				if (S.spent && S.physicalFeed) Chambered(S, br.chamber, br.face, true, br.cart, mz);
			} else if (br.loaded) Chambered(null, br.chamber, br.face, false, br.cart, mz);
			for (int k = 0; k < br.more.Count; k++) {
				var c = br.more[k];
				var cc = c.ownCart ? c.cart : br.cart;
				V2? cm = c.hasMuzzle ? c.muzzle : null;
				if (S != null && k + 1 < S.chambers.Count) {
					var st = S.chambers[k + 1];
					if (st.chambered) Chambered(S, c.chamber, c.face, false, cc, cm);
					if (st.spent && S.physicalFeed) Chambered(S, c.chamber, c.face, true, cc, cm);
				} else if (S == null && c.loaded) Chambered(null, c.chamber, c.face, false, cc, cm);
			}
		}
		if (S == null) return;
		foreach (var b in S.bodies) {   // loose rounds: on the bench, in the hand, or sitting in the open action
			if (!b.isRound || b.gone) continue;
			V2 h = sim.wpt(b, new V2(b.headLx, 0)), t = sim.wpt(b, new V2(b.headLx + 0.001, 0));
			double z = (b.z + b.zVis) * 1000;
			var o = Space.FromDesign(h.x * 1000, h.y * 1000, z);
			var o2 = Space.FromDesign(t.x * 1000, t.y * 1000, z);
			Cartridge rc = d.breech.cart;
			if (b.slot > 0 && b.slot < S.chambers.Count) rc = S.chambers[b.slot].cart;
			Round(rc, o, o2 - o, b.isCase, b == hoverBody ? 1.3f : 1f, b);
		}
	}

	// ---------------------------------------------------------------- picking
	// The nearest thing drawn under a ray (world): its entry and the distance along the ray
	public Shown Pick(Ray ray, out float dist, Func<Shown, bool> ok = null) => Pick(ray, out dist, out _, ok);
	// ...and the surface's direction there (world, facing back along the ray)
	public Shown Pick(Ray ray, out float dist, out Vector3 normal, Func<Shown, bool> ok = null) {
		Shown best = null;
		dist = float.MaxValue;
		normal = new Vector3(0, 0, 1);
		foreach (var s in shown) {
			if (ok != null && !ok(s)) continue;
			var rot = s.go.WorldRotation;
			var inv = rot.Inverse;
			var o = inv * (ray.Position - s.go.WorldPosition);
			var dir = inv * ray.Forward;
			if (!HitsBox(o, dir, s.pm.lo, s.pm.hi, dist)) continue;
			var T = s.pm.tris;
			for (int i = 0; i + 2 < T.Count; i += 3) {
				float t = HitTri(o, dir, T[i], T[i + 1], T[i + 2]);
				if (t > 0 && t < dist) {
					dist = t; best = s;
					var n = Vector3.Cross(T[i + 1] - T[i], T[i + 2] - T[i]);
					if (Vector3.Dot(n, dir) > 0) n = n * -1;
					normal = rot * n;
				}
			}
		}
		float l = normal.Length;
		if (l > 1e-9f) normal = normal / l;
		return best;
	}
	// Everything drawn under a ray, nearest first (one entry per part: its nearest hit)
	public List<(Shown s, float dist)> PickAll(Ray ray, Func<Shown, bool> ok = null) {
		var o2 = new List<(Shown, float)>();
		foreach (var s in shown) {
			if (ok != null && !ok(s)) continue;
			var inv = s.go.WorldRotation.Inverse;
			var o = inv * (ray.Position - s.go.WorldPosition);
			var dir = inv * ray.Forward;
			if (!HitsBox(o, dir, s.pm.lo, s.pm.hi, float.MaxValue)) continue;
			float near = float.MaxValue;
			var T = s.pm.tris;
			for (int i = 0; i + 2 < T.Count; i += 3) {
				float t = HitTri(o, dir, T[i], T[i + 1], T[i + 2]);
				if (t > 0 && t < near) near = t;
			}
			if (near < float.MaxValue) o2.Add((s, near));
		}
		o2.Sort((a, b) => a.Item2.CompareTo(b.Item2));
		return o2;
	}
	static bool HitsBox(Vector3 o, Vector3 d, Vector3 lo, Vector3 hi, float far) {
		float t0 = 0, t1 = far;
		for (int a = 0; a < 3; a++) {
			float oa = a == 0 ? o.x : a == 1 ? o.y : o.z, da = a == 0 ? d.x : a == 1 ? d.y : d.z;
			float la = (a == 0 ? lo.x : a == 1 ? lo.y : lo.z) - 0.01f, ha = (a == 0 ? hi.x : a == 1 ? hi.y : hi.z) + 0.01f;
			if (MathF.Abs(da) < 1e-9f) { if (oa < la || oa > ha) return false; continue; }
			float ta = (la - oa) / da, tb = (ha - oa) / da;
			if (ta > tb) (ta, tb) = (tb, ta);
			t0 = MathF.Max(t0, ta); t1 = MathF.Min(t1, tb);
			if (t0 > t1) return false;
		}
		return true;
	}
	static float HitTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c) {   // Moller-Trumbore, both faces
		Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
		float det = Vector3.Dot(e1, p);
		if (MathF.Abs(det) < 1e-12f) return -1;
		float inv = 1 / det;
		Vector3 s = o - a;
		float u = Vector3.Dot(s, p) * inv;
		if (u < 0 || u > 1) return -1;
		Vector3 q = Vector3.Cross(s, e1);
		float v = Vector3.Dot(d, q) * inv;
		if (v < 0 || u + v > 1) return -1;
		return Vector3.Dot(e2, q) * inv;
	}
}
