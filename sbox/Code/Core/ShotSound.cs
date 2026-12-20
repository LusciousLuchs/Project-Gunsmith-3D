// Gunsmith3D - How a shot and a moving part sound (see shotsound.hpp, ShotSound.Types.cs).
namespace PolyGun;

public static partial class G {

	public static ShotMix shotMix(double energy, double velocity, double barrelMm) {
		ShotMix m = new ShotMix();
		double E = max(1.0, energy);
		m.energy = E;
		// pistol-sized to rifle-sized: all .380 at 300 J and below, all AR-15 at 1500 J and up, blended between
		double w = L.smooth((Math.Log(E) - Math.Log(300.0)) / (Math.Log(1500.0) - Math.Log(300.0)));
		// blast: energy per mm of barrel, against what the recordings had (.380 in the Thunder's 3.5" barrel: 2.9 J/mm;
		// 5.56 in the AR-15's 16": 4.3 J/mm). A stubby barrel on a big round is harsher and louder; a long one gentler.
		double refPerMm = 2.9 + (4.3 - 2.9) * w;
		m.blast = barrelMm > 1 ? L.clampd(E / barrelMm / refPerMm, 0.5, 3.0) : 1.0;
		// bigger rounds sound lower (and ring longer, played slower); each set against its own cartridge
		float pitch(double @ref) { return (float)L.clampd(Math.Pow(E / @ref, -0.2), 0.6, 1.4); }
		m.pistolPitch = pitch(SHOT_PISTOL_REF_J);
		m.riflePitch = pitch(SHOT_RIFLE_REF_J);
		// louder with energy and blast, kept under full scale; equal-power blend
		double blast = m.blast;
		double loud(double @ref) { return L.clampd(0.8 * Math.Pow(E / @ref, 0.18) * Math.Pow(blast, 0.15), 0.3, 1.0); }
		m.pistolGain = (float)(loud(SHOT_PISTOL_REF_J) * Math.Cos(w * 1.5707963));
		m.rifleGain = (float)(loud(SHOT_RIFLE_REF_J) * Math.Sin(w * 1.5707963));
		if (m.pistolGain < 0.03f) m.pistolGain = 0;
		if (m.rifleGain < 0.03f) m.rifleGain = 0;
		// the crack: the rifle recordings have their own; the pistol side gets one layered on when the bullet is
		// faster than sound (from about 340 m/s, full by 450)
		m.crackGain = (float)(0.7 * L.smooth((velocity - 340) / 110) * (1 - w) * L.clampd(Math.Pow(E / SHOT_PISTOL_REF_J, 0.15), 0.5, 1.0));
		if (m.crackGain < 0.03f) m.crackGain = 0;
		// the made-up layers: a thump that grows with energy (and blast) and drops in pitch, and the range's echo, mostly
		// for the pistol side (the rifle recordings ring on by themselves); bigger rounds ring longer (played slower)
		m.boomGain = (float)L.clampd(0.55 * Math.Pow(E / 500, 0.2) * Math.Pow(m.blast, 0.1), 0.25, 0.9);
		m.boomPitch = (float)L.clampd(Math.Pow(E / 500, -0.12), 0.7, 1.3);
		m.tailGain = (float)L.clampd(0.55 * m.pistolGain + 0.5 * m.rifleGain, 0, 0.8);   // (both recordings are cut short: this is their echo)
		m.tailPitch = (float)L.clampd(Math.Pow(E / 500, -0.1), 0.75, 1.25);
		return m;
	}

	public static ShotMix shotMix(Cartridge c, double barrelMm) { return shotMix(c.energy(), c.velocity, barrelMm); }

	public static ActionMix actionMix(double massKg, double speed) {
		ActionMix a = new ActionMix();
		double m = massKg > 1e-4 ? massKg : ACTION_REF_KG;
		a.pitch = (float)L.clampd(Math.Pow(m / ACTION_REF_KG, -0.15), 0.6, 1.6);   // heavier: deeper
		a.gain = speed < 0 ? 0.8f : (float)L.clampd(0.35 + speed / 6.0, 0.25, 1.0); // harder: louder
		return a;
	}

	// ---------------------------------------------------------------- the made-up layers
	public static List<float> synthBoom(int variant, int rate) {
		// a falling low sine (110 Hz down to about 42) with a quick noise thump at the start, softly saturated
		int n = (int)(0.4 * rate);
		var y = new float[n];
		var r = new L.Rng(1234u + 77u * (uint)variant);
		double ph = 0, lp = 0, f0 = 110 + 8 * variant, f1 = 42 + 3 * variant;
		for (int i = 0; i < n; i++) {
			double t = (double)i / rate;
			double f = f1 + (f0 - f1) * Math.Exp(-t * 30);
			ph += 2 * 3.14159265358979 * f / rate;
			double att = min(1.0, t / 0.0015);
			double tone = Math.Sin(ph) * Math.Exp(-t * 11) * att;
			lp += (r.next() - lp) * 0.08;                      // a dull noise burst: the thump
			double thump = lp * 3.0 * Math.Exp(-t * 60) * att;
			y[i] = (float)Math.Tanh(1.6 * (tone + thump)) * 0.9f;
		}
		return new List<float>(y);
	}
	public static List<float> synthTail(int variant, int rate) {
		// dull noise that swells for a moment and dies away over about a second, with a few early echoes off the roof
		int n = (int)(1.5 * rate);
		var dry = new float[n];
		var y = new float[n];
		var r = new L.Rng(9876u + 131u * (uint)variant);
		double a = 0, b = 0;
		for (int i = 0; i < n; i++) {
			double t = (double)i / rate;
			a += (r.next() - a) * 0.12; b += (a - b) * 0.12;   // two gentle low-passes: a dull rumble
			double env = min(1.0, t / 0.02) * Math.Exp(-t * 4.2);
			dry[i] = (float)(b * 4.0 * env);
		}
		double[][] taps = { new[] { 0, 1.0 }, new[] { 0.023, 0.55 }, new[] { 0.061, 0.4 }, new[] { 0.112, 0.28 }, new[] { 0.17, 0.18 } };
		foreach (var tp in taps) {
			int d = (int)((tp[0] + 0.004 * variant) * rate);
			for (int i = 0; i + d < n; i++) y[i + d] += (float)(dry[i] * tp[1]);
		}
		float pk = 1e-6f;
		foreach (float v in y) pk = max(pk, Math.Abs(v));
		for (int i = 0; i < n; i++) y[i] *= 0.85f / pk;
		return new List<float>(y);
	}
}

file static class L {
	public static double clampd(double v, double lo, double hi) { return max(lo, min(hi, v)); }
	public static double smooth(double u) { u = clampd(u, 0, 1); return u * u * (3 - 2 * u); }

	public struct Rng {
		public uint s;
		public Rng(uint s) { this.s = s; }
		public float next() { s = s * 1664525u + 1013904223u; return ((s >> 8) & 0xFFFF) / 32768.0f - 1; }
	}
}
