// The designer's tools (the original's left rail): Move, Push/pull, the new-part shapes (Block, Circle, Barrel), Holes,
// and the joints (Pin, Track, Spring, Weld). The mouse here, the work itself in Building.cs.
using Sandbox;

namespace PolyGun;

public enum Tool { Move, Push, Block, Circle, Barrel, Holes, Pin, Track, Spring, Weld, Rotate, Scale }

public sealed partial class Workshop {
	public Tool tool = Tool.Move;
	public int blockKind = 0;                       // 0 plain, 1 rounded corners, 2 wedge, 3 slotted
	public bool circleLong = true, circleTube = false;
	public int barrelKind = 0;                      // BK_RIFLED, BK_SMOOTH, BK_MUSKET, BK_RIFLED_MUSKET
	public string holeShape = "circle";
	public bool holeThrough = true;
	public double holeDepth = 4, holeSize = 6;
	public string liveText = "";                    // what a drag is doing (bottom right)

	static double GRID => Prefs.Grid;   // (the dock's snap step; a hundredth of a mm with snap off)
	static readonly Color Lit = Color.FromBytes(255, 214, 90), Draft = Color.FromBytes(238, 122, 32), Path = Color.FromBytes(120, 200, 255), PickedFace = Color.FromBytes(255, 160, 40);

	// what the tool in hand is doing
	Building.Push push;
	Vector3 pushAt, pushDirW;
	double pushed;
	int pushFrom;                                   // the part pressed on (a click without a push selects it)
	Building.Face hoverFace = Building.Face.None;
	bool shaping;
	V2 shapeStart, shapeNow;
	CarveDef hole;
	bool holing;
	int holeBody = -1;
	string jA = "";                                 // a spring's or track's first part ("world": nothing)
	V2 jP;
	double jZ;
	bool jHas;
	readonly List<V2> trackPath = new();
	int weldFirst = -1;

	bool Alt => Input.Keyboard.Down("alt") || Input.Keyboard.Down("ralt");
	static V2 Snap(V2 p, bool free) => free ? p : new V2(Math.Round(p.x / GRID) * GRID, Math.Round(p.y / GRID) * GRID);
	static Vector3 DirW(double x, double y, double z) => new Vector3((float)x, (float)-z, (float)-y);   // a design direction in the world
	static (double x, double y, double z) DirD(Vector3 w) => (w.x, -w.z, -w.y);                          // and back
	bool Pickable(GunView.Shown s) => s.tmpl >= 0 && s.tmpl < doc.design.bodies.Count && partPickable(doc.design, doc.design.bodies[s.tmpl]);

	public void SetTool(Tool t) {
		CancelTool();
		tool = t;
		if (t == Tool.Weld && sel >= 0) { weldFirst = sel; Toast("Now click the part to weld " + PartName(sel) + " to."); }
	}
	// Esc, or another tool: whatever was half done is dropped
	public void CancelTool() {
		if (dragKind == 8) GizmoReleased(true);
		scaleHandle = -1;
		if (push != null) { doc.Revert(); push = null; }
		if (dragKind == 5) dragKind = 0;
		shaping = false;
		holing = false; holeBody = -1;
		jHas = false;
		trackPath.Clear();
		weldFirst = -1;
		liveText = "";
	}
	public string PartName(int i) => i >= 0 && i < doc.design.bodies.Count ? (string.IsNullOrEmpty(doc.design.bodies[i].name) ? "the part" : doc.design.bodies[i].name) : "the ground";
	string NameOf(string id) { int i = doc.design.bodyIndex(id); return i >= 0 ? PartName(i) : "the ground"; }

	// how many screen pixels a millimetre is at a point in the world
	float PxPerMM(Vector3 at) {
		if (Cam == null) return 1;
		var a = Cam.PointToScreenPixels(at);
		var b = Cam.PointToScreenPixels(at + Cam.WorldRotation.Up * Space.MM);
		return MathF.Max(1e-3f, (b - a).Length);
	}

	// ---------------------------------------------------------------- the press (left button, designer, a tool other than Move)
	bool ToolPressed(Ray ray) {
		var D = doc.design;
		switch (tool) {
			case Tool.Push: {
				var h = view.Pick(ray, out float t, out Vector3 nW, Pickable);
				if (h == null) { sel = -1; return true; }
				var at = ray.Position + ray.Forward * t;
				var p = Space.ToDesign(at);
				var n = DirD(nW);
				var f = Building.FaceAt(D, h.tmpl, p.x, p.y, p.z, n.x, n.y, n.z);
				sel = h.tmpl;
				if (!f.Ok) { Toast(PartName(h.tmpl) + " is shaped in depth, sculpted or leaned: its faces don't push and pull. Use Move to move it."); return true; }
				pushFrom = h.tmpl;
				push = Building.Push.Begin(D, f, Ctrl || Shift, out string note);
				if (note != null) Toast(note);
				var nn = Building.Normal(D, push.face);
				pushAt = at;
				pushDirW = DirW(nn.x, nn.y, nn.z);
				pushed = 0;
				if (push.extruded) { sel = push.face.body; doc.version++; }
				dragKind = 5;
				return true;
			}
			case Tool.Block: case Tool.Circle: case Tool.Barrel: {
				if (!MouseOnPlane(0, out V2 p)) { Toast("Turn the view toward the side to draw (V: side view)."); return true; }
				shapeStart = shapeNow = Snap(p, Alt);
				shaping = true;
				dragKind = 5;
				return true;
			}
			case Tool.Holes: {
				var h = view.Pick(ray, out float t, out Vector3 nW, Pickable);
				if (h == null) { Toast("Press on a part where the hole goes, and drag to size it."); return true; }
				var at = ray.Position + ray.Forward * t;
				var p = Space.ToDesign(at);
				var n = DirD(nW);
				sel = holeBody = h.tmpl;
				var d = D.bodies[h.tmpl];
				hole = Building.Hole(d, p.x, p.y, p.z, n.x, n.y, n.z, holeShape, holeSize, holeSize, holeThrough ? 0 : holeDepth, 7 / PxPerMM(at), out string what);
				holing = true;
				liveText = what != null ? "Lined up with " + what : "";
				dragKind = 5;
				return true;
			}
			case Tool.Pin: {
				var h = view.Pick(ray, out float t, Pickable);
				if (h == null) { Toast("Click where the pin goes, on the parts it holds together."); return true; }
				var p = Space.ToDesign(ray.Position + ray.Forward * t);
				var under = Building.PartsAt(D, p.x, p.y, h.tmpl);
				var j = Building.Pin(D, under, Snap(new V2(p.x, p.y), Alt));
				if (j == null) return true;
				D.joints.Add(j);
				doc.Commit(sel);
				Toast(j.b == "world" ? "Pinned " + NameOf(j.a) + " to the ground: it turns about the pin." :
					"Pinned " + NameOf(j.a) + " to " + NameOf(j.b) + (j.more.Count > 0 ? $" and {j.more.Count} more" : "") + ": they turn about the pin.");
				return true;
			}
			case Tool.Spring: {
				var h = view.Pick(ray, out float t, Pickable);
				V2 p;
				double z;
				if (h != null) { var q = Space.ToDesign(ray.Position + ray.Forward * t); p = new V2(q.x, q.y); z = q.z; }
				else if (MouseOnPlane(jHas ? jZ : 0, out p)) z = jHas ? jZ : 0;
				else return true;
				p = Snap(p, Alt);
				if (!jHas) { jA = h != null ? D.bodies[h.tmpl].id : "world"; jP = p; jZ = z; jHas = true; Toast("Now click where its other end goes."); return true; }
				var h2 = view.Pick(ray, out _, s => Pickable(s) && D.bodies[s.tmpl].id != jA);
				var j = Building.Spring(jA, jP, h2 != null ? D.bodies[h2.tmpl].id : "world", p);
				D.joints.Add(j);
				jHas = false;
				doc.Commit(sel);
				Toast($"Spring from {NameOf(j.a)} to {NameOf(j.b)}: {j.rest:0} mm long at rest, it pushes them apart when squeezed.");
				return true;
			}
			case Tool.Track: {
				if (trackPath.Count == 0) {
					var h = view.Pick(ray, out float t, s => Pickable(s) && !D.bodies[s.tmpl].@fixed);
					if (h == null) h = view.Pick(ray, out t, Pickable);
					if (h == null) { Toast("Click on the part that slides."); return true; }
					var q = Space.ToDesign(ray.Position + ray.Forward * t);
					int rider = h.tmpl;
					if (sel >= 0 && sel < D.bodies.Count && sel != rider && sim.inPoly(q.x, q.y, outlineOf(D.bodies[sel]))) rider = sel;   // (the selected part wins)
					jA = D.bodies[rider].id;
					jZ = q.z;
					sel = rider;
					trackPath.Add(Snap(new V2(q.x, q.y), Alt));
					Toast("Now click where it slides to (Shift-click for a bend on the way).");
					return true;
				}
				if (!MouseOnPlane(jZ, out V2 e)) return true;
				e = Snap(e, Alt);
				trackPath.Add(e);
				if (Shift) return true;
				var j = Building.Track(D, jA, trackPath[0], trackPath);
				trackPath.Clear();
				if (j == null) return true;
				D.joints.Add(j);
				doc.Commit(sel);
				Toast(NameOf(j.a) + " slides along a track in " + NameOf(j.b) + ".");
				return true;
			}
			case Tool.Weld: {
				var h = view.Pick(ray, out _, Pickable);
				if (h == null) { Toast("Click on a part."); return true; }
				if (weldFirst < 0 || weldFirst >= D.bodies.Count) { weldFirst = sel = h.tmpl; Toast("Now click the part to weld " + PartName(h.tmpl) + " to."); return true; }
				if (h.tmpl == weldFirst || weldedWith(D, weldFirst).Contains(h.tmpl)) { Toast("Those are already one piece."); return true; }
				weldParts(D, D.bodies[weldFirst].id, D.bodies[h.tmpl].id);
				Toast("Welded " + PartName(weldFirst) + " to " + PartName(h.tmpl) + ": they're one piece now.");
				weldFirst = -1;
				doc.Commit(sel);
				return true;
			}
		}
		return false;
	}

	// ---------------------------------------------------------------- dragging
	void ToolDrag() {
		var D = doc.design;
		var m = Mouse.Position;
		if (push != null) {
			if (!dragLive || !RayAt(m, out var vr)) return;
			float pxmm;
			double amount;
			if (MathF.Abs(Vector3.Dot(pushDirW, vr.Forward)) > 0.8f) {   // the face looks at you: up is out
				pxmm = PxPerMM(pushAt);
				amount = -(m.y - pressAt.y) / pxmm;
			} else {
				if (!Project(pushAt, out var s0) || !Project(pushAt + pushDirW * Space.MM, out var s1)) return;
				var sd = s1 - s0;
				float l2 = sd.x * sd.x + sd.y * sd.y;
				if (l2 < 1e-6f) return;
				pxmm = MathF.Sqrt(l2);
				amount = ((m.x - pressAt.x) * sd.x + (m.y - pressAt.y) * sd.y) / l2;
			}
			string what = null;
			if (!Alt) {
				amount = Math.Round(amount / GRID) * GRID;
				amount = push.Snap(D, amount, 5 / pxmm, out what);
			}
			pushed = amount;
			push.Apply(D, amount);
			doc.version++;
			liveText = $"{amount:0.##} mm" + (what != null ? "   lined up with " + what : "");
			return;
		}
		if (shaping) {
			if (MouseOnPlane(0, out V2 p)) shapeNow = Snap(p, Alt);
			double L = Math.Abs(shapeNow.x - shapeStart.x), H = Math.Abs(shapeNow.y - shapeStart.y);
			liveText = tool == Tool.Circle && !circleLong ? $"radius {Math.Sqrt(L * L + H * H):0.#} mm"
				: tool == Tool.Barrel ? $"{Math.Sqrt(L * L + H * H):0.#} mm long" : $"{L:0.#} x {H:0.#} mm";
			return;
		}
		if (holing && dragLive && Cam != null && holeBody >= 0 && holeBody < D.bodies.Count) {
			var d = D.bodies[holeBody];
			var ray = Cam.ScreenPixelToRay(m);
			var o = Space.FromDesign(hole.at.x, hole.at.y, d.z + hole.atZ);
			var nw = DirW(hole.dx, hole.dy, hole.dz);
			float dn = Vector3.Dot(ray.Forward, nw);
			if (MathF.Abs(dn) < 1e-5f) return;
			float t = Vector3.Dot(o - ray.Position, nw) / dn;
			var q = Space.ToDesign(ray.Position + ray.Forward * t);
			Building.SizeHole(ref hole, q.x - hole.at.x, q.y - hole.at.y, q.z - (d.z + hole.atZ), Alt);
			liveText = hole.shape == "circle" ? $"{hole.w:0.#} mm across" : $"{hole.w:0.#} x {hole.h:0.#} mm";
		}
	}

	// ---------------------------------------------------------------- the release
	void ToolReleased() {
		var D = doc.design;
		liveText = "";
		if (push != null) {
			var P = push;
			push = null;
			bool nothing = !dragLive || Math.Abs(pushed) < 1e-9;
			bool thin = P.extruded && P.face.body < D.bodies.Count && D.bodies[P.face.body].thick <= 0.5 + 1e-9;
			if (nothing || thin) { doc.Revert(); sel = pushFrom; return; }   // a click: only picked
			sel = P.face.body;
			if (tool == Tool.Move && selMode == 3) { selVsPart = D.bodies[sel].id; selFaces.Clear(); selFaces.Add(P.face); }   // (Faces: the pushed face stays picked)
			doc.nextLabel = P.Label(D, pushed);
			doc.Commit(sel);
			Toast(P.Label(D, pushed));
			return;
		}
		if (shaping) {
			shaping = false;
			BodyDef b = tool switch {
				Tool.Block => Building.Block(D, shapeStart, shapeNow, blockKind),
				Tool.Circle => circleLong ? Building.Rod(D, shapeStart, shapeNow, circleTube) : Building.Disc(D, shapeStart, shapeNow),
				_ => Building.Barrel(D, shapeStart, shapeNow, barrelKind),
			};
			if (b == null) {
				Toast(tool == Tool.Barrel ? "Drag from the breech end to the muzzle." : tool == Tool.Circle && !circleLong ? "Drag out from the middle." : "Drag out its corners.");
				return;
			}
			D.bodies.Add(b);
			sel = D.bodies.Count - 1;
			doc.Commit(sel);
			if (tool == Tool.Barrel) {
				if (barrelKind == BK_MUSKET || barrelKind == BK_RIFLED_MUSKET)
					Toast((barrelKind == BK_RIFLED_MUSKET ? "Rifled musket" : "Smoothbore musket") + " barrel drawn: loaded from the muzzle (R on the test bench: powder, ball, ram, cap).");
				else Toast(string.IsNullOrEmpty(D.breech.breech) ? "Barrel drawn. Next, the part that closes its breech: a bolt, a slide or a standing breech."
					: "Barrel drawn, chambered for " + (D.breech.on ? D.breech.cart.name : b.barrel.cart.name) + ".");
			}
			tool = Tool.Move;   // (as the original: back to Move; Push/pull reshapes it)
			return;
		}
		if (holing) {
			if (holeBody >= 0 && holeBody < D.bodies.Count) {
				var d = D.bodies[holeBody];
				d.carves.Add(hole);
				doc.Commit(sel);
				Toast((hole.shape == "circle" ? $"A {hole.w:0.#} mm hole" : $"A {hole.w:0.#} x {hole.h:0.#} mm hole") + (hole.depth <= 0 ? ", right through " : $", {hole.depth:0.#} mm deep, in ") + PartName(holeBody) + ".");
			}
			holing = false; holeBody = -1;
		}
	}

	// ---------------------------------------------------------------- drawing what's under way
	void ToolHover(Ray ray) {
		hoverFace = Building.Face.None;
		bool facesMode = tool == Tool.Move && selMode == 3 && PartSel;   // (Faces: only the selected part's)
		if (tool != Tool.Push && !facesMode) return;
		var h = facesMode ? view.Pick(ray, out float t, out Vector3 nW, s => s.tmpl == sel) : view.Pick(ray, out t, out nW, Pickable);
		if (h == null) return;
		var p = Space.ToDesign(ray.Position + ray.Forward * t);
		var n = DirD(nW);
		hoverFace = Building.FaceAt(doc.design, h.tmpl, p.x, p.y, p.z, n.x, n.y, n.z);
	}

	void Loop(List<(double x, double y, double z)> l, Color c, bool closed = true) {
		for (int k = 0; k + 1 < l.Count + (closed ? 1 : 0); k++) {
			var a = l[k];
			var b = l[(k + 1) % l.Count];
			DebugOverlay.Line(Space.FromDesign(a.x, a.y, a.z), Space.FromDesign(b.x, b.y, b.z), c, 0, default, true);
		}
	}

	void ToolDraw() {
		if (mode != Mode.Build) return;
		var D = doc.design;
		if (tool == Tool.Push || (tool == Tool.Move && selMode == 3)) {
			if (tool == Tool.Move && dragKind != 12) foreach (var g in selFaces) if (g.Ok && g.body < D.bodies.Count) foreach (var l in Building.FaceLoops(D, g)) Loop(l, PickedFace);
			if (dragKind == 12) foreach (var g in multiF) if (g.Ok && g.body < D.bodies.Count) foreach (var l in Building.FaceLoops(D, g)) Loop(l, Draft);
			var f = push != null ? push.face : hoverFace;
			if (f.Ok && f.body < D.bodies.Count) foreach (var l in Building.FaceLoops(D, f)) Loop(l, push != null ? Draft : Lit);
		}
		if (shaping) {
			V2 a = shapeStart, b = shapeNow;
			if (tool == Tool.Circle && !circleLong) {
				double r = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
				var l = new List<(double, double, double)>();
				for (int k = 0; k < 40; k++) l.Add((a.x + Math.Cos(k * Math.PI / 20) * r, a.y + Math.Sin(k * Math.PI / 20) * r, 0));
				Loop(l, Draft);
			} else if (tool == Tool.Barrel) {
				Loop(new List<(double, double, double)> { (a.x, a.y, 0), (b.x, b.y, 0) }, Draft, false);
			} else Loop(new List<(double, double, double)> { (a.x, a.y, 0), (b.x, a.y, 0), (b.x, b.y, 0), (a.x, b.y, 0) }, Draft);
		}
		if (holing && holeBody >= 0 && holeBody < D.bodies.Count) Loop(Building.HoleLoop(D.bodies[holeBody], hole), Draft);
		if ((jHas && tool == Tool.Spring) || (trackPath.Count > 0 && tool == Tool.Track)) {
			var l = new List<(double, double, double)>();
			if (tool == Tool.Spring) l.Add((jP.x, jP.y, jZ));
			else foreach (var p in trackPath) l.Add((p.x, p.y, jZ));
			if (MouseOnPlane(jZ, out V2 m)) { m = Snap(m, Alt); l.Add((m.x, m.y, jZ)); }
			Loop(l, tool == Tool.Track ? Path : Draft, false);
		}
	}

	public string ToolHint() => tool switch {
		Tool.Push => "Drag a face to push or pull it (Ctrl or Shift: pull out a new piece; Alt: off the grid)   Click: pick a part",
		Tool.Block => "Drag out a block in the side view",
		Tool.Circle => circleLong ? "Drag out a rod's side view: it's round along the longer side" : "Drag out from the middle: a round plate",
		Tool.Barrel => "Drag from the breech end to the muzzle",
		Tool.Holes => "Press where the hole goes and drag to size it; let go to cut",
		Tool.Pin => "Click where the pin goes: every part there turns about it",
		Tool.Track => trackPath.Count == 0 ? "Click the part that slides" : "Click where it slides to (Shift: a bend on the way)   Esc: give up",
		Tool.Spring => jHas ? "Click where the spring's other end goes   Esc: give up" : "Click where the spring starts",
		Tool.Weld => weldFirst < 0 ? "Click a part, then the part to weld it to" : "Click the part to weld it to   Esc: give up",
		Tool.Rotate => sel < 0 ? "Click a part: rings go round it" : "Drag a ring to turn the part about it (Ctrl: 15 degree steps; type an angle, Enter): blue turns it in the side view, red and green lean it",
		Tool.Scale => sel < 0 ? "Click a part: a box goes round its welded piece" : "Click a corner or edge of the box, then press it again and drag (Shift: free, Ctrl: about the middle)",
		Tool.Move when editArrows && sel >= 0 => "Drag the part, or an arrow to move it only that way (type a number, Enter)   A joint: click it, drag its dots (Alt: off the grid)",
		_ => "Left: pick a part, drag to move it (Shift: straight)   A joint: click it, drag its dots (Alt: off the grid)",
	};
}
