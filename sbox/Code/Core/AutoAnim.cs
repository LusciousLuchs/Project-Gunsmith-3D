// Gunsmith3D - animations made for you (see autoanim.hpp; translated from autoanim.cpp).
namespace PolyGun;

public static partial class G {
	public static AnimBody animBody() { return L.gAnimBody; }
	public static void setAnimBody(AnimBody b) { L.gAnimBody = b.Clone(); }

	public static Animation quickClipReload(Design d, sim.Sim S) {
		BodyDef mag = L.clipMagOf(d);
		if (mag == null) return new Animation();
		Animation a = sim.autoWorkAction(S);
		if (a.keys.Count == 0) return new Animation();
		string why = "";
		if (!L.insertClipTrip(d, mag, a, ref why)) return new Animation();
		return a;
	}
	public static bool canAutoAnimate(string slotIn) {
		string slot = animBase(slotIn);
		return slot == "work_action" || slot == "reload" || slot == "reload_empty" || slot == "inspect" || slot == "clear_jam";
	}
	public static Animation autoAnimate(Design d, string slotIn, out AutoAnimReport rep) {
		var R = new AutoAnimReport();
		string slot = animBase(slotIn);   // (a second version of a reload is made the same way)
		Animation a = new Animation();
		if (slot == "work_action") a = L.workAction(d, ref R, slot);
		else if (slot == "clear_jam") {   // worked twice, briskly
			a = L.workAction(d, ref R, slot);
			if (a.keys.Count != 0) {
				Animation b = a.Clone();
				double off = back(a.keys).t + 0.05 - b.keys[0].t;
				foreach (var k0 in b.keys) { var k = k0.Clone(); k.t += off; a.keys.Add(k); }
				L.sortKeys(a);
				if (R.ok) R.note = "Made: the action is worked twice, to clear what's stuck.";
			}
		} else if ((slot == "reload" || slot == "reload_empty") && L.clipMagOf(d) != null) a = L.clipReload(d, L.clipMagOf(d), ref R, slot == "reload_empty");
		else if ((slot == "reload" || slot == "reload_empty") && !L.hasWell(d)) a = L.handReload(d, ref R, slot == "reload_empty");
		else if (slot == "reload") a = L.reload(d, ref R, false);
		else if (slot == "reload_empty") a = L.reload(d, ref R, true);
		else if (slot == "inspect") {
			a = defaultInspect(d);
			L.clearBody(d, a, "inspect", false, ref R);
			L.Shape S = L.shapeOf(d);
			R.clipsAfter = L.scanClips(S, d, a, 0.02);
			R.ok = true;
			R.note = "Made: the gun is brought up and turned to look it over.";
		} else R.note = "That one can't be made for you yet.";
		rep = R;
		return a;
	}
	public static int handClips(Design d, HandHold h, int side) { return L.clipsOf(L.shapeOf(d), d, h, side); }
	public static int animClips(Design d, Animation a, double dt = 0.02) { return L.scanClips(L.shapeOf(d), d, a, dt); }
}

file static class L {
	// (static AnimBody gAnimBody in C++; here each thread its own, so a worker working out an animation
	// keeps the body it was given while the main thread poses another)
	[ThreadStatic] static AnimBody gAnimBody_;
	public static AnimBody gAnimBody { get => gAnimBody_ ??= new AnimBody(); set => gAnimBody_ = value; }

	// std::remainder (IEEE: the nearest multiple, halves to even)
	public static double remainder(double x, double y) => Math.IEEERemainder(x, y);
	public static DigitPose[] newDigits() => arrayOf(DIGIT_COUNT, () => new DigitPose());   // (DigitPose dg[DIGIT_COUNT])

	// ---------------------------------------------------------------- the gun as solid slabs (outline x thickness)
	public struct Slab { public BodyDef b; public double x0, y0, x1, y1, z0, z1; }
	public class Shape { public List<Slab> s = new(); }
	public static Shape shapeOf(Design d) {
		var S = new Shape();
		foreach (var b in d.bodies) {
			if (b.pts.Count < 3) continue;
			var k = new Slab { b = b, x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9, z0 = b.z - b.thick / 2, z1 = b.z + b.thick / 2 };
			foreach (var p in b.pts) { k.x0 = min(k.x0, p.x); k.x1 = max(k.x1, p.x); k.y0 = min(k.y0, p.y); k.y1 = max(k.y1, p.y); }
			S.s.Add(k);
		}
		return S;
	}
	public static double segDist(double px, double py, V2 a, V2 b) {
		double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
		double t = l2 > 0 ? clamp(((px - a.x) * dx + (py - a.y) * dy) / l2, 0.0, 1.0) : 0;
		double ex = a.x + dx * t - px, ey = a.y + dy * t - py;
		return Math.Sqrt(ex * ex + ey * ey);
	}
	// is a ball of radius r at p (gun mm) into a part?
	public static bool inGun(Shape S, HV p, double r) {
		foreach (var k in S.s) {
			if (p.x < k.x0 - r || p.x > k.x1 + r || p.y < k.y0 - r || p.y > k.y1 + r || p.z < k.z0 - r || p.z > k.z1 + r) continue;
			if (sim.inPoly(p.x, p.y, k.b.pts)) return true;
			var P = k.b.pts;
			for (int i = 0; i < P.Count; i++) if (segDist(p.x, p.y, P[i], P[(i + 1) % P.Count]) < r) return true;
		}
		return false;
	}
	public static string whichOf(int side) { return side > 0 ? "firing" : "support"; }
	// bits of the hand (or one digit of it, digit >= 0) into the gun
	public static int clipsOf(Shape S, Design d, HandHold h, int side, int digit = -2) {
		if (!h.on) return 0;
		HandFrame f = handFrame(d, h, side);
		if (!f.on) return 0;
		DigitPose[] dg = newDigits();
		digitsOf(h, whichOf(side), dg, d);
		int n = 0;
		foreach (var b in handBones(dg)) {
			if (digit >= -1 && b.digit != digit) continue;
			double r = min(b.radius, 10.0) * 0.7;
			foreach (double t in new[] { 0.3, 0.65, 1.0 }) {
				var p = new HV(b.a.x + (b.b.x - b.a.x) * t, b.a.y + (b.b.y - b.a.y) * t, b.a.z + (b.b.z - b.a.z) * t);
				if (inGun(S, handToGun(f, p), r)) n++;
			}
		}
		return n;
	}
	static readonly double[] FULL = { 80, 95, 65 }, THUMB = { 30, 40, 35 };
	// curl each finger (and the thumb) from straight until it touches the gun, no further
	public static void wrapFingers(Shape S, Design d, HandHold h, int side) {
		if (!h.on) return;
		if (h.cradle) { cradleDigits(d, h, side, h.digits); h.digitsSet = true; return; }   // (round the part's underside)
		if (!h.digitsSet) { digitsOf(h, whichOf(side), h.digits, d); h.digitsSet = true; }
		for (int dg = 0; dg < DIGIT_COUNT; dg++) {
			DigitPose @base = h.digits[dg].Clone();
			double[] F = dg == DIGIT_THUMB ? THUMB : FULL;
			double best = 0;
			for (double t = 0; t <= 1.0001; t += 0.05) {
				DigitPose p = @base.Clone();
				for (int s = 0; s < 3; s++) p.bend[s] = F[s] * t;
				clampDigit(dg, p);
				h.digits[dg] = p;
				if (clipsOf(S, d, h, side, dg) > 0) break;
				best = t;
			}
			DigitPose q = @base.Clone();
			for (int s = 0; s < 3; s++) q.bend[s] = F[s] * best;
			clampDigit(dg, q);
			h.digits[dg] = q;
		}
	}
	public static void openFingers(Design d, HandHold h, int side, double k = 0.25) {
		if (!h.digitsSet) { digitsOf(h, whichOf(side), h.digits, d); h.digitsSet = true; }
		for (int dg = 0; dg < DIGIT_COUNT; dg++) { for (int s = 0; s < 3; s++) h.digits[dg].bend[s] *= k; clampDigit(dg, h.digits[dg]); }
	}
	// ---------------------------------------------------------------- your arms, head and body (0.10.0, the owner's: "check
	// that the weapon's things don't collide with the hands or player character"). A plain stand-in, in millimetres: the body
	// stands where the aiming hold puts it (its frame from the aiming eye), the arms reach for the hands with two bones from
	// the shoulders (as Pose does), the head a ball behind the eye, the chest a thick upright capsule. Worked in the "world"
	// of the hold: x forward, y up, z the gun's right, mm; the gun's own points are (x, -y, z) there, moved by an
	// animation's gun keys about the firing hand.
	public static HV vadd(HV a, HV b) => new HV(a.x + b.x, a.y + b.y, a.z + b.z);
	public static HV vsub(HV a, HV b) => new HV(a.x - b.x, a.y - b.y, a.z - b.z);
	public static HV vmul(HV a, double k) => new HV(a.x * k, a.y * k, a.z * k);
	public static double vdot(HV a, HV b) => a.x * b.x + a.y * b.y + a.z * b.z;
	public static HV vcross(HV a, HV b) => new HV(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	public static double vlen(HV a) => Math.Sqrt(vdot(a, a));
	public static HV vnorm(HV a) { double l = vlen(a); return l > 1e-12 ? vmul(a, 1 / l) : new HV(1, 0, 0); }
	public static HV rotAbout(HV v, HV k, double ang) {   // Rodrigues, k a unit axis
		double c = Math.Cos(ang), s = Math.Sin(ang);
		return vadd(vadd(vmul(v, c), vmul(vcross(k, v), s)), vmul(k, vdot(k, v) * (1 - c)));
	}
	public static HV rx(HV p, double a) { double c = Math.Cos(a), s = Math.Sin(a); return new HV(p.x, p.y * c - p.z * s, p.y * s + p.z * c); }
	public static HV ry(HV p, double a) { double c = Math.Cos(a), s = Math.Sin(a); return new HV(p.x * c + p.z * s, p.y, -p.x * s + p.z * c); }
	public static HV rz(HV p, double a) { double c = Math.Cos(a), s = Math.Sin(a); return new HV(p.x * c - p.y * s, p.x * s + p.y * c, p.z); }
	public const double DEG = 3.14159265358979 / 180;
	public class GunMove { public bool on = false; public double[] g = { 0, 0, 0, 0, 0, 0 }; public HV pv; }
	public static GunMove gunMoveOf(Design d, double[] g) {
		var m = new GunMove();
		for (int q = 0; q < 6; q++) { m.g[q] = g[q]; if (Math.Abs(g[q]) > 1e-9) m.on = true; }
		HandHold f = d.pose.firing;
		int fi = f.on ? d.bodyIndex(f.part) : -1;
		m.pv = f.on ? new HV(f.at.x, -f.at.y, fi >= 0 ? d.bodies[fi].z : 0) : new HV(0, 0, 0);
		return m;
	}
	// gun design mm -> the hold's world (the gun moved by the key), and back
	public static HV toWorld(GunMove m, HV p) {
		var w = new HV(p.x, -p.y, p.z);
		if (!m.on) return w;
		w = vsub(w, m.pv);
		w = ry(rz(rx(w, m.g[5] * DEG), m.g[3] * DEG), -m.g[4] * DEG);
		return vadd(vadd(w, m.pv), new HV(m.g[0], m.g[1], m.g[2]));
	}
	public static HV toGun(GunMove m, HV w) {
		if (m.on) {
			w = vsub(vsub(w, new HV(m.g[0], m.g[1], m.g[2])), m.pv);
			w = rx(rz(ry(w, m.g[4] * DEG), -m.g[3] * DEG), -m.g[5] * DEG);
			w = vadd(w, m.pv);
		}
		return new HV(w.x, -w.y, w.z);
	}
	public struct BodyFr {
		public HV o, f, u, r;
		public BodyFr(HV o, HV f, HV u, HV r) { this.o = o; this.f = f; this.u = u; this.r = r; }
		public HV at(double a, double b, double c) => vadd(o, vadd(vmul(f, a), vadd(vmul(u, b), vmul(r, c))));
	}
	public static BodyFr bodyFr(Design d) {
		BodyHold h = holdOf(d, HOLD_AIM);
		double y = h.yaw * DEG;
		return new BodyFr(new HV(h.eye.x, -h.eye.y, h.eyeZ), new HV(Math.Cos(y), 0, Math.Sin(y)), new HV(0, 1, 0), new HV(-Math.Sin(y), 0, Math.Cos(y)));
	}
	// a limb or part of the body as a capsule (in the gun's design mm), and what it is
	public struct Cap {   // what: 0/1 firing/support upper arm, 2/3 forearms, 4 head, 5 chest
		public HV a, b; public double r; public int what;
		public Cap(HV a, HV b, double r, int what) { this.a = a; this.b = b; this.r = r; this.what = what; }
	}
	// the arm from the shoulder to the wrist: two bones, the elbow out and down (Pose's reach)
	public static void armOf(BodyFr F, int k, HV wrist, HandHold h, out HV S, out HV E, bool shouldered = false) {
		double elbowDeg = h.elbow;
		AnimBody B = animBody();
		double[] s = B.shoulder[k];
		S = F.at(s[0], s[1], s[2]);
		double L1 = B.upper[k], L2 = B.fore[k];
		HV dd = vsub(wrist, S);
		double dist = vlen(dd);
		if (dist < 1e-6) { E = S; return; }
		if (dist > L1 + L2 - 1e-3) { double push = min(dist - (L1 + L2) + 1e-3, 70.0); S = vadd(S, vmul(dd, push / dist)); dd = vsub(wrist, S); dist = vlen(dd); }
		HV dir = vmul(dd, 1 / dist);
		dist = min(dist, L1 + L2 - 1e-3);
		double a = (L1 * L1 - L2 * L2 + dist * dist) / (2 * dist), hh = Math.Sqrt(max(0.0, L1 * L1 - a * a));
		double[] pw = new double[3];
		elbowPole(h, k == 0 ? 1 : -1, pw, shouldered);   // (core hand.cpp: as Pose has it)
		HV pole = vadd(vmul(F.f, pw[0]), vadd(vmul(F.u, pw[1]), vmul(F.r, pw[2])));
		HV p = vsub(pole, vmul(dir, vdot(pole, dir)));
		if (vlen(p) < 1e-6) p = new HV(0, -1, 0);
		p = vnorm(p);
		if (elbowDeg != 0) { double sg = vdot(vcross(dir, p), F.u) >= 0 ? 1 : -1; p = rotAbout(p, dir, sg * elbowDeg * DEG); }
		E = vadd(vadd(S, vmul(dir, a)), vmul(p, hh));
	}
	// the wrist of a hand (in the hold's world): on the gun where its hold puts it, or off it (placed, or hanging at the side)
	public static HV wristOf(Design d, BodyFr F, GunMove m, HandHold h, int k) {
		if (h.on) {
			HandFrame f = handFrame(d, h, k == 0 ? 1 : -1);
			if (f.on) return toWorld(m, handToGun(f, handWrist()));
		}
		if (h.free) return F.at(h.pos[0], h.pos[1], h.pos[2]);
		double[] s = animBody().shoulder[k];
		return F.at(s[0] + 30, s[1] - 555, s[2] + (k == 0 ? 22 : -22));
	}
	public static List<Cap> bodyCaps(Design d, AnimHands H) {
		var @out = new List<Cap>();
		BodyFr F = bodyFr(d);
		GunMove m = gunMoveOf(d, H.gun);
		for (int k = 0; k < 2; k++) {
			HandHold h = k == 0 ? H.firing : H.support;
			HV w = wristOf(d, F, m, h, k);
			armOf(F, k, w, h, out HV S, out HV E, d.pose.butt.on);
			@out.Add(new Cap(toGun(m, S), toGun(m, E), 44, k));
			@out.Add(new Cap(toGun(m, E), toGun(m, w), 36, 2 + k));
		}
		@out.Add(new Cap(toGun(m, F.at(-85, 20, -32)), toGun(m, F.at(-85, 20, -32)), 82, 4));   // the head, behind the eye
		@out.Add(new Cap(toGun(m, F.at(-200, -250, -32)), toGun(m, F.at(-200, -560, -32)), 115, 5));   // the chest
		return @out;
	}
	// points along a capsule to test, each with its radius
	public static void capPoints(Cap c, Action<HV, double> fn) {
		double Ln = vlen(vsub(c.b, c.a));
		int n = max(1, (int)Math.Ceiling(Ln / 25));
		for (int i = 0; i <= n; i++) {
			double t = (double)i / n;
			if (c.what <= 3 && t > 0.92) continue;   // (an arm's last bit is the wrist, inside the hand: the hand's own bones count it)
			fn(vadd(c.a, vmul(vsub(c.b, c.a), t)), c.r * 0.75);
		}
	}
	// bits of the arms inside the gun as it stands (not counting what the hold already has)
	public static int armClips(Shape S, Design d, AnimHands H) {
		int n = 0;
		foreach (var c in bodyCaps(d, H)) {
			if (c.what > 3) continue;   // (the head and chest against a stock or a grip are the pose's business)
			capPoints(c, (p, r) => { if (inGun(S, p, r)) n++; });
		}
		return n;
	}
	// (HandHold& handOf / bool& gripOf in C++: references to the key's own)
	public static ref HandHold handOf(AnimKey k, int hand) { if (hand == 0) return ref k.firing; return ref k.support; }
	public static ref bool gripOf(AnimKey k, int hand) { if (hand == 0) return ref k.gripF; return ref k.gripS; }
	public static void sortKeys(Animation a) {   // std::stable_sort by time (OrderBy is stable)
		var sorted = a.keys.OrderBy(k => k.t).ToList();
		a.keys.Clear(); a.keys.AddRange(sorted);
	}
	public static AnimKey keyAt(Design d, Animation a, double t) {   // a key that changes nothing: where everything is at t
		AnimHands H = animAt(d, a, t);
		var k = new AnimKey(); k.t = t; k.firing = H.firing.Clone(); k.support = H.support.Clone(); k.gripF = H.gripF; k.gripS = H.gripS; k.turn = H.turn;
		for (int q = 0; q < 6; q++) k.gun[q] = H.gun[q];
		return k;
	}
	// bits of hand into the gun over the animation, beyond what each hand's own hold already has; a gripping hand rides
	// with its part, so it's counted once where it takes hold rather than against the part as drawn at rest
	public static int scanClips(Shape S, Design d, Animation a, double dt) { double wt = 0; int wh = 0; return scanClips(S, d, a, dt, ref wt, ref wh, false); }
	public static int scanClips(Shape S, Design d, Animation a, double dt, ref double worstT, ref int worstHand, bool worstFree) {
		if (a.keys.Count == 0) return 0;
		int[] @base = { clipsOf(S, d, d.pose.firing, 1), clipsOf(S, d, d.pose.support, -1) };
		// (0.10.0) the arms too, beyond what they have in the hold (a forearm under a fore-end is the hold's own)
		var rest = new AnimHands(); rest.firing = d.pose.firing.Clone(); rest.support = d.pose.support.Clone();
		int armBase = armClips(S, d, rest);
		int total = 0, worst = 0;
		double end = animLength(a);
		bool[] counted = { false, false };
		for (double t = 0; t <= end + 1e-9; t += dt) {
			AnimHands H = animAt(d, a, t);
			for (int k = 0; k < 2; k++) {
				HandHold h = k == 0 ? H.firing : H.support;
				bool grip = k == 0 ? H.gripF : H.gripS;
				if (grip && counted[k]) continue;
				int c = max(0, clipsOf(S, d, h, k == 0 ? 1 : -1) - @base[k]);
				if (grip) counted[k] = true;
				total += c;
				if (c > worst && !(worstFree && grip)) { worst = c; worstT = t; worstHand = k; }
			}
			int ac = max(0, armClips(S, d, H) - armBase);
			if (ac > 0) {
				total += ac;
				// (the arm of the hand that's off the gun or not holding, as the one to lift)
				int k = (!H.gripS && H.support.on) ? 1 : (!H.gripF && H.firing.on) ? 0 : -1;
				if (k >= 0 && ac > worst) { worst = ac; worstT = t; worstHand = k; }
			}
		}
		return total;
	}
	// a hand passing through the gun between keys is lifted off its side there (a key in the middle of that stretch)
	public static void route(Shape S, Design d, Animation a) {
		for (int pass = 0; pass < 8; pass++) {
			double wt = -1; int wh = -1;
			int c = scanClips(S, d, a, 0.02, ref wt, ref wh, true);   // (where a hand holds its part, it is where the part is: not moved)
			if (c == 0 || wt < 0 || wh < 0) return;
			// already a key right there? lift that one further
			int at = -1;
			for (int i = 0; i < a.keys.Count; i++) if (Math.Abs(a.keys[i].t - wt) < 0.03) at = i;
			if (at < 0) { a.keys.Add(keyAt(d, a, wt)); sortKeys(a); for (int i = 0; i < a.keys.Count; i++) if (Math.Abs(a.keys[i].t - wt) < 1e-9) at = i; }
			if (at < 0) return;
			HandHold h = handOf(a.keys[at], wh);
			if (!h.on) return;
			h.dz += 30;
			openFingers(d, h, wh == 0 ? 1 : -1, 0.5);
		}
	}
	// ---------------------------------------------------------------- the gun as it moves (0.10.0)
	// The animation played through the physics, and at moments of it where each moving part has got to (not rounds, cases or
	// magazines), and which part each hand has hold of. A point of the hands, arms, head or body that a moving part has
	// come into (inside it where it is then, not where it's drawn) is a clash: a slide coming back into the web of the
	// hand, a bolt handle into the face, a charging handle through the support arm.
	// (the part's own copy: the physics' copy of the design it came from is gone once the recording ends; reading
	// through a pointer into it made the made-for-you animations come out differently from run to run)
	public struct PartAt {   // (b: std::shared_ptr<const BodyDef> in C++, a copy of the part)
		public BodyDef b; public double x, y, a, x0, y0; public int root;
		public PartAt(BodyDef b, double x, double y, double a, double x0, double y0, int root) { this.b = b; this.x = x; this.y = y; this.a = a; this.x0 = x0; this.y0 = y0; this.root = root; }
	}
	public class Moment { public double t = 0; public List<PartAt> parts = new(); public int[] grip = { -1, -1 }; }
	public static List<Moment> record(Design d0, Animation a, string slot, bool emptyMag) {
		var @out = new List<Moment>();
		Design d = d0.Clone();
		d.anims[slot] = a.Clone();
		var S = sim.build(d);
		if (S == null) return @out;
		sim.run(S, 0.3);
		if (emptyMag) {
			sim.Body m0 = sim.seatedMag(S);
			if (m0 != null) m0.rounds = 0;
			S.chambered = false;
		}
		sim.playAnim(S, slot, true);
		int rootOf(sim.Body b) {   // (its index in S.bodies: pointer arithmetic in C++)
			sim.Body r = b.root ?? b;
			for (int i = 0; i < S.bodies.Count; i++) if (ReferenceEquals(S.bodies[i], r)) return i;
			return -1;
		}
		double next = 0;
		var kept = new List<(BodyDef first, BodyDef second)>();   // one copy of each moving part
		BodyDef keep(BodyDef bd) {
			foreach (var k in kept) if (ReferenceEquals(k.first, bd)) return k.second;
			kept.Add((bd, bd.Clone()));
			return back(kept).second;
		}
		for (int i = 0; i < 1500 && sim.animPlaying(S); i++) {
			sim.run(S, 0.01);
			if (S.animT < next) continue;
			next = S.animT + 0.04;
			var m = new Moment(); m.t = S.animT;
			var seen = new List<BodyDef>();
			foreach (var b in S.bodies) {
				if (b.gone || b.@fixed || b.isRound || b.isCase || b.isMag || b.d == null || b.d.magazine) continue;
				if (hypot(b.x - b.x0, b.y - b.y0) < 0.0005 && Math.Abs(b.a) < 0.01) continue;   // (hasn't moved: as drawn)
				if (seen.Any(x => ReferenceEquals(x, b.d))) continue;   // (a carved part's slabs move together)
				seen.Add(b.d);
				m.parts.Add(new PartAt(keep(b.d), b.x, b.y, b.a, b.x0, b.y0, rootOf(b)));
			}
			for (int k = 0; k < 2; k++) { var h = S.animHand[k]; if (h.on && h.b != null) m.grip[k] = rootOf(h.b); }
			@out.Add(m);
		}
		return @out;
	}
	public static bool inPart(BodyDef b, HV p, double r) {
		if (b.pts.Count < 3 || p.z < b.z - b.thick / 2 - r || p.z > b.z + b.thick / 2 + r) return false;
		if (sim.inPoly(p.x, p.y, b.pts)) return true;
		var P = b.pts;
		for (int i = 0; i < P.Count; i++) if (segDist(p.x, p.y, P[i], P[(i + 1) % P.Count]) < r) return true;
		return false;
	}
	// a point (gun mm) inside a part where it has moved to, but not where it's drawn
	public static bool movedInto(PartAt q, HV p, double r) {
		double lx = p.x / 1000 - q.x, ly = p.y / 1000 - q.y, c = Math.Cos(-q.a), s = Math.Sin(-q.a);
		var bk = new HV((c * lx - s * ly + q.x0) * 1000, (s * lx + c * ly + q.y0) * 1000, p.z);
		return inPart(q.b, bk, r) && !inPart(q.b, p, r);
	}
	public struct Clash { public int n; public double t; public int who; public V2 from; public HV at; }   // who: 0/1 that hand or arm, 2 head or body
	public static Clash bodyClashes(Design d, Animation a, List<Moment> rec, Shape S) {
		var C = new Clash { n = 0, t = -1, who = -1, from = new V2(0, 0) };
		int worst = 0;
		// the head and body against the gun as it stands, beyond the hold's own (a stock against the cheek)
		var rest = new AnimHands(); rest.firing = d.pose.firing.Clone(); rest.support = d.pose.support.Clone();
		int restHead = 0;
		foreach (var c in bodyCaps(d, rest)) if (c.what >= 4) capPoints(c, (p, r) => { if (inGun(S, p, r * 0.8)) restHead++; });
		foreach (var m in rec) {
			AnimHands H = animAt(d, a, m.t);
			int[] cnt = { 0, 0, 0 };
			V2[] from = new V2[3]; HV[] at = new HV[3];
			void test(int who, int skipRoot, HV p, double r) {
				foreach (var q in m.parts) {
					if (q.root == skipRoot) continue;
					if (movedInto(q, p, r)) { cnt[who]++; from[who] = new V2(q.x * 1000, q.y * 1000); at[who] = p; return; }
				}
			}
			for (int k = 0; k < 2; k++) {   // the hands' bones
				HandHold h = k == 0 ? H.firing : H.support;
				if (!h.on) continue;
				HandFrame f = handFrame(d, h, k == 0 ? 1 : -1);
				if (!f.on) continue;
				DigitPose[] dg = newDigits();
				digitsOf(h, whichOf(k == 0 ? 1 : -1), dg, d);
				foreach (var b in handBones(dg)) {
					double r = min(b.radius, 10.0) * 0.7;
					foreach (double t in new[] { 0.3, 0.65, 1.0 }) test(k, m.grip[k], handToGun(f, new HV(b.a.x + (b.b.x - b.a.x) * t, b.a.y + (b.b.y - b.a.y) * t, b.a.z + (b.b.z - b.a.z) * t)), r);
				}
			}
			int head = 0;
			foreach (var c in bodyCaps(d, H)) {
				if (c.what <= 3) { int k = c.what % 2; capPoints(c, (p, r) => { test(k, m.grip[k], p, r); }); }
				else capPoints(c, (p, r) => { test(2, -1, p, r); if (inGun(S, p, r * 0.8)) head++; });
			}
			if (head > restHead) { cnt[2] += head - restHead; }
			for (int w = 0; w < 3; w++) {
				C.n += cnt[w];
				if (cnt[w] > worst) { worst = cnt[w]; C.t = m.t; C.who = w; C.from = from[w]; C.at = at[w]; }
			}
		}
		return C;
	}
	// Clashes found are moved out of the way, a step at a time, the whole animation checked again after each:
	// a hand that isn't holding the action (the firing hand on the grip) shifts away from what came into it; a hand that
	// is holding it is lifted off the gun's side where the clash is; the head or body: the gun is held further forward.
	public static void clearBody(Design d, Animation a, string slot, bool emptyMag, ref AutoAnimReport R) {
		if (a.keys.Count == 0) return;
		Shape S = shapeOf(d);
		double pushed = 0;
		List<Moment> rec = record(d, a, slot, emptyMag);
		Clash C = bodyClashes(d, a, rec, S);
		for (int pass = 0; pass < 6 && C.n > 0; pass++) {
			if (C.who == 2) {
				if (pushed >= 90) break;
				foreach (var k in a.keys) k.gun[0] += 15;
				pushed += 15;
			} else {
				int k = C.who;
				AnimHands H = animAt(d, a, C.t);
				bool grip = k == 0 ? H.gripF : H.gripS;
				if (grip) {   // lifted off the side at that moment
					int at = -1;
					for (int i = 0; i < a.keys.Count; i++) if (Math.Abs(a.keys[i].t - C.t) < 0.05) at = i;
					if (at < 0) { a.keys.Add(keyAt(d, a, C.t)); sortKeys(a); for (int i = 0; i < a.keys.Count; i++) if (Math.Abs(a.keys[i].t - C.t) < 1e-9) at = i; }
					if (at < 0) break;
					handOf(a.keys[at], k).dz += 10;
				} else {      // the resting hand shifts away from it, all through
					double dx = C.at.x - C.from.x, dy = C.at.y - C.from.y, l = hypot(dx, dy);
					if (l < 1e-6) { dx = 0; dy = 1; l = 1; }
					bool moved = false;
					string restPart = (k == 0 ? H.firing : H.support).part;
					foreach (var key in a.keys) {
						HandHold h = handOf(key, k);
						if (!h.on || h.free) continue;
						if ((k == 0 ? key.gripF : key.gripS) || h.part != restPart) continue;   // (only where it rests there, not its hold on the action)
						h.at.x += dx / l * 4; h.at.y += dy / l * 4; moved = true;
					}
					if (!moved) break;
				}
			}
			rec = record(d, a, slot, emptyMag);
			C = bodyClashes(d, a, rec, S);
		}
		R.bodyChecked = true;
		R.bodyHits = C.n;
	}
	// play an animation on the gun and see how far the action opens, and whether it ends home
	public struct Played { public double opened, end; public bool home, magIn, chambered; }
	public static Played play(Design d0, Animation a, string slot, bool emptyMag) {
		Design d = d0.Clone();
		d.anims[slot] = a.Clone();
		var r = new Played();
		var S = sim.build(d);
		if (S == null) return r;
		sim.run(S, 0.3);
		if (emptyMag) {
			sim.Body m0 = sim.seatedMag(S);
			if (m0 != null) m0.rounds = 0;
			S.chambered = false;
		}
		sim.playAnim(S, slot, true);   // (exactly this one, not another version)
		for (int i = 0; i < 800 && sim.animPlaying(S); i++) { sim.run(S, 0.01); r.opened = max(r.opened, sim.breechGap(S)); }
		sim.run(S, 0.6);
		r.end = sim.breechGap(S);
		r.home = r.end < 1.5;
		sim.Body m = sim.seatedMag(S);
		r.magIn = m != null && m.rounds > 0;
		r.chambered = S.chambered;
		return r;
	}
	// which hand takes hold in an animation (the first that grips), or -1
	public static int grippingHand(Animation a) {
		foreach (var k in a.keys) { if (k.gripS) return 1; if (k.gripF) return 0; }
		return -1;
	}
	// the plain way's keys made gentler on the gun: a hand comes in lifted off the side with its fingers open, takes hold
	// with its fingers curled round the part to touch, and leaves the same way
	public static Animation dressed(Shape S, Design d, Animation plain, double slow, double longer, bool overhand) {
		Animation a = plain.Clone();
		int hand = grippingHand(a);
		if (hand < 0 || a.keys.Count == 0) return a;
		int side = hand == 0 ? 1 : -1;
		// slower, and a longer pull (the farthest key pulled on past where the plain way stops)
		double t0 = a.keys[0].t;
		foreach (var k in a.keys) k.t = t0 + (k.t - t0) * slow;
		if (longer > 0) {
			V2 g0 = handOf(a.keys[0], hand).at;
			foreach (var k in a.keys) {
				HandHold h = handOf(k, hand);
				double dx = h.at.x - g0.x, dy = h.at.y - g0.y, Ln = hypot(dx, dy);
				if (Ln > 3) { h.at.x += dx / Ln * longer; h.at.y += dy / Ln * longer; }
			}
		}
		// the grip: a slide (not a handle, not a turning bolt) is taken overhand, palm on its side, fingers over its top
		if (overhand) {
			foreach (var k in a.keys) {
				HandHold h = handOf(k, hand);
				h.angle = 0; h.under = true; h.cradle = false;
			}
		}
		// the way the hand lies on the part where it takes hold: of eight turns of the grip line (and lifted off the side a
		// little if it must be), the one whose fingers, curled to touch, end up clearest of the gun; the nearest to the plain
		// way's on a tie
		foreach (var k0 in a.keys) {
			if (!gripOf(k0, hand)) continue;
			HandHold h0 = handOf(k0, hand).Clone();
			double bestA = h0.angle, bestDz = h0.dz; bool bestUnder = h0.under, bestCradle = h0.cradle; int bestC = 1 << 30; double bestTurn = 1e9;
			for (int lift = 0; lift < 3 && bestC > 0; lift++)
				for (int q = 0; q < 8; q++) {
					for (int u = 0; u < 2; u++) {
						HandHold h = h0.Clone();
						h.angle = fmod(h0.angle + q * 45, 360.0); h.dz = h0.dz + lift * 6;
						// the other way of lying on it: a cradled hand (under the part) tried on its side instead, which
						// costs more (it's the way it was posed that's wanted); else knuckles at the top edge or not
						if (h0.cradle) { if (u != 0) { h.cradle = false; h.under = true; } }
						else h.under = u != 0 ? !h0.under : h0.under;
						h.digitsSet = false;
						wrapFingers(S, d, h, side);
						int c = clipsOf(S, d, h, side);
						double turn = Math.Abs(remainder(h.angle - h0.angle, 360.0)) + lift * 20 + u * (h0.cradle ? 30 : 10);
						if (c < bestC || (c == bestC && turn < bestTurn)) { bestC = c; bestA = h.angle; bestDz = h.dz; bestUnder = h.under; bestCradle = h.cradle; bestTurn = turn; }
					}
				}
			foreach (var k in a.keys) { HandHold h = handOf(k, hand); h.angle = bestA; h.under = bestUnder; h.cradle = bestCradle; h.dz += bestDz - h0.dz; }
			break;
		}
		// fingers round the part where it takes hold (the same all the way through the pull: they ride with it)
		HandHold held = new HandHold();
		bool have = false;
		foreach (var k in a.keys) {
			HandHold h = handOf(k, hand);
			if (gripOf(k, hand)) {
				if (!have) { wrapFingers(S, d, h, side); held = h.Clone(); have = true; }
				else { h.digitsSet = true; for (int q = 0; q < DIGIT_COUNT; q++) h.digits[q] = held.digits[q].Clone(); }
			} else if (have) { h.digitsSet = true; for (int q = 0; q < DIGIT_COUNT; q++) h.digits[q] = held.digits[q].Clone(); openFingers(d, h, side, 0.4); }
		}
		// in and out: lifted off the side, fingers open
		AnimKey @in = a.keys[0].Clone(), @out = back(a.keys).Clone();
		foreach (var k in a.keys) k.t += 0.2;
		@in.t = max(0.05, a.keys[0].t - 0.2);
		gripOf(@in, hand) = false; @in.turn = -1;
		{ HandHold h = handOf(@in, hand); h.dz += 30; if (have) { h.digitsSet = true; for (int q = 0; q < DIGIT_COUNT; q++) h.digits[q] = held.digits[q].Clone(); } openFingers(d, h, side, 0.2); }
		@out.t = back(a.keys).t + 0.18;
		gripOf(@out, hand) = false; @out.turn = -1;
		{ HandHold h = handOf(@out, hand); h.dz += 30; openFingers(d, h, side, 0.3); }
		a.keys.Insert(0, @in);
		a.keys.Add(@out);
		// off its own hold and back onto it straight out from the gun's side, the fingers as the hold has them (a hold that
		// already has its fingers in a part only closes the gap, not sweeping them through on the way)
		HandHold hold = hand == 0 ? d.pose.firing : d.pose.support;
		if (hold.on) {
			foreach (var k in a.keys) k.t += 0.12;
			AnimKey up = keyAt(d, a, 0), down = keyAt(d, a, 0);
			up.t = 0.1; down.t = back(a.keys).t + 0.2;
			foreach (AnimKey k in new[] { up, down }) {
				handOf(k, hand) = hold.Clone();
				HandHold h = handOf(k, hand);
				h.dz += 22;
				if (!h.digitsSet) { digitsOf(hold, whichOf(side), h.digits, d); h.digitsSet = true; }
				// (0.10.29) fingers wrapped round to the far side of a grip are pulled into it when the hand lifts off:
				// opened just enough that the lifted hand is no deeper in the gun than the hold itself
				int own = clipsOf(S, d, hold, side);
				DigitPose[] wrapped = new DigitPose[DIGIT_COUNT];
				for (int q = 0; q < DIGIT_COUNT; q++) wrapped[q] = h.digits[q].Clone();
				for (double open = 0.9; open > 0.25 && clipsOf(S, d, h, side) > own; open -= 0.1) {
					for (int q = 0; q < DIGIT_COUNT; q++) h.digits[q] = wrapped[q].Clone();
					openFingers(d, h, side, open);
				}
				gripOf(k, hand) = false; k.turn = -1;
			}
			a.keys.Insert(0, up);
			a.keys.Add(down);
		}
		sortKeys(a);
		route(S, d, a);
		return a;
	}
	public static bool slideLike(sim.Sim S) {   // the action is pulled straight back by its own body (not a handle, not a bolt that turns, not hinged)
		if (S.BR == null) return false;
		foreach (var b in S.bodies) if (b.d != null && b.d.ctrl == "handle" && !b.@fixed) return false;
		sim.Body B = S.BR.root ?? S.BR;
		return B.invIr <= 0 && B.d != null && !B.d.rollOn;
	}
	// (0.10.6) the key after which the action is widest open, played through the physics (the hand's farthest key can come
	// after the bolt is home again: the single-shot bolt action was loaded into a shut chamber); `fallback` if none opens
	public static int widestOpenKey(Design d, Animation a, int worker, int fallback) {
		const string slot = "auto:widest";
		Design dw = d.Clone(); dw.anims[slot] = a.Clone();
		var Sw = sim.build(dw);
		if (Sw == null) return fallback;
		sim.run(Sw, 0.3);
		sim.playAnim(Sw, slot, true);
		var widest = listOf(a.keys.Count, -1.0);
		int done = 0;   // how open it is as each key is reached (the hand has got there and holds it)
		for (int i = 0; i < 2000 && sim.animPlaying(Sw); i++) {
			sim.run(Sw, 0.01);
			for (; done < Sw.animKeysDone && done < widest.Count; done++) widest[done] = sim.breechGap(Sw);
		}
		int best = -1;
		for (int k = 0; k < widest.Count; k++) {
			bool held = worker == 0 ? a.keys[k].gripF : a.keys[k].gripS;
			if (held && widest[k] > 2 && (best < 0 || widest[k] > widest[best] + 0.5)) best = k;
		}
		return best >= 0 ? best : fallback;
	}
	struct Try { public double slow, longer; public bool over; public Try(double slow, double longer, bool over) { this.slow = slow; this.longer = longer; this.over = over; } }
	public static Animation workAction(Design d, ref AutoAnimReport R, string slot) {
		var Sp = sim.build(d);
		if (Sp == null) { R.note = "The gun couldn't be built."; return new Animation(); }
		sim.run(Sp, 0.2);
		Animation plain = sim.autoWorkAction(Sp);
		if (plain.keys.Count == 0) { R.note = "Nothing to work: this gun has no moving breech."; return new Animation(); }
		Shape S = shapeOf(d);
		Played @ref = play(d, plain, slot, false);
		R.needed = @ref.opened;
		R.clipsBefore = scanClips(S, d, plain, 0.02);
		bool slide = slideLike(Sp);
		var tries = new List<Try>();
		if (slide) tries.Add(new Try(1.0, 0, true));
		tries.Add(new Try(1.0, 0, false));
		tries.Add(new Try(1.4, 8, slide));
		tries.Add(new Try(1.4, 8, false));
		Animation best = new Animation(); double bestScore = -1e18; Played bestP = new Played();
		foreach (var t in tries) {
			Animation a = dressed(S, d, plain, t.slow, t.longer, t.over);
			Played p = play(d, a, slot, false);
			int c = scanClips(S, d, a, 0.02);
			bool works = p.opened >= @ref.opened * 0.9 - 0.5 && p.home;
			double score = (works ? 1e6 : 0) - c * 10 - t.slow * 5 - t.longer;
			if (score > bestScore) { bestScore = score; best = a; bestP = p; R.clipsAfter = c; }
			if (works && c == 0) break;
		}
		clearBody(d, best, slot, false, ref R);
		R.opened = bestP.opened;
		R.ok = bestP.opened >= @ref.opened * 0.9 - 0.5 && bestP.home;
		if (R.ok && @ref.opened < 1) R.note = "Made. (This action hardly opens by hand: the plain way doesn't open it either.)";
		else if (R.ok) R.note = sprintf("Made: the action opens %.0f mm and comes home.", bestP.opened);
		else if (!bestP.home) R.note = sprintf("Made, but the action didn't come home afterwards (%.1f mm open): check its spring or what it rubs on.", bestP.end);
		else R.note = sprintf("Made, but the hand only opens it %.0f mm of the %.0f mm the plain way does.", bestP.opened, @ref.opened);
		return best;
	}
	// stripper clips: the action worked open and held there, the support hand fetches a clip from the belt, sets it over the
	// magazine, the thumb strips the rounds in, the empty clip is thrown away, and the action is closed on the top round
	public static BodyDef clipMagOf(Design d) {
		foreach (var b in d.bodies) if (b.magazine && b.clip == "stripper") return b;
		return null;
	}
	// the clip's trip, put into a work-the-action animation at the moment it's furthest open (false: why not, in `why`)
	public static bool insertClipTrip(Design d, BodyDef mag, Animation a, ref string why) {
		int worker = grippingHand(a), hand = d.pose.support.on ? 1 : 0, side = hand == 0 ? 1 : -1;
		if (worker < 0) { why = "Nothing takes hold of the action to open it."; return false; }
		// the moment it's furthest open: the working hand furthest from where it took hold
		V2 g0 = handOf(a.keys[0], worker).at;
		int kb = 0; double far = -1;
		for (int i = 0; i < a.keys.Count; i++) {
			V2 p = handOf(a.keys[i], worker).at;
			double dd = hypot(p.x - g0.x, p.y - g0.y);
			if (dd > far + 1e-6) { far = dd; kb = i; }
		}
		kb = widestOpenKey(d, a, worker, kb);
		bool grips = worker == 0 ? a.keys[kb].gripF : a.keys[kb].gripS;
		bool sameHand = worker == hand;
		bool letGoAfter = kb + 1 < a.keys.Count && !(worker == 0 ? a.keys[kb + 1].gripF : a.keys[kb + 1].gripS) && kb + 2 >= a.keys.Count;
		if (sameHand && letGoAfter) { why = "The same hand opens the action and would load the clip, and its spring closes it when let go: R still loads a clip without the animation."; return false; }
		// where the clip goes: over the top of the magazine
		double x0 = 1e9, x1 = -1e9, y0 = 1e9;
		foreach (var p in mag.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); }
		V2 top = new V2((x0 + x1) / 2, y0);
		if (mag.gen.on) top = mag.gen.top;
		double gunTop = top.y;
		foreach (var b in d.bodies) foreach (var p in b.pts) if (Math.Abs(p.x - top.x) < 25) gunTop = min(gunTop, p.y);
		HandHold @base = (hand == 0 ? d.pose.firing : d.pose.support).Clone();
		HandHold over = @base.Clone();
		over.on = true; over.free = false; over.part = mag.id; over.angle = 0; over.under = false; over.cradle = false; over.dz = 0; over.twist = 0; over.elbow = 0;
		over.at = new V2(top.x, gunTop - 30);
		openFingers(d, over, side, 0.3);
		double tb = a.keys[kb].t, t = tb;
		AnimKey hold = a.keys[kb].Clone();
		hold.@event = "";
		// (0.10.15, the owner's: "there needs to be a way to lock it back because it can't feed") the hand that holds it open
		// goes for the clip: with a bolt catch, it's locked back first and let go when the hand comes back to close it
		// (before, the slide slammed shut while the hand was away and the clip was stripped into a closed action)
		bool lockIt = sameHand && d.breech.holdOpen;
		if (lockIt && empty(a.keys[kb].@event)) a.keys[kb].@event = "lockback";
		var add = new List<AnimKey>();
		void mk(double dt, HandHold h, string ev) {
			AnimKey k = hold.Clone(); t += dt; k.t = t; handOf(k, hand) = h.Clone(); if (ev != null) k.@event = ev;
			if (sameHand) gripOf(k, worker) = false;   // (let go of the action meanwhile)
			else gripOf(k, worker) = grips;
			add.Add(k);
		}
		HandHold belt = @base.Clone(); belt.on = false; belt.free = true; belt.pos[0] = 80; belt.pos[1] = -560; belt.pos[2] = side * 170;
		HandHold lifted = over.Clone(); lifted.at.y -= 30;
		HandHold pressed = over.Clone(); pressed.at.y += 10;
		mk(0.4, belt, "clipin");     // a clip from the belt
		mk(0.45, lifted, null);      // brought over the action
		mk(0.2, over, "strip");      // set in the guides: the thumb pushes the rounds down
		mk(0.45, pressed, null);
		mk(0.12, pressed, "clipout");  // the empty clip flicked away
		mk(0.2, lifted, null);
		if (sameHand) {   // back onto the action to close it
			AnimKey k = hold.Clone(); t += 0.25; k.t = t; if (lockIt) k.@event = "release"; add.Add(k);
		} else {
			AnimKey k = hold.Clone(); t += 0.3; k.t = t; handOf(k, hand) = @base.Clone(); add.Add(k);
		}
		double shift = t - tb + 0.05;
		for (int i = kb + 1; i < a.keys.Count; i++) a.keys[i].t += shift;
		foreach (var k in add) a.keys.Add(k);
		sortKeys(a);
		return true;
	}
	public static Animation clipReload(Design d, BodyDef mag, ref AutoAnimReport R, bool empty) {
		var w = new AutoAnimReport();
		Animation a = workAction(d, ref w, empty ? "reload_empty" : "reload");
		if (a.keys.Count == 0) { R.note = w.note; return new Animation(); }
		string why = "";
		if (!insertClipTrip(d, mag, a, ref why)) { R.note = why; return new Animation(); }
		Shape S = shapeOf(d);
		// tried with the magazine empty and nothing chambered: rounds should go in and one should end up in the chamber
		Design dd = d.Clone(); dd.anims[empty ? "reload_empty" : "reload"] = a.Clone();
		int @in = 0; bool ch = false;
		{
			var Sp = sim.build(dd);
			if (Sp != null) {
				sim.run(Sp, 0.3);
				sim.Body m = sim.seatedMag(Sp);
				if (m != null) m.rounds = 0;
				foreach (var b in Sp.bodies) if (b.builtInMag) b.rounds = 0;
				Sp.chambered = false;
				sim.playAnim(Sp, empty ? "reload_empty" : "reload", true);
				for (int i = 0; i < 1200 && sim.animPlaying(Sp); i++) sim.run(Sp, 0.01);
				sim.run(Sp, 0.6);
				foreach (var b in Sp.bodies) if ((b.builtInMag || b.isMag) && !b.gone && b.d != null && b.d.id == mag.id) @in += b.rounds;
				ch = Sp.chambered;
				@in += ch ? 1 : 0;
			}
		}
		clearBody(d, a, empty ? "reload_empty" : "reload", true, ref R);
		R.clipsAfter = scanClips(S, d, a, 0.02);
		R.ok = @in > 0 && ch;
		if (R.ok) R.note = sprintf("Made: the action's opened, a clip of %d stripped in, and it closes on the top round.", max(1, mag.clipSize));
		else if (@in > 0) R.note = "Made: a clip goes in, but no round was chambered after: check it feeds when worked by hand.";
		else R.note = "Made, but no rounds went in: the action may not open far enough for the clip.";
		return a;
	}
	// (0.10.0, the owner's: "the animation maker needs to be able to make reload animations") a gun with no magazine to
	// change: a built-in magazine (a tube, an internal box) or none at all. The action is worked open and held there, the
	// other hand fetches rounds from the belt and pushes them in where they go (the built-in magazine's end nearest the
	// breech, else the open chamber), a trip a round (five at most: the last tops it up), and the action is closed.
	public static BodyDef builtInMagOf(Design d) {
		foreach (var b in d.bodies) if (b.magazine && b.magFixed) return b;
		return null;
	}
	public static Animation handReload(Design d, ref AutoAnimReport R, bool empty) {
		string slot = empty ? "reload_empty" : "reload";
		var w = new AutoAnimReport();
		Animation a = workAction(d, ref w, slot);
		if (a.keys.Count == 0) { R.note = w.note; return new Animation(); }
		int worker = grippingHand(a), hand = d.pose.support.on ? 1 : 0, side = hand == 0 ? 1 : -1;
		if (worker < 0) { R.note = "Nothing takes hold of the action to open it."; return new Animation(); }
		V2 g0 = handOf(a.keys[0], worker).at;
		int kb = 0; double far = -1;
		for (int i = 0; i < a.keys.Count; i++) {
			V2 p = handOf(a.keys[i], worker).at;
			double dd0 = hypot(p.x - g0.x, p.y - g0.y);
			if (dd0 > far + 1e-6) { far = dd0; kb = i; }
		}
		kb = widestOpenKey(d, a, worker, kb);
		bool grips = worker == 0 ? a.keys[kb].gripF : a.keys[kb].gripS;
		bool sameHand = worker == hand;
		bool letGoAfter = kb + 1 < a.keys.Count && !(worker == 0 ? a.keys[kb + 1].gripF : a.keys[kb + 1].gripS) && kb + 2 >= a.keys.Count;
		if (sameHand && letGoAfter) { R.note = "The same hand opens the action and would load it, and its spring closes it when let go: R still loads it without the animation."; return new Animation(); }
		// where the rounds go in
		BodyDef mag = builtInMagOf(d);
		BreechDef br = d.breech;
		V2 spot = new V2(0, 0);
		string onPart = "";
		if (mag != null) {   // the built-in magazine's point nearest the breech face
			double best = 1e18;
			foreach (var p in outlineOf(mag)) { double dd0 = hypot(p.x - br.face.x, p.y - br.face.y); if (dd0 < best) { best = dd0; spot = p; } }
			onPart = mag.id;
		} else {     // the open chamber: just ahead of the face, on the bore
			double ux = br.hasMuzzle ? br.muzzle.x - br.face.x : 1, uy = br.hasMuzzle ? br.muzzle.y - br.face.y : 0, ul = hypot(ux, uy);
			if (ul < 1e-9) { ux = 1; uy = 0; ul = 1; }
			double bk = max(8.0, br.roundLen * 0.5);
			spot = new V2(br.face.x + ux / ul * bk * 0.2, br.face.y + uy / ul * bk * 0.2);
			int ci = d.bodyIndex(br.chamber);
			onPart = ci >= 0 ? br.chamber : (d.bodies.Count == 0 ? "" : d.bodies[0].id);
		}
		double gunTop = spot.y;
		foreach (var b in d.bodies) if (!b.magazine) foreach (var p in b.pts) if (Math.Abs(p.x - spot.x) < 25) gunTop = min(gunTop, p.y);
		HandHold @base = (hand == 0 ? d.pose.firing : d.pose.support).Clone();
		HandHold over = @base.Clone();
		over.on = true; over.free = false; over.part = onPart; over.angle = 0; over.under = false; over.cradle = false; over.dz = 0; over.twist = 0; over.elbow = 0;
		over.at = new V2(spot.x, min(spot.y, gunTop) - 18);
		openFingers(d, over, side, 0.35);
		HandHold above = over.Clone(); above.at.y -= 30; above.dz = 15;
		HandHold pushed = over.Clone(); pushed.at = spot;
		HandHold belt = @base.Clone(); belt.on = false; belt.free = true; belt.pos[0] = 80; belt.pos[1] = -560; belt.pos[2] = side * 170;
		int cap = mag != null ? max(1, mag.magCap) : 1, trips = min(cap, 5);
		double tb = a.keys[kb].t, t = tb;
		AnimKey hold = a.keys[kb].Clone();
		hold.@event = "";
		// (0.10.15, the owner's: "there needs to be a way to lock it back because it can't feed") the hand that holds it open
		// goes for the clip: with a bolt catch, it's locked back first and let go when the hand comes back to close it
		// (before, the slide slammed shut while the hand was away and the clip was stripped into a closed action)
		bool lockIt = sameHand && d.breech.holdOpen;
		if (lockIt && G.empty(a.keys[kb].@event)) a.keys[kb].@event = "lockback";
		var add = new List<AnimKey>();
		void mk(double dt, HandHold h, string ev) {
			AnimKey k = hold.Clone(); t += dt; k.t = t; handOf(k, hand) = h.Clone(); if (ev != null) k.@event = ev;
			if (sameHand) gripOf(k, worker) = false;
			else gripOf(k, worker) = grips;
			add.Add(k);
		}
		for (int q = 0; q < trips; q++) {
			bool last = q == trips - 1;
			mk(q == 0 ? 0.35 : 0.3, belt, null);      // a round from the belt
			mk(0.35, above, null);                     // brought over where it goes
			mk(0.15, over, null);
			mk(0.12, pushed, last && cap > trips ? "loadfill" : "loadround");   // pushed in
			mk(0.12, above, null);
		}
		if (sameHand) { AnimKey k = hold.Clone(); t += 0.25; k.t = t; if (lockIt) k.@event = "release"; add.Add(k); }
		else { AnimKey k = hold.Clone(); t += 0.3; k.t = t; handOf(k, hand) = @base.Clone(); add.Add(k); }
		double shift = t - tb + 0.05;
		for (int i = kb + 1; i < a.keys.Count; i++) a.keys[i].t += shift;
		foreach (var k in add) a.keys.Add(k);
		sortKeys(a);
		Shape S = shapeOf(d);
		route(S, d, a);
		// tried emptied: rounds should go in and one should end up in the chamber
		Design dd = d.Clone(); dd.anims[slot] = a.Clone();
		int @in = 0; bool ch = false;
		{
			var Sp = sim.build(dd);
			if (Sp != null) {
				sim.run(Sp, 0.3);
				foreach (var b in Sp.bodies) if (b.builtInMag) b.rounds = 0;
				Sp.chambered = false;
				sim.playAnim(Sp, slot, true);
				for (int i = 0; i < 2000 && sim.animPlaying(Sp); i++) sim.run(Sp, 0.01);
				sim.run(Sp, 0.6);
				foreach (var b in Sp.bodies) if (b.builtInMag && !b.gone) @in += b.rounds;
				ch = Sp.chambered;
				@in += ch ? 1 : 0;
			}
		}
		clearBody(d, a, slot, true, ref R);
		R.clipsAfter = scanClips(S, d, a, 0.02);
		R.ok = @in > 0 && ch;
		if (R.ok) R.note = mag != null ? sprintf("Made: the action's opened, rounds pushed into the magazine (%d trips), and it closes on one.", trips)
		                               : "Made: the action's opened, a round put in the chamber, and it's closed.";
		else if (@in > 0) R.note = "Made: rounds go in, but none was chambered after: check it feeds when worked by hand.";
		else R.note = "Made, but no round went in: the action may not open far enough.";
		return a;
	}
	// reloading: the hand goes to the magazine's base, it's dropped, the hand fetches one from the belt and pushes it home
	public static Animation reload(Design d, ref AutoAnimReport R, bool empty) {
		JointDef well = null;
		foreach (var j in d.joints) if (j.type == "magwell") { well = j; break; }
		int mi = well != null ? d.bodyIndex(well.a) : -1;
		if (mi < 0) { R.note = "This gun has no magazine to change: R loads it by hand."; return new Animation(); }
		BodyDef mag = d.bodies[mi];
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in mag.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
		int hand = d.pose.support.on ? 1 : 0, side = hand == 0 ? 1 : -1;
		Shape S = shapeOf(d);
		AnimKey key(double t) { var k = new AnimKey(); k.t = t; k.firing = d.pose.firing.Clone(); k.support = d.pose.support.Clone(); return k; }
		HandHold @base = (hand == 0 ? d.pose.firing : d.pose.support).Clone();
		HandHold at = @base.Clone();
		at.on = true; at.free = false; at.part = mag.id; at.angle = 0; at.under = false; at.cradle = false; at.dz = 0; at.twist = 0; at.elbow = 0;
		at.at = new V2((x0 + x1) / 2, y1 - 14);
		// the hand round the magazine's base
		HandHold onMag = at.Clone(); wrapFingers(S, d, onMag, side);
		Animation a = new Animation();
		AnimKey k1 = key(0.2); handOf(k1, hand) = onMag.Clone(); handOf(k1, hand).dz = 30; openFingers(d, handOf(k1, hand), side, 0.2);
		AnimKey k2 = key(0.38); handOf(k2, hand) = onMag.Clone(); k2.@event = "dropmag";
		AnimKey k3 = key(0.8); { handOf(k3, hand) = @base.Clone(); HandHold h = handOf(k3, hand); h.on = false; h.free = true; h.pos[0] = 80; h.pos[1] = -560; h.pos[2] = side * 170; }
		AnimKey k4 = key(1.2); handOf(k4, hand) = onMag.Clone(); handOf(k4, hand).at.y = y1 + 40;   // a fresh one, below the well
		AnimKey k5 = key(1.42); handOf(k5, hand) = onMag.Clone(); k5.@event = "freshmag";            // pushed home
		AnimKey k6 = key(1.6); handOf(k6, hand) = onMag.Clone(); handOf(k6, hand).dz = 25; openFingers(d, handOf(k6, hand), side, 0.3);
		a.keys = new List<AnimKey> { k1, k2, k3, k4, k5, k6 };
		route(S, d, a);
		if (empty) {   // and then the action worked to chamber a round
			var w = new AutoAnimReport();
			Animation wa = workAction(d, ref w, "reload_empty");
			if (wa.keys.Count != 0) {
				double off = back(a.keys).t + 0.1 - wa.keys[0].t;
				foreach (var k0 in wa.keys) { var k = k0.Clone(); k.t += off; a.keys.Add(k); }
				sortKeys(a);
			}
		}
		clearBody(d, a, empty ? "reload_empty" : "reload", true, ref R);
		Played p2 = play(d, a, empty ? "reload_empty" : "reload", true);
		R.clipsAfter = scanClips(S, d, a, 0.02);
		R.ok = p2.magIn && (!empty || p2.chambered);
		if (R.ok) R.note = empty ? "Made: a fresh magazine goes in and a round is chambered." : "Made: a fresh magazine goes in.";
		else if (!p2.magIn) R.note = "Made, but the fresh magazine didn't stay in: check the magazine catch.";
		else R.note = "Made, but no round was chambered after: work the action by hand to check it feeds.";
		return a;
	}
	// (autoanim.cpp's hasWell: global there, but declared in no header; kept here)
	public static bool hasWell(Design d) {
		foreach (var j in d.joints) if (j.type == "magwell" && d.bodyIndex(j.a) >= 0) return true;
		return false;
	}
}
