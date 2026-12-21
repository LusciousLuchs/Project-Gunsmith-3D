// Joints in the view (render.cpp's joint drawing, editor.cpp's joint picking and point dragging): pins, springs,
// tracks and magazine wells drawn as wire shapes over the gun. In the designer (Move) a click near one picks it (its
// settings open in the Part tab) and its dots drag: a pin's pivot, a spring's two ends, a track's points and its
// rider's spot, a magazine well's two ends; on the grid unless Alt is held. On the bench pins and springs ride along
// with their parts; tracks and wells are only guides for drawing, so they aren't shown there (as the original).
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public int hoverJoint = -1;
	int jDrag = -1, jDragKind = 0, jDragI = 0;     // the joint point being dragged: joint, kind (1 p, 2 path[i], 3 pa, 4 pb)
	double jDragZ;
	V2 jDragOff, jDragStart;                        // where the press was from the point (so it doesn't jump), and where it started

	static readonly Color JSel = Color.FromBytes(255, 200, 60), JSteel = Color.FromBytes(196, 202, 212), JSpring = Color.FromBytes(176, 190, 208),
		JBuckled = Color.FromBytes(235, 120, 90), JWell = Color.FromBytes(110, 220, 150), JRider = Color.FromBytes(240, 170, 60), JTrack = Color.FromBytes(150, 160, 180);

	bool PartOk(string id, bool pickable) {
		var D = doc.design;
		int i = D.bodyIndex(id);
		if (i < 0) return true;   // the ground
		return pickable ? partPickable(D, D.bodies[i]) : partShown(D, D.bodies[i]);
	}
	double PartZ(string id) { int i = doc.design.bodyIndex(id); return i >= 0 ? doc.design.bodies[i].z : 0; }
	double FrontZ(string id) { int i = doc.design.bodyIndex(id); return i >= 0 ? doc.design.bodies[i].z + Math.Max(1, doc.design.bodies[i].thick) / 2 : 0; }
	bool OnBench => mode == Mode.Test && bench.S != null;
	V2 Cur(string id, V2 p) => OnBench ? sim.designToWorld(bench.S, id, p) : p;

	// a pin's span across the gun (design mm): through every part it holds, or its own length about their middle
	(double z0, double z1) PinSpan(JointDef j) {
		var D = doc.design;
		double z0 = 1e9, z1 = -1e9;
		foreach (var id in jointParts(j)) {
			int bi = D.bodyIndex(id);
			if (bi < 0) continue;
			var b = D.bodies[bi];
			double h = Math.Max(1, b.thick) / 2;
			z0 = Math.Min(z0, b.z - h); z1 = Math.Max(z1, b.z + h);
		}
		if (z0 > z1) { z0 = -1; z1 = 1; }
		if (j.pinLen > 0) { double m = (z0 + z1) / 2; z0 = m - j.pinLen / 2; z1 = m + j.pinLen / 2; }
		return (z0, z1);
	}
	double SpringZ(JointDef j) {
		if (j.kind == "leaf") {
			bool ba = doc.design.bodyIndex(j.a) >= 0, bb = doc.design.bodyIndex(j.b) >= 0;
			return (ba && bb ? (PartZ(j.a) + PartZ(j.b)) / 2 : ba ? PartZ(j.a) : PartZ(j.b)) + 0.3;
		}
		return doc.design.bodyIndex(j.a) >= 0 ? PartZ(j.a) : PartZ(j.b);
	}

	// the points of a joint you can take hold of: kind (as above), index, where (design mm, as it is now) and depth
	List<(int kind, int i, V2 p, double z)> JointHandles(int ji) {
		var D = doc.design;
		var j = D.joints[ji];
		var l = new List<(int, int, V2, double)>();
		switch (j.type) {
			case "pin": l.Add((1, 0, Cur(j.a, j.p), PinSpan(j).z1)); break;
			case "spring": {
				double z = SpringZ(j);
				l.Add((3, 0, Cur(j.a, j.pa), z));
				l.Add((4, 0, j.kind == "leaf" ? Cur(j.a, j.pb) : Cur(j.b, j.pb), z));
				break;
			}
			case "track": {
				double zb = FrontZ(j.b) + 0.02;
				for (int k = 0; k < j.path.Count; k++) l.Add((2, k, Cur(j.b, j.path[k]), zb));
				l.Add((1, 0, Cur(j.a, j.p), Math.Max(FrontZ(j.a), FrontZ(j.b)) + 0.2));
				break;
			}
			case "magwell":   // its seat only with its magazine selected (dragging it moves the magazine, well and all); bends and the exit
				if (j.path.Count >= 2) {
					double z = FrontZ(j.a) + 0.15;
					if (sel >= 0 && sel < D.bodies.Count && D.bodies[sel].id == j.a) l.Add((2, 0, j.path[0], z));
					for (int k = 1; k < j.path.Count; k++) l.Add((2, k, j.path[k], z));
				}
				break;
		}
		return l;
	}
	static bool Draggable(JointDef j) => j.type is "pin" or "spring" or "track" or "magwell";

	// ---------------------------------------------------------------- picking (screen pixels)
	Vector2 Px(V2 p, double z) => Project(Space.FromDesign(p.x, p.y, z), out var s) ? s : new Vector2(-1e6f, -1e6f);
	static float SegDist(Vector2 m, Vector2 a, Vector2 b) {
		var ab = b - a;
		float l2 = ab.x * ab.x + ab.y * ab.y;
		float t = l2 < 1e-6f ? 0 : Math.Clamp(((m.x - a.x) * ab.x + (m.y - a.y) * ab.y) / l2, 0, 1);
		return (m - (a + ab * t)).Length;
	}
	// the joint under the mouse: its index, and which of its points (kind 0: on its line, nothing to drag)
	int PickJoint(Vector2 m, out int kind, out int idx) {
		kind = 0; idx = 0;
		if ((Cam == null && projectOverride == null) || mode != Mode.Build) return -1;
		var D = doc.design;
		int best = -1;
		float bestD = 9;
		for (int ji = 0; ji < D.joints.Count; ji++) {
			var j = D.joints[ji];
			if (!Draggable(j) || !PartOk(j.a, true) || !PartOk(j.b, true)) continue;
			if (j.type == "pin" && j.pinHead == 4 && ji != selJoint) continue;   // hidden pins only once picked
			var hs = JointHandles(ji);
			foreach (var h in hs) {
				float d = (Px(h.p, h.z) - m).Length;
				if (d < bestD) { bestD = d; best = ji; kind = h.kind; idx = h.i; }
			}
			// along its line: a spring between its ends, a track's path (a little behind its dots)
			if (j.type == "spring" && hs.Count == 2) {
				float d = SegDist(m, Px(hs[0].p, hs[0].z), Px(hs[1].p, hs[1].z)) + 3;
				if (d < bestD) { bestD = d; best = ji; kind = 0; idx = 0; }
			} else if (j.type is "track" or "magwell") {
				var path = hs.FindAll(h => h.kind == 2);
				for (int k = 0; k + 1 < path.Count; k++) {
					float d = SegDist(m, Px(path[k].p, path[k].z), Px(path[k + 1].p, path[k + 1].z)) + 3;
					if (d < bestD) { bestD = d; best = ji; kind = 0; idx = 0; }
				}
			}
		}
		return best;
	}

	// a press in the designer (Move): true when it took a joint
	bool JointPressed() {
		int ji = PickJoint(Mouse.Position, out int kind, out int idx);
		if (ji < 0) return false;
		var D = doc.design;
		bool seat = kind == 2 && idx == 0 && D.joints[ji].type == "magwell";   // (the seat: the magazine stays selected and moves)
		if (!seat) { selJoint = ji; SelectPart(-1); }
		jDrag = -1;
		dragKind = 0;
		if (kind == 0) { armedKind = -1; return true; }   // picked only
		var h = JointHandles(ji).Find(q => q.kind == kind && q.i == idx);
		armedKind = kind; armedI = ji; armedV = kind == 2 ? idx : -1;   // (its arrows show once let go)
		jDrag = ji; jDragKind = kind; jDragI = idx; jDragZ = h.z; jDragStart = h.p;
		jDragOff = MouseOnPlane(h.z, out V2 m) ? new V2(h.p.x - m.x, h.p.y - m.y) : new V2(0, 0);
		axisLock = 0;
		dragKind = 6;
		return true;
	}
	void JointDragTo() {
		var D = doc.design;
		if (!dragLive || jDrag < 0 || jDrag >= D.joints.Count) return;
		if (!MouseOnPlane(jDragZ, out V2 m)) return;
		var p = Snap(new V2(m.x + jDragOff.x, m.y + jDragOff.y), Alt);
		var j = D.joints[jDrag];
		V2 p0 = jDragStart;
		if (axisLock == 1) p.y = p0.y;   // X: only along; Y: only up and down
		if (axisLock == 2) p.x = p0.x;
		if (axisLock == 0 && Shift) {    // Shift: in a straight line from where it started (level, upright or 45 degrees)
			double ddx = p.x - p0.x, ddy = p.y - p0.y, q = Math.Round(Math.Atan2(ddy, ddx) / (Math.PI / 4)) * (Math.PI / 4), l = ddx * Math.Cos(q) + ddy * Math.Sin(q);
			p = new V2(Math.Abs(Math.Cos(q)) < 1e-9 ? p0.x : p0.x + l * Math.Cos(q), Math.Abs(Math.Sin(q)) < 1e-9 ? p0.y : p0.y + l * Math.Sin(q));
		}
		if (j.type != "magwell") p = SnapJointPoint(jDrag, p, jDragZ);   // onto a corner, the middle or a hole of a part it holds
		switch (jDragKind) {
			case 1: j.p = p; break;
			case 2:
				if (j.type == "magwell" && jDragI == 0 && j.path.Count > 0) {   // the seat: the magazine (and what's welded to it) moves, its well with it
					double dx = p.x - j.path[0].x, dy = p.y - j.path[0].y;
					int mi = D.bodyIndex(j.a);
					if (mi >= 0 && (dx != 0 || dy != 0)) { foreach (int k in weldedWith(D, mi)) doc.MoveBody(k, dx, dy); doc.version++; }
				} else if (jDragI >= 0 && jDragI < j.path.Count) j.path[jDragI] = p;
				break;
			case 3: j.pa = p; break;
			case 4: j.pb = p; break;
		}
		doc.version++;
		if (j.type == "spring" && j.kind != "leaf") liveText = $"{Math.Sqrt((j.pb.x - j.pa.x) * (j.pb.x - j.pa.x) + (j.pb.y - j.pa.y) * (j.pb.y - j.pa.y)):0.#} mm long (free length {j.rest:0.#} mm)";
		else liveText = $"{p.x:0.#}, {p.y:0.#} mm";
	}
	void JointReleased() {
		liveText = "";
		if (dragLive && jDrag >= 0) {
			var D = doc.design;
			bool seat = jDragKind == 2 && jDragI == 0 && jDrag < D.joints.Count && D.joints[jDrag].type == "magwell";
			doc.nextLabel = seat ? "Moved " + NameOf(D.joints[jDrag].a) : jDrag < D.joints.Count ? "Moved a " + D.joints[jDrag].type + "'s point" : null;
			doc.Commit(seat ? sel : -1);
		}
		jDrag = -1;
		jointSnap = default;
		axisLock = 0;
	}

	// ---------------------------------------------------------------- drawing
	void Ln(V2 a, double za, V2 b, double zb, Color c, bool top) =>
		DebugOverlay.Line(Space.FromDesign(a.x, a.y, za), Space.FromDesign(b.x, b.y, zb), c, 0, default, top);
	void Ring(V2 c, double z, double r, Color col, bool top, int n = 20) {
		for (int k = 0; k < n; k++) {
			double a0 = k * 2 * Math.PI / n, a1 = (k + 1) * 2 * Math.PI / n;
			Ln(new V2(c.x + Math.Cos(a0) * r, c.y + Math.Sin(a0) * r), z, new V2(c.x + Math.Cos(a1) * r, c.y + Math.Sin(a1) * r), z, col, top);
		}
	}
	// a helix from a to b (design mm, both at depth z): radius r, n turns, bowed sideways by bow (mm) in the middle
	void Coil(V2 a, V2 b, double z, double r, double turns, Color c, bool top, double bow = 0) {
		double dx = b.x - a.x, dy = b.y - a.y, L = Math.Sqrt(dx * dx + dy * dy);
		if (L < 1e-6) return;
		double ux = dx / L, uy = dy / L, sx = -uy, sy = ux;   // along, and across in the side view
		if (sy > 0) { sx = -sx; sy = -sy; }                   // (bowed upward in the view)
		int n = Math.Clamp((int)(Math.Max(1, turns) * 14), 24, 420);
		V2 prev = default; double pz = 0;
		for (int k = 0; k <= n; k++) {
			double t = (double)k / n, ang = t * Math.Max(1, turns) * 2 * Math.PI, bw = bow * Math.Sin(Math.PI * t);
			var p = new V2(a.x + dx * t + sx * (Math.Cos(ang) * r + bw), a.y + dy * t + sy * (Math.Cos(ang) * r + bw));
			double pzk = z + Math.Sin(ang) * r;
			if (k > 0) Ln(prev, pz, p, pzk, c, top);
			prev = p; pz = pzk;
		}
	}
	void Dot(V2 p, double z, Color c) {   // a handle: a small ring about 5 px across, facing the side
		var at = Space.FromDesign(p.x, p.y, z);
		double r = 4.5 / PxPerMM(at);
		Ring(p, z, r, c, true, 12);
		Ring(p, z, r * 0.45, c, true, 8);
	}

	public void DrawJoints() {
		var D = doc.design;
		bool building = mode == Mode.Build;
		if (!building && bench.S == null) return;
		for (int ji = 0; ji < D.joints.Count; ji++) {
			var j = D.joints[ji];
			if (building && (!PartOk(j.a, false) || !PartOk(j.b, false))) continue;   // (a hidden editor layer: its springs and pins too)
			bool selJ = building && ji == selJoint, hot = building && ji == hoverJoint && !selJ, top = selJ || hot;
			Color Lift(Color c) => selJ ? JSel : hot ? Color.Lerp(c, Color.White, 0.45f) : c;
			switch (j.type) {
				case "pin": {
					if (j.pinHead == 4 && !selJ) continue;   // hidden
					var (z0, z1) = PinSpan(j);
					V2 p = Cur(j.a, j.p);
					double r = Math.Max(0.3, j.pinDia / 2);
					Color pc = Lift(string.IsNullOrEmpty(j.pinColor) ? JSteel : Models.Hex(j.pinColor, JSteel));
					if (j.pinHead == 4) pc = pc.WithAlpha(0.5f);
					Ring(p, z1 + 0.05, r, pc, top);
					Ring(p, z0 - 0.05, r, pc, top);
					for (int k = 0; k < 4; k++) {
						double a = k * Math.PI / 2;
						var q = new V2(p.x + Math.Cos(a) * r, p.y + Math.Sin(a) * r);
						Ln(q, z0 - 0.05, q, z1 + 0.05, pc, top);
					}
					if (j.pinHead == 1) { Ring(p, z1 + 0.1, r * 1.7, pc, top); Ring(p, z0 - 0.1, r * 1.7, pc, top); }
					else if (j.pinHead == 2) { Ring(p, z1 + 0.1, r * 1.45, pc, top, 24); Ring(p, z0 - 0.1, r * 1.45, pc, top, 24); }
					else if (j.pinHead == 3) Ln(new V2(p.x, p.y - r), z0, new V2(p.x, p.y - r), z1, pc.Darken(0.6f), top);   // a roll pin's slit
					break;
				}
				case "track": {
					if (!building) continue;
					bool mine = selJ || (sel >= 0 && sel < D.bodies.Count && (D.bodies[sel].id == j.a || D.bodies[sel].id == j.b));
					double zb = FrontZ(j.b) + 0.02;
					Color tc = selJ ? JSel : hot ? Color.Lerp(JTrack, Color.White, 0.45f) : mine ? JTrack : JTrack.WithAlpha(0.35f);
					for (int k = 0; k + 1 < j.path.Count; k++) Ln(Cur(j.b, j.path[k]), zb, Cur(j.b, j.path[k + 1]), zb, tc, mine || top);
					if (mine || top) {
						V2 f = Cur(j.a, j.p);
						double z = Math.Max(FrontZ(j.a), FrontZ(j.b)) + 0.2;
						Ln(f, -z, f, z, JRider, true);
					}
					break;
				}
				case "magwell": {
					if (!building || j.path.Count < 2) continue;
					double z = FrontZ(j.a) + 0.15;
					Color mc = Lift(JWell);
					V2 a = j.path[0], b = j.path[^1];
					const int n = 14;
					for (int k = 0; k < n; k += 2) {
						double t0 = (double)k / n, t1 = (double)(k + 1) / n;
						Ln(new V2(a.x + (b.x - a.x) * t0, a.y + (b.y - a.y) * t0), z, new V2(a.x + (b.x - a.x) * t1, a.y + (b.y - a.y) * t1), z, mc, true);
					}
					break;
				}
				case "spring": {
					double z = SpringZ(j);
					if (j.kind == "leaf") {
						V2 root = Cur(j.a, j.pa), tip = Cur(j.a, j.pb), contact = Cur(j.b, j.pb);
						var mid = new V2(((root.x + tip.x) / 2) * 0.4 + ((root.x + contact.x) / 2) * 0.6, ((root.y + tip.y) / 2) * 0.4 + ((root.y + contact.y) / 2) * 0.6);
						Color lc = Lift(JSpring);
						Ln(root, z, mid, z, lc, top);
						Ln(mid, z, contact, z, lc, top);
						break;
					}
					V2 a = Cur(j.a, j.pa), b = Cur(j.b, j.pb);
					bool buckled = false;
					double bowM = 0;
					if (!building) foreach (var J in bench.S.joints) if (J.defIndex == ji) { buckled = J.buckled; bowM = J.bow; }
					Color sc = Lift(buckled ? JBuckled : string.IsNullOrEmpty(j.springColor) ? JSpring : Models.Hex(j.springColor, JSpring));
					double cr = Math.Max(0.3, j.coilDia / 2);
					if (j.rod) {   // its own guide rod: fixed to one end, pointing along the spring
						V2 from = j.rodAt == 0 ? a : b, to = j.rodAt == 0 ? b : a;
						double dx = to.x - from.x, dy = to.y - from.y, L = Math.Sqrt(dx * dx + dy * dy);
						if (L > 1e-6) {
							double len = springRodLen(j), rr = springRodDia(j) / 2;
							var end = new V2(from.x + dx / L * len, from.y + dy / L * len);
							Color rc = string.IsNullOrEmpty(j.rodColor) ? Color.FromBytes(150, 156, 166) : Models.Hex(j.rodColor, Color.Gray);
							double nx = -dy / L * rr, ny = dx / L * rr;
							Ln(new V2(from.x + nx, from.y + ny), z, new V2(end.x + nx, end.y + ny), z, rc, top);
							Ln(new V2(from.x - nx, from.y - ny), z, new V2(end.x - nx, end.y - ny), z, rc, top);
							Ln(from, z + rr, end, z + rr, rc, top);
							Ln(from, z - rr, end, z - rr, rc, top);
						}
					}
					Coil(a, b, z, cr, j.turns, sc, top, buckled ? bowM * 1000 : 0);
					break;
				}
			}
			if (selJ) foreach (var h in JointHandles(ji)) Dot(h.p, h.z, h.kind == 1 && j.type == "track" ? JRider : Color.White);
		}
	}

	// the joint under the mouse while nothing is held (designer, Move)
	void JointHover() {
		hoverJoint = -1;
		if (mode != Mode.Build || tool != Tool.Move) return;
		hoverJoint = PickJoint(Mouse.Position, out _, out _);
		if (hoverJoint >= 0) hover = -1;
	}
}
