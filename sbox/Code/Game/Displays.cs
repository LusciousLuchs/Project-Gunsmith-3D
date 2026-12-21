// Your guns on the displays (shop3d.cpp shopDrawPeople's display part, panel_map.cpp's display panel): each display
// ShopThing shows the guns chosen for its places, built with the part models the designer uses, lying under the glass
// of a case, hanging on a wall rack, standing muzzle up in a rifle rack or cabinet (a handgun hangs muzzle down on a
// peg), or turning slowly on the showpiece stand; a gun too long for the display is shrunk to fit. Walk up to a display
// and press E (or F) to choose its guns (the original chose them in the level editor's build mode, which this port
// leaves to the s&box editor). What you choose is kept with the career, per property and display.
using Sandbox;
using static PolyGun.CareerFiles;

namespace PolyGun;

public sealed class Displays {
	const float IPM = 39.3700787f;
	readonly GameObject parent;
	sealed class Shown { public GameObject holder; public GunView view; public string gun = ""; public int version; }
	readonly Dictionary<(ShopThing t, int slot), Shown> shown = new();
	public int GunsShown;   // (how many guns were placed this frame: the checks)
	public readonly List<(ShopThing t, int slot, string gun, int mode, Vector3 at, Rotation rot, float fit)> placed = new();

	public Displays(GameObject parent) { this.parent = parent; }

	// how a gun sits on a display: 0 lying under glass, 1 hanging on the wall, 2 standing muzzle up in a rack, 3 turning
	// on a stand; where (the display's own x out of its front, y up, z along it, metres) and the longest that fits (mm)
	public static (int mode, float most, Vector3 at) SeatOf(string type, int slot) {
		if (type == "display_case") return (0, 1250, new Vector3(0, 0.9f, 0));
		if (type == "display_tallrack") return (2, 1350, new Vector3(0.02f, 0.13f, -0.42f + 0.168f * slot));
		if (type == "display_shortrack") return (2, 1100, new Vector3(0.02f, 0.1f, -0.285f + 0.19f * slot));
		if (type == "display_cabinet") return (2, 1500, new Vector3(-0.03f, 0.16f, -0.27f + 0.27f * slot));
		if (type == "display_pedestal") return (3, 1100, new Vector3(0, 1.18f, 0));
		return (1, 1250, new Vector3(0.06f, 1.45f, 0));
	}

	// each frame: floorZ is the shop's floor (world inches), time turns the showpieces
	public void Update(float floorZ, float time) {
		GunsShown = 0;
		placed.Clear();
		var seen = new HashSet<(ShopThing, int)>();
		foreach (var t in ShopThing.All) {
			string type = t.Type;
			int n = displaySlots(type);
			if (n <= 0) continue;
			var guns = displayGuns(t);
			var f3 = t.WorldRotation.Forward;
			var f = new Vector3(f3.x, f3.y, 0);
			f = f.Length > 1e-6f ? f / f.Length : new Vector3(1, 0, 0);
			var side = new Vector3(f.y, -f.x, 0);   // (the original's local z, along the display)
			var Z = new Vector3(0, 0, 1);
			var basePt = new Vector3(t.WorldPosition.x, t.WorldPosition.y, floorZ);
			for (int slot = 0; slot < guns.Count; slot++) {
				if (guns[slot].Length == 0) continue;
				var g = careerGun(guns[slot]);
				if (g?.d == null || g.d.bodies.Count == 0) continue;
				var (mode, most, at) = SeatOf(type, slot);
				double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
				foreach (var b in g.d.bodies) foreach (var q in b.pts) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
				double len = Math.Max(1.0, x1 - x0);
				float fit = (float)Math.Min(1.0, most / len);
				Rotation rot;
				if (mode == 0) rot = Rotation.LookAt(-side, -f);                // (on its side, under the glass, its right side up)
				else if (mode == 2) {                                            // standing on its butt, muzzle up, its side to you
					bool small = len < 380;                                       // (a handgun hangs muzzle down on a peg)
					rot = small ? Rotation.LookAt(-Z, -side) : Rotation.LookAt(Z, side);
					at.y += (float)(len * 0.001 * fit) / 2 + (small ? 0.05f : 0.0f);
				} else if (mode == 3 && t.Turns) {                               // (it turns slowly)
					float a = time * 0.45f;
					var dir = -side * MathF.Cos(a) + f * MathF.Sin(a);
					rot = Rotation.LookAt(dir, Z);
				} else rot = Rotation.LookAt(-side, Z);                          // hanging (and the stand): muzzle along it, its right side to you
				var pos = basePt + (f * at.x + Z * at.y + side * at.z) * IPM;
				var key = (t, slot);
				seen.Add(key);
				if (!shown.TryGetValue(key, out var s)) {
					s = new Shown { holder = new GameObject(parent, true, "Display gun") };
					s.view = new GunView(s.holder);
					shown[key] = s;
				}
				if (!s.holder.Enabled) s.holder.Enabled = true;
				if (s.gun != guns[slot] || s.version == 0) { s.gun = guns[slot]; s.version = ++versions; }
				s.view.Update(g.d, s.version, false, null, false, -1, -1, null);
				s.view.Root.LocalPosition = -Space.FromDesign((x0 + x1) / 2, (y0 + y1) / 2, 0);   // (about its middle)
				s.holder.WorldPosition = pos;
				s.holder.WorldRotation = rot;
				s.holder.LocalScale = new Vector3(fit, fit, fit);
				GunsShown++;
				placed.Add((t, slot, guns[slot], mode, pos, rot, fit));
			}
		}
		foreach (var kv in shown) if (!seen.Contains(kv.Key) && kv.Value.holder.Enabled) kv.Value.holder.Enabled = false;
	}
	static int versions;

	// ---------------------------------------------------------------- what's chosen, kept with the career
	static string KeyOf(ShopThing t) {
		var p = t.WorldPosition;
		return sprintf("%d:%s@%d,%d,%d", CAREER.here, t.Type, (int)MathF.Round(p.x / 4), (int)MathF.Round(p.y / 4), (int)MathF.Round(p.z / 4));
	}
	static string FileOf() => careerDir() + "/displays.txt";
	// the career's choices put onto the displays in this scene (when the career starts, and after going to another property)
	public static void Load() {
		if (!active || files == null) return;
		string s = files.read(FileOf());
		if (s == null) return;
		var got = new Dictionary<string, (string guns, bool turns)>();
		foreach (var line in s.Split('\n')) {
			var c = line.TrimEnd('\r').Split('\t');
			if (c.Length >= 3) got[c[0]] = (c[1], c[2] != "0");
		}
		foreach (var t in ShopThing.All)
			if (displaySlots(t.Type) > 0 && got.TryGetValue(KeyOf(t), out var v)) { t.Guns = v.guns; t.Turns = v.turns; }
	}
	public static void Save() {
		if (!active || files == null) return;
		var got = new SortedDictionary<string, string>(StringComparer.Ordinal);
		string old = files.read(FileOf());
		if (old != null) foreach (var line in old.Split('\n')) { var c = line.TrimEnd('\r').Split('\t'); if (c.Length >= 3) got[c[0]] = line.TrimEnd('\r'); }
		foreach (var t in ShopThing.All) if (displaySlots(t.Type) > 0) got[KeyOf(t)] = KeyOf(t) + "\t" + (t.Guns ?? "") + "\t" + (t.Turns ? "1" : "0");
		files.makeDirs(careerDir());
		files.write(FileOf(), string.Join("\n", got.Values) + "\n");
	}
	// one place on a display (setDisplayGun)
	public static void SetGun(ShopThing t, int slot, string gun) {
		var g = displayGuns(t);
		if (slot < 0 || slot >= g.Count) return;
		g[slot] = gun ?? "";
		t.Guns = g.Count == 1 ? g[0] : string.Join("|", g);   // (a one-gun display keeps its plain name)
	}

	// ---------------------------------------------------------------- the display's screen (the original's display panel)
	public static string NameOf(string type) => type switch {
		"display_case" => "Gun display case", "display_rack" => "Gun wall rack", "display_tallrack" => "Tall rifle rack (6)",
		"display_shortrack" => "Short rifle rack (4)", "display_cabinet" => "Glass gun cabinet (3)", "display_pedestal" => "Showpiece stand",
		"display_stand" => "Accessory stand", _ => "Display",
	};
	public static void Screen(Im im, ShopThing e) {
		if (e == null) return;
		im.Muted(e.InStorefront ? "In your storefront: it counts toward the store's rating." : "Outside your storefront: it doesn't count toward the store's rating.");
		int n = displaySlots(e.Type);
		if (n <= 0) return;
		var guns = displayGuns(e);
		var items = new List<(string value, string text)> { ("", "Empty") };
		foreach (var g in careerGuns()) items.Add((g.name, g.name));
		bool changed = false;
		const string TIP = "One of your guns on show. Customers who see it may ask for it (and pay a little more for it).";
		for (int i = 0; i < n; i++) {
			string label = n == 1 ? (e.Type == "display_pedestal" ? "Showpiece" : "Gun shown") : sprintf("Place %d", i + 1);
			string tip = n == 1 && e.Type == "display_pedestal" ? "The gun you're proudest of, on its own stand under a light. Customers notice it most: they ask for it twice as often." : TIP;
			string cur = guns[i];
			if (im.Combo(label + "##dispgun" + i, ref cur, items, tip)) { SetGun(e, i, cur); changed = true; }
		}
		if (careerGuns().Count == 0) im.Muted("You have no guns yet: design one, save it, and it can go on show.");
		if (n > 1 && im.Button("Fill the empty places with your guns###fillplaces")) {
			int k = 0;
			var all = careerGuns();
			for (int i = 0; i < n && all.Count > 0; i++) if (guns[i].Length == 0) SetGun(e, i, all[k++ % all.Count].name);
			changed = true;
		}
		if (e.Type == "display_pedestal") {
			bool turns = e.Turns;
			if (im.Check("Turns slowly##turns", ref turns)) { e.Turns = turns; changed = true; }
		}
		if (changed) { Save(); careerNoteThings(ShopThing.All, CAREER.here); careerSave(); }
	}
}
