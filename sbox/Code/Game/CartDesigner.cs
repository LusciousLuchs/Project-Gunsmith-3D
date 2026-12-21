// The cartridge designer (cartridge_designer.cpp): the round's own numbers, its powder and case, what it carries, and
// sharing it (a share code, a file in Rounds). The same fields serve the flat designer (CartWindow, with the round's
// side drawing to scale) and the 3D one (Round3D.cs). The round being edited is CartDesign.edit (the original's
// A.editCart); Use in this design hands it to the gun.
//
// s&box can't read the clipboard or take files dropped on its window: a share code is pasted into a box here, and a
// cartridge file is brought in by putting it in the Rounds folder (where Export file writes it).
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public static class CartDesign {
	public static Cartridge edit = cartridgePresets()[0].Clone();   // the round being designed (A.editCart)
	public static bool show2D, show3D;                               // the flat designer, the 3D one (A.showCartDesigner, showRound3D)
	public static string lastCode = "";                              // the last share code copied (s&box can't read the clipboard back)
	public static string pasted = "";                                // a share code pasted into the box
	static List<Cartridge> mine;                                     // the player's own rounds (A.userCarts)
	public const string ROUNDS = "Rounds";

	public static List<Cartridge> Mine() {
		if (mine == null) {
			try { mine = files != null ? loadUserCartridges() : new List<Cartridge>(); }
			catch (Exception) { mine = new List<Cartridge>(); }
		}
		return mine;
	}
	public static void ReadAgain() { mine = null; OperationPanel.userCarts = null; }

	// open a designer on a round (the gun's own, from the Operation tab or the top bar)
	public static void Open2D(Cartridge c) { edit = c.Clone(); show2D = true; }
	public static void Open3D(Workshop w, Cartridge c) { edit = c.Clone(); w?.OpenRound3D(); }

	static IList<string> Split(string zeroList) {
		var o = new List<string>(zeroList.Split('\0'));
		while (o.Count > 0 && o[^1] == "") o.RemoveAt(o.Count - 1);
		return o;
	}
	static string Mm(double v, int dec) => sprintf(dec <= 0 ? "%.0f mm" : dec == 1 ? "%.1f mm" : "%.2f mm", v);
	static string Ms(double v) => sprintf("%.0f m/s", v);
	static string Grams(double v) => sprintf("%.2f g", v);
	public static string HexOf(uint rgba) => $"#{rgba >> 24:x2}{(rgba >> 16) & 255:x2}{(rgba >> 8) & 255:x2}";
	public static uint RgbaOf(string hex, uint fallback) {
		var c = Color.Parse(hex ?? "");
		if (!c.HasValue) return fallback;
		var v = c.Value;
		return ((uint)Math.Clamp((int)(v.r * 255 + 0.5f), 0, 255) << 24) | ((uint)Math.Clamp((int)(v.g * 255 + 0.5f), 0, 255) << 16)
			| ((uint)Math.Clamp((int)(v.b * 255 + 0.5f), 0, 255) << 8) | 255u;
	}

	// (0.10.17) burn-out: a rocket's speed and how far it's gone when its motor stops (straight along, drag, no gravity)
	public static void BurnOut(Cartridge c, out double v, out double dist) {
		double m = c.bulletMass / 1000, dia = Math.Max(c.bulletDia, c.baseDia) / 1000, kA = 0.5 * 1.2 * 0.36 * 3.14159 * dia * dia / 4;
		v = c.velocity; dist = 0;
		double T = c.motorImpulse() / Math.Max(0.01, c.motorBurn), mdot = c.motorGrams / 1000 / Math.Max(0.01, c.motorBurn);
		double t = 0, h = 0.002;
		while (t < c.motorDelay) { v -= kA / Math.Max(1e-4, m) * v * v * h; dist += v * h; t += h; }
		for (double b = 0; b < c.motorBurn; b += h) { v += (T / Math.Max(1e-4, m) - kA / Math.Max(1e-4, m) * v * v) * h; dist += v * h; m = Math.Max(m * 0.2, m - mdot * h); }
	}

	// ---------------------------------------------------------------- (0.10.31) the powder, the case, how much is in it and how thick its walls are
	public static void AmmoFields(Im im, Workshop w, ref Cartridge c) {
		if (!ammo.@checked(c)) return;
		im.Heading("Powder and case");
		var pw = ammo.powders();
		int pi = ammo.powderIndex(c.powder);
		var pn = new List<string>();
		foreach (var p in pw) pn.Add(p.name);
		int k = pi;
		if (im.Combo("Powder###powder", ref k, pn, "Standard: the velocity is what you typed, whatever the barrel.\n" +
		              "The others change with the barrel: fast powders do best in short barrels, slow ones need a long barrel.\n" +
		              "Black powder: weaker, lots of smoke and sparks, and fouling that builds up shot by shot until the action sticks.\n" +
		              "Cordite: hot, flashy and hard on the bore." + (string.IsNullOrEmpty(pw[pi].blurb) ? "" : "\n\n" + pw[pi].name + ": " + pw[pi].blurb)) && k != pi) {
			double kk = Math.Sqrt(pw[k].strength / Math.Max(0.05, pw[pi].strength));
			if (Math.Abs(kk - 1) > 1e-6) {
				c.velocity *= kk;
				w?.Toast(sprintf("Velocity %s with the same charge of %s.", Ms(c.velocity), pw[k].name));
			}
			c.powder = pw[k].id;
		}
		if (ammo.hasCase(c)) {
			var cm = ammo.caseMats();
			int ci = ammo.caseMatIndex(c.caseMat);
			var cn = new List<string>();
			foreach (var m in cm) cn.Add(m.name);
			int kc = ci;
			if (im.Combo("Case made of###casemat", ref kc, cn, "Brass springs back off the chamber walls once it's fired, so it comes out easily.\n" +
			              "Steel is cheap and strong but grips the chamber: more failures to extract.\n" +
			              "Copper is soft: it grips harder still and splits sooner.\n" +
			              "Aluminium is light and weak: keep the pressure low." + (string.IsNullOrEmpty(cm[ci].blurb) ? "" : "\n\n" + cm[ci].name + ": " + cm[ci].blurb)))
				c.caseMat = cm[kc].id;
		}
		double ld = c.load * 100;
		if (im.Num("Powder charge###load", ref ld, 1, "%.0f%%", "How full the case is against the usual load.\nLess: slower, and too little leaves the bullet stuck in the bore.\n" +
		           "More: faster, but the pressure climbs steeply: pierced primers, split cases, and past what the chamber holds, a burst gun.", 30, 200))
			c.load = Math.Clamp(ld / 100.0, 0.3, 2.0);
		if (ammo.hasCase(c)) {
			double wl = c.wall * 100;
			if (im.Num("Case walls###wall", ref wl, 1, "%.0f%%", "How thick the case's walls and head are against usual. Thin walls split and rupture; thick ones hold more.", 50, 200))
				c.wall = Math.Clamp(wl / 100.0, 0.5, 2.0);
		}
		double P = ammo.pressureMPa(c), P0 = ammo.usualPressureMPa(c), bl = ammo.usualBarrelMM(c);
		im.Muted(sprintf("Pressure %.0f MPa (usual %.0f)", P, P0));
		im.Muted(sprintf("%s from a %s barrel", Ms(ammo.velocityIn(c, 0)), Mm(bl, 0)));
		im.Tip("The barrel this velocity is for. Standard powder gives it in any barrel; the others gain or lose with the length.");
		if (!string.IsNullOrEmpty(c.powder)) {
			double sh = ammo.velocityIn(c, bl * 0.5), lo = ammo.velocityIn(c, bl * 1.6);
			im.Muted(sprintf("Half as long: %s   longer (x1.6): %s", Ms(sh), Ms(lo)));
		}
		foreach (var wn in ammo.warnings(c)) im.Bad(wn);
	}

	// ---------------------------------------------------------------- what it carries, a rocket's motor, fins and paint
	public static void HeavyRoundFields(Im im, ref Cartridge c) {
		if (c.shot()) return;   // (shot: pellets, nothing in them)
		im.Heading(c.rocket() ? "Warhead" : "What it carries");
		int fi = fillIndex(c.fill);
		if (im.Combo("Filled with###fill", ref fi, Split(fillNames()), "Solid: a plain bullet, ball or slug.\nHigh explosive: it bursts where it lands, hurting everything nearby.\n" +
		              "Fragmentation: a smaller blast, but splinters reach further.\nShaped charge: a small blast, focused through armour.")) {
			c.fill = fillId(fi);
			if (!string.IsNullOrEmpty(c.fill) && c.fillGrams <= 0) c.fillGrams = Math.Max(1.0, Math.Round(c.bulletMass * 0.12));
		}
		if (c.explosive() || !string.IsNullOrEmpty(c.fill)) {
			double g = c.fillGrams;
			if (im.Num("Explosive###fillg", ref g, 1, "%.0f g", "Grams of explosive. The blast grows with the cube root: eight times the charge reaches twice as far.")) c.fillGrams = Math.Clamp(g, 0.0, 200000.0);
			if (c.fillGrams > c.bulletMass * 0.6) im.Bad("More explosive than the projectile could hold for its weight.");
			Blast b = blastOf(c);
			im.Muted(sprintf("Blast: deadly within %.1f m, %.0f damage at the middle", b.radius, b.damage));
			int fz = c.fuze == "time" ? 1 : 0;
			if (im.Combo("Fuze###fuze", ref fz, new[] { "Impact", "Time" }, "Impact: it goes off when it hits something.\nTime: it goes off after a set time, in the air if it hasn't landed (air bursts)."))
				c.fuze = fz == 1 ? "time" : "impact";
			double ft = c.fuzeTime;
			if (im.Num((c.fuze == "time" ? "Goes off after" : "Self-destructs after") + "###fuzet", ref ft, 0.05, ft > 0 ? "%.2f s" : "never",
			           c.fuze == "time" ? "Seconds after it leaves the gun." : "If it hasn't hit anything by then, it blows itself up (0: never).")) c.fuzeTime = Math.Clamp(ft, 0.0, 120.0);
			double arm = c.armAt;
			if (im.Num("Arms after###armat", ref arm, 0.5, "%.1f m", "It won't go off closer than this: a safety for whoever fires it. Hit something sooner and it's a dud.")) c.armAt = Math.Clamp(arm, 0.0, 500.0);
		}
		if (c.rocket()) {
			im.Heading("Rocket motor");
			double g = c.motorGrams;
			if (im.Num("Propellant###motorg", ref g, 1, "%.0f g", "How much it burns in flight. Part of the rocket's weight: it gets lighter as it goes.")) c.motorGrams = Math.Clamp(g, 0.0, 500000.0);
			double bt = c.motorBurn;
			if (im.Num("Burns for###motorburn", ref bt, 0.01, "%.2f s")) c.motorBurn = Math.Clamp(bt, 0.01, 30.0);
			double dl = c.motorDelay;
			if (im.Num("Lights after###motordelay", ref dl, 0.01, "%.2f s", "Seconds after it leaves the tube (a kick charge throws it clear first). 0: at once.")) c.motorDelay = Math.Clamp(dl, 0.0, 10.0);
			double isp = c.motorIsp;
			if (im.Num("Push (specific impulse)###motorisp", ref isp, 1, "%.0f s", "How hard its propellant pushes for its weight: black powder about 80, a good solid motor 200-250.")) c.motorIsp = Math.Clamp(isp, 20.0, 400.0);
			if (c.motorGrams > c.bulletMass * 0.85) im.Bad("The propellant weighs nearly as much as the whole rocket.");
			BurnOut(c, out double v, out double d);
			im.Muted(sprintf("Thrust %.0f N for %.2f s: about %s when it burns out, %s from the tube", c.motorImpulse() / Math.Max(0.01, c.motorBurn), c.motorBurn, Ms(v), Mm(d * 1000, 0)));
			im.Muted(sprintf("Out of the tube at %s (Velocity, above)", Ms(c.velocity)));
		}
		im.Heading("Fins and finish");
		double nf = c.fins;
		if (im.Num("Fins###fins", ref nf, 1, "%.0f", "Fins round the tail keep it flying point first without spin (rockets, mortar bombs, darts).\nThree or more, reaching past the body, keep it straight; more fins and wider ones drag more."))
			c.fins = Math.Clamp((int)Math.Round(nf), 0, 12);
		if (c.fins > 0) {
			double sp = c.finSpanMM();
			if (im.Num("Fin span###finspan", ref sp, 0.5, "%.1f mm", "Tip to tip across.")) c.finSpan = Math.Max(0.0, sp);
			double body = c.rocket() ? c.baseDia : c.bulletDia;
			double ch = c.finChord > 0 ? c.finChord : Math.Max(body * 1.2, 4.0);
			if (im.Num("Fin length###finchord", ref ch, 0.5, "%.1f mm", "Along the body.")) c.finChord = Math.Max(0.5, ch);
			bool stable = c.fins >= 3 && c.finSpanMM() >= 1.15 * body;
			if (stable) im.Muted("Flies point first without spin."); else im.Bad(c.fins < 3 ? "Fewer than three fins don't keep it straight." : "The fins barely reach past the body: it'll wobble.");
		}
		im.Check("Tracer###tracer", ref c.tracer, "Its base burns bright: you can watch where it goes.");
		bool painted = c.bodyColor != 0;
		if (im.Check("Painted###painted", ref painted, "A shell's or a rocket's paint (olive for explosive, by custom).")) c.bodyColor = painted ? 0x5D6340FFu : 0;
		if (painted) {
			string hx = HexOf(c.bodyColor);
			if (im.Color("Paint###paint", ref hx)) c.bodyColor = RgbaOf(hx, c.bodyColor);
		}
	}

	// ---------------------------------------------------------------- the cartridge's own numbers (shared by the flat designer and the 3D one)
	public static void Fields(Im im, ref Cartridge c) {
		string nm = c.name;
		if (im.Input("Name###cname", ref nm)) c.name = nm.Length > 63 ? nm.Substring(0, 63) : nm;
		const int dec = 2;   // (the port shows millimetres)
		{
			int ki = cartKindIndex(c.kind);
			if (im.Combo("Kind###ckind", ref ki, Split(cartKinds()), "Centrefire: the primer is in the middle of the head.\n" +
			              "Rimfire: the priming is in the rim. A drawn firing pin has to strike the rim's edge, not the middle.\n" +
			              "Shotshell: a plastic hull on a brass head, crimped shut, holding shot or a slug.\n" +
			              "Caseless: the round is a block of propellant that burns away. Nothing is left to extract.\n" +
			              "Paper: powder and bullet wrapped in paper; it burns away too, and a percussion cap fires it.\n" +
			              "Recoilless: a case with a blow-out back. With a vent behind the chamber (Firing tab) the gas goes out the back and\n  cancels the recoil; in a closed breech it just kicks very hard.\n" +
			              "Rocket: the projectile carries its own motor. The tube throws it clear, then the motor pushes it on. Nothing is left behind.")) {
				string was = c.kind;
				c.kind = cartKindId(ki);
				if (c.kind == "shotshell" && was != "shotshell") {   // start from a 12 gauge buckshot shell
					foreach (var p in cartridgePresets()) if (p.kind == "shotshell") { string n = c.name; c = p.Clone(); c.name = n; break; }
				}
				if (c.kind == "rimfire") c.rimmed = true;
				if (c.kind == "caseless" || c.kind == "paper" || c.kind == "rocket") { c.rimDia = c.baseDia; c.rimThick = 0; c.rimmed = false; }
				if (c.kind == "rocket" && was != "rocket") {   // a motor the size of the case, fins, the tube's kick
					c.shoulderDia = c.neckDia = c.baseDia; c.shoulderAt = c.caseLen;
					if (c.motorGrams <= 0) c.motorGrams = Math.Max(1.0, Math.Round(c.bulletMass * 0.15));
					if (c.fins == 0) c.fins = 4;
					c.velocity = Math.Min(c.velocity, 150.0);
				}
				if (was == "shotshell" && c.kind != "shotshell") { c.shotDia = 0; c.oal = Math.Max(c.oal, c.caseLen + c.bulletDia); c.projectiles = 1; }
			}
		}
		bool shell = c.kind == "shotshell", caseless = c.burnsAway();
		im.Heading(shell ? "Shell" : c.kind == "paper" ? "Paper tube" : c.rocket() ? "Motor" : caseless ? "Propellant block" : "Case");
		string F = dec == 2 ? "%.2f mm" : "%.3f mm";
		im.Num((shell ? "Length (crimped)" : c.rocket() ? "Motor length" : caseless ? "Length" : "Case length") + "###caselen", ref c.caseLen, 0.1, F);
		if (!caseless) {
			im.Num("Rim###rimdia", ref c.rimDia, 0.05, F);
			im.Num("Rim thickness###rimthick", ref c.rimThick, 0.05, F);
		}
		im.Num((caseless ? (c.rocket() ? "Motor diameter" : "Diameter") : "Base") + "###basedia", ref c.baseDia, 0.05, F);
		if (caseless) c.rimDia = c.baseDia;
		if (c.rocket()) { c.shoulderDia = c.neckDia = c.baseDia; c.shoulderAt = c.caseLen; }
		else if (!shell) {
			im.Num("Shoulder###shdia", ref c.shoulderDia, 0.05, F);
			im.Num("Shoulder at###shat", ref c.shoulderAt, 0.1, F);
			im.Num("Neck###neckdia", ref c.neckDia, 0.05, F);
			if (!caseless && c.kind != "rimfire") im.Check("Rimmed###rimmed", ref c.rimmed);
		} else {
			c.shoulderDia = c.neckDia = c.baseDia; c.shoulderAt = c.caseLen; c.rimmed = true;
			im.Num("Brass head###headlen", ref c.headLen, 0.5, F, "How far the brass reaches up the hull. Low brass for light loads, high brass for heavy ones.");
			c.headLen = Math.Clamp(c.headLen, c.rimThick + 0.5, Math.Max(c.rimThick + 0.5, c.caseLen - 2));
			string hx = HexOf(c.hullColor);
			if (im.Color("Hull colour###hull", ref hx)) c.hullColor = RgbaOf(hx, c.hullColor);
			im.Heading("Load");
			bool slug = c.shotDia <= 0;
			int li = slug ? 1 : 0;
			if (im.Combo("Load###shotload", ref li, new[] { "Shot", "Slug" }, "Shot: a number of lead pellets. Their weight comes from their size.\nSlug: one heavy projectile.")) {
				if (li == 1) { c.shotDia = 0; c.projectiles = 1; if (c.bulletMass < 5) c.bulletMass = 28.35; }
				else { c.shotDia = 8.38; c.projectiles = 9; }
			}
			im.Num("Bore###shellbore", ref c.bulletDia, 0.05, F, "The barrel's bore: 18.5 mm for 12 gauge.");
			if (li == 0) {
				im.Num("Pellet size###shotdia", ref c.shotDia, 0.05, F, "00 buck is 8.4 mm, #4 buck 6.1 mm, #7 1/2 birdshot 2.4 mm.");
				c.shotDia = Math.Clamp(c.shotDia, 0.5, Math.Max(0.5, c.bulletDia));
				double n = c.projectiles;
				if (im.Num("Pellets###pellets", ref n, 1, "%.0f")) c.projectiles = Math.Clamp((int)Math.Round(n), 1, 2000);
				im.Muted(sprintf("%s each, %s in all", Grams(c.pelletMass()), Grams(c.payloadMass())));
			} else im.Num("Slug weight###slugmass", ref c.bulletMass, 0.5, "%.2f g");
		}
		if (!shell) {
			im.Heading(c.rocket() ? "Rocket (warhead in front)" : c.bulletDia >= 15 ? "Projectile" : "Bullet");
			{
				int ni = noseIndex(c.nose);
				if (im.Combo("Shape###nose", ref ni, Split(noseStyles()), "The bullet's shape is its real outline: it's what meets the feed ramp and the chamber mouth.\n" +
				              "Round noses feed most easily. Wide flat fronts can catch on a feed ramp in a self-loader.\n" +
				              "Pointed (spitzer) and boat-tailed bullets keep their speed best downrange.")) {
					if (ni == 8) {   // drawn: start from whatever it looks like now
						List<V2> sh = bulletShape(c);
						if (sh.Count == 0) { Cartridge t = c.Clone(); t.nose = "round"; sh = bulletShape(t); }
						double xb = bulletBase(c);
						c.custom.Clear();
						foreach (var q in sh) c.custom.Add(new V2(q.x - xb, q.y));
					}
					c.nose = noseId(ni);
					if (c.nose == "ball") c.oal = Math.Max(c.oal, bulletBase(c) + c.bulletDia);
				}
			}
			im.Num("Diameter###bulletdia", ref c.bulletDia, 0.05, F);
			im.Num("Overall length###oal", ref c.oal, 0.1, F);
			if (c.nose != "ball" && c.nose != "wadcutter" && c.nose != "custom") im.Num("Nose length###noselen", ref c.noseLen, 0.1, F);
			if (c.nose == "spitzer" || c.nose == "round" || c.nose == "flat" || c.nose == "hollow" || c.nose == "semiwad") {
				double mp = c.meplat * 100;
				if (im.Num("Flat tip###meplat", ref mp, 1, "%.0f%% of the diameter", "A flat on the tip (a meplat). Wider flats feed less smoothly and slow down sooner.")) c.meplat = Math.Clamp(mp / 100, 0.0, 0.95);
			}
			if (c.nose != "auto" && c.nose != "ball" && c.nose != "custom" && c.nose != "wadcutter") {
				im.Num("Boat tail###taillen", ref c.tailLen, 0.1, F, "A tapered base: keeps its speed better downrange. 0 for a flat base.");
				c.tailLen = Math.Max(0.0, c.tailLen);
				if (c.tailLen > 0.05) {
					double bd = c.tailDia * 100;
					if (im.Num("Tail base###taildia", ref bd, 1, "%.0f%% of the diameter")) c.tailDia = Math.Clamp(bd / 100, 0.3, 1.0);
				}
			}
			if (c.nose != "auto") {
				double sd = c.seat > 0 ? c.seat : c.caseLen - bulletBase(c);
				if (im.Num("Seated depth###seat", ref sd, 0.1, F, "How far the bullet sits inside the case.")) c.seat = Math.Clamp(sd, 0.1, Math.Max(0.1, c.caseLen - 0.5));
			}
			if (c.nose != "auto") {
				im.Check("Weight from shape###massshape", ref c.massFromShape, "Works the weight out from the bullet's shape, as jacketed lead.");
				if (c.massFromShape) c.bulletMass = Math.Round(bulletShapeMass(c) * 100) / 100;
			}
			im.BeginDisabled(c.massFromShape && c.nose != "auto");
			im.Num((c.rocket() ? "Weight (all of it, motor too)" : "Weight") + "###bulletmass", ref c.bulletMass, 0.1, "%.2f g");
			im.EndDisabled();
			{
				double n = c.projectiles;
				if (im.Num("Bullets###bullets", ref n, 1, "%.0f", "Bullets fired at once, one behind the other (a duplex load) or side by side. Recoil and energy count them all.")) c.projectiles = Math.Clamp((int)Math.Round(n), 1, 50);
			}
		}   // (not a shell)
		im.Num("Velocity###velocity", ref c.velocity, 5, "%.0f m/s");
		c.tailDia = Math.Clamp(c.tailDia, 0.3, 1.0);
		c.caseLen = Math.Max(3.0, c.caseLen); c.oal = shell ? c.caseLen : Math.Max(c.caseLen + 1, c.oal);
		c.shoulderAt = Math.Clamp(c.shoulderAt, 1.0, c.caseLen); c.noseLen = Math.Clamp(c.noseLen, 0.5, Math.Max(0.5, c.oal - c.caseLen + 2));
		im.Muted(sprintf("%.0f J, recoil impulse %.2f N\u00b7s", c.energy(), c.impulse()));
		if (!shell) {
			im.Muted(sprintf("Ballistic coefficient %.3f (G1)", ballisticCoefficient(c)));
			im.Tip("How well it keeps its speed through the air: higher is better.\nEstimated from the shape and weight. The firing range will use it for drop and drift.");
		}
		if (!shell && c.neckDia < c.bulletDia) im.Bad("The neck is narrower than the bullet.");
		if (!caseless && c.rimDia < c.baseDia && c.rimmed) im.Bad("A rimmed case needs a rim wider than its base.");
	}

	// ---------------------------------------------------------------- the buttons: into the gun, into Rounds, shared
	public static bool IsMine(Cartridge c) { foreach (var u in Mine()) if (u.name == c.name) return true; return false; }

	// Use in this design: the gun's first chamber takes it (as the Operation tab's cartridge list does: barrels drawn
	// with the Barrel tool and the chambers that take the same follow, fitted magazines are fitted again)
	public static void Use(Workshop w, Cartridge c) {
		var D = w.doc.design;
		var br = D.breech;
		br.cart = c.Clone(); br.cartImpulse = true; applyCartridge(br);
		foreach (var b in D.bodies) if (b.barrel.on) { var before = b.barrel.Clone(); if (!b.barrel.muzzle()) { b.barrel.cart = c.Clone(); refitBarrel(b, before); } break; }
		foreach (var m in br.more) if (!m.ownCart) m.cart = c.Clone();
		for (int i = 0; i < D.bodies.Count; i++) if (D.bodies[i].magazine && D.bodies[i].gen.on) generateMagazine(D, i);
		w.doc.nextLabel = "Using " + c.name;
		w.doc.Commit(w.sel);
		w.Toast("Using " + c.name + ".");
	}
	public static bool SaveMine(Workshop w, Cartridge c) {
		var list = Mine();
		bool found = false;
		for (int i = 0; i < list.Count; i++) if (list[i].name == c.name) { list[i] = c.Clone(); found = true; }
		if (!found) list.Add(c.Clone());
		bool ok = saveUserCartridges(list);
		ReadAgain();
		w?.Toast(ok ? "Saved " + c.name + " to your Rounds folder." : "Could not save it in your Rounds folder.");
		return ok;
	}
	public static void CopyCode(Workshop w, Cartridge c) {
		lastCode = cartridgeShareCode(c);
		try { Clipboard.SetText(lastCode); } catch (Exception) { }
		w?.Toast("Copied " + c.name + "'s share code. Paste it anywhere (Discord, a message); in the game, Paste a share code brings it in.");
	}
	public static bool PasteCode(Workshop w, ref Cartridge c, string text) {
		var got = new Cartridge();
		if (!string.IsNullOrWhiteSpace(text) && cartridgeFromText(text, ref got)) {
			c = got;
			w?.Toast("Loaded " + c.name + ". Save to my cartridges to keep it.");
			return true;
		}
		w?.Toast("The box doesn't hold a cartridge share code.");
		return false;
	}
	public static string ExportFile(Workshop w, Cartridge c) {
		string path = ROUNDS + "/" + CartFile(string.IsNullOrEmpty(c.name) ? "Cartridge" : c.name) + ".json";
		files.makeDirs(ROUNDS);
		string disk = DataFiles.whereOnDisk(path);
		if (files.write(path, cartridgeFileText(c))) {
			ReadAgain();
			w?.Toast("Exported to " + (string.IsNullOrEmpty(disk) ? path : disk) + ". Copy a cartridge file into your Rounds folder to bring it in.");
			return path;
		}
		w?.Toast("Couldn't write " + path + ".");
		return null;
	}
	// a round's file name in Rounds (Design.cs cartFileName: the same name its Save to my cartridges file has)
	public static string CartFile(string name) {
		var o = new System.Text.StringBuilder();
		foreach (char ch in name ?? "") o.Append(("<>:\"/\\|?*".IndexOf(ch) >= 0 || ch < 32) ? '-' : ch);
		while (o.Length != 0 && (o[o.Length - 1] == ' ' || o[o.Length - 1] == '.')) o.Length--;
		return o.Length == 0 ? "Cartridge" : o.ToString();
	}
	public static void Delete(Workshop w, Cartridge c) {
		var list = Mine();
		list.RemoveAll(u => u.name == c.name);
		saveUserCartridges(list);
		ReadAgain();
		w?.Toast("Deleted.");
	}
	public static void Buttons(Im im, Workshop w, ref Cartridge c) {
		im.BeginRow("cartuse");
		if (im.Button("Use in this design")) Use(w, c);
		if (im.Button("Save to my cartridges")) SaveMine(w, c);
		im.EndRow();
		// sharing: a share code (one line to paste anywhere) or a file in Rounds; either comes back in here
		im.Muted("Share it");
		im.BeginRow("cartshare");
		if (im.Button("Copy share code", "One line of text with the whole cartridge in it.")) CopyCode(w, c);
		if (im.Button("Export file")) ExportFile(w, c);
		if (im.Button("Open folder", "Where your Rounds folder is on this computer.")) {
			files.makeDirs(ROUNDS);
			string disk = DataFiles.whereOnDisk(ROUNDS);
			w?.Toast("Your rounds are in " + (string.IsNullOrEmpty(disk) ? "the Rounds folder" : disk) + ".");
		}
		if (IsMine(c) && im.Button("Delete")) Delete(w, c);
		im.EndRow();
		im.Input("Share code###pastecode", ref pasted, "Paste a share code here", "A share code someone sent you (it starts GS3D-CART1:), or a cartridge file's text.");
		if (im.Button("Paste a share code", "Loads the share code in the box above.")) { if (PasteCode(w, ref c, pasted)) pasted = ""; }
	}

	// "Start from": the built-in rounds, then your own (mine)
	public static void StartFrom(Im im, ref Cartridge c, string head, string id) {
		var names = new List<string> { head };
		var carts = new List<Cartridge> { null };
		foreach (var p in cartridgePresets()) { names.Add(p.name); carts.Add(p); }
		foreach (var p in Mine()) { names.Add(p.name + "  (mine)"); carts.Add(p); }
		int k = 0;
		if (im.Combo("Start from###" + id, ref k, names) && k > 0 && carts[k] != null) c = carts[k].Clone();
	}

	// (the Operation tab's Cartridge section: open either designer on the gun's round)
	public static void OperationButtons(Im im, Workshop w) {
		var D = w.doc.design;
		im.BeginRow("cartdesign");
		if (im.Button("Cartridge designer...", "Open the cartridge designer")) Open2D(D.breech.cart);
		if (im.Button("Design it in 3D", "The round designer: the round turned in 3D, cut away to show inside, with handles to drag.\nRockets, recoilless rounds, shells with explosive in them, fins and fuzes."))
			Open3D(w, D.breech.cart);
		im.EndRow();
	}
}

// ---------------------------------------------------------------- the flat designer's window
public sealed class CartWindow : Panel {
	readonly Workshop w;
	readonly Panel top, body;
	readonly Label custom;
	public readonly CartPreview preview;
	public readonly Im topIm = new(), im = new();

	public CartWindow(Workshop w) {
		this.w = w;
		AddClass("cartwin");
		var head = AddChild(new Panel(this, "cwhead"));
		head.AddChild(new Label("Cartridge designer", "cwtitle"));
		head.AddChild(new Button("Close", () => CartDesign.show2D = false));
		top = AddChild(new Panel(this, "im"));
		preview = AddChild(new CartPreview());
		custom = AddChild(new Label("", "im-muted"));
		body = AddChild(new Panel(this, "im"));
	}

	// every frame (FilesUi): hidden, or the window drawn
	public void Update() {
		SetClass("hidden", !CartDesign.show2D);
		if (!CartDesign.show2D) { topIm.Clear(); im.Clear(); preview.dragPt = -1; return; }
		topIm.Begin(top);
		CartDesign.StartFrom(topIm, ref CartDesign.edit, "Choose a cartridge...", "from");
		topIm.End();
		var c = CartDesign.edit;
		preview.Update(c);
		string tx = c.nose == "custom" ? "Drag the corners. Double-click an edge to add one, right-click a corner to remove it." : "";
		if (custom.Text != tx) custom.Text = tx;
		custom.SetClass("hidden", tx == "");
		im.Begin(body);
		CartDesign.Fields(im, ref CartDesign.edit);
		CartDesign.AmmoFields(im, w, ref CartDesign.edit);
		CartDesign.HeavyRoundFields(im, ref CartDesign.edit);
		CartDesign.Buttons(im, w, ref CartDesign.edit);
		if (im.Button("Open it in 3D", "The round designer: the round turned in 3D, cut away to show inside, with handles to drag.", false, true)) w.OpenRound3D();
		im.End();
	}
}

// The round's side to scale, drawn into a picture (s&box's panels draw boxes and pictures, not polygons): the bullet,
// a shell's hull and pellets, the case, a hollow point's cavity, the axis; a drawn bullet's corners can be dragged,
// added (double-click an edge) and taken away (right-click).
public sealed class CartPreview : Panel {
	public const float W = 436, H = 150;   // its size on screen (CSS pixels)
	const int SS = 2;                        // picture pixels a CSS pixel
	readonly Label oal;
	string key;
	public int dragPt = -1, near = -1;
	public int rasterised;                   // pictures made (the checks count them)
	public byte[] pixels;                    // the last picture (RGBA, rows from the top)
	public int pw, ph;

	public CartPreview() {
		AddClass("cartprev");
		oal = AddChild(new Label("", "cpoal"));
	}

	// where the round is drawn: its scale (CSS px a mm), where its head is and the axis's height
	public static void Frame(Cartridge c, out double len, out float sc, out float x0, out float yc) {
		len = Math.Max(c.oal, c.caseLen) + 4;
		double dia = Math.Max(Math.Max(c.rimDia, c.baseDia), c.bulletDia * 1.3);
		sc = (float)Math.Min((W - 20) / len, (H - 34) / Math.Max(0.1, dia));
		x0 = 10; yc = H / 2 - 8;
	}
	static Vector2 Scr(Cartridge c, V2 q) {
		Frame(c, out _, out float sc, out float x0, out float yc);
		double xb = bulletBase(c);
		return new Vector2(x0 + (float)(xb + q.x) * sc, yc - (float)q.y * sc);
	}
	// the drawn corner within 8 px of m (CSS px in the picture), or -1
	public static int Near(Cartridge c, Vector2 m) {
		if (c.nose != "custom") return -1;
		int n = -1; float nd = 8;
		for (int i = 0; i < c.custom.Count; i++) { float d = (Scr(c, c.custom[i]) - m).Length; if (d < nd) { nd = d; n = i; } }
		return n;
	}
	public bool Press(Cartridge c, Vector2 m) { dragPt = Near(c, m); return dragPt >= 0; }
	public void DragTo(Cartridge c, Vector2 m) {
		if (c.nose != "custom" || dragPt < 0 || dragPt >= c.custom.Count) { dragPt = -1; return; }
		Frame(c, out _, out float sc, out float x0, out float yc);
		double xb = bulletBase(c), R = c.bulletDia / 2;
		V2 q = c.custom[dragPt];
		double nx = (m.x - x0) / sc - xb, ny = (yc - m.y) / sc;
		q.y = Math.Clamp(ny, 0.0, R * 1.5);
		if (dragPt > 0) q.x = Math.Clamp(nx, 0.0, Math.Max(0.0, c.oal - xb + 2));   // the base corner stays at the base
		c.custom[dragPt] = q;
	}
	public bool RightClick(Cartridge c, Vector2 m) {
		int n = Near(c, m);
		if (n > 0 && c.custom.Count > 3) { c.custom.RemoveAt(n); dragPt = -1; return true; }
		return false;
	}
	public bool DoubleClick(Cartridge c, Vector2 m) {   // add a corner on the nearest edge
		if (c.nose != "custom" || Near(c, m) >= 0) return false;
		Frame(c, out _, out float sc, out float x0, out float yc);
		double xb = bulletBase(c);
		int best = -1; float bd = 12;
		for (int i = 0; i + 1 < c.custom.Count; i++) {
			Vector2 a = Scr(c, c.custom[i]), b = Scr(c, c.custom[i + 1]);
			float vx = b.x - a.x, vy = b.y - a.y, l2 = vx * vx + vy * vy, t = l2 > 0 ? Math.Clamp(((m.x - a.x) * vx + (m.y - a.y) * vy) / l2, 0f, 1f) : 0;
			float d = MathF.Sqrt((a.x + vx * t - m.x) * (a.x + vx * t - m.x) + (a.y + vy * t - m.y) * (a.y + vy * t - m.y));
			if (d < bd) { bd = d; best = i; }
		}
		if (best < 0) return false;
		c.custom.Insert(best + 1, new V2((m.x - x0) / sc - xb, Math.Max(0.0, (double)(yc - m.y) / sc)));
		return true;
	}

	Vector2 Local() => MousePosition * ScaleFromScreen;
	protected override void OnMouseDown(MousePanelEvent e) { if (e.MouseButton == MouseButtons.Left) Press(CartDesign.edit, Local()); e.StopPropagation(); }
	protected override void OnMouseUp(MousePanelEvent e) { dragPt = -1; e.StopPropagation(); }
	protected override void OnRightClick(MousePanelEvent e) { RightClick(CartDesign.edit, Local()); e.StopPropagation(); }
	protected override void OnDoubleClick(MousePanelEvent e) { DoubleClick(CartDesign.edit, Local()); e.StopPropagation(); }

	public void Update(Cartridge c) {
		if (dragPt >= 0) DragTo(c, Local());
		near = dragPt >= 0 ? dragPt : HasHovered ? Near(c, Local()) : -1;
		string t = sprintf("OAL %.2f mm   case %.2f mm   bullet %.2f mm", c.oal, c.caseLen, c.bulletDia);
		if (oal.Text != t) oal.Text = t;
		string k = cartToJson(c).dump() + "|" + near + "|" + dragPt;
		if (k == key) return;
		key = k;
		Raster(c);
		try {
			var tex = Texture.Create(pw, ph).WithName("cartpreview").WithData(pixels).Finish();
			if (Style != null) Style.BackgroundImage = tex;
		} catch (Exception) { }
	}

	// ---------------------------------------------------------------- the picture
	void Raster(Cartridge c) {
		pw = (int)(W * SS); ph = (int)(H * SS);
		if (pixels == null || pixels.Length != pw * ph * 4) pixels = new byte[pw * ph * 4];
		rasterised++;
		for (int i = 0; i < pw * ph; i++) { pixels[i * 4] = 18; pixels[i * 4 + 1] = 21; pixels[i * 4 + 2] = 28; pixels[i * 4 + 3] = 255; }
		Frame(c, out double len, out float sc, out float x0, out float yc);
		void Prof(List<V2> pr, uint rgba) {
			for (int k = 0; k + 1 < pr.Count; k++) {
				float xa = x0 + (float)pr[k].x * sc, xb = x0 + (float)pr[k + 1].x * sc;
				float ta = yc - (float)pr[k].y * sc, tb = yc - (float)pr[k + 1].y * sc, ba = yc + (float)pr[k].y * sc, bb = yc + (float)pr[k + 1].y * sc;
				Poly(new[] { xa, xb, xb, xa }, new[] { ta, tb, bb, ba }, rgba);
			}
		}
		Prof(Rounds.BulletProfile(c), 0xC06A3AFFu);
		if (c.kind == "shotshell") {
			Prof(Rounds.HullProfile(c, false), c.hullColor | 255u);
			if (c.shot()) {   // the pellets, packed in the hull's front part, to scale
				double R = c.baseDia / 2 - 0.6, r = c.shotDia / 2, x = c.caseLen - 4 - r;
				int shown = 0;
				for (; x - r > c.rimThick + 10 && shown < c.projectiles; x -= c.shotDia * 0.95)   // (behind them: the powder and wad)
					for (double y = -R + r; y <= R - r + 1e-6 && shown < c.projectiles; y += c.shotDia * 0.95, shown++) {
						float qx = x0 + (float)x * sc, qy = yc + (float)y * sc, rr = Math.Max(1f, (float)r * sc);
						Disc(qx, qy, rr, 0x70747EEBu);
						if (r * sc > 3) Ring(qx, qy, rr, 0x3C3E46FFu);
					}
			}
		}
		Prof(Rounds.CaseProfile(c), c.kind == "paper" ? 0xE2D6BAFFu : c.kind == "caseless" ? 0x7A6246FFu : 0xD9A441FFu);
		if (c.nose == "hollow") {   // show the cavity
			var sh = bulletShape(c);
			if (sh.Count >= 3) {
				V2 a = sh[^3], b = sh[^2];
				float ax = x0 + (float)a.x * sc, bx = x0 + (float)b.x * sc;
				Poly(new[] { ax, bx, bx, ax }, new[] { yc - (float)a.y * sc, yc - (float)b.y * sc, yc + (float)b.y * sc, yc + (float)a.y * sc }, 0x12151CFFu);
			}
		}
		Poly(new[] { x0, x0 + (float)len * sc, x0 + (float)len * sc, x0 }, new[] { yc - 0.5f, yc - 0.5f, yc + 0.5f, yc + 0.5f }, 0xFFFFFF28u);
		if (c.nose == "custom")
			for (int i = 0; i < c.custom.Count; i++) {
				Vector2 s2 = Scr(c, c.custom[i]);
				bool hot = i == near || i == dragPt;
				Poly(new[] { s2.x - 3.5f, s2.x + 3.5f, s2.x + 3.5f, s2.x - 3.5f }, new[] { s2.y - 3.5f, s2.y - 3.5f, s2.y + 3.5f, s2.y + 3.5f }, hot ? 0xFFCD3CFFu : 0x141820FFu);
				if (!hot) {
					Poly(new[] { s2.x - 3.5f, s2.x + 3.5f, s2.x + 3.5f, s2.x - 3.5f }, new[] { s2.y - 3.5f, s2.y - 3.5f, s2.y - 2.5f, s2.y - 2.5f }, 0xFFCD3CFFu);
					Poly(new[] { s2.x - 3.5f, s2.x + 3.5f, s2.x + 3.5f, s2.x - 3.5f }, new[] { s2.y + 2.5f, s2.y + 2.5f, s2.y + 3.5f, s2.y + 3.5f }, 0xFFCD3CFFu);
					Poly(new[] { s2.x - 3.5f, s2.x - 2.5f, s2.x - 2.5f, s2.x - 3.5f }, new[] { s2.y - 3.5f, s2.y - 3.5f, s2.y + 3.5f, s2.y + 3.5f }, 0xFFCD3CFFu);
					Poly(new[] { s2.x + 2.5f, s2.x + 3.5f, s2.x + 3.5f, s2.x + 2.5f }, new[] { s2.y - 3.5f, s2.y - 3.5f, s2.y + 3.5f, s2.y + 3.5f }, 0xFFCD3CFFu);
				}
			}
	}
	void Blend(int x, int y, uint rgba) {
		if (x < 0 || y < 0 || x >= pw || y >= ph) return;
		int i = (y * pw + x) * 4;
		int a = (int)(rgba & 255);
		for (int k = 0; k < 3; k++) {
			int s = (int)((rgba >> (24 - 8 * k)) & 255);
			pixels[i + k] = (byte)((s * a + pixels[i + k] * (255 - a)) / 255);
		}
	}
	// a convex polygon (CSS px), filled: each pixel whose middle is inside every edge (either winding)
	void Poly(float[] xs, float[] ys, uint rgba) {
		int n = xs.Length;
		float lx = 1e9f, ly = 1e9f, hx = -1e9f, hy = -1e9f;
		for (int i = 0; i < n; i++) { lx = MathF.Min(lx, xs[i]); hx = MathF.Max(hx, xs[i]); ly = MathF.Min(ly, ys[i]); hy = MathF.Max(hy, ys[i]); }
		int x0 = Math.Max(0, (int)MathF.Floor(lx * SS)), x1 = Math.Min(pw - 1, (int)MathF.Ceiling(hx * SS));
		int y0 = Math.Max(0, (int)MathF.Floor(ly * SS)), y1 = Math.Min(ph - 1, (int)MathF.Ceiling(hy * SS));
		for (int py = y0; py <= y1; py++)
			for (int px = x0; px <= x1; px++) {
				float mx = (px + 0.5f) / SS, my = (py + 0.5f) / SS;
				bool pos = false, neg = false;
				for (int i = 0; i < n && !(pos && neg); i++) {
					int j = (i + 1) % n;
					float cr = (xs[j] - xs[i]) * (my - ys[i]) - (ys[j] - ys[i]) * (mx - xs[i]);
					if (cr > 1e-6f) pos = true; else if (cr < -1e-6f) neg = true;
				}
				if (!(pos && neg) && (pos || neg)) Blend(px, py, rgba);
			}
	}
	void Disc(float cx, float cy, float r, uint rgba) {
		int x0 = (int)MathF.Floor((cx - r) * SS), x1 = (int)MathF.Ceiling((cx + r) * SS), y0 = (int)MathF.Floor((cy - r) * SS), y1 = (int)MathF.Ceiling((cy + r) * SS);
		for (int py = y0; py <= y1; py++)
			for (int px = x0; px <= x1; px++) {
				float dx = (px + 0.5f) / SS - cx, dy = (py + 0.5f) / SS - cy;
				if (dx * dx + dy * dy <= r * r) Blend(px, py, rgba);
			}
	}
	void Ring(float cx, float cy, float r, uint rgba) {
		int x0 = (int)MathF.Floor((cx - r - 1) * SS), x1 = (int)MathF.Ceiling((cx + r + 1) * SS), y0 = (int)MathF.Floor((cy - r - 1) * SS), y1 = (int)MathF.Ceiling((cy + r + 1) * SS);
		for (int py = y0; py <= y1; py++)
			for (int px = x0; px <= x1; px++) {
				float dx = (px + 0.5f) / SS - cx, dy = (py + 0.5f) / SS - cy, d = MathF.Sqrt(dx * dx + dy * dy);
				if (MathF.Abs(d - r) <= 0.5f) Blend(px, py, rgba);
			}
	}
}
