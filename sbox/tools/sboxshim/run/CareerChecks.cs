// Career mode's screens (Code/Game/CareerScreens.cs) and files (CareerFiles.cs), worked as a player would: a career
// started from the list, a gun from Blueprints rated on the bench and built (its steps done at the machines), every
// screen drawn for several days, ammunition bought and sold, a cleaning job taken in, a gun sold over the counter after
// the paperwork, a contract taken and one turned down, the day ended at the door, and the career saved and loaded again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PolyGun;
using static PolyGun.G;
using static PolyGun.career;

static partial class Run {
	static partial void CareerChecks() {
		var keep = files;
		string dir = Path.Combine(Path.GetTempPath(), "polygun-career-" + Environment.ProcessId);
		Directory.CreateDirectory(dir);
		files = new DiskFiles(dir);
		try { CareerPlay(); }
		finally { files = keep; try { Directory.Delete(dir, true); } catch (Exception) { } }
	}

	static void CareerPlay() {
		Console.WriteLine("\n-- career mode");
		var toasts = new List<string>();
		int designers = 0, leaves = 0, days = 0;
		CareerFiles.toast = t => toasts.Add(t);
		CareerFiles.openDesigner = (d, name) => designers++;
		CareerFiles.leave = () => { leaves++; CareerFiles.careerLeave(); };
		CareerFiles.goTo = id => { CareerFiles.CAREER.here = id; };
		CareerFiles.newDay = () => days++;
		CareerFiles.paperHelp = 0;
		var cs = new CareerScreens();
		var im = new Im();
		var root = new Sandbox.UI.Panel();
		bool Frame() { im.Begin(root); bool r = cs.Draw(im); im.End(); return r; }
		Career C() => CareerFiles.CAREER;
		const string GUN = "Test pistol";
		files.write(Doc.BLUEPRINTS + "/" + GUN + ".json", designToJson(loadPreset("blowback"), true));
		files.write(Doc.BLUEPRINTS + "/Not a gun.json", "{ nothing }");

		// 1. the list of careers: none yet; a new one started, with its home in the third city on the list
		cs.Open(4); Frame();
		CHECK(im.Has("#btn:startcareer") && CareerFiles.careerSlots().Count == 0 && !CareerFiles.active, "the list of careers: empty, a Start button");
		im.Type("#ind:Your shop's name##cname", "Test shop"); Frame();
		UsMapPanel.Made["newcity"].Pick(2); Frame();   // (a click on the map's third city)
		im.Press("#btn:startcareer"); bool still = Frame();
		CHECK(!still && CareerFiles.active && CareerFiles.careerName() == "Test shop" && C().props.Count == 1 && C().props[0].city == 2 && files.exists("Career/Test shop/career.json"),
		      $"started 'Test shop' in {places.cityLine(2)}: day {C().day}, {CareerScreens.usd(C().money)}, saved");

		// 2. the shop's things, as a map's maker places them: the workstations, the counter and the store's rating
		var things = new List<ShopThing>();
		void put(ShopKind k, string guns = "", string decor = "") => things.Add(new ShopThing { Kind = k, Guns = guns, Decor = decor });
		put(ShopKind.Computer); put(ShopKind.Bench); put(ShopKind.Mill); put(ShopKind.Counter); put(ShopKind.Door);
		put(ShopKind.DisplayCabinet, GUN + "||"); put(ShopKind.DisplayPedestal); put(ShopKind.Decor, "", "plant"); put(ShopKind.Decor, "", "poster"); put(ShopKind.Light); put(ShopKind.Light);
		CareerFiles.careerNoteThings(things, C().here);
		var here = propertyById(C(), C().here);
		var tips = new List<string>();
		double stars = CareerFiles.storeRating(things, tips);
		CHECK(here.stations.TryGetValue("bench", out int nb) && nb == 1 && here.stations["mill"] == 1 && here.stations["counter"] == 1 && C().stations["counter"] == 1
		      && Near(here.rating, stars) && stars > 1.5 && stars < 4 && here.shown.Count == 1,
		      $"workstations counted from the shop's things (bench, mill, counter); store rating {stars:F2} with {here.shown.Count} gun on display; tips: {string.Join("; ", tips)}");
		CHECK(ShopThing.thingOf(ShopThing.TypeOf(ShopKind.Computer)) == 0 && ShopThing.thingOf(ShopThing.TypeOf(ShopKind.Bench)) == 1 && ShopThing.thingOf(ShopThing.TypeOf(ShopKind.Counter)) == 2
		      && ShopThing.thingOf(ShopThing.TypeOf(ShopKind.Door)) == 3 && ShopThing.thingOf(ShopThing.TypeOf(ShopKind.Cnc)) == 1 && ShopThing.thingOf(ShopThing.TypeOf(ShopKind.DisplayCase)) < 0,
		      "the computer, a workstation (a machine too), the counter and the door each open their screen; a display opens nothing");

		// 3. every screen drawn, every tab of the computer
		int drawn = 0;
		void drawAll() {
			foreach (int t in new[] { 0, 1, 2, 3 }) {
				cs.Open(t);
				if (t == 0) for (int tab = 0; tab < 5; tab++) { cs.compTab = tab; Frame(); Frame(); drawn++; }
				else { Frame(); Frame(); drawn++; }
			}
			cs.Open(5, "station_mill"); Frame(); drawn++;
			cs.Close(); Frame();
		}
		drawAll();
		CHECK(drawn == 9, "every screen drawn on day one: the computer's five tabs, the workbench, the counter, the door, a machine");

		// 4. the workbench: the gun from Blueprints (the file that isn't a gun left out), rated on the bench, the Designer
		cs.Open(1); Frame();
		CHECK(CareerFiles.careerGuns().Count == 1 && im.Has("#btn:Rate on the bench##rate:" + GUN), $"your guns: {CareerFiles.careerGuns().Count} ({GUN}), not rated yet");
		im.Press("#btn:Rate on the bench##rate:" + GUN); Frame(); Frame();
		var sheet = C().sheets.TryGetValue(GUN, out var sh) ? sh : null;
		CHECK(sheet != null && sheet.rated && sheet.fired > 0 && toasts.LastOrDefault()?.StartsWith("Rated the " + GUN) == true, "rated on the bench: " + toasts.LastOrDefault());
		im.Press("#btn:Designer##des:" + GUN); Frame();
		CHECK(designers == 1 && cs.thing < 0, "Designer opens the gun in the designer (and closes the screen)");

		// 5. copies built: two started, every step done by hand at the machines (each minigame played through by its bot)
		cs.Open(1); Frame();
		im.Type("#num:Copies##q:" + GUN, "2"); Frame();
		double before = C().money;
		im.Press("#btn:Build##build:" + GUN); Frame();
		CHECK(C().builds.Count == 1 && C().builds[0].qty == 2 && C().money < before, $"2 copies started: {CareerScreens.usd(before - C().money)} of material, " + toasts.LastOrDefault());
		int steps = 0;
		double scored = 0;
		void atMachines() {   // every step of every copy on the bench, done by hand, machine by machine until none is waiting
			for (int pass = 0; pass < 20; pass++) {
				bool any = false;
				foreach (var st in new[] { "station_mill", "station_lathe", "station_weld", "station_press", "station_furnace" })
					while (CareerScreens.machinePrompt(st).Length > 0 && steps < 400) {
						var m = new Minigame { botToEnd = true };
						if (!m.Start(st, new global::Vector3(0, 0, 0), new global::Vector3(1, 0, 0))) break;
						for (int i = 0; i < 4000 && m.on; i++) m.Update(0.1f, new Minigame.Hands());
						scored += m.score;
						steps++; any = true;
					}
				if (!any) break;
			}
		}
		atMachines();
		int stock = C().stock.TryGetValue(GUN, out int sk) ? sk : 0;
		CHECK(stock == 2 && C().builds.Count == 0 && steps > 0, $"{steps} steps played at the machines (quality {scored / Math.Max(1, steps) * 100:F0}% on average): {stock} copies in stock ({toasts.LastOrDefault()})");
		cs.Open(5, "station_mill"); Frame();
		CHECK(im.Has("#btn:toguns") && !im.Has("#btn:startmini"), "a machine with nothing waiting says so, and offers Your guns");
		cs.Open(1); Frame();
		im.Press("#btn:Sell online##list:" + GUN); Frame();
		CHECK(C().listings.Count == 1 && C().listings[0].gun == GUN && C().listings[0].price > 0, $"listed online at {CareerScreens.usd(C().listings.Count > 0 ? C().listings[0].price : 0)}");

		// 6. the online store: a new price, taken down and put up again
		cs.Open(0); cs.compTab = 1; Frame();
		im.Type("#num:Price##price0", "777"); Frame();
		im.Press("#chk:" + GUN + "##on0"); Frame();
		bool down = !C().listings[0].active;
		im.Press("#chk:" + GUN + "##on0"); Frame();
		CHECK(Near(C().listings[0].price, 777) && down && C().listings[0].active, "GunBench: priced at $777, taken down and listed again");
		im.Press("#chk:" + GUN + "##on0"); Frame();   // (and down again: the copies wait for the counter)

		// 7. supplies: ammunition ordered and priced
		cs.compTab = 2; Frame();
		int ammo = C().ammo; before = C().money;
		im.Press("##ammo10"); Frame();
		CHECK(C().ammo == ammo + 10 && Near(before - C().money, 10 * AMMO_COST), $"ordered 10 boxes of ammunition: {C().ammo} in stock, {CareerScreens.usd(before - C().money)}");
		im.Type("#num:Your price a box##ammoprice", "30"); Frame();
		im.Press("##acc10"); Frame();
		CHECK(Near(C().ammoPrice, 30) && C().accessories >= 14, $"ammunition at $30 a box; accessories {C().accessories}");
		im.Press(")##buy" + machineKinds()[0].id); Frame();
		CHECK(toasts.LastOrDefault()?.Length > 0, "buying a machine answers: " + toasts.LastOrDefault());

		// 8. contracts: one taken on, the other turned down
		cs.compTab = 3; Frame();
		var offers = C().contracts.Where(k => k.state == 0).Select(k => k.id).ToList();
		CHECK(offers.Count >= 2, $"{offers.Count} contract offers on day one");
		if (offers.Count >= 2) {
			im.Press("#btn:Take it on##take" + offers[0]); Frame();
			im.Press("#btn:Turn it down##down" + offers[1]); Frame();
			var k0 = C().contracts.First(k => k.id == offers[0]); var k1 = C().contracts.First(k => k.id == offers[1]);
			CHECK(k0.state == 1 && k1.state == 3 && im.Has("#combo:Gun##cg" + offers[0]), $"took on '{k0.title}' (a gun to pick and Deliver), turned down '{k1.title}'");
			im.Press("#combo:Gun##cg" + offers[0]); Frame();
			im.Press("##opt1"); Frame();
			CHECK(im.Has("#btn:Deliver##deliver" + offers[0]), $"picked the {GUN} for it ({stock} built, they want {k0.qty})");
		}

		// 9. properties & staff
		cs.compTab = 4; Frame();
		im.Press("#combo:Use it as##role" + C().here); Frame(); im.Press("##opt0"); Frame();
		bool store = propertyById(C(), C().here).role == "store";
		im.Press("#combo:Use it as##role" + C().here); Frame(); im.Press("##opt2"); Frame();
		CHECK(store && propertyById(C(), C().here).role == "both", "your garage made a store, then a store and workshop again");
		int staff = C().staff.Count;
		im.Press("#btn:Hire##hire0"); Frame();
		CHECK(C().staff.Count == staff + 1 || toasts.LastOrDefault()?.StartsWith("Can't") == true, "hiring answers: " + toasts.LastOrDefault());

		// 10. the counter: an ammunition customer served, a cleaning job taken in
		cs.Open(2); Frame();
		var ammoW = C().walkins.FirstOrDefault(w => w.state == 0 && w.want == "ammo");
		var cleanW = C().walkins.FirstOrDefault(w => w.state == 0 && w.want == "cleaning");
		CHECK(ammoW != null && cleanW != null, "the counter on day one: someone after ammunition and someone with a gun to clean");
		if (ammoW != null) {
			im.Press("#btn:w" + ammoW.id); Frame();
			before = C().money; ammo = C().ammo;
			im.Press("#btn:sellsupplies"); Frame();
			CHECK(ammoW.state == 1 && C().ammo < ammo && C().money > before, $"sold {ammo - C().ammo} box(es) of ammunition to {ammoW.name} for {CareerScreens.usd(C().money - before)}");
		}
		if (cleanW != null) {
			im.Press("#btn:w" + cleanW.id); Frame();
			im.Press("#btn:takein"); Frame();
			CHECK(cleanW.state == 1 && C().jobs.Count == 1, $"took in {cleanW.name}'s {cleanW.theirGun} to clean");
		}

		// 11. the paperwork by hand and a sale; another customer's paperwork done with one button. Day by day until someone
		//     wants what's in stock (each day ended at the front door; more copies built if the stock runs out).
		bool sold = false, oneButton = false, sawForm = false, sawId = false;
		int startDay = C().day, ended = 0, soldDay = 0;
		int inStock() => C().stock.TryGetValue(GUN, out int n) ? n : 0;
		for (int day = 0; day < 25 && !(sold && oneButton && ended >= 3); day++) {   // (at least three days played)
			if (inStock() == 0) {   // (more copies: started at the workbench, made at the machines)
				cs.Open(1); Frame();
				im.Type("#num:Copies##q:" + GUN, "2"); Frame();
				im.Press("#btn:Build##build:" + GUN); Frame();
				atMachines();
			}
			foreach (var w in C().walkins.Where(w => w.state == 0 && w.want == "gun" && w.prop == C().here).ToList()) {
				if ((sold && oneButton) || inStock() == 0) break;
				cs.Open(2); Frame();
				im.Press("#btn:w" + w.id); Frame();
				bool byHand = !sold;
				if (!byHand) {   // Paperwork: Do it for me
					CareerFiles.paperHelp = 2; Frame();
					im.Press("#btn:dopaperwork"); Frame();
					CareerFiles.paperHelp = 0;
					if (w.@checked && !oneButton) { oneButton = true; CHECK(true, $"day {C().day}: {w.name}'s paperwork done with one button: {w.result}"); }
				} else {
					im.Press("#tabs:steps/#btn:tab0"); Frame();
					sawForm |= im.Has("#btn:fixform");
					im.Press("#btn:fixform"); Frame();
					im.Press("#tabs:steps/#btn:tab1"); Frame();
					sawId |= im.Has("#btn:scanid");
					im.Press("#btn:scanid"); Frame();
					im.Press("#tabs:steps/#btn:tab2"); Frame();
					string nm = w.idName;
					int sp = nm.IndexOf(' ');
					im.Type("#ind:Last name##check0", nm.Substring(nm.LastIndexOf(' ') + 1));
					im.Type("#ind:First name##check1", sp < 0 ? nm : nm.Substring(0, sp));
					im.Type("#ind:Date of birth (MM/DD/YYYY)##check2", w.idDob);
					im.Type("#ind:ID number##check3", w.idNumber); Frame();
					im.Press("#btn:submitcheck"); Frame();
					if (!w.@checked) CHECK(false, $"the check typed in for {w.name} went through ({string.Join(", ", w.typed)})");
				}
				if (!w.@checked) continue;
				if (w.result != "PROCEED") { im.Press("#btn:police"); Frame(); continue; }
				im.Press("#tabs:steps/#btn:tab3"); Frame();
				im.Press("#combo:Gun##sellgun"); Frame();
				im.Press("##opt1"); Frame();
				im.Type("#num:Price##sellprice", Math.Floor(w.budget).ToString()); Frame();
				before = C().money;
				im.Press("#btn:sellgunnow"); Frame();
				if (w.state == 1) {
					if (byHand) CHECK(C().money > before, $"day {C().day}: the paperwork by hand for {w.name} (the form, the ID scanned, the check typed in: {w.result}, transaction {w.txn}), then sold the {GUN} for {CareerScreens.usd(C().money - before)}");
					if (!sold) soldDay = C().day;
					sold = true;
				} else { im.Press("#btn:sendaway"); Frame(); }
			}
			drawAll();
			cs.Open(3); Frame();
			int d0 = C().day;
			im.Press("#btn:endday"); Frame();
			ended++;
			if (ended == 1) CHECK(C().day == d0 + 1 && days == 1 && C().jobs.Count == 0, $"Close up and end the day: day {C().day}, the cleaning done; news: {string.Join(" | ", C().news.Take(3))}");
		}
		CHECK(sawForm && sawId, "the form and the ID shown at the counter, with Hand it back to correct and Scan it");
		CHECK(sold, $"a gun sold over the counter on day {soldDay} (from day {startDay})");
		CHECK(oneButton, "the paperwork done with one button (Do it for me)");
		CHECK(ended >= 3 && drawn >= 9 * (1 + ended) && days == ended, $"every screen drawn on {1 + ended} days ({drawn} screens), the day ended at the door {ended} times: day {C().day}, {CareerScreens.usd(C().money)}, reputation {C().reputation:F1}");

		// 12. saved, left, and loaded again: the same career
		CareerFiles.careerSave();
		string saved = careerToJson(C());
		int savedDay = C().day;
		cs.Open(3); Frame();
		im.Press("#btn:leave"); Frame();
		CHECK(leaves == 1 && !CareerFiles.active && cs.thing < 0, "Save and leave: back to the list of careers");
		cs.Open(4); Frame();
		CHECK(im.Has("#btn:Play##play:Test shop"), "the list shows 'Test shop'");
		im.Press("#btn:Play##play:Test shop"); Frame();
		string loaded = careerToJson(C());
		CHECK(CareerFiles.active && loaded == saved, $"loaded again: the same career ({saved.Length} characters of JSON)");

		// 13. a second career, then deleted (asked twice)
		CareerFiles.careerLeave();
		cs.Open(4); Frame();
		im.Type("#ind:Your shop's name##cname", "Test shop"); Frame();
		im.Press("#btn:startcareer"); Frame();
		CHECK(CareerFiles.careerName() == "Test shop 2" && CareerFiles.careerSlots().Count == 2 && CareerFiles.careerSlots()[0].name == "Test shop 2", "a second career with the same name becomes 'Test shop 2', listed first");
		CareerFiles.careerLeave();
		cs.Open(4); Frame();
		im.Press("#btn:Delete##del:Test shop 2"); Frame(); Frame();
		bool asked = im.Has("#btn:Delete it##delit:Test shop 2") && CareerFiles.careerSlots().Count == 2;
		im.Press("#btn:Delete it##delit:Test shop 2"); Frame();
		var slots = CareerFiles.careerSlots();
		CHECK(asked && slots.Count == 1 && slots[0].name == "Test shop" && slots[0].day == savedDay, $"Delete asks again (Delete it), then it's gone: {slots.Count} left ('{slots[0].name}', day {slots[0].day})");
		cs.Close(); Frame();
	}
}
