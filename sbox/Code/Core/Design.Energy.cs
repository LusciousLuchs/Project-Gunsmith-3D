// design.cpp: energy weapons (kinds, the starting energy weapon and railgun, a gun made into one)
namespace PolyGun;

public static partial class G {
	static readonly List<string> energyKinds_ = new List<string> { "plasma", "bolt", "beam", "scatter", "rail" };
	public static List<string> energyKinds() => energyKinds_;
	public static string energyKindName(string k) {
		return k == "plasma" ? "Plasma" : k == "beam" ? "Laser beam" : k == "scatter" ? "Scatter" : k == "rail" ? "Railgun" : "Laser bolts";
	}
	public static string energyKindBlurb(string k) {
		return k == "plasma" ? "Slow, glowing balls of plasma that hit hard."
			 : k == "beam" ? "A steady beam for as long as you hold the trigger: it burns whatever it's on."
			 : k == "scatter" ? "A spread of short bolts at once, like a shotgun."
			 : k == "rail" ? "Magnets throw a metal slug far faster than any bullet. Hungry for power and very hot: more magnet coils and longer rails make it faster."
			 : "Fast streaks of light, one per shot.";
	}
	public static void energyKindDefaults(ref EnergyDef e, string k) {
		e.kind = k;
		if (k == "plasma") { e.speed = 45; e.rate = 2.5; e.damage = 60; e.spread = 0.6; e.color = 0x60FF70FF; e.shots = 12; e.autoFire = false; }
		else if (k == "beam") { e.speed = 1000; e.rate = 10; e.damage = 90; e.spread = 0; e.color = 0xFF3030FF; e.shots = 60; e.autoFire = true; }
		else if (k == "rail") { e.speed = 1500; e.rate = 1; e.damage = 0; e.spread = 0.05; e.color = 0x9FD8FFFF; e.shots = 12; e.autoFire = false; e.slugGrams = 10; e.shotKJ = 40; e.batteryKJ = 600; }
		else if (k == "scatter") { e.speed = 140; e.rate = 1.5; e.damage = 12; e.spread = 4; e.pellets = 8; e.color = 0xFFA030FF; e.shots = 8; e.autoFire = false; }
		else { e.speed = 160; e.rate = 7; e.damage = 22; e.spread = 0.4; e.color = 0x30C0FFFF; e.shots = 30; e.autoFire = true; }
	}

	public static Design newEnergyWeapon() {
		Design d = new Design();
		d.name = "New energy weapon";
		d.fcgRequired = false;
		int part(string id, string name, List<V2> pts, double thick, string color, string weld) {
			BodyDef b = new BodyDef(); b.id = id; b.name = name; b.pts = pts; b.thick = thick; b.z = 0; b.@fixed = true; b.color = color; b.weld = weld;
			b.material = "polymer";
			d.bodies.Add(b);
			return d.bodies.Count - 1;
		}
		part("receiver", "Receiver", new List<V2> { new V2(0, 30), new V2(250, 30), new V2(262, 42), new V2(262, 68), new V2(0, 68) }, 34, "#3a4250", "body");
		int em = part("emitter", "Emitter", new List<V2> { new V2(262, 42), new V2(350, 44), new V2(350, 56), new V2(262, 58) }, 22, "#9aa4b4", "body");
		d.bodies[em].material = "alloy";
		int co = part("coil", "Coil", new List<V2> { new V2(280, 40), new V2(300, 40), new V2(300, 60), new V2(280, 60) }, 28, "#30c0ff", "body");
		d.bodies[co].material = "alloy";
		int fins = part("fins", "Cooling fins", new List<V2> { new V2(200, 22), new V2(258, 22), new V2(258, 30), new V2(200, 30) }, 30, "#8c949e", "body");   // (heat: the fight)
		d.bodies[fins].material = "aluminum"; d.bodies[fins].heatSink = true;
		part("grip", "Grip", new List<V2> { new V2(40, 68), new V2(72, 68), new V2(60, 140), new V2(26, 140) }, 30, "#22262e", "body");
		int bat = part("battery", "Battery", new List<V2> { new V2(100, 68), new V2(150, 68), new V2(150, 118), new V2(100, 118) }, 26, "#d0a030", "");
		d.bodies[bat].@fixed = false;   // (it slides out of its socket on a swap: looks only)
		int ctr = part("counter", "Ammo counter", new List<V2> { new V2(150, 20), new V2(205, 20), new V2(205, 30), new V2(150, 30) }, 20, "#101418", "body");
		d.bodies[ctr].counter = true;
		d.breech.on = true;   // (only its face and muzzle points: where the shots leave from and which way)
		d.breech.hasFace = true; d.breech.hasMuzzle = true;
		d.breech.face = new V2(60, 50); d.breech.muzzle = new V2(350, 50);
		d.breech.breech = "receiver"; d.breech.chamber = "emitter";   // (the emitter takes the heat: its material sets the melting point)
		d.energy.on = true;
		energyKindDefaults(ref d.energy, "bolt");
		d.energy.battery = "battery";
		return d;
	}

	public static Design newRailgun() {
		Design d = new Design();
		d.name = "New railgun";
		d.fcgRequired = false;
		int part(string id, string name, List<V2> pts, double thick, string color, string mat, double z = 0) {
			BodyDef b = new BodyDef(); b.id = id; b.name = name; b.pts = pts; b.thick = thick; b.z = z; b.@fixed = true; b.color = color; b.weld = "body";
			b.material = mat;
			d.bodies.Add(b);
			return d.bodies.Count - 1;
		}
		part("receiver", "Receiver", new List<V2> { new V2(0, 30), new V2(300, 30), new V2(300, 78), new V2(0, 78) }, 44, "#2c3138", "carbon");
		part("stock", "Stock", new List<V2> { new V2(-260, 40), new V2(0, 36), new V2(0, 76), new V2(-240, 110), new V2(-260, 110) }, 36, "#1d2026", "carbon");
		part("grip", "Grip", new List<V2> { new V2(90, 78), new V2(124, 78), new V2(112, 150), new V2(78, 150) }, 30, "#1d2026", "polymer");
		int rt = part("railtop", "Top rail", new List<V2> { new V2(300, 42), new V2(900, 42), new V2(900, 50), new V2(300, 50) }, 26, "#b0703a", "tungsten");
		int rb = part("railbottom", "Bottom rail", new List<V2> { new V2(300, 58), new V2(900, 58), new V2(900, 66), new V2(300, 66) }, 26, "#b0703a", "tungsten");
		for (int i = 0; i < 6; i++) {   // the magnet coils along the rails
			double x = 330 + i * 95;
			string id = "magnet" + (i + 1).ToString(), nm = "Magnet coil " + (i + 1).ToString();
			BodyDef b = new BodyDef(); b.id = id; b.name = nm; b.pts = new List<V2> { new V2(x, 32), new V2(x + 50, 32), new V2(x + 50, 76), new V2(x, 76) }; b.thick = 48; b.@fixed = true;
			b.color = "#2fb6d8"; b.weld = "body"; b.material = "superconductor"; b.magnet = true;
			d.bodies.Add(b);
		}
		int fins = part("fins", "Cooling fins", new List<V2> { new V2(300, 20), new V2(620, 20), new V2(620, 30), new V2(300, 30) }, 36, "#8c949e", "aluminum");
		d.bodies[fins].heatSink = true;
		int bat = part("battery", "Capacitor bank", new List<V2> { new V2(150, 78), new V2(280, 78), new V2(280, 130), new V2(150, 130) }, 40, "#d0a030", "alloy");
		d.bodies[bat].@fixed = false; d.bodies[bat].weld = "";
		int ctr = part("counter", "Ammo counter", new List<V2> { new V2(180, 18), new V2(260, 18), new V2(260, 30), new V2(180, 30) }, 24, "#101418", "polymer");
		d.bodies[ctr].counter = true;
		d.breech.on = true; d.breech.hasFace = true; d.breech.hasMuzzle = true;
		d.breech.face = new V2(300, 54); d.breech.muzzle = new V2(900, 54);
		d.breech.breech = "receiver"; d.breech.chamber = "railtop";
		d.energy.on = true;
		energyKindDefaults(ref d.energy, "rail");
		d.energy.battery = "battery";
		return d;
	}

	public static Design energyFromGun(Design g) {
		Design d = g.Clone();
		syncBarrels(d);   // (a gun drawn with barrels: its bore from them)
		var br = d.breech;
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var b in d.bodies) foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
		if (!br.hasFace || !br.hasMuzzle) {   // no bore placed: along the top third of the gun, front to back
			double y = y0 + (y1 - y0) * 0.3;
			br.face = new V2(x0 + (x1 - x0) * 0.3, y); br.muzzle = new V2(x1, y);
		}
		br.on = true; br.hasFace = true; br.hasMuzzle = true;
		if (d.bodyIndex(br.chamber) < 0 && d.bodies.Count != 0) br.chamber = d.bodies[0].id;
		if (d.bodyIndex(br.breech) < 0) br.breech = br.chamber;
		br.more.Clear(); br.cylinder.on = false;
		d.fcgRequired = false;
		d.energy = new EnergyDef();
		d.energy.on = true;
		energyKindDefaults(ref d.energy, "bolt");
		d.energy.power = "internal";
		foreach (var b in d.bodies) {
			b.barrel.on = false;   // (no bore or rifling cut: it's an emitter now)
			if (b.magazine) {      // the first magazine becomes the battery, the rest just looks
				if (empty(d.energy.battery)) { d.energy.battery = b.id; d.energy.power = "battery"; d.energy.shots = max(10, b.magCap); }
				b.magazine = false; b.gen.on = false; b.roundPath.Clear(); b.feedPawl = "";
				b.@fixed = false;
			}
		}
		string n = empty(d.name) ? "Gun" : d.name;
		d.name = n + " (energy)";
		return d;
	}
}
