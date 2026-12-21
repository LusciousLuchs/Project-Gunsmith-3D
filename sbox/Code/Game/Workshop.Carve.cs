// The Holes tool (carvetool.cpp): a press on any part's surface, from any side, starts a cut straight into that face.
// Held and dragged, the drag sizes it; a plain click sizes it by moving the mouse until the next click. Then (not for
// round holes) the mouse turns it about its middle, 15 degree steps (Alt: free), and a click (Enter: as it is) cuts it.
// Every shape: circle, half circle, rectangle, triangle and the round-over (a square's corner less the circle through
// it). The entry point snaps along each axis lying in the face to the part's middle, its other cuts and its corners
// (about 7 pixels on screen; Alt: free), else the grid, and what it lined up with is drawn as guides. The selected
// part's cuts show with dots: a dot dragged moves its cut across the face it goes into; "Pick cuts in the view" lets a
// press on a cut (its dot, or inside where it goes in or ends: the smallest wins) pick and drag it with any tool. Also
// the Mount tool: a click on a part's surface puts an attachment point there (or picks one already there).
using Sandbox;
using P3 = PolyGun.csg.P3;

namespace PolyGun;

public sealed partial class Workshop {
	public double holeH = 6;                  // a cut's height across (not circles; holeSize is its width)
	Vector2 holeAnchor;                       // where the hole's first click was (a later click sizes it from there)
	public int selCarve { get => PartPanel.selCarve; set => PartPanel.selCarve = value; }   // the selected part's picked cut (shared with its card's list)
	public bool cutPick;                      // "Pick cuts in the view": a press on a cut picks it, with any tool
	public string mountType { get => PartPanel.mountType; set => PartPanel.mountType = value; }   // the kind of attachment point the Mount tool puts down
	public int selMount { get => PartPanel.selMount; set => PartPanel.selMount = value; }   // the selected part's picked attachment point
	int holeStage;                            // 0 pressed (a drag sizes it), 1 sized by moving the mouse, 2 turned by it
	CarveDef holeSized;
	double holeAng0;
	(double x, double y, double z) holeP, holeN;   // where the press hit (design mm) and the face's outward way
	bool carveMoving;                         // dragging a cut by its dot
	int carveMoveIdx = -1;
	CarveDef carveMove0;
	(double x, double y, double z) carveGrab;
	readonly List<(int axis, string what)> carveGuides = new();
	int guideBody = -1;
	CarveDef guideCut;

	static readonly Color CBright = Color.FromBytes(255, 190, 70), CHot = Color.FromBytes(120, 220, 255), CGuide = Color.FromBytes(235, 90, 220);

	// a design point of part i (its z from the part's middle) in the world: in the designer every part is where drawn
	Vector3 CW(int i, double x, double y, double zRel) => Space.FromDesign(x, y, doc.design.bodies[i].z + zRel);
	bool CS(int i, double x, double y, double zRel, out Vector2 s) => Project(CW(i, x, y, zRel), out s);

	// the part's surface under the mouse: which, where (design mm) and its outward way (toward the eye)
	bool CarvePick(out int body, out (double x, double y, double z) p, out (double x, double y, double z) n) {
		body = -1; p = default; n = default;
		if (view == null || !RayAt(Mouse.Position, out var ray)) return false;
		var h = view.Pick(ray, out float t, out Vector3 nW, Pickable);
		if (h == null) return false;
		body = h.tmpl;
		p = Space.ToDesign(ray.Position + ray.Forward * t);
		n = DirD(nW);
		return true;
	}

	// ---------------------------------------------------------------- snapping
	static double CCoord(CarveDef c, int k) => k == 0 ? c.at.x : k == 1 ? c.at.y : c.atZ;
	static void CSetCoord(ref CarveDef c, int k, double v) { if (k == 0) c.at = new V2(v, c.at.y); else if (k == 1) c.at = new V2(c.at.x, v); else c.atZ = v; }
	static void CExtent(BodyDef b, int k, out double lo, out double hi) {
		if (k == 2) { lo = -b.thick / 2; hi = b.thick / 2; return; }
		lo = 1e30; hi = -1e30;
		foreach (var p in b.pts) { double v = k == 0 ? p.x : p.y; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
	}
	void SnapCarve(int i, ref CarveDef c, int skip) {
		carveGuides.Clear(); guideBody = -1;
		if (Alt) return;
		var b = doc.design.bodies[i];
		double[] d = { c.dx, c.dy, c.dz };
		double L = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
		if (L < 1e-9) return;
		bool on0 = CS(i, c.at.x, c.at.y, c.atZ, out var s0);
		for (int k = 0; k < 3; k++) {
			if (Math.Abs(d[k] / L) > 0.15) continue;   // (this axis runs into the part, not across the face)
			double ppm = 1;   // how many mm the snapping reaches: about 7 pixels on screen
			if (on0 && CS(i, c.at.x + (k == 0 ? 1 : 0), c.at.y + (k == 1 ? 1 : 0), c.atZ + (k == 2 ? 1 : 0), out var s1)) ppm = Math.Max(1e-3, (s1 - s0).Length);
			double tol = Math.Clamp(7 / ppm, 0.05, 25.0);
			double v = CCoord(c, k), best = v, bd = tol;
			string what = null;
			void Consider(double t, string w) { if (Math.Abs(t - v) < bd) { bd = Math.Abs(t - v); best = t; what = w; } }
			CExtent(b, k, out double lo, out double hi);
			if (hi >= lo) Consider((lo + hi) / 2, "the middle");
			if (b.round && k < 2) { var ax = carve.roundAxis(b); if (Math.Abs(k == 0 ? ax.dir.x : ax.dir.y) < 0.2) Consider(k == 0 ? ax.o.x : ax.o.y, "the middle"); }
			for (int q = 0; q < b.carves.Count; q++) if (q != skip) Consider(CCoord(b.carves[q], k), "in line with a cut");
			if (k < 2) foreach (var p in b.pts) Consider(k == 0 ? p.x : p.y, "in line with a corner");
			if (what != null) { CSetCoord(ref c, k, best); carveGuides.Add((k, what)); }
			else CSetCoord(ref c, k, Math.Round(v / GRID) * GRID);
		}
		if (carveGuides.Count > 0) { guideBody = i; guideCut = c; }
	}
	// the guides: a line across the part's face through the cut, for each axis it lined up on
	void DrawCarveGuides() {
		var D = doc.design;
		if (guideBody < 0 || guideBody >= D.bodies.Count) return;
		var b = D.bodies[guideBody];
		var c = guideCut;
		double[] d = { c.dx, c.dy, c.dz };
		double L = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
		if (L < 1e-9) return;
		foreach (var g in carveGuides) {
			int m = -1;   // along the other axis that lies in the face
			for (int k = 0; k < 3; k++) if (k != g.axis && Math.Abs(d[k] / L) <= 0.15) m = k;
			if (m < 0) continue;
			CExtent(b, m, out double lo, out double hi);
			double pad = (hi - lo) * 0.08 + 2;
			CarveDef a = c, e = c;
			CSetCoord(ref a, m, lo - pad); CSetCoord(ref e, m, hi + pad);
			if (CS(guideBody, a.at.x, a.at.y, a.atZ, out var sa) && CS(guideBody, e.at.x, e.at.y, e.atZ, out var se)) SThick(sa, se, CGuide, 2);
		}
		if (carveGuides.Count > 0 && CS(guideBody, c.at.x, c.at.y, c.atZ, out var s)) {
			string t = carveGuides[0].what;
			if (carveGuides.Count > 1 && carveGuides[1].what != t) t += ", " + carveGuides[1].what;
			SText(s + new Vector2(10, -22), t, 12, CGuide);
		}
	}

	// ---------------------------------------------------------------- the cut a press makes
	// straight into the face pressed on (n: its outward way), the tool's shape, size and depth
	CarveDef CarveAt(int i, (double x, double y, double z) p, (double x, double y, double z) n) {
		var c = new CarveDef();
		c.shape = holeShape;
		c.w = holeSize; c.h = c.shape == "circle" ? holeSize : holeH;
		var d = doc.design.bodies[i];
		c.at = new V2(p.x, p.y);
		c.atZ = p.z - d.z;
		c.dx = -n.x; c.dy = -n.y; c.dz = -n.z;   // into the surface
		static double r3(double v) => Math.Abs(v) < 1e-4 ? 0 : v;
		c.dx = r3(c.dx); c.dy = r3(c.dy); c.dz = r3(c.dz);
		c.depth = holeThrough ? 0 : holeDepth;
		if (d.round) {   // into the end of a round part (a barrel, a rod), close to its middle: right on its centre line, so a bore lines up
			var ax = carve.roundAxis(d);
			double l = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
			if (l > 0 && Math.Abs((c.dx * ax.dir.x + c.dy * ax.dir.y) / l) > 0.95) {
				double s = (c.at.x - ax.o.x) * ax.dir.x + (c.at.y - ax.o.y) * ax.dir.y;
				V2 onAxis = new V2(ax.o.x + ax.dir.x * s, ax.o.y + ax.dir.y * s);
				double off = Math.Sqrt(Math.Pow(c.at.x - onAxis.x, 2) + Math.Pow(c.at.y - onAxis.y, 2) + c.atZ * c.atZ);
				if (off < Math.Max(1.5, ax.R * 0.35)) {
					double sgn = c.dx * ax.dir.x + c.dy * ax.dir.y > 0 ? 1 : -1;   // straight down the axis, the way it was going in
					c.at = onAxis; c.atZ = 0; c.dx = ax.dir.x * sgn; c.dy = ax.dir.y * sgn; c.dz = 0;
				}
			}
		}
		SnapCarve(i, ref c, -1);
		return c;
	}
	// where the mouse meets the plane through a cut's entry point, across its direction (design mm, z from the part's middle)
	bool OnCutPlane(int i, CarveDef c, out (double x, double y, double z) q) {
		q = default;
		if (!RayAt(Mouse.Position, out var r)) return false;
		var o = CW(i, c.at.x, c.at.y, c.atZ);
		var n = DirW(c.dx, c.dy, c.dz);
		float den = Vector3.Dot(r.Forward, n);
		if (MathF.Abs(den) < 1e-5f) return false;
		float t = Vector3.Dot(o - r.Position, n) / den;
		var p = Space.ToDesign(r.Position + r.Forward * t);
		q = (p.x, p.y, p.z - doc.design.bodies[i].z);
		return true;
	}
	// sized by how far the cursor has gone across the surface from the press
	CarveDef DragCarve() {
		var c = CarveAt(holeBody, holeP, holeN);
		if ((Mouse.Position - holeAnchor).Length < 4) return c;
		var flat = c;
		if (!OnCutPlane(holeBody, flat, out var q)) return c;
		var off = new P3(q.x - c.at.x, q.y - c.at.y, q.z - c.atZ);
		carve.frame(c, out P3 u, out P3 v, out _);
		double du = Math.Abs(csg.dot(off, u)), dv = Math.Abs(csg.dot(off, v));
		double step = Alt ? 0.1 : GRID;
		double Sn(double x) => Math.Max(step, Math.Round(x / step) * step);
		if (c.shape == "circle") c.w = c.h = Sn(2 * Math.Sqrt(du * du + dv * dv));
		else { c.w = Sn(2 * du); c.h = Sn(2 * dv); }
		return c;
	}
	// the mouse's angle about the cut's middle, on the face it goes into, in its unturned frame (degrees)
	double MouseAngle(CarveDef c) {
		if (!OnCutPlane(holeBody, c, out var q)) return holeAng0;
		var flat = c; flat.spin = 0;
		var off = new P3(q.x - c.at.x, q.y - c.at.y, q.z - c.atZ);
		carve.frame(flat, out P3 u, out P3 v, out _);
		double a = csg.dot(off, u), b = csg.dot(off, v);
		if (Math.Sqrt(a * a + b * b) < 1e-6) return holeAng0;
		return Math.Atan2(b, a) * 180 / Math.PI;
	}
	CarveDef TurnedCut() {
		var c = holeSized;
		double turn = MouseAngle(holeSized) - holeAng0;
		if (!Alt) turn = Math.Round(turn / 15) * 15;   // (15 degree steps; Alt: free)
		c.spin = Math.IEEERemainder(holeSized.spin + turn, 360.0);
		return c;
	}
	void FinishCut(CarveDef c) {
		var D = doc.design;
		holing = false; holeStage = 0;
		holeSize = c.w; if (c.shape != "circle") holeH = c.h;   // the next hole starts this size
		carveGuides.Clear(); guideBody = -1;
		if (holeBody < 0 || holeBody >= D.bodies.Count) return;
		var b = D.bodies[holeBody];
		b.carves.Add(c);
		SelectPart(holeBody);
		selCarve = b.carves.Count - 1;
		string what = c.shape == "circle" ? $"A {c.w:0.#} mm hole" : $"A {c.w:0.#} x {c.h:0.#} mm " + ShapeWord(c.shape);
		doc.nextLabel = "Cut " + what.Substring(2) + " in " + PartName(holeBody);
		doc.Commit(sel);
		Toast(what + (c.depth <= 0 ? ", right through " : $", {c.depth:0.#} mm deep, in ") + PartName(holeBody) + ".");
		holeBody = -1;
	}
	static string ShapeWord(string s) => s switch { "half" => "half circle", "rect" => "rectangle", "tri" => "triangle", "cove" => "round-over", _ => "hole" };
	public static string CutLabel(CarveDef c, int k) => string.IsNullOrEmpty(c.name) ? "Cut " + (k + 1) : c.name;

	void CarveCancel() {
		holing = false; holeStage = 0; holeBody = -1;
		carveMoving = false; carveMoveIdx = -1;
		carveGuides.Clear(); guideBody = -1;
	}

	// ---------------------------------------------------------------- the press, the drag and the release
	bool CarvePressed(Ray ray) {
		var D = doc.design;
		if (holing) {   // (0.10.9, the owner's: "1 click to size it, then a 2nd click to rotate it")
			if (holeBody < 0 || holeBody >= D.bodies.Count) { CarveCancel(); return true; }
			if (holeStage == 1) {   // sizing by moving the mouse: a click sets it
				holeSized = DragCarve();
				if (holeSized.shape == "circle") { FinishCut(holeSized); return true; }   // (round holes: turning changes nothing)
				holeStage = 2;
				holeAng0 = MouseAngle(holeSized);
				return true;
			}
			if (holeStage == 2) { FinishCut(TurnedCut()); return true; }
		}
		int dot = CutDotUnderMouse();
		if (dot >= 0) { StartCutMove(dot); return true; }   // on a cut's dot: pick it, and a drag moves it
		if (!CarvePick(out int i, out var p, out var n)) { Toast("Click on a part's surface to carve into it."); return true; }
		holing = true; holeStage = 0; holeBody = i; holeP = p; holeN = n; holeAnchor = Mouse.Position;
		dragKind = 5;
		return true;
	}
	void StartCutMove(int k) {
		var b = doc.design.bodies[sel];
		selCarve = k; carveMoving = true; carveMoveIdx = k;
		carveMove0 = b.carves[k];
		carveGrab = OnCutPlane(sel, carveMove0, out var q) ? (q.x - carveMove0.at.x, q.y - carveMove0.at.y, q.z - carveMove0.atZ) : (0, 0, 0);
		dragKind = 5;
	}
	// a press with "Pick cuts in the view" on a cut of the selected part (any tool): picked, and a drag moves it
	bool CutPickPressed() {
		if (!cutPick || mode != Mode.Build || dragKind != 0 || holing) return false;
		int k = CutUnderMouse();
		if (k < 0) return false;   // not on a cut: the click does what it always does
		StartCutMove(k);
		return true;
	}
	CarveDef MovedCut() {
		var c = carveMove0;
		if ((Mouse.Position - pressAt).Length >= 3 && PartSel && OnCutPlane(sel, c, out var q)) {
			c.at = new V2(q.x - carveGrab.x, q.y - carveGrab.y); c.atZ = q.z - carveGrab.z;
			SnapCarve(sel, ref c, carveMoveIdx);
		} else { carveGuides.Clear(); guideBody = -1; }
		return c;
	}
	bool CarveDrag() {
		if (carveMoving) { var c = MovedCut(); liveText = $"{c.at.x - carveMove0.at.x:0.#}, {carveMove0.at.y - c.at.y:0.#} mm"; return true; }
		if (holing && holeStage == 0) { var c = DragCarve(); liveText = c.shape == "circle" ? $"{c.w:0.#} mm across" : $"{c.w:0.#} x {c.h:0.#} mm"; return true; }
		return false;
	}
	bool CarveReleased() {
		var D = doc.design;
		if (carveMoving) {
			carveMoving = false;
			liveText = "";
			if (!PartSel || carveMoveIdx < 0 || carveMoveIdx >= D.bodies[sel].carves.Count) return true;
			if ((Mouse.Position - pressAt).Length < 3) return true;   // a click: it's just picked
			D.bodies[sel].carves[carveMoveIdx] = MovedCut();
			carveGuides.Clear(); guideBody = -1;
			doc.nextLabel = "Moved " + CutLabel(D.bodies[sel].carves[carveMoveIdx], carveMoveIdx) + " in " + PartName(sel);
			doc.Commit(sel);
			return true;
		}
		if (holing && holeStage == 0) {   // the first press: held and dragged sizes it; let go and it's sized
			liveText = "";
			if (holeBody < 0 || holeBody >= D.bodies.Count) { CarveCancel(); return true; }
			if ((Mouse.Position - pressAt).Length < 4) { holeStage = 1; return true; }   // a plain click: the size follows the mouse until the next click
			holeSized = DragCarve();
			if (holeSized.shape == "circle") { FinishCut(holeSized); return true; }
			holeStage = 2;
			holeAng0 = MouseAngle(holeSized);
			return true;
		}
		return false;
	}

	// ---------------------------------------------------------------- which cut is under the mouse
	int CutDotUnderMouse() {
		if (!PartSel) return -1;
		var b = doc.design.bodies[sel];
		var m = Mouse.Position;
		int best = -1; float bd = 9;
		for (int k = 0; k < b.carves.Count; k++) {
			var c = b.carves[k];
			if (!CS(sel, c.at.x, c.at.y, c.atZ, out var s)) continue;
			float dd = (s - m).Length;
			if (dd < bd) { bd = dd; best = k; }
		}
		return best;
	}
	// a cut's outline on the screen: where it goes in (k 0) or where it ends (k 1)
	List<Vector2> CutOutline(int i, CarveDef c, int k) {
		carve.frame(c, out P3 u, out P3 v, out P3 d);
		double deep = k == 0 ? 0 : (c.depth > 0 ? c.depth : 0);
		var o = new List<Vector2>();
		foreach (var q in carve.shape2D(c, 40)) {
			var p = new P3(c.at.x, c.at.y, c.atZ) + u * q.x + v * q.y + d * deep;
			if (CS(i, p.x, p.y, p.z, out var s)) o.Add(s);
		}
		return o;
	}
	static float PolyArea(List<Vector2> o) {
		float a = 0;
		for (int k = 0; k < o.Count; k++) { var p = o[k]; var q = o[(k + 1) % o.Count]; a += p.x * q.y - q.x * p.y; }
		return MathF.Abs(a) / 2;
	}
	static bool InsideScreen(List<Vector2> o, Vector2 m) {
		bool inn = false;
		for (int k = 0, j = o.Count - 1; k < o.Count; j = k++)
			if ((o[k].y > m.y) != (o[j].y > m.y) && m.x < (o[j].x - o[k].x) * (m.y - o[k].y) / (o[j].y - o[k].y) + o[k].x) inn = !inn;
		return inn;
	}
	// the selected part's cut under the mouse: on its dot, or inside where it goes in or ends, the smallest on screen
	// winning (a slot inside a pocket picks the slot); -1 if none
	int CutUnderMouse() {
		int dot = CutDotUnderMouse();
		if (dot >= 0) return dot;
		if (!PartSel) return -1;
		var b = doc.design.bodies[sel];
		var m = Mouse.Position;
		int best = -1; float ba = 1e30f;
		for (int k = 0; k < b.carves.Count; k++)
			for (int e = 0; e < 2; e++) {
				if (e == 1 && b.carves[k].depth <= 0) continue;
				var o = CutOutline(sel, b.carves[k], e);
				if (o.Count < 3) continue;
				float a = MathF.Max(PolyArea(o), 4f);
				if (InsideScreen(o, m) && a < ba) { ba = a; best = k; }
			}
		return best;
	}

	// ---------------------------------------------------------------- drawing
	void DrawCut(int i, CarveDef c, Color col, bool label) {
		var a = CutOutline(i, c, 0);
		for (int k = 0; k < a.Count; k++) SThick(a[k], a[(k + 1) % a.Count], col, 2);
		carve.frame(c, out P3 u, out P3 v, out P3 d);
		if (!CS(i, c.at.x, c.at.y, c.atZ, out var s)) return;
		if (c.depth > 0) {   // the far end, and the line in
			var b = CutOutline(i, c, 1);
			var dim = col.WithAlpha(110 / 255f * col.a);
			for (int k = 0; k < b.Count; k++) SLine(b[k], b[(k + 1) % b.Count], dim);
			var e = new P3(c.at.x, c.at.y, c.atZ) + d * c.depth;
			if (CS(i, e.x, e.y, e.z, out var se)) SThick(s, se, col, 2);
		} else {
			var e = new P3(c.at.x, c.at.y, c.atZ) + d * 8;
			if (CS(i, e.x, e.y, e.z, out var se)) SThick(s, se, col, 2);
		}
		SCircle(s, 3, col);
		if (label) {
			string t = c.shape == "circle" && c.w == c.h ? $"{c.w:0.##} mm" : $"{c.w:0.##} x {c.h:0.##} mm";
			t += c.depth > 0 ? $", {c.depth:0.##} mm deep" : ", right through";
			SText(s + new Vector2(10, 8), t, 12, col);
		}
	}
	void CarveDraw() {
		if (mode != Mode.Build) return;
		var D = doc.design;
		var m = Mouse.Position;
		bool inView = hud == null || hud.MouseInView;
		if (PartSel) {   // the part's cuts: the picked one bright
			var b = D.bodies[sel];
			bool moving = carveMoving;
			bool picking = cutPick;
			int hot = picking && !moving && dragKind == 0 && inView ? CutUnderMouse() : -1;
			for (int k = 0; k < b.carves.Count; k++)
				if (moving && k == carveMoveIdx) DrawCut(sel, b.carves[k], CBright.WithAlpha(70 / 255f), false);   // where it was
				else if (k == selCarve) DrawCut(sel, b.carves[k], CBright, true);
				else if (k == hot) DrawCut(sel, b.carves[k], CHot, false);
				else if (tool == Tool.Holes || picking) DrawCut(sel, b.carves[k], CBright.WithAlpha(90 / 255f), false);
			for (int k = 0; k < b.carves.Count; k++)   // names, when picking: the picked one and the one under the mouse
				if (picking && (k == hot || k == selCarve) && !(moving && k == carveMoveIdx) && CS(sel, b.carves[k].at.x, b.carves[k].at.y, b.carves[k].atZ, out var sp))
					SText(sp + new Vector2(10, -20), CutLabel(b.carves[k], k), 13, k == selCarve ? CBright : CHot);
			if (moving && carveMoveIdx < b.carves.Count) { DrawCut(sel, MovedCut(), CHot, true); DrawCarveGuides(); }
		}
		if (tool != Tool.Holes || carveMoving) return;
		if (holing && holeBody >= 0 && holeBody < D.bodies.Count) {
			if (holeStage == 2) {
				var c = TurnedCut();
				DrawCut(holeBody, c, CHot, true);
				if (CS(holeBody, c.at.x, c.at.y, c.atZ, out var s)) SLine(s, m, CHot.WithAlpha(160 / 255f));
				SText(m + new Vector2(14, 10), $"Turned {Math.IEEERemainder(c.spin, 360.0):0}\u00b0: move the mouse round it, click to cut (Enter: as it is, Alt: free)", 13, CHot);
			} else {
				var c = DragCarve();
				DrawCut(holeBody, c, CHot, true);
				DrawCarveGuides();
				if (holeStage == 1) SText(m + new Vector2(14, 10), c.shape == "circle" ? "Move to size it, click to cut" : "Move to size it, click, then turn it", 13, CHot);
			}
			return;
		}
		if (!inView || dragKind != 0) return;
		int dot = CutDotUnderMouse();
		if (dot >= 0) {   // a ring round the dot: it can be picked up and moved
			var c = D.bodies[sel].carves[dot];
			if (CS(sel, c.at.x, c.at.y, c.atZ, out var s)) { SCircle(s, 8, CHot); SText(s + new Vector2(12, -22), "Drag to move this cut", 12, CHot); }
			return;
		}
		if (CarvePick(out int i, out var p, out var n)) { DrawCut(i, CarveAt(i, p, n), CHot.WithAlpha(200 / 255f), true); DrawCarveGuides(); }
	}

	// ---------------------------------------------------------------- attachment points (the Mount tool)
	int MountUnderMouse(out int part) {
		var D = doc.design;
		var m = Mouse.Position;
		int best = -1; float bd = 10; part = -1;
		for (int i = 0; i < D.bodies.Count; i++)
			for (int k = 0; k < D.bodies[i].mounts.Count; k++) {
				var mt = D.bodies[i].mounts[k];
				if (!CS(i, mt.at.x, mt.at.y, mt.atZ, out var s)) continue;
				float d = (s - m).Length;
				if (d < bd) { bd = d; best = k; part = i; }
			}
		return best;
	}
	bool MountPressed(Ray ray) {
		int k = MountUnderMouse(out int part);
		if (k >= 0) { SelectPart(part); selMount = k; return true; }   // on one already there: pick it
		if (!CarvePick(out int i, out var p, out var n)) { Toast("Click on a part's surface to put an attachment point there."); return true; }
		var mt = new MountDef();
		mt.type = mountType;
		mt.at = Alt ? new V2(p.x, p.y) : Snap(new V2(p.x, p.y), false);
		mt.atZ = p.z - doc.design.bodies[i].z;
		static double r3(double v) => Math.Abs(v) < 1e-4 ? 0 : v;
		mt.nx = r3(n.x); mt.ny = r3(n.y); mt.nz = r3(n.z);   // out of the surface
		var b = doc.design.bodies[i];
		b.mounts.Add(mt);
		SelectPart(i); selMount = b.mounts.Count - 1;
		doc.nextLabel = "Put a " + mt.type + " on " + PartName(i);
		doc.Commit(sel);
		Toast("Attachment point: " + mt.type + ". Change its kind in the panel; attachments made for that kind fit it.");
		return true;
	}
	void MountDraw() {
		if (mode != Mode.Build) return;
		var D = doc.design;
		bool tl = tool == Tool.Mount;
		for (int i = 0; i < D.bodies.Count; i++) {
			var b = D.bodies[i];
			bool isSel = sel == i;
			for (int k = 0; k < b.mounts.Count; k++) {
				var mt = b.mounts[k];
				bool picked = isSel && selMount == k;
				var c = picked ? CBright : CHot.WithAlpha(tl || isSel ? 1f : 140 / 255f);
				if (!CS(i, mt.at.x, mt.at.y, mt.atZ, out var s)) continue;
				if (CS(i, mt.at.x + mt.nx * 8, mt.at.y + mt.ny * 8, mt.atZ + mt.nz * 8, out var e)) SThick(s, e, c, 2);
				SDiamond(s, picked ? 6 : 4.5f, c, false);
				if (tl || isSel) SText(s + new Vector2(9, -18), mt.type, 12, c);
			}
			if (b.rail.on && (isSel || tl) && CS(i, b.rail.a.x, b.rail.a.y, 0, out var rs))   // a rail: its name where it starts
				SText(rs + new Vector2(0, -30), $"Picatinny, {mounts.railSlots(b).Count} slots", 12, CHot.WithAlpha(220 / 255f));
		}
		if (tl && dragKind == 0 && (hud == null || hud.MouseInView) && CarvePick(out int pi, out var p, out var n)) {   // where it would go
			var a = Space.FromDesign(p.x, p.y, p.z);
			if (Project(a, out var s) && Project(Space.FromDesign(p.x + n.x * 8, p.y + n.y * 8, p.z + n.z * 8), out var e)) {
				var c = CHot.WithAlpha(200 / 255f);
				SThick(s, e, c, 2);
				SCircle(s, 5, c);
				SText(s + new Vector2(9, -18), mountType, 12, c);
			}
		}
	}
}
