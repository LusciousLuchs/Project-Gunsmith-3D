// panel_career.cpp and menu.cpp's careerPicker: the career's screens, drawn with Im. A thing in your shop opens one
// (careerThingWindow): the office computer (Today, Online store, Supplies, Contracts, Properties & staff), a workstation
// (Your guns), the counter (the queue and a customer's paperwork: form, ID, the check, the sale) and the front door (the
// day's news and closing up). Also the list of your careers, and a machine's step done without its minigame.
// (The original draws the transfer form and the ID card as paper; here they're cards of their fields. Its icons are left
// out, and so is the US map: a city is picked from a list.)
using Sandbox;
using static PolyGun.career;
using static PolyGun.CareerFiles;

namespace PolyGun;

public sealed class CareerScreens {
	// the screen open: 0 the office computer, 1 a workstation, 2 the counter, 3 the front door, 4 your careers, 5 a
	// machine (its step done by hand, `machine` = its station type); -1 none
	public int thing = -1;
	public string machine = "";
	public int compTab = 0;                    // the computer's tab
	int frame;
	static Career C => CAREER;

	// what the screens remember between frames (the original's statics)
	readonly Dictionary<string, int> qty = new();
	readonly Dictionary<int, string> pickGun = new();
	readonly Dictionary<int, string> sellPick = new();
	readonly Dictionary<int, double> sellPrice = new();
	readonly Dictionary<int, string> lastCheck = new();
	int sel = -1, stepTab = 0, shownId = -1, shownFrame = -10;
	int choosing = -1, buyRole = 2, buyCity = -1;
	string newName = null; int newCity = 0; string askDelete = "";

	public void Open(int t, string station = "") { thing = t; machine = station ?? ""; }
	public void Close() { thing = -1; }

	// ---------------------------------------------------------------- small helpers
	public static string usd(double v) => sprintf(v < 0 ? "-$%.0f" : "$%.0f", Math.Abs(v));
	static string starsText(int n) { n = clamp(n, 0, 5); return new string('\u2605', n) + new string('\u2606', 5 - n); }
	static int stockOf(string g) => C.stock.TryGetValue(g ?? "", out int n) ? n : 0;
	static GunSheet sheetIn(string g) => C.sheets.TryGetValue(g ?? "", out var s) ? s : null;
	static List<string> gCities;
	static List<string> cityNames() {
		if (gCities != null) return gCities;
		gCities = new List<string>();
		foreach (var c in places.cities()) gCities.Add(c.name + ", " + c.state);
		return gCities;
	}
	static string briefLines(Contract k) {
		string s = "";
		void add(string t) { s += (s.Length == 0 ? "" : ", ") + t; }
		if (k.hands == 1) add("one-handed");
		if (k.hands == 2) add("a long gun");
		if (k.minEnergy > 0 && k.maxEnergy > 0) add(sprintf("a round of %.0f-%.0f J", k.minEnergy, k.maxEnergy));
		else if (k.minEnergy > 0) add(sprintf("a round of %.0f J or more", k.minEnergy));
		else if (k.maxEnergy > 0) add(sprintf("a round up to %.0f J", k.maxEnergy));
		if (k.maxKg > 0) add(sprintf("%.2f kg at most", k.maxKg));
		if (k.minCapacity > 0) add(sprintf("holds %d or more", k.minCapacity));
		if (k.maxMoa > 0) add(sprintf("groups of %.1f MOA or better", k.maxMoa));
		if (k.maxJam > 0) add(sprintf("%.1f%% jams at most", k.maxJam));
		return s.Length == 0 ? "anything goes" : s;
	}
	static string wantLine(Walkin w) {
		if (w.state == 1) return w.want == "cleaning" ? "taken in" : "bought";
		if (w.state == 2) return "sent away";
		if (w.state == 3) return "taken away by police";
		if (w.want == "ammo") return w.qty + (w.qty == 1 ? " box" : " boxes") + " of ammunition";
		if (w.want == "accessory") return "accessories";
		if (w.want == "cleaning") return "a gun to clean";
		return w.@checked ? "check: " + w.result : "wants a gun";
	}
	static bool hereW(Walkin w) => C.props.Count == 0 || w.prop == C.here;
	static int waitingHere() { int n = 0; foreach (var w in C.walkins) if (w.state == 0 && hereW(w)) n++; return n; }
	static string placeOf(Property p) => string.IsNullOrEmpty(p.name) ? placeName(p.kind) : p.name;
	static void problemsCard(Im im, Walkin w) {
		var P = paperworkProblems(w);
		if (P.Count == 0) im.Accent("Nothing wrong with the paperwork" + (w.@checked ? "" : " so far") + ".");
		else { im.Warn("Look out:"); foreach (var t in P) im.Text("\u2022 " + t); }
	}

	// ---------------------------------------------------------------- the window a thing opens (careerThingWindow); false once it's closed
	public bool Draw(Im im) {
		frame++;
		if (thing < 0) return false;
		careerTestPoll();
		if (thing == 4) return picker(im);
		if (!active) { thing = -1; return false; }
		string[] titles = { "Office computer", "Workbench", "Counter", "Front door", "", "Machine" };
		im.BeginRow("top");
		im.Heading(titles[clamp(thing, 0, 5)]);
		bool close = im.Button("Close###close", "Esc closes it too.");
		im.EndRow();
		if (close) { thing = -1; return false; }
		// the shop's day, money and standing
		im.Text(sprintf("Day %d    %s    Reputation %.0f  %s    At the counter: %d waiting", C.day, usd(C.money), C.reputation, tierName(C.reputation), waitingHere()));
		im.Tip("Good reviews and contracts done well raise your reputation: more buyers online, more at your counter, and bigger orders (police from 35, the military from 60).");
		if (thing == 0 || thing == 1) {
			if (im.Button("Designer###designer", "Design and change guns. Save them, then come back (Back to the shop, top left of the designer).")) { thing = -1; openDesigner(null, ""); return false; }
		}
		if (thing == 3) { doorScreen(im); return thing >= 0; }
		if (thing == 5) { machineScreen(im); return thing >= 0; }
		if (thing == 1) { gunsTab(im); return thing >= 0; }
		if (thing == 2) { counterTab(im); return thing >= 0; }
		// the computer: its tabs
		string[] names = { "Today", "Online store", "Supplies", "Contracts", "Properties & staff" };
		im.Tabs("computer", names, ref compTab);
		switch (compTab) {
			case 0: todayTab(im); break;
			case 1: storeTab(im); break;
			case 2: suppliesTab(im); break;
			case 3: contractsTab(im); break;
			default: workshopTab(im); break;
		}
		return thing >= 0;
	}

	// ---------------------------------------------------------------- Today
	void todayTab(Im im) {
		int stock = 0, building = 0, listed = 0, taken = 0, offers = 0, waiting = 0, errands = 0;
		foreach (var kv in C.stock) stock += kv.Value;
		foreach (var b in C.builds) building += b.qty;
		foreach (var L in C.listings) if (L.active) listed++;
		foreach (var k in C.contracts) { if (k.state == 1) taken++; if (k.state == 0) offers++; }
		foreach (var w in C.walkins) if (w.state == 0 && hereW(w)) { waiting++; if (w.want != "gun") errands++; }
		im.Heading("What happened");
		if (C.news.Count == 0) im.Muted("A quiet day.");
		foreach (var n in C.news) im.Text("\u2022 " + n);
		im.Heading("To do");
		int todo = 0;
		void item(bool urgent, string t) { if (urgent) im.Warn(t); else im.Text(t); todo++; }
		foreach (var k in C.contracts)
			if ((k.state == 1 || k.state == 4) && k.dueDay - C.day <= 2) item(true, k.title + " for " + k.client + " is due " + (k.dueDay <= C.day ? "today." : "tomorrow."));
		if (waiting > 0) item(false, waiting + " at the counter" + (errands > 0 ? " (" + errands + " just after ammunition, accessories or a cleaning)." : "."));
		if (C.ammo == 0) item(true, "No ammunition in stock: order some under Supplies.");
		if (C.jobs.Count > 0) item(false, C.jobs.Count + " gun" + (C.jobs.Count == 1 ? "" : "s") + " at your bench to clean: done when you end the day.");
		if (careerGuns().Count == 0) item(false, "Design your first gun (Designer, at the top of the computer or the workbench), save it, then rate it at your workbench.");
		else if (stock == 0 && building == 0) item(false, "Nothing being built: start some copies at your workbench.");
		if (stock > 0 && listed == 0) item(false, "Guns in stock but none listed online: list them under Your guns.");
		if (offers > 0 && taken == 0) item(false, offers + " contract offer" + (offers == 1 ? "" : "s") + " waiting under Contracts.");
		if (todo == 0) im.Accent("All in hand. End the day at the front door when you're done.");
		im.Heading("Your shop");
		im.Text("Guns in stock: " + stock + (building > 0 ? "  (" + building + " being built)" : ""));
		im.Text("Listed online: " + listed);
		im.Text("Contracts: " + taken + " on the go, " + offers + " offered");
		im.Text("Supplies: " + C.ammo + " ammunition, " + C.accessories + " accessories");
		im.Text("Profit this week: " + usd(C.taxable));
		im.Tip(sprintf("Tax on profit: %.1f%% (federal %.0f%%, state %.1f%%), paid at the end of each week. Paid so far: %s. Sales tax is added to what customers pay and passed on, so it doesn't touch your money.",
		               taxRate(C), places.FEDERAL_TAX, taxRate(C) - places.FEDERAL_TAX, usd(C.taxesPaid)));
		if (im.Section("How it works", false))
			im.Muted("Design guns in the designer (every tool is yours). Rate each one at your workbench: the test fires it and works out what it's worth. "
			       + "Build copies: each takes hours of your working day and its material up front. List them in your online store: buyers order "
			       + "from your stock at the end of each day, and some leave reviews that say how your gun really ran. Customers' contracts pay more, "
			       + "but the delivered guns are tested against their brief. Until your first guns are made, sell ammunition and accessories at the counter "
			       + "and take in guns to clean. End the day at the front door.");
	}

	// ---------------------------------------------------------------- Your guns (the workbench)
	void gunsTab(Im im) {
		var guns = careerGuns();
		if (guns.Count == 0) {
			im.Text("Your workbench is empty");
			string[] steps = { "Press Designer and build a gun from a blank frame.", "Save it: it goes in your Blueprints and shows up here.",
			                   "Rate it here: the bench test fires it and says what it's worth.", "Build copies, then sell them at your counter and online." };
			for (int i = 0; i < 4; i++) im.Text((i + 1) + "  " + steps[i]);
			im.Muted("Meanwhile: sell ammunition and take in guns to clean at the counter.");
			return;
		}
		bool busy = careerTestRunning(out float prog, out string testing);
		foreach (var g in guns) {
			var had = sheetIn(g.name);
			bool rated = had != null && had.rated;
			GunSheet s = ((ICloneable<GunSheet>)g.fresh).Clone();   // the gun as it is now, with the bench's numbers if it's been rated
			if (rated) { s.rated = true; s.jamRate = had.jamRate; s.fired = had.fired; s.manual = had.manual; s.cheats = had.cheats; }
			im.Heading(g.name);
			im.Text(sprintf("%s, %.0f J    %.2f kg    %s    %s    %.1f h to build (%s material)    worth %s    %d in stock",
			                s.caliber, s.energy, s.massKg,
			                rated ? sprintf("%.1f%% jams", s.jamRate) + (s.cheats.Length > 0 ? " (cheats)" : "") : "not rated",
			                s.moa > 0 ? sprintf("%.1f MOA", s.moa) : "shot",
			                s.buildHours, usd(s.materialCost), rated ? usd(s.value()) : "?", stockOf(g.name)));
			im.Muted(sprintf("%s, %d parts", !s.posed ? "hold not set" : s.twoHands ? "two hands" : "one hand", s.parts));
			if (!s.posed) im.Tip("Place its firing hand in Pose (Test bench > Pose): that's what says whether it's one- or two-handed.");
			if (rated && s.cheats.Length > 0) im.Warn("Tested with cheats on: " + s.cheats + ". Not the gun's own result.");
			if (busy && testing == g.name) { im.Accent(sprintf("On the bench... %d of %d rounds", (int)(prog * TEST_ROUNDS), TEST_ROUNDS)); continue; }
			im.BeginRow("gun:" + g.name);
			im.BeginDisabled(busy);
			if (im.Button((rated ? "Rate again" : "Rate on the bench") + "##rate:" + g.name, "Fires it 30 times on the bench (as the reliability test does) and works out what it's worth. Rate it again after you change it."))
				careerTestStart(g.name);
			im.EndDisabled();
			if (im.Button("Designer##des:" + g.name, "Opens it in the designer. Save it, then come back to the shop (Back to the shop, top left).")) { thing = -1; openDesigner(g.d, g.name); im.EndRow(); return; }
			if (rated) {
				int q = qty.TryGetValue(g.name, out int qq) ? qq : 1;
				if (q < 1) q = 1;
				im.NumInt("Copies##q:" + g.name, ref q, 1, 99);
				qty[g.name] = clamp(q, 1, 99);
				if (im.Button("Build##build:" + g.name, sprintf("%d copies: %s of material now, %.1f hours of work (your day is %.0f hours).", q, usd(s.materialCost * q), s.buildHours * q, C.hoursPerDay))) {
					C.sheets[g.name] = s;   // (built as it is now)
					string why = null;
					if (startBuild(C, g.name, q, ref why)) { careerSave(); Toast("Started " + q + " x " + g.name + "."); }
					else Toast("Can't: " + why + ".");
				}
				bool listed = false; foreach (var L in C.listings) if (L.gun == g.name) listed = true;
				if (!listed && im.Button("Sell online##list:" + g.name)) {
					C.listings.Add(new Listing(g.name, round(s.value() / 10) * 10, true, 0));
					careerSave();
					Toast("Listed on GunBench: set its price on the computer (Online store).");
				}
			}
			im.EndRow();
		}
		if (C.builds.Count > 0) {
			im.Heading("On the workbench");
			double h = 0;
			for (int bi = 0; bi < C.builds.Count; bi++) {
				var b = C.builds[bi];
				var sh = sheetIn(b.gun);
				double per = sh != null ? sh.buildHours : 1;
				h += b.qty * per - b.hoursDone;
				im.Text(sprintf("%d x %s  (%.1f h left)", b.qty, b.gun, b.qty * per - b.hoursDone));
				if (sh != null && sh.steps.Count > 0) {   // the copy on the bench, step by step: do them yourself at the machines
					im.BeginIndent("steps" + bi);
					foreach (var n in sh.steps) {
						bool todo = stepPending(C, bi, n.kind);
						string where = n.kind == "mill" || n.kind == "print" ? "milling machine" : n.kind == "turn" ? "lathe" : n.kind == "weld" ? "welding table"
						             : n.kind == "fold" ? "brake press" : n.kind == "heat" ? "furnace" : "bench";
						if (todo) im.Muted(sprintf("\u25CB %s: %d part%s, %.1f h (or do it yourself at the %s)", stepName(n.kind), n.parts, n.parts == 1 ? "" : "s", n.hours, where));
						else im.Accent(sprintf("\u2713 %s: done", stepName(n.kind)));
					}
					im.EndIndent();
				}
			}
			im.Muted("Every step done by hand finishes a copy at once. Walk up to a machine in your shop and press E.");
			double days = Math.Ceiling(h / C.hoursPerDay);
			im.Muted(sprintf("About %.0f day%s of work at %.0f hours a day.", days, days == 1 ? "" : "s", C.hoursPerDay));
		}
	}

	// ---------------------------------------------------------------- Online store (GunBench)
	void storeTab(Im im) {
		im.Heading("GunBench: your listings");
		if (C.listings.Count == 0) im.Muted("Nothing listed. Under Your guns, rate a gun and press Sell online.");
		for (int i = 0; i < C.listings.Count; i++) {
			var L = C.listings[i];
			var sh = sheetIn(L.gun);
			double worth = sh != null ? sh.value() : 0;
			im.BeginRow("listing" + i);
			bool on = L.active;
			if (im.Check(L.gun + "##on" + i, ref on, "Listed (ticked) or taken down.")) { L.active = on; C.listings[i] = L; careerSave(); }
			double p = L.price;
			if (im.Num("Price##price" + i, ref p, 10, "$%.0f", null, 1, 1e9)) { L.price = max(1.0, p); C.listings[i] = L; careerSave(); }
			double ratio = worth > 0 ? L.price / worth : 1;
			if (ratio < 0.9) im.Accent("a bargain");
			else if (ratio < 1.15) im.Text("a fair price");
			else if (ratio < 1.6) im.Warn("on the dear side");
			else im.Bad("nobody will buy at that");
			im.Muted(sprintf("(worth about %s)  %d in stock, %d sold", usd(worth), stockOf(L.gun), L.sold));
			im.EndRow();
		}
		im.Heading("Reviews");
		if (C.reviews.Count == 0) im.Muted("No reviews yet: buyers leave them after they've shot what they bought.");
		for (int i = C.reviews.Count - 1, shown = 0; i >= 0 && shown < 40; i--, shown++) {
			var r = C.reviews[i];
			im.Text(starsText(r.stars) + "  " + r.gun);
			im.Muted(sprintf("%s, day %d", r.who, r.day));
			im.BeginIndent("review" + i);
			im.Text(r.text);
			im.EndIndent();
		}
	}

	// ---------------------------------------------------------------- Contracts
	void contractsTab(Im im) {
		bool busy = careerTestRunning(out _, out string testing);
		bool any = false;
		im.Heading("Your contracts");
		for (int i = 0; i < C.contracts.Count; i++) if (C.contracts[i].state == 1 || C.contracts[i].state == 4) { contractCard(im, i, busy, testing); any = true; }
		if (!any) im.Muted("None taken on.");
		any = false;
		im.Heading("Offers");
		for (int i = 0; i < C.contracts.Count; i++) if (C.contracts[i].state == 0) { contractCard(im, i, busy, testing); any = true; }
		if (!any) im.Muted("None today: new customers come as the days pass.");
		if (im.Section("Finished", false))
			for (int i = C.contracts.Count - 1; i >= 0; i--) if (C.contracts[i].state == 2 || C.contracts[i].state == 3) contractCard(im, i, busy, testing);
	}
	void contractCard(Im im, int i, bool busy, string testing) {
		var k = C.contracts[i];
		im.Text(k.title + "  for " + k.client);
		im.Text("\"" + k.brief + "\"");
		im.Muted("They want: " + briefLines(k) + ".");
		im.Text(sprintf("%d gun%s, pays %s", k.qty, k.qty == 1 ? "" : "s", usd(k.pay)) + (k.state == 0 ? sprintf("    offer open until day %d", k.dueDay - 4) : sprintf("    due by day %d", k.dueDay)));
		if (k.state == 0) {
			im.BeginRow("offer" + k.id);
			if (im.Button("Take it on##take" + k.id)) { k.state = 1; C.contracts[i] = k; careerSave(); }
			if (im.Button("Turn it down##down" + k.id)) { k.state = 3; k.verdict = "Turned down."; C.contracts[i] = k; careerSave(); }
			im.EndRow();
		} else if (k.state == 1) {
			string pg = pickGun.TryGetValue(k.id, out var x) ? x : "";
			var items = new List<(string value, string text)> { ("", "Which gun?") };
			foreach (var g in careerGuns()) items.Add((g.name, g.name + "  (" + stockOf(g.name) + " built)"));
			im.BeginRow("deliver" + k.id);
			if (im.Combo("Gun##cg" + k.id, ref pg, items)) pickGun[k.id] = pg;
			if (busy && testing == pg && pg.Length > 0) im.Accent("Testing...");
			else {
				im.BeginDisabled(busy || pg.Length == 0 || stockOf(pg) < k.qty);
				if (im.Button("Deliver##deliver" + k.id, sprintf("They test it on the bench against their brief before they pay. You need %d built.", k.qty))) careerTestStart(pg, k.id);
				im.EndDisabled();
			}
			im.EndRow();
			if (k.verdict.Length > 0) im.Muted(k.verdict);
			if (k.demo) im.Muted("A big order: after their bench test, you show it on the range.");
		} else if (k.state == 4) {   // passed the bench test: the range demonstration
			im.Muted(k.verdict);
			im.Warn(sprintf("They want to see it on the range: %d hits on the paper in %d rounds. The range isn't in this version yet.", DEMO_HITS, DEMO_SHOTS));
		} else im.Muted(k.verdict);
	}

	// ---------------------------------------------------------------- Properties & staff
	static readonly string[] ROLES = { "store", "workshop", "both" };
	static readonly string[] ROLE_NAMES = { "Store (sells to walk-ins)", "Workshop (makes guns)", "Store and workshop" };
	void workshopTab(Im im) {
		ensureProperties(C);
		im.Heading("Your properties");
		int sellId = -1;
		foreach (var p in C.props) {
			var k = propertyKind(p.kind);
			im.Text(placeOf(p) + (p.id == C.here ? "  (you're here)" : ""));
			string a = propertyAddress(p);
			if (a.Length > 0) im.Muted(a);
			else {
				im.BeginRow("unplaced" + p.id);
				im.Warn("Not placed on the map yet.");
				if (im.Button("Choose where it is##choose" + p.id)) choosing = p.id;
				im.EndRow();
			}
			if (choosing == p.id) {
				int city = p.city;
				if (im.Combo("Where##place" + p.id, ref city, cityNames()) && city >= 0) { setLocation(C, p, city); choosing = -1; careerSave(); }
			}
			int placed = 0; foreach (var kv in p.stations) if (kv.Key != "counter") placed += kv.Value;
			im.Muted(sprintf("%d of %d workstations   staff room %d   upkeep %s a day", Math.Min(placed, k.stations), k.stations, k.staff, usd(k.upkeep)));
			if (placed > k.stations) im.Warn(sprintf("%d workstations don't fit: only %d count.", placed - k.stations, k.stations));
			if (p.sells()) im.Muted(sprintf("Store rating: %s (%.1f)", starsText((int)round(p.rating)), p.rating)
			                        + (p.shown.Count == 0 ? "" : sprintf("   %d gun%s on display", p.shown.Count, p.shown.Count == 1 ? "" : "s")));
			im.BeginRow("prop" + p.id);
			int ri = p.role == "store" ? 0 : p.role == "workshop" ? 1 : 2;
			if (im.Combo("Use it as##role" + p.id, ref ri, ROLE_NAMES)) {
				p.role = ROLES[ri];
				sumStations(C);
				while (C.staff.Count > staffRoom(C) && C.staff.Count > 0) { Toast(C.staff[^1].name + " had to go: no room for them now."); C.staff.RemoveAt(C.staff.Count - 1); }
				careerSave();
			}
			if (p.id != C.here && im.Button("Go there##go" + p.id)) { im.EndRow(); thing = -1; goTo(p.id); return; }
			if (C.props.Count > 1 && im.Button("Sell (" + usd(k.price * 0.6) + ")##sell" + p.id)) sellId = p.id;
			im.EndRow();
		}
		if (sellId >= 0) {
			bool wasHere = sellId == C.here;
			string why = null;
			if (sellProperty(C, sellId, ref why)) { careerSave(); Toast("Sold."); if (wasHere) { thing = -1; goTo(C.here); return; } }
			else Toast(why);
		}
		im.Heading("Buy a property");
		if (buyCity < 0) { buyCity = 0; foreach (var p in C.props) if (p.city >= 0) { buyCity = p.city; break; } }
		im.Combo("Where##buycity", ref buyCity, cityNames());
		bool hasGarage = false; foreach (var q in C.props) hasGarage |= q.kind == "garage";
		foreach (var k in propertyKinds()) {
			if (k.price <= 0) continue;
			im.Text(k.name + "    " + usd(k.price));
			im.Muted(k.blurb + sprintf("  Room for %d workstations and %d staff; %s a day to keep.", k.stations, k.staff, usd(k.upkeep)));
			if (hasGarage && (k.id == "retail" || k.id == "warehouse")) im.Warn("You'll move out of your home garage: what's in it stays behind.");
			im.BeginRow("buy" + k.id);
			im.Combo("Use it as##brole" + k.id, ref buyRole, ROLE_NAMES);
			im.BeginDisabled(C.money < k.price);
			if (im.Button("Buy##buy" + k.id)) {
				string why = null;
				int wasHere = C.here;
				if (buyProperty(C, k.id, ROLES[buyRole], ref why)) {
					var np = C.props[^1];
					setLocation(C, np, buyCity); careerSave();
					if (C.here != wasHere) {   // (moved out of the garage you were standing in: off to the new place)
						Toast("Bought: " + k.name + " at " + np.address + ". You've moved out of your home garage.");
						im.EndDisabled(); im.EndRow(); thing = -1; goTo(C.here); return;
					}
					Toast("Bought: " + k.name + " at " + np.address + ". Go there from this list or the front door.");
				}
				else Toast(why);
			}
			im.EndDisabled();
			im.EndRow();
		}
		im.Heading("This property");
		int st(string key) => C.stations.TryGetValue(key, out int n) ? n : 0;
		im.Text(sprintf("Workbenches %d   Lathes %d   Milling machines %d   Test benches %d   Counter: %s", st("bench"), st("lathe"), st("mill"), st("qc"), st("counter") > 0 ? "yes" : "none"));
		im.Muted("Its workstations are the ones standing in the building.");
		im.Heading("Your people");
		im.Text(sprintf("A working day: %.0f hours (yours %.0f).", workHours(C), C.hoursPerDay));
		if (C.staff.Count == 0) im.Muted("Just you so far.");
		for (int i = 0; i < C.staff.Count; i++) {
			var e = C.staff[i];
			im.BeginRow("staff" + i);
			im.Text(sprintf("%s    %s    skill %.0f    %s a day, %d days with you", e.name, e.specialty, e.skill * 100, usd(e.wage), e.days));
			if (im.Button("Let go##let" + i)) { letGo(C, i); careerSave(); im.EndRow(); return; }
			im.EndRow();
		}
		im.Heading("Looking for work");
		im.Muted("Machinists work fastest at a lathe or a mill; assemblers at a bench; finishers at a test bench, where they check copies and catch most flaws. "
		       + "Skill makes them faster and their copies less often flawed (flawed copies jam more, and buyers say so). Everyone needs a workstation of their own; you take a bench.");
		for (int i = 0; i < C.candidates.Count; i++) {
			var e = C.candidates[i];
			im.BeginRow("cand" + i);
			im.Text(sprintf("%s    %s    skill %.0f    asks %s a day", e.name, e.specialty, e.skill * 100, usd(e.wage)));
			if (im.Button("Hire##hire" + i)) {
				string why = null;
				if (hire(C, i, ref why)) { careerSave(); Toast("Hired."); im.EndRow(); return; }
				Toast("Can't: " + why + ".");
			}
			im.EndRow();
		}
		im.Muted("New people come looking each week.");
	}

	// ---------------------------------------------------------------- the paperwork as cards (the original draws them as paper)
	void formCard(Im im, Walkin w) {
		im.Heading("AFRaC Form 7140: Firearm Transfer Record (Part I: over-the-counter transfer)");
		im.Muted("Section A: to be filled in, in person, by the buyer");
		im.Text("1. Full name: " + w.name + "    2. Sex: " + w.sex + "    3. Height: " + w.height + "    4. Weight: " + w.weight);
		im.Text("5. Home address: " + w.address);
		im.Text("6. Date of birth (MM/DD/YYYY): " + w.dob);
		im.Text("7. Place of birth: " + w.birthPlace + "    8. Today's date: day " + C.day + ", 2031");
		im.Muted("Section B: mark every question Yes or No");
		var Q = formQuestions();
		for (int i = 0; i < Q.Count; i++) {
			char a = i < w.answers.Length ? w.answers[i] : ' ';
			string ans = a == 'Y' ? "Yes" : a == 'N' ? "No" : "(left blank)";
			string line = (i + 9) + ". " + Q[i] + "    " + ans;
			if (a == ' ') im.Warn(line); else im.Text(line);
		}
		im.Muted("Section C: certification");
		if (w.signedForm) im.Text("Buyer's signature: " + w.name + "    Date signed: day " + C.day);
		else im.Warn("Buyer's signature: (left blank)");
	}
	void idCard(Im im, Walkin w) {
		im.Heading(w.idState + "  DRIVER LICENSE");
		im.Text("DL NO. " + w.idNumber + "    EXP " + w.idExpires);
		im.Text("NAME " + w.idName);
		im.Text("ADDRESS " + w.idAddress);
		im.Text("DOB " + w.idDob + "    SEX " + w.sex + "    HGT " + w.height + "    WGT " + w.weight);
	}

	// ---------------------------------------------------------------- the counter
	void counterTab(Im im) {
		if (!C.stations.TryGetValue("counter", out int nc) || nc == 0) { im.Muted("You have no counter: place one in your shop and customers will come in."); return; }
		var hp = propertyById(C, C.here);
		if (hp != null) {
			if (!hp.sells()) { im.Muted("This property is set up as a workshop only: customers go to your stores. Change it under Properties & staff on the computer."); return; }
			im.Muted(sprintf("Store %s %.1f", starsText((int)round(hp.rating)), hp.rating));
			if (ShopThing.All.Count > 0) {
				var tips = new List<string>();
				storeRating(ShopThing.All, tips);
				string t = sprintf("Store rating %.1f of 5.", hp.rating);
				foreach (var x in tips) t += "\n- " + x;
				im.Tip(t);
			}
		}
		im.Muted(sprintf("%d ammo   %d accessories   %d to clean", C.ammo, C.accessories, C.jobs.Count));
		im.Tip("Boxes in stock, and guns waiting at your bench to be cleaned (done at the end of the day, before building). Order more on the computer, Supplies.");
		int ph = paperHelp;
		if (im.Combo("Paperwork##paperhelp", ref ph, new[] { "By hand", "Fill it in for me", "Do it for me" },
		             "By hand: read the form and ID yourself and type their details into the check. Fill it in for me: the check is typed in for you, and anything wrong is spelled out. Do it for me: one button does the lot."))
			paperHelp = ph;
		if (C.walkins.Count == 0) { im.Muted("Nobody's come in yet: they come each day."); return; }
		// the queue: waiting first, then the ones done with
		im.Heading("The queue");
		for (int pass = 0; pass < 2; pass++) {
			if (pass == 1) { bool anyDone = false; foreach (var w in C.walkins) anyDone |= hereW(w) && w.state != 0; if (anyDone) im.Muted("Done with"); }
			foreach (var w in C.walkins) {
				if (!hereW(w) || (w.state == 0) != (pass == 0)) continue;
				if (im.Selectable(w.name + ": " + wantLine(w) + "###w" + w.id, sel == w.id, null, w.state != 0)) sel = w.id;
			}
		}
		if (C.jobs.Count > 0) {
			im.Muted("At your bench to clean");
			foreach (var j in C.jobs) im.Muted(sprintf("  %s's %s (%.2g h left)", j.who, j.what, j.hours - j.done));
		}
		Walkin W = null;
		foreach (var w in C.walkins) if (w.id == sel && hereW(w)) W = w;
		if (W == null) foreach (var w in C.walkins) if (w.state == 0 && hereW(w)) { W = w; sel = w.id; break; }
		if (W == null) { im.Muted("Pick a customer."); return; }
		customer(im, W);
	}
	void customer(Im im, Walkin w) {
		im.Heading("Customer");
		im.Text(w.name);
		im.Text("\"" + w.request + "\"");
		if (w.interest.Length > 0) im.Accent(sprintf("They saw the %s on display.", w.interest));
		if (w.want == "gun") im.Muted(sprintf("About %s to spend.", usd(w.budget)));
		if (w.state != 0) {
			im.Muted(w.state == 1 ? (w.want == "cleaning" ? "Their gun is at your bench." : "They bought what they came for.") : w.state == 2 ? "You sent them away." : "The police took them away.");
			return;
		}
		// not a gun: ammunition, accessories, a cleaning job (no paperwork)
		if (w.want == "ammo" || w.want == "accessory") {
			bool ammo = w.want == "ammo";
			int have = ammo ? C.ammo : C.accessories;
			double price = ammo ? C.ammoPrice : C.accPrice;
			im.Text(sprintf("They want %d box%s. You have %d in stock, at %s a box.", w.qty, w.qty == 1 ? "" : "es", have, usd(price)));
			int n = Math.Min(w.qty, have);
			if (n > 0) {
				if (im.Button(sprintf("Sell %d for %s", n, usd(n * price)) + "###sellsupplies")) { string why = null; if (sellSupplies(C, w.id, n, ref why)) { careerSave(); Toast("Sold."); } else Toast(why); }
			} else im.Warn("None in stock: order some on the computer (Supplies).");
			sendAway(im, w);
			return;
		}
		if (w.want == "cleaning") {
			im.Text(sprintf("Their %s: about %.2g hours at your bench. They pay %s when it's done.", w.theirGun, w.jobHours, usd(w.jobPay)));
			im.Muted("Cleaning is done at the end of the day, before the day's builds.");
			if (im.Button("Take it in###takein")) { string why = null; if (takeJob(C, w.id, ref why)) { careerSave(); Toast("It's on your bench."); } else Toast(why); }
			sendAway(im, w);
			return;
		}
		// a gun: the paperwork, step by step (where you'd got to is kept on the customer, so walking away loses nothing)
		int help = paperHelp;
		if (help >= 1 && w.typed[0].Length == 0 && w.typed[3].Length == 0 && !w.@checked) {
			string nm = w.idName;
			int sp = nm.IndexOf(' ');
			w.typed[0] = nm.Substring(nm.LastIndexOf(' ') + 1); w.typed[1] = sp < 0 ? nm : nm.Substring(0, sp); w.typed[2] = w.idDob; w.typed[3] = w.idNumber;
		}
		if (help >= 1 && !w.scanned) scanId(C, w.id);
		if (help == 2) {
			if (!w.@checked) {
				if (im.Button("Do the paperwork###dopaperwork", "Hands the form back if it needs fixing, scans the ID, runs the check.")) { doPaperwork(C, w.id); careerSave(); }
			}
			if (w.@checked) { if (w.result == "PROCEED") im.Accent("Check: " + w.result); else if (w.result == "DELAYED") im.Warn("Check: " + w.result); else im.Bad("Check: " + w.result); }
			problemsCard(im, w);
		} else if (help == 1) problemsCard(im, w);
		// reopened (or another customer picked): back to the step they were at
		bool reopen = shownId != w.id || frame - shownFrame > 1;
		shownId = w.id; shownFrame = frame;
		if (reopen) stepTab = clamp(w.step, 0, 3);
		if (help == 2 && w.@checked && reopen) stepTab = 3;
		if (im.Tabs("steps", new[] { "Form", "ID", "Check", "Sell" }, ref stepTab) && w.step != stepTab) { w.step = stepTab; careerSave(); }
		if (stepTab == 0) {
			formCard(im, w);
			im.BeginRow("formbtns");
			if (im.Button("Hand it back to correct###fixform", "A question left blank, no signature, or an address or date of birth that doesn't match their ID: they'll fix it. Selling on a form with mistakes is on record: a records inspection fines you for each one.")) {
				if (fixForm(C, w.id)) { careerSave(); Toast("They fix it and hand it back."); }
				else Toast("They look it over: \"Looks right to me.\"");
			}
			im.Muted("Question 9 must be Yes, the rest No.");
			im.EndRow();
		} else if (stepTab == 1) {
			idCard(im, w);
			if (!w.scanned) { if (im.Button("Scan it###scanid")) { scanId(C, w.id); careerSave(); } }
			else if (w.scan == "VALID") im.Accent("Scanner: " + w.scan); else im.Bad("Scanner: " + w.scan);
			im.Muted("Does the name on the ID match the form? The date of birth, the address? Has it run out?");
		} else if (stepTab == 2) {
			im.Text("NIRC  National Instant Records Check");
			string[] labels = { "Last name", "First name", "Date of birth (MM/DD/YYYY)", "ID number" };
			im.BeginDisabled(w.@checked);
			for (int i = 0; i < 4; i++) if (im.InputDone(labels[i] + "##check" + i, ref w.typed[i])) careerSave();
			if (im.Button("Submit###submitcheck")) { lastCheck[w.id] = submitCheck(C, w.id, w.typed[0], w.typed[1], w.typed[2], w.typed[3]); careerSave(); }
			im.EndDisabled();
			im.Muted(help >= 1 ? "Filled in from their ID for you (Paperwork help)." : "Type in what's on their ID, exactly.");
			string r = w.@checked ? w.result : lastCheck.TryGetValue(w.id, out var lc) ? lc : "";
			if (r.Length > 0) {
				if (r == "PROCEED") im.Accent(r); else if (r == "DELAYED") im.Warn(r); else im.Bad(r);
				if (r == "NO MATCH") im.Muted("No record matches what you typed. Check it against their ID and try again.");
				if (r == "DELAYED") im.Muted("The check needs more time: you can't transfer to them today.");
				if (w.@checked && w.txn.Length > 0) im.Muted("Transaction " + w.txn);
			}
		} else {
			if (!w.@checked || w.result != "PROCEED") im.Warn("The check has to come back PROCEED first.");
			string pg = sellPick.TryGetValue(w.id, out var sp) ? sp : "";
			if (pg.Length == 0 && w.interest.Length > 0 && stockOf(w.interest) > 0) { pg = w.interest; sellPrice[w.id] = askingPrice(pg); }
			int inStock = 0; foreach (var kv in C.stock) inStock += kv.Value;
			if (inStock == 0) im.Warn("No guns in stock yet: build some at your workbench. Sell them ammunition or take a cleaning job meanwhile.");
			var items = new List<(string value, string text)> { ("", "Show them...") };
			foreach (var kv in C.stock) if (kv.Value > 0) items.Add((kv.Key, kv.Key + "  (" + kv.Value + ")"));
			if (im.Combo("Gun##sellgun", ref pg, items) && pg.Length > 0) sellPrice[w.id] = askingPrice(pg);
			sellPick[w.id] = pg;
			double price = sellPrice.TryGetValue(w.id, out var pr) ? pr : 0;
			if (im.Num("Price##sellprice", ref price, 10, "$%.0f", null, 0, 1e9)) sellPrice[w.id] = price;
			if (hereCity(out var city)) {
				double stx = places.stateTax(places.cities()[city].state).sales;
				im.Muted(sprintf("Plus %.1f%% sales tax (%s), which they pay and you pass on: %s at the till.", stx, places.cities()[city].state, usd(price * (1 + stx / 100))));
			}
			im.BeginDisabled(pg.Length == 0 || !w.@checked || w.result != "PROCEED");
			if (im.Button("Sell###sellgunnow")) {
				string why = null;
				if (sellToWalkin(C, w.id, pg, price, ref why)) { careerSave(); Toast("Sold."); }
				else Toast(why);
			}
			im.EndDisabled();
		}
		sendAway(im, w);
	}
	static bool hereCity(out int city) { var p = propertyById(C, C.here); city = p != null ? p.city : -1; return city >= 0; }
	static double askingPrice(string g) {
		var s = sheetIn(g);
		double v = s != null ? s.value() : 500;
		foreach (var L in C.listings) if (L.gun == g) v = L.price;
		return round(v / 10) * 10;
	}
	void sendAway(Im im, Walkin w) {
		im.BeginRow("away");
		if (im.Button("Send them away###sendaway")) { refuseWalkin(C, w.id, false); careerSave(); }
		if (w.want == "gun" && im.Button("Refuse and call the police###police", "For someone who mustn't have a gun: a failed check, a fake or a mismatched ID, a Yes they shouldn't have given. Calling on an honest customer costs you reputation.")) {
			refuseWalkin(C, w.id, true); careerSave(); Toast(C.news.Count == 0 ? "" : C.news[^1]);
		}
		im.EndRow();
	}

	// ---------------------------------------------------------------- Supplies (ammunition, accessories, machines)
	void suppliesTab(Im im) {
		suppliesBlock(im, true);
		suppliesBlock(im, false);
		im.Heading("Machines");
		im.Muted("They do a step of every copy for you, overnight, at a steady quality: no waiting on your own hours and no flawed work. "
		       + "Bought here, then placed in a workshop. They cost power and upkeep every day.");
		foreach (var m in machineKinds()) {
			int own = C.machines.TryGetValue(m.id, out int o) ? o : 0, work = machinesWorking(C, m.id);
			im.Text(m.name + sprintf("    you own %d, %d placed and working", own, work));
			im.Muted(m.blurb + sprintf(" Up to %d copies a night. %s a day to run.", m.perNight, usd(m.upkeep)));
			im.BeginRow("mach" + m.id);
			if (im.Button("Buy one (" + usd(m.price) + ")##buy" + m.id)) {
				string why = null;
				if (buyMachine(C, m.id, ref why)) { careerSave(); Toast("Bought a " + m.name + ". Place it in your workshop."); }
				else Toast(why);
			}
			if (own > work) im.Warn((own - work) + " not placed yet");
			im.EndRow();
		}
		im.Heading("Cleaning jobs");
		if (C.jobs.Count == 0) im.Muted("None at your bench. Customers bring in their guns to clean at the counter: take them in, and they're done (and paid) at the end of the day.");
		foreach (var j in C.jobs) im.Text(sprintf("%s's %s: %.2g of %.2g hours done, %s when finished.", j.who, j.what, j.done, j.hours, usd(j.pay)));
	}
	void suppliesBlock(Im im, bool ammo) {
		string id = ammo ? "ammo" : "acc";
		int stock = ammo ? C.ammo : C.accessories;
		double cost = ammo ? AMMO_COST : ACC_COST;
		im.Heading(ammo ? "Ammunition" : "Accessories");
		im.Muted(sprintf("%d box%s in stock", stock, stock == 1 ? "" : "es"));
		im.Muted(ammo ? "Boxes of ammunition, sold over the counter to customers who ask for it. No paperwork: good money before you've built a gun."
		              : "Holsters, slings, spare magazines, cleaning kits: sold to customers who ask, and to browsers each day. Better-rated stores sell more.");
		im.BeginRow("order" + id);
		im.Text("Order:");
		foreach (int n in new[] { 10, 50, 200 }) {
			if (im.Button(sprintf("%d (%s)", n, usd(n * cost)) + "##" + id + n)) {
				string why = null;
				if (ammo ? buyAmmo(C, n, ref why) : buyAccessories(C, n, ref why)) careerSave(); else Toast(why);
			}
		}
		im.EndRow();
		double price = ammo ? C.ammoPrice : C.accPrice;
		double lo = ammo ? 14 : 20, hi = ammo ? 60 : 120;
		if (im.Num("Your price a box##" + id + "price", ref price, 1, "$%.0f", sprintf("Costs you %s a box.", usd(cost)), lo, hi)) {
			price = round(price);
			if (ammo) C.ammoPrice = price; else C.accPrice = price;
			careerSave();
		}
		if (price > cost * 3.6) im.Warn("At that price fewer people buy.");
	}

	// ---------------------------------------------------------------- the front door: the day's news, and closing up
	void doorScreen(Im im) {
		todayTab(im);
		bool busy = careerTestRunning();
		im.BeginRow("door");
		im.BeginDisabled(busy);
		if (im.Button("Close up and end the day###endday", busy ? "A bench test is still running." : null)) { endDay(C); careerSave(); newDay(); }
		im.EndDisabled();
		if (im.Button("Save and leave###leave", "Saves this career and goes back to the list of your careers.")) { careerSave(); thing = -1; leave(); im.EndRow(); return; }
		im.EndRow();
		if (C.props.Count > 1) {
			im.Heading("Go to another of your places");
			foreach (var p in C.props) {
				if (p.id == C.here) continue;
				if (im.Button(placeOf(p) + "  (" + p.role + ")##goto" + p.id)) { thing = -1; goTo(p.id); return; }
			}
		}
	}

	// ---------------------------------------------------------------- a machine: its step of a copy, done by hand (minigame.cpp, without the minigame)
	public static string kindsAt(string type) {
		if (type == "station_mill") return "mill print";
		if (type == "station_lathe") return "turn";
		if (type == "station_weld") return "weld";
		if (type == "station_press") return "fold";
		if (type == "station_furnace") return "heat";
		return null;
	}
	public static string pendingAt(string type, out int build) {
		build = -1;
		string ks = kindsAt(type);
		if (ks == null) return "";
		foreach (var k in ks.Split(' ')) { int b = buildNeeding(C, k); if (b >= 0) { build = b; return k; } }
		return "";
	}
	static StepNeed needOf(int b, string k) {
		if (b < 0 || b >= C.builds.Count) return null;
		var s = sheetIn(C.builds[b].gun);
		if (s == null) return null;
		foreach (var n in s.steps) if (n.kind == k) return n;
		return null;
	}
	static string verb(string k) => k == "mill" ? "Mill" : k == "print" ? "Cut" : k == "turn" ? "Turn" : k == "weld" ? "Weld" : k == "fold" ? "Bend" : "Heat treat";
	// the prompt for a machine with work waiting ("" none)
	public static string machinePrompt(string type) {
		string k = pendingAt(type, out int b);
		if (k.Length == 0) return "";
		var n = needOf(b, k);
		string part = n != null && n.part.Length > 0 ? n.part : "parts";
		return verb(k) + " the " + part + " for a " + C.builds[b].gun + " yourself";
	}
	void machineScreen(Im im) {
		string k = pendingAt(machine, out int b);
		if (k.Length == 0) { im.Muted("Nothing on your workbench needs this machine right now."); if (im.Button("Your guns###toguns")) thing = 1; return; }
		im.Text(machinePrompt(machine));
		var n = needOf(b, k);
		if (n != null) im.Muted(sprintf("%s: %d part%s, %.1f h of the copy's work.", stepName(k), n.parts, n.parts == 1 ? "" : "s", n.hours));
		im.Muted("The minigame for this machine isn't in this version yet. Doing it here counts as fair work (70%).");
		im.BeginRow("machine");
		if (im.Button("Do it (no minigame yet)###dostep")) {
			var r = doStep(C, b, k, 0.7);
			careerSave();
			Toast(r.msg);
			if (pendingAt(machine, out _).Length == 0) thing = -1;
		}
		if (im.Button("Your guns###toguns")) thing = 1;
		im.EndRow();
	}

	// ---------------------------------------------------------------- your careers (menu.cpp careerPicker)
	bool picker(Im im) {
		var slots = careerSlots();
		if (newName == null) newName = slots.Count == 0 ? "My shop" : "Shop " + (slots.Count + 1);
		im.Text("Career");
		im.Muted("Carry on with a gun business, or start a new one.");
		im.Heading("New career");
		im.InputDone("Your shop's name##cname", ref newName, "Your shop's name");
		im.Combo("Your home garage is in##ccity", ref newCity, cityNames());
		if (im.Button("Start###startcareer")) { careerBegin(newName, newCity); newName = null; thing = -1; return false; }
		im.Heading("Your careers");
		if (slots.Count == 0) im.Muted("None yet.");
		foreach (var c in slots) {
			im.Text(c.name);
			im.Muted(sprintf("Day %d    $%.0f    %s", c.day, c.money, tierName(c.reputation)));
			im.BeginRow("slot:" + c.name);
			if (im.Button("Play##play:" + c.name)) { careerContinue(c.name); askDelete = ""; thing = -1; im.EndRow(); return false; }
			if (askDelete == c.name) {
				if (im.Button("Delete it##delit:" + c.name, "Deletes this career for good.")) { careerDelete(c.name); askDelete = ""; }
			} else if (im.Button("Delete##del:" + c.name)) askDelete = c.name;
			im.EndRow();
		}
		return thing >= 0;
	}
}
