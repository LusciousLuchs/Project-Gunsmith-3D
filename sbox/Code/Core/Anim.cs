// Gunsmith3D - recorded hand animations (see AnimKey in design.hpp): the slots, and where the hands are at a moment.
// The hands start in the aiming hold, pass smoothly through the keys (a curve through the points, not straight
// lines between them) and come back to the hold at the end.
// (Translated from src/core/anim.cpp.)
namespace PolyGun;

public static partial class G {
	public static List<string> animSlots(Design d) {
		var s = new List<string> { "work_action", "inspect", "reload", "reload_empty", "clear_jam" };
		foreach (var b in d.bodies)
			if (b.ctrl != "none" && b.ctrl != "trigger" && b.key != "fire") s.Add("control:" + b.id);
		return s;
	}
	public static string animBase(string slot) { int p = find(slot, '~'); return p == -1 ? slot : substr(slot, 0, p); }
	public static List<string> animVersions(Design d, string slot) {
		string @base = animBase(slot);
		var v = new List<string> { @base };
		foreach (var (k, a) in d.anims) if (k.Length > @base.Length + 1 && string.CompareOrdinal(k, 0, @base + "~", 0, @base.Length + 1) == 0) v.Add(k);
		// (std::sort on the rest by version number; a stable sort here, as std::sort is in practice on these few names)
		var rest = v.Skip(1).OrderBy(x => L.versionNo(x)).ToList();
		for (int i = 0; i < rest.Count; i++) v[i + 1] = rest[i];
		return v;
	}
	public static string newAnimVersion(Design d, string slot) {
		int n = 1;
		foreach (var v in animVersions(d, slot)) n = max(n, L.versionNo(v));
		return animBase(slot) + "~" + toStr(n + 1);
	}
	public static string animSlotName(Design d, string slot) {   // (C++ names the parameter slotIn, then slot = slotIn)
		if (find(slot, '~') != -1) return animSlotName(d, animBase(slot)) + " (" + toStr(L.versionNo(slot)) + ")";
		if (slot == "work_action") return "Work the action";
		if (slot == "inspect") return "Inspect";
		if (slot == "reload") return "Reload";
		if (slot == "reload_empty") return "Reload (empty)";
		if (slot == "clear_jam") return "Clear a jam";
		if (startsWith(slot, "control:")) {
			int i = d.bodyIndex(substr(slot, 8));
			return "Work: " + (i >= 0 ? d.bodies[i].name : "a removed control");
		}
		return slot;
	}

	public static bool gunMoved(double[] g) { for (int q = 0; q < 6; q++) if (Math.Abs(g[q]) > 1e-9) return true; return false; }
	public static int clipSizeOf(Design d) {
		foreach (var b in d.bodies) if (b.magazine && b.clip == "stripper") return max(1, b.clipSize);
		foreach (var b in d.bodies) if (b.magazine) return max(1, b.clipSize);
		return 5;
	}
	public static int clipAt(Design d, Animation a, double t) {
		int left = -1, cap = 1 << 20;
		foreach (var b in d.bodies) if (b.magazine) { cap = b.magCap; break; }
		for (int i = 0; i < a.keys.Count && a.keys[i].t <= t; i++) {
			string e = a.keys[i].@event;
			if (e == "clipin") left = clipSizeOf(d);
			else if (e == "clipout") left = -1;
			else if (e == "strip") {
				if (left < 0) left = clipSizeOf(d);
				double t0 = a.keys[i].t, t1 = i + 1 < a.keys.Count ? max(t0 + 0.02, a.keys[i + 1].t) : t0 + 0.35;
				int n = min(left, cap);
				int gone = (int)Math.Floor(n * clamp((t - t0) / (t1 - t0), 0.0, 1.0) + 1e-9);
				left -= gone;
			}
		}
		return t > animLength(a) ? -1 : left;
	}
	public static double animLength(Animation a) { return a.keys.Count == 0 ? 0 : back(a.keys).t + (gunMoved(back(a.keys).gun) ? 0.7 : L.BACK); }

	// While an animation is being edited: as it plays (animAt), except that past the last key the hands, their grips and
	// the gun stay where that key left them, so the next key starts from there. (Played, they go back to the hold.)
	public static AnimHands animEditAt(Design d, Animation a, double t) {
		if (a.keys.Count == 0 || t <= back(a.keys).t) return animAt(d, a, t);
		AnimHands o = animAt(d, a, back(a.keys).t);
		o.uF = o.uS = -1;
		return o;
	}
	public static Animation defaultInspect(Design d) {
		// brought in and up, turned to show its right side, then rolled over to show the left, then back to the hold
		double[][] K = L.INSPECT_KEYS;
		var a = new Animation();
		foreach (var k in K) {
			var key = new AnimKey();
			key.t = k[0]; key.firing = d.pose.firing.Clone(); key.support = d.pose.support.Clone();
			for (int q = 0; q < 6; q++) key.gun[q] = k[q + 1];
			a.keys.Add(key);
		}
		return a;
	}
	public static AnimHands animAt(Design d, Animation a, double t) {
		var o = new AnimHands();
		o.firing = d.pose.firing.Clone(); o.support = d.pose.support.Clone();
		if (a.keys.Count == 0) return o;
		double end = animLength(a);
		t = clamp(t, 0.0, end);
		o.firing = L.handAt(d, d.pose.firing, a.keys, true, t, end, ref o.fromF, ref o.toF, ref o.uF);
		o.support = L.handAt(d, d.pose.support, a.keys, false, t, end, ref o.fromS, ref o.toS, ref o.uS);
		foreach (var k in a.keys) if (k.t <= t + 1e-9) { o.gripF = k.gripF; o.gripS = k.gripS; }   // the latest key so far says
		if (t > back(a.keys).t + 1e-9) o.gripF = o.gripS = false;                                   // (going back to the hold: let go)
		// the turn of a gripped part (a bolt): eased from key to key while both keys turn it
		for (int i = 0; i < a.keys.Count; i++) {
			AnimKey k = a.keys[i];
			if (k.t > t + 1e-9) break;
			if (k.turn < 0) { o.turn = -1; continue; }
			o.turn = k.turn;
			if (i + 1 < a.keys.Count && a.keys[i + 1].turn >= 0 && a.keys[i + 1].t > t) {
				double u = L.smooth(clamp((t - k.t) / max(1e-6, a.keys[i + 1].t - k.t), 0.0, 1.0));
				o.turn = k.turn + (a.keys[i + 1].turn - k.turn) * u;
			}
		}
		if (!(o.gripF || o.gripS)) o.turn = -1;
		// the gun: from the hold, through every key (a curve, like the hands), back to the hold
		{
			var times = new List<double> { 0 };
			foreach (var k in a.keys) times.Add(k.t);
			times.Add(end);
			int i = 0;
			while (i + 2 < times.Count && t >= times[i + 1]) i++;
			double[] zero = L.ZERO6;
			double[] g(int k) { return k == 0 || k + 1 == times.Count ? zero : a.keys[k - 1].gun; }
			double t0 = times[i], t1 = times[i + 1], h = max(1e-6, t1 - t0), u = clamp((t - t0) / h, 0.0, 1.0);
			double u2 = u * u, u3 = u2 * u;
			for (int q = 0; q < 6; q++) {
				double p0 = g(i)[q], p1 = g(i + 1)[q];
				double m0 = i > 0 ? (p1 - g(i - 1)[q]) / max(1e-6, t1 - times[i - 1]) * h : 0;
				double m1 = i + 2 < times.Count ? (g(i + 2)[q] - p0) / max(1e-6, times[i + 2] - t0) * h : 0;
				o.gun[q] = (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1;
			}
		}
		return o;
	}
}

file static class L {
	public static int versionNo(string slot) { int p = find(slot, '~'); return p == -1 ? 1 : max(1, atoi(substr(slot, p + 1))); }
	public const double BACK = 0.4;   // seconds to return to the hold after the last key
	public static readonly double[][] INSPECT_KEYS = {
		new double[] { 0.45, -70, 70, -70, 8, -30, 0 }, new double[] { 1.3, -90, 80, -70, 6, -45, -15 },
		new double[] { 2.0, -90, 80, -60, 6, 25, 40 }, new double[] { 2.7, -80, 75, -60, 10, 30, 45 } };
	public static readonly double[] ZERO6 = { 0, 0, 0, 0, 0, 0 };

	public struct Pt { public double t; public HandHold h; public Pt(double t, HandHold h) { this.t = t; this.h = h; } }
	public static double smooth(double u) { return u * u * (3 - 2 * u); }
	// a curve through the points (Catmull-Rom with uneven spacing): it passes every key, without corners
	public static double curve(double t, List<Pt> P, int i, Func<HandHold, double> get) {
		double at(int k) { return get(P[k].h); }
		double t0 = P[i].t, t1 = P[i + 1].t, h = max(1e-6, t1 - t0), u = clamp((t - t0) / h, 0.0, 1.0);
		double p0 = at(i), p1 = at(i + 1);
		double m0 = i > 0 ? (p1 - at(i - 1)) / max(1e-6, t1 - P[i - 1].t) * h : 0;
		double m1 = i + 2 < P.Count ? (at(i + 2) - p0) / max(1e-6, P[i + 2].t - t0) * h : 0;
		double u2 = u * u, u3 = u2 * u;
		return (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1;
	}
	// (C++ takes from/to/uOut as pointers that may be null; its one caller, animAt, always passes them)
	public static HandHold handAt(Design d, HandHold @base, List<AnimKey> keys, bool firing, double t, double end, ref HandHold from, ref HandHold to, ref double uOut) {
		// the points this hand passes: the hold, every key where the hand is on the gun, the hold again
		var holds = new List<HandHold>();
		var times = new List<double>();
		holds.Add(@base.Clone()); times.Add(0);
		foreach (var k in keys) { holds.Add((firing ? k.firing : k.support).Clone()); times.Add(k.t); }
		holds.Add(@base.Clone()); times.Add(end);
		int i = 0;
		while (i + 2 < holds.Count && t >= times[i + 1]) i++;
		HandHold a = holds[i], b = holds[i + 1];
		double ue = smooth(clamp((t - times[i]) / max(1e-6, times[i + 1] - times[i]), 0.0, 1.0));
		if (!a.on && !b.on && a.free && b.free) {   // placed off the gun at both keys: a curve through those places
			int lo = i, hi = i + 1;
			while (lo > 0 && !holds[lo - 1].on && holds[lo - 1].free) lo--;
			while (hi + 1 < holds.Count && !holds[hi + 1].on && holds[hi + 1].free) hi++;
			var P = new List<Pt>();
			for (int k = lo; k <= hi; k++) P.Add(new Pt(times[k], holds[k]));
			int j = i - lo;
			HandHold @out = (ue < 0.5 ? a : b).Clone();
			@out.pos[0] = curve(t, P, j, h => h.pos[0]);
			@out.pos[1] = curve(t, P, j, h => h.pos[1]);
			@out.pos[2] = curve(t, P, j, h => h.pos[2]);
			@out.elbow = a.elbow + (b.elbow - a.elbow) * ue;
			@out.twist = a.twist + (b.twist - a.twist) * ue;
			return @out;
		}
		if (!a.on || !b.on) {   // off the gun: it lets go or takes hold at the nearer key (the drawing moves it between)
			from = a.Clone();
			to = b.Clone();
			uOut = ue;
			return (t - times[i] < times[i + 1] - t ? a : b).Clone();
		}
		// the run of keys around this one where the hand stays on the gun: the curve goes through them
		{
			int lo = i, hi = i + 1;
			while (lo > 0 && holds[lo - 1].on) lo--;
			while (hi + 1 < holds.Count && holds[hi + 1].on) hi++;
			var P = new List<Pt>();
			for (int k = lo; k <= hi; k++) P.Add(new Pt(times[k], holds[k]));
			int j = i - lo;
			HandHold @out = a.Clone();
			@out.at.x = curve(t, P, j, h => h.at.x);
			@out.at.y = curve(t, P, j, h => h.at.y);
			double u = smooth(clamp((t - times[i]) / max(1e-6, times[i + 1] - times[i]), 0.0, 1.0));
			@out.angle = a.angle + Math.IEEERemainder(b.angle - a.angle, 360.0) * u;   // (std::remainder)
			@out.elbow = a.elbow + (b.elbow - a.elbow) * u;
			@out.twist = a.twist + (b.twist - a.twist) * u;
			@out.dz = a.dz + (b.dz - a.dz) * u;
			if (a.digitsSet || b.digitsSet || a.cradle != b.cradle) {   // the fingers: from one key's to the next's
				DigitPose[] da = arrayOf(DIGIT_COUNT, () => new DigitPose()), db = arrayOf(DIGIT_COUNT, () => new DigitPose());
				digitsOf(a, firing ? "firing" : "support", da, d);
				digitsOf(b, firing ? "firing" : "support", db, d);
				@out.digitsSet = true;
				for (int dg = 0; dg < DIGIT_COUNT; dg++) {
					for (int s = 0; s < 3; s++) @out.digits[dg].bend[s] = da[dg].bend[s] + (db[dg].bend[s] - da[dg].bend[s]) * u;
					@out.digits[dg].spread = da[dg].spread + (db[dg].spread - da[dg].spread) * u;
					@out.digits[dg].oppose = da[dg].oppose + (db[dg].oppose - da[dg].oppose) * u;
				}
			}
			if (u > 0.5) { @out.part = b.part; @out.cradle = b.cradle; }
			return @out;
		}
	}
}
