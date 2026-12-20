// design.cpp, first half, part 1 (C++ lines 1-833): cartridges and their JSON, bullet shapes, the cartridge outline, how
// it's held, kinds and fills, vents and blasts, case and round weights, the built-in cartridges, sharing and saving your
// cartridges, barrels (ends, syncing the firing system, kinds, refitting) and names from what parts do.
// Part 2 (shapes, knife and mirror, the magazine maker, side magazines, welding, mechanisms) is Design.Shapes.cs.
using System.Text;

namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- cartridges
	// (cartToJson / cartFromJson and their helpers are shared with the blueprint JSON, so they live in G, not L)
	internal static Json cartToJson(Cartridge c) {
		var j = Json.@object();
		j["name"] = c.name; j["caseLen"] = c.caseLen; j["rimDia"] = c.rimDia; j["rimThick"] = c.rimThick; j["baseDia"] = c.baseDia;
		j["shoulderDia"] = c.shoulderDia; j["shoulderAt"] = c.shoulderAt; j["neckDia"] = c.neckDia; j["bulletDia"] = c.bulletDia;
		j["oal"] = c.oal; j["noseLen"] = c.noseLen; j["bulletMass"] = c.bulletMass; j["velocity"] = c.velocity; j["rimmed"] = c.rimmed;
		j["nose"] = c.nose; j["meplat"] = c.meplat; j["tailLen"] = c.tailLen; j["tailDia"] = c.tailDia; j["seat"] = c.seat;
		var a = Json.array(); foreach (var q in c.custom) a.push_back(Json.array(q.x, q.y));
		j["custom"] = a;
		j["massFromShape"] = c.massFromShape; j["kind"] = c.kind; j["projectiles"] = c.projectiles; j["shotDia"] = c.shotDia;
		j["headLen"] = c.headLen; j["hullColor"] = c.hullColor;
		cartHeavyToJson(c, j);
		return j;
	}
	internal static void cartHeavyToJson(Cartridge c, Json j) {   // (0.10.17) only what's set
		if (c.explosive()) { j["fill"] = c.fill; j["fillGrams"] = c.fillGrams; }
		if (c.fuze != "impact") j["fuze"] = c.fuze;
		if (c.fuzeTime > 0) j["fuzeTime"] = c.fuzeTime;
		if (c.armAt > 0) j["armAt"] = c.armAt;
		if (c.rocket()) { var m = Json.@object(); m["grams"] = c.motorGrams; m["burn"] = c.motorBurn; m["delay"] = c.motorDelay; m["isp"] = c.motorIsp; j["motor"] = m; }
		if (c.fins > 0) { var f = Json.@object(); f["count"] = c.fins; f["span"] = c.finSpan; f["chord"] = c.finChord; j["fins"] = f; }
		if (c.tracer) j["tracer"] = true;
		if (c.bodyColor != 0) j["bodyColor"] = c.bodyColor;
		if (!empty(c.powder)) j["powder"] = c.powder;     // (0.10.31) only what's set
		if (!empty(c.caseMat)) j["caseMat"] = c.caseMat;
		if (c.load != 1) j["load"] = c.load;
		if (c.wall != 1) j["wall"] = c.wall;
	}
	internal static void cartHeavyFromJson(Json j, Cartridge c) {
		c.fill = opt<string>(j, "fill", "");
		if (fillIndex(c.fill) == 0) c.fill = "";
		c.fillGrams = max(0.0, opt<double>(j, "fillGrams", 0.0));
		c.fuze = opt<string>(j, "fuze", "impact") == "time" ? "time" : "impact";
		c.fuzeTime = clamp(opt<double>(j, "fuzeTime", 0.0), 0.0, 120.0);
		c.armAt = clamp(opt<double>(j, "armAt", 0.0), 0.0, 500.0);
		if (j.contains("motor") && j["motor"].is_object()) {
			Json m = j["motor"];
			c.motorGrams = max(0.0, opt<double>(m, "grams", 0.0)); c.motorBurn = clamp(opt<double>(m, "burn", 0.5), 0.01, 30.0);
			c.motorDelay = clamp(opt<double>(m, "delay", 0.0), 0.0, 10.0); c.motorIsp = clamp(opt<double>(m, "isp", 180.0), 20.0, 400.0);
		}
		if (j.contains("fins") && j["fins"].is_object()) {
			Json f = j["fins"];
			c.fins = clamp(opt<int>(f, "count", 0), 0, 12); c.finSpan = max(0.0, opt<double>(f, "span", 0.0)); c.finChord = max(0.0, opt<double>(f, "chord", 0.0));
		}
		c.tracer = opt<bool>(j, "tracer", false);
		c.bodyColor = opt<uint>(j, "bodyColor", 0u);
		c.powder = ammo.powderOf(opt<string>(j, "powder", "")).id;
		c.caseMat = ammo.caseMatOf(opt<string>(j, "caseMat", "")).id;
		c.load = clamp(opt<double>(j, "load", 1.0), 0.3, 2.0);
		c.wall = clamp(opt<double>(j, "wall", 1.0), 0.5, 2.0);
	}
	internal static Cartridge cartFromJson(Json j) {
		var c = new Cartridge();
		c.name = opt<string>(j, "name", c.name);
		c.caseLen = opt<double>(j, "caseLen", c.caseLen); c.rimDia = opt<double>(j, "rimDia", c.rimDia);
		c.rimThick = opt<double>(j, "rimThick", c.rimThick); c.baseDia = opt<double>(j, "baseDia", c.baseDia);
		c.shoulderDia = opt<double>(j, "shoulderDia", c.shoulderDia); c.shoulderAt = opt<double>(j, "shoulderAt", c.shoulderAt);
		c.neckDia = opt<double>(j, "neckDia", c.neckDia); c.bulletDia = opt<double>(j, "bulletDia", c.bulletDia);
		c.oal = opt<double>(j, "oal", c.oal); c.noseLen = opt<double>(j, "noseLen", c.noseLen);
		c.bulletMass = opt<double>(j, "bulletMass", c.bulletMass); c.velocity = opt<double>(j, "velocity", c.velocity);
		c.rimmed = opt<bool>(j, "rimmed", c.rimmed);
		c.nose = opt<string>(j, "nose", "auto");   // older cartridges keep the original shape
		if (noseIndex(c.nose) == 0) c.nose = "auto";
		c.meplat = clamp(opt<double>(j, "meplat", 0.0), 0.0, 0.95);
		c.tailLen = max(0.0, opt<double>(j, "tailLen", 0.0)); c.tailDia = clamp(opt<double>(j, "tailDia", 0.8), 0.3, 1.0);
		c.seat = max(0.0, opt<double>(j, "seat", 0.0));
		if (j.contains("custom") && j["custom"].is_array())
			foreach (var q in j["custom"]) if (q.is_array() && q.size() >= 2) c.custom.Add(new V2(q[0].getDouble(), q[1].getDouble()));
		c.massFromShape = opt<bool>(j, "massFromShape", false);
		c.kind = cartKindId(cartKindIndex(opt<string>(j, "kind", "centerfire")));
		c.projectiles = clamp(opt<int>(j, "projectiles", 1), 1, 2000);
		c.shotDia = clamp(opt<double>(j, "shotDia", 0.0), 0.0, 30.0);
		c.headLen = clamp(opt<double>(j, "headLen", 8.0), 0.0, 60.0);
		c.hullColor = opt<uint>(j, "hullColor", 0xB0302AFFu);
		cartHeavyFromJson(j, c);
		if (c.massFromShape) c.bulletMass = bulletShapeMass(c);
		return c;
	}
	// Nominal published dimensions; bullet weights and velocities are typical loads, not a reloading reference.
	// ---------------------------------------------------------------- bullet shapes
	public static string noseStyles() => "Classic\0Spitzer\0Round nose\0Flat nose\0Hollow point\0Wadcutter\0Semi-wadcutter\0Round ball\0Custom (drawn)\0";
	public static string noseId(int i) => L.NOSE_IDS[clamp(i, 0, 8)];
	public static int noseIndex(string id) { for (int i = 0; i < 9; i++) if (id == L.NOSE_IDS[i]) return i; return 0; }
	public static double bulletBase(Cartridge c) {
		if (c.nose == "ball") return max(0.0, c.oal - c.bulletDia);
		double seat = c.seat > 0 ? c.seat : c.bulletDia * (c.shoulderAt < c.caseLen - 0.5 ? 1.1 : 0.55);  // bottleneck cases seat deeper
		return clamp(c.caseLen - seat, 0.5, c.oal - 1.0);
	}
	public static List<V2> bulletShape(Cartridge c) {
		var p = new List<V2>();
		if (c.nose == "auto") return p;
		// the nose starts no further back than the case mouth: inside the case the bullet is full width
		double R = c.bulletDia / 2, xb = bulletBase(c), tip = c.oal, L_ = clamp(c.noseLen, 0.3, max(0.3, tip - max(xb, c.caseLen) - 0.2));
		double m = clamp(c.meplat, 0.0, 0.95) * R;
		if (c.nose == "custom" && c.custom.Count >= 2) {
			foreach (var q in c.custom) p.Add(new V2(xb + q.x, max(0.0, q.y)));
			return p;
		}
		if (c.nose == "ball") {  // a sphere: the whole bullet is the "nose"
			for (int k = 0; k <= 16; k++) { double a = PI * k / 16; p.Add(new V2(xb + R - R * Math.Cos(a), R * Math.Sin(a))); }
			return p;
		}
		// base, with an optional boat tail
		double tl = clamp(c.tailLen, 0.0, (tip - xb) * 0.4);
		if (tl > 0.05) { p.Add(new V2(xb, R * clamp(c.tailDia, 0.3, 1.0))); p.Add(new V2(xb + tl, R)); }
		else p.Add(new V2(xb, R));
		double xn = tip - L_;   // where the nose begins
		const int N = 10;
		if (c.nose == "spitzer") {  // a tangent ogive, cut off at the flat tip
			double rho = (L_ * L_ + R * R) / (2 * R);
			p.Add(new V2(xn, R));
			for (int k = 1; k <= N; k++) {
				double x = L_ * k / N, r = Math.Sqrt(max(0.0, rho * rho - x * x)) + R - rho;  // x from the nose's start: R there, 0 at the tip
				if (r <= m) { p.Add(new V2(xn + x, m)); break; }
				p.Add(new V2(xn + x, r));
			}
			if (back(p).y > 0.01) p.Add(new V2(back(p).x, 0));
		} else if (c.nose == "round" || c.nose == "hollow") {  // an elliptical round nose (a hollow point is blunter, with a cavity)
			double mm = c.nose == "hollow" ? max(m, 0.45 * R) : m;
			p.Add(new V2(xn, R));
			for (int k = 1; k <= N; k++) {
				double x = L_ * k / N, r = R * Math.Sqrt(max(0.0, 1 - (x / L_) * (x / L_)));
				if (r <= mm) { p.Add(new V2(xn + x, mm)); break; }
				p.Add(new V2(xn + x, r));
			}
			if (c.nose == "hollow") {  // the cavity
				double depth = min(L_ * 0.6, mm * 1.6), xt = back(p).x;
				p.Add(new V2(xt, mm * 0.7)); p.Add(new V2(xt - depth, mm * 0.35)); p.Add(new V2(xt - depth, 0));
			} else if (back(p).y > 0.01) p.Add(new V2(back(p).x, 0));
		} else if (c.nose == "flat") {  // a truncated cone
			double mm = max(m, 0.55 * R);
			p.Add(new V2(xn, R)); p.Add(new V2(tip, mm)); p.Add(new V2(tip, 0));
		} else if (c.nose == "wadcutter") {  // full diameter to a sharp-edged flat front
			p.Add(new V2(tip - 0.3, R)); p.Add(new V2(tip, R * 0.92)); p.Add(new V2(tip, 0));
		} else if (c.nose == "semiwad") {  // a full-width shoulder, then a cone to a wide flat
			double sh = min(L_ * 0.25, 1.5), mm = max(m, 0.6 * R);
			p.Add(new V2(xn, R)); p.Add(new V2(xn + sh * 0.3, R * 0.86)); p.Add(new V2(tip, mm)); p.Add(new V2(tip, 0));
		} else {
			p.Add(new V2(tip, R)); p.Add(new V2(tip, 0));
		}
		return p;
	}
	public static double bulletLength(Cartridge c) => max(c.bulletDia * 0.6, c.oal - bulletBase(c));
	public static double spinStability(Cartridge c, double twistMM, bool rifled) {
		if (!rifled || twistMM <= 0) return 0;
		// the Miller rule, in its own units: grains, inches, calibers, with the speed correction
		double m = c.bulletMass * 15.4324, d = c.bulletDia / 25.4;
		if (d <= 0 || m <= 0) return 0;
		double t = (twistMM / 25.4) / d, l = (bulletLength(c) / 25.4) / d;
		double sg = 30.0 * m / (t * t * d * d * d * l * (1 + l * l));
		return sg * Math.Cbrt(max(100.0, c.velocity * 3.28084) / 2800.0);
	}
	public static double bulletShapeMass(Cartridge c) {
		var p = bulletShape(c);
		if (p.Count < 2) return c.bulletMass;
		double v = 0;   // volume of revolution (mm^3); a cavity runs backwards along the axis and subtracts itself
		for (int i = 0; i + 1 < p.Count; i++) {
			double h = p[i + 1].x - p[i].x, r1 = p[i].y, r2 = p[i + 1].y;
			v += PI * h / 3 * (r1 * r1 + r1 * r2 + r2 * r2);
		}
		return max(0.05, v * 0.0109);   // jacketed lead, about 10.9 g/cm^3
	}
	public static double ballisticCoefficient(Cartridge c) {
		double d = c.bulletDia / 25.4, lb = c.bulletMass / 453.592;
		if (d <= 0) return 0;
		double sd = lb / (d * d);   // sectional density
		double i;                   // form factor against the G1 standard bullet: lower is sleeker
		double cal = c.noseLen / max(0.1, c.bulletDia);   // nose length in calibres
		string n = c.nose;
		if (n == "spitzer") i = clamp(1.15 - 0.22 * cal, 0.45, 1.0) * (1 + 0.6 * c.meplat);
		else if (n == "round" || n == "auto") i = 1.0;
		else if (n == "hollow") i = 1.1;
		else if (n == "flat") i = 1.2 + 0.4 * max(c.meplat, 0.55);
		else if (n == "wadcutter") i = 2.0;
		else if (n == "semiwad") i = 1.45;
		else if (n == "ball") i = 1.5;
		else {  // drawn: from how long and how pointed its front is
			var p = bulletShape(c);
			double R = c.bulletDia / 2, start = c.oal, tipR = 0;
			foreach (var q in p) if (q.y < R * 0.98 && q.x > bulletBase(c) + 0.3) { start = min(start, q.x); }
			if (p.Count != 0) tipR = back(p).y > 0 ? back(p).y : (p.Count >= 2 ? p[p.Count - 2].y : 0);
			double fin = (c.oal - start) / max(0.1, c.bulletDia);
			i = clamp(1.2 - 0.22 * fin + 0.8 * tipR / max(R, 0.01), 0.45, 2.2);
		}
		if (c.tailLen > 0.05 && n != "ball" && n != "custom") i *= 0.92;   // a boat tail
		return sd / i;
	}

	public static List<V2> cartridgeOutline(Cartridge c, bool caseOnly = false) {
		// (x along the axis, radius) from the head to the bullet tip, then mirrored for the underside
		double rim = c.rimDia / 2, @base = c.baseDia / 2, sh = c.shoulderDia / 2, neck = c.neckDia / 2, bul = c.bulletDia / 2;
		double sAt = min(c.shoulderAt, c.caseLen), ogive = max(1.0, min(c.noseLen, c.oal - c.caseLen));
		var top = new List<V2> { new V2(0, rim), new V2(c.rimThick, rim) };
		if (c.kind == "shotshell") {  // straight hull, crimped shut (a fired one has opened up)
			top.Add(new V2(c.rimThick, @base));
			double cr = min(3.0, c.caseLen * 0.08);
			top.Add(new V2(c.caseLen - cr, @base));
			if (caseOnly) { top.Add(new V2(c.caseLen, @base)); top.Add(new V2(c.caseLen, @base * 0.9)); }
			else top.Add(new V2(c.caseLen, @base * 0.62));
		} else {
		if (c.burnsAway()) top.Add(new V2(c.rimThick, @base));  // no rim, no groove: just the block (or the paper tube)
		else if (!c.rimmed) { top.Add(new V2(c.rimThick + 0.6, @base * 0.86)); top.Add(new V2(c.rimThick + 1.4, @base)); }  // extractor groove
		else top.Add(new V2(c.rimThick, @base));
		top.Add(new V2(sAt, sh));
		if (sAt < c.caseLen - 0.5) top.Add(new V2(min(c.caseLen - 0.3, sAt + (sh - neck) * 1.6 + 0.3), neck));
		top.Add(new V2(c.caseLen, caseOnly ? neck : max(neck, bul)));
		if (caseOnly) top.Add(new V2(c.caseLen, neck * 0.82));  // the empty mouth
		var shape = caseOnly ? new List<V2>() : bulletShape(c);
		if (shape.Count != 0) {  // the drawn shape, from where it leaves the case mouth (a ball can stand proud of a short case)
			double mouth = c.caseLen;
			bool started = false;
			for (int i = 0; i < shape.Count; i++) {
				if (shape[i].x <= mouth + 1e-6 && !started) continue;
				if (!started && i > 0) {  // where the outline crosses the mouth
					V2 a = shape[i - 1], b = shape[i];
					double t = b.x > a.x ? (mouth - a.x) / (b.x - a.x) : 0;
					top.Add(new V2(mouth, a.y + (b.y - a.y) * clamp(t, 0.0, 1.0)));
				}
				started = true;
				top.Add(shape[i]);
			}
			if (!started) top.Add(new V2(c.oal, 0));
			// Real tips are never needle sharp, and a needle point would slide under a feed ramp instead of riding up it:
			// the outline that collides stops where the nose is down to about a quarter of the bullet's width.
			double minTip = bul * 0.28;
			for (int i = 1; i < top.Count; i++)
				if (top[i].x >= mouth && top[i].y < minTip && top[i - 1].y >= minTip) {
					V2 a = top[i - 1], b = top[i];
					double t = (a.y - minTip) / max(1e-9, a.y - b.y);
					double xc = a.x + (b.x - a.x) * t;
					bool cavity = false;   // a hollow point's mouth is a real flat front: keep it
					for (int k = i; k < top.Count; k++) if (top[k].x < top[k - 1].x - 1e-6) cavity = true;
					if (!cavity) { resize(top, i); top.Add(new V2(xc, minTip)); top.Add(new V2(max(xc, c.oal - 0.05), minTip * 0.6)); }
					break;
				}
		} else {
			double bodyEnd = max(c.caseLen, c.oal - ogive);
			if (!caseOnly) top.Add(new V2(bodyEnd, bul));
			for (int k = 1; k <= 4 && !caseOnly; k++) {  // ogive
				double t = k / 4.0;
				top.Add(new V2(bodyEnd + ogive * t, bul * Math.Sqrt(max(0.0, 1 - t * t * 0.92))));
			}
		}
		}  // (not a shotshell)
		var @out = new List<V2>();
		foreach (var p in top) @out.Add(new V2(p.x, -p.y));
		for (int k = top.Count - 1; k >= 0; k--)
			if (top[k].y > 1e-6) @out.Add(new V2(top[k].x, top[k].y));   // a point on the axis (a sharp tip) only once
		// and no zero-length edges anywhere
		var clean = new List<V2>();
		foreach (var p in @out) if (clean.Count == 0 || hypot(p.x - back(clean).x, p.y - back(clean).y) > 1e-4) clean.Add(p);
		return clean;
	}
	// ---------------------------------------------------------------- how it's held
	public static string holdName(int h) => h == HOLD_HIGH ? "High ready" : h == HOLD_LOW ? "Low ready" : "Aim";
	// (the high ready is saved as "hip" and the low ready as "lowered": their names before 0.8.18)
	public static string holdKey(int h) => h == HOLD_HIGH ? "hip" : h == HOLD_LOW ? "lowered" : "aim";
	public static double defaultHandAngle(string which, string style = "") {
		if (which == "support") return style == "vertical" ? 95 : 0;    // fore-end: along the barrel, the hand under it
		if (which == "butt") return 90;                                 // the butt pad, upright
		return style == "wrist" ? 145 : 110;                            // pistol grip, raked back; a rifle's wrist
	}
	public static string heldWith(Design d) {
		return !d.pose.firing.on ? "" : d.pose.support.on ? "two hands" : "one hand";
	}
	public static V2 sightPointAtX(SightDef s, double x) {
		double dx = s.front.x - s.rear.x;
		if (Math.Abs(dx) < 1) return new V2(x, s.rear.y);
		return new V2(x, s.rear.y + (s.front.y - s.rear.y) * (x - s.rear.x) / dx);
	}
	public static void autoSights(Design d) {
		// the top of the gun over a stretch of x (not magazines, not see-through parts)
		double topAt(double xa, double xb) {
			double t = 1e9;
			foreach (var b in d.bodies) {
				if (b.magazine || b.opacity < 0.5) continue;
				foreach (var p in outlineOf(b)) if (p.x >= xa && p.x <= xb) t = min(t, p.y);
			}
			return t;
		}
		double x0 = 1e9, x1 = -1e9;
		foreach (var b in d.bodies) if (!b.magazine) foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); }
		if (x0 > x1) { x0 = 0; x1 = 200; }
		BreechDef br = d.breech;
		double xr = br.on && br.hasFace ? br.face.x : x0 + (x1 - x0) * 0.3;
		double xf = br.on && br.hasMuzzle ? br.muzzle.x - 8 : x1 - 8;
		if (xf - xr < 20) { xr = x0 + (x1 - x0) * 0.3; xf = x1 - 8; }
		double tr = topAt(xr - 15, xr + 15), tf = topAt(xf - 15, xf + 8);
		if (tr > 1e8) tr = topAt(x0, x1);
		if (tf > 1e8) tf = tr;
		if (tr > 1e8) tr = tf = 0;
		d.sights.on = true;
		d.sights.rear = new V2(round(xr), round(tr - 4));
		d.sights.front = new V2(round(xf), round(tf - 4));
	}
	public static BodyHold holdOf(Design d, int h) {
		if (d.pose.hold[h].set) { BodyHold o0 = d.pose.hold[h].Clone(); if (h == HOLD_AIM) L.eyeOnSights(d, o0); return o0; }
		// the top of the gun (about where sights would be) and its rear
		double top = 1e9, x0 = 1e9, x1 = -1e9;
		foreach (var b in d.bodies) {
			if (b.magazine) continue;
			foreach (var p in b.pts) { top = min(top, p.y); x0 = min(x0, p.x); x1 = max(x1, p.x); }
		}
		if (top > 1e8) { top = 0; x0 = 0; x1 = 200; }
		Pose P = d.pose;
		var o = new BodyHold();
		double sight = top - 15;   // the eye just over the top line
		if (h == HOLD_HIGH) {
			// high ready: the muzzle tipped up 40 degrees, the firing hand in front of the chest, about 230 mm forward of
			// the eye and 330 mm below it once tipped (the eye placed in the gun's frame so the turn lands it there)
			V2 hand = P.firing.on ? P.firing.at : new V2(P.butt.on ? P.butt.at.x + 200 : x0 + 100, top + 60);
			const double t = 40 * 3.14159265358979 / 180, fwd = 230, down = 330;
			double f = fwd * Math.Cos(t) - down * Math.Sin(t), dn = fwd * Math.Sin(t) + down * Math.Cos(t);   // (before the turn)
			o.eye = new V2(hand.x - f, hand.y - dn); o.eyeZ = -60;
			o.tilt = -40;
			if (P.butt.on) o.yaw = 25;
		} else {
			// (0.10.28) the eye 150 mm in front of the butt: where it is with the cheek down on the stock (90 put the face
			// so close to the butt that no body could bring the shoulder up to it)
			o.eye = new V2(P.butt.on ? P.butt.at.x + 150 : P.firing.on ? P.firing.at.x - 440 : x0 - 450, sight);
			if (P.butt.on) o.yaw = 20;   // a shouldered gun: the body stands bladed, the support shoulder forward
			if (h == HOLD_LOW) o.tilt = 35;
			if (h == HOLD_AIM) L.eyeOnSights(d, o);
		}
		return o;
	}
	public static string cartKinds() => "Centrefire\0Rimfire\0Shotshell\0Caseless\0Paper (percussion cap)\0Recoilless\0Rocket\0";
	public static string cartKindId(int i) => L.KIND_IDS[clamp(i, 0, 6)];
	public static int cartKindIndex(string id) { for (int i = 0; i < 7; i++) if (id == L.KIND_IDS[i]) return i; return 0; }
	public static string fillNames() => "Solid\0High explosive\0Fragmentation\0Shaped charge (anti-armour)\0";
	public static string fillId(int i) => L.FILL_IDS[clamp(i, 0, 3)];
	public static int fillIndex(string id) { for (int i = 0; i < 4; i++) if (id == L.FILL_IDS[i]) return i; return 0; }
	public static double propellantJ(Cartridge c) {
		// a gun turns about a third of its powder's energy into the projectile's; a recoilless round burns about two and a
		// half times as much for the same speed (most goes out the back); a rocket's kick charge is small
		double e = c.energy();
		if (c.kind == "recoilless") return e * 7.5;
		if (c.rocket()) return e * 2.0;
		return e * 3.0;
	}
	public static VentShot ventShot(Cartridge c, double venturi) {
		var v = new VentShot();
		double p = c.payloadMass() / 1000.0 * c.velocity;   // the projectile's momentum
		double bore = max(0.1, c.rocket() ? max(c.baseDia, 0.1) : c.bulletDia);
		double r = venturi > 0 ? (venturi / bore) * (venturi / bore) : 0;   // the vent's area against the bore's
		if (c.kind == "recoilless") {
			// closed: all that gas goes forward with the shot (about the projectile's own momentum again) and it kicks hard;
			// a vent the bore's size lets the gas out the back fast enough to cancel the lot; bigger pushes the gun forward
			// and bleeds the pressure, so the projectile is slower
			double gas = 1.0;
			v.push = r <= 1 ? p * (1 + gas) * (1 - r) : -0.3 * p * min(1.0, r - 1);   // too big: a gentle shove forward
			v.velK = r <= 1 ? 1 + 0.08 * (1 - r) : max(0.45, 1 - 0.3 * (r - 1));
			v.vented = min(1.0, r);
		} else if (c.rocket()) {
			// open at the back the motor's blast goes straight out: barely a push; shut, it has nowhere to go but forward
			double open = min(1.0, r / 0.5);
			v.push = p * (2.5 * (1 - open) + 0.05 * open);
			v.velK = 1 + 0.3 * (1 - open);
			v.vented = open;
		} else if (c.kind == "caseless" || c.kind == "paper" || c.kind == "muzzle") {
			// nothing seals the breech but the shut action: a hole behind the charge lets the gas out, and the shot is weak
			double leak = min(1.0, r);
			v.push = c.impulse() * (1 - 0.7 * leak);
			v.velK = 1 - 0.8 * leak;
			v.vented = leak;
		} else {
			v.push = c.impulse();   // a case seals the breech: the vent does nothing
		}
		v.blastJ = propellantJ(c) * v.vented;
		return v;
	}
	public static Blast blastOf(Cartridge c) {
		var b = new Blast();
		if (!c.explosive()) return b;
		double k = Math.Cbrt(c.fillGrams);   // (blast scales with the cube root of the charge)
		if (c.fill == "frag") { b.radius = 1.6 * k; b.damage = 45 * k; }
		else if (c.fill == "heat") { b.radius = 0.45 * k; b.damage = 70 * k; b.pierce = 0.9; }
		else { b.radius = 0.9 * k; b.damage = 60 * k; }
		return b;
	}
	public static double spentCaseMass(Cartridge c) {
		const double brass = 0.0085, plastic = 0.00095;  // g per mm^3
		if (c.burnsAway()) return 0;
		if (c.kind == "shotshell") {  // a thin brass head with a thick base wad, and a plastic hull
			double hl = clamp(c.headLen, 0.0, c.caseLen);
			double head = 3.14159 * c.baseDia * hl * 0.3 * brass + 3.14159 * c.headDia() * c.headDia() / 4 * 1.5 * brass;
			return head + 3.14159 * c.baseDia * c.caseLen * 0.6 * plastic + 1.0;  // + the base wad
		}
		double wall = 3.14159 * c.baseDia * c.caseLen * 0.35 * brass, head2 = 3.14159 * c.headDia() * c.headDia() / 4 * 3 * brass;
		if (c.kind == "rimfire") head2 *= 0.4;  // thin, folded head
		return wall + head2;
	}
	public static double cartridgeMass(Cartridge c) {
		if (c.burnsAway()) {  // the block of propellant (or the powder in its paper, or down the bore)
			double r = c.baseDia / 2;
			return c.payloadMass() + 3.14159 * r * r * c.caseLen * (c.kind == "caseless" ? 0.0012 : 0.0009);
		}
		if (c.kind == "shotshell") return c.payloadMass() + spentCaseMass(c) + 2.0 /* wad and powder */;
		return c.payloadMass() + spentCaseMass(c);
	}

	// (C++ returns a const reference to one list made on first use: callers copy what they take from it)
	public static List<Cartridge> cartridgePresets() {
		if (L.presets == null) L.presets = L.makePresets();
		return L.presets;
	}
	public static string cartridgeFileText(Cartridge c) {
		Json j = cartToJson(c);
		j["gunsmithCartridge"] = 1;
		return j.dump(2);
	}
	public static string cartridgeShareCode(Cartridge c) => L.CODE_PREFIX + L.b64enc(cartToJson(c).dump());
	public static bool cartridgeFromText(string text, ref Cartridge @out) {
		string t = text ?? "";
		int s0 = 0, s1 = t.Length;
		while (s0 < s1 && L.isspace(t[s0])) s0++;
		while (s1 > s0 && L.isspace(t[s1 - 1])) s1--;
		t = t.Substring(s0, s1 - s0);
		string body = t;
		int at = find(t, L.CODE_PREFIX);
		if (at != -1 && !L.b64dec(substr(t, at + L.CODE_PREFIX.Length), out body)) return false;
		Json j = Json.parse(body, false);
		if (j.is_discarded() || !j.is_object() || !j.contains("caseLen") || !j.contains("bulletDia")) return false;
		@out = cartFromJson(j);
		return true;
	}

	public static void setUserCartridgesDir(string dir) {
		L.gCartsDir = dir;
		if (files == null) return;   // (no file access set up: nothing to move)
		files.makeDirs(dir);
		if (files.exists("cartridges.json")) {   // the old list: each one into its own file, then the list is retired
			foreach (var c in L.readCartList("cartridges.json")) {
				string p = L.pathJoin(dir, L.cartFileName(c.name) + ".json");
				if (!files.exists(p)) files.write(p, cartridgeFileText(c));
			}
			files.rename("cartridges.json", "cartridges.json.moved");
		}
	}
	public static List<Cartridge> loadUserCartridges() {
		if (empty(L.gCartsDir)) return L.readCartList("cartridges.json");
		var @out = new List<Cartridge>();
		foreach (var name in L.jsonFiles(L.gCartsDir)) {
			string text = files.read(L.pathJoin(L.gCartsDir, name)) ?? "";
			var c = new Cartridge();
			if (cartridgeFromText(text, ref c)) @out.Add(c);
		}
		// (std::sort: a stable sort here, so two cartridges with the same name keep the folder's order)
		L.stableSort(@out, (a, b) => strcmp(a.name, b.name) < 0);
		return @out;
	}
	public static bool saveUserCartridges(List<Cartridge> list) {
		if (empty(L.gCartsDir)) {
			Json j = Json.array();
			foreach (var c in list) j.push_back(cartToJson(c));
			if (files == null) return false;
			return files.write("cartridges.json", j.dump(2));
		}
		// each cartridge its own file; a cartridge file whose cartridge isn't in the list any more is removed
		if (files == null) return false;
		files.makeDirs(L.gCartsDir);
		bool ok = true;
		var keep = new List<string>();
		foreach (var c in list) {
			string fname = L.cartFileName(c.name) + ".json";
			string p = L.pathJoin(L.gCartsDir, fname);
			if (!files.write(p, cartridgeFileText(c))) ok = false;
			keep.Add(fname);
		}
		foreach (var name in L.jsonFiles(L.gCartsDir)) {
			if (keep.Contains(name)) continue;
			string path = L.pathJoin(L.gCartsDir, name);
			string text = files.read(path) ?? "";
			var c = new Cartridge();
			if (cartridgeFromText(text, ref c)) files.remove(path);
		}
		return ok;
	}
	// ---------------------------------------------------------------- barrels
	public static bool barrelEnds(BodyDef b, ref V2 rear, ref V2 muzzle) {
		if (!b.barrel.on || b.pts.Count < 3) return false;
		carve.RoundAxis ax = carve.roundAxis(b);
		double u0 = 1e9, u1 = -1e9;
		foreach (var p in outlineOf(b)) { double u = (p.x - ax.o.x) * ax.dir.x + (p.y - ax.o.y) * ax.dir.y; u0 = min(u0, u); u1 = max(u1, u); }
		V2 a = new V2(ax.o.x + ax.dir.x * u0, ax.o.y + ax.dir.y * u0), c = new V2(ax.o.x + ax.dir.x * u1, ax.o.y + ax.dir.y * u1);
		if (b.barrel.muzzleEnd > 0) { rear = a; muzzle = c; } else { rear = c; muzzle = a; }
		return true;
	}
	public static int barrelCount(Design d) { int n = 0; foreach (var b in d.bodies) if (b.barrel.on) n++; return n; }
	public static void syncBarrels(Design d) {
		var bs = new List<BodyDef>();
		foreach (var b in d.bodies) if (b.barrel.on) bs.Add(b);
		if (bs.Count == 0) return;
		BreechDef br = d.breech;
		if (!br.on) { br = d.breech = new BreechDef(); br.on = true; br.physicalFeed = true; br.feedMode = "single"; }
		V2 rear = new V2(), muz = new V2();
		// (0.10.2) a barrel loaded from the muzzle: its breech plug's face is the breech face, the plug is its own breech (it
		// never opens), and its load is worked out from the bore, the powder and the ball (core/muzzle.cpp)
		void ends(BodyDef b, ref V2 r, ref V2 m) { if (b.barrel.muzzle()) muzzle.boreEnds(b, ref r, ref m); else barrelEnds(b, ref r, ref m); }
		Cartridge cartOf(BodyDef b) => b.barrel.muzzle() ? muzzle.loadOf(b) : b.barrel.cart.Clone();
		ends(bs[0], ref rear, ref muz);
		br.chamber = bs[0].id; br.face = rear; br.hasFace = true; br.muzzle = muz; br.hasMuzzle = true;
		if (bs[0].barrel.muzzle()) { br.breech = bs[0].id; br.feedMode = "single"; br.physicalFeed = false; }
		else if (br.breech == bs[0].id && !openBack(br)) { br.breech = ""; br.physicalFeed = true; }   // (made back into a breech-loading barrel)
		br.cart = cartOf(bs[0]); br.cartImpulse = true; applyCartridge(br);
		var more = new List<ChamberDef>();
		for (int k = 1; k < bs.Count; k++) {
			var c = new ChamberDef();
			foreach (var o in br.more) if (o.chamber == bs[k].id) c = o.Clone();   // keep what was set for it (its breech part, loaded)
			if (empty(c.breech)) c.breech = br.breech;
			if (bs[k].barrel.muzzle()) c.breech = bs[k].id;
			ends(bs[k], ref rear, ref muz);
			c.chamber = bs[k].id; c.face = rear; c.muzzle = muz; c.hasMuzzle = true;
			c.ownCart = true; c.cart = cartOf(bs[k]);
			more.Add(c);
		}
		br.more = more;
	}
	// ---- (0.10.14) barrel kinds, refitting, names from what parts do
	public static string barrelKindName(int k) => L.BARREL_KIND_NAMES[clamp(k, 0, 3)];
	public static int barrelKindOf(BarrelDef b) {
		if (b.muzzle()) return b.rifled ? BK_RIFLED_MUSKET : BK_MUSKET;
		return b.rifled ? BK_RIFLED : BK_SMOOTH;
	}
	public static Cartridge barrelProfileCart(BarrelDef b) {
		Cartridge c = b.cart.Clone();
		if (b.muzzle()) { c.baseDia = c.rimDia = c.shoulderDia = b.bore + 4; c.bulletDia = b.bore; c.caseLen = 40; }   // (a thick breech end, like a musket's flats)
		return c;
	}
	public static string ownFinishColour(string t) {
		if (t == "builtin:stained_wood") return "#e14805";   // (tools/make_tintable.py: the originals' average, over the grey's)
		if (t == "builtin:blued_steel") return "#4b4f58";
		return "";
	}
	public static BodyDef makeBarrelPart(V2 rear, V2 muzzle, Cartridge cartIn, int kind) {
		var b = new BodyDef();
		double dx = muzzle.x - rear.x, dy = muzzle.y - rear.y;
		double ang = Math.Atan2(dy, dx) * 180 / PI;
		bool level = Math.Abs(ang) < 3 || Math.Abs(Math.Abs(ang) - 180) < 3;
		if (level) { dy = 0; muzzle.y = rear.y; }
		b.layer = "ABC"; b.@fixed = true; b.color = "#3f4654"; b.round = true; b.roundAxis = level ? 0 : 2;
		b.barrel.on = true; b.barrel.cart = cartIn.Clone(); b.barrel.weighed = true;
		b.barrel.rifled = cartIn.kind != "shotshell";   // shot goes down a smooth bore; bullets, a rifled one
		if (kind == BK_RIFLED) b.barrel.rifled = true;
		if (kind == BK_SMOOTH) b.barrel.rifled = false;
		if (kind == BK_MUSKET || kind == BK_RIFLED_MUSKET) {
			b.barrel.kind = "muzzle";
			b.barrel.rifled = kind == BK_RIFLED_MUSKET;
			b.barrel.bore = b.barrel.rifled ? L.RIFLED_MUSKET_BORE : L.MUSKET_BORE;
			if (b.barrel.rifled) { b.barrel.shot = "minie"; b.barrel.twist = 72 * 25.4; b.barrel.grooves = 3; }   // (a Minie ball down a slow twist)
		}
		L.barrelOutline(b, rear, muzzle, barrelProfileCart(b.barrel));
		fixShape(b);
		carve.RoundAxis ax = carve.roundAxis(b);
		b.barrel.muzzleEnd = dx * ax.dir.x + dy * ax.dir.y >= 0 ? 1 : -1;
		return b;
	}
	public static bool refitBarrel(BodyDef b, BarrelDef before) {
		if (!b.barrel.on || b.pts.Count < 3 || b.mesh.v.Count != 0) return false;
		BodyDef old = b.Clone(); old.barrel = before.Clone();
		V2 r = new V2(), m = new V2();
		if (!barrelEnds(old, ref r, ref m)) return false;
		Cartridge oc = barrelProfileCart(before), nc = barrelProfileCart(b.barrel);
		{   // the outline the Barrel tool drew for the old one: drawn again for the new one
			BodyDef was = b.Clone(); L.barrelOutline(was, r, m, oc);
			bool same = was.pts.Count == b.pts.Count;
			for (int i = 0; same && i < b.pts.Count; i++) same = Math.Abs(was.pts[i].x - b.pts[i].x) < 0.05 && Math.Abs(was.pts[i].y - b.pts[i].y) < 0.05;
			for (int i = 0; same && i < b.rad.Count; i++) same = b.rad[i] < 0.01 && (i >= b.bulge.Count || Math.Abs(b.bulge[i]) < 0.01);
			if (same) {
				if (Math.Abs(oc.headDia() - nc.headDia()) < 1e-6 && Math.Abs(oc.bulletDia - nc.bulletDia) < 1e-6 && Math.Abs(oc.caseLen - nc.caseLen) < 1e-6) return false;
				L.barrelOutline(b, r, m, nc);
				return true;
			}
		}
		// a shape of the player's own: only thickened where the chamber or the bore would come through its wall
		carve.RoundAxis ax = carve.roundAxis(b);
		V2 u = new V2(m.x - r.x, m.y - r.y);
		double Lu = hypot(u.x, u.y);
		if (Lu < 1e-6) return false;
		u = new V2(u.x / Lu, u.y / Lu);
		const double WALL = 1.2;
		bool ml = b.barrel.muzzle();
		double chamberR = max(nc.baseDia, nc.shoulderDia) / 2 + 0.2, boreR = (ml ? b.barrel.bore : nc.bulletDia) / 2, deep = ml ? 0 : nc.caseLen;
		bool moved = false;
		double most = 0;
		for (int i = 0; i < b.pts.Count; i++) {
			V2 p = b.pts[i];
			double s = (p.x - r.x) * u.x + (p.y - r.y) * u.y;
			double v = ax.dir.x * (p.y - ax.o.y) - ax.dir.y * (p.x - ax.o.x);
			double need = (s < deep + 1 ? chamberR : boreR) + WALL;
			most = max(most, need);
			if (Math.Abs(v) >= need || Math.Abs(v) < 1e-6) continue;
			double k = (need - Math.Abs(v)) * (v > 0 ? 1 : -1);
			p.x += -ax.dir.y * k; p.y += ax.dir.x * k;
			b.pts[i] = p;
			moved = true;
		}
		if (b.thick < 2 * most) { b.thick = 2 * most; moved = true; }
		return moved;
	}
	public static void setBarrelKind(BodyDef b, int kind) {
		if (!b.barrel.on || barrelKindOf(b.barrel) == kind) return;
		BarrelDef before = b.barrel.Clone();
		BarrelDef R = b.barrel;
		bool ml = kind == BK_MUSKET || kind == BK_RIFLED_MUSKET;
		if (ml && !R.muzzle()) {   // to a musket: the bore it had (a cartridge barrel's), or the usual for that kind of musket
			R.kind = "muzzle";
			R.bore = round(R.cart.bulletDia * 100) / 100;
			if (R.bore < 7) R.bore = kind == BK_RIFLED_MUSKET ? L.RIFLED_MUSKET_BORE : L.MUSKET_BORE;
		}
		if (!ml) R.kind = "";
		R.rifled = kind == BK_RIFLED || kind == BK_RIFLED_MUSKET;
		if (kind == BK_RIFLED_MUSKET && R.shot == "ball" && !before.rifled) R.shot = "minie";
		if (kind == BK_MUSKET && R.shot == "minie") R.shot = "ball";
		refitBarrel(b, before);
	}
	public static bool defaultPartName(string n) {
		if (empty(n)) return true;
		if (!startsWith(n, "Part ") || n.Length < 6) return false;
		int i = 5;
		while (i < n.Length && n[i] >= '0' && n[i] <= '9') i++;   // (std::isdigit: ASCII digits only)
		return i > 5 && (i == n.Length || substr(n, i) == " copy");
	}
	public static List<string> cartsClosedBy(Design d, string part) {
		var @out = new List<string>();
		if (!d.breech.on || empty(part)) return @out;
		void add(string n) { if (!@out.Contains(n)) @out.Add(n); }
		string nameOf(string chamber, Cartridge c) {
			int i = d.bodyIndex(chamber);
			if (i >= 0 && d.bodies[i].barrel.muzzle()) return muzzle.caliberName(d.bodies[i].barrel.bore) + " ball";
			return c.name;
		}
		if (d.breech.breech == part) add(nameOf(d.breech.chamber, d.breech.cart));
		foreach (var c in d.breech.more) if (c.breech == part) add(nameOf(c.chamber, c.ownCart ? c.cart : d.breech.cart));
		return @out;
	}
	public static string roleName(Design d, BodyDef b) {
		string join(List<string> v) { string s = ""; foreach (var x in v) s += (empty(s) ? "" : ", ") + x; return s; }
		if (b.barrel.on) {
			int n = 0;
			foreach (var o in d.bodies) { if (ReferenceEquals(o, b)) break; if (o.barrel.on) n++; }
			string what = b.barrel.muzzle() ? muzzle.caliberName(b.barrel.bore) + (b.barrel.rifled ? " rifled musket" : " musket")
			                                : b.barrel.cart.name + (!b.barrel.rifled && b.barrel.cart.kind != "shotshell" ? ", smoothbore" : "");
			return (n != 0 ? "Barrel " + toStr(n + 1) : "Barrel") + " (" + what + ")";
		}
		if (b.magazine && d.breech.on)
			return (b.magFixed ? "Built-in magazine" : "Magazine") + " (" + toStr(b.magCap) + " rounds, " + d.breech.cart.name + ")";
		List<string> cs = cartsClosedBy(d, b.id);
		if (cs.Count != 0) return (b.@fixed && !b.bolt ? "Breech block" : "Bolt") + " (" + join(cs) + ")";
		if (b.bolt) return "Bolt";
		return "";
	}
	public static void autoNameParts(Design d) {
		var taken = newSet();
		foreach (var b in d.bodies) if (!b.nameAuto && !defaultPartName(b.name)) taken.Add(b.name);
		for (int i = 0; i < d.bodies.Count; i++) {
			BodyDef b = d.bodies[i];
			if (!b.nameAuto && !defaultPartName(b.name)) continue;
			string r = roleName(d, b);
			if (empty(r)) {   // it no longer does that job: back to a plain name
				if (b.nameAuto) { b.name = "Part " + toStr(i + 1); b.nameAuto = false; }
				continue;
			}
			string n = r;
			for (int k = 2; taken.Contains(n); k++) n = r + " " + toStr(k);
			taken.Add(n);
			b.name = n; b.nameAuto = true;
		}
	}
	public static void applyCartridge(BreechDef b) {
		b.roundLen = b.cart.oal;
		b.roundDia = b.cart.headDia();
		if (b.cartImpulse) b.impulse = round(max(0.0, ventShot(b.cart, b.venturi).push) * 100) / 100;   // (a vent: what's left)
	}
}

file static class L {
	// ---- cartridges
	public static Cartridge mk(string n, double caseLen, double rim, double rimT, double @base, double shDia, double shAt, double neck,
	                           double bullet, double oal, double nose, double mass, double vel, bool rimmed) {
		var c = new Cartridge();
		c.name = n; c.caseLen = caseLen; c.rimDia = rim; c.rimThick = rimT; c.baseDia = @base; c.shoulderDia = shDia; c.shoulderAt = shAt;
		c.neckDia = neck; c.bulletDia = bullet; c.oal = oal; c.noseLen = nose; c.bulletMass = mass; c.velocity = vel; c.rimmed = rimmed;
		return c;
	}
	public static readonly string[] NOSE_IDS = { "auto", "spitzer", "round", "flat", "hollow", "wadcutter", "semiwad", "ball", "custom" };
	public static readonly string[] KIND_IDS = { "centerfire", "rimfire", "shotshell", "caseless", "paper", "recoilless", "rocket" };
	public static readonly string[] FILL_IDS = { "", "he", "frag", "heat" };

	// ---- how it's held
	// the aiming eye on the sight line (only its distance back is the hold's)
	public static void eyeOnSights(Design d, BodyHold o) {
		if (!d.sights.on || !d.sights.eyeOn) return;
		o.eye = sightPointAtX(d.sights, o.eye.x);
		o.eyeZ = d.sights.z;
	}

	// ---- the built-in cartridges (made once, on first use)
	public static List<Cartridge> presets;
	public static List<Cartridge> makePresets() {
		// (each takes the fresh cartridge mk made and changes it: C++ took them by value, so nothing else saw it)
		Cartridge shaped(Cartridge c, string nose, double tail = 0) { c.nose = nose; c.tailLen = tail; return c; }
		Cartridge kinded(Cartridge c, string kind) { c.kind = kind; return c; }
		Cartridge heavy(Cartridge c, string fill, double grams) { c.fill = fill; c.fillGrams = grams; return c; }
		// 12 gauge, 2 3/4 inch: about 63.5 mm long once crimped, bore 18.5 mm
		Cartridge shell(string n, uint col, double shotDia, int count, double vel, double slug = 0) {
			Cartridge c = mk(n, 63.5, 22.80, 1.50, 20.60, 20.60, 63.5, 20.60, 18.50, 63.5, 0, slug, vel, true);
			c.kind = "shotshell"; c.shotDia = shotDia; c.projectiles = count; c.hullColor = col; c.headLen = shotDia > 0 && shotDia < 4 ? 8 : 15;
			return c;
		}
		Cartridge c40() { Cartridge c = heavy(shaped(mk("40mm grenade", 46.0, 43.0, 2.5, 41.5, 41.5, 46.0, 41.5, 40.0, 103.0, 24.0, 180.0, 76, true), "round"), "he", 32);
		                  c.armAt = 15; c.bodyColor = 0x7A8A3AFFu; return c; }
		Cartridge c75() { Cartridge c = heavy(shaped(mk("75mm field gun HE", 350.0, 101.0, 4.0, 90.0, 90.0, 350.0, 78.0, 75.0, 670.0, 120.0, 6200.0, 500, true), "spitzer"), "he", 650);
		                  c.bodyColor = 0x5D6340FFu; return c; }
		Cartridge c37() { Cartridge c = heavy(shaped(mk("37mm solid shot", 145.0, 50.0, 3.0, 46.0, 46.0, 145.0, 38.0, 37.0, 230.0, 40.0, 870.0, 880, true), "spitzer"), "", 0);
		                  c.tracer = true; return c; }
		Cartridge c84() { Cartridge c = heavy(shaped(mk("84mm recoilless HE", 170.0, 92.0, 0.0, 90.0, 90.0, 170.0, 86.0, 84.0, 450.0, 110.0, 3100.0, 240, false), "round"), "he", 520);
		                  c.kind = "recoilless"; c.armAt = 20; c.bodyColor = 0x5D6340FFu; return c; }
		Cartridge c57() { Cartridge c = heavy(shaped(mk("57mm recoilless HEAT", 160.0, 64.0, 0.0, 62.0, 62.0, 160.0, 58.0, 57.0, 380.0, 90.0, 1250.0, 370, false), "spitzer"), "heat", 260);
		                  c.kind = "recoilless"; c.armAt = 15; c.bodyColor = 0x2E3A2EFFu; return c; }
		Cartridge c66() { Cartridge c = heavy(shaped(mk("66mm rocket HEAT", 480.0, 66.0, 0.0, 66.0, 66.0, 480.0, 66.0, 66.0, 650.0, 130.0, 1000.0, 145, false), "spitzer"), "heat", 300);
		                  c.kind = "rocket"; c.motorGrams = 110; c.motorBurn = 0.6; c.motorDelay = 0.05; c.fins = 6; c.armAt = 10; c.bodyColor = 0x4A5236FFu; return c; }
		Cartridge c70() { Cartridge c = heavy(shaped(mk("70mm rocket HE", 1060.0, 70.0, 0.0, 70.0, 70.0, 1060.0, 70.0, 70.0, 1400.0, 180.0, 10400.0, 45, false), "spitzer"), "he", 1050);
		                  c.kind = "rocket"; c.motorGrams = 2700; c.motorBurn = 1.1; c.motorIsp = 190; c.fins = 4; c.finSpan = 180; c.armAt = 100; c.bodyColor = 0x6B6E4AFFu; return c; }
		Cartridge c18() { Cartridge c = heavy(shaped(mk("18mm hobby rocket", 70.0, 18.0, 0.0, 18.0, 18.0, 70.0, 18.0, 18.0, 150.0, 45.0, 40.0, 8, false), "spitzer"), "", 0);
		                  c.kind = "rocket"; c.motorGrams = 12; c.motorBurn = 1.2; c.motorIsp = 80; c.fins = 3; c.finSpan = 60; c.finChord = 40; c.bodyColor = 0xE04030FFu; return c; }
		return new List<Cartridge> {
			shaped(mk("9x19mm", 19.15, 9.96, 1.27, 9.93, 9.65, 19.15, 9.65, 9.01, 29.69, 7.5, 7.45, 360, false), "round"),
			shaped(mk(".380 ACP", 17.30, 9.50, 1.10, 9.50, 9.50, 17.30, 9.50, 9.02, 25.00, 6.0, 6.15, 290, false), "round"),
			shaped(mk(".45 ACP", 22.80, 12.19, 1.24, 12.09, 12.01, 22.80, 12.01, 11.48, 32.40, 8.5, 14.90, 255, false), "round"),
			shaped(mk("5.56x45mm", 44.70, 9.60, 1.14, 9.58, 9.00, 36.50, 6.43, 5.70, 57.40, 14.0, 4.00, 940, false), "spitzer"),
			shaped(mk("7.62x39mm", 38.70, 11.35, 1.50, 11.35, 10.07, 30.50, 8.60, 7.92, 56.00, 14.0, 7.90, 730, false), "spitzer", 3.0),
			shaped(mk("7.62x54mmR", 53.72, 14.48, 1.60, 12.37, 11.61, 45.00, 8.53, 7.92, 77.16, 18.0, 9.60, 830, true), "spitzer", 3.0),
			kinded(shaped(mk(".41 Short", 11.70, 11.20, 1.00, 10.40, 10.40, 11.70, 10.40, 10.40, 23.40, 6.0, 8.40, 130, true), "round"), "rimfire"),
			kinded(shaped(mk(".22 LR", 15.57, 6.98, 1.04, 5.74, 5.74, 15.57, 5.74, 5.70, 25.40, 6.0, 2.59, 370, true), "round"), "rimfire"),
			shell("12 gauge 00 buck", 0xB0302AFFu, 8.38, 9, 400),
			shell("12 gauge slug", 0x2F7A3AFFu, 0, 1, 480, 28.35),
			shell("12 gauge birdshot", 0xC9A227FFu, 2.41, 380, 370),
			shaped(mk(".38 Special", 29.30, 11.20, 1.40, 9.60, 9.60, 29.30, 9.60, 9.07, 39.40, 7.0, 10.20, 270, true), "round"),
			kinded(shaped(mk("6mm caseless", 26.0, 9.50, 0.0, 9.50, 9.50, 26.0, 9.50, 6.00, 36.0, 10.0, 5.0, 880, false), "spitzer"), "caseless"),
			// (0.10.2) a paper cartridge for a breech-loader: a linen-paper tube of powder with the bullet tied in front
			kinded(shaped(mk(".52 paper", 38.0, 13.60, 0.0, 13.60, 13.60, 38.0, 13.60, 13.40, 60.0, 11.0, 30.8, 370, false), "round"), "paper"),
			// (0.10.17) bigger weapons: cannon shells, a grenade, recoilless rounds and rockets (typical figures, rounded)
			heavy(shaped(mk(".50 BMG", 99.0, 20.40, 2.00, 20.40, 18.80, 77.0, 14.20, 12.95, 138.0, 30.0, 42.0, 890, false), "spitzer", 6.0), "", 0),
			heavy(shaped(mk("20x102mm HE", 102.0, 29.95, 2.00, 29.60, 27.30, 80.0, 21.80, 20.00, 168.0, 32.0, 100.0, 1030, false), "spitzer"), "he", 10),
			heavy(shaped(mk("30mm cannon HE", 165.0, 42.0, 2.5, 41.5, 37.0, 128.0, 31.5, 30.0, 290.0, 60.0, 390.0, 1080, false), "spitzer"), "he", 49),
			c40(),
			c75(),
			c37(),
			c84(),
			c57(),
			c66(),
			c70(),
			c18(),
		};
	}

	// ---- sharing (base64 share codes)
	public const string B64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
	// (C++ works on the text's bytes: here the UTF-8 bytes of the string, as the C++ string holds)
	public static string b64enc(string @in) {
		var @out = new StringBuilder();
		int val = 0, bits = -6;
		foreach (byte ch in Encoding.UTF8.GetBytes(@in)) {
			val = (val << 8) + ch; bits += 8;
			while (bits >= 0) { @out.Append(B64[(val >> bits) & 0x3F]); bits -= 6; }
		}
		if (bits > -6) @out.Append(B64[((val << 8) >> (bits + 8)) & 0x3F]);
		while (@out.Length % 4 != 0) @out.Append('=');
		return @out.ToString();
	}
	public static bool b64dec(string @in, out string res) {
		var bytes = new List<byte>();
		int val = 0, bits = -8;
		foreach (char ch in @in) {   // (base64 is plain ASCII: any other character fails here as its bytes do in C++)
			if (ch == '=') break;
			if (isspace(ch)) continue;
			int p = ch == 0 ? -1 : B64.IndexOf(ch);
			if (p < 0) { res = Encoding.UTF8.GetString(bytes.ToArray()); return false; }
			val = (val << 6) + p; bits += 6;
			if (bits >= 0) { bytes.Add((byte)((val >> bits) & 0xFF)); bits -= 8; }
		}
		res = Encoding.UTF8.GetString(bytes.ToArray());
		return bytes.Count != 0;
	}
	public const string CODE_PREFIX = "GS3D-CART1:";
	// std::isspace in the "C" locale
	public static bool isspace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';

	// ---- your cartridges' folder
	public static string gCartsDir = "";   // "": the old cartridges.json list next to the program
	public static List<Cartridge> readCartList(string path) {
		var @out = new List<Cartridge>();
		string text = files?.read(path);
		if (text == null) return @out;
		try {
			Json j = Json.parse(text);
			if (j.is_array()) foreach (var c in j) @out.Add(cartFromJson(c));
		} catch (Exception) { }
		return @out;
	}
	public static string cartFileName(string name) {
		var o = new StringBuilder();
		foreach (char ch in name) o.Append(("<>:\"/\\|?*".IndexOf(ch) >= 0 || ch < 32) ? '-' : ch);
		while (o.Length != 0 && (o[o.Length - 1] == ' ' || o[o.Length - 1] == '.')) o.Length--;
		return o.Length == 0 ? "Cartridge" : o.ToString();
	}
	// fs::path(dir) / name
	public static string pathJoin(string dir, string name) => empty(dir) ? name : endsWith(dir, "/") ? dir + name : dir + "/" + name;
	// the regular files in dir whose extension is ".json" (a file called just ".json" has none, as std::filesystem says)
	public static List<string> jsonFiles(string dir) {
		var r = new List<string>();
		var l = files?.list(dir, ".json");
		if (l == null) return r;
		foreach (var n in l) if (endsWith(n, ".json") && n != ".json") r.Add(n);
		return r;
	}
	// a stable sort by `less` (libstdc++'s std::sort is an insertion sort, so stable, up to 16 items)
	public static void stableSort<T>(List<T> a, Func<T, T, bool> less) {
		for (int i = 1; i < a.Count; i++) {
			T v = a[i]; int k = i;
			while (k > 0 && less(v, a[k - 1])) { a[k] = a[k - 1]; k--; }
			a[k] = v;
		}
	}

	// ---- barrels
	public static readonly string[] BARREL_KIND_NAMES = { "Rifled, bored through", "Smoothbore, bored through", "Smoothbore musket", "Rifled musket" };
	public const double MUSKET_BORE = 17.53, RIFLED_MUSKET_BORE = 14.73;   // .69 (a smoothbore musket), .58 (a rifled musket)
	public static void barrelOutline(BodyDef b, V2 rear, V2 muzzle, Cartridge cart) {   // thick over the chamber, slimmer beyond
		double dx = muzzle.x - rear.x, dy = muzzle.y - rear.y, Ln = hypot(dx, dy);
		if (Ln < 1e-6) return;
		V2 u = new V2(dx / Ln, dy / Ln), n = new V2(-u.y, u.x);
		double rc = cart.headDia() / 2 + 4, rm = min(rc, max(cart.bulletDia / 2 + 3.5, rc * 0.55)), lc = cart.caseLen + 8;
		V2 at(double s, double r) => new V2(rear.x + u.x * s + n.x * r, rear.y + u.y * s + n.y * r);
		if (Ln > lc + 20) b.pts = new List<V2> { at(0, rc), at(lc, rc), at(lc + 15, rm), at(Ln, rm), at(Ln, -rm), at(lc + 15, -rm), at(lc, -rc), at(0, -rc) };
		else b.pts = new List<V2> { at(0, rc), at(Ln, rc), at(Ln, -rc), at(0, -rc) };
		assign(b.rad, b.pts.Count, 0.0); assign(b.bulge, b.pts.Count, 0.0);
		b.thick = 2 * rc;
	}
	// vector::assign(n, v): the same list, its contents replaced
	public static void assign<T>(List<T> l, int n, T v) { l.Clear(); for (int i = 0; i < n; i++) l.Add(v); }
}
