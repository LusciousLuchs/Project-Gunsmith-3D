// Gunsmith3D - heat (see heat.hpp, Heat.Types.cs).
namespace PolyGun;

public static partial class heat {

	public static MatHeat matHeat(string m) {
		foreach (var r in L.ROWS) if (m == r.id) return r.h;
		return L.ROWS[0].h;
	}
	public static double partMassKg(BodyDef b) {
		if (b.mass > 0) return b.mass / 1000;
		double v = Math.Abs(sim.polyArea(b.pts)) * b.thick;
		return max(v * 0.1, v - boreVolume(b)) * densityOf(b);   // (a weighed barrel: less its bore)
	}

	public static Rail rail(Design d, double heatPct = 0) {
		Rail r = new Rail();
		EnergyDef e = d.energy;
		r.lengthMm = hypot(d.breech.muzzle.x - d.breech.face.x, d.breech.muzzle.y - d.breech.face.y);
		int sc = 0;
		foreach (var b in d.bodies) if (b.magnet) { r.coils++; if (b.material == "superconductor") sc++; }
		r.superFrac = r.coils != 0 ? (double)sc / r.coils : 0;
		double @base = min(0.5, 0.05 + 0.045 * r.coils) * Math.Sqrt(clamp(r.lengthMm / 700.0, 0.05, 1.0));
		double cold = heatPct < 50 ? 1 : max(0.0, 1 - (heatPct - 50) / 30);   // superconductors stop past half heat
		r.eff = min(0.85, @base * (1 + 0.6 * r.superFrac * cold));
		r.joules = r.eff * e.shotKJ * 1000;
		r.velocity = Math.Sqrt(2 * r.joules / max(1e-4, e.slugGrams / 1000));
		r.shots = max(0, min(e.shots, (int)Math.Floor(e.batteryKJ / max(0.01, e.shotKJ) + 1e-9)));
		return r;
	}

	public static Energy energy(Design d) {
		Energy o = new Energy();
		EnergyDef e = d.energy;
		double cap = 0, area = 0;
		foreach (var b in d.bodies) {
			if (!empty(e.battery) && b.id == e.battery && e.power == "battery") continue;   // (it leaves with its heat)
			if (b.magazine) continue;
			cap += partMassKg(b) * matHeat(b.material).cp;
			area += L.shed(b);
		}
		o.capacity = max(5.0, cap * L.LIMIT_K / 100);   // J per %
		double waste;
		if (e.kind == "rail") {
			Rail r = rail(d);
			o.eff = r.eff;
			waste = e.shotKJ * 1000 * (1 - r.eff) * L.RAIL_HEAT;
		} else {
			o.eff = L.kindEff(e.kind);
			waste = e.damage * (e.kind == "scatter" ? e.pellets : 1) * L.SHOT_HEAT * (1 / o.eff - 1);
		}
		o.perShot = waste / o.capacity;
		o.cool = L.SHED_E * area / max(1.0, cap * L.LIMIT_K);   // share of heat a second (Newton: in proportion to it)
		double emitter = 1;
		int ci = d.bodyIndex(d.breech.chamber);
		if (ci >= 0) emitter = matHeat(d.bodies[ci].material).melt;
		if (e.kind == "rail") foreach (var b in d.bodies) if (b.magnet) emitter = min(emitter, matHeat(b.material).melt);
		double @base = e.kind == "plasma" ? 130 : 160;
		o.meltAt = 100 + (@base - 100) * emitter;
		// from cold, flat out: how many shots (a beam: tenths of a second) before the cut-out
		double h = 0, dt = e.kind == "beam" ? 0.1 : 1 / max(0.2, e.rate);
		int n = 0;
		while (n < 2000 && o.perShot > 0) { h += o.perShot * (e.kind == "beam" ? dt : 1); n++; if (h >= 100) break; h -= h * o.cool * dt; }
		o.shotsToCutout = h >= 100 ? n : 0;
		o.coolSeconds = o.cool > 0 ? Math.Log(100.0 / 40.0) / o.cool : 1e9;
		return o;
	}

	public static Shot shoot(ref State s, Energy e, EnergyDef def, double frac = 1) {
		if (s.melted || s.venting) return Shot.Blocked;
		if (s.heat >= 100 && def.cutout) { s.venting = true; return Shot.Blocked; }
		double over = s.heat - 100;
		s.rng ^= s.rng << 13; s.rng ^= s.rng >> 17; s.rng ^= s.rng << 5;
		double roll = (s.rng & 0xFFFFFF) / (double)0x1000000;
		bool fizz = over > 0 && roll < min(0.9, over / 40) * (frac < 1 ? frac * 4 : 1);
		s.heat += e.perShot * frac * (fizz ? 1 / max(0.05, 1 - e.eff) : 1);   // (a fizzle: the shot's own energy stays in the gun too)
		if (s.heat >= e.meltAt) s.melted = true;
		return fizz ? Shot.Fizzles : Shot.Fires;
	}
	public static void cool(ref State s, Energy e, double dt) {
		s.heat = max(0.0, s.heat - s.heat * e.cool * dt - (s.heat > 0 ? 0.05 * dt : 0));
		if (s.venting && s.heat <= 40) s.venting = false;
	}

	public static Barrel barrel(Design d) {
		Barrel o = new Barrel();
		int ci = d.bodyIndex(d.breech.chamber);
		if (ci < 0) return o;
		// the barrel: the chamber part and any Barrel-tool barrels, and everything welded to them (0.9.26, the owner's:
		// "welded parts to the barrel should heat up and add heat sink capacity")
		var @in = listOf(d.bodies.Count, false);   // (std::vector<char> flags in C++)
		void take(int i) { foreach (int k in weldedWith(d, i)) if (k >= 0 && k < @in.Count) @in[k] = true; }
		take(ci);
		for (int i = 0; i < d.bodies.Count; i++) if (d.bodies[i].barrel.on) take(i);
		double cap = 0, area = 0;
		for (int i = 0; i < d.bodies.Count; i++) {
			if (!@in[i]) continue;
			BodyDef b = d.bodies[i];
			double m = partMassKg(b);
			o.massKg += m; cap += m * matHeat(b.material).cp; area += L.shed(b);
		}
		// (heat also leaks into the rest of the gun: a little steel's worth on top. It used to be a floor of a quarter
		// kilo, which hid anything welded on until the piece passed it)
		cap += 0.12 * 460.0;
		o.perShot = 0.8 * d.breech.cart.energy() / cap;   // (a share of the powder's heat, about the bullet's energy)
		o.cool = L.SHED_G * area / cap;
		o.cool = clamp(o.cool, 0.002, 0.2);
		return o;
	}
}

file static class L {
	// how hot a part gets (J/(kg K)), how well it carries heat to its surface (W/(m K)), and how much hotter than steel
	// it can run before it melts
	public static readonly (string id, heat.MatHeat h)[] ROWS = {
		("steel", new heat.MatHeat(460, 50, 1.0)),          ("iron", new heat.MatHeat(450, 55, 0.95)),         ("brass", new heat.MatHeat(380, 110, 0.7)),
		("aluminum", new heat.MatHeat(900, 205, 0.5)),      ("alloy", new heat.MatHeat(880, 150, 0.55)),       ("wood", new heat.MatHeat(1700, 0.15, 0.2)),
		("polymer", new heat.MatHeat(1500, 0.3, 0.25)),     ("rubber", new heat.MatHeat(2000, 0.15, 0.15)),    ("glass", new heat.MatHeat(840, 1, 0.6)),
		("clear", new heat.MatHeat(1200, 0.2, 0.2)),        ("titanium", new heat.MatHeat(560, 7, 1.4)),       ("ceramic", new heat.MatHeat(750, 120, 3.0)),
		("graphene", new heat.MatHeat(710, 1500, 1.2)),     ("tungsten", new heat.MatHeat(134, 170, 3.5)),     ("phasechange", new heat.MatHeat(6000, 40, 0.5)),
		("superconductor", new heat.MatHeat(380, 400, 0.6)), ("carbon", new heat.MatHeat(800, 10, 0.4)),   ("copper", new heat.MatHeat(385, 400, 0.75)),
		("bronze", new heat.MatHeat(380, 60, 0.68)),        ("gunmetal", new heat.MatHeat(380, 75, 0.68)),
	};
	public static double surfaceM2(BodyDef b) {   // both faces and the sides
		double a = Math.Abs(sim.polyArea(b.pts)), per = 0;
		for (int i = 0; i < b.pts.Count; i++) { V2 p = b.pts[i]; V2 q = b.pts[(i + 1) % b.pts.Count]; per += hypot(q.x - p.x, q.y - p.y); }
		return (2 * a + per * b.thick) * 1e-6;
	}
	public static double shed(BodyDef b) {   // how much of its surface counts (m^2): heat has to get there through the material
		double k = heat.matHeat(b.material).cond;
		return surfaceM2(b) * (k / (k + 20)) * (b.heatSink ? 3.0 : 1.0);
	}
	// the kind's share of energy that becomes the shot (the rest is heat)
	public static double kindEff(string k) { return k == "plasma" ? 0.25 : k == "beam" ? 0.25 : k == "scatter" ? 0.4 : 0.4; }
	// tuning (measured on the starting energy weapon: a bolt gun warms about 3% a shot and sheds about 12% of its heat a
	// second; plasma reaches the cut-out within its 12 shots)
	public const double SHOT_HEAT = 80;    // J of heat per point of damage, per unit of (1/eff - 1)
	public const double RAIL_HEAT = 8.0;   // a railgun's waste joules count this much
	public const double SHED_E = 480000;   // W per m^2 per % of heat (energy weapons: coolant loops in the sci-fi)
	public const double SHED_G = 150;      // W per m^2 per kelvin (a barrel in air)
	public const double LIMIT_K = 100;     // an energy weapon's 100%: kelvin over the room
}
