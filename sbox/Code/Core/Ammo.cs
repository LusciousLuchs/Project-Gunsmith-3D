// Ammunition (0.10.31): powders, case materials, bad loads and guns that give way. See ammo.hpp (Ammo.Types.cs).
using static PolyGun.sim;

namespace PolyGun;

public static partial class ammo {

	public static List<Powder> powders() {
		// id, name, blurb, strength, durK, falloff, burnR, fouling, heatK, flashK, smoke, wear
		return L.P ??= new List<Powder> {
			new Powder("", "Standard", "Modern smokeless powder, as every round has had until now. Its velocity is what you typed, whatever the barrel.",
				1.00, 1.00, 2.0, 0.0, 0.00, 1.00, 1.0, 0.00, 0.0),
			new Powder("black", "Black powder", "The old powder: much weaker for its weight, clouds of white smoke and sparks, and a sticky fouling that builds up shot by shot until the action drags. Clean it.",
				0.55, 1.50, 2.6, 0.50, 1.00, 0.80, 1.6, 1.00, 0.2),
			new Powder("fast", "Fast smokeless (pistol)", "Burns almost at once: all its push is spent near the chamber, so a short barrel loses little and a long one gains little. A port far down the bore sees less gas.",
				1.00, 0.75, 3.0, 0.35, 0.06, 0.90, 0.8, 0.05, 1.0),
			new Powder("medium", "Medium smokeless", "In between: a usual rifle or carbine powder.",
				1.00, 1.00, 2.0, 0.70, 0.05, 1.00, 1.0, 0.05, 1.0),
			new Powder("slow", "Slow smokeless (magnum)", "Keeps pushing the whole way down a long barrel for the most speed; in a short one it's still burning as it leaves, with a big flash and less speed. A far gas port sees more gas.",
				1.00, 1.30, 1.3, 1.40, 0.05, 1.10, 1.4, 0.05, 1.2),
			new Powder("cordite", "Cordite", "Sticks of old double-base propellant: burns hot, heats the barrel faster and wears the bore out.",
				1.05, 1.15, 1.6, 1.00, 0.08, 1.40, 1.2, 0.08, 3.0),
		};
	}
	public static int powderIndex(string id) {
		var P = powders();
		for (int i = 0; i < P.Count; i++) if (id == P[i].id) return i;
		return 0;
	}
	public static Powder powderOf(string id) { return powders()[powderIndex(id)]; }

	public static List<CaseMat> caseMats() {
		return L.C ??= new List<CaseMat> {
			new CaseMat("", "Brass", "Springs back after the shot and lets go of the chamber: the easiest to extract.", 1.0, 1.0, 0xD9A441FFu),
			new CaseMat("steel", "Steel", "Cheap and strong, but it doesn't spring back like brass: it grips the chamber, and an action that pulls it early tears the rim off.", 1.6, 1.3, 0x5E6064FFu),
			new CaseMat("copper", "Copper", "Soft: it swells into the chamber and sticks, and its walls hold less.", 1.9, 0.7, 0xB8673EFFu),
			new CaseMat("aluminum", "Aluminium", "Light and weak: fine for gentle pistol rounds, splits under rifle pressure.", 1.3, 0.6, 0xC9CDD2FFu),
		};
	}
	public static int caseMatIndex(string id) {
		var C = caseMats();
		if (id == "brass") return 0;
		for (int i = 0; i < C.Count; i++) if (id == C[i].id) return i;
		return 0;
	}
	public static CaseMat caseMatOf(string id) { return caseMats()[caseMatIndex(id)]; }

	public static bool hasCase(Cartridge c) { return !c.burnsAway(); }
	public static bool @checked(Cartridge c) { return !(c.rocket() || c.kind == "recoilless" || c.kind == "muzzle"); }
	public static double caseVolume(Cartridge c) { return L.PI / 4 * c.baseDia * c.baseDia * max(1.0, c.caseLen); }
	public static double usualPressureMPa(Cartridge c) { return min(420.0, L.kindK(c) * 712 * c.energy() / max(1.0, caseVolume(c))); }
	public static double pressureMPa(Cartridge c) { return usualPressureMPa(c) * Math.Pow(clamp(c.load, 0.3, 2.0), 1.5); }
	public static double usualBarrelMM(Cartridge c) {
		double a = L.PI / 4 * L.boreDia(c) * L.boreDia(c);
		return a > 0 ? L.R0 * caseVolume(c) / a + c.caseLen : 0;
	}
	public static double barrelFactor(Cartridge c, double barrelMM) {
		Powder p = powderOf(c.powder);
		if (empty(p.id) || barrelMM <= 0) return 1;   // standard powder: as typed in any barrel (older rounds)
		return clamp(Math.Sqrt(L.work(p, L.ratioOf(c, barrelMM)) / L.work(p, L.R0)), 0.2, 1.8);
	}
	public static double unburnt(Cartridge c, double barrelMM) {
		Powder p = powderOf(c.powder);
		if (p.burnR <= 0 || barrelMM <= 0) return 0;
		return Math.Exp(-L.ratioOf(c, barrelMM) / p.burnR);
	}
	public static double velocityIn(Cartridge c, double barrelMM) {
		return c.velocity * Math.Sqrt(clamp(c.load, 0.3, 2.0)) * barrelFactor(c, barrelMM);
	}
	public static double flashK(Cartridge c, double barrelMM) { return powderOf(c.powder).flashK * (1 + 2 * unburnt(c, barrelMM)); }
	public static double caseHoldsMPa(Cartridge c) { return 700 * caseMatOf(c.caseMat).strength * clamp(c.wall, 0.5, 2.0); }
	public static double primerHoldsMPa(Cartridge c) {   // (a primer is made for its round: a factory load never blows through it)
		return max(c.kind == "rimfire" ? 260.0 : c.kind == "shotshell" ? 200.0 : 470.0, 1.1 * usualPressureMPa(c));
	}
	public static double splitChance(Cartridge c) {
		if (!@checked(c) || !hasCase(c)) return 0;
		return clamp((pressureMPa(c) / caseHoldsMPa(c) - 0.6) / 0.5, 0.0, 0.9);
	}
	public static double squibChance(Cartridge c) { return @checked(c) ? clamp((0.62 - c.load) / 0.25, 0.0, 0.95) : 0; }
	public static double pierceChance(Cartridge c) {
		if (!@checked(c) || c.kind == "caseless") return 0;
		double h = primerHoldsMPa(c);
		return clamp((pressureMPa(c) - h) / (0.4 * h), 0.0, 0.9);
	}
	public static double burstsAtMPa(string m) { return materialStrengthMPa(m) * 0.9; }
	public static double crackSpeed(string m) { return 30 * Math.Sqrt(max(1.0, materialStrengthMPa(m)) / 900); }
	public static double ruptureIndex(Cartridge c, double gapMM) {
		double web = 0.35 * c.headDia() * caseMatOf(c.caseMat).strength * clamp(c.wall, 0.5, 2.0);
		return pressureMPa(c) / 250 * max(0.0, gapMM) / max(0.5, web);
	}

	public static List<string> warnings(Cartridge c) {
		var w = new List<string>();
		if (!@checked(c)) return w;
		{ double q = squibChance(c); if (q > 0) w.Add(L.buf(sprintf("So little powder the bullet may stop in the bore (%.0f%% of shots). The next shot would burst the barrel.", q * 100), 200)); }
		{ double q = pierceChance(c); if (q > 0) w.Add(L.buf(sprintf("Hot enough to blow through primers (%.0f%% of shots): each marks the firing pin.", q * 100), 200)); }
		{ double q = splitChance(c); if (q > 0) w.Add(L.buf(sprintf("The case walls may split (%.0f%% of shots) and stick in the chamber.", q * 100), 200)); }
		double P = pressureMPa(c);
		if (P > burstsAtMPa("steel")) w.Add(L.buf(sprintf("%.0f MPa is more than a steel chamber holds: it will burst the gun.", P), 200));
		else if (P > burstsAtMPa("alloy")) w.Add(L.buf(sprintf("Only a steel or titanium chamber holds %.0f MPa.", P), 200));
		return w;
	}

	// ---------------------------------------------------------------- in the simulation
	public static void wreck(Sim S, int malf, string why) {
		if (!empty(S.wrecked)) return;
		S.wrecked = why; S.wreckMalf = malf;
		S.malf = (Malf)malf;
		L.count(S, (Malf)malf);
		S.events.Add(new Event(Ev.Broke, S.t));
	}

	public static void onShot(Sim S) {
		Cartridge c = S.design.breech.cart;
		S.breechPeak = 0; S.crackArmed = false; S.squibShot = false; S.ruptureI = 0;
		if (S.boreBlocked) {   // a bullet already stuck in the bore: this one has nowhere to go
			S.boreBlocked = false;
			wreck(S, (int)Malf.Burst, "A round was fired into the bullet stuck in the bore (a squib): the barrel burst.");
			return;
		}
		if (!@checked(c)) return;
		Powder p = powderOf(c.powder);
		double load = clamp(c.load, 0.3, 2.0);
		double Lb = L.barrelOf(S);   // (L in C++: the name is the file's helper class here)
		double vk = velocityIn(c, Lb) / max(1.0, c.velocity);
		if (vk != 1) S.shotPower *= vk;
		S.barrelC += S.barrelPer * (p.heatK * load - 1);
		S.fouling += p.fouling * load;
		S.boreWear += p.wear * load * load;
		if (L.roll(S) < squibChance(c)) {   // too little powder: it pops, and the bullet stops somewhere down the bore
			S.squibShot = true; S.boreBlocked = true;
			S.shotPower *= 0.12;
			S.malf = Malf.Squib; L.count(S, Malf.Squib);
			return;
		}
		double P = pressureMPa(c);
		if (S.CH != null && S.CH.d != null) {
			string m = S.CH.d.material;
			double holds = burstsAtMPa(m);
			if (P > holds) {
				string b = sprintf("The chamber burst: about %.0f MPa is more than %s holds (about %.0f).", P, L.matName(m), holds);
				wreck(S, (int)Malf.Burst, L.buf(b, 240));
				return;
			}
		}
		if (hasCase(c) && L.roll(S) < pierceChance(c)) { S.pinDamage++; L.count(S, Malf.PiercedPrimer); }
		if (hasCase(c) && L.roll(S) < splitChance(c)) {
			S.caseStuck = max(S.caseStuck, 1); S.stuckWhy = (int)Malf.SplitCase;
			S.shotPower *= 0.95;
			L.count(S, Malf.SplitCase);
		}
	}

	public static bool strikeFails(Sim S) {
		if (S.pinDamage <= 0) return false;
		return L.roll(S) < min(0.4, 0.015 * S.pinDamage);   // (a few pierced primers hardly tell; dozens wear the pin's tip away)
	}

	public static void pressureEnd(Sim S, int chamber, double gapMM) {
		Cartridge c = S.design.breech.cart;
		if (!@checked(c) || !hasCase(c) || !empty(S.wrecked) || S.squibShot) return;
		double I = ruptureIndex(c, gapMM) * S.powerScale * S.shotPower;
		S.ruptureI = I;
		if (I < 0.8) return;
		if (I < 1.2) {
			if (L.roll(S) < (I - 0.8) / 0.4 * 0.7 && S.stuckWhy != (int)Malf.SplitCase) {
				S.caseStuck = max(S.caseStuck, 1); S.stuckWhy = (int)Malf.SplitCase;
				L.count(S, Malf.SplitCase);
			}
			return;
		}
		if (I < 3) {
			S.caseStuck = 2; S.stuckWhy = (int)Malf.CaseRupture;
			L.count(S, Malf.CaseRupture);
			if (L.roll(S) < (I - 1.2) / 1.8) {
				string b = sprintf("The breech opened %.1f mm before the pressure dropped: the case head blew out into the action and cracked it.", gapMM);
				wreck(S, (int)Malf.Cracked, L.buf(b, 240));
			}
			return;
		}
		string b2 = sprintf("The breech was %.1f mm open while the pressure was still high: the case blew apart and so did the gun.", gapMM);
		wreck(S, (int)Malf.Burst, L.buf(b2, 240));
	}

	public static bool slips(Sim S, double pressureLeft) {
		Cartridge c = S.design.breech.cart;
		if (!hasCase(c)) { S.caseStuck = 0; S.stuckWhy = 0; return false; }
		if (S.caseStuck > 0) { S.caseStuck--; return true; }
		CaseMat cm = caseMatOf(c.caseMat);
		double f = min(S.fouling, 80.0);
		if (cm.stick <= 1 && f <= 0) { S.stuckWhy = 0; return false; }   // clean brass: as always
		// a case that grips harder than brass, or a fouled chamber, holds on to it: worst while the pressure still swells
		// it against the walls (an action that opens early). Measured on the examples (20 rounds): steel in the blowback
		// pistol about a third of shots, in a locked pistol a few; black powder fouling starts to tell after ten shots in a
		// blowback, after a few dozen in a locked one
		double pl = clamp(pressureLeft, 0.0, 1.0);
		double p = (cm.stick - 1) * (0.15 + 0.45 * pl) + 0.012 * f * (0.3 + 0.7 * pl) - 0.05;
		if (L.roll(S) < clamp(p, 0.0, 0.9)) { S.stuckWhy = (int)Malf.FailureToEject; return true; }
		S.stuckWhy = 0;
		return false;
	}

	public static void breechSpeed(Sim S, double v) {
		if (!empty(S.wrecked) || S.BR == null || S.BR.d == null) return;
		Body R = S.BR.root != null ? S.BR.root : S.BR;
		string m = R.d != null ? R.d.material : S.BR.d.material;
		double crack = crackSpeed(m);
		if (v > S.breechPeak) S.breechPeak = v;
		if (S.breechPeak > crack) S.crackArmed = true;
		if (S.crackArmed && v < 0.35 * S.breechPeak) {   // it stopped hard against something
			string b = sprintf("The breech hit its stop at %.0f m/s and cracked (%s takes about %.0f).", S.breechPeak, L.matName(m), crack);
			wreck(S, (int)Malf.Cracked, L.buf(b, 240));
		}
	}

	public static void clean(Sim S) { S.fouling = 0; }
	public static bool knockOut(Sim S) {
		if (!(S.spent && (S.stuckWhy != 0 || S.caseStuck > 0))) return false;
		S.spent = false; S.gripped = false; S.caseStuck = 0; S.stuckWhy = 0;
		return true;
	}
	public static void clearBore(Sim S) { S.boreBlocked = false; }

	public static string state(Sim S) {
		string s = "";
		if (S.fouling >= 1) { s += L.buf(sprintf("Fouling %.0f (the action drags %.0f%% more)", S.fouling, 1.2 * min(S.fouling, 80.0)), 160); }
		if (S.pinDamage > 0) { s += L.buf(sprintf("%sFiring pin marked by %d pierced primer%s", empty(s) ? "" : "\n", S.pinDamage, S.pinDamage == 1 ? "" : "s"), 160); }
		if (S.boreWear >= 50) { s += L.buf(sprintf("%sBore worn (%.0f)", empty(s) ? "" : "\n", S.boreWear), 160); }
		if (S.boreBlocked) s += (empty(s) ? "" : "\n") + "A bullet is stuck in the bore";
		return s;
	}
}

file static class L {
	public const double PI = 3.14159265358979;   // (ammo.cpp's own, a few figures short of G.PI)
	public static List<ammo.Powder> P;           // (powders()'s static list)
	public static List<ammo.CaseMat> C;          // (caseMats()'s static list)

	// snprintf into a char[n]: at most n - 1 characters
	public static string buf(string s, int n) => s.Length > n - 1 ? s.Substring(0, n - 1) : s;

	public static double boreDia(Cartridge c) { return c.kind == "shotshell" ? c.baseDia * 0.92 : c.bulletDia; }
	// (measured against published maximum pressures: 9 mm 232 / 235 MPa, 5.56 389 / 380, .50 BMG 366 / 380, .45 134 / 148,
	// 7.62x39 383 / 355, .38 Special 125 / 117)
	// A factory load is within its own limits whatever the estimate says (the estimate runs high for cannon rounds, whose long
	// barrels get more from their pressure: a 37 mm shot came out at 842 MPa against a real 340), so it's held to 420.
	// Rimfire, shotgun and paper rounds are loaded far below what their case volume suggests (thin rims, hulls, black powder;
	// a .22's quoted velocity is from a rifle-length barrel): scaled to their published figures (.22 LR 163 / 165 MPa,
	// 12 gauge slug 83 / 79).
	public static double kindK(Cartridge c) { return c.kind == "rimfire" ? 0.52 : c.kind == "shotshell" ? 0.75 : c.kind == "paper" ? 0.45 : 1.0; }
	public const double R0 = 4.0;   // bore volume / case volume a round's typed velocity is for
	public static double ratioOf(Cartridge c, double barrelMM) {
		double a = PI / 4 * boreDia(c) * boreDia(c);
		return max(0.05, (barrelMM - c.caseLen) * a / max(1.0, ammo.caseVolume(c)));
	}
	public static double work(ammo.Powder p, double R) {   // share of its energy the bullet gets by the time it's R down the bore
		double b = p.burnR > 0 ? 1 - Math.Exp(-R / p.burnR) : 1;
		double g = 1 - Math.Pow(1 + R, -0.25);
		return b * g;
	}

	public static double roll(sim.Sim S) {
		S.ammoRng ^= S.ammoRng << 13; S.ammoRng ^= S.ammoRng >> 17; S.ammoRng ^= S.ammoRng << 5;
		return (S.ammoRng & 0xFFFFFF) / 16777216.0;
	}
	public static double barrelOf(sim.Sim S) {   // the swapped-in chamber's barrel, face to muzzle (mm); 0: none drawn
		BreechDef br = S.design.breech;
		int k = S.cur;
		V2 f = k == 0 ? br.face : br.more[k - 1].face, m = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
		bool has = k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle;
		return has ? hypot(m.x - f.x, m.y - f.y) : 0;
	}
	public static string matName(string m) {
		string n = materialOf(m).name;
		if (!empty(n) && n[0] >= 'A' && n[0] <= 'Z') n = (char)(n[0] - 'A' + 'a') + n.Substring(1);
		return n;
	}
	public static void count(sim.Sim S, sim.Malf m) { S.malfCount[(int)m]++; S.events.Add(new sim.Event(sim.Ev.Malfunction, S.t)); }
}
