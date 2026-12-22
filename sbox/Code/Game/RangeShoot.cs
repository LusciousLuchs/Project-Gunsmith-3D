// Shooting a gun on the range, without anything from the scene (range.cpp armGun, placeGun, fireBullets, stepBullets,
// stepTargets, handOffCases, stepCases): where the gun sits in front of the eye, aimed or from the hip, trailing the
// view and kicking; every projectile flown from the muzzle along the bore as it's drawn, with drop and drag; the paper
// targets and what hits them; fired cases thrown out into the world. DemoRange.cs puts it in the scene.
// World here is s&box's own axes in metres: x forward, y left, z up.
using Sandbox;
using static PolyGun.career;
using static PolyGun.CareerFiles;

namespace PolyGun;

public struct D3 {
	public double x, y, z;
	public D3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
	public static D3 operator +(D3 a, D3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
	public static D3 operator -(D3 a, D3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
	public static D3 operator *(D3 a, double k) => new(a.x * k, a.y * k, a.z * k);
	public static double Dot(D3 a, D3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
	public static D3 Cross(D3 a, D3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	public double Len => Math.Sqrt(x * x + y * y + z * z);
	public D3 Unit { get { double l = Len; return l > 1e-12 ? this * (1 / l) : new D3(1, 0, 0); } }
	public static readonly D3 Up = new(0, 0, 1);
	public const double IPM = 39.3700787;   // inches a metre
	public Vector3 World => new((float)(x * IPM), (float)(y * IPM), (float)(z * IPM));
	public Vector3 Way => new((float)x, (float)y, (float)z);
	public static D3 From(Vector3 v) => new(v.x / IPM, v.y / IPM, v.z / IPM);
	public static D3 Dir(Vector3 v) => new(v.x, v.y, v.z);
}

// A range demonstration for a contract, from the shop to the range and back (careermode.cpp careerDemoStart): asked for
// at the computer, shot on the range, and its result written into the contract as you leave.
public static class DemoCall {
	public static bool on;                 // one is under way
	public static int contract = -1;
	public static string gun = "", client = "";
	public static string verdict = "";     // what they said, for the shop to show when you're back
	public static bool Ask(int id) {
		foreach (var k in CAREER.contracts) {
			if (k.id != id || k.state != 4) continue;
			if (careerGun(k.delivered)?.d == null) { Toast("That gun's blueprint is gone."); return false; }
			on = true; contract = id; gun = k.delivered; client = k.client; verdict = "";
			return true;
		}
		return false;
	}
	public static void Done(int hits, int shots) {
		if (!on) return;
		on = false;
		demoResult(CAREER, contract, gun, Math.Min(hits, 999), shots);
		foreach (var k in CAREER.contracts) if (k.id == contract) verdict = k.verdict;
		careerSave();
	}
}

public sealed class RangeShoot {
	public sealed class Paper {            // a paper target: its middle, the way it faces, how big
		public D3 at, n = new(-1, 0, 0);
		public double size = 0.6;
		public D3 home; public double travel, speed, phase;   // (a moving one: side to side about home)
		public readonly List<(double side, double up)> holes = new();
		public D3 Side => D3.Cross(n, D3.Up).Unit;
	}
	public struct Block { public D3 lo, hi; public Color color; public bool steel, hidden; }   // a solid of the built range
	public sealed class Bullet {
		public D3 p, v; public double k, mass, dia, life, travelled, burn, delay, thrust, mdot, len;
		public bool scored, spent; public Color color;
	}
	public sealed class Case { public D3 p, v, axis, spinAx; public double spin, life, len, dia; public int bounces; public bool rest; public Cartridge cart; }

	public readonly Design design;
	public readonly Bench bench;
	public readonly List<Paper> papers = new();
	public readonly List<Block> blocks = new();
	public readonly List<Bullet> bullets = new();
	public readonly List<Case> cases = new();
	// what else is in the way (the scene's own walls and floor): from, direction, how far -> hit, how far along, its way out
	public Func<D3, D3, double, (bool hit, double t, D3 n)> wall;
	public bool twoHands, rest;                  // rest: too heavy for the shoulder, so it's set on one (tripods in the original)
	public double mass = 1, sightY, boreZ, zero, zeroYaw;
	public double aim, lagYaw, lagPitch, kickPitch, kickYaw, kickBack, kickVel, clock;
	public bool crouched;
	public string lastHit = ""; public double lastHitT;
	public int shots, hits, limit, papersHit;    // limit > 0: a demonstration of that many rounds
	public double overT = -1;
	double lastYaw, lastPitch; bool looked;
	readonly Random rng;
	double rnd(double a) => (rng.Next(-10000, 10001) / 10000.0) * a;

	public RangeShoot(Design d, Bench b, int seed = 0) {
		design = d; bench = b;
		rng = seed != 0 ? new Random(seed) : new Random();
		b.slowOnShot = false;
		b.caseLife = 1.2; b.magLife = 0.8; b.maxLooseMags = 2;   // (what falls away from the gun flies in its frame: gone soon)
		b.heard = Heard;
		b.Build(d);
		Arm();
	}

	// ---------------------------------------------------------------- the gun in your hands (armGun)
	void Arm() {
		var S = bench.S;
		var br = design.breech;
		twoHands = heldWith(design) == "two hands";
		rest = needsTripod(design);
		mass = 0;
		foreach (var b in S.bodies) {
			if (!b.gone && b.isRound && !b.isCase && b.rs == sim.RS.Loose) sim.retireBody(S, b);   // (no bench here for them to lie on)
			else if (!b.gone && !b.isRound && !b.isCase && empty(b.tmpl) && b.m < 50) mass += b.m;
		}
		mass = clamp(mass, 0.3, 15.0);
		// the line of sight: just over the top of the gun, or where the pose or the drawn sights put the eye
		double top = 1e9;
		foreach (var b in design.bodies) if (!b.magazine) foreach (var p in b.pts) top = Math.Min(top, p.y);
		if (top > 1e8) top = br.face.y - 20;
		sightY = top - (twoHands ? 32 : 7);
		double chamberZ = ZOf(br.chamber);
		boreZ = chamberZ;
		var hold = design.pose.hold[HOLD_AIM];
		if (hold.set) { sightY = hold.eye.y; boreZ = hold.eyeZ; }
		var sg = design.sights;
		if (sg.on && sg.eyeOn) { var e = holdOf(design, HOLD_AIM); sightY = e.eye.y; boreZ = e.eyeZ; }
		// sighted in at 25 m (one hand) or 100 m (in the shoulder), or where the sights say
		double h = Math.Max(0.0, (br.face.y - sightY) / 1000.0), zd = twoHands ? 100.0 : 25.0, v = Math.Max(50.0, br.cart.velocity);
		if (sg.on && sg.zeroM > 0) zd = sg.zeroM;
		zero = Math.Atan(h / zd) + 0.5 * 9.81 * (zd / v) * (zd / v) / zd;
		zeroYaw = sg.on ? -Math.Atan((chamberZ - boreZ) / 1000.0 / zd) : 0;
	}
	double ZOf(string part) { int i = design.bodies.FindIndex(b => b.id == part); return i >= 0 ? design.bodies[i].z : 0; }

	// ---------------------------------------------------------------- where it is (placeGun)
	public bool placed;
	public D3 at, gx, gy, gz;                    // the gun's own x (to the muzzle), up and right in the world; `at`: the eye's place
	double eyeX, eyeY, eyeZ;                     // the eye in the gun's millimetres
	public D3 ToWorld(double x, double y, double z) => at + gx * ((x - eyeX) / 1000) + gy * (-(y - eyeY) / 1000) + gz * ((z - eyeZ) / 1000);
	// a frame: the eye (metres), the way it looks and its up. The gun trails the view and settles back
	public void Place(D3 eye, D3 f, D3 u, double dt) {
		double yaw = Math.Atan2(-f.y, f.x), pitch = Math.Asin(clamp(f.z, -1.0, 1.0));   // (+ to the right, + up)
		double dyaw = looked ? Math.IEEERemainder(yaw - lastYaw, 2 * Math.PI) : 0, dpitch = looked ? pitch - lastPitch : 0;
		lastYaw = yaw; lastPitch = pitch; looked = true;
		double tau = 0.035 + mass * (twoHands ? 0.012 : 0.03);
		lagYaw = clamp(lagYaw - dyaw * 0.6, -0.25, 0.25) * Math.Exp(-dt / tau);
		lagPitch = clamp(lagPitch + dpitch * 0.6, -0.25, 0.25) * Math.Exp(-dt / tau);
		// a little breathing sway when aiming, more for a heavy gun held out in one hand
		double sway = aim * (twoHands ? 0.0012 : 0.0025) * (0.6 + mass * 0.25) * (rest ? 0.05 : 1) * (crouched ? 0.7 : 1);
		double frames = Math.Min(dt, 0.1) * 60;   // (the original added this each frame, at about 60 a second)
		lagYaw += Math.Sin(clock * 1.1) * sway * 0.02 * frames;
		lagPitch += Math.Sin(clock * 1.7 + 1) * sway * 0.015 * frames;

		var hold = holdOf(design, HOLD_AIM);
		double a = aim;
		eyeX = hold.eye.x - (1 - a) * (twoHands ? 0 : -60);
		eyeY = hold.eye.y + (sightY - hold.eye.y) * a - (1 - a) * (twoHands ? 70 : 95);
		eyeZ = hold.eyeZ + (boreZ - hold.eyeZ) * a - (1 - a) * (twoHands ? 75 : 110);
		var br = design.breech;
		double bx = br.muzzle.x - br.face.x, by = -(br.muzzle.y - br.face.y), bl = Math.Sqrt(bx * bx + by * by);
		if (!br.on || !br.hasMuzzle || bl < 1) { bx = 1; by = 0; bl = 1; }
		bx /= bl; by /= bl;
		D3 r = D3.Cross(f, u).Unit;
		D3 fw = (f + r * Math.Tan(lagYaw + kickYaw + zeroYaw) + u * Math.Tan(lagPitch + kickPitch + zero)).Unit;
		D3 rt = D3.Cross(fw, u).Unit, up = D3.Cross(rt, fw);
		gx = fw * bx - up * by;
		gy = fw * by + up * bx;
		gz = rt;
		at = eye - fw * kickBack;
		placed = true;
	}

	// ---------------------------------------------------------------- a frame
	public void Step(double dt, bool wantAim) {
		clock += dt;
		double rate = 1 / (0.12 + mass * 0.05);   // (a heavy gun comes up more slowly)
		aim = clamp(aim + (wantAim ? rate : -rate) * dt, 0.0, 1.0);
		bench.Step((float)dt);
		HandOffCases();
		kickPitch += kickVel * dt;   // the kick rises and settles like a spring
		kickVel += (-kickPitch * 160 - kickVel * 18) * dt;
		kickYaw *= Math.Exp(-dt * 9);
		kickBack *= Math.Exp(-dt * 14);
		StepPapers(dt);
		StepBullets(dt);
		StepCases(dt);
		lastHitT = Math.Max(0, lastHitT - dt);
		if (limit > 0 && shots >= limit) { if (overT < 0) overT = clock; } else overT = -1;
	}
	public bool Over => overT >= 0 && clock - overT > 3.0;   // (the last rounds land, and a moment to read the result)
	public bool HasPassed => hits >= DEMO_HITS;

	public void Reload() {
		var S = bench.S;
		if (S == null) return;
		bench.Reload(design);
		if (sim.magwell(S) != null && !sim.animPlaying(S) && sim.chamberedCount(S) == 0 && sim.seatedMag(S)?.rounds > 0) bench.WorkAction(design);   // (nothing up the spout: one racked in)
	}

	// ---------------------------------------------------------------- shots (fireBullets)
	void Heard(sim.Event e) {
		var S = bench.S;
		var br = design.breech;
		if (e.kind == sim.Ev.Eject && !S.physicalFeed && br.hasFace && placed && !br.cart.burnsAway()) {   // simple feeding: no case part, so one is thrown
			V2 fc = sim.designToWorld(S, br.breech, br.face);
			D3 way = (gz * (3.0 + rnd(0.8))) + gy * (1.6 + rnd(0.5));
			cases.Add(new Case { p = ToWorld(fc.x - br.cart.caseLen * 0.5, fc.y - br.cart.headDia(), ZOf(br.chamber)), v = way, axis = gx, spinAx = D3.Cross(gx, D3.Up).Unit,
				spin = 30 + rnd(15), len = br.cart.caseLen / 1000, dia = br.cart.headDia() / 1000, cart = br.cart });
		}
		if (e.kind != sim.Ev.Bang) return;
		bool any = false;
		for (int k = 0; k <= br.more.Count; k++) {
			bool fired = k < S.chambers.Count ? Math.Abs(S.chambers[k].shotT - e.t) < 1e-9 : k == 0;
			if (fired && (k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle)) { FireBullets(k); any = true; }
		}
		if (!any && br.hasMuzzle) FireBullets(0);
	}
	void FireBullets(int chamber) {
		if (!placed) return;
		var S = bench.S;
		var br = design.breech;
		string chb = chamber == 0 ? br.chamber : br.more[chamber - 1].chamber;
		V2 mz = chamber == 0 ? br.muzzle : br.more[chamber - 1].muzzle, fc = chamber == 0 ? br.face : br.more[chamber - 1].face;
		Cartridge cart = chamber == 0 || !br.more[chamber - 1].ownCart ? br.cart : br.more[chamber - 1].cart;
		int ci = design.bodies.FindIndex(b => b.id == chb);
		double zc = ci >= 0 ? design.bodies[ci].z : 0;
		// along the barrel as drawn, in battery: by the frame's end a tilting one has already moved to unlock
		D3 m = ToWorld(mz.x, mz.y, zc), dir = (m - ToWorld(fc.x, fc.y, zc)).Unit;
		int n = Math.Max(1, cart.projectiles);
		double kg = (cart.shot() ? cart.pelletMass() : cart.bulletMass) / 1000.0;
		double dia = (cart.shot() ? cart.shotDia : cart.bulletDia) / 1000.0;
		double cd = cart.shot() ? 0.47 : cart.explosive() || cart.rocket() ? 0.36 : 0.30;
		double bodyDia = cart.rocket() ? cart.baseDia : cart.bulletDia;
		bool finned = cart.fins >= 3 && cart.finSpanMM() >= 1.15 * bodyDia;
		if (cart.fins > 0) cd += 0.12 * clamp(cart.finSpanMM() / Math.Max(1.0, bodyDia) - 1, 0.0, 2.0);
		var vs = ventShot(cart, br.venturi);
		double drag(double c, double d, double g) => 0.5 * 1.2 * c * 3.14159 * d * d / 4 / Math.Max(1e-4, g);
		double k = drag(cd, dia, kg);
		double spread = n > 1 ? 0.025 : 0.0008;   // pellets open into a pattern; a bullet goes nearly where it's pointed
		double barrelMM = Math.Sqrt((mz.x - fc.x) * (mz.x - fc.x) + (mz.y - fc.y) * (mz.y - fc.y));
		double velK = vs.velK, v0 = ammo.@checked(cart) ? ammo.velocityIn(cart, barrelMM) : cart.velocity;
		var bar = ci >= 0 && design.bodies[ci].barrel.on ? design.bodies[ci].barrel : null;
		double mv = 0, mg = 0; int nb = 0;
		bool ml = muzzle.lastShot(S, chamber, ref mv, ref mg, ref nb);   // a muzzle load: whatever was down the bore
		if (ml) {
			n = nb; v0 = mv; kg = mg / 1000.0;
			if (bar != null) { dia = muzzle.ballDia(bar) / 1000.0; spread = muzzle.fitOf(bar).spread; }
			k = drag(bar != null && bar.shot != "ball" ? 0.30 : 0.47, dia, kg);
		}
		if (S.barrelC > heat.HOT) spread += (S.barrelC - heat.HOT) / 400 * 0.017;   // a hot barrel throws its shots wider; a ruined one wide and slow
		if (S.barrelRuined) { spread += 0.05; velK = 0.7; }
		spread += Math.Min(S.boreWear, 4000.0) * 2e-6;
		if (S.squibShot) return;   // the bullet stopped in the bore
		if (finned) { if (cart.rocket()) spread += 0.003; }
		else if (cart.rocket() && !(bar != null && bar.rifled)) { spread += 0.06; k *= 3; }
		if (!finned && bar != null && !ml) {   // spun too slowly (or not at all) it tumbles, goes wide and slows
			if (cart.shot()) { if (bar.rifled) spread *= 1.6; }
			else if (!(cart.kind == "shotshell" && !bar.rifled)) {
				double sg = spinStability(cart, bar.twist, bar.rifled);
				if (sg < 1.0) { spread *= 25; k *= 3; }
				else if (sg < 1.4) spread *= 1 + (1.4 - sg) / 0.4 * 3;
			}
		}
		D3 wide(D3 d0, double by) { D3 s = D3.Cross(d0, D3.Up).Unit, u = D3.Cross(s, d0); return (d0 + s * rnd(by) + u * rnd(by)).Unit; }
		dir = wide(dir, (1 - aim) * (twoHands ? 0.035 : 0.045) * (crouched ? 0.85 : 1));   // from the hip each shot goes off a few degrees
		for (int i = 0; i < n; i++) {
			var b = new Bullet { p = m, v = wide(dir, spread) * (v0 * velK), k = k, mass = kg, dia = dia };
			if (cart.rocket() && cart.motorGrams > 0) {
				b.burn = cart.motorBurn; b.delay = cart.motorDelay;
				b.thrust = cart.motorImpulse() / Math.Max(0.01, cart.motorBurn);
				b.mdot = cart.motorGrams / 1000 / Math.Max(0.01, cart.motorBurn);
			}
			if (bodyDia >= 15 || cart.explosive() || cart.rocket() || cart.tracer) {   // seen in the air
				b.len = Math.Max(0.05, (cart.rocket() ? cart.oal : bulletLength(cart)) / 1000);
				b.color = cart.tracer ? Color.FromBytes(255, 120, 60) : Color.FromBytes(120, 104, 70);
			}
			bullets.Add(b);
		}
		// recoil: the cartridge's push against the gun's weight, felt less in the shoulder than in one hand
		double v = vs.push * S.shotPower / Math.Max(0.3, mass);
		double feel = (twoHands ? 0.9 : 1.7) * (rest ? 0.15 : 1.0) * (crouched ? 0.85 : 1.0);
		kickVel += v * feel * 0.045;
		kickYaw += rnd(v * feel * 0.006);
		kickBack = clamp(kickBack + v * 0.006, -0.03, 0.08);
		shots++;
	}

	// ---------------------------------------------------------------- the targets and what flies at them
	void StepPapers(double dt) {
		foreach (var t in papers) {
			if (t.travel <= 0) continue;
			double half = t.travel / 2;
			t.phase += t.speed / half * dt;   // (gently slowing at each end)
			t.at = t.home + t.Side * (half * Math.Sin(t.phase));
		}
	}
	// the first solid along a ray: the built range's blocks and the scene's own
	public (bool hit, double t, D3 n, bool steel) Solid(D3 from, D3 dir, double len) {
		bool hit = false, steel = false; double best = len; D3 bn = dir * -1;
		foreach (var b in blocks) {
			double t0 = 0, t1 = best; int ax = -1; double sg = 0;
			for (int a = 0; a < 3 && t0 <= t1; a++) {
				double o = a == 0 ? from.x : a == 1 ? from.y : from.z, d = a == 0 ? dir.x : a == 1 ? dir.y : dir.z;
				double lo = a == 0 ? b.lo.x : a == 1 ? b.lo.y : b.lo.z, hi = a == 0 ? b.hi.x : a == 1 ? b.hi.y : b.hi.z;
				if (Math.Abs(d) < 1e-12) { if (o < lo || o > hi) t0 = 1e30; continue; }
				double ta = (lo - o) / d, tb = (hi - o) / d;
				if (ta > tb) (ta, tb) = (tb, ta);
				if (ta > t0) { t0 = ta; ax = a; sg = d > 0 ? -1 : 1; }
				t1 = Math.Min(t1, tb);
			}
			if (ax < 0 || t0 > t1 || t0 >= best) continue;   // (ax < 0: it starts inside: let it out)
			hit = true; best = t0; steel = b.steel;
			bn = new D3(ax == 0 ? sg : 0, ax == 1 ? sg : 0, ax == 2 ? sg : 0);
		}
		if (wall != null) {
			var w = wall(from, dir, best);
			if (w.hit && w.t < best - 0.003) { hit = true; best = w.t; bn = w.n; steel = false; }   // (the built range's blocks are in the scene too: those aren't hit twice)
		}
		return (hit, best, bn, steel);
	}
	void StepBullets(double dt) {
		const int SUB = 4;
		double h = dt / SUB;
		foreach (var b in bullets) {
			for (int s = 0; s < SUB && !b.spent; s++) {
				double sp = b.v.Len;
				D3 acc = new D3(0, 0, -9.81) - b.v * (b.k * sp);
				if (b.thrust > 0 && b.burn > 0) {   // a rocket's motor pushes along its way, lighter as it burns
					if (b.delay > 0) b.delay -= h;
					else {
						acc = acc + b.v * (b.thrust / Math.Max(1e-3, b.mass) / Math.Max(1.0, sp));
						double m0 = b.mass;
						b.mass = Math.Max(m0 * 0.2, m0 - b.mdot * h);
						b.k *= m0 / b.mass;
						b.burn -= h;
					}
				}
				D3 nv = b.v + acc * h, step = (b.v + nv) * (0.5 * h);
				double L = step.Len;
				if (L > 1e-9) {
					D3 dir = step * (1 / L);
					var w = Solid(b.p, dir, L);
					double reach = w.hit ? w.t + 1e-6 : L;
					foreach (var t in papers) {   // through the paper, on to whatever it's pinned to
						double den = D3.Dot(dir, t.n);
						if (Math.Abs(den) < 1e-9) continue;
						double q = D3.Dot(t.at - b.p, t.n) / den;
						if (q < 0 || q >= reach) continue;
						D3 o = b.p + dir * q - t.at;
						double ox = D3.Dot(o, t.Side), oz = o.z, half = t.size / 2;
						if (Math.Abs(ox) > half || Math.Abs(oz) > half) continue;
						t.holes.Add((ox, oz));
						if (t.holes.Count > 120) t.holes.RemoveAt(0);
						int ring = Math.Max(0, 10 - (int)(Math.Sqrt(ox * ox + oz * oz) / half * 10));
						double dist = b.travelled + q;
						lastHit = (ring > 0 ? "Hit: " + ring : "Hit the paper") + (t.travel > 0 ? "  (moving)" : Units.imperial ? sprintf("  at %.0f yd", dist * 1.09361) : sprintf("  at %.0f m", dist));
						lastHitT = 3;
						papersHit++;
						if (!b.scored && (limit <= 0 || shots <= limit)) hits++;   // (one hit a bullet, however many papers it goes through)
						b.scored = true;
					}
					if (w.hit) {
						if (w.steel) { lastHit = "Ding!" + (Units.imperial ? sprintf("  at %.0f yd", (b.travelled + w.t) * 1.09361) : sprintf("  at %.0f m", b.travelled + w.t)); lastHitT = 3; Sounds.Click(2.4f); }
						b.spent = true;
						break;
					}
				}
				b.p = b.p + step; b.v = nv; b.travelled += L; b.life += h;
				if (b.life > (b.len > 0 ? 20 : 4) || b.p.z < -50) b.spent = true;
			}
		}
		bullets.RemoveAll(b => b.spent);
	}

	// ---------------------------------------------------------------- cases thrown out (handOffCases, stepCases)
	void HandOffCases() {
		if (!placed || bench.S == null) return;
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var b in design.bodies) if (!b.magazine) foreach (var q in b.pts) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
		var c = design.breech.cart;
		foreach (var b in bench.S.bodies) {
			if (b.gone || !b.isCase || b.idle >= 99) continue;   // (99+: already out in the world, waiting to be tidied)
			double mx = b.x * 1000, my = b.y * 1000, mz = b.z * 1000;
			double outBy = Math.Max(0, Math.Max(Math.Max(x0 - mx, mx - x1), Math.Max(Math.Max(y0 - my, my - y1), Math.Abs(mz) - 32)));
			bool loose = b.rs == sim.RS.Loose || b.rs == sim.RS.Free || b.rs == sim.RS.None;
			if (!(loose ? outBy > 8 : outBy > 60)) continue;
			D3 v = gx * b.vx + gy * -b.vy + gz * b.vz;
			double sp = v.Len;
			if (sp > 4.5) v = v * (4.5 / sp);   // (a real gun throws its cases a couple of metres, not across the range)
			D3 ax = (gx * Math.Cos(b.a) + gy * -Math.Sin(b.a)).Unit;
			cases.Add(new Case { p = ToWorld(mx, my, mz), v = v * (1 + rnd(0.18)) + new D3(rnd(0.35), rnd(0.35), rnd(0.25)), axis = ax, spinAx = D3.Cross(ax, D3.Up).Unit,
				spin = b.w * 0.6 + 25 + rnd(15), len = c.caseLen / 1000, dia = c.headDia() / 1000, cart = c });
			b.idle = 100;
		}
		while (cases.Count > 80) cases.RemoveAt(0);
	}
	static D3 Turn(D3 v, D3 ax, double ang) {
		double c = Math.Cos(ang), s = Math.Sin(ang);
		return v * c + D3.Cross(ax, v) * s + ax * (D3.Dot(ax, v) * (1 - c));
	}
	void StepCases(double dt) {
		foreach (var k in cases) {
			k.life += dt;
			if (k.rest) continue;
			k.v.z -= 9.81 * dt;
			D3 step = k.v * dt;
			double L = step.Len;
			if (L > 1e-6) {
				var h = Solid(k.p, step * (1 / L), L + k.dia / 2);
				if (h.hit) {   // a bounce: most of the speed into the surface is lost, some along it
					k.p = k.p + step * (Math.Max(0.0, h.t - k.dia / 2) / L);
					double vn = D3.Dot(k.v, h.n);
					k.v = (k.v - h.n * vn) * 0.55 - h.n * (vn * 0.3);
					k.spin *= 0.6;
					k.bounces++;
					if (h.n.z > 0.7 && (k.bounces >= 2 || k.v.Len < 1.0)) {   // one small hop, then it lies on its side
						k.rest = true;
						k.axis = new D3(k.axis.x, k.axis.y, 0);
						k.axis = k.axis.Len < 0.05 ? new D3(1, 0, 0) : k.axis.Unit;
					}
					continue;
				}
				k.p = k.p + step;
			}
			k.axis = Turn(k.axis, k.spinAx, k.spin * dt).Unit;
			if (k.p.z < -50) k.rest = true;
		}
		cases.RemoveAll(k => k.life > 300);
	}

	// ---------------------------------------------------------------- the practice range (map.cpp builtinRange)
	// `o`: the firing line's middle on the floor; the lanes run along +x. Its dressing is plainer than the original map's
	public void BuildPracticeRange(D3 o) {
		static Color C(int r, int g, int b) => Color.FromBytes(r, g, b);
		void box(double x0, double y0, double z0, double x1, double y1, double z1, Color c, bool steel = false, bool hidden = false) =>
			blocks.Add(new Block { lo = o + new D3(Math.Min(x0, x1), Math.Min(y0, y1), Math.Min(z0, z1)), hi = o + new D3(Math.Max(x0, x1), Math.Max(y0, y1), Math.Max(z0, z1)), color = c, steel = steel, hidden = hidden });
		Color wood = C(140, 104, 66), tan = C(196, 164, 112), stone = C(128, 128, 124), dirt = C(112, 88, 60), grass = C(78, 104, 56), metal = C(74, 78, 83), green = C(62, 84, 70), white = C(226, 226, 220), orange = C(226, 116, 40);
		const double W = 12;
		box(-60, -60, -0.5, 130, 60, 0, dirt, hidden: true);   // the ground (the scene's floor is drawn there)
		// the firing point: a slab, a counter to stand behind, walls and a roof over it
		box(-4.2, -W, 0, 0.9, W, 0.02, C(120, 120, 118));
		box(0.45, -W, 0.86, 0.9, W, 0.92, wood);
		for (double y = -W + 0.1; y <= W; y += 3.2) box(0.5, y, 0.02, 0.85, y + 0.08, 0.86, metal);
		box(-4.4, -W, 0, -4.2, W, 3.0, stone);
		foreach (int s in new[] { -1, 1 }) { box(-4.4, s * W, 0, 1.6, s * (W + 0.2), 3.0, stone); box(1.5, s * (W - 0.15), 0, 1.6, s * W, 3.0, metal); }
		box(-4.6, -W - 0.4, 3.0, 2.0, W + 0.4, 3.12, C(92, 98, 104));
		// banks at the sides and the backstop, with railway ties stacked in front of it
		foreach (int s in new[] { -1, 1 }) { box(2, s * W, 0, 112, s * (W + 5), 1.6, grass); box(2, s * (W + 2), 1.6, 112, s * (W + 6), 3.5, grass); }
		for (int i = 0; i < 7; i++) box(100 + i * 1.2, -W - 6, 0, 112, W + 6, 1.0 + i, dirt);
		for (int r = 0; r < 6; r++) box(99.2, -W, r * 0.5, 99.8, W, r * 0.5 + 0.46, r % 2 == 0 ? C(94, 71, 52) : C(82, 62, 46));
		foreach (double x in new[] { 30.0, 60.0 }) {   // overhead baffles: a shot over the top meets wood, not sky
			box(x, -W, 3.0, x + 0.3, W, 4.1, wood);
			foreach (int s in new[] { -1, 1 }) box(x + 0.05, s * (W - 0.1), 0, x + 0.25, s * W, 4.1, green, true);
		}
		// distance boards, both sides
		Color[] dist = { C(232, 227, 214), C(62, 142, 79), C(46, 94, 140), C(201, 162, 39), C(184, 52, 44), C(34, 34, 34) };
		double[] far = { 7, 15, 25, 50, 75, 98 };
		for (int i = 0; i < far.Length; i++) foreach (int s in new[] { -1, 1 }) {
			double y = s * (W - 0.5);
			box(far[i] - 0.06, y - 0.06, 0, far[i] + 0.06, y + 0.06, 1.1, white);
			box(far[i] - 0.08, y - 0.3, 0.75, far[i] - 0.06, y + 0.3, 1.15, dist[i]);
		}
		// the paper targets on their stands: 7, 15 and 25 m by lane
		for (int lane = -3; lane <= 3; lane++) {
			double y = -lane * 3.2, x = lane % 3 == 0 ? 25 : Math.Abs(lane) == 1 ? 7 : 15;
			foreach (int s in new[] { -1, 1 }) {
				box(x + 0.02, y + s * 0.38 - 0.035, 0, x + 0.09, y + s * 0.38 + 0.035, 1.92, wood);
				box(x - 0.1, y + s * 0.38 - 0.15, 0, x + 0.2, y + s * 0.38 + 0.15, 0.2, stone);
			}
			box(x - 0.01, y - 0.45, 1.0, x + 0.02, y + 0.45, 1.9, tan);
			box(x - 0.012, y - 0.4, 0.45, x + 0.02, y + 0.4, 0.6, wood);
			var p = o + new D3(x - 0.02, y, 1.45);
			papers.Add(new Paper { at = p, home = p });
		}
		// two that slide across on rails
		for (int k = 0; k < 2; k++) {
			double x = k == 1 ? 20 : 11, travel = k == 1 ? 8 : 5, sp = k == 1 ? 2.0 : 1.2;
			box(x - 0.05, -travel / 2 - 0.4, 0, x + 0.05, travel / 2 + 0.4, 0.12, metal, true);
			box(x - 0.25, -travel / 2 - 0.95, 0, x + 0.25, -travel / 2 - 0.45, 0.5, green, true);
			var p = o + new D3(x, 0, 1.45);
			papers.Add(new Paper { at = p, home = p, travel = travel, speed = sp });
		}
		// steel plates
		for (int k = -4; k <= 4; k++) {
			double y = -k * 2.4, x = k % 2 == 0 ? 50 : 75;
			box(x, y - 0.05, 0, x + 0.1, y + 0.05, 0.9, metal, true);
			box(x - 0.03, y - 0.25, 0.9, x, y + 0.25, 1.4, orange, true);
		}
	}

	// what the screen says while a demonstration is shot
	public string DemoLine(string client) => sprintf("Range demonstration for %s:  %d hit%s on paper,  round %d of %d  (they want %d hits)", client, hits, hits == 1 ? "" : "s", Math.Min(shots, limit), limit, DEMO_HITS);
	public string RoundsLine() {
		var S = bench.S;
		if (S == null) return "";
		var m = sim.seatedMag(S);
		int built = 0; bool any = m != null;
		foreach (var b in S.bodies) if (b.builtInMag && !b.gone) { built += b.rounds; any = true; }
		int up = sim.chamberedCount(S);
		return any ? sprintf("%d + %d", (m?.rounds ?? 0) + built, up) : sprintf("%d loaded", up);
	}
}
