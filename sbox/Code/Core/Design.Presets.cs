// design.cpp, the presets: presetList, plainLauncher, loadPreset (and presets.inc's PRESETS table)
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- presets (schematic, not copies of real parts)
	static List<PresetInfo> presetList_;
	public static List<PresetInfo> presetList() {
		if (presetList_ != null) return presetList_;
		var l = new List<PresetInfo>();
		// (0.9.11, the owner's: "delete all the starter guns from the game") no example guns are offered anywhere: only
		// the blank frame a new design starts from. (The examples stay in the code for the tests' measurements and the
		// lessons' demonstrations; nothing lists them.)
		foreach (var p in L.PRESETS) if (p.key == "blank") l.Add(new PresetInfo(p.key, p.label));
		presetList_ = l;
		return presetList_;
	}

	public static Design loadPreset(string key) {
		if (key.StartsWith("launcher:", StringComparison.Ordinal)) return L.plainLauncher(key.Substring(9));
		if (key.StartsWith("lesson:", StringComparison.Ordinal)) return actlessons.buildAll(key.Substring(7));   // (tests and screenshots) a lesson's gun, built
		if (key.StartsWith("energyfrom:", StringComparison.Ordinal)) return energyFromGun(loadPreset(key.Substring(11)));   // (tests and screenshots) a gun made into an energy weapon
		if (key.StartsWith("energy", StringComparison.Ordinal)) {   // (tests and screenshots) the starting energy weapon, "energy:plasma" of a kind
			Design d = newEnergyWeapon();
			if (key.Length > 7) { energyKindDefaults(ref d.energy, key.Substring(7)); d.energy.battery = "battery"; }
			if (key == "energy:rail") d = newRailgun();
			return d;
		}
		if (key == "rotbarrel") {
			// the blowback pistol with its barrel freed: it slides back 5 mm in the frame, a cam in the frame turns it 20
			// degrees after the first 1.5 mm, and its lugs hold it to the slide until it has turned 15 (Steyr-Hahn M1912)
			Design d = loadPreset("blowback");
			int bi = d.bodyIndex("barrel");
			if (bi < 0) return d;
			BodyDef b = d.bodies[bi];
			b.@fixed = false; b.rollOn = true; b.rollMin = 0; b.rollMax = 20; b.mass = 70;
			JointDef t = new JointDef(); t.type = "track"; t.a = "barrel"; t.b = "grip_l"; t.p = new V2(105, 20); t.path = new List<V2> { new V2(100, 20), new V2(105, 20) }; t.lockRot = true; d.joints.Add(t);
			JointDef c = new JointDef(); c.type = "cam"; c.a = "barrel"; c.b = "grip_l"; c.p = new V2(105, 20); c.table = new List<V2> { new V2(0, 0), new V2(-1.5, 0), new V2(-4.5, 20) }; d.joints.Add(c);
			JointDef l = new JointDef(); l.type = "lug"; l.a = "barrel"; l.b = "slide"; l.unlock = 15; l.blockOpen = true; d.joints.Add(l);
			d.name = "Rotating-barrel pistol";
			return d;
		}
		if (key == "straightpull" || key == "tiltpull") {
			// the bolt-action rifle, converted the way the Bolt tab does it
			Design d = loadPreset("boltaction");
			if (key == "straightpull") {
				makeStraightPull(d, d.bodyIndex("bolt"));
				d.name = "Straight-pull rifle (turning head)";
				return d;
			}
			// a tilting bolt locks at its back, so the turn bolt's lugs, their shoulders and its stop go; a rib under the
			// head strips each round off the magazine (the lower lug did), and the cocking piece reaches the sear even with
			// the bolt's back lifted
			foreach (string id in new[] { "lug_r", "lug_l", "shoulder_r", "shoulder_l", "boltstop" }) { int k = d.bodyIndex(id); if (k >= 0) d.bodies.RemoveAt(k); }
			for (int k = d.joints.Count; k-- > 0;) if (d.joints[k].a.StartsWith("lug_", StringComparison.Ordinal)) d.joints.RemoveAt(k);
			int bi = d.bodyIndex("bolt"), ci = d.bodyIndex("clug");
			if (bi < 0) return d;
			BodyDef rib = new BodyDef(); rib.id = "rib"; rib.name = "Feed rib"; rib.layer = d.bodies[bi].layer; rib.thick = 5; rib.mass = 6; rib.color = d.bodies[bi].color;
			rib.pts = new List<V2> { new V2(108, 25.5), new V2(117, 25.5), new V2(117, 28.5), new V2(108, 28.5) }; rib.edLayer = d.bodies[bi].edLayer;
			if (empty(d.bodies[bi].weld)) d.bodies[bi].weld = "w-bolt";
			rib.weld = d.bodies[bi].weld;   // (welded to the bolt)
			d.bodies.Add(rib);
			if (ci >= 0) {
				var pts = d.bodies[ci].pts;
				for (int k = 0; k < pts.Count; k++) { V2 p = pts[k]; if (p.y > 30) { p.y += 2.5; pts[k] = p; } }
			}
			makeTiltingBolt(d, d.bodyIndex("bolt"));
			d.name = "Straight-pull rifle (tilting bolt)";
			return d;
		}
		{
			string src = PRESET_BLANK;
			foreach (var p in L.PRESETS) if (key == p.key) src = p.json;
			Design d = new Design();
			designFromJson(src, ref d);
			for (int i = 0; i < d.bodies.Count; i++)
				if (d.bodies[i].magazine && d.bodies[i].gen.on) generateMagazine(d, i);
			return d;
		}
	}
}

file static class L {
	// presets.inc
	public struct PresetEntry {
		public string key, label, json; public bool menu;
		public PresetEntry(string key, string label, string json, bool menu) { this.key = key; this.label = label; this.json = json; this.menu = menu; }
	}
	public static readonly PresetEntry[] PRESETS = {
		new PresetEntry("blowback", "Blowback pistol (.380, striker fired)", G.NEW_BLOWBACK, true),
		new PresetEntry("tilting", "Tilting-barrel pistol (9 mm, Browning cam lock)", G.NEW_TILTING, true),
		new PresetEntry("boltaction", "Bolt-action rifle (5.56 mm, cock on close)", G.NEW_BOLTACTION, true),
		new PresetEntry("single", "Single-shot rifle (same action, load by hand)", G.NEW_SINGLE, true),
		new PresetEntry("pump", "Pump-action carbine (.45, tube magazine and lifter)", G.NEW_PUMP, true),
		new PresetEntry("pumpshotgun", "Pump-action shotgun (12 gauge buckshot, same action)", G.NEW_PUMPSHOTGUN, true),
		new PresetEntry("derringer", "Over-under derringer (.41 rimfire, two barrels, tips up)", G.NEW_DERRINGER, true),
		new PresetEntry("belted", "Belt-fed blowback (the pistol, fed from a belt by its slide)", G.NEW_BELTED, true),
		new PresetEntry("revolver", "Double-action revolver (.38 Special, six-shot cylinder)", G.NEW_REVOLVER, true),
		new PresetEntry("gaspistol", "Gas-operated pistol (locked slide, gas piston rod)", G.NEW_GASPISTOL, true),
		new PresetEntry("longrecoil", "Long recoil, Chauchat style (simplified cam and catch)", G.PRESET_LONG, true),
		new PresetEntry("blank", "Blank frame", G.PRESET_BLANK, true),
		new PresetEntry("legacy-tilting", "legacy-tilting", G.PRESET_TILTING, false),
		new PresetEntry("legacy-blowback", "legacy-blowback", G.PRESET_BLOWBACK, false),
		new PresetEntry("legacy-turnbolt", "legacy-turnbolt", G.PRESET_TURN, false),
		new PresetEntry("legacy-single", "legacy-single", G.PRESET_SINGLE, false),
	};

	// (tests and screenshots) a plain tube for a heavy round: a smooth barrel, a grip under it, the built-in trigger and
	// hammer, its back open as wide as the round (so it loads from behind and vents there)
	public static Design plainLauncher(string round) {
		Design d = new Design();
		Cartridge c = G.cartridgePresets()[0].Clone();
		foreach (var k in G.cartridgePresets()) if (k.name == round) c = k.Clone();
		d.name = "Test launcher (" + c.name + ")";
		double len = G.max(600.0, c.oal * 2.2);
		BodyDef t = G.makeBarrelPart(new V2(0, 0), new V2(len, 0), c, 1);
		t.id = "tube"; t.name = "Tube"; t.@fixed = true;
		d.bodies.Add(t);
		double r = c.headDia() / 2 + 4;
		BodyDef g = new BodyDef(); g.id = "grip"; g.name = "Grip"; g.@fixed = true; g.thick = 30; g.material = "polymer";
		double gx = len * 0.35;
		g.pts = new List<V2> { new V2(gx - 20, -r + 2), new V2(gx + 25, -r + 2), new V2(gx + 10, -r - 110), new V2(gx - 30, -r - 110) };
		G.fixShape(g); d.bodies.Add(g);
		G.syncBarrels(d);
		d.breech.breech = "tube"; d.breech.chamber = "tube";
		d.breech.ignition = "button"; d.breech.hammer = "hammer"; d.breech.fireMode = "semi";
		d.breech.venturi = c.headDia() + 0.5;
		G.applyCartridge(d.breech);
		return d;
	}
}
