// Gunsmith3D - reliability test (see reliability.hpp). (reliability.cpp)
using System.Diagnostics;
using static PolyGun.sim;

namespace PolyGun;

public static partial class sim {

	// The plain way to work this gun's action, as hand keys: what the reliability test does, worked out from the parts.
	// The hand takes the part that's worked by hand (or the breech assembly), turns it if it turns about the bore, draws
	// it all the way back, and brings it home (or lets its spring do that); a part hinged to the frame is swung open
	// and shut. Times are a person's pace. Empty when there's nothing to work.
	// Brute force (a cheat): after a shot the action didn't open far enough to take the next round, or it's jammed: an
	// unseen strong hand works it at once, three times as quick as a person (the plain way, autoWorkAction)
	public static void bruteForceTick(Sim S) {
		if (!S.cheatForce || S.BR == null || !S.hasFace) return;
		if (S.fireT != S.cheatShot) { S.cheatShot = S.fireT; S.cheatOpen = 0; S.cheatDone = false; }
		double gap = breechGap(S);
		S.cheatOpen = max(S.cheatOpen, gap);
		if (animPlaying(S) || S.hand.on || S.held) return;
		Body B = S.BR.root != null ? S.BR.root : S.BR;
		BreechDef br = S.design.breech;
		double need = S.physicalFeed ? br.cart.oal + 6 : (S.cheatFeed ? max(2.0, min(br.feed, br.cart.oal * 0.6)) : br.feed) + 2;
		double stroke = B.@fixed ? 0 : L.breechStroke(S, B) * 1000;
		if (stroke > 1) need = min(need, stroke * 0.85);
		bool want = false;
		if (!S.cheatDone && S.t - S.fireT > 0.08 && S.cheatOpen < need) want = true;   // fired, and it stayed shut
		if (S.malf != Malf.None && S.t - S.cheatT > 0.5) want = true;                  // jammed
		if (S.cheatDone && S.t - S.fireT > 0.15 && S.cheatOpen >= need && !S.chambered && S.spent && inBattery(S) && S.t - S.cheatT > 0.5) want = true;   // shut on its case
		if (!want) return;
		S.cheatDone = true; S.cheatT = S.t;
		Animation an = autoWorkAction(S);
		if (an.keys.Count == 0) return;
		double t0 = an.keys[0].t;
		foreach (var k in an.keys) k.t = (k.t - t0) * 0.2;
		S.design.anims["cheat:cycle"] = an;
		playAnim(S, "cheat:cycle");
	}

	public static Animation autoWorkAction(Sim S) {
		var an = new Animation();
		if (S.BR == null || !S.hasFace) return an;
		Body B = S.BR.root != null ? S.BR.root : S.BR;
		BodyDef handleDef = null;
		foreach (var b in S.bodies)
			if (b.d != null && b.d.ctrl == "handle" && !b.@fixed && !b.slice && empty(b.tmpl)) { B = b.root != null ? b.root : b; handleDef = b.d; break; }
		if (B.@fixed || B.d == null) return an;
		BoreLine L0 = boreLine(S);
		var R = new L.Runner(S, B, L0.ok ? L0.dir : new V2(1, 0), L.breechStroke(S, B), B.invIr > 0, null);
		R.findHinge();
		// where the hand takes hold, in the gun's millimetres: a handle's marked point, a bolt's handle, or the part's middle
		V2 grip = new V2(B.x0 * 1000, B.y0 * 1000);
		if (handleDef != null && handleDef.ctrl == "handle") grip = handleDef.ctrlPt;
		else if (B.d.rollOn && B.d.handle > 0) {
			double x0 = 1e9, x1 = -1e9;
			foreach (var p in B.d.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); }
			grip = new V2(x0 + (x1 - x0) * 0.78, centroidOf(B.d).y);
		}
		if (R.hinged) grip = new V2(R.grab0.x * 1000, R.grab0.y * 1000);
		// which hand: the firing hand works a part that turns (its handle sticks out on the firing hand's side); the
		// other hand works the rest
		Design D = S.design;
		bool firing = R.rolling || !D.pose.support.on;
		AnimKey key(double t, V2 at, bool grip_, double turn = -1) {
			var k = new AnimKey(); k.t = t;
			k.firing = D.pose.firing.Clone(); k.support = D.pose.support.Clone();
			HandHold h = firing ? k.firing : k.support;
			h.on = true; h.part = B.d.id; h.at = at; h.angle = 90;
			if (firing) k.gripF = grip_; else k.gripS = grip_;
			k.turn = turn;
			return k;
		}
		double tt = 0.25;   // (t in C++: C# won't have it shadow key's own t)
		if (R.hinged) {   // swung about its pin, out to 80 degrees and back
			V2 at(double deg) {
				double a = R.sign * deg * 3.14159265358979 / 180, c = Math.Cos(a), s = Math.Sin(a);
				V2 d = new V2(grip.x - R.hinge.x * 1000, grip.y - R.hinge.y * 1000);
				return new V2(R.hinge.x * 1000 + c * d.x - s * d.y, R.hinge.y * 1000 + s * d.x + c * d.y);
			}
			an.keys.Add(key(tt, at(0), true));
			foreach (double deg in new[] { 40.0, 80.0 }) an.keys.Add(key(tt += 0.25, at(deg), true));
			an.keys.Add(key(tt += 0.3, at(80), true));
			foreach (double deg in new[] { 40.0, 0.0 }) an.keys.Add(key(tt += 0.25, at(deg), true));
			an.keys.Add(key(tt += 0.15, at(0), false));
			return an;
		}
		double full = (B.rmax - B.rmin) * 180 / 3.14159265358979;
		double turn0 = R.rolling ? 0 : -1, turn1 = R.rolling ? Math.Abs(full) : -1;
		V2 back_ = new V2(grip.x - R.dir.x * (R.stroke * 1000 + 3), grip.y - R.dir.y * (R.stroke * 1000 + 3));   // (back in C++)
		double stroke = max(0.12, (R.stroke + 0.003) / 1.0);   // a brisk hand: about a metre a second, as the reliability test works it
		an.keys.Add(key(tt, grip, true, turn0));
		if (R.rolling) an.keys.Add(key(tt += 0.15, grip, true, turn1));              // lift the handle
		an.keys.Add(key(tt += stroke, back_, true, turn1));                            // draw it back
		if (R.rolling || !L.workedSprung(S, B)) {
			an.keys.Add(key(tt += stroke, new V2(grip.x + R.dir.x * 0.5, grip.y + R.dir.y * 0.5), true, turn1));   // home
			if (R.rolling) an.keys.Add(key(tt += 0.15, new V2(grip.x + R.dir.x * 0.5, grip.y + R.dir.y * 0.5), true, turn0));   // and down
			an.keys.Add(key(tt += 0.1, back(an.keys).firing.on && firing ? back(an.keys).firing.at : back(an.keys).support.at, false));
		} else an.keys.Add(key(tt += 0.08, back_, false));                               // let go: its spring closes it
		return an;
	}

	public static ReliabilityReport runReliability(Design design, ReliabilityOptions o, Action<int> done = null, Func<bool> cancel = null) {
		var R = new ReliabilityReport();
		var rng = new Mt19937(o.seed);
		var power = new L.NormalDist(1.0, o.powerSpread);   // std::normal_distribution<double>
		double uni() => rng.uniform(0.0, 1.0);              // std::uniform_real_distribution<double>(0, 1)
		Design d = design.Clone();
		d.friction *= 1 + o.frictionSpread * uni();  // how dirty the action is, for this run
		var Sp = build(d);
		Sim S = Sp;
		R.cheats = cheatsOn(S);
		if (S.BR == null || !S.hasFace) { R.note = "This design has no breech face, so it can't fire."; return R; }
		Body B = S.BR.root != null ? S.BR.root : S.BR;
		foreach (var b in S.bodies)  // a part marked "worked by hand" (a pump's fore-end, a charging handle) is what the shooter pulls
			if (b.d != null && b.d.ctrl == "handle" && !b.@fixed && !b.slice && empty(b.tmpl)) { B = b.root != null ? b.root : b; break; }
		BoreLine L0 = boreLine(S);
		var run_ = new L.Runner(S, B, L0.ok ? L0.dir : new V2(1, 0), L.breechStroke(S, B), B.invIr > 0, cancel);
		run_.findHinge();
		run_.stall = o.stallSeconds;
		R.manual = run_.rolling || !L.workedSprung(S, B);
		bool cyl = hasCylinder(S);   // a revolving cylinder: the pull turns it; reloading swings it out and fills it
		// loaded by hand: no magazine to feed it (whatever "Feeds from" says: a new gun starts on Magazine), and no
		// built-in counter of rounds
		bool anyMag = S.magTmpl != null;
		foreach (var b in S.bodies) if (b.builtInMag && !b.gone) anyMag = true;
		R.singleLoad = !anyMag && S.feedMode != "internal" && !cyl;
		int counterRounds = S.design.breech.rounds;
		run(S, 0.1);

		bool ml = muzzle.anyMuzzle(S);   // (0.10.2) loaded from the muzzle: powder, ball, ram, cap and cock, all at once here
		void chamberNext() {  // get a round into the chamber the way this gun is loaded
			if (ml) { muzzle.loadNow(S); R.reloads++; return; }
			if (cyl) { if (cylinderLive(S) == 0) { cylinderReload(S); R.reloads++; } return; }
			if (S.magTmpl == null && S.feedMode == "internal" && S.rounds == 0) { S.rounds = max(1, counterRounds); R.reloads++; }   // (a built-in counter: refill it)
			if (R.singleLoad) { run_.open(); run_.loadAll(); run_.close(); return; }
			if (S.magTmpl != null) {
				Body M = seatedMag(S);
				if (M == null || M.rounds == 0) { quickReload(S); R.reloads++; run(S, 0.1); }
			} else { Body M = seatedMag(S); if (M != null && M.rounds == 0) { fillMagazines(S); R.reloads++; } }   // a built-in magazine: fill it in place
			run_.cycle();
		}
		bool clear() {  // open, pick out what's stuck, let it close on a fresh round
			for (int tries = 0; tries < 3; tries++) {
				if (run_.stop()) return false;
				run_.open();
				run_.pickOut(tries > 0);
				if (R.singleLoad) run_.loadAll();
				else if (S.magTmpl != null) { Body M = seatedMag(S); if (M == null || M.rounds == 0) { quickReload(S); R.reloads++; } }
				else { Body M = seatedMag(S); if (M != null && M.rounds == 0) { fillMagazines(S); R.reloads++; } }
				run_.close();
				// (GUNSMITH_RELDEBUG printed each try to stderr in the C++: no environment or console here)
				if (S.malf == Malf.None && inBattery(S)) return true;
			}
			return false;
		}
		// (0.10.31) what the round itself did is counted as it happens (a split case in a bolt action doesn't stop the gun,
		// a pierced primer never does); a stoppage it then causes isn't counted twice
		int[] seen = new int[(int)Malf.Count];
		Malf[] ROUND = { Malf.SplitCase, Malf.CaseRupture, Malf.PiercedPrimer };
		foreach (Malf m in ROUND) seen[(int)m] = S.malfCount[(int)m];
		void @record(Malf m) {
			foreach (Malf q in ROUND) if (m == q) return;
			R.jams++; R.byType[(int)m]++;
			R.events.Add(new ReliabilityEvent(S.shots, m, S.powerScale, S.limp));
		}
		void catchUp() {
			foreach (Malf m in ROUND)
				for (; seen[(int)m] < S.malfCount[(int)m]; seen[(int)m]++) {
					R.jams++; R.byType[(int)m]++;
					R.events.Add(new ReliabilityEvent(S.shots, m, S.powerScale, S.limp));
				}
		}

		int limit = o.rounds * 3 + 10;
		while (S.shots < o.rounds && R.attempts < limit && !run_.stop()) {
			if (!anyChambered(S)) chamberNext();
			else if (ml) muzzle.loadNow(S);   // (a fresh cap after a misfire, the hammer back)
			if (S.malf != Malf.None) {  // jammed while loading
				@record(S.malf);
				if (!clear()) { R.gaveUp = true; R.note = "Stuck after a " + malfName(S.malf) + " that racking didn't clear."; break; }
				continue;
			}
			S.powerScale = clamp(power.next(rng), 0.8, 1.2);
			S.limp = o.limpMax * uni();
			int before = S.shots;
			bool wasChambered = (chamberCount(S) == 1 ? S.chambered : anyChambered(S)) && inBattery(S);
			// pull the drawn trigger if there is one, and press FIRE as the bench does (the built-in hammer listens for it;
			// with a drawn trigger it still waits until that part has actually moved)
			setKey(S, "fire", true);
			S.pressed = true; S.trigger = true;
			run(S, 0.06);
			setKey(S, "fire", false);
			S.pressed = false; S.trigger = false;
			run(S, R.manual ? 0.05 : 0.25);
			if (!R.manual && !inBattery(S) && S.malf == Malf.None) run(S, 0.2);  // give a slow action time to settle or jam
			if (S.cheatForce) {   // (brute force: its unseen hand works the action, given the time to)
				run(S, 0.1);
				for (int w = 0; w < 40 && animPlaying(S); w++) run(S, 0.05);
			}
			R.attempts++;
			catchUp();
			if (!empty(S.wrecked)) {   // (0.10.31) it broke: a burst, a crack
				@record((Malf)S.wreckMalf); R.gaveUp = true; R.note = "Broke: " + S.wrecked;
				break;
			}
			if (S.boreBlocked) {        // a squib: nobody fires another round behind a bullet stuck in the bore
				@record(Malf.Squib); R.gaveUp = true;
				R.note = "A squib: the bullet stopped in the bore. The test stopped there (another shot would burst the barrel).";
				break;
			}
			if (S.shots == before) {
				if (wasChambered) {  // the trigger fell on a chambered round and nothing happened
					@record(S.deadPull || (S.design.breech.openBolt && !S.strikerIgnition && !S.searHeld) ? Malf.FailureToCock : Malf.LightStrike);
					if (!cyl && !ml) run_.cycle();     // work the action to get rid of the dud (a muzzle loader: a fresh cap next time) (a cylinder just turns past it on the next pull)
				} else if (S.malf == Malf.None) {
					chamberNext();
				}
			} else if (!R.manual && !cyl && !ml && S.malf == Malf.None && S.spent && inBattery(S) && !anyChambered(S)) {
				@record(Malf.FailureToEject);   // a self-loader that fired and never opened: the case is still in the chamber
			} else if (R.manual && !cyl && !ml && S.malf == Malf.None && !anyChambered(S)) {  // (another barrel still loaded: fire that first)
				run_.cycle();
			}
			if (S.malf != Malf.None) {
				@record(S.malf);
				if (!clear()) { R.gaveUp = true; R.note = "Stuck after a " + malfName(S.malf) + " that racking didn't clear."; break; }
			}
			if (S.shots > before) run_.lastShot = Stopwatch.GetTimestamp();
			done?.Invoke(S.shots);
		}
		catchUp();
		if (run_.stalled) { R.gaveUp = true; R.note = "Gave up: it couldn't fire and reload in time."; }
		R.fired = S.shots;
		if (R.attempts >= limit && empty(R.note)) R.note = "Stopped: too many trigger pulls without a shot.";
		if (run_.stop() && empty(R.note)) R.note = "Stopped early.";
		return R;
	}
}

file static class L {
	// Does a spring bring the part the hand works home by itself? The breech (a slide, a self-loading bolt): as the build
	// worked out. A separate part worked by hand (a straight pull's bolt body, a pump's fore-end, an operating rod): only a
	// spring from it (or its assembly) to the frame does; one inside the bolt (a striker's) doesn't.
	public static bool workedSprung(Sim S, Body B) {
		Body br = S.BR != null ? (S.BR.root != null ? S.BR.root : S.BR) : null;
		if (B == br) return S.breechSprung;
		foreach (var J in S.joints) {
			if (J.type != JT.Spring) continue;
			Body a = J.A.root != null ? J.A.root : J.A;
			Body b = J.B.root != null ? J.B.root : J.B;
			if ((a == B && (b.@fixed || b == S.world)) || (b == B && (a.@fixed || a == S.world))) return true;
		}
		return false;
	}

	// std::normal_distribution<double> as libstdc++ does it (Marsaglia's polar method, keeping the second number for
	// the next call), drawing from the engine as std::generate_canonical does: the same numbers as the C++ game's.
	public sealed class NormalDist {
		readonly double mean, stddev;
		double saved = 0;
		bool savedAvailable = false;
		public NormalDist(double mean, double stddev) { this.mean = mean; this.stddev = stddev; }
		public double next(Mt19937 g) {
			double ret;
			if (savedAvailable) { savedAvailable = false; ret = saved; }
			else {
				double x, y, r2;
				do {
					x = 2.0 * g.canonical() - 1.0;
					y = 2.0 * g.canonical() - 1.0;
					r2 = x * x + y * y;
				} while (r2 > 1.0 || r2 == 0.0);
				double mult = Math.Sqrt(-2 * Math.Log(r2) / r2);
				saved = x * mult;
				savedAvailable = true;
				ret = y * mult;
			}
			return ret * stddev + mean;
		}
	}

	public sealed class Runner {
		public Sim S;
		public Body B;               // the breech assembly the shooter works
		public V2 dir;               // bore direction (toward the muzzle)
		public double stroke;        // how far the breech can come back (m)
		public bool rolling;         // a turn bolt: lift the handle first
		public Func<bool> cancel;
		// a hinged part (break-open barrels, a tip-up frame): swung open about its pin instead of drawn straight back
		public bool hinged = false;
		public V2 hinge, grab0, grabL;  // the pin (world), and where the hand holds the part (closed position, world; and local)
		public double sign = 1;         // which way it swings open
		public Runner(Sim S, Body B, V2 dir, double stroke, bool rolling, Func<bool> cancel) {
			this.S = S; this.B = B; this.dir = dir; this.stroke = stroke; this.rolling = rolling; this.cancel = cancel;
		}

		public void findHinge() {
			foreach (var J in S.joints) {
				if (J.type != JT.Pin || J.A == null || J.B == null) continue;
				Body a = J.A.root != null ? J.A.root : J.A;
				Body b = J.B.root != null ? J.B.root : J.B;
				Body other = a == B ? b : b == B ? a : null;
				if (other == null || !(other.@fixed || other == S.world)) continue;
				hinge = a == B ? wpt(J.B, J.lb) : wpt(J.A, J.la);
				hinged = true;
				break;
			}
			if (!hinged) return;
			Body hp = null;  // the part marked "worked by hand", where the hand holds it
			foreach (var b in S.bodies) if (b.d != null && b.d.ctrl == "handle" && (b == B || b.root == B)) { hp = b; break; }
			grab0 = hp != null ? new V2(hp.d.ctrlPt.x / 1000, hp.d.ctrlPt.y / 1000) : new V2(B.x, B.y);
			grabL = lpt(B, grab0);
			V2 r = new V2(grab0.x - hinge.x, grab0.y - hinge.y), t = new V2(-r.y, r.x);
			double dir = hp != null ? hp.d.ctrlDir * 3.14159265358979 / 180 : 0;
			sign = t.x * Math.Cos(dir) + t.y * Math.Sin(dir) >= 0 ? 1 : -1;
		}
		public void swing(double to) {  // turn the part about its pin to `to` radians open, at a hand's pace
			S.hand = new Sim.Hand { on = true, b = B, l = grabL, t = wpt(B, grabL) };
			double from = B.a * sign, r = hypot(grab0.x - hinge.x, grab0.y - hinge.y);
			int n = max(1, (int)(Math.Abs(to - from) * r / 1.5 / 0.005));
			for (int k = 1; k <= n; k++) {
				double ph = sign * (from + (to - from) * k / n), c = Math.Cos(ph), s = Math.Sin(ph);
				V2 d = new V2(grab0.x - hinge.x, grab0.y - hinge.y);
				S.hand.t = new V2(hinge.x + c * d.x - s * d.y, hinge.y + s * d.x + c * d.y);
				run(S, 0.005);
				if (stop()) return;
			}
		}

		public double stall = 0;                                  // seconds without a shot before giving up (0: never)
		public long lastShot = Stopwatch.GetTimestamp();          // (std::chrono::steady_clock)
		public bool stalled = false;
		public bool stop() {
			if (cancel != null && cancel()) return true;
			if (stall > 0 && (double)(Stopwatch.GetTimestamp() - lastShot) / Stopwatch.Frequency > stall) stalled = true;
			return stalled;
		}

		// move the hand holding the breech from where it is to `to` at about 1.5 m/s, like a shooter's hand
		public void handMove(V2 to) {
			V2 from = new V2(B.x, B.y);
			if (!S.hand.on || S.hand.b != B) S.hand = new Sim.Hand { on = true, b = B, l = new V2(0, 0), t = from };
			double dist = hypot(to.x - from.x, to.y - from.y);
			int n = max(1, (int)(dist / 1.5 / 0.005));
			for (int k = 1; k <= n; k++) {
				S.hand.t = new V2(from.x + (to.x - from.x) * k / n, from.y + (to.y - from.y) * k / n);
				run(S, 0.005);
				if (stop()) return;
			}
		}
		public V2 home(double ahead) { return new V2(B.x0 + dir.x * ahead, B.y0 + dir.y * ahead); }
		public void open() {  // lift the handle and draw the breech all the way back; the hand keeps hold
			if (hinged) { swing(80 * 3.14159265358979 / 180); run(S, 0.15); return; }  // (as far as it goes: a stop you drew holds it sooner)
			if (rolling) { S.rollHand = new Sim.RollHand(true, B, B.rmax, 0); run(S, 0.15); }
			handMove(home(-(stroke + 0.003)));
			run(S, 0.08);
		}
		public void close() {
			if (hinged) {  // swing it shut and press it home
				swing(-0.01);
				run(S, 0.1);
				S.hand.on = false;
				run(S, 0.2);
				return;
			}
			if (rolling) {
				handMove(home(0.005));
				run(S, 0.15);
				S.rollHand = new Sim.RollHand(true, B, B.rmin, 0); run(S, 0.18);
				S.rollHand.on = false;
			}
			else if (!workedSprung(S, B)) {  // nothing springs it shut (a straight-pull bolt, a sliding breech): push it home
				handMove(home(0.005));
				run(S, 0.1);
			}
			S.hand.on = false;  // a self-loader's spring closes it; a bolt is already home
			run(S, rolling ? 0.05 : 0.35);
		}
		public void cycle() { open(); close(); }
		// pick out anything stuck in the action: rounds or cases loose in it, or hanging on the extractor
		// (hard: also strip the top round off the magazine, for one that has tipped up and wedged)
		public void pickOut(bool hard = false) {
			for (int pass = 0; pass < 3; pass++) {
				Body stuck = null;
				foreach (var b in S.bodies)
					if (b.isRound && !b.gone && (b.rs == RS.Free || b.rs == RS.Clawed || (hard && (b.rs == RS.Presented || b.rs == RS.Tube)))) { stuck = b; break; }
				if (stuck == null) break;
				V2 g = wpt(stuck, new V2(0, 0));
				S.hand = new Sim.Hand { on = true, b = stuck, l = new V2(0, 0), t = new V2(g.x, g.y - 0.03) };
				run(S, 0.02);           // grabbing it takes it out of the action
				stuck.vz = 2.0;         // and it is tossed aside
				S.hand.on = false;
				run(S, 0.05);
			}
			S.hand = new Sim.Hand { on = true, b = B, l = new V2(0, 0), t = new V2(B.x, B.y) };
			ammo.knockOut(S);   // (0.10.31) a case stuck in the chamber (the claw tore off its rim): pried out
		}
		// a round from the box, put into the open action in line with the bore: it drops into place
		public void loadByHand(int chamber = 0) {
			Body r = spawnRound(S, new V2(S.gunBox[0] * 1000 + 30, S.groundY * 1000 - 20));
			if (r == null) return;
			run(S, 0.1);
			Body keep = S.hand.b;
			Sim.Hand held = S.hand;
			V2 grab = wpt(r, new V2(0, 0));
			S.hand = new Sim.Hand { on = true, b = r, l = lpt(r, grab), t = grab };
			for (int k = 1; k <= 40; k++) {
				useChamber(S, chamber);
				BoreLine L = boreLine(S);
				useChamber(S, 0);
				V2 tgt = new V2(L.face.x - L.dir.x * 0.02 - Math.Cos(r.a) * r.headLx, L.face.y - L.dir.y * 0.02);
				S.hand.t = new V2(grab.x + (tgt.x - grab.x) * k / 40, grab.y + (tgt.y - grab.y) * k / 40);
				run(S, 0.01);
			}
			S.hand.on = false;
			run(S, 0.2);
			if (keep == B) {
				if (hinged) { S.hand = held; return; }  // still holding it open
				S.hand = new Sim.Hand { on = true, b = B, l = new V2(0, 0), t = new V2(B.x, B.y) };
			}
		}
		public void loadAll() {  // a round into every empty chamber
			for (int k = 0; k < chamberCount(S); k++) {
				useChamber(S, k);
				bool empty = !S.chambered && !S.spent && !S.inTransit && S.hasFace;
				useChamber(S, 0);
				if (!empty) continue;
				// (0.8.56, the owner's: "always brute force hand loading, so single shots work") the round is pushed
				// home into the open chamber, whatever the action: placing it by hand in front of a sprung slide missed
				// the chamber on every self-loader and the test gave up after one shot
				dropIntoChamber(S, k); run(S, 0.15);
			}
		}
	}

	public static double breechStroke(Sim S, Body B) {
		foreach (var J in S.joints) {
			if (J.type != JT.Track || J.A == null || J.path.Count < 2) continue;
			Body a = J.A.root != null ? J.A.root : J.A;
			if (a != B) continue;
			V2 p0 = wpt(J.B, J.path[0]), p1 = wpt(J.B, back(J.path));
			return hypot(p1.x - p0.x, p1.y - p0.y);
		}
		return S.design.breech.cart.oal / 1000 * 1.4;
	}
}
