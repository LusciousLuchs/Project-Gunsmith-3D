// The test bench (app/bench.cpp, input.cpp, app.cpp): the design run in the physics, the trigger, reloading in the same
// order the original bench tries things, working the action, loose rounds on the bench, and the hand that grabs a part
// or a round and pulls it where the mouse goes.
using Sandbox;

namespace PolyGun;

public sealed class Bench {
	public sim.Sim S;
	public bool running = true;
	public float handN = 250;                // hand strength (N)
	public bool slowOnShot = true;           // a moment of slow motion after each shot, to watch it cycle
	public float slowSpeed = 0.02f, slowWindowMs = 150, benchSpeed = 1;
	public double budgetMs = sim.PHYSICS_BUDGET_MS;   // real time the physics may take a frame (0: no limit, for checks)
	public BenchFx fx;                       // the flash, smoke and thrown cases (none in the checks run outside s&box)
	public int jams, breaks;                 // (for the checks: what the bench said)
	public bool wiggle;                      // Wiggle: only the parts moving on their joints, empty, nothing fires (the Test bench is for that)
	public bool fitting;                     // the fitting bench is open: the gun stands still (FitBench.cs)
	public List<fit.Item> fitItems = new();  // attachments fitted on it: their weight on what carries them, an extended magazine in the gun's place
	public int maxLooseMags = 6;             // (Settings > Test bench in the original)
	public double magLife = 30, caseLife = 10;
	public Action<sim.Event> heard;          // told of everything that happens in the physics (the range fires its bullets on it)
	public readonly List<(double t, List<float> row)> trace = new();   // each main moving part's travel (mm), for the graph
	public readonly RelTest rel = new();     // the reliability test, and the test by hand (RelTest.cs)
	public readonly EnergyBench energy = new();   // an energy weapon's charge, heat and shots (EnergyBench.cs)
	readonly Action<string> toast;
	readonly bool[] ctrlWas = new bool[5];   // magrelease, k1..k4 last frame (a control's animation starts on its press)
	bool catchReleasing;
	public float releaseBtn;                 // the panel's "Hold to release magazine": held for this long (s)
	bool handWaiting, clipWaiting;
	double carry;   // physics time not yet run (less than one step)

	public Bench(Action<string> toast) { this.toast = toast; }

	// ---------------------------------------------------------------- building and running
	public void Build(Design design) {
		Design d = design.Clone();
		fit.applyMagazines(d, fitItems);   // (an extended magazine fitted: in the place of the gun's own)
		foreach (var it in fitItems) {     // attachments fitted on: their weight on the part they ride on (the physics feels it)
			string c = FitBench.Carrier(fitItems, it);
			if (!empty(c) && it.att.attach.job != "tripod" && it.att.attach.job != "magazine") d.addMass.Add((c, FitBench.Mass(it.att)));
		}
		S = sim.build(d);
		S.handStrength = handN;
		running = true;
		handWaiting = clipWaiting = false;
		carry = 0;
		jams = breaks = 0;
		trace.Clear();
		fx?.Clear();
		energy.ClearShots();
		if (wiggle) {   // (0.10.16, the owner's: "why can guns fire in the wiggle mode?") only the parts on their joints: empty, nothing can fire
			S.chambered = false; S.rounds = 0; S.fcgOk = false;
			foreach (var c in S.chambers) c.chambered = false;
			for (int k = 0; k < S.cyl.Count; k++) S.cyl[k] = 0;
			foreach (var b in S.bodies) if (b.isMag || b.builtInMag) b.rounds = 0;
			return;
		}
		if (S.hasFace && S.magTmpl == null && S.feedMode != "internal")   // hand-loaded designs start with ammunition on the bench
			for (int k = 0; k < 5; k++) SpawnRound(design, true);
	}
	public void Clear() { S = null; }

	public void Step(float dt) {
		if (S == null || !running || fitting) return;   // (fitting: the gun stands still)
		bool slow = slowOnShot && S.shots > 0 && (S.t - S.fireT) * 1000 < slowWindowMs;
		double speed = slow ? slowSpeed : benchSpeed;
		// The physics runs in whole steps of sim.H: the part of a step left over carries to the next frame (the editor
		// can draw 1000+ frames a second; at 2% speed after a shot a frame is a fraction of one step, which the
		// original's rounding made none at all: the gun froze mid-cycle)
		double want = carry + Math.Min(dt, 0.05f) * speed;
		int steps = (int)Math.Floor(want / sim.H + 1e-9);
		carry = want - steps * sim.H;
		if (steps > 0) sim.run(S, steps * sim.H, 1200, budgetMs);
		foreach (var n in S.notices) toast(n);   // (the physics failsafe: what it took away or stopped)
		S.notices.Clear();
		for (int i = 0; i < S.pushers.Count; i++) {   // a control held down that doesn't move: say why it might be
			var p = S.pushers[i];
			if (!p.on || p.stuckTold || p.heldT <= 0.35 || p.moved >= 0.0003 || p.key == "fire" || p.b?.d == null) continue;
			p.stuckTold = true;
			S.pushers[i] = p;
			var bd = p.b.d;
			double dir = ((bd.ctrlDir % 360) + 360) % 360;
			toast((empty(bd.name) ? bd.id : bd.name) + sprintf(" is pressed but doesn't move. Its push direction is %.0f degrees; check that it can move that way (the arrow on it in the designer), and that a stop, catch or strong spring isn't holding it.", dir));
		}
		sim.tidy(S, Math.Min(dt, 0.05f), caseLife, magLife, maxLooseMags);   // real seconds: spent cases go after 10 s, magazines left alone after magLife; at most maxLooseMags lie out
		foreach (var e in S.events) { Event(e); heard?.Invoke(e); rel.HandEvent(S, e.kind, S.design.name, toast); }   // (the reliability test, recorded by hand)
		S.events.Clear();
		Sounds.ActionRoll(S);   // (worked by hand: the slide or bolt clacks at the back and home; a turning bolt lifts and locks)
		HandLoad(false);
		ClipLoad(false);
		var row = new List<float>();   // the travel graph
		foreach (var b in S.bodies) if (MainPart(b)) row.Add((float)((b.x - b.x0) * 1000));
		trace.Add((S.t, row));
		double win = Math.Max(0.12, slowWindowMs / 1000.0 * 1.2);
		while (trace.Count > 2 && trace[0].t < S.t - win) trace.RemoveAt(0);
	}
	// moving parts worth graphing (render.cpp mainPart): not magazines, not welded-on pieces, not light controls
	public static bool MainPart(sim.Body b) {
		if (b.@fixed || b.isMag || b.slice || !empty(b.tmpl)) return false;
		if (b.d == null || b.d.ctrl != "none" || b.m < 0.05) return false;
		return b.root == null;
	}

	// what just happened in the physics: sounds, the flash and smoke, and what the bench says about it
	void Event(sim.Event e) {
		var d = S.design;
		var br = d.breech;
		switch (e.kind) {
		case sim.Ev.Bang: {
			int heard = 0;
			float vol = S.squibShot ? 0.22f : 1f;   // a squib only pops
			for (int k = 0; k <= br.more.Count; k++) {   // the shot from each chamber that fired just now
				bool fired = k < S.chambers.Count ? Math.Abs(S.chambers[k].shotT - e.t) < 1e-9 : k == 0;
				if (!fired) continue;
				Sounds.Shot(d, k, (heard > 0 ? 0.7f : 1f) * vol);
				fx?.Shot(d, S, k);
				heard++;
			}
			if (heard == 0) { Sounds.Shot(d, 0, vol); fx?.Shot(d, S, 0); }
			if (S.squibShot) toast("Pop: that one sounded weak. The bullet may have stopped in the bore: don't fire again until it's cleared.");
			break;
		}
		case sim.Ev.Eject:
			if (!S.physicalFeed) fx?.ThrowCase(d, S);   // (no case part: one flies out of the port)
			Sounds.ActionEvent(S);
			break;
		case sim.Ev.EjectLive:
		case sim.Ev.Chambered:
			Sounds.ActionEvent(S);
			break;
		case sim.Ev.ClipOut:
			Sounds.Action(0.03);
			break;
		case sim.Ev.Broke:   // it burst or cracked
			breaks++;
			toast("It broke! " + S.wrecked + " Restart the test (or fix the design) to fire again.");
			fx?.Broke();
			Sounds.Shot(d, 0, 1.4f);
			break;
		case sim.Ev.Malfunction:
			if (S.malf == sim.Malf.None) break;
			jams++;
			toast("Jam: " + sim.malfName(S.malf) + ". Rack the action or pull the stuck round out by hand.");
			Sounds.Click();
			break;
		case sim.Ev.Click: Sounds.Click(); break;
		case sim.Ev.Cap: Sounds.Cap(); break;
		case sim.Ev.Index: Sounds.Click(1.7f); break;   // a cylinder turning
		case sim.Ev.MagLoaded: Sounds.Click(); break;
		}
	}

	// the keys held this frame: the trigger, the magazine release and the player's own controls (1-4)
	public void Keys(Design design, bool fire, bool magRelease, bool k1, bool k2, bool k3, bool k4) {
		if (S == null) return;
		if (wiggle) fire = false;   // (nothing fires while wiggling)
		S.trigger = fire;
		sim.setKey(S, "fire", fire);
		if (design.energy.on) {   // an energy weapon: no cartridge in the physics, the trigger fires its shots
			S.trigger = false; sim.setKey(S, "fire", false);
			energy.Frame(design, Math.Min(Time.Delta, 0.05f), fire);
		}
		// a control with a recorded animation: its key plays the animation (the hand works it) instead of pushing it
		if (releaseBtn > 0) releaseBtn -= Math.Min(Time.Delta, 0.05f);
		bool[] held = { magRelease || releaseBtn > 0, k1, k2, k3, k4 };
		string[] keyName = { "magrelease", "k1", "k2", "k3", "k4" };
		for (int k = 0; k < 5; k++) {
			bool pressed = held[k] && !ctrlWas[k];
			ctrlWas[k] = held[k];
			foreach (var b in design.bodies) {
				if (b.ctrl == "none" || b.key != keyName[k]) continue;
				if (!design.anims.TryGetValue("control:" + b.id, out var an) || an.keys.Count == 0) continue;
				if (pressed && !sim.animPlaying(S)) { S.design.anims = cloneMap(design.anims); sim.playAnim(S, "control:" + b.id); running = true; }
				held[k] = false;   // the hand does it
			}
		}
		// with a real catch button in the design, the key presses the button rather than releasing by magic
		if (sim.hasControl(S, "magrelease")) { sim.setKey(S, "magrelease", held[0]); S.magRelease = false; }
		else S.magRelease = held[0];
		sim.setKey(S, "k1", held[1]); sim.setKey(S, "k2", held[2]); sim.setKey(S, "k3", held[3]); sim.setKey(S, "k4", held[4]);
		S.handStrength = handN;
	}
	public void FirePressed() { if (S == null || wiggle) return; running = true; S.trigger = true; S.pressed = true; }

	// ---------------------------------------------------------------- K and J (input.cpp slideCatchKey, turnSelector)
	// The slide release: a drawn lever bound to it is pressed, else the built-in hold-open lets go; pressed with the slide
	// forward, it pushes the catch up so the slide stays back when you pull it
	public void SlideCatch(bool down, bool pressed) {
		if (S == null) return;
		if (sim.hasControl(S, "sliderelease")) { sim.setKey(S, "sliderelease", down); S.slideRelease = false; return; }
		if (pressed) {
			catchReleasing = S.held;   // (this press began with the slide held open: it lets it go)
			if (!S.held) {
				if (!S.design.breech.holdOpen) toast("This gun has no bolt catch to lock it back (Operation tab > Bolt catch).");
				else { S.lockAsk = 4.0; S.releaseAsk = 0; if (sim.breechGap(S) < sim.holdPoint(S.design.breech)) toast("Catch up: pull the slide back and it stays there."); }
			}
		}
		if (!down) catchReleasing = false;
		S.slideRelease = down && catchReleasing;
	}
	// The selector: a drawn lever bound to it is pushed, else each press turns the built-in one to its next position (it
	// stays where you put it: the design keeps it)
	public void Selector(Design design, bool held, bool pressed) {
		if (S == null) return;
		if (sim.hasControl(S, "selector")) { sim.setKey(S, "selector", held); return; }   // (the masochist's drawn lever)
		if (!pressed) return;
		string m = nextSelector(S.design.breech);
		if (empty(m)) { toast(hasFireControl(S.design) ? "This gun has no selector (tick its positions on the fire control group part)." : "This gun has no fire control group."); return; }
		S.design.breech.fireMode = m; S.design.breech.autoFire = m == "auto";
		design.breech.fireMode = m; design.breech.autoFire = m == "auto";   // (it stays where you put it)
		toast("Selector: " + (m == "safe" ? "Safe" : m == "semi" ? "Semi" : m == "burst" ? "Burst" : "Auto"));
	}

	// ---------------------------------------------------------------- T and N (app.cpp topUpMagazines, spawnSpareMag)
	public void TopUp() {
		if (S == null || sim.seatedMag(S) == null) { toast("This design has no magazine."); return; }
		int n = sim.fillMagazines(S);
		toast(n > 0 ? sprintf("Topped up the magazines (%d round%s).", n, n == 1 ? "" : "s") : "The magazines are already full.");
	}
	public void SpareMag(Design design) {
		if (S == null || S.magTmpl == null) { toast("This design has no removable magazine to swap."); return; }
		var J = sim.magwell(S);
		V2 ex = new V2(0, 0);
		if (J != null) { V2 w = sim.wpt(J.B, J.path[^1]); ex = new V2(w.x * 1000, w.y * 1000); }
		V2 c = centroidOf(S.magTmpl);
		double ymax = -1e9;
		foreach (var p in outlineOf(S.magTmpl)) ymax = Math.Max(ymax, p.y);
		double drop = groundLevelMM(design) - ymax - 1.5;
		int n = sim.looseMagazines(S);
		if (sim.spawnMagazine(S, new V2(ex.x + 70 + 45 * (n % 5), c.y + drop), false) == null) { toast("No room for another magazine on the bench."); return; }
		running = true;
		if (n >= maxLooseMags) {   // over the limit: the oldest one lying out goes now
			sim.tidy(S, 0, 1e9, 1e9, maxLooseMags);
			toast(sprintf("At most %d magazines lie out at once: the oldest was cleared away (Settings > Test bench).", maxLooseMags));
		}
	}

	// ---------------------------------------------------------------- R: reload, in the original bench's order
	public void Reload(Design design) {
		if (S == null) return;
		if (wiggle) { toast("Wiggle is only for moving parts: the Test bench loads and fires it."); return; }
		if (design.energy.on) {   // an energy weapon: a fresh battery (or nothing to do)
			if (energy.Swap(design)) toast("Changing the battery.");
			else toast("Its power is inside: it recharges itself when you stop firing.");
			return;
		}
		if (muzzle.anyMuzzle(S)) {   // loaded from the muzzle: step by step
			if (muzzle.busy(S)) toast("Still loading: " + muzzle.doing(S));
			else if (muzzle.reload(S) >= 0) { running = true; toast("Loading: powder, ball, ram, cap. Watch the steps in the Muzzle loading card."); }
			else toast("It's loaded, capped and cocked.");
			return;
		}
		if (sim.animPlaying(S)) return;
		sim.Body m = sim.seatedMag(S);
		bool empty = !S.chambered && (m == null || m.rounds == 0);
		S.design.anims = cloneMap(design.anims);
		if ((empty && sim.playAnim(S, "reload_empty")) || sim.playAnim(S, "reload")) { running = true; toast("Reloading (your animation)."); return; }
		if (sim.clipMagazine(S) != null) {   // a stripper-clip reload made on the spot
			Animation q = quickClipReload(design, S);
			if (q.keys.Count > 0) {
				S.design.anims["auto:clip"] = q;
				if (sim.playAnim(S, "auto:clip")) { running = true; toast("Loading a stripper clip."); return; }
			}
		}
		if (ClipLoad(true)) return;
		if (sim.magwell(S) != null) { sim.quickReload(S); toast("Reloaded."); return; }
		int n = sim.fillMagazines(S);
		if (n > 0) { toast(n == 1 ? "One round in." : $"{n} rounds in."); return; }
		if (HandLoad(true)) return;
		toast("It's full.");
	}

	// Loaded by hand (no magazine): a round into every open, empty chamber; a shut gun with nothing in it is loaded
	// straight away; one shut on a case is worked open first and loaded as soon as it's open
	bool HandLoad(bool press) {
		if (S == null) { handWaiting = false; return false; }
		if (!press && !handWaiting) return false;
		if (sim.magwell(S) != null || sim.seatedMag(S) != null) { handWaiting = false; return false; }
		foreach (var b in S.bodies) if (b.builtInMag && !b.gone) { handWaiting = false; return false; }
		int n = 0;
		for (int k = 0; k < sim.chamberCount(S); k++) { sim.useChamber(S, k); if (sim.handLoad(S)) n++; }
		sim.useChamber(S, 0);
		if (n > 0) { handWaiting = false; toast(n == 1 ? "One round in." : $"{n} rounds in."); return true; }
		if (!press) { if (!sim.animPlaying(S) && !S.hand.on) handWaiting = false; return false; }
		if (sim.chamberedCount(S) >= sim.chamberCount(S)) return false;
		if (!S.spent && !S.inTransit && sim.inBattery(S) && !sim.hasCylinder(S)) {   // shut and empty: pushed straight in
			S.chambered = true; S.gripped = false;
			toast("One round in (loaded by hand).");
			return true;
		}
		handWaiting = true;   // a case in it: work the action, the round goes in once it's open
		WorkAction(S.design);
		toast("Loading by hand: working the action.");
		return true;
	}

	// a clip's worth pushed in through the open action (opened first if it's shut)
	bool ClipLoad(bool press) {
		if (S == null) { clipWaiting = false; return false; }
		if (!press && !clipWaiting) return false;
		if (S.clipSeated) { clipWaiting = false; return press; }   // (one going in now)
		if (sim.clipMagazine(S) == null) { clipWaiting = false; return false; }
		int n = sim.benchStrip(S);
		if (n > 0) { clipWaiting = false; running = true; toast(n == 1 ? "A clip: one round in." : $"A clip in its guides: {n} rounds pushed down into the magazine."); return true; }
		if (!press) { if (!sim.animPlaying(S) && !S.hand.on) clipWaiting = false; return false; }
		clipWaiting = true;   // shut: worked open, the clip goes in while it's open, and it closes on the top round
		WorkAction(S.design);
		toast("Loading a clip: working the action.");
		return true;
	}

	// ---------------------------------------------------------------- B: work the action
	// your recorded animation, or the plain way worked out from the parts (what the reliability test does)
	public void WorkAction(Design design) {
		if (S == null || sim.animPlaying(S)) return;
		if (wiggle) { toast("Wiggle is only for moving parts: the Test bench loads and fires it."); return; }
		if (S.handCocked) {   // a muzzle loader: the action is the thumb drawing the hammer back
			if (S.cocked) toast("The hammer's already back.");
			else { muzzle.cock(S); toast("Hammer cocked."); }
			return;
		}
		if (ammo.knockOut(S)) toast("The case was stuck in the chamber: you prised it out.");
		if (!ReferenceEquals(design, S.design)) S.design.anims = cloneMap(design.anims);
		if (sim.playAnim(S, "work_action")) { running = true; toast("Working the action (your animation)."); return; }
		Animation a = sim.autoWorkAction(S);
		if (a.keys.Count == 0) { toast("Nothing to work: this gun has no moving breech."); return; }
		S.design.anims["auto:work_action"] = a;
		sim.playAnim(S, "auto:work_action");
		running = true;
	}

	public void Inspect(Design design) {
		if (S == null) return;
		S.design.anims = cloneMap(design.anims);
		if (sim.playAnim(S, "inspect")) { running = true; toast("Inspecting (your animation)."); }
		else toast("No inspect animation yet: make one in Pose > Animations. On the range, I looks the gun over anyway.");
	}

	// ---------------------------------------------------------------- loose rounds and spare magazines
	public void SpawnRound(Design design, bool quiet = false) {
		if (!quiet && wiggle) { toast("Wiggle is only for moving parts: the Test bench loads and fires it."); return; }
		if (S == null || !S.hasFace) { toast("Set a breech face first: rounds load in front of it."); return; }
		Cartridge c = design.breech.cart;
		V2 f = sim.designToWorld(S, design.breech.breech, design.breech.face);
		double ground = groundLevelMM(design), y = ground - c.headDia() / 2 - 0.5;
		for (int k = 0; k < 40; k++) {   // the first empty spot in a row on the baseplate, under the breech face and outwards
			int slot = (k % 2 != 0 ? -1 : 1) * ((k + 1) / 2);
			V2 head = new V2(f.x - c.oal * 0.3 + slot * (c.oal + 6), y);
			bool taken = false;
			foreach (var b in S.bodies) {
				if (!b.isRound || b.gone) continue;
				V2 h = sim.wpt(b, new V2(b.headLx, 0));
				if (Math.Abs(h.x * 1000 - head.x) < c.oal * 0.8 && Math.Abs(h.y * 1000 - head.y) < c.headDia() * 2) { taken = true; break; }
			}
			if (taken) continue;
			if (sim.spawnRound(S, head) != null) { if (!quiet) toast($"Round on the bench ({sim.looseRounds(S)} there now)."); }
			else toast("The bench is full. Restart to clear it.");
			return;
		}
		toast("No room left on the bench. Pick some rounds up or restart.");
	}

	// ---------------------------------------------------------------- the hand
	public bool Holding => S != null && S.hand.on;
	public void Grab(sim.Body b, V2 atMM) {
		if (S == null || b == null) return;
		running = true;
		V2 w = new V2(atMM.x / 1000, atMM.y / 1000);
		S.hand.on = true; S.hand.b = b; S.hand.l = sim.lpt(b, w); S.hand.t = w; S.hand.zSet = false;
	}
	public void Pull(V2 toMM) { if (Holding) S.hand.t = new V2(toMM.x / 1000, toMM.y / 1000); }
	public void Across(double dzMM) {   // the wheel or Shift-drag while holding: moves it across the gun
		if (!Holding) return;
		if (!S.hand.zSet) { S.hand.zSet = true; S.hand.tz = S.hand.b.z; }
		S.hand.tz += dzMM / 1000;
	}
	public void LetGo() { if (S == null) return; S.hand.on = false; S.hand.zSet = false; S.rollHand.on = false; }
	public V2 HandFrom => S != null && S.hand.on ? sim.wpt(S.hand.b, S.hand.l) : new V2(0, 0);
}
