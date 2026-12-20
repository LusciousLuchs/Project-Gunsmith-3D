// design.cpp (second half): bolts (lugs, the ways a bolt can open), the ground level, springs' rods and buckling.
namespace PolyGun;

public static partial class G {
	public static double boltUnlockDeg(BodyDef d) {
		// designed lugs leave their seats once they've turned their own width (and a little); without, most of the way up
		if (d.lugs.on) return d.lugs.width + 3;
		return Math.Abs(d.rollMax - d.rollMin) * 0.8;
	}
	public static double materialStrengthMPa(string m) {
		if (m == "" || m == "steel") return 900;      // a hardened bolt steel
		if (m == "iron") return 250;
		if (m == "brass") return 200;
		if (m == "aluminum") return 120;
		if (m == "copper") return 210;
		if (m == "bronze") return 350;
		if (m == "gunmetal") return 300;
		if (m == "alloy") return 420;
		if (m == "wood") return 35;
		if (m == "polymer") return 80;
		if (m == "rubber") return 10;
		if (m == "glass") return 40;
		if (m == "clear") return 60;
		if (m == "titanium") return 950;
		if (m == "ceramic") return 400;
		if (m == "graphene") return 1200;
		if (m == "tungsten") return 1500;
		if (m == "phasechange") return 60;
		if (m == "superconductor") return 300;
		if (m == "carbon") return 600;
		return 900;
	}
	public static double lugStrength(Design d, BodyDef b) { string why = null; return L.lugStrength(d, b, ref why, false); }
	public static double lugStrength(Design d, BodyDef b, ref string why) => L.lugStrength(d, b, ref why, true);
	public static string boltActionKind(Design d, int i) {
		if (i < 0 || i >= d.bodies.Count) return "fixed";
		BodyDef b = d.bodies[i];
		if (b.@fixed) return "fixed";
		int tracks = 0;
		foreach (var j in d.joints) if (j.type == "track" && j.a == b.id) tracks++;
		if (b.rollOn) {
			foreach (var j in d.joints) if (j.type == "cam" && j.a == b.id) return "straight";
			return "turn";
		}
		if (tracks >= 2) return "tilt";
		return "slide";
	}
	public static string makeTurnBolt(Design d, int i) {
		if (i < 0 || i >= d.bodies.Count) return "Pick the bolt first.";
		BodyDef b = d.bodies[i];
		if (b.@fixed) return "A fixed part can't open: untick Fixed first.";
		int bi = i; string id = b.id;
		L.unmakeBolt(d, b);
		bi = d.bodyIndex(id);
		BodyDef c = d.bodies[bi];
		c.rollOn = true;
		if (Math.Abs(c.rollMax - c.rollMin) < 1) { c.rollMin = 0; c.rollMax = 90; }
		if (c.handle <= 0) c.handle = 30;
		if (c.ctrl == "handle") c.ctrl = "none";
		if (L.trackOf(d, c.id) == null) return "It turns now; give it a track to slide on (How it moves > Slides) so it can be drawn back.";
		return "";
	}
	public static string makeStraightPull(Design d, int i, double camLen = 16) {
		camLen = max(camLen, 8.0);
		if (i < 0 || i >= d.bodies.Count) return "Pick the bolt first.";
		if (d.bodies[i].@fixed) return "A fixed part can't open: untick Fixed first.";
		string id = d.bodies[i].id;
		L.unmakeBolt(d, d.bodies[i]);
		int bi = d.bodyIndex(id);
		JointDef tr = L.trackOf(d, id);
		if (tr == null || tr.path.Count < 2) return "Put the bolt on a track first (How it moves > Slides): the bolt body rides on it.";
		BodyDef b = d.bodies[bi];
		b.rollOn = true;
		if (Math.Abs(b.rollMax - b.rollMin) < 1) { b.rollMin = 0; b.rollMax = 45; }
		double x0, x1, y0, y1;
		L.boltBounds(b, out x0, out x1, out y0, out y1);
		BreechDef br = d.breech;
		double fwd = br.on && br.muzzle.x < br.face.x ? -1 : 1;
		double yc = (y0 + y1) / 2, r = (y1 - y0) / 2, len = x1 - x0;
		// the bolt body: a sleeve over the back of the bolt, with the handle; it slides on the bolt's old track
		var c = new BodyDef();
		c.id = L.freshId(d, b.id + "_body"); c.name = "Bolt body";
		c.layer = "none";   // (it carries the head by its joints; nothing to bump into)
		c.color = b.color; c.material = b.material; c.edLayer = b.edLayer;
		double back = fwd > 0 ? x0 : x1, cl = max(30.0, len * 0.55);
		double a0 = back - fwd * 12, a1 = back + fwd * cl;
		c.pts = new List<V2> { new V2(min(a0, a1), yc - r * 1.3), new V2(max(a0, a1), yc - r * 1.3), new V2(max(a0, a1), yc + r * 1.3), new V2(min(a0, a1), yc + r * 1.3) };
		c.thick = b.thick * 1.3; c.z = b.z;
		c.mass = b.mass > 0 ? b.mass * 0.7 : 0;
		c.damp = 40;   // (worked by hand: it stays where the hand leaves it, it isn't shoved about by the head's cam)
		c.handle = b.handle > 0 ? b.handle : 30; b.handle = 0;
		c.handleShape = b.handleShape; c.handleKnob = b.handleKnob; c.handleColor = b.handleColor; c.knobSize = b.knobSize; c.handleRest = 0;
		c.handleAt = 0.35;
		c.ctrl = "handle"; c.ctrlPt = new V2(back + fwd * cl * 0.35, yc); c.ctrlDir = fwd > 0 ? 180 : 0;
		JointDef ct = tr.Clone(); ct.a = c.id;   // the body rides on a track of its own, alongside the bolt's (the head keeps its own: the receiver guides it)
		{   // anchored at its own middle (a track held far from a part's middle, with its turn locked, creeps along), and long
			// enough that the head, a slot's length behind it, still travels the whole way
			V2 m = new V2((a0 + a1) / 2, yc), sh = new V2(m.x - ct.p.x, m.y - ct.p.y);
			ct.p = m;
			for (int k = 0; k < ct.path.Count; k++) { var q = ct.path[k]; q.x += sh.x; q.y += sh.y; ct.path[k] = q; }
			int far = 0;   // std::min_element: the first smallest
			for (int k = 1; k < ct.path.Count; k++) if (ct.path[k].x * fwd < ct.path[far].x * fwd) far = k;
			{ var q = ct.path[far]; q.x -= fwd * camLen; ct.path[far] = q; }
		}
		var ht = new JointDef(); ht.type = "track"; ht.a = b.id; ht.b = c.id; ht.p = new V2((x0 + x1) / 2, yc);
		// (how far the head can run ahead of its body; a millimetre of slack behind where it sits, so the head settling on
		// its lugs doesn't ratchet the body back)
		ht.path = new List<V2> { new V2(ht.p.x - fwd * 1.0, yc), new V2(ht.p.x + fwd * camLen, yc) }; ht.lockRot = false;
		var cam = new JointDef(); cam.type = "cam"; cam.a = b.id; cam.b = c.id; cam.p = ht.p;
		double th = b.rollMax - b.rollMin;
		// (a dwell first: the body's first 4 mm leave the head locked, so a body nudged off home doesn't start turning it)
		cam.table = new List<V2> { new V2(-fwd * 2.0, b.rollMin), new V2(fwd * min(4.0, camLen * 0.35), b.rollMin), new V2(fwd * camLen, b.rollMin + th) };
		if (fwd < 0) cam.table.Reverse();
		d.bodies.Add(c);
		d.joints.Add(ct);
		d.joints.Add(ht);
		d.joints.Add(cam);
		return "";
	}
	public static string makeTiltingBolt(Design d, int i, double rise = 2.5) {
		if (i < 0 || i >= d.bodies.Count) return "Pick the bolt first.";
		if (d.bodies[i].@fixed) return "A fixed part can't open: untick Fixed first.";
		string id = d.bodies[i].id;
		L.unmakeBolt(d, d.bodies[i]);
		int bi = d.bodyIndex(id);
		JointDef tr = L.trackOf(d, id);
		if (tr == null || tr.path.Count < 2) return "Put the bolt on a track first (How it moves > Slides).";
		BodyDef b = d.bodies[bi];
		b.rollOn = false;
		double x0, x1, y0, y1;
		L.boltBounds(b, out x0, out x1, out y0, out y1);
		BreechDef br = d.breech;
		double fwd = br.on && br.muzzle.x < br.face.x ? -1 : 1;
		double yc = (y0 + y1) / 2, len = x1 - x0;
		double pmin = 1e9, pmax = -1e9;
		foreach (var p in tr.path) { pmin = min(pmin, p.x - tr.p.x); pmax = max(pmax, p.x - tr.p.x); }
		double stroke = pmax - pmin;
		string rcv = tr.b;
		// its front rides straight along the bore (free to tip); its back drops into a notch in the receiver at home and is
		// lifted out of it by a slot in the operating handle as that's drawn back, before the handle takes the bolt along
		// (it tips about its face: a pivot further back dips the face into the chamber's edge as the back lifts)
		V2 pf = new V2(fwd > 0 ? x1 - 1.5 : x0 + 1.5, yc), pr = new V2(fwd > 0 ? x0 + len * 0.12 : x1 - len * 0.12, yc);
		tr.p = pf; tr.lockRot = false;
		tr.path = new List<V2> { new V2(pf.x - fwd * (stroke + rise * 2), pf.y), pf };
		double camLen = rise * 2.5;
		var rt = new JointDef(); rt.type = "track"; rt.a = b.id; rt.b = rcv; rt.p = pr; rt.lockRot = false;
		rt.path = new List<V2> { new V2(pr.x - fwd * (stroke + rise * 2), pr.y - rise), new V2(pr.x, pr.y - rise), pr };   // back along the top, then down the notch
		// the handle: a slide along the bolt's back on its own straight track, the bolt's back pin in its slanted slot
		var h = new BodyDef();
		h.id = L.freshId(d, b.id + "_handle"); h.name = "Operating handle";
		h.layer = "none"; h.color = b.color; h.material = b.material; h.edLayer = b.edLayer;
		double hb = pr.x - fwd * 18, hf = pr.x + fwd * 30;
		h.pts = new List<V2> { new V2(min(hb, hf), yc - 5), new V2(max(hb, hf), yc - 5), new V2(max(hb, hf), yc + 5), new V2(min(hb, hf), yc + 5) };
		h.thick = b.thick + 4; h.z = b.z; h.damp = 40;
		h.handle = b.handle > 0 ? b.handle : 28; b.handle = 0;
		h.handleShape = "straight"; h.handleKnob = b.handleKnob; h.handleColor = b.handleColor; h.handleRest = 0; h.handleAt = 0.2;
		h.ctrl = "handle"; h.ctrlPt = new V2(hb + fwd * 8, yc); h.ctrlDir = fwd > 0 ? 180 : 0;
		var ht = new JointDef(); ht.type = "track"; ht.a = h.id; ht.b = rcv; ht.p = new V2((hb + hf) / 2, yc); ht.lockRot = true;
		ht.path = new List<V2> { new V2(ht.p.x - fwd * (stroke + camLen + rise * 2), yc), ht.p };
		var sl = new JointDef(); sl.type = "track"; sl.a = b.id; sl.b = h.id; sl.p = pr; sl.lockRot = false;
		sl.path = new List<V2> { pr, new V2(pr.x + fwd * camLen, pr.y - rise) };   // the handle drawn back: the pin climbs its slot
		d.bodies.Add(h);
		d.joints.Add(rt);
		d.joints.Add(ht);
		d.joints.Add(sl);
		return "";
	}
	public static double groundLevelMM(Design d) {
		double y1 = 60, extra = 0;
		foreach (var b in d.bodies) foreach (var p in outlineOf(b)) y1 = max(y1, p.y);
		foreach (var j in d.joints) {
			if (j.type != "magwell" || j.path.Count < 2) continue;
			foreach (var b in d.bodies) {
				if (b.id != j.a) continue;
				double ymax = -1e9;
				foreach (var p in outlineOf(b)) ymax = max(ymax, p.y);
				double dropBottom = ymax + (back(j.path).y - j.path[0].y);
				extra = max(extra, dropBottom - y1);
			}
		}
		return y1 + max(0.0, extra) + 45;
	}

	// ---------------------------------------------------------------- springs
	public static double bucklingSqueeze(double L0, double coilDia, double wire) {
		const double g = 0.385;   // shear over Young's modulus, spring steel
		const double nu = 0.5;    // seating: both ends flat against their parts
		double D = max(0.1, coilDia - wire);
		if (L0 <= 0) return 1e9;
		double t = (1 - g) / (0.5 + g) * Math.Pow(PI * D / (nu * L0), 2);
		if (t >= 1) return 1e9;   // short and stout: stable however far it's squeezed
		return L0 * 0.5 / (1 - g) * (1 - Math.Sqrt(1 - t));
	}

	public static double springRodDia(JointDef j) {
		double inner = max(0.3, j.coilDia - 2 * j.wire);
		return j.rodDia > 0 ? j.rodDia : max(0.3, inner - 0.4);
	}
	public static double springRodLen(JointDef j) {   // unset: a little shorter than the spring as drawn (it has to fit when the action is home)
		if (j.rodLen > 0) return j.rodLen;
		double drawn = hypot(j.pb.x - j.pa.x, j.pb.y - j.pa.y);
		return max(0.0, min(0.9 * j.rest, drawn > 0 ? 0.95 * drawn : 0.9 * j.rest));
	}

	public static double springBuckleAt(JointDef j, double lenMM = -1) {
		if (!empty(j.guide)) return 1e9;
		if (!j.rod) return bucklingSqueeze(j.rest, j.coilDia, j.wire);
		double L0 = max(1e-6, j.rest), L = lenMM > 0 ? min(lenMM, L0) : L0;
		double cover = min(springRodLen(j), L);
		if (cover >= 0.85 * L) return 1e9;   // the rod fills nearly all of it as it is now
		// the uncovered part is a shorter free column, squeezed by the same share as the whole spring
		double Lf0 = (L - cover) * L0 / L, sk = bucklingSqueeze(Lf0, j.coilDia, j.wire);
		return sk >= 1e8 ? 1e9 : sk * L0 / Lf0;
	}
}

file static class L {
	public static double lugStrength(Design d, BodyDef b, ref string why, bool wantWhy) {
		if (!b.lugs.on) return 0;
		var Lg = b.lugs;
		// the shot's push on the bolt face at its peak (about 3.5 times the average the bench uses over the push)
		BreechDef br = d.breech;
		double push = max(1.0, br.impulse / (max(0.05, br.dur) / 1000) * 3.5);   // N
		double r = b.thick / 2;                                    // the bolt's radius
		double arc = (r + Lg.height / 2) * Lg.width * PI / 180;    // each lug's width round the bolt, mm
		double sigma = materialStrengthMPa(b.material);            // N per mm^2
		double shear = 0.6 * sigma * Lg.count * Lg.length * arc;   // sheared off at their roots
		double bear = sigma * Lg.count * Lg.height * arc;          // crushed on their faces
		double hold = min(shear, bear);
		if (wantWhy) {
			why = sprintf("The shot pushes the bolt back with about %.1f kN; its lugs hold %.1f kN before they %s.", push / 1000, hold / 1000,
			              bear < shear ? "crush (taller lugs hold more)" : "shear off (longer or wider lugs hold more)");
		}
		return hold / push;
	}

	public static string freshId(Design d, string @base) {
		string id = @base;
		for (int n = 2; d.bodyIndex(id) >= 0; n++) id = @base + "_" + toStr(n);
		return id;
	}
	public static void boltBounds(BodyDef b, out double x0, out double x1, out double y0, out double y1) {
		x0 = y0 = 1e9; x1 = y1 = -1e9;
		foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
	}
	public static JointDef trackOf(Design d, string id) {
		foreach (var j in d.joints) if (j.type == "track" && j.a == id) return j;
		return null;
	}
	// undo any earlier straight pull or tilting bolt made from this bolt: its body and handle part, the extra joints
	// (b: the bolt itself. The C++ holds it as a reference into d.bodies, which an erase in front of it would shift onto
	// the next part; the carrier is always added after the bolt, so it never is.)
	public static void unmakeBolt(Design d, BodyDef b) {
		string carrier = "";
		foreach (var j in d.joints) if ((j.type == "cam" && j.a == b.id) || (j.type == "track" && j.a == b.id && j.b != "world" && d.bodyIndex(j.b) >= 0 &&
		                                   d.bodies[d.bodyIndex(j.b)].name == "Bolt body")) carrier = j.b;
		foreach (var j in d.joints) if (j.type == "track" && j.a == b.id && d.bodyIndex(j.b) >= 0 && d.bodies[d.bodyIndex(j.b)].name == "Operating handle") carrier = j.b;
		if (!empty(carrier)) {
			bool own = false;   // (the bolt keeps its own track; if it hasn't one, it takes the body's)
			foreach (var j in d.joints) if (j.type == "track" && j.a == b.id && j.b != carrier) own = true;
			if (!own)
				for (int k = 0; k < d.joints.Count; k++) {
					var j = d.joints[k];
					if (j.type == "track" && j.a == carrier && (j.b == "world" || (d.bodyIndex(j.b) >= 0 && d.bodies[d.bodyIndex(j.b)].@fixed))) {
						var t = j.Clone(); t.a = b.id; d.joints.Add(t); break;
					}
				}
			for (int k = d.joints.Count; k-- > 0;) if (d.joints[k].a == carrier || d.joints[k].b == carrier) d.joints.RemoveAt(k);
			int ci = d.bodyIndex(carrier);
			if (ci >= 0) { if (b.handle <= 0) b.handle = d.bodies[ci].handle; d.bodies.RemoveAt(ci); }
		}
		for (int k = d.joints.Count; k-- > 0;) if (d.joints[k].a == b.id && d.joints[k].type == "cam") d.joints.RemoveAt(k);
		// a tilting bolt's second track goes; its first one is straight again
		int seen = 0;
		for (int k = 0; k < d.joints.Count; k++)
			if (d.joints[k].type == "track" && d.joints[k].a == b.id) {
				if (seen++ > 0) { d.joints.RemoveAt(k); k--; }
			}
	}
}
