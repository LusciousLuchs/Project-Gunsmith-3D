// Muzzle loaders and percussion caps (0.10.2): see muzzle.hpp (Muzzle.Types.cs).
using static PolyGun.sim;

namespace PolyGun;

public static partial class muzzle {

	// Caps: the standard sizes (across the inside of the cap, mm), how long one takes to put on with cold fingers, and how
	// often one pops without lighting the charge. The big winged musket cap is quick to handle; a #10 is fiddly.
	public static List<CapSize> capSizes() {
		return L.caps ??= new List<CapSize> {
			new CapSize("#10", "#10 (small pistols)", 4.17, 1.8, 0.012),
			new CapSize("#11", "#11 (revolvers, rifles)", 4.37, 1.6, 0.010),
			new CapSize("#12", "#12 (big rifles)", 4.52, 1.5, 0.010),
			new CapSize("musket", "Musket cap (top hat)", 5.80, 1.2, 0.006),
		};
	}
	public static CapSize capOf(string id, double boreMM) {
		var v = capSizes();
		foreach (var c in v) if (id == c.id) return c;
		if (boreMM >= 14.0) return v[3];   // .55 and up: musket caps
		if (boreMM >= 12.0) return v[2];
		if (boreMM >= 9.0) return v[1];
		return v[0];
	}
	public static CapSize capFor(Design d) {
		BodyDef b = L.firstMuzzleBarrel(d);
		return capOf(d.breech.nipple, b != null ? b.barrel.bore : d.breech.cart.bulletDia);
	}
	public static List<Caliber> calibers() {
		return L.cals ??= new List<Caliber> {
			new Caliber(".31", 7.87), new Caliber(".36", 9.14), new Caliber(".40", 10.16), new Caliber(".44", 11.18), new Caliber(".45", 11.43),
			new Caliber(".50", 12.70), new Caliber(".54", 13.72), new Caliber(".58", 14.73), new Caliber(".62 (20 bore)", 15.75),
			new Caliber(".69", 17.53), new Caliber(".75", 19.05),
		};
	}
	public static string caliberName(double mm) {
		int h = (int)lround(mm / 0.254);
		string b;
		if (h >= 100) b = sprintf("%.2f", h / 100.0); else b = sprintf(".%02d", h);
		return L.buf(b, 16);
	}
	public static string shotName(string s) { return s == "minie" ? "Minie ball" : s == "conical" ? "conical bullet" : s == "iron" ? "iron round shot" : s == "shell" ? "explosive shell" : "round ball"; }

	public static double plugLength(BarrelDef b) { return max(6.0, b.bore * 0.9); }
	public static bool boreEnds(BodyDef b, ref V2 face, ref V2 muz) {
		V2 rear = new V2();
		if (!barrelEnds(b, ref rear, ref muz)) return false;
		double Ln = hypot(muz.x - rear.x, muz.y - rear.y);
		if (Ln < 1e-6) { face = rear; return true; }
		double p = min(plugLength(b.barrel), Ln * 0.4);
		face = new V2(rear.x + (muz.x - rear.x) / Ln * p, rear.y + (muz.y - rear.y) / Ln * p);
		return true;
	}
	public static double boreLength(BodyDef b) {
		V2 f = new V2(), m = new V2();
		return boreEnds(b, ref f, ref m) ? hypot(m.x - f.x, m.y - f.y) : 0;
	}
	public static double usualGrains(BarrelDef b, double Ln) {
		double cal = b.bore / 0.254;                                        // hundredths of an inch
		double k = 0.8 + 0.5 * clamp((Ln - 150) / 450, 0.0, 1.0);          // a pistol about 0.8 grain per hundredth, a long gun 1.3
		if (b.shot != "ball") k *= 0.85;                                    // heavy conicals take a lighter charge
		if (L.ironShot(b)) return max(5.0, round(ballMass(b) / 3 / L.GRAIN));   // a cannon: about a third of the shot's weight
		return max(5.0, round(cal * k));
	}
	public static double grains(BarrelDef b, double Ln) { return b.powder > 0 ? b.powder : usualGrains(b, Ln); }
	public static double ballDia(BarrelDef b) {
		if (b.ball > 0) return b.ball;
		if (L.ironShot(b)) return b.bore * 0.97;                              // a cannon's windage: the shot rolls down loose
		if (b.shot == "minie") return max(1.0, b.bore - 0.08);                // goes down loose; its hollow base flares into the grooves
		if (b.shot == "conical") return b.bore + 0.05;                        // soft lead: a touch over, pressed in by the muzzle
		if (L.wrapped(b)) return max(1.0, b.bore - 0.25);                     // the patch takes up the rest
		return b.rifled ? b.bore + 0.05 : max(1.0, b.bore - 0.4);             // bare: swaged into a rifle; a loose musket ball
	}
	public static double ballMass(BarrelDef b) {
		double d = ballDia(b) / 10, r = d / 2;   // cm
		if (b.shot == "minie") return L.PI * r * r * L.shotLen(b, d) * 0.52 * L.LEAD;     // the hollow base and the grooves
		if (b.shot == "conical") return L.PI * r * r * L.shotLen(b, d) * 0.62 * L.LEAD;   // the rounded nose
		if (b.shot == "iron") return 4.0 / 3.0 * L.PI * r * r * r * 7.2;                   // cast iron
		if (b.shot == "shell") return 4.0 / 3.0 * L.PI * r * r * r * 7.2 * 0.62;          // hollow, with its powder inside
		return 4.0 / 3.0 * L.PI * r * r * r * L.LEAD;
	}
	public static Fit fitOf(BarrelDef b) {
		Fit f = new Fit();
		double d = ballDia(b), eff = d + (L.wrapped(b) ? 0.5 : 0);
		f.over = eff - b.bore;
		// soft lead gives: up to most of a millimetre over still goes (the grooves take some more), it just rams hard
		double limit = L.ironShot(b) ? 0.02 : b.rifled ? 0.95 : 0.75;   // (iron gives nothing: it fits or it doesn't)
		f.goes = f.over <= limit;
		f.rams = 1 + 2.5 * max(0.0, f.over);
		double w = max(0.0, -f.over), wl = b.shot == "minie" ? max(0.0, w - 0.6) : w;   // a Minie's skirt seals up to 0.6
		if (L.ironShot(b)) wl = max(0.0, w - b.bore * 0.03) + 0.1 * min(w, b.bore * 0.03) / max(0.1, b.bore * 0.03);   // a wad and the usual windage: a little lost
		f.loss = max(0.35, 1 - 0.6 * wl);
		if (!b.rifled || L.ironShot(b)) f.grips = false;
		else if (b.shot == "minie") f.grips = w <= 0.6;
		else if (b.shot == "conical") f.grips = f.over >= -0.1;
		else f.grips = L.wrapped(b) ? f.over >= -0.1 : f.over >= 0;
		if (f.grips) f.spread = 0.0012;
		else if (b.shot == "ball" || L.ironShot(b)) f.spread = 0.006;   // a round ball from a smooth bore (or one the rifling doesn't take): a musket's
		else f.spread = 0.02;                          // a long bullet not spun: it tumbles
		f.spread += 0.01 * (L.ironShot(b) ? max(0.0, w - b.bore * 0.03) : w);   // (a cannon's usual windage isn't sloppiness)
		string buf;
		if (!f.goes) buf = sprintf("%.2f mm too big for the bore: it won't start down it.", f.over);
		else if (f.over > 0.5) buf = sprintf("Very tight (%.2f mm over): soft lead, so it goes, but it takes a lot of ramming.", f.over);
		else if (f.over > 0.05) buf = sprintf("A snug fit (%.2f mm over): pressed into the bore, it seals well.", f.over);
		else if (f.over >= -0.1) buf = sprintf("A close fit.");
		else if (b.shot == "minie" && w <= 0.6) buf = sprintf("Goes down loose (%.2f mm under); its hollow base flares out and seals when it fires.", w);
		else buf = sprintf("Loose (%.2f mm under): gas blows past it (%.0f%% of the speed) and it goes wider.", w, f.loss * 100);
		f.words = L.buf(buf, 200);
		return f;
	}
	public static double velocity(BarrelDef b, double gr, double massG, double Ln) {
		if (gr <= 0 || massG <= 0) return 0;
		double use = usualGrains(b, Ln);
		double eff = use * L.log1p(gr / use) / Math.Log(2.0);   // more powder than usual gives less for each grain (unburnt)
		double E = 0.147 * (1 - Math.Exp(-max(0.0, Ln) / 440)) * eff * L.GRAIN * 3000;   // J: black powder, ~15% into the ball in a long bore
		return min(900.0, Math.Sqrt(2 * E / (massG / 1000)));
	}
	public static Cartridge loadOf(BodyDef bar) {
		BarrelDef b = bar.barrel;
		Cartridge c = new Cartridge();
		double Ln = boreLength(bar), gr = grains(b, Ln), d = ballDia(b);
		double area = L.PI * b.bore * b.bore / 4;
		double column = gr * L.GRAIN / 0.95 * 1000 / max(1.0, area);   // mm of loose powder (0.95 g/cm3)
		c.kind = "muzzle";
		c.caseLen = max(2.0, column);
		c.rimDia = c.baseDia = c.shoulderDia = c.neckDia = b.bore; c.rimThick = 0; c.rimmed = false; c.shoulderAt = c.caseLen;
		c.bulletDia = d;
		c.oal = c.caseLen + L.shotLen(b, d);
		c.nose = b.shot == "ball" || L.ironShot(b) ? "ball" : "round";
		c.noseLen = b.shot == "ball" || L.ironShot(b) ? d : 0.7 * d;
		if (b.shot == "shell") {   // its powder burst, lit by a fuse as it fires (it goes off when it lands, or in the air if it flies long)
			c.fill = "he"; c.fillGrams = ballMass(b) * 0.05 * 0.5; c.fuzeTime = 4; c.bodyColor = 0x2A2A2CFF;
		} else if (b.shot == "iron") c.bodyColor = 0x34343AFF;
		c.bulletMass = ballMass(b);
		c.velocity = velocity(b, gr, c.bulletMass, Ln) * fitOf(b).loss;
		c.projectiles = 1;
		c.name = L.buf(sprintf("%s %s, %.0f gr", caliberName(b.bore), shotName(b.shot), gr), 96);
		return c;
	}
	public static V2 nippleAt(Design d, int k = 0) {
		BreechDef br = d.breech;
		V2 f0 = br.face, f = k == 0 ? br.face : (k - 1 < br.more.Count ? br.more[k - 1].face : br.face);
		V2 m = k == 0 ? br.muzzle : (k - 1 < br.more.Count ? br.more[k - 1].muzzle : br.muzzle);
		if (br.nippleSet) return new V2(br.nippleAt.x - f0.x + f.x, br.nippleAt.y - f0.y + f.y);   // set: the same place over each breech
		double Ln = hypot(m.x - f.x, m.y - f.y);
		V2 u = Ln > 1e-6 ? new V2((m.x - f.x) / Ln, (m.y - f.y) / Ln) : new V2(1, 0), n = new V2(u.y, -u.x);
		if (n.y > 0) n = new V2(-n.x, -n.y);   // the side that's up
		double r = br.roundDia / 2;
		return new V2(f.x - u.x * 2 + n.x * (r + 6), f.y - u.y * 2 + n.y * (r + 6));   // on a bolster over the back of the bore
	}

	// ---------------------------------------------------------------- in the simulation
	public static bool isMuzzle(Sim S, int k) { return k >= 0 && k < S.muzzleCh.Count && S.muzzleCh[k]; }
	public static bool anyMuzzle(Sim S) { foreach (bool c in S.muzzleCh) if (c) return true; return false; }
	public static bool needsCap(Sim S, int k) { return isMuzzle(S, k) || L.cartOf(S, k).capFired(); }
	public static bool anyCaps(Sim S) { for (int k = 0; k < L.nCh(S); k++) if (needsCap(S, k)) return true; return false; }
	public static int capIndex(Sim S, int k) {
		if (hasCylinder(S) && k == 0) return L.nCh(S) + S.cylAt;
		return k;
	}
	public static void setup(Sim S) {
		int n = L.nCh(S);
		L.assign(S.muzzleCh, n, false); L.assign(S.charge, n, new Sim.Charge()); L.assign(S.fired, n, new Sim.Fired());
		L.assign(S.capped, n + (hasCylinder(S) ? S.cyl.Count : 0), false);
		for (int k = 0; k < n; k++) {
			BodyDef b = L.barrelOf(S, k);
			S.muzzleCh[k] = b != null && b.barrel.muzzle();
		}
		S.handCocked = isMuzzle(S, 0) && !S.strikerIgnition && !S.design.breech.openBolt;
		// as drawn: loaded (unless the design says it starts empty), capped, cocked
		int was = S.cur;
		for (int k = 0; k < n; k++) {
			useChamber(S, k);
			if (isMuzzle(S, k)) {
				BodyDef b = L.barrelOf(S, k);
				if (S.chambered && b != null) { S.charge[k] = new Sim.Charge { grains = grains(b.barrel, boreLength(b)), over = 0, balls = 1, rammed = true }; }
				S.spent = false;
			}
			if (needsCap(S, k)) S.capped[capIndex(S, k)] = S.chambered ? true : false;
		}
		useChamber(S, was);
		if (hasCylinder(S)) for (int j = 0; j < S.cyl.Count; j++) if (S.cyl[j] == 1 && needsCap(S, 0)) S.capped[n + j] = true;
	}
	public static bool capFails(Sim S) {
		S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
		return (S.capRng & 0xFFFF) / 65536.0 < capFor(S.design).misfire;
	}
	public static void shot(Sim S) {
		int k = S.cur;
		if (!isMuzzle(S, k)) return;
		BodyDef b = L.barrelOf(S, k);
		Sim.Charge c = S.charge[k];   // (a reference in C++: written back below wherever it changes)
		if (b == null) { S.charge[k] = new Sim.Charge(); return; }
		BarrelDef B = b.barrel;
		double Ln = boreLength(b), use = usualGrains(B, Ln), m = ballMass(B);
		Cartridge cart = S.design.breech.cart;   // (this chamber's, swapped in)
		double nominal = max(1e-6, cart.impulse());
		if (c.grains > 0) {   // the charge under the balls throws them all (powder poured on top just blows out first)
			int n = max(0, c.balls);
			double v = n > 0 ? velocity(B, c.grains + c.over * 0.3, m * n, Ln) * fitOf(B).loss : 0;
			S.fired[k] = new Sim.Fired { v = v, mass = m, balls = n };
			double gasV = Math.Sqrt(2 * 0.12 * (c.grains * L.GRAIN * 3000) / max(1e-6, c.grains * L.GRAIN / 1000));   // the powder gas alone
			S.shotPower = n > 0 ? (m * n / 1000 * v * 1.35) / nominal : (c.grains * L.GRAIN / 1000 * min(gasV, 1200.0)) / nominal;
			double total = c.grains + c.over;
			if (total > 3 * use || (n >= 3 && total > 1.5 * use)) {
				S.barrelRuined = true;
				S.notices.Add("The barrel burst: far too much powder (or too many balls) for it.");
			} else if (!c.rammed && n > 0) {   // a ball short of the powder: the gap bulges the barrel, as often as not
				S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
				if ((S.capRng & 1) != 0) { S.barrelRuined = true; S.notices.Add("The ball wasn't rammed down onto the powder: the barrel bulged."); }
			}
			S.charge[k] = new Sim.Charge();
		} else {   // only powder poured on top of a ball that went down dry: a bang, and the ball stays where it is
			S.fired[k] = new Sim.Fired { v = 0, mass = m, balls = 0 };
			S.shotPower = (c.over * L.GRAIN / 1000 * 900) / nominal;
			c.over = 0;
			S.charge[k] = c;
			S.notices.Add("Only the powder on top of the ball went off: the ball's still stuck down the barrel. Pull it.");
		}
		S.chambered = false;
	}

	public static string stepName(int s) {
		return s >= 0 && s < STEPS ? L.stepNames[s] : "";
	}
	public static double stepTime(Sim S, int s, int k) {
		BodyDef b = k < L.nCh(S) && isMuzzle(S, k) ? L.barrelOf(S, k) : null;
		switch (s) {
			case Powder: return 3.0;
			case Ball: return b != null && L.wrapped(b.barrel) ? 2.5 : 1.4;
			case Paper: return 4.5;
			case Ram: return b != null ? (1.0 + boreLength(b) / 700) * fitOf(b.barrel).rams : 2.0;
			case Cap: return capFor(S.design).seconds;
			case Cock: return 0.5;
			case PullBall: return 12.0;
		}
		return 1;
	}
	public static void queue(Sim S, int s, int k, double gr = 0) {
		S.loading.Add(new Sim.LoadStep(s, k, stepTime(S, s, k), gr));
	}
	public static bool busy(Sim S) { return S.loading.Count != 0; }
	public static int reload(Sim S) {
		if (busy(S)) return -1;
		int loads = 0;
		for (int k = 0; k < L.nCh(S); k++) {
			if (!isMuzzle(S, k)) continue;
			BodyDef b = L.barrelOf(S, k);
			if (b == null) continue;
			Sim.Charge c = S.charge[k];   // (only read)
			if (c.balls > 0 && c.grains <= 0) queue(S, PullBall, k);   // a ball down dry: out it comes first
			bool isEmpty = c.grains <= 0;
			if (isEmpty) {
				if (!fitOf(b.barrel).goes) { S.notices.Add("The ball is too big to start down this bore."); S.loading.Clear(); return -1; }
				if (b.barrel.paper) queue(S, Paper, k); else { queue(S, Powder, k, grains(b.barrel, boreLength(b))); queue(S, Ball, k); }
				queue(S, Ram, k);
				loads++;
			} else if (c.balls > 0 && !c.rammed) queue(S, Ram, k);
		}
		// caps: every loaded chamber (and those just being loaded) that hasn't one
		for (int k = 0; k < L.nCh(S); k++) {
			if (!needsCap(S, k)) continue;
			bool willLoad = false;
			foreach (var st in S.loading) if (st.chamber == k && (st.kind == Powder || st.kind == Paper)) willLoad = true;
			bool loaded = isMuzzle(S, k) ? S.charge[k].grains + S.charge[k].over > 0 : (k == S.cur ? S.chambered : S.chambers[k].chambered);
			if ((loaded || willLoad) && !S.capped[capIndex(S, k)]) queue(S, Cap, k);
		}
		if (S.handCocked && L.builtInHammer(S) && !S.cocked) queue(S, Cock, 0);
		if (S.loading.Count == 0) return -1;
		S.loadT = 0;
		return loads;
	}
	public static string doing(Sim S) {
		if (S.loading.Count == 0) return "";
		var st = S.loading[0];
		string b = sprintf("%s%s  %.1f s", stepName(st.kind), L.nCh(S) > 1 ? (" (barrel " + toStr(st.chamber + 1) + ")") : "",
		                   max(0.0, st.dur - S.loadT));
		return L.buf(b, 120);
	}
	public static void tick(Sim S, double dt) {
		// a cap fired breech-loader (paper cartridges): the cap goes on as the round is chambered (a pellet primer's job)
		for (int k = 0; k < L.nCh(S); k++) {
			if (isMuzzle(S, k) || !needsCap(S, k)) continue;
			bool loaded = k == S.cur ? S.chambered : (k < S.chambers.Count && S.chambers[k].chambered);
			if (loaded) S.capped[capIndex(S, k)] = true;
		}
		if (hasCylinder(S) && needsCap(S, 0) && !isMuzzle(S, 0))
			for (int j = 0; j < S.cyl.Count; j++) if (S.cyl[j] == 1) S.capped[L.nCh(S) + j] = true;
		if (S.loading.Count == 0) return;
		S.loadT += dt;
		while (S.loading.Count != 0 && S.loadT >= S.loading[0].dur) {
			S.loadT -= S.loading[0].dur;
			Sim.LoadStep st = S.loading[0];
			S.loading.RemoveAt(0);
			L.apply(S, st);
		}
		if (S.loading.Count == 0) S.loadT = 0;
	}
	public static double ramrod(Sim S, ref int k) {
		if (S.loading.Count == 0) return -1;
		var st = S.loading[0];
		k = st.chamber;
		double u = clamp(S.loadT / max(0.01, st.dur), 0.0, 1.0);
		if (st.kind == Ram) return u < 0.6 ? u / 0.6 : 1 - (u - 0.6) / 0.4;                // down to the powder, then out
		if (st.kind == PullBall) return u < 0.3 ? u / 0.3 : u < 0.7 ? 1 : 1 - (u - 0.7) / 0.3;
		if (st.kind == Ball || st.kind == Paper) return u > 0.75 ? (u - 0.75) / 0.25 * 0.06 : -1;   // the short starter pushes it in
		return -1;
	}
	public static void loadNow(Sim S) {
		S.loading.Clear(); S.loadT = 0;
		int was = S.cur;
		for (int k = 0; k < L.nCh(S); k++) {
			useChamber(S, k);
			if (isMuzzle(S, k)) {
				BodyDef b = L.barrelOf(S, k);
				if (b != null && S.charge[k].grains <= 0) { S.charge[k] = new Sim.Charge { grains = grains(b.barrel, boreLength(b)), over = 0, balls = 1, rammed = true }; S.chambered = true; S.spent = false; }
			}
			if (needsCap(S, k) && S.chambered) S.capped[capIndex(S, k)] = true;
		}
		useChamber(S, was);
		if (S.handCocked) S.cocked = true;
	}
	public static bool cock(Sim S) {
		if (!S.handCocked) return false;
		S.cocked = true;
		return true;
	}
	public static string state(Sim S, int k) {
		if (!isMuzzle(S, k)) return "";
		Sim.Charge c = S.charge[k];
		string s = "";
		if (c.grains <= 0 && c.over <= 0 && c.balls == 0) s = "Empty";
		else {
			if (c.grains > 0) { s = L.buf(sprintf("%.0f gr of powder", c.grains), 96); }
			else if (c.balls > 0) s = "No powder under the ball";
			if (c.balls > 0) { s += L.buf(sprintf(", %d ball%s %s", c.balls, c.balls > 1 ? "s" : "", c.rammed ? "rammed home" : "not rammed"), 96); }
			else if (c.grains > 0) s += ", no ball";
			if (c.over > 0) { s += L.buf(sprintf(", %.0f gr on top", c.over), 96); }
		}
		if (needsCap(S, k)) s += S.capped[capIndex(S, k)] ? ", capped" : ", no cap";
		return s;
	}
	public static bool lastShot(Sim S, int k, ref double v, ref double m, ref int n) {
		if (!isMuzzle(S, k) || k >= S.fired.Count) return false;
		v = S.fired[k].v; m = S.fired[k].mass; n = S.fired[k].balls;
		return true;
	}
}

file static class L {
	public const double PI = 3.14159265358979;   // (muzzle.cpp's own, a few figures short of G.PI)
	public const double GRAIN = 0.0647989;       // g
	public const double LEAD = 11.34;            // g/cm^3
	public static List<muzzle.CapSize> caps;     // (capSizes()'s static list)
	public static List<muzzle.Caliber> cals;     // (calibers()'s static list)
	public static readonly string[] stepNames = { "Pouring the powder", "Starting the ball", "Biting the cartridge, pouring, ball in", "Ramming it home",
	                                              "Putting a cap on", "Cocking the hammer", "Pulling the ball out" };

	// snprintf into a char[n]: at most n - 1 characters
	public static string buf(string s, int n) => s.Length > n - 1 ? s.Substring(0, n - 1) : s;
	// std::log1p (.NET has none that is exact near 0: Goldberg's correction of log(1 + x))
	public static double log1p(double x) {
		double u = 1.0 + x;
		if (u == 1.0) return x;
		return Math.Log(u) * x / (u - 1.0);
	}
	// std::vector::assign(n, v): the same list, refilled
	public static void assign<T>(List<T> l, int n, T v) { l.Clear(); for (int i = 0; i < n; i++) l.Add(v); }

	public static BodyDef firstMuzzleBarrel(Design d) {
		foreach (var b in d.bodies) if (b.barrel.on) return b.barrel.muzzle() ? b : null;   // (the first barrel is chamber 0)
		return null;
	}
	public static bool ironShot(BarrelDef b) { return b.shot == "iron" || b.shot == "shell"; }   // (0.10.17) a cannon's: cast iron, doesn't swage
	public static bool wrapped(BarrelDef b) { return b.shot == "ball" && (b.patch || b.paper); }   // a patch (or the cartridge's paper) round it
	public static double shotLen(BarrelDef b, double d) {
		if (ironShot(b)) return d; return b.shot == "minie" ? 2.2 * d : b.shot == "conical" ? 2.0 * d : d; }

	public static int nCh(sim.Sim S) { return sim.chamberCount(S); }
	public static Cartridge cartOf(sim.Sim S, int k) {
		if (k == S.cur || S.chambers.Count == 0 || k >= S.chambers.Count) return S.design.breech.cart;
		return S.chambers[k].cart;
	}
	public static BodyDef barrelOf(sim.Sim S, int k) {
		BreechDef br = S.design.breech;
		string id = k == 0 ? br.chamber : br.more[k - 1].chamber;
		foreach (var b in S.design.bodies) if (b.id == id) return b;
		return null;
	}
	public static bool builtInHammer(sim.Sim S) { return !S.strikerIgnition && !S.design.breech.openBolt; }
	public static void apply(sim.Sim S, sim.Sim.LoadStep st) {
		int k = st.chamber;
		if (k < 0 || k >= nCh(S)) return;
		BodyDef b = muzzle.isMuzzle(S, k) ? barrelOf(S, k) : null;
		int was = S.cur;
		sim.useChamber(S, k);
		if (b != null) {
			sim.Sim.Charge c = S.charge[k];   // (a reference in C++: written back after the switch)
			switch (st.kind) {
				case muzzle.Powder: { double g = st.grains > 0 ? st.grains : muzzle.grains(b.barrel, muzzle.boreLength(b)); if (c.balls > 0) c.over += g; else c.grains += g; break; }
				case muzzle.Paper: { double g = muzzle.grains(b.barrel, muzzle.boreLength(b)); if (c.balls > 0) c.over += g; else c.grains += g; c.balls++; c.rammed = false; break; }
				case muzzle.Ball:
					if (!muzzle.fitOf(b.barrel).goes) { S.notices.Add("The ball is too big to start down this bore."); break; }
					c.balls++; c.rammed = false; break;
				case muzzle.Ram: c.rammed = true; break;
				case muzzle.PullBall: c = new sim.Sim.Charge(); break;
			}
			S.charge[k] = c;
			S.chambered = c.grains + c.over > 0;
			S.spent = false;
		}
		if (st.kind == muzzle.Cap && muzzle.needsCap(S, k)) S.capped[muzzle.capIndex(S, k)] = true;
		sim.useChamber(S, was);
		if (st.kind == muzzle.Cock && S.handCocked) S.cocked = true;
	}
}
