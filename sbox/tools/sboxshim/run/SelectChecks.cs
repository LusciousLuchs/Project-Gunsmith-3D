// The Move tool's picking (Workshop.Select.cs), worked with a pretend mouse, keyboard and camera on the blowback
// example: a click picks the part under the mouse (again: the one behind), a drag moves it (Alt: off the grid snapping,
// X: along only, a typed distance, and after it a typed number made exact), Shift-click and a box pick several and they
// move, copy, delete and paste together; Points, Edges and Faces pick the selected part's corners (a box, a drag, a
// double-click for a new one, the arrows), edges (a drag, Ctrl-drag pulls out a step) and faces (a box over a block's
// sides, then one drag pushes them all out); the breech face, hold-open point, sights and a track's middle and turn
// ring drag; the history names each step.
using System;
using System.Collections.Generic;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V3 = global::Vector3;
using V2s = global::Vector2;

static partial class Run {
	static partial void SelectChecks() {
		var w = new Workshop { doc = new Doc() };
		w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
		var cam = new OrthoCam(0, 0);
		w.projectOverride = cam.ProjF;
		w.rayOverride = cam.RayAt;
		w.mode = Mode.Build;
		w.doc.Replace(loadPreset("blowback"), "");
		Design D() => w.doc.design;
		var keys = Sandbox.Input.Keyboard.HeldKeys;
		var pressed = Sandbox.Input.Keyboard.PressedKeys;
		void Frame() { w.view.Update(D(), w.doc.version, false, null, true, w.sel, -1, null); }
		void Hold(params string[] k) { keys.Clear(); foreach (var x in k) keys.Add(x); }
		void Type(string s) {   // each key pressed for one frame
			foreach (char ch in s) {
				pressed.Clear();
				pressed.Add(ch == '.' ? "period" : ch == '-' ? "minus" : ch == '\n' ? "enter" : ch.ToString());
				w.Keys();
			}
			pressed.Clear();
		}
		void Click(V2s at) { Sandbox.Time.Now += 1; Frame(); Mouse.Position = at; w.Hover(); w.ViewPressed(0); w.MouseWork(); w.ViewReleased(0); }
		void DragS(V2s from, V2s to, Action during = null) { Sandbox.Time.Now += 1; Frame(); Drag(w, from, to, during); }
		V2s ScrD(double x, double y, double z) => Scr(cam, Space.FromDesign(x, y, z));
		// a spot on the screen where part i is the first thing under the mouse (and, wanted, something behind it)
		V2s? SpotOn(int i, bool behind = false) {
			Frame();
			var b = D().bodies[i];
			double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
			foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
			for (int a = 1; a < 24; a++) for (int c = 1; c < 12; c++) {
				var s = ScrD(x0 + (x1 - x0) * a / 24, y0 + (y1 - y0) * c / 12, b.z);
				var hits = w.view.PickAll(cam.RayAt(s), q => q.tmpl >= 0);
				if (hits.Count > 0 && hits[0].s.tmpl == i && (!behind || hits.Count > 1)) return s;
			}
			return null;
		}
		V2 Mid(int i) => centroidOf(D().bodies[i]);

		int slide = D().bodies.FindIndex(b => b.name.StartsWith("Slide"));
		if (slide < 0) slide = 1;
		w.SetTool(Tool.Move);
		w.SetSelMode(0);
		Hold();

		// ---- 1. a click picks the part under the mouse; a drag moves it, one undo step, named in the history
		// the slide's middle: the first part under it there (its near wall), with more behind
		Frame();
		V2s? spot = ScrD(Mid(slide).x, Mid(slide).y, 0);
		var under0 = w.view.PickAll(cam.RayAt(spot.Value), q => q.tmpl >= 0);
		CHECK(under0.Count >= 2, $"parts under the slide's middle: {string.Join(", ", under0.Select(x => D().bodies[x.s.tmpl].name))}");
		if (under0.Count < 2) return;
		slide = under0[0].s.tmpl;
		Click(spot.Value);
		CHECK(w.sel == slide, $"Part: a click on the slide picks it ({w.PartName(w.sel)})");
		Click(spot.Value);
		var behindHits = w.view.PickAll(cam.RayAt(spot.Value), q => q.tmpl >= 0);
		CHECK(w.sel == behindHits[1].s.tmpl, $"...a second click on it picks the part behind it ({w.PartName(w.sel)})");
		Click(spot.Value);   // (round again: the slide or the next one)
		Click(spot.Value);
		w.SelectPart(slide);
		var piece = w.doc.Piece(slide);
		var before = piece.Select(Mid).ToList();
		var mid0 = Mid(slide);
		int hist0 = w.doc.HistLabels.Count;
		Hold("alt");
		DragS(spot.Value, spot.Value + new V2s(100, 0));
		Hold();
		bool movedAll = true;
		for (int k = 0; k < piece.Count; k++) {
			bool ok = Near(Mid(piece[k]).x - before[k].x, 10, 1e-3) && Near(Mid(piece[k]).y - before[k].y, 0, 1e-3);   // (Alt: free, read through the mouse: to a thousandth)
			if (!ok) Console.WriteLine($"   {D().bodies[piece[k]].name}: {Mid(piece[k]).x - before[k].x:0.####}, {Mid(piece[k]).y - before[k].y:0.####}");
			movedAll &= ok;
		}
		CHECK(movedAll && w.sel == slide, $"a drag 100 px right (Alt: no snapping) moves the slide and its {piece.Count - 1} welded parts 10 mm");
		CHECK(w.doc.HistLabels.Count == hist0 + 1 && w.doc.HistLabels[^1].StartsWith("Moved"), $"...one step in the history: \"{(w.doc.HistLabels.Count > 0 ? w.doc.HistLabels[^1] : "")}\"");
		// typed after it: made exactly 12.5 the same way, still one step
		Type("12.5\n");
		CHECK(Near(Mid(slide).x - mid0.x, 12.5, 1e-6) && w.doc.HistLabels.Count == hist0 + 1, $"...then 12.5 typed and Enter: moved exactly {Mid(slide).x - mid0.x:0.###} mm, still one step");
		w.Undo();
		CHECK(Near(Mid(slide).x, mid0.x, 1e-9), "...one undo puts it back");
		// typed while dragging, and X keeps it level
		w.SelectPart(slide);
		DragS(spot.Value, spot.Value + new V2s(40, 0), () => { Type("7"); w.MouseWork(); });
		CHECK(Near(Mid(slide).x - mid0.x, 7, 1e-6), $"7 typed while dragging: moved exactly {Mid(slide).x - mid0.x:0.###} mm");
		w.Undo(); w.SelectPart(slide);
		Hold("alt");
		Sandbox.Time.Now += 1; Frame();
		Mouse.Position = spot.Value; w.Hover(); w.ViewPressed(0);
		Mouse.Position = spot.Value + new V2s(10, 0); w.MouseWork();
		pressed.Add("x"); w.Keys(); pressed.Clear();
		for (int k = 1; k <= 4; k++) { Mouse.Position = spot.Value + new V2s(10 + 15 * k, 25 * k); w.MouseWork(); }
		w.ViewReleased(0);
		Hold();
		CHECK(Near(Mid(slide).y, mid0.y, 1e-9) && Near(Mid(slide).x - mid0.x, 7, 1e-3), $"X while dragging diagonally: only along ({Mid(slide).x - mid0.x:0.##} mm along, {Mid(slide).y - mid0.y:0.##} up)");
		w.Undo();

		// snapping: a block 0.2 mm off lining up with another's left edge snaps onto it (Alt: free)
		var blk = Building.Block(D(), new V2(300, -100), new V2(340, -80), 0);
		var blk2 = Building.Block(D(), new V2(300.2, -75), new V2(330, -55), 0);
		D().bodies.Add(blk); D().bodies.Add(blk2);
		w.doc.Commit();
		int bi = D().bodyIndex(blk.id), bi2 = D().bodyIndex(blk2.id);
		w.SelectPart(bi2);
		var snapped = w.SnapMove(new V2(0, 0), new List<int> { bi2 }, new V2(0, 0));
		CHECK(Near(snapped.x, -0.2, 1e-9), $"moving a block 0.2 mm from another's left edge snaps it on ({snapped.x:0.###} mm)");

		// ---- 2. several parts: Shift-click adds one; a drag moves both; copies, deletes and pastes together
		var s1 = SpotOn(bi).Value; var s2 = SpotOn(bi2).Value;
		Click(s1);
		Hold("shift"); Click(s2); Hold();
		CHECK(w.PickedParts().Count == 2, $"Shift-click picks a second part ({w.PickedParts().Count} picked)");
		var m1 = Mid(bi); var m2 = Mid(bi2);
		Hold("alt"); DragS(s1, s1 + new V2s(0, 50)); Hold();
		CHECK(Near(Mid(bi).y - m1.y, 5, 1e-3) && Near(Mid(bi2).y - m2.y, 5, 1e-3), "...dragging one moves both 5 mm");
		int n0 = D().bodies.Count;
		pressed.Add("d"); Hold("ctrl"); w.Keys(); pressed.Clear(); Hold();
		CHECK(D().bodies.Count == n0 + 2 && w.PickedParts().Count == 2, $"Ctrl+D copies both ({D().bodies.Count - n0} new parts, picked)");
		pressed.Add("del"); w.Keys(); pressed.Clear();
		CHECK(D().bodies.Count == n0, "Delete takes both copies away");
		w.SelectPart(D().bodyIndex(blk.id));
		w.CopySelection();
		pressed.Add("v"); Hold("ctrl"); w.Keys(); pressed.Clear(); Hold();
		var pasted = D().bodies[w.sel];
		CHECK(D().bodies.Count == n0 + 1 && pasted.id != blk.id && Near(centroidOf(pasted).x - Mid(D().bodyIndex(blk.id)).x, 10, 1e-6) && pasted.name.EndsWith("(2)"),
			$"Ctrl+C then Ctrl+V: a copy 10 mm along, a new id, named \"{pasted.name}\"; the system clipboard has it ({(Sandbox.UI.Clipboard.Last ?? "").Contains("gunsmithPiece")})");
		w.Undo();
		// a box over the gun picks every part whose middle is inside
		w.SelectPart(-1);
		DragS(new V2s(-4000, -4000), new V2s(4000, 4000));
		CHECK(w.PickedParts().Count == D().bodies.Count(b => partPickable(D(), b)), $"a box over everything picks every part ({w.PickedParts().Count})");
		w.SelectPart(-1);

		// ---- 3. Points: corners picked and dragged, a box, a double-click for a new corner, the arrows
		bi = D().bodyIndex(blk.id);
		w.SelectPart(bi);
		w.SetSelMode(1);
		var b0 = D().bodies[bi].Clone();
		double fz = b0.z + b0.thick / 2;
		var c0 = ScrD(b0.pts[1].x, b0.pts[1].y, fz);
		Hold("alt"); DragS(c0, c0 + new V2s(50, 0)); Hold();
		var bb = D().bodies[bi];
		CHECK(Near(bb.pts[1].x - b0.pts[1].x, 5, 1e-6) && Near(bb.pts[0].x, b0.pts[0].x, 1e-9) && w.selVs.SequenceEqual(new[] { 1 }), $"Points: a corner dragged 50 px: it moves 5 mm, the others stay");
		w.Undo(); w.SelectPart(bi); w.SetSelMode(1);
		DragS(ScrD(290, -110, fz), ScrD(350, -70, fz));
		CHECK(w.selVs.Count == 4, $"...a box over the block picks its 4 corners ({w.selVs.Count})");
		c0 = ScrD(b0.pts[0].x, b0.pts[0].y, fz);
		Hold("alt"); DragS(c0, c0 + new V2s(0, 30)); Hold();
		bb = D().bodies[bi];
		CHECK(bb.pts.Zip(b0.pts, (a, b) => Near(a.y - b.y, 3, 1e-6)).All(x => x), "...dragging one moves all four 3 mm");
		w.Undo(); w.SelectPart(bi); w.SetSelMode(1);
		var em = ScrD((b0.pts[0].x + b0.pts[1].x) / 2 + 7, b0.pts[0].y, fz);
		Click(em); Sandbox.Time.Now -= 0.9f; Click(em);   // (two clicks 0.1 s apart)
		CHECK(D().bodies[bi].pts.Count == 5 && w.selVs.Count == 1, $"...a double-click on an edge adds a corner there ({D().bodies[bi].pts.Count} corners)");
		w.Undo(); w.SelectPart(bi); w.SetSelMode(1);
		Click(ScrD(b0.pts[2].x, b0.pts[2].y, fz));
		Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
		var CA = w.CornerArrows;
		var cs = Scr(cam, CA.c);
		var along = Scr(cam, CA.c + CA.ax[0] * CA.len * 0.7f);
		var adir = (along - cs) * (1 / (along - cs).Length);
		Hold("alt"); DragS(along, along + adir * 40); Hold();
		CHECK(Near(D().bodies[bi].pts[2].x - b0.pts[2].x, 4, 1e-6) && Near(D().bodies[bi].pts[2].y, b0.pts[2].y, 1e-9), $"...the picked corner's Along arrow dragged 40 px: {D().bodies[bi].pts[2].x - b0.pts[2].x:0.##} mm along");
		w.Undo();

		// ---- 4. Edges: one dragged, Ctrl-drag pulls out a step
		w.SelectPart(bi); w.SetSelMode(2);
		var e0 = ScrD(b0.pts[1].x, (b0.pts[1].y + b0.pts[2].y) / 2 + 4, fz);   // (along the right edge, off its middle)
		Hold("alt"); DragS(e0, e0 + new V2s(60, 0)); Hold();
		bb = D().bodies[bi];
		CHECK(Near(bb.pts[1].x - b0.pts[1].x, 6, 1e-6) && Near(bb.pts[2].x - b0.pts[2].x, 6, 1e-6) && Near(bb.pts[0].x, b0.pts[0].x, 1e-9), "Edges: the right edge dragged 60 px: both its ends move 6 mm");
		w.Undo(); w.SelectPart(bi); w.SetSelMode(2);
		Hold("alt", "ctrl"); DragS(e0, e0 + new V2s(60, 0)); Hold();
		bb = D().bodies[bi];
		double maxX = bb.pts.Max(p => p.x);
		CHECK(bb.pts.Count == 6 && Near(maxX - b0.pts[1].x, 6, 1e-6) && bb.pts.Count(p => Near(p.x, b0.pts[1].x, 1e-9)) == 2, $"...Ctrl-drag pulls out a new step: {bb.pts.Count} corners, 6 mm out, the old edge kept");
		w.Undo();

		// ---- 5. Faces: a box over the block's sides from a turned camera, one drag pushes them all out
		var cam2 = new OrthoCam(30, 30);
		w.projectOverride = cam2.ProjF; w.rayOverride = cam2.RayAt;
		V2s Scr2(double x, double y, double z) => Scr(cam2, Space.FromDesign(x, y, z));
		w.SelectPart(bi); w.SetSelMode(3);
		var corners = new List<V2s>();
		foreach (var p in b0.pts) foreach (double z in new[] { b0.z - b0.thick / 2, b0.z + b0.thick / 2 }) corners.Add(Scr2(p.x, p.y, z));
		float bx0 = corners.Min(q => q.x) - 15, bx1 = corners.Max(q => q.x) + 15, by0 = corners.Min(q => q.y) - 15, by1 = corners.Max(q => q.y) + 15;
		DragS(new V2s(bx0, by0), new V2s(bx1, by1));
		CHECK(w.selFaces.Count == 4, $"Faces: a box over the block's sides picks them ({w.selFaces.Count} faces)");
		// press on the top face's middle and drag it up the screen along its outward
		var topMid = Space.FromDesign((b0.pts[0].x + b0.pts[1].x) / 2, b0.pts[0].y, b0.z);
		var ts = Scr(cam2, topMid);
		var tout = Scr(cam2, topMid + Space.FromDesign(0, -1, 0) - Space.FromDesign(0, 0, 0)) - ts;
		tout = tout * (1 / tout.Length);
		Frame();
		var under = w.view.PickAll(cam2.RayAt(ts + tout * 2), q => q.tmpl >= 0);
		CHECK(under.Count > 0 && under[0].s.tmpl == bi, "...the top face is under the mouse");
		Hold("alt"); DragS(ts + tout * 2, ts + tout * 2 + tout * 60); Hold();
		bb = D().bodies[bi];
		double gx = bb.pts.Max(p => p.x) - bb.pts.Min(p => p.x) - 40, gy = bb.pts.Max(p => p.y) - bb.pts.Min(p => p.y) - 20;
		CHECK(gx > 1 && Near(gx, gy, 1e-6) && Near(bb.pts.Min(p => p.x), 300 - gx / 2, 1e-6), $"...dragging one pushes all four out together: {gx / 2:0.##} mm each side");
		w.Undo();
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;

		// ---- 6. points: the breech face, the hold-open point, the sights, a track's middle and turn ring
		w.SetSelMode(0); w.SelectPart(-1);
		var br = D().breech;
		if (barrelCount(D()) == 0 && br.on && br.hasFace) {
			var f0 = br.face;
			Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
			var hf = w.handles.FirstOrDefault(h => h.kind == 5);
			Hold("alt"); DragS(hf.s, hf.s + new V2s(20, 0)); Hold();
			CHECK(Near(D().breech.face.x - f0.x, 2, 1e-6) && Near(D().breech.face.y, f0.y, 1e-9), $"the breech face's dot dragged 20 px: 2 mm forward");
			w.Undo();
			D().breech.holdOpen = true; D().breech.holdAt = 20; w.doc.Commit();
			Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
			var hh = w.handles.FirstOrDefault(h => h.kind == 14);
			Hold("alt"); DragS(hh.s, hh.s + new V2s(-30, 0)); Hold();
			CHECK(hh.kind == 14 && Near(D().breech.holdAt, 23, 0.11), $"the hold-open point dragged 30 px back: held open at {D().breech.holdAt:0.#} mm (was 20)");
			w.Undo(); w.Undo();
		}
		autoSights(D()); D().sights.on = true; w.doc.Commit();
		Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
		var fs = w.handles.FirstOrDefault(h => h.kind == 18);
		var fr0 = D().sights.front;
		Hold("alt"); DragS(fs.s, fs.s + new V2s(0, -20)); Hold();
		CHECK(fs.kind == 18 && Near(D().sights.front.y - fr0.y, -2, 1e-6) && Near(D().sights.front.x, fr0.x, 1e-9), "the front sight dragged 20 px up: 2 mm higher");
		CHECK(w.armedKind == 18 && w.PointArrows != null, "...it stays picked, its arrows showing");
		w.Undo(); w.Undo();
		int tj = D().joints.FindIndex(j => j.type == "track" && j.path.Count >= 2);
		if (tj >= 0) {
			w.selJoint = tj; w.SelectPart(-1); w.selJoint = tj;
			Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
			var path0 = D().joints[tj].path.ToList();
			var hm = w.handles.FirstOrDefault(h => h.kind == 20);
			Hold("alt"); DragS(hm.s, hm.s + new V2s(30, 0)); Hold();
			var path1 = D().joints[tj].path;
			CHECK(hm.kind == 20 && path1.Zip(path0, (a, b) => Near(a.x - b.x, 3, 1e-6) && Near(a.y, b.y, 1e-9)).All(x => x), "a picked track's middle square dragged 30 px: the whole slot moves 3 mm");
			w.Undo();
			w.selJoint = tj;
			Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
			var hr = w.handles.FirstOrDefault(h => h.kind == 21);
			var hmid = w.handles.FirstOrDefault(h => h.kind == 20);
			var rad = hr.s - hmid.s;
			var tang = new V2s(-rad.y, rad.x) * (1 / rad.Length);
			DragS(hr.s, hr.s + tang * 25);
			var p0 = D().joints[tj].path;
			double ang = Math.Atan2(p0[^1].y - p0[0].y, p0[^1].x - p0[0].x) * 180 / Math.PI, ang0 = Math.Atan2(path0[^1].y - path0[0].y, path0[^1].x - path0[0].x) * 180 / Math.PI;
			double len0 = Math.Sqrt(Math.Pow(path0[^1].x - path0[0].x, 2) + Math.Pow(path0[^1].y - path0[0].y, 2)), len1 = Math.Sqrt(Math.Pow(p0[^1].x - p0[0].x, 2) + Math.Pow(p0[^1].y - p0[0].y, 2));
			CHECK(hr.kind == 21 && Math.Abs(ang - ang0) > 4 && Near(len1, len0, 1e-6) && Math.Abs(Math.IEEERemainder(ang, 5)) < 1e-6, $"...its turn ring dragged round: turned from {-ang0:0.#} to {-ang:0.#} degrees (5 degree steps), the same length");
			w.Undo();
		}
		w.selJoint = -1;
	}
}
