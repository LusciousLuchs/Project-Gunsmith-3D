// Gunsmith3D - energy weapons' sounds (see energysound.hpp, EnergySound.Types.cs). Each is a few layers: a sharp
// transient (a burst of filtered noise), a tonal body (a frequency-modulated sweep, so it has the bite of a "zap" rather
// than a pure beep), often a low thump under it, then soft saturation and a short two-tap echo so it sits in a space.
namespace PolyGun;

public static partial class esound {

	public static List<float> make(string w) {
		float[] v = new float[0];
		if (w == "bolt") { v = L.bolt(1.0, 0.34, 1, 1.0); L.finish(v, 1.6, 0.85); }
		else if (w == "scatter") {   // three bolts a hair apart, detuned, rougher
			float[] a = L.bolt(0.9, 0.3, 2, 1.6), b = L.bolt(1.0, 0.3, 3, 1.6), c = L.bolt(1.13, 0.3, 4, 1.6);
			v = new float[RATE * 32 / 100];
			int ob = RATE * 4 / 1000, oc = RATE * 9 / 1000;
			for (int i = 0; i < v.Length; i++) {
				// (the three are floats added as floats, as in C++, before going to double)
				float sf = (i < a.Length ? a[i] : 0f) + (i >= ob && i - ob < b.Length ? b[i - ob] : 0f) + (i >= oc && i - oc < c.Length ? c[i - oc] : 0f);
				double s = sf;
				v[i] = (float)(s / 2.2);
			}
			L.finish(v, 2.0, 0.85);
		} else if (w == "plasma") {   // a deep thump under a bubbling FM "vwoom", with crackle
			int n = RATE * 75 / 100;
			v = new float[n];
			var nz = new L.Noise(); var crackLp = new L.LP(); var bodyLp = new L.LP();
			double sph = 0, ph = 0, mph = 0;
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE;
				double fs = 38 + 95 * Math.Exp(-t * 3), f = 110 + 420 * Math.Exp(-t * 7), I = 3.0 * Math.Exp(-t * 5);
				sph += fs / RATE; ph += f / RATE; mph += f * 1.41 / RATE;
				double thump = Math.Sin(L.PI2 * sph) * L.env(t, 0.003, 6) * 0.9;
				double body = bodyLp.run(Math.Sin(L.PI2 * ph + I * Math.Sin(L.PI2 * mph)), 1800) * L.env(t, 0.004, 5.5) * 0.55 * (1 + 0.25 * Math.Sin(L.PI2 * 18 * t));
				double sp = Math.Abs(nz.next()) > 0.93 ? nz.next() : 0;   // (sparse sparks)
				double crackle = crackLp.run(sp * 3, 3000) * L.env(t, 0.002, 8) * 0.35;
				v[i] = (float)(thump + body + crackle);
			}
			L.finish(v, 1.8, 0.9, 0.3, 40);
		} else if (w == "rail") {   // a railgun: a hard electric snap and crack, a deep thump, the rails ringing down
			int n = RATE * 9 / 10;
			v = new float[n];
			var nz = new L.Noise(); var crackHp = new L.HP(); var thumpLp = new L.LP(); var ringLp = new L.LP();
			double sph = 0, r1 = 0, r2 = 0;
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE;
				double snap = crackHp.run(nz.next(), 2500) * Math.Exp(-t * 260) * 1.4;   // (the slug breaking the air)
				double fs = 45 + 160 * Math.Exp(-t * 18);
				sph += fs / RATE;
				double thump = thumpLp.run(Math.Sin(L.PI2 * sph), 400) * L.env(t, 0.002, 7) * 1.1;
				r1 += (1830 - 400 * Math.Exp(-t * 4)) / RATE; r2 += 2740.0 / RATE;   // (the rails ringing, a little out of tune)
				double ring = (Math.Sin(L.PI2 * r1) + 0.6 * Math.Sin(L.PI2 * r2)) * L.env(t, 0.004, 4.5) * 0.18 * (1 + 0.3 * Math.Sin(L.PI2 * 31 * t));
				double hiss = ringLp.run(nz.next(), 5000) * L.env(t, 0.001, 12) * 0.15;
				v[i] = (float)(snap + thump + ring + hiss);
			}
			L.finish(v, 2.2, 0.9, 0.35, 60);
		} else if (w == "beam") {   // one second exactly, every frequency a whole number of hertz: it loops without a seam
			int n = RATE;
			v = new float[n];
			var nz = new L.Noise();
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE, s = 0;
				for (int k = 1; k <= 10; k++) s += Math.Sin(L.PI2 * 110 * k * t) / k * (k % 2 != 0 ? 1.0 : 0.6);   // a soft sawtooth
				s = s * 0.45 + Math.Sin(L.PI2 * 113 * t) * 0.25 + Math.Sin(L.PI2 * 880 * t) * 0.06 * (1 + Math.Sin(L.PI2 * 7 * t));
				s *= 0.85 + 0.15 * Math.Sin(L.PI2 * 6 * t);   // (a slow throb)
				s += nz.next() * 0.04;                       // (sizzle)
				v[i] = (float)s;
			}
			double m = 1e-9; foreach (var x in v) m = max(m, (double)Math.Abs(x));
			for (int i = 0; i < v.Length; i++) v[i] = (float)(Math.Tanh(1.3 * v[i] / m) / Math.Tanh(1.3) * 0.6);
		} else if (w == "beamoff") {   // the beam letting go: its hum falling away
			int n = RATE * 35 / 100;
			v = new float[n];
			var nz = new L.Noise(); var l = new L.LP();
			double ph = 0;
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE, f = 60 + 160 * Math.Exp(-t * 9);
				ph += f / RATE;
				double s = 0;
				for (int k = 1; k <= 6; k++) s += Math.Sin(L.PI2 * ph * k) / k;
				v[i] = (float)((s * 0.6 + l.run(nz.next(), 1500) * 0.3) * L.env(t, 0.001, 10));
			}
			L.finish(v, 1.3, 0.55, 0.15, 20);
		} else if (w == "empty") {   // nothing left: a soft click, then a low falling two-note blip, quiet
			int n = RATE * 19 / 100;
			v = new float[n];
			var nz = new L.Noise(); var l = new L.LP();
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE;
				double click = l.run(nz.next(), 3500) * Math.Exp(-t * 900) * 0.6;
				double note(double t0, double len, double f) {
					double u = (t - t0) / len;
					if (u < 0 || u > 1) return 0.0;
					double e = Math.Sin(3.14159265 * u); e *= e;   // (rises and falls smoothly: no click)
					return (Math.Sin(L.PI2 * f * (t - t0)) + 0.18 * Math.Sin(L.PI2 * 2 * f * (t - t0))) * e;
				}
				v[i] = (float)(click + 0.35 * note(0.012, 0.06, 620) + 0.35 * note(0.075, 0.1, 410));
			}
			L.finish(v, 1.0, 0.45, 0.0, 10);
		} else if (w == "swapout") {   // the latch, the battery sliding out, a falling whine as it lets go
			int n = RATE * 38 / 100;
			v = new float[n];
			var nz = new L.Noise(); var l1 = new L.LP(); var l2 = new L.LP();
			double ph = 0;
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE, f = 200 + 700 * Math.Exp(-t * 8);
				ph += f / RATE;
				double click = l1.run(nz.next(), 4000) * Math.Exp(-t * 700);
				double clunk = Math.Sin(L.PI2 * 120 * t) * L.env(t, 0.001, 40) * 0.6;
				double sw = clamp((t - 0.04) / 0.21, 0.0, 1.0), slide = l2.run(nz.next(), 900) * 0.25 * Math.Sin(3.14159265 * sw);
				double whine = Math.Sin(L.PI2 * ph) * L.env(t, 0.01, 7) * 0.25;
				v[i] = (float)(click + clunk + slide + whine);
			}
			L.finish(v, 1.4, 0.6, 0.15, 20);
		} else if (w == "swapin") {   // seated with a clunk, then charging up to a little "ready" ping
			int n = RATE * 62 / 100;
			v = new float[n];
			var nz = new L.Noise(); var l1 = new L.LP();
			double ph = 0;
			for (int i = 0; i < n; i++) {
				double t = (double)i / RATE;
				double click = l1.run(nz.next(), 4000) * Math.Exp(-t * 700);
				double clunk = Math.Sin(L.PI2 * 100 * t) * L.env(t, 0.001, 30) * 0.8;
				double u = clamp((t - 0.06) / 0.42, 0.0, 1.0), f = 200 + 1400 * u * u;
				ph += f / RATE;
				double whine = Math.Sin(L.PI2 * ph) * 0.22 * u * clamp((0.5 - t) / 0.03, 0.0, 1.0) * (t > 0.06 ? 1.0 : 0.0);
				double ping = t > 0.48 ? Math.Sin(L.PI2 * 1320 * (t - 0.48)) * L.env(t - 0.48, 0.002, 18) * 0.4 : 0.0;
				v[i] = (float)(click + clunk + whine + ping);
			}
			L.finish(v, 1.3, 0.6, 0.2, 20);
		}
		return new List<float>(v);
	}
}

file static class L {
	public const int RATE = esound.RATE;
	public const double PI2 = 6.283185307179586;
	public sealed class Noise { public uint s = 0x9E3779B9u; public double next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s / 4294967295.0) * 2 - 1; } }
	public sealed class LP { public double y = 0; public double run(double x, double fc) { double a = 1 - Math.Exp(-PI2 * fc / RATE); y += a * (x - y); return y; } }
	public sealed class HP { public LP l = new LP(); public double run(double x, double fc) { return x - l.run(x, fc); } }
	// attack then exponential decay (k per second), as a gain
	public static double env(double t, double attack, double k) { return (t < attack ? t / attack : 1.0) * Math.Exp(-k * max(0.0, t - attack)); }
	// soft saturation, a short two-tap echo (each darker), a fade at the end, and a level
	public static void finish(float[] v, double drive, double peak, double echo = 0.25, double fadeMs = 15) {
		for (int i = 0; i < v.Length; i++) v[i] = (float)(Math.Tanh(drive * v[i]) / Math.Tanh(drive));
		if (echo > 0) {
			float[] d = (float[])v.Clone();
			var l1 = new LP(); var l2 = new LP();
			int d1 = RATE * 72 / 1000, d2 = RATE * 151 / 1000;
			for (int i = 0; i < v.Length; i++) {
				double e = 0;
				if (i >= d1) e += echo * l1.run(d[i - d1], 3500);
				if (i >= d2) e += echo * 0.5 * l2.run(d[i - d2], 2200);
				v[i] += (float)e;
			}
		}
		int fade = (int)(RATE * fadeMs / 1000);
		for (int i = 0; i < fade && i < v.Length; i++) v[v.Length - 1 - i] *= (float)(i / (double)fade);
		double m = 1e-9;
		foreach (var x in v) m = max(m, (double)Math.Abs(x));
		for (int i = 0; i < v.Length; i++) v[i] = (float)(v[i] * peak / m);
	}
	// a laser bolt: an FM sweep falling from a bright 2.9 kHz to ~260 Hz, a buzzing half-pitch layer, a crack of noise
	public static float[] bolt(double pitch, double len, uint seed, double noiseAmt) {
		int n = (int)(RATE * len);
		var v = new float[n];
		var nz = new Noise(); nz.s ^= seed;
		var buzzLp = new LP(); var crackHp = new HP();
		double ph = 0, mph = 0, ph2 = 0;
		for (int i = 0; i < n; i++) {
			double t = (double)i / RATE;
			double f = pitch * (260 + 2600 * Math.Exp(-t * 26));
			double I = 2.4 * Math.Exp(-t * 18);
			mph += f * 0.5 / RATE; ph += f / RATE; ph2 += f * 0.5 / RATE;
			double body = Math.Sin(PI2 * ph + I * Math.Sin(PI2 * mph));
			double buzz = buzzLp.run(Math.Tanh(3 * Math.Sin(PI2 * ph2)), 2400) * 0.35;
			double crack = crackHp.run(nz.next(), 1800) * Math.Exp(-t * 520) * 0.9 * noiseAmt;
			double fizz = nz.next() * 0.05 * noiseAmt * Math.Exp(-t * 30);
			v[i] = (float)((body + buzz) * env(t, 0.0015, 13) + crack + fizz);
		}
		return v;
	}
}
