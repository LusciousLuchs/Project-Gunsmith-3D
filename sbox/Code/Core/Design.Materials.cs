// design.cpp: tripods, attachments, materials, wear, fire control, editor layers
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- tripods
	public static bool needsTripod(Design d) => needsTripod(d, out _, out _);
	// (C++ leaves *kgOut and *mmOut untouched for an attachment; C#'s out parameters have to be set: both 0 then)
	public static bool needsTripod(Design d, out double kgOut, out double mmOut) {
		kgOut = 0; mmOut = 0;
		if (d.attach.on) return false;
		double kg = 0, x0 = 1e9, x1 = -1e9;
		foreach (var b in d.bodies) {
			double a = 0;
			for (int i = 0; i < b.pts.Count; i++) { V2 p = b.pts[i]; V2 q = b.pts[(i + 1) % b.pts.Count]; a += p.x * q.y - q.x * p.y; }
			kg += roughMassKg(b);
			if (!b.magazine) foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); }
		}
		double mm = x1 > x0 ? x1 - x0 : 0;
		kgOut = kg;
		mmOut = mm;
		return kg > TRIPOD_KG || mm > TRIPOD_MM;
	}

	public static Design builtinTripod() {
		Design d = new Design();
		d.name = "Tripod";
		d.attach.on = true; d.attach.job = "tripod"; d.attach.mount = "Tripod"; d.attach.face = "top";
		d.attach.atSet = true; d.attach.at = new V2(0, 0); d.attach.atZ = 0;
		d.breech.on = false;
		int part(string id, string name, List<V2> pts, double thick, double z, string color) {
			BodyDef b = new BodyDef(); b.id = id; b.name = name; b.pts = pts; b.thick = thick; b.z = z; b.@fixed = true; b.color = color; b.weld = "tripod";
			d.bodies.Add(b);
			return d.bodies.Count - 1;
		}
		static List<V2> bar(V2 a, V2 b, double w) {   // a straight leg from a to b, w wide
			double dx = b.x - a.x, dy = b.y - a.y, l = hypot(dx, dy), nx = -dy / l * w / 2, ny = dx / l * w / 2;
			return new List<V2> { new V2(a.x + nx, a.y + ny), new V2(b.x + nx, b.y + ny), new V2(b.x - nx, b.y - ny), new V2(a.x - nx, a.y - ny) };
		}
		part("cradle", "Cradle", new List<V2> { new V2(-80, 0), new V2(80, 0), new V2(80, 26), new V2(-80, 26) }, 46, 0, "#3b4036");
		int pin = part("pintle", "Pintle", new List<V2> { new V2(-13, 26), new V2(13, 26), new V2(13, 92), new V2(-13, 92) }, 26, 0, "#2b2e2a");
		d.bodies[pin].round = true; d.bodies[pin].roundAxis = 1;
		part("hub", "Hub", new List<V2> { new V2(-38, 88), new V2(38, 88), new V2(38, 128), new V2(-38, 128) }, 70, 0, "#3b4036");
		part("front_leg", "Front leg", bar(new V2(20, 110), new V2(390, 850), 26), 24, 0, "#4a4f44");
		// the back legs splay out to either side: drawn leaning back in the side view and leaned out across the gun
		foreach (int s in new[] { -1, 1 }) {
			int k = part(s < 0 ? "left_leg" : "right_leg", s < 0 ? "Left leg" : "Right leg", bar(new V2(-20, 75), new V2(-330, 880), 26), 24, s * 150.0, "#4a4f44");
			d.bodies[k].tiltX = s * -21.9;   // (+X leans the top toward +z: the right leg's top comes in toward the hub)
		}
		part("front_foot", "Foot", new List<V2> { new V2(364, 838), new V2(416, 838), new V2(416, 852), new V2(364, 852) }, 40, 0, "#22251f");
		return d;
	}
	public static double tripodFootY(Design t) {
		double y = -1e9;
		foreach (var b in t.bodies) foreach (var p in b.pts) y = max(y, p.y);
		return y > -1e8 ? y : 0;
	}
	public static V2 tripodHead(Design t) {
		if (t.attach.atSet) return t.attach.at;
		double y = 1e9, x0 = 1e9, x1 = -1e9;   // (worked out: the middle of its top)
		foreach (var b in t.bodies) foreach (var p in b.pts) { y = min(y, p.y); x0 = min(x0, p.x); x1 = max(x1, p.x); }
		return y < 1e8 ? new V2((x0 + x1) / 2, y) : new V2(0, 0);
	}
	public static V2 gunTripodPoint(Design g) => gunTripodPoint(g, out _);
	public static V2 gunTripodPoint(Design g, out double zOut) {
		foreach (var b in g.bodies)
			foreach (var m in b.mounts) {
				string t = L.asciiLower(m.type);
				if (t.Contains("tripod", StringComparison.Ordinal)) { zOut = b.z + m.atZ; return m.at; }
			}
		// none: under its balance point, on the bottom of the frame there
		double a = 0, cx = 0;
		foreach (var b in g.bodies) {
			if (b.magazine) continue;
			V2 c = centroidOf(b);
			double ar = 0; for (int i = 0; i < b.pts.Count; i++) { V2 p = b.pts[i]; V2 q = b.pts[(i + 1) % b.pts.Count]; ar += p.x * q.y - q.x * p.y; }
			double w = Math.Abs(ar / 2) * max(1.0, b.thick) * densityOf(b);
			a += w; cx += c.x * w;
		}
		cx = a > 0 ? cx / a : 0;
		double y = -1e9;
		foreach (var b in g.bodies) {
			if (b.magazine || !b.@fixed) continue;
			var o = outlineOf(b);
			for (int i = 0; i < o.Count; i++) {   // the frame's lowest edge over that point
				V2 p = o[i], q = o[(i + 1) % o.Count];
				if ((p.x - cx) * (q.x - cx) > 0 || Math.Abs(q.x - p.x) < 1e-9) continue;
				y = max(y, p.y + (q.y - p.y) * (cx - p.x) / (q.x - p.x));
			}
		}
		if (y < -1e8) foreach (var b in g.bodies) if (!b.magazine) foreach (var p in b.pts) y = max(y, p.y);
		zOut = 0;
		return new V2(cx, y > -1e8 ? y : 0);
	}

	// ---------------------------------------------------------------- attachments
	static readonly List<string> attachJobs_ = new List<string> { "optic", "grip", "bipod", "tripod", "bayonet", "light", "laser", "muzzle", "adapter", "stock", "magazine", "other" };
	public static List<string> attachJobs() => attachJobs_;
	public static string attachJobName(string job) {
		if (job == "optic") return "Optic (sight or scope)";
		if (job == "grip") return "Grip or handstop";
		if (job == "bipod") return "Bipod";
		if (job == "tripod") return "Tripod (heavy guns)";
		if (job == "bayonet") return "Bayonet";
		if (job == "light") return "Light";
		if (job == "laser") return "Laser";
		if (job == "muzzle") return "Muzzle device (brake, compensator, suppressor)";
		if (job == "adapter") return "Rail or mount adapter";
		if (job == "stock") return "Stock or brace";
		if (job == "magazine") return "Extended magazine";
		return "Other (just its weight)";
	}
	public static List<ReticleMark> defaultReticle(string kind) {
		var r = new List<ReticleMark>();
		if (kind == "reflex") {   // a 2 MOA dot in a 65 MOA ring
			r.Add(new ReticleMark(1, 0, 0, 0, 0, 0.58));
			r.Add(new ReticleMark(2, 0, 0, 9.45, 0, 0.3));
		} else {                  // a duplex: thick posts, a thin cross in the middle
			r.Add(new ReticleMark(0, -12, 0, -2, 0, 0.6)); r.Add(new ReticleMark(0, 2, 0, 12, 0, 0.6)); r.Add(new ReticleMark(0, 0, -12, 0, -2, 0.6));
			r.Add(new ReticleMark(0, -2, 0, 2, 0, 0.12)); r.Add(new ReticleMark(0, 0, -2, 0, 2, 0.12)); r.Add(new ReticleMark(0, 0, 2, 0, 12, 0.6));
		}
		return r;
	}
	public static uint beamColorOf(AttachDef a) {
		if (a.beamColor != 0) return a.beamColor;
		return a.job == "laser" ? 0xFF2A1EFFu : 0xFFF2DCFFu;
	}
	public static void autoAttach(Design d) {
		var a = d.attach;
		if (!a.on) return;
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9, zc = 0, n = 0;
		foreach (var b in d.bodies) {
			foreach (var p in b.pts) { x0 = min(x0, p.x); x1 = max(x1, p.x); y0 = min(y0, p.y); y1 = max(y1, p.y); }
			zc += b.z; n++;
		}
		if (n == 0) { x0 = -20; x1 = 20; y0 = -10; y1 = 10; }
		else zc /= n;
		if (!a.atSet) {   // the middle of the side that meets the mount
			if (a.face == "top") a.at = new V2((x0 + x1) / 2, y0);
			else if (a.face == "rear") a.at = new V2(x0, (y0 + y1) / 2);
			else if (a.face == "front") a.at = new V2(x1, (y0 + y1) / 2);
			else a.at = new V2((x0 + x1) / 2, y1);
			a.atZ = zc;
		}
		var op = a.optic;
		if (!op.lensSet) {   // through the longest part (a scope's tube, a sight's housing), at its middle height, end to end
			double best = -1, ym = (y0 + y1) / 2;
			foreach (var b in d.bodies) {
				double bx0 = 1e9, bx1 = -1e9, by0 = 1e9, by1 = -1e9;
				foreach (var p in b.pts) { bx0 = min(bx0, p.x); bx1 = max(bx1, p.x); by0 = min(by0, p.y); by1 = max(by1, p.y); }
				if (bx1 - bx0 > best + 1e-9) { best = bx1 - bx0; ym = (by0 + by1) / 2; }
			}
			op.rear = new V2(x0, ym); op.front = new V2(x1, ym);
		}
		if (op.reticle.Count == 0) op.reticle = defaultReticle(op.kind);
	}

	// ---------------------------------------------------------------- materials
	// density g/cm^3; friction against steel on steel (1); colour; $ per kg of stock; hours to shape against steel
	static readonly List<MaterialInfo> materials_ = new List<MaterialInfo> {
		new MaterialInfo("steel", "Steel", 7.85, 1.0, "#5d636c", 8, 1.0, "Strong and heavy: barrels, bolts, slides, springs."),
		new MaterialInfo("iron", "Iron", 7.2, 1.1, "#4a4c50", 4, 0.9, "Cast iron: cheap and heavy, a little rougher than steel."),
		new MaterialInfo("brass", "Brass", 8.5, 0.8, "#b8953e", 14, 0.9, "Heavier than steel, and slides easily on it: bushings, guards, trim."),
		new MaterialInfo("aluminum", "Aluminum", 2.7, 1.25, "#b9bec6", 7, 0.8, "A third of steel's weight, but grabs when it rubs (galls)."),
		new MaterialInfo("alloy", "Aluminum alloy", 2.81, 1.1, "#3d4148", 16, 0.9, "Aircraft alloy, hard-anodised: light and strong, receivers and rails."),
		new MaterialInfo("wood", "Wood", 0.65, 1.3, "#7a5233", 12, 1.3, "Walnut: light, warm, slow to shape. Stocks and grips."),
		new MaterialInfo("polymer", "Polymer", 1.4, 0.75, "#232427", 9, 0.6, "Glass-filled nylon: light, slippery, quick to make once moulded."),
		new MaterialInfo("rubber", "Rubber", 1.15, 3.0, "#1b1b1c", 6, 0.5, "Grippy and light: recoil pads, grip panels, buffers."),
		new MaterialInfo("glass", "Glass", 2.5, 0.9, "#cfe8f0", 20, 1.2, "Clear and hard: lenses, sight windows. See-through when you pick it."),
		new MaterialInfo("copper", "Copper", 8.96, 1.2, "#b87333", 10, 0.9, "Soft and heavy, carries heat very well; grabs a little when it rubs. Goes green with age."),
		new MaterialInfo("bronze", "Bronze", 8.8, 0.7, "#a8793a", 15, 1.0, "Tin bronze: tough, and slides very easily on steel. Bushings, trigger guards, cannon."),
		new MaterialInfo("gunmetal", "Gunmetal", 8.7, 0.75, "#6e6650", 13, 1.0, "Bronze with a little zinc, cast for old cannon and fittings: strong, slippery, and won't rust."),
		new MaterialInfo("clear", "Clear polymer", 1.2, 0.8, "#d8dde0", 12, 0.6, "Polycarbonate: tough, light and see-through. Magazines you can see the rounds in."),
		// space-age (0.9.24): for energy weapons, where heat is the whole fight
		new MaterialInfo("titanium", "Titanium alloy", 4.43, 1.2, "#8a8f99", 60, 1.4, "Strong as steel at half the weight, and takes heat a little better. Poor at carrying it away.", true),
		new MaterialInfo("ceramic", "Ceramic composite", 3.2, 0.9, "#c9c4b8", 90, 1.6, "Silicon carbide: shrugs off heat that melts metal. An emitter made of it can run far hotter before it melts.", true),
		new MaterialInfo("graphene", "Graphene composite", 1.7, 0.7, "#2b2d33", 220, 1.2, "Carries heat away better than anything: light fins of it cool a gun fast.", true),
		new MaterialInfo("tungsten", "Tungsten", 19.3, 1.0, "#6f7378", 80, 2.0, "Very heavy, melts last of all: an emitter or rails that won't give up.", true),
		new MaterialInfo("phasechange", "Phase-change heat sink", 2.0, 1.0, "#7fa8c0", 150, 0.8, "Cells that melt inside as they warm: they soak up huge heat for their weight. Weak, and no good as an emitter.", true),
		new MaterialInfo("superconductor", "Superconducting coil", 6.4, 1.0, "#6fd0e0", 400, 1.5, "Railgun magnets that waste almost nothing while cold. Once the gun runs past half heat they stop superconducting.", true),
		new MaterialInfo("carbon", "Carbon fibre", 1.6, 0.8, "#1c1e22", 120, 1.0, "Light and stiff: receivers and shrouds. Holds little heat.", true),
	};
	public static List<MaterialInfo> materials() => materials_;
	public static MaterialInfo materialOf(string id) {
		foreach (var x in materials()) if (id == x.id) return x;
		return materials()[0];
	}
	public static double densityOf(BodyDef b) => materialOf(b.material).density * 1e-6;
	public static double boreVolume(BodyDef b) {
		if (!b.barrel.on || !b.barrel.weighed || b.pts.Count < 3) return 0;
		Cartridge c = barrelProfileCart(b.barrel);
		double a = roundAxisAngle(b) * PI / 180, ux = Math.Cos(a), uy = Math.Sin(a), lo = 1e18, hi = -1e18;
		foreach (var p in b.pts) { double s = p.x * ux + p.y * uy; lo = min(lo, s); hi = max(hi, s); }
		double L = max(0.0, hi - lo), bore = b.barrel.muzzle() ? b.barrel.bore : c.bulletDia;
		double ch = b.barrel.muzzle() ? 0 : min(L, c.caseLen), hd = max(bore, c.headDia());
		return PI / 4 * (bore * bore * L + (hd * hd - bore * bore) * ch);
	}
	public static double roughMassKg(BodyDef b) {
		if (b.mass > 0) return b.mass / 1000;
		double a = 0;
		for (int i = 0; i < b.pts.Count; i++) { V2 p = b.pts[i]; V2 q = b.pts[(i + 1) % b.pts.Count]; a += p.x * q.y - q.x * p.y; }
		double v = Math.Abs(a / 2) * b.thick * (b.round ? PI / 4 : 1.0);   // (a turned part fills a quarter-circle less of its box)
		return max(v * 0.1, v - boreVolume(b)) * densityOf(b);
	}
	public static int wearKind(string m) {
		if (m == "" || m == "steel" || m == "iron" || m == "tungsten") return 0;
		if (m == "copper" || m == "brass" || m == "bronze" || m == "gunmetal" || m == "superconductor") return 1;
		if (m == "aluminum" || m == "alloy" || m == "titanium") return 2;
		if (m == "wood") return 3;
		if (m == "glass") return 5;
		return 4;
	}
	static readonly double[] wearK_ = { 0.6, 0.25, 0.2, 0.1, 0.1, 0.05 };
	public static double wearFriction(BodyDef b) {
		// rust is rough and flaky: a fully rusted steel part grips half again as hard; green copper and dull aluminum a little;
		// grime on wood and plastics a touch
		if (b.wear <= 0) return 1;
		return 1 + wearK_[wearKind(b.material)] * b.wear;
	}

	public static int magStackOf(BodyDef b) => b.magStack != 0 ? b.magStack : (b.gen.on ? b.gen.stack : 1);

	// ---------------------------------------------------------------- fire control
	public static bool hasFireControl(Design d) { string why = null; return L.hasFireControl(d, ref why, false); }
	public static bool hasFireControl(Design d, ref string why) => L.hasFireControl(d, ref why, true);
	public static string nextSelector(BreechDef b) {
		if (b.selector.Count == 0) return "";
		int it = b.selector.IndexOf(b.fireMode);
		if (it < 0 || ++it == b.selector.Count) return b.selector[0];
		return b.selector[it];
	}

	// ---------------------------------------------------------------- editor layers
	public static EdLayer layerOf(Design d, int id) {
		foreach (var l in d.layers) if (l.id == id) return l;
		if (id != 0) foreach (var l in d.layers) if (l.id == 0) return l;   // (a layer that's gone: its parts count as Main)
		return new EdLayer();
	}
	public static bool partShown(Design d, BodyDef b) => d.layers.Count == 0 || layerOf(d, max(0, b.edLayer)).visible;
	public static bool partLocked(Design d, BodyDef b) => d.layers.Count != 0 && layerOf(d, max(0, b.edLayer)).locked;
	public static bool partFaint(Design d, BodyDef b) { if (d.layers.Count == 0) return false; EdLayer l = layerOf(d, max(0, b.edLayer)); return l.visible && l.faint; }
	public static bool partPickable(Design d, BodyDef b) => partShown(d, b) && !partLocked(d, b) && !partFaint(d, b);

	public static void magazineLayer(Design d) {
		bool any = false;
		foreach (var b in d.bodies) if (b.magazine) { any = true; break; }
		if (!any) return;
		int id = -1;
		foreach (var l in d.layers) if (l.name == "Magazine") { id = l.id; break; }
		if (id < 0) {
			if (d.layers.Count == 0) d.layers.Add(new EdLayer());   // (Main)
			id = 1; foreach (var l in d.layers) id = max(id, l.id + 1);
			EdLayer nl = new EdLayer(); nl.id = id; nl.name = "Magazine";
			d.layers.Add(nl);
		}
		foreach (var b in d.bodies) if (b.magazine && b.edLayer == 0) b.edLayer = id;
	}
}

file static class L {
	// std::tolower in the "C" locale: ASCII letters only
	public static string asciiLower(string s) {
		var c = s.ToCharArray();
		for (int i = 0; i < c.Length; i++) if (c[i] >= 'A' && c[i] <= 'Z') c[i] = (char)(c[i] + 32);
		return new string(c);
	}
	public static bool hasFireControl(Design d, ref string why, bool wantWhy) {
		if (!d.breech.on || !d.fcgRequired || d.breech.ignition == "striker") return true;
		foreach (var b in d.bodies) if (b.fcg) return true;
		if (wantWhy) why = "No fire control group: tick Fire control on a part (Part tab) (the trigger, say), or draw the trigger, sear and hammer.";
		return false;
	}
}
