// PolyGun (s&box port) - the test bench's card (ui/panel_test.cpp testPanel, reliabilitySection, simpleFeedOffer,
// fitPanel): Wiggle, an energy weapon's charge and heat, the gun's state in a line and what to do about it, what the
// rounds did to it, loading from the muzzle step by step, the details, the speed and slow motion, the reliability test
// (or by hand), the bench's conditions and its keys; the fitting bench's list when attachments are being fitted.
// Pose and animations have their own card (PosePanel).
using Sandbox;
using static PolyGun.sim;

namespace PolyGun;

public sealed class BenchPanel {
	readonly Workshop w;
	public BenchPanel(Workshop w) { this.w = w; }
	Bench B => w.bench;
	Design D => w.doc.design;
	const string DOT = "   \u00b7   ";

	// a bar of blocks for a share (the original's progress bars)
	public static string Bar(double f, int n = 28) {
		int k = (int)Math.Round(Math.Clamp(f, 0, 1) * n);
		return new string('\u2588', k) + new string('\u2591', n - k);
	}

	public void Draw(Im im) {
		var S = B.S;
		if (S == null) return;
		if (B.fitting) { FitPanel(im); return; }
		if (D.attach.on || B.wiggle) { Wiggle(im); return; }   // (0.10.4) an attachment in Wiggle: only its moving parts; (0.10.16) a gun too
		if (D.energy.on) { Energy(im); return; }
		bool batt = inBattery(S);
		var mag = seatedMag(S);   // removable (latched) or built in

		string ch = cheatsOn(S);
		if (!empty(ch)) { im.Warn("Cheats on: " + ch); im.Tip("Not realistic: switch them off in Settings > Cheats."); }
		// ---- the state of the gun, in one line, then what to do about it
		if (S.malf != Malf.None) im.Bad("Jammed: " + malfName(S.malf));
		else if (!B.running) im.Muted("Paused");
		else if (hasCylinder(S)) {   // a revolver: what's left in the cylinder
			if (cylinderLive(S) > 0) im.Accent("Ready");
			else im.Warn("Cylinder empty: reload (R)");
		}
		else if (batt && S.chambered) im.Accent("Ready");
		else if (batt && S.spent) im.Warn("Empty case in the chamber");
		else if (batt) im.Warn("Chamber empty");
		else im.Heading("Action open");
		if (S.malf != Malf.None) im.Muted(malfAdvice(S.malf));
		if (S.malf != Malf.None && SimpleFeedOffer(im, S.malf)) w.Restart();
		string line = S.shots + (S.shots == 1 ? " shot" : " shots");
		if (S.magTmpl != null) line += mag != null ? DOT + "magazine " + mag.rounds + "/" + S.magTmpl.magCap : DOT + "no magazine";
		else if (mag != null && mag.d != null) line += DOT + "magazine " + mag.rounds + "/" + mag.d.magCap + " (built in)";
		else if (hasCylinder(S)) line += DOT + "cylinder " + cylinderLive(S) + "/" + S.cyl.Count;
		else if (S.feedMode == "internal") line += DOT + S.rounds + " left";
		if (S.hasFace && S.magTmpl == null && !hasCylinder(S)) line += DOT + looseRounds(S) + " on the bench";
		var br = S.design.breech;
		if (!S.strikerIgnition && br.openBolt)    // an open bolt: held back on the sear, or running
			line += DOT + (S.searHeld ? "bolt held open on the sear" : S.boltFree ? "bolt running" : "bolt closed (rack it to cock)");
		else if (!S.strikerIgnition && br.cockAt > 0)  // the built-in hammer or striker
			line += DOT + (br.hammer == "hammer" ? "hammer " : "striker ") + (S.cocked ? "cocked" : "down");
		if (S.held) line += DOT + "held open (K releases)";
		im.Muted(line);
		if (S.barrelC > 60 || S.barrelRuined) {   // heat (0.9.24): the barrel's temperature once it's warm
			string t = sprintf("Barrel %.0f\u00b0C", S.barrelC) + (S.barrelRuined ? ": ruined (shots go wide and slow)" : S.barrelC > heat.FAILS ? ": too hot, rounds misfire"
				: S.barrelC > heat.HOT ? ": hot, shots wander" : "");
			if (S.barrelRuined || S.barrelC > heat.FAILS) im.Bad(t); else if (S.barrelC > heat.HOT) im.Warn(t); else im.Muted(t);
			if (S.barrelC > 60 && im.SmallButton("Cool the barrel")) S.barrelC = heat.AMBIENT;
		}
		// (0.10.31) what the rounds have done to it: broken, a bullet in the bore, a case stuck, fouling
		if (!empty(S.wrecked)) {
			im.Bad("It broke: " + malfName((Malf)S.wreckMalf));
			im.Text(S.wrecked);
			im.Muted(malfAdvice((Malf)S.wreckMalf));
			if (im.Button("Start the test again with a new one", null, false, true)) w.Restart();
		} else {
			if (S.boreBlocked) {
				im.Bad("A bullet is stuck in the bore (a squib): the next shot bursts the barrel.");
				if (im.SmallButton("Drive it out with a rod")) { ammo.clearBore(S); w.Toast("Bore clear."); }
			}
			if (S.spent && (S.stuckWhy != 0 || S.caseStuck > 0)) {
				im.Warn("A case is stuck in the chamber: the extractor tore off its rim.");
				if (im.SmallButton("Prise it out")) { ammo.knockOut(S); w.Toast("Case out."); }
			}
			string st = ammo.state(S);
			if (!empty(st)) {
				if (S.fouling > 20) im.Warn(st); else im.Muted(st);
				if (S.fouling >= 1 && im.SmallButton("Clean it")) { ammo.clean(S); w.Toast("Cleaned."); }
			}
		}
		if (muzzle.anyMuzzle(S)) Muzzle(im, S);

		// ---- more numbers for those who want them
		for (int gi = 0; gi < S.gas.Count; gi++)   // what the gas gave its piston on the last shot
			if (S.gas[gi].impulse > 0) {
				var P = S.gas[gi].P;
				double m = P != null ? (P.root != null ? P.root.m : P.m) : 0;
				im.Muted(sprintf("%s: %.2f N s last shot%s", S.gas.Count > 1 ? "Gas port " + (gi + 1) : "Gas", S.gas[gi].impulse, m > 0 ? sprintf(" (about %.1f m/s to the piston)", S.gas[gi].impulse / m) : ""));
			}
		if (im.Section("Details")) {
			im.Check("Travel graph", ref w.showTrace, "How far each main moving part is from where it was drawn, over the last moments (the original's Statistics: Engineering).");
			if (S.shots > 0) {
				im.Text(sprintf("Felt recoil  %.2f N s", S.recoilImpulse));
				im.Tip("What the frame (your hands) took from the last shot: the push from the moving parts, springs and stops.\nSofter springs, heavier slides and buffers spread it out.");
			}
			int jams = jamCount(S);
			if (jams > 0) {
				im.Text("Jams so far  " + jams);
				string tip = "";
				for (int m = 1; m < (int)Malf.Count; m++) if (S.malfCount[m] > 0) tip += malfName((Malf)m) + ": " + S.malfCount[m] + "\n";
				im.Tip(tip);
			}
			foreach (var J in S.joints) {
				if ((J.type == JT.Lug || J.type == JT.AutoLug) && J.A?.d != null) im.Text("Lugs (" + J.A.d.name + ")  " + (J.engaged ? "locked" : "unlocked"));
				if (J.type == JT.Latch && J.A?.d != null) im.Text("Catch (" + J.A.d.name + ")  " + (J.state == LatchState.Hold ? "holding" : J.state == LatchState.Armed ? "armed" : "released"));
			}
			foreach (var b in S.bodies) {
				if (!Bench.MainPart(b)) continue;
				im.Text(b.d.name + sprintf("   %.1f mm", (b.x - b.x0) * 1000));
			}
			im.Muted(sprintf("Simulated time %.1f ms", S.t * 1000));
		}

		// ---- how fast it runs, and the slow motion after each shot
		if (im.Section("Speed")) {
			float[] sp = { 1, 0.5f, 0.25f, 0.1f };
			int bi = 0;
			for (int i = 0; i < 4; i++) if (Math.Abs(B.benchSpeed - sp[i]) < 1e-4f) bi = i;
			if (im.Combo("Speed", ref bi, new[] { "Real time", "Half speed", "Quarter speed", "One tenth" }, "How fast the bench runs between shots. The simulation is the same at any speed.")) B.benchSpeed = sp[bi];
			im.Check("Slow motion on shots", ref B.slowOnShot, "Slows right down for a moment after every shot, so you can watch the action cycle.");
			if (B.slowOnShot) {
				float[] ss = { 0.25f, 0.1f, 0.05f, 0.02f, 0.01f };
				int si = 3;
				for (int i = 0; i < 5; i++) if (Math.Abs(B.slowSpeed - ss[i]) < 1e-4f) si = i;
				if (im.Combo("How slow", ref si, new[] { "1/4", "1/10", "1/20", "1/50", "1/100" })) B.slowSpeed = ss[si];
				double win = B.slowWindowMs;
				if (im.Num("For how long", ref win, 5, "%.0f ms", "Of simulated time after the shot.", 20, 400)) B.slowWindowMs = (float)win;
			}
		}

		Reliability(im);

		// ---- bench conditions and the controls, folded away
		if (im.Section("Bench", false)) {
			double hd = B.handN;
			if (im.Num("Hand strength", ref hd, 5, "%.0f N", "How hard your hand can push and pull when you work the action. A test condition, like a weak or strong shooter.", 20, 600)) B.handN = (float)hd;
			if (S.magTmpl == null && mag != null) { if (im.Button("Top up the magazine")) B.TopUp(); }
			if (S.magTmpl != null) {
				im.BeginRow("mags");
				if (im.Button("Hold to release magazine", "The magazine release, pressed for a moment (M holds it).")) B.releaseBtn = 0.3f;
				if (im.Button("New magazine")) B.SpareMag(D);
				im.EndRow();
				if (im.Button("Top up magazines", "Fills every magazine, in the gun and on the bench.\nTo load one round at a time, drag a loose round onto the top of a magazine that's out of the gun.")) B.TopUp();
			}
			if (S.hasFace && im.Button("Put a round on the bench")) B.SpawnRound(D);
		}
		if (im.Section("Controls", false)) {
			im.Muted("Left-drag any moving part to work it by hand: rack slides, work bolts, pull magazines, pick up rounds.");
			im.Muted("Drag a bolt handle to lift and pull it in one motion.");
			im.Text("Space  fire          M  magazine release");
			im.Text("R  quick reload          N  new magazine");
			im.Text("L  loose round          P  pause");
			im.Text("Backspace  restart          1-4  your controls");
			im.Text("T  top up magazines          K  slide catch");
			im.Text("J  selector          B  work the action");
			im.Muted("Drag a loose round onto the top of a magazine that's out of the gun to load it.\nSpent cases are cleared after 10 seconds, and empty magazines left alone after 30.");
			im.Muted("Rebind keys in Settings > Controls.");
		}
	}

	// ---------------------------------------------------------------- Wiggle
	void Wiggle(Im im) {
		im.Heading("Wiggle");
		if (D.attach.on) {
			im.Muted("Drag any part: it moves as its pins, slots and springs allow, the way a folding bipod or a flip-up sight would.");
			im.Muted("Fitted on a gun it rides as one piece.");
		} else {
			im.Muted("Drag any part: it moves as its pins, slots and springs allow. Rack the slide, swing a lever, push the trigger.");
			im.Muted("It's empty here and nothing fires: the Test bench is for loading and firing.");
		}
		if (im.Button("Put it back as drawn", null, false, true)) w.Restart();
		if (im.Button("Back to designing it", null, true, true)) w.SetMode(Mode.Build);
		// (the original's liveCheckCard, "Is it stable?", is the Part tab's: How it moves)
	}

	// ---------------------------------------------------------------- an energy weapon: its charge and battery, nothing of a real gun's
	void Energy(Im im) {
		var e = D.energy;
		var E = B.energy;
		if (E.Melted) im.Bad("Melted: it's broken");
		else if (E.Venting) im.Warn("Overheated: cooling down...");
		else if (E.Swapping) im.Warn("Changing the battery...");
		else if (E.charge < 1) im.Warn(e.power == "battery" ? "Battery flat: change it (R)" : "Recharging...");
		else im.Accent("Ready");
		im.Muted(energyKindName(e.kind) + DOT + E.Shown(D) + " / " + e.shots + " " + (e.kind == "beam" ? "charge" : "shots") + DOT + (e.power == "battery" ? "battery" : "its own power"));
		{   // heat (0.9.24)
			var he = heat.energy(D);
			double hp = E.HeatPct;
			double f = Math.Clamp(hp / Math.Max(100.0, he.meltAt), 0.0, 1.0);
			string t = Bar(f) + "\n" + sprintf("Heat %.0f%%  (cuts out at 100, melts at %.0f)", hp, he.meltAt);
			if (hp < 60) im.Text(t); else if (hp < 100) im.Warn(t); else im.Bad(t);
			if (E.fizzles > 0) im.Muted(E.fizzles + " shot" + (E.fizzles == 1 ? "" : "s") + " fizzled from the heat");
			if ((hp > 1 || E.Melted) && im.Button("Cool it down (a new one if it melted)", null, false, true)) E.Reset(D);
		}
		im.Muted("Space fires it down the range. " + (e.power == "battery" ? "R changes the battery." : "It recharges itself when you stop firing."));
		im.Muted("Take it to the firing range to shoot at targets and NPCs.");
	}

	// ---------------------------------------------------------------- a muzzle loader: what's down each bore, and loading it step by step
	int mlK;
	double mlGr;
	void Muzzle(Im im, Sim S) {
		im.Heading("Muzzle loading");
		int nch = chamberCount(S);
		mlK = Math.Clamp(mlK, 0, nch - 1);
		for (int k = 0; k < nch; k++) if (muzzle.isMuzzle(S, k)) {
			string st = muzzle.state(S, k);
			if (nch > 1) { if (im.Button(sprintf("Barrel %d##mlk%d", k + 1, k), null, mlK == k)) mlK = k; }
			im.Muted(st);
		}
		if (S.handCocked) im.Muted("Hammer " + (S.cocked ? "cocked" : "down (B cocks it)"));
		if (muzzle.busy(S)) {
			var st = S.loading[0];
			im.Text(Bar(Math.Clamp(S.loadT / Math.Max(0.01, st.dur), 0.0, 1.0)) + "\n" + muzzle.doing(S));
			if (S.loading.Count > 1) im.Muted(sprintf("Then %d more step%s.", S.loading.Count - 1, S.loading.Count > 2 ? "s" : ""));
			if (im.SmallButton("Stop loading")) { S.loading.Clear(); S.loadT = 0; }
		}
		if (!muzzle.isMuzzle(S, mlK)) for (int k = 0; k < nch; k++) if (muzzle.isMuzzle(S, k)) { mlK = k; break; }
		if (im.Button("Load it  (R)", sprintf("Every step in order: powder, ball, ram, cap%s.", S.handCocked ? ", cock" : ""), true, true)) {
			if (muzzle.reload(S) >= 0) B.running = true; else w.Toast("It's loaded, capped and cocked.");
		}
		im.Muted("Or one step at a time (mistakes included):");
		BodyDef bb = null;
		string id = mlK == 0 ? S.design.breech.chamber : S.design.breech.more[mlK - 1].chamber;
		foreach (var b in S.design.bodies) if (b.id == id) bb = b;
		if (bb != null && mlGr <= 0) mlGr = muzzle.grains(bb.barrel, muzzle.boreLength(bb));
		void Step(string label, int kind, string tip, double gr = 0) {
			if (im.Button(label, tip)) { muzzle.queue(S, kind, mlK, gr); B.running = true; }
		}
		im.Num("Powder###mlgr", ref mlGr, 0.5, "%.0f gr", null, 0, 1e5);
		im.BeginRow("ml1");
		Step("Pour powder", muzzle.Powder, "Down the bore. Poured on top of a ball it sits above it: the ball won't go anywhere.", mlGr);
		Step("Ball", muzzle.Ball, "Start a ball down the bore (with its patch if it takes one). It has to be rammed home onto the powder.");
		Step("Paper cartridge", muzzle.Paper, "Bite it open, pour the powder, ball and paper in after it. Still to be rammed.");
		Step("Ram", muzzle.Ram, "The ramrod pushes the ball down onto the powder. Fired with a gap, the barrel can bulge.");
		im.EndRow();
		im.BeginRow("ml2");
		Step("Cap", muzzle.Cap, "A percussion cap on the nipple. Without one the hammer just clicks.");
		if (S.handCocked) Step("Cock", muzzle.Cock, "Draw the hammer back (B).");
		Step("Pull the ball", muzzle.PullBall, "Screw a ball puller into a ball stuck down a dry bore and draw everything out (slow).");
		im.EndRow();
		if (S.barrelRuined) im.Bad("The barrel is ruined. Backspace restarts the test with a new one.");
	}

	// ---------------------------------------------------------------- (0.10.15) a feeding jam on a gun with realistic feeding: offer the simple way
	bool SimpleFeedOffer(Im im, Malf m) {
		if (!D.breech.physicalFeed) return false;
		if (m != Malf.FailureToFeed && m != Malf.DoubleFeed && m != Malf.FailureToEject && m != Malf.Stovepipe) return false;
		bool r = im.Button("Use simple feeding for this gun", "Rounds go straight from the magazine into the chamber once the action opens far enough,\n" +
			"and empty cases are thrown out: no lips, ramp, extractor or ejector to get right.\n" +
			"Operation tab > Rounds and cases > Feeding switches it back to Realistic.");
		if (r) { D.breech.physicalFeed = false; w.doc.Commit(w.sel); w.Toast("Simple feeding: rounds go straight in. (Operation tab > Feeding)"); }
		return r;
	}

	// ---------------------------------------------------------------- the reliability test: shoots the design many times with real-world variation and counts the jams
	void Reliability(Im im) {
		var REL = B.rel;
		im.Heading("Reliability test");
		int[] counts = { 25, 50, 100, 200 };
		if (REL.running) {
			im.Text(Bar(REL.target > 0 ? (double)REL.done / REL.target : 0) + "\n" + REL.done + " of " + REL.target + " rounds");
			im.BeginRow("relrun");
			if (im.Button("Stop")) REL.Stop();
			im.Muted("Shooting in the background...");
			im.EndRow();
			return;
		}
		int ci = 1;
		for (int i = 0; i < 4; i++) if (REL.rounds == counts[i]) ci = i;
		if (im.Combo("Rounds###relcount", ref ci, new[] { "25 rounds", "50 rounds", "100 rounds", "200 rounds" })) REL.rounds = counts[ci];
		if (im.Button("Run reliability test", "Fires the design over and over with the differences real shooting has: ammunition a little hot\n" +
			"or weak, a clean or dirty action, a firm or loose grip. Every jam is cleared the way you would\n" +
			"(rack it, pick out the stuck case) and counted. Runs in the background; your test bench stays live.", false, true)) REL.Start(D);
		// or by hand: for actions the automatic test can't work (a lever, a falling block, anything unusual)
		if (REL.recording) {
			im.Text(Bar((double)REL.recFired / Math.Max(1, REL.recTarget)) + "\n" + sprintf("Recording by hand: %d of %d shots, %d jam%s", REL.recFired, REL.recTarget, REL.recJams, REL.recJams == 1 ? "" : "s"));
			im.BeginRow("handrec");
			if (im.Button("Done: use these shots")) REL.RecordStop(true, D.name, w.Toast);
			if (im.Button("Cancel###handrec")) REL.RecordStop(false, D.name, w.Toast);
			im.EndRow();
		} else if (im.Button("Test it by hand", "For a gun the automatic test can't work, or to test it your own way: shoot it on the bench yourself.\n" +
			"Load, fire, work the action and clear jams by hand; every shot, dry click and jam is counted.\n" +
			"After the number of rounds chosen above (or when you press Done), your shots stand as the test's result.", false, true)) REL.RecordStart(w.Toast);
		if (!REL.have) { im.Muted("Shoots this design many times and tells you how often it jams, and why."); return; }
		var R = REL.report;
		im.Text(sprintf("%s: %d rounds fired%s", REL.designName, R.fired, R.manual ? " (action worked by hand)" : ""));
		if (!empty(R.cheats)) im.Warn("CHEATS ON (" + R.cheats + "): not the gun's own result.");
		if (R.jams == 0) im.Accent("No jams.");
		else {
			string t = sprintf("%d jam%s: %.1f%% of rounds, about one every %.0f", R.jams, R.jams == 1 ? "" : "s", R.jamRate(), R.mrbf());
			if (R.jamRate() < 2) im.Warn(t); else im.Bad(t);
		}
		for (int m = 1; m < (int)Malf.Count; m++) {
			if (R.byType[m] == 0) continue;
			im.Text("\u2022 " + malfName((Malf)m) + ": " + R.byType[m]);
			im.Tip(malfAdvice((Malf)m));
		}
		if (!empty(R.note)) im.Bad(R.note);
		foreach (var m in new[] { Malf.FailureToFeed, Malf.DoubleFeed, Malf.FailureToEject, Malf.Stovepipe })
			if (R.byType[(int)m] > 0 && empty(R.cheats)) { if (SimpleFeedOffer(im, m)) REL.have = false; break; }
		if (R.events.Count > 0 && im.Section("When they happened", false)) {
			for (int i = 0; i < R.events.Count && i < 40; i++) {
				var e = R.events[i];
				int pc = (int)Math.Round((e.power - 1) * 100, MidpointRounding.AwayFromZero);
				im.Text(sprintf("after %3d: %s  (round %+d%%, %s grip)", e.shot, malfName(e.malf), pc, e.limp < 0.08 ? "firm" : e.limp < 0.17 ? "average" : "loose"));
			}
		}
		if (R.jams > 0) im.Muted("Hover a jam type for what usually causes it.");
	}

	// ---------------------------------------------------------------- the fitting bench's list (fitPanel)
	void FitPanel(Im im) {
		var F = w.fitBench;
		var items = B.fitItems;
		im.Heading("Attachments");
		im.Muted("Pick one, then click a rail's slot or a matching point on the gun (Shift-click to fit another the same). Right-click stops.");
		var fl = FitBench.Files();
		if (fl.Count == 0) im.Muted("Your Attachments folder is empty: make one in the designer with New > A new attachment.");
		foreach (var f in fl) {
			string tip = null;
			if (F.pick != f && FitBench.Load(f, out var hd))
				tip = sprintf("%s\nMounts on: %s%s\n%.0f g", attachJobName(hd.attach.job), hd.attach.mount, hd.attach.mount == "Picatinny" ? sprintf(" (%.0f mm of rail)", hd.attach.clamp) : "", FitBench.Mass(hd));
			if (im.Selectable(f + "##att", F.pick == f, tip)) {
				if (F.pick == f) F.pick = "";
				else if (!FitBench.Load(f, out var d)) w.Toast("Couldn't read " + f + ".");
				else if (d.attach.job == "tripod") w.Toast("Tripods aren't fitted to the gun: on the range, set one down (U) and put the gun on it (F).");
				else { F.pick = f; F.pickD = d; }
			}
		}
		im.Heading("On this gun");
		if (items.Count == 0) im.Muted("Nothing yet.");
		double total = 0;
		for (int k = 0; k < items.Count; k++) {
			var it = items[k];
			total += FitBench.Mass(it.att);
			string job = it.att.attach.job;
			bool sw = job == "light" || job == "laser" || job == "bipod" || (job == "optic" && it.att.attach.optic.lit);
			if (sw) {   // what can be switched: on or off as it goes to the range
				bool on = it.on;
				if (im.Check((job == "bipod" ? "Legs down" : job == "optic" ? "Lit" : "On") + "###on" + k, ref on,
					job == "bipod" ? "Legs down (ticked) or folded." : job == "optic" ? "Its reticle lit, or not." : "Switched on, or off.")) it.on = on;
			}
			if (im.Selectable(it.att.name + "##fit" + k, F.sel == k, FitBench.SiteLabel(D, items, it.site))) F.sel = F.sel == k ? -1 : k;
		}
		if (items.Count > 0) im.Muted(sprintf("Together they weigh %.0f g.", total));
		if (F.sel >= 0 && F.sel < items.Count) {
			var it = items[F.sel];
			im.Muted(FitBench.SiteLabel(D, items, it.site));
			fit.Site s = null;
			foreach (var x in fit.sites(D, items)) if (x.key() == it.site) s = x;
			if (s != null && s.rail) {   // slide it along its rail, a slot at a time
				im.BeginRow("slots");
				foreach (int dir in new[] { -1, 1 }) {
					if (!im.Button(dir < 0 ? "< A slot back##fs" : "A slot forward >##fs")) continue;
					double to = fit.snapAlong(s, it.along + dir * mounts.SLOT_PITCH);
					string why = fit.check(D, items, it.att, s, to, F.sel);
					if (Math.Abs(to - it.along) < 1e-6) w.Toast("That's the end of the rail.");
					else if (!empty(why)) w.Toast("It can't go there: " + why + ".");
					else { it.along = to; it.xf = fit.place(it.att, s, to); }
				}
				im.EndRow();
			}
			if (im.Button("Take it off", null, false, true)) {
				int k = F.sel;
				bool carries = false;
				foreach (var o in items) if (o.site.StartsWith("a" + k + ":", StringComparison.Ordinal)) carries = true;
				if (carries) w.Toast("Take off what's mounted on it first.");
				else {
					bool wasMag = items[k].att.attach.job == "magazine";
					items.RemoveAt(k);
					foreach (var o in items) if (o.site.Length > 0 && o.site[0] == 'a') {   // (items on adapters after it shift down one)
						int c = o.site.IndexOf(':');
						if (c > 1 && int.TryParse(o.site.Substring(1, c - 1), out int j) && j > k) o.site = "a" + (j - 1) + o.site.Substring(c);
					}
					F.sel = -1;
					if (wasMag) w.Restart();   // (the gun's own magazine back)
				}
			}
		}
		im.Heading("Loadouts");
		if (empty(F.loadoutName)) F.loadoutName = D.name;
		im.Input("Name###loadname", ref F.loadoutName);
		if (im.Button("Save##load", "Which attachments go where on this gun. The gun's blueprint isn't changed.")) {
			if (FitBench.SaveLoadout(D, items, F.loadoutName)) w.Toast("Saved loadout " + F.loadoutName + " to your Loadouts folder.");
		}
		var lf = FitBench.LoadoutFiles();
		if (lf.Count > 0) {
			int pick = -1;
			var names = new List<string>(lf);
			names.Insert(0, "Load a loadout...");
			int cur = 0;
			if (im.Combo("Loadouts###loads", ref cur, names) && cur > 0) pick = cur - 1;
			if (pick >= 0) {
				string msg = FitBench.LoadLoadout(D, items, lf[pick]);
				if (msg != null) { w.Toast(msg); F.sel = -1; }
			}
		}
		if (im.Button("Done", null, true, true)) { w.LeaveFitting(); B.running = true; }
	}
}
