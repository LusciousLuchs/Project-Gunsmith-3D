// The rest of Push/pull (faces.cpp) and the Move tool's side edges and gas ports (overlay.cpp, editor.cpp):
//  - a number typed while pushing replaces the mouse (Enter finishes there); typed just after a push, it does that push
//    again from where it began by exactly that much, replacing it in the undo history;
//  - E over a face pulls out a new piece from it that follows the mouse until a click;
//  - the selected part's corners on both faces (squares near, circles far): drag one to shape the part in depth, in the
//    plane the view faces most (Z: in depth by the mouse's up and down). In Move with Points, the far face's corners;
//  - Edges: the line of each corner across the thickness has a diamond at its middle; a click splits it there, making
//    the part a 3D mesh with the new corner picked in the 3D vertices tool;
//  - each gas port's place on its bore, with a line to the piston it pushes.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	string pushTyped = "", pushAfter = "";
	sealed class LastPush { public string before, after; public Building.Face f; public bool extrude; }
	LastPush lastPush;
	bool pushFollow;                          // E: a face pulled out that follows the mouse until a click
	// a corner of a part's near or far face being dragged to shape it in depth
	int cornerBody = -1, cornerIdx = -1, cornerHoverBody = -1, cornerHoverIdx = -1, cornerPlane = 2;
	bool cornerFar, cornerHoverFar, cornerDragging, cornerLive;
	double cornerZDrag, cornerOrigZ;
	Vector2 cornerLastMouse;

	// ---------------------------------------------------------------- typed pushes
	void PushTyped(ref double amount, ref string what) {
		if (pushTyped != "" && pushTyped != "-" && ParseMM(pushTyped, out double v)) { amount = v; what = null; }
	}
	bool PushDragKeys() {
		if (Input.Keyboard.Pressed("escape")) { CancelTool(); pushFollow = false; return true; }
		bool enter = TypeKeys(ref pushTyped);
		if (pushTyped != "" && pushTyped != "-" && ParseMM(pushTyped, out double v) && push != null) {
			pushed = v; push.Apply(doc.design, v); doc.version++; dragLive = true;
			liveText = "Typed: " + pushTyped + "   (Enter)";
		}
		if (enter && push != null) { dragLive = true; pushFollow = false; ToolReleased(); dragKind = 0; enterHold = held[0]; }
		return true;
	}
	// after a push is committed: remember it, so a typed number can make it exact
	void RememberPush(string before, Building.Push P) {
		pushTyped = ""; pushAfter = "";
		pushFollow = false;
		lastPush = new LastPush { before = before, after = doc.LastSnap, f = P.began, extrude = P.beganExtrude };
	}
	public bool PushTypedOpen => tool == Tool.Push && dragKind == 0 && lastPush != null && doc.LastSnap == lastPush.after;
	// the last push again from where it began, by exactly v mm (it replaces the push in the undo history)
	public void RedoLastPush(double v) {
		if (!PushTypedOpen) return;
		var L = lastPush;
		if (!doc.ReplaceLastStep(L.before)) return;
		var D = doc.design;
		if (L.f.body < 0 || L.f.body >= D.bodies.Count) { lastPush = null; return; }
		var P = Building.Push.Begin(D, L.f, L.extrude, out _);
		P.Apply(D, v);
		if (P.extruded && D.bodies[P.face.body].thick <= 0.5 + 1e-9) { doc.Revert(); lastPush = null; return; }   // (a zero extrusion makes nothing)
		sel = P.face.body;
		string before = doc.LastSnap;
		doc.nextLabel = P.Label(D, v);
		doc.Commit(sel);
		lastPush = new LastPush { before = before, after = doc.LastSnap, f = L.f, extrude = L.extrude };
		Toast(P.Label(doc.design, v));
	}
	// Push/pull with nothing held: E pulls out the face under the mouse; a number typed changes the push just done
	bool PushIdleKeys() {
		if (Input.Keyboard.Pressed("e") && !Ctrl && hoverFace.Ok && hoverFace.body < doc.design.bodies.Count) { StartFollowExtrude(); return true; }
		if (!PushTypedOpen) { lastPush = null; pushAfter = ""; return false; }
		bool had = pushAfter != "";
		if (Input.Keyboard.Pressed("escape") && had) { pushAfter = ""; return true; }
		bool enter = TypeKeys(ref pushAfter);
		if (enter) { if (ParseMM(pushAfter, out double v)) RedoLastPush(v); pushAfter = ""; return true; }
		return had || pushAfter != "";
	}
	void StartFollowExtrude() {
		var D = doc.design;
		var f = hoverFace;
		if (!RayAt(Mouse.Position, out var ray)) return;
		var h = view.Pick(ray, out float t, s => s.tmpl == f.body);
		pushAt = h != null ? ray.Position + ray.Forward * t : Space.FromDesign(centroidOf(D.bodies[f.body]).x, centroidOf(D.bodies[f.body]).y, D.bodies[f.body].z);
		pushFrom = f.body;
		push = Building.Push.Begin(D, f, true, out string note);
		if (note != null) Toast(note);
		var nn = Building.Normal(D, push.face);
		pushDirW = DirW(nn.x, nn.y, nn.z);
		pushed = 0; pushTyped = "";
		sel = push.face.body;
		pressAt = last = Mouse.Position;
		dragLive = true; pushFollow = true;
		doc.version++;
		dragKind = 5;
	}
	// a click while a pulled-out face follows the mouse: it stays there
	bool FollowClick() {
		if (!pushFollow || push == null) { pushFollow = false; return false; }
		dragLive = true;
		pushFollow = false;
		ToolReleased();
		dragKind = 0;
		return true;
	}

	// ---------------------------------------------------------------- the first look at a press (Push and Move)
	// before the tool's own press: a click finishing a follow-extrude, a corner dot of the selected part
	bool ExtraPressFirst() {
		if (pushFollow) return FollowClick();
		if (tool == Tool.Push) pushTyped = "";
		return CornerDotPressed();
	}

	// ---------------------------------------------------------------- depth corners
	bool CornerEditable(BodyDef d) => !d.round && !meshShaped(d) && d.pts.Count >= 3 && !carve.tilted(d);
	bool CornerDotsOn => mode == Mode.Build && PartSel && (tool == Tool.Push || (tool == Tool.Move && selMode == 1)) && CornerEditable(doc.design.bodies[sel]) && partShown(doc.design, doc.design.bodies[sel]);
	// the selected part's corners on both faces, on the screen: (screen, corner, far face)
	List<(Vector2 s, int idx, bool far, Vector3 w)> CornerDots() {
		var o = new List<(Vector2, int, bool, Vector3)>();
		if (!CornerDotsOn) return o;
		var d = doc.design.bodies[sel];
		var N = new List<P3d>(); var F = new List<P3d>();
		depthRings(d, N, F);
		if (!RayAt(Mouse.Position, out var r)) return o;
		var eye = Space.ToDesign(r.Position);
		var fwd = DirD(r.Forward);
		bool camFront = eye.z >= d.z;
		bool headOn = Math.Abs(fwd.z) > 0.97;   // (looking straight at the side: the hidden face's corners sit right behind)
		bool move = tool == Tool.Move;          // (Move has its own corners on the face toward you: here only the other face's)
		for (int k = 0; k < N.Count && k < F.Count; k++) {
			bool nearN = camFront, nearF = !camFront;
			if ((!move || !camFront) && !(headOn && !nearN)) { var w = Space.FromDesign(N[k].x, N[k].y, N[k].z); if (Project(w, out var s)) o.Add((s, k, false, w)); }
			if ((!move || camFront) && !(headOn && !nearF)) { var w = Space.FromDesign(F[k].x, F[k].y, F[k].z); if (Project(w, out var s)) o.Add((s, k, true, w)); }
		}
		return o;
	}
	void CornerHover() {
		cornerHoverBody = cornerHoverIdx = -1;
		if (dragKind != 0 || !CornerDotsOn || (hud != null && !hud.MouseInView) || !RayAt(Mouse.Position, out var r)) return;
		var m = Mouse.Position;
		float best = 1e9f;   // within 8 px; of dots on top of each other, the one nearest the eye
		foreach (var cd in CornerDots()) {
			float dd = (cd.s - m).Length;
			if (dd > 8) continue;
			float score = MathF.Floor(dd / 3) * 1000 + (cd.w - r.Position).Length / Space.MM;
			if (score < best) { best = score; cornerHoverBody = sel; cornerHoverIdx = cd.idx; cornerHoverFar = cd.far; }
		}
	}
	static void EnsureDepth(BodyDef d) {   // start shaping it in depth: every corner where it is now
		if (depthShaped(d)) return;
		int n = d.pts.Count;
		d.depthOff = Enumerable.Repeat(new V2(0, 0), n).ToList();
		d.depthZn = Enumerable.Repeat(0.0, n).ToList();
		d.depthZf = Enumerable.Repeat(0.0, n).ToList();
		d.depthRef = new List<V2>(d.pts);
	}
	bool CornerDotPressed() {
		CornerHover();
		if (cornerHoverBody < 0 || cornerHoverBody >= doc.design.bodies.Count) return false;
		var d = doc.design.bodies[cornerHoverBody];
		fixShape(d);
		EnsureDepth(d);
		if (cornerHoverIdx >= d.pts.Count) return false;
		cornerBody = cornerHoverBody; cornerIdx = cornerHoverIdx; cornerFar = cornerHoverFar;
		cornerDragging = true; cornerLive = false; cornerZDrag = 0;
		cornerLastMouse = Mouse.Position;
		cornerOrigZ = (cornerFar ? d.depthZf : d.depthZn)[cornerIdx];
		if (RayAt(Mouse.Position, out var r)) {   // the plane to drag in: the one the view looks at most
			var v = DirD(r.Forward);
			double vx = Math.Abs(v.x), vy = Math.Abs(v.y), vz = Math.Abs(v.z);
			cornerPlane = vz >= vx && vz >= vy ? 2 : vy >= vx ? 1 : 0;
		}
		dragKind = 5;
		return true;
	}
	void CornerApply() {
		var D = doc.design;
		var m = Mouse.Position;
		if (cornerBody < 0 || cornerBody >= D.bodies.Count) return;
		var d = D.bodies[cornerBody];
		if (!cornerLive && (m - pressAt).Length >= 5) cornerLive = true;
		if (!cornerLive || !depthShaped(d) || cornerIdx >= d.pts.Count) { cornerLastMouse = m; return; }
		if (Input.Keyboard.Down("z")) {   // in depth: the mouse's up and down
			var N0 = new List<P3d>(); var F0 = new List<P3d>(); depthRings(d, N0, F0);
			var p0 = cornerFar ? F0[cornerIdx] : N0[cornerIdx];
			cornerZDrag -= (m.y - cornerLastMouse.y) / PxMM(Space.FromDesign(p0.x, p0.y, p0.z));
			cornerLastMouse = m;
			(cornerFar ? d.depthZf : d.depthZn)[cornerIdx] = cornerOrigZ + Snapv(cornerZDrag, Alt);
			doc.version++;
			return;
		}
		cornerLastMouse = m;
		// in the plane the view looks at, through the corner: from the side x and y, from the top x and depth, from the
		// front or back y and depth
		var N = new List<P3d>(); var F = new List<P3d>();
		depthRings(d, N, F);
		var p = cornerFar ? F[cornerIdx] : N[cornerIdx];
		if (!RayAt(m, out var r)) return;
		var o = Space.ToDesign(r.Position);
		var dir = DirD(r.Forward);
		int ax = cornerPlane;
		double dv = ax == 0 ? dir.x : ax == 1 ? dir.y : dir.z, org = ax == 0 ? o.x : ax == 1 ? o.y : o.z, at = ax == 0 ? p.x : ax == 1 ? p.y : p.z;
		if (Math.Abs(dv) < 0.05) return;   // looking along the plane: no sure point
		double t = (at - org) / dv;
		if (t <= 0) return;
		double hx = o.x + dir.x * t, hy = o.y + dir.y * t, depth = o.z + dir.z * t;
		if (ax == 0) hx = p.x;
		if (ax == 1) hy = p.y;
		if (ax == 2) depth = p.z;
		V2 mm = new V2(Snapv(hx, Alt), Snapv(hy, Alt));
		if (ax != 2) {   // the corner's depth from the face it belongs to
			double half = Math.Max(0.5, d.thick) / 2, face = cornerFar ? d.z - half : d.z + half;
			(cornerFar ? d.depthZf : d.depthZn)[cornerIdx] = Snapv(depth - face, Alt);
		}
		if (cornerFar) d.depthOff[cornerIdx] = new V2(mm.x - d.pts[cornerIdx].x, mm.y - d.pts[cornerIdx].y);
		else {   // the near corner moves; its far partner stays where it is
			V2 farP = new V2(d.pts[cornerIdx].x + d.depthOff[cornerIdx].x, d.pts[cornerIdx].y + d.depthOff[cornerIdx].y);
			d.pts[cornerIdx] = mm;
			d.depthOff[cornerIdx] = new V2(farP.x - mm.x, farP.y - mm.y);
			d.depthRef = new List<V2>(d.pts);
		}
		doc.version++;
		liveText = $"Corner {cornerIdx + 1} ({(cornerFar ? "back" : "front")}): {mm.x:0.##}, {-mm.y:0.##} mm";
	}
	bool CornerReleased() {
		if (!cornerDragging) return false;
		cornerDragging = false;
		liveText = "";
		if (!cornerLive) { doc.Revert(); return true; }   // a click: nothing changed
		doc.nextLabel = "Shaped " + PartName(cornerBody) + " in depth";
		doc.Commit(sel);
		return true;
	}

	// ---------------------------------------------------------------- side edges (Move, Edges)
	List<(int v, Vector3 w)> SideEdgeSpots() {
		var o = new List<(int, Vector3)>();
		var D = doc.design;
		if (!(mode == Mode.Build && tool == Tool.Move && selMode == 2 && PartSel)) return o;
		var d = D.bodies[sel];
		if (d.round || meshShaped(d) || d.tiltX != 0 || d.tiltY != 0 || d.pts.Count < 3 || !partShown(D, d)) return o;
		if (!RayAt(Mouse.Position, out var r) || Math.Abs(DirD(r.Forward).z) >= 0.97) return o;   // (looking straight at the side: they sit on the corners)
		var N = new List<P3d>(); var F = new List<P3d>();
		depthRings(d, N, F);
		for (int v = 0; v < N.Count && v < F.Count; v++) {
			var w = Space.FromDesign((N[v].x + F[v].x) / 2, (N[v].y + F[v].y) / 2, (N[v].z + F[v].z) / 2);
			if (!Project(w, out var s) || !Project(Space.FromDesign(N[v].x, N[v].y, N[v].z), out var sn) || (s - sn).Length < 16) continue;   // (too short on screen)
			o.Add((v, w));
		}
		return o;
	}
	void SideEdgeHandles() { foreach (var (v, w) in SideEdgeSpots()) AddHandle(16, sel, v, w); }
	void SideEdgePressed(Handle h) {
		var D = doc.design;
		dragKind = 0;
		if (h.i < 0 || h.i >= D.bodies.Count) return;
		var d = D.bodies[h.i];
		fixShape(d);
		int nv = splitSideEdge(d, h.v);
		if (nv < 0) { Toast("This part's side edge can't be split (turned and leaned parts can't yet)."); return; }
		SelectPart(h.i);
		SetTool(Tool.Mesh);
		MeshPickCorners(new List<int> { nv });
		doc.nextLabel = "Split a side edge";
		doc.Commit(sel);
		Toast("Split the side edge: the part is a 3D mesh now. Drag the new corner (or its arrows) to shape it; Move goes back.");
	}

	// ---------------------------------------------------------------- drawing
	static readonly Color GasC = Color.FromBytes(120, 200, 255);
	void PushExtrasDraw() {
		if (mode != Mode.Build) return;
		var D = doc.design;
		var m = Mouse.Position;
		bool inView = hud == null || hud.MouseInView;
		if (CornerDotsOn && (dragKind == 0 || cornerDragging)) {   // the depth corners: squares on the near face, circles on the far
			if (dragKind == 0) CornerHover();
			foreach (var cd in CornerDots()) {
				bool hot = (cornerDragging ? cornerIdx == cd.idx && cornerFar == cd.far : cornerHoverIdx == cd.idx && cornerHoverFar == cd.far);
				var c = hot ? SPicked : SCorner;
				if (cd.far) SCircle(cd.s, hot ? 5.5f : 4, c); else SSquare(cd.s, hot ? 10 : 7, c, hot);
			}
			if (cornerHoverIdx >= 0 && dragKind == 0 && inView) SText(m + new Vector2(14, 12), (cornerHoverFar ? "A back corner" : "A front corner") + ": drag to shape the part in depth (Z: in depth)", 12, SPicked);
		}
		foreach (var (v, w) in SideEdgeSpots()) {   // Edges: each side edge's middle splits it
			if (!Project(w, out var s)) continue;
			bool hot = (s - m).Length < 8 && dragKind == 0;
			SDiamond(s, hot ? 5.5f : 3.5f, GasC.WithAlpha(hot ? 1f : 170 / 255f), true);
			if (hot) SText(s + new Vector2(12, 8), "Side edge: click to split it here", 12, GasC);
		}
		if (tool == Tool.Push && dragKind == 5 && push != null && pushTyped != "") SText(m + new Vector2(16, 14), "Typed: " + pushTyped + "   (Enter)", 14, SPicked);
		else if (PushTypedOpen && pushAfter != "") SText(m + new Vector2(16, 14), "Make it " + pushAfter + " mm   (Enter)", 14, SPicked);
		if (pushFollow) SText(m + new Vector2(16, 30), "Pulling out a new piece: click to keep it (Esc: drop it)", 12, SPicked);
		var br = D.breech;   // gas ports: on the bore, a line to the piston they push
		if (br.on) for (int gi = 0; gi < br.gas.Count; gi++) {
			var g = br.gas[gi];
			int k = Math.Clamp(g.chamber, 0, br.more.Count);
			V2 f = k == 0 ? br.face : br.more[k - 1].face, mz = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
			bool hm = k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle;
			if (!hm) continue;
			double L = Math.Sqrt((mz.x - f.x) * (mz.x - f.x) + (mz.y - f.y) * (mz.y - f.y));
			if (L < 1) continue;
			V2 p = new V2(f.x + (mz.x - f.x) / L * g.at, f.y + (mz.y - f.y) / L * g.at);
			string chId = k == 0 ? br.chamber : br.more[k - 1].chamber;
			if (!Project(Space.FromDesign(p.x, p.y, FrontZ(chId) + 0.1), out var s)) continue;
			for (float rr = 1; rr <= 4.5f; rr += 1) SCircle(s, rr, GasC);
			int pi = D.bodyIndex(g.piston);
			if (pi >= 0 && Project(Space.FromDesign(centroidOf(D.bodies[pi]).x, centroidOf(D.bodies[pi]).y, FrontZ(g.piston)), out var t)) {
				SLine(s, t, GasC.WithAlpha(140 / 255f));
				SCircle(t, 6, GasC);
			}
			Label(s, br.gas.Count > 1 ? "Gas port " + (gi + 1) : "Gas port", GasC);
		}
	}
}
