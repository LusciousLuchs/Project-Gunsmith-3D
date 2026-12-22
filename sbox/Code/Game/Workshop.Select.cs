// The Move tool's picking and dragging (editor.cpp buildInput and its helpers, overlay.cpp's handles; 0.10.1 one press
// picks and drags, 0.10.11 selection modes, 0.10.17 several parts). What a press picks follows the panel's strip:
//  Part: a click picks a part (Shift or Ctrl: several), a drag moves it and its welded piece at once, its edges and
//   middle snapping onto nearby parts' (Alt: free); X or Y while dragging keeps it to one way, Z moves it in depth; a
//   number typed while dragging (or just after) and Enter makes the distance exact. A click on the selected part picks
//   the part behind it. A drag on empty space boxes parts.
//  Points / Edges: the selected part's corners (squares) or edges (anywhere along one): click, Shift-click to add, a box
//   over them; drag to move every picked one (a corner snaps onto other corners); double-click on an edge adds a corner;
//   Ctrl-drag on one edge pulls out a new step; arrows on the picked corners.
//  Faces: click a face of the selected part (Shift adds one), drag it to push or pull every picked face together.
// In any of them the special points drag straight away: the breech face and muzzle (unless barrels place them), where
// the bolt is held open and an open bolt's sear holds it, the sights, a placed nipple, a selected magazine's round path,
// a picked track's middle (moves it whole) and its turn ring. X or Y keeps a point to one way, Shift to a straight line.
// dragKind 9 a handle, 10 the picked corners' or point's arrows, 11 a box, 12 several faces pushed together.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public int selMode = 0;                                   // 0 whole parts, 1 points (corners), 2 edges, 3 faces
	public readonly List<int> selVs = new(), selEdges = new();  // the selected part's picked corners and edges
	public readonly List<Building.Face> selFaces = new();     // ...and faces
	public readonly List<string> selMore = new();             // further picked parts (ids) beside `sel`
	public int armedKind = -1, armedI = -1, armedV = -1;      // a point picked in the view: its arrows show
	public int axisLock = 0;                                  // while dragging: 1 along only, 2 up and down only, 3 depth
	public bool sizeLabels = true;                            // the selected part's edge lengths beside it
	public string moveTyped = "";                             // a distance typed while moving a part, or just after

	public struct Handle { public Vector2 s; public int kind, i, v; }
	public readonly List<Handle> handles = new();

	static readonly Color HYellow = Color.FromBytes(255, 205, 60), HOrange = Color.FromBytes(255, 122, 89), HGreen = Color.FromBytes(110, 230, 140),
		HBlue = Color.FromBytes(120, 200, 255), HTeal = Color.FromBytes(120, 230, 200), HGuide = Color.FromBytes(90, 220, 255), HSear = Color.FromBytes(255, 170, 60),
		HNipple = Color.FromBytes(205, 120, 70), HInk = Color.FromBytes(20, 24, 32), HWell = Color.FromBytes(110, 220, 150);

	string selVsPart = "";
	float lastClickT = -10;
	Vector2 lastClickPos;
	bool toldBehind, toldFace;
	// a handle being dragged
	Handle dragH;
	List<V2> dragOrig = new(), path0 = new();
	V2 dragMM, hp0, hpressW;
	double dragPlaneZ;
	bool dragExtrude, dragMoved;
	// a box being dragged out
	Vector2 boxStart;
	// a part being moved (dragKind 3)
	int pressNext = -1;
	V2 moveLast;
	double zDrag, zDragLast;
	bool moveMoved, moveEnter;
	(bool x, bool y, double gx, double gy, double x0, double x1, double y0, double y1) moveGuide;
	(bool x, bool y, V2 gx, V2 gy, V2 at, double z) cornerGuide;
	(bool on, V2 at, double z, string what) jointSnap;
	double trackTurn;
	sealed class LastMove { public string before, after; public List<string> ids = new(); public V2 dir; public double dist; }
	LastMove lastMove;
	// several faces pushed together (dragKind 12)
	BodyDef multiOrig;
	int multiBody = -1;
	readonly List<Building.Face> multiF = new();
	double multiP;
	Vector3 multiAt, multiDirW;
	// the arrows on the picked corners or point (dragKind 10)
	readonly Arrows cornerA = new(), pointA = new();
	bool arrowsCorner;
	List<V2> arrowOrig = new();
	V2 pointOrig;
	int apK = -1, apI = -1, apV = -1;
	double arrowMoved;

	static float NowT => Time.Now;
	static double Snapv(double v, bool free) => free ? v : Math.Round(v / GRID) * GRID;

	// ---------------------------------------------------------------- what's picked
	public List<int> PickedParts() {
		var o = new List<int>();
		var D = doc.design;
		if (!PartSel) return o;
		o.Add(sel);
		foreach (var id in selMore) { int k = D.bodyIndex(id); if (k >= 0 && !o.Contains(k)) o.Add(k); }
		return o;
	}
	public List<int> PickedPieces() {
		var o = new List<int>();
		foreach (int p in PickedParts()) foreach (int k in doc.Piece(p)) if (!o.Contains(k)) o.Add(k);
		return o;
	}
	public bool PartPicked(int i) => PartSel && (i == sel || (i >= 0 && i < doc.design.bodies.Count && selMore.Contains(doc.design.bodies[i].id)));
	// one part picked (or none): corners, edges, faces and the others forgotten
	public void SelectPart(int i) {
		sel = i >= 0 && i < doc.design.bodies.Count ? i : -1;
		selMore.Clear(); selVs.Clear(); selEdges.Clear(); selFaces.Clear();
		selVsPart = sel >= 0 ? doc.design.bodies[sel].id : "";
		if (sel >= 0) selJoint = -1;
	}
	public void SetSelMode(int m) {
		if (mode == Mode.Build && tool != Tool.Move) SetTool(Tool.Move);
		selMode = Math.Clamp(m, 0, 3);
		selVs.Clear(); selEdges.Clear(); selFaces.Clear();
		armedKind = -1;
		if (m != 0) selMore.Clear();
		if (m != 0 && !PartSel) Toast("Click a part first, then pick its " + (m == 1 ? "points" : m == 2 ? "edges" : "faces") + ".");
	}
	void TidyPicked() {
		if (selMore.Count == 0) return;
		if (!PartSel || mode != Mode.Build) { selMore.Clear(); return; }
		string me = doc.design.bodies[sel].id;
		var keep = new List<string>();
		foreach (var id in selMore) if (id != me && doc.design.bodyIndex(id) >= 0 && !keep.Contains(id)) keep.Add(id);
		selMore.Clear(); selMore.AddRange(keep);
	}
	void TogglePicked(int i) {
		var D = doc.design;
		if (i < 0 || i >= D.bodies.Count) return;
		if (!PartSel) { SelectPart(i); return; }
		if (i == sel) {   // the selected one out: the next picked one takes its place
			if (selMore.Count == 0) { SelectPart(-1); return; }
			int k = D.bodyIndex(selMore[0]);
			selMore.RemoveAt(0);
			sel = k; selVsPart = k >= 0 ? D.bodies[k].id : "";
			return;
		}
		string id = D.bodies[i].id;
		if (!selMore.Remove(id)) selMore.Add(id);
		Toast($"{PickedParts().Count} parts picked. Drag any of them to move them together; Delete removes them.");
	}
	// every frame: corners and edges belong to one part; picks that no longer make sense go
	void SelectTidy() {
		TidyPicked();
		var D = doc.design;
		string cur = PartSel ? D.bodies[sel].id : "";
		if (cur != selVsPart) { selVs.Clear(); selEdges.Clear(); selFaces.Clear(); selVsPart = cur; }
		if (PartSel) {
			int n = D.bodies[sel].pts.Count;
			selVs.RemoveAll(v => v < 0 || v >= n);
			selEdges.RemoveAll(v => v < 0 || v >= n);
		}
		if (tool != Tool.Move || selMode != 2) selEdges.Clear();
		if (tool != Tool.Move || selMode != 3) selFaces.Clear();
		selFaces.RemoveAll(f => f.body != sel);
		if (armedKind >= 0 && !PointGet(armedKind, armedI, armedV, out _)) armedKind = -1;
	}

	// ---------------------------------------------------------------- a leaned part's own drawing
	bool Leaned(int i) { var b = doc.design.bodies[i]; return carve.tilted(b) && !meshShaped(b); }
	double[][] LeanR(BodyDef b) { var R = carve.mat3(); carve.tiltMatrix(b, R); return R; }
	// a point of part i's drawing (design mm, at depth z) where it shows: leaned parts lean about their middle at their depth
	Vector3 LeanW(int i, double x, double y, double z) {
		var b = doc.design.bodies[i];
		if (!Leaned(i)) return Space.FromDesign(x, y, z);
		var R = LeanR(b); var c = centroidOf(b);
		double qx = x - c.x, qy = y - c.y, qz = z - b.z;
		return Space.FromDesign(c.x + R[0][0] * qx + R[0][1] * qy + R[0][2] * qz, c.y + R[1][0] * qx + R[1][1] * qy + R[1][2] * qz, b.z + R[2][0] * qx + R[2][1] * qy + R[2][2] * qz);
	}
	Vector3 LeanDirW(int i, double x, double y, double z) {
		var b = doc.design.bodies[i];
		if (!Leaned(i)) return DirW(x, y, z);
		var R = LeanR(b);
		return DirW(R[0][0] * x + R[0][1] * y + R[0][2] * z, R[1][0] * x + R[1][1] * y + R[1][2] * z, R[2][0] * x + R[2][1] * y + R[2][2] * z);
	}
	// a ray (design mm) turned back into part i's own drawing: a leaned part is then edited as if it stood upright
	void Unlean(int i, ref P3d at, ref P3d way) {
		if (i < 0 || i >= doc.design.bodies.Count || !Leaned(i)) return;
		var b = doc.design.bodies[i];
		var R = LeanR(b); var c = centroidOf(b);
		double px = at.x - c.x, py = at.y - c.y, pz = at.z - b.z;
		at = new P3d(c.x + R[0][0] * px + R[1][0] * py + R[2][0] * pz, c.y + R[0][1] * px + R[1][1] * py + R[2][1] * pz, b.z + R[0][2] * px + R[1][2] * py + R[2][2] * pz);
		way = new P3d(R[0][0] * way.x + R[1][0] * way.y + R[2][0] * way.z, R[0][1] * way.x + R[1][1] * way.y + R[2][1] * way.z, R[0][2] * way.x + R[1][2] * way.y + R[2][2] * way.z);
	}
	bool RayOnPart(int i, out P3d at, out P3d way) {   // the mouse's ray in part i's own drawing
		at = way = new P3d(0, 0, 0);
		if (!RayAt(Mouse.Position, out var ray)) return false;
		var o = Space.ToDesign(ray.Position);
		var d = DirD(ray.Forward);
		at = new P3d(o.x, o.y, o.z); way = new P3d(d.x, d.y, d.z);
		Unlean(i, ref at, ref way);
		return true;
	}
	// the mouse on part i's drawing at depth z (design mm; a leaned part's corners move in its own drawing)
	bool MouseOnPart(int i, double z, out V2 mm) {
		mm = new V2(0, 0);
		if (!RayOnPart(i, out var o, out var d)) return false;
		if (Math.Abs(d.z) < 1e-6) return MouseOnPlane(z, out mm);
		double t = (z - o.z) / d.z;
		mm = new V2(o.x + d.x * t, o.y + d.y * t);
		return true;
	}
	double NearZ(int i) { var b = doc.design.bodies[i]; return b.z + Math.Max(0.5, b.thick) / 2; }

	// ---------------------------------------------------------------- points: the breech face and muzzle, sights...
	static V2 BoreBack(BreechDef br) {   // the way the bolt opens: back along the bore, from the muzzle toward the face
		double dx = br.face.x - br.muzzle.x, dy = br.face.y - br.muzzle.y, l = Math.Sqrt(dx * dx + dy * dy);
		if (!br.hasMuzzle || l < 1e-6) return new V2(-1, 0);
		return new V2(dx / l, dy / l);
	}
	static V2 TrackMiddle(List<V2> path) {
		double x = 0, y = 0;
		foreach (var q in path) { x += q.x; y += q.y; }
		return path.Count > 0 ? new V2(x / path.Count, y / path.Count) : new V2(0, 0);
	}
	public bool PointGet(int kind, int i, int v, out V2 p) {
		var D = doc.design; var br = D.breech;
		p = new V2(0, 0);
		if (kind >= 1 && kind <= 4) {
			if (i < 0 || i >= D.joints.Count) return false;
			var j = D.joints[i];
			if (kind == 1) p = j.p;
			else if (kind == 2) { if (v < 0 || v >= j.path.Count) return false; p = j.path[v]; }
			else if (kind == 3) p = j.pa;
			else p = j.pb;
			return true;
		}
		if ((kind == 20 || kind == 21) && i >= 0 && i < D.joints.Count && D.joints[i].path.Count >= 2) { p = TrackMiddle(D.joints[i].path); return true; }
		if (kind == 5) { if (!br.on) return false; p = i >= 0 && i < br.more.Count ? br.more[i].face : br.face; return true; }
		if (kind == 6) { if (!br.on) return false; p = i >= 0 && i < br.more.Count ? br.more[i].muzzle : br.muzzle; return true; }
		if (kind == 8 && i >= 0 && i < D.bodies.Count && v >= 0 && v < D.bodies[i].roundPath.Count) { p = D.bodies[i].roundPath[v]; return true; }
		if (kind == 19) { if (!br.nippleSet) return false; p = br.nippleAt; return true; }
		if (kind == 17 || kind == 18) { if (!D.sights.on) return false; p = kind == 17 ? D.sights.rear : D.sights.front; return true; }
		if ((kind == 14 || kind == 15) && br.on && br.hasFace) {
			V2 d = BoreBack(br);
			double gap = kind == 14 ? sim.holdPoint(br) : sim.searPoint(br);
			p = new V2(br.face.x + d.x * gap, br.face.y + d.y * gap);
			return true;
		}
		return false;
	}
	public void PointSet(int kind, int i, int v, V2 p) {
		var D = doc.design; var br = D.breech;
		if (kind >= 1 && kind <= 4 && i >= 0 && i < D.joints.Count) {
			var j = D.joints[i];
			if (kind == 1) j.p = p;
			else if (kind == 2 && v >= 0 && v < j.path.Count) j.path[v] = p;
			else if (kind == 3) j.pa = p;
			else if (kind == 4) j.pb = p;
		} else if (kind == 20 && i >= 0 && i < D.joints.Count && D.joints[i].path.Count >= 2) {   // the whole track moves
			var path = D.joints[i].path;
			V2 m = TrackMiddle(path);
			for (int k = 0; k < path.Count; k++) path[k] = new V2(path[k].x + p.x - m.x, path[k].y + p.y - m.y);
		} else if (kind == 5) { if (i >= 0 && i < br.more.Count) br.more[i].face = p; else br.face = p; }
		else if (kind == 6) { if (i >= 0 && i < br.more.Count) br.more[i].muzzle = p; else br.muzzle = p; }
		else if (kind == 8 && i >= 0 && i < D.bodies.Count && v >= 0 && v < D.bodies[i].roundPath.Count) D.bodies[i].roundPath[v] = p;
		else if (kind == 17 && D.sights.on) D.sights.rear = p;
		else if (kind == 18 && D.sights.on) D.sights.front = p;
		else if (kind == 19 && br.nippleSet) br.nippleAt = p;
		else if ((kind == 14 || kind == 15) && br.on && br.hasFace) {   // dragged along the bore: how far open, in mm
			V2 d = BoreBack(br);
			double gap = Math.Max(0.5, (p.x - br.face.x) * d.x + (p.y - br.face.y) * d.y);
			gap = Math.Round(gap * 10) / 10;
			if (kind == 14) { br.holdOpen = true; br.holdAt = gap; } else br.cockAt = gap;
		}
	}
	double PointZ(int kind, int i) {
		var D = doc.design; var br = D.breech;
		if (((kind >= 1 && kind <= 4) || kind == 20 || kind == 21) && i >= 0 && i < D.joints.Count) {
			var j = D.joints[i];
			if (kind == 20 || kind == 21 || kind == 2) return FrontZ(j.b) + 0.02;
			return Math.Max(FrontZ(j.a), FrontZ(j.b)) + 0.2;
		}
		if (kind == 8 && i >= 0 && i < D.bodies.Count) return NearZ(i) + 0.1;
		if (kind == 17 || kind == 18) return D.sights.z;
		if (kind == 5 || kind == 14 || kind == 15) return FrontZ(i >= 0 && i < br.more.Count && !string.IsNullOrEmpty(br.more[i].breech) ? br.more[i].breech : br.breech) + 0.1;
		if (kind == 6) return FrontZ(i >= 0 && i < br.more.Count ? br.more[i].chamber : br.chamber) + 0.1;
		if (kind == 19) return FrontZ(br.chamber) + 0.2;
		return 0.2;
	}

	// ---------------------------------------------------------------- the handles, on the screen this frame
	void AddHandle(int kind, int i, int v, Vector3 w) { if (Project(w, out var s)) handles.Add(new Handle { s = s, kind = kind, i = i, v = v }); }
	public void BuildHandles() {
		handles.Clear();
		if (mode != Mode.Build || tool != Tool.Move) return;
		var D = doc.design; var br = D.breech;
		if (PartSel && !meshShaped(D.bodies[sel]) && partShown(D, D.bodies[sel])) {
			var d = D.bodies[sel];
			double z = FrontZ(sel);
			int n = d.pts.Count;
			if (selMode == 1) for (int v = 0; v < n; v++) AddHandle(0, sel, v, LeanW(sel, d.pts[v].x, d.pts[v].y, z));
			if (selMode == 2) for (int v = 0; v < n; v++) { V2 a = d.pts[v], b = d.pts[(v + 1) % n]; AddHandle(7, sel, v, LeanW(sel, (a.x + b.x) / 2, (a.y + b.y) / 2, z)); }
			SideEdgeHandles();   // (kind 16: Workshop.PushExtras.cs)
		}
		if (selJoint >= 0 && selJoint < D.joints.Count && D.joints[selJoint].type == "track" && D.joints[selJoint].path.Count >= 2) {
			var j = D.joints[selJoint];
			double tz = PointZ(20, selJoint);
			V2 mid = TrackMiddle(j.path);
			if (Project(Space.FromDesign(mid.x, mid.y, tz), out var sm) && Project(Space.FromDesign(j.path[0].x, j.path[0].y, tz), out var a) && Project(Space.FromDesign(j.path[^1].x, j.path[^1].y, tz), out var b)) {
				handles.Add(new Handle { s = sm, kind = 20, i = selJoint, v = -1 });
				handles.Add(new Handle { s = TurnStick(sm, a, b), kind = 21, i = selJoint, v = -1 });
			}
		}
		bool fromBarrels = barrelCount(D) > 0;   // (then the barrels place the faces and muzzles: nothing to drag)
		if (br.on && br.hasFace && !fromBarrels) AddHandle(5, -1, -1, Space.FromDesign(br.face.x, br.face.y, PointZ(5, -1)));
		if (br.on && br.hasMuzzle && !fromBarrels) AddHandle(6, -1, -1, Space.FromDesign(br.muzzle.x, br.muzzle.y, PointZ(6, -1)));
		foreach (int k in new[] { 14, 15 }) {
			if (!br.on || !br.hasFace || (k == 14 && !br.holdOpen) || (k == 15 && !br.openBolt)) continue;
			if (PointGet(k, -1, -1, out V2 p)) AddHandle(k, -1, -1, Space.FromDesign(p.x, p.y, PointZ(k, -1)));
		}
		if (D.sights.on) {
			AddHandle(17, -1, -1, Space.FromDesign(D.sights.rear.x, D.sights.rear.y, D.sights.z));
			AddHandle(18, -1, -1, Space.FromDesign(D.sights.front.x, D.sights.front.y, D.sights.z));
		}
		if (br.on && br.nippleSet) AddHandle(19, -1, -1, Space.FromDesign(br.nippleAt.x, br.nippleAt.y, PointZ(19, -1)));
		if (br.on && !fromBarrels) for (int k = 0; k < br.more.Count; k++) {
			var c = br.more[k];
			AddHandle(5, k, -1, Space.FromDesign(c.face.x, c.face.y, PointZ(5, k)));
			if (c.hasMuzzle) AddHandle(6, k, -1, Space.FromDesign(c.muzzle.x, c.muzzle.y, PointZ(6, k)));
		}
		if (PartSel && D.bodies[sel].magazine) {   // the selected magazine's round path (automatic: just its two ends)
			var d = D.bodies[sel];
			bool auto = d.roundPath.Count < 2;
			var rp = auto ? autoRoundPath(d, br.cart) : d.roundPath;
			double z = PointZ(8, sel);
			for (int k = 0; k < rp.Count; k++) if (!auto || k == 0 || k == rp.Count - 1) AddHandle(8, sel, k, Space.FromDesign(rp[k].x, rp[k].y, z));
		}
	}
	static Vector2 TurnStick(Vector2 sm, Vector2 a, Vector2 b) {   // the turn ring: on a stick 38 px off the track's middle, up the screen
		var d = b - a;
		float l = d.Length;
		var n = l > 1 ? new Vector2(-d.y / l, d.x / l) : new Vector2(0, -1);
		if (n.y > 0) n = -n;
		return sm + n * 38;
	}
	Handle? HandleAt(Vector2 m, Func<int, bool> ok) {
		foreach (var h in handles) if (ok(h.kind) && (h.s - m).Length < 9) return h;
		return null;
	}
	// in Edges: anywhere along an edge of the selected part (8 px)
	Handle? EdgeUnder(Vector2 m) {
		int e = EdgeNear(m, 8);
		return e >= 0 ? new Handle { s = m, kind = 7, i = sel, v = e } : null;
	}
	// the selected part's edge nearest the mouse within px pixels (-1: none)
	int EdgeNear(Vector2 m, float px) {
		if (!PartSel) return -1;
		var d = doc.design.bodies[sel];
		if (meshShaped(d)) return -1;
		double z = FrontZ(sel);
		int n = d.pts.Count, best = -1;
		float bd = px;
		for (int k = 0; k < n; k++) {
			if (!Project(LeanW(sel, d.pts[k].x, d.pts[k].y, z), out var a) || !Project(LeanW(sel, d.pts[(k + 1) % n].x, d.pts[(k + 1) % n].y, z), out var b)) continue;
			float dd = SegDist(m, a, b);
			if (dd < bd) { bd = dd; best = k; }
		}
		return best;
	}

	// ---------------------------------------------------------------- the press (left button, Move)
	void SelectPressed(Ray ray) {
		var D = doc.design;
		var m = Mouse.Position;
		SelectTidy();
		axisLock = 0;
		if (SelArrowsPressed(m)) return;
		BuildHandles();
		float now = NowT;
		bool dbl = now - lastClickT < 0.32f && (m - lastClickPos).Length < 6;
		lastClickT = now; lastClickPos = m;
		if (dbl && PartSel && (selMode == 1 || selMode == 2) && InsertCorner(m)) { dragKind = 0; return; }
		Handle? h = HandleAt(m, k => k == 0 || k == 20 || k == 21);   // (a corner, a picked track's square or ring: before the joint's own line)
		if (h == null && JointPressed()) { selVs.Clear(); return; }   // a joint's dot or line
		h ??= HandleAt(m, k => k != 0);
		if (h == null && selMode == 2) h = EdgeUnder(m);
		if (h != null) { HandlePressed(h.Value, m); return; }
		if (selMode == 3 && PartSel) {   // a face of the selected part (through whatever is in front of it)
			var fh = view.Pick(ray, out float ft, out Vector3 nW, s => s.tmpl == sel);
			if (fh != null) {
				var at = ray.Position + ray.Forward * ft;
				var q = Space.ToDesign(at); var n = DirD(nW);
				var f = Building.FaceAt(D, sel, q.x, q.y, q.z, n.x, n.y, n.z);
				if (f.Ok) { FacePressed(f, at); return; }
			}
		}
		var hits = view.PickAll(ray, Pickable);
		if (hits.Count > 0 && selMode != 0) {   // picking points, edges or faces: the selected part never moves; it starts a box
			bool onSel = hits.Exists(x => x.s.tmpl == sel);
			armedKind = -1;
			if (onSel) { boxStart = m; dragKind = 11; return; }
			SelectPart(hits[0].s.tmpl);
			dragKind = 0;
			return;
		}
		if (hits.Count > 0 && selMode == 0 && tool == Tool.Move && (Shift || Ctrl)) {
			TogglePicked(hits[0].s.tmpl);
			selVs.Clear(); armedKind = -1; selJoint = -1; dragKind = 0;
			return;
		}
		if (hits.Count > 0) {
			// the selected part (or one picked with it, or its welded piece) under the mouse: a drag moves them all, a
			// click picks the part behind. Anything else: picked, and a drag from it moves it at once
			int pos = -1;
			if (PartSel) {
				var grp = PickedPieces();
				for (int k = 0; k < hits.Count && pos < 0; k++) if (grp.Contains(hits[k].s.tmpl)) pos = k;
				for (int k = 0; k < hits.Count; k++) if (hits[k].s.tmpl == sel) { pos = k; break; }
			}
			armedKind = -1;
			selJoint = -1;
			int under = pos >= 0 ? pos : 0;
			if (pos >= 0) pressNext = hits.Count > 1 ? hits[(pos + 1) % hits.Count].s.tmpl : -1;
			else {
				SelectPart(hits[0].s.tmpl);
				pressNext = -1;
				int others = 0; foreach (var x in hits) if (x.s.tmpl != sel) others++;
				if (others > 0 && !toldBehind) { toldBehind = true; Toast("Selected " + PartName(sel) + ". Click it again for the part behind it (" + (others + 1) + " here)."); }
			}
			var p = Space.ToDesign(ray.Position + ray.Forward * hits[under].dist);
			moveZ = p.z;
			moveFrom = new V2(p.x, p.y);
			moveLast = new V2(0, 0);
			zDrag = zDragLast = 0;
			moveMoved = false; moveEnter = false; moveTyped = "";
			moveGuide = default;
			dragKind = 3;
			return;
		}
		armedKind = -1;
		boxStart = m;   // empty space: a box (a plain click picks nothing)
		dragKind = 11;
	}

	// double-click on an edge of the selected part: a corner there (on an edge's diamond: exactly halfway)
	bool InsertCorner(Vector2 m) {
		var D = doc.design;
		var d = D.bodies[sel];
		if (meshShaped(d) || d.pts.Count < 2) return false;
		var hd = HandleAt(m, k => k == 7);
		if (hd != null && hd.Value.i == sel) {
			int nv = splitEdge(d, hd.Value.v);
			if (nv < 0) { Toast($"{MAX_CORNERS} corners is the most a part can have."); return true; }
			selVs.Clear(); selVs.Add(nv);
			doc.nextLabel = "Added a corner to " + PartName(sel);
			doc.Commit(sel);
			return true;
		}
		double z = FrontZ(sel);
		int n = d.pts.Count, best = EdgeNear(m, 10);
		if (best < 0) return false;
		if (n >= MAX_CORNERS) { Toast($"{MAX_CORNERS} corners is the most a part can have."); return true; }
		if (!MouseOnPart(sel, z, out V2 at)) return false;
		fixShape(d);
		d.pts.Insert(best + 1, Snap(at, Alt));
		d.rad.Insert(best + 1, 0.0);
		d.bulge.Insert(best + 1, 0.0);
		d.bulge[best] = 0;
		selVs.Clear(); selVs.Add(best + 1);
		doc.nextLabel = "Added a corner to " + PartName(sel);
		doc.Commit(sel);
		return true;
	}

	void EdgeCorners(int n) {   // every picked edge's two corners: what a drag moves
		selVs.Clear();
		foreach (int e in selEdges) foreach (int v in new[] { e, (e + 1) % n }) if (!selVs.Contains(v)) selVs.Add(v);
	}

	void HandlePressed(Handle h, Vector2 m) {
		if (h.kind == 16) { SideEdgePressed(h); return; }   // (a side edge split: Workshop.PushExtras.cs)
		var D = doc.design;
		bool own = h.kind == 0 || h.kind == 7;
		if (own) {
			var d = D.bodies[h.i];
			int n = d.pts.Count;
			bool picked = h.kind == 0 ? selVs.Contains(h.v) : selEdges.Contains(h.v);
			if (h.kind == 7 && Shift) { if (!selEdges.Remove(h.v)) selEdges.Add(h.v); EdgeCorners(n); dragKind = 0; return; }
			if (h.kind == 0 && Shift) { if (!selVs.Remove(h.v)) selVs.Add(h.v); dragKind = 0; return; }
			if (!picked) {
				if (h.kind == 0) { selVs.Clear(); selVs.Add(h.v); }
				else { selEdges.Clear(); selEdges.Add(h.v); selVs.Clear(); selVs.Add(h.v); selVs.Add((h.v + 1) % n); }
				armedKind = -1;
			} else if (h.kind == 7) EdgeCorners(n);
			fixShape(d);
			dragPlaneZ = FrontZ(h.i);
			dragExtrude = false;
			if (h.kind == 7 && Ctrl) {
				if (n + 2 > MAX_CORNERS) Toast($"{MAX_CORNERS} corners is the most a part can have.");
				else dragExtrude = selEdges.Count <= 1;   // (the edge's two corners are copied once the drag really starts)
			}
			dragOrig = new List<V2>(d.pts);
			MouseOnPart(h.i, dragPlaneZ, out dragMM);
		} else {
			if (!(armedKind == h.kind && armedI == h.i && armedV == h.v)) { armedKind = h.kind; armedI = h.i; armedV = h.v; }
			if (h.kind == 8 && h.i >= 0 && h.i < D.bodies.Count && D.bodies[h.i].roundPath.Count < 2)
				D.bodies[h.i].roundPath = autoRoundPath(D.bodies[h.i], D.breech.cart);   // moving an automatic layout: from here on it's yours
			dragPlaneZ = PointZ(h.kind, h.i);
			if (!PointGet(h.kind, h.i, h.v, out hp0)) hp0 = new V2(0, 0);
			if (!MouseOnPlane(dragPlaneZ, out hpressW)) hpressW = hp0;
			hpressW = Snap(hpressW, Alt);
			path0 = (h.kind == 20 || h.kind == 21) && h.i >= 0 && h.i < D.joints.Count ? new List<V2>(D.joints[h.i].path) : new List<V2>();
		}
		dragH = h;
		dragMoved = false;
		jointSnap = default; cornerGuide = default;
		dragKind = 9;
	}

	// ---------------------------------------------------------------- dragging a handle
	void HandleDrag() {
		if (!dragLive) return;
		var D = doc.design;
		var h = dragH;
		if (h.kind == 0 || h.kind == 7) {
			if (h.i < 0 || h.i >= D.bodies.Count) return;
			var d = D.bodies[h.i];
			if (dragExtrude && h.kind == 7) {   // Ctrl-drag on an edge: its two corners copied, the copies dragged out: a new step
				int n = d.pts.Count, v = h.v;
				if (v < n) {
					V2 a = d.pts[v], b = d.pts[(v + 1) % n];
					int at = v + 1;
					d.pts.InsertRange(at, new[] { a, b });
					d.rad.InsertRange(at, new[] { 0.0, 0.0 });
					d.bulge.InsertRange(at, new[] { 0.0, 0.0 });
					d.bulge[v] = 0;
					selVs.Clear(); selVs.Add(at); selVs.Add(at + 1);
					selEdges.Clear(); selEdges.Add(at);
					dragOrig = new List<V2>(d.pts);
					dragMoved = true;
				}
				dragExtrude = false;
			}
			if (!MouseOnPart(h.i, dragPlaneZ, out V2 mm)) return;
			double dx = Snapv(mm.x - dragMM.x, Alt), dy = Snapv(mm.y - dragMM.y, Alt);
			if (axisLock == 1) dy = 0;
			if (axisLock == 2) dx = 0;
			if (dragOrig.Count == d.pts.Count) SnapCorners(h.i, ref dx, ref dy);
			if (dragOrig.Count == d.pts.Count) foreach (int v in selVs) if (v >= 0 && v < d.pts.Count) d.pts[v] = new V2(dragOrig[v].x + dx, dragOrig[v].y + dy);
			if (dx != 0 || dy != 0) dragMoved = true;
			doc.version++;
			liveText = selVs.Count == 1 ? $"{d.pts[selVs[0]].x:0.##}, {d.pts[selVs[0]].y:0.##} mm" : $"{dx:0.##}, {dy:0.##} mm";
			return;
		}
		if (!MouseOnPlane(dragPlaneZ, out V2 w)) return;
		w = Snap(w, Alt);
		V2 p = new V2(w.x + hp0.x - hpressW.x, w.y + hp0.y - hpressW.y);   // moved by the mouse's way, from where it was
		if (axisLock == 1) p.y = hp0.y;
		if (axisLock == 2) p.x = hp0.x;
		if (axisLock == 0 && Shift) {   // in a straight line from where it started: level, upright or 45 degrees
			double ddx = p.x - hp0.x, ddy = p.y - hp0.y, ang = Math.Atan2(ddy, ddx), q = Math.Round(ang / (Math.PI / 4)) * (Math.PI / 4);
			double l = ddx * Math.Cos(q) + ddy * Math.Sin(q);
			p = new V2(hp0.x + l * Math.Cos(q), hp0.y + l * Math.Sin(q));
			if (Math.Abs(Math.Cos(q)) < 1e-9) p.x = hp0.x;
			if (Math.Abs(Math.Sin(q)) < 1e-9) p.y = hp0.y;
		}
		if (h.kind == 20 && h.i >= 0 && h.i < D.joints.Count && path0.Count == D.joints[h.i].path.Count) {   // the track as a whole, by its middle
			V2 mid = SnapJointPoint(h.i, p, dragPlaneZ);
			var path = D.joints[h.i].path;
			for (int k = 0; k < path0.Count; k++) path[k] = new V2(path0[k].x + mid.x - hp0.x, path0[k].y + mid.y - hp0.y);
			liveText = $"{mid.x:0.#}, {mid.y:0.#} mm";
		} else if (h.kind == 21 && h.i >= 0 && h.i < D.joints.Count && path0.Count == D.joints[h.i].path.Count && path0.Count >= 2) {
			// turned about its middle by the mouse's angle round it (Shift: 15 degree steps; on the grid: 5)
			V2 c = TrackMiddle(path0);
			double a0 = Math.Atan2(hpressW.y - c.y, hpressW.x - c.x), a1 = Math.Atan2(w.y - c.y, w.x - c.x), da = a1 - a0;
			double bse = Math.Atan2(path0[^1].y - path0[0].y, path0[^1].x - path0[0].x);
			if (Shift || !Alt) { double st = Shift ? Math.PI / 12 : Math.PI / 36; da = Math.Round((bse + da) / st) * st - bse; }
			double cs = Math.Cos(da), sn = Math.Sin(da);
			var path = D.joints[h.i].path;
			for (int k = 0; k < path0.Count; k++) { double x = path0[k].x - c.x, y = path0[k].y - c.y; path[k] = new V2(c.x + x * cs - y * sn, c.y + x * sn + y * cs); }
			trackTurn = (bse + da) * 180 / Math.PI;
			double shown = -trackTurn;
			while (shown > 180) shown -= 360;
			while (shown <= -180) shown += 360;
			liveText = $"{shown:0.#}° from level";
		} else {
			PointSet(h.kind, h.i, h.v, p);
			if (h.kind == 14 || h.kind == 15) liveText = h.kind == 14 ? $"Holds open {sim.holdPoint(D.breech):0.#} mm back" : $"The sear holds it {sim.searPoint(D.breech):0.#} mm back";
			else liveText = $"{p.x:0.#}, {p.y:0.#} mm";
		}
		dragMoved = true;
		doc.version++;
	}
	void HandleReleased() {
		liveText = "";
		var D = doc.design;
		if (dragMoved) {
			doc.nextLabel = dragH.kind == 0 ? (selVs.Count > 1 ? $"Moved {selVs.Count} corners of " : "Moved a corner of ") + PartName(dragH.i)
				: dragH.kind == 7 ? (selEdges.Count > 1 ? $"Moved {selEdges.Count} edges of " : "Moved an edge of ") + PartName(dragH.i)
				: "Moved the " + PointName(dragH.kind);
			doc.Commit(dragH.kind == 0 || dragH.kind == 7 ? dragH.i : sel);
		} else if (dragH.kind == 8) doc.Revert();   // (only picked: an automatic round path stays automatic)
		jointSnap = default; cornerGuide = default;
		axisLock = 0;
		dragKind = 0;
	}
	string PointName(int kind) => kind switch {
		5 => "breech face", 6 => "muzzle", 8 => "round path", 14 => "hold-open point", 15 => "sear point", 17 => "rear sight", 18 => "front sight",
		19 => "nipple", 20 => "track", 21 => "track", _ => "point",
	};

	// dragged corners line up with other corners (this part's, or a part's within 20 mm) within 4 px; Alt: free
	void SnapCorners(int bi, ref double dx, ref double dy) {
		cornerGuide = default;
		if (Alt || selVs.Count == 0) return;
		var D = doc.design;
		double z = FrontZ(bi);
		double ppm = PxPerMM(Space.FromDesign(dragOrig.Count > 0 ? dragOrig[0].x : 0, dragOrig.Count > 0 ? dragOrig[0].y : 0, z));
		if (projectOverride != null && Project(Space.FromDesign(0, 0, z), out var s0) && Project(Space.FromDesign(10, 0, z), out var s1)) ppm = (s1 - s0).Length / 10;
		if (ppm < 1e-6) return;
		double reach = 4 / ppm, bx = reach, by = reach, gotx = dx, goty = dy;
		var targets = new List<V2>();
		for (int v = 0; v < dragOrig.Count; v++) if (!selVs.Contains(v)) targets.Add(dragOrig[v]);
		double lx = 1e9, ly = 1e9, hx = -1e9, hy = -1e9;
		foreach (var q in dragOrig) { lx = Math.Min(lx, q.x); ly = Math.Min(ly, q.y); hx = Math.Max(hx, q.x); hy = Math.Max(hy, q.y); }
		for (int k = 0; k < D.bodies.Count; k++) {
			if (k == bi || !partShown(D, D.bodies[k])) continue;
			foreach (var q in D.bodies[k].pts) if (q.x > lx - 20 && q.x < hx + 20 && q.y > ly - 20 && q.y < hy + 20) targets.Add(q);
		}
		foreach (int v in selVs) {
			if (v < 0 || v >= dragOrig.Count) continue;
			V2 o = dragOrig[v];
			foreach (var t in targets) {
				if (axisLock != 2 && Math.Abs(o.x + dx - t.x) < bx) { bx = Math.Abs(o.x + dx - t.x); gotx = t.x - o.x; cornerGuide.x = true; cornerGuide.gx = t; }
				if (axisLock != 1 && Math.Abs(o.y + dy - t.y) < by) { by = Math.Abs(o.y + dy - t.y); goty = t.y - o.y; cornerGuide.y = true; cornerGuide.gy = t; }
			}
		}
		dx = gotx; dy = goty;
		if (selVs.Count > 0 && selVs[0] >= 0 && selVs[0] < dragOrig.Count) cornerGuide.at = new V2(dragOrig[selVs[0]].x + dx, dragOrig[selVs[0]].y + dy);
		cornerGuide.z = z;
	}
	// a joint's point snaps onto a corner, the middle or a round hole of a part it holds, or onto another pin (8 px; Alt: free)
	V2 SnapJointPoint(int ji, V2 p, double z) {
		jointSnap = default;
		var D = doc.design;
		if (Alt || ji < 0 || ji >= D.joints.Count || !Project(Space.FromDesign(p.x, p.y, z), out var ms)) return p;
		var j = D.joints[ji];
		float best = 8;
		void Try(V2 q, string what) {
			if (!Project(Space.FromDesign(q.x, q.y, z), out var s)) return;
			float d = (s - ms).Length;
			if (d < best) { best = d; jointSnap = (true, q, z, what); }
		}
		foreach (var id in jointParts(j)) {
			int bi = D.bodyIndex(id);
			if (bi < 0) continue;
			var b = D.bodies[bi];
			foreach (var q in b.pts) Try(q, b.name + ": a corner");
			Try(centroidOf(b), b.name + ": the middle");
			foreach (var c in b.carves) if ((c.shape == "circle" || c.shape == "half") && Math.Abs(c.dz) > 0.9) Try(c.at, b.name + ": a hole");
		}
		for (int k = 0; k < D.joints.Count; k++) if (k != ji && D.joints[k].type == "pin") Try(D.joints[k].p, "another pin");
		return jointSnap.on ? jointSnap.at : p;
	}

	// ---------------------------------------------------------------- moving whole parts (dragKind 3)
	(double x0, double x1, double y0, double y1) BoxOf(List<int> parts) {
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (int k in parts) foreach (var p in outlineOf(doc.design.bodies[k])) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		return (x0, x1, y0, y1);
	}
	double PxPerMMAtSel() {
		if (!PartSel) return 1;
		var c = centroidOf(doc.design.bodies[sel]);
		double z = doc.design.bodies[sel].z;
		if (Project(Space.FromDesign(c.x, c.y, z), out var a) && Project(Space.FromDesign(c.x + 10, c.y, z), out var b)) return (b - a).Length / 10;
		return 1;
	}
	// the move so far (mm), snapped so the group's left, middle or right lines up with a nearby part's, and the same up and down
	public V2 SnapMove(V2 d, List<int> group, V2 already) {
		moveGuide = default;
		if (Alt) return d;
		double ppm = PxPerMMAtSel();
		if (ppm < 1e-6) return d;
		var g = BoxOf(group);
		g.x0 -= already.x; g.x1 -= already.x; g.y0 -= already.y; g.y1 -= already.y;   // (where it started)
		double[] xs = { g.x0, (g.x0 + g.x1) / 2, g.x1 }, ys = { g.y0, (g.y0 + g.y1) / 2, g.y1 };
		double bx = 3 / ppm, by = 3 / ppm, gotx = d.x, goty = d.y;
		var D = doc.design;
		for (int k = 0; k < D.bodies.Count; k++) {
			if (group.Contains(k) || !partShown(D, D.bodies[k])) continue;
			var o = BoxOf(new List<int> { k });
			if (o.x0 > g.x1 + d.x + 15 || o.x1 < g.x0 + d.x - 15 || o.y0 > g.y1 + d.y + 15 || o.y1 < g.y0 + d.y - 15) continue;   // (only parts near where it's going)
			double[] ox = { o.x0, (o.x0 + o.x1) / 2, o.x1 }, oy = { o.y0, (o.y0 + o.y1) / 2, o.y1 };
			for (int ia = 0; ia < 3; ia++) for (int it = 0; it < 3; it++) {   // edges to edges, middle to middle
				if ((ia == 1) != (it == 1)) continue;
				double a = xs[ia], t = ox[it];
				if (Math.Abs(a + d.x - t) < bx) { bx = Math.Abs(a + d.x - t); gotx = t - a; moveGuide.x = true; moveGuide.gx = t; moveGuide.y0 = Math.Min(o.y0, g.y0 + d.y); moveGuide.y1 = Math.Max(o.y1, g.y1 + d.y); }
				a = ys[ia]; t = oy[it];
				if (Math.Abs(a + d.y - t) < by) { by = Math.Abs(a + d.y - t); goty = t - a; moveGuide.y = true; moveGuide.gy = t; moveGuide.x0 = Math.Min(o.x0, g.x0 + d.x); moveGuide.x1 = Math.Max(o.x1, g.x1 + d.x); }
			}
		}
		return new V2(gotx, goty);
	}
	static bool ParseMM(string s, out double v) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);

	void MoveDrag(Vector2 delta) {
		if (!dragLive) return;
		var group = tool == Tool.Move ? PickedPieces() : movePiece;
		if (axisLock == 3) {   // depth: the mouse's up and down pushes it toward you or away
			double perPx = 1 / Math.Max(1e-6, PxPerMMAtSel());
			zDrag -= delta.y * perPx;
			double dz = Snapv(zDrag, Alt) - zDragLast;
			if (dz != 0) {
				foreach (int k in group) doc.design.bodies[k].z += dz;
				zDragLast += dz; moveMoved = true; doc.version++;
			}
			liveText = $"In depth {zDragLast:0.##} mm";
			return;
		}
		if (!MouseOnPlane(moveZ, out V2 p)) return;
		V2 d = new V2(Snapv(p.x - moveFrom.x, Alt), Snapv(p.y - moveFrom.y, Alt));
		if (moveTyped != "" && moveTyped != "-" && ParseMM(moveTyped, out double tv)) {   // a typed distance, the way the mouse went
			double dl = Math.Sqrt((p.x - moveFrom.x) * (p.x - moveFrom.x) + (p.y - moveFrom.y) * (p.y - moveFrom.y));
			V2 u = dl > 1e-9 ? new V2((p.x - moveFrom.x) / dl, (p.y - moveFrom.y) / dl) : new V2(1, 0);
			if (axisLock == 1) u = new V2(u.x >= 0 ? 1 : -1, 0);
			if (axisLock == 2) u = new V2(0, u.y >= 0 ? 1 : -1);
			d = new V2(u.x * tv, u.y * tv);
			moveGuide = default;
		} else d = SnapMove(d, group, moveLast);
		if (axisLock == 0 && Shift) { if (Math.Abs(d.x) > Math.Abs(d.y)) d.y = 0; else d.x = 0; }   // (only along, or only up and down)
		if (axisLock == 1) d.y = 0;
		if (axisLock == 2) d.x = 0;
		double ddx = d.x - moveLast.x, ddy = d.y - moveLast.y;
		if (ddx != 0 || ddy != 0) {
			foreach (int k in group) doc.MoveBody(k, ddx, ddy);
			moveLast = d; moveMoved = true; doc.version++;
		}
		double dist = Math.Sqrt(moveLast.x * moveLast.x + moveLast.y * moveLast.y);
		liveText = moveTyped != "" ? "Move " + moveTyped + " mm   (Enter)" : $"{dist:0.##} mm   (or type a number)";
	}
	void MoveReleased() {
		liveText = "";
		var D = doc.design;
		if (moveMoved) {
			string before = doc.LastSnap;
			var ids = new List<string>();
			foreach (int k in (tool == Tool.Move ? PickedPieces() : movePiece)) ids.Add(D.bodies[k].id);
			double dl = Math.Sqrt(moveLast.x * moveLast.x + moveLast.y * moveLast.y);
			doc.nextLabel = axisLock == 3 ? $"Moved {PartName(sel)} {zDragLast:0.##} mm in depth" : $"Moved {PartName(sel)} {dl:0.##} mm";
			doc.Commit(sel);
			lastMove = dl > 1e-9 && axisLock != 3 ? new LastMove { before = before, after = doc.LastSnap, ids = ids, dir = new V2(moveLast.x / dl, moveLast.y / dl), dist = dl } : null;
		} else if (!dragLive && pressNext >= 0 && pressNext < D.bodies.Count) {   // a click on the selected part: the one behind it
			SelectPart(pressNext);
		}
		pressNext = -1;
		moveTyped = "";
		moveGuide = default;
		axisLock = 0;
		dragKind = 0;
	}
	// after a move (Move, nothing held): a typed number and Enter does it again, exactly that far the same way
	public bool MoveTypedOpen => tool == Tool.Move && dragKind == 0 && lastMove != null && doc.LastSnap == lastMove.after;
	bool MoveTypedAfter() {
		if (!MoveTypedOpen) { if (dragKind == 0) { lastMove = null; } return false; }
		bool enter = TypeKeys(ref moveTyped);
		if (Input.Keyboard.Pressed("escape") && moveTyped != "") { moveTyped = ""; return true; }
		if (!enter) return moveTyped != "";
		if (ParseMM(moveTyped, out double v)) ExactMove(v);
		moveTyped = "";
		return true;
	}
	public void ExactMove(double v) {   // the last move again, exactly v mm the same way (one undo step)
		if (lastMove == null) return;
		string before = lastMove.before;
		if (!doc.ReplaceLastStep(before)) return;
		var D = doc.design;
		foreach (var id in lastMove.ids) { int k = D.bodyIndex(id); if (k >= 0) doc.MoveBody(k, lastMove.dir.x * v, lastMove.dir.y * v); }
		int first = lastMove.ids.Count > 0 ? D.bodyIndex(lastMove.ids[0]) : -1;
		doc.nextLabel = $"Moved {PartName(first)} {v:0.##} mm";
		doc.Commit(sel);
		lastMove.after = doc.LastSnap; lastMove.dist = v;
		Toast($"Moved exactly {v:0.##} mm.");
	}
	// digits, a point, a minus first; Backspace takes one back. True on Enter with something typed
	static bool TypeKeys(ref string s) {
		for (int d = 0; d <= 9; d++) if (Input.Keyboard.Pressed(d.ToString()) && s.Length < 12) s += d.ToString();
		if (Input.Keyboard.Pressed("period") && !s.Contains('.') && s.Length < 12) s += ".";
		if (Input.Keyboard.Pressed("minus") && s == "") s = "-";
		if (Input.Keyboard.Pressed("backspace") && s.Length > 0) s = s.Substring(0, s.Length - 1);
		return Input.Keyboard.Pressed("enter") && s != "" && s != "-";
	}

	// keys while dragging: X or Y keeps to one axis (again: free), Z moves a whole part in depth; a typed distance
	void DragKeys() {
		foreach (var (key, ax) in new[] { ("x", 1), ("y", 2), ("z", 3) }) {
			if (!Input.Keyboard.Pressed(key)) continue;
			if (ax == 3 && dragKind != 3) { Toast("Only a whole part moves in depth: corners and points stay in the side view."); continue; }
			axisLock = axisLock == ax ? 0 : ax;
			zDrag = zDragLast = 0;
		}
		if (dragKind == 3 && dragLive && axisLock != 3 && TypeKeys(ref moveTyped)) {   // Enter: the typed distance, and the move ends there
			MoveDrag(Vector2.Zero);
			MoveReleased();
			enterHold = held[0];
		}
	}

	// ---------------------------------------------------------------- faces (Faces)
	static bool SameFace(Building.Face a, Building.Face b) => a.body == b.body && a.kind == b.kind && (a.kind == 1 || a.kind == 2 || a.kind == 4 || a.edge == b.edge);
	void FacePressed(Building.Face f, Vector3 at) {
		var D = doc.design;
		int idx = selFaces.FindIndex(g => SameFace(g, f));
		if (Shift) { if (idx >= 0) selFaces.RemoveAt(idx); else selFaces.Add(f); dragKind = 0; return; }
		if (idx < 0) { selFaces.Clear(); selFaces.Add(f); }
		bool several = selFaces.Count > 1;
		foreach (var g in selFaces) several &= g.kind <= 2;   // (a round part's ends and sides push one at a time)
		var d = D.bodies[sel];
		var nn = Building.Normal(D, f);
		if (!several || Ctrl || !Building.Flat(d)) {
			selFaces.Clear(); selFaces.Add(f);
			pushFrom = sel;
			push = Building.Push.Begin(D, f, Ctrl, out string note);
			if (note != null) Toast(note);
			var pn = Building.Normal(D, push.face);
			pushAt = at;
			pushDirW = DirW(pn.x, pn.y, pn.z);
			pushed = 0;
			if (push.extruded) { sel = push.face.body; selVsPart = D.bodies[sel].id; doc.version++; }
			if (!toldFace) { toldFace = true; Toast("Drag a picked face to push or pull it; Shift-click picks more faces to push together."); }
			dragKind = 5;
			return;
		}
		fixShape(d);
		multiOrig = d.Clone();
		multiBody = sel;
		multiF.Clear(); multiF.AddRange(selFaces);
		multiAt = at;
		multiDirW = DirW(nn.x, nn.y, nn.z);
		multiP = 0;
		typedNum = "";
		dragKind = 12;
	}
	// every picked face pushed out p mm from the part as it was: side walls' corners along their own outward (a shared
	// corner gets both), the near and far faces make it thicker
	public void MultiApply(double p) {
		var D = doc.design;
		if (multiBody < 0 || multiBody >= D.bodies.Count || multiOrig == null) return;
		var d = multiOrig.Clone();
		D.bodies[multiBody] = d;
		int n = d.pts.Count, nearC = 0, farC = 0;
		var add = new V2[n];
		foreach (var f in multiF) {
			if (f.kind == 0 && f.edge >= 0 && f.edge < n) {
				V2 o = Building.Outward(multiOrig, f.edge);
				foreach (int v in new[] { f.edge, (f.edge + 1) % n }) add[v] = new V2(add[v].x + o.x * p, add[v].y + o.y * p);
			} else if (f.kind == 1) nearC++;
			else if (f.kind == 2) farC++;
		}
		for (int v = 0; v < n; v++) d.pts[v] = new V2(d.pts[v].x + add[v].x, d.pts[v].y + add[v].y);
		if (nearC > 0 || farC > 0) {
			double t0 = multiOrig.thick, t = Math.Max(0.5, t0 + p * ((nearC > 0 ? 1 : 0) + (farC > 0 ? 1 : 0))), dt = t - t0;
			d.thick = t;
			if (nearC > 0 && farC == 0) d.z = multiOrig.z + dt / 2;
			else if (farC > 0 && nearC == 0) d.z = multiOrig.z - dt / 2;
			carve.rethick(d, t0);
		}
		multiP = p;
		doc.version++;
	}
	void MultiDrag() {
		if (Cam == null && projectOverride == null) return;
		double amount;
		if (typedNum != "" && typedNum != "-" && ParseMM(typedNum, out double tv)) amount = tv;
		else {
			if (!dragLive) return;
			var m = Mouse.Position;
			if (!Project(multiAt, out var s0) || !Project(multiAt + multiDirW * Space.MM, out var s1)) return;
			var sd = s1 - s0;
			float l2 = sd.x * sd.x + sd.y * sd.y;
			if (l2 < 1e-6f) amount = -(m.y - pressAt.y) / Math.Max(1e-3, PxPerMM(multiAt));   // (the face looks at you: up is out)
			else amount = ((m.x - pressAt.x) * sd.x + (m.y - pressAt.y) * sd.y) / l2;
			amount = Snapv(amount, Alt);
		}
		MultiApply(amount);
		liveText = $"{multiF.Count} faces {amount:0.##} mm" + (typedNum == "" ? "   (or type a number, Enter)" : "");
	}
	void MultiReleased(bool cancel = false) {
		liveText = "";
		var D = doc.design;
		if (!cancel && Math.Abs(multiP) > 1e-9) {
			doc.nextLabel = $"Pushed {multiF.Count} faces of {multiOrig.name} {multiP:0.##} mm";
			doc.Commit(sel);
		} else if (multiBody >= 0 && multiBody < D.bodies.Count && multiOrig != null) { D.bodies[multiBody] = multiOrig; doc.version++; }
		multiOrig = null; multiBody = -1;
		typedNum = "";
		dragKind = 0;
	}
	void MultiKeys() {
		if (Input.Keyboard.Pressed("escape")) { MultiReleased(true); return; }
		if (TypeKeys(ref typedNum)) { MultiDrag(); MultiReleased(); enterHold = held[0]; }
	}
	// a box over the selected part's sides: those with all four corners inside are picked
	void BoxPickFaces(Func<Vector2, bool> inside, bool add) {
		if (!PartSel) return;
		var d = doc.design.bodies[sel];
		if (!add) selFaces.Clear();
		if (!Building.Flat(d)) return;
		int n = d.pts.Count;
		double zn = d.z + d.thick / 2, zf = d.z - d.thick / 2;
		bool In(V2 p, double z) => Project(LeanW(sel, p.x, p.y, z), out var s) && inside(s);
		for (int e = 0; e < n; e++) {
			V2 a = d.pts[e], b = d.pts[(e + 1) % n];
			if (!(In(a, zn) && In(b, zn) && In(a, zf) && In(b, zf))) continue;
			var f = new Building.Face(sel, 0, e);
			if (!selFaces.Exists(g => SameFace(g, f))) selFaces.Add(f);
		}
		if (selFaces.Count > 0) Toast($"{selFaces.Count} face{(selFaces.Count == 1 ? "" : "s")} picked. Drag one to push them all out together; Shift-click adds or takes one out.");
	}

	// ---------------------------------------------------------------- the box (dragKind 11)
	void BoxReleased() {
		dragKind = 0;
		var D = doc.design;
		var m = Mouse.Position;
		float x0 = MathF.Min(boxStart.x, m.x), x1 = MathF.Max(boxStart.x, m.x), y0 = MathF.Min(boxStart.y, m.y), y1 = MathF.Max(boxStart.y, m.y);
		bool inside(Vector2 s) => s.x >= x0 && s.x <= x1 && s.y >= y0 && s.y <= y1;
		bool onPart = false;
		if (PartSel && RayAt(m, out var ray)) foreach (var hh in view.PickAll(ray, Pickable)) onPart |= hh.s.tmpl == sel;
		if (!onPart && PartSel && (selMode == 1 || selMode == 2)) onPart = EdgeNear(m, 10) >= 0;   // (a click on its edge, just outside: still on it)
		if (x1 - x0 < 4 && y1 - y0 < 4) {   // a click
			if (!Shift) {
				if (onPart && selMode != 0) { selVs.Clear(); selEdges.Clear(); selFaces.Clear(); }
				else { SelectPart(-1); selJoint = -1; armedKind = -1; }
			}
			return;
		}
		if (selMode == 0) {   // whole parts whose middle is inside the box
			if (!Shift) SelectPart(-1);
			int n = 0;
			for (int i = 0; i < D.bodies.Count; i++) {
				if (!partPickable(D, D.bodies[i]) || PartPicked(i)) continue;
				var c = centroidOf(D.bodies[i]);
				if (!Project(Space.FromDesign(c.x, c.y, D.bodies[i].z), out var s) || !inside(s)) continue;
				if (!PartSel) SelectPart(i); else selMore.Add(D.bodies[i].id);
				n++;
			}
			selVs.Clear(); selEdges.Clear(); selFaces.Clear();
			if (n > 0) Toast($"{PickedParts().Count} parts picked. Drag any of them to move them together.");
			return;
		}
		if (!PartSel) return;
		var d = D.bodies[sel];
		double z = FrontZ(sel);
		int cnt = d.pts.Count;
		bool In(int v) => Project(LeanW(sel, d.pts[v].x, d.pts[v].y, z), out var s) && inside(s);
		if (selMode == 2) {   // edges with both ends inside
			if (!Shift) selEdges.Clear();
			for (int e = 0; e < cnt; e++) if (In(e) && In((e + 1) % cnt) && !selEdges.Contains(e)) selEdges.Add(e);
			EdgeCorners(cnt);
			if (selEdges.Count > 0) Toast($"{selEdges.Count} edge{(selEdges.Count == 1 ? "" : "s")} picked. Drag one to move them together.");
			return;
		}
		if (selMode == 3) { BoxPickFaces(inside, Shift); return; }
		if (!Shift) selVs.Clear();
		for (int v = 0; v < cnt; v++) if (In(v) && !selVs.Contains(v)) selVs.Add(v);
		if (selVs.Count > 0) Toast($"{selVs.Count} corner{(selVs.Count == 1 ? "" : "s")} picked. Drag one to move them together; the arrow keys nudge them.");
	}

	// ---------------------------------------------------------------- arrows on the picked corners or point (dragKind 10)
	bool CornerArrowsShown => mode == Mode.Build && tool == Tool.Move && editArrows && dragKind == 0 && PartSel && (selMode == 1 || selMode == 2) && selVs.Count > 0 && !meshShaped(doc.design.bodies[sel]);
	bool PointArrowsShown {
		get {
			if (!(mode == Mode.Build && tool == Tool.Move && editArrows && dragKind == 0)) return false;
			int k = armedKind;
			if (!((k >= 1 && k <= 6) || k == 8 || k == 14 || k == 15 || k == 17 || k == 18 || k == 19 || k == 20)) return false;
			if (k == 2 && armedI >= 0 && armedI < doc.design.joints.Count && armedV == 0 && doc.design.joints[armedI].type == "magwell") return false;   // (the seat moves the magazine: drag it)
			return PointGet(k, armedI, armedV, out _);
		}
	}
	void CornerArrowsSetup() {
		var d = doc.design.bodies[sel];
		double z = FrontZ(sel), x = 0, y = 0;
		int n = 0;
		foreach (int v in selVs) if (v >= 0 && v < d.pts.Count) { x += d.pts[v].x; y += d.pts[v].y; n++; }
		if (n == 0) return;
		cornerA.c = LeanW(sel, x / n, y / n, z);
		cornerA.ax[0] = LeanDirW(sel, 1, 0, 0); cornerA.ax[1] = LeanDirW(sel, 0, -1, 0); cornerA.ax[2] = Vector3.Zero;
		cornerA.label[0] = "Along"; cornerA.label[1] = "Up"; cornerA.label[2] = "";
		Gizmo.Fit(cornerA, ProjectF, 64);
	}
	void PointArrowsSetup(int kind, int i, int v) {
		if (!PointGet(kind, i, v, out V2 p)) return;
		pointA.c = Space.FromDesign(p.x, p.y, PointZ(kind, i));
		pointA.ax[0] = DirW(1, 0, 0); pointA.ax[1] = kind == 14 || kind == 15 ? Vector3.Zero : DirW(0, -1, 0); pointA.ax[2] = Vector3.Zero;   // (hold-open and sear: along the bore only)
		pointA.label[0] = "Along"; pointA.label[1] = "Up"; pointA.label[2] = "";
		Gizmo.Fit(pointA, ProjectF, 56);
	}
	bool SelArrowsPressed(Vector2 m) {
		if (CornerArrowsShown) {
			CornerArrowsSetup();
			int k = Gizmo.Pick(cornerA, ProjectF, m);
			if (k >= 0) {
				arrowsCorner = true;
				arrowOrig = new List<V2>(doc.design.bodies[sel].pts);
				arrowMoved = 0;
				typedNum = "";
				Gizmo.Begin(cornerA, k, ProjectF, m);
				dragKind = 10;
				return true;
			}
		}
		if (PointArrowsShown) {
			PointArrowsSetup(armedKind, armedI, armedV);
			int k = Gizmo.Pick(pointA, ProjectF, m);
			if (k >= 0) {
				arrowsCorner = false;
				apK = armedKind; apI = armedI; apV = armedV;
				PointGet(apK, apI, apV, out pointOrig);
				arrowMoved = 0;
				typedNum = "";
				Gizmo.Begin(pointA, k, ProjectF, m);
				dragKind = 10;
				return true;
			}
		}
		return false;
	}
	void SelArrowsDrag() {
		var g = arrowsCorner ? cornerA : pointA;
		if (g.axis < 0) return;
		double mm = Gizmo.Drag(g, Mouse.Position) / Space.MM;
		if (typedNum != "" && typedNum != "-" && ParseMM(typedNum, out double tv)) mm = tv;
		else mm = Snapv(mm, Alt);
		g.moved = mm * Space.MM;
		arrowMoved = mm;
		if (arrowsCorner) {
			if (!PartSel) return;
			var d = doc.design.bodies[sel];
			if (arrowOrig.Count != d.pts.Count) return;
			foreach (int v in selVs) if (v >= 0 && v < d.pts.Count) d.pts[v] = g.axis == 0 ? new V2(arrowOrig[v].x + mm, arrowOrig[v].y) : new V2(arrowOrig[v].x, arrowOrig[v].y - mm);
		} else {
			V2 p = pointOrig;
			if (g.axis == 0) p.x += mm; else p.y -= mm;   // (the design's y runs down)
			PointSet(apK, apI, apV, p);
		}
		doc.version++;
		liveText = $"{g.label[g.axis]} {mm:0.##} mm" + (typedNum == "" ? "   (or type a number, Enter)" : "");
	}
	void SelArrowsReleased(bool cancel = false) {
		liveText = "";
		var g = arrowsCorner ? cornerA : pointA;
		if (cancel || Math.Abs(arrowMoved) < 1e-9) { if (Math.Abs(arrowMoved) > 1e-9) doc.Revert(); }
		else {
			doc.nextLabel = arrowsCorner ? (selVs.Count > 1 ? $"Moved {selVs.Count} corners of " : "Moved a corner of ") + PartName(sel) : "Moved the " + PointName(apK);
			doc.Commit(sel);
		}
		g.axis = -1;
		typedNum = "";
		dragKind = 0;
	}
	void SelArrowsKeys() {
		if (Input.Keyboard.Pressed("escape")) { SelArrowsReleased(true); return; }
		if (TypeKeys(ref typedNum)) { SelArrowsDrag(); SelArrowsReleased(); enterHold = held[0]; }
	}
	void SelArrowsHover() {
		cornerA.hot = pointA.hot = -1;
		if (dragKind != 0) return;
		var m = Mouse.Position;
		if (CornerArrowsShown) { CornerArrowsSetup(); cornerA.hot = Gizmo.Pick(cornerA, ProjectF, m); }
		if (cornerA.hot < 0 && PointArrowsShown) { PointArrowsSetup(armedKind, armedI, armedV); pointA.hot = Gizmo.Pick(pointA, ProjectF, m); }
	}
	public Arrows CornerArrows => cornerA;   // (checks)
	public Arrows PointArrows => pointA;

	// ---------------------------------------------------------------- keys (designer, nothing held)
	// Ctrl+D a copy, Ctrl+C / Ctrl+V a piece, Delete or Backspace what's picked, the arrow keys nudge (Shift: x10)
	void EditKeys() {
		if (MoveTypedAfter()) return;
		if (Ctrl && Input.Keyboard.Pressed("d")) { DuplicateSel(); return; }
		if (Ctrl && Input.Keyboard.Pressed("c")) { CopySelection(); return; }
		if (Ctrl && Input.Keyboard.Pressed("v")) { PasteClipboard(); return; }
		if (Input.Keyboard.Pressed("del") || (!Ctrl && Input.Keyboard.Pressed("backspace"))) { DeleteSel(); return; }
		if (PartSel) {
			double st = Prefs.Nudge * (Shift ? 10 : 1), dx = 0, dy = 0;
			if (Input.Keyboard.Pressed("leftarrow")) dx = -st;
			if (Input.Keyboard.Pressed("rightarrow")) dx = st;
			if (Input.Keyboard.Pressed("uparrow")) dy = -st;
			if (Input.Keyboard.Pressed("downarrow")) dy = st;
			if (dx != 0 || dy != 0) Nudge(dx, dy);
		}
	}
	public void Nudge(double dx, double dy) {
		var D = doc.design;
		if (!PartSel) return;
		var d = D.bodies[sel];
		if (selVs.Count > 0 && (selMode == 1 || selMode == 2)) {
			foreach (int v in selVs) if (v < d.pts.Count) d.pts[v] = new V2(d.pts[v].x + dx, d.pts[v].y + dy);
			doc.nextLabel = (selVs.Count > 1 ? $"Nudged {selVs.Count} corners of " : "Nudged a corner of ") + PartName(sel);
		} else {
			foreach (int k in PickedPieces()) doc.MoveBody(k, dx, dy);   // a welded piece moves as one (and every part picked with it)
			doc.nextLabel = "Nudged " + PartName(sel);
		}
		doc.Commit(sel);
	}

	// Delete: every picked part, or the picked corners (a part keeps at least 3), or the part, or the picked joint
	public void DeleteSel() {
		var D = doc.design;
		if (PartSel && selMore.Count > 0 && selVs.Count == 0) {
			var ids = new List<string>();
			foreach (int k in PickedParts()) ids.Add(D.bodies[k].id);
			foreach (var id in ids) {
				int k = D.bodyIndex(id);
				if (k < 0) continue;
				D.bodies.RemoveAt(k);
				dropPartJoints(D, id);
				foreach (var h in new[] { D.pose.firing, D.pose.support, D.pose.butt }) if (h.part == id) h.on = false;
			}
			SelectPart(-1);
			doc.nextLabel = $"Deleted {ids.Count} parts";
			doc.Commit();
			Toast($"{ids.Count} parts deleted (Ctrl+Z brings them back).");
			return;
		}
		if (PartSel) {
			var d = D.bodies[sel];
			if (selVs.Count > 0 && (selMode == 1 || selMode == 2)) {
				if (d.pts.Count < selVs.Count + 3) { Toast("A part needs at least 3 corners."); return; }
				fixShape(d);
				var vs = new List<int>(selVs);
				vs.Sort(); vs.Reverse();
				foreach (int v in vs) if (v < d.pts.Count) { d.pts.RemoveAt(v); d.rad.RemoveAt(v); d.bulge.RemoveAt(v); }
				doc.nextLabel = (vs.Count > 1 ? $"Removed {vs.Count} corners of " : "Removed a corner of ") + PartName(sel);
				selVs.Clear(); selEdges.Clear();
				doc.Commit(sel);
				return;
			}
			DeleteSelected();
			return;
		}
		if (selJoint >= 0 && selJoint < D.joints.Count) {
			string what = D.joints[selJoint].type;
			D.joints.RemoveAt(selJoint);
			selJoint = -1;
			doc.nextLabel = "Removed a " + what;
			doc.Commit();
			Toast("The " + what + " is gone (Ctrl+Z brings it back).");
		}
	}

	// Ctrl+D: a copy of the picked parts, 10 mm along and down (several: welded together the way they were)
	public void DuplicateSel() {
		var D = doc.design;
		if (!PartSel) return;
		var tags = new Dictionary<string, string>();
		var ids = new List<string>();
		bool many = selMore.Count > 0;
		foreach (int k in PickedParts()) {
			var c = D.bodies[k].Clone();
			c.id = Building.Uid(D); c.name += " copy"; c.magazine = false; c.mirror = ""; c.ghost = false;
			if (!many) c.weld = "";   // (a copy of one part is a part on its own)
			else if (!string.IsNullOrEmpty(c.weld)) { if (!tags.TryGetValue(c.weld, out var t)) { t = "w-" + Building.Uid(D); tags[c.weld] = t; } c.weld = t; }
			for (int q = 0; q < c.pts.Count; q++) c.pts[q] = new V2(c.pts[q].x + 10, c.pts[q].y + 10);
			for (int q = 0; q < c.roundPath.Count; q++) c.roundPath[q] = new V2(c.roundPath[q].x + 10, c.roundPath[q].y + 10);
			carve.moveCarves(c, 10, 10);
			if (c.ctrl != "none") c.ctrlPt = new V2(c.ctrlPt.x + 10, c.ctrlPt.y + 10);
			c.edLayer = -1;
			ids.Add(c.id);
			D.bodies.Add(c);
		}
		SelectPart(D.bodyIndex(ids[0]));
		for (int k = 1; k < ids.Count; k++) selMore.Add(ids[k]);
		doc.nextLabel = ids.Count > 1 ? $"Copied {ids.Count} parts" : "Copied " + PartName(sel);
		doc.Commit(sel);
		Toast(ids.Count > 1 ? $"{ids.Count} copies made, 10 mm along and down. Drag them where you want them." : "A copy, 10 mm along and down. Drag it where you want it.");
	}

	// ---------------------------------------------------------------- copy and paste (pieces.cpp): a part, its welded piece
	// and the joints inside it as blueprint text with a "gunsmithPiece" marker; the system clipboard gets it too
	static string pieceClip;
	public string PieceText(int bi) {
		var D = doc.design;
		if (bi < 0 || bi >= D.bodies.Count) return "";
		var sub = new Design();
		var ids = new HashSet<string>();
		foreach (int k in doc.Piece(bi)) { sub.bodies.Add(D.bodies[k].Clone()); ids.Add(D.bodies[k].id); }
		foreach (var j in D.joints) {   // the joints inside the piece (and pins or slots to the ground)
			if (!ids.Contains(j.a) || !(ids.Contains(j.b) || j.b == "world")) continue;
			var c = j.Clone();
			if (!string.IsNullOrEmpty(c.rel) && !ids.Contains(c.rel)) c.rel = "";
			c.more.RemoveAll(m => !ids.Contains(m));
			sub.joints.Add(c);
		}
		sub.name = D.bodies[bi].name;
		string json = designToJson(sub);
		int brace = json.IndexOf('{');
		return brace < 0 ? json : json.Substring(0, brace + 1) + "\"gunsmithPiece\": 1, " + json.Substring(brace + 1);
	}
	public bool InsertPiece(string text, double dx, double dy) {
		if (string.IsNullOrEmpty(text) || !text.Contains("\"gunsmithPiece\"")) return false;
		var sub = new Design();
		string err = null;
		try { if (!designFromJson(text, ref sub, ref err)) return false; } catch (Exception) { return false; }
		if (sub.bodies.Count == 0) return false;
		var D = doc.design;
		var nid = new Dictionary<string, string>();
		var ntag = new Dictionary<string, string>();
		var names = new HashSet<string>();
		foreach (var b in D.bodies) names.Add(b.name);
		var mirrorCount = new Dictionary<string, int>();
		foreach (var b in sub.bodies) if (!string.IsNullOrEmpty(b.mirror)) mirrorCount[b.mirror] = (mirrorCount.TryGetValue(b.mirror, out int c0) ? c0 : 0) + 1;
		foreach (var b in sub.bodies) {
			if (!string.IsNullOrEmpty(b.mirror) && mirrorCount[b.mirror] != 2) b.mirror = "";   // (half a pair is just a part)
			if (!string.IsNullOrEmpty(b.mirror) && !ntag.ContainsKey("mirror:" + b.mirror)) ntag["mirror:" + b.mirror] = "m-" + Building.Uid(D);
			nid[b.id] = Building.Uid(D);
			while (nid.Values.Count(v => v == nid[b.id]) > 1) nid[b.id] = Building.Uid(D);
			if (!string.IsNullOrEmpty(b.weld) && !ntag.ContainsKey(b.weld)) ntag[b.weld] = "w-" + Building.Uid(D);
		}
		int first = D.bodies.Count;
		bool hasFcg = D.bodies.Exists(x => x.fcg);
		foreach (var b0 in sub.bodies) {
			var b = b0;
			b.id = nid[b.id];
			b.edLayer = -1;              // (into the layer you're working in)
			if (hasFcg) b.fcg = false;   // (one fire control group per gun: the one already here stays)
			if (!string.IsNullOrEmpty(b.weld)) b.weld = ntag[b.weld];
			if (!string.IsNullOrEmpty(b.mirror)) b.mirror = ntag["mirror:" + b.mirror];
			for (int q = 0; q < b.pts.Count; q++) b.pts[q] = new V2(b.pts[q].x + dx, b.pts[q].y + dy);
			for (int q = 0; q < b.roundPath.Count; q++) b.roundPath[q] = new V2(b.roundPath[q].x + dx, b.roundPath[q].y + dy);
			carve.moveCarves(b, dx, dy);
			if (b.ctrl != "none") b.ctrlPt = new V2(b.ctrlPt.x + dx, b.ctrlPt.y + dy);
			if (b.magazine && b.gen.on) b.gen.top = new V2(b.gen.top.x + dx, b.gen.top.y + dy);
			if (names.Contains(b.name)) b.name += " (2)";
			D.bodies.Add(b);
		}
		V2 Mv(V2 p) => new V2(p.x + dx, p.y + dy);
		foreach (var j in sub.joints) {
			j.a = nid.TryGetValue(j.a, out var na) ? na : j.a;
			j.b = nid.TryGetValue(j.b, out var nb) ? nb : j.b;
			if (!string.IsNullOrEmpty(j.rel)) j.rel = nid.TryGetValue(j.rel, out var nr) ? nr : "";
			for (int q = 0; q < j.more.Count; q++) if (nid.TryGetValue(j.more[q], out var nm)) j.more[q] = nm;
			j.p = Mv(j.p); j.pa = Mv(j.pa); j.pb = Mv(j.pb);
			for (int q = 0; q < j.path.Count; q++) j.path[q] = Mv(j.path[q]);
			D.joints.Add(j);
		}
		SelectPart(first);
		doc.nextLabel = "Pasted " + PartName(first);
		doc.Commit(sel);
		return true;
	}
	public void CopySelection() {
		if (!PartSel) { Toast("Select a part to copy."); return; }
		pieceClip = PieceText(sel);
		try { Sandbox.UI.Clipboard.SetText(pieceClip); } catch (Exception) { }
		int n = doc.Piece(sel).Count;
		Toast(n > 1 ? $"Copied {PartName(sel)} and the {n - 1} parts welded to it. Ctrl+V pastes, here or in another gun."
			: "Copied " + PartName(sel) + ". Ctrl+V pastes, here or in another gun.");
	}
	public void PasteClipboard() {
		if (string.IsNullOrEmpty(pieceClip) || !InsertPiece(pieceClip, 10, 10)) { Toast("Nothing to paste: copy a part first (Ctrl+C)."); return; }
		Toast("Pasted. It's selected: drag it where you want it.");
	}
}
