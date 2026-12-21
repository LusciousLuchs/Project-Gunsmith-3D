// The designer's drawing tools (editor.cpp buildInput, finishBody, finishRoundPath, measureSnap; input.cpp's Enter;
// overlay.cpp's draft, measuring line and knife/mirror/rail previews): Outline (click corners; the first corner again,
// or Enter, closes the part), a magazine's round path (clicks; a double-click or Enter finishes it), the points placed
// with one click (the breech face or muzzle of any chamber, a control's push point, the striker's tip), Measure (a line
// between two points, snapped to corners and joints, that can stay shown), and the line tools: the Knife (cuts parts
// into pieces along it), Mirror (a live mirrored copy of the selected part across it) and the Picatinny Rail (slotted
// to the standard and welded to the part it's drawn along). Every new tool's press, drag, release, keys, hover and
// drawing is routed from here (the Extra* hooks in Workshop.Tools.cs and Workshop.cs).
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public readonly List<V2> draft = new();   // the outline or round path being clicked in (design mm, side view)
	public int chamberEdit = -1;              // Face/Muzzle: a further chamber's point (-1: the first)
	public bool measured, measureKeep;        // a measuring line is there; and it stays shown with the other tools
	public V2 measureA, measureB;
	bool measuring, lining;                   // the measuring line, or a knife/mirror/rail line, follows the mouse
	V2 lineA, lineB;
	float draftClickT = -10;
	Vector2 draftClickPos;

	static readonly Color DYellow = Color.FromBytes(255, 205, 60), DKnife = Color.FromBytes(255, 90, 70), DMirror = Color.FromBytes(120, 230, 200),
		DMeasure = Color.FromBytes(255, 226, 90), DRail = Color.FromBytes(120, 220, 255), DWhite = Color.FromBytes(235, 236, 240);

	// a point tool picked from a panel: the breech face or muzzle of chamber k (-1: the first), a control's push point,
	// the striker's tip, or a magazine's round path to draw
	public void PlaceTool(Tool t, int chamber = -1) {
		if (mode != Mode.Build) SetMode(Mode.Build);
		SetTool(t);
		chamberEdit = chamber;
		if (t == Tool.RoundPath) Toast("Click along the inside of the magazine, starting at the feed end. Enter to finish.");
	}

	// ---------------------------------------------------------------- the hooks (Workshop.Tools.cs, Workshop.cs)
	bool ExtraToolPressed(Ray ray) {
		switch (tool) {
			case Tool.Outline: case Tool.RoundPath: case Tool.Face: case Tool.Muzzle: case Tool.CtrlPt: case Tool.StrikerTip:
			case Tool.Measure: case Tool.Knife: case Tool.Mirror: case Tool.Rail:
				return DraftPressed();
			case Tool.Mesh: return MeshPressed(ray);
			case Tool.Engrave: return EngravePressed(ray);
			case Tool.Mount: return MountPressed(ray);
		}
		return false;
	}
	bool ExtraToolDrag() {
		if (cornerDragging) { CornerApply(); return true; }
		if (CarveDrag()) return true;
		if (meshDragging) { MeshDrag(); return true; }
		if (engraving) { EngraveDrag(); return true; }
		if (measuring) { if (MouseOnPlane(0, out V2 p)) measureB = MeasureSnap(Snap(p, Alt)); return true; }
		if (lining) {
			if (MouseOnPlane(0, out V2 p)) lineB = Snap(p, Alt);
			double L = Dist(lineA, lineB);
			liveText = tool == Tool.Rail ? $"{L:0.#} mm  Picatinny, {mounts.railSlotCount(L)} slots" : $"{L:0.#} mm";
			return true;
		}
		return false;
	}
	bool ExtraToolReleased() {
		if (CornerReleased()) return true;
		if (CarveReleased()) return true;
		if (meshDragging) { MeshReleased(); return true; }
		if (engraving) { EngraveReleased(); return true; }
		if (measuring) { measuring = false; liveText = ""; return true; }
		if (lining) { liveText = ""; LineReleased(); return true; }
		return false;
	}
	void ExtraToolHover(Ray ray) {
		if (tool == Tool.Mesh) MeshHover(ray);
	}
	void ExtraCancel() {
		draft.Clear();
		chamberEdit = -1;
		measuring = lining = false;
		CarveCancel();
		MeshCancel();
		EngraveCancel();
		if (cornerDragging) { doc.Revert(); cornerDragging = false; }
		pushTyped = ""; pushFollow = false;
	}
	bool ExtraBusy => draft.Count > 0 || measuring || lining || holing || meshDragging || engraving || cornerDragging || pushFollow;

	// keys while a tool's drag is under way (dragKind 5): a typed push, Esc
	bool ToolDragKeys() {
		if (push != null) return PushDragKeys();
		if (meshDragging) { if (Input.Keyboard.Pressed("escape")) MeshCancelDrag(); return true; }
		return false;
	}
	// keys with nothing being dragged, in the designer: Enter finishes an outline, a round path or a turned hole; G goes
	// into 3D vertices; the 3D vertices tool's own keys; a number typed after a push; E pulls out the face under the
	// mouse; Esc drops what's half done
	bool ExtraToolKeys() {
		bool enter = Input.Keyboard.Pressed("enter");
		if (enter && tool == Tool.Outline && draft.Count > 0) { FinishOutline(); return true; }
		if (enter && tool == Tool.RoundPath && draft.Count > 0) { FinishRoundPath(); return true; }
		if (holeStage == 2 && enter) { FinishCut(TurnedCut()); return true; }
		if (Input.Keyboard.Pressed("escape") && ExtraBusy) { CancelTool(); return true; }
		if (Input.Keyboard.Pressed("g") && !Ctrl) { Shape3D(); return true; }
		if (tool == Tool.Mesh && MeshKeys()) return true;
		if (tool == Tool.Push && PushIdleKeys()) return true;
		return false;
	}
	string ExtraHint() => tool switch {
		Tool.Outline => "Click to place corners. Click the first one again, or press Enter, to close the part.",
		Tool.RoundPath => "Click along the inside of the magazine, starting where rounds are fed from. Enter (or a double-click) finishes.",
		Tool.Face => "Click where the cartridge head sits against the bolt or slide.",
		Tool.Muzzle => "Click the muzzle.",
		Tool.CtrlPt => "Click where the finger presses this control.",
		Tool.StrikerTip => "Click the tip of the striker or firing pin.",
		Tool.Measure => "Drag between two points to measure the length, how far across and up, and the angle. Snaps to corners and joints.",
		Tool.Knife => "Drag a line across a part to cut it into pieces.",
		Tool.Mirror => "Drag the mirror axis. A mirrored copy of the selected part appears across it.",
		Tool.Rail => "Rail: drag along the top (or bottom) of a part to lay a Picatinny rail on it, slotted to the standard. Put it on a side from its panel. Attachments clamp on anywhere along it.",
		Tool.Mount => "Attachment point: click a part's surface to put a mount there (a bayonet lug, a side rail, a muzzle thread, your own kind). Attachments fit points of the same kind. Its kind is set in the panel.",
		Tool.Engrave => "Engrave: click a part to pick it, then draw on its surface with the mouse, or switch to Text and click where the words go. Any face, from any side. Erase removes a line or a word.",
		Tool.Mesh => "3D vertices (G): click a part to shape it in 3D. Click corners or faces to pick them (Shift adds more) and drag (Z: in depth). E pushes the picked faces out together, M joins picked corners into one, J connects two across a face, Delete removes, Ctrl+A picks all.",
		Tool.Holes => "Holes: click a part's surface where the hole goes, move the mouse to size it and click (or drag and let go), then move round it to turn it and click to cut (Enter: as it is; Esc drops it). It goes straight in from that face: turn the view to cut from any side. It snaps to the part's middle and its other cuts (Alt: free).",
		Tool.Push => "Press on any face of any part and drag to push or pull it (Ctrl-drag pulls out a new piece). Type a number while dragging, or just after, and press Enter to make it exact. Corners: squares front, circles back, drag one to shape the part in depth.",
		_ => null,
	};
	void ExtraToolDraw() {
		DraftDraw();
		CarveDraw();
		MountDraw();
		MeshDraw();
		EngraveDraw();
		PushExtrasDraw();
	}

	// G: straight into 3D shaping on the selected part (G again: back to Move)
	public void Shape3D() {
		if (mode != Mode.Build) return;
		if (tool == Tool.Mesh) { SetTool(Tool.Move); return; }
		SetTool(Tool.Mesh);
		if (PartSel && !meshShaped(doc.design.bodies[sel])) MeshMakeFromSelected();
	}

	static double Dist(V2 a, V2 b) => Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
	bool At(V2 p, double z, out Vector2 s) => Project(Space.FromDesign(p.x, p.y, z), out s);

	// ---------------------------------------------------------------- the press
	bool DraftPressed() {
		var D = doc.design;
		var m = Mouse.Position;
		float now = NowT;
		bool dbl = now - draftClickT < 0.32f && (m - draftClickPos).Length < 6;
		draftClickT = now; draftClickPos = m;
		if (!MouseOnPlane(0, out V2 p)) { Toast("Turn the view toward the side to draw (V: side view)."); return true; }
		V2 w = Snap(p, Alt);
		switch (tool) {
			case Tool.Outline:
				if (draft.Count >= 3 && At(draft[0], 0, out var s0) && (s0 - m).Length < 10) { FinishOutline(); return true; }
				if (draft.Count >= MAX_CORNERS) { Toast($"{MAX_CORNERS} corners is the most a part can have. Click the first corner or press Enter to close it."); return true; }
				draft.Add(w);
				return true;
			case Tool.RoundPath:
				if (dbl && draft.Count >= 2) { FinishRoundPath(); return true; }
				draft.Add(w);
				return true;
			case Tool.Face: case Tool.Muzzle: {
				var br = D.breech;
				if (!br.on) { br = new BreechDef(); br.on = true; D.breech = br; }
				if (chamberEdit >= 0 && chamberEdit < br.more.Count) {   // a further chamber's point
					var c = br.more[chamberEdit];
					if (tool == Tool.Face) c.face = w; else { c.muzzle = w; c.hasMuzzle = true; }
				} else if (tool == Tool.Face) { br.face = w; br.hasFace = true; } else { br.muzzle = w; br.hasMuzzle = true; }
				doc.nextLabel = tool == Tool.Face ? "Placed the breech face" : "Placed the muzzle";
				chamberEdit = -1;
				doc.Commit(sel);
				tool = Tool.Move;
				return true;
			}
			case Tool.CtrlPt:
				if (PartSel) { D.bodies[sel].ctrlPt = w; doc.nextLabel = "Placed " + PartName(sel) + "'s push point"; doc.Commit(sel); }
				tool = Tool.Move;
				return true;
			case Tool.StrikerTip:
				D.breech.strikerTip = w;
				doc.nextLabel = "Placed the striker's tip";
				doc.Commit(sel);
				tool = Tool.Move;
				return true;
			case Tool.Measure:
				measureA = measureB = MeasureSnap(w);
				measured = true; measuring = true;
				dragKind = 5;
				return true;
			case Tool.Mirror:
				if (!PartSel) { Toast("Select the part to mirror first."); tool = Tool.Move; return true; }
				lineA = lineB = w; lining = true; dragKind = 5;
				return true;
			case Tool.Knife: case Tool.Rail:
				lineA = lineB = w; lining = true; dragKind = 5;
				return true;
		}
		return false;
	}

	public void FinishOutline() {
		var D = doc.design;
		if (draft.Count >= 3) {
			var b = Building.NewPart(D);
			b.pts = new List<V2>(draft);
			fixShape(b);
			D.bodies.Add(b);
			SelectPart(D.bodies.Count - 1);
			doc.nextLabel = "Drew " + b.name;
			doc.Commit(sel);
		}
		draft.Clear();
		tool = Tool.Move;   // (0.9.32: back to Move; Push/pull reshapes it)
	}
	public void FinishRoundPath() {
		var D = doc.design;
		if (PartSel && D.bodies[sel].magazine && draft.Count >= 2) {
			D.bodies[sel].roundPath = new List<V2>(draft);
			doc.nextLabel = "Drew " + PartName(sel) + "'s round path";
			doc.Commit(sel);
			Toast("Round path set. Drag its points to adjust it.");
		} else if (draft.Count < 2) Toast("A round path needs at least two points.");
		draft.Clear();
		tool = Tool.Move;
	}

	// measuring snaps to a corner (of a part that's shown) or a joint's point within 9 pixels of the cursor
	V2 MeasureSnap(V2 w) {
		var D = doc.design;
		var m = Mouse.Position;
		V2 best = w; float bd = 9;
		void Consider(V2 p, double z) { if (At(p, z, out var s) && (s - m).Length < bd) { bd = (s - m).Length; best = p; } }
		for (int i = 0; i < D.bodies.Count; i++) {
			var b = D.bodies[i];
			if (!partShown(D, b)) continue;
			double zf = b.z + Math.Max(0.5, b.thick) / 2;
			foreach (var p in b.pts) Consider(p, zf);
		}
		foreach (var j in D.joints) { Consider(j.p, 0); foreach (var q in j.path) Consider(q, 0); }
		return best;
	}

	// ---------------------------------------------------------------- the knife, the mirror and the rail
	void LineReleased() {
		lining = false;
		var D = doc.design;
		V2 a = lineA, w = lineB;
		double L = Dist(a, w);
		if (tool == Tool.Rail) { RailReleased(a, w, L); tool = Tool.Move; return; }
		if (L < 1) { tool = Tool.Move; return; }
		if (tool == Tool.Mirror && PartSel) {
			var src = D.bodies[sel];
			string tag = "m-" + Building.Uid();
			src.mirror = tag; src.mirrorKind = "line"; src.mirrorA = a; src.mirrorB = w;
			var c = mirrorImage(src);
			c.id = Building.Uid(D); c.name += " (mirror)"; c.magazine = false; c.weld = ""; c.ghost = false;
			D.bodies.Add(c);
			SelectPart(D.bodies.Count - 1);
			doc.nextLabel = "Mirrored " + src.name;
			doc.Commit(sel);
			Toast("Mirrored copy added. It's live: change either and the other follows (Unlink in its panel to stop that).");
		} else if (tool == Tool.Knife) {
			var targets = new List<int>();
			if (PartSel) targets.Add(sel);
			else for (int i = 0; i < D.bodies.Count; i++) targets.Add(i);
			int made = 0, last = -1;
			bool Taken(string nm) { foreach (var o in D.bodies) if (o.name == nm) return true; return false; }
			for (int ti = targets.Count - 1; ti >= 0; ti--) {
				int i = targets[ti];
				var pcs = splitBody(D.bodies[i], a, w);
				if (pcs.Count < 2) continue;
				if (meshShaped(D.bodies[i])) {   // (the knife cuts outlines: a 3D mesh part's pieces are flat parts)
					foreach (var pc in pcs) { pc.mesh = new MeshDef(); pc.meshRef.Clear(); }
					Toast("The 3D mesh part was cut as a flat outline: its pieces are ordinary parts now.");
				}
				string bas = D.bodies[i].name ?? "";
				{   // "Frame 2" cut again gives "Frame 3", not "Frame 2 2"
					int sp = bas.LastIndexOf(' ');
					if (sp >= 0 && sp + 1 < bas.Length && bas.Substring(sp + 1).All(ch => ch >= '0' && ch <= '9')) bas = bas.Substring(0, sp);
				}
				D.bodies[i] = pcs[0];
				for (int k = 1; k < pcs.Count; k++) {
					var nb = pcs[k];
					int num = 2;
					while (Taken(bas + " " + num)) num++;
					nb.id = Building.Uid(D); nb.name = bas + " " + num; nb.magazine = false; nb.ctrl = "none"; nb.weld = "";
					nb.ghost = false;   // (a new piece starts solid: see-through is only for parts you mark)
					D.bodies.Add(nb);
					last = D.bodies.Count - 1;
				}
				made += pcs.Count - 1;
			}
			if (made > 0) {
				if (last >= 0) SelectPart(last);
				selVs.Clear();
				doc.nextLabel = $"Cut {made + 1} pieces";
				doc.Commit(sel);
				Toast($"Cut: {made} new part{(made > 1 ? "s" : "")}. Delete one to carve, or keep it.");
			} else Toast("The cut must cross a part completely.");
		}
		tool = Tool.Move;
	}
	void RailReleased(V2 a, V2 w, double L) {
		var D = doc.design;
		if (L < 10) { Toast("Drag along the top of a part, as long as the rail should be."); return; }
		// the part it stands on: the one just under the middle of the line drawn (else the one the line runs through)
		var probe = mounts.makeRail(a, w, 0, 0);
		V2 mid = new V2((a.x + w.x) / 2, (a.y + w.y) / 2), inward = new V2(probe.pts[0].x - probe.pts[3].x, probe.pts[0].y - probe.pts[3].y);   // (away from the rail: into what it stands on)
		double il = Math.Sqrt(inward.x * inward.x + inward.y * inward.y);
		if (il > 0) inward = new V2(inward.x / il, inward.y / il);
		int bas = -1;
		foreach (double off in new[] { 1.5, 0.0, 4.0 })
			for (int k = 0; k < D.bodies.Count && bas < 0; k++) {
				var d = D.bodies[k];
				if (d.rail.on || d.magazine || d.ghost) continue;
				if (sim.inPoly(mid.x + inward.x * off, mid.y + inward.y * off, d.pts)) bas = k;
			}
		var r = mounts.makeRail(a, w, 0, bas >= 0 ? D.bodies[bas].z : 0);
		r.id = Building.Uid(D);
		int n = 0;
		foreach (var d in D.bodies) if (d.rail.on) n++;
		if (n > 0) r.name = "Picatinny rail " + (n + 1);
		string baseId = "";
		if (bas >= 0) { r.@fixed = D.bodies[bas].@fixed; baseId = D.bodies[bas].id; var rd = r.rail; rd.@base = baseId; r.rail = rd; }
		else r.@fixed = true;
		D.bodies.Add(r);
		if (baseId != "") weldParts(D, r.id, baseId);
		SelectPart(D.bodies.Count - 1);
		doc.nextLabel = "Laid " + r.name;
		doc.Commit(sel);
		Toast(bas >= 0 ? $"Picatinny rail: {mounts.railSlots(r).Count} slots, welded to {D.bodies[bas].name}. Put it on a side or underneath in its panel."
		               : "Picatinny rail drawn, on nothing: draw it along the top edge of a part to weld it there.");
	}

	// ---------------------------------------------------------------- drawing
	void DraftDraw() {
		var D = doc.design;
		var m = Mouse.Position;
		bool inView = hud == null || hud.MouseInView;
		if (measured && (tool == Tool.Measure || measuring || measureKeep) && At(measureA, 0, out var ma) && At(measureB, 0, out var mb)) {   // the measuring line
			SThick(ma, mb, DMeasure, 2);
			SCircle(ma, 4, DMeasure); SCircle(mb, 4, DMeasure);
			double dx = measureB.x - measureA.x, dy = measureA.y - measureB.y, L = Math.Sqrt(dx * dx + dy * dy);
			double ang = Math.Atan2(dy, dx) * 180 / Math.PI;
			SText((ma + mb) * 0.5f + new Vector2(10, -22), $"{L:0.00} mm   across {dx:0.00} mm   up {dy:0.00} mm   {ang:0.0}\u00b0", 13, DMeasure);
		}
		if (draft.Count > 0 && (tool == Tool.Outline || tool == Tool.RoundPath)) {   // the corners clicked so far, and a line to the mouse
			var pts = new List<Vector2>();
			foreach (var p in draft) if (At(p, 0, out var s)) pts.Add(s);
			for (int k = 0; k + 1 < pts.Count; k++) SThick(pts[k], pts[k + 1], DYellow, 2);
			if (pts.Count > 0 && inView) SLine(pts[^1], m, DYellow.WithAlpha(0.63f));
			for (int k = 0; k < pts.Count; k++) { if (k == 0) SSquare(pts[k], 10, DYellow, true); else SSquare(pts[k], 6, DWhite, true); }
			if (tool == Tool.Outline && draft.Count >= 3 && pts.Count > 0 && (pts[0] - m).Length < 10) SText(pts[0] + new Vector2(10, -22), "Click to close it", 12, DYellow);
		}
		if (lining && (tool == Tool.Knife || tool == Tool.Mirror) && At(lineA, 0, out var p0) && At(lineB, 0, out var p1)) {
			var c = tool == Tool.Knife ? DKnife : DMirror;
			var d = p1 - p0;
			float L = d.Length;
			if (tool == Tool.Mirror && L > 1) { p0 -= d * (2000 / L); p1 += d * (2000 / L); }
			SThick(p0, p1, c, 2);
			SText(m + new Vector2(14, 12), tool == Tool.Knife ? "Cut" : "Mirror axis", 12, c);
		}
		if (lining && tool == Tool.Rail) {
			V2 a = lineA, w = lineB;
			double L = Dist(a, w);
			if (L >= 10) {
				var pv = mounts.makeRail(a, w, 0, 0);
				for (int k = 0; k < pv.pts.Count; k++) if (At(pv.pts[k], 0, out var q0) && At(pv.pts[(k + 1) % pv.pts.Count], 0, out var q1)) SThick(q0, q1, DRail, 2);
				foreach (double sl in mounts.railSlots(pv)) {   // where its slots fall
					V2 q = new V2(a.x + (w.x - a.x) * sl / L, a.y + (w.y - a.y) * sl / L);
					if (At(q, 0, out var s)) SSquare(s, 4, DRail, true);
				}
			}
			SText(m + new Vector2(14, 12), $"{L:0.#} mm  Picatinny, {mounts.railSlotCount(L)} slots", 12, DWhite);
		}
		if (tool == Tool.Face || tool == Tool.Muzzle || tool == Tool.CtrlPt || tool == Tool.StrikerTip) {   // where the click puts it
			if (inView && MouseOnPlane(0, out V2 p) && At(Snap(p, Alt), 0, out var s)) {
				SCircle(s, 6, HOrange);
				SText(s + new Vector2(10, -20), tool == Tool.Face ? (chamberEdit >= 0 ? $"Breech face {chamberEdit + 2}" : "Breech face") : tool == Tool.Muzzle ? (chamberEdit >= 0 ? $"Muzzle {chamberEdit + 2}" : "Muzzle")
				                                : tool == Tool.CtrlPt ? "Push point" : "Striker tip", 12, HOrange);
			}
		}
	}
}
