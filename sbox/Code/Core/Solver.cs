// Gunsmith3D - mechanism solver (solver.cpp, first half: geometry, XPBD, build, the cylinder, parts that turn with a
// bolt, contacts, magazines, spawned bodies, gas ports; types in Solver.Types.cs). The step, moving and swinging across,
// the substep and the animations are the second half.
// Planar rigid bodies (x, y, in-plane angle) plus an optional roll angle about each body's bore axis,
// solved with XPBD at 8 kHz. Units inside: metres, kg, seconds. Design data stays in mm.
using static PolyGun.sim;

namespace PolyGun;

public static partial class sim {

	// ---------- geometry ----------
	public static double polyArea(List<V2> p) {
		double a = 0;
		for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
		return a / 2;
	}
	public static V2 polyCentroid(List<V2> p) {
		double a = 0, cx = 0, cy = 0;
		for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) {
			double f = p[j].x * p[i].y - p[i].x * p[j].y;
			a += f; cx += (p[j].x + p[i].x) * f; cy += (p[j].y + p[i].y) * f;
		}
		if (Math.Abs(a) < 1e-12) {
			V2 s = new V2(); foreach (var q in p) { s.x += q.x; s.y += q.y; }
			return new V2(s.x / p.Count, s.y / p.Count);
		}
		a /= 2;
		return new V2(cx / (6 * a), cy / (6 * a));
	}
	public static bool inPoly(double x, double y, List<V2> p) {
		bool c = false;
		for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) {
			double xi = p[i].x, yi = p[i].y, xj = p[j].x, yj = p[j].y;
			if (((yi > y) != (yj > y)) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) c = !c;
		}
		return c;
	}
	public static V2 closestOnSeg(V2 p, V2 a, V2 b, out double d2) {
		double dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy;
		if (l < 1e-18) l = 1e-18;
		double t = ((p.x - a.x) * dx + (p.y - a.y) * dy) / l;
		t = clamp(t, 0.0, 1.0);
		V2 q = new V2(a.x + t * dx, a.y + t * dy);
		d2 = (p.x - q.x) * (p.x - q.x) + (p.y - q.y) * (p.y - q.y);
		return q;
	}
	public static void interpTable(List<V2> tab0, double u, out double val, out double slope) {
		val = 0; slope = 0;
		if (tab0.Count == 0) return;
		List<V2> t = copyList(tab0);
		L.sortByX(t);   // std::sort by x
		if (u <= t[0].x) { val = t[0].y; return; }
		if (u >= t[t.Count - 1].x) { val = t[t.Count - 1].y; return; }
		for (int i = 0; i + 1 < t.Count; i++) {
			if (u >= t[i].x && u <= t[i + 1].x) {
				double dx = t[i + 1].x - t[i].x;
				slope = dx > 1e-9 ? (t[i + 1].y - t[i].y) / dx : 0;
				val = t[i].y + slope * (u - t[i].x);
				return;
			}
		}
	}

	public static V2 wpt(Body b, V2 l) {
		L.trigOf(b);
		double c = b.trigC, s = b.trigS;
		return new V2(b.x + c * l.x - s * l.y, b.y + s * l.x + c * l.y);
	}
	public static V2 lpt(Body b, V2 w) {
		L.trigOf(b);
		double c = b.trigC, s = b.trigS, dx = w.x - b.x, dy = w.y - b.y;
		return new V2(c * dx + s * dy, -s * dx + c * dy);
	}
	public static double axial(Body A, Body B, V2 rel0) { return lpt(B, new V2(A.x, A.y)).x - rel0.x; }

	public partial record class Sim {
		public Body find(string id) {
			if (empty(id) || id == "world") return world;
			foreach (var b in bodies) if (b.id == id) return b;
			return null;
		}
	}

	public static V2 designToWorld(Sim S, string id, V2 p) {
		if (empty(id) || id == "world") return p;
		foreach (var b in S.bodies) {
			if (b.id != id) continue;
			if (b.@fixed) return p;
			V2 w = wpt(b, new V2(p.x / 1000 - b.x0, p.y / 1000 - b.y0));
			return new V2(w.x * 1000, w.y * 1000);
		}
		return p;
	}

	// ---------- XPBD primitives ----------
	public static void placePieces(Body r) {  // welded pieces ride on their root
		double c = Math.Cos(r.a), s = Math.Sin(r.a);
		foreach (Body p in r.pieces) {
			p.x = r.x + c * p.off.x - s * p.off.y; p.y = r.y + s * p.off.x + c * p.off.y; p.a = r.a + p.aOff;
		}
	}
	public static void solve(Body A0, Body B0, V2 pA, V2 pB, double nx, double ny, double c) {
		Body A = A0.root != null ? A0.root : A0;  // a welded piece is pushed through its whole assembly
		Body B = B0.root != null ? B0.root : B0;
		if (ReferenceEquals(A, B)) return;
		double rax = pA.x - A.x, ray = pA.y - A.y, rbx = pB.x - B.x, rby = pB.y - B.y;
		double ca = rax * ny - ray * nx, cb = rbx * ny - rby * nx;
		double w = A.invM + A.invI * ca * ca + B.invM + B.invI * cb * cb;
		if (w <= 0) return;
		double l = c / w;
		A.x += nx * l * A.invM; A.y += ny * l * A.invM; A.a += A.invI * ca * l;
		B.x -= nx * l * B.invM; B.y -= ny * l * B.invM; B.a -= B.invI * cb * l;
		if (A.@fixed) { A.rfx += nx * l / H; A.rfy += ny * l / H; }  // what a fixed part soaks up, for the felt recoil
		if (B.@fixed) { B.rfx -= nx * l / H; B.rfy -= ny * l / H; }
		if (A.pieces.Count != 0) placePieces(A);
		if (B.pieces.Count != 0) placePieces(B);
	}
	// (not static in solver.cpp, and not in a header: the second half (the substep's welds and pins) calls it too)
	internal static void solveAng(Body A0, Body B0, double target) {
		Body A = A0.root != null ? A0.root : A0;
		Body B = B0.root != null ? B0.root : B0;
		if (ReferenceEquals(A, B)) return;
		double w = A.invI + B.invI;
		if (w <= 0) return;
		double C = A0.a - B0.a - target, l = -C / w;
		A.a += A.invI * l; B.a -= B.invI * l;
		if (A.pieces.Count != 0) placePieces(A);
		if (B.pieces.Count != 0) placePieces(B);
	}
	internal static void solveAxial(Body A, Body B, double c) {
		double ax = Math.Cos(B.a), ay = Math.Sin(B.a);
		solve(A, B, new V2(A.x, A.y), new V2(A.x, A.y), ax, ay, c);
	}

	// ---------- build ----------
	public static void useChamber(Sim S, int k) {
		if (k == S.cur || k < 0 || k >= S.chambers.Count) return;
		void swapIn(Sim.Chamber c, bool save) {
			if (save) {
				c.BR = S.BR; c.CH = S.CH; c.faceB = S.faceB; c.faceC = S.faceC; c.muzC = S.muzC; c.hasFace = S.hasFace; c.hasMuzzle = S.hasMuzzle;
				c.chambered = S.chambered; c.inTransit = S.inTransit; c.spent = S.spent; c.gripped = S.gripped; c.cycledOpen = S.cycledOpen;
			} else {
				S.BR = c.BR; S.CH = c.CH; S.faceB = c.faceB; S.faceC = c.faceC; S.muzC = c.muzC; S.hasFace = c.hasFace; S.hasMuzzle = c.hasMuzzle;
				S.chambered = c.chambered; S.inTransit = c.inTransit; S.spent = c.spent; S.gripped = c.gripped; S.cycledOpen = c.cycledOpen;
			}
		}
		swapIn(S.chambers[S.cur], true);
		swapIn(S.chambers[k], false);
		// each chamber's own cartridge (a barrel's): moved, not copied
		// (C++ std::move leaves the swapped-in chamber's own entry moved-from; here it still names the same objects. That
		// entry is stale while swapped in, and is written again when it's swapped out.)
		{
			var o = S.chambers[S.cur]; var n = S.chambers[k];
			Cartridge live = S.design.breech.cart;
			S.design.breech.cart = n.cart; o.cart = live;
			List<double> r = S.chamberR;
			S.chamberR = n.chamberR; o.chamberR = r;
			o.impulse = S.design.breech.impulse; S.design.breech.impulse = n.impulse;
		}
		S.cur = k;
	}
	public static int chamberCount(Sim S) { return max(1, S.chambers.Count); }
	public static int chamberedCount(Sim S) {
		int was = S.cur, n = 0;
		for (int k = 0; k < chamberCount(S); k++) { useChamber(S, k); if (S.chambered) n++; }
		useChamber(S, was);
		if (hasCylinder(S)) for (int j = 0; j < S.cyl.Count; j++) if (j != S.cylAt && S.cyl[j] == 1) n++;   // (waiting their turn)
		return n;
	}
	// ---------- a revolving cylinder: chamber 0's state is the chamber in line; the rest wait in S.cyl
	public static bool hasCylinder(Sim S) { return S.design.breech.cylinder.on && S.cyl.Count >= 2; }
	public static void cylinderIndex(Sim S) {
		if (!hasCylinder(S)) return;
		int was = S.cur;
		useChamber(S, 0);
		if (!S.inTransit) {
			S.cyl[S.cylAt] = S.chambered ? 1 : S.spent ? 2 : 0;
			S.cylAt = (S.cylAt + 1) % S.cyl.Count;
			int st = S.cyl[S.cylAt];
			S.chambered = st == 1; S.spent = st == 2; S.gripped = false;
			S.events.Add(new Event(Ev.Index, S.t));
		}
		useChamber(S, was);
	}
	public static int cylinderLive(Sim S) {
		if (!hasCylinder(S)) return 0;
		int n = 0;
		for (int j = 0; j < S.cyl.Count; j++) if (j != S.cylAt && S.cyl[j] == 1) n++;
		bool liveInLine = S.cur == 0 ? S.chambered : (S.chambers.Count != 0 && S.chambers[0].chambered);
		return n + (liveInLine ? 1 : 0);
	}
	public static int cylinderReload(Sim S) {
		if (!hasCylinder(S)) return 0;
		int added = S.cyl.Count - cylinderLive(S);
		int was = S.cur;
		useChamber(S, 0);
		for (int j = 0; j < S.cyl.Count; j++) S.cyl[j] = 1;
		S.chambered = true; S.spent = false; S.gripped = false; S.inTransit = false;
		useChamber(S, was);
		return added;
	}
	public static double cylinderAngle(Sim S) {
		if (!hasCylinder(S)) return 0;
		return (S.cylAt + S.cylFrac) * 360.0 / (double)S.cyl.Count;
	}
	// the part that turns it: one chamber each time it has moved its stroke (it turns as the hammer comes back), ready
	// again once it has come most of the way home
	internal static void cylinderStep(Sim S) {
		if (!hasCylinder(S)) return;
		CylinderDef cd = S.design.breech.cylinder;
		if (empty(cd.indexBy) || S.cylBy == null) { S.cylFrac = 0; return; }
		Body P = S.cylBy;
		double d = S.cylPivot ? Math.Abs(P.a) * 180 / 3.14159265358979 : hypot(P.x - P.x0, P.y - P.y0) * 1000;
		double stroke = cd.stroke > 0 ? cd.stroke : (S.cylPivot ? 20 : 5);
		if (S.cylArmed) {
			S.cylFrac = clamp(d / stroke, 0.0, 1.0);
			if (d >= stroke) { cylinderIndex(S); S.cylArmed = false; S.cylFrac = 0; }
		} else if (d < stroke * 0.3) S.cylArmed = true;
	}
	public static bool anyChambered(Sim S) { return chamberedCount(S) > 0; }
	// The hammer or striker comes down on the chamber that's swapped in: a cartridge's primer, or a percussion cap on its
	// nipple (no cap: a click; a cap and nothing to light, or a cap that fails: just the cap's pop). True if it fired.
	internal static bool strike(Sim S) {
		if (!empty(S.wrecked)) return false;   // (0.10.31) broken: nothing happens until it's mended
		if (muzzle.needsCap(S, S.cur)) {
			int ci = muzzle.capIndex(S, S.cur);
			if (ci < 0 || ci >= S.capped.Count || !S.capped[ci]) { S.events.Add(new Event(Ev.Click, S.t)); return false; }
			S.capped[ci] = false;
			if (!S.chambered || muzzle.capFails(S)) {
				if (S.chambered) { S.malfCount[(int)Malf.LightStrike]++; S.events.Add(new Event(Ev.Malfunction, S.t)); }
				S.events.Add(new Event(Ev.Cap, S.t));
				return false;
			}
		}
		if (S.chambered && ammo.strikeFails(S)) {   // a pin marked by pierced primers: this strike is too light
			S.malfCount[(int)Malf.LightStrike]++; S.events.Add(new Event(Ev.Malfunction, S.t)); S.events.Add(new Event(Ev.Click, S.t));
			return false;
		}
		if (S.chambered) { L.fireChamber(S); return true; }
		S.events.Add(new Event(Ev.Click, S.t));
		return false;
	}
	public static double searPoint(BreechDef br) {   // mm open where an open bolt's sear holds it: by default, far enough back to pick up a round
		if (br.cockAt > 0) return br.cockAt;
		return br.physicalFeed ? br.cart.oal + 6 : br.feed + 2;   // (simplified feeding takes a round once open `feed` mm)
	}

	public static double holdPoint(BreechDef br) {
		if (br.holdAt > 0) return br.holdAt;
		return br.physicalFeed ? br.cart.oal + 6 : br.feed + 2;
	}

	public static Sim build(Design design) {
		var S = new Sim();
		S.cheatFeed = cheats().autoFeed; S.cheatForce = cheats().bruteForce;
		if (S.cheatForce) S.handStrength = 3000;   // (the unseen hand doesn't give up)
		S.design = design.Clone();
		syncBarrels(S.design);  // barrels drawn with the Barrel tool set the chambers and muzzles
		sideMagsForSim(S.design);   // magazines swung out to the side: fed across the gun
		if (S.design.energy.on) {   // an energy weapon: no cartridge in the physics; its parts are its looks, held as drawn
			S.design.breech.on = false; S.design.breech.hasFace = false; S.design.breech.hasMuzzle = false;
			foreach (var b in S.design.bodies) { b.@fixed = true; b.magazine = false; }   // (no rounds anywhere in it)
			S.design.joints.Clear();
		}
		S.fcgOk = hasFireControl(S.design);
		if (S.design.breech.on) { heat.Barrel hb = heat.barrel(S.design); S.barrelPer = hb.perShot; S.barrelCool = hb.cool; }
		Sim s = S;
		s.world.id = "world";
		// body pointers must stay valid as magazines and rounds spawn (here: spawnSlot counts on the capacity, which grows
		// as libstdc++'s does, doubling, should the slices take more)
		s.bodies.Capacity = s.design.bodies.Count + L.MAX_SPAWNED;
		s.groundY = groundLevelMM(s.design) / 1000;
		foreach (var d in s.design.bodies) carve.syncRound(d);  // a round part's thickness is its diameter
		foreach (var d in s.design.bodies) {
			var b = new Body();
			if (!makeBody(d, b)) continue;
			if ((d.carves.Count == 0 && !d.round && !carve.tilted(d) && !depthShaped(d) && !meshShaped(d) && !carve.hollowOn(d)) || d.rollOn || d.magazine) { s.bodies.Add(b); continue; }
			// carved: one body per depth slice, welded into one part. The thickest-in-material slice keeps the part's id.
			var sl = new List<Body>();
			double vol = 0;
			List<V2> plain = outlineOf(d);
			foreach (var c in carve.slices(d))
			foreach (var shape in c.outlines.Count == 0 ? new List<List<V2>> { plain } : c.outlines) {  // (a round part's slab can be in pieces)
				double area = 0, J = 0; V2 cen = new V2();
				if (!carve.material(shape, c.cav, ref area, ref cen, ref J) || area < 0.5) continue;
				// every slice keeps the part's own reference point (the outline's centre), so the part draws and joins
				// as before; like welded pieces, the small shift of the centre of mass is left out
				Body x = b.Clone();
				double t = c.z1 - c.z0, cx = b.x0 * 1000, cy = b.y0 * 1000;
				x.lp.Clear();
				foreach (var p in shape) x.lp.Add(new V2((p.x - cx) / 1000, (p.y - cy) / 1000));
				{
					var lc = new List<List<V2>>();
					foreach (var q in c.cav) {
						var lq = new List<V2>();
						foreach (var p in q) lq.Add(new V2((p.x - cx) / 1000, (p.y - cy) / 1000));
						lc.Add(lq);
					}
					L.setCavs(x, lc);
				}
				double off2 = (cen.x - cx) * (cen.x - cx) + (cen.y - cy) * (cen.y - cy);
				double dens = densityOf(d);   // (its material)
				x.m = area * t * dens;
				x.I = max((J + area * off2) * t * dens * 1e-6, x.m * 0.004 * 0.004);
				x.invM = x.@fixed ? 0 : 1 / x.m;
				x.invI = x.@fixed ? 0 : 1 / x.I;
				x.z = (c.z0 + c.z1) / 2000; x.zh = t / 2000;
				resample(x);
				vol += area * t;
				sl.Add(x);
			}
			if (sl.Count == 0) continue;  // carved away completely
			if (d.mass <= 0 && vol > 0) { double bv = boreVolume(d); if (bv > 0) {   // (0.10.17) a weighed barrel: its bore isn't steel
				double f = max(0.1, 1 - bv / vol);
				foreach (var x in sl) { x.m *= f; x.I = max(x.I * f, x.m * 0.004 * 0.004); if (!x.@fixed) { x.invM = 1 / x.m; x.invI = 1 / x.I; } }
			} }
			if (d.mass > 0) foreach (var x in sl) {  // the player set the weight: share it out by volume
				double dens = densityOf(d);
				double f = (x.m / dens) / vol;
				x.m = d.mass / 1000 * f; x.I = max(x.I * (d.mass / 1000) / (vol * dens), x.m * 0.004 * 0.004);
				x.invM = x.@fixed ? 0 : 1 / x.m; x.invI = x.@fixed ? 0 : 1 / x.I;
			}
			int main = 0;
			for (int k = 1; k < sl.Count; k++) if (sl[k].m > sl[main].m) main = k;
			for (int k = 0, n = 0; k < sl.Count; k++) {
				if (k == main) continue;
				sl[k].id = d.id + "~" + toStr(++n);
				sl[k].slice = true;
			}
			(sl[0], sl[main]) = (sl[main], sl[0]);  // the part itself first
			foreach (var x in sl) s.bodies.Add(x);
		}
		return L.finishBuild(S);
	}

	public static bool makeBody(BodyDef d, Body b) {
		{
			List<V2> shape = outlineOf(d);
			double A = Math.Abs(polyArea(shape));
			if (A < 1 || shape.Count < 3) return false;
			V2 c = polyCentroid(shape);
			b.d = d; b.id = d.id; b.@fixed = d.@fixed; b.damp = d.damp;
			foreach (var p in shape) b.lp.Add(new V2((p.x - c.x) / 1000, (p.y - c.y) / 1000));
			b.m = d.mass > 0 ? d.mass / 1000 : A * (d.thick > 0 ? d.thick : 10) * densityOf(d);
			double sig = b.m / (A * 1e-6), num = 0;
			for (int i = 0; i < b.lp.Count; i++) {
				V2 p1 = b.lp[i], p2 = b.lp[(i + 1) % b.lp.Count];
				num += (p1.x * p2.y - p2.x * p1.y) * (p1.x * p1.x + p1.x * p2.x + p2.x * p2.x + p1.y * p1.y + p1.y * p2.y + p2.y * p2.y);
			}
			b.I = Math.Abs(sig * num / 12);
			b.I = max(b.I, b.m * 0.004 * 0.004);  // tiny parts (sears, plungers) get at least a 4 mm radius of gyration
			double ymin = 1e9, ymax = -1e9;
			foreach (var p in b.lp) { ymin = min(ymin, p.y); ymax = max(ymax, p.y); }
			double r = max(0.002, (ymax - ymin) / 2);
			b.Ir = 0.5 * b.m * r * r;
			b.invM = b.@fixed ? 0 : 1 / b.m;
			b.invI = b.@fixed ? 0 : 1 / b.I;
			b.invIr = (d.rollOn && !b.@fixed) ? 1 / b.Ir : 0;
			b.rmin = d.rollOn ? d.rollMin * D2R : 0;
			b.rmax = d.rollOn ? d.rollMax * D2R : 0;
			resample(b);
			b.x = b.x0 = c.x / 1000; b.y = b.y0 = c.y / 1000;
			b.z = d.z / 1000; b.zh = max(0.5, d.thick) / 2000; b.zBuilt = b.z;
			b.isMag = d.magazine && !d.@fixed && !d.magFixed;
			b.builtInMag = d.magazine && d.magFixed;
			b.rounds = (b.isMag || b.builtInMag) ? d.magCap : 0;
		}
		return true;
	}

	// ---------- parts that turn with a bolt ----------
	public static void resample(Body b) {
		L.buildAccel(b);
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in b.lp) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
		double step = clamp(max(x1 - x0, y1 - y0) / 20, 0.0004, 0.0025);
		b.samples.Clear();
		// parts drawn with more corners than the old limit (32): a corner that barely bends gets no point of its own
		// unless the last one is a step away, so a finely drawn curve costs no more than a coarse one. (Not rounds and
		// cases, made on the bench as "round#..." and "case#...": their outlines come from the cartridge and stay as they were.)
		bool thin = b.d != null && b.d.pts.Count > 32 && find(b.d.id, '#') < 0;
		int N = b.lp.Count;
		V2 last = new V2(1e9, 1e9);
		for (int i = 0; i < N; i++) {
			V2 p = b.lp[i], q = b.lp[(i + 1) % N];
			int n = max(1, (int)Math.Ceiling(hypot(q.x - p.x, q.y - p.y) / step));
			for (int k = 0; k < n; k++) {
				V2 s = new V2(p.x + (q.x - p.x) * k / n, p.y + (q.y - p.y) * k / n);
				if (thin && k == 0) {
					V2 o = b.lp[(i + N - 1) % N];
					double ax = p.x - o.x, ay = p.y - o.y, bx = q.x - p.x, by = q.y - p.y, la = hypot(ax, ay), lb = hypot(bx, by);
					double turn = la > 0 && lb > 0 ? Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by)) : 1;
					if (turn < 0.1 && hypot(s.x - last.x, s.y - last.y) < step) continue;   // under about 6 degrees
				}
				b.samples.Add(s); last = s;
			}
		}
		if (b.cav.Count == 0) return;
		// carved: the outline only where it wasn't cut away, plus the walls of the cuts where they are in the part
		var keep = new List<V2>();
		foreach (var p in b.samples) {
			bool cut = false;
			foreach (var c in b.cav) if (carve.inConvex(c, p)) { cut = true; break; }
			if (!cut) keep.Add(p);
		}
		for (int ci = 0; ci < b.cav.Count; ci++) {
			var c = b.cav[ci];
			for (int i = 0; i < c.Count; i++) {
				V2 p = c[i], q = c[(i + 1) % c.Count];
				int n = max(1, (int)Math.Ceiling(hypot(q.x - p.x, q.y - p.y) / step));
				for (int k = 0; k < n; k++) {
					V2 s = new V2(p.x + (q.x - p.x) * k / n, p.y + (q.y - p.y) * k / n);
					if (!inPoly(s.x, s.y, b.lp)) continue;
					bool other = false;
					for (int c2 = 0; c2 < b.cav.Count; c2++) if (c2 != ci && carve.inConvex(b.cav[c2], s)) { other = true; break; }
					if (!other) keep.Add(s);
				}
			}
		}
		b.samples = keep;   // (b.samples.swap(keep))
	}
	// Seen from the side, a lug turning about the bore swings up and over and moves across in depth. Each point of the
	// part, at its near and far faces, is turned about the bolt's axis; the side outline is their hull and the depth
	// range their spread. (Parts that turn with a bolt are treated as convex.)
	internal static void reshapeRolled(Body b) {
		double th = b.rollParent.roll;
		if (Math.Abs(th - b.rollShaped) < 0.003 && b.lp.Count != 0) return;
		b.rollShaped = th;
		double c = Math.Cos(th), s = Math.Sin(th), zlo = b.axisDz - b.zh0, zhi = b.axisDz + b.zh0;
		var pts = new List<V2>();
		double zmin = 1e9, zmax = -1e9;
		foreach (var p in b.lp0)
			for (int e = 0; e < 2; e++) {   // for (double dz : {zlo, zhi})
				double dz = e == 0 ? zlo : zhi;
				double dy = b.axisDy + p.y;
				double y2 = dy * c - dz * s, z2 = dz * c + dy * s;
				pts.Add(new V2(p.x, y2 - b.axisDy));
				zmin = min(zmin, z2); zmax = max(zmax, z2);
			}
		b.lp = L.hull(pts);
		b.z = b.rollParent.z + (zmin + zmax) / 2;
		b.zh = (zmax - zmin) / 2;
		resample(b);
	}

	// ---------- contacts ----------
	public static void bbox(Body b) {
		double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9, c = Math.Cos(b.a), s = Math.Sin(b.a);
		if (b.acc.n != 0 && b.acc.n == b.lp.Count) {   // many corners: the turned box round the outline (a little larger, which is fine)
			double[] Lb = b.acc.lb;
			for (int k = 0; k < 4; k++) {
				V2 l = k == 0 ? new V2(Lb[0], Lb[1]) : k == 1 ? new V2(Lb[2], Lb[1]) : k == 2 ? new V2(Lb[2], Lb[3]) : new V2(Lb[0], Lb[3]);
				double x = b.x + c * l.x - s * l.y, y = b.y + s * l.x + c * l.y;
				x0 = min(x0, x); x1 = max(x1, x); y0 = min(y0, y); y1 = max(y1, y);
			}
			b.bb[0] = x0; b.bb[1] = y0; b.bb[2] = x1; b.bb[3] = y1;
			return;
		}
		foreach (var l in b.lp) {
			double x = b.x + c * l.x - s * l.y, y = b.y + s * l.x + c * l.y;
			x0 = min(x0, x); x1 = max(x1, x); y0 = min(y0, y); y1 = max(y1, y);
		}
		b.bb[0] = x0; b.bb[1] = y0; b.bb[2] = x1; b.bb[3] = y1;
	}
	public static bool solidPoint(Body A, V2 l, ref V2 bq, ref double d) {
		if (!inPoly(l.x, l.y, A.lp)) return false;
		if (L.inCavity(A, l)) return false;   // in a cut: empty space
		double best = 1e18;
		int n = A.lp.Count;
		for (int i = 0; i < n; i++) {
			V2 q = closestOnSeg(l, A.lp[i], A.lp[(i + 1) % n], out double d2);
			if (d2 < best && (A.cav.Count == 0 || !L.inCavity(A, q))) { best = d2; bq = q; }
		}
		for (int ci = 0; ci < A.cav.Count; ci++) {
			var c = A.cav[ci];
			if (L.boxDist2(A.cavBox[ci], l) >= best) continue;   // (no edge of this cut can be nearer)
			for (int i = 0; i < c.Count; i++) {
				V2 q = closestOnSeg(l, c[i], c[(i + 1) % c.Count], out double d2);
				if (d2 < best && inPoly(q.x, q.y, A.lp)) { best = d2; bq = q; }
			}
		}
		if (best > 1e17) return false;
		d = Math.Sqrt(best);
		return true;
	}
	public static void contacts(Body A, Body B, double mu) {  // push B's boundary samples out of A, with friction
		// (the hot loop of the whole simulation: transforms are worked out once, and a sample is tested against A's
		// outline only if it falls inside A's own bounding box)
		double lx0 = 1e9, ly0 = 1e9, lx1 = -1e9, ly1 = -1e9;
		foreach (var q in A.lp) { lx0 = min(lx0, q.x); lx1 = max(lx1, q.x); ly0 = min(ly0, q.y); ly1 = max(ly1, q.y); }
		int n = A.lp.Count;
		bool fast = A.acc.n == n && n > 0 && A.cav.Count == 0;   // (a cut's wall can be within reach where the outline's edges aren't)
		double cB = Math.Cos(B.a), sB = Math.Sin(B.a), cA = Math.Cos(A.a), sA = Math.Sin(A.a);
		List<V2> samples = B.samples;
		for (int si = 0; si < samples.Count; si++) {
			V2 s = samples[si];
			V2 w = new V2(B.x + cB * s.x - sB * s.y, B.y + sB * s.x + cB * s.y);
			if (w.x < A.bb[0] || w.x > A.bb[2] || w.y < A.bb[1] || w.y > A.bb[3]) continue;
			double dx = w.x - A.x, dy = w.y - A.y;
			V2 l = new V2(cA * dx + sA * dy, -sA * dx + cA * dy);
			if (l.x < lx0 || l.x > lx1 || l.y < ly0 || l.y > ly1) continue;
			List<int> cand = null; int cell = 0;   // many corners: only the edges that can be within reach
			if (fast) {
				int c = clamp((int)Math.Floor((l.x - A.acc.x0) / A.acc.cell), 0, A.acc.gw - 1);
				int r = clamp((int)Math.Floor((l.y - A.acc.y0) / A.acc.cell), 0, A.acc.gh - 1);
				cell = r * A.acc.gw + c;
				cand = A.acc.near[cell];
				if (cand.Count == 0) continue;   // nothing within reach: too deep inside to push, or outside
				// inside? the same crossing test as inPoly, over the edges that cross this point's band
				int k = clamp((int)Math.Floor((l.y - A.acc.y0band) / A.acc.band), 0, A.acc.nb - 1);
				bool @in = false;
				foreach (int i in A.acc.bands[k]) {
					V2 pi = A.lp[i], pj = A.lp[i + 1 < n ? i + 1 : 0];
					if (((pi.y > l.y) != (pj.y > l.y)) && l.x < (pj.x - pi.x) * (l.y - pi.y) / (pj.y - pi.y) + pi.x) @in = !@in;
				}
				if (!@in) continue;
			} else if (!inPoly(l.x, l.y, A.lp)) continue;
			double best = 1e18; V2 bq = new V2();
			if (A.cav.Count == 0) {
				if (cand != null) {   // shallow first: an edge found within `tight` means the nearest one is among those within it
					foreach (int i in A.acc.close[cell]) {
						V2 q = closestOnSeg(l, A.lp[i], A.lp[i + 1 < n ? i + 1 : 0], out double d2);
						if (d2 < best) { best = d2; bq = q; }
					}
					if (best > A.acc.tight * A.acc.tight) {
						best = 1e18;
						foreach (int i in cand) {
							V2 q = closestOnSeg(l, A.lp[i], A.lp[i + 1 < n ? i + 1 : 0], out double d2);
							if (d2 < best) { best = d2; bq = q; }
						}
					}
				} else
					for (int i = 0; i < n; i++) {
						V2 q = closestOnSeg(l, A.lp[i], A.lp[i + 1 < n ? i + 1 : 0], out double d2);
						if (d2 < best) { best = d2; bq = q; }
					}
			} else {  // carved: inside the outline but in a cut is empty space; the cut walls are surfaces too
				if (L.inCavity(A, l)) continue;
				if (cand != null) foreach (int i in cand) L.cavEdge(A, l, i, n, ref best, ref bq);   // (eachEdge)
				else for (int i = 0; i < n; i++) L.cavEdge(A, l, i, n, ref best, ref bq);
				for (int ci = 0; ci < A.cav.Count; ci++) {
					var c = A.cav[ci];
					if (L.boxDist2(A.cavBox[ci], l) >= best) continue;   // (no edge of this cut can be nearer)
					for (int i = 0; i < c.Count; i++) {
						V2 q = closestOnSeg(l, c[i], c[(i + 1) % c.Count], out double d2);
						if (d2 < best && inPoly(q.x, q.y, A.lp)) { best = d2; bq = q; }
					}
				}
			}
			double d = Math.Sqrt(best);
			if (d < 1e-7 || d > L.CONTACT_REACH) continue;
			V2 qw = new V2(A.x + cA * bq.x - sA * bq.y, A.y + sA * bq.x + cA * bq.y);
			double nx = (qw.x - w.x) / d, ny = (qw.y - w.y) / d;
			L.solveContact(B, A, w, qw, nx, ny, d);
			if (mu > 0) {  // friction: oppose the slip of the two touching points over this substep
				V2 wb = wpt(B, s), wb0 = L.at(B.px, B.py, B.pa, s), wa = wpt(A, bq);
				V2 wa0 = A.@fixed ? wa : L.at(A.px, A.py, A.pa, bq);
				double sx = (wb.x - wb0.x) - (wa.x - wa0.x), sy = (wb.y - wb0.y) - (wa.y - wa0.y);
				double sn = sx * nx + sy * ny;
				sx -= sn * nx; sy -= sn * ny;
				double sl = hypot(sx, sy);
				if (sl > 1e-9) L.solveContact(B, A, wb, wb, -sx / sl, -sy / sl, min(sl, mu * d));
				cB = Math.Cos(B.a); sB = Math.Sin(B.a); cA = Math.Cos(A.a); sA = Math.Sin(A.a);
			} else {
				cB = Math.Cos(B.a); sB = Math.Sin(B.a); cA = Math.Cos(A.a); sA = Math.Sin(A.a);  // the push turned them a little
			}
		}
	}

	public static bool inBattery(Sim S) {
		if (S.BR == null || !S.hasFace) return false;
		const double tol = 0.001;  // parts riding in drawn rails have a little play
		if (breechGap(S) > 1.0) return false;
		for (int k = 0; k < 2; k++) {   // for (const Body* b : {S.BR, S.CH})
			Body b = k == 0 ? S.BR : S.CH;
			if (b.@fixed) continue;
			if (hypot(b.x - b.x0, b.y - b.y0) > tol || Math.Abs(b.a) > 1.0 * D2R) return false;  // gravity can tip a part a little
			if (b.invIr > 0 && Math.Abs(b.roll) > 5 * D2R) return false;
		}
		return true;
	}
	public static double breechGap(Sim S) {
		if (S.BR == null || !S.hasFace) return 0;
		V2 a = wpt(S.BR, S.faceB), b = wpt(S.CH, S.faceC);
		return hypot(a.x - b.x, a.y - b.y) * 1000;
	}

	// ---------- magazines ----------
	public static Joint magwell(Sim S) { return S.mwIdx >= 0 ? S.joints[S.mwIdx] : null; }
	public static Body seatedMag(Sim S) {   // the magazine feeding the gun: a removable one latched in its well, or a built-in one
		Joint J = magwell(S);
		if (J != null && J.A != null && J.attached && J.latched) return J.A;
		foreach (var b in S.bodies) if (b.builtInMag && !b.gone) return b;
		return null;
	}
	internal static int sideOf(Body M) { return M.d != null && M.d.gen.on && M.d.gen.side != 0 ? (M.d.gen.side > 0 ? 1 : -1) : 0; }
	internal static void solveMagwell(Sim S, Joint J) {
		if ((J.A != null && sideOf(J.A) != 0) || (J.A == null && S.magTmpl != null && S.magTmpl.gen.on && S.magTmpl.gen.side != 0)) { L.solveSideWell(S, J); return; }
		Body B = J.B;
		V2 seat = wpt(B, J.path[0]), exitp = wpt(B, J.path[J.path.Count - 1]);
		if (J.A == null) {  // try to catch a loose magazine pushed into the mouth of the well
			foreach (var b in S.bodies) {
				if (!b.isMag || !b.loose) continue;
				if (Math.Abs(b.z - b.zBuilt) > 0.003) continue;   // held off to the side: it isn't lined up with the well
				V2 pb = wpt(b, J.la);   // (`pa` in C++)
				double da = L.remainder(b.a - B.a - J.pathAng[J.pathAng.Count - 1], 2 * 3.14159265358979323846);   // it goes in at the mouth's tilt
				V2 a2 = wpt(B, J.path[J.path.Count - 2]);
				double ex = exitp.x - a2.x, ey = exitp.y - a2.y, el = hypot(ex, ey);
				double over = el > 0 ? ((pb.x - exitp.x) * ex + (pb.y - exitp.y) * ey) / el : 0;  // how far past the mouth
				if (hypot(pb.x - exitp.x, pb.y - exitp.y) < 0.008 && over < -0.0005 && Math.Abs(da) < 15 * D2R) {
					J.A = b; b.loose = false; J.attached = true; J.latched = false; J.engaged = false;
					break;
				}
			}
			if (J.A == null) return;
		}
		Body M = J.A;
		bool release = S.magRelease;
		if (J.R != null && hypot(J.R.x - J.R.x0, J.R.y - J.R.y0) * 1000 > J.j.releaseAt) release = true;  // catch button pressed in
		if (release && J.latched) { J.latched = false; J.engaged = true; }
		V2 pa = wpt(M, J.la), q = seat;
		if (!J.latched) {  // moving out past the mouth of the well frees the magazine
			V2 a = wpt(B, J.path[J.path.Count - 2]);
			double dx = exitp.x - a.x, dy = exitp.y - a.y, l2 = dx * dx + dy * dy;
			double t = l2 > 0 ? ((pa.x - a.x) * dx + (pa.y - a.y) * dy) / l2 : 0;
			if (t > 1.0) { J.attached = false; J.A = null; M.loose = true; return; }
		}
		double tilt = J.pathAng.Count == 0 ? 0 : J.pathAng[0];   // seated: as drawn (or the first point's tilt)
		if (!J.latched) {
			double best = 1e18;
			for (int i = 0; i + 1 < J.path.Count; i++) {
				V2 a = wpt(B, J.path[i]), b = wpt(B, J.path[i + 1]);
				V2 c = closestOnSeg(pa, a, b, out double d2);
				if (d2 < best) {
					best = d2; q = c;
					double l = hypot(b.x - a.x, b.y - a.y), t = l > 0 ? hypot(c.x - a.x, c.y - a.y) / l : 0;
					if (i + 1 < J.pathAng.Count) tilt = J.pathAng[i] + (J.pathAng[i + 1] - J.pathAng[i]) * t;   // rocks in and out
				}
			}
		}
		double Lq = hypot(q.x - pa.x, q.y - pa.y);   // (`L` in C++)
		if (Lq > 1e-9) solve(M, B, pa, q, (q.x - pa.x) / Lq, (q.y - pa.y) / Lq, Lq);
		solveAng(M, B, tilt);
		pa = wpt(M, J.la);
		double dseat = hypot(pa.x - seat.x, pa.y - seat.y);
		if (dseat > 0.002) J.engaged = false;  // release cooldown over once it has moved off the seat
		if (!J.latched && !release && !J.engaged && dseat < 0.0008) J.latched = true;
	}
	// ---------- spawned bodies: removed ones are reused, so a long session never runs out of room
	public static bool spawnSlot(Sim S, out Body slot, out BodyDef def) {
		foreach (var o in S.bodies)
			if (o.gone && !empty(o.tmpl) && o.d != null) { slot = o; def = o.d; return true; }  // spawned defs live in extraDefs
		if (S.bodies.Count >= S.bodies.Capacity) {
			// the bench is full: clear away the oldest thing lying on it, first an empty case, then a dropped magazine,
			// then a loose round (never anything in the gun or in your hand)
			Joint J = magwell(S);
			bool lying(Body o) => !o.gone && !empty(o.tmpl) && o.d != null && !(S.hand.on && ReferenceEquals(S.hand.b, o));
			Body pick = null;
			for (int pass = 0; pass < 3 && pick == null; pass++)
				foreach (var o in S.bodies) {
					if (!lying(o)) continue;
					bool ok = pass == 0 ? (o.isCase && o.rs == RS.Loose)
					        : pass == 1 ? (o.isMag && o.loose && !(J != null && ReferenceEquals(J.A, o)) && o.top == null)
					                    : (o.isRound && !o.isCase && o.rs == RS.Loose);
					if (ok) { pick = o; break; }
				}
			if (pick == null) { slot = null; def = null; return false; }
			retireBody(S, pick);
			slot = pick; def = pick.d;
			return true;
		}
		var nd = new BodyDef();
		S.extraDefs.Add(nd);
		slot = null; def = nd;
		return true;
	}
	public static Body placeSpawned(Sim S, Body slot, Body b) {
		if (slot != null) { slot.assign(b); return slot; }
		var nb = b.Clone();
		S.bodies.Add(nb);
		return nb;
	}
	public static void retireBody(Sim S, Body b) {
		if (S.hand.on && ReferenceEquals(S.hand.b, b)) S.hand.on = false;
		for (int i = 0; i < S.animHand.Length; i++) if (S.animHand[i].on && ReferenceEquals(S.animHand[i].b, b)) S.animHand[i].on = false;
		if (b.mag != null && ReferenceEquals(b.mag.top, b)) b.mag.top = null;
		{ Joint J = magwell(S); if (J != null && ReferenceEquals(J.A, b)) { J.A = null; J.attached = false; J.latched = false; } }
		b.gone = true; b.@fixed = true; b.loose = false; b.staged = false; b.rs = RS.None; b.mag = null; b.top = null;
		b.vx = b.vy = b.w = 0; b.idle = 0;
	}
	public static int fillMagazines(Sim S) {
		int added = cylinderReload(S);   // (a revolving cylinder is topped up too)
		foreach (var b in S.bodies) {
			if (!(b.isMag || b.builtInMag) || b.gone || b.d == null) continue;
			int cap = b.d.magCap, add = cap - b.rounds;
			if (b.d.clip == "enbloc" && b.rounds > 0) continue;  // an en-bloc clip can't be topped up: only a full one goes in
			if (b.d.clip == "stripper") add = min(add, b.d.clipSize);  // one clip's worth at a time
			if (add > 0) { added += add; b.rounds += add; b.idle = 0; if (!empty(b.d.feedPawl) && b.top == null) b.indexReady = true; }  // (a new belt: its first round goes in the tray)
		}
		return added;
	}
	public static Body clipMagazine(Sim S) {
		Body m = seatedMag(S);
		if (m == null) foreach (var b in S.bodies) if (!b.gone && b.builtInMag && b.d != null) { m = b; break; }
		if (m == null || m.d == null || m.d.clip != "stripper" || m.rounds >= m.d.magCap) return null;
		return m;
	}
	public static bool clipOpen(Sim S) {
		if (S.BR == null || !S.hasFace) return true;   // (nothing in the way)
		return breechGap(S) >= min(S.design.breech.feed, S.design.breech.roundLen * 0.6);
	}
	public static int stripClip(Sim S, int most = 1 << 30) {
		Body m = clipMagazine(S);
		if (m == null || !clipOpen(S)) return 0;
		int n = min(min(max(1, m.d.clipSize), m.d.magCap - m.rounds), most);
		if (n <= 0) return 0;
		m.rounds += n; m.idle = 0;
		for (int k = 0; k < n; k++) S.events.Add(new Event(Ev.MagLoaded, S.t));
		return n;
	}
	// (0.10.20) a clip seated over the magazine and stripped by the thumb, round by round, with no animation playing
	public static int benchStrip(Sim S, int most = 1 << 30) {
		if (S.clipSeated || S.clipLeft >= 0) return 0;   // (one going in already, or an animation holds one)
		Body m = clipMagazine(S);
		if (m == null || !clipOpen(S)) return 0;
		int size = min(max(1, m.d.clipSize), max(0, most)), n = min(size, m.d.magCap - m.rounds);
		if (n <= 0) return 0;
		S.clipLeft = size; S.clipSeated = true; S.stripClock = 0;
		S.stripFrom = 0.2; S.stripTo = S.stripFrom + 0.11 * size; S.stripTotal = size; S.stripDone = 0;
		return n;
	}
	internal static void stripClockTick(Sim S) {
		if (S.stripClock < 0) return;
		S.stripClock += H;
		if (!clipOpen(S)) stripTo(S, 1e18);   // the action closed on it: whatever was left goes in (or stays on the clip)
		else stripTo(S, S.stripClock);
		if (S.stripDone >= S.stripTotal && (S.stripClock > S.stripTo + 0.3 || !clipOpen(S))) {   // done: the empty clip flicked out
			S.events.Add(new Event(Ev.ClipOut, S.t));
			S.clipLeft = -1; S.stripTotal = S.stripDone = 0; S.clipSeated = false; S.stripClock = -1;
		}
	}
	public static int looseMagazines(Sim S) {
		Joint J = magwell(S);
		int n = 0;
		foreach (var b in S.bodies) if (L.lyingMag(S, b, J)) n++;
		return n;
	}
	public static int tidy(Sim S, double dt, double caseLife = 10, double magLife = 20, int maxLoose = 6) {
		int n = 0;
		Joint J = magwell(S);
		foreach (var b in S.bodies) {
			if (b.gone) continue;
			bool held = S.hand.on && ReferenceEquals(S.hand.b, b);
			if (b.isCase && b.rs == RS.Loose) {  // a fired case lying clear of the gun
				b.idle = held ? 0 : b.idle + dt;
				if (b.idle > caseLife) { retireBody(S, b); n++; }
			} else if (b.isMag && b.loose && !(J != null && ReferenceEquals(J.A, b))) {  // a magazine out of the gun, full or empty, left alone
				b.idle = (held || b.top != null) ? 0 : b.idle + dt;
				if (b.idle > magLife) { retireBody(S, b); n++; }
			} else b.idle = 0;
		}
		for (int left = looseMagazines(S); left > max(0, maxLoose); left--) {   // too many lying out: the oldest goes
			Body old = null;
			foreach (var b in S.bodies) if (L.lyingMag(S, b, J) && (old == null || b.born < old.born)) old = b;
			if (old == null) break;
			retireBody(S, old); n++;
		}
		return n;
	}
	public static Body spawnMagazine(Sim S, V2 c, bool seat) {
		if (S.magTmpl == null) return null;
		if (!spawnSlot(S, out Body slot, out BodyDef dp)) return null;
		// (`*dp = *S.magTmpl` in C++ overwrites that def where it is. Here a copy of the template takes its place: in
		// extraDefs, and as the reused body's def; nothing else points at a spawned body's def.)
		BodyDef d = S.magTmpl.Clone();
		L.replaceDef(S, dp, d);
		if (slot != null) slot.d = d;
		d.id = S.magTmpl.id + "#" + toStr(++S.spawned);
		var b = new Body();
		if (!makeBody(d, b)) { if (slot == null) S.extraDefs.RemoveAt(S.extraDefs.Count - 1); return null; }
		b.tmpl = S.magTmpl.id;
		b.loose = true;
		b.x = c.x / 1000; b.y = c.y / 1000; b.px = b.x; b.py = b.y; b.pa = b.a;
		Body nb = placeSpawned(S, slot, b);
		nb.born = S.spawned;
		nb.idle = 0;
		Joint J = magwell(S);
		if (seat && J != null && J.A == null) {
			Body B = J.B;
			V2 sw = wpt(B, J.path[0]);
			double ca = Math.Cos(B.a), sa = Math.Sin(B.a);
			nb.a = B.a;
			nb.x = sw.x - (ca * J.la.x - sa * J.la.y);
			nb.y = sw.y - (sa * J.la.x + ca * J.la.y);
			nb.loose = false;
			J.A = nb; J.attached = true; J.latched = true; J.engaged = false; J.zOut = 0;
		}
		nb.px = nb.x; nb.py = nb.y; nb.pa = nb.a;  // placed, not moved: no velocity
		return nb;
	}
	public static void dropMagazine(Sim S) {
		Joint J = magwell(S);
		if (J == null || J.A == null) return;
		Body M = J.A;
		J.latched = false; J.engaged = true;
		if (sideOf(M) != 0) return;   // a side magazine slides out across the gun (solveSideWell)
		V2 seat = wpt(J.B, J.path[0]), exitp = wpt(J.B, J.path[J.path.Count - 1]);
		double dx = exitp.x - seat.x, dy = exitp.y - seat.y, dl = hypot(dx, dy);
		if (dl > 0) { M.vx = dx / dl * 0.9; M.vy = dy / dl * 0.9; }
	}
	public static void quickReload(Sim S) {
		if (hasCylinder(S)) { cylinderReload(S); return; }   // swing it out, dump the cases, fill every chamber
		Joint J = magwell(S);
		if (J == null) return;
		if (J.A != null) {
			Body M = J.A;
			V2 seat = wpt(J.B, J.path[0]), exitp = wpt(J.B, J.path[J.path.Count - 1]);
			{ int side = sideOf(M); if (side != 0) M.z = M.d.z / 1000 + side * (M.d.thick / 1000 + 0.01); }   // out to the side
			M.x += exitp.x - seat.x + 0.004; M.y += exitp.y - seat.y + 0.004;
			M.px = M.x; M.py = M.y; M.pa = M.a;
			M.vx = 0.3; M.vy = 0.5; M.loose = true;
			J.A = null; J.attached = false; J.latched = false;
		}
		spawnMagazine(S, new V2(0, 0), true);
	}

	public static bool handLoad(Sim S) {
		if (hasCylinder(S)) {   // a round into the next chamber that has none (the one in line first)
			int was = S.cur;
			useChamber(S, 0);
			bool done = false;
			if (!S.chambered) { S.chambered = true; S.spent = false; S.gripped = false; done = true; }
			else for (int k = 1; k < S.cyl.Count && !done; k++) {
				int j = (S.cylAt + k) % S.cyl.Count;
				if (S.cyl[j] != 1) { S.cyl[j] = 1; done = true; }
			}
			useChamber(S, was);
			return done;
		}
		if (S.BR != null && S.hasFace && !S.inTransit && openBack(S.design.breech)) {   // (0.10.17) in from behind; a spent case pulled out first
			if (S.chambered && !S.spent) return false;
			S.chambered = true; S.spent = false; S.gripped = false;
			if (S.BR.@fixed) S.cocked = true;   // (a tube with nothing that moves: loading it cocks it, as a thumb would)
			return true;
		}
		if (S.BR == null || !S.hasFace || S.chambered || S.inTransit) return false;
		double need = min(S.design.breech.feed, S.design.breech.roundLen * 0.6);
		if (breechGap(S) < need) return false;
		S.chambered = true;
		S.gripped = false;   // dropped in by hand: the extractor takes hold of it when the breech closes
		return true;
	}
	public static void setKey(Sim S, string key, bool down) {
		for (int i = 0; i < S.pushers.Count; i++) if (S.pushers[i].key == key) { var p = S.pushers[i]; p.on = down; S.pushers[i] = p; }
	}
	public static bool hasControl(Sim S, string key) {
		foreach (var p in S.pushers) if (p.key == key) return true;
		return false;
	}

	// ---------- gas ports ----------
	// The bullet starts near the case mouth and speeds up evenly to its muzzle velocity, so it passes the port at a known time.
	// Behind it the pressure falls the further it has gone (from about 2.3x the bore's average to a third of it at the muzzle),
	// and after it leaves the muzzle the bore empties in a fraction of a millisecond. From the moment it passes, gas flows
	// through the port into the piston's cylinder (a small port into a big cylinder fills it slowly), and the cylinder's
	// pressure on the piston's face pushes it, until it has moved its stroke and the gas escapes past it.
	internal static void gasForces(Sim S) {
		BreechDef br = S.design.breech;
		for (int i = 0; i < br.gas.Count && i < S.gas.Count; i++) {
			Sim.GasRun R = S.gas[i];   // (Sim::GasRun& R = S.gas[i]: changed here, put back after)
			L.gasPort(S, br, i, ref R);
			S.gas[i] = R;
		}
	}
}

file static class L {
	internal const int MAX_SPAWNED = 200;  // magazines and loose rounds added during a test

	// std::remainder (IEEE: x less the nearest whole number of y, halves to even)
	internal static double remainder(double x, double y) => Math.IEEERemainder(x, y);

	// std::sort by x, as libstdc++ does it for up to 16 (insertion sort, which keeps equal x in their order). Longer
	// tables with equal x could come out in another order than libstdc++'s introsort gives (not seen in cam tables).
	internal static void sortByX(List<V2> t) {
		for (int i = 1; i < t.Count; i++) {
			V2 v = t[i]; int j = i;
			while (j > 0 && v.x < t[j - 1].x) { t[j] = t[j - 1]; j--; }
			t[j] = v;
		}
	}

	internal static void trigOf(Body b) {   // (cos and sin of the body's angle, worked out again only when it turns)
		if (b.trigA != b.a) { b.trigA = b.a; b.trigC = Math.Cos(b.a); b.trigS = Math.Sin(b.a); }
	}
	// A carved slice's cuts: only those that reach its outline (a cut beside it changes nothing), each with its box
	internal static void setCavs(Body x, List<List<V2>> cav) {
		double ox0 = 1e9, oy0 = 1e9, ox1 = -1e9, oy1 = -1e9;
		foreach (var p in x.lp) { ox0 = min(ox0, p.x); ox1 = max(ox1, p.x); oy0 = min(oy0, p.y); oy1 = max(oy1, p.y); }
		x.cav.Clear(); x.cavBox.Clear();
		foreach (var q in cav) {
			double[] bx = { 1e9, 1e9, -1e9, -1e9 };
			foreach (var p in q) { bx[0] = min(bx[0], p.x); bx[1] = min(bx[1], p.y); bx[2] = max(bx[2], p.x); bx[3] = max(bx[3], p.y); }
			if (q.Count < 3 || bx[2] < ox0 || bx[0] > ox1 || bx[3] < oy0 || bx[1] > oy1) continue;
			x.cav.Add(q); x.cavBox.Add(bx);
		}
	}
	internal static bool inCavity(Body A, V2 p) {
		for (int i = 0; i < A.cav.Count; i++) {
			double[] b = A.cavBox[i];
			if (p.x < b[0] || p.x > b[2] || p.y < b[1] || p.y > b[3]) continue;
			if (carve.inConvex(A.cav[i], p)) return true;
		}
		return false;
	}
	internal static double boxDist2(double[] b, V2 p) {   // (squared distance from a point to a box; 0 inside)
		double dx = max(b[0] - p.x, 0.0, p.x - b[2]), dy = max(b[1] - p.y, 0.0, p.y - b[3]);
		return dx * dx + dy * dy;
	}

	// Contacts use a capped version: a tiny part struck by a heavy fast one (a sear hit by a recoiling slide) would
	// otherwise be spun further in one step than its stops can catch. Nothing real turns more than ~0.04 rad per
	// contact correction in 1/8000 s; anything left over is resolved over the next steps.
	internal static void solveContact(Body A0, Body B0, V2 pA, V2 pB, double nx, double ny, double c) {
		Body A = A0.root != null ? A0.root : A0;
		Body B = B0.root != null ? B0.root : B0;
		if (ReferenceEquals(A, B)) return;
		double rax = pA.x - A.x, ray = pA.y - A.y, rbx = pB.x - B.x, rby = pB.y - B.y;
		double ca = rax * ny - ray * nx, cb = rbx * ny - rby * nx;
		double w = A.invM + A.invI * ca * ca + B.invM + B.invI * cb * cb;
		if (w <= 0) return;
		double l = c / w, rot = max(Math.Abs(A.invI * ca * l), Math.Abs(B.invI * cb * l));
		_ = rot;  // (a cap on the rotation here made stops too soft for fast light parts)
		solve(A0, B0, pA, pB, nx, ny, c);
	}
	// (contacts' friction: a local point on a body at another pose)
	internal static V2 at(double x, double y, double a, V2 p) { double c = Math.Cos(a), sn = Math.Sin(a); return new V2(x + c * p.x - sn * p.y, y + sn * p.x + c * p.y); }
	// (contacts' eachEdge on a carved part: the nearest outline edge point that isn't in a cut)
	internal static void cavEdge(Body A, V2 l, int i, int n, ref double best, ref V2 bq) {
		V2 q = closestOnSeg(l, A.lp[i], A.lp[i + 1 < n ? i + 1 : 0], out double d2);
		if (d2 < best && !inCavity(A, q)) { best = d2; bq = q; }
	}

	internal static bool leavesCase(Sim S) { return !S.design.breech.cart.burnsAway(); }  // caseless, paper and muzzle loads burn away
	internal static void fireChamber(Sim S) {  // the chamber that's swapped in goes off
		if (S.barrelC > heat.FAILS) {   // too hot: the primer cooks soft, the powder burns wrong: this one may not go
			S.heatRng ^= S.heatRng << 13; S.heatRng ^= S.heatRng >> 17; S.heatRng ^= S.heatRng << 5;
			if ((S.heatRng & 0xFFFF) / 65536.0 < min(0.6, (S.barrelC - heat.FAILS) / 250)) {
				S.malfCount[(int)Malf.Overheated]++; S.events.Add(new Event(Ev.Malfunction, S.t)); S.events.Add(new Event(Ev.Click, S.t));
				S.heatMisfires++;
				return;
			}
		}
		S.barrelC += S.barrelPer;
		S.shotPower = 1;
		S.fireT = S.t;
		if (S.chambers.Count != 0) S.chambers[S.cur].shotT = S.t;
		S.chambered = false; S.spent = leavesCase(S); S.shots++; S.recoilPeak = 0; S.recoilImpulse = 0;
		if (muzzle.isMuzzle(S, S.cur)) muzzle.shot(S);   // what was down the bore: its own push and what it throws
		ammo.onShot(S);   // (0.10.31) the powder, the case, the load: squibs, bursts, split cases, fouling
		S.events.Add(new Event(Ev.Bang, S.t));
		// designed lugs too small for the push: they shear, and nothing holds the bolt any more
		foreach (var J in S.joints)
			if (J.type == JT.AutoLug && J.engaged && !J.broken && J.strength > 0 && J.strength < 1) {
				J.broken = true;
				if (S.malf == Malf.None) { S.malf = Malf.LugsSheared; S.malfCount[(int)Malf.LugsSheared]++; S.events.Add(new Event(Ev.Malfunction, S.t)); }
			}
	}

	internal static Sim finishBuild(Sim S) {
		Sim s = S;
		V2 anc(Body b, V2 p) => new V2(p.x / 1000 - b.x0, p.y / 1000 - b.y0);
		V2 rel(Body B, Body A) => new V2(A.x0 - B.x0, A.y0 - B.y0);
		var welded = new HashSet<string>();
		for (int i = 0; i < s.design.joints.Count; i++) {
			JointDef j = s.design.joints[i];
			Body A = s.find(j.a);
			Body B = s.find(j.b);
			if (A == null || B == null || ReferenceEquals(A, B)) continue;
			var J = new Joint(); J.j = j; J.defIndex = i; J.A = A; J.B = B;
			if (j.type == "pin" || j.type == "weld") {
				J.type = j.type == "pin" ? JT.Pin : JT.Weld;
				J.la = anc(A, j.p); J.lb = anc(B, j.p);
				welded.Add(A.id + "|" + B.id); welded.Add(B.id + "|" + A.id);
			} else if (j.type == "track") {
				if (j.path.Count < 2) continue;
				J.type = JT.Track; J.la = anc(A, j.p);
				foreach (var p in j.path) J.path.Add(anc(B, p));
			} else if (j.type == "spring") {
				J.type = JT.Spring; J.la = anc(A, j.pa); J.lb = anc(B, j.pb);
				if (j.kind == "leaf") {  // push direction: perpendicular to the leaf, in the root part's frame
					double dx = j.pb.x - j.pa.x, dy = j.pb.y - j.pa.y, l = hypot(dx, dy);
					if (l < 1e-9) l = 1;
					J.nrm = new V2(-dy / l, dx / l);
					if (j.flip) J.nrm = new V2(-J.nrm.x, -J.nrm.y);
					J.rel0 = anc(A, j.pb);  // where the leaf tip sits, carried by the root part
				}
			} else if (j.type == "magwell") {
				if (j.path.Count < 2 || !A.isMag || s.mwIdx >= 0) continue;
				J.type = JT.Magwell; J.la = anc(A, j.p);
				foreach (var p in j.path) J.path.Add(anc(B, p));
				for (int k = 0; k < j.path.Count; k++) J.pathAng.Add((k < j.pathAng.Count ? j.pathAng[k] : 0) * D2R);
				J.attached = true; J.latched = true;
				s.mwIdx = s.joints.Count;
				s.magTmpl = A.d;
				J.R = empty(j.rel) ? null : s.find(j.rel);
				if (ReferenceEquals(J.R, s.world)) J.R = null;
				welded.Add(A.id + "|" + B.id); welded.Add(B.id + "|" + A.id);
			} else if (j.type == "cam" || j.type == "lug" || j.type == "latch") {
				J.type = j.type == "cam" ? JT.Cam : j.type == "lug" ? JT.Lug : JT.Latch;
				J.rel0 = rel(B, A);
				if (J.type == JT.Latch) { J.R = s.find(j.rel); if (ReferenceEquals(J.R, s.world)) J.R = null; if (J.R != null) { J.relR0 = rel(B, J.R); J.relRA0 = rel(A, J.R); } }
			} else continue;
			s.joints.Add(J);
			if (j.type == "pin")   // further parts on this pin: each held to the first part at the same point
				foreach (var m in j.more) {
					Body C = s.find(m);
					if (C == null || ReferenceEquals(C, A)) continue;
					Joint K = J.Clone(); K.B = C; K.lb = anc(C, j.p);
					s.joints.Add(K);
					Body[] abc = { A, B, C };
					foreach (Body X in abc) foreach (Body Y in abc) if (!ReferenceEquals(X, Y)) welded.Add(X.id + "|" + Y.id);
					foreach (var m2 in j.more) { Body E = s.find(m2); if (E != null) if (!ReferenceEquals(E, C)) welded.Add(C.id + "|" + E.id); }
				}
		}
		// (0.9.7) A bolt that turns locks when it's turned shut, whatever else is drawn: it holds at home and can't be pulled
		// back (or blown back by a shot) until it has turned far enough to free its lugs, and it can't be turned shut
		// anywhere but home. Drawn lugs still lock it as before; a lug joint of the player's own replaces this.
		foreach (var b in s.bodies) {
			BodyDef d = b.d;
			if (d == null || !d.rollOn || b.@fixed || b.invIr <= 0 || b.root != null || b.slice) continue;
			// (a bolt: marked as one, the breech, or with a bolt handle. A barrel that turns, say, locks the way its joints say)
			if (!(d.bolt || d.handle > 0 || (s.design.breech.on && s.design.breech.breech == d.id))) continue;
			bool own = false;
			foreach (var j in s.design.joints) if (j.type == "lug" && j.a == d.id) own = true;
			// lugs drawn as parts welded to it (solid ones that turn with it) lock it by their shape instead
			bool solidPiece(string id) {
				int k = s.design.bodyIndex(id);
				return k >= 0 && !s.design.bodies[k].@fixed && s.design.bodies[k].layer != "none";
			}
			foreach (var j in s.design.joints)
				if (j.type == "weld" && ((j.a == d.id && solidPiece(j.b)) || (j.b == d.id && solidPiece(j.a)))) own = true;
			if (!empty(d.weld))
				foreach (var o in s.design.bodies) if (!ReferenceEquals(o, d) && o.weld == d.weld && solidPiece(o.id)) own = true;
			bool camHead = false;   // (a straight pull's head: it locks to the receiver whatever's welded on; its body turns it)
			foreach (var j in s.design.joints) if (j.type == "cam" && j.a == d.id) camHead = true;
			if (own && !d.lugs.on && !camHead) continue;   // (lugs designed in the Bolt tab lock it whatever else is welded on)
			bool ownJoint = false;
			foreach (var j in s.design.joints) if (j.type == "lug" && j.a == d.id) ownJoint = true;
			if (ownJoint) continue;
			// what it rides on: its track's part, else the chamber's part
			JointDef tr = null;
			foreach (var j in s.design.joints) if (j.type == "track" && j.a == d.id) { tr = j; break; }
			Body B = tr != null ? s.find(tr.b) : s.find(s.design.breech.chamber);
			// (riding in a part that moves itself: a straight pull's head in its bolt body. It locks into what's fixed:
			// the chamber's part, home where it's drawn)
			if (B != null && !ReferenceEquals(B, s.world) && !B.@fixed) { B = s.find(s.design.breech.chamber); tr = null; }
			if (B == null || ReferenceEquals(B, b)) B = s.world;
			var jd = new JointDef();
			jd.type = "autolug"; jd.a = d.id; jd.b = ReferenceEquals(B, s.world) ? "world" : B.id;
			var J = new Joint(); J.j = jd; J.A = b; J.B = B; J.type = JT.AutoLug;
			J.rel0 = rel(B, b);
			if (tr != null && tr.path.Count >= 2) {   // home: the end of its track toward the muzzle (it may be drawn open)
				BreechDef br = s.design.breech;
				double fwd = br.muzzle.x >= br.face.x ? 1 : -1, best = 0;
				bool first = true;
				foreach (var p in tr.path) { double dx = (p.x - tr.p.x) / 1000; if (first || dx * fwd > best * fwd) best = dx; first = false; }
				J.rel0.x += best;
			}
			J.un = boltUnlockDeg(d) * D2R;
			J.strength = lugStrength(s.design, d);
			J.raceway = camHead;
			s.autoJoints.Add(jd);
			s.joints.Add(J);
		}
		foreach (var am in s.design.addMass) {   // attachments fitted to the gun: their weight on the part they ride on
			Body b = s.find(am.first);
			if (b == null || ReferenceEquals(b, s.world) || am.second <= 0) continue;
			double m = am.second / 1000;
			b.m += m; b.I += m * 0.03 * 0.03;   // (about 30 mm off its middle)
			if (!b.@fixed) { b.invM = 1 / b.m; b.invI = 1 / b.I; }
		}
		{   // welded parts become rigid assemblies: union the weld groups, pick a root, fold the pieces' mass into it
			var grp = new int[s.bodies.Count];
			for (int i = 0; i < grp.Length; i++) grp[i] = i;
			int top(int i) => grp[i] == i ? i : (grp[i] = top(grp[i]));
			var index = new Dictionary<Body, int>();   // (b - s.bodies.data(); Body hashes by identity)
			for (int i = 0; i < s.bodies.Count; i++) index[s.bodies[i]] = i;
			int idx(Body b) => ReferenceEquals(b, s.world) ? -1 : index[b];
			{   // welded parts (the same weld tag) are one solid piece
				var first = new Dictionary<string, int>();
				for (int i = 0; i < s.bodies.Count; i++) {
					BodyDef d = s.bodies[i].d;
					if (d == null || empty(d.weld) || s.bodies[i].slice || !empty(s.bodies[i].tmpl)) continue;
					if (!first.TryGetValue(d.weld, out int it)) first[d.weld] = i;
					else grp[top(i)] = top(it);
				}
			}
			for (int i = 0; i < s.bodies.Count; i++) {  // a carved part's slices are one solid
				if (!s.bodies[i].slice) continue;
				Body m = s.find(s.bodies[i].d.id);
				if (m != null) grp[top(i)] = top(idx(m));
			}
			foreach (var J in s.joints) {
				if (J.type != JT.Weld) continue;
				int a = idx(J.A), b = idx(J.B);
				if (a < 0 || b < 0) continue;
				grp[top(a)] = top(b);
				J.merged = true;
			}
			var rootOf = new Dictionary<int, int>();
			for (int i = 0; i < s.bodies.Count; i++) {
				int g = top(i);
				if (!rootOf.TryGetValue(g, out int it)) { rootOf[g] = i; continue; }
				Body cur = s.bodies[it]; Body b = s.bodies[i];
				static double rank(Body x) => (x.@fixed ? 1e6 : 0) + (x.invIr > 0 ? 1e3 : 0) + x.m;
				if (rank(b) > rank(cur)) rootOf[g] = i;
			}
			for (int i = 0; i < s.bodies.Count; i++) {
				Body r = s.bodies[rootOf[top(i)]];
				Body p = s.bodies[i];
				if (ReferenceEquals(r, p)) continue;
				p.root = r;
				p.off = new V2(p.x0 - r.x0, p.y0 - r.y0);
				r.pieces.Add(p);
				if (r.@fixed) { p.@fixed = true; p.invM = p.invI = p.invIr = 0; continue; }
				double d2 = p.off.x * p.off.x + p.off.y * p.off.y;
				r.I += p.I + p.m * d2;
				if (r.invIr > 0) r.Ir += p.m * ((p.y0 - r.y0) * (p.y0 - r.y0) + (p.z - r.z) * (p.z - r.z));
				r.m += p.m;
				r.invM = 1 / r.m; r.invI = 1 / r.I;
				if (r.invIr > 0) r.invIr = 1 / r.Ir;
				p.@fixed = false; p.invM = p.invI = p.invIr = 0;
			}
		}
		foreach (var b in s.bodies) b.zBuilt = b.z;
		foreach (var b in s.bodies) {   // parts that slide across the gun: their whole welded piece goes
			if (b.@fixed || b.d == null || (b.d.acrossMin == 0 && b.d.acrossMax == 0)) continue;
			Body r = b.root != null ? b.root : b;
			if (!r.@fixed && r.invIr <= 0) r.zFree = true;   // (not a turning bolt: its pieces' depth comes from its roll)
		}
		foreach (var b in s.bodies) {   // (0.10.17) parts that swing out across the gun about a hinge: their whole welded piece goes
			if (b.@fixed || b.d == null || !b.d.swing.on || b.isMag) continue;
			Body r = b.root != null ? b.root : b;
			if (r.@fixed || r.invIr > 0 || r.swDef != null) continue;
			r.swDef = b.d;
			var sg = b.d.swing;
			double ux = Math.Cos(sg.dir * D2R), uy = Math.Sin(sg.dir * D2R), nx = -uy, ny = ux, za = sg.z / 1000;
			V2 a = new V2(sg.at.x / 1000, sg.at.y / 1000);
			double own = r.m;
			foreach (Body p in r.pieces) own -= p.m;
			void add(Body q, double m) {
				double rr = (q.x - a.x) * nx + (q.y - a.y) * ny, dz = q.z - za;
				// about the hinge: its middle's distance, its own spread in the side view (from I) and through its thickness
				double spread = q.m > 0 ? q.I / q.m : 0;
				r.swI += m * (rr * rr + dz * dz + spread * 0.5 + q.zh * q.zh / 3);
			}
			add(r, max(own, 1e-5));
			foreach (Body p in r.pieces) add(p, p.m);
			r.swI = max(r.swI, 1e-9);
		}
		static bool zCan(Body x) { Body r = x.root != null ? x.root : x; return r.zFree || x.isMag; }
		for (int i = 0; i < s.bodies.Count; i++)
			for (int k = i + 1; k < s.bodies.Count; k++) {
				Body a = s.bodies[i]; Body b = s.bodies[k];
				if (a.@fixed && b.@fixed) continue;
				if (ReferenceEquals(a.root != null ? a.root : a, b.root != null ? b.root : b)) continue;  // one rigid assembly
				string la = a.d.layer; string lb = b.d.layer;
				if (la == "none" || lb == "none") continue;
				bool share = false;  // a part can sit on several layers ("AB")
				foreach (char c in la) if (c >= 'A' && c <= 'C' && find(lb, c) >= 0) share = true;
				if (!share) continue;
				if (a.rollParent == null && b.rollParent == null && !zCan(a) && !zCan(b) && Math.Abs(a.z - b.z) >= a.zh + b.zh - 1e-5) continue;  // side by side in depth: they never meet
				if (welded.Contains(a.id + "|" + b.id)) continue;
				s.pairs.Add((a, b));
			}
		foreach (var bb in s.bodies) {  // pieces of a rotating bolt turn with it
			Body ch = bb;
			Body par = ch.root;
			if (par == null || par.invIr <= 0 || ch.@fixed) continue;
			ch.rollParent = par;
			ch.lp0 = copyList(ch.lp); ch.z0 = ch.z; ch.zh0 = ch.zh;
			ch.axisDy = ch.y0 - par.y0;  // drawn level: the bolt's axis runs through its centre
			ch.axisDz = ch.z - par.z;
			ch.rollShaped = 1e9;
			reshapeRolled(ch);
		}
		BreechDef bd = s.design.breech;   // (`br` in C++)
		if (bd.on) {
			s.BR = s.find(bd.breech);
			if (ReferenceEquals(s.BR, s.world)) s.BR = null;
			s.CH = s.find(bd.chamber);
			if (s.CH == null) s.CH = s.world;
			if (s.BR != null && bd.hasFace) { s.hasFace = true; s.faceB = anc(s.BR, bd.face); s.faceC = anc(s.CH, bd.face); }
			if (bd.hasMuzzle) { s.hasMuzzle = true; s.muzC = anc(s.CH, bd.muzzle); }
			s.chambered = bd.loaded;
			s.chambers = listOf(1 + bd.more.Count, () => new Sim.Chamber());
			for (int k = 0; k < bd.more.Count; k++) {  // the further chambers
				ChamberDef cd = bd.more[k];
				Sim.Chamber c = s.chambers[k + 1];
				c.BR = s.find(empty(cd.breech) ? bd.breech : cd.breech);
				if (ReferenceEquals(c.BR, s.world)) c.BR = null;
				c.CH = s.find(cd.chamber);
				if (c.CH == null) c.CH = s.world;
				if (c.BR != null) { c.hasFace = true; c.faceB = anc(c.BR, cd.face); c.faceC = anc(c.CH, cd.face); }
				if (cd.hasMuzzle) { c.hasMuzzle = true; c.muzC = anc(c.CH, cd.muzzle); }
				c.chambered = cd.loaded;
				c.cart = (cd.ownCart ? cd.cart : bd.cart).Clone();
				c.impulse = cd.ownCart && bd.cartImpulse ? round(max(0.0, ventShot(c.cart, bd.venturi).push) * 100) / 100 : bd.impulse;
			}
			s.rounds = bd.rounds;
			s.feedMode = bd.feedMode;
			if (bd.cylinder.on) {   // a revolving cylinder: every chamber loaded (or none), the first in line
				s.cyl = listOf(clamp(bd.cylinder.chambers, 2, 12), bd.loaded ? 1 : 0);
				s.cylAt = 0;
				if (!empty(bd.cylinder.indexBy)) {
					Body p = s.find(bd.cylinder.indexBy);
					s.cylBy = ReferenceEquals(p, s.world) ? null : p;
					foreach (var j in s.design.joints) if (j.type == "pin" && (j.a == bd.cylinder.indexBy || j.b == bd.cylinder.indexBy)) s.cylPivot = true;
				}
			}
			if (bd.ignition == "striker" && !empty(bd.striker)) {
				s.STR = s.find(bd.striker);
				if (ReferenceEquals(s.STR, s.world)) s.STR = null;
				if (s.STR != null) { s.strikerIgnition = true; s.strTip = anc(s.STR, bd.strikerTip); }
			}
			s.gas = listOf(bd.gas.Count, () => new Sim.GasRun());
			for (int i = 0; i < bd.gas.Count; i++) {
				Body p = s.find(bd.gas[i].piston);
				var g = s.gas[i]; g.P = ReferenceEquals(p, s.world) ? null : p; s.gas[i] = g;
			}
		}
		foreach (var b in s.bodies) {  // controls bound to keys
			BodyDef d = b.d;
			if (d.ctrl == "none" || d.key == "none" || b.@fixed || b.slice) continue;
			var p = new Pusher(); p.b = b; p.l = anc(b, d.ctrlPt);
			p.dx = Math.Cos(d.ctrlDir * D2R); p.dy = Math.Sin(d.ctrlDir * D2R);
			p.force = d.ctrlForce; p.key = d.key;
			if (p.key == "empty") s.hasEmptyKey = true;
			s.pushers.Add(p);
		}
		cartridgeSetup(s);
		for (int k = 1; k < chamberCount(s); k++) { useChamber(s, k); cartridgeSetup(s); }  // each chamber cut for its own round
		useChamber(s, 0);
		if (s.BR != null) {  // does a spring close the breech? then an action stuck open is a jam, not a bolt left open
			Body br = s.BR.root != null ? s.BR.root : s.BR;
			foreach (var J in s.joints)
				if (J.type == JT.Spring && (ReferenceEquals(J.A.root != null ? J.A.root : J.A, br) || ReferenceEquals(J.B.root != null ? J.B.root : J.B, br))) s.breechSprung = true;
			foreach (var g in s.gas) {   // a gas piston with a spring to bring it back: the gun loads itself (the piston works the breech)
				if (g.P == null || g.P.@fixed) continue;
				Body pr = g.P.root != null ? g.P.root : g.P;
				foreach (var J in s.joints)
					if (J.type == JT.Spring && (ReferenceEquals(J.A.root != null ? J.A.root : J.A, pr) || ReferenceEquals(J.B.root != null ? J.B.root : J.B, pr))) s.breechSprung = true;
			}
		}
		if (bd.on && bd.openBolt && !s.strikerIgnition && s.BR != null && s.hasFace && s.CH != null) {
			// an open bolt starts as it would be carried: back on the sear, the chamber empty
			Body R = s.BR.root != null ? s.BR.root : s.BR;
			V2 u = bd.hasMuzzle ? new V2(bd.muzzle.x - bd.face.x, bd.muzzle.y - bd.face.y) : new V2(1, 0);
			double l = hypot(u.x, u.y); if (l < 1e-9) { u = new V2(1, 0); l = 1; }
			double back = (searPoint(bd) + 0.5) / 1000;
			R.x -= u.x / l * back; R.y -= u.y / l * back; R.px = R.x; R.py = R.y;
			if (R.pieces.Count != 0) placePieces(R);
			s.chambered = false; s.searHeld = true; s.searUp = true;
		}
		muzzle.setup(s);   // muzzle-loaded chambers and percussion caps (nothing for other guns)
		return S;
	}

	// ---------- parts that turn with a bolt ----------
	internal static List<V2> hull(List<V2> p) {
		p.Sort((a, b) => a.x < b.x || (a.x == b.x && a.y < b.y) ? -1 : b.x < a.x || (b.x == a.x && b.y < a.y) ? 1 : 0);
		if (p.Count < 3) return p;
		var h = new V2[2 * p.Count];
		int k = 0;
		static double cr(V2 o, V2 a, V2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
		for (int i = 0; i < p.Count; i++) { while (k >= 2 && cr(h[k - 2], h[k - 1], p[i]) <= 0) k--; h[k++] = p[i]; }
		for (int i = p.Count - 1, t = k + 1; i > 0; i--) { while (k >= t && cr(h[k - 2], h[k - 1], p[i - 1]) <= 0) k--; h[k++] = p[i - 1]; }
		var r = new List<V2>(k - 1);   // (h.resize(k - 1))
		for (int i = 0; i < k - 1; i++) r.Add(h[i]);
		return r;
	}
	// Contact points along the outline: about 40 round a small part (a sear nose has millimetre faces),
	// never further apart than 2.5 mm on big ones.
	internal const double CONTACT_REACH = 0.005;   // deeper than this (m) a point isn't pushed out (see contacts)
	internal static void buildAccel(Body b) {
		b.acc = new Body.Accel();
		int n = b.lp.Count;
		if (n < 48) return;   // few edges: checking them all is quicker
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in b.lp) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
		var A = b.acc;
		const double R = CONTACT_REACH;
		A.x0 = x0 - R; A.y0 = y0 - R;
		double w = x1 - x0 + 2 * R, h = y1 - y0 + 2 * R;
		A.cell = max(0.001, w / 96, h / 96);
		A.gw = max(1, (int)Math.Ceiling(w / A.cell)); A.gh = max(1, (int)Math.Ceiling(h / A.cell));
		A.near = listOf(A.gw * A.gh, () => new List<int>());
		A.close = listOf(A.gw * A.gh, () => new List<int>());
		A.tight = 0.0005;
		A.nb = clamp(n / 4, 8, 1024);
		A.band = max(1e-6, (y1 - y0) / A.nb);
		A.bands = listOf(A.nb, () => new List<int>());
		for (int i = 0; i < n; i++) {
			V2 p = b.lp[i], q = b.lp[(i + 1) % n];
			int c0 = clamp((int)Math.Floor((min(p.x, q.x) - R - A.x0) / A.cell), 0, A.gw - 1);
			int c1 = clamp((int)Math.Floor((max(p.x, q.x) + R - A.x0) / A.cell), 0, A.gw - 1);
			int r0 = clamp((int)Math.Floor((min(p.y, q.y) - R - A.y0) / A.cell), 0, A.gh - 1);
			int r1 = clamp((int)Math.Floor((max(p.y, q.y) + R - A.y0) / A.cell), 0, A.gh - 1);
			for (int r = r0; r <= r1; r++)
				for (int c = c0; c <= c1; c++) A.near[r * A.gw + c].Add(i);
			double T = A.tight;
			c0 = clamp((int)Math.Floor((min(p.x, q.x) - T - A.x0) / A.cell), 0, A.gw - 1);
			c1 = clamp((int)Math.Floor((max(p.x, q.x) + T - A.x0) / A.cell), 0, A.gw - 1);
			r0 = clamp((int)Math.Floor((min(p.y, q.y) - T - A.y0) / A.cell), 0, A.gh - 1);
			r1 = clamp((int)Math.Floor((max(p.y, q.y) + T - A.y0) / A.cell), 0, A.gh - 1);
			for (int r = r0; r <= r1; r++)
				for (int c = c0; c <= c1; c++) A.close[r * A.gw + c].Add(i);
			int b0 = clamp((int)Math.Floor((min(p.y, q.y) - y0) / A.band), 0, A.nb - 1);
			int b1 = clamp((int)Math.Floor((max(p.y, q.y) - y0) / A.band), 0, A.nb - 1);
			for (int k = b0; k <= b1; k++) A.bands[k].Add(i);
		}
		A.y0band = y0;
		A.lb[0] = x0; A.lb[1] = y0; A.lb[2] = x1; A.lb[3] = y1;
		A.n = n;
	}

	// ---------- magazines ----------
	// A side magazine: held in the side view where its mouth meets the action, and slid in and out across the gun.
	// Released, it slides out (as if pulled) and is let go once clear; a loose one held up to the well slides in.
	internal static void solveSideWell(Sim S, Joint J) {
		Body B = J.B;
		V2 seat = wpt(B, J.path[0]);
		if (J.A == null) {
			foreach (var b in S.bodies) {
				if (!b.isMag || !b.loose || sideOf(b) == 0) continue;
				V2 pb = wpt(b, J.la);   // (`pa` in C++)
				double da = remainder(b.a - B.a, 2 * 3.14159265358979323846);
				if (hypot(pb.x - seat.x, pb.y - seat.y) < 0.010 && Math.Abs(da) < 15 * D2R) {
					J.A = b; b.loose = false; J.attached = true; J.latched = false; J.engaged = false;
					J.zOut = Math.Abs(b.z - b.d.z / 1000);
					break;
				}
			}
			if (J.A == null) return;
		}
		Body M = J.A;
		int side = sideOf(M);
		double travel = M.d.thick / 1000 + 0.004;   // out until its whole length is clear of the gun
		bool release = S.magRelease;
		if (J.R != null && hypot(J.R.x - J.R.x0, J.R.y - J.R.y0) * 1000 > J.j.releaseAt) release = true;
		if (release && J.latched) { J.latched = false; J.engaged = true; }
		if (J.latched) J.zOut = 0;
		else if (J.engaged) J.zOut += 0.9 * H;                    // on its way out
		else J.zOut = max(0.0, J.zOut - 0.9 * H);                 // on its way in
		if (J.zOut > travel) {                                    // clear of the gun: it's in your hand, then on the bench
			M.z = M.d.z / 1000 + side * J.zOut;
			J.attached = false; J.A = null; M.loose = true; J.engaged = false;
			return;
		}
		M.z = M.d.z / 1000 + side * J.zOut;
		V2 pa = wpt(M, J.la);
		double Ls = hypot(seat.x - pa.x, seat.y - pa.y);   // (`L` in C++)
		if (Ls > 1e-9) solve(M, B, pa, seat, (seat.x - pa.x) / Ls, (seat.y - pa.y) / Ls, Ls);
		solveAng(M, B, J.pathAng.Count == 0 ? 0 : J.pathAng[0]);
		if (!J.latched && !J.engaged && J.zOut <= 0) J.latched = true;
	}
	internal static bool lyingMag(Sim S, Body b, Joint J) {   // a magazine out of the gun, not in the hand
		return !b.gone && b.isMag && b.loose && !(J != null && ReferenceEquals(J.A, b)) && b.top == null && !(S.hand.on && ReferenceEquals(S.hand.b, b));
	}
	// (spawnMagazine: the def that takes the place of `dp` in extraDefs)
	internal static void replaceDef(Sim S, BodyDef dp, BodyDef d) {
		for (int i = 0; i < S.extraDefs.Count; i++) if (ReferenceEquals(S.extraDefs[i], dp)) { S.extraDefs[i] = d; return; }
	}

	// ---------- gas ports ----------
	internal static void gasPort(Sim S, BreechDef br, int i, ref Sim.GasRun R) {   // (gasForces' loop body; `continue` = return)
		GasPortDef g = br.gas[i];
		if (R.P == null || R.P.@fixed) return;
		int k = clamp(g.chamber, 0, chamberCount(S) - 1);
		double t0 = S.chambers.Count == 0 ? S.fireT : S.chambers[k].shotT;
		if (t0 < -1e8 || S.t < t0) return;
		if (R.shot != t0) { R.shot = t0; R.pc = 0; R.vol = 0; R.vented = false; R.impulse = 0; R.start = new V2(R.P.x, R.P.y); }
		double tt = S.t - t0;
		if (R.vented || tt > 0.02) return;
		useChamber(S, k);
		V2 face = k == 0 ? br.face : br.more[k - 1].face, muz = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
		bool hasMuz = k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle;
		Body CH = S.CH;
		useChamber(S, 0);
		// (this bore's own, swapped in.) The C++ takes `const Cartridge& c = br.cart;` while chamber k is swapped in, but
		// it is a reference to the field: after the swap back it reads chamber 0's cartridge whatever k is. Read here, after
		// the swap back, it gives the same numbers.
		Cartridge c = br.cart;
		if (!hasMuz || CH == null) return;
		double Lb = hypot(muz.x - face.x, muz.y - face.y) / 1000, x0 = c.caseLen / 1000, Lt = max(0.01, Lb - x0);
		double v = max(30.0, c.velocity * Math.Sqrt(max(0.1, S.powerScale)) * (S.shotPower == 1 ? 1.0 : max(0.05, S.shotPower)));   // (0.10.31: shotPower is the shot's speed against usual)
		double m = c.bulletMass / 1000 * max(1, c.projectiles), dia = c.bulletDia / 1000, Ab = 3.14159265358979 * dia * dia / 4;
		if (c.shot()) { m = c.pelletMass() / 1000 * max(1, c.projectiles); dia = c.baseDia * 0.92 / 1000; Ab = 3.14159265358979 * dia * dia / 4; }
		if (Ab <= 0 || m <= 0) return;
		double Pavg = m * v * v / (2 * Lt * Ab), tex = 2 * Lt / v;
		double xp = g.at / 1000 - x0;
		double b = ammo.powderOf(c.powder).falloff, cN = b / (1 - Math.Exp(-b));   // (0.10.31: fast powders fall away sooner)
		double Pport = 0;
		if (g.at / 1000 <= Lb) {
			double tp = xp <= 0 ? 0 : 2 * Math.Sqrt(xp * Lt) / v;   // when the bullet's base passes the port
			if (tt >= tp && tt < tex) { double xb = (v * tt / (2 * Lt)) * (v * tt / (2 * Lt)); Pport = Pavg * cN * Math.Exp(-b * xb); }
			else if (tt >= tex) Pport = Pavg * cN * Math.Exp(-b) * Math.Exp(-(tt - tex) / 0.0003);
		}
		// which way: back along the bore (as the part the bore is in now lies), turned by the port's angle
		double ux = muz.x - face.x, uy = muz.y - face.y, ul = hypot(ux, uy);
		ux /= ul; uy /= ul;
		double ca = Math.Cos(CH.a), sa = Math.Sin(CH.a), wx = -(ux * ca - uy * sa), wy = -(ux * sa + uy * ca);
		double dr = g.dir * D2R, dx = wx * Math.Cos(dr) - wy * Math.Sin(dr), dy = wx * Math.Sin(dr) + wy * Math.Cos(dr);
		double trav = ((R.P.x - R.start.x) * dx + (R.P.y - R.start.y) * dy) * 1000;
		if (trav >= g.stroke) { R.vented = true; R.pc = 0; return; }
		// the cylinder: a millimetre of room behind the piston to start with, growing as it moves. Gas flows in (or back
		// out) through the port at a rate set by the port's size and the difference in pressure; the same gas in a
		// bigger space pushes less.
		double Ap = 3.14159265358979 * (g.pistonDia / 1000) * (g.pistonDia / 1000) / 4, Ao = 3.14159265358979 * (g.portDia / 1000) * (g.portDia / 1000) / 4;
		double V = Ap * (0.001 + max(0.0, trav) / 1000), Vprev = R.vol > 0 ? R.vol : V;
		{   // the bore's gas shared with the cylinder: a big cylinder draws the bore down (the bullet's base, or the muzzle)
			double xb = tt < tex ? x0 + Lt * (v * tt / (2 * Lt)) * (v * tt / (2 * Lt)) : Lb;
			double Vb = Ab * xb;
			Pport *= Vb / (Vb + V);
		}
		double PV = R.pc * Vprev + 60.0 * Ao * (Pport - R.pc) * H;   // (60: set so an AR-15 or AK carrier leaves at about 6 m/s, as real ones do)
		R.vol = V;
		R.pc = max(0.0, PV / V);
		double F = R.pc * Ap;
		R.P.fx += dx * F; R.P.fy += dy * F;
		if (!CH.@fixed) { CH.fx -= dx * F; CH.fy -= dy * F; }
		R.impulse += F * H;
	}
}
