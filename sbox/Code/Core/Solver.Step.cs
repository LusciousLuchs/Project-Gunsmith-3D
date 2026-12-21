// Gunsmith3D - mechanism solver (solver.cpp, second half): sliding and swinging across the gun, the substep and run,
// recorded animations (playAnim/animTick), the stripper clip's strip, cheats and the physics failsafe. The first half
// (geometry, XPBD primitives, building, contacts, magazines, gas) is in Solver.cs.
using static PolyGun.sim;

namespace PolyGun;

public static partial class sim {

	// ---------- step ----------
	public static void substep(Sim S) {
		BreechDef br = S.design.breech;
		cylinderStep(S);
		if (S.hasEmptyKey) { Body M = seatedMag(S); setKey(S, "empty", M != null && M.rounds == 0); }   // a drawn hold-open catch, lifted by the follower
		foreach (var b in S.bodies) { b.fx = b.fy = b.tq = b.tr = 0; b.rfx = b.rfy = 0; }
		Joint MW = magwell(S);
		V2 acc = S.frameAccel;
		if (S.limp > 0 && S.t > S.fireT && S.CH != null) {  // a loose hold: the frame is driven back by the shot, so in its frame
			// everything that moves is thrown forward for a few milliseconds, robbing the slide of travel
			double tau = 0.004, mGun = 0;
			foreach (var b in S.bodies) if (!b.isRound && !b.isMag && b.m > 0 && b.root == null) mGun += b.m;
			mGun = max(mGun, 0.3) + 0.5;  // plus the hand and wrist that go with it
			double a = S.limp * S.design.breech.impulse * S.powerScale * S.shotPower / mGun / tau * Math.Exp(-(S.t - S.fireT) / tau);
			acc.x += Math.Cos(S.CH.a) * a; acc.y += Math.Sin(S.CH.a) * a;
		}
		foreach (var b in S.bodies) {  // gravity (and the shooter's motion) acts on every moving part
			if (b.@fixed || b.staged) continue;
			// a seated magazine and the round under its lips are held by the frame: they get gravity only
			bool held = (b.isMag && !b.loose) || (b.isRound && (b.rs == RS.Presented || b.rs == RS.Tube));
			V2 a = held ? S.frameAccel : acc;
			b.fx += b.m * a.x; b.fy += b.m * a.y;
		}
		// springs (explicit force)
		foreach (var J in S.joints) {
			if (J.type != JT.Spring) continue;
			Body A = J.A, B = J.B;
			if (J.j.kind == "leaf") {  // pushes B's contact point along the leaf normal, never pulls
				V2 tip = wpt(A, J.rel0), pb = wpt(B, J.lb);
				double c = Math.Cos(A.a), sn = Math.Sin(A.a);
				double nx = c * J.nrm.x - sn * J.nrm.y, ny = sn * J.nrm.x + c * J.nrm.y;
				double sep = (pb.x - tip.x) * nx + (pb.y - tip.y) * ny;  // how far B has moved off along the push direction
				double defl = J.j.preload / 1000 - sep;
				double F = defl > 0 ? J.j.k * 1000 * defl : 0;
				J.force = F;
				double rbx = pb.x - B.x, rby = pb.y - B.y, rax = pb.x - A.x, ray = pb.y - A.y;
				B.fx += nx * F; B.fy += ny * F; B.tq += rbx * ny * F - rby * nx * F;
				A.fx -= nx * F; A.fy -= ny * F; A.tq -= rax * ny * F - ray * nx * F;
				continue;
			}
			{   // (a block of its own: C# won't reuse the leaf's names in the loop's own scope)
				V2 pa = wpt(A, J.la), pb = wpt(B, J.lb);
				double dx = pb.x - pa.x, dy = pb.y - pa.y, L = hypot(dx, dy);
				if (L < 1e-9) L = 1e-9;
				dx /= L; dy /= L;
				double rax = pa.x - A.x, ray = pa.y - A.y, rbx = pb.x - B.x, rby = pb.y - B.y;
				double vax = A.vx - A.w * ray, vay = A.vy + A.w * rax, vbx = B.vx - B.w * rby, vby = B.vy + B.w * rbx;
				double vrel = (vbx - vax) * dx + (vby - vay) * dy;
				double x = J.j.rest / 1000 - L;   // how far it's squeezed (m)
				double F = J.j.k * 1000 * x - J.j.damp * vrel;
				// a long coil spring with nothing inside it bows out sideways once it's squeezed past what its proportions
				// allow, and from there it gets much softer: it still pushes, but squeezing it further mostly bends it
				J.buckled = false; J.bow = 0;
				double skMM = x > 0 && J.j.kind != "leaf" ? springBuckleAt(J.j, L * 1000) : 1e9;
				if (skMM < 1e8) {
					double sk = skMM / 1000;
					if (x > sk) {
						J.buckled = true;
						F = J.j.k * 1000 * (sk + 0.3 * (x - sk)) - J.j.damp * vrel;
						// how far it bows (a bent column's arc), but not more than a couple of coil widths: in a gun it soon
						// lies against whatever is around it
						J.bow = min(0.4 * L, 2 * J.j.coilDia / 1000, 2 * L / 3.14159265358979 * Math.Sqrt((x - sk) / max(L, 1e-6)));
					}
				}
				J.force = F;
				B.fx += dx * F; B.fy += dy * F; B.tq += rbx * dy * F - rby * dx * F;
				A.fx -= dx * F; A.fy -= dy * F; A.tq -= rax * dy * F - ray * dx * F;
			}
		}
		// chamber pressure on the breech face
		double dur = max(0.05, br.dur) / 1000;
		if (S.pressJudged.Count != chamberCount(S)) { S.pressJudged.Clear(); resize(S.pressJudged, chamberCount(S), -1e9); }   // (assign)
		for (int k = 0; k < chamberCount(S); k++) {  // each chamber that has fired pushes on its own breech face
			double t0 = S.chambers.Count == 0 ? S.fireT : S.chambers[k].shotT;
			if (t0 < -1e8 || S.t < t0) continue;
			// (0.10.31) the powder sets how long it pushes; once it has, was the case still held by the chamber?
			double pdur = dur * ammo.powderOf((k == S.cur ? br.cart : S.chambers[k].cart).powder).durK;
			if (S.t >= t0 + pdur && S.pressJudged[k] == t0) continue;
			useChamber(S, k);
			if (S.t >= t0 + pdur) {
				if (S.pressJudged[k] != t0) { S.pressJudged[k] = t0; ammo.pressureEnd(S, k, breechGap(S)); }
				continue;
			}
			if (S.BR == null || !S.hasFace) continue;
			double F = br.impulse * S.powerScale * S.shotPower / pdur, cx = Math.Cos(S.CH.a), cy = Math.Sin(S.CH.a);
			V2 p = wpt(S.BR, S.faceB);
			Body b = S.BR;
			double rx = p.x - b.x, ry = p.y - b.y;
			b.fx -= cx * F; b.fy -= cy * F; b.tq -= rx * cy * F - ry * cx * F;
		}
		useChamber(S, 0);
		gasForces(S);
		if (S.rollHand.on && S.rollHand.b != null && S.rollHand.b.invIr > 0) {
			Body b = S.rollHand.b;
			double om = 2 * 3.14159265358979323846 * 5;
			double t = b.Ir * om * om * (S.rollHand.t - b.roll) - 2 * b.Ir * om * b.wr;
			if (S.rollHand.arm > 0) t = clamp(t, -S.handStrength * S.rollHand.arm, S.handStrength * S.rollHand.arm);
			b.tr += t;
		}
		cartridgeForces(S);
		// integrate
		foreach (var b in S.bodies) {  // forces on welded pieces act on their assembly
			if (b.root == null || b.@fixed) continue;
			Body r = b.root;
			r.fx += b.fx; r.fy += b.fy; r.tq += b.tq + (b.x - r.x) * b.fy - (b.y - r.y) * b.fx; r.tr += b.tr;
		}
		foreach (var b in S.bodies) {
			if (b.@fixed || b.staged || b.root != null) continue;
			double dmp = Math.Exp(-b.damp * H);
			b.vx = (b.vx + b.fx * b.invM * H) * dmp;
			b.vy = (b.vy + b.fy * b.invM * H) * dmp;
			b.w = (b.w + b.tq * b.invI * H) * dmp;
			b.wr = (b.wr + b.tr * b.invIr * H) * dmp;
			b.px = b.x; b.py = b.y; b.pa = b.a; b.pr = b.roll;
			b.x += b.vx * H; b.y += b.vy * H; b.a += b.w * H; b.roll += b.wr * H;
		}
		foreach (var b in S.bodies) {  // pieces ride along (and remember where they were, for friction)
			if (b.pieces.Count == 0 || b.@fixed) continue;
			double c = Math.Cos(b.pa), s = Math.Sin(b.pa);
			foreach (Body p in b.pieces) { p.px = b.px + c * p.off.x - s * p.off.y; p.py = b.py + s * p.off.x + c * p.off.y; p.pa = b.pa + p.aOff; }
			placePieces(b);
		}
		L.acrossStep(S);
		L.swingStep(S);
		// an open bolt held back by its sear, or a breech held open on an empty magazine: it can't come forward past the
		// catch (it can be pulled further back)
		void holdBack(double at) {
			double gap = breechGap(S);
			if (gap >= at) return;
			V2 a = wpt(S.BR, S.faceB), c = wpt(S.CH, S.faceC);
			double ux = br.hasMuzzle ? br.muzzle.x - br.face.x : 1, uy = br.hasMuzzle ? br.muzzle.y - br.face.y : 0, ul = hypot(ux, uy);
			if (ul < 1e-9) { ux = 1; uy = 0; ul = 1; }
			double ca = Math.Cos(S.CH.a), sa = Math.Sin(S.CH.a), nx = -(ux * ca - uy * sa) / ul, ny = -(ux * sa + uy * ca) / ul;
			solve(S.BR, S.CH, a, c, nx, ny, (at - gap) / 1000);
		}
		if (S.searHeld && br.openBolt && S.BR != null && S.hasFace && S.CH != null) holdBack(searPoint(br));
		if (br.holdOpen && S.BR != null && S.hasFace && S.CH != null) {
			Body M = seatedMag(S);
			double gap = breechGap(S), at = holdPoint(br);
			bool empty = M != null && M.rounds == 0;   // (the follower is up)
			Body root = S.BR.root != null ? S.BR.root : S.BR;
			bool onAction(Sim.Hand h) => h.on && h.b != null && (ReferenceEquals(h.b, S.BR) || ReferenceEquals(h.b.root, root) || ReferenceEquals(h.b, root));
			// (0.10.0, the owner's: "racking the bolt on a hold open should let it go forward without needing K") the mouse's hand
			// or an animation's (working the action, a reload) pulling the breech back past the catch lifts it off
			bool handBack = onAction(S.hand) || onAction(S.animHand[0]) || onAction(S.animHand[1]);
			// ...or pulling it back while it sits on the catch (a catch at the very end of its travel can't be passed by 0.5 mm)
			bool pulling = false;
			{
				double ux = br.hasMuzzle ? br.muzzle.x - br.face.x : 1, uy = br.hasMuzzle ? br.muzzle.y - br.face.y : 0, ul = hypot(ux, uy);
				if (ul < 1e-9) { ux = 1; uy = 0; ul = 1; }
				double ca = Math.Cos(S.CH.a), sa = Math.Sin(S.CH.a), nx = -(ux * ca - uy * sa) / ul, ny = -(ux * sa + uy * ca) / ul;
				for (int hn = 0; hn < 3; hn++) {   // (&S.hand, &S.animHand[0], &S.animHand[1])
					Sim.Hand h = hn == 0 ? S.hand : S.animHand[hn - 1];
					if (!onAction(h)) continue;
					V2 g = wpt(h.b, h.l);
					if ((h.t.x - g.x) * nx + (h.t.y - g.y) * ny > 0.002) pulling = true;
				}
			}
			if (S.lockedByHand && !handBack) S.lockedByHand = false;   // (the hand that held it back has let go: racking it again lets it go)
			if (S.held) {
				bool byHand = !S.lockedByHand && S.lockAsk <= 0 && ((handBack && gap > at + 0.5) || (pulling && gap >= at - 0.3));   // (a hand pulling it back lifts it off the catch)
				bool let = S.slideRelease || S.releaseAsk > 0 || (br.holdReleaseMag && M != null && M.rounds > 0 && S.lockAsk <= 0) || byHand;
				if (let) { S.held = false; S.holdArmed = false; S.lockedByHand = false; S.lockAsk = 0; }
			} else if (S.lockAsk > 0 && gap >= at && S.releaseAsk <= 0) { S.held = true; S.lockAsk = 0; S.lockedByHand = handBack; }   // locked back by hand
			else if (S.holdArmed && empty && gap >= at) S.held = true;
			S.lockAsk = max(0.0, S.lockAsk - H); S.releaseAsk = max(0.0, S.releaseAsk - H);
			if (!S.holdArmed && gap < at - 2) S.holdArmed = true;   // (past the catch on its way home: it can catch next time)
			if (S.held) holdBack(at);
		}
		// geometric joints. An action lock holds before anything else is solved, so a shot can't shove what it holds (and
		// through it, whatever is linked to it) before the lock has caught it.
		foreach (var J in S.joints) {
			if (J.type != JT.Latch || J.merged || !J.j.holdShut) continue;
			Body A = J.A, B = J.B;
			{
				JointDef j = J.j;
				double u = axial(A, B, J.rel0) * 1000, c = j.catchAt;
				// released by the release part drawn back against the held part (a pump's bar in its lost motion): a shot
				// that throws both back together never releases it
				double r = J.R != null ? axial(J.R, A, J.relRA0) * 1000 : 0;
				bool release = J.R != null && r <= -Math.Abs(j.releaseAt);
				if (J.state == LatchState.Armed && u >= c && !release) J.state = LatchState.Hold;
				if (J.state == LatchState.Hold) {
					if (release) J.state = LatchState.Released;
					else if (u < c) solveAxial(A, B, (c - u) / 1000);
				}
				if (J.state == LatchState.Released && !release) J.state = LatchState.Armed;  // catches again when it comes home
			}
		}
		foreach (var J in S.joints) {
			if (J.type == JT.Magwell) { solveMagwell(S, J); continue; }
			if (J.merged) continue;
			Body A = J.A, B = J.B;
			if (J.type == JT.Latch) continue;  // (held shut: above; catches that hold a part open: with the rotation joints, below)
			if (J.type == JT.Spring) {  // a coil spring compressed to solid height becomes a hard stop
				if (J.j.kind != "coil") continue;
				double solid = (J.j.turns + 2) * J.j.wire / 1000;
				V2 pa = wpt(A, J.la), pb = wpt(B, J.lb);
				double dx = pa.x - pb.x, dy = pa.y - pb.y, L = hypot(dx, dy);
				if (L > 1e-9 && L < solid) solve(A, B, pa, pb, dx / L, dy / L, solid - L);
				continue;
			}
			if (J.type == JT.Pin || J.type == JT.Weld) {
				V2 pa = wpt(A, J.la), pb = wpt(B, J.lb);
				double dx = pb.x - pa.x, dy = pb.y - pa.y, L = hypot(dx, dy);
				if (L > 1e-9) solve(A, B, pa, pb, dx / L, dy / L, L);
				if (J.type == JT.Weld) solveAng(A, B, 0);
			} else if (J.type == JT.Track) {
				V2 pa = wpt(A, J.la), bq = default; double best = 1e18;
				for (int i = 0; i + 1 < J.path.Count; i++) {
					V2 q = closestOnSeg(pa, wpt(B, J.path[i]), wpt(B, J.path[i + 1]), out double d2);
					if (d2 < best) { best = d2; bq = q; }
				}
				double L = Math.Sqrt(best);
				if (L > 1e-9) solve(A, B, pa, bq, (bq.x - pa.x) / L, (bq.y - pa.y) / L, L);
				if (J.j.lockRot) solveAng(A, B, 0);
			}
		}
		// fingers on the controls: each presses toward a point moving at finger speed, with at most its rated force,
		// so a trigger that suddenly breaks free follows through at finger speed instead of flying
		for (int pi = 0; pi < S.pushers.Count; pi++) {
			Pusher p = S.pushers[pi];   // (a struct: changed here and put back)
			Body b = p.b;
			V2 w = wpt(b, p.l);
			if (!p.on) { p.wasOn = false; p.heldT = 0; p.moved = 0; p.stuckTold = false; S.pushers[pi] = p; continue; }
			if (!p.wasOn) { p.wasOn = true; p.anchor = w; p.ext = 0; p.heldT = 0; p.moved = 0; }
			double done = (w.x - p.anchor.x) * p.dx + (w.y - p.anchor.y) * p.dy;
			p.heldT += H; p.moved = max(p.moved, done);
			p.ext = min(p.ext + 0.25 * H, max(done, 0.0) + 0.0015);  // a blocked finger stops just past where it is
			S.pushers[pi] = p;   // (nothing below changes it)
			double d = p.ext - done;
			if (d <= 0) continue;  // a finger only pushes
			Body rb = b.root != null ? b.root : b;
			double rx = w.x - rb.x, ry = w.y - rb.y, cr = rx * p.dy - ry * p.dx;
			double wgt = rb.invM + rb.invI * cr * cr, alpha = 1.0 / 20000.0;  // fingertip stiffness 20 kN/m
			if (wgt <= 0) continue;
			double lam = min(d / (wgt + alpha / (H * H)), p.force * H * H);
			solve(b, S.world, w, new V2(w.x + p.dx * d, w.y + p.dy * d), p.dx, p.dy, lam * wgt);
		}
		// hands: a stiff grip that can push or pull with at most handStrength newtons (the mouse's, and an animation's two)
		for (int hn = 0; hn < 3; hn++) {   // (&S.hand, &S.animHand[0], &S.animHand[1])
			Sim.Hand hd = hn == 0 ? S.hand : S.animHand[hn - 1];
			if (!hd.on || hd.b == null || hd.b.@fixed || hd.b.gone) continue;
			Body b = hd.b;
			V2 p = wpt(b, hd.l);
			double dx = hd.t.x - p.x, dy = hd.t.y - p.y, L = hypot(dx, dy);
			if (L > 1e-9) {
				Body rb = b.root != null ? b.root : b;
				double nx = dx / L, ny = dy / L, rx = p.x - rb.x, ry = p.y - rb.y, cr = rx * ny - ry * nx;
				double w = rb.invM + rb.invI * cr * cr, alpha = 1.0 / 30000.0;  // grip stiffness 30 kN/m
				double lam = min(L / (w + alpha / (H * H)), S.handStrength * H * H);
				solve(b, S.world, p, hd.t, nx, ny, lam * w);
			}
		}
		foreach (var b in S.bodies) if (b.rollParent != null) reshapeRolled(b);
		foreach (var b in S.bodies) bbox(b);
		for (int it = 0; it < 3; it++) {  // several passes so stacked contacts (rails, lugs) stay stiff under big impulses
			if (it != 0) foreach (var bo in S.bodies) if (!bo.@fixed) bbox(bo);  // (once per pass; fixed parts never move)
			bool sample = S.costTick % 32 == 0;   // (the failsafe's cost sampling: a timer round each pair now and then)
			if (S.pairCost.Count != S.pairs.Count) {   // (assign both)
				S.pairCost.Clear(); resize(S.pairCost, S.pairs.Count, 0f);
				S.pairOff.Clear(); resize(S.pairOff, S.pairs.Count, false);
			}
			for (int pi = 0; pi < S.pairs.Count; pi++) {
				if (S.pairOff[pi]) continue;   // (stopped by the failsafe)
				Body a = S.pairs[pi].first, b = S.pairs[pi].second;
				if (a.bb[0] > b.bb[2] || b.bb[0] > a.bb[2] || a.bb[1] > b.bb[3] || b.bb[1] > a.bb[3]) continue;
				if (Math.Abs(a.z - b.z) >= a.zh + b.zh - 1e-5) continue;  // passing each other in depth
				if ((a.root != null ? a.root : a).swOut || (b.root != null ? b.root : b).swOut) continue;   // (0.10.17) swung out of the side view
				// friction between their materials: steel on steel is the design's own; rubber grips, polymer and brass slip
				double mu = it == 0 ? S.design.friction * Math.Sqrt((a.d != null ? materialOf(a.d.material).friction * wearFriction(a.d) : 1.0) * (b.d != null ? materialOf(b.d.material).friction * wearFriction(b.d) : 1.0)) : 0;
				if (S.fouling > 0) mu *= 1 + 0.012 * min(S.fouling, 80.0);   // (0.10.31) black powder fouling: the action drags
				if (sample) {
					long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
					contacts(a, b, mu); contacts(b, a, mu);
					S.pairCost[pi] += (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) / (double)System.Diagnostics.Stopwatch.Frequency);
				} else { contacts(a, b, mu); contacts(b, a, mu); }
			}
		}
		// loose parts rest on the baseplate
		foreach (var b in S.bodies) {
			b.grounded = false;
			if (b.@fixed || !(b.loose || (b.isMag && !(MW != null && ReferenceEquals(MW.A, b))))) continue;
			foreach (var l in b.lp) {
				V2 w = wpt(b, l);
				if (w.y > S.groundY) { solve(b, S.world, w, new V2(w.x, S.groundY), 0, -1, w.y - S.groundY); b.grounded = true; }
			}
		}
		// rotation-coupled joints
		foreach (var J in S.joints) {
			if (J.type == JT.Magwell) continue;
			Body A = J.A, B = J.B;
			JointDef j = J.j;
			if (J.type == JT.Cam) {
				if (A.invIr <= 0) continue;
				double u = axial(A, B, J.rel0) * 1000;
				interpTable(j.table, u, out double f, out double s);
				double sl = s * D2R * 1000;  // rad per metre
				double C = A.roll - f * D2R, w = A.invIr + sl * sl * (A.invM + B.invM);
				if (w <= 0) continue;
				double l = -C / w;
				A.roll += A.invIr * l;
				double ax = Math.Cos(B.a), ay = Math.Sin(B.a), du = -sl * l;
				A.x += ax * du * A.invM; A.y += ay * du * A.invM;
				B.x -= ax * du * B.invM; B.y -= ay * du * B.invM;
			} else if (J.type == JT.Lug) {
				double u = axial(A, B, J.rel0), un = j.unlock * D2R;
				// (a bolt can't go forward of home in a fixed receiver; a barrel locked to a moving slide parts from it
				// freely once unlocked: the slide runs on back without it)
				if (u > 0 && (B.@fixed || ReferenceEquals(B, S.world))) solveAxial(A, B, -u);
				J.engaged = Math.Abs(A.roll) < un && u > -0.0006 && u < 0.0015;   // (turned shut and at home in it, not just turned)
				if (J.engaged) solveAxial(A, B, -axial(A, B, J.rel0));
				if (j.blockOpen && u < -0.002 && A.invIr > 0 && A.roll < un) A.roll = un;
			} else if (J.type == JT.AutoLug) {
				if (J.broken) { J.engaged = false; continue; }
				double u = axial(A, B, J.rel0), dir = A.rmax >= A.rmin ? 1 : -1, turned = (A.roll - A.rmin) * dir;
				J.engaged = turned < J.un && u > -0.0015;
				if (J.engaged) solveAxial(A, B, -u);                          // turned shut at home: held there
				else if (J.raceway && u < -0.0015) A.roll = A.rmax;          // a straight pull's head: fully turned until it's home
				else if (turned < J.un) A.roll = A.rmin + dir * J.un;        // away from home it can't turn shut (the lugs ride in their raceways)
			} else if (J.type == JT.Latch && !j.holdShut) {
				double u = axial(A, B, J.rel0) * 1000, c = j.catchAt;
				if (J.state == LatchState.Armed && u <= c) J.state = LatchState.Hold;
				if (J.state == LatchState.Hold) {
					double r = J.R != null ? axial(J.R, B, J.relR0) * 1000 : 0;
					if (J.R != null && r >= j.releaseAt) J.state = LatchState.Released;
					else if (u > c) solveAxial(A, B, (c - u) / 1000);
				}
				if (J.state == LatchState.Released && u > c + 5) J.state = LatchState.Armed;
			}
		}
		foreach (var b in S.bodies)
			if (b.invIr > 0) b.roll = clamp(b.roll, b.rmin, b.rmax);
		if (S.costTick % 32 == 0) {
			long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
			cartridgeStep(S);
			S.roundCost += (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) / (double)System.Diagnostics.Stopwatch.Frequency);
		} else cartridgeStep(S);
		S.costTick++;
		foreach (var b in S.bodies) if (b.pieces.Count != 0 && !b.@fixed) placePieces(b);
		foreach (var b in S.bodies) {
			if (b.@fixed) continue;
			if (b.root != null) {  // a piece moves with its assembly
				Body r = b.root;
				b.vx = r.vx - r.w * (b.y - r.y); b.vy = r.vy + r.w * (b.x - r.x); b.w = r.w;
				continue;
			}
			b.vx = (b.x - b.px) / H; b.vy = (b.y - b.py) / H; b.w = (b.a - b.pa) / H; b.wr = (b.roll - b.pr) / H;
			// nothing in a gun moves this fast; a bad step must not snowball into an explosion
			b.w = clamp(b.w, -2000.0, 2000.0); b.wr = clamp(b.wr, -2000.0, 2000.0);
			double sp = hypot(b.vx, b.vy), vmax = 60;
			if (b.isRound && b.rs != RS.Loose) {  // a cartridge knocked about inside the action: a few metres a second, not a ricochet
				b.w = clamp(b.w, -800.0, 800.0); vmax = 12;
			}
			if (sp > vmax) { b.vx *= vmax / sp; b.vy *= vmax / sp; }
			if (b.grounded) {  // resting on the baseplate: no bounce, and friction against sliding and rolling
				if (b.vy < -0.02) b.vy = -0.02;
				b.vx *= 0.995; b.w *= 0.98;
			}
			if (S.hand.on && ReferenceEquals(S.hand.b, b)) { b.vx *= 0.9985; b.vy *= 0.9985; b.w *= 0.995; }
		}
		// the frame's side of every spring, contact and joint: the recoil you would feel
		S.frameForce = new V2(0, 0);
		foreach (var b in S.bodies) {
			if (!b.@fixed || b.gone) continue;
			S.frameForce.x += b.fx + b.rfx / H; S.frameForce.y += b.fy + b.rfy / H;
		}
		if (S.t >= S.fireT && S.t < S.fireT + 0.25) {
			double back = -S.frameForce.x * Math.Cos(S.CH != null ? S.CH.a : 0) - S.frameForce.y * Math.Sin(S.CH != null ? S.CH.a : 0);
			S.recoilWin[S.recoilIdx++ % 8] = back;  // rigid impacts spike for one substep; a hand feels the average
			double avg = 0;
			foreach (double v in S.recoilWin) avg += v / 8;
			S.recoilPeak = max(S.recoilPeak, avg);
			S.recoilImpulse += back * H;
		}
		S.t += H;
		// feeding and firing
		for (int k = 1; k < chamberCount(S); k++) {  // the further chambers: their extractors take hold when the breech closes
			useChamber(S, k);
			if (S.BR == null || !S.hasFace) continue;
			double gap = breechGap(S);
			if (gap < 1 && (S.chambered || S.spent)) S.gripped = true;
			if (gap < 1 && S.inTransit) { S.inTransit = false; S.chambered = true; }
		}
		useChamber(S, 0);
		if (S.BR != null && S.hasFace) {
			double gap = breechGap(S), feed = S.cheatFeed ? max(2.0, min(br.feed, br.cart.oal * 0.6)) : br.feed;
			if (gap < 1 && (S.chambered || S.spent)) S.gripped = true;  // the extractor takes hold when the breech closes on it
			if (gap > feed && !S.physicalFeed) {  // simplified feeding: rounds jump from magazine to chamber
				if (S.spent) { S.spent = false; S.gripped = false; S.events.Add(new Event(Ev.Eject, S.t)); }   // the case is out: the extractor holds nothing now
				if (S.chambered && S.gripped) {  // opening a loaded action pulls the live round out and throws it clear
					S.chambered = false; S.gripped = false;
					V2 f = wpt(S.BR, S.faceB);
					BoreLine L = boreLine(S);
					double ux = L.ok ? L.dir.x : 1, uy = L.ok ? L.dir.y : 0;
					spawnRound(S, new V2((f.x + ux * 0.002) * 1000, (f.y + uy * 0.002 - 0.004) * 1000), S.BR.vx * 0.3 + 0.25, -1.3);
					S.events.Add(new Event(Ev.EjectLive, S.t));
				}
				if (!S.chambered && !S.inTransit) {
					if (S.feedMode == "magazine") { Body m = seatedMag(S); if (m != null && m.rounds > 0) { m.rounds--; S.inTransit = true; } }
					else if (S.feedMode == "internal" && S.rounds > 0) { S.rounds--; S.inTransit = true; }
				}
			} else if (gap > feed && S.feedMode == "magazine" && !S.chambered && !S.inTransit) {
				// a tube (rounds nose to tail) feeds the simple way for now, even with physical rounds: the round reaches the
				// chamber once the action has opened this far. (Feeding it physically needs a carrier you draw: to come.)
				Body m = seatedMag(S);
				if (m != null && m.rounds > 0 && m.d != null && m.d.roundStyle == "line" && m.d.roundPath.Count >= 2 && m.d.tubeFeed != "physical") { m.rounds--; S.inTransit = true; }
			}
			if (gap < 1 && S.inTransit) { S.inTransit = false; S.chambered = true; }
			if (S.strikerIgnition) {  // fires when the striker's tip hits the primer hard enough
				// (with several chambers: whichever primer it comes down on)
				Body st = S.STR;
				V2 tip = wpt(st, S.strTip);
				double rx = tip.x - st.x, ry = tip.y - st.y;
				double d = 1e9; int hit = 0;
				for (int k = 0; k < chamberCount(S); k++) {
					useChamber(S, k);
					if (S.BR == null || !S.hasFace) continue;
					V2 primer = wpt(S.BR, S.faceB);
					if (muzzle.needsCap(S, k)) {   // a percussion cap: the hammer has to come down on its nipple
						string cid = k == 0 ? S.design.breech.chamber : S.design.breech.more[k - 1].chamber;
						V2 n = designToWorld(S, cid, muzzle.nippleAt(S.design, k));
						primer = new V2(n.x / 1000, n.y / 1000);
					}
					double dk = hypot(tip.x - primer.x, tip.y - primer.y);
					if (br.cart.kind == "rimfire") {  // the priming is in the rim: only a blow on its edge (above or below the bore) fires it
						double rr = max(0.5, br.cart.rimDia / 2 - 0.6) / 1000, ux = -Math.Sin(S.CH.a), uy = Math.Cos(S.CH.a);
						dk = min(hypot(tip.x - primer.x - ux * rr, tip.y - primer.y - uy * rr), hypot(tip.x - primer.x + ux * rr, tip.y - primer.y + uy * rr));
					}
					if (dk < d) { d = dk; hit = k; }
				}
				useChamber(S, hit);
				// against the bolt it rides in; a firing pin fixed in the bolt face (an open bolt's) strikes as the bolt does
				Body stR = st.root != null ? st.root : st;
				Body brR = S.BR.root != null ? S.BR.root : S.BR;
				Body @ref = ReferenceEquals(stR, brR) ? S.CH : S.BR;
				double sx = tip.x - stR.x, sy = tip.y - stR.y;   // (a welded-on piece moves as its assembly does)
				double vx = stR.vx - stR.w * sy - @ref.vx, vy = stR.vy + stR.w * sx - @ref.vy;
				// ((void)rx; (void)ry;)
				if (d > 0.004) S.primed = true;
				if (S.primed && d < 0.0012 && hypot(vx, vy) > br.igniteSpeed && S.t > S.fireT + dur * 2) {
					S.primed = false;
					if (inBattery(S)) strike(S);
				}
				useChamber(S, 0);
			} else if (br.openBolt) {
				// An open bolt: the trigger lets the bolt off the sear; it fires the round it closes on.
				bool burst = br.fireMode == "burst", full = br.fullAuto();
				double at = searPoint(br);
				if (!S.trigger || !S.fcgOk || br.fireMode == "safe") S.pressed = false;   // (a pull is kept until it's acted on, or let go; on safe or with no fire control it does nothing)
				bool fresh = S.pressed;
				bool pulled = true;
				foreach (var p in S.pushers) {  // a trigger part bound to FIRE has to be pulled 2 mm first
					if (p.key != "fire") continue;
					V2 w = wpt(p.b, p.l), w0 = new V2(p.b.x0 + p.l.x, p.b.y0 + p.l.y);
					pulled = (w.x - w0.x) * p.dx + (w.y - w0.y) * p.dy >= 0.002;
					break;
				}
				if (S.searHeld && pulled && S.fcgOk && br.fireMode != "safe" && (fresh || (S.trigger && full)) && S.t > S.fireT + dur * 2) {
					S.searHeld = false; S.boltFree = true; S.searUp = false; S.homeT = -1; S.pressed = false;
					if (burst) S.burstLeft = max(1, br.burst);
				}
				// home: right up against the breech face (or come to rest on the round it pushed in), not just within the
				// millimetre of play a closed action is allowed, or it fires while still running in, short of the face
				bool home = false;
				if (S.boltFree && inBattery(S)) {
					Body Rb = S.BR.root != null ? S.BR.root : S.BR;
					Body Rc = S.CH.root != null ? S.CH.root : S.CH;
					double rel = hypot(Rb.vx - Rc.vx, Rb.vy - Rc.vy);
					home = gap <= 0.15 || rel < 0.05;
				}
				if (home) {
					if (S.chambered && S.t > S.fireT + dur * 2) {
						strike(S);   // (the bolt's own fixed pin; a broken gun or a marked pin may not fire it)
						if (burst) S.burstLeft--;
						bool more = S.trigger && (full || (burst && S.burstLeft > 0));
						if (!more) { S.boltFree = false; S.searUp = true; }
						S.homeT = -1;
					} else if (!S.chambered) {   // home on nothing (or nothing fed in time): it stays closed
						if (S.homeT < 0) S.homeT = S.t;
						else if (S.t - S.homeT > 0.003) { S.boltFree = false; S.searUp = true; S.homeT = -1; S.events.Add(new Event(Ev.Click, S.t)); }
					}
				}
				if (S.boltFree && !S.trigger && (full || burst)) S.searUp = true;   // let go: the sear comes up for the next return
				if (S.searUp && !S.searHeld && gap >= at) { S.searHeld = true; S.boltFree = false; }
			} else {
				// The built-in hammer or striker: no parts, but the action must open far enough to cock it again.
				if (!S.handCocked && (br.cockAt <= 0 || gap >= br.cockAt)) S.cocked = true;   // (a muzzle loader's is cocked by the thumb)
				void ignite() {  // the hammer reaches the primer
					S.igniteAt = -1;
					int n = chamberCount(S);
					if (n == 1) {
						if (!inBattery(S)) return;
						strike(S);
						return;
					}
					// several chambers: the next loaded one in turn, or every loaded one at once (a volley)
					bool closed = false, fired = false;
					for (int i = 0; i < n && !(fired && br.fireOrder != "together"); i++) {
						int k = br.fireOrder == "together" ? i : (S.nextChamber + i) % n;
						useChamber(S, k);
						if (S.BR == null || !S.hasFace || !inBattery(S)) continue;
						closed = true;
						bool capped = muzzle.needsCap(S, k) && muzzle.capIndex(S, k) < S.capped.Count && S.capped[muzzle.capIndex(S, k)];
						if (S.chambered || capped) {   // (a cap on an empty bore still goes off)
							if (strike(S)) { fired = true; S.nextChamber = (k + 1) % n; }
							else if (capped) fired = br.fireOrder != "together";   // (the pull went to that one)
						}
					}
					useChamber(S, 0);
					if (closed && !fired) S.events.Add(new Event(Ev.Click, S.t));
				}
				if (S.igniteAt >= 0 && S.t >= S.igniteAt) ignite();
				bool burst = br.fireMode == "burst", full = br.fullAuto();
				if (!S.fcgOk || br.fireMode == "safe") { S.pressed = false; S.burstLeft = 0; full = burst = false; }   // (no fire control group, or on safe: the trigger does nothing)
				// a held trigger keeps firing in full-auto, and until the burst is spent; a fresh pull is needed otherwise
				bool want = S.pressed || (S.trigger && (chamberCount(S) == 1 ? S.chambered : anyChambered(S)) && (full || (burst && S.burstLeft > 0)));
				if (want && S.igniteAt < 0 && S.t > S.fireT + dur * 2) {
					bool ok = inBattery(S);
					for (int k = 1; k < chamberCount(S) && !ok; k++) { useChamber(S, k); ok = S.BR != null && S.hasFace && inBattery(S); }  // any one closed
					useChamber(S, 0);
					foreach (var p in S.pushers) {  // with a trigger part bound to FIRE, the shot waits until it has been pulled 2 mm
						if (p.key != "fire") continue;
						V2 w = wpt(p.b, p.l), w0 = new V2(p.b.x0 + p.l.x, p.b.y0 + p.l.y);
						if ((w.x - w0.x) * p.dx + (w.y - w0.y) * p.dy < 0.002) ok = false;
						break;
					}
					if (ok) {
						bool fresh = S.pressed;
						S.pressed = false;
						if (fresh && burst) S.burstLeft = max(1, br.burst);
						if (S.cocked || br.doubleAction) {
							if (fresh && hasCylinder(S) && empty(br.cylinder.indexBy)) cylinderIndex(S);   // double action: the pull turns the cylinder first
							S.cocked = !S.handCocked && br.cockAt <= 0;  // it falls; older designs are cocked again at once
							S.deadPull = false;
							if (burst) S.burstLeft--;
							S.igniteAt = S.t + br.lockTime / 1000;
							if (br.lockTime <= 0) ignite();
						} else if (fresh) {
							S.deadPull = true;  // single action with the hammer down: the trigger moves and nothing happens
							S.burstLeft = 0;
						}
					}
				}
			}
		}
		// (0.10.31) the breech's speed against the chamber along the bore after a shot: slammed into its stop far faster than
		// its material takes, it cracks
		if (S.BR != null && S.CH != null && S.t >= S.fireT && S.t < S.fireT + 0.3 && empty(S.wrecked)) {
			Body Rb = S.BR.root != null ? S.BR.root : S.BR;
			Body Rc = S.CH.root != null ? S.CH.root : S.CH;
			if (!ReferenceEquals(Rb, Rc) && !(Rb.@fixed && Rc.@fixed)) {
				double ux = 1, uy = 0;
				if (br.hasMuzzle && br.hasFace) { ux = br.muzzle.x - br.face.x; uy = br.muzzle.y - br.face.y; double l = hypot(ux, uy); if (l > 1e-9) { ux /= l; uy /= l; } }
				double c = Math.Cos(S.CH.a), sn = Math.Sin(S.CH.a), wx = ux * c - uy * sn, wy = ux * sn + uy * c;
				ammo.breechSpeed(S, -((Rb.vx - Rc.vx) * wx + (Rb.vy - Rc.vy) * wy));
			}
		}
		L.swingHold(S);   // (0.10.17) a part swung out of the side view stays put there
	}

	// ---------- recorded animations: the hands move through the keys; a gripping hand holds its part and pulls it
	public static bool playAnim(Sim S, string slotIn, bool exact = false) {
		string slot = slotIn;
		if (!exact && find(slot, '~') == -1) {   // one of its versions that has keys, at random (for variety)
			var have = new List<string>();
			foreach (var v in animVersions(S.design, slot)) { if (S.design.anims.TryGetValue(v, out var f) && f.keys.Count != 0) have.Add(v); }
			if (have.Count > 1) {
				L.animRs ^= L.animRs << 13; L.animRs ^= L.animRs >> 7; L.animRs ^= L.animRs << 17;
				slot = have[(int)(L.animRs % (ulong)have.Count)];
			} else if (have.Count == 1) slot = have[0];
		}
		if (!S.design.anims.TryGetValue(slot, out var it) || it.keys.Count == 0) return false;
		S.animSlot = slot; S.animT = 0; S.animKeysDone = 0; S.animWait = 0;
		S.clipLeft = -1; S.stripTotal = S.stripDone = 0; S.clipSeated = false; S.stripClock = -1;
		for (int k = 0; k < S.animHand.Length; k++) S.animHand[k].on = false;
		return true;
	}
	public static bool animPlaying(Sim S) { return S.animT >= 0; }
	public static int clipInHand(Sim S) { return S.animT >= 0 && !S.clipSeated ? S.clipLeft : -1; }
	public static int clipSeatedLeft(Sim S) { return S.clipSeated ? max(0, S.clipLeft) : -1; }
	public static double clipSlide(Sim S) {   // (0.10.0) the next round's way off the clip into the magazine while stripping (0..1), else -1
		double now = L.stripNow(S);
		if (now < 0 || S.clipLeft <= 0 || S.stripTotal <= 0 || S.stripDone >= S.stripTotal) return -1;
		double span = max(1e-6, S.stripTo - S.stripFrom);
		double u = (now - S.stripFrom) / span * S.stripTotal - S.stripDone;
		return u < 0 ? -1 : clamp(u, 0.0, 1.0);
	}
	// the magazine a clip strips into: the seated one, else any built-in one
	public static Body clipTarget(Sim S) {
		Body m = seatedMag(S);
		if (m != null) return m;
		foreach (var b in S.bodies) if (!b.gone && b.builtInMag && b.d != null) return b;
		return null;
	}
	// rounds off the clip into the magazine, as far as the stripping has got by time t (all of them when t is past its end)
	// (static in solver.cpp; shared with the first half, which calls it from stripClockTick)
	internal static void stripTo(Sim S, double t) {
		if (S.stripDone >= S.stripTotal || S.clipLeft <= 0) return;
		double span = max(1e-6, S.stripTo - S.stripFrom);
		int want = (int)Math.Floor(S.stripTotal * clamp((t - S.stripFrom) / span, 0.0, 1.0) + 1e-9);
		Body m = clipTarget(S);
		while (S.stripDone < want && S.clipLeft > 0) {
			S.stripDone++;
			if (m == null || m.d == null || m.rounds >= m.d.magCap) continue;   // full: the rest stay on the clip (as fillMagazines counts it)
			m.rounds++; m.idle = 0; S.clipLeft--;
			S.events.Add(new Event(Ev.MagLoaded, S.t));
		}
	}
	public static ref Cheats cheats() { return ref L.cheatsC; }
	public static string cheatsOn(Sim S) {
		string s = "";
		if (S.cheatFeed) s = "auto feed";
		if (S.cheatForce) s += empty(s) ? "brute force" : ", brute force";
		return s;
	}
	public static AnimHands animHandsNow(Sim S) {
		bool found = S.design.anims.TryGetValue(S.animSlot, out var it);
		if (S.animT < 0 || !found) { var o0 = new AnimHands(); o0.firing = S.design.pose.firing.Clone(); o0.support = S.design.pose.support.Clone(); return o0; }
		AnimHands o = animAt(S.design, it, S.animT);
		for (int k = 0; k < 2; k++) {   // a gripping hand is where it holds the part (it moves with it)
			Sim.Hand hd = S.animHand[k];
			if (!hd.on || hd.b == null) continue;
			V2 g = wpt(hd.b, hd.l);
			// (HandHold is shared in C#: our own copy before it's changed, as the C++ AnimHands holds its hands by value)
			if (k == 0) { o.firing = o.firing.Clone(); o.firing.at = new V2(g.x * 1000, g.y * 1000); }
			else { o.support = o.support.Clone(); o.support.at = new V2(g.x * 1000, g.y * 1000); }
		}
		return o;
	}
	public static string partName(Body b) { return b.d != null ? (empty(b.d.name) ? b.d.id : b.d.name) : "a part"; }

	public static int run(Sim S, double dt, int maxSteps = 0, double budgetMs = 0) {
		int n = (int)lround(dt / H);
		if (maxSteps > 0) n = min(n, maxSteps);
		long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
		int done = 0;
		for (int i = 0; i < n; i++) {
			L.animTick(S); stripClockTick(S); substep(S); done++;
			if (S.cheatForce && i % 20 == 0) bruteForceTick(S);
			if (budgetMs > 0 && (i & 7) == 7 && (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency > budgetMs) break;
		}
		muzzle.tick(S, done * H);   // loading by hand, step by step
		if (S.barrelC > heat.AMBIENT) {   // the barrel cools toward the room
			if (S.barrelC > heat.RUINED) S.barrelRuined = true;   // (the steel loses its temper: it stays ruined)
			S.barrelC -= (S.barrelC - heat.AMBIENT) * min(1.0, S.barrelCool * done * H);
		}
		if (budgetMs > 0) {
			L.calmRunaways(S);
			L.overloadCheck(S, n > 0 ? (double)done / n : 1.0, dt);
		}
		return done;
	}
}

file static class L {
	// ---------- moving across the gun (0.9.35): a part set to slide sideways, or a loose magazine, moved by the hand
	// and its spring back; it stops against whatever it would slide into (anything it overlaps in the side view)
	internal static bool layersMeet(Body a, Body b) {
		if (a.d == null || b.d == null) return false;
		string la = a.d.layer; string lb = b.d.layer;
		if (la == "none" || lb == "none") return false;
		foreach (char c in la) if (c >= 'A' && c <= 'C' && find(lb, c) != -1) return true;
		return false;
	}
	internal static bool overlapSide(Body q, Body p) {   // do they overlap, seen from the side (solid material in both)?
		if (q.bb[0] > p.bb[2] || p.bb[0] > q.bb[2] || q.bb[1] > p.bb[3] || p.bb[1] > q.bb[3]) return false;
		V2 bq = default; double d = 0;
		foreach (var s in q.samples) if (solidPoint(p, lpt(p, wpt(q, s)), ref bq, ref d) && d > 1e-8) return true;
		foreach (var s in p.samples) if (solidPoint(q, lpt(q, wpt(p, s)), ref bq, ref d) && d > 1e-8) return true;
		// a small part wholly inside a big one has no samples inside it: its middle counts
		if (solidPoint(p, lpt(p, new V2(q.x, q.y)), ref bq, ref d)) return true;
		return solidPoint(q, lpt(q, new V2(p.x, p.y)), ref bq, ref d);
	}
	// ---------- swinging out across the gun (0.10.17): a part with a hinge in the side view turns out of it (a crane, a
	// side-folding stock, a cover). Its turn is moved by the hand (Shift-drag on the bench, as for sliding across), its
	// spring back and gravity; it stops against any part its turned shape would run into. Swung out it is held where it
	// was in the side view and doesn't collide there (the physics works in the side view: a simplified treatment)
	internal struct SwingFrame { public V2 a; public double nx, ny, za; }
	internal static SwingFrame swingFrame(BodyDef d) {
		double ux = Math.Cos(d.swing.dir * D2R), uy = Math.Sin(d.swing.dir * D2R);
		return new SwingFrame { a = new V2(d.swing.at.x / 1000, d.swing.at.y / 1000), nx = -uy, ny = ux, za = d.swing.z / 1000 };
	}
	// a point of the piece (as it sits in the side view, depth z) turned th about the hinge: where it goes
	internal static void swungPoint(SwingFrame f, V2 p, double z, double th, out V2 @out, out double zo) {
		double r = (p.x - f.a.x) * f.nx + (p.y - f.a.y) * f.ny, dz = z - f.za;
		double c = Math.Cos(th), sn = Math.Sin(th);
		double r2 = r * c - dz * sn;
		@out = new V2(p.x + f.nx * (r2 - r), p.y + f.ny * (r2 - r));
		zo = f.za + r * sn + dz * c;
	}
	static readonly double[] DZ3 = { -0.9, 0.0, 0.9 };
	internal static bool swingHits(Sim S, Body R, SwingFrame f, double th) {   // would the piece turned th be inside another part?
		var mine = new List<Body> { R };
		foreach (Body p in R.pieces) mine.Add(p);
		foreach (Body q in mine) {
			if (q.d != null && q.d.layer == "none") continue;
			foreach (V2 s in q.samples) {
				V2 w0 = wpt(q, s);
				foreach (double dz in DZ3) {
					swungPoint(f, w0, q.z + dz * q.zh, th, out V2 w, out double z);
					foreach (var P in S.bodies) {
						if (P.gone || P.isRound || P.loose || ReferenceEquals(P.root != null ? P.root : P, R)) continue;
						if (!layersMeet(q, P)) continue;
						if (Math.Abs(z - P.z) >= P.zh) continue;
						if (w.x < P.bb[0] || w.x > P.bb[2] || w.y < P.bb[1] || w.y > P.bb[3]) continue;
						V2 bq = default; double d = 0;
						if (solidPoint(P, lpt(P, w), ref bq, ref d) && d > 2e-5) return true;
					}
				}
			}
		}
		return false;
	}
	internal static void swingStep(Sim S) {
		foreach (var R in S.bodies) {
			if (R.swDef == null || R.@fixed || R.root != null || R.gone) continue;
			BodyDef.Swing sg = R.swDef.swing;
			SwingFrame f = swingFrame(R.swDef);
			double th = R.sw, c = Math.Cos(th), sn = Math.Sin(th);
			// the piece's middle (mass-weighted) about the hinge
			double rr = (R.x - f.a.x) * f.nx + (R.y - f.a.y) * f.ny, dz = R.z - f.za;
			double T = -sg.k * (180 / 3.14159265358979) * th / 1000;   // N mm per degree -> N m
			// gravity (and the shooter's motion) on its middle: the part of it across the hinge's normal in the side view
			double an = S.frameAccel.x * f.nx + S.frameAccel.y * f.ny;
			T += R.m * an * (-rr * sn - dz * c);
			double I = R.swI, cdamp = 0;
			for (int hn = 0; hn < 3; hn++) {   // (&S.hand, &S.animHand[0], &S.animHand[1])
				Sim.Hand hp = hn == 0 ? S.hand : S.animHand[hn - 1];
				if (!hp.on || !hp.zSet || hp.b == null) continue;
				Body hb = hp.b.root != null ? hp.b.root : hp.b;
				if (!ReferenceEquals(hb, R)) continue;
				V2 g = wpt(hp.b, hp.l);
				double gr = (g.x - f.a.x) * f.nx + (g.y - f.a.y) * f.ny, gdz = hp.b.z - f.za;
				double zg = f.za + gr * sn + gdz * c, arm = gr * c - gdz * sn;   // the grip's depth now, and how it moves per radian
				double kh = 30000;
				double F = clamp(kh * (hp.tz - zg), -S.handStrength, S.handStrength);
				T += F * arm;
				cdamp += 2 * Math.Sqrt(kh * max(R.m, 1e-4)) * arm * arm;
			}
			cdamp += 0.02 * I / H;   // a little friction in the hinge
			R.swv = (R.swv + T / I * H) / (1 + cdamp / I * H);
			double lo = sg.min * D2R, hi = sg.max * D2R, nth = th + R.swv * H;
			if (nth < lo) { nth = lo; R.swv = 0; }
			if (nth > hi) { nth = hi; R.swv = 0; }
			if (Math.Abs(nth - th) < 1e-9) continue;
			bbox(R);   // (for (Body* q : {&R}) bbox(*q))
			if (swingHits(S, R, f, nth) && !swingHits(S, R, f, th)) { R.swv = 0; continue; }   // it would run into a part: it stops
			bool wasOut = R.swOut;
			R.sw = nth;
			R.swOut = Math.Abs(R.sw) > 1 * D2R;
			if (R.swOut && !wasOut) { R.swX = R.x; R.swY = R.y; R.swA = R.a; }
		}
	}
	internal static void swingHold(Sim S) {   // swung out: held where it was in the side view
		foreach (var R in S.bodies) {
			if (!R.swOut || R.root != null) continue;
			R.x = R.px = R.swX; R.y = R.py = R.swY; R.a = R.pa = R.swA; R.vx = R.vy = R.w = 0;
			placePieces(R);
		}
	}
	internal static void acrossStep(Sim S) {
		foreach (var R in S.bodies) {
			if (R.@fixed || R.root != null || R.gone || R.isRound || R.staged) continue;
			bool looseMag = R.isMag && R.loose;
			if (!R.zFree && !looseMag) { if (R.isMag && sideOf(R) == 0) R.vz = 0; continue; }
			BodyDef def = R.d;
			if (R.zFree && !(def != null && (def.acrossMin != 0 || def.acrossMax != 0)))
				foreach (Body p in R.pieces) if (p.d != null && (p.d.acrossMin != 0 || p.d.acrossMax != 0)) { def = p.d; break; }
			double lo = R.zBuilt - 0.3, hi = R.zBuilt + 0.3, k = 0;
			if (R.zFree && def != null) { lo = R.zBuilt + def.acrossMin / 1000; hi = R.zBuilt + def.acrossMax / 1000; k = def.acrossK * 1000; }
			double m = max(R.m, 1e-4), F = k * (R.zBuilt - R.z), c = 2 * Math.Sqrt(k * m);
			for (int hn = 0; hn < 3; hn++) {   // (&S.hand, &S.animHand[0], &S.animHand[1])
				Sim.Hand hp = hn == 0 ? S.hand : S.animHand[hn - 1];
				if (!hp.on || !hp.zSet || hp.b == null) continue;
				Body hb = hp.b.root != null ? hp.b.root : hp.b;
				if (!ReferenceEquals(hb, R)) continue;
				double kh = 30000;   // the grip, as in the side view
				F += clamp(kh * (hp.tz - (hp.b.z)), -S.handStrength, S.handStrength);
				c += 2 * Math.Sqrt(kh * m);
			}
			R.vz = (R.vz + F / m * H) / (1 + c / m * H);
			if (looseMag && R.grounded) R.vz *= max(0.0, 1 - 30 * H);   // lying on the bench: it doesn't skate across it
			double dz = R.vz * H;
			if (R.z + dz < lo) { dz = lo - R.z; R.vz = 0; }
			if (R.z + dz > hi) { dz = hi - R.z; R.vz = 0; }
			if (Math.Abs(dz) < 1e-9) continue;
			// a wall it would slide into stops it there (touching)
			var mine = new List<Body> { R };
			foreach (Body p in R.pieces) mine.Add(p);
			foreach (Body q in mine) bbox(q);
			foreach (var P in S.bodies) {
				if (P.gone || P.isRound || ReferenceEquals(P.root != null ? P.root : P, R) || P.loose) continue;
				if (P.isMag && !P.@fixed && !ReferenceEquals(P, R) && !R.zFree) continue;   // (loose magazines don't stack on each other)
				bool pb = false;
				foreach (Body q in mine) {
					// (a magazine is on no layer, held by its well: going across it still stops against any solid part)
					if (R.isMag ? !(P.d != null && P.d.layer != "none" && !P.isMag) : !layersMeet(q, P)) continue;
					double gap = Math.Abs(P.z - q.z) - (P.zh + q.zh);
					double ngap = Math.Abs(P.z - (q.z + dz)) - (P.zh + q.zh);
					if (gap < -1e-6 || ngap >= -1e-6) continue;   // already side by side in depth (in contact in the side view), or still clear
					if (!pb) { bbox(P); pb = true; }
					if (!overlapSide(q, P)) continue;
					double room = max(0.0, gap);   // slide only until they touch
					dz = Math.CopySign(min(Math.Abs(dz), room), dz);
					R.vz = 0;
				}
			}
			foreach (Body q in mine) q.z += dz;
		}
	}

	// ---------- recorded animations
	[ThreadStatic] static ulong animRs_;   // (thread_local in C++; seeded from the clock on each thread's first use)
	internal static ulong animRs {
		get { if (animRs_ == 0) animRs_ = 0x9E3779B97F4A7C15ul ^ (ulong)System.Diagnostics.Stopwatch.GetTimestamp(); return animRs_; }
		set => animRs_ = value;
	}
	internal static Cheats cheatsC;   // (cheats(): static Cheats c)
	internal static double stripNow(Sim S) { return S.stripClock >= 0 ? S.stripClock : S.animT; }
	internal static int clipSizeOf(Sim S) {
		Body m = clipTarget(S);
		return m != null && m.d != null ? max(1, m.d.clipSize) : 5;
	}
	internal static Body turner(Body b) {   // the part that turns about the bore, for a part of it
		if (b == null) return null;
		Body r = b.rollParent != null ? b.rollParent : b.root != null ? b.root : b;
		return r.invIr > 0 ? r : null;
	}
	internal static void animTick(Sim S) {
		if (S.animT < 0) return;
		if (!S.design.anims.TryGetValue(S.animSlot, out var a)) { S.animT = -1; return; }
		// follow the gun: while a gripped part hasn't caught up with the hand (or the bolt with its turn), the hands wait
		// for it, up to a second; a part that won't come gives up its hold on the clock and the animation carries on
		// (only while it's still coming: one held at a stop, or stuck, doesn't hold the hands up)
		bool lag = false;
		for (int k = 0; k < 2; k++) {
			Sim.Hand hd = S.animHand[k];
			if (!hd.on || hd.b == null || hd.b.gone) continue;
			Body rb = hd.b.root != null ? hd.b.root : hd.b;
			V2 g = wpt(hd.b, hd.l);
			double dx = hd.t.x - g.x, dy = hd.t.y - g.y, d = hypot(dx, dy);
			double coming = d > 0 ? ((rb.x - rb.px) * dx + (rb.y - rb.py) * dy) / (d * H) : 0;   // m/s toward the hand
			if (d > 0.004 && coming > 0.02) lag = true;   // (a hand against a spring always trails by a millimetre or two)
		}
		if (S.animTurning && S.rollHand.on && S.rollHand.b != null) {
			Body tb0 = S.rollHand.b;   // (tb in C++; C# keeps the name for the one below)
			double off = S.rollHand.t - tb0.roll;
			if (Math.Abs(off) > 15 * D2R && tb0.wr * off > 0.2 * Math.Abs(off)) lag = true;   // still turning toward it
		}
		if (S.stripClock >= 0) { }   // (0.10.20) a clip being stripped on its own: the hands hold the action open till it's done
		else if (lag && S.animWait < 1.0) S.animWait += H;
		else { S.animT += H; if (!lag) S.animWait = 0; }
		while (S.animKeysDone < a.keys.Count && a.keys[S.animKeysDone].t <= S.animT) {   // a key passed: its event
			string ev = a.keys[S.animKeysDone].@event;
			Joint J = magwell(S);
			if (ev != "strip" && S.stripClock < 0) stripTo(S, 1e18);   // (a stripping still going finishes at the next key)
			if (ev == "dropmag") dropMagazine(S);
			else if (ev == "lockback") { S.lockAsk = 1.0; S.releaseAsk = 0; }   // (0.10.15) the catch pushed up: the slide stays back once it's there
			else if (ev == "release") { S.releaseAsk = 0.1; S.lockAsk = 0; }    // the catch pressed down: the slide runs home
			else if (ev == "freshmag" && J != null) {
				if (J.A != null) quickReload(S); else spawnMagazine(S, new V2(0, 0), true);
			} else if (ev == "clipin") { S.clipLeft = clipSizeOf(S); S.stripTotal = S.stripDone = 0; S.clipSeated = false; }
			else if (ev == "strip") {
				stripTo(S, 1e18);
				if (S.clipLeft < 0) S.clipLeft = clipSizeOf(S);   // (no clip taken first: it takes one now)
				double t0 = a.keys[S.animKeysDone].t, t1 = t0 + 0.35;
				if (S.animKeysDone + 1 < a.keys.Count) t1 = max(t0 + 0.02, a.keys[S.animKeysDone + 1].t);
				S.stripFrom = t0; S.stripTo = t1; S.stripTotal = S.clipLeft; S.stripDone = 0;
				S.clipSeated = true;   // (0.10.20) in its guides over the magazine: the thumb pushes the rounds down out of it
			} else if (ev == "clipout" && S.clipLeft >= 0) { S.clipLeft = -1; S.stripTotal = S.stripDone = 0; S.clipSeated = false; S.events.Add(new Event(Ev.ClipOut, S.t)); }
			else if (ev == "loadround" || ev == "loadfill") {   // (0.10.0) a round pushed in by hand: into a built-in magazine
				// with room (loadfill: topped up), else straight into the open chamber
				Body m = null;
				foreach (var b in S.bodies) if (!b.gone && b.builtInMag && b.d != null && b.rounds < b.d.magCap) { m = b; break; }
				if (m != null) {
					int n = ev == "loadfill" ? m.d.magCap - m.rounds : 1;
					m.rounds += n; m.idle = 0;
					for (int q = 0; q < n; q++) S.events.Add(new Event(Ev.MagLoaded, S.t));
				} else handLoad(S);
			}
			S.animKeysDone++;
		}
		if (S.stripClock < 0) stripTo(S, S.animT);
		if (S.animT > animLength(a)) {
			if (S.stripClock < 0) {   // (a strip on its own clock carries on)
				stripTo(S, 1e18);
				if (S.clipSeated) S.events.Add(new Event(Ev.ClipOut, S.t));   // (a clip still in its guides is flicked out)
				S.clipLeft = -1; S.stripTotal = S.stripDone = 0; S.clipSeated = false;
			}
			S.animT = -1; for (int k = 0; k < S.animHand.Length; k++) S.animHand[k].on = false;
			if (S.animTurning) { S.rollHand.on = false; S.animTurning = false; }
			return;
		}
		AnimHands hs = animAt(S.design, a, S.animT);
		for (int k = 0; k < 2; k++) {
			HandHold h = k == 0 ? hs.firing : hs.support;
			bool grip = (k == 0 ? hs.gripF : hs.gripS) && h.on;
			ref Sim.Hand hd = ref S.animHand[k];
			V2 target = new V2(h.at.x / 1000, h.at.y / 1000);
			if (!grip) { hd.on = false; continue; }
			if (!hd.on) {   // taking hold: of the part it's on, where the hand is
				Body b = null;
				foreach (var x in S.bodies) if (!x.gone && x.id == h.part) { b = x; break; }
				// a hand on a part that can't move (dropped on the frame) takes hold of the action under it instead (the
				// breech's assembly: a slide, a bolt; or a charging handle); a moving part is held as chosen ("holds" in the key)
				Body BRr = S.BR != null ? (S.BR.root != null ? S.BR.root : S.BR) : null;
				bool actionPart(Body xp) { Body r = xp.root != null ? xp.root : xp; return (BRr != null && ReferenceEquals(r, BRr)) || (xp.d != null && xp.d.ctrl == "handle"); }
				if (b == null || b.@fixed) {   // (a moving part the player chose is held as chosen)
					foreach (var x in S.bodies) {
						if (x.gone || x.@fixed || x.slice || !empty(x.tmpl) || !actionPart(x) || x.lp.Count < 3) continue;
						V2 l = lpt(x, target);
						if (inPoly(l.x, l.y, x.lp)) { b = x; break; }
					}
				}
				if (b == null || b.@fixed) continue;   // (a fixed part: nothing to move, the hand just rests on it)
				hd.on = true; hd.b = b; hd.l = lpt(b, target);
			}
			hd.t = target;
		}
		// turning a gripped part about the bore (a bolt handle lifted or pushed down)
		Body tb = null;
		for (int k = 0; k < S.animHand.Length; k++) { Sim.Hand hd = S.animHand[k]; if (hd.on && tb == null) tb = turner(hd.b); }
		if (tb != null && hs.turn >= 0) {
			S.rollHand = new Sim.RollHand(true, tb, tb.rmin + hs.turn * D2R * (tb.rmax >= tb.rmin ? 1 : -1), 0);
			S.animTurning = true;
		} else if (S.animTurning) { S.rollHand.on = false; S.animTurning = false; }
	}

	// ---------- the physics failsafe (an anonymous namespace in solver.cpp)
	internal static bool spare(Body b) {   // a thing the failsafe may take away: a round or case that isn't feeding, or a magazine out of the gun
		if (b.gone) return false;
		if (b.isRound) return b.rs == RS.Loose || (b.rs == RS.Free && (b.isCase || b.thrown));
		return b.isMag && b.loose;
	}
	// Anything flung off at an impossible speed (or broken numbers): a loose thing is taken away, a part of the gun is put
	// back where it was drawn, at rest
	internal static void calmRunaways(Sim S) {
		static bool off(Body x) {
			double v = hypot(x.x - x.px, x.y - x.py) / H;
			return !isfinite(x.x) || !isfinite(x.y) || !isfinite(x.a) || v > 400 || Math.Abs(x.x - x.x0) > 5 || Math.Abs(x.y - x.y0) > 5;
		}
		foreach (var b in S.bodies) {
			if (b.gone || b.@fixed || b.root != null) continue;
			bool bad = off(b);
			foreach (Body p in b.pieces) bad = bad || off(p);
			if (!bad) continue;
			if (spare(b) || b.isRound) { retireBody(S, b); S.notices.Add("Took away a round or case that was flung off by the physics."); continue; }
			foreach (Body x in b.pieces) { x.x = x.px = x.x0; x.y = x.py = x.y0; x.a = x.pa = 0; x.vx = x.vy = x.w = 0; }   // (its welded pieces too)
			b.x = b.px = b.x0; b.y = b.py = b.y0; b.a = b.pa = 0; b.vx = b.vy = b.w = 0;
			S.notices.Add(partName(b) + " was flung off by the physics and has been put back: check what it overlaps or what pushes it.");
		}
	}
	// Less than 60% of the physics done each frame for a second: the costliest thing goes. Spare rounds, cases and dropped magazines are taken away; two
	// parts of the gun that cost the most stop colliding with each other (the player is told, to fix the design)
	internal static void overloadCheck(Sim S, double done, double dt) {   // done: the share of this frame's physics that got done
		if (done < 0.6) S.overT += dt; else S.overT = max(0.0, S.overT - dt * 0.5);
		for (int i = 0; i < S.pairCost.Count; i++) S.pairCost[i] *= 0.97f;
		S.roundCost *= 0.97f;
		if (S.overT < 1.0) return;
		S.overT = 0;
		// cost by pair of parts (a cut part is several depth slices, each its own pair). (C++: a std::map keyed by the two
		// BodyDef pointers in address order; here the unordered pair of BodyDefs by identity, summed in the same order)
		var keyX = new List<BodyDef>(); var keyY = new List<BodyDef>(); var byParts = new List<float>();
		var grp = new int[S.pairCost.Count];
		int groupOf(BodyDef x, BodyDef y) {
			for (int g = 0; g < keyX.Count; g++)
				if ((ReferenceEquals(keyX[g], x) && ReferenceEquals(keyY[g], y)) || (ReferenceEquals(keyX[g], y) && ReferenceEquals(keyY[g], x))) return g;
			keyX.Add(x); keyY.Add(y); byParts.Add(0f);
			return keyX.Count - 1;
		}
		float all = 0;
		for (int i = 0; i < S.pairCost.Count; i++) if (!S.pairOff[i]) {
			int g = groupOf(S.pairs[i].first.d, S.pairs[i].second.d);
			grp[i] = g;
			byParts[g] += S.pairCost[i]; all += S.pairCost[i];
		}
		float most = 0; int mi = -1;   // (SIZE_MAX: none)
		for (int i = 0; i < S.pairCost.Count; i++) if (!S.pairOff[i]) {
			if (byParts[grp[i]] > most) { most = byParts[grp[i]]; mi = i; }
		}
		if (most < 0.5f * all) mi = -1;   // (no one pair of parts hogging it: a big gun on a slow computer just runs slower, untouched)
		// rounds and cases cost the most: the spare ones go, oldest first (half of them)
		if (S.roundCost > most) {
			var sp = new List<Body>();
			foreach (var bo in S.bodies) if (bo.isRound && spare(bo)) sp.Add(bo);
			int k = max(1, sp.Count / 2);
			for (int i = 0; i < sp.Count && i < k; i++) retireBody(S, sp[i]);
			if (sp.Count != 0) S.notices.Add("The physics was overloaded: cleared away " + toStr(min(k, sp.Count)) + " loose rounds and cases.");
			S.roundCost = 0;
			if (sp.Count != 0) return;
		}
		if (mi < 0) return;
		Body a = S.pairs[mi].first, b = S.pairs[mi].second;
		Body ra = a.root != null ? a.root : a; Body rb = b.root != null ? b.root : b;
		if (spare(ra)) { retireBody(S, ra); S.notices.Add("The physics was overloaded: took away a dropped magazine."); }
		else if (spare(rb)) { retireBody(S, rb); S.notices.Add("The physics was overloaded: took away a dropped magazine."); }
		else {
			// every pair between those two parts (their depth slices too) stops colliding
			for (int i = 0; i < S.pairs.Count; i++) {
				Body x = S.pairs[i].first; Body y = S.pairs[i].second;
				// (i < pairOff.Count: pairs added since the last substep have no flag yet; C++ would write past the end)
				if (((ReferenceEquals(x.d, a.d) && ReferenceEquals(y.d, b.d)) || (ReferenceEquals(x.d, b.d) && ReferenceEquals(y.d, a.d))) && i < S.pairOff.Count) S.pairOff[i] = true;
			}
			S.notices.Add("The physics was overloaded by " + partName(a) + " and " + partName(b) +
			              " pressing into each other, so they no longer collide on the bench. Check how they overlap in the designer.");
		}
		for (int i = 0; i < S.pairCost.Count; i++) S.pairCost[i] = 0f;
	}
}
