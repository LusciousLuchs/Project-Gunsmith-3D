// The designer's other tools (Workshop.Draft.cs, Carve.cs, MeshTool.cs, Engrave.cs, PushExtras.cs, ToolPanels.cs),
// worked with a pretend mouse, keyboard and camera beside the blowback example: an outline clicked in makes a part
// with those corners; the knife cuts a block in two; a mirror copy is a live mirror; a rail is welded and slotted;
// Measure snaps to a corner; the breech face, a further chamber's face and a round path are clicked in; a push typed
// while dragging and just after is exact (one step); holes of the typed size are cut, turned in 15 degree steps, and
// a cut's dot drags it; G makes a mesh, E pushes a face out (more volume); a side edge splits into 3D vertices; a
// corner dragged on the near face shapes the part in depth; text is engraved and erased; an attachment point goes
// down; the tool panels answer.
using System;
using System.Collections.Generic;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V3 = global::Vector3;
using V2s = global::Vector2;

static partial class Run {
	static partial void ToolChecks() {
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
		void Type(string s) {
			foreach (char ch in s) {
				pressed.Clear();
				pressed.Add(ch == '.' ? "period" : ch == '-' ? "minus" : ch == '\n' ? "enter" : ch.ToString());
				w.Keys();
			}
			pressed.Clear();
		}
		void Click(V2s at) { Sandbox.Time.Now += 1; Frame(); Mouse.Position = at; w.Hover(); w.ViewPressed(0); w.MouseWork(); w.ViewReleased(0); }
		void DragS(V2s from, V2s to, Action during = null) { Sandbox.Time.Now += 1; Frame(); Drag(w, from, to, during); }
		V2s S(double x, double y) => new V2s((float)(600 + 10 * x), (float)(400 + 10 * y));   // the side view: 10 px a mm
		BodyDef AddBlock(double x0, double y0, double x1, double y1) {
			var b = Building.Block(D(), new V2(x0, y0), new V2(x1, y1), 0);
			D().bodies.Add(b); w.doc.Commit();
			return D().bodies[D().bodyIndex(b.id)];
		}
		int Idx(BodyDef b) => D().bodyIndex(b.id);
		bool Same(V2 a, double x, double y) => Near(a.x, x, 1e-6) && Near(a.y, y, 1e-6);
		Hold();

		// ---- 1. Outline: four clicks, then the first corner again, make a part with those corners
		w.SelectPart(-1);
		w.SetTool(Tool.Outline);
		int n0 = D().bodies.Count;
		foreach (var (x, y) in new[] { (400.0, -100.0), (440.0, -100.0), (440.0, -80.0), (400.0, -80.0) }) Click(S(x, y));
		Click(S(400.2, -100.1));   // (within 10 px of the first corner: closes it)
		var ol = D().bodies.Count == n0 + 1 ? D().bodies[^1] : null;
		CHECK(ol != null && ol.pts.Count == 4 && Same(ol.pts[0], 400, -100) && Same(ol.pts[1], 440, -100) && Same(ol.pts[2], 440, -80) && Same(ol.pts[3], 400, -80)
		      && w.tool == Tool.Move && w.sel == D().bodies.Count - 1,
		      $"Outline: 4 clicks and the first again make a part with those corners ({ol?.pts.Count} corners, \"{w.doc.HistLabels.LastOrDefault()}\")");
		// Enter closes one too
		w.SetTool(Tool.Outline);
		foreach (var (x, y) in new[] { (460.0, -100.0), (480.0, -100.0), (470.0, -85.0) }) Click(S(x, y));
		Type("\n");
		CHECK(D().bodies.Count == n0 + 2 && D().bodies[^1].pts.Count == 3, $"...three clicks and Enter: a triangle ({D().bodies[^1].pts.Count} corners)");

		// ---- 2. the knife cuts a selected block in two along the line
		var kb = AddBlock(300, -100, 340, -80);
		w.SelectPart(Idx(kb));
		w.SetTool(Tool.Knife);
		n0 = D().bodies.Count;
		double area0 = Math.Abs(sim.polyArea(kb.pts));
		DragS(S(320, -110), S(320, -70));
		var pieces = new List<BodyDef> { D().bodies[n0 - 1], D().bodies[^1] };   // (the first piece keeps its place; "Part n" names number on)
		double areaSum = pieces.Sum(b => Math.Abs(sim.polyArea(b.pts)));
		CHECK(D().bodies.Count == n0 + 1 && pieces.Count == 2 && Near(areaSum, area0, 1e-6) && pieces.All(b => Near(Math.Abs(sim.polyArea(b.pts)), area0 / 2, 1e-6)),
		      $"Knife: the 40 x 20 block cut down the middle into {pieces.Count} parts of {string.Join(" + ", pieces.Select(b => Math.Abs(sim.polyArea(b.pts)).ToString("0.#")))} mm2 (was {area0:0.#})");
		w.Undo();
		CHECK(D().bodies.Count == n0, "...one undo puts it back whole");

		// ---- 3. Mirror: a live mirrored copy across a level line
		kb = D().bodies[n0 - 1];
		w.SelectPart(Idx(kb));
		w.SetTool(Tool.Mirror);
		DragS(S(290, -70), S(350, -70));
		var mc = D().bodies[^1];
		bool reflected = mc.pts.Count == kb.pts.Count && mc.pts.All(p => kb.pts.Any(q => Near(p.x, q.x, 1e-6) && Near(p.y, -140 - q.y, 1e-6)));
		CHECK(D().bodies.Count == n0 + 1 && mc.name.EndsWith("(mirror)") && !empty(kb.mirror) && mc.mirror == kb.mirror && mc.mirrorKind == "line" && reflected,
		      $"Mirror: a copy reflected across y = -70, tagged as a live pair ({mc.name})");
		// edit the original: the copy follows
		kb.pts[0] = new V2(kb.pts[0].x - 5, kb.pts[0].y);
		syncMirrors(D(), null, D().bodies.IndexOf(kb));
		CHECK(mc.pts.Any(p => Near(p.x, kb.pts[0].x, 1e-6) && Near(p.y, -140 - kb.pts[0].y, 1e-6)), "...a corner of the original moved 5 mm: the copy's moves with it");
		w.doc.Commit();

		// ---- 4. Rail: dragged along a block's top, welded to it, slotted to the standard
		var rb = AddBlock(300, -140, 380, -120);
		w.SelectPart(-1);
		w.SetTool(Tool.Rail);
		DragS(S(305, -140), S(375, -140));
		var rail = D().bodies[^1];
		CHECK(rail.rail.on && rail.rail.@base == rb.id && !empty(rail.weld) && rail.weld == D().bodies[Idx(rb)].weld && mounts.railSlots(rail).Count == mounts.railSlotCount(70) && mounts.railSlots(rail).Count > 0,
		      $"Rail: a 70 mm Picatinny rail welded to the block under it, {mounts.railSlots(rail).Count} slots ({rail.name})");

		// ---- 5. Measure snaps to a corner
		w.SetTool(Tool.Measure);
		DragS(S(300.3, -140.2), S(340, -100));
		CHECK(w.measured && Same(w.measureA, 300, -140) && Same(w.measureB, 340, -100), $"Measure: from 0.3 mm off a corner it snaps onto it ({w.measureA.x:0.##}, {w.measureA.y:0.##}) to ({w.measureB.x:0.##}, {w.measureB.y:0.##})");
		CHECK(ToolPanels.FracInch(25.4 * 1.375) == "1 3/8\"" && ToolPanels.FracInch(8) == "~5/16\"", $"...inches as 32nds: {ToolPanels.FracInch(25.4 * 1.375)}, {ToolPanels.FracInch(8)}");
		w.SetTool(Tool.Move);

		// ---- 6. the breech face, a further chamber's face and a magazine's round path, clicked in
		if (barrelCount(D()) == 0) {
			w.PlaceTool(Tool.Face);
			Click(S(310.5, -60));
			CHECK(Same(D().breech.face, 310.5, -60) && D().breech.hasFace && w.tool == Tool.Move, $"Place breech face: a click puts it there ({D().breech.face.x}, {D().breech.face.y})");
			w.Undo();
			D().breech.more.Add(new ChamberDef()); w.doc.Commit();
			w.PlaceTool(Tool.Muzzle, 0);
			Click(S(420, -61));
			CHECK(Same(D().breech.more[0].muzzle, 420, -61) && D().breech.more[0].hasMuzzle && !Same(D().breech.muzzle, 420, -61), "...a further chamber's muzzle goes on that chamber");
			w.Undo(); w.Undo();
		}
		var mag = D().bodies[Idx(rb)];
		mag.magazine = true; w.doc.Commit();
		var op = new OperationPanel(w);
		w.SelectPart(-1);
		w.PlaceTool(Tool.RoundPath);
		w.SelectPart(Idx(mag));
		foreach (var (x, y) in new[] { (310.0, -135.0), (330.0, -130.0), (350.0, -125.0) }) Click(S(x, y));
		Type("\n");
		mag = D().bodies[Idx(rb)];
		CHECK(mag.roundPath.Count == 3 && Same(mag.roundPath[0], 310, -135) && Same(mag.roundPath[2], 350, -125), $"Round path: three clicks and Enter ({mag.roundPath.Count} points)");
		mag.magazine = false; mag.roundPath.Clear(); w.doc.Commit();

		// ---- 7. Push/pull: a number typed while dragging is exact; typed just after, it's redone exactly in the same step
		var pb = AddBlock(300, -40, 340, -20);
		w.SelectPart(Idx(pb));
		w.SetTool(Tool.Push);
		double t0 = pb.thick, z0 = pb.z;
		int h0 = w.doc.HistLabels.Count;
		DragS(S(320, -30), S(320, -40), () => { Type("12"); w.MouseWork(); });
		pb = D().bodies[Idx(pb)];
		CHECK(Near(pb.thick - t0, 12, 1e-6) && w.doc.HistLabels.Count == h0 + 1, $"Push: 12 typed while pushing the near face: {pb.thick - t0:0.###} mm thicker, one step");
		Type("5\n");
		pb = D().bodies[Idx(pb)];
		CHECK(Near(pb.thick - t0, 5, 1e-6) && w.doc.HistLabels.Count == h0 + 1, $"...then 5 and Enter: made exactly {pb.thick - t0:0.###} mm, still one step");
		w.Undo();
		pb = D().bodies[Idx(pb)];
		CHECK(Near(pb.thick, t0, 1e-9) && Near(pb.z, z0, 1e-9), "...one undo puts it back");

		// ---- 8. depth corners: a near-face corner dragged shapes the part in depth (the far face stays)
		w.SelectPart(Idx(pb));
		w.SetTool(Tool.Push);
		Hold("alt");
		DragS(S(300, -40), S(303, -40));
		Hold();
		pb = D().bodies[Idx(pb)];
		var Nr = new List<P3d>(); var Fr = new List<P3d>();
		depthRings(pb, Nr, Fr);
		bool nearMoved = Nr.Any(p => Near(p.x, 297, 1e-6) || Near(p.x, 303, 1e-6)), farKept = Fr.All(p => Near(p.x, 300, 1e-6) || Near(p.x, 340, 1e-6));
		CHECK(depthShaped(pb) && nearMoved && farKept, $"Push/pull: a front corner dragged 3 mm shapes the block in depth (near ring moved, far ring kept): \"{w.doc.HistLabels.LastOrDefault()}\"");
		w.Undo();

		// ---- 9. Holes: the typed size, the two-click turn, Enter as it is; a cut's dot drags it
		var hb = AddBlock(300, -10, 360, 20);
		w.SelectPart(-1);
		w.SetTool(Tool.Holes);
		w.holeShape = "rect"; w.holeSize = 8; w.holeH = 4; w.holeThrough = true;
		Click(S(315, 5)); Click(S(315, 5));
		Type("\n");
		hb = D().bodies[Idx(hb)];
		var c0 = hb.carves.Count == 1 ? hb.carves[0] : default;
		CHECK(hb.carves.Count == 1 && Near(c0.w, 8, 1e-9) && Near(c0.h, 4, 1e-9) && c0.depth <= 0 && Near(c0.at.x, 315, 1e-6) && Near(c0.at.y, 5, 1e-6) && Near(Math.IEEERemainder(c0.spin, 360), 0, 1e-9),
		      $"Holes: a click, a click and Enter cut the typed 8 x 4 mm rectangle right through at the click ({c0.w} x {c0.h}, \"{w.doc.HistLabels.LastOrDefault()}\")");
		// sized by the mouse: the second click 30 px right and 20 down from the first gives a 6 x 4 mm cut; the turn counts from
		// where that click was (33.7 degrees below level), so a third click 40 degrees above level turns it 73.7: 75 in 15s
		Click(S(340, 5));
		Click(S(343, 7));
		Mouse.Position = S(340, 5) + new V2s((float)(30 * Math.Cos(40 * Math.PI / 180)), (float)(-30 * Math.Sin(40 * Math.PI / 180)));
		Click(Mouse.Position);
		hb = D().bodies[Idx(hb)];
		var c1 = hb.carves.Count == 2 ? hb.carves[1] : default;
		CHECK(hb.carves.Count == 2 && Near(c1.w, 6, 1e-9) && Near(c1.h, 4, 1e-9) && Near(Math.Abs(Math.IEEERemainder(c1.spin, 360)), 75, 1e-9),
		      $"...a click 3 x 2 mm from the first sizes it 6 x 4 mm, the third click 73.7 degrees round from it turns it {c1.spin:0.#} degrees (15 degree steps)");
		// a round one: the second click cuts it at once
		w.holeShape = "circle"; w.holeSize = 5;
		Click(S(325, 15)); Click(S(325, 15));
		hb = D().bodies[Idx(hb)];
		CHECK(hb.carves.Count == 3 && hb.carves[2].shape == "circle" && Near(hb.carves[2].w, 5, 1e-9), $"...a round hole of the typed 5 mm is cut on the second click ({hb.carves.Count} cuts)");
		// the first cut's dot dragged 50 px right: 5 mm along
		w.SelectPart(Idx(hb));
		var at0 = hb.carves[0].at;
		Hold("alt");
		DragS(S(315, 5), S(320, 5));
		Hold();
		hb = D().bodies[Idx(hb)];
		CHECK(Near(hb.carves[0].at.x - at0.x, 5, 1e-3) && Near(hb.carves[0].at.y, at0.y, 1e-3), $"...the first cut's dot dragged 50 px: {hb.carves[0].at.x - at0.x:0.###} mm along (\"{w.doc.HistLabels.LastOrDefault()}\")");
		// the tool panel's numbers are the tool's
		var dp = new DesignPanel(w);
		var root = new Sandbox.UI.Panel();
		var im = new Im();
		void PanelFrame() { im.Begin(root); dp.Draw(im); im.End(); }
		PanelFrame();
		im.Type("#num:Width##tool", "12.5"); PanelFrame();
		CHECK(im.Has("#btn:Round-over##tool4") && Near(w.holeSize, 12.5, 1e-9) || w.holeShape == "circle" && im.Has("#num:Diameter##tool"),
		      $"...the Holes panel shows the shapes and the size ({w.holeShape}, {w.holeSize})");

		// ---- 10. G: the selected block becomes a 3D mesh; E pushes a picked face out: more volume
		var gb = AddBlock(300, 40, 330, 60);
		w.SetTool(Tool.Move);
		w.SelectPart(Idx(gb));
		Type("g");
		gb = D().bodies[Idx(gb)];
		CHECK(w.tool == Tool.Mesh && meshShaped(gb), $"G: the selected block is a 3D mesh now ({gb.mesh.v.Count} corners, {gb.mesh.f.Count} faces)");
		double Vol(MeshDef m) {
			var tri = new List<int>();
			meshTriangles(m, tri);
			double v = 0;
			for (int k = 0; k + 2 < tri.Count; k += 3) {
				var a = m.v[tri[k]]; var b = m.v[tri[k + 1]]; var c = m.v[tri[k + 2]];
				v += (a.x * (b.y * c.z - b.z * c.y) - a.y * (b.x * c.z - b.z * c.x) + a.z * (b.x * c.y - b.y * c.x)) / 6;
			}
			return Math.Abs(v);
		}
		double v0 = Vol(gb.mesh);
		int face = -1; double fx = -1e9;   // the front end's face
		for (int f = 0; f < gb.mesh.f.Count; f++) { var fc = meshFaceCentre(gb.mesh, f); if (fc.x > fx) { fx = fc.x; face = f; } }
		w.meshFaces.Clear(); w.meshFaces.Add(face);
		w.meshSel.Clear(); w.meshSel.AddRange(gb.mesh.f[face].Distinct());
		w.meshExtrude = 5;
		Type("e");
		gb = D().bodies[Idx(gb)];
		double v1 = Vol(gb.mesh), endArea = 20 * gb.thick;
		CHECK(Near(v1 - v0, 5 * endArea, 1e-3 * endArea), $"...the front face pushed out 5 mm (E): {v0:0} -> {v1:0} mm3 (+{v1 - v0:0}, expected +{5 * endArea:0})");
		Type("g");
		CHECK(w.tool == Tool.Move, "...G again: back to Move");

		// ---- 11. a side edge split (Edges, from an angle): the part becomes a mesh with the new corner picked
		var sb = AddBlock(300, 80, 340, 100);
		var cam2 = new OrthoCam(30, 20);
		w.projectOverride = cam2.ProjF; w.rayOverride = cam2.RayAt;
		w.SetTool(Tool.Move); w.SetSelMode(2); w.SelectPart(Idx(sb));
		Frame(); Mouse.Position = new V2s(-5000, -5000); w.Hover(); w.BuildHandles();
		var hs = w.handles.FirstOrDefault(h => h.kind == 16);
		int corners0 = D().bodies[Idx(sb)].pts.Count;
		if (hs.kind == 16) Click(hs.s);
		sb = D().bodies[Idx(sb)];
		CHECK(hs.kind == 16 && meshShaped(sb) && w.tool == Tool.Mesh && w.meshSel.Count == 1 && sb.mesh.v.Count == 2 * corners0 + 1,
		      $"Edges: a side edge's diamond splits it: a mesh of {sb.mesh.v.Count} corners (was {2 * corners0}), the new one picked, in 3D vertices");
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
		w.SetTool(Tool.Move); w.SetSelMode(0);

		// ---- 12. Engrave: text written where clicked, then erased; an attachment point put down
		var eb = AddBlock(300, 120, 360, 140);
		w.SelectPart(-1);
		w.SetTool(Tool.Engrave);
		w.engraveMode = 1; w.engraveText = "AB";
		Click(S(320, 130));   // (the first click picks the part)
		Click(S(320, 130));
		eb = D().bodies[Idx(eb)];
		CHECK(eb.marks.Count == 1 && eb.marks[0].text == "AB" && w.sel == Idx(eb), $"Engrave: a click picks the block, the next writes \"AB\" on it ({eb.marks.Count} marks)");
		w.engraveMode = 2;
		Click(S(320, 130));
		eb = D().bodies[Idx(eb)];
		CHECK(eb.marks.Count == 0, "...Erase: a click on it takes it off");
		w.SetTool(Tool.Mount);
		w.mountType = "Bayonet lug";
		Click(S(340, 125));
		eb = D().bodies[Idx(eb)];
		CHECK(eb.mounts.Count == 1 && eb.mounts[0].type == "Bayonet lug" && Near(eb.mounts[0].at.x, 340, 0.6), $"Mount: a click on the block puts a Bayonet lug point there ({eb.mounts.Count})");
		w.SetTool(Tool.Move);
	}
}
