// The range demonstration (RangeShoot.cs, DemoRange.cs), measured: the practice range stands where the original's does;
// guns shot aimed at the paper hit it, from the hip they mostly don't; bullets take their time and drop; the kick settles;
// cases land on the floor; steel dings; a moving target is hit and stops nothing; the course counts 20 rounds, ends 3 s
// after the last and goes into the contract. Also walls in the shop (people keep out of them and walk round them), a
// customer's ID photo, depth corners on a leaned part, and an energy weapon's counter on the bench.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using static PolyGun.career;
using Mouse = Sandbox.Mouse;
using V2s = Vector2;

static partial class Run {
	static partial void RangeChecks() {
		Console.WriteLine("\n-- the range demonstration");
		D3 eye = new(-0.6, 0, 1.63), up = D3.Up;
		// stand at the line, look at `target`, and shoot `rounds` with a press every so often; reload and work the action as needed
		bool dbg = Environment.GetEnvironmentVariable("RANGEDBG") is string;
		RangeShoot Shoot(Design d, D3 target, int rounds, bool aimed, out double secs, int seed = 5, double lead = 0) {
			var R = new RangeShoot(d, new Bench(_ => { }), seed) { limit = rounds };
			R.bench.budgetMs = 0;   // (the same result on any computer)
			R.BuildPracticeRange(new D3(0, 0, 0));
			double dt = 1.0 / 60, t = 0, stuck = 0, since = 9, idle = 0; bool held = false; int before = 0;
			D3 f = (target - eye).Unit, u = D3.Cross(D3.Cross(f, up).Unit, f);
			for (; t < 150 && !R.Over && stuck < 25; t += dt) {
				R.Place(eye, f, u, dt);
				var S = R.bench.S;
				bool busy = sim.animPlaying(S);
				bool ready = R.shots < rounds && since > 0.7 && !busy && (R.aim > 0.999 || !aimed) && t > 1, press = false;
				bool any = (sim.seatedMag(S)?.rounds ?? 0) > 0 || S.bodies.Any(b => b.builtInMag && !b.gone && b.rounds > 0);
				if (held && since > 0.25) held = false;
				else if (ready && sim.chamberedCount(S) > 0 && idle < 6) { held = press = true; since = 0; }
				else if (ready && since > 1.2) { if (any || idle >= 6) R.bench.WorkAction(d); else R.Reload(); since = idle = 0; }
				R.bench.Keys(d, held, false, false, false, false, false);
				if (press) R.bench.FirePressed();
				Sandbox.Time.Delta = (float)dt;
				R.Step(dt, aimed);
				idle = R.shots != before ? 0 : idle + dt; stuck = R.shots != before || R.shots >= rounds ? 0 : stuck + dt; before = R.shots;
				since += dt;
				if (dbg && (int)(t / 0.25) != (int)((t - dt) / 0.25)) { var m = sim.seatedMag(S); Console.WriteLine($"  {t:F2} shots {R.shots} held {held} busy {busy} ch {sim.chamberedCount(S)} spent {S.spent} gap {sim.breechGap(S):F1} mag {m?.rounds} built {S.bodies.Where(b => b.builtInMag).Sum(b => b.rounds)} cocked {S.cocked} rounds {S.bodies.Count(b => b.isRound && !b.gone)} jam {S.malf} aim {R.aim:F2}"); }
			}
			secs = t;
			return R;
		}
		if (Environment.GetEnvironmentVariable("RANGEDBG") == "walls") { ShopWalls(); return; }
		if (dbg) { Shoot(loadPreset(Environment.GetEnvironmentVariable("RANGEDBG")), new D3(25, 0, 1.45), 6, true, out _); return; }
		D3 at25 = new(25, 0, 1.45), at7 = new(7, -3.2, 1.45);
		var r1 = Shoot(loadPreset("blowback"), new D3(7, -3.2, 1.45), 20, true, out double t1);
		CHECK(r1.papers.Count == 9 && r1.papers.Count(p => p.travel > 0) == 2 && r1.papers.Any(p => (p.at - at25).Len < 0.05) && r1.papers.Any(p => (p.at - at7).Len < 0.05), "the practice range: seven papers at 7, 15 and 25 m and two that slide across, where the original has them");
		CHECK(r1.shots == 20 && r1.hits >= DEMO_HITS && r1.Over && r1.HasPassed, $"the pistol aimed at 7 m: {r1.hits} of {r1.shots} on paper, the course over {t1:F0} s in");
		var tgt = r1.papers.First(p => (p.at - at7).Len < 0.05);
		double mx = tgt.holes.Average(h => h.side), my = tgt.holes.Average(h => h.up);
		CHECK(tgt.holes.Count == r1.hits && Math.Abs(mx) < 0.05 && Math.Abs(my) < 0.08, $"...the group's middle {mx * 100:F1} cm across and {my * 100:F1} cm up from where the sights pointed (sighted in at 25 m)");
		int landed = r1.cases.Count(k => k.rest);
		CHECK(r1.cases.Count >= 15 && landed >= r1.cases.Count - 1 && r1.cases.Where(k => k.rest).All(k => k.p.z < 1.0), $"...{r1.cases.Count} cases thrown out, {landed} lying down; the first {r1.cases[0].p.x - eye.x:F2} m ahead and {-r1.cases[0].p.y:F2} m to the right of you");
		var hip = Shoot(loadPreset("blowback"), at25, 20, false, out _);
		CHECK(hip.shots == 20 && hip.hits < DEMO_HITS, $"from the hip at 25 m: {hip.hits} of {hip.shots} on paper");
		foreach (var (key, x, who) in new[] { ("lesson:pistol", at25, "the lesson's pistol"), ("lesson:rifle", at25, "the lesson's turn-bolt rifle, worked by hand"), ("revolver", at25, "the revolver") }) {
			var r = Shoot(loadPreset(key), x, 20, true, out double secs);
			CHECK(r.shots == 20 && r.hits >= DEMO_HITS, $"{who} aimed at 25 m: {r.hits} of {r.shots} rounds on paper in {secs:F0} s ({(r.twoHands ? "in the shoulder" : "one hand")}, {r.mass:F1} kg)");
		}
		{   // recoil: up, and back down; a bullet in the air and its drop; steel; a mover
			var R = new RangeShoot(loadPreset("lesson:rifle"), new Bench(_ => { }), 3);
			R.BuildPracticeRange(new D3(0, 0, 0));
			D3 f = new(1, 0, 0);
			for (int i = 0; i < 120; i++) { R.Place(eye, f, up, 1 / 60.0); R.Step(1 / 60.0, true); }
			if (sim.chamberedCount(R.bench.S) == 0) { R.Reload(); for (int i = 0; i < 240; i++) { R.Place(eye, f, up, 1 / 60.0); R.Step(1 / 60.0, true); } }
			double top = 0; int n0 = R.shots;
			for (int i = 0; i < 90; i++) { R.Place(eye, f, up, 1 / 60.0); R.bench.Keys(R.design, i < 20, false, false, false, false, false); if (i == 0) R.bench.FirePressed(); R.Step(1 / 60.0, true); top = Math.Max(top, R.kickPitch); }
			CHECK(R.shots == n0 + 1 && top > 0.005 && Math.Abs(R.kickPitch) < top * 0.1 && Math.Abs(R.kickBack) < 0.002, $"a shot kicks the rifle up {top * 57.3:F1} degrees and it settles back");
			R.bullets.Clear();
			R.bullets.Add(new RangeShoot.Bullet { p = new D3(1.5, 4.8, 1.5), v = new D3(400, 0, 0), k = 0.0005, mass = 0.008, dia = 0.009 });
			double t = 0; while (R.bullets.Count > 0 && R.bullets[0].p.x < 41 && t < 1) { R.Step(1 / 240.0, true); t += 1 / 240.0; }
			double drop = R.bullets.Count > 0 ? 1.5 - R.bullets[0].p.z : -1;
			CHECK(R.bullets.Count > 0 && t > 0.098 && t < 0.11 && drop > 0.045 && drop < 0.06, $"a bullet at 400 m/s is 40 m out after {t * 1000:F0} ms and {drop * 100:F1} cm lower");
			R.bullets.Clear();
			R.bullets.Add(new RangeShoot.Bullet { p = new D3(47, 0, 1.15), v = new D3(400, 0, 0), k = 0.0005, mass = 0.008, dia = 0.009 });
			for (int i = 0; i < 6; i++) R.Step(1 / 60.0, true);
			CHECK(R.lastHit.StartsWith("Ding!") && R.bullets.Count == 0, $"a steel plate at 50 m: \"{R.lastHit}\"");
			var mover = R.papers.First(p => p.travel > 7);
			var was = mover.at; for (int i = 0; i < 60; i++) R.Step(1 / 60.0, true);
			double went = (mover.at - was).Len; int holes = mover.holes.Count;
			R.bullets.Add(new RangeShoot.Bullet { p = mover.at + new D3(-3, 0, 0.05), v = new D3(400, 0, 0), k = 0.0005, mass = 0.008, dia = 0.009 });
			R.Step(1 / 60.0, true);
			CHECK(went > 0.3 && mover.holes.Count == holes + 1 && R.lastHit.EndsWith("(moving)") && R.bullets.Count == 1, $"the far mover went {went:F1} m in a second; a bullet goes through it: \"{R.lastHit}\"");
			R.wall = (from, dir, len) => from.x < 5 && from.x + dir.x * len > 5 ? (true, (5 - from.x) / dir.x, new D3(-1, 0, 0)) : (false, len, dir);
			R.bullets.Clear(); int hits0 = R.papersHit;
			R.bullets.Add(new RangeShoot.Bullet { p = new D3(1.5, -3.2, 1.45), v = new D3(400, 0, 0), k = 0.0005, mass = 0.008, dia = 0.009 });
			for (int i = 0; i < 6; i++) R.Step(1 / 60.0, true);
			CHECK(R.bullets.Count == 0 && R.papersHit == hits0, "a wall of the scene's own in the way stops a bullet before the paper");
		}
		{   // the whole component as the scene runs it, and what it puts on the screen
			var shapes = new ShopShapes(new Sandbox.GameObject(null)) { keepLog = true };
			shapes.Begin(); DemoRange.DrawPaper(shapes, tgt); shapes.End();
			var hud = new RangeHud();
			hud.Update(r1, "");
			CHECK(shapes.Drawn == 7 + tgt.holes.Count && hud.demo.Text.Contains($"{r1.hits} hits on paper,  round 20 of 20") && hud.end.Text.Contains("impressed"), $"a paper drawn with its rings and {tgt.holes.Count} holes; the screen says: \"{hud.demo.Text}\"");
		}
		{   // the component itself, as the scene runs it: a few seconds with the trigger pressed each half second
			var keepFiles = files;
			var all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
			var dr = new DemoRange { Player = new Sandbox.PlayerController() };
			var go = new Sandbox.GameObject(null, true, "Range");
			typeof(Sandbox.GameObject).GetProperty("Components").SetValue(go, new Sandbox.ComponentList());
			typeof(Sandbox.Component).GetProperty("GameObject").SetValue(dr, go);
			void call(string m) => typeof(DemoRange).GetMethod(m, all).Invoke(dr, null);
			Sandbox.Time.Delta = 1 / 60f;
			call("OnStart");
			var cm = (Sandbox.ICameraModifier)dr;
			var v = new Sandbox.CameraView { FieldOfView = 80, ZNear = 4 };
			for (int i = 0; i < 180; i++) { call("OnUpdate"); cm.ModifyCamera(null, ref v); cm.PostCameraSetup(null, v); if (i % 30 == 20) for (int q = 0; q < 6; q++) { dr.shoot.bench.Keys(dr.shoot.design, true, false, false, false, false, false); if (q == 0) dr.shoot.bench.FirePressed(); dr.shoot.Step(1 / 60.0, false); } v = new Sandbox.CameraView { FieldOfView = 80, ZNear = 4 }; }
			files = keepFiles;
			CHECK(dr.shoot.shots >= 3 && dr.shoot.limit == 0 && dr.shoot.papers.Count == 9 && cm.CameraOrder == 200, $"the range on its own, without a demonstration: {dr.shoot.shots} shots fired in 3 s, {dr.shoot.cases.Count} cases out, no count kept");
		}
		DemoContract(r1.hits, r1.shots);
		ShopWalls();
		LeanedCorners();
		EnergyCounter();
	}

	// from the contract's button to the result in the contract
	static void DemoContract(int hits, int shots) {
		var keep = files;
		string dir = Path.Combine(Path.GetTempPath(), "polygun-range-" + Environment.ProcessId);
		Directory.CreateDirectory(dir);
		files = new DiskFiles(dir);
		var (t0, sd) = (CareerFiles.toast, CareerScreens.startDemo);
		try {
			CareerFiles.toast = _ => { };
			CareerFiles.careerBegin("Range test", 3);
			files.write("Blueprints/Demo pistol.json", G.designToJson(loadPreset("blowback")));
			CareerFiles.gunsStale = true;
			var C = CareerFiles.CAREER;
			C.contracts.Clear();
			var k = new Contract { id = 77, client = "County sheriff", qty = 2, pay = 9000, dueDay = C.day + 20, state = 4, delivered = "Demo pistol", demo = true, verdict = "It passed on the bench." };
			C.contracts.Add(k);
			var scr = new CareerScreens(); var im = new Im();
			int asked = 0;
			CareerScreens.startDemo = id => { if (DemoCall.Ask(id)) asked++; };
			scr.Open(0); scr.compTab = 3;
			im.Begin(new Sandbox.UI.Panel()); scr.Draw(im); im.End();
			im.Press("#btn:Range demonstration##demo77");
			im.Begin(new Sandbox.UI.Panel()); scr.Draw(im); im.End();
			bool needStock = asked == 0;
			C.stock["Demo pistol"] = 2;
			im.Press("#btn:Range demonstration##demo77");
			im.Begin(new Sandbox.UI.Panel()); scr.Draw(im); im.End();
			CHECK(needStock && asked == 1 && DemoCall.on && DemoCall.gun == "Demo pistol" && DemoCall.client == "County sheriff", "the contract's Range demonstration button: off without the copies in stock, then to the range with their gun");
			double money = C.money;
			DemoCall.Done(5, 9);   // left early
			bool still = C.contracts[0].state == 4 && C.money == money && DemoCall.verdict.Contains("5 hits in 9 rounds") && !DemoCall.on;
			DemoCall.Ask(77);
			DemoCall.Done(hits, shots);
			CHECK(still && C.contracts[0].state != 4 && C.money > money && DemoCall.verdict.Contains("went well"), $"leaving early falls short and can be tried again; {hits} hits: paid ${C.money - money:F0}, \"{DemoCall.verdict}\"");
			DemoCall.verdict = "";
		} finally {
			CareerFiles.careerLeave();
			(CareerFiles.toast, CareerScreens.startDemo) = (t0, sd);
			files = keep;
			try { Directory.Delete(dir, true); } catch (Exception) { }
		}
	}

	// the shop's real walls: a partition with a gap in it, and a wall close behind the queue
	static void ShopWalls() {
		bool dbg = Environment.GetEnvironmentVariable("RANGEDBG") == "walls";
		ShopPeople.Thing T(string type, double x, double z, double fx, double fz) => new ShopPeople.Thing { type = type, x = x, z = z, fx = fx, fz = fz };
		var things = new List<ShopPeople.Thing> {
			T("shop_door", 8, 3, -1, 0), T("shop_counter", 2.5, 3, 1, 0), T("shop_computer", 0.5, 0.5, 1, 0),
			T("station_bench", 0.5, 5.5, 1, 0), T("station_lathe", 2, 0.5, 0, -1), T("display_case", 3.5, 5.5, 0, -1),
		};
		// walls (x0, z0, x1, z1), 10 cm thick: a partition at x 5 open only for z 5..6, the outside walls with a doorway, a fence outside
		var walls = new[] { (4.95, -0.5, 5.05, 5.0), (7.95, -0.5, 8.05, 2.5), (7.95, 3.5, 8.05, 6.5), (-0.1, -0.1, 8.05, 0.0), (-0.1, 6.0, 8.05, 6.1), (10.5, -4, 10.6, 9.0) };
		bool cross(double ax, double az, double bx, double bz, double grow) {
			foreach (var (x0, z0, x1, z1) in walls) {
				double t0 = 0, t1 = 1; bool hit = true;
				foreach (var (o, d, lo, hi) in new[] { (ax, bx - ax, x0 - grow, x1 + grow), (az, bz - az, z0 - grow, z1 + grow) }) {
					if (Math.Abs(d) < 1e-12) { if (o <= lo || o >= hi) hit = false; continue; }
					double a = (lo - o) / d, b = (hi - o) / d;
					t0 = Math.Max(t0, Math.Min(a, b)); t1 = Math.Min(t1, Math.Max(a, b));
				}
				if (hit && t0 < t1) return true;
			}
			return false;
		}
		int asks = 0;
		bool blocked(double ax, double az, double bx, double bz) { asks++; return cross(ax, az, bx, bz, cross(ax, az, ax + 1e-9, az, 0.17) ? 0 : 0.17); }   // (as the game's: touching a wall already, only one right across counts)
		var c = newCareer(11);
		c.walkins.Clear(); c.staff.Clear();
		for (int i = 0; i < 16; i++) c.walkins.Add(new Walkin { id = 300 + i, name = "Customer " + (i + 1), prop = c.here });
		c.staff.Add(new Employee { name = "Machinist A", specialty = "machinist" });
		var free = ShopPeople.People(things, c);
		var spots = ShopPeople.People(things, c, blocked);
		bool inWall(ShopPeople.Spot s) => cross(s.x, s.z, s.x + 1e-6, s.z, 0.1);
		int badFree = 0, bad = 0;   // (links of the queue that go through a wall)
		var qf = free.Where(s => !s.staff).ToList(); var q = spots.Where(s => !s.staff).ToList();
		int line = 1; while (line < q.Count && Dist(q[line].x, q[line].z, q[line - 1].x, q[line - 1].z) < 0.81) line++;
		for (int i = 1; i < 6; i++) if (cross(qf[i - 1].x, qf[i - 1].z, qf[i].x, qf[i].z, 0)) badFree++;
		for (int i = 1; i < line; i++) if (cross(q[i - 1].x, q[i - 1].z, q[i].x, q[i].z, 0)) bad++;
		var st = spots.First(s => s.staff);
		CHECK(badFree > 0 && bad == 0 && line >= 4 && !spots.Any(inWall), $"with real walls the queue ({line} in line) turns along the partition instead of going through it ({badFree} went through before), nobody stands in a wall");
		CHECK(st.z > 0.9, $"the lathe faces a wall: its machinist stands on the side with room ({st.x:F1}, {st.z:F1})");
		var outs = q.Where(s => s.x > 8.2).ToList();
		CHECK(outs.Count > 2 && outs.All(s => s.x < 10.45) && outs.Skip(1).Any(s => Math.Abs(s.z - 3) > 0.7), $"{outs.Count} waiting outside turn along the fence: {string.Join(", ", outs.Select(s => $"({s.x:F1}, {s.z:F1})"))}");
		var people = new ShopPeople(null) { Blocked = blocked };
		double worst = 0; int through = 0; asks = 0; int frames = 0;
		var at = new Dictionary<int, (double, double)>();
		for (double t = 0; t < 60; t += 0.05, frames++) {
			people.Step(0.05f, things, c, (0, 0), 0);
			foreach (var (id, w) in people.walkers) {
				if (at.TryGetValue(id, out var o) && cross(o.Item1, o.Item2, w.x, w.z, 0)) { through++; if (dbg && through < 12) Console.WriteLine($"  {t:F2} #{id} {o} -> ({w.x:F2}, {w.z:F2}) goal ({w.gx:F2}, {w.gz:F2}) path {string.Join(" ", w.path)}"); }
				at[id] = (w.x, w.z);
			}
		}
		var want = ShopPeople.People(things, c, blocked).ToDictionary(s => s.person);
		foreach (var w in people.walkers.Values) worst = Math.Max(worst, Dist(w.x, w.z, want[w.person].x, want[w.person].z));
		CHECK(through == 0 && worst < 0.12, $"walking in from the door they all go round through the gap to their spots (the farthest {worst * 100:F0} cm off), never through a wall ({asks / frames} looks for walls a frame)");
		c.walkins[0].state = 1;
		double tOut = 0; through = 0;
		for (; tOut < 40 && people.walkers.ContainsKey(300); tOut += 0.05) {
			people.Step(0.05f, things, c, (0, 0), 0);
			foreach (var (id, w) in people.walkers) { if (at.TryGetValue(id, out var o) && cross(o.Item1, o.Item2, w.x, w.z, 0)) through++; at[id] = (w.x, w.z); }
		}
		CHECK(tOut < 40 && through == 0, $"served, the first walks back out round the partition ({tOut:F0} s) and the queue moves up");

		// the ID photo: none until the clothes have had a moment, then a picture on the card; the studio goes dark with the card
		var photos = new IdPhotos(null) { Citizen = Sandbox.Model.Builder.Create() };
		var keepP = IdCardPaper.Photo;
		IdCardPaper.Photo = w => photos.Of(w.name, w.id);
		var card = new IdCardPaper();
		var c2 = newCareer(5); var w1 = c2.walkins.First();
		card.Show(w1); bool first = card.HasPhoto;
		for (int i = 0; i < 60; i++) { photos.Step(1 / 60f); card.Show(w1); }
		bool got = card.HasPhoto; int n = photos.pictures;
		for (int i = 0; i < 240; i++) { photos.Step(1 / 60f); card.Show(w1); }
		int most = photos.pictures;
		for (int i = 0; i < 60; i++) photos.Step(1 / 60f);
		var w2 = new Walkin { id = w1.id + 1, name = "Somebody Else" };
		card.Show(w2); bool fresh = !card.HasPhoto;
		CHECK(!first && got && n >= 1 && most > n && most < 20 && fresh && photos.pictures == most, $"the ID photo: a silhouette at first, then their picture ({most} taken while the clothes load, none after); the next customer starts again");
		IdCardPaper.Photo = keepP;
	}

	static void LeanedCorners() {
		foreach (var (tx, ty, yaw, pitch) in new[] { (25.0, 0.0, 0f, 0f), (0.0, 30.0, 25f, 15f), (20.0, 15.0, 30f, 20f) }) {
			var w = new Workshop { doc = new Doc() };
			w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
			var cam = new OrthoCam(yaw, pitch);
			w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
			w.mode = Mode.Build;
			w.doc.Replace(loadPreset("blowback"), "");
			var b = Building.Block(w.doc.design, new V2(300, -40), new V2(340, -10), 0);
			b.tiltX = tx; b.tiltY = ty;
			w.doc.design.bodies.Add(b); w.doc.Commit();
			int i = w.doc.design.bodyIndex(b.id);
			w.SelectPart(i); w.SetTool(Tool.Push);
			Sandbox.Input.Keyboard.HeldKeys.Clear(); Sandbox.Input.Keyboard.HeldKeys.Add("alt");
			w.view.Update(w.doc.design, w.doc.version, false, null, true, w.sel, -1, null);
			// where the front corner at 300, -40 shows (leaned about the part's middle), and where 4 mm further out would be
			var c = centroidOf(b);
			var Rm = carve.mat3(); carve.tiltMatrix(b, Rm);
			double nz = b.z + b.thick / 2;
			V2s Scr(double x, double y, double z) {
				double qx = x - c.x, qy = y - c.y, qz = z - b.z;
				return cam.ProjF(Space.FromDesign(c.x + Rm[0][0] * qx + Rm[0][1] * qy + Rm[0][2] * qz, c.y + Rm[1][0] * qx + Rm[1][1] * qy + Rm[1][2] * qz, b.z + Rm[2][0] * qx + Rm[2][1] * qy + Rm[2][2] * qz)).Value;
			}
			var a0 = Scr(300, -40, nz); var a1 = Scr(294, -44, nz);
			Drag(w, a0, a1);
			Sandbox.Input.Keyboard.HeldKeys.Clear();
			b = w.doc.design.bodies[i];
			var N = new List<P3d>(); var F = new List<P3d>();
			depthRings(b, N, F);
			int moved = N.FindIndex(p => p.x < 299);
			double off = moved < 0 ? 99 : Math.Sqrt((N[moved].x - 294) * (N[moved].x - 294) + (N[moved].y + 44) * (N[moved].y + 44));
			CHECK(depthShaped(b) && moved >= 0 && off < 1.0 && F.All(p => Near(p.x, 300, 1e-6) || Near(p.x, 340, 1e-6)) && b.tiltX == tx && b.tiltY == ty,
			      $"a part leaned {tx:0}, {ty:0} degrees: its front corner dragged goes with the mouse in its own drawing (within {off:F2} mm), the back face stays");
		}
	}

	static void EnergyCounter() {
		var e = loadPreset("energy");
		var w = new Workshop { doc = new Doc() };
		w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
		w.bench = new Bench(_ => { });
		w.doc.Replace(e, ""); e = w.doc.design;
		int ci = e.bodies.FindIndex(b => b.counter);
		if (ci < 0) { ci = 0; e.bodies[0].counter = true; }
		w.mode = Mode.Test;
		w.bench.Build(e); w.bench.energy.Reset(e);
		w.view.Update(e, w.doc.version, false, w.bench.S, true, -1, -1, null);
		w.PanelDraw(); string full = w.lastCounter;
		Sandbox.Time.Delta = 1 / 60f;
		for (int f = 0; f < 90; f++) w.bench.energy.Frame(e, 1.0 / 60, true);
		w.PanelDraw(); string after = w.lastCounter;
		e.bodies[ci].cnt.show = "heat"; w.PanelDraw(); string hot = w.lastCounter;
		CHECK(full == e.energy.shots.ToString() && int.Parse(after) == w.bench.energy.Shown(e) && int.Parse(after) < e.energy.shots && hot.EndsWith("%") && int.Parse(hot.TrimEnd('%')) == (int)Math.Round(w.bench.energy.HeatPct) && hot != "0%",
		      $"an energy weapon's counter on the bench: {full}, then {after} after {w.bench.energy.shotsFired} shots; showing heat: {hot}");
	}
}
