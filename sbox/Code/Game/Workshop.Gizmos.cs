// Move, Rotate and Scale on the selected part (the original's bottom dock: editor.cpp partArrows*/partRings*,
// scaletool.cpp). Move: red, green and blue arrows on the part's face toward you slide its whole welded piece along the
// gun, up, or across it (its Z). Rotate: rings round its middle: blue turns it in the side view, red and green lean it
// toward or away from you (Tilt X / Tilt Y; Ctrl: 15 degree steps). Scale: a box round its welded piece: a corner keeps
// the proportions (Shift: free; the thickness too unless "Thickness too" is off), an edge stretches it one way, Ctrl
// scales about the middle; the first click picks a handle, a second press drags it. While dragging an arrow or a ring,
// typing a number and Enter makes it exact. dragKind 8.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public bool editArrows = true;                  // the dock's Move arrows switch (Settings: editArrows)
	public bool scaleDepth = true;                  // a proportional corner drag scales the thickness too
	public Func<Vector3, Vector2?> projectOverride;                // (checks: a pretend camera)
	public Func<Vector2, Ray> rayOverride;
	public string typedNum = "";                    // a number typed while dragging an arrow or a ring
	public int scaleHandle = -1;                    // the Scale box's handle picked by the first click

	readonly Rings partR = new();
	readonly Arrows partA = new();
	Design gizmoSnap;                               // the design as it was at the press (rings and scale: applied to a copy each frame)
	double gizmoSign = 1, partAMoved, scaleSx = 1, scaleSy = 1;
	int scaleK = -1;
	V2 scaleLo, scaleHi;
	bool enterHold;                                 // Enter ended a drag: the held button does nothing more until let go

	Vector2? ProjectF(Vector3 w) => Project(w, out var s) ? s : null;
	public bool Project(Vector3 w, out Vector2 s) {
		if (projectOverride != null) return Gizmo.P(projectOverride, w, out s);
		s = default;
		if (Cam == null) return false;
		s = Cam.PointToScreenPixels(w, out bool behind);
		return !behind;
	}
	bool RayAt(Vector2 m, out Ray r) {
		if (rayOverride != null) { r = rayOverride(m); return true; }
		r = default;
		if (Cam == null) return false;
		r = Cam.ScreenPixelToRay(m);
		return true;
	}
	bool PartSel => sel >= 0 && sel < doc.design.bodies.Count;
	// the depth (design mm) of a part's face toward the camera: handles sit on it
	double FrontZ(int i) {
		var b = doc.design.bodies[i];
		double h = Math.Max(0.5, b.thick) / 2, camZ = b.z + 1;
		if (RayAt(Mouse.Position, out var r)) camZ = Space.ToDesign(r.Position).z;
		return camZ >= b.z ? b.z + h : b.z - h;
	}
	Vector3 EyeW() => RayAt(Mouse.Position, out var r) ? r.Position : Vector3.Zero;

	bool ArrowsShown => mode == Mode.Build && tool == Tool.Move && selMode == 0 && editArrows && PartSel && partShown(doc.design, doc.design.bodies[sel]);
	bool RingsShown => mode == Mode.Build && tool == Tool.Rotate && PartSel;
	bool ScaleShown => mode == Mode.Build && tool == Tool.Scale && PartSel;

	void ArrowsSetup() {
		var c = centroidOf(doc.design.bodies[sel]);
		partA.c = Space.FromDesign(c.x, c.y, FrontZ(sel));
		partA.ax[0] = DirW(1, 0, 0); partA.ax[1] = DirW(0, -1, 0); partA.ax[2] = DirW(0, 0, 1);
		partA.label[0] = "Along"; partA.label[1] = "Up"; partA.label[2] = "Across (Z)";
		Gizmo.Fit(partA, ProjectF, 70);
	}
	void RingsSetup() {
		var b = doc.design.bodies[sel];
		var c = centroidOf(b);
		partR.c = Space.FromDesign(c.x, c.y, b.z);
		partR.ax[0] = DirW(1, 0, 0); partR.ax[1] = DirW(0, -1, 0); partR.ax[2] = DirW(0, 0, 1);
		partR.label[0] = "X "; partR.label[1] = "Y "; partR.label[2] = "Z ";
		Gizmo.Fit(partR, ProjectF, 65);
	}

	// ---------------------------------------------------------------- the scale box
	List<int> ScaledParts() => PartSel ? doc.Piece(sel) : new List<int>();
	public static bool ScaleBox(Design D, List<int> parts, out V2 lo, out V2 hi) {
		double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
		foreach (int i in parts) foreach (var p in outlineOf(D.bodies[i])) { x0 = Math.Min(x0, p.x); y0 = Math.Min(y0, p.y); x1 = Math.Max(x1, p.x); y1 = Math.Max(y1, p.y); }
		lo = new V2(x0, y0); hi = new V2(x1, y1);
		return x1 > x0 - 1e-9 && y1 > y0 - 1e-9 && x0 < 1e8;
	}
	// handle k: 0..3 corners (top left, top right, bottom right, bottom left), 4..7 edges (top, right, bottom, left)
	public static V2 HandleAt(int k, V2 lo, V2 hi) {
		var m = new V2((lo.x + hi.x) / 2, (lo.y + hi.y) / 2);
		return k switch {
			0 => lo, 1 => new V2(hi.x, lo.y), 2 => hi, 3 => new V2(lo.x, hi.y),
			4 => new V2(m.x, lo.y), 5 => new V2(hi.x, m.y), 6 => new V2(m.x, hi.y), _ => new V2(lo.x, m.y),
		};
	}
	int ScaleHandleUnder(Vector2 m) {
		if (!ScaleBox(doc.design, ScaledParts(), out var lo, out var hi)) return -1;
		double z = FrontZ(sel);
		int best = -1; float bd = 11;
		for (int k = 0; k < 8; k++) {
			var h = HandleAt(k, lo, hi);
			if (Project(Space.FromDesign(h.x, h.y, z), out var s) && (s - m).Length < bd) { bd = (s - m).Length; best = k; }
		}
		return best;
	}
	// a drag's scale from where the handle is now (design mm, on the box's plane)
	public static (double sx, double sy, V2 anchor) ScaleFor(int k, V2 lo, V2 hi, V2 w, bool mid, bool free) {
		V2 h0 = HandleAt(k, lo, hi);
		V2 anchor = mid ? new V2((lo.x + hi.x) / 2, (lo.y + hi.y) / 2) : HandleAt(k < 4 ? (k + 2) % 4 : 4 + (k - 2) % 4, lo, hi);
		double sx = 1, sy = 1;
		static double ratio(double now, double was) => Math.Abs(was) < 1e-6 ? 1.0 : now / was;
		if (k == 5 || k == 7) sx = ratio(w.x - anchor.x, h0.x - anchor.x);
		else if (k == 4 || k == 6) sy = ratio(w.y - anchor.y, h0.y - anchor.y);
		else if (free) { sx = ratio(w.x - anchor.x, h0.x - anchor.x); sy = ratio(w.y - anchor.y, h0.y - anchor.y); }
		else {   // a corner: the same both ways, by how far along the diagonal the mouse is
			double dx = h0.x - anchor.x, dy = h0.y - anchor.y, l2 = dx * dx + dy * dy;
			sx = sy = l2 > 1e-9 ? ((w.x - anchor.x) * dx + (w.y - anchor.y) * dy) / l2 : 1;
		}
		return (Math.Clamp(sx, 0.02, 50.0), Math.Clamp(sy, 0.02, 50.0), anchor);
	}

	// ---------------------------------------------------------------- the press (left button, designer)
	bool GizmoPressed() {
		var m = Mouse.Position;
		typedNum = "";
		if (ArrowsShown) {
			ArrowsSetup();
			int k = Gizmo.Pick(partA, ProjectF, m);
			if (k < 0) return false;
			partAMoved = 0;
			Gizmo.Begin(partA, k, ProjectF, m);
			dragKind = 8;
			return true;
		}
		if (RingsShown) {
			RingsSetup();
			int k = Gizmo.Pick(partR, ProjectF, m);
			if (k < 0) return false;
			gizmoSnap = doc.design.Clone();
			gizmoSign = RingSign(k);
			Gizmo.Begin(partR, k, ProjectF, m);
			dragKind = 8;
			return true;
		}
		if (tool == Tool.Scale && mode == Mode.Build) {
			if (PartSel) {
				int k = ScaleHandleUnder(m);
				if (k >= 0) {
					if (scaleHandle != k) { scaleHandle = k; dragKind = 0; return true; }   // the first click picks it
					ScaleBox(doc.design, ScaledParts(), out scaleLo, out scaleHi);
					scaleK = k;
					gizmoSnap = doc.design.Clone();
					scaleSx = scaleSy = 1;
					dragKind = 8;
					return true;
				}
			}
			// otherwise: pick the part under the mouse (the selected one wins), or nothing
			scaleHandle = -1;
			if (RayAt(m, out var ray)) {
				var h = view?.Pick(ray, out _, Pickable);
				int hit = h?.tmpl ?? -1;
				if (hit >= 0 && PartSel && sel != hit && view.Pick(ray, out _, s => s.tmpl == sel) != null) hit = sel;
				sel = hit;
			}
			selJoint = -1;
			dragKind = 0;
			return true;
		}
		return false;
	}

	// which way turning a ring goes for this part: a degree tried on a point of it
	double RingSign(int axis) {
		var b = doc.design.bodies[sel];
		var c = centroidOf(b);
		Vector3 at(BodyDef d, double dx, double dy) {
			var R = carve.mat3(); carve.tiltMatrix(d, R);
			double qx = R[0][0] * dx + R[0][1] * dy, qy = R[1][0] * dx + R[1][1] * dy, qz = R[2][0] * dx + R[2][1] * dy;
			return Space.FromDesign(c.x + qx, c.y + qy, b.z + qz);
		}
		if (axis == 2) {
			var p = b.pts.Count > 0 ? b.pts[0] : new V2(c.x + 10, c.y);
			return Gizmo.Sign(v => {
				double a = v * Math.PI / 180, cs = Math.Cos(a), sn = Math.Sin(a), x = p.x - c.x, y = p.y - c.y;
				return Space.FromDesign(c.x + x * cs - y * sn, c.y + x * sn + y * cs, b.z);
			}, partR.c, partR.ax[2]);
		}
		var t = b.Clone();
		return Gizmo.Sign(v => {
			if (axis == 0) { t.tiltX = b.tiltX + v; t.tiltY = b.tiltY; return at(t, 0, -10); }   // (its top)
			t.tiltX = b.tiltX; t.tiltY = b.tiltY + v; return at(t, 10, 0);                        // (its front)
		}, partR.c, partR.ax[axis]);
	}
	void RingApply(int axis, double deg) {
		var d = doc.design.bodies[sel];
		if (axis == 0) d.tiltX = Math.IEEERemainder(gizmoSnap.bodies[sel].tiltX + deg * gizmoSign, 360.0);
		else if (axis == 1) d.tiltY = Math.IEEERemainder(gizmoSnap.bodies[sel].tiltY + deg * gizmoSign, 360.0);
		else doc.RotateBody(sel, centroidOf(gizmoSnap.bodies[sel]), deg * gizmoSign);
	}

	// ---------------------------------------------------------------- dragging
	void GizmoDrag() {
		var m = Mouse.Position;
		if (partA.axis >= 0) {
			if (!PartSel) return;
			double mm = Gizmo.Drag(partA, m) / Space.MM;
			if (typedNum != "" && double.TryParse(typedNum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double tv)) mm = tv;
			else mm = Alt ? Math.Round(mm * 100) / 100 : Math.Round(mm / GRID) * GRID;
			double d = mm - partAMoved;
			if (d != 0) {
				foreach (int k in PickedPieces()) {   // (every picked part's piece)
					if (partA.axis == 0) doc.MoveBody(k, d, 0);
					else if (partA.axis == 1) doc.MoveBody(k, 0, -d);   // (the design's y runs down)
					else doc.design.bodies[k].z += d;
				}
				partAMoved = mm;
				doc.version++;
			}
			partA.moved = mm * Space.MM;
			liveText = $"{partA.label[partA.axis]} {mm:0.##} mm" + (typedNum == "" ? "   (or type a number, Enter)" : "");
			return;
		}
		if (partR.axis >= 0) {
			if (!PartSel || gizmoSnap == null || sel >= gizmoSnap.bodies.Count) return;
			double deg = Gizmo.Drag(partR, m, Ctrl);
			if (typedNum != "" && double.TryParse(typedNum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v))
				deg = deg < 0 && v > 0 ? -v : v;   // exactly the typed angle, the way the mouse turned it
			partR.deg = deg;
			doc.design = gizmoSnap.Clone();
			RingApply(partR.axis, deg);
			doc.version++;
			liveText = (partR.axis == 0 ? "Lean (X) " : partR.axis == 1 ? "Swing (Y) " : "Turn (Z) ") + $"{deg:0.#}°" + (typedNum == "" ? "   (or type the angle, Enter)" : "");
			return;
		}
		if (scaleK >= 0) {
			if (!dragLive || !PartSel || gizmoSnap == null) return;
			if (!MouseOnPlane(FrontZ(sel), out V2 w)) return;
			w = Snap(w, Alt);
			var (sx, sy, anchor) = ScaleFor(scaleK, scaleLo, scaleHi, w, Ctrl, Shift);
			double sz = scaleK < 4 && !Shift && scaleDepth ? sx : 1;
			doc.design = gizmoSnap.Clone();
			scaleParts(doc.design, ScaledParts(), anchor, sx, sy, sz);
			scaleSx = sx; scaleSy = sy;
			doc.version++;
			liveText = $"{sx * 100:0}% x {sy * 100:0}%";
		}
	}

	// the release: the change is one undo step
	void GizmoReleased(bool cancel = false) {
		liveText = "";
		if (partA.axis >= 0) {
			bool moved = Math.Abs(partAMoved) > 1e-9;
			if (cancel && moved) { doc.Revert(); }
			else if (moved) { doc.Commit(sel); Toast($"Moved {PartName(sel)} {(partA.axis == 0 ? "along" : partA.axis == 1 ? "up" : "across")} {partAMoved:0.##} mm."); }
			partA.axis = -1;
		} else if (partR.axis >= 0) {
			if (cancel || Math.Abs(partR.deg) < 1e-9) { if (gizmoSnap != null) { doc.design = gizmoSnap; doc.version++; } }
			else { doc.Commit(sel); Toast((partR.axis == 0 ? "Leaned " : partR.axis == 1 ? "Swung " : "Turned ") + PartName(sel) + $" {partR.deg:0.#}°."); }
			partR.axis = -1;
		} else if (scaleK >= 0) {
			bool live = Math.Abs(scaleSx - 1) > 1e-9 || Math.Abs(scaleSy - 1) > 1e-9;
			if (cancel || !live) { if (gizmoSnap != null) { doc.design = gizmoSnap; doc.version++; } }
			else { doc.Commit(sel); Toast($"Scaled to {scaleSx * 100:0}% x {scaleSy * 100:0}%."); }
			scaleK = -1;
		}
		gizmoSnap = null;
		typedNum = "";
		dragKind = 0;
	}

	// a number typed while dragging (digits, a point, a minus first); Enter finishes, Esc gives up
	void GizmoKeys() {
		if (Input.Keyboard.Pressed("escape")) { GizmoReleased(true); return; }
		if (scaleK >= 0) return;
		for (int d = 0; d <= 9; d++) if (Input.Keyboard.Pressed(d.ToString()) && typedNum.Length < 12) typedNum += d.ToString();
		if (Input.Keyboard.Pressed("period") && !typedNum.Contains('.') && typedNum.Length < 12) typedNum += ".";
		if (Input.Keyboard.Pressed("minus") && typedNum == "") typedNum = "-";
		if (Input.Keyboard.Pressed("backspace") && typedNum.Length > 0) typedNum = typedNum.Substring(0, typedNum.Length - 1);
		if (Input.Keyboard.Pressed("enter") && typedNum != "" && typedNum != "-") { GizmoDrag(); GizmoReleased(); enterHold = held[0]; }
	}

	void GizmoHover() {
		partA.hot = partR.hot = -1;
		if (dragKind != 0) return;
		var m = Mouse.Position;
		if (ArrowsShown) { ArrowsSetup(); partA.hot = Gizmo.Pick(partA, ProjectF, m); }
		else if (RingsShown) { RingsSetup(); partR.hot = Gizmo.Pick(partR, ProjectF, m); }
	}
	public bool GizmoHot => partA.hot >= 0 || partR.hot >= 0;
	public Arrows PartArrows => partA;   // (checks)
	public Rings PartRings => partR;

	// ---------------------------------------------------------------- drawing
	void GizmoDraw() {
		if (mode != Mode.Build || !PartSel) return;
		var o = DebugOverlay;
		if (ArrowsShown || partA.axis >= 0) {
			if (partA.axis < 0) ArrowsSetup();
			else { var c = centroidOf(doc.design.bodies[sel]); partA.c = Space.FromDesign(c.x, c.y, FrontZ(sel)); }   // (follows the part)
			Gizmo.Draw(partA, ProjectF, o, "mm", 1 / Space.MM);
		}
		if (RingsShown) {
			if (partR.axis < 0) RingsSetup();
			Gizmo.Draw(partR, ProjectF, EyeW(), o);
		}
		if (ScaleShown && ScaleBox(doc.design, ScaledParts(), out var lo, out var hi)) {
			double z = FrontZ(sel);
			var c0 = Color.FromBytes(233, 161, 59);
			Loop(new List<(double, double, double)> { (lo.x, lo.y, z), (hi.x, lo.y, z), (hi.x, hi.y, z), (lo.x, hi.y, z) }, c0);
			var m = Mouse.Position;
			for (int k = 0; k < 8; k++) {
				var h = HandleAt(k, lo, hi);
				var at = Space.FromDesign(h.x, h.y, z);
				bool hot = (Project(at, out var s) && (s - m).Length < 11) || scaleHandle == k || scaleK == k;
				var col = hot ? Gizmo.HOT : c0;
				if (k < 4) ScreenSquare(at, hot ? 13 : 11, col); else ScreenDot(at, hot ? 12 : 10, col);
				if (hot) ScreenDot(at, 4, col);
			}
			if (Project(Space.FromDesign((lo.x + hi.x) / 2, lo.y, z), out var top))
				o.ScreenText(top + new Vector2(0, -24), $"{hi.x - lo.x:0.#} x {hi.y - lo.y:0.#} mm", 13, TextFlag.Center, c0);
			if (scaleK < 0 && scaleHandle >= 0) o.ScreenText(m + new Vector2(14, 10), "Press it again and drag. Shift: free  Ctrl: about the middle", 12, TextFlag.Left | TextFlag.Top, c0);
		}
	}
	void ScreenSquare(Vector3 at, float px, Color c) {   // a square facing the camera, px across
		if (Cam == null) return;
		float r = px / 2 / PxPerMM(at) * Space.MM;
		var rot = Cam.WorldRotation;
		Vector3 a = rot.Left * r, b = rot.Up * r;
		var p = new[] { at + a + b, at - a + b, at - a - b, at + a - b };
		for (int k = 0; k < 4; k++) DebugOverlay.Line(p[k], p[(k + 1) % 4], c, 0, default, true);
	}
}
