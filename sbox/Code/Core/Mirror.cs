// Gunsmith3D - live mirrors: two parts kept as mirror images of each other (see BodyDef::mirror).
// (mirror.cpp)
namespace PolyGun;

public static partial class G {
	public static BodyDef mirrorImage(BodyDef src) {
		BodyDef c = src.Clone();
		fixShape(c);
		if (src.mirrorKind == "line") {
			mirrorBody(c, src.mirrorA, src.mirrorB);
		} else {   // across the gun: the same outline on the far side, its cuts and lean turned round
			double zc = src.mirrorZ;   // (the plane across the gun: 0 = the middle)
			c.z = 2 * zc - c.z;
			c.marks.Clear();   // engravings are each side's own (text copied across would read backwards)
			carve.flipCarvesZ(c);
			c.tiltX = -c.tiltX; c.tiltY = -c.tiltY;
			if (meshShaped(c)) {   // a free 3D mesh: every corner across, every face turned round
				for (int i = 0; i < c.mesh.v.Count; i++) { var v = c.mesh.v[i]; v.z = 2 * zc - v.z; c.mesh.v[i] = v; }
				foreach (var f in c.mesh.f) f.Reverse();
				c.meshRef = copyList(c.pts); c.meshRefZ = c.z; c.meshRefThick = c.thick;
			}
			if (depthShaped(c)) {   // shaped in depth: its near and far faces change places
				int n = c.pts.Count;
				for (int i = 0; i < n; i++) {
					V2 far = new V2(c.pts[i].x + c.depthOff[i].x, c.pts[i].y + c.depthOff[i].y);
					double zn = c.depthZn[i], zf = c.depthZf[i];
					c.depthOff[i] = new V2(c.pts[i].x - far.x, c.pts[i].y - far.y);
					c.pts[i] = far;
					c.depthZn[i] = -zf; c.depthZf[i] = -zn;
				}
				c.depthRef = copyList(c.pts);
			}
		}
		return c;
	}

	public static bool mirrorMatches(BodyDef src, BodyDef other) => L.sameLook(mirrorImage(src), other);

	public static int mirrorPartner(Design d, int bi) {
		if (bi < 0 || bi >= d.bodies.Count || empty(d.bodies[bi].mirror)) return -1;
		int found = -1, count = 0;
		for (int i = 0; i < d.bodies.Count; i++)
			if (i != bi && d.bodies[i].mirror == d.bodies[bi].mirror) { found = i; count++; }
		return count == 1 ? found : -1;   // a pair, or nothing
	}

	public static int syncMirrors(Design d, Design prev = null, int prefer = -1) {
		var pairs = newMap<List<int>>();
		for (int i = 0; i < d.bodies.Count; i++) if (!empty(d.bodies[i].mirror)) L.at(pairs, d.bodies[i].mirror).Add(i);
		int made = 0;
		foreach (var kv in pairs) {
			var ix = kv.Value;
			if (ix.Count != 2) continue;
			int a = ix[0], b = ix[1], src = -1;
			bool inPair = prefer == a || prefer == b;
			if (prev != null) {   // the one that changed; if both did, the preferred one
				bool changed(int i) {
					int pi = prev.bodyIndex(d.bodies[i].id);
					return pi < 0 || !L.sameLook(prev.bodies[pi], d.bodies[i]);
				}
				bool ca = changed(a), cb = changed(b);
				src = ca && !cb ? a : cb && !ca ? b : ca ? (inPair ? prefer : a) : -1;
			} else if (inPair) src = prefer;
			if (src < 0) continue;
			int dst = src == a ? b : a;
			if (mirrorMatches(d.bodies[src], d.bodies[dst])) continue;
			BodyDef img = mirrorImage(d.bodies[src]);
			BodyDef t = d.bodies[dst];
			L.copyLook(img, t);
			if (img.ctrl != "none" && t.ctrl != "none") { t.ctrlPt = img.ctrlPt; t.ctrlDir = img.ctrlDir; }
			made++;
		}
		return made;
	}

	// ---------------------------------------------------------------- mirror planes (0.10.9)
	public static void setMirrorPlane(BodyDef b, int axis, double at) {
		if (axis == 2) { b.mirrorKind = "depth"; b.mirrorZ = at; return; }
		b.mirrorKind = "line"; b.mirrorZ = 0;
		if (axis == 0) { b.mirrorA = new V2(at, 0); b.mirrorB = new V2(at, 100); }   // x = at: front to back
		else { b.mirrorA = new V2(0, at); b.mirrorB = new V2(100, at); }           // y = at: top to bottom
	}
	public static bool mirroredOver(BodyDef b, int axis, double at) {
		if (empty(b.mirror)) return false;
		if (axis == 2) return b.mirrorKind != "line" && L.near(b.mirrorZ, at);
		if (b.mirrorKind != "line") return false;
		if (axis == 0) return L.near(b.mirrorA.x, at) && L.near(b.mirrorB.x, at) && !L.near(b.mirrorA.y, b.mirrorB.y);
		return L.near(b.mirrorA.y, at) && L.near(b.mirrorB.y, at) && !L.near(b.mirrorA.x, b.mirrorB.x);
	}
	public static BodyDef reflectedOver(BodyDef b, int axis, double at) {
		BodyDef t = b.Clone();
		setMirrorPlane(t, axis, at);
		BodyDef r = mirrorImage(t);
		r.mirror = b.mirror; r.mirrorKind = b.mirrorKind; r.mirrorA = b.mirrorA; r.mirrorB = b.mirrorB; r.mirrorZ = b.mirrorZ;
		return r;
	}
	public static int movePlaneMirrors(Design d, int axis, double from, double to) {
		var moved = new List<int>();
		for (int i = 0; i < d.bodies.Count; i++) if (mirroredOver(d.bodies[i], axis, from)) { setMirrorPlane(d.bodies[i], axis, to); moved.Add(i); }
		var done = new List<string>();
		int pairs = 0;
		foreach (int i in moved) {   // each pair once: the first of it stays, the other is mirrored again over the moved plane
			int o = mirrorPartner(d, i);
			if (o < 0 || done.Contains(d.bodies[i].mirror)) continue;
			done.Add(d.bodies[i].mirror);
			syncMirrors(d, null, i);
			pairs++;
		}
		return pairs;
	}
}

file static class L {
	public static bool near(double a, double b) => Math.Abs(a - b) < 1e-6;
	public static bool sameV(V2 a, V2 b) => near(a.x, b.x) && near(a.y, b.y);
	public static bool sameCarve(CarveDef a, CarveDef b) {
		return a.shape == b.shape && sameV(a.at, b.at) && near(a.atZ, b.atZ) && near(a.dx, b.dx) && near(a.dy, b.dy) && near(a.dz, b.dz) &&
			near(Math.IEEERemainder(a.spin - b.spin, 360.0), 0) && near(a.w, b.w) && near(a.h, b.h) && near(a.depth, b.depth);   // (std::remainder)
	}
	// map[k] (made if it isn't there)
	public static V at<K, V>(IDictionary<K, V> d, K k) where V : new() {
		if (!d.TryGetValue(k, out V v)) { v = new V(); d[k] = v; }
		return v;
	}
	// std::vector<std::vector<int>> ==
	public static bool sameFaces(List<List<int>> a, List<List<int>> b) {
		if (a.Count != b.Count) return false;
		for (int i = 0; i < a.Count; i++) {
			if (a[i].Count != b[i].Count) return false;
			for (int k = 0; k < a[i].Count; k++) if (a[i][k] != b[i][k]) return false;
		}
		return true;
	}
	// what a mirror carries over: the shape and the look; how it moves, joins and feeds stays each part's own
	public static void copyLook(BodyDef from, BodyDef to) {
		to.pts = copyList(from.pts); to.rad = copyList(from.rad); to.bulge = copyList(from.bulge); to.carves = copyList(from.carves);
		to.depthOff = copyList(from.depthOff); to.depthZn = copyList(from.depthZn); to.depthZf = copyList(from.depthZf); to.depthRef = copyList(from.depthRef);
		to.mesh = from.mesh.Clone(); to.meshRef = copyList(from.meshRef); to.meshRefZ = from.meshRefZ; to.meshRefThick = from.meshRefThick;
		to.z = from.z; to.thick = from.thick; to.tiltX = from.tiltX; to.tiltY = from.tiltY;
		to.color = from.color; to.texture = from.texture; to.texScale = from.texScale; to.texAngle = from.texAngle; to.bump = from.bump; to.smooth = from.smooth; to.shade = from.shade; to.wear = from.wear;
		to.round = from.round; to.roundSides = from.roundSides; to.roundTurn = from.roundTurn; to.roundSweep = from.roundSweep;
		to.roundAxis = from.roundAxis; to.mass = from.mass;
		to.glows = from.glows; to.glowColor = from.glowColor; to.glowLight = from.glowLight;   // (a mirrored sight dot glows too)
	}
	public static bool sameLook(BodyDef a, BodyDef b) {
		if (a.pts.Count != b.pts.Count || a.carves.Count != b.carves.Count) return false;
		for (int i = 0; i < a.pts.Count; i++) {
			if (!sameV(a.pts[i], b.pts[i])) return false;
			if (!near(i < a.rad.Count ? a.rad[i] : 0, i < b.rad.Count ? b.rad[i] : 0)) return false;
			if (!near(i < a.bulge.Count ? a.bulge[i] : 0, i < b.bulge.Count ? b.bulge[i] : 0)) return false;
		}
		for (int i = 0; i < a.carves.Count; i++) if (!sameCarve(a.carves[i], b.carves[i])) return false;
		if (a.mesh.v.Count != b.mesh.v.Count || !sameFaces(a.mesh.f, b.mesh.f)) return false;
		for (int i = 0; i < a.mesh.v.Count; i++)
			if (!near(a.mesh.v[i].x, b.mesh.v[i].x) || !near(a.mesh.v[i].y, b.mesh.v[i].y) || !near(a.mesh.v[i].z, b.mesh.v[i].z)) return false;
		if (a.depthOff.Count != b.depthOff.Count) return false;
		for (int i = 0; i < a.depthOff.Count; i++)
			if (!sameV(a.depthOff[i], b.depthOff[i]) || !near(a.depthZn[i], b.depthZn[i]) || !near(a.depthZf[i], b.depthZf[i])) return false;
		return near(a.z, b.z) && near(a.thick, b.thick) && near(a.tiltX, b.tiltX) && near(a.tiltY, b.tiltY) && a.color == b.color && near(a.wear, b.wear) &&
			a.texture == b.texture && near(a.texScale, b.texScale) && near(a.texAngle, b.texAngle) && near(a.bump, b.bump) && near(a.smooth, b.smooth) && a.round == b.round &&
			a.roundSides == b.roundSides && near(a.roundTurn, b.roundTurn) && near(a.roundSweep, b.roundSweep) &&
			a.roundAxis == b.roundAxis && near(a.mass, b.mass);
	}
}
