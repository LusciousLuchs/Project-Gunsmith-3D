// PolyGun (s&box port) - an energy weapon on the test bench (app/energy.cpp's bench part): its charge and cooldown, auto
// or one shot a pull, a held beam, the battery swap (R), its own power recharging after a rest, heat (core heat: the
// cut-out, fizzles, melting), the synthesised sounds (core esound), and the shots drawn flying slowly off the muzzle.
using Sandbox;

namespace PolyGun;

public sealed class EnergyBench {
	public double charge, cool, rest = 9, swapT = -1;
	public bool beam, latched;
	public heat.State heatState = new();
	public int fizzles;
	string key = "";                  // what the state was set up for (name|shots|power|kind): a change starts it afresh
	bool triggerWas, wasBeam;
	public int shotsFired;            // (for the checks)

	public static int CapacityOf(Design d) => d.energy.kind == "rail" ? heat.rail(d).shots : d.energy.shots;
	public void Reset(Design d) { charge = CapacityOf(d); cool = 0; rest = 9; swapT = -1; beam = latched = false; heatState = new heat.State(); fizzles = 0; }
	public double HeatPct => heatState.heat;
	public bool Venting => heatState.venting;
	public bool Melted => heatState.melted;
	public bool Swapping => swapT >= 0;
	public int Shown(Design d) => d.energy.on ? (int)Math.Ceiling(Math.Max(0.0, charge) - 1e-6) : 0;

	public bool Swap(Design d) {
		if (!d.energy.on || d.energy.power != "battery") return false;
		if (swapT < 0) { swapT = 0; beam = false; Play("swapout"); }
		return true;
	}
	// how far the battery is out of its socket (0..1) and which way (degrees in the side view)
	public float BatteryOut(Design d, out float along) {
		along = (float)d.energy.socketDeg;
		if (swapT < 0) return 0;
		double u = swapT / Math.Max(0.1, d.energy.swapTime);   // out over the first third, held, back in over the last third
		double o = u < 0.33 ? u / 0.33 : u > 0.67 ? (1 - u) / 0.33 : 1;
		return (float)(o * o * (3 - 2 * o));
	}

	// each bench frame (input.cpp): the trigger fires its shots
	public void Frame(Design d, double dt, bool trigger) {
		string k = d.name + "|" + d.energy.shots + "|" + d.energy.power + "|" + d.energy.kind;
		if (k != key) { key = k; Reset(d); ClearShots(); }
		bool pressed = trigger && !triggerWas;
		triggerWas = trigger;
		int n = Tick(d, dt, trigger, pressed);
		for (int i = 0; i < n; i++) { Fire(d); ShotSound(d); }
		if (beam) BeamSound();
		StepShots(dt);
	}

	public int Tick(Design d, double dt, bool trigger, bool pressed) {
		var en = d.energy;
		beam = false;
		try { return TickInner(d, en, dt, trigger, pressed); }
		finally {   // the beam has just stopped: its hum winds down
			if (wasBeam && !beam) { hum?.Stop(); hum = null; Play("beamoff"); }
			wasBeam = beam;
		}
	}
	int TickInner(Design d, EnergyDef en, double dt, bool trigger, bool pressed) {
		if (pressed) latched = true;
		cool -= dt;
		rest += dt;
		if (swapT >= 0) {
			swapT += dt;
			if (swapT >= en.swapTime) { swapT = -1; charge = CapacityOf(d); }
			else if (swapT >= en.swapTime * 0.6 && swapT - dt < en.swapTime * 0.6) Play("swapin");   // (the fresh one going in)
			latched = false;
			return 0;
		}
		var he = heat.energy(d);
		heat.cool(ref heatState, he, dt);
		if (en.power == "internal" && rest > 0.6) charge = Math.Min(CapacityOf(d), charge + en.recharge * dt);
		if (en.kind == "beam") {
			if (trigger && charge > 0) {
				var r = heat.shoot(ref heatState, he, en, dt);
				if (r == heat.Shot.Fires) { beam = true; charge = Math.Max(0.0, charge - en.rate * dt); rest = 0; }
				else if (r == heat.Shot.Fizzles) { charge = Math.Max(0.0, charge - en.rate * dt); rest = 0; }   // (it flickers: drains, no beam)
				else if (pressed) Play("empty");
			} else if (pressed && charge <= 0) Play("empty");
			latched = false;
			return 0;
		}
		bool want = en.autoFire ? trigger || latched : latched;
		int n = 0;
		if (cool < -0.5) cool = 0;   // (not firing: no shots saved up)
		while (want && cool <= 0 && n < 8) {
			if (charge < 1) { if (latched) Play("empty"); break; }
			var r = heat.shoot(ref heatState, he, en);
			if (r == heat.Shot.Blocked) { if (latched) Play("empty"); latched = false; break; }   // (cut out, or melted)
			charge -= 1; rest = 0;
			cool += 1.0 / Math.Max(0.2, en.rate);
			if (r == heat.Shot.Fizzles) { fizzles++; Play("empty", 0.6f); }   // too hot: the shot fizzles in the emitter
			else n++;
			latched = false;
			if (!en.autoFire) break;
			want = trigger;
		}
		if (!trigger) latched = latched && n == 0 && cool > 0;   // (a pull before it's ready fires when it is)
		return n;
	}

	// ---------------------------------------------------------------- sounds (core esound, made once)
	static readonly Dictionary<string, SoundFile> sfx = new();
	static readonly Random rng = new();
	SoundHandle hum;
	static SoundFile Sfx(string which) {
		if (sfx.TryGetValue(which, out var f)) return f;
		var y = esound.make(which);
		SoundFile made = null;
		if (y.Count > 0) {
			var bytes = new byte[y.Count * 2];
			for (int i = 0; i < y.Count; i++) {
				int s = (int)(Math.Clamp(y[i], -1f, 1f) * 32000);
				bytes[2 * i] = (byte)(s & 255);
				bytes[2 * i + 1] = (byte)((s >> 8) & 255);
			}
			made = SoundFile.FromPcm($"polygun/energy_{which}.vsnd", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = (uint)esound.RATE, Bits = 16 });
		}
		sfx[which] = made;
		return made;
	}
	static SoundHandle Play(string which, float pitch = 1) {
		if (!Sounds.on) return null;
		var f = Sfx(which);
		if (f == null) return null;
		var h = Sound.PlayFile(f, Math.Clamp(Sounds.gunfire, 0, 1), pitch);
		if (h != null) h.SpacialBlend = 0;
		return h;
	}
	void ShotSound(Design d) {
		string s = d.energy.kind == "plasma" ? "plasma" : d.energy.kind == "scatter" ? "scatter" : d.energy.kind == "rail" ? "rail" : "bolt";
		Play(s, 0.95f + 0.1f * rng.Next(100) / 100f);   // (a little different each shot)
	}
	void BeamSound() { if (hum == null || !hum.IsPlaying) hum = Play("beam"); }

	// ---------------------------------------------------------------- the shots on the bench
	struct Shot { public V2 p, v; public double life; }
	readonly List<Shot> shots = new();
	float beamShown;   // > 0: the beam is on (drawn this long)
	public int ShotsInFlight => shots.Count;
	public void ClearShots() { shots.Clear(); beamShown = 0; }

	static V2 BoreDir(Design d) {
		V2 f = d.breech.face, m = d.breech.muzzle;
		double dx = m.x - f.x, dy = m.y - f.y, l = Math.Sqrt(dx * dx + dy * dy);
		return l < 1 ? new V2(1, 0) : new V2(dx / l, dy / l);
	}
	void Fire(Design d) {
		shotsFired++;
		V2 dir = BoreDir(d);
		var en = d.energy;
		int k = en.kind == "scatter" ? en.pellets : 1;
		double v = Math.Min(en.speed, 4.0) * 1000;   // mm/s (slowed right down so you see it go)
		for (int i = 0; i < k; i++) {
			double a = en.spread * Math.PI / 180 * (rng.Next(2001) / 1000.0 - 1) * (k > 1 ? 1 : 0.5);
			var dd = new V2(dir.x * Math.Cos(a) - dir.y * Math.Sin(a), dir.x * Math.Sin(a) + dir.y * Math.Cos(a));
			shots.Add(new Shot { p = d.breech.muzzle, v = new V2(dd.x * v, dd.y * v), life = 0 });
		}
	}
	void StepShots(double dt) {
		for (int i = 0; i < shots.Count; i++) { var s = shots[i]; s.p = new V2(s.p.x + s.v.x * dt, s.p.y + s.v.y * dt); s.life += dt; shots[i] = s; }
		shots.RemoveAll(s => s.life > 3000.0 / Math.Max(1.0, Math.Sqrt(s.v.x * s.v.x + s.v.y * s.v.y)));
		beamShown = beam ? 0.05f : Math.Max(0, beamShown - (float)dt);
	}
	// drawn in the world, in the energy's colour, in the chamber part's plane
	public void Draw(Design d, DebugOverlaySystem o) {
		if (shots.Count == 0 && beamShown <= 0) return;
		uint c = d.energy.color;
		var col = new Color((c >> 24 & 255) / 255f, (c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, 0.45f);
		var core = new Color((160 + (c >> 24 & 255) * 3 / 8) / 255f, (160 + (c >> 16 & 255) * 3 / 8) / 255f, (160 + (c >> 8 & 255) * 3 / 8) / 255f, 1f);
		int ci = d.bodyIndex(d.breech.chamber);
		double z = ci >= 0 ? d.bodies[ci].z : 0;
		Vector3 W(V2 p) => Space.FromDesign(p.x, p.y, z);
		foreach (var s in shots) {
			double sp = Math.Max(1e-9, Math.Sqrt(s.v.x * s.v.x + s.v.y * s.v.y)), tail = Math.Min(160.0, s.life * sp);
			var back = new V2(s.p.x - s.v.x / sp * tail, s.p.y - s.v.y / sp * tail);
			if (d.energy.kind == "plasma") {
				o.Sphere(new Sphere(W(s.p), (float)(12 * Space.MM)), core);
				o.Sphere(new Sphere(W(s.p), (float)(26 * Space.MM)), col);
			} else {
				o.Line(W(back), W(s.p), core);
				for (int k = -1; k <= 1; k += 2) {   // (a glow either side of the bolt)
					var off = new V2(-s.v.y / sp * 3 * k, s.v.x / sp * 3 * k);
					o.Line(W(new V2(back.x + off.x, back.y + off.y)), W(new V2(s.p.x + off.x, s.p.y + off.y)), col);
				}
			}
		}
		if (beamShown > 0) {
			V2 dir = BoreDir(d), m = d.breech.muzzle, far = new V2(m.x + dir.x * 2500, m.y + dir.y * 2500);
			o.Line(W(m), W(far), core);
			o.Sphere(new Sphere(W(m), (float)(6 * Space.MM)), col);
		}
	}
}
