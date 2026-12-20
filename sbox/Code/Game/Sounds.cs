// The bench's sounds (app/audio.cpp): the owner's recordings (Assets/sounds, the same files the original game embeds)
// and the few the original makes up (the thump and echo under a shot, and the clicks). A shot is a blend of the pistol
// and rifle recordings worked out from the cartridge (core ShotSound: shotMix); the action's sounds come from how its
// breech moves, never from what kind of gun it is.
using Sandbox;

namespace PolyGun;

public static class Sounds {
	public static bool on = true;
	public static float gunfire = 1, mechanical = 1;   // (Settings > Sound in the original)
	static readonly Random rng = new();

	// ---------------------------------------------------------------- a set of recordings
	// a random one each time, never the same one twice running, its pitch nudged up to 3% (no two shots alike)
	sealed class Pool {
		public readonly List<SoundFile> files = new();
		int last = -1;
		public bool Empty => files.Count == 0;
		public void Play(float vol, float pitch) {
			if (files.Count == 0 || !on) return;
			int n = files.Count, i = rng.Next(n);
			if (n > 1 && i == last) i = (i + 1) % n;
			last = i;
			float p = Math.Clamp(pitch * (1 + (rng.Next(61) - 30) / 1000f), 0.5f, 2f);
			Out(files[i], Math.Clamp(vol, 0, 1), p);
		}
	}
	static Pool pistol, rifle, crack, action, boom, tail, boltLift, boltBack, boltFwd, boltLock, slideBack, slideFwd;
	static SoundFile bang, clack, click, tick, cap;
	static bool loaded;

	static void Out(SoundFile f, float vol, float pitch) {
		if (f == null) return;
		var h = Sound.PlayFile(f, vol, pitch);
		if (h != null) h.SpacialBlend = 0;   // (a flat sound: the bench is in front of you, not somewhere in the world)
	}

	static Pool Recorded(string set, params int[] nums) {
		var p = new Pool();
		foreach (int k in nums) {
			var f = SoundFile.Load($"sounds/{set}_{k:00}.vsnd");
			if (f != null) p.files.Add(f);
		}
		return p;
	}
	static int[] Range(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = i + 1; return a; }

	// samples (-1..1) as a 16-bit sound of its own
	static SoundFile FromSamples(string name, List<float> y, int rate) {
		if (y.Count == 0) return null;
		var bytes = new byte[y.Count * 2];
		for (int i = 0; i < y.Count; i++) {
			int s = (int)(Math.Clamp(y[i], -1f, 1f) * 32000);
			bytes[2 * i] = (byte)(s & 255);
			bytes[2 * i + 1] = (byte)((s >> 8) & 255);
		}
		return SoundFile.FromPcm($"polygun/{name}.vsnd", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = (uint)rate, Bits = 16 });
	}
	// the original's synthesised clicks: noise through a low-pass, a tone under it, dying away
	static SoundFile Synth(string name, float seconds, float decay, float lowpass, float gain, float tone) {
		int sr = 22050, n = (int)(seconds * sr);
		var y = new List<float>(n);
		var r = new Random(name.Length * 7919 + (int)(tone + decay));
		float lp = 0;
		for (int i = 0; i < n; i++) {
			float t = (float)i / sr, env = MathF.Exp(-t * decay);
			float noise = (r.Next(2001) - 1000) / 1000f;
			lp += (noise - lp) * lowpass;
			y.Add((lp + (tone > 0 ? 0.6f * MathF.Sin(t * tone * 2 * MathF.PI) : 0)) * env * gain);
		}
		return FromSamples(name, y, sr);
	}

	public static void Load() {
		if (loaded) return;
		loaded = true;
		try {
			pistol = Recorded("pistol", Range(8));
			rifle = Recorded("rifle", Range(12));
			crack = Recorded("crack", 1, 4, 7, 10);
			action = Recorded("action", Range(8));
			boltLift = Recorded("bolt_lift", Range(7));
			boltBack = Recorded("bolt_back", Range(7));
			boltFwd = Recorded("bolt_fwd", Range(7));
			boltLock = Recorded("bolt_lock", Range(7));
			slideBack = Recorded("slide_back", Range(8));
			slideFwd = Recorded("slide_fwd", Range(8));
			boom = new Pool(); tail = new Pool();
			for (int k = 0; k < 3; k++) {
				var b = FromSamples($"boom_{k}", synthBoom(k, 48000), 48000); if (b != null) boom.files.Add(b);
				var t = FromSamples($"tail_{k}", synthTail(k, 48000), 48000); if (t != null) tail.files.Add(t);
			}
			bang = Synth("bang", 0.45f, 9, 0.35f, 1.6f, 0);
			clack = Synth("clack", 0.09f, 55, 0.8f, 0.7f, 1800);
			click = Synth("click", 0.05f, 90, 0.9f, 0.5f, 2600);
			tick = Synth("tick", 0.03f, 160, 0.5f, 0.25f, 1200);
			cap = Synth("cap", 0.12f, 45, 0.75f, 1.1f, 0);   // a percussion cap going off on its own: a sharp pop
		} catch (Exception e) {
			Log.Warning($"Sounds couldn't be loaded: {e.Message}");
		}
	}
	static bool Recorded() => pistol != null && !pistol.Empty && rifle != null && !rifle.Empty;

	// ---------------------------------------------------------------- shots
	public static double BarrelLength(Design d, int k) {
		var br = d.breech;
		if (k == 0) return br.hasMuzzle && br.hasFace ? Math.Sqrt(Sq(br.muzzle.x - br.face.x) + Sq(br.muzzle.y - br.face.y)) : -1;
		if (k - 1 >= br.more.Count) return -1;
		var c = br.more[k - 1];
		return c.hasMuzzle ? Math.Sqrt(Sq(c.muzzle.x - c.face.x) + Sq(c.muzzle.y - c.face.y)) : -1;
	}
	static double Sq(double v) => v * v;

	public static void PlayMix(ShotMix m, float vol) {
		Load();
		float g = vol * gunfire;
		if (!Recorded()) { Out(bang, Math.Clamp(g, 0, 1), 1); return; }
		if (m.pistolGain > 0) pistol.Play(g * m.pistolGain, m.pistolPitch);
		if (m.rifleGain > 0) rifle.Play(g * m.rifleGain, m.riflePitch);
		if (m.crackGain > 0 && !crack.Empty) crack.Play(g * m.crackGain, 1);
		if (m.boomGain > 0) boom.Play(g * m.boomGain, m.boomPitch);
		if (m.tailGain > 0) tail.Play(g * m.tailGain, m.tailPitch);
	}
	// the shot from chamber k (its own cartridge if it has one)
	public static void Shot(Design d, int k, float vol = 1) {
		var br = d.breech;
		Cartridge c = k > 0 && k - 1 < br.more.Count && br.more[k - 1].ownCart ? br.more[k - 1].cart : br.cart;
		PlayMix(shotMix(c, BarrelLength(d, k)), vol);
	}

	// ---------------------------------------------------------------- the action
	public static double ActionMass(sim.Sim S) {
		if (S?.BR == null) return -1;
		return (S.BR.root ?? S.BR).m;   // (a root carries its welded pieces' mass)
	}
	public static void Action(double massKg, double speed = -1, float vol = 1) {
		Load();
		if (action == null || action.Empty) { Out(clack, Math.Clamp(vol, 0, 1), 1); return; }
		ActionMix a = actionMix(massKg, speed);
		action.Play(vol * a.gain * mechanical, a.pitch);
	}
	public static void Click(float pitch = 1) { Load(); if (on) Out(click, 1, pitch); }
	public static void Cap() { Load(); if (on) Out(cap, 1, 1); }
	public static void Tick() { Load(); if (on) Out(tick, 1, 1); }

	// Driven by the shot (a slide, a carrier: fast), the recorded slide on its events; worked at hand speed, the
	// recorded bolt or slide from the breech's own motion: a clack when it stops at the back, another as it arrives
	// home, and clicks as a turning bolt lifts and locks
	sealed class Watch {
		public sim.Sim sim;
		public double homeX, homeY;      // the breech where it started (in battery), m
		public double peak;              // its fastest lately (m/s), fading over about 0.15 s
		public double lastT, lastD, lastV, lastRoll = -1;
		public bool @out;                // opened since it was last home
	}
	static Watch w = new();
	static sim.Body BreechRoot(sim.Sim S) => S.BR == null ? null : (S.BR.root ?? S.BR);
	static bool ByHand() => w.peak < 2.5 && boltBack != null && !boltBack.Empty && boltFwd != null && !boltFwd.Empty;
	static float BoltPitch(sim.Sim S) => (float)Math.Clamp(Math.Pow(Math.Max(0.05, ActionMass(S)) / 0.35, -0.12), 0.8, 1.25);   // (the recorded bolt: about 0.35 kg)

	public static void ActionEvent(sim.Sim S) {
		Load();
		if (ReferenceEquals(w.sim, S) && ByHand()) return;   // (worked by hand: its motion makes the sounds)
		Action(ActionMass(S));
	}
	public static void ActionRoll(sim.Sim S) {
		var B = BreechRoot(S);
		if (B == null) { w.sim = null; return; }
		if (!ReferenceEquals(w.sim, S)) {   // a new gun: where its breech starts is home
			w = new Watch { sim = S, homeX = B.x, homeY = B.y, lastT = S.t };
			return;
		}
		Load();
		double dt = Math.Max(1e-6, S.t - w.lastT);
		double speed = Math.Sqrt(B.vx * B.vx + B.vy * B.vy);
		w.peak = Math.Max(speed, w.peak * Math.Exp(-dt / 0.15));
		double d = Math.Sqrt(Sq(B.x - w.homeX) + Sq(B.y - w.homeY));
		double v = (d - w.lastD) / dt;   // + opening, - closing
		bool sound = on && S.t > w.lastT;
		float g = 0.9f * mechanical;
		if (sound && ByHand()) {
			// a part that slides straight (a slide, a straight-pull bolt): the racked slide; one that turns to lock: the bolt
			bool turns = B.d != null && B.d.rollOn;
			Pool back = !turns && !slideBack.Empty ? slideBack : boltBack;
			Pool home = !turns && !slideFwd.Empty ? slideFwd : boltFwd;
			if (d > 0.012 && w.lastV > 0.05 && v <= 0.02 && !w.@out) { back.Play(g, BoltPitch(S)); w.@out = true; }   // stopped at the back
			if (w.@out && d < 0.002 && w.lastD >= 0.002) { home.Play(g, BoltPitch(S)); w.@out = false; }           // home
			if (turns) {
				double span = (B.d.rollMax - B.d.rollMin) * Math.PI / 180;
				if (Math.Abs(span) > 1e-6) {
					double f = (B.roll - B.d.rollMin * Math.PI / 180) / span;
					if (w.lastRoll >= 0 && w.lastRoll < 0.6 && f >= 0.6 && !boltLift.Empty) boltLift.Play(g * 0.85f, 1);
					if (w.lastRoll > 0.3 && f <= 0.3 && !boltLock.Empty) boltLock.Play(g * 0.85f, 1);
					w.lastRoll = f;
				}
			}
		} else if (d < 0.002) w.@out = false;
		if (S.t > w.lastT) { w.lastD = d; w.lastV = v; w.lastT = S.t; }
	}
}
