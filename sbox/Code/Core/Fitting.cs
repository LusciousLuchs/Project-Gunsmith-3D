// Gunsmith3D - Fitting attachments (see fitting.hpp).
// (fitting.cpp)
using static PolyGun.fit;

namespace PolyGun;

public static partial class fit {

	public partial record class Xf {
		public P3 dir(P3 v) { return new P3(R[0][0] * v.x + R[0][1] * v.y + R[0][2] * v.z, R[1][0] * v.x + R[1][1] * v.y + R[1][2] * v.z, R[2][0] * v.x + R[2][1] * v.y + R[2][2] * v.z); }
		public P3 apply(P3 p, P3 spot) { return L.add(O, dir(L.sub(p, spot))); }
		public P3 unapply(P3 g, P3 spot) {
			P3 d = L.sub(g, O);
			return L.add(spot, new P3(R[0][0] * d.x + R[1][0] * d.y + R[2][0] * d.z, R[0][1] * d.x + R[1][1] * d.y + R[2][1] * d.z, R[0][2] * d.x + R[1][2] * d.y + R[2][2] * d.z));
		}
	}

	public partial record class Site {
		public string key() {
			string o = owner < 0 ? "g" : "a" + toStr(owner);
			if (mag) return o + ":mag:" + part;
			return o + (rail ? ":rail:" + part : ":pt:" + part + ":" + toStr(index));
		}
	}

	public static bool kindsMatch(string a, string b) {
		string norm(string s) {
			while (s.Length > 0 && s[s.Length - 1] == ' ') s = s.Substring(0, s.Length - 1);
			int i = 0; while (i < s.Length && s[i] == ' ') i++;
			s = s.Substring(i);
			var cs = s.ToCharArray();
			for (int k = 0; k < cs.Length; k++) if (cs[k] >= 'A' && cs[k] <= 'Z') cs[k] = (char)(cs[k] + ('a' - 'A'));   // (std::tolower, C locale)
			return new string(cs);
		}
		return norm(a) == norm(b);
	}

	public static List<Site> sites(Design gun, List<Item> items) {
		var @out = new List<Site>();
		L.addSites(gun, -1, null, new P3(), @out);
		{
			int mi = gunMagazine(gun);
			if (mi >= 0) {   // the magazine: at its top round, pointing down its length
				BodyDef b = gun.bodies[mi];
				V2 mid = new V2(), fwd = new V2();
				if (magMouth(gun, b, ref mid, ref fwd)) {
					Site s = new Site(); s.mag = true; s.type = "Magazine"; s.part = b.id;
					s.at = new P3(mid.x, mid.y, b.z); s.along = new P3(fwd.x, fwd.y, 0);
					s.@out = new P3(-fwd.y, fwd.x, 0);
					if (s.@out.y < 0) s.@out = L.mul(s.@out, -1);
					@out.Add(s);
				}
			}
		}
		for (int k = 0; k < items.Count; k++)
			if (items[k].att.attach.job == "adapter") L.addSites(items[k].att, k, items[k].xf, items[k].spot(), @out);
		return @out;
	}

	public static double snapAlong(Site s, double along) {
		if (!s.rail || s.slots.Count == 0) return clamp(along, 0.0, s.length);
		double best = s.slots[0];
		foreach (double v in s.slots) if (Math.Abs(v - along) < Math.Abs(best - along)) best = v;
		return best;
	}

	public static Xf place(Design att, Site s, double along) {
		if (s.mag || att.attach.job == "magazine") {   // a magazine: moved so its top round is where the gun's is
			Xf x = new Xf(); P3 m = new P3(), sp = new P3(att.attach.at.x, att.attach.at.y, att.attach.atZ);
			L.attMouth(att, ref m);
			x.O = L.add(L.sub(s.at, m), sp);
			return x;
		}
		{
			// the attachment's side that meets the mount faces into it, and its forward lies along the rail (or the point's
			// forward); for one meeting it with an end (a muzzle device), its up lies along the point's forward instead
			string face = att.attach.face;
			P3 m, aux, M = L.mul(s.@out, -1), T;
			if (face == "rear") { m = new P3(-1, 0, 0); aux = new P3(0, -1, 0); }
			else if (face == "front") { m = new P3(1, 0, 0); aux = new P3(0, -1, 0); }
			else if (face == "top") { m = new P3(0, -1, 0); aux = new P3(1, 0, 0); }
			else { m = new P3(0, 1, 0); aux = new P3(1, 0, 0); }
			T = s.along;
			if (face == "rear" || face == "front") {   // up: the gun's up laid flat across the point (else its forward)
				P3 u = L.sub(new P3(0, -1, 0), L.mul(M, -M.y));
				if (L.dot(u, u) < 1e-6) u = L.sub(new P3(1, 0, 0), L.mul(M, M.x));
				T = L.unit(u);
			}
			T = L.unit(L.sub(T, L.mul(M, L.dot(T, M))));   // square to the mount's direction
			P3 c1 = L.cross(m, aux), c2 = L.cross(M, T);
			Xf x = new Xf();
			// R = [M T c2] [m aux c1]^T: takes m to M, aux to T
			P3[] A = { M, T, c2 }, B = { m, aux, c1 };
			for (int r = 0; r < 3; r++)
				for (int c = 0; c < 3; c++) {
					double v = 0;
					for (int k = 0; k < 3; k++) {
						double a = r == 0 ? A[k].x : r == 1 ? A[k].y : A[k].z;
						double b = c == 0 ? B[k].x : c == 1 ? B[k].y : B[k].z;
						v += a * b;
					}
					x.R[r][c] = Math.Abs(v) < 1e-12 ? 0 : v;
				}
			x.O = s.rail ? L.add(s.at, L.mul(s.along, along)) : s.at;
			return x;
		}
	}

	// ---------------------------------------------------------------- will it go there?
	public static string check(Design gun, List<Item> items, Design att, Site s, double along, int skipItem = -1) {
		AttachDef a = att.attach;
		if (s.mag || a.job == "magazine") {
			if (!s.mag) return "It's a magazine: it goes in the gun's magazine well";
			if (a.job != "magazine") return "Only a magazine goes here";
			P3 m = new P3();
			BodyDef am = null;
			foreach (var b in att.bodies) if (b.magazine && !b.magFixed) { am = b; break; }
			if (am == null || !L.attMouth(att, ref m)) return "It has no magazine part in it";
			Cartridge c = gun.breech.cart, e = att.breech.cart;
			if (Math.Abs(c.headDia() - e.headDia()) > 0.4 || Math.Abs(c.oal - e.oal) > 2.5)
				return "It's made for " + e.name + "; this gun takes " + c.name;
			V2 mid = new V2(), fwd = new V2();
			if (!magMouth(att, am, ref mid, ref fwd)) return "It has no magazine part in it";
			double ang = Math.Abs(Math.IEEERemainder((Math.Atan2(fwd.y, fwd.x) - Math.Atan2(s.along.y, s.along.x)) * 180 / 3.14159265358979, 360.0));
			if (ang > 4) return "Its rounds lie at a different angle from this gun's magazine";
			for (int k = 0; k < items.Count; k++)
				if (k != skipItem && items[k].site == s.key()) return "There's already a magazine in it";
			return "";
		}
		if (s.rail ? a.mount != "Picatinny" : !kindsMatch(a.mount, s.type))
			return s.rail ? "It doesn't clamp on a Picatinny rail (it fits " + a.mount + ")" :
							(a.mount == "Picatinny" ? "It clamps on a Picatinny rail; this is a " + s.type : "It fits a " + a.mount + "; this is a " + s.type);
		if (s.rail && (along - a.clamp / 2 < -0.5 || along + a.clamp / 2 > s.length + 0.5)) return "Its clamp runs off the end of the rail";
		Xf xf = place(att, s, along);
		P3 spot = new P3(a.at.x, a.at.y, a.atZ);
		var pts = new List<P3>();
		foreach (var p in L.samples(att)) pts.Add(xf.apply(p, spot));
		// other attachments (not the adapter it sits on): either one's points inside the other
		for (int k = 0; k < items.Count; k++) {
			if (k == skipItem || k == s.owner) continue;
			Item it = items[k];
			foreach (var g in pts) {
				P3 q = it.xf.unapply(g, it.spot());
				foreach (var b in it.att.bodies) if (L.insidePart(b, q)) return "It runs into the " + (empty(it.att.name) ? it.file : it.att.name);
			}
			foreach (var p in L.samples(it.att)) {
				P3 q = xf.unapply(it.xf.apply(p, it.spot()), spot);
				foreach (var b in att.bodies) if (L.insidePart(b, q)) return "It runs into the " + (empty(it.att.name) ? it.file : it.att.name);
			}
		}
		// the gun's parts: solid ones where they are, moving ones along all their travel (slides, bolts, carriers on tracks)
		string carrier = s.owner < 0 ? s.part : "";
		foreach (var b in gun.bodies) {
			if (b.id == carrier || b.ghost || b.magazine) continue;
			if (b.layer == "none" && b.@fixed) continue;   // (parts that don't touch anything: grips, stocks drawn over others)
			var offs = new List<P3> { new P3(0, 0, 0) };
			foreach (var j in gun.joints) {
				if (j.type != "track") continue;
				int ja = gun.bodyIndex(j.a);
				if (ja < 0) continue;
				BodyDef jb = gun.bodies[ja];
				if (!(j.a == b.id || (!empty(jb.weld) && jb.weld == b.weld))) continue;
				for (int k = 0; k + 1 < j.path.Count || (k == 0 && j.path.Count == 1); k++) {   // along the track, 2 mm at a time
					V2 p0 = j.path[k], p1 = j.path.Count > 1 ? j.path[k + 1] : j.path[k];
					double Ln = hypot(p1.x - p0.x, p1.y - p0.y);
					int n = max(1, (int)(Ln / 2));
					for (int q = 0; q <= n; q++) offs.Add(new P3(p0.x + (p1.x - p0.x) * q / n - j.p.x, p0.y + (p1.y - p0.y) * q / n - j.p.y, 0));
				}
			}
			foreach (var g in pts)
				for (int o = 0; o < offs.Count; o++)
					if (L.insidePart(b, L.sub(g, offs[o]))) {
						string nm = empty(b.name) ? b.id : b.name;
						return o == 0 ? "It runs into the " + nm : "It's in the way of the " + nm + " (it moves there)";
					}
		}
		return "";
	}

	// ---------------------------------------------------------------- extended magazines
	public static int gunMagazine(Design gun) {
		for (int i = 0; i < gun.bodies.Count; i++) {
			BodyDef b = gun.bodies[i];
			if (!b.magazine || b.magFixed) continue;
			foreach (var j in gun.joints) if (j.type == "magwell" && j.a == b.id) return i;
		}
		return -1;
	}

	public static Design makeExtendedMagazine(Design gun, int extra, ref string err) {
		Design a = new Design();
		int mi = gunMagazine(gun);
		if (mi < 0) { err = "This gun has no removable magazine to make a longer one of"; return a; }
		BodyDef gm = gun.bodies[mi];
		extra = clamp(extra, 1, 200);
		a.name = gun.name + " extended magazine (+" + toStr(extra) + ")";
		a.attach.on = true; a.attach.job = "magazine"; a.attach.mount = "Magazine"; a.attach.face = "top";
		a.breech.cart = gun.breech.cart.Clone();
		foreach (int i in L.magPiece(gun, mi)) { BodyDef b = gun.bodies[i].Clone(); b.edLayer = 0; a.bodies.Add(b); }
		foreach (var j in gun.joints)   // its well, so a refit keeps its tilt (held by nothing in the attachment itself)
			if (j.type == "magwell" && j.a == gm.id) { JointDef w = j.Clone(); w.b = "world"; a.joints.Add(w); }
		int ai = a.bodyIndex(gm.id);
		BodyDef m = a.bodies[ai];
		V2 mid0 = new V2(), fwd = new V2();
		bool hasMouth = magMouth(a, m, ref mid0, ref fwd);
		Cartridge c = a.breech.cart;
		double dia = c.headDia() * 1.02;
		double pitch = magStackOf(m) == 2 ? dia * 0.56 : dia * 0.98;
		int cap0 = m.magCap;
		m.magCap = min(250, m.magCap + extra);
		double grow = (m.magCap - cap0) * pitch;
		if (m.gen.on && !m.gen.byHand) generateMagazine(a, ai);
		else if (hasMouth) {   // drawn by hand: everything past the top round's far side stretched down its length
			V2 down = new V2(-fwd.y, fwd.x);
			V2 cen = centroidOf(m);
			if ((cen.x - mid0.x) * down.x + (cen.y - mid0.y) * down.y < 0) down = new V2(-down.x, -down.y);
			void stretch(ref V2 p) { double t = (p.x - mid0.x) * down.x + (p.y - mid0.y) * down.y; if (t > dia) { p.x += down.x * grow; p.y += down.y * grow; } }
			for (int k = 0; k < m.pts.Count; k++) { var p = m.pts[k]; stretch(ref p); m.pts[k] = p; }
			if (m.roundPath.Count > 0) {   // a drawn round path goes on as far again
				V2 last = m.roundPath[m.roundPath.Count - 1];
				V2 prev = m.roundPath.Count > 1 ? m.roundPath[m.roundPath.Count - 2] : new V2(last.x - down.x, last.y - down.y);
				double dx = last.x - prev.x, dy = last.y - prev.y, Ln = hypot(dx, dy);
				if (Ln < 1e-6) { dx = down.x; dy = down.y; Ln = 1; }
				m.roundPath.Add(new V2(last.x + dx / Ln * grow, last.y + dy / Ln * grow));
			}
			for (int k = 0; k < a.bodies.Count; k++)   // a floorplate welded on goes down with the end
				if (k != ai) {
					V2 cc = centroidOf(a.bodies[k]);
					if ((cc.x - mid0.x) * down.x + (cc.y - mid0.y) * down.y > dia) {
						var bp = a.bodies[k].pts;
						for (int q = 0; q < bp.Count; q++) { var p = bp[q]; p.x += down.x * grow; p.y += down.y * grow; bp[q] = p; }
					}
				}
			m.mass = m.mass > 0 ? m.mass * (1 + grow / max(20.0, (double)m.thick + 40)) : m.mass;
		}
		V2 mid = new V2();
		if (magMouth(a, a.bodies[ai], ref mid, ref fwd)) { a.attach.at = mid; a.attach.atZ = a.bodies[ai].z; a.attach.atSet = true; }
		return a;
	}

	public static string swapMagazine(Design gun, Design att, string part) {
		int gi = gun.bodyIndex(part);
		if (gi < 0 || !gun.bodies[gi].magazine) return "The gun's magazine is gone";
		int ai = -1;
		for (int i = 0; i < att.bodies.Count; i++) if (att.bodies[i].magazine && !att.bodies[i].magFixed) { ai = i; break; }
		if (ai < 0) return "It has no magazine part in it";
		V2 gmid = new V2(), gfwd = new V2(), amid = new V2(), afwd = new V2();
		if (!magMouth(gun, gun.bodies[gi], ref gmid, ref gfwd) || !magMouth(att, att.bodies[ai], ref amid, ref afwd)) return "Its top round can't be found";
		// the attachment's piece, moved so its top round is where the gun's is, and across to the gun's magazine's depth
		Design piece = new Design();
		piece.breech = att.breech.Clone();
		foreach (int i in L.magPiece(att, ai)) piece.bodies.Add(att.bodies[i].Clone());
		translateDesign(piece, gmid.x - amid.x, gmid.y - amid.y);
		double dz = gun.bodies[gi].z - att.bodies[ai].z;
		BodyDef old = gun.bodies[gi].Clone();
		// the old magazine's own piece goes (a floorplate welded to it)
		List<int> gone = L.magPiece(gun, gi);
		var goneIds = new List<string>();
		foreach (int i in gone) if (i != gi) goneIds.Add(gun.bodies[i].id);
		foreach (var id in goneIds) { dropPartJoints(gun, id); gun.bodies.RemoveAt(gun.bodyIndex(id)); }
		gi = gun.bodyIndex(part);
		string tag = piece.bodies.Count > 1 ? "xmag_" + part : "";
		for (int k = 0; k < piece.bodies.Count; k++) {
			BodyDef b = piece.bodies[k].Clone();
			b.z += dz; b.edLayer = old.edLayer; b.weld = tag;
			if (k == 0) { b.id = old.id; b.name = empty(old.name) ? b.name : b.name; gun.bodies[gi] = b; }
			else { b.id = "xmag_" + b.id; gun.bodies.Add(b); }
		}
		return "";
	}

	public static void applyMagazines(Design gun, List<Item> items) {
		foreach (var it in items) {
			if (it.att.attach.job != "magazine" || !startsWith(it.site, "g:mag:")) continue;
			swapMagazine(gun, it.att, substr(it.site, 6));
		}
	}

	// ---------------------------------------------------------------- loadouts
	public static string loadoutToJson(string gun, List<Item> items) {
		Json o = Json.@object();
		o["gunsmithLoadout"] = 1; o["gun"] = gun;
		Json a = Json.array();
		foreach (var it in items) {
			Json j = Json.@object();
			j["file"] = it.file; j["site"] = it.site; j["along"] = it.along;
			if (!it.on) j["on"] = false;
			a.push_back(j);
		}
		o["items"] = a;
		return o.dump(1);
	}
	public static bool loadoutFromJson(string text, ref string gun, List<LoadoutEntry> @out) {
		Json o = Json.parse(text, false);
		if (o.is_discarded() || !o.is_object() || !o.contains("gunsmithLoadout")) return false;
		gun = o.value("gun", "");
		@out.Clear();
		if (o.contains("items") && o["items"].is_array())
			foreach (var j in o["items"]) if (j.is_object()) @out.Add(new LoadoutEntry(j.value("file", ""), j.value("site", ""), j.value("along", 0.0), j.value("on", true)));
		return true;
	}
}

file static class L {
	public static P3 add(P3 a, P3 b) { return new P3(a.x + b.x, a.y + b.y, a.z + b.z); }
	public static P3 sub(P3 a, P3 b) { return new P3(a.x - b.x, a.y - b.y, a.z - b.z); }
	public static P3 mul(P3 a, double k) { return new P3(a.x * k, a.y * k, a.z * k); }
	public static double dot(P3 a, P3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
	public static P3 cross(P3 a, P3 b) { return new P3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
	public static P3 unit(P3 a) { double l = Math.Sqrt(dot(a, a)); return l > 1e-12 ? mul(a, 1 / l) : new P3(1, 0, 0); }

	// a rail's and a point's frame, in a design's own mm
	public static void addSites(Design d, int owner, Xf xf, P3 spot, List<Site> @out) {
		foreach (var b in d.bodies) {
			if (b.rail.on) {
				Site s = new Site(); s.rail = true; s.type = "Picatinny"; s.part = b.id; s.owner = owner;
				V2 a = b.rail.a, e = b.rail.b;
				double Ln = hypot(e.x - a.x, e.y - a.y);
				if (Ln < 1e-6) continue;
				P3 t = new P3((e.x - a.x) / Ln, (e.y - a.y) / Ln, 0);
				P3 up = new P3(t.y, -t.x, 0);   // as makeRail: the perpendicular pointing up (y down), or forward for an upright rail
				if (up.y > 1e-9 || (Math.Abs(up.y) < 1e-9 && up.x < 0)) up = mul(up, -1);
				const double H = mounts.RAIL_HEIGHT;
				P3 n, o = new P3(a.x, a.y, b.z);
				if (b.rail.face == 0) { n = up; o = add(o, mul(n, H)); }
				else if (b.rail.face == 1) { n = mul(up, -1); o = add(o, mul(n, H)); }
				else { n = new P3(0, 0, b.rail.face == 2 ? 1.0 : -1.0); o.z += n.z * H / 2; }
				s.at = o; s.along = t; s.@out = n; s.length = Ln;
				s.slots = mounts.railSlots(b);
				if (xf != null) { s.at = xf.apply(s.at, spot); s.along = xf.dir(s.along); s.@out = xf.dir(s.@out); }
				@out.Add(s);
			}
			for (int k = 0; k < b.mounts.Count; k++) {
				MountDef m = b.mounts[k];
				Site s = new Site(); s.rail = false; s.type = m.type; s.part = b.id; s.owner = owner; s.index = k;
				s.at = new P3(m.at.x, m.at.y, b.z + m.atZ);
				s.@out = unit(new P3(m.nx, m.ny, m.nz));
				// its forward: the gun's forward laid flat on the surface, turned by the point's own turn
				P3 f = sub(new P3(1, 0, 0), mul(s.@out, s.@out.x));
				if (dot(f, f) < 1e-6) f = sub(new P3(0, -1, 0), mul(s.@out, -s.@out.y));   // (a point facing forward: its "forward" is up)
				f = unit(f);
				double sp = m.spin * 3.14159265358979 / 180;
				P3 g = cross(s.@out, f);
				s.along = unit(add(mul(f, Math.Cos(sp)), mul(g, Math.Sin(sp))));
				if (xf != null) { s.at = xf.apply(s.at, spot); s.along = xf.dir(s.along); s.@out = xf.dir(s.@out); }
				@out.Add(s);
			}
		}
	}

	public static bool attMouth(Design att, ref P3 at) {   // an extended magazine's top round, in its own mm
		foreach (var b in att.bodies)
			if (b.magazine && !b.magFixed) { V2 mid = new V2(), fwd = new V2(); if (magMouth(att, b, ref mid, ref fwd)) { at = new P3(mid.x, mid.y, b.z); return true; } }
		return false;
	}

	public static double edgeDist(List<V2> p, double x, double y) {
		double best = 1e30;
		for (int i = 0; i < p.Count; i++) {
			V2 a = p[i], b = p[(i + 1) % p.Count];
			double vx = b.x - a.x, vy = b.y - a.y, L2 = vx * vx + vy * vy;
			double t = L2 > 0 ? clamp(((x - a.x) * vx + (y - a.y) * vy) / L2, 0.0, 1.0) : 0;
			best = min(best, hypot(x - a.x - vx * t, y - a.y - vy * t));
		}
		return best;
	}
	// a point well inside a part (by more than `inset` mm), its depth within the part's thickness
	public static bool insidePart(BodyDef b, P3 p, double inset = 0.4) {
		if (Math.Abs(p.z - b.z) > b.thick / 2 - inset) return false;
		if (!sim.inPoly(p.x, p.y, b.pts)) return false;
		return edgeDist(b.pts, p.x, p.y) > inset;
	}
	// points spread through an attachment's parts (its own mm): corners, edge middles, a grid inside, at three depths
	public static List<P3> samples(Design att) {
		var @out = new List<P3>();
		foreach (var b in att.bodies) {
			if (b.pts.Count < 3) continue;
			var pl = new List<V2>();
			double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
			foreach (var q in b.pts) { x0 = min(x0, q.x); x1 = max(x1, q.x); y0 = min(y0, q.y); y1 = max(y1, q.y); }
			double step = max(1.5, max(x1 - x0, y1 - y0) / 14);
			for (int i = 0; i < b.pts.Count; i++) {   // just inside the outline: corners and along the edges
				V2 a = b.pts[i], c = b.pts[(i + 1) % b.pts.Count];
				double Ln = hypot(c.x - a.x, c.y - a.y);
				int n = max(1, (int)(Ln / step));
				for (int k = 0; k < n; k++) pl.Add(new V2(a.x + (c.x - a.x) * k / n, a.y + (c.y - a.y) * k / n));
			}
			V2 cen = new V2((x0 + x1) / 2, (y0 + y1) / 2);
			for (int i = 0; i < pl.Count; i++) { var q = pl[i]; double dx = cen.x - q.x, dy = cen.y - q.y, l = hypot(dx, dy); if (l > 0.6) { q.x += dx / l * 0.6; q.y += dy / l * 0.6; } pl[i] = q; }
			for (double x = x0 + step / 2; x < x1; x += step)
				for (double y = y0 + step / 2; y < y1; y += step) if (sim.inPoly(x, y, b.pts)) pl.Add(new V2(x, y));
			double hz = max(0.0, b.thick / 2 - 0.6);
			foreach (var q in pl) foreach (double dz in new[] { -hz, 0.0, hz }) @out.Add(new P3(q.x, q.y, b.z + dz));
		}
		return @out;
	}

	// a magazine's piece (it and anything welded to it that isn't part of the gun's frame)
	public static List<int> magPiece(Design d, int mi) {
		var @out = new List<int>();
		foreach (int i in weldedWith(d, mi)) if (i == mi || (!d.bodies[i].@fixed && !d.bodies[i].magazine)) @out.Add(i);
		return @out;
	}
}
