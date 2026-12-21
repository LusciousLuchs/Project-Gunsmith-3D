// Drawing the Move tool's picks on the screen (overlay.cpp's handles, sizelabels.cpp): the selected part's corners
// (squares, picked ones filled) and edges (picked ones thick orange, a diamond in each middle), the special points with
// their names, the picked track's move square and turn ring, the box being dragged out, snapping guides, the line an
// axis key keeps a drag on, every other picked part's outline, each edge's length beside the selected part, and what's
// under the mouse. Everything here is drawn on top of the gun.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	static readonly Color SInk = Color.FromBytes(235, 236, 240), SThickInk = Color.FromBytes(170, 200, 255), SShade = Color.FromBytes(16, 18, 22),
		SCorner = Color.FromBytes(240, 240, 240), SPicked = Color.FromBytes(255, 205, 60), SEdge = Color.FromBytes(255, 160, 40), SMore = Color.FromBytes(255, 180, 60);

	// ---------------------------------------------------------------- screen-space drawing
	Vector3 SW(Vector2 s) {   // a screen point as a world point just past the camera's near plane
		if (!RayAt(s, out var r)) return Vector3.Zero;
		float t = Cam != null ? MathF.Max(Cam.ZNear * 2.2f, 0.12f) : 1f;
		return r.Position + r.Forward * t;
	}
	void SLine(Vector2 a, Vector2 b, Color c) => DebugOverlay.Line(SW(a), SW(b), c, 0, default, true);
	void SThick(Vector2 a, Vector2 b, Color c, float w) {
		var d = b - a;
		float l = d.Length;
		if (l < 1e-3f) return;
		var n = new Vector2(-d.y / l, d.x / l);
		for (float o = -(w - 1) / 2; o <= (w - 1) / 2 + 1e-3f; o += 1) SLine(a + n * o, b + n * o, c);
	}
	void SRect(Vector2 a, Vector2 b, Color c) {
		SLine(a, new Vector2(b.x, a.y), c); SLine(new Vector2(b.x, a.y), b, c);
		SLine(b, new Vector2(a.x, b.y), c); SLine(new Vector2(a.x, b.y), a, c);
	}
	void SSquare(Vector2 s, float px, Color c, bool filled) {
		float h = px / 2;
		SRect(s - new Vector2(h, h), s + new Vector2(h, h), c);
		if (filled) for (float y = -h + 1; y < h; y += 1) SLine(s + new Vector2(-h + 1, y), s + new Vector2(h - 1, y), c);
	}
	void SDiamond(Vector2 s, float r, Color c, bool filled) {
		var p = new[] { s + new Vector2(0, -r), s + new Vector2(r, 0), s + new Vector2(0, r), s + new Vector2(-r, 0) };
		for (int k = 0; k < 4; k++) SLine(p[k], p[(k + 1) % 4], c);
		if (filled) for (float y = -r + 1; y < r; y += 1) { float w = r - MathF.Abs(y); SLine(s + new Vector2(-w, y), s + new Vector2(w, y), c); }
	}
	void SCircle(Vector2 s, float r, Color c) {
		const int N = 16;
		for (int k = 0; k < N; k++) {
			float a0 = k * 2 * MathF.PI / N, a1 = (k + 1) * 2 * MathF.PI / N;
			SLine(s + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * r, s + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * r, c);
		}
	}
	void SDashed(Vector2 a, Vector2 b, Color c, float dash = 6) {
		var d = b - a;
		float l = d.Length;
		if (l < 1) return;
		var u = d * (1 / l);
		for (float t = 0; t < l; t += dash * 2) SLine(a + u * t, a + u * MathF.Min(l, t + dash), c);
	}
	void SText(Vector2 s, string t, float size, Color c, TextFlag f = TextFlag.Left | TextFlag.Top) => DebugOverlay.ScreenText(s, t, size, f, c);
	void Label(Vector2 s, string t, Color c) => SText(s + new Vector2(9, -7), t, 12, c);

	// ---------------------------------------------------------------- the frame's drawing
	void SelectDraw() {
		if (mode != Mode.Build || (Cam == null && projectOverride == null)) return;
		var D = doc.design;
		var m = Mouse.Position;
		BuildHandles();
		// every other picked part: its outline on its near face
		foreach (var id in selMore) {
			int k = D.bodyIndex(id);
			if (k < 0) continue;
			var b = D.bodies[k];
			double z = b.z + Math.Max(0.5, b.thick) / 2;
			var l = new List<(double, double, double)>();
			foreach (var p in outlineOf(b)) l.Add((p.x, p.y, z));
			Loop(l, SMore);
		}
		if (tool == Tool.Move) {
			DrawCornersAndEdges(m);
			DrawPoints(m);
		}
		if (dragKind == 11) {   // the box
			var a = boxStart;
			SRect(a, m, Color.FromBytes(120, 200, 255));
			string what = selMode == 1 ? "Points inside the box" : selMode == 2 ? "Edges inside the box" : selMode == 3 ? "Side faces inside the box" : "Parts with their middle inside";
			if ((m - a).Length > 6) SText(new Vector2(MathF.Min(a.x, m.x), MathF.Max(a.y, m.y) + 4), what, 12, Color.FromBytes(120, 200, 255));
		}
		DrawGuides(m);
		if (CornerArrowsShown || cornerA.axis >= 0) {
			if (cornerA.axis < 0) CornerArrowsSetup();
			Gizmo.Draw(cornerA, ProjectF, DebugOverlay, "mm", 1 / Space.MM);
		}
		if (PointArrowsShown || pointA.axis >= 0) {
			if (pointA.axis < 0) PointArrowsSetup(armedKind, armedI, armedV);
			Gizmo.Draw(pointA, ProjectF, DebugOverlay, "mm", 1 / Space.MM);
		}
		if (dragKind == 3 && moveTyped != "") SText(m + new Vector2(16, 14), "Move " + moveTyped + " mm   (Enter)", 14, SPicked);
		else if (dragKind == 0 && MoveTypedOpen && moveTyped != "") SText(m + new Vector2(16, 14), "Make the move " + moveTyped + " mm   (Enter)", 14, SPicked);
		if ((dragKind == 10 || dragKind == 12) && typedNum != "") SText(m + new Vector2(16, 14), typedNum + " mm   (Enter)", 14, SPicked);
		if (tool == Tool.Move || tool == Tool.Push) DrawSizeLabels();
		DrawHoverName(m);
	}

	void DrawCornersAndEdges(Vector2 m) {
		var D = doc.design;
		if (!PartSel || selMode == 0 || selMode == 3) return;
		var d = D.bodies[sel];
		if (meshShaped(d) || !partShown(D, d)) return;
		double z = FrontZ(sel);
		int n = d.pts.Count;
		var sp = new Vector2[n];
		var ok = new bool[n];
		for (int v = 0; v < n; v++) ok[v] = Project(LeanW(sel, d.pts[v].x, d.pts[v].y, z), out sp[v]);
		if (selMode == 2) {
			int hot = dragKind == 0 ? (EdgeUnder(m)?.v ?? -1) : -1;
			for (int e = 0; e < n; e++) {
				int f = (e + 1) % n;
				if (!ok[e] || !ok[f]) continue;
				bool picked = selEdges.Contains(e);
				if (picked) SThick(sp[e], sp[f], SEdge, 3);
				else if (e == hot) SThick(sp[e], sp[f], HTeal, 2);
				var mid = (sp[e] + sp[f]) * 0.5f;
				if ((sp[f] - sp[e]).Length > 18) SDiamond(mid, picked ? 5 : 4, picked ? SEdge : SCorner, picked);
			}
		}
		for (int v = 0; v < n; v++) {
			if (!ok[v]) continue;
			bool picked = selVs.Contains(v), hot = dragKind == 0 && (sp[v] - m).Length < 9;
			if (selMode == 1) { SSquare(sp[v], picked ? 9 : 7, picked ? SPicked : hot ? HTeal : SCorner, picked); if (!picked) SSquare(sp[v], 9, SShade, false); }
			else if (picked) SSquare(sp[v], 7, SPicked, true);   // (Edges: the picked edges' corners, small)
		}
	}

	void DrawPoints(Vector2 m) {
		var D = doc.design; var br = D.breech;
		bool armed(Handle h) => h.kind == armedKind && h.i == armedI && (h.v == armedV || (armedV < 0 && h.v < 0));
		foreach (var h in handles) {
			if (h.kind == 0 || h.kind == 7) continue;
			bool hot = dragKind == 0 && (h.s - m).Length < 9;
			Color c = h.kind == 8 ? HWell : h.kind == 17 || h.kind == 18 ? HGreen : h.kind == 14 ? HBlue : h.kind == 15 ? HSear : h.kind == 19 ? HNipple : h.kind >= 20 ? HYellow : HOrange;
			if (hot) c = Color.Lerp(c, Color.White, 0.45f);
			if (h.kind == 20) { SSquare(h.s, 10, c, true); SSquare(h.s, 12, SShade, false); }
			else if (h.kind == 21) {
				foreach (var g in handles) if (g.kind == 20 && g.i == h.i) SLine(g.s, h.s, c.WithAlpha(0.67f));
				SCircle(h.s, 6, c); SCircle(h.s, 5, c);
				SText(h.s + new Vector2(9, -7), "Turn", 11, c);
			} else { SCircle(h.s, hot ? 6 : 5, c); SCircle(h.s, 2, c); }
			if (armed(h)) SCircle(h.s, 9, Color.White);
			string label = h.kind switch {
				5 => h.i >= 0 ? $"Breech face {h.i + 2}" : "Breech face",
				6 => h.i >= 0 ? $"Muzzle {h.i + 2}" : "Muzzle",
				17 => "Rear sight", 18 => "Front sight",
				19 => $"Nipple ({muzzle.capFor(D)} caps)",
				14 => $"Holds open here ({sim.holdPoint(br):0.#} mm)",
				15 => $"Sear holds here ({sim.searPoint(br):0.#} mm)",
				8 => h.v == 0 ? "Feeds from here (top round)" : null,
				_ => null,
			};
			if (label != null) Label(h.s, label, c);
			if ((h.kind == 14 || h.kind == 15) && br.hasFace && Project(Space.FromDesign(br.face.x, br.face.y, PointZ(h.kind, -1)), out var fs)) SDashed(fs, h.s, c);
		}
		if (D.sights.on && Project(Space.FromDesign(D.sights.rear.x, D.sights.rear.y, D.sights.z), out var rs) && Project(Space.FromDesign(D.sights.front.x, D.sights.front.y, D.sights.z), out var fsg)) {
			SLine(rs, fsg, HGreen);
			var back = rs + (rs - fsg) * 0.6f;   // (dashed on toward the eye)
			SDashed(rs, back, HGreen.WithAlpha(0.6f));
		}
		if (PartSel && D.bodies[sel].magazine) {   // the round path, as a line through its dots
			var d = D.bodies[sel];
			var rp = d.roundPath.Count >= 2 ? d.roundPath : autoRoundPath(d, br.cart);
			double z = PointZ(8, sel);
			for (int k = 0; k + 1 < rp.Count; k++)
				if (Project(Space.FromDesign(rp[k].x, rp[k].y, z), out var a) && Project(Space.FromDesign(rp[k + 1].x, rp[k + 1].y, z), out var b)) SDashed(a, b, HWell, 4);
			if (rp.Count >= 2 && d.roundPath.Count < 2 && Project(Space.FromDesign(rp[^1].x, rp[^1].y, z), out var e)) Label(e, "Rounds lie this way", HWell);
			foreach (var j in D.joints) {
				if (j.type != "magwell" || j.a != d.id || j.path.Count < 2) continue;
				double zw = FrontZ(sel) + 0.15;
				if (Project(Space.FromDesign(j.path[0].x, j.path[0].y, zw), out var st)) SText(st + new Vector2(-9, 4), "Seated here", 11, HWell, TextFlag.Right | TextFlag.Top);
				if (Project(Space.FromDesign(j.path[^1].x, j.path[^1].y, zw), out var ex)) Label(ex, "Magazine well exit", HWell);
			}
		}
		if (dragKind == 0) {   // what a joint's dot does, under the mouse
			int ji = PickJoint(m, out int kind, out _);
			if (ji >= 0) {
				var j = D.joints[ji];
				string more = j.more.Count > 0 ? " + " + string.Join(" + ", j.more.Select(NameOf)) : "";
				string t = j.type switch {
					"pin" => $"Pin: {NameOf(j.a)} turns on {NameOf(j.b)}{more}",
					"track" => kind == 2 ? $"Slot in {NameOf(j.b)}: {NameOf(j.a)} slides along it. Drag to reshape" : $"Track: {NameOf(j.a)} slides in {NameOf(j.b)} (click to pick it: move or turn the whole slot)",
					"spring" => $"Spring: {NameOf(j.a)} to {NameOf(j.b)}",
					"cam" => $"Cam: {NameOf(j.b)} turns {NameOf(j.a)}",
					"latch" => $"Latch: {NameOf(j.a)} to {NameOf(j.b)}",
					"magwell" => $"Magazine well: {NameOf(j.a)} goes in here",
					_ => null,
				};
				if (t != null) SText(m + new Vector2(16, 14), t, 12, HYellow);
			}
			var hh = HandleAt(m, k => k == 20 || k == 21);
			if (hh != null) SText(m + new Vector2(16, 30), hh.Value.kind == 20 ? "Drag: move the whole track" : "Drag: turn the track about its middle (Shift: 15 degree steps)", 12, HYellow);
		}
	}

	void DrawGuides(Vector2 m) {
		var D = doc.design;
		var gc = HGuide;
		if (dragKind == 3 && (moveGuide.x || moveGuide.y) && PartSel) {
			double z = D.bodies[sel].z + D.bodies[sel].thick / 2;
			if (moveGuide.x && Project(Space.FromDesign(moveGuide.gx, moveGuide.y0 - 10, z), out var a) && Project(Space.FromDesign(moveGuide.gx, moveGuide.y1 + 10, z), out var b)) SDashed(a, b, gc);
			if (moveGuide.y && Project(Space.FromDesign(moveGuide.x0 - 10, moveGuide.gy, z), out var c) && Project(Space.FromDesign(moveGuide.x1 + 10, moveGuide.gy, z), out var e)) SDashed(c, e, gc);
		}
		if (dragKind == 9 && (cornerGuide.x || cornerGuide.y) && Project(Space.FromDesign(cornerGuide.at.x, cornerGuide.at.y, cornerGuide.z), out var at)) {
			if (cornerGuide.x && Project(Space.FromDesign(cornerGuide.gx.x, cornerGuide.gx.y, cornerGuide.z), out var gx)) SDashed(gx, at, gc);
			if (cornerGuide.y && Project(Space.FromDesign(cornerGuide.gy.x, cornerGuide.gy.y, cornerGuide.z), out var gy)) SDashed(gy, at, gc);
		}
		if (dragKind == 9 && (dragH.kind == 0 || dragH.kind == 7) && selVs.Count == 1 && PartSel) {   // one corner: its two edges' lengths and angles
			var d = D.bodies[sel];
			int n = d.pts.Count, v = selVs[0];
			if (v < n && n >= 3) {
				double z = FrontZ(sel);
				foreach (int o in new[] { (v + n - 1) % n, (v + 1) % n }) {
					V2 a = d.pts[v], b = d.pts[o];
					double len = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y)), ang = Math.Atan2(-(b.y - a.y), b.x - a.x) * 180 / Math.PI;
					if (Project(LeanW(sel, (a.x + b.x) / 2, (a.y + b.y) / 2, z), out var s)) SText(s + new Vector2(6, 4), $"{len:0.##} mm  {ang:0.#}°", 11, gc);
				}
			}
		}
		if (jointSnap.on && Project(Space.FromDesign(jointSnap.at.x, jointSnap.at.y, jointSnap.z), out var js)) { SCircle(js, 8, gc); SText(js + new Vector2(10, 6), "On " + jointSnap.what, 12, gc); }
		if (axisLock == 1 || axisLock == 2) {   // the line an axis key keeps it on, right across the screen
			V2 p0 = dragKind == 6 ? jDragStart : dragKind == 9 && (dragH.kind == 0 || dragH.kind == 7) && selVs.Count > 0 && selVs[0] < dragOrig.Count ? dragOrig[selVs[0]] : dragKind == 9 ? hp0 : moveFrom;
			double z = dragKind == 6 ? jDragZ : dragKind == 9 ? dragPlaneZ : moveZ;
			V2 dir = axisLock == 1 ? new V2(1, 0) : new V2(0, 1);
			if (Project(Space.FromDesign(p0.x - dir.x * 2000, p0.y - dir.y * 2000, z), out var a) && Project(Space.FromDesign(p0.x + dir.x * 2000, p0.y + dir.y * 2000, z), out var b))
				SLine(a, b, axisLock == 1 ? Color.FromBytes(240, 90, 90) : Color.FromBytes(110, 220, 110));
		}
		if (dragKind == 3 || dragKind == 6 || dragKind == 9) {
			string hint = axisLock == 1 ? "Along only (X again: free)" : axisLock == 2 ? "Up and down only (Y again: free)" : axisLock == 3 ? "In depth: move the mouse up and down (Z again: back)"
				: dragKind == 3 ? "X or Y: keep to one axis   Z: in depth   Shift: in a straight line   Alt: no snapping   or type a distance"
				: "X or Y: keep to one axis   Shift: in a straight line   Alt: no snapping";
			SText(m + new Vector2(16, 34), hint, 11, Color.FromBytes(200, 205, 215));
		}
	}

	// each edge's length at its middle, just outside the part, and its thickness by the top corner (sizelabels.cpp)
	void DrawSizeLabels() {
		if (!sizeLabels || !PartSel || dragKind != 0 || push != null) return;
		var D = doc.design;
		var d = D.bodies[sel];
		if (!partShown(D, d) || d.pts.Count < 2) return;
		double zN = d.z + Math.Max(0.5, d.thick) / 2;
		int n = d.pts.Count;
		var sp = new Vector2[n];
		Vector2 mid = Vector2.Zero;
		for (int v = 0; v < n; v++) { if (!Project(LeanW(sel, d.pts[v].x, d.pts[v].y, zN), out sp[v])) return; mid += sp[v]; }
		mid = mid * (1f / n);
		var placed = new List<Vector2>();
		bool closed = n > 2;
		for (int e = 0; e < (closed ? n : 1); e++) {
			int f = (e + 1) % n;
			double len = Math.Sqrt((d.pts[f].x - d.pts[e].x) * (d.pts[f].x - d.pts[e].x) + (d.pts[f].y - d.pts[e].y) * (d.pts[f].y - d.pts[e].y));
			if (len < 0.05) continue;
			var a = sp[e]; var b = sp[f];
			var sd = b - a;
			float sl = sd.Length;
			if (sl < 46) continue;   // (too short on screen to carry a number)
			var mm = (a + b) * 0.5f;
			var nn = new Vector2(-sd.y / sl, sd.x / sl);
			if ((mm.x - mid.x) * nn.x + (mm.y - mid.y) * nn.y < 0) nn = -nn;   // (outward)
			var at = new Vector2(mm.x + nn.x * 15, mm.y + nn.y * 13);
			bool clash = false;
			foreach (var q in placed) clash |= MathF.Abs(q.x - at.x) < 54 && MathF.Abs(q.y - at.y) < 16;
			if (clash) continue;
			placed.Add(at);
			SText(at, $"{len:0.##}", 12, SInk, TextFlag.Center);
		}
		if (!d.round) {
			double x1 = -1e9, y0 = 1e9;
			foreach (var p in d.pts) { x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); }
			if (Project(LeanW(sel, x1, y0, zN), out var c)) SText(c + new Vector2(34, -20), $"Thick {d.thick:0.##}", 12, SThickInk, TextFlag.Center);
		}
	}

	void DrawHoverName(Vector2 m) {   // the part under the mouse, named (Move, nothing held)
		if (tool != Tool.Move || dragKind != 0 || hover < 0 || hover >= doc.design.bodies.Count || hover == sel) return;
		if (HandleAt(m, k => true) != null) return;
		SText(m + new Vector2(16, -4), PartName(hover), 12, Color.FromBytes(225, 228, 235));
	}
}
