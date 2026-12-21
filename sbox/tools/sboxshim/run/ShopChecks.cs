// Career mode on foot (ShopPeople.cs, CounterPapers.cs, Displays.cs, Minigames.cs, UsMap.cs), measured: where the
// customers queue and the staff stand, customers walking in from the door to their spots and out again when served, the
// form and the ID as papers showing the walk-in's details (and the form fixed when handed back), the papers laid on the
// counter, guns on displays (a rack filled, a showpiece chosen, kept with the career), each machine's minigame marking
// the copy's step done (and stopping with nothing used, and a part left idle scrapped), and cities picked on the US map.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using static PolyGun.career;

static partial class Run {
	static partial void ShopChecks() {
		var keep = files;
		string dir = Path.Combine(Path.GetTempPath(), "polygun-shop-" + Environment.ProcessId);
		Directory.CreateDirectory(dir);
		files = new DiskFiles(dir);
		var thingsBefore = ShopThing.All.ToList();
		var (t0, d0, g0, l0, n0, h0) = (CareerFiles.toast, CareerFiles.openDesigner, CareerFiles.goTo, CareerFiles.leave, CareerFiles.newDay, CareerFiles.paperHelp);
		try { ShopPlay(); }
		finally {
			CareerFiles.careerLeave();
			ShopThing.All.Clear(); ShopThing.All.AddRange(thingsBefore);
			(CareerFiles.toast, CareerFiles.openDesigner, CareerFiles.goTo, CareerFiles.leave, CareerFiles.newDay, CareerFiles.paperHelp) = (t0, d0, g0, l0, n0, h0);
			files = keep;
			try { Directory.Delete(dir, true); } catch (Exception) { }
		}
	}

	static double Dist(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

	static void ShopPlay() {
		Console.WriteLine("\n-- career on foot");
		var toasts = new List<string>();
		CareerFiles.toast = t => toasts.Add(t);
		CareerFiles.openDesigner = (d, name) => { };
		CareerFiles.goTo = id => { CareerFiles.CAREER.here = id; };
		CareerFiles.leave = () => CareerFiles.careerLeave();
		CareerFiles.newDay = () => { };
		CareerFiles.paperHelp = 0;

		// 1. where the people stand: a shop 8 x 5 m, the door on the right, the counter facing it, two benches, a lathe,
		// a display case and a tall rack; 14 customers and two staff
		ShopPeople.Thing T(string type, double x, double z, double fx, double fz) => new ShopPeople.Thing { type = type, x = x, z = z, fx = fx, fz = fz };
		var things = new List<ShopPeople.Thing> {
			T("shop_door", 8, 3, -1, 0), T("shop_counter", 5, 3, 1, 0), T("shop_computer", 0.5, 0.5, 1, 0),
			T("station_bench", 0.5, 5.5, 1, 0), T("station_bench", 2, 5.5, 0, -1), T("station_lathe", 2, 0.5, 0, 1),
			T("display_case", 3.5, 5.5, 0, -1), T("display_tallrack", 5.5, 0.5, 0, 1),
		};
		var c = newCareer(11);
		c.walkins.Clear(); c.staff.Clear();
		for (int i = 0; i < 14; i++) c.walkins.Add(new Walkin { id = 100 + i, name = "Customer " + (i + 1), prop = c.here });
		c.staff.Add(new Employee { name = "Assembler B", specialty = "assembler" });
		c.staff.Add(new Employee { name = "Machinist A", specialty = "machinist" });
		var spots = ShopPeople.People(things, c);
		var cust = spots.Where(s => !s.staff).ToList();
		var staff = spots.Where(s => s.staff).ToList();
		ShopPeople.ZoneOf(things, out double zx0, out double zz0, out double zx1, out double zz1);
		bool insideZone(ShopPeople.Spot s) => s.x >= zx0 && s.x <= zx1 && s.z >= zz0 && s.z <= zz1;
		var outside = cust.Where(s => !insideZone(s)).ToList();
		bool atDisplay(ShopPeople.Spot s, int k) { var d = things[k]; return Dist(s.x, s.z, d.x + d.fx * 0.75, d.z + d.fz * 0.75) < 1e-6 && Math.Abs(Math.IEEERemainder(s.yaw - (Math.Atan2(d.fz, d.fx) * 180 / Math.PI + 180), 360)) < 1e-6; }
		var browsing = cust.Where(s => atDisplay(s, 6) || atDisplay(s, 7)).ToList();
		int line = cust.Count - browsing.Count - outside.Count;
		if (Environment.GetEnvironmentVariable("SHOPDBG") != null) foreach (var sp in spots) Console.WriteLine($"  {sp.name} {sp.x:F2} {sp.z:F2} {sp.yaw:F0} door {Dist(sp.x, sp.z, 8, 3):F2}");
		double closest = 1e9;
		for (int i = 0; i < spots.Count; i++) for (int j = 0; j < i; j++) closest = Math.Min(closest, Dist(spots[i].x, spots[i].z, spots[j].x, spots[j].z));
		double nearDoor = cust.Take(line).Min(s => Dist(s.x, s.z, 8, 3));   // (laid 1.1 m clear of it; pulled inside the shop, a little less)
		bool doorClear = nearDoor >= 1.0;
		var f0 = cust[0];
		CHECK(cust.Count == 14 && Dist(f0.x, f0.z, 5.75, 3) < 1e-9 && Math.Abs(Math.IEEERemainder(f0.yaw - 180, 360)) < 1e-9 && Dist(cust[1].x, cust[1].z, 6.55, 3) < 1e-9,
		      $"the first customer stands 0.75 m in front of the counter on the door's side, facing it; the next 0.8 m behind ({cust[1].x:F2}, {cust[1].z:F2})");
		CHECK(line >= 5 && browsing.Count == 2 && cust.IndexOf(browsing[0]) == line && outside.Count == cust.Count - line - 2 && doorClear && closest >= 0.55 - 1e-9,
		      $"the queue: {line} in line (turning before the door, none nearer it than {nearDoor:F2} m), the next 2 looking at the displays, {outside.Count} waiting outside; nobody closer than {closest:F2} m to anyone");
		CHECK(outside.Count > 0 && outside.Select((s, i) => Dist(s.x, s.z, 8 + 1.3 + 0.8 * i, 3) < 1e-9).All(b => b),
		      $"those waiting outside line up out of the door, 1.3 m and then 0.8 m apart: {string.Join(", ", outside.Select(s => $"({s.x:F1}, {s.z:F1})"))}");
		var mach = staff.FirstOrDefault(s => s.name == "Machinist A");
		var asm = staff.FirstOrDefault(s => s.name == "Assembler B");
		CHECK(staff.Count == 2 && mach != null && Dist(mach.x, mach.z, 2, 1.2) < 1e-9 && asm != null && Dist(asm.x, asm.z, 2, 4.8) < 1e-9 && staff.All(s => Dist(s.x, s.z, 1.2, 5.5) > 0.3),
		      "staff at the stations that suit them: the machinist at the lathe, the assembler at the second bench (you keep the first)");

		// 2. walking: they come in at the door and go to their spots; the one served walks out and the next moves up
		var people = new ShopPeople(null) { Citizen = Sandbox.Model.Builder.Create() };
		people.Step(0, things, c, (0, 0), 0);
		var walkers = people.walkers.Values.ToList();
		CHECK(walkers.Count == 16 && walkers.Where(w => !w.staff).All(w => Dist(w.x, w.z, 8, 3) < 1e-9) && walkers.Where(w => w.staff).All(w => w.path.Count == 0)
		      && walkers.All(w => w.go != null && w.body != null && w.anim != null && w.agent != null),
		      "customers come in at the front door, the staff are already at their stations; each one a citizen with the animation helper and a nav agent");
		double walk(double secs) { double t = 0; for (; t < secs; t += 0.05) { people.Step(0.05f, things, c, (0, 0), 0); people.Show(); } return t; }
		walk(40);
		var want = ShopPeople.People(things, c).ToDictionary(s => s.person);
		double worst = 0;
		foreach (var w in people.walkers.Values) worst = Math.Max(worst, Dist(w.x, w.z, want[w.person].x, want[w.person].z));
		var atCounter = people.AtCounter(things);
		var fw = people.walkers[100];
		var shown = fw.go.WorldPosition;
		CHECK(worst < 0.02 && people.walkers.Values.All(w => w.path.Count == 0) && atCounter?.person == 100
		      && Math.Abs(shown.x - fw.x * ShopPeople.IPM) < 1e-3 && Math.Abs(shown.y + fw.z * ShopPeople.IPM) < 1e-3,
		      $"after 40 s everyone stands at their spot (the farthest {worst * 1000:F0} mm off it); Customer 1 at the counter; the citizens drawn where they are");
		c.walkins[0].state = 1;   // (sold: they go)
		double tOut = 0;
		for (; tOut < 30 && people.walkers.ContainsKey(100); tOut += 0.05) people.Step(0.05f, things, c, (0, 0), 0);
		walk(25);
		var nw = people.walkers[101];
		CHECK(!people.walkers.ContainsKey(100) && Dist(nw.x, nw.z, 5.75, 3) < 0.02 && people.AtCounter(things)?.person == 101,
		      $"the one served walks out of the door ({tOut:F1} s) and Customer 2 moves up to the counter");

		// 3. the papers: the form and the ID show the walk-in's details; a form with mistakes handed back is put right
		var g = newCareer(5);
		var w1 = g.walkins.First(w => w.want == "gun");
		var form = new FormPaper();
		form.Show(w1, g.day);
		CHECK(form.Value("1. Full name") == w1.name && form.Value("5. Home address") == w1.address && form.Value("6. Date of birth") == w1.dob
		      && form.Value("2. Sex") == w1.sex && form.Value("7. Place of birth") == w1.birthPlace && form.Answers == w1.answers && form.Signed == w1.signedForm,
		      $"Form 7140 shows what {w1.name} wrote: address, date of birth, sex, place of birth, the {w1.answers.Length} answers, signed");
		w1.flaws = new List<string> { "unsigned", "address" }; w1.signedForm = false; w1.address = "12 Nowhere Lane, Nowhere Town";
		form.Show(w1, g.day);
		bool wrong = !form.Signed && form.Value("5. Home address") == "12 Nowhere Lane, Nowhere Town";
		bool fixedIt = fixForm(g, w1.id);
		form.Show(w1, g.day);
		CHECK(wrong && fixedIt && form.Signed && form.Value("5. Home address") == w1.idAddress && w1.flaws.Count == 0 && !fixForm(g, w1.id),
		      "a form left unsigned with the wrong address shows it; handed back, it's signed and the address is the ID's (and nothing more to fix)");
		var card = new IdCardPaper();
		card.Show(w1);
		CHECK(card.Value("NAME") == w1.idName && card.Value("DL NO.") == w1.idNumber && card.Value("EXP") == w1.idExpires && card.Value("DOB") == w1.idDob
		      && card.Value("ADDRESS") == w1.idAddress && card.Skin.r == IdCardPaper.SkinOf(w1.id).r,
		      $"the ID card shows the ID's name, number {w1.idNumber}, expiry, date of birth and address, the photo in their skin tone");
		var sh = new ShopShapes(null);
		int[] laid = new int[4];
		float[] at = { 0, 0.3f, 1.0f, 1.5f };
		for (int i = 0; i < 4; i++) { sh.Begin(); CounterPapers.Draw(sh, new global::Vector3(0, 0, 0), new global::Vector3(1, 0, 0), new global::Vector3(40, 0, 0), at[i]); sh.End(); laid[i] = CounterPapers.Laid; }
		CHECK(laid[0] == 0 && laid[1] == 1 && laid[2] == 2 && laid[3] == 2 && sh.Drawn > 4, $"at the counter the customer lays the form down, then the ID 0.7 s later ({string.Join(", ", laid)} papers at 0, 0.3, 1 and 1.5 s; {sh.Drawn} shapes)");

		// 4. a career for the screens: the papers on the counter screen, the displays, the machines, the map
		const string GUN = "Shop pistol";
		files.write(Doc.BLUEPRINTS + "/" + GUN + ".json", designToJson(loadPreset("blowback"), true));
		CareerFiles.careerBegin("Shop test", 3);
		Career C() => CareerFiles.CAREER;
		var cs = new CareerScreens();
		var im = new Im();
		var root = new Sandbox.UI.Panel();
		bool Frame() { im.Begin(root); bool r = cs.Draw(im); im.End(); return r; }
		var gw = C().walkins.First(w => w.want == "gun");
		C().walkins.Remove(gw); C().walkins.Insert(0, gw);
		gw.flaws = new List<string> { "unsigned" }; gw.signedForm = false;
		cs.Open(2); Frame(); Frame();
		var onScreen = FormPaper.Shown;
		bool unsignedShown = im.Has("#custom:form7140") && !onScreen.Signed && onScreen.Value("1. Full name") == gw.name;
		im.Press("#btn:fixform"); Frame(); Frame();
		bool signedNow = onScreen.Signed && gw.flaws.Count == 0;
		im.Press("#tabs:steps/#btn:tab1"); Frame();
		var cardOn = im.Has("#custom:idcard") ? IdCardPaper.Shown : null;
		CHECK(unsignedShown && signedNow && toasts.LastOrDefault() == "They fix it and hand it back." && cardOn?.Value("NAME") == gw.idName,
		      "the counter's Form tab shows the paper (unsigned), Hand it back puts it right; the ID tab shows the card");
		cs.Close(); Frame();

		// 5. guns on displays: a tall rack filled, a showpiece chosen and set still, all kept with the career
		ShopThing Put(ShopKind k, float x, float y) { var t = new ShopThing { Kind = k }; t.WorldPosition = new global::Vector3(x, y, 0); ShopThing.All.Add(t); return t; }
		var rack = Put(ShopKind.DisplayTallRack, 100, -50);
		var stand = Put(ShopKind.DisplayPedestal, 160, -50);
		Put(ShopKind.Counter, 0, 0);
		cs.OpenDisplay(rack); Frame();
		bool fillOffered = im.Has("#btn:fillplaces");
		im.Press("#btn:fillplaces"); Frame();
		var disp = new Displays(null);
		disp.Update(0, 0);
		var onRack = disp.placed.Where(p => p.t == rack).OrderBy(p => p.slot).ToList();
		double step = onRack.Count > 1 ? (onRack[1].at - onRack[0].at).Length : 0;
		CHECK(fillOffered && CareerFiles.displayGunCount(rack) == 6 && rack.Guns == string.Join("|", Enumerable.Repeat(GUN, 6)) && disp.GunsShown == 6 && onRack.All(p => p.mode == 2)
		      && Math.Abs(step - 0.168 * ShopPeople.IPM) < 1e-3 && onRack.All(p => p.at.z > 0.13 * ShopPeople.IPM),
		      $"Fill the empty places puts {GUN} in all 6 of the tall rack's places: 6 guns standing in it, {step / ShopPeople.IPM * 1000:F0} mm apart");
		cs.OpenDisplay(stand); Frame();
		im.Press("#combo:Showpiece##dispgun0"); Frame();
		im.Press("##opt1"); Frame();
		im.Press("#chk:Turns slowly##turns"); Frame();
		disp.Update(0, 0);
		var onStand = disp.placed.Where(p => p.t == stand).ToList();
		var here = propertyById(C(), C().here);
		CHECK(stand.Guns == GUN && !stand.Turns && onStand.Count == 1 && onStand[0].mode == 3 && Math.Abs(onStand[0].at.z - 1.18 * ShopPeople.IPM) < 1e-3 && disp.GunsShown == 7 && here.shown.Count == 8,
		      $"the showpiece stand: {GUN} picked from the list, set still; 7 guns on show, counted for the store with the showpiece twice ({here.shown.Count})");
		rack.Guns = ""; stand.Guns = ""; stand.Turns = true;
		Displays.Load();
		CHECK(CareerFiles.displayGunCount(rack) == 6 && stand.Guns == GUN && !stand.Turns && files.exists(CareerFiles.careerDir() + "/displays.txt"),
		      "the displays' guns are kept with the career and put back when it's loaded");
		cs.Close(); Frame();

		// 6. the machines: each minigame played through marks the copy's step done; Esc stops with nothing used; a part
		// left idle until the time runs out is scrapped (its material lost, the step still to do)
		var s = sheetOf(loadPreset("blowback"));
		s.name = GUN; s.rated = true;
		C().sheets[GUN] = s;
		C().money = 1e6;
		string why = null;
		bool started = startBuild(C(), GUN, 3, ref why);
		var kinds = s.steps.Select(n => n.kind).ToList();
		var m = new Minigame();
		var hud = new MiniHud();
		toasts.Clear();
		string firstKind = kinds.FirstOrDefault(k => k != "heat") ?? "";
		string stFirst = firstKind == "turn" ? "station_lathe" : firstKind == "weld" ? "station_weld" : firstKind == "fold" ? "station_press" : "station_mill";
		bool esc = m.Start(stFirst, new global::Vector3(0, 0, 0), new global::Vector3(1, 0, 0));
		double moneyEsc = C().money;
		m.Update(0.1f, new Minigame.Hands { held = true });
		m.Update(0.1f, new Minigame.Hands { esc = true });
		CHECK(started && esc && !m.on && C().money == moneyEsc && C().builds[0].doneSteps.Count == 0 && toasts.LastOrDefault() == "Stopped. Nothing used up: come back to it any time.",
		      $"a {firstKind} step started and stopped with Esc: nothing used up, still to do");
		m = new Minigame();
		m.Start(stFirst, new global::Vector3(0, 0, 0), new global::Vector3(1, 0, 0));
		double moneyIdle = C().money;
		for (int i = 0; i < 2000 && m.on; i++) { m.Update(0.05f, new Minigame.Hands()); hud.Update(m); }
		CHECK(m.last.scrapped && m.score < 0.15 && C().money < moneyIdle && stepPending(C(), 0, firstKind) && toasts.LastOrDefault()?.StartsWith("Scrapped: ") == true,
		      $"left idle for the minute: quality {m.score * 100:F0}%, scrapped ({CareerScreens.usd(moneyIdle - C().money)} of material), still to do");
		var played = new List<string>();
		foreach (var k in kinds) {
			string st = k == "mill" || k == "print" ? "station_mill" : k == "turn" ? "station_lathe" : k == "weld" ? "station_weld" : k == "fold" ? "station_press" : "station_furnace";
			int b = buildNeeding(C(), k);
			if (b < 0) continue;
			int doneBefore = C().builds[b].doneSteps.Count;
			int stockBefore = C().stock.TryGetValue(GUN, out int sb) ? sb : 0;
			m = new Minigame { botToEnd = true };
			if (!m.Start(st, new global::Vector3(0, 0, 0), new global::Vector3(1, 0, 0)) || m.kind != k) { played.Add(k + " (didn't start)"); continue; }
			for (int i = 0; i < 4000 && m.on; i++) { m.Update(0.1f, new Minigame.Hands()); hud.Update(m); }
			int stockAfter = C().stock.TryGetValue(GUN, out int sa) ? sa : 0;
			bool marked = m.last.done && (m.last.copyFinished ? stockAfter == stockBefore + 1 : C().builds[b].doneSteps.Contains(k) && C().builds[b].doneSteps.Count == doneBefore + 1);
			played.Add(sprintf("%s %d%%%s", k, (int)Math.Round(m.score * 100), marked ? "" : " NOT MARKED"));
		}
		CHECK(played.Count == kinds.Count && played.All(p => !p.Contains("NOT") && !p.Contains("didn't")) && (C().builds.Count == 0 || C().builds[0].qty == 2),
		      $"each machine's game played through marks the copy's step done: {string.Join(", ", played)}");
		var mf = new Minigame();
		mf.Start("station_mill", new global::Vector3(100, 50, 0), new global::Vector3(0, 1, 0));
		var from = mf.L(0.5f, 2.0f, 0.1f);
		var hitAt = mf.RayOn(from, new global::Vector3(0, 0, -1), 1.0f);
		var c0 = mf.L(0, 0, 0);
		CHECK(hitAt is Minigame.MV hv && Math.Abs(hv.x - 0.5f) < 1e-4f && Math.Abs(hv.y - 0.1f) < 1e-4f && Math.Abs(c0.x - 100) < 1e-4f && Math.Abs(c0.y - 50) < 1e-4f
		      && Math.Abs(mf.L(1, 0, 0).y - (50 + (float)ShopPeople.IPM)) < 1e-3f,
		      "the machine's own frame: its front 1 m along the way it faces, the mouse's ray met on its table where it should be");
		if (mf.on) mf.Update(0.1f, new Minigame.Hands { esc = true });

		// 7. the US map: a property placed by a click, and one bought in another city
		var map = new UsMapPanel("check");
		int got = -1;
		bool none = !map.Take(ref got);
		map.Pick(5);
		bool took = map.Take(ref got);
		CHECK(none && took && got == 5 && !map.Take(ref got) && map.PickedName == places.cities()[5].name + ", " + places.cities()[5].state
		      && Math.Abs(map.height - map.width * 26 / (59.5f * MathF.Cos(38 * MathF.PI / 180))) < 0.5f,
		      $"the US map: a click picks {map.PickedName} once; the map as wide as the lower 48 at their middle latitude ({map.width:F0} x {map.height:F0})");
		var p1 = C().props[0];
		p1.city = -1; p1.address = "";
		cs.Open(0); cs.compTab = 4; Frame();
		im.Press("#btn:Choose where it is##choose" + p1.id); Frame();
		UsMapPanel.Made["placeit"].Pick(7); Frame();
		CHECK(p1.city == 7 && p1.address.EndsWith(places.cityLine(7)) && propertyAddress(p1).Length > 0,
		      $"a property placed on the map: {p1.address}");
		int props = C().props.Count;
		UsMapPanel.Made["buycity"].Pick(9); Frame();
		im.Press("#btn:Buy##buyshack"); Frame();
		var np = C().props.Count > props ? C().props[^1] : null;
		CHECK(np != null && np.kind == "shack" && np.city == 9 && np.address.EndsWith(places.cityLine(9)) && toasts.LastOrDefault()?.StartsWith("Bought: Workshop shack at ") == true,
		      $"a workshop shack bought in the city picked on the map: {np?.address}");
		cs.Close(); Frame();
	}
}
