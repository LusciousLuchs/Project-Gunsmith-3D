// Gunsmith3D - Picatinny rails and attachment points (see mounts.hpp).
// (mounts.cpp)
namespace PolyGun;

public static partial class mounts {

	public static int railSlotCount(double L) { return L < SLOT_WIDTH + 2 ? 0 : (int)Math.Floor((L - SLOT_WIDTH - 2) / SLOT_PITCH) + 1; }

	public static List<double> railSlots(BodyDef r) {
		double L = hypot(r.rail.b.x - r.rail.a.x, r.rail.b.y - r.rail.a.y);
		int n = railSlotCount(L);
		var s = new List<double>();
		double s0 = (L - (n - 1) * SLOT_PITCH) / 2;
		for (int k = 0; k < n; k++) s.Add(s0 + k * SLOT_PITCH);
		return s;
	}

	public static BodyDef makeRail(V2 a, V2 b, int face, double z) {
		BodyDef r = new BodyDef();
		double Ln = hypot(b.x - a.x, b.y - a.y);
		if (Ln < 1e-6) { b = new V2(a.x + 20, a.y); Ln = 20; }
		V2 t = new V2((b.x - a.x) / Ln, (b.y - a.y) / Ln);
		V2 up = new V2(t.y, -t.x);                      // perpendicular, in the side view: the one pointing up (y down) ...
		if (up.y > 1e-9 || (Math.Abs(up.y) < 1e-9 && up.x < 0)) up = new V2(-up.x, -up.y);   // ... or, for an upright rail, forward
		face = clamp(face, 0, 3);
		r.rail.on = true; r.rail.a = a; r.rail.b = b; r.rail.face = face;
		r.name = "Picatinny rail"; r.color = "#2a2d31"; r.layer = "ABC";
		const double W = RAIL_WIDTH, H = RAIL_HEIGHT;
		V2 at(double s, V2 n, double off) { return new V2(a.x + t.x * s + n.x * off, a.y + t.y * s + n.y * off); }
		csg.P3 t3 = new csg.P3(t.x, t.y, 0);
		var slots = new List<double>();
		{
			int n = railSlotCount(Ln);
			double s0 = (Ln - (n - 1) * SLOT_PITCH) / 2;
			for (int k = 0; k < n; k++) slots.Add(s0 + k * SLOT_PITCH);
		}
		if (face <= 1) {   // on top (or underneath): the drawn line is the surface it stands on; its mounting face is H out
			V2 n = face == 0 ? up : new V2(-up.x, -up.y);   // out of the mounting face
			r.pts = new List<V2> { at(0, n, 0), at(Ln, n, 0), at(Ln, n, H), at(0, n, H) };
			r.thick = W; r.z = z;
			foreach (double s in slots) {   // the cross slots, from the mounting face in
				CarveDef c = L.cutAlong(new csg.P3(-n.x, -n.y, 0), t3);
				c.at = at(s, n, H); c.atZ = 0; c.w = SLOT_WIDTH; c.h = W + 2; c.depth = SLOT_DEPTH; c.name = "Slot";
				r.carves.Add(c);
			}
			foreach (int sd in new[] { 1, -1 }) {   // the dovetail: a groove along each side under the top
				CarveDef c = L.cutAlong(new csg.P3(0, 0, -1.0 * sd), t3);
				c.at = at(Ln / 2, n, H - 4.8); c.atZ = sd * W / 2; c.w = Ln + 2; c.h = 2.8; c.depth = 2.8; c.name = "Dovetail";
				r.carves.Add(c);
			}
		} else {           // on a side: the drawn line is its middle, the bar lies flat against the gun's side
			double sd = face == 2 ? 1 : -1;  // which side its mounting face looks
			r.pts = new List<V2> { at(0, up, W / 2), at(Ln, up, W / 2), at(Ln, up, -W / 2), at(0, up, -W / 2) };
			r.thick = H; r.z = z;
			foreach (double s in slots) {
				CarveDef c = L.cutAlong(new csg.P3(0, 0, -sd), t3);
				c.at = at(s, up, 0); c.atZ = sd * H / 2; c.w = SLOT_WIDTH; c.h = W + 2; c.depth = SLOT_DEPTH; c.name = "Slot";
				r.carves.Add(c);
			}
			foreach (int e in new[] { 1, -1 }) {
				V2 n = new V2(up.x * e, up.y * e);
				CarveDef c = L.cutAlong(new csg.P3(-n.x, -n.y, 0), t3);
				c.at = at(Ln / 2, up, e * W / 2); c.atZ = sd * (H / 2 - 4.8); c.w = Ln + 2; c.h = 2.8; c.depth = 2.8; c.name = "Dovetail";
				r.carves.Add(c);
			}
		}
		r.mass = Ln * H * W * 0.0027 * 0.8;   // aluminium, less the slots and grooves
		return r;
	}

	public static void regenRail(BodyDef r) {
		BodyDef n = makeRail(r.rail.a, r.rail.b, r.rail.face, r.z);
		n.id = r.id; n.name = r.name; n.color = r.color; n.texture = r.texture; n.texScale = r.texScale; n.texAngle = r.texAngle;
		n.@fixed = r.@fixed; n.weld = r.weld; n.layer = r.layer; n.mounts = copyList(r.mounts); n.rail.@base = r.rail.@base;
		n.marks = cloneList(r.marks);
		L.assignBody(r, n);   // r = n
	}

	public static double sideRailZ(BodyDef @base, int face) {
		if (face <= 1) return @base.z;
		return @base.z + (face == 2 ? 1 : -1) * (@base.thick / 2 + RAIL_HEIGHT / 2);
	}

	public static List<string> commonMountTypes() {
		return L.mountTypes;
	}

	public static void moveMounts(BodyDef d, double dx, double dy) {
		for (int i = 0; i < d.mounts.Count; i++) { var m = d.mounts[i]; m.at.x += dx; m.at.y += dy; d.mounts[i] = m; }
		if (d.rail.on) { d.rail.a.x += dx; d.rail.a.y += dy; d.rail.b.x += dx; d.rail.b.y += dy; }
	}
	public static void rotateMounts(BodyDef d, V2 c, double deg) {
		double a = deg * L.PI_M / 180, cs = Math.Cos(a), sn = Math.Sin(a);
		void rot(ref V2 p) { double x = p.x - c.x, y = p.y - c.y; p = new V2(c.x + x * cs - y * sn, c.y + x * sn + y * cs); }
		for (int i = 0; i < d.mounts.Count; i++) {
			var m = d.mounts[i];
			rot(ref m.at);
			double nx = m.nx * cs - m.ny * sn, ny = m.nx * sn + m.ny * cs;
			m.nx = nx; m.ny = ny;
			d.mounts[i] = m;
		}
		if (d.rail.on) { rot(ref d.rail.a); rot(ref d.rail.b); }
	}
}

file static class L {
	public const double PI_M = 3.14159265358979323846;

	// a cut going in along d whose shape's u axis lies along t (both 3D, design axes: x forward, y down, z right)
	public static CarveDef cutAlong(csg.P3 d, csg.P3 t) {
		CarveDef c = new CarveDef();
		c.shape = "rect"; c.dx = d.x; c.dy = d.y; c.dz = d.z; c.spin = 0;
		carve.frame(c, out csg.P3 u0, out csg.P3 v0, out csg.P3 dd);
		c.spin = Math.Atan2(t.x * v0.x + t.y * v0.y + t.z * v0.z, t.x * u0.x + t.y * u0.y + t.z * u0.z) * 180 / PI_M;
		return c;
	}

	// (C++'s static list, kept once)
	public static readonly List<string> mountTypes = new List<string> { "Bayonet lug", "Warsaw Pact side rail", "Muzzle thread", "Sling point",
		"Optic cut", "M-LOK", "KeyMod", "Dovetail (11 mm)", "Dovetail (3/8 in)" };

	// C++'s `r = n` on a BodyDef& (n is a fresh part nobody else holds, so its containers are taken as they are).
	// Every BodyDef field: keep this in step with Design.Types.cs.
	public static void assignBody(BodyDef r, BodyDef n) {
		r.id = n.id; r.name = n.name; r.@fixed = n.@fixed; r.layer = n.layer; r.thick = n.thick; r.z = n.z; r.mass = n.mass;
		r.material = n.material; r.damp = n.damp; r.color = n.color; r.texture = n.texture; r.texScale = n.texScale;
		r.texAngle = n.texAngle; r.bump = n.bump; r.wear = n.wear; r.ghost = n.ghost; r.opacity = n.opacity; r.shade = n.shade;
		r.barrel = n.barrel; r.rail = n.rail; r.mounts = n.mounts; r.tiltX = n.tiltX; r.tiltY = n.tiltY; r.rotZ = n.rotZ;
		r.smooth = n.smooth; r.acrossMin = n.acrossMin; r.acrossMax = n.acrossMax; r.acrossK = n.acrossK; r.swing = n.swing;
		r.nameAuto = n.nameAuto; r.bolt = n.bolt; r.edLayer = n.edLayer; r.counter = n.counter; r.counterColor = n.counterColor;
		r.cnt = n.cnt; r.glows = n.glows; r.glowColor = n.glowColor; r.glowLight = n.glowLight; r.heatSink = n.heatSink;
		r.magnet = n.magnet; r.fcg = n.fcg; r.rollOn = n.rollOn; r.rollMin = n.rollMin; r.rollMax = n.rollMax; r.handle = n.handle;
		r.lugs = n.lugs; r.handleShape = n.handleShape; r.handleKnob = n.handleKnob; r.handleAt = n.handleAt;
		r.handleRest = n.handleRest; r.knobSize = n.knobSize; r.handleColor = n.handleColor; r.magazine = n.magazine;
		r.magFixed = n.magFixed; r.sideways = n.sideways; r.roundPath = n.roundPath; r.roundStyle = n.roundStyle;
		r.tubeFeed = n.tubeFeed; r.magCap = n.magCap; r.lipHeight = n.lipHeight; r.lipRelease = n.lipRelease;
		r.magSpring = n.magSpring; r.magStack = n.magStack; r.roundSet = n.roundSet; r.feedSet = n.feedSet;
		r.roundAngle = n.roundAngle; r.feedAngle = n.feedAngle; r.doubleFeed = n.doubleFeed; r.feedPawl = n.feedPawl;
		r.pawlStroke = n.pawlStroke; r.clip = n.clip; r.clipSize = n.clipSize; r.gen = n.gen; r.ctrl = n.ctrl; r.key = n.key;
		r.ctrlPt = n.ctrlPt; r.ctrlDir = n.ctrlDir; r.ctrlForce = n.ctrlForce; r.pts = n.pts; r.rad = n.rad; r.bulge = n.bulge;
		r.carves = n.carves; r.hollow = n.hollow; r.depthOff = n.depthOff; r.depthZn = n.depthZn; r.depthZf = n.depthZf;
		r.depthRef = n.depthRef; r.mesh = n.mesh; r.meshRef = n.meshRef; r.meshRefZ = n.meshRefZ; r.meshRefThick = n.meshRefThick;
		r.meshSig = n.meshSig; r.marks = n.marks; r.markRef = n.markRef; r.markRefZ = n.markRefZ; r.markRefThick = n.markRefThick;
		r.weld = n.weld; r.mirror = n.mirror; r.mirrorKind = n.mirrorKind; r.mirrorA = n.mirrorA; r.mirrorB = n.mirrorB;
		r.mirrorZ = n.mirrorZ; r.round = n.round; r.roundSides = n.roundSides; r.roundTurn = n.roundTurn;
		r.roundSweep = n.roundSweep; r.roundAxis = n.roundAxis; r.roundAxisDeg = n.roundAxisDeg;
	}
}
