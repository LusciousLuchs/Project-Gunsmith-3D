// The view, snapping, units, settings, reference pictures and tutorials (Workshop.View.cs, Workshop.Refs.cs, Prefs.cs,
// SettingsScreen.cs, Tutorials.cs), worked with a pretend mouse, keyboard and camera: the snap step changes where a
// drawn block's corners land; mm | in changes what a length box shows and how a bare number typed in it is read;
// settings save to settings.json and load back (keys this port doesn't use are kept); a reference picture's known
// length scales it exactly about the first click and a level line turns it; the number pad and V look straight at a
// side; X-ray and cutaway ghost the right parts; a lesson's step is ticked off when it's done, and Do it for me builds
// every stage of the beginner pistol and the blowback lesson.
using System;
using System.Collections.Generic;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V3 = global::Vector3;
using V2s = global::Vector2;

static partial class Run {
	static partial void ViewChecks() {
		var w = new Workshop { doc = new Doc() };
		w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
		var cam = new OrthoCam(0, 0);
		w.projectOverride = cam.ProjF;
		w.rayOverride = cam.RayAt;
		w.mode = Mode.Build;
		w.doc.Replace(loadPreset("blank"), "");
		Design D() => w.doc.design;
		var keys = Sandbox.Input.Keyboard.HeldKeys;
		var pressed = Sandbox.Input.Keyboard.PressedKeys;
		keys.Clear(); pressed.Clear();
		void Press(string k) { pressed.Clear(); pressed.Add(k); w.Keys(); pressed.Clear(); }
		V2s At(double x, double y) => Scr(cam, Space.FromDesign(x, y, 0));
		bool OnStep(double v, double step) => Math.Abs(v / step - Math.Round(v / step)) < 1e-6;

		// ---- snapping: the same drag lands on the step's multiples
		double snap0 = Prefs.snap; bool snapOn0 = Prefs.snapOn;
		List<V2> DrawBlock(double step) {
			Prefs.snap = step; Prefs.snapOn = true;
			w.SetTool(Tool.Block);
			Sandbox.Time.Now += 1;
			Drag(w, At(303.3, 7.7), At(341.9, 23.2));
			var b = D().bodies[^1];
			var pts = b.pts.ToList();
			D().bodies.RemoveAt(D().bodies.Count - 1);
			w.SelectPart(-1);
			return pts;
		}
		var fine = DrawBlock(0.5);
		var coarse = DrawBlock(5);
		CHECK(fine.Count == 4 && fine.All(p => OnStep(p.x, 0.5) && OnStep(p.y, 0.5)), "view: a block drawn with a 0.5 mm snap has its corners on 0.5 mm");
		CHECK(coarse.Count == 4 && coarse.All(p => OnStep(p.x, 5) && OnStep(p.y, 5)), "view: a block drawn with a 5 mm snap has its corners on 5 mm");
		CHECK(Math.Abs(fine.Min(p => p.x) - 303.5) < 1e-6 && Math.Abs(coarse.Min(p => p.x) - 305) < 1e-6 && Math.Abs(coarse.Max(p => p.x) - 340) < 1e-6,
			$"view: the snap step moves where the block lands (0.5: {fine.Min(p => p.x)}, 5: {coarse.Min(p => p.x)}..{coarse.Max(p => p.x)})");
		Prefs.snapOn = false;
		CHECK(Prefs.Grid < 0.05, "view: snapping off leaves only a 0.01 mm grid");
		Prefs.snap = snap0; Prefs.snapOn = snapOn0;

		// ---- units: what a length box shows, and how a bare typed number is read
		bool imp0 = Prefs.imperial; int ml0 = Prefs.metricLen;
		Prefs.imperial = false; Prefs.metricLen = 0;
		string mmText = Units.LenShown("%.1f mm", 25.4);
		Prefs.metricLen = 1;
		string cmText = Units.LenShown("%.1f mm", 25.4);
		Prefs.metricLen = 0; Prefs.imperial = true;
		string inText = Units.LenShown("%.1f mm", 25.4);
		CHECK(mmText == null, $"view: in mm a length box keeps its own format, 25.4 mm ({mmText})");
		CHECK(cmText != null && cmText.StartsWith("2.5") && cmText.EndsWith(" cm"), $"view: in cm it shows cm ({cmText})");
		CHECK(inText != null && inText.Contains("1") && inText.Contains("in") && !inText.Contains("mm"), $"view: in inches it shows inches ({inText})");
		{
			var root = new Sandbox.UI.Panel();
			var im = new Im();
			double len = 10;
			void Frame() { im.Begin(root); im.Num("Length##lencheck", ref len, 1, "%.1f mm"); im.End(); }
			Frame();
			im.Type("#num:Length##lencheck", "2"); Frame();
			CHECK(Math.Abs(len - 50.8) < 1e-9, $"view: a bare 2 typed in inches is 50.8 mm ({len})");
			Prefs.imperial = false;
			im.Type("#num:Length##lencheck", "2"); Frame();
			CHECK(Math.Abs(len - 2) < 1e-9, $"view: a bare 2 typed in mm is 2 mm ({len})");
			im.Type("#num:Length##lencheck", "1/2 in"); Frame();
			CHECK(Math.Abs(len - 12.7) < 1e-9, $"view: 1/2 in typed in mm is 12.7 mm ({len})");
		}
		CHECK(Units.TryParseLen("1/16 in", out double sixteenth) && Math.Abs(sixteenth - 1.5875) < 1e-9, "view: a snap step of 1/16 in reads as 1.5875 mm");
		Prefs.imperial = imp0; Prefs.metricLen = ml0;

		// ---- settings: saved and loaded back, keys the port doesn't use kept
		files.write("settings.json", "{\n  \"volMaster\": 0.3,\n  \"shadows\": true\n}");
		Prefs.Load();
		Prefs.snap = 2.5; Prefs.shadows = false; Prefs.zoomSpeed = 1.5;
		Prefs.Save();
		Prefs.snap = 0.5; Prefs.shadows = true; Prefs.zoomSpeed = 1;
		Prefs.Load();
		CHECK(Prefs.snap == 2.5 && !Prefs.shadows && Prefs.zoomSpeed == 1.5, "view: settings save and load back");
		var saved = Json.parse(files.read("settings.json"), false);
		CHECK(saved != null && Math.Abs(saved.value("volMaster", 0.0) - 0.3) < 1e-9, "view: a setting the port doesn't use is kept in settings.json");
		{
			var ss = new SettingsScreen(w) { open = true, page = 0 };
			var root = new Sandbox.UI.Panel();
			var im = new Im();
			void Frame() { im.Begin(root); ss.Draw(im); im.End(); }
			Frame();
			CHECK(im.Press("#chk:Sun shadows"), "view: the Settings screen has Sun shadows");
			Frame();
			var j = Json.parse(files.read("settings.json"), false);
			CHECK(Prefs.shadows && j != null && j.value("shadows", false), "view: ticking Sun shadows on the Settings screen saves it");
			ss.page = 3; Frame();
			im.Press("#chk:Auto feed"); Frame();
			CHECK(Prefs.cheatAutoFeed && sim.cheats().autoFeed, "view: the Auto feed cheat reaches the physics");
			im.Press("#chk:Auto feed"); Frame();
			CHECK(!sim.cheats().autoFeed, "view: and off again");
			im.Press("#btn:Done##settingsdone"); Frame();
			CHECK(!ss.open, "view: Done closes the Settings screen");
		}
		Prefs.snap = 0.5; Prefs.zoomSpeed = 1; Prefs.shadows = true; Prefs.Save();

		// ---- reference pictures: a known length and a level line
		w.RefLoadSized(0, "side.png", 1000, 400);
		var r0 = w.RefOf(0);
		CHECK(r0.on && r0.mm > 0, "view: a side picture is placed");
		w.RefSetMode(0, 2);
		w.RefClick(new V2(10, 0)); w.RefClick(new V2(60, 0));
		CHECK(Math.Abs(w.RefMarkedMm - 50) < 1e-9, $"view: the marked length is 50 mm on the picture ({w.RefMarkedMm})");
		double u0 = (10 - r0.x) / r0.mm, v0 = (0 - r0.y) / r0.mm;
		w.RefApplyLength(127);
		var r1 = w.RefOf(0);
		CHECK(Math.Abs(r1.mm / r0.mm - 127.0 / 50) < 1e-12, $"view: the known length scales the picture exactly ({r1.mm / r0.mm})");
		CHECK(Math.Abs((10 - r1.x) / r1.mm - u0) < 1e-9 && Math.Abs((0 - r1.y) / r1.mm - v0) < 1e-9, "view: about the first click");
		CHECK(w.refMode == 0, "view: and the step ends");
		w.RefSetMode(0, 3);
		w.RefClick(new V2(0, 0)); w.RefClick(new V2(100, 5));
		CHECK(Math.Abs(w.RefOf(0).angle + Math.Atan2(5, 100) * 180 / Math.PI) < 1e-9, $"view: a level line turns the picture ({w.RefOf(0).angle:F3} degrees)");
		CHECK(w.RefOf(0).on, "view: the picture is kept with the design");
		w.SetRef(0, new RefPicture());

		// ---- looking straight at a side
		Press("KP_7");
		CHECK(w.ortho && Math.Abs(w.pitch - 90) < 1e-4, "view: 7 on the number pad looks from above, flat on");
		Hold("ctrl"); Press("KP_3"); keys.Clear();
		CHECK(w.ortho && Math.Abs(w.yaw + 90) < 1e-4 && Math.Abs(w.pitch) < 1e-4, "view: Ctrl+3 looks from the left");
		Press("v");
		CHECK(w.ortho && w.SideOn, "view: V looks at the side");
		Press("v");
		CHECK(!w.ortho, "view: V again goes back to 3D");
		Press("KP_5");
		CHECK(w.ortho, "view: 5 switches to flat on");
		Press("KP_5");
		CHECK(!w.ortho, "view: and back");
		void Hold(params string[] k) { keys.Clear(); foreach (var x in k) keys.Add(x); }

		// ---- X-ray and cutaway
		{
			var g = loadPreset("blowback");
			bool xray0 = w.xray;
			w.xray = false; w.cutaway = false;
			bool none = Enumerable.Range(0, g.bodies.Count).All(i => g.bodies[i].opacity < 0.99 || w.GhostAlpha(g, i, 1, false) >= 0.99f);
			w.cutaway = true;
			int cut = Enumerable.Range(0, g.bodies.Count).Count(i => g.bodies[i].opacity >= 0.99 && w.GhostAlpha(g, i, 1, false) < 0.5f);
			w.cutaway = false;
			CHECK(none, "view: without X-ray or cutaway every solid part is solid");
			CHECK(cut > 0, $"view: cutaway ghosts the near skin ({cut} parts)");
			Press("x");
			CHECK(w.xray, "view: X turns X-ray on");
			Press("c");
			CHECK(w.cutaway, "view: C turns cutaway on");
			Press("c"); w.xray = xray0;
		}

		// ---- tutorials: a step ticked off, and Do it for me
		var t = new Tutorials(w);
		w.tut = t;
		CHECK(t.lessons.Count == 28 && t.lessons.Sum(l => l.steps.Count) > 200, $"view: the lessons are there ({t.lessons.Count})");
		int camL = t.lessons.FindIndex(l => l.id == "camera");
		t.Start(camL);
		CHECK(D().bodies.Count > 0 && t.lesson == camL, "view: a lesson opens a blank frame");
		int sideStep = t.Now.steps.FindIndex(s => s.title == "Side view");
		t.EnterStep(sideStep);
		Sandbox.Time.Now += 1; t.Tick();
		CHECK(!t.stepDone, "view: the side view step isn't done before V");
		Press("v");
		t.Tick();
		CHECK(t.stepDone, "view: pressing V ticks off the side view step");
		Sandbox.Time.Now += 2; t.Tick();
		CHECK(t.step == sideStep + 1, "view: and the lesson moves on");
		t.Close();
		foreach (var id in new[] { "gun_pistol", "act_blowback" }) {
			int li = t.lessons.FindIndex(l => l.id == id);
			CHECK(li >= 0, $"view: lesson {id} is there");
			if (li < 0) continue;
			t.Start(li);
			int stages = 0, built = 0, before = 0;
			for (int s = 0; s < t.Now.steps.Count; s++) {
				var st = t.Now.steps[s];
				if (st.act == null) continue;
				t.EnterStep(s);
				stages++;
				if (t.CurrentStageDone()) before++;
				st.helper?.Invoke();
				if (t.CurrentStageDone()) built++;
			}
			CHECK(stages > 3 && before == 0 && built == stages, $"view: {id}: Do it for me builds every stage ({built} of {stages}, {before} done before)");
			t.Close();
		}
		t.Close();
		w.tut = null;
		Prefs.tutorialsDone = ""; Prefs.Save();
		w.SetOrtho(false);
	}
}
