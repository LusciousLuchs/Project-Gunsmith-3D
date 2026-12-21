// The selected part's card past its everyday rows (PartPanel.Sections.cs, PartPanel.Cuts.cs), the Parts tab's mirror
// planes and renaming, the layer strip, and what they show in the view (Workshop.PanelDraw.cs): drawn for every part of
// the examples with every section opened and folded (drawing changes nothing), then worked the way a player would
// (Im.Press/Type stand in for the mouse), each change checked in the design.
using System;
using System.Collections.Generic;
using System.Linq;
using PolyGun;
using static PolyGun.G;

static partial class Run {
	static partial void PartPanelChecks() {
		var w = new Workshop { doc = new Doc() };
		w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
		w.mode = Mode.Build;
		var dp = new DesignPanel(w);
		var root = new Sandbox.UI.Panel();
		var im = new Im();
		void Frame() { im.Begin(root); dp.Draw(im); im.End(); }
		Design D() => w.doc.design;
		void Fresh(Design d) { w.doc.Replace(d, ""); w.SelectPart(-1); w.selJoint = -1; dp.tab = 0; im = new Im(); }
		int Block(double x0, double y0, double x1, double y1, int kind = 0, double z = 0) {
			var b = Building.Block(D(), new V2(x0, y0), new V2(x1, y1), kind);
			b.z = z;
			D().bodies.Add(b); w.doc.Commit();
			return D().bodies.Count - 1;
		}
		void Pick(int i) { w.SelectPart(i); Frame(); Frame(); }

		// 1. every part of the examples, everyday and every setting, each section drawn as it opens and then the other way:
		// nothing crashes and drawing changes nothing
		string[] SECTIONS = { "#sec:Hollow", "#sec:Shape", "#sec:Motion", "#sec:Barrel", "#sec:Control", "#sec:Advanced", "#sec:Combine with another part",
		                      "#sec:Is it stable? (runs the physics)", "#sec:carves", "#sec:mounts", "#sec:cutpos", "#sec:cutdup", "#sec:Picatinny rail" };
		int drawn = 0, crashed = 0, changed = 0;
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "energy", "energy:rail", "lesson:pistol", "lesson:rifle", "launcher:66mm rocket HEAT" }) {
			Fresh(loadPreset(key));
			string json = designToJson(D());
			int ver = w.doc.version;
			for (int i = 0; i < D().bodies.Count; i++)
				foreach (bool all in new[] { false, true }) {
					PartPanel.all = all;
					w.SelectPart(i);
					if (D().bodies[i].carves.Count > 0 || D().bodies[i].mounts.Count > 0) PartPanel.selCarve = PartPanel.selMount = 0;
					try {
						Frame(); Frame();
						foreach (var s in SECTIONS) if (im.Has(s)) im.Press(s);
						Frame(); Frame();
						if (D().bodies[i].pts.Count > 2) { w.selVs.Add(0); Frame(); w.selVs.Add(1); Frame(); w.selVs.Clear(); }
						drawn++;
					} catch (Exception e) { crashed++; Console.WriteLine($"   {key} part {i} ({D().bodies[i].name}): {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
				}
			if (w.doc.version != ver || designToJson(D()) != json) { changed++; Console.WriteLine("   drawing the part's sections changed " + key); }
		}
		CHECK(crashed == 0 && drawn > 300, $"the part's card drawn {drawn} times with its sections opened and folded, corners picked (11 guns): {crashed} crashed");
		CHECK(changed == 0, $"drawing it changes nothing in the gun ({changed} changed)");

		// 2. Hollow: ticked, a wall typed, an edge left open; one undo step each
		PartPanel.all = true;
		Fresh(loadPreset("blank"));
		int hb = Block(0, 0, 60, 20);
		Pick(hb);
		if (!im.Has("#chk:Hollow")) { im.Press("#sec:Hollow"); Frame(); }
		int v0 = w.doc.version;
		im.Press("#chk:Hollow"); Frame();
		im.Type("#num:Wall", "2.5"); Frame();
		var hbd = D().bodies[hb];
		bool hollowed = hbd.hollow.on && Near(hbd.hollow.wall, 2.5) && w.doc.version == v0 + 2;
		w.selVs.AddRange(new[] { 0, 1 }); Frame();
		bool open = im.Press("#btn:Open (no wall)"); Frame();
		hbd = D().bodies[hb];
		bool edgeOpen = open && hbd.hollow.edges.Count == hbd.pts.Count && hbd.hollow.edges[0] == 0 && hbd.hollow.edges.Skip(1).All(e => e < 0);
		double inside = 0;
		var piece = carve.hollowInside(hbd);
		for (int k = 0; k < piece.Count; k++) { var p = piece[k]; var q = piece[(k + 1) % piece.Count]; inside += (p.x * q.y - q.x * p.y) / 2; }
		inside = Math.Abs(inside);
		w.selVs.Clear();
		CHECK(hollowed && edgeOpen && inside > 55 * 15, $"Hollow ticked, a 2.5 mm wall typed and the top edge left open: {(hollowed ? "hollow" : "not hollow")}, edges [{string.Join(", ", hbd.hollow.edges)}], {inside:0} mm2 inside");
		w.doc.Undo();
		CHECK(D().bodies[hb].hollow.edges.Count == 0 && Near(D().bodies[hb].hollow.wall, 2.5), "one undo puts the edge back to the usual wall");

		// 3. Shape: a picked corner's radius typed, the corners chamfered, then (everyday) two picked corners rounded and levelled
		w.SelectPart(hb); w.selVs.Add(2); Frame();
		im.Type("#num:Corner radius", "3"); Frame();
		bool rounded = Near(D().bodies[hb].rad[2], 3) && D().bodies[hb].rad.Where((r, k) => k != 2).All(r => r == 0);
		CHECK(rounded, $"Shape: the picked corner's radius typed as 3 mm: [{string.Join(", ", D().bodies[hb].rad)}]");
		int nBefore = D().bodies[hb].pts.Count;
		w.selVs.Clear(); w.selVs.Add(0); Frame();
		im.Type("#num:Round corners##allr", "2"); Frame();
		bool cham = im.Press("#btn:chamfer"); Frame();
		CHECK(cham && D().bodies[hb].pts.Count == nBefore + 1 && w.selVs.Count == 0, $"Chamfer the selected corner: {nBefore} -> {D().bodies[hb].pts.Count} corners");
		PartPanel.all = false;
		int qb = Block(0, 40, 50, 60);
		Pick(qb);
		w.selVs.AddRange(new[] { 0, 1 }); Frame();
		D().bodies[qb].pts[1] = new V2(50, 37); w.doc.Commit(w.sel); Frame();
		im.Type("#num:qround", "1.5"); Frame();
		var qbd = D().bodies[qb];
		bool roundPicked = Near(qbd.rad[0], 1.5) && Near(qbd.rad[1], 1.5) && qbd.rad[2] == 0 && qbd.rad[3] == 0;
		im.Press("#btn:Level##qtidy"); Frame();
		qbd = D().bodies[qb];
		CHECK(roundPicked && Near(qbd.pts[0].y, qbd.pts[1].y) && Near(qbd.pts[0].y, 38.5), $"Round picked (2 corners) 1.5 mm: [{string.Join(", ", qbd.rad)}]; Level lines them up at y {qbd.pts[0].y:0.##}");
		w.selVs.Clear();

		// 4. Mirror: a mirrored copy over the gun's middle (a live pair), unlinked; flipped over its front end
		Fresh(loadPreset("blank"));
		int mb = Block(0, 0, 40, 20, 0, 10);
		Pick(mb);
		im.Press("#btn:mirax2"); Frame();
		int nb = D().bodies.Count;
		im.Press("#btn:Mirrored copy"); Frame();
		var a0 = D().bodies[mb];
		var cp = D().bodies[D().bodies.Count - 1];
		bool pair = D().bodies.Count == nb + 1 && a0.mirror != "" && a0.mirror == cp.mirror && Near(cp.z, -10) && w.sel == D().bodies.Count - 1 && mirrorPartner(D(), w.sel) == mb;
		CHECK(pair, $"Mirrored copy over the gun's middle: {nb} -> {D().bodies.Count} parts, the copy at z {cp.z} ({cp.name}), a live pair '{a0.mirror}'");
		Frame();
		im.Press("#btn:Unlink"); Frame();
		CHECK(D().bodies[mb].mirror == "" && D().bodies[D().bodies.Count - 1].mirror == "", "Unlink: the two are separate parts again");
		Pick(mb);
		im.Press("#btn:mirax0"); Frame();
		im.Press("#btn:Flip it here"); Frame();
		var fb = D().bodies[mb];
		double fx0 = fb.pts.Min(p => p.x), fx1 = fb.pts.Max(p => p.x);
		CHECK(Near(fx0, 40) && Near(fx1, 80) && fb.name == a0.name, $"Flip it here over its front end (X 40): now x {fx0:0.#}..{fx1:0.#}");
		im.Press("#btn:Save this plane"); Frame();
		CHECK(D().mirrorPlanes.Count == 1 && D().mirrorPlanes[0].axis == 0, $"Save this plane: {D().mirrorPlanes.Count} plane(s) on the gun");

		// 5. the Parts tab: a plane added and moved, a part renamed in place
		Fresh(loadPreset("blank"));
		int pb = Block(0, 0, 40, 20, 0, 6);
		int pb2 = Block(0, 30, 40, 50, 0, 6);
		w.SelectPart(pb);
		dp.tab = 3; Frame();
		if (!im.Has("#btn:+ Z plane")) { im.Press("#sec:Mirror planes"); Frame(); }
		im.Press("#btn:+ Z plane"); Frame(); Frame();
		bool added = D().mirrorPlanes.Count == 1 && D().mirrorPlanes[0].axis == 2 && Near(D().mirrorPlanes[0].at, 6);
		long l0 = Sandbox.DebugOverlaySystem.lines;
		Sandbox.Time.Now += 0.1f;
		w.PanelDraw();
		long planeLines = Sandbox.DebugOverlaySystem.lines - l0;
		im.Type("#num:##pat", "-3"); Frame();
		CHECK(added && Near(D().mirrorPlanes[0].at, -3) && planeLines >= 4, $"Parts tab: + Z plane through the selected part (Z 6), drawn in the view ({planeLines} lines), typed to Z -3: {D().mirrorPlanes.Count} plane at {D().mirrorPlanes[0].at}");
		w.SelectPart(pb2); Frame();
		im.Press("#btn:p" + pb2); Frame(); Frame();
		im.Type("#ind:##rename" + pb2, "Grip panel"); Frame();
		CHECK(D().bodies[pb2].name == "Grip panel" && !D().bodies[pb2].nameAuto, $"a part clicked again in the Parts list and renamed in place: '{D().bodies[pb2].name}'");
		dp.tab = 0;

		// 6. Combine (every setting): merged with the part beside it, which goes
		PartPanel.all = true;
		Fresh(loadPreset("blank"));
		int ca = Block(0, 0, 40, 20), cb = Block(30, 0, 60, 20);
		string cbName = D().bodies[cb].name;
		Pick(ca);
		if (!im.Has("#combo:With##combwith")) { im.Press("#sec:Combine with another part"); Frame(); }
		im.Press("#combo:With##combwith"); Frame();
		int oi = D().bodies.Where((b, k) => k != ca).ToList().FindIndex(b => b.name == cbName);
		int nParts = D().bodies.Count;
		im.Press("#list:With##combwith/#btn:" + cbName + "##opt" + oi); Frame();
		im.Press("#btn:Merge"); Frame();
		var cm = D().bodies.Count == nParts - 1 ? D().bodies[ca] : null;
		CHECK(cm != null && Near(cm.pts.Min(p => p.x), 0) && Near(cm.pts.Max(p => p.x), 60), $"Combine: merged with {cbName}: {D().bodies.Count} part left, {(cm == null ? "-" : $"x {cm.pts.Min(p => p.x):0.#}..{cm.pts.Max(p => p.x):0.#}")} ({w.toastText})");

		// 7. Copy and keep: saved to the parts library and read back
		Fresh(loadPreset("blowback"));
		int sp = D().bodies.FindIndex(b => b.magazine);
		Pick(sp);
		im.Press("#btn:Save to my parts"); Frame();
		im.Press("#btn:Save##savepart"); Frame();
		string path = "Parts/" + Doc.SafeFileName(D().bodies[sp].name) + ".json";
		string back = files.exists(path) ? files.read(path) : "";
		CHECK(back.Contains("gunsmithPiece") && back.Contains(D().bodies[sp].id) && w.toastText.StartsWith("Saved"), $"Save to my parts: {path} written ({back.Length} characters, a piece), '{w.toastText}'");

		// 8. cuts: picked, copied three times 10 mm apart, mirrored across the gun
		PartPanel.all = false;
		Fresh(loadPreset("blank"));
		int kb = Block(0, 0, 80, 20, 3);
		Pick(kb);
		PartPanel.selCarve = 0; Frame();
		var c0 = D().bodies[kb].carves[0];
		im.Type("#num:Copies##dupn", "3"); Frame();
		im.Type("#num:Step X##dup", "10"); Frame();
		im.Press("#btn:dupcut"); Frame();
		var cvs = D().bodies[kb].carves;
		bool dup = cvs.Count == 4 && Near(cvs[3].at.x, c0.at.x + 30) && cvs[3].name == "Slot 4";
		Frame();
		im.Press("#btn:Mirror Z##cut"); Frame();
		cvs = D().bodies[kb].carves;
		bool mir = cvs.Count == 5 && Near(cvs[4].atZ, -cvs[3].atZ) && Near(cvs[4].dz, -cvs[3].dz) && cvs[4].name.EndsWith("(mirrored)");
		CHECK(dup && mir, $"a cut duplicated x3, 10 mm apart ({cvs.Count} cuts, the last at x {cvs[3].at.x:0.#}, '{cvs[3].name}'), then mirrored across the gun (z {cvs[4].atZ:0.#}, going in {cvs[4].dz:0.#})");
		im.Type("#num:Copies##dupn", "1"); im.Type("#num:Step X##dup", "0"); Frame();

		// 9. the ammo counter: on a part it shows the magazine and the chamber; its look picked in the card; drawn in the view
		Fresh(loadPreset("blowback"));
		int ct = D().bodies.FindIndex(b => !b.magazine && b.@fixed);
		D().bodies[ct].counter = true; w.doc.Commit();
		int cap = D().bodies.Where(b => b.magazine).Max(b => b.magCap);
		int value = Workshop.CounterValue(D(), null), full = Workshop.CounterFull(D(), null);
		Pick(ct);
		im.Press("#combo:Shows##ctrshow"); Frame();
		im.Press("#list:Shows##ctrshow/#btn:A battery gauge##opt4"); Frame();
		bool battery = D().bodies[ct].cnt.show == "battery";
		w.view.Update(D(), w.doc.version, false, null, true, w.sel, -1, null);
		l0 = Sandbox.DebugOverlaySystem.lines;
		w.PanelDraw();
		long counterLines = Sandbox.DebugOverlaySystem.lines - l0;
		var cd = D().bodies[ct];
		cd.cnt.show = "both"; cd.cnt.digits = 2;
		string txt = Workshop.CounterText(cd, D(), null, 7, full, out _);
		CHECK(value == cap + 1 && full == cap + 1 && battery && w.countersDrawn == 1 && counterLines > 20 && txt == "07/" + full,
		      $"an ammo counter: shows {value} of {full} in the designer (magazine {cap} + 1), set to a battery gauge ({battery}), drawn on its part ({w.countersDrawn}, {counterLines} lines), 7 left as '{txt}'");

		// 10. a barrel made a musket from its card; the live check run from How it moves
		Fresh(loadPreset("lesson:pistol"));
		int bp = D().bodies.FindIndex(b => b.barrel.on);
		if (bp >= 0) {
			Pick(bp);
			string musket = barrelKindName(2);
			im.Press("#combo:Kind##bkind"); Frame();
			im.Press("#list:Kind##bkind/#btn:" + musket + "##opt2"); Frame();
			CHECK(D().bodies[bp].barrel.muzzle() && barrelKindOf(D().bodies[bp].barrel) == 2 && w.doc.HistLabels.LastOrDefault() == "Made it a " + musket, $"Barrel: Kind set to {musket} ({(D().bodies[bp].barrel.muzzle() ? "loaded from the muzzle" : "not")}), '{w.doc.HistLabels.LastOrDefault()}'");
		} else CHECK(false, "the pistol lesson's gun has a barrel");
		Fresh(loadPreset("blowback"));
		Pick(D().bodies.FindIndex(b => !b.@fixed && !b.magazine));
		int runs = PartPanel.liveChecks;
		if (!im.Has("#btn:livecheck")) { im.Press("#sec:Is it stable? (runs the physics)"); Frame(); }
		im.Press("#btn:livecheck"); Frame(); Frame();
		CHECK(PartPanel.liveChecks == runs + 1 && im.Has("#btn:livecheck"), "Is it stable?: the gun run untouched from the part's card, its findings listed");

		// 11. the layer strip: an eye cycles shown -> faint (the picked part in it let go), a name makes it the active layer
		Fresh(loadPreset("blank"));
		int lb = Block(0, 0, 40, 20);
		D().layers.Add(new EdLayer());
		D().layers.Add(new EdLayer { id = 1, name = "Internals" });
		D().bodies[lb].edLayer = 1; w.doc.Commit();
		w.SelectPart(lb);
		var sim2 = new Im(); var root2 = new Sandbox.UI.Panel();
		void Strip() { sim2.Begin(root2); LayerStrip.Draw(sim2, w); sim2.End(); }
		Strip();
		sim2.Press("#btn:leye1"); Strip();
		bool faint = D().layers[1].faint && D().layers[1].visible && w.sel == -1;
		sim2.Press("#btn:leye1"); Strip();
		bool hidden = !D().layers[1].visible;
		sim2.Press("#btn:lname1"); Strip();
		CHECK(faint && hidden && w.doc.activeLayer == 1, $"the layer strip: the eye made Internals faint (its part let go) then hidden; its name made it the layer new parts go into ({w.doc.activeLayer})");

		PartPanel.all = false;
		w.SelectPart(-1);
	}
}
