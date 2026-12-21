// Rounds, files and the parts library (CartDesigner.cs, Workshop.Round3D.cs, FilesPanel.cs, PartsLibrary.cs), worked as
// a player would (Im.Press/Type for the mouse and keys, a pretend camera for the 3D round designer): a round edited in
// the cartridge designer and saved reads back the same, its share code and exported file bring it back, the gun takes
// it in one undo step, the side drawing's corners drag, appear and go; the 3D round designer's handles reshape the round
// and turning it reshapes nothing; Save as writes a second file, the browser renames, copies, deletes and opens (one
// undo step); New makes each kind of design; a saved part goes back in with new ids; each mechanism adds its parts and
// joints in one step.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V3 = global::Vector3;
using V2s = global::Vector2;

static partial class Run {
	// an orthographic camera looking at a point (the round stands far from the gun): 10 pixels a millimetre
	sealed class AtCam {
		public V3 o, f, r, u;
		const float K = 10f * 25.4f;
		public AtCam(V3 at, float yawDeg, float pitchDeg) {   // the workshop camera's angles (s&box's: + pitch looks down)
			o = at;
			float p = pitchDeg * MathF.PI / 180, y = yawDeg * MathF.PI / 180;
			f = new V3(MathF.Cos(p) * MathF.Cos(y), MathF.Cos(p) * MathF.Sin(y), -MathF.Sin(p));
			r = V3.Cross(f, new V3(0, 0, 1)).Normal;
			u = V3.Cross(r, f);
		}
		public V2s? ProjF(V3 w) => new V2s(600 + V3.Dot(w - o, r) * K, 400 - V3.Dot(w - o, u) * K);
		public Ray RayAt(V2s m) => new Ray { Position = o + r * ((m.x - 600) / K) + u * (-(m.y - 400) / K) - f * 1000, Forward = f };
	}

	static partial void FileChecks() {
		setUserCartridgesDir(CartDesign.ROUNDS);   // (as the game does when it starts)
		var w = new Workshop { doc = new Doc() };
		w.mode = Mode.Build;
		w.doc.Replace(loadPreset("blowback"), "");
		Design D() => w.doc.design;
		string CJ(Cartridge c) => cartridgeFileText(c);   // (the round's whole text: equal text, equal round)

		// ---------------------------------------------------------------- the cartridge designer
		var fu = new FilesUi(w);
		var cw = fu.cart;
		var op = new OperationPanel(w);
		var root = new Sandbox.UI.Panel();
		var oim = new Im();
		void OpFrame() { oim.Begin(root); op.Draw(oim); oim.End(); }
		OpFrame();
		oim.Press("#btn:Cartridge designer..."); OpFrame();
		CHECK(CartDesign.show2D && CartDesign.edit.name == D().breech.cart.name, $"the Operation tab's Cartridge designer... opens it on the gun's round ({CartDesign.edit.name})");
		cw.Update(); cw.Update();
		int r0 = cw.preview.rasterised;
		CHECK(r0 == 1 && cw.preview.pixels != null && cw.preview.pw == 872 && cw.preview.ph == 300, $"its side drawing made once for two frames ({r0}, {cw.preview.pw} x {cw.preview.ph})");
		{   // the case's and bullet's colours are in the picture, along the axis
			var px = cw.preview.pixels;
			int brass = 0, copper = 0;
			for (int i = 0; i < px.Length; i += 4) {
				if (px[i] == 217 && px[i + 1] == 164 && px[i + 2] == 65) brass++;
				if (px[i] == 0xC0 && px[i + 1] == 0x6A && px[i + 2] == 0x3A) copper++;
			}
			CHECK(brass > 2000 && copper > 1000, $"the case and the bullet drawn ({brass} brass pixels, {copper} copper)");
		}
		cw.im.Type("#num:caselen", "21.5"); cw.Update();
		cw.im.Type("#num:oal", "31.25"); cw.Update();
		cw.im.Type("#num:velocity", "410"); cw.Update();
		var ed = CartDesign.edit;
		CHECK(Near(ed.caseLen, 21.5) && Near(ed.oal, 31.25) && Near(ed.velocity, 410) && cw.preview.rasterised > r0, $"typed case length, overall length and velocity: {ed.caseLen} / {ed.oal} / {ed.velocity}, drawn again");
		ed.name = "Test round 9x21";
		string want = CJ(ed);
		cw.im.Press("#btn:Save to my cartridges"); cw.Update();
		string file = CartDesign.ROUNDS + "/" + CartDesign.CartFile(ed.name) + ".json";
		CartDesign.ReadAgain();
		var back = CartDesign.Mine().FirstOrDefault(c => c.name == "Test round 9x21");
		if (back != null && CJ(back) != want) Console.WriteLine("   saved:  " + CJ(back) + "\n   edited: " + want);
		CHECK(files.exists(file) && back != null && CJ(back) == want, "Save to my cartridges: Rounds has it, and it reads back exactly as edited");
		CHECK(w.toastText == "Saved Test round 9x21 to your Rounds folder.", "  and says so: " + w.toastText);

		cw.im.Press("#btn:Copy share code"); cw.Update();
		string code = CartDesign.lastCode;
		CHECK(code.StartsWith("GS3D-CART1:") && Sandbox.UI.Clipboard.Last == code, $"Copy share code: {code.Length} characters, on the clipboard");
		CartDesign.edit.caseLen = 12; CartDesign.edit.name = "something else";
		CartDesign.pasted = code;
		cw.im.Press("#btn:Paste a share code"); cw.Update();
		CHECK(CJ(CartDesign.edit) == want && CartDesign.pasted == "", "Paste a share code brings the round back exactly, and empties the box");
		CartDesign.pasted = "not a code";
		cw.im.Press("#btn:Paste a share code"); cw.Update();
		CHECK(CJ(CartDesign.edit) == want && w.toastText == "The box doesn't hold a cartridge share code.", "a box without a share code changes nothing and says so");

		cw.im.Press("#btn:Export file"); cw.Update();
		string ftext = files.read(file);
		var fromFile = new Cartridge();
		CHECK(ftext != null && ftext.Contains("gunsmithCartridge") && cartridgeFromText(ftext, ref fromFile) && CJ(fromFile) == want, "Export file: a cartridge file in Rounds that reads back the same");

		int hist0 = w.doc.HistLabels.Count;
		string cart0 = D().breech.cart.name;
		cw.im.Press("#btn:Use in this design"); cw.Update();
		CHECK(D().breech.cart.name == "Test round 9x21" && Near(D().breech.cart.caseLen, 21.5) && w.doc.HistLabels.Count == hist0 + 1 && w.doc.HistLabels[^1] == "Using Test round 9x21",
			"Use in this design: the gun fires it now, one step in the history");
		w.doc.Undo();
		CHECK(D().breech.cart.name == cart0, "  and Undo puts back " + cart0);

		// a drawn nose: its corners dragged, one added on an edge (double-click), one taken away (right-click)
		var cc = CartDesign.edit;
		cc.nose = "custom";
		double R = cc.bulletDia / 2;
		cc.custom = new List<V2> { new V2(0, R), new V2(7, R), new V2(12, R * 0.5), new V2(14, 0.4) };
		CartPreview.Frame(cc, out _, out float sc, out float px0, out float yc);
		double xb = bulletBase(cc);
		V2s At(V2 q) => new V2s(px0 + (float)(xb + q.x) * sc, yc - (float)q.y * sc);
		var pv = cw.preview;
		bool got = pv.Press(cc, At(cc.custom[2]) + new V2s(3, 0));
		pv.DragTo(cc, At(new V2(10, R * 0.75)));
		pv.dragPt = -1;
		CHECK(got && Math.Abs(cc.custom[2].x - 10) < 0.15 && Math.Abs(cc.custom[2].y - R * 0.75) < 0.15, $"a nose corner dragged to (10, {R * 0.75:0.00}): ({cc.custom[2].x:0.00}, {cc.custom[2].y:0.00})");
		var mid = (At(cc.custom[0]) + At(cc.custom[1])) * 0.5f;
		bool addedOne = pv.DoubleClick(cc, mid);
		CHECK(addedOne && cc.custom.Count == 5 && Math.Abs(cc.custom[1].x - 3.5) < 0.15, $"a double-click on an edge adds a corner there ({cc.custom.Count} corners, the new one {cc.custom[1].x:0.00} mm along)");
		bool gone = pv.RightClick(cc, At(cc.custom[1]));
		bool keepsBase = !pv.RightClick(cc, At(cc.custom[0]));
		CHECK(gone && keepsBase && cc.custom.Count == 4, "a right-click takes a corner away (not the base's)");
		CartDesign.show2D = false; cw.Update();

		// ---------------------------------------------------------------- the 3D round designer
		w.target = new V3(1, 2, 3); w.yaw = 77; w.pitch = 12; w.dist = 33;
		OpFrame();
		oim.Press("#btn:Design it in 3D"); OpFrame();
		CHECK(w.round3d && CartDesign.show3D && CartDesign.edit.name == D().breech.cart.name, "the Operation tab's Design it in 3D opens the round designer on the gun's round");
		CHECK(Math.Abs(w.yaw - 121.5f) < 0.1f && Math.Abs(w.pitch - 18.3f) < 0.1f && (w.target - Workshop.R3_AT).Length < 3, $"  the camera on the round, from its usual angle ({w.yaw:0.0}, {w.pitch:0.0})");
		CartDesign.edit = cartridgePresets()[0].Clone();
		var c9 = CartDesign.edit;
		var hs = Round3D.HandlesOf(c9);
		var names = string.Join(", ", hs.Select(h => h.name));
		CHECK(names == "Rim, Base, Shoulder, Neck, Case mouth, Tip (overall length), Diameter, Nose length" || names.StartsWith("Rim, Base, Shoulder"), "a round's handles: " + names);
		int pieces = Round3D.Pieces(c9, true).Count, whole = Round3D.Pieces(c9, false).Count;
		CHECK(pieces >= 6 && whole == 2, $"cut away: case, bullet and the cut's case wall, powder, jacket and core ({pieces} pieces); whole: {whole}");
		var rocket = cartridgePresets().FirstOrDefault(c => c.rocket() && c.fins > 0);
		if (rocket != null) {
			var rp = Round3D.Pieces(rocket, true);
			var rh = Round3D.HandlesOf(rocket);
			CHECK(rp.Count >= 7 && rh.Any(h => h.name == "Fins (length, span)") && rh.Any(h => h.name == "Motor length"), $"{rocket.name}: {rp.Count} pieces (motor grain, its core, warhead, fill, fuze, fins), handles for its motor and fins");
			var r2 = rocket.Clone();
			var fin = rh.First(h => h.id == 8);
			Round3D.ApplyDrag(r2, 8, fin.x + 5, fin.r + 6);
			CHECK(Math.Abs(r2.finSpanMM() - (rocket.finSpanMM() + 12)) < 0.01, $"  the fins' handle 6 mm out: span {rocket.finSpanMM():0.0} -> {r2.finSpanMM():0.0} mm");
		}

		// side on, a pretend camera at the round: the case mouth dragged 5 mm out, the diameter 0.5 mm wider
		w.Round3DSideOn();
		var cam = new AtCam(Workshop.R3_AT, w.yaw, w.pitch);
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
		int lines0 = DebugOverlaySystem.lines;
		Mouse.Position = new V2s(-5000, -5000);
		w.Round3DUpdate();
		CHECK(DebugOverlaySystem.lines - lines0 >= 5 && w.r3Hot < 0, $"its ruler drawn ({DebugOverlaySystem.lines - lines0} lines), nothing under a mouse far away");
		bool DragHandle(string name, V2s by) {
			int i = w.r3Handles.FindIndex(h => h.name == name);
			if (i < 0 || w.r3Screen[i] is not V2s s) return false;
			Mouse.Position = s;
			w.Round3DUpdate();
			if (w.r3Hot != i) return false;
			w.ViewPressed(0);
			for (int k = 1; k <= 4; k++) { Mouse.Position = s + by * (k / 4f); w.MouseWork(); w.Round3DUpdate(); }
			w.ViewReleased(0);
			w.Round3DUpdate();
			return true;
		}
		double case0 = c9.caseLen, dia0 = c9.bulletDia;
		bool d1 = DragHandle("Case mouth", new V2s(50, 0));
		CHECK(d1 && Math.Abs(CartDesign.edit.caseLen - (case0 + 5)) < 0.05, $"side on: the case mouth dragged 50 px (5 mm): {case0:0.00} -> {CartDesign.edit.caseLen:0.00} mm");
		bool d2 = DragHandle("Diameter", new V2s(0, -2.5f));
		CHECK(d2 && Math.Abs(CartDesign.edit.bulletDia - (dia0 + 0.5)) < 0.02, $"  the bullet's diameter dragged up 0.25 mm: {dia0:0.00} -> {CartDesign.edit.bulletDia:0.00} mm across");
		CHECK(!w.R3Held && w.r3Drag < 0, "  let go: nothing held");

		// looking from above at 40 degrees: the round turns its cut to face the eye, and the base still drags out
		w.yaw = 90; w.pitch = 40;
		cam = new AtCam(Workshop.R3_AT, w.yaw, w.pitch);
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
		Mouse.Position = new V2s(-5000, -5000);
		w.Round3DUpdate();
		CHECK(Math.Abs(w.r3Phi * 180 / MathF.PI + 40) < 0.01, $"from 40 degrees above, the round turned {w.r3Phi * 180 / MathF.PI:0.0} degrees about its axis (its cut toward the eye)");
		double base0 = CartDesign.edit.baseDia;
		bool d3 = DragHandle("Base", new V2s(0, -10));
		CHECK(d3 && Math.Abs(CartDesign.edit.baseDia - (base0 + 2)) < 0.02, $"  the base dragged 1 mm out from the axis: {base0:0.00} -> {CartDesign.edit.baseDia:0.00} across");

		// an empty spot dragged turns the round and reshapes nothing
		string before = CJ(CartDesign.edit);
		float yaw0 = w.yaw;
		Mouse.Position = new V2s(40, 40); w.Round3DUpdate();
		w.ViewPressed(0);
		for (int k = 1; k <= 4; k++) { Mouse.Position = new V2s(40 + 20 * k, 40); w.MouseWork(); }
		w.ViewReleased(0);
		CHECK(Math.Abs(w.yaw - (yaw0 - 80 * 0.008f * 180 / MathF.PI)) < 0.01 && CJ(CartDesign.edit) == before, $"dragging the view turns it ({yaw0:0.0} -> {w.yaw:0.0}), the round unchanged");

		// its panel: Cut away off, then Back to the gun puts the camera back as it was
		fu.round.Update();
		fu.round.im.Press("#chk:Cut away"); fu.round.Update();
		CHECK(!w.r3Cut, "the panel's Cut away tick box: the round whole");
		w.FitView();
		CHECK((w.target - Workshop.R3_AT).Length < 3, "Fit fits the round while the round designer is open");
		fu.round.im.Press("#btn:Back to the gun"); fu.round.Update();
		CHECK(!w.round3d && !CartDesign.show3D && (w.target - new V3(1, 2, 3)).Length < 1e-6f && w.yaw == 77 && w.pitch == 12 && w.dist == 33, "Back to the gun: the round designer closed, the camera where it was");
		w.projectOverride = null; w.rayOverride = null;

		// ---------------------------------------------------------------- saving, the browser, opening, New
		files.remove(Doc.BLUEPRINTS + "/First.json"); files.remove(Doc.BLUEPRINTS + "/Second.json");
		w.doc.Replace(loadPreset("blowback"), "");
		w.doc.Save("First");
		fu.Toggle("saveas"); fu.Frame();
		CHECK(fu.saveAsName == "First" && fu.popIm.Has("#ind:fname"), "Save as... opens with the name it saves as now (" + fu.saveAsName + ")");
		fu.popIm.Type("#ind:fname", "Second"); fu.Frame();
		var d2nd = new Design(); string e2 = null;
		CHECK(files.exists(Doc.BLUEPRINTS + "/First.json") && files.exists(Doc.BLUEPRINTS + "/Second.json") && designFromJson(files.read(Doc.BLUEPRINTS + "/Second.json"), ref d2nd, ref e2)
			&& d2nd.bodies.Count == D().bodies.Count && w.doc.fileName == "Second" && fu.popup == "", "Save as writes a second file (First and Second both there), and saves as Second from now on");

		bool closed = false;
		var bb = new BlueprintBrowser(w, () => closed = true);
		bb.Refresh(); bb.Draw();
		CHECK(bb.Listed(Doc.BLUEPRINTS).Contains("First") && bb.Listed(Doc.BLUEPRINTS).Contains("Second") && bb.infoIm.Has("#btn:Open the guns folder"), $"the browser lists both ({bb.Listed(Doc.BLUEPRINTS).Count} blueprints)");
		bb.listIm.Press("#btn:bp:Blueprints/First"); Sandbox.Time.Now += 1; bb.Draw(); bb.Draw();
		CHECK(bb.picked == "First" && bb.info != null && bb.info.ok && bb.info.parts == D().bodies.Count && bb.info.cart == D().breech.cart.name && bb.info.kg > 0.1 && bb.info.mm > 50,
			$"picked First: {bb.info?.parts} parts, fires {bb.info?.cart}, about {bb.info?.kg:0.00} kg, {bb.info?.mm:0} mm long, held with {bb.info?.held}");
		bb.infoIm.Press("#btn:Rename"); bb.Draw(); bb.Draw();
		bb.infoIm.Type("#ind:bpren", "Renamed one"); bb.Draw();
		CHECK(!files.exists(Doc.BLUEPRINTS + "/First.json") && files.exists(Doc.BLUEPRINTS + "/Renamed one.json") && bb.picked == "Renamed one" && !bb.renaming, "Rename: First is now Renamed one");
		bb.Draw();
		bb.infoIm.Press("#btn:Rename"); bb.Draw(); bb.Draw();
		bb.infoIm.Type("#ind:bpren", "Second"); bb.Draw();
		CHECK(files.exists(Doc.BLUEPRINTS + "/Renamed one.json") && w.toastText == "There's already a blueprint called Second.", "  a name already taken is refused: " + w.toastText);
		bb.infoIm.Press("#btn:Cancel"); bb.Draw();
		bb.infoIm.Press("#btn:Duplicate"); bb.Draw();
		CHECK(files.exists(Doc.BLUEPRINTS + "/Renamed one copy.json") && bb.picked == "Renamed one copy", "Duplicate: Renamed one copy beside it, picked");
		bb.infoIm.Press("#btn:Delete"); bb.Draw(); bb.Draw();
		CHECK(bb.deleting && bb.infoIm.Has("#btn:Delete it") && files.exists(Doc.BLUEPRINTS + "/Renamed one copy.json"), "Delete asks first (Delete it / Keep it)");
		bb.infoIm.Press("#btn:Delete it"); bb.Draw();
		CHECK(!files.exists(Doc.BLUEPRINTS + "/Renamed one copy.json") && bb.picked == "" && w.toastText == "Deleted Renamed one copy.", "  Delete it: the copy's file gone");

		w.doc.Replace(loadPreset("tilting"), "");
		string tilt = designToJson(D());
		bb.listIm.Press("#btn:bp:Blueprints/Second"); Sandbox.Time.Now += 1; bb.Draw();
		bb.infoIm.Press("#btn:Open"); bb.Draw();
		CHECK(closed && w.doc.fileName == "Second" && D().bodies.Count == d2nd.bodies.Count && w.doc.CanUndo && w.doc.HistLabels[^1].StartsWith("Opened "), "Open: Second in the designer, the Open screen closed, one step in the history (" + w.doc.HistLabels[^1] + ")");
		CHECK(w.toastText == "Opened Second. Undo brings back what you had.", "  " + w.toastText);
		w.doc.Undo();
		CHECK(designToJson(D()) == tilt, "  Undo brings back the gun you had");
		closed = false;
		bb.listIm.Press("#btn:bp:Blueprints/Renamed one"); Sandbox.Time.Now += 1; bb.Draw();
		bb.listIm.Press("#btn:bp:Blueprints/Renamed one"); bb.Draw();   // (again at once: a double-click)
		CHECK(closed && w.doc.fileName == "Renamed one", "a double-click on a blueprint opens it");

		w.doc.Replace(loadPreset("blowback"), "");
		int nb = D().bodies.Count;
		fu.Toggle("new"); fu.Frame();
		CHECK(fu.popIm.Has("#btn:A new gun") && fu.popIm.Has("#btn:A new energy weapon") && fu.popIm.Has("#btn:A new railgun") && fu.popIm.Has("#btn:An energy weapon made from this gun"), "New lists a gun, an energy weapon, a railgun and an energy weapon made from this gun");
		fu.popIm.Press("#btn:An energy weapon made from this gun"); fu.Frame();
		CHECK(D().energy.on && D().bodies.Count == nb && w.doc.fileName == "" && fu.popup == "", $"an energy weapon made from the blowback pistol: its {D().bodies.Count} parts, not saved yet");
		w.doc.Undo();
		CHECK(!D().energy.on && D().bodies.Count == nb, "  Undo: the pistol again");
		fu.Toggle("new"); fu.Frame(); fu.popIm.Press("#btn:A new railgun"); fu.Frame();
		bool rail = D().energy.on && D().energy.kind == "rail";
		fu.Toggle("new"); fu.Frame(); fu.popIm.Press("#btn:A new energy weapon"); fu.Frame();
		bool energy = D().energy.on && D().energy.kind != "rail";
		fu.Toggle("new"); fu.Frame(); fu.popIm.Press("#btn:A new gun"); fu.Frame();
		bool gun = !D().energy.on && D().bodies.Count == loadPreset("blank").bodies.Count;
		CHECK(rail && energy && gun && w.doc.HistLabels.Count >= 3, "New: a railgun, an energy weapon, a blank gun, each a step Undo takes back");
		fu.Toggle("new"); fu.Frame();
		CHECK(!fu.popIm.Has("#btn:An energy weapon made from this gun") || !FileOps.CanMakeEnergy(D()) || D().bodies.Count > 0, "  (an energy weapon made from this gun only offered for a gun with parts)");
		fu.Toggle("new"); fu.Frame();

		// ---------------------------------------------------------------- the parts library and the mechanisms
		w.doc.Replace(loadPreset("blowback"), "");
		int slide = D().bodies.FindIndex(b => !b.@fixed && b.name.ToLowerInvariant().Contains("slide"));
		if (slide < 0) slide = 0;
		string piece = w.PieceText(slide);
		files.write(PartsLibrary.PARTS + "/Test slide.json", piece);
		int nPiece = w.doc.Piece(slide).Count;
		var ids0 = new HashSet<string>(D().bodies.Select(b => b.id));
		int n0 = D().bodies.Count, j0 = D().joints.Count;
		fu.Toggle("parts"); fu.Frame();
		CHECK(PartsLibrary.Names().Contains("Test slide") && fu.popIm.Has("#btn:lib:Test slide"), "the Parts list shows the part saved in the Parts folder");
		fu.popIm.Press("#btn:lib:Test slide"); fu.Frame();
		var added = D().bodies.Skip(n0).ToList();
		CHECK(added.Count == nPiece && added.All(b => !ids0.Contains(b.id)) && added.Select(b => b.id).Distinct().Count() == added.Count && w.sel == n0 && fu.popup == "",
			$"it goes in: {added.Count} parts with new ids, selected ({w.toastText})");
		CHECK(added.Count > 0 && Near(added[0].pts[0].x, D().bodies[slide].pts[0].x) && Near(added[0].pts[0].y, D().bodies[slide].pts[0].y), "  where it was saved");
		w.doc.Undo();
		CHECK(D().bodies.Count == n0 && D().joints.Count == j0, "  Undo takes it out again");

		foreach (var (kind, label, _) in PartsLibrary.MECHANISMS) {
			w.doc.Replace(loadPreset("blowback"), "");
			w.SelectPart(-1);
			n0 = D().bodies.Count; j0 = D().joints.Count;
			string start = designToJson(D());
			fu.Toggle("parts"); fu.Frame();
			fu.popIm.Press("#btn:" + label); fu.Frame();
			int parts = D().bodies.Count - n0, joints = D().joints.Count - j0;
			var newJ = D().joints.Skip(j0).ToList();
			bool tied = newJ.All(j => D().bodyIndex(j.a) >= 0 && (j.b == "world" || D().bodyIndex(j.b) >= 0));
			CHECK(parts >= 1 && joints >= 2 && tied && w.sel == n0 && w.doc.HistLabels[^1] == "Added " + label,
				$"{label}: {parts} parts, {joints} joints (pins, tracks, springs) on the gun's frame, the first selected");
			w.doc.Undo();
			CHECK(designToJson(D()) == start, "  one Undo takes it out");
		}
	}
}
