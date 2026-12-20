// design.cpp (second half): blueprints as JSON (designToJson, designFromJson). Older blueprints must keep loading and
// behaving the same: every field read with the C++ game's defaults and upgrade rules, and written under the same
// conditions (only-when-set fields), so a blueprint saved by either game reads the same in the other.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- JSON
	public static string designToJson(Design d, bool pretty = false) {
		var o = new Json();
		o["format"] = GUNSMITH_BLUEPRINT_FORMAT;
		o["savedWith"] = "PolyGun " + version.text();
		o["name"] = d.name;
		o["speed"] = d.speed;
		if (d.fcgRequired) o["fcgRequired"] = true;
		if (d.layers.Count > 0) {
			var ls = Json.array();
			foreach (var l in d.layers) { var jl = L.obj(("id", l.id), ("name", l.name)); if (!l.visible) jl["hidden"] = true; if (l.locked) jl["locked"] = true; if (l.faint) jl["faint"] = true; ls.push_back(jl); }
			o["layers"] = ls;
		}
		if (d.mirrorPlanes.Count > 0) {
			var mp = Json.array();
			foreach (var p in d.mirrorPlanes) { var jp = L.obj(("axis", p.axis), ("at", p.at)); if (!p.shown) jp["hidden"] = true; mp.push_back(jp); }
			o["mirrorPlanes"] = mp;
		}
		{
			var rs = new Json();
			void put(string k, RefPicture r) {
				if (!r.on) return;
				var j = L.obj(("file", r.file), ("x", r.x), ("y", r.y), ("mm", r.mm), ("angle", r.angle), ("opacity", r.opacity));
				if (r.front) j["front"] = true;
				if (r.flip) j["flip"] = true;
				if (!r.shown) j["hidden"] = true;
				rs[k] = j;
			}
			put("side", d.refSide); put("top", d.refTop);
			if (!rs.empty()) o["refs"] = rs;
		}
		if (d.sights.on) {
			var s = L.obj(("rear", Json.array(d.sights.rear.x, d.sights.rear.y)), ("front", Json.array(d.sights.front.x, d.sights.front.y)));
			if (d.sights.z != 0) s["z"] = d.sights.z;
			if (d.sights.zeroM > 0) s["zero"] = d.sights.zeroM;
			if (!d.sights.eyeOn) s["eye"] = false;
			o["sights"] = s;
		}
		o["friction"] = d.friction;
		o["bodies"] = Json.array();
		var dd = new BodyDef();   // (the defaults, for the handle's look)
		foreach (var b in d.bodies) {
			var jb = L.obj(("id", b.id), ("name", b.name), ("fixed", b.@fixed), ("layer", b.layer),
			               ("thick", b.thick), ("z", b.z), ("color", b.color), ("damp", b.damp), ("ghost", b.ghost));
			if (b.smooth > 0) jb["smooth"] = b.smooth;
			if (b.bolt) jb["bolt"] = true;
			if (b.nameAuto) jb["nameAuto"] = true;
			if (b.acrossMin != 0 || b.acrossMax != 0) jb["across"] = L.obj(("min", b.acrossMin), ("max", b.acrossMax), ("k", b.acrossK));
			if (b.swing.on) jb["swing"] = L.obj(("at", Json.array(b.swing.at.x, b.swing.at.y)), ("dir", b.swing.dir), ("z", b.swing.z), ("min", b.swing.min), ("max", b.swing.max), ("k", b.swing.k));
			if (b.fcg) jb["fcg"] = true;
			if (b.glows) jb["glow"] = L.obj(("color", b.glowColor), ("light", b.glowLight));
			if (b.heatSink) jb["heatSink"] = true;
			if (b.magnet) jb["magnet"] = true;
			if (b.counter) {
				jb["counter"] = true; if (b.counterColor != 0x40E0FFFF) jb["counterColor"] = b.counterColor;
				BodyDef.CounterLook c = b.cnt, z = new BodyDef.CounterLook();
				if (!c.equals(z)) {   // (only what was changed)
					var jc = Json.@object();
					if (c.face != z.face) jc["face"] = c.face;
					if (c.show != z.show) jc["show"] = c.show;
					if (c.digits != z.digits) jc["digits"] = c.digits;
					if (c.size != z.size) jc["size"] = c.size;
					if (c.turn != z.turn) jc["turn"] = c.turn;
					if (c.dx != z.dx) jc["dx"] = c.dx;
					if (c.dy != z.dy) jc["dy"] = c.dy;
					if (c.weight != z.weight) jc["weight"] = c.weight;
					if (!empty(c.label)) jc["label"] = c.label;
					if (c.lowAt != z.lowAt) jc["lowAt"] = c.lowAt;
					if (c.lowColor != z.lowColor) jc["lowColor"] = c.lowColor;
					if (c.flash) jc["flash"] = true;
					if (c.panel) jc["panel"] = true;
					if (c.panelColor != z.panelColor) jc["panelColor"] = c.panelColor;
					if (c.barCells != z.barCells) jc["barCells"] = c.barCells;
					jb["counterLook"] = jc;
				}
			}
			if (b.edLayer > 0) jb["edLayer"] = b.edLayer;
			if (!empty(b.weld)) jb["weld"] = b.weld;
			if (depthShaped(b)) {
				var a = Json.array();
				for (int i = 0; i < b.pts.Count; i++) a.push_back(Json.array(b.depthOff[i].x, b.depthOff[i].y, b.depthZn[i], b.depthZf[i]));
				jb["depth"] = a;
			}
			if (meshShaped(b)) {   // a free 3D mesh: its corners and faces
				Json vs = Json.array(), fs = Json.array();
				foreach (var v in b.mesh.v) vs.push_back(Json.array(round(v.x * 1e4) / 1e4, round(v.y * 1e4) / 1e4, round(v.z * 1e4) / 1e4));
				foreach (var f in b.mesh.f) fs.push_back(L.arrI(f));
				jb["mesh"] = L.obj(("v", vs), ("f", fs));
			}
			if (b.marks.Count > 0) {
				var ms = Json.array();
				foreach (var m in b.marks) {
					Json pts = Json.array(), ns = Json.array();
					for (int k = 0; k < m.pts.Count; k++) {
						pts.push_back(Json.array(m.pts[k].x, m.pts[k].y, m.pts[k].z));
						P3d n = k < m.n.Count ? m.n[k] : new P3d(0, 0, 1);
						ns.push_back(Json.array(n.x, n.y, n.z));
					}
					var jm = L.obj(("pts", pts), ("n", ns), ("width", m.width), ("color", m.color));
					if (!empty(m.text)) { jm["text"] = m.text; jm["size"] = m.size; jm["right"] = Json.array(m.right.x, m.right.y, m.right.z); }
					ms.push_back(jm);
				}
				jb["marks"] = ms;
			}
			if (!empty(b.mirror)) {
				jb["mirror"] = b.mirror; jb["mirrorKind"] = b.mirrorKind;
				if (b.mirrorKind == "line") { jb["mirrorA"] = v2j(b.mirrorA); jb["mirrorB"] = v2j(b.mirrorB); }
				else if (b.mirrorZ != 0) jb["mirrorZ"] = b.mirrorZ;
			}
			if (!empty(b.texture)) { jb["texture"] = b.texture; jb["texScale"] = b.texScale; }
			if (b.texAngle != 0) jb["texAngle"] = b.texAngle;
			if (Math.Abs(b.bump - 0.5) > 1e-9) jb["bump"] = b.bump;
			if (b.round) {
				jb["round"] = true;
				if (b.roundSides != 0) jb["roundSides"] = b.roundSides;
				if (b.roundTurn != 0) jb["roundTurn"] = b.roundTurn;
				if (b.roundSweep < 360) jb["roundSweep"] = b.roundSweep;
				if (b.roundAxis != 0) jb["roundAxis"] = b.roundAxis;
				if (b.roundAxis == 3) jb["roundAxisDeg"] = b.roundAxisDeg;
			}
			if (b.carves.Count > 0) {
				var cs = Json.array();
				foreach (var c in b.carves) {
					var jc = L.obj(("shape", c.shape), ("at", Json.array(c.at.x, c.at.y, c.atZ)), ("dir", Json.array(c.dx, c.dy, c.dz)),
					               ("spin", c.spin), ("w", c.w), ("h", c.h), ("depth", c.depth));
					if (!empty(c.name)) jc["name"] = c.name;
					cs.push_back(jc);
				}
				jb["carves"] = cs;
			}
			if (b.hollow.on) {
				var h = L.obj(("wall", b.hollow.wall));
				if (b.hollow.sides >= 0) h["sides"] = b.hollow.sides;
				bool any = false; foreach (double e in b.hollow.edges) any |= e >= 0;
				if (any) h["edges"] = L.arrD(b.hollow.edges);
				jb["hollow"] = h;
			}
			if (b.mass > 0) jb["mass"] = b.mass;
			if (!empty(b.material) && b.material != "steel") jb["material"] = b.material;
			if (b.opacity < 0.999) jb["opacity"] = b.opacity;
			if (b.shade > 0) jb["shade"] = b.shade;
			if (b.wear > 0) jb["wear"] = b.wear;
			if (b.magazine) {
				jb["magazine"] = L.obj(("cap", b.magCap));
				if (b.lipHeight != 0) jb["magazine"]["lipHeight"] = b.lipHeight;
				if (b.lipRelease != 0.45) jb["magazine"]["lipRelease"] = b.lipRelease;
				if (b.magSpring != 1) jb["magazine"]["spring"] = b.magSpring;
				if (b.doubleFeed) jb["magazine"]["feed"] = "double";
				if (b.magStack != 0) jb["magazine"]["stack"] = b.magStack;
				if (b.roundSet) jb["magazine"]["roundAngle"] = b.roundAngle;
				if (b.feedSet) jb["magazine"]["feedAngle"] = b.feedAngle;
				if (b.magFixed) jb["magazine"]["builtIn"] = true;
				if (b.sideways != 0) jb["magazine"]["sideways"] = b.sideways > 0 ? 1 : -1;
				if (b.roundStyle != "side") jb["magazine"]["style"] = b.roundStyle;
				if (b.roundStyle == "line") jb["magazine"]["tubeFeed"] = b.tubeFeed;
				if (!empty(b.feedPawl)) jb["magazine"]["pawl"] = L.obj(("part", b.feedPawl), ("stroke", b.pawlStroke));
				if (b.clip != "none") jb["magazine"]["clip"] = L.obj(("kind", b.clip), ("size", b.clipSize));
				if (b.roundPath.Count > 0) { var a = Json.array(); foreach (var q in b.roundPath) a.push_back(v2j(q)); jb["magazine"]["roundPath"] = a; }
				if (b.gen.on) jb["magazine"]["gen"] = L.obj(("stack", b.gen.stack), ("curve", b.gen.curve), ("wall", b.gen.wall), ("angle", b.gen.angle), ("side", b.gen.side), ("top", v2j(b.gen.top)), ("H", b.gen.H), ("W", b.gen.W));
				if (b.gen.on && (b.gen.extraH != 0 || b.gen.extraW != 0)) { jb["magazine"]["gen"]["extraH"] = b.gen.extraH; jb["magazine"]["gen"]["extraW"] = b.gen.extraW; }
				if (b.gen.on && b.gen.byHand) jb["magazine"]["gen"]["byHand"] = true;
			}
			if (b.tiltX != 0 || b.tiltY != 0) jb["tilt"] = Json.array(b.tiltX, b.tiltY);
			if (b.rotZ != 0) jb["rotZ"] = b.rotZ;
			if (b.rail.on) jb["rail"] = L.obj(("a", Json.array(b.rail.a.x, b.rail.a.y)), ("b", Json.array(b.rail.b.x, b.rail.b.y)), ("face", b.rail.face), ("base", b.rail.@base));
			if (b.mounts.Count > 0) {
				var ms = Json.array();
				foreach (var m in b.mounts) ms.push_back(L.obj(("type", m.type), ("at", Json.array(m.at.x, m.at.y, m.atZ)), ("n", Json.array(m.nx, m.ny, m.nz)), ("spin", m.spin)));
				jb["mounts"] = ms;
			}
			if (b.barrel.on) {
				jb["barrel"] = L.obj(("cartridge", cartToJson(b.barrel.cart)), ("rifled", b.barrel.rifled), ("twist", b.barrel.twist), ("grooves", b.barrel.grooves), ("muzzleEnd", b.barrel.muzzleEnd));
				if (b.barrel.weighed) jb["barrel"]["weighed"] = true;
				if (b.barrel.muzzle()) {   // (0.10.2) loaded from the muzzle
					BarrelDef R = b.barrel;
					jb["barrel"]["muzzle"] = L.obj(("bore", R.bore), ("powder", R.powder), ("ball", R.ball), ("shot", R.shot), ("patch", R.patch), ("paper", R.paper));
				}
			}
			if (b.rollOn) jb["roll"] = L.obj(("on", true), ("min", b.rollMin), ("max", b.rollMax), ("handle", b.handle));
			if (b.lugs.on) {
				var Lg = b.lugs;
				jb["lugs"] = L.obj(("count", Lg.count), ("length", Lg.length), ("height", Lg.height), ("width", Lg.width), ("at", Lg.at), ("rear", Lg.rear), ("angle", Lg.angle));
				if (!empty(Lg.color)) jb["lugs"]["color"] = Lg.color;
			}
			{
				bool look = b.handleShape != dd.handleShape || b.handleKnob != dd.handleKnob || b.handleAt != dd.handleAt || b.handleRest != dd.handleRest ||
				            b.knobSize != dd.knobSize || !empty(b.handleColor) || (!b.rollOn && b.handle > 0);
				if (look) {
					jb["handleLook"] = L.obj(("shape", b.handleShape), ("knob", b.handleKnob), ("at", b.handleAt), ("rest", b.handleRest), ("knobSize", b.knobSize));
					if (!empty(b.handleColor)) jb["handleLook"]["color"] = b.handleColor;
					if (!b.rollOn) jb["handleLook"]["len"] = b.handle;
				}
			}
			if (b.ctrl != "none") jb["control"] = L.obj(("kind", b.ctrl), ("key", b.key), ("at", v2j(b.ctrlPt)), ("dir", b.ctrlDir), ("force", b.ctrlForce));
			{
				var pts = Json.array();
				foreach (var p in b.pts) pts.push_back(v2j(p));
				jb["pts"] = pts;
			}
			bool anyR = false, anyB = false;
			foreach (double r in b.rad) if (r > 0) anyR = true;
			foreach (double s in b.bulge) if (s != 0) anyB = true;
			if (anyR) jb["rad"] = L.arrD(b.rad);
			if (anyB) jb["bulge"] = L.arrD(b.bulge);
			o["bodies"].push_back(jb);
		}
		o["joints"] = Json.array();
		foreach (var j in d.joints) {
			var jj = L.obj(("type", j.type), ("a", j.a), ("b", j.b));
			if (j.type == "pin" || j.type == "weld") jj["p"] = v2j(j.p);
			if (j.type == "pin" && j.pinDia != 3.2) jj["dia"] = j.pinDia;
			if (j.type == "pin" && j.pinHead != 0) jj["head"] = j.pinHead;
			if (j.type == "pin" && j.pinLen > 0) jj["len"] = j.pinLen;
			if (j.type == "pin" && !empty(j.pinColor)) jj["color"] = j.pinColor;
			if (j.type == "pin" && j.more.Count > 0) jj["more"] = L.arrS(j.more);
			if (j.type == "track" || j.type == "magwell") {
				jj["p"] = v2j(j.p);
				var p = Json.array();
				foreach (var q in j.path) p.push_back(v2j(q));
				jj["path"] = p;
				jj["lockRot"] = j.lockRot;
				if (j.type == "magwell" && !empty(j.rel)) { jj["rel"] = j.rel; jj["releaseAt"] = j.releaseAt; }
			}
			if (j.type == "spring") {
				jj["pa"] = v2j(j.pa); jj["pb"] = v2j(j.pb); jj["k"] = j.k; jj["rest"] = j.rest; jj["damp"] = j.damp;
				jj["kind"] = j.kind;
				if (j.kind == "coil") {
					jj["guide"] = j.guide; jj["coilDia"] = j.coilDia; jj["wire"] = j.wire; jj["turns"] = j.turns;
					if (j.rod) {
						var r = L.obj(("at", j.rodAt));
						if (j.rodDia > 0) r["dia"] = j.rodDia;
						if (j.rodLen > 0) r["len"] = j.rodLen;
						if (!empty(j.rodColor)) r["color"] = j.rodColor;
						jj["rod"] = r;
					}
				}
				if (!empty(j.springColor)) jj["color"] = j.springColor;
				else { jj["preload"] = j.preload; jj["flip"] = j.flip; }
			}
			if (j.type == "cam") { var t = Json.array(); foreach (var q in j.table) t.push_back(v2j(q)); jj["table"] = t; }
			if (j.type == "lug") { jj["unlock"] = j.unlock; jj["blockOpen"] = j.blockOpen; }
			if (j.type == "magwell") { bool any = false; foreach (double a in j.pathAng) if (a != 0) any = true; if (any) jj["pathAng"] = L.arrD(j.pathAng); }
			if (j.type == "latch") { jj["catchAt"] = j.catchAt; jj["rel"] = j.rel; jj["releaseAt"] = j.releaseAt; if (j.holdShut) jj["holdShut"] = true; }
			o["joints"].push_back(jj);
		}
		if (d.breech.on) {
			var r = d.breech;
			var jb = L.obj(("breech", r.breech), ("chamber", r.chamber), ("impulse", r.impulse), ("dur", r.dur), ("feed", r.feed),
			               ("rounds", r.rounds), ("auto", r.autoFire), ("loaded", r.loaded), ("round", Json.array(r.roundLen, r.roundDia)),
			               ("cartridge", cartToJson(r.cart)), ("cartImpulse", r.cartImpulse), ("feedMode", r.feedMode), ("physicalFeed", r.physicalFeed),
			               ("ignition", r.ignition), ("extractor", r.extractor), ("striker", r.striker), ("strikerTip", v2j(r.strikerTip)), ("igniteSpeed", r.igniteSpeed),
			               ("hammer", r.hammer), ("cockAt", r.cockAt), ("fireMode", r.fireMode), ("burst", r.burst),
			               ("doubleAction", r.doubleAction), ("lockTime", r.lockTime));
			jb["auto"] = r.fullAuto();
			if (r.selector.Count > 0) jb["selector"] = L.arrS(r.selector);
			jb["face"] = r.hasFace ? v2j(r.face) : new Json();
			jb["muzzle"] = r.hasMuzzle ? v2j(r.muzzle) : new Json();
			if (r.more.Count > 0) {
				var a = Json.array();
				foreach (var c in r.more) {
					var jc = L.obj(("breech", c.breech), ("chamber", c.chamber), ("face", v2j(c.face)), ("muzzle", c.hasMuzzle ? v2j(c.muzzle) : new Json()), ("loaded", c.loaded));
					if (c.ownCart) jc["cartridge"] = cartToJson(c.cart);
					a.push_back(jc);
				}
				jb["more"] = a;
				jb["fireOrder"] = r.fireOrder;
			}
			if (r.openBolt) jb["openBolt"] = true;
			if (r.cylinder.on) {
				jb["cylinder"] = L.obj(("chambers", r.cylinder.chambers));
				if (!empty(r.cylinder.indexBy)) jb["cylinder"]["indexBy"] = r.cylinder.indexBy;
				if (r.cylinder.stroke > 0) jb["cylinder"]["stroke"] = r.cylinder.stroke;
			}
			if (r.feedHelp != 1.0) jb["feedHelp"] = r.feedHelp;
			if (!empty(r.nipple)) jb["nipple"] = r.nipple;
			if (r.nippleSet) jb["nippleAt"] = v2j(r.nippleAt);
			if (r.venturi > 0) jb["venturi"] = r.venturi;
			if (r.holdOpen) { jb["holdOpen"] = true; if (r.holdAt > 0) jb["holdAt"] = r.holdAt; if (r.holdReleaseMag) jb["holdReleaseMag"] = true; }
			if (r.gas.Count > 0) {
				var g = Json.array();
				foreach (var p in r.gas)
					g.push_back(L.obj(("chamber", p.chamber), ("at", p.at), ("portDia", p.portDia), ("piston", p.piston), ("pistonDia", p.pistonDia), ("stroke", p.stroke), ("dir", p.dir)));
				jb["gas"] = g;
			}
			o["breech"] = jb;
		} else o["breech"] = new Json();
		{
			var P = Json.@object();
			Json hand(HandHold h) {
				Json ho;
				if (!h.on && h.free) ho = L.obj(("free", Json.array(h.pos[0], h.pos[1], h.pos[2])));   // placed off the gun
				else ho = L.obj(("part", h.part), ("at", v2j(h.at)), ("angle", h.angle));
				if (h.elbow != 0) ho["elbow"] = h.elbow;
				if (h.twist != 0) ho["twist"] = h.twist;
				if (h.dz != 0 && h.on) ho["dz"] = h.dz;
				if (h.under && h.on) ho["under"] = true;
				// (a hand on a part's side, knuckles at its top, says so too: from 0.10.27 that's chosen, not the old default)
				if (h.on && (h.cradle || h.under)) ho["cradle"] = h.cradle;
				if (h.digitsSet) {
					var a = Json.array();
					foreach (var g in h.digits) a.push_back(Json.array(g.bend[0], g.bend[1], g.bend[2], g.spread, g.oppose));
					ho["digits"] = a;
				}
				return ho;
			}
			if (d.pose.firing.on || d.pose.firing.free) P["firing"] = hand(d.pose.firing);
			if (d.pose.support.on || d.pose.support.free) P["support"] = hand(d.pose.support);
			if (d.pose.butt.on) P["butt"] = hand(d.pose.butt);
			for (int h = 0; h < HOLD_COUNT; h++) {
				BodyHold b = d.pose.hold[h];
				if (b.set) {
					P[holdKey(h)] = L.obj(("eye", v2j(b.eye)), ("eyeZ", b.eyeZ), ("yaw", b.yaw), ("tilt", b.tilt));
					var def = new BodyHold();
					if (b.pocket[0] != def.pocket[0] || b.pocket[1] != def.pocket[1] || b.pocket[2] != def.pocket[2])
						P[holdKey(h)]["pocket"] = Json.array(b.pocket[0], b.pocket[1], b.pocket[2]);
				}
			}
			if (!P.empty()) o["pose"] = P;
			if (d.npcGun.on) o["npcGun"] = L.obj(("rpm", d.npcGun.rpm), ("burst", d.npcGun.burst), ("spread", d.npcGun.spread));
			if (d.npcGun.on && d.npcGun.damage > 0) o["npcGun"]["damage"] = d.npcGun.damage;
			if (d.attach.on) {
				var a = d.attach;
				var ja = L.obj(("job", a.job), ("mount", a.mount), ("clamp", a.clamp));
				if (a.face != "under") ja["face"] = a.face;
				if (a.job == "muzzle") ja["muzzleKind"] = a.muzzleKind;
				if (a.atSet) ja["at"] = Json.array(a.at.x, a.at.y, a.atZ);
				if (a.job == "optic") {
					var op = a.optic;
					var jo = L.obj(("kind", op.kind), ("mag", op.mag), ("magMax", op.magMax), ("eyeRelief", op.eyeRelief), ("objective", op.objective),
					               ("ffp", op.ffp), ("color", op.color), ("lit", op.lit));
					if (op.lensSet) { jo["rear"] = Json.array(op.rear.x, op.rear.y); jo["front"] = Json.array(op.front.x, op.front.y); }
					var jr = Json.array();
					foreach (var m in op.reticle) jr.push_back(Json.array(m.kind, m.x0, m.y0, m.x1, m.y1, m.size));
					jo["reticle"] = jr;
					ja["optic"] = jo;
				}
				if (a.job == "light" || a.job == "laser") {
					var jb = Json.@object();
					if (a.job == "light") { jb["deg"] = a.beamDeg; jb["lumens"] = a.lumens; }
					if (a.beamColor != 0) jb["color"] = a.beamColor;
					if (a.optic.lensSet) { jb["rear"] = Json.array(a.optic.rear.x, a.optic.rear.y); jb["front"] = Json.array(a.optic.front.x, a.optic.front.y); }
					ja["beam"] = jb;
				}
				if (a.job == "bayonet" && a.stab > 0) ja["stab"] = a.stab;
				o["attachment"] = ja;
			}
			if (d.energy.on) {
				var e = d.energy;
				o["energy"] = L.obj(("kind", e.kind), ("shots", e.shots), ("rate", e.rate), ("auto", e.autoFire), ("damage", e.damage), ("speed", e.speed),
				                    ("spread", e.spread), ("pellets", e.pellets), ("color", e.color), ("power", e.power), ("battery", e.battery),
				                    ("socketDeg", e.socketDeg), ("swapTime", e.swapTime), ("recharge", e.recharge));
				if (!e.cutout) o["energy"]["cutout"] = false;
				if (e.kind == "rail") { o["energy"]["slugGrams"] = e.slugGrams; o["energy"]["shotKJ"] = e.shotKJ; o["energy"]["batteryKJ"] = e.batteryKJ; }
			}
			var An = Json.@object();
			foreach (var kv in d.anims) {
				string slot = kv.Key; Animation a = kv.Value;
				if (a.keys.Count == 0) continue;
				var ks = Json.array();
				foreach (var k in a.keys) {
					var jk = L.obj(("t", k.t));
					if (k.firing.on || k.firing.free) jk["firing"] = hand(k.firing);
					if (k.support.on || k.support.free) jk["support"] = hand(k.support);
					if (k.gripF) jk["gripF"] = true;
					if (k.gripS) jk["gripS"] = true;
					if (!empty(k.@event)) jk["event"] = k.@event;
					if (k.turn >= 0) jk["turn"] = k.turn;
					if (gunMoved(k.gun)) jk["gun"] = Json.array(k.gun[0], k.gun[1], k.gun[2], k.gun[3], k.gun[4], k.gun[5]);
					ks.push_back(jk);
				}
				An[slot] = ks;
			}
			if (!An.empty()) o["anims"] = An;
		}
		return pretty ? o.dump(2) : o.dump();
	}

	public static string blueprintVersionNote(Design d) {
		if (d.format <= GUNSMITH_BLUEPRINT_FORMAT) return "";
		return "This blueprint was saved by " + (empty(d.savedWith) ? "a newer PolyGun" : d.savedWith) +
		       ", which is newer than this one (" + version.text() + "). Some of it may not load correctly.";
	}

	// out: set only when it reads (a failed read leaves it as it was); err: written only on failure
	public static bool designFromJson(string text, ref Design @out) { string err = null; return L.designFromJson(text, ref @out, ref err, false); }
	public static bool designFromJson(string text, ref Design @out, ref string err) => L.designFromJson(text, ref @out, ref err, true);
}

file static class L {
	// json{{"k", v}, ...}: an object from key-value pairs
	public static Json obj(params (string k, Json v)[] kv) {
		var j = Json.@object();
		foreach (var (k, v) in kv) j[k] = v;
		return j;
	}
	// a std::vector assigned to a json: an array of its values
	public static Json arrD(List<double> l) { var j = Json.array(); foreach (var x in l) j.push_back(x); return j; }
	public static Json arrI(List<int> l) { var j = Json.array(); foreach (var x in l) j.push_back(x); return j; }
	public static Json arrS(List<string> l) { var j = Json.array(); foreach (var x in l) j.push_back(x); return j; }
	// nlohmann's range-for: an array's items, an object's values, nothing for null, and any other value itself once
	public static IEnumerable<Json> each(Json j) {
		if (j == null || j.is_null() || j.is_discarded()) yield break;
		if (j.is_array() || j.is_object()) { foreach (var x in j) yield return x; yield break; }
		yield return j;
	}

	static readonly string[] JOINT_TYPES = { "pin", "weld", "track", "spring", "cam", "lug", "latch", "magwell" };

	public static bool designFromJson(string text, ref Design @out, ref string err, bool wantErr) {
		Json o;
		try { o = Json.parse(text); } catch (Exception e) { if (wantErr) err = e.Message; return false; }
		if (!o.is_object() || !o.contains("bodies") || !o["bodies"].is_array() || !o.contains("joints") || !o["joints"].is_array()) {
			if (wantErr) err = "missing bodies or joints";
			return false;
		}
		var d = new Design();
		d.format = opt<int>(o, "format", 1);
		d.savedWith = opt<string>(o, "savedWith", "");
		d.name = opt<string>(o, "name", "Untitled action");
		d.speed = opt<double>(o, "speed", 0.02);
		d.fcgRequired = opt<bool>(o, "fcgRequired", false);
		d.layers.Clear();
		if (o.contains("layers") && o["layers"].is_array())
			foreach (var jl in o["layers"]) {
				if (!jl.is_object()) continue;
				var l = new EdLayer(); l.id = max(0, jl.value<int>("id", 0)); l.name = jl.value<string>("name", "Layer"); l.visible = !jl.value<bool>("hidden", false); l.locked = jl.value<bool>("locked", false); l.faint = jl.value<bool>("faint", false);
				d.layers.Add(l);
			}
		d.mirrorPlanes.Clear();
		if (o.contains("mirrorPlanes") && o["mirrorPlanes"].is_array())
			foreach (var jp in o["mirrorPlanes"]) {
				if (!jp.is_object()) continue;
				var p = new MirrorPlane(); p.axis = clamp(jp.value<int>("axis", 2), 0, 2); p.at = jp.value<double>("at", 0.0); p.shown = !jp.value<bool>("hidden", false);
				d.mirrorPlanes.Add(p);
			}
		d.refSide = new RefPicture(); d.refTop = new RefPicture();
		if (o.contains("refs") && o["refs"].is_object()) {
			void get(string k, ref RefPicture r) {
				if (!o["refs"].contains(k) || !o["refs"][k].is_object()) return;
				Json j = o["refs"][k];
				r.on = true; r.file = j.value<string>("file", "");
				r.x = j.value<double>("x", 0.0); r.y = j.value<double>("y", 0.0); r.mm = max(1e-4, j.value<double>("mm", 0.2)); r.angle = j.value<double>("angle", 0.0);
				r.opacity = j.value<double>("opacity", 0.55); r.front = j.value<bool>("front", false); r.flip = j.value<bool>("flip", false); r.shown = !j.value<bool>("hidden", false);
			}
			get("side", ref d.refSide); get("top", ref d.refTop);
		}
		d.sights = new SightDef();
		if (o.contains("sights") && o["sights"].is_object()) {
			Json s = o["sights"];
			void v2(string k, ref V2 p) { if (s.contains(k) && s[k].is_array() && s[k].size() >= 2) p = new V2(s[k][0].getDouble(), s[k][1].getDouble()); }
			d.sights.on = true;
			v2("rear", ref d.sights.rear); v2("front", ref d.sights.front);
			d.sights.z = s.value<double>("z", 0.0); d.sights.zeroM = s.value<double>("zero", 0.0); d.sights.eyeOn = s.value<bool>("eye", true);
		}
		d.friction = opt<double>(o, "friction", 0.12);
		int n = 0;
		foreach (var jb in o["bodies"]) {
			var b = new BodyDef();
			b.id = opt<string>(jb, "id", "b" + toStr(n++));
			b.name = opt<string>(jb, "name", b.id);
			b.@fixed = opt<bool>(jb, "fixed", false);
			b.layer = opt<string>(jb, "layer", "none");
			b.z = opt<double>(jb, "z", 0.0);
			b.thick = opt<double>(jb, "thick", 10);
			b.mass = opt<double>(jb, "mass", 0);
			b.material = opt<string>(jb, "material", "");
			b.opacity = clamp(opt<double>(jb, "opacity", 1.0), 0.05, 1.0);
			b.shade = clamp(opt<double>(jb, "shade", 0.0), 0.0, 90.0);
			b.wear = clamp(opt<double>(jb, "wear", 0.0), 0.0, 1.0);
			b.damp = opt<double>(jb, "damp", 0);
			b.color = opt<string>(jb, "color", "#8e9ab4");
			b.ghost = opt<bool>(jb, "ghost", b.@fixed);
			b.smooth = clamp(opt<double>(jb, "smooth", 0.0), 0.0, 1.0);
			b.bolt = opt<bool>(jb, "bolt", false);
			b.nameAuto = opt<bool>(jb, "nameAuto", false);
			if (jb.contains("across") && jb["across"].is_object()) {
				Json ja = jb["across"];
				b.acrossMin = min(0.0, opt<double>(ja, "min", 0.0)); b.acrossMax = max(0.0, opt<double>(ja, "max", 0.0));
				b.acrossK = max(0.0, opt<double>(ja, "k", 0.0));
			}
			if (jb.contains("swing") && jb["swing"].is_object()) {
				Json js = jb["swing"];
				b.swing.on = true;
				if (js.contains("at") && js["at"].is_array() && js["at"].size() == 2) b.swing.at = new V2(js["at"][0].getDouble(), js["at"][1].getDouble());
				b.swing.dir = opt<double>(js, "dir", 0.0); b.swing.z = opt<double>(js, "z", 0.0);
				b.swing.min = clamp(opt<double>(js, "min", 0.0), -180.0, 0.0); b.swing.max = clamp(opt<double>(js, "max", 90.0), 0.0, 180.0);
				b.swing.k = max(0.0, opt<double>(js, "k", 0.0));
			}
			b.fcg = opt<bool>(jb, "fcg", false);
			b.counter = opt<bool>(jb, "counter", false);
			b.heatSink = opt<bool>(jb, "heatSink", false);
			if (jb.contains("glow") && jb["glow"].is_object()) {
				b.glows = true;
				b.glowColor = opt<uint>(jb["glow"], "color", 0x46FF6EFFu);
				b.glowLight = clamp(opt<double>(jb["glow"], "light", 0.3), 0.0, 1.0);
			}
			b.magnet = opt<bool>(jb, "magnet", false);
			b.counterColor = opt<uint>(jb, "counterColor", 0x40E0FFFFu);
			if (jb.contains("counterLook") && jb["counterLook"].is_object()) {
				Json jc = jb["counterLook"];
				var c = b.cnt;
				c.face = opt<string>(jc, "face", "sides");
				c.show = opt<string>(jc, "show", "rounds");
				c.digits = clamp(opt<int>(jc, "digits", 0), 0, 6);
				c.size = clamp(opt<double>(jc, "size", 0.0), 0.0, 500.0);
				c.turn = ((opt<int>(jc, "turn", 0) % 360) + 360) % 360;
				c.dx = opt<double>(jc, "dx", 0.0); c.dy = opt<double>(jc, "dy", 0.0);
				c.weight = clamp(opt<double>(jc, "weight", 1.0), 0.2, 5.0);
				c.label = opt<string>(jc, "label", "");
				c.lowAt = clamp(opt<int>(jc, "lowAt", 25), 0, 100);
				c.lowColor = opt<uint>(jc, "lowColor", 0xFF4632FFu);
				c.flash = opt<bool>(jc, "flash", false);
				c.panel = opt<bool>(jc, "panel", false);
				c.panelColor = opt<uint>(jc, "panelColor", 0x0A1016FFu);
				c.barCells = clamp(opt<int>(jc, "barCells", 10), 2, 40);
				b.cnt = c;
			}
			b.edLayer = max(0, opt<int>(jb, "edLayer", 0));
			b.weld = opt<string>(jb, "weld", "");
			b.mirror = opt<string>(jb, "mirror", "");
			b.mirrorKind = opt<string>(jb, "mirrorKind", "depth");
			if (jb.contains("mirrorA")) b.mirrorA = j2v(jb["mirrorA"]);
			if (jb.contains("mirrorB")) b.mirrorB = j2v(jb["mirrorB"]);
			b.mirrorZ = opt<double>(jb, "mirrorZ", 0.0);
			b.round = opt<bool>(jb, "round", false);
			b.texture = opt<string>(jb, "texture", "");
			b.texScale = clamp(opt<double>(jb, "texScale", 40.0), 1.0, 5000.0);
			b.texAngle = Math.IEEERemainder(opt<double>(jb, "texAngle", 0.0), 360.0);   // std::remainder
			{   // (0.10.15) a white part with one of the owner's pictures was shown in the picture's own colours: keep that look
				string oc = ownFinishColour(b.texture);
				if (!empty(oc) && (b.color == "#ffffff" || b.color == "#FFFFFF")) b.color = oc;
			}
			b.bump = clamp(opt<double>(jb, "bump", 0.5), 0.0, 1.0);
			b.roundSides = clamp(opt<int>(jb, "roundSides", 0), 0, 64);
			if (b.roundSides > 0 && b.roundSides < 3) b.roundSides = 3;
			b.roundTurn = opt<double>(jb, "roundTurn", 0.0);
			b.roundSweep = clamp(opt<double>(jb, "roundSweep", 360.0), 1.0, 360.0);
			b.roundAxis = clamp(opt<int>(jb, "roundAxis", 0), 0, 3);
			b.roundAxisDeg = opt<double>(jb, "roundAxisDeg", 0.0);
			if (jb.contains("carves") && jb["carves"].is_array())
				foreach (var jc in jb["carves"]) {
					if (!jc.is_object()) continue;
					var c = new CarveDef();
					c.shape = opt<string>(jc, "shape", "circle");
					if (jc.contains("at") && jc["at"].is_array() && jc["at"].size() == 3) { c.at = new V2(jc["at"][0].getDouble(), jc["at"][1].getDouble()); c.atZ = jc["at"][2].getDouble(); }
					if (jc.contains("dir") && jc["dir"].is_array() && jc["dir"].size() == 3) { c.dx = jc["dir"][0].getDouble(); c.dy = jc["dir"][1].getDouble(); c.dz = jc["dir"][2].getDouble(); }
					c.spin = opt<double>(jc, "spin", 0.0);
					c.w = max(0.2, opt<double>(jc, "w", 6.0));
					c.h = max(0.2, opt<double>(jc, "h", 6.0));
					c.depth = max(0.0, opt<double>(jc, "depth", 4.0));
					c.name = opt<string>(jc, "name", "");
					b.carves.Add(c);
				}
			if (jb.contains("hollow") && jb["hollow"].is_object()) {
				Json h = jb["hollow"];
				b.hollow.on = true;
				b.hollow.wall = max(0.2, opt<double>(h, "wall", 2.0));
				b.hollow.sides = opt<double>(h, "sides", -1.0);
				if (h.contains("edges") && h["edges"].is_array()) foreach (var e in h["edges"]) b.hollow.edges.Add(e.is_number() ? e.getDouble() : -1.0);
			}
			if (jb.contains("roll") && jb["roll"].is_object()) {
				Json r = jb["roll"];
				b.rollOn = opt<bool>(r, "on", false);
				b.rollMin = opt<double>(r, "min", 0);
				b.rollMax = opt<double>(r, "max", 90);
				b.handle = opt<double>(r, "handle", 0);
			}
			if (jb.contains("lugs") && jb["lugs"].is_object()) {
				Json r = jb["lugs"]; var Lg = b.lugs;
				Lg.on = true;
				Lg.count = clamp(opt<int>(r, "count", 2), 1, 12);
				Lg.length = max(0.5, opt<double>(r, "length", 9)); Lg.height = max(0.2, opt<double>(r, "height", 3));
				Lg.width = clamp(opt<double>(r, "width", 45), 2.0, 300.0); Lg.at = opt<double>(r, "at", 2);
				Lg.rear = opt<bool>(r, "rear", false); Lg.angle = opt<double>(r, "angle", 0); Lg.color = opt<string>(r, "color", "");
				b.lugs = Lg;
			}
			if (jb.contains("handleLook") && jb["handleLook"].is_object()) {
				Json r = jb["handleLook"];
				b.handleShape = opt<string>(r, "shape", "straight"); b.handleKnob = opt<string>(r, "knob", "ball");
				b.handleAt = clamp(opt<double>(r, "at", 0.78), 0.0, 1.0); b.handleRest = opt<double>(r, "rest", 20);
				b.knobSize = max(0.0, opt<double>(r, "knobSize", 0)); b.handleColor = opt<string>(r, "color", "");
				if (r.contains("len")) b.handle = max(0.0, opt<double>(r, "len", 0));
			}
			if (jb.contains("rail") && jb["rail"].is_object()) {
				Json r = jb["rail"];
				V2 v2(string k) { var p = new V2(); if (r.contains(k) && r[k].is_array() && r[k].size() == 2) p = new V2(r[k][0].getDouble(), r[k][1].getDouble()); return p; }
				b.rail.on = true; b.rail.a = v2("a"); b.rail.b = v2("b");
				b.rail.face = clamp(opt<int>(r, "face", 0), 0, 3); b.rail.@base = opt<string>(r, "base", "");
			}
			if (jb.contains("mounts") && jb["mounts"].is_array())
				foreach (var jm in jb["mounts"]) {
					if (!jm.is_object()) continue;
					var m = new MountDef();
					m.type = opt<string>(jm, "type", "Custom");
					if (jm.contains("at") && jm["at"].is_array() && jm["at"].size() == 3) { m.at = new V2(jm["at"][0].getDouble(), jm["at"][1].getDouble()); m.atZ = jm["at"][2].getDouble(); }
					if (jm.contains("n") && jm["n"].is_array() && jm["n"].size() == 3) { m.nx = jm["n"][0].getDouble(); m.ny = jm["n"][1].getDouble(); m.nz = jm["n"][2].getDouble(); }
					m.spin = opt<double>(jm, "spin", 0.0);
					b.mounts.Add(m);
				}
			if (jb.contains("barrel") && jb["barrel"].is_object()) {
				Json jr = jb["barrel"];
				b.barrel.on = true;
				if (jr.contains("cartridge") && jr["cartridge"].is_object()) b.barrel.cart = cartFromJson(jr["cartridge"]);
				b.barrel.rifled = opt<bool>(jr, "rifled", true);
				b.barrel.twist = clamp(opt<double>(jr, "twist", 254.0), 50.0, 2000.0);
				b.barrel.grooves = clamp(opt<int>(jr, "grooves", 6), 2, 16);
				b.barrel.muzzleEnd = opt<int>(jr, "muzzleEnd", 1) < 0 ? -1 : 1;
				b.barrel.weighed = opt<bool>(jr, "weighed", false);
				if (jr.contains("muzzle") && jr["muzzle"].is_object()) {
					Json jm = jr["muzzle"];
					b.barrel.kind = "muzzle";
					b.barrel.bore = clamp(opt<double>(jm, "bore", 13.72), 2.0, 250.0);
					b.barrel.powder = clamp(opt<double>(jm, "powder", 0.0), 0.0, 200000.0);
					b.barrel.ball = clamp(opt<double>(jm, "ball", 0.0), 0.0, 250.0);
					b.barrel.shot = opt<string>(jm, "shot", "ball");
					if (b.barrel.shot != "minie" && b.barrel.shot != "conical" && b.barrel.shot != "iron" && b.barrel.shot != "shell") b.barrel.shot = "ball";
					b.barrel.patch = opt<bool>(jm, "patch", true);
					b.barrel.paper = opt<bool>(jm, "paper", false);
				}
			}
			if (jb.contains("tilt") && jb["tilt"].is_array() && jb["tilt"].size() >= 2) { b.tiltX = jb["tilt"][0].getDouble(); b.tiltY = jb["tilt"][1].getDouble(); }
			if (jb.contains("rotZ") && jb["rotZ"].is_number()) b.rotZ = jb["rotZ"].getDouble();
			if (jb.contains("magazine") && jb["magazine"].is_object()) {
				Json m = jb["magazine"];
				b.magazine = true; b.magCap = opt<int>(m, "cap", 10);
				b.lipHeight = clamp(opt<double>(m, "lipHeight", 0.0), -5.0, 5.0);
				b.lipRelease = clamp(opt<double>(m, "lipRelease", 0.45), 0.1, 0.95);
				b.magSpring = clamp(opt<double>(m, "spring", 1.0), 0.1, 3.0);
				b.doubleFeed = opt<string>(m, "feed", "single") == "double";
				b.magStack = clamp(opt<int>(m, "stack", 0), 0, 2);
				if (m.contains("roundAngle")) { b.roundSet = true; b.roundAngle = opt<double>(m, "roundAngle", 0.0); }
				if (m.contains("feedAngle")) { b.feedSet = true; b.feedAngle = opt<double>(m, "feedAngle", 90.0); }
				b.magFixed = opt<bool>(m, "builtIn", false);
				b.sideways = clamp(opt<int>(m, "sideways", 0), -1, 1);
				b.roundStyle = opt<string>(m, "style", "side") == "line" ? "line" : "side";
				b.tubeFeed = opt<string>(m, "tubeFeed", "simple") == "physical" ? "physical" : "simple";  // older tubes: the simple way
				if (m.contains("pawl") && m["pawl"].is_object()) {
					b.feedPawl = opt<string>(m["pawl"], "part", "");
					b.pawlStroke = clamp(opt<double>(m["pawl"], "stroke", 10.0), 0.5, 500.0);
				}
				if (m.contains("clip") && m["clip"].is_object()) {
					string k = opt<string>(m["clip"], "kind", "none");
					b.clip = k == "stripper" || k == "enbloc" ? k : "none";
					b.clipSize = clamp(opt<int>(m["clip"], "size", 5), 1, 200);
				}
				if (m.contains("roundPath") && m["roundPath"].is_array()) foreach (var q in m["roundPath"]) b.roundPath.Add(j2v(q));
				if (m.contains("gen") && m["gen"].is_object()) {
					Json g = m["gen"];
					b.gen.on = true; b.gen.stack = opt<int>(g, "stack", 2); b.gen.curve = opt<double>(g, "curve", 0);
					b.gen.wall = opt<double>(g, "wall", 1.2); b.gen.angle = opt<double>(g, "angle", 0); b.gen.side = opt<int>(g, "side", 0);
					if (g.contains("top")) b.gen.top = j2v(g["top"]);
					b.gen.H = opt<double>(g, "H", 0); b.gen.W = opt<double>(g, "W", 0);
					b.gen.extraH = opt<double>(g, "extraH", 0.0); b.gen.extraW = opt<double>(g, "extraW", 0.0); b.gen.byHand = opt<bool>(g, "byHand", false);
				}
			}
			if (jb.contains("control") && jb["control"].is_object()) {
				Json c = jb["control"];
				b.ctrl = opt<string>(c, "kind", "button"); b.key = opt<string>(c, "key", "none");
				if (c.contains("at")) b.ctrlPt = j2v(c["at"]);
				b.ctrlDir = opt<double>(c, "dir", 180); b.ctrlForce = opt<double>(c, "force", 25);
			}
			if (jb.contains("pts")) foreach (var p in each(jb["pts"])) b.pts.Add(j2v(p));
			if (jb.contains("depth") && jb["depth"].is_array() && jb["depth"].size() == b.pts.Count) {
				foreach (var q in jb["depth"]) {
					if (!q.is_array() || q.size() < 4) { b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); break; }
					b.depthOff.Add(new V2(q[0].getDouble(), q[1].getDouble()));
					b.depthZn.Add(q[2].getDouble()); b.depthZf.Add(q[3].getDouble());
				}
				b.depthRef = copyList(b.pts);
			}
			if (jb.contains("mesh") && jb["mesh"].is_object()) {
				Json jm = jb["mesh"];
				bool ok = jm.contains("v") && jm["v"].is_array() && jm.contains("f") && jm["f"].is_array();
				if (ok) foreach (var q in jm["v"]) { if (!q.is_array() || q.size() < 3) { ok = false; break; } b.mesh.v.Add(new P3d(q[0].getDouble(), q[1].getDouble(), q[2].getDouble())); }
				if (ok) foreach (var q in jm["f"]) {
					if (!q.is_array()) { ok = false; break; }
					var Lf = new List<int>();
					foreach (var i in q) { int k = i.getInt(); if (k < 0 || k >= b.mesh.v.Count) { ok = false; break; } Lf.Add(k); }
					if (!ok) break;
					if (Lf.Count >= 3) b.mesh.f.Add(Lf);
				}
				if (!ok) b.mesh = new MeshDef();
			}
			if (jb.contains("rad") && jb["rad"].is_array()) foreach (var r in jb["rad"]) b.rad.Add(r.getDouble());
			if (jb.contains("bulge") && jb["bulge"].is_array()) foreach (var r in jb["bulge"]) b.bulge.Add(r.getDouble());
			if (jb.contains("marks") && jb["marks"].is_array())
				foreach (var jm in jb["marks"]) {
					if (!jm.is_object() || !jm.contains("pts") || !jm["pts"].is_array()) continue;
					var m = new MarkDef();
					P3d p3(Json q) => q.is_array() && q.size() >= 3 ? new P3d(q[0].getDouble(), q[1].getDouble(), q[2].getDouble()) : new P3d(0, 0, 0);
					foreach (var q in jm["pts"]) m.pts.Add(p3(q));
					if (jm.contains("n") && jm["n"].is_array()) foreach (var q in jm["n"]) m.n.Add(p3(q));
					resize(m.n, m.pts.Count, new P3d(0, 0, 1));
					m.width = opt<double>(jm, "width", 0.4); m.color = opt<string>(jm, "color", "#dcd8d0");
					m.text = opt<string>(jm, "text", ""); m.size = opt<double>(jm, "size", 4);
					if (jm.contains("right")) m.right = p3(jm["right"]);
					if (m.pts.Count > 0) b.marks.Add(m);
				}
			fixShape(b);
			b.markRef = copyList(b.pts); b.markRefZ = b.z; b.markRefThick = b.thick;
			if (b.pts.Count >= 3) d.bodies.Add(b);
		}
		foreach (var jj in o["joints"]) {
			var j = new JointDef();
			j.type = opt<string>(jj, "type", "");
			j.a = opt<string>(jj, "a", "");
			j.b = opt<string>(jj, "b", "world");
			if (jj.contains("p")) j.p = j2v(jj["p"]);
			if (jj.contains("pa")) j.pa = j2v(jj["pa"]);
			if (jj.contains("pb")) j.pb = j2v(jj["pb"]);
			if (jj.contains("path")) foreach (var p in each(jj["path"])) j.path.Add(j2v(p));
			if (jj.contains("table")) foreach (var p in each(jj["table"])) j.table.Add(j2v(p));
			j.lockRot = opt<bool>(jj, "lockRot", false);
			j.pinDia = clamp(opt<double>(jj, "dia", 3.2), 0.3, 40.0);
			if (j.type == "pin") {
				j.pinHead = clamp(opt<int>(jj, "head", 0), 0, 4);
				j.pinLen = max(0.0, opt<double>(jj, "len", 0));
				j.pinColor = opt<string>(jj, "color", "");
				if (jj.contains("more") && jj["more"].is_array())
					foreach (var m in jj["more"]) if (m.is_string()) j.more.Add(m.getString());
			}
			if (j.type == "spring") {
				j.springColor = opt<string>(jj, "color", "");
				if (jj.contains("rod") && jj["rod"].is_object()) {
					Json r = jj["rod"];
					j.rod = true;
					j.rodAt = clamp(opt<int>(r, "at", 0), 0, 1);
					j.rodDia = max(0.0, opt<double>(r, "dia", 0));
					j.rodLen = max(0.0, opt<double>(r, "len", 0));
					j.rodColor = opt<string>(r, "color", "");
				}
			}
			j.k = opt<double>(jj, "k", 1);
			j.rest = opt<double>(jj, "rest", 0);
			j.damp = opt<double>(jj, "damp", 0);
			j.kind = opt<string>(jj, "kind", "coil");
			j.guide = opt<string>(jj, "guide", "");
			j.coilDia = opt<double>(jj, "coilDia", 8);
			j.wire = opt<double>(jj, "wire", 1);
			j.turns = opt<double>(jj, "turns", 12);
			j.preload = opt<double>(jj, "preload", 1);
			j.flip = opt<bool>(jj, "flip", false);
			j.unlock = opt<double>(jj, "unlock", 45);
			j.blockOpen = opt<bool>(jj, "blockOpen", false);
			j.catchAt = opt<double>(jj, "catchAt", -30);
			j.rel = opt<string>(jj, "rel", "");
			j.releaseAt = opt<double>(jj, "releaseAt", j.type == "magwell" ? 2.0 : -2.0);
			j.holdShut = opt<bool>(jj, "holdShut", false);
			if (jj.contains("pathAng") && jj["pathAng"].is_array()) foreach (var a in jj["pathAng"]) if (a.is_number()) j.pathAng.Add(a.getDouble());
			bool known = false;
			foreach (var k in JOINT_TYPES) if (j.type == k) known = true;
			if (known) d.joints.Add(j);
		}
		weldJointsToTags(d);
		if (o.contains("breech") && o["breech"].is_object()) {
			Json jb = o["breech"];
			var r = d.breech;
			r.on = true;
			r.breech = opt<string>(jb, "breech", "");
			r.chamber = opt<string>(jb, "chamber", "world");
			if (jb.contains("face") && jb["face"].is_array()) { r.hasFace = true; r.face = j2v(jb["face"]); }
			if (jb.contains("muzzle") && jb["muzzle"].is_array()) { r.hasMuzzle = true; r.muzzle = j2v(jb["muzzle"]); }
			r.impulse = opt<double>(jb, "impulse", 3);
			r.dur = opt<double>(jb, "dur", 1);
			r.feed = opt<double>(jb, "feed", 20);
			r.rounds = opt<int>(jb, "rounds", 10);
			r.autoFire = opt<bool>(jb, "auto", false);
			r.loaded = opt<bool>(jb, "loaded", true);
			if (jb.contains("round") && jb["round"].is_array() && jb["round"].size() >= 2) {
				r.roundLen = jb["round"][0].getDouble();
				r.roundDia = jb["round"][1].getDouble();
			}
			bool hasWell = false;
			foreach (var j in d.joints) if (j.type == "magwell") hasWell = true;
			if (jb.contains("cartridge") && jb["cartridge"].is_object()) {
				r.cart = cartFromJson(jb["cartridge"]);
				r.cartImpulse = opt<bool>(jb, "cartImpulse", true);
			} else if (jb.contains("cartridge") && jb["cartridge"].is_string()) {  // by preset name
				string nm = jb["cartridge"].getString();
				foreach (var c in cartridgePresets()) if (c.name == nm) r.cart = c.Clone();
				r.cartImpulse = opt<bool>(jb, "cartImpulse", true);
			} else {  // older blueprints: keep their own impulse and round size
				r.cartImpulse = false;
				r.cart.oal = r.roundLen; r.cart.rimDia = r.cart.baseDia = r.roundDia;
				r.cart.name = "Custom";
			}
			r.feedMode = opt<string>(jb, "feedMode", hasWell ? "magazine" : "internal");
			r.physicalFeed = opt<bool>(jb, "physicalFeed", false);
			r.ignition = opt<string>(jb, "ignition", "button");
			r.extractor = opt<string>(jb, "extractor", "auto");
			r.striker = opt<string>(jb, "striker", "");
			if (jb.contains("strikerTip")) r.strikerTip = j2v(jb["strikerTip"]);
			r.igniteSpeed = opt<double>(jb, "igniteSpeed", 1.5);
			r.hammer = opt<string>(jb, "hammer", "striker");
			r.cockAt = opt<double>(jb, "cockAt", 0);   // older blueprints: always cocked, as before
			r.fireMode = opt<string>(jb, "fireMode", r.autoFire ? "auto" : "semi");
			if (r.fireMode != "semi" && r.fireMode != "auto" && r.fireMode != "burst" && r.fireMode != "safe") r.fireMode = "semi";
			r.selector.Clear();
			if (jb.contains("selector") && jb["selector"].is_array())
				foreach (var s in jb["selector"]) if (s.is_string()) { string m = s.getString(); if (m == "safe" || m == "semi" || m == "burst" || m == "auto") r.selector.Add(m); }
			r.autoFire = r.fireMode == "auto";
			r.burst = max(2, opt<int>(jb, "burst", 3));
			r.doubleAction = opt<bool>(jb, "doubleAction", false);
			r.lockTime = max(0.0, opt<double>(jb, "lockTime", 0));
			if (jb.contains("more") && jb["more"].is_array())
				foreach (var jc in jb["more"]) {
					if (!jc.is_object() || !jc.contains("face") || !jc["face"].is_array()) continue;
					var c = new ChamberDef();
					c.breech = opt<string>(jc, "breech", r.breech); c.chamber = opt<string>(jc, "chamber", r.chamber);
					c.face = j2v(jc["face"]);
					if (jc.contains("muzzle") && jc["muzzle"].is_array()) { c.hasMuzzle = true; c.muzzle = j2v(jc["muzzle"]); }
					c.loaded = opt<bool>(jc, "loaded", true);
					if (jc.contains("cartridge") && jc["cartridge"].is_object()) { c.ownCart = true; c.cart = cartFromJson(jc["cartridge"]); }
					r.more.Add(c);
				}
			r.fireOrder = opt<string>(jb, "fireOrder", "turn") == "together" ? "together" : "turn";
			r.openBolt = opt<bool>(jb, "openBolt", false);
			r.holdOpen = opt<bool>(jb, "holdOpen", false);
			if (jb.contains("cylinder") && jb["cylinder"].is_object()) {
				Json jc = jb["cylinder"];
				r.cylinder.on = true;
				r.cylinder.chambers = clamp(opt<int>(jc, "chambers", 6), 2, 12);
				r.cylinder.indexBy = opt<string>(jc, "indexBy", "");
				r.cylinder.stroke = clamp(opt<double>(jc, "stroke", 0.0), 0.0, 180.0);
			}
			r.holdAt = opt<double>(jb, "holdAt", 0.0);
			r.holdReleaseMag = opt<bool>(jb, "holdReleaseMag", false);
			r.feedHelp = clamp(opt<double>(jb, "feedHelp", 1.0), 0.0, 1.0);
			r.nipple = opt<string>(jb, "nipple", "");
			r.venturi = max(0.0, opt<double>(jb, "venturi", 0.0));
			if (jb.contains("nippleAt") && jb["nippleAt"].is_array() && jb["nippleAt"].size() >= 2) { r.nippleAt = new V2(jb["nippleAt"][0].getDouble(), jb["nippleAt"][1].getDouble()); r.nippleSet = true; }
			if (jb.contains("gas") && jb["gas"].is_array())
				foreach (var jg in jb["gas"]) {
					if (!jg.is_object()) continue;
					var p = new GasPortDef();
					p.chamber = max(0, opt<int>(jg, "chamber", 0)); p.at = opt<double>(jg, "at", 100.0); p.portDia = opt<double>(jg, "portDia", 2.5);
					p.piston = opt<string>(jg, "piston", ""); p.pistonDia = opt<double>(jg, "pistonDia", 12.0);
					p.stroke = opt<double>(jg, "stroke", 8.0); p.dir = opt<double>(jg, "dir", 0.0);
					r.gas.Add(p);
				}
			if (r.cartImpulse) applyCartridge(r);
		}
		void readHand(Json jh, HandHold h, string which) {
			if (!jh.is_object()) return;
			h.elbow = opt<double>(jh, "elbow", 0.0); h.twist = opt<double>(jh, "twist", 0.0); h.dz = opt<double>(jh, "dz", 0.0);
			h.under = opt<bool>(jh, "under", false);
			h.cradle = opt<bool>(jh, "cradle", false);
			if (jh.contains("free") && jh["free"].is_array() && jh["free"].size() == 3) {   // placed off the gun
				h.on = false; h.free = true;
				for (int q = 0; q < 3; q++) h.pos[q] = jh["free"][q].getDouble();
				return;
			}
			if (!jh.contains("at") || !jh["at"].is_array()) return;
			h.on = true; h.part = opt<string>(jh, "part", ""); h.at = j2v(jh["at"]);
			h.angle = opt<double>(jh, "angle", defaultHandAngle(which));
			if (jh.contains("digits") && jh["digits"].is_array() && jh["digits"].size() == DIGIT_COUNT) {
				h.digitsSet = true;
				for (int k = 0; k < DIGIT_COUNT; k++) {
					Json q = jh["digits"][k];
					if (!q.is_array() || q.size() < 4) { h.digitsSet = false; break; }
					for (int s = 0; s < 3; s++) h.digits[k].bend[s] = q[s].getDouble();
					h.digits[k].spread = q[3].getDouble();
					h.digits[k].oppose = q.size() > 4 ? q[4].getDouble() : 0.0;
				}
			}
		}
		if (o.contains("pose") && o["pose"].is_object()) {
			Json P = o["pose"];
			if (P.contains("firing")) readHand(P["firing"], d.pose.firing, "firing");
			if (P.contains("support")) readHand(P["support"], d.pose.support, "support");
			if (P.contains("butt")) readHand(P["butt"], d.pose.butt, "butt");
			for (int h = 0; h < HOLD_COUNT; h++) {
				if (!P.contains(holdKey(h)) || !P[holdKey(h)].is_object()) continue;
				Json jh = P[holdKey(h)];
				BodyHold b = d.pose.hold[h];
				b.set = true;
				if (jh.contains("eye")) b.eye = j2v(jh["eye"]);
				b.eyeZ = opt<double>(jh, "eyeZ", 0.0); b.yaw = opt<double>(jh, "yaw", 0.0); b.tilt = opt<double>(jh, "tilt", 0.0);
				if (jh.contains("pocket") && jh["pocket"].is_array() && jh["pocket"].size() == 3)
					for (int q = 0; q < 3; q++) b.pocket[q] = jh["pocket"][q].getDouble();
			}
		}
		if (o.contains("npcGun") && o["npcGun"].is_object()) {
			Json g = o["npcGun"];
			d.npcGun.on = true;
			d.npcGun.rpm = clamp(opt<double>(g, "rpm", 300.0), 1.0, 3000.0);
			d.npcGun.burst = clamp(opt<int>(g, "burst", 1), 1, 50);
			d.npcGun.spread = clamp(opt<double>(g, "spread", 2.0), 0.0, 45.0);
			d.npcGun.damage = clamp(opt<double>(g, "damage", 0.0), 0.0, 1000.0);
		}
		if (o.contains("energy") && o["energy"].is_object()) {
			Json je = o["energy"];
			ref var e = ref d.energy;
			e.on = true;
			e.kind = opt<string>(je, "kind", "bolt");
			e.shots = clamp(opt<int>(je, "shots", 30), 1, 9999);
			e.rate = clamp(opt<double>(je, "rate", 6.0), 0.2, 60.0);
			e.autoFire = opt<bool>(je, "auto", true);
			e.damage = clamp(opt<double>(je, "damage", 25.0), 0.0, 10000.0);
			e.speed = clamp(opt<double>(je, "speed", 120.0), 5.0, 3000.0);
			e.spread = clamp(opt<double>(je, "spread", 0.4), 0.0, 45.0);
			e.pellets = clamp(opt<int>(je, "pellets", 6), 1, 40);
			e.color = opt<uint>(je, "color", 0x30C0FFFFu);
			e.power = opt<string>(je, "power", "battery");
			e.battery = opt<string>(je, "battery", "");
			e.socketDeg = opt<double>(je, "socketDeg", 270.0);
			e.swapTime = clamp(opt<double>(je, "swapTime", 1.2), 0.1, 10.0);
			e.recharge = clamp(opt<double>(je, "recharge", 4.0), 0.0, 500.0);
			e.cutout = opt<bool>(je, "cutout", true);
			e.slugGrams = clamp(opt<double>(je, "slugGrams", 10.0), 0.5, 5000.0);
			e.shotKJ = clamp(opt<double>(je, "shotKJ", 40.0), 0.1, 100000.0);
			e.batteryKJ = clamp(opt<double>(je, "batteryKJ", 600.0), 0.1, 1e7);
		}
		if (o.contains("attachment") && o["attachment"].is_object()) {
			Json ja = o["attachment"];
			var a = d.attach;
			a.on = true;
			a.job = opt<string>(ja, "job", "other");
			a.mount = opt<string>(ja, "mount", "Picatinny");
			a.clamp = clamp(opt<double>(ja, "clamp", 20.0), 3.0, 600.0);
			a.face = opt<string>(ja, "face", "under");
			a.muzzleKind = opt<string>(ja, "muzzleKind", "brake");
			if (ja.contains("at") && ja["at"].is_array() && ja["at"].size() == 3) { a.atSet = true; a.at = new V2(ja["at"][0].getDouble(), ja["at"][1].getDouble()); a.atZ = ja["at"][2].getDouble(); }
			a.stab = clamp(opt<double>(ja, "stab", 0.0), 0.0, 1000.0);
			if (ja.contains("beam") && ja["beam"].is_object()) {
				Json jb = ja["beam"];
				a.beamDeg = clamp(opt<double>(jb, "deg", 12.0), 1.0, 120.0);
				a.lumens = clamp(opt<double>(jb, "lumens", 600.0), 10.0, 10000.0);
				a.beamColor = opt<uint>(jb, "color", 0u);
				bool v2(string k, ref V2 res) { if (jb.contains(k) && jb[k].is_array() && jb[k].size() == 2) { res = new V2(jb[k][0].getDouble(), jb[k][1].getDouble()); return true; } return false; }
				a.optic.lensSet = v2("rear", ref a.optic.rear) && v2("front", ref a.optic.front);
			}
			if (ja.contains("optic") && ja["optic"].is_object()) {
				Json jo = ja["optic"];
				var op = a.optic;
				op.kind = opt<string>(jo, "kind", "reflex");
				op.mag = clamp(opt<double>(jo, "mag", 1.0), 1.0, 60.0);
				op.magMax = clamp(opt<double>(jo, "magMax", 0.0), 0.0, 60.0);
				op.eyeRelief = clamp(opt<double>(jo, "eyeRelief", 80.0), 0.0, 600.0);
				op.objective = clamp(opt<double>(jo, "objective", 40.0), 5.0, 120.0);
				op.ffp = opt<bool>(jo, "ffp", false);
				op.color = opt<uint>(jo, "color", 0xE8302AFFu);
				op.lit = opt<bool>(jo, "lit", true);
				bool v2(string k, ref V2 res) { if (jo.contains(k) && jo[k].is_array() && jo[k].size() == 2) { res = new V2(jo[k][0].getDouble(), jo[k][1].getDouble()); return true; } return false; }
				op.lensSet = v2("rear", ref op.rear) && v2("front", ref op.front);
				if (jo.contains("reticle") && jo["reticle"].is_array())
					foreach (var jm in jo["reticle"]) {
						if (!jm.is_array() || jm.size() != 6) continue;
						var m = new ReticleMark(jm[0].getInt(), jm[1].getDouble(), jm[2].getDouble(), jm[3].getDouble(), jm[4].getDouble(), jm[5].getDouble());
						op.reticle.Add(m);
					}
			}
		}
		if (o.contains("anims") && o["anims"].is_object())
			foreach (var kv in o["anims"].items()) {
				string slot = kv.Key; Json ks = kv.Value;
				if (!ks.is_array()) continue;
				var a = new Animation();
				foreach (var jk in ks) {
					if (!jk.is_object()) continue;
					var k = new AnimKey();
					k.t = max(0.0, opt<double>(jk, "t", 0.0));
					if (jk.contains("firing")) readHand(jk["firing"], k.firing, "firing");
					if (jk.contains("support")) readHand(jk["support"], k.support, "support");
					k.gripF = opt<bool>(jk, "gripF", false); k.gripS = opt<bool>(jk, "gripS", false);
					k.@event = opt<string>(jk, "event", "");
					k.turn = opt<double>(jk, "turn", -1.0);
					if (jk.contains("gun") && jk["gun"].is_array() && jk["gun"].size() == 6)
						for (int q = 0; q < 6; q++) k.gun[q] = jk["gun"][q].getDouble();
					a.keys.Add(k);
				}
				{   // std::stable_sort by t
					var sorted = a.keys.OrderBy(x => x.t).ToList();
					a.keys.Clear(); a.keys.AddRange(sorted);
				}
				if (a.keys.Count > 0) d.anims[slot] = a;
			}
		if (!(o.contains("pose") && o["pose"].is_object()) && o.contains("grips") && o["grips"].is_array()) {  // grip markers (dev22-23): the first of each kind
			foreach (var jg in o["grips"]) {
				if (!jg.is_object()) continue;
				string k = opt<string>(jg, "kind", "firing");
				HandHold h = k == "support" ? d.pose.support : k == "shoulder" ? d.pose.butt : d.pose.firing;
				if (!h.on) {
					readHand(jg, h, k == "shoulder" ? "butt" : k);
					double a = fmod(Math.Abs(h.angle), 180.0);
					if (k == "support" && (a < 45 || a > 135)) h.cradle = true;   // (0.10.27: a fore-end rests in the palm)
				}
			}
		}
		{   // (0.10.27) a support hand left as the game put it on a fore-end (stood on its side, the fingers hooked over the
			// top) now cradles it, as a rifle's fore-end is held; so do the animation keys that kept that same hold. A hand
			// the player turned, rolled, lifted or posed the fingers of stays as it was.
			HandHold s = d.pose.support;
			double a = fmod(Math.Abs(s.angle), 180.0);
			bool saidSo = o.contains("pose") && o["pose"].is_object() && o["pose"].contains("support") &&
			              o["pose"]["support"].is_object() && o["pose"]["support"].contains("cradle");   // (saved from 0.10.27 on)
			if (!saidSo && s.on && s.under && !s.cradle && (a < 1 || a > 179) && s.twist == 0 && s.dz == 0 && s.elbow == 0 && !s.digitsSet) {
				HandHold old = s.Clone();
				bool same(HandHold k) {
					return k.on && k.under && !k.cradle && !k.digitsSet && k.part == old.part && Math.Abs(k.at.x - old.at.x) < 0.01 &&
					       Math.Abs(k.at.y - old.at.y) < 0.01 && Math.Abs(k.angle - old.angle) < 0.01 && k.twist == 0 && k.dz == 0 && k.elbow == 0;
				}
				foreach (var an in d.anims.Values)
					foreach (var k in an.keys) if (same(k.support)) { k.support.cradle = true; k.support.under = false; }
				s.cradle = true; s.under = false;
			}
		}
		foreach (var b in d.bodies) if (b.gen.on) b.gen.pts0 = copyList(b.pts);   // as fitted (or as reshaped): a later change is the player's
		@out = d;
		return true;
	}
}
