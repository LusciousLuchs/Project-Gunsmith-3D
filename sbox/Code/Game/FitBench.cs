// PolyGun (s&box port) - the fitting bench (app/fitbench.cpp): attachments from the Attachments folder fitted to the
// gun's rails and attachment points (core fit: sites, place, check), their weight on what carries them, loadouts in a
// Loadouts folder, and the attachments drawn riding on the gun (render.cpp drawAttachments: each on its carrier's live
// pose, an extended magazine wherever each copy of the gun's magazine is, the one being placed as a green or red ghost).
using Sandbox;
using P = PolyGun.partmesh;

namespace PolyGun;

public sealed class FitBench {
	public const string LOADOUTS = "Loadouts";
	public string pick = "";          // the attachment being placed (its file), "" = none
	public Design pickD = new();
	public int sel = -1;              // the fitted one picked
	public bool hoverOn;              // placing: the slot or point under the mouse
	public int hoverSite;
	public double hoverAlong;
	public string hoverWhy = "";
	public string loadoutName = "";

	// ---------------------------------------------------------------- the Attachments folder
	public static List<string> Files() {
		var o = new List<string>();
		foreach (var f in Doc.List(Doc.ATTACHMENTS)) o.Add(f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 5) : f);
		o.Sort(string.CompareOrdinal);
		return o;
	}
	public static bool Load(string file, out Design d) {
		d = null;
		string text = files?.read(Doc.ATTACHMENTS + "/" + file + ".json");
		if (text == null) return false;
		if (!Doc.Parse(text, out var x, out _) || !x.attach.on) return false;
		autoAttach(x);
		if (empty(x.name)) x.name = file;
		d = x;
		return true;
	}
	// aluminium unless a part has its own weight (a turned part: about pi/4 of its box) (g)
	public static double Mass(Design att) {
		double g = 0;
		foreach (var b in att.bodies) {
			if (b.mass > 0) { g += b.mass; continue; }
			double a = 0;
			for (int i = 0; i < b.pts.Count; i++) { V2 p = b.pts[i], q = b.pts[(i + 1) % b.pts.Count]; a += p.x * q.y - q.x * p.y; }
			double area = Math.Abs(a) / 2;
			g += (b.round ? area * b.thick * 0.785 : area * b.thick) * 0.0027;
		}
		return g;
	}

	// ---------------------------------------------------------------- where things are
	static fit.Site SiteByKey(List<fit.Site> ss, string k) { foreach (var s in ss) if (s.key() == k) return s; return null; }
	// each one again where it was, in order (adapters first, as they were fitted); those whose mount is gone drop off
	public void Refit(Design gun, List<fit.Item> items) {
		var kept = new List<fit.Item>();
		foreach (var it in items) {
			var ss = fit.sites(gun, kept);
			var s = SiteByKey(ss, it.site);
			if (s == null) continue;   // (its mount is gone from the gun)
			var n = ((ICloneable<fit.Item>)it).Clone();
			n.att = it.att;
			n.along = s.rail ? fit.snapAlong(s, it.along) : 0;
			n.xf = fit.place(n.att, s, n.along);
			kept.Add(n);
		}
		items.Clear();
		items.AddRange(kept);
		if (sel >= items.Count) sel = -1;
	}
	// the gun's part an item rides on: "g:rail:<part>" / "g:pt:<part>:i": that part; "aK:...": whatever carries item K
	public static string Carrier(List<fit.Item> items, fit.Item it) {
		if (it.site.StartsWith("g:", StringComparison.Ordinal)) {
			int a = it.site.IndexOf(':', 2);
			if (a < 0) return "";
			int b = it.site.IndexOf(':', a + 1);
			return b < 0 ? it.site.Substring(a + 1) : it.site.Substring(a + 1, b - a - 1);
		}
		int k = 0, i = 1;
		while (i < it.site.Length && char.IsDigit(it.site[i])) { k = k * 10 + (it.site[i] - '0'); i++; }
		if (k >= 0 && k < items.Count && !ReferenceEquals(items[k], it)) return Carrier(items, items[k]);
		return "";
	}
	public static string SiteLabel(Design gun, List<fit.Item> items, string key) {
		foreach (var s in fit.sites(gun, items)) if (s.key() == key) {
			int bi = s.owner < 0 ? gun.bodyIndex(s.part) : -1;
			string on = s.owner >= 0 && s.owner < items.Count ? "on the " + items[s.owner].att.name : bi >= 0 ? "on the " + gun.bodies[bi].name : "";
			return (s.rail ? "Picatinny rail " : s.type + " ") + on;
		}
		return "?";
	}
	// design mm (y down) -> drawing frame (y up): W = U S p with S = diag(1, -1, 1); on the gun: U S (O + R (p - spot))
	public static P.Matrix Matrix(fit.Item it) {
		double[] s = { 1, -1, 1 };
		var Q = new double[3, 3];
		for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) Q[r, c] = s[r] * it.xf.R[r][c] * s[c];
		var sp = it.spot();
		double[] ws = { sp.x * P.U, -sp.y * P.U, sp.z * P.U }, wo = { it.xf.O.x * P.U, -it.xf.O.y * P.U, it.xf.O.z * P.U }, t = new double[3];
		for (int r = 0; r < 3; r++) t[r] = wo[r] - (Q[r, 0] * ws[0] + Q[r, 1] * ws[1] + Q[r, 2] * ws[2]);
		return new P.Matrix {
			m0 = (float)Q[0, 0], m4 = (float)Q[0, 1], m8 = (float)Q[0, 2], m12 = (float)t[0],
			m1 = (float)Q[1, 0], m5 = (float)Q[1, 1], m9 = (float)Q[1, 2], m13 = (float)t[1],
			m2 = (float)Q[2, 0], m6 = (float)Q[2, 1], m10 = (float)Q[2, 2], m14 = (float)t[2],
			m15 = 1,
		};
	}
	// the gun's part an extended magazine stands in for (-1: not one)
	public static int SwappedMagPart(Design gun, fit.Item it) {
		if (it.att.attach.job != "magazine" || !it.site.StartsWith("g:mag:", StringComparison.Ordinal)) return -1;
		return gun.bodyIndex(it.site.Substring(6));
	}
	// placing: fit the picked one at the hovered spot. The message to show, or null if it went on
	public string Place(Design gun, List<fit.Item> items, bool keepPick, out bool magazine) {
		magazine = false;
		var ss = fit.sites(gun, items);
		if (!hoverOn || hoverSite < 0 || hoverSite >= ss.Count) return null;
		if (!empty(hoverWhy)) return "It can't go there: " + hoverWhy + ".";
		var it = new fit.Item { file = pick, att = pickD, site = ss[hoverSite].key(), along = hoverAlong };
		it.xf = fit.place(it.att, ss[hoverSite], hoverAlong);
		items.Add(it);
		sel = items.Count - 1;
		string msg = null;
		if (it.att.attach.job == "magazine") { magazine = true; msg = "The " + it.att.name + " is in: the gun's magazine is this one now."; }
		if (!keepPick) pick = "";   // (Shift: fit another)
		return msg;
	}
	public void Leave() { pick = ""; hoverOn = false; sel = -1; }

	// ---------------------------------------------------------------- loadouts
	public static List<string> LoadoutFiles() {
		var o = new List<string>();
		foreach (var f in Doc.List(LOADOUTS)) o.Add(f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 5) : f);
		o.Sort(string.CompareOrdinal);
		return o;
	}
	public static bool SaveLoadout(Design gun, List<fit.Item> items, string name) {
		if (files == null) return false;
		files.makeDirs(LOADOUTS);
		return files.write(LOADOUTS + "/" + Doc.SafeFileName(name) + ".json", fit.loadoutToJson(gun.name, items));
	}
	// the message to show, or null when it couldn't be read
	public static string LoadLoadout(Design gun, List<fit.Item> items, string name) {
		string text = files?.read(LOADOUTS + "/" + name + ".json");
		if (text == null) return null;
		string g = "";
		var es = new List<fit.LoadoutEntry>();
		if (!fit.loadoutFromJson(text, ref g, es)) return null;
		items.Clear();
		int missing = 0, wontFit = 0;
		foreach (var e in es) {   // each in order (an adapter before what sits on it), checked again: the gun may have changed
			if (!Load(e.file, out var att)) { missing++; continue; }
			if (att.attach.job == "tripod") continue;   // (0.10.5: tripods are set down on the range, not fitted)
			var s = SiteByKey(fit.sites(gun, items), e.site);
			if (s == null) { wontFit++; continue; }
			double along = s.rail ? fit.snapAlong(s, e.along) : 0;
			if (!empty(fit.check(gun, items, att, s, along))) { wontFit++; continue; }
			items.Add(new fit.Item { file = e.file, att = att, site = e.site, along = along, on = e.on, xf = fit.place(att, s, along) });
		}
		string msg = "Loadout " + name + ": " + items.Count + " fitted";
		if (missing > 0) msg += ", " + missing + " not in your Attachments folder";
		if (wontFit > 0) msg += ", " + wontFit + " no longer fit this gun";
		if (g != gun.name && !empty(g)) msg += " (it was saved for " + g + ")";
		return msg + ".";
	}
}

// The attachments drawn on the gun: one object per attachment part, its models built once per attachment design
public sealed class AttachView {
	readonly GameObject root;
	readonly List<GameObject> pool = new();
	readonly List<ModelRenderer> poolR = new();
	int used;
	readonly Dictionary<Design, PartModel[]> models = new();
	public int drawn;   // (for the checks: parts drawn this frame)

	public AttachView(GameObject parent) { root = new GameObject(parent, true, "Attachments"); }

	PartModel[] ModelsOf(Design att) {
		if (models.TryGetValue(att, out var ms) && ms.Length == att.bodies.Count) return ms;
		ms = new PartModel[att.bodies.Count];
		for (int i = 0; i < ms.Length; i++) {
			try { ms[i] = Models.Part(att, i); } catch (Exception) { ms[i] = null; }
		}
		models[att] = ms;
		return ms;
	}
	void Part(PartModel pm, BodyDef b, P.Matrix M, float alpha, Color? tint) {
		if (pm?.model == null) return;
		if (used >= pool.Count) {
			var go = new GameObject(root, true, "attachment part");
			pool.Add(go);
			poolR.Add(go.AddComponent<ModelRenderer>());
		}
		var g = pool[used];
		var r = poolR[used];
		used++;
		drawn++;
		if (!g.Enabled) g.Enabled = true;
		if (r.Model != pm.model) r.Model = pm.model;
		Color c = tint ?? Looks.Tint(b);
		r.Tint = new Color(c.r, c.g, c.b, (tint != null ? 1 : c.a) * alpha);
		var mat = Looks.For(b);
		if (r.MaterialOverride != mat) r.MaterialOverride = mat;
		Space.Place(g, M);
	}
	void Attachment(Design att, P.Matrix Mfit, float alpha, Color? tint) {
		var ms = ModelsOf(att);
		for (int i = 0; i < att.bodies.Count && i < ms.Length; i++) {
			var b = att.bodies[i];
			V2 c = centroidOf(b);
			Part(ms[i], b, P.MatrixMultiply(P.MatrixTranslate((float)c.x * P.U, -(float)c.y * P.U, (float)(b.z * P.U)), Mfit), alpha, tint);
		}
	}

	// every fitted attachment, riding on the live gun (list: the gun's render entries this frame)
	public void Update(Design gun, sim.Sim S, List<fit.Item> items, List<P.RB> list, FitBench fb, bool fitting) {
		used = 0; drawn = 0;
		P.Matrix Delta(string carrier) {   // a part it rides on that has moved (a slide with a rail): with it
			int bi = gun.bodyIndex(carrier);
			if (bi < 0) return P.MatrixIdentity();
			foreach (var r in list) if (r.tmpl == bi) {
				V2 c = centroidOf(gun.bodies[bi]);
				return P.MatrixMultiply(P.MatrixInvert(P.MatrixTranslate((float)c.x * P.U, -(float)c.y * P.U, P.bodyZ(gun, bi))), r.mat);
			}
			return P.MatrixIdentity();
		}
		foreach (var it in items) {
			if (it.att.attach.job == "tripod") continue;   // (0.10.5) tripods stand on the ground, not on the gun
			if (it.att.attach.job == "magazine") {   // (0.10.6) the gun's magazine now: drawn wherever each copy of it is
				int t = FitBench.SwappedMagPart(gun, it);
				BodyDef am = null;
				foreach (var b in it.att.bodies) if (b.magazine && !b.magFixed) { am = b; break; }
				if (t < 0 || am == null || S == null) continue;
				V2 ca = centroidOf(am);
				var sp = it.spot();
				V2 cn = new V2(ca.x + it.xf.O.x - sp.x, ca.y + it.xf.O.y - sp.y);   // its middle as fitted (gun mm)
				P.Matrix bas = FitBench.Matrix(it), inv = P.MatrixInvert(P.MatrixTranslate((float)cn.x * P.U, -(float)cn.y * P.U, P.bodyZ(gun, t)));
				string part = gun.bodies[t].id;
				foreach (var b in S.bodies) {
					if (b.gone || (empty(b.tmpl) ? b.id : b.tmpl) != part) continue;
					P.Matrix M = P.poseMatrix(gun, t, b.x * 1000, b.y * 1000, b.a, b.roll);
					if (b.isMag) { float dz = (float)(b.z * 1000 - gun.bodies[t].z) * P.U; if (Math.Abs(dz) > 1e-5f) M = P.MatrixMultiply(M, P.MatrixTranslate(0, 0, dz)); }
					Attachment(it.att, P.MatrixMultiply(bas, P.MatrixMultiply(inv, M)), 1f, null);
				}
				continue;
			}
			Attachment(it.att, P.MatrixMultiply(FitBench.Matrix(it), Delta(FitBench.Carrier(items, it))), 1f, null);
		}
		if (fitting && fb != null && !empty(fb.pick) && fb.hoverOn) {   // where the one being placed would go: green if it can, red if not
			var ss = fit.sites(gun, items);
			if (fb.hoverSite >= 0 && fb.hoverSite < ss.Count) {
				var g = new fit.Item { file = fb.pick, att = fb.pickD, site = ss[fb.hoverSite].key(), along = fb.hoverAlong };
				g.xf = fit.place(g.att, ss[fb.hoverSite], g.along);
				bool ok = empty(fb.hoverWhy);
				Attachment(g.att, P.MatrixMultiply(FitBench.Matrix(g), Delta(FitBench.Carrier(items, g))), 0.55f, ok ? Color.FromBytes(110, 230, 140) : Color.FromBytes(255, 100, 80));
			}
		}
		for (int i = used; i < pool.Count; i++) if (pool[i].Enabled) pool[i].Enabled = false;
		// (models of attachments no longer fitted go)
		if (models.Count > items.Count + 2) {
			var keep = new HashSet<Design>();
			foreach (var it in items) keep.Add(it.att);
			if (fb != null) keep.Add(fb.pickD);
			foreach (var k in models.Keys.ToList()) if (!keep.Contains(k)) models.Remove(k);
		}
	}
}
