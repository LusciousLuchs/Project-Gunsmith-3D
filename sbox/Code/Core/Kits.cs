// Gunsmith3D - action kits (see kits.hpp; translated from kits.cpp).
namespace PolyGun;

public static partial class G {
	public static List<KitInfo> actionKits() {
		if (L.kits == null) L.kits = new List<KitInfo> {
			new KitInfo("blowback", "blowback", "Straight blowback (pistol)", "The slide's weight and its spring hold the breech shut. Simplest of all; for small pistol rounds."),
			new KitInfo("tilting", "tilting", "Tilting barrel, Browning cam lock (pistol)", "Barrel and slide locked together, then a cam drops the barrel's back to unlock. Most service pistols."),
			new KitInfo("gaspistol", "gaspistol", "Gas-operated, locked slide (pistol)", "A latch holds the slide shut; gas from the barrel pushes a rod that frees and drives it."),
			new KitInfo("longrecoil", "longrecoil", "Long recoil", "Barrel and bolt recoil the whole way together; the barrel returns first, the bolt follows."),
			new KitInfo("boltaction", "boltaction", "Turn bolt, magazine fed (rifle)", "A bolt you lift, pull, push and turn down; locking lugs at the front, cocks on closing."),
			new KitInfo("single", "single", "Turn bolt, single shot (rifle)", "The same bolt with no magazine: load each round by hand."),
			new KitInfo("pump", "pump", "Pump action with tube magazine", "Slide the fore-end back and forward: an action bar works the bolt, a lifter raises each round from the tube."),
			new KitInfo("pumpshotgun", "pumpshotgun", "Pump action, shotgun", "The pump action sized for 12-gauge shells."),
			new KitInfo("revolver", "revolver", "Double-action revolver", "A turning cylinder of chambers lines each one up with the barrel; the trigger turns it and drops the hammer."),
			new KitInfo("derringer", "derringer", "Break-open, two barrels", "Barrels hinged at the front that tip up to load; fires one barrel per pull."),
			new KitInfo("belted", "belted", "Belt-fed blowback", "The blowback slide also works a pawl that pulls a belt of rounds through."),
		};
		return L.kits;
	}

	public static Design kitDesign(string key) {
		foreach (var k in actionKits()) if (key == k.key) return loadPreset(k.preset);
		return new Design();
	}

	public static void translateDesign(Design d, double dx, double dy) {
		void mv(ref V2 p) { p.x += dx; p.y += dy; }
		void mvAll(List<V2> l) { for (int i = 0; i < l.Count; i++) { var p = l[i]; mv(ref p); l[i] = p; } }
		mv(ref d.sights.rear); mv(ref d.sights.front);
		for (int i = 0; i < d.mirrorPlanes.Count; i++) { var pl = d.mirrorPlanes[i]; if (pl.axis == 0) pl.at += dx; else if (pl.axis == 1) pl.at += dy; d.mirrorPlanes[i] = pl; }
		foreach (var b in d.bodies) {
			mvAll(b.pts);
			mvAll(b.roundPath);
			if (b.swing.on) mv(ref b.swing.at);
			mvAll(b.depthRef);
			mvAll(b.meshRef);
			mvAll(b.markRef);
			if (b.gen.on) { mv(ref b.gen.top); mvAll(b.gen.pts0); }
			if (b.ctrl != "none") mv(ref b.ctrlPt);
			mv(ref b.mirrorA); mv(ref b.mirrorB);
			carve.moveCarves(b, dx, dy);
			mounts.moveMounts(b, dx, dy);
			foreach (var m in b.marks) for (int i = 0; i < m.pts.Count; i++) { var p = m.pts[i]; p.x += dx; p.y += dy; m.pts[i] = p; }
			for (int i = 0; i < b.mesh.v.Count; i++) { var v = b.mesh.v[i]; v.x += dx; v.y += dy; b.mesh.v[i] = v; }
		}
		foreach (var j in d.joints) { mv(ref j.p); mv(ref j.pa); mv(ref j.pb); mvAll(j.path); }
		var br = d.breech;
		mv(ref br.face); mv(ref br.muzzle); mv(ref br.strikerTip);
		foreach (var c in br.more) { mv(ref c.face); mv(ref c.muzzle); }
		foreach (HandHold h in new[] { d.pose.firing, d.pose.support, d.pose.butt }) mv(ref h.at);
		foreach (var kv in d.anims) foreach (var k in kv.Value.keys) { mv(ref k.firing.at); mv(ref k.support.at); }
	}

	public static int insertKit(Design D, Design kitIn, V2 at) {
		if (kitIn.bodies.Count == 0) return -1;
		Design kit = kitIn.Clone();
		V2 from = kit.breech.on && kit.breech.hasFace ? kit.breech.face : new V2(0, 0);
		translateDesign(kit, at.x - from.x, at.y - from.y);
		// new names: the kit's ids, made unique against the gun's (a second kit gets _2, _3...)
		SortedSet<string> ids = newSet(), names = newSet();
		foreach (var b in D.bodies) { ids.Add(b.id); names.Add(b.name); }
		var nid = newMap<string>();
		foreach (var b in kit.bodies) {
			string id = b.id;
			for (int n = 2; ids.Contains(id); n++) id = b.id + "_" + toStr(n);
			ids.Add(id); nid[b.id] = id;
		}
		void ren(ref string s) { if (nid.TryGetValue(s, out var it)) s = it; }
		var tag = newMap<string>();   // weld and mirror tags: the kit's own, kept apart from the gun's
		string pre = "kit" + toStr(D.bodies.Count) + "-";
		void retag(ref string t) { if (empty(t)) return; if (!tag.ContainsKey(t)) tag[t] = pre + t; t = tag[t]; }
		int first = D.bodies.Count;
		bool hasFcg = D.bodies.Any(x => x.fcg);
		foreach (var b0 in kit.bodies) {
			var b = b0.Clone();
			b.edLayer = -1;              // (into the layer you're working in)
			if (hasFcg) b.fcg = false;   // (one fire control group per gun: the gun's own stays)
			ren(ref b.id); ren(ref b.feedPawl); ren(ref b.rail.@base);
			retag(ref b.weld); retag(ref b.mirror);
			string @base = b.name;
			for (int n = 2; names.Contains(b.name); n++) b.name = @base + " (" + toStr(n) + ")";
			names.Add(b.name);
			D.bodies.Add(b);
		}
		foreach (var j0 in kit.joints) {
			var j = j0.Clone();
			ren(ref j.a); ren(ref j.b); ren(ref j.guide); ren(ref j.rel);
			for (int i = 0; i < j.more.Count; i++) { var m = j.more[i]; ren(ref m); j.more[i] = m; }
			D.joints.Add(j);
		}
		BreechDef br = kit.breech.Clone();
		ren(ref br.breech); ren(ref br.chamber); ren(ref br.striker);
		foreach (var c in br.more) { ren(ref c.breech); ren(ref c.chamber); }
		for (int i = 0; i < br.gas.Count; i++) { var g = br.gas[i]; ren(ref g.piston); br.gas[i] = g; }
		ren(ref br.cylinder.indexBy);
		D.breech = br;
		if (!kit.fcgRequired) D.fcgRequired = false;   // (a kit from an older example fires as it comes, with its built-in fire control)
		if (!D.pose.firing.on) {   // a gun with no hands yet: hold it the way the kit's example is held
			Pose P = kit.pose.Clone();
			ren(ref P.firing.part); ren(ref P.support.part); ren(ref P.butt.part);
			D.pose = P;
		}
		return first;
	}

	public static bool untouchedBlank(Design D) {
		Design blank = loadPreset("blank");
		if (D.bodies.Count != 1 || D.joints.Count != 0 || D.breech.on || blank.bodies.Count != 1) return false;
		BodyDef a = D.bodies[0], b = blank.bodies[0];
		if (a.id != b.id || a.pts.Count != b.pts.Count) return false;
		for (int i = 0; i < a.pts.Count; i++) if (Math.Abs(a.pts[i].x - b.pts[i].x) > 1e-6 || Math.Abs(a.pts[i].y - b.pts[i].y) > 1e-6) return false;
		return true;
	}

	public static double kitScale(Design kit, Cartridge c) {
		double a = kit.breech.cart.oal, b = c.oal;
		return a > 1 && b > 1 ? b / a : 1;
	}
	public static double kitSpringScale(Design kit, Cartridge c) {
		// The recoiling parts scale in weight by s^3; the push (impulse) changes by I'/I, so they set off with energy
		// (I'/I)^2 / s^3 times the old, over a travel s times longer: a spring that soaks it up in the same share of its
		// travel is (I'/I)^2 / s^5 as stiff.
		double s = kitScale(kit, c), i0 = kit.breech.cart.impulse(), i1 = c.impulse();
		if (i0 <= 0 || i1 <= 0) return 1;
		double r = i1 / i0;
		// ...but never weaker than the small parts' springs (k x s): on the way back it has to strip the next round from
		// the magazine and push the scaled parts home, and those forces grow as s^2 (measured: a blowback slide scaled 1.3x
		// with the energy rule alone stopped 2 mm short of closing)
		return max(s, r * r / Math.Pow(s, 5));
	}

	public static Design fitKitTo(Design kitIn, Cartridge c, double springK = 1) {
		Design d = kitIn.Clone();
		double s = kitScale(d, c), ks = kitSpringScale(d, c) * springK;
		V2 at = d.breech.on && d.breech.hasFace ? d.breech.face : new V2(0, 0);
		var fitted = listOf(d.bodies.Count, false);
		var all = new List<int>();
		for (int i = 0; i < d.bodies.Count; i++) { all.Add(i); fitted[i] = d.bodies[i].magazine && d.bodies[i].gen.on && !d.bodies[i].gen.byHand; }
		// A fitted magazine is refitted round the new round. Its top goes where the old one's went (scaled), but moved along
		// the bore so the new round's FRONT sits where the old round's front did, and a little back from it: measured on the
		// turn-bolt kit with 7.62x39, a round whose nose sits 0.75 mm further forward than the original's stops feeding,
		// while anywhere from there to 1.5 mm back feeds every time.
		V2 u = new V2(1, 0);
		if (d.breech.on && d.breech.hasMuzzle) { double dx = d.breech.muzzle.x - at.x, dy = d.breech.muzzle.y - at.y, l = hypot(dx, dy); if (l > 1) u = new V2(dx / l, dy / l); }
		double oal0 = d.breech.cart.oal, back = L.kitMagBack() * s;
		var tops = listOf(d.bodies.Count, new V2());
		for (int i = 0; i < d.bodies.Count; i++) {
			double along = (oal0 * s - c.oal) / 2 - back;
			tops[i] = new V2(at.x + (d.bodies[i].gen.top.x - at.x) * s + u.x * along, at.y + (d.bodies[i].gen.top.y - at.y) * L.kitAcrossOr(d, c, s) + u.y * along);
		}
		// along the bore by the round's length; up and across by its thickness when the new round is relatively fatter
		// (measured: the turn-bolt kit fitted to 7.62x39 by length alone was 2% smaller while the case is 18% fatter, and
		// the extracted case jammed in the receiver after 12 mm)
		double hr = L.kitAcrossScale(d, c), sy = s, sz = s;
		if (hr > 0) { sy = hr; sz = hr; }
		scaleParts(d, all, at, s, sy, sz);
		// which springs take the recoil: between the breech's assembly (it and the parts welded to it) and the frame or the
		// barrel. The rest (strikers, sears, triggers, catches) only move their own small parts: they're kept moving them as
		// fast as before (k x s: the part weighs s^3 more, the spring is compressed s times further)
		var weldOf = newMap<string>();
		foreach (var b in d.bodies) weldOf[b.id] = empty(b.weld) ? b.id : b.weld;
		string weldAt(string id) { if (!weldOf.TryGetValue(id, out var t)) { t = ""; weldOf[id] = t; } return t; }   // (operator[]: adds "" for an id not there)
		foreach (var j in d.joints) if (j.type == "weld") {
			string ta = weldAt(j.a), tb = weldAt(j.b);
			foreach (var id in weldOf.Keys.ToList()) if (weldOf[id] == tb) weldOf[id] = ta;
		}
		string group(string id) => weldOf.TryGetValue(id, out var it) ? it : id;
		bool fixedPart(string id) { if (id == "world") return true; int i = d.bodyIndex(id); return i >= 0 && d.bodies[i].@fixed; }
		string bg = group(d.breech.breech), cg = group(d.breech.chamber);
		// only a gun whose breech a spring closes has recoil springs; a bolt or pump worked by hand doesn't (measured: the
		// turn-bolt kit's springs made 2.7x stiffer for 7.62x39's kick left its bolt opening 12 mm instead of 77)
		bool sprung = false;
		{ var S0 = sim.build(kitIn); if (S0 != null) sprung = S0.breechSprung; }
		foreach (var j in d.joints) {
			if (j.type == "spring") {
				string ga = group(j.a), gb = group(j.b);
				bool recoil = sprung && ((ga == bg && (fixedPart(j.b) || gb == cg) && gb != bg) || (gb == bg && (fixedPart(j.a) || ga == cg) && ga != bg)
				           || (cg != bg && ((ga == cg && fixedPart(j.b)) || (gb == cg && fixedPart(j.a)))));   // (a recoiling barrel's own spring)
				j.coilDia *= s; j.wire *= s;
				if (recoil) { j.rest *= s; j.preload *= s; j.k *= ks; }
				else {   // a small part's spring: squeezed the same millimetres as before (so it pushes s times harder, not s^2):
				         // measured, a trigger bar's spring scaled the full s^2 pressed the bar so hard it caught on the sear
					double len0 = hypot(j.pb.x - j.pa.x, j.pb.y - j.pa.y) / s;   // (the anchors are already scaled)
					double m = Math.Pow(s, L.kitSmallSpringPow());   // how much harder it pushes at rest
					if (j.kind != "leaf" && j.rest > 0) j.rest = len0 * s + (j.rest - len0) * m / s;
					else if (j.kind == "leaf") j.preload *= m / s;
					j.k *= s;
				}
			}
			if (j.type == "latch") { j.catchAt *= s; j.releaseAt *= s; }
			if (j.type == "magwell") j.releaseAt *= s;
			if (j.type == "cam") for (int i = 0; i < j.table.Count; i++) { var t = j.table[i]; t.x *= s; j.table[i] = t; }
			j.pinDia *= s; j.pinLen *= s; j.rodDia *= s; j.rodLen *= s;
		}
		foreach (var b in d.bodies) if (b.ctrl != "none") b.ctrlForce *= s * s;   // (a finger on parts whose springs are s^2 as strong)
		var br = d.breech;
		br.feed *= s; br.cockAt *= s; br.holdAt *= s;
		for (int i = 0; i < br.gas.Count; i++) { var g = br.gas[i]; g.at *= s; g.stroke *= s; g.pistonDia *= s; g.portDia *= s; br.gas[i] = g; }
		if (br.cylinder.on && br.cylinder.stroke > 0) {
			int bi = d.bodyIndex(br.cylinder.indexBy);
			bool pinned = false;
			foreach (var j in d.joints) if (j.type == "pin" && j.a == br.cylinder.indexBy) pinned = true;
			if (bi >= 0 && !pinned) br.cylinder.stroke *= s;   // (a stroke in mm; degrees stay degrees)
		}
		br.cart = c.Clone();
		applyCartridge(br);
		for (int i = 0; i < d.bodies.Count; i++)
			if (fitted[i]) {   // a fitted magazine: refitted to the new round, its top where the old one's went
				var b = d.bodies[i];
				b.gen.byHand = false; b.gen.top = tops[i]; b.gen.pts0.Clear(); b.roundPath.Clear();
				generateMagazine(d, i);
			}
		foreach (var b in d.bodies) if (b.barrel.on) b.barrel.cart = c.Clone();
		return d;
	}
}

file static class L {
	public static List<KitInfo> kits;   // (actionKits' function-level static)
	// std::getenv: the developer's test switches (GUNSMITH_KITACROSS, GUNSMITH_KITSMALL, GUNSMITH_KITBACK) aren't read in
	// the core here (no environment in s&box): always unset, so the measured defaults apply
	public static string getenv(string name) => null;
	// (kits.cpp's file-level helpers, not in kits.hpp)
	public static double kitAcrossScale(Design kit, Cartridge c) {   // 0: the same as along
		int mode = 2; { string e = getenv("GUNSMITH_KITACROSS"); if (e != null) mode = atoi(e); }   // (measured best: 2, the bigger of the two)
		double s = G.kitScale(kit, c), h0 = kit.breech.cart.headDia(), h1 = c.headDia();
		if (mode == 0 || h0 <= 0 || h1 <= 0) return 0;
		double hr = h1 / h0;
		return mode == 1 ? hr : max(s, hr);
	}
	public static double kitAcrossOr(Design kit, Cartridge c, double s) { double a = kitAcrossScale(kit, c); return a > 0 ? a : s; }
	public static double kitSmallSpringPow() { string e = getenv("GUNSMITH_KITSMALL"); if (e != null) return atof(e); return 0.5; }   // (measured: 1 jams strikers and trigger bars scaled up)
	public static double kitMagBack() { string e = getenv("GUNSMITH_KITBACK"); if (e != null) return atof(e); return 0.75; }   // mm, at the kit's own size
}
