// The joint panel and joints in the view, worked the way a player would: numbers typed, buttons and lists pressed
// (Im.Press/Type stand in for the mouse), each change one undo step; and every example's joints drawn in the designer
// and on the bench.
using System;
using System.Collections.Generic;
using PolyGun;
using static PolyGun.G;

static partial class Run {
	static partial void JointChecks() {
		var w = new Workshop { doc = new Doc() };
		var dp = new DesignPanel(w);
		var im = new Im();
		var root = new Sandbox.UI.Panel();
		void Frame() { im.Begin(root); dp.Draw(im); im.End(); }
		Design D() => w.doc.design;
		int First(string type, Func<JointDef, bool> ok = null) {
			for (int i = 0; i < D().joints.Count; i++) if (D().joints[i].type == type && (ok == null || ok(D().joints[i]))) return i;
			return -1;
		}
		void Pick(int ji) { w.sel = -1; w.selJoint = ji; dp.tab = 0; Frame(); Frame(); }
		double Dist(V2 a, V2 b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

		// a pin: its diameter typed, its look picked from the list, another part put on it
		w.doc.Replace(loadPreset("blowback"), "");
		int pin = First("pin");
		Pick(pin);
		double dia0 = D().joints[pin].pinDia;
		bool typed = im.Type("#num:Diameter", "4.5");
		Frame();
		bool diaOk = Near(D().joints[pin].pinDia, 4.5, 1e-9);
		w.doc.Undo();
		CHECK(pin >= 0 && typed && diaOk && Near(D().joints[pin].pinDia, dia0, 1e-9), $"a pin's diameter typed as 4.5: {(diaOk ? "4.5" : "not taken")}, and one undo puts back {dia0}");
		Pick(pin);
		im.Press("#combo:Look"); Frame();
		bool listed = im.Has("#btn:Round heads##opt2");
		im.Press("#btn:Round heads##opt2"); Frame();
		CHECK(listed && D().joints[pin].pinHead == 2, $"its look picked from the list: round heads ({D().joints[pin].pinHead})");
		int more0 = D().joints[pin].more.Count;
		im.Press("#btn:+  Add a part to this pin"); Frame();
		CHECK(D().joints[pin].more.Count == more0 + 1, $"a part added to the pin: {more0} -> {D().joints[pin].more.Count} more");

		// a track: its length typed (the end by the rider stays), straightened level, and a frame part riding a moving one swapped
		int tr = First("track", j => j.path.Count == 2);
		Pick(tr);
		var j0 = D().joints[tr];
		V2 a0 = j0.path[0], b0 = j0.path[1], p0 = j0.p;
		bool aNear = Dist(a0, p0) <= Dist(b0, p0);
		double L0 = Dist(a0, b0);
		im.Type("#num:Length", sprintf("%g", L0 + 5)); Frame();
		var j1 = D().joints[tr];
		V2 keep = aNear ? j1.path[0] : j1.path[1], kept0 = aNear ? a0 : b0;
		CHECK(tr >= 0 && Near(Dist(j1.path[0], j1.path[1]), L0 + 5, 1e-6) && Dist(keep, kept0) < 1e-9,
		      $"a track's length typed {L0:0.##} -> {Dist(j1.path[0], j1.path[1]):0.##} mm, the end by the rider unmoved");
		j1.path[1] = new V2(j1.path[1].x, j1.path[1].y + 3); w.doc.Commit(); Pick(tr);
		im.Press("#btn:Level"); Frame();
		var j2 = D().joints[tr];
		CHECK(Near(j2.path[0].y, j2.p.y, 1e-9) && Near(j2.path[1].y, j2.p.y, 1e-9), "a crooked track made level with its rider's dot");
		int ia = D().bodyIndex(j2.a), ib = D().bodyIndex(j2.b);
		if (ia >= 0 && ib >= 0 && D().bodies[ia].@fixed != D().bodies[ib].@fixed) {
			if (!D().bodies[ia].@fixed) { (j2.a, j2.b) = (j2.b, j2.a); w.doc.Commit(); }
			Pick(tr);
			bool offered = im.Has("#btn:Make the moving part the rider");
			im.Press("#btn:Make the moving part the rider"); Frame();
			var j3 = D().joints[tr];
			CHECK(offered && !D().bodies[D().bodyIndex(j3.a)].@fixed && D().bodies[D().bodyIndex(j3.b)].@fixed, "a frame part riding in a moving part's track: offered, and swapped round");
		} else CHECK(false, "(the blowback example's two-point track joins a fixed and a moving part)");

		// a spring: its stiffness typed, a guide rod given and fitted
		int sp = First("spring", j => j.kind != "leaf");
		Pick(sp);
		im.Type("#num:Stiffness", "2.5"); Frame();
		bool kOk = Near(D().joints[sp].k, 2.5, 1e-9);
		bool hadGuide = !string.IsNullOrEmpty(D().joints[sp].guide);
		if (hadGuide) {   // (it rides on a drawn rod part: that's taken off in the Coil section's list first)
			im.Press("#sec:Coil"); Frame();
			im.Press("#combo:Guide rod part"); Frame();
			im.Press("#btn:None##opt0"); Frame();
		}
		bool guideOff = string.IsNullOrEmpty(D().joints[sp].guide);
		if (!D().joints[sp].rod) { im.Press("#sec:Guide rod"); Frame(); im.Press("#chk:Has a guide rod"); Frame(); }   // (the section opens first)
		bool rod = D().joints[sp].rod;
		im.Type("#num:Diameter##rod", "1.5"); Frame();
		bool rodDia = Near(D().joints[sp].rodDia, 1.5, 1e-9);
		im.Press("#btn:Fit it to the spring"); Frame();
		CHECK(sp >= 0 && kOk && guideOff && rod && rodDia && D().joints[sp].rodDia == 0 && D().joints[sp].rodLen == 0,
		      $"a spring's stiffness typed as 2.5 N/mm ({D().joints[sp].k}){(hadGuide ? ", its drawn guide rod part taken off," : "")} its own guide rod given, 1.5 mm across, then fitted to the coil");

		// a cam: its profile typed (only taken once Enter is pressed)
		w.doc.Replace(loadPreset("rotbarrel"), "");
		int cam = First("cam");
		Pick(cam);
		im.Type("#ind:Profile", "0:0, -2:0, -5:25"); Frame();
		var t = cam >= 0 ? D().joints[cam].table : new List<V2>();
		CHECK(cam >= 0 && t.Count == 3 && t[1].x == -2 && t[2].x == -5 && t[2].y == 25, "a cam's profile typed as 0:0, -2:0, -5:25: " + string.Join(", ", t.ConvertAll(q => $"{q.x:g}:{q.y:g}")));

		// deleting a joint from its panel
		int n0 = D().joints.Count;
		Pick(cam);
		im.Press("#btn:Delete joint"); Frame();
		CHECK(D().joints.Count == n0 - 1 && w.selJoint == -1, $"a joint deleted from its panel: {n0} -> {D().joints.Count}, nothing picked after");

		// every example's joints drawn: in the designer (one picked, its dots too) and on the bench, nothing changed by it
		int crashed = 0, drawnGuns = 0;
		long lines0 = Sandbox.DebugOverlaySystem.lines;
		w.bench = new Bench(_ => { });
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "belted", "derringer", "longrecoil", "straightpull", "rotbarrel", "energy", "energy:rail", "lesson:pistol", "lesson:rifle" }) {
			w.doc.Replace(loadPreset(key), "");
			string json = designToJson(D());
			try {
				w.mode = Mode.Build;
				for (int ji = -1; ji < D().joints.Count; ji++) { w.selJoint = ji; w.DrawJoints(); }
				w.mode = Mode.Test;
				w.bench.Build(D());
				w.DrawJoints();
				w.mode = Mode.Build;
				drawnGuns++;
			} catch (Exception e) { crashed++; Console.WriteLine($"   {key}: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
			if (designToJson(D()) != json) { crashed++; Console.WriteLine("   drawing the joints changed " + key); }
		}
		w.selJoint = -1;
		long drawn = Sandbox.DebugOverlaySystem.lines - lines0;
		CHECK(crashed == 0 && drawnGuns == 15 && drawn > 1000, $"every example's joints drawn in the designer and on the bench: {drawn} lines, {crashed} crashed or changed");
	}
}
