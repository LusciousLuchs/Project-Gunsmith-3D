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

static class Run {
	static int fails;
	static void CHECK(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "ok:   " : "FAIL: ") + what); }

	static int Main(string[] args) {
		string refDir = args.Length > 0 ? args[0] : "../../../Tests/ref";
		string tmp = Path.Combine(Path.GetTempPath(), "polygun-gamerun-" + Environment.ProcessId);
		Directory.CreateDirectory(tmp);
		files = new DiskFiles(tmp);
		var toasts = new List<string>();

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

		try { Directory.Delete(tmp, true); } catch (Exception) { }
		Console.WriteLine(fails == 0 ? "\nAll passed" : $"\n{fails} failed");
		return fails == 0 ? 0 : 1;
	}

	static void Step(Bench b, Design g, double seconds, bool fire) {
		for (double t = 0; t < seconds; t += 1.0 / 60) { b.Keys(g, fire, false, false, false, false, false); b.Step(1f / 60); }
	}
}
