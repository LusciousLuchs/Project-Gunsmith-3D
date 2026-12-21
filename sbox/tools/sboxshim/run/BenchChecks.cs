// The test bench and attachments (Bench.cs, BenchPanel.cs, RelTest.cs, EnergyBench.cs, FitBench.cs, Workshop.Bench.cs,
// Workshop.Attach.cs, AttachmentPanel.cs), measured: Wiggle builds the gun empty and nothing fires; half speed runs half
// the physics time; a reliability run finishes and reports (from the card's button too); K holds the slide back when it's
// pulled, and without it a loaded magazine lets it go home; J turns the selector (and says so when there's none); T and
// N; an energy weapon fires and spends its charge; a new attachment saves to the Attachments folder; one fitted on a
// rail adds its weight to the rail on the bench, and a loadout brings it back; the reticle editor's starting reticles
// and its canvas add marks; the mount spot drags in the view.
using System;
using System.Collections.Generic;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V2s = global::Vector2;

static partial class Run {
	static partial void BenchChecks() {
		var toasts = new List<string>();
		Bench NewBench() => new Bench(t => toasts.Add(t)) { slowOnShot = false, budgetMs = 0 };

		// ---- Wiggle: empty, and the trigger does nothing
		var g = loadPreset("blowback");
		var b = NewBench();
		b.wiggle = true;
		b.Build(g);
		b.FirePressed();
		Step(b, g, 0.5, true);
		var mag = sim.seatedMag(b.S);
		CHECK(b.S.shots == 0 && !b.S.chambered && (mag == null || mag.rounds == 0), $"Wiggle: built empty and nothing fires ({b.S.shots} shots)");
		b.Reload(g);
		CHECK(b.S.shots == 0 && !b.S.chambered && toasts.Count > 0 && toasts[^1].StartsWith("Wiggle"), "Wiggle: R loads nothing and says why");
		b.wiggle = false;
		b.Build(g);
		b.Reload(g); b.WorkAction(g);
		Step(b, g, 0.6, false);
		b.FirePressed();
		Step(b, g, 0.4, true);
		CHECK(b.S.shots > 0, $"the Test bench built again loaded fires ({b.S.shots} shots)");

		// ---- speed: half speed runs half the physics time
		b = NewBench(); b.Build(g); Step(b, g, 1.0, false);
		double t1 = b.S.t;
		b = NewBench(); b.benchSpeed = 0.5f; b.Build(g); Step(b, g, 1.0, false);
		double t2 = b.S.t;
		CHECK(t1 > 0.9 && Math.Abs(t2 - t1 / 2) < 0.03, $"half speed: {t2:0.000} s of physics in a second (full speed {t1:0.000})");

		// ---- the reliability test
		var rel = new RelTest { rounds = 12 };
		toasts.Clear();
		rel.Start(loadPreset("blowback"));
		rel.Poll(t => toasts.Add(t));
		CHECK(rel.have && !rel.running && rel.report.fired >= 10 && toasts.Count == 1 && toasts[0].StartsWith("Reliability test done"),
		      $"a reliability run finishes and reports ({rel.report.fired} fired, {rel.report.jams} jams: {string.Join(" / ", toasts)})");

		// ---- K: the slide catch
		var h = loadPreset("blowback");
		h.breech.holdOpen = true;
		double PullAndLetGo(bool k) {
			var bb = NewBench();
			bb.Build(h);
			bb.Reload(h);
			Step(bb, h, 0.3, false);
			if (k) { bb.SlideCatch(true, true); bb.SlideCatch(false, false); }
			var slide = bb.S.bodies.FirstOrDefault(x => x.d != null && x.d.id == h.breech.breech);
			if (slide == null) return -1;
			double x0 = slide.x * 1000, y0 = slide.y * 1000;
			bb.Grab(slide, new V2(x0, y0));
			for (int f = 0; f < 40; f++) { bb.Pull(new V2(x0 - 45, y0)); bb.Keys(h, false, false, false, false, false, false); bb.Step(1f / 60); }
			bb.LetGo();
			Step(bb, h, 0.5, false);
			return bb.S.held ? sim.breechGap(bb.S) : 0;   // (mm)
		}
		double heldK = PullAndLetGo(true), heldNo = PullAndLetGo(false);
		CHECK(heldK > 5 && heldNo == 0, $"K: the slide pulled back stays back ({heldK:0.0} mm open); without K a loaded magazine lets it go home");
		b = NewBench(); b.Build(g); toasts.Clear();
		b.SlideCatch(true, true);
		CHECK(toasts.Count == 1 && toasts[0].StartsWith("This gun has no bolt catch"), "K on a gun with no bolt catch says so");

		// ---- J: the selector
		var j = loadPreset("blowback");
		j.breech.selector = new List<string> { "safe", "semi", "auto" };
		j.breech.fireMode = "semi";
		b = NewBench(); b.Build(j); toasts.Clear();
		b.Selector(j, true, true);
		CHECK(j.breech.fireMode == "auto" && b.S.design.breech.autoFire && toasts.Count == 1 && toasts[0] == "Selector: Auto", $"J turns the selector to its next position ({j.breech.fireMode})");
		b.Selector(j, true, true);
		CHECK(j.breech.fireMode == "safe", "and on round to Safe");
		b = NewBench(); b.Build(g); toasts.Clear();
		b.Selector(g, true, true);
		CHECK(toasts.Count == 1 && toasts[0].StartsWith("This gun has no"), $"J on a gun without one says so ({(toasts.Count > 0 ? toasts[0] : "")})");

		// ---- T and N
		b = NewBench(); b.Build(g); b.Reload(g); b.WorkAction(g);
		Step(b, g, 0.6, false);
		for (int k = 0; k < 3; k++) { b.FirePressed(); Step(b, g, 0.3, true); Step(b, g, 0.2, false); }
		int before = sim.seatedMag(b.S)?.rounds ?? -1;
		toasts.Clear();
		b.TopUp();
		CHECK(before >= 0 && sim.seatedMag(b.S).rounds > before && toasts.Count == 1 && toasts[0].StartsWith("Topped up"), $"T tops the magazine up ({before} -> {sim.seatedMag(b.S)?.rounds})");
		int loose = sim.looseMagazines(b.S);
		b.SpareMag(g);
		CHECK(sim.looseMagazines(b.S) == loose + 1, "N puts a spare magazine on the bench");

		// ---- an energy weapon on the bench
		var e = loadPreset("energy");
		b = NewBench(); b.Build(e); b.energy.Reset(e);
		int full = b.energy.Shown(e);
		for (int f = 0; f < 60; f++) b.energy.Frame(e, 1.0 / 60, true);
		CHECK(b.energy.shotsFired > 0 && b.energy.Shown(e) < full, $"an energy weapon fires on the bench ({b.energy.shotsFired} shots, charge {full} -> {b.energy.Shown(e)})");

		// ---- the bench's card, through the workshop
		var w = new Workshop { doc = new Doc() };
		w.bench = new Bench(w.Toast) { slowOnShot = false, budgetMs = 0 };
		w.doc.Replace(loadPreset("blowback"), "");
		w.mode = Mode.Build;
		w.WigglePressed();
		CHECK(w.mode == Mode.Test && w.bench.wiggle && w.bench.S != null && !w.bench.S.chambered, "the Wiggle button: the test view, empty");
		var root = new Sandbox.UI.Panel();
		var im = new Im();
		var bp = new BenchPanel(w);
		void Draw() { im.Begin(root); bp.Draw(im); im.End(); }
		Draw();
		CHECK(im.Has("#btn:Put it back as drawn") && im.Has("#btn:Back to designing it") && !im.Has("#btn:Run reliability test"), "the Wiggle card: put it back, back to designing, no firing tests");
		w.TestBenchPressed();
		CHECK(!w.bench.wiggle && w.mode == Mode.Test, "Test bench from Wiggle: built again, loaded");
		Draw();
		CHECK(im.Has("#btn:Run reliability test"), "the card has the reliability test");
		im.Press("#btn:Run reliability test");
		Draw();
		w.bench.rel.Poll(w.Toast);
		CHECK(w.bench.rel.have && w.bench.rel.report.attempts > 0, $"its button runs one ({w.bench.rel.report.fired} fired)");
		Draw();

		// ---- a new attachment, saved to the Attachments folder
		var aw = new Workshop { doc = new Doc() };
		aw.bench = new Bench(aw.Toast);
		aw.doc.NewAttachment();
		var att = aw.doc.design;
		var body = new BodyDef { id = "b", name = "Body", thick = 25 };
		body.pts = new List<V2> { new(0, -30), new(40, -30), new(40, 0), new(0, 0) };
		att.bodies.Add(body);
		att.name = "Red dot"; att.attach.clamp = 25;
		aw.doc.Commit();
		CHECK(att.attach.on && att.attach.job == "optic" && aw.doc.Save() && files.exists(Doc.ATTACHMENTS + "/Red dot.json"), "a new attachment saves to the Attachments folder");
		CHECK(FitBench.Files().Contains("Red dot") || FitBench.Files().Contains("Red dot.json"), "and the fitting bench lists it");

		// ---- the Attachment tab: the reticle's starting reticles, and its canvas
		aw.mode = Mode.Build;
		var cam = new OrthoCam(0, 0);
		aw.projectOverride = cam.ProjF;
		aw.rayOverride = cam.RayAt;
		var ap = new AttachmentPanel(aw);
		var aroot = new Sandbox.UI.Panel();
		var aim = new Im();
		void ADraw() { aim.Begin(aroot); ap.Draw(aim); aim.End(); }
		ADraw();
		CHECK(aim.Has("#btn:Scope") && aim.Has("#btn:Clear the reticle"), "the Attachment tab shows an optic's sight and reticle");
		aim.Press("#combo:##retpreset"); ADraw();
		aim.Press("#list:##retpreset/#btn:Crosshair##opt3"); ADraw();
		var rc = aw.doc.design.attach.optic.reticle;
		CHECK(rc.Count == 2 && rc[0].kind == 0 && rc[1].kind == 0, $"Start from... Crosshair: two lines ({rc.Count})");
		aim.Press("#btn:Clear the reticle"); ADraw(); ADraw();
		rc = aw.doc.design.attach.optic.reticle;
		CHECK(rc.Count == 2 && rc[0].kind == 1 && rc[1].kind == 2, "Clear the reticle: an empty one is the reflex sight's own again (autoAttach, as in the original)");
		aw.retTool = 1;
		var c = new V2s(Screen.Width - 12 - 360 - 16 - 140, 56 + 12 + 140);
		Mouse.Position = c + new V2s(28, -14);
		aw.ViewPressed(0); aw.MouseWork(); aw.ViewReleased(0);
		var rt = aw.doc.design.attach.optic.reticle;
		CHECK(rt.Count == 3 && rt[2].kind == 1 && Math.Abs(rt[2].x0 - 3.0) < 0.11 && Math.Abs(rt[2].y0 - 1.5) < 0.11, $"a click on the canvas puts a dot there ({(rt.Count > 2 ? rt[2].x0 + ", " + rt[2].y0 : "none")} mrad)");
		aw.retTool = 3;
		aw.ViewPressed(0); aw.MouseWork(); aw.ViewReleased(0);
		CHECK(aw.doc.design.attach.optic.reticle.Count == 2, "Erase takes it off again");
		// the mount spot dragged in the view
		aw.retAsk = 0;
		autoAttach(aw.doc.design);
		var at0 = aw.doc.design.attach.at;
		var s0 = Scr(cam, Space.FromDesign(at0.x, at0.y, aw.doc.design.attach.atZ));
		Drag(aw, s0, s0 + new V2s(OrthoCam.K * 12 / 25.4f, 0));
		var at1 = aw.doc.design.attach.at;
		CHECK(aw.doc.design.attach.atSet && Math.Abs(at1.x - at0.x - 12) < 0.6 && Math.Abs(at1.y - at0.y) < 0.6, $"the mount spot drags (+{at1.x - at0.x:0.0} mm)");

		// ---- fitted on a rail: its weight on the rail, and a loadout
		var gun = loadPreset("boltaction");
		var top = mounts.makeRail(new V2(-60, 9), new V2(100, 9), 0, 0); top.id = "railtop"; top.rail.@base = "rcv"; top.@fixed = true;
		gun.bodies.Add(top); weldParts(gun, "railtop", "rcv");
		var fb = new FitBench();
		var items = new List<fit.Item>();
		CHECK(FitBench.Load("Red dot", out fb.pickD), "the attachment reads back from its file");
		fb.pick = "Red dot";
		var ss = fit.sites(gun, items);
		int si = ss.FindIndex(x => x.rail);
		CHECK(si >= 0, "the gun's rail is a place to fit things");
		if (si < 0) return;
		fb.hoverOn = true; fb.hoverSite = si;
		fb.hoverAlong = fit.snapAlong(ss[si], 40);
		fb.hoverWhy = fit.check(gun, items, fb.pickD, ss[si], fb.hoverAlong);
		string msg = fb.Place(gun, items, false, out bool isMag);
		CHECK(items.Count == 1 && msg == null && !isMag, $"it fits on the rail ({fb.hoverWhy})");
		b = NewBench(); b.fitItems = items; b.Build(gun);
		var am = b.S.design.addMass;
		CHECK(am.Count == 1 && am[0].first == "railtop" && Math.Abs(am[0].second - FitBench.Mass(fb.pickD)) < 1e-9 && am[0].second > 0, $"on the bench its weight rides on the rail ({(am.Count > 0 ? am[0].second : 0):0.0} g)");
		CHECK(FitBench.SaveLoadout(gun, items, "Test loadout"), "the loadout saves");
		var items2 = new List<fit.Item>();
		string lm = FitBench.LoadLoadout(gun, items2, "Test loadout");
		CHECK(items2.Count == 1 && lm != null && lm.Contains("1 fitted"), $"and loads back ({lm})");
	}
}
