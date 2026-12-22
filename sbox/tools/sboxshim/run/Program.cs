// Plays the s&box game side's own logic outside s&box: opening blueprints from the original game (the files as they
// are, copied into the Blueprints folder or pasted in), saving and reopening, moving a part and undoing it, and firing
// on the bench the way its buttons and keys do.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PolyGun;
using static PolyGun.G;

sealed class DiskFiles : IFiles {
	readonly string root;
	public DiskFiles(string root) { this.root = root; }
	string P(string p) => Path.Combine(root, p);
	public string read(string p) => File.Exists(P(p)) ? File.ReadAllText(P(p)) : null;
	public bool write(string p, string t) { var d = Path.GetDirectoryName(P(p)); if (!string.IsNullOrEmpty(d)) Directory.CreateDirectory(d); File.WriteAllText(P(p), t); return true; }
	public byte[] readBytes(string p) => File.Exists(P(p)) ? File.ReadAllBytes(P(p)) : null;
	public bool writeBytes(string p, byte[] b) { File.WriteAllBytes(P(p), b); return true; }
	public bool exists(string p) => File.Exists(P(p)) || Directory.Exists(P(p));
	public bool isDir(string p) => Directory.Exists(P(p));
	public bool makeDirs(string p) { Directory.CreateDirectory(P(p)); return true; }
	public bool remove(string p) { if (File.Exists(P(p))) File.Delete(P(p)); return true; }
	public bool rename(string a, string b) { File.Move(P(a), P(b), true); return true; }
	public List<string> list(string d, string ext) => Directory.Exists(P(d)) ? Directory.GetFiles(P(d)).Select(Path.GetFileName).Where(n => ext == "" || n.EndsWith(ext, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList() : new List<string>();
	public List<string> dirs(string d) => Directory.Exists(P(d)) ? Directory.GetDirectories(P(d)).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList() : new List<string>();
}

static partial class Run {
	static partial void OperationChecks();   // (OperationChecks.cs: the Operation tab)
	static partial void JointChecks();       // (JointChecks.cs: the joint panel)
	static partial void CareerChecks();      // (CareerChecks.cs: career mode's screens and shop)
	static partial void PoseChecks();        // (PoseChecks.cs: Pose and animations on the mannequin)
	static partial void LookChecks();        // (LookChecks.cs: how parts look: roughness, relief, tangents)
	static partial void CutChecks();         // (CutChecks.cs: holes cut only where they are give the whole cut's shape)
	static partial void GizmoChecks();       // (GizmoChecks.cs: Move arrows, Rotate rings, the Scale box)
	static partial void SelectChecks();      // (SelectChecks.cs: picking, moving, points, edges, faces, handles)
	static partial void FileChecks();        // (FileChecks.cs: rounds, files and the parts library)
	static partial void ViewChecks();        // (ViewChecks.cs: the view, snapping, units, settings, reference pictures, tutorials)
	static partial void BenchChecks();       // (BenchChecks.cs: the test bench, Wiggle, attachments and fitting)
	static partial void ToolChecks();        // (ToolChecks.cs: outline, knife, mirror, rail, measure, holes, push typing, 3D vertices, engraving, mounts)
	static partial void PartPanelChecks();   // (PanelChecks.cs: the part's card: hollow, shape, cuts, mirrors, counters, parts library, layers)
	static partial void RangeChecks();       // (RangeChecks.cs: the range demonstration, the shop's walls, ID photos, leaned corners, energy counters)
	static partial void ShopChecks();        // (ShopChecks.cs: career on foot: people, papers, displays, machines, the US map)
	static int fails;
	static void CHECK(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "ok:   " : "FAIL: ") + what); }

	static int Main(string[] args) {
		string refDir = args.Length > 0 ? args[0] : "../../../Tests/ref";
		string tmp = Path.Combine(Path.GetTempPath(), "polygun-gamerun-" + Environment.ProcessId);
		Directory.CreateDirectory(tmp);
		files = new DiskFiles(tmp);
		var toasts = new List<string>();
		string only = Environment.GetEnvironmentVariable("GAMERUN_ONLY") ?? "";   // (one group of checks: pose, career, joint, operation, looks, cuts, gizmo)
		if (only != "") {
			if (only == "pose") PoseChecks();
			else if (only == "career") CareerChecks();
			else if (only == "joint") JointChecks();
			else if (only == "operation") OperationChecks();
			else if (only == "looks") LookChecks();
			else if (only == "cuts") CutChecks();
			else if (only == "gizmo") GizmoChecks();
			else if (only == "select") SelectChecks();
			else if (only == "files") FileChecks();
			else if (only == "view") ViewChecks();
			else if (only == "bench") BenchChecks();
			else if (only == "tools") ToolChecks();
			else if (only == "panel") PartPanelChecks();
			else if (only == "shop") ShopChecks();
			else if (only == "range") RangeChecks();
			Console.WriteLine(fails == 0 ? "\nAll passed" : $"\n{fails} failed");
			return fails == 0 ? 0 : 1;
		}

		// 1. your own guns from the original game: copied into Blueprints as they are, listed, opened
		var sources = Directory.GetFiles(refDir, "*.json").Concat(Directory.GetFiles(Path.Combine(refDir, "blueprints"), "*.in.json")).ToList();
		Directory.CreateDirectory(Path.Combine(tmp, Doc.BLUEPRINTS));
		foreach (var f in sources) File.Copy(f, Path.Combine(tmp, Doc.BLUEPRINTS, Path.GetFileName(f)), true);
		var listed = Doc.List(Doc.BLUEPRINTS);
		CHECK(listed.Count == sources.Count, $"Blueprints folder lists {listed.Count} of {sources.Count} copied files");
		var doc = new Doc { toast = t => toasts.Add(t) };
		int opened = 0;
		foreach (var f in listed) {
			bool ok = doc.Open(Doc.BLUEPRINTS, f) && doc.design.bodies.Count > 0;
			if (ok) opened++; else Console.WriteLine("   didn't open: " + f + " " + string.Join(" | ", toasts.TakeLast(1)));
		}
		CHECK(opened == listed.Count, $"opened {opened} of {listed.Count}");

		// pasted in: the text of a blueprint
		CHECK(Doc.Parse(File.ReadAllText(Path.Combine(refDir, "blowback.json")), out var pasted, out var perr) && pasted.bodies.Count > 0, "a pasted blueprint opens " + perr);
		CHECK(!Doc.Parse("this isn't a blueprint", out _, out var err2) && !string.IsNullOrEmpty(err2), "pasted rubbish says why: " + err2);

		// 2. save and open again: the same design
		doc.Replace(pasted, "");
		string before = designToJson(doc.design);
		CHECK(doc.Save("My test gun"), "saved");
		var doc2 = new Doc();
		CHECK(doc2.Open(Doc.BLUEPRINTS, "My test gun.json") && designToJson(doc2.design) == before, "saved and opened again: the same");

		// 3. move a part (with what's welded to it), then undo
		var d = doc.design;
		int i = d.bodies.FindIndex(b => !b.@fixed);
		var piece = doc.Piece(i);
		var c0 = centroidOf(d.bodies[i]);
		foreach (int k in piece) doc.MoveBody(k, 5, -2);
		doc.Commit(i);
		var c1 = centroidOf(doc.design.bodies[i]);
		CHECK(Math.Abs(c1.x - c0.x - 5) < 1e-6 && Math.Abs(c1.y - c0.y + 2) < 1e-6, $"moved {d.bodies[i].name} and {piece.Count - 1} welded part(s) 5 mm along, 2 up");
		doc.Undo();
		CHECK(designToJson(doc.design) == before, "undo puts it back exactly");
		doc.Redo();
		CHECK(Math.Abs(centroidOf(doc.design.bodies[i]).x - c0.x - 5) < 1e-6, "redo moves it again");

		// 4. the bench, as its keys work it: R for a magazine, the trigger held 0.08 s and let go, B (work the action) when
		// nothing's chambered. The same frames replayed in the original C++ (tools/benchref.cpp) are in Tests/ref/bench.
		foreach (var rf in Directory.GetFiles(Path.Combine(refDir, "bench"), "*.txt").OrderBy(f => f, StringComparer.Ordinal)) {
			string key = Path.GetFileNameWithoutExtension(rf);
			var g = loadPreset(key);
			var bench = new Bench(t => { }) { slowOnShot = false, budgetMs = 0 };
			bench.Build(g);
			var lines = new List<string>();
			void Say(string w) { var S = bench.S; var m = sim.seatedMag(S); lines.Add($"   {w}: t={S.t:0.00} shots={S.shots} chambered={(S.chambered ? 1 : 0)} spent={(S.spent ? 1 : 0)} mag={(m != null ? m.rounds : -1)} inBattery={(sim.inBattery(S) ? 1 : 0)}"); }
			Say("built");
			if (sim.magwell(bench.S) != null) bench.Reload(g);
			Step(bench, g, 2.0, false); Say("after R");
			for (int shot = 0; shot < 6; shot++) {
				if (!bench.S.chambered) { bench.WorkAction(g); Step(bench, g, 2.5, false); Say("worked"); }
				bench.FirePressed(); Step(bench, g, 0.08, true); Step(bench, g, 0.5, false); Say("pulled");
			}
			var want = File.ReadAllLines(rf).ToList();
			int at = Enumerable.Range(0, Math.Max(want.Count, lines.Count)).FirstOrDefault(k => k >= want.Count || k >= lines.Count || want[k] != lines[k], -1);
			CHECK(at < 0, $"{key} on the bench: {bench.S.shots} shots, frame for frame as the original" + (at < 0 ? "" : $"\n      here: {(at < lines.Count ? lines[at] : "-")}\n      orig: {(at < want.Count ? want[at] : "-")}"));
		}
		// at the editor's frame rate (1700 a second) with the slow motion after each shot on: it keeps cycling
		{
			var g = loadPreset("blowback");
			var bench = new Bench(t => { }) { budgetMs = 0 };
			bench.Build(g);
			double fps = 1700;
			for (int shot = 0; shot < 3; shot++) {
				bench.FirePressed();
				for (int f = 0; f < fps * 0.1; f++) { bench.Keys(g, true, false, false, false, false, false); bench.Step((float)(1 / fps)); }
				for (int f = 0; f < fps * 9; f++) { bench.Keys(g, false, false, false, false, false, false); bench.Step((float)(1 / fps)); }
			}
			CHECK(bench.S.shots == 3 && bench.S.chambered, $"1700 frames a second, slow motion on: {bench.S.shots} of 3 shots, next round chambered: {bench.S.chambered}");
		}
		// the shot's effects and sounds run alongside (no s&box here: the models and sounds are stand-ins), the events
		// are used up each frame, and spent cases left on the bench are cleared away after 10 s
		{
			var g = loadPreset("blowback");
			var bench = new Bench(t => { }) { budgetMs = 0, slowOnShot = false };
			var fx = new BenchFx(new Sandbox.GameObject(null));
			bench.fx = fx;
			bench.Build(g);
			int flashes = 0;
			for (int shot = 0; shot < 4; shot++) {
				bench.FirePressed();
				for (double t = 0; t < 0.6; t += 1.0 / 60) {
					bench.Keys(g, t < 0.08, false, false, false, false, false); bench.Step(1f / 60);
					if (fx.flash > 0) flashes++;
					fx.Update(g, bench.S, true, 1f / 60);
				}
			}
			int cases = bench.S.bodies.Count(b => b.isCase && !b.gone);
			CHECK(bench.S.shots == 4 && bench.S.events.Count == 0 && flashes > 0, $"blowback with its flash and sounds: {bench.S.shots} shots, {flashes} frames of flash, events used up");
			Step(bench, g, 12, false);
			int left = bench.S.bodies.Count(b => b.isCase && !b.gone);
			CHECK(cases > 0 && left < cases, $"spent cases cleared from the bench after 10 s: {cases} -> {left}");
		}
		var blank = new Bench(t => toasts.Add(t));
		blank.Build(loadPreset("blank"));
		blank.Reload(loadPreset("blank")); blank.WorkAction(loadPreset("blank")); blank.FirePressed(); Step(blank, loadPreset("blank"), 0.5, true);
		CHECK(true, "a new blank gun on the bench: nothing breaks (" + toasts.LastOrDefault() + ")");

		BuildChecks();
		PanelChecks();
		OperationChecks();
		JointChecks();
		CareerChecks();
		PoseChecks();
		LookChecks();
		CutChecks();
		GizmoChecks();
		SelectChecks();
		FileChecks();
		ViewChecks();
		BenchChecks();
		ToolChecks();
		PartPanelChecks();
		ShopChecks();
		RangeChecks();

		try { Directory.Delete(tmp, true); } catch (Exception) { }
		Console.WriteLine(fails == 0 ? "\nAll passed" : $"\n{fails} failed");
		return fails == 0 ? 0 : 1;
	}

	// 5. the designer's tools, as the mouse drives them (Workshop.Tools.cs): each from what it's pressed on
	static (double x0, double y0, double x1, double y1) Box(BodyDef b) {
		double x0 = 1e30, y0 = 1e30, x1 = -1e30, y1 = -1e30;
		foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); y0 = Math.Min(y0, p.y); x1 = Math.Max(x1, p.x); y1 = Math.Max(y1, p.y); }
		return (x0, y0, x1, y1);
	}
	static bool Near(double a, double b, double tol = 1e-6) => Math.Abs(a - b) <= tol;
	static void BuildChecks() {
		var doc = new Doc();
		var D = doc.design;
		int n0 = D.bodies.Count;
		var blk = Building.Block(D, new V2(0, 0), new V2(40, 20), 0);
		D.bodies.Add(blk); doc.Commit(); D = doc.design;
		int bi = D.bodies.Count - 1;
		CHECK(blk.pts.Count == 4 && Near(blk.thick, 12) && Box(blk) == (0, 0, 40, 20), "Block: a 40 x 20 block, 12 mm thick");
		string start = designToJson(D);

		// a side wall pushed out 5 mm (pressed on the right end, its surface facing +x)
		var f = Building.FaceAt(D, bi, 40, 10, 0, 1, 0, 0);
		CHECK(f.kind == 0 && Building.Outward(D.bodies[bi], f.edge).x > 0.99, $"the right end picked as a side wall (edge {f.edge})");
		var P = Building.Push.Begin(D, f, false, out _);
		P.Apply(D, 3); P.Apply(D, 5);
		CHECK(Box(D.bodies[bi]) == (0, 0, 45, 20), "pushed out 5 mm: 45 long (the push measured from where it began)");
		doc.Commit(); doc.Undo();
		CHECK(designToJson(doc.design) == start, "undo takes the push back exactly");
		D = doc.design;

		// snapping: lined up with another part's corner within 5 mm
		var other = Building.Block(D, new V2(0, 30), new V2(60, 40), 0);
		D.bodies.Add(other);
		P = Building.Push.Begin(D, Building.FaceAt(D, bi, 40, 10, 0, 1, 0, 0), false, out _);
		double snapped = P.Snap(D, 18, 5, out string what);
		CHECK(Near(snapped, 20) && what == other.name, $"a push of 18 mm lines up with {what}'s end at 20 mm");
		CHECK(Near(P.Snap(D, 12, 5, out _), 12), "nothing within 5 mm of 12: it stays 12");
		D.bodies.RemoveAt(D.bodies.Count - 1);

		// the near face: thicker, the far face staying put
		f = Building.FaceAt(D, bi, 20, 10, 6, 0, 0, 1);
		P = Building.Push.Begin(D, f, false, out _);
		P.Apply(D, 3);
		var b = D.bodies[bi];
		CHECK(f.kind == 1 && Near(b.thick, 15) && Near(b.z + b.thick / 2, 9) && Near(b.z - b.thick / 2, -6), $"near face out 3 mm: {b.thick} thick, the far face still at -6");
		doc.Revert(); D = doc.design;

		// pulling out a new piece from the near face, welded on
		P = Building.Push.Begin(D, Building.FaceAt(D, bi, 20, 10, 6, 0, 0, 1), true, out _);
		P.Apply(D, 4);
		var np = D.bodies[^1];
		CHECK(D.bodies.Count == n0 + 2 && P.extruded && Near(np.thick, 4) && Near(np.z, 8) && np.weld != "" && np.weld == D.bodies[bi].weld, $"Ctrl-drag on the near face: a new piece 4 mm thick from 6 to 10, welded on ({np.name})");
		doc.Revert(); D = doc.design;

		// pulling out a step from a side wall
		P = Building.Push.Begin(D, Building.FaceAt(D, bi, 40, 10, 0, 1, 0, 0), true, out _);
		P.Apply(D, 10);
		CHECK(D.bodies[bi].pts.Count == 6 && Near(Math.Abs(sim.polyArea(D.bodies[bi].pts)), 1000) && Near(Box(D.bodies[bi]).x1, 50), "Ctrl-drag on the end: two new corners, 10 mm further (area 800 -> 1000)");
		doc.Revert(); D = doc.design;

		// a rod: its front end longer, its round side fatter
		var rod = Building.Rod(D, new V2(0, 50), new V2(60, 60), false);
		D.bodies.Add(rod); int ri = D.bodies.Count - 1;
		CHECK(rod.round && rod.roundAxis == 0 && Near(rod.thick, 10), "Circle lengthwise: a rod 60 long, 10 across");
		f = Building.FaceAt(D, ri, 60, 55, 0, 1, 0, 0);
		P = Building.Push.Begin(D, f, false, out _); P.Apply(D, 5);
		CHECK(f.kind == 3 && f.edge == 1 && Near(Box(D.bodies[ri]).x1, 65) && Near(Box(D.bodies[ri]).x0, 0), "its front end pulled 5 mm: 65 long, the back where it was");
		f = Building.FaceAt(D, ri, 30, 50, 0, 0, -1, 0);
		P = Building.Push.Begin(D, f, false, out _); P.Apply(D, 2);
		var rb = Box(D.bodies[ri]);
		CHECK(f.kind == 4 && Near(rb.y0, 48) && Near(rb.y1, 62) && Near(D.bodies[ri].thick, 14), $"its round side out 2 mm: 14 across ({rb.y0:0.##}..{rb.y1:0.##}), the middle line unmoved");
		var tube = Building.Rod(D, new V2(0, 50), new V2(60, 60), true);
		CHECK(tube.carves.Count == 1 && Near(tube.carves[0].w, 6) && Near(tube.carves[0].dx, 1), "a tube: a 6 mm hole end to end");

		// a round plate: its edge pushed as one
		var disc = Building.Disc(D, new V2(100, 0), new V2(110, 0));
		D.bodies.Add(disc); int di = D.bodies.Count - 1;
		CHECK(Building.CircleLike(disc), "Circle across: a round plate");
		P = Building.Push.Begin(D, Building.FaceAt(D, di, 110, 0, 0, 1, 0, 0), false, out _); P.Apply(D, 3);
		var dbx = Box(D.bodies[di]);
		CHECK(Near(dbx.x1 - dbx.x0, 26, 0.05) && Near(dbx.y1 - dbx.y0, 26, 0.05), $"its edge out 3 mm: 26 across ({dbx.x1 - dbx.x0:0.##} x {dbx.y1 - dbx.y0:0.##})");

		// a barrel
		var br = Building.Barrel(D, new V2(0, -30), new V2(120, -30), BK_RIFLED);
		D.bodies.Add(br);
		doc.Commit();
		D = doc.design;
		CHECK(br.barrel.on && br.round && D.breech.chamber == br.id, $"Barrel: drawn 120 mm, chambered for {br.barrel.cart.name}, the gun's chamber now");
		CHECK(Building.Barrel(D, new V2(0, 0), new V2(5, 0), BK_RIFLED) == null, "a barrel under 10 mm isn't drawn");

		// a hole into the block's near face, lined up with its middle, sized by dragging
		var bd = D.bodies[bi];
		var hole = Building.Hole(bd, 20.3, 9, 6, 0, 0, 1, "circle", 6, 6, 0, 2, out string hw);
		CHECK(Near(hole.at.x, 20) && Near(hole.at.y, 10) && Near(hole.atZ, 6) && hole.dz < -0.99 && hole.depth == 0 && hw == "the middle", $"Holes: pressed near the middle, it goes in the middle ({hole.at.x}, {hole.at.y}), straight in, right through");
		Building.SizeHole(ref hole, 3, 4, 0, false);
		CHECK(Near(hole.w, 10) && Near(hole.h, 10), "dragged 5 mm from its middle: 10 across");
		int trisBefore = partmesh.buildPartMesh(bd, D).vertexCount;
		bd.carves.Add(hole);
		doc.Commit();
		D = doc.design;
		int trisAfter = partmesh.buildPartMesh(D.bodies[bi], D).vertexCount;
		CHECK(trisAfter > trisBefore, $"the block's model has the hole cut ({trisBefore} -> {trisAfter} corners)");
		var rodHole = Building.Hole(D.bodies[ri], 65, 55.8, 0.4, 1, 0, 0, "circle", 4, 4, 20, 0, out _);
		CHECK(Near(rodHole.at.y, 55) && Near(rodHole.atZ, 0) && rodHole.dx < -0.99, "into a rod's end near its middle: right on its centre line");

		// joints: a pin through two blocks, a spring, a track, a weld
		var D2 = new Doc();
		var G = D2.design;
		var frame = Building.Block(G, new V2(0, 0), new V2(100, 30), 0); frame.@fixed = true; G.bodies.Add(frame);
		var slider = Building.Block(G, new V2(10, 5), new V2(40, 15), 0); slider.z = 14; G.bodies.Add(slider);
		var lever = Building.Block(G, new V2(60, 5), new V2(80, 25), 0); lever.z = -14; G.bodies.Add(lever);
		int si = G.bodies.IndexOf(slider), li = G.bodies.IndexOf(lever);
		var under = Building.PartsAt(G, 70, 10, li);
		var pin = Building.Pin(G, under, new V2(70, 10));
		CHECK(pin.a == lever.id && pin.b == frame.id, $"Pin: clicked on the lever over the frame, it pins the lever to the frame ({under.Count} parts there)");
		G.joints.Add(pin);
		var sp = Building.Spring(slider.id, new V2(10, 10), frame.id, new V2(0, 10));
		CHECK(Near(sp.rest, 12) && sp.kind == "coil" && Near(sp.turns, 4), $"Spring: 10 mm apart, {sp.rest} mm at rest");
		G.joints.Add(sp);
		var tr = Building.Track(G, slider.id, new V2(25, 10), new List<V2> { new(25, 10), new(55, 10) });
		CHECK(tr.a == slider.id && tr.b == frame.id, "Track: the slider rides in the frame");
		var trSwap = Building.Track(G, frame.id, new V2(25, 10), new List<V2> { new(25, 10), new(35, 10) });
		CHECK(trSwap.a == slider.id && trSwap.b == frame.id, "...the frame picked as the rider: the moving part slides instead");
		G.joints.Add(tr);
		D2.Commit();
		var bench = new Bench(t => { }) { budgetMs = 0, slowOnShot = false };
		bench.Build(D2.design);
		var S = bench.S;
		var sb = S.bodies.First(x => x.d.id == slider.id);
		double x0 = sb.x;
		Step(bench, D2.design, 0.5, false);
		CHECK(sb.x - x0 > 0.001, $"on the bench the spring pushes the slider along its track ({x0 * 1000:0.##} -> {sb.x * 1000:0.##} mm)");
		weldParts(G, slider.id, lever.id);
		CHECK(weldedWith(G, si).Contains(li), "Weld: the slider and the lever are one piece");
	}

	// 6. the panels (Im.cs, PartPanel.cs): typed numbers, turning a part, and the Part tab drawn for every part of every
	// example (the stand-in can't show it or click it, but every line that reads the gun runs)
	static void PanelChecks() {
		bool P(string t, double want) => Units.TryParse(t, out double v) && Math.Abs(v - want) < 1e-9;
		CHECK(P("12.5", 12.5) && P("3/8 in", 9.525) && P("1 1/2\"", 38.1) && P("12 + 0.5", 12.5) && P("2 cm - 3 mm", 17) && P("-4", -4) && !Units.TryParse("abc", out _) && !Units.TryParse("", out _),
		      "typed numbers: 12.5, 3/8 in, 1 1/2\", 12 + 0.5, 2 cm - 3 mm, -4; rubbish refused");
		var doc = new Doc();
		var blk = Building.Block(doc.design, new V2(0, 0), new V2(40, 20), 0);
		doc.design.bodies.Add(blk); doc.Commit();
		int bi = doc.design.bodies.Count - 1;
		var before = copyList(doc.design.bodies[bi].pts);
		doc.RotateBody(bi, new V2(20, 10), 90);
		var turned = doc.design.bodies[bi];
		var (x0, y0, x1, y1) = Box(turned);
		CHECK(Near(x1 - x0, 20, 1e-6) && Near(y1 - y0, 40, 1e-6) && Near(turned.rotZ, -90), $"a 40 x 20 block turned 90: {x1 - x0:0.###} x {y1 - y0:0.###}, rotZ {turned.rotZ}");
		doc.RotateBody(bi, new V2(20, 10), -90);
		bool back = true;
		for (int k = 0; k < before.Count; k++) back &= Near(before[k].x, doc.design.bodies[bi].pts[k].x, 1e-9) && Near(before[k].y, doc.design.bodies[bi].pts[k].y, 1e-9);
		CHECK(back && Near(doc.design.bodies[bi].rotZ, 0), "and turned back: the same corners, rotZ 0");

		var w = new Workshop { doc = new Doc() };
		var pp = new PartPanel(w);
		var im = new Im();
		var root = new Sandbox.UI.Panel();
		int drawn = 0, crashed = 0, changed = 0;
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "belted", "derringer", "longrecoil", "straightpull", "rotbarrel", "energy", "energy:rail", "lesson:pistol", "lesson:rifle" }) {
			w.doc.Replace(loadPreset(key), "");
			string json = designToJson(w.doc.design);
			int ver = w.doc.version;
			for (int i = 0; i < w.doc.design.bodies.Count; i++)
				foreach (bool all in new[] { false, true }) {
					PartPanel.all = all;
					w.sel = i;
					try { im.Begin(root); pp.Draw(im); im.End(); drawn++; }
					catch (Exception e) { crashed++; Console.WriteLine($"   {key} part {i} ({w.doc.design.bodies[i].name}): {e.GetType().Name} {e.Message}"); }
				}
			if (w.doc.version != ver || designToJson(w.doc.design) != json) { changed++; Console.WriteLine("   drawing the panel changed " + key); }
		}
		PartPanel.all = false;
		CHECK(crashed == 0 && drawn > 200, $"the Part tab drawn {drawn} times (every part of 15 guns, everyday and every setting): {crashed} crashed");
		CHECK(changed == 0, $"drawing it changes nothing in the gun ({changed} changed)");

		// every tab of the side panel (Part, Look, Operation, Parts, Layers), with each part picked and with nothing picked
		var dp = new DesignPanel(w);
		drawn = 0; crashed = 0; changed = 0;
		int nGuns = 0;
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "belted", "derringer", "longrecoil", "straightpull", "rotbarrel", "energy", "energy:rail", "lesson:pistol", "lesson:rifle" }) {
			w.doc.Replace(loadPreset(key), "");
			nGuns++;
			string json = designToJson(w.doc.design);
			int ver = w.doc.version;
			for (int tab = 0; tab < 5; tab++)
				for (int i = -1; i < w.doc.design.bodies.Count; i++) {
					w.sel = i; w.selJoint = -1;
					dp.tab = tab;
					try { im.Begin(root); dp.Draw(im); im.End(); im.Begin(root); dp.Draw(im); im.End(); drawn++; }
					catch (Exception e) { crashed++; Console.WriteLine($"   {key} tab {tab} part {i}: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
				}
			for (int j = 0; j < w.doc.design.joints.Count; j++) {   // each joint picked, on the Part tab
				w.sel = -1; w.selJoint = j; dp.tab = 0;
				try { im.Begin(root); dp.Draw(im); im.End(); drawn++; }
				catch (Exception e) { crashed++; Console.WriteLine($"   {key} joint {j}: {e.GetType().Name} {e.Message}"); }
			}
			if (w.doc.version != ver || designToJson(w.doc.design) != json) {
				// (the Layers tab gives a gun without layers its Main layer, as the original does; nothing else may change)
				var a = loadPreset(key); a.layers.Clear(); var b = w.doc.design.Clone(); b.layers.Clear();
				if (designToJson(a) != designToJson(b)) { changed++; Console.WriteLine("   drawing the tabs changed " + key); }
			}
		}
		w.sel = -1; w.selJoint = -1;
		CHECK(crashed == 0 && drawn > 800, $"the side panel's five tabs drawn {drawn} times ({nGuns} guns, every part, every joint, nothing picked): {crashed} crashed");
		CHECK(changed == 0, $"drawing the tabs changes nothing in the gun ({changed} changed)");
		CHECK(Looks.FINISHES.Length == 43 && Looks.FinishName("builtin:grain_burl") == "Wood: burl" && Looks.FinishScale("builtin:metal_knurled") == 25, "the 43 built-in finishes listed, named and sized as in the original");
		var (m0, r0) = Looks.Surface("", 0); var (m1, r1) = Looks.Surface("", 1); var (mw, rw) = Looks.Surface("wood", 0);
		CHECK(Near(m0, 0.7, 1e-6) && Near(r0, 0.4, 1e-6) && m1 < 0.15 && r1 > 0.73 && mw == 0 && Near(rw, 0.62, 1e-6), $"steel shines (metal {m0}, rough {r0}), rusted it doesn't ({m1:0.00}, {r1:0.00}), wood isn't metal");
	}

	static void Step(Bench b, Design g, double seconds, bool fire) {
		for (double t = 0; t < seconds; t += 1.0 / 60) { b.Keys(g, fire, false, false, false, false, false); b.Step(1f / 60); }
	}
}
