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
	readonly Action<string> toast;
	bool handWaiting, clipWaiting;
	double carry;   // physics time not yet run (less than one step)

	public Bench(Action<string> toast) { this.toast = toast; }

	// ---------------------------------------------------------------- building and running
	public void Build(Design design) {
		S = sim.build(design.Clone());
		S.handStrength = handN;
		running = true;
		handWaiting = clipWaiting = false;
		carry = 0;
		jams = breaks = 0;
		fx?.Clear();
		if (S.hasFace && S.magTmpl == null && S.feedMode != "internal")   // hand-loaded designs start with ammunition on the bench
			for (int k = 0; k < 5; k++) SpawnRound(design, true);
	}
	public void Clear() { S = null; }

	public void Step(float dt) {
		if (S == null || !running) return;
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
		sim.tidy(S, Math.Min(dt, 0.05f), 10, 20, 6);   // real seconds: spent cases go after 10 s, magazines left alone after 20; at most 6 lie out
		foreach (var e in S.events) Event(e);
		S.events.Clear();
		Sounds.ActionRoll(S);   // (worked by hand: the slide or bolt clacks at the back and home; a turning bolt lifts and locks)
		HandLoad(false);
		ClipLoad(false);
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
		if (design.energy.on) fire = false;   // (an energy weapon's shots are its own; not in this version yet)
		S.trigger = fire;
		sim.setKey(S, "fire", fire);
		if (sim.hasControl(S, "magrelease")) { sim.setKey(S, "magrelease", magRelease); S.magRelease = false; }
		else S.magRelease = magRelease;
		sim.setKey(S, "k1", k1); sim.setKey(S, "k2", k2); sim.setKey(S, "k3", k3); sim.setKey(S, "k4", k4);
		S.handStrength = handN;
	}
	public void FirePressed() { if (S == null) return; running = true; S.trigger = true; S.pressed = true; }

	// ---------------------------------------------------------------- R: reload, in the original bench's order
	public void Reload(Design design) {
		if (S == null) return;
		if (design.energy.on) { toast("Energy weapons aren't in this version yet."); return; }
		if (muzzle.anyMuzzle(S)) {   // loaded from the muzzle: step by step
			if (muzzle.busy(S)) toast("Still loading: " + muzzle.doing(S));
			else if (muzzle.reload(S) >= 0) { running = true; toast("Loading: powder, ball, ram, cap."); }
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
		else toast("No inspect animation yet.");
	}

	// ---------------------------------------------------------------- loose rounds and spare magazines
	public void SpawnRound(Design design, bool quiet = false) {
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
	public void LetGo() { if (S == null) return; S.hand.on = false; S.hand.zSet = false; }
	public V2 HandFrom => S != null && S.hand.on ? sim.wpt(S.hand.b, S.hand.l) : new V2(0, 0);
}
