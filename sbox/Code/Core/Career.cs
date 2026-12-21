// Gunsmith3D - Career mode, stage 1 (see career.hpp, Career.Types.cs).
//
// (C#: where the C++ takes several random draws inside one expression whose order C++ leaves open, GCC evaluates a
// call's arguments, and the operands of a string `+` chain, from the last to the first. Those draws are taken here in
// that order, into locals, so a career plays out the same in both games. std::map's [] adds a missing key: L.ix/L.add.)
using static PolyGun.career;

namespace PolyGun;

public static partial class career {

	public partial record class GunSheet {
		public double quality() {   // 0 .. 1: reliability, accuracy, handling together
			double rel = rated ? L.clamp01(1 - jamRate / 8) : 0.5;                    // 8% jams and up: worthless as a working gun
			double acc = moa > 0 ? L.clamp01((8 - moa) / 7) : 0.7;                   // (a shotgun's pattern: fair)
			double kick = twoHands ? L.clamp01(1 - (recoil - 2.5) / 6) : L.clamp01(1 - (recoil - 3) / 8);
			// (weights as drawn: each part's material, steel unless chosen, so older long guns come out heavy)
			double heft = twoHands ? L.clamp01(1 - (massKg - 7) / 5) : L.clamp01(1 - (massKg - 1.1) / 1.2);
			return 0.55 * rel + 0.2 * acc + 0.15 * kick + 0.1 * heft;
		}
		public double value() => L.baseValue(energy, twoHands, capacity) * (0.35 + 0.9 * quality());   // what a buyer thinks it's worth, $
	}

	// Everything but the bench test (instant). `jamRate`/`fired` come from a reliability test, run by the app.
	public static GunSheet sheetOf(Design d) {
		GunSheet s = new GunSheet();
		s.name = d.name;
		BreechDef br = d.breech;
		Cartridge cart = br.cart;
		s.caliber = cart.name;
		s.energy = cart.energy();
		s.velocity = cart.velocity;
		double grams = 0, carves = 0, turned = 0, rifled = 0, cost = 0, shaping = 0;
		foreach (var b in d.bodies) {
			if (b.magazine && !b.magFixed) { s.capacity = max(s.capacity, b.magCap); continue; }   // (magazines come with it, cheaply)
			if (b.magazine) s.capacity = max(s.capacity, b.magCap);
			MaterialInfo mt = materialOf(b.material);
			double g = b.mass > 0 ? b.mass : Math.Abs(sim.polyArea(b.pts)) * b.thick * mt.density * 1e-3;   // (its material, unless its weight is set)
			grams += g;
			cost += g / 1000 * mt.costPerKg;
			shaping += 0.2 * mt.hoursK;
			s.parts++;
			carves += b.carves.Count;
			if (b.round) turned++;
			if (b.barrel.on && b.barrel.rifled) rifled++;
		}
		int springs = 0;
		foreach (var j in d.joints) if (j.type == "spring") springs++;
		s.massKg = grams / 1000;
		s.recoil = cart.impulse() / max(0.2, s.massKg);
		string held = heldWith(d);
		s.posed = !empty(held);
		s.twoHands = held == "two hands";
		if (br.on && br.hasMuzzle) s.barrelMm = hypot(br.muzzle.x - br.face.x, br.muzzle.y - br.face.y);
		// groups: a longer barrel holds tighter (a sight radius, a steadier bullet); a bullet spun too slowly opens them up
		if (cart.shot()) s.moa = 0;
		else {
			s.moa = 1.0 + 300 / max(50.0, s.barrelMm);
			foreach (var b in d.bodies)
				if (b.barrel.on) {
					double sg = spinStability(cart, b.barrel.twist, b.barrel.rifled);
					if (sg < 1.0) s.moa *= 5; else if (sg < 1.4) s.moa *= 1.6;
					break;
				}
		}
		// to make one: every part shaped and fitted, cuts and turned parts take longer, springs wound, a barrel rifled
		s.buildHours = 0.5 + shaping + 0.3 * carves + 0.3 * turned + 0.15 * springs + 0.5 * rifled;   // (shaping: 0.2 h a steel part)
		s.materialCost = 3 * cost + 2 * s.parts + 10;   // (stock bought in, with waste)
		s.steps = stepsOf(d);
		{   // the steps are most of the work; the rest (fitting it together) is the bench's
			double sum = 0;
			foreach (var n in s.steps) sum += n.hours;
			if (sum > 0.85 * s.buildHours) foreach (var n in s.steps) n.hours *= 0.85 * s.buildHours / sum;
		}
		return s;
	}

	// ---------------------------------------------------------------- manufacturing
	public static string stepName(string k) {   // "Milling", "Turning"...
		return k == "mill" ? "Milling" : k == "turn" ? "Turning" : k == "print" ? "Plastic parts" : k == "weld" ? "Welding"
		     : k == "fold" ? "Folding" : k == "heat" ? "Heat treating" : "Work";
	}
	public static string stepStation(string k) {   // the station type you do it at by hand: "station_mill"...
		return k == "mill" || k == "print" ? "station_mill" : k == "turn" ? "station_lathe" : k == "weld" ? "station_weld"
		     : k == "fold" ? "station_press" : k == "heat" ? "station_furnace" : "station_bench";
	}
	public static List<StepNeed> stepsOf(Design d) {
		var by = newMap<StepNeed>();
		var biggest = newMap<double>();
		void add(string k, BodyDef b, double hours, double area) {
			if (!by.TryGetValue(k, out StepNeed n)) { n = new StepNeed(); by[k] = n; }   // (by[k])
			n.kind = k; n.parts++; n.hours += hours;
			if (area > L.ix(biggest, k)) { biggest[k] = area; n.part = empty(b.name) ? b.id : b.name; n.shape = L.shapeOf(b); }
		}
		var welds = new SortedDictionary<string, List<BodyDef>>(StringComparer.Ordinal);
		bool bolt = false;
		foreach (var b in d.bodies) {
			if (b.magazine && !b.magFixed) continue;   // (magazines come with it)
			MaterialInfo mt = materialOf(b.material);
			string m = b.material;
			bool plastic = m == "polymer" || m == "rubber" || m == "clear";
			bool metal = !plastic && m != "wood" && m != "glass";
			double area = Math.Abs(sim.polyArea(b.pts));
			double h = 0.2 * mt.hoursK + 0.3 * b.carves.Count;
			string k = plastic ? "print" : (b.round || b.barrel.on) ? "turn" : (metal && b.thick <= 2.5) ? "fold" : "mill";
			if (k == "turn") h += 0.3 + (b.barrel.on && b.barrel.rifled ? 0.5 : 0);
			add(k, b, h, area);
			if (!empty(b.weld)) { if (!welds.TryGetValue(b.weld, out var wl)) welds[b.weld] = wl = new List<BodyDef>(); wl.Add(b); }
			if (b.bolt || b.rollOn || b.id == d.breech.breech) bolt = true;
		}
		foreach (var kv in welds) {
			var parts = kv.Value;
			if (parts.Count < 2) continue;
			BodyDef big = parts[0];
			foreach (var q in parts) if (Math.Abs(sim.polyArea(q.pts)) > Math.Abs(sim.polyArea(big.pts))) big = q;
			add("weld", big, 0.15 * (parts.Count - 1), Math.Abs(sim.polyArea(big.pts)));
			by["weld"].parts += 0;   // (one per welded piece)
		}
		int springs = 0;
		foreach (var j in d.joints) if (j.type == "spring") springs++;
		if (springs > 0 || bolt) {
			if (!by.TryGetValue("heat", out StepNeed n)) { n = new StepNeed(); by["heat"] = n; }
			n.kind = "heat"; n.parts = springs + (bolt ? 1 : 0); n.hours = 0.15 * springs + 0.2;
			n.part = bolt ? "the bolt and springs" : "the springs";
		}
		var @out = new List<StepNeed>();
		foreach (string k in new[] { "mill", "turn", "print", "weld", "fold", "heat" }) if (by.ContainsKey(k)) @out.Add(by[k].Clone());
		return @out;
	}
	public static List<MachineKind> machineKinds() {   // cnc, autolathe, printer, robotweld
		return L.machines ??= new List<MachineKind> {
			new MachineKind("cnc", "CNC mill", "Mills every metal and wooden part by itself, overnight, at a steady quality.", "mill", 18000, 45, 6),
			new MachineKind("autolathe", "Automatic lathe", "Turns every round part and barrel by itself, overnight.", "turn", 14000, 35, 6),
			new MachineKind("printer", "3D printer", "Prints the plastic parts overnight. Cheap to run.", "print", 3500, 8, 4),
			new MachineKind("robotweld", "Welding robot", "Welds every welded piece by itself, overnight.", "weld", 22000, 50, 6),
		};
	}
	public static MachineKind? machineKind(string id) {   // (null: none)
		foreach (var m in machineKinds()) if (id == m.id) return m;
		return null;
	}
	// how many of a machine are working (owned, and placed in a workshop)
	public static int machinesWorking(Career c, string id) {
		bool o = c.machines.TryGetValue(id, out int on), p = c.stations.TryGetValue(id, out int pn);
		return min(!o ? 0 : on, !p ? 0 : pn);
	}
	public static bool buyMachine(Career c, string id) { string why = null; return buyMachine(c, id, ref why); }
	public static bool buyMachine(Career c, string id, ref string why) {
		MachineKind? mk = machineKind(id);
		if (mk == null) { why = "no such machine"; return false; }
		MachineKind m = mk.Value;
		if (c.money < m.price) { why = "you need " + L.money(m.price); return false; }
		c.money -= m.price; c.taxable -= m.price;
		L.add(c.machines, id, 1);
		return true;
	}
	// Whether the build's current copy still needs this step
	public static bool stepPending(Career c, int bi, string k) {
		if (bi < 0 || bi >= c.builds.Count || c.builds[bi].qty <= 0) return false;
		if (!c.sheets.TryGetValue(c.builds[bi].gun, out var it) || L.findStep(it, k) == null) return false;
		return !L.coveredNow(c.builds[bi], k);
	}
	// Manufacturing by hand: the next build that still needs this kind of step on its current copy (-1: none)
	public static int buildNeeding(Career c, string k) {
		for (int i = 0; i < c.builds.Count; i++) if (stepPending(c, i, k)) return i;
		return -1;
	}
	public static StepResult doStep(Career c, int bi, string k, double score) {
		StepResult r = new StepResult();
		if (!stepPending(c, bi, k)) { r.msg = "Nothing needs that right now."; return r; }
		Build bd = c.builds[bi];
		GunSheet s = c.sheets[bd.gun];
		StepNeed n = L.findStep(s, k);
		score = clamp(score, 0.0, 1.0);
		if (score < 0.15) {   // botched: the stock for it is wasted, and it's still to do
			r.scrapped = true;
			r.lost = max(5.0, s.materialCost * n.hours / max(0.5, s.buildHours));
			c.money -= r.lost; c.taxable -= r.lost;
			r.msg = L.buf(sprintf("Scrapped: the %s for the %s is ruined (%s of material). Try again.", stepName(k), bd.gun, L.money(r.lost)), 256);
			return r;
		}
		r.done = true;
		bd.doneSteps.Add(k);
		double per = max(0.5, s.buildHours);
		bd.hoursDone = min(per, bd.hoursDone + n.hours);
		bd.risk += score < 0.4 ? 0.35 : score < 0.7 ? 0.12 : 0.0;
		string how = score >= 0.85 ? "Perfect work" : score >= 0.7 ? "Good work" : score >= 0.4 ? "Rough work" : "Poor work";
		r.msg = L.buf(sprintf("%s: %s done on the %s.", how, stepName(k), bd.gun), 256);
		if (L.allCovered(bd, s)) {   // every step done: assembled and off the bench now
			string gun = bd.gun;
			r.copyFinished = true;
			r.flawed = L.finishCopy(c, bd, s);
			r.msg = L.buf(sprintf("%s Finished a %s.", r.msg, gun), 256);
			c.builds.RemoveAll(x => x.qty <= 0);
		}
		return r;
	}

	// What the gun misses of the brief (empty: it meets it all)
	public static List<string> shortfalls(Contract c, GunSheet s) {
		var @out = new List<string>();
		if (c.minEnergy > 0 && s.energy < c.minEnergy) @out.Add(L.buf(sprintf("its round is too weak (%.0f J, they want %.0f J or more)", s.energy, c.minEnergy), 160));
		if (c.maxEnergy > 0 && s.energy > c.maxEnergy) @out.Add(L.buf(sprintf("its round is too strong (%.0f J, they want %.0f J at most)", s.energy, c.maxEnergy), 160));
		if (c.hands != 0 && !s.posed) @out.Add("how it's held isn't set (Test bench > Pose: place the firing hand)");
		else if (c.hands == 1 && s.twoHands) @out.Add("it's held in two hands; they want a one-handed gun");
		if (c.hands == 2 && s.posed && !s.twoHands) @out.Add("it's one-handed; they want a long gun");
		if (c.maxKg > 0 && s.massKg > c.maxKg) @out.Add(L.buf(sprintf("too heavy (%.2f kg, at most %.2f)", s.massKg, c.maxKg), 160));
		if (c.minCapacity > 0 && s.capacity < c.minCapacity) @out.Add(L.buf(sprintf("holds too few (%d, they want %d)", s.capacity, c.minCapacity), 160));
		if (c.maxMoa > 0 && (s.moa <= 0 || s.moa > c.maxMoa)) @out.Add(L.buf(sprintf("not accurate enough (%.1f MOA, they want %.1f)", s.moa, c.maxMoa), 160));
		if (c.maxJam > 0 && (!s.rated || s.jamRate > c.maxJam)) @out.Add(L.buf(sprintf("not reliable enough (%.1f%% jams, at most %.1f%%)", s.jamRate, c.maxJam), 160));
		return @out;
	}

	// Start making copies: pays for their material now. False (and why) if you can't.
	public static bool startBuild(Career c, string gun, int qty) { string why = null; return startBuild(c, gun, qty, ref why); }
	public static bool startBuild(Career c, string gun, int qty, ref string why) {
		if (!c.sheets.TryGetValue(gun, out var it)) { why = "rate it first"; return false; }
		if (qty < 1) { why = "nothing to make"; return false; }
		double cost = it.materialCost * qty;
		if (cost > c.money) { why = "not enough money for the material (" + L.money(cost) + ")"; return false; }
		c.money -= cost; c.taxable -= cost;
		if (c.builds.Count > 0 && back(c.builds).gun == gun) back(c.builds).qty += qty;
		else c.builds.Add(new Build(gun, qty, 0));
		return true;
	}

	// a person's body from their first name: "male", "female", or "" (a name either could have)
	public static string bodyForName(string name) {
		string first = L.firstWord(name);
		foreach (var n in L.MEN) if (n == first) return "male";
		foreach (var n in L.WOMEN) if (n == first) return "female";
		return "";
	}

	// ---------------------------------------------------------------- stage 2: your shop and your people
	public static int shopStations(int tier) { int[] n = { 3, 6, 10, 16 }; return n[max(0, min(3, tier))]; }   // workstations your building has room for
	public static double shopUpgradeCost(int tier) { double[] m = { 12000, 35000, 90000, 0 }; return m[max(0, min(3, tier))]; }   // to move up from this tier ($; 0: the biggest)
	public static string shopName(int tier) { string[] n = { "A garage", "A small shop", "A workshop", "A factory floor" }; return n[max(0, min(3, tier))]; }
	public static List<PropertyKind> propertyKinds() {   // garage, shack, retail, warehouse
		return L.kinds ??= new List<PropertyKind> {
			new PropertyKind("garage", "Home garage", "Your own garage at home: a bench or two and a table by the door to sell from. No room for staff.", 0, 0, 3, 0),
			new PropertyKind("shack", "Workshop shack", "A shed of your own on a cheap lot: room for a few machines, a couple of hands and a small counter.", 18000, 30, 5, 3),
			new PropertyKind("retail", "Strip-mall unit", "A shopfront in a strip mall: a proper store at the front, a workshop out back.", 65000, 120, 9, 7),
			new PropertyKind("warehouse", "Warehouse", "A warehouse with an office store by the entrance and a big floor for a production line.", 240000, 350, 20, 18)};
	}
	public static PropertyKind propertyKind(string id) {
		foreach (var k in propertyKinds()) if (id == k.id) return k;
		return propertyKinds()[0];
	}
	public static Property propertyById(Career c, int id) { foreach (var p in c.props) if (p.id == id) return p; return null; }
	// an older career: its one shop becomes its first property
	public static void ensureProperties(Career c) {
		if (c.props.Count > 0) { leaveGarage(c); if (propertyById(c, c.here) == null) c.here = c.props[0].id; return; }
		Property p = new Property();   // (the one shop an older career had: its size as it was)
		string[] byTier = { "garage", "shack", "retail", "warehouse" };
		p.id = 1; p.kind = byTier[max(0, min(3, c.shopTier))]; p.role = "both";
		p.stations = copyMap(c.stations);
		c.props.Add(p);
		c.here = 1;
	}
	// Career::stations from the making properties' own (call after a property's map changes)
	public static void sumStations(Career c) {
		var sum = newMap<int>();
		foreach (var p in c.props) {
			foreach (var kv in p.stations) {
				string k = kv.Key; int n = kv.Value;
				if (k == "counter") { if (p.sells()) L.add(sum, k, n); continue; }
				if (p.makes()) L.add(sum, k, n);
			}
		}
		c.stations = sum;
	}
	// workstations that count today: each making property's, up to its size
	public static int stationRoom(Career c) {
		int room = 0;
		foreach (var p in c.props) {
			if (!p.makes()) continue;
			int placed = 0;
			foreach (var kv in p.stations) if (kv.Key != "counter") placed += kv.Value;
			room += min(placed, propertyKind(p.kind).stations);
		}
		return room;
	}
	public static int staffRoom(Career c) {   // employees you have room for
		int room = 0;
		foreach (var p in c.props) if (p.makes()) room += propertyKind(p.kind).staff;
		return room;
	}
	public static double dailyUpkeep(Career c) {
		double u = 0;
		foreach (var p in c.props) u += propertyKind(p.kind).upkeep;
		return u;
	}
	// (the new one's id is the last in props)
	public static bool buyProperty(Career c, string kind, string role) { string why = null; return buyProperty(c, kind, role, ref why); }
	public static bool buyProperty(Career c, string kind, string role, ref string why) {
		PropertyKind k = propertyKind(kind);
		if (kind != k.id) { why = "no such place"; return false; }
		if (c.money < k.price) { why = "you need " + L.money(k.price); return false; }
		Property p = new Property();
		p.id = 1;
		foreach (var q in c.props) p.id = max(p.id, q.id + 1);
		p.kind = kind; p.role = role == "store" || role == "workshop" ? role : "both";
		c.money -= k.price;
		c.props.Add(p);
		c.news.Add(L.buf(sprintf("You bought a %s for %s.", k.name, L.money(k.price)), 200));
		if (leaveGarage(c)) c.news.Add("You've moved the business out of your home garage.");
		return true;
	}
	// The home garage is only where you start (the owner's rule): once you have a proper store or warehouse, it goes
	// (buyProperty and ensureProperties do it). True if a garage went.
	public static bool leaveGarage(Career c) {
		bool proper = false;
		foreach (var q in c.props) proper |= L.provesOut(q.kind);
		if (!proper) return false;
		int before = c.props.Count;
		c.props.RemoveAll(q => q.kind == "garage");
		if (c.props.Count == before) return false;
		if (propertyById(c, c.here) == null) {   // (you were in it: to the newest proper place)
			for (int i = c.props.Count - 1; i >= 0; i--) if (L.provesOut(c.props[i].kind)) { c.here = c.props[i].id; break; }
		}
		sumStations(c);
		while (c.staff.Count > staffRoom(c)) popBack(c.staff);
		return true;
	}
	public static bool sellProperty(Career c, int id) { string why = null; return sellProperty(c, id, ref why); }
	public static bool sellProperty(Career c, int id, ref string why) {   // 60% back; never the last one
		if (c.props.Count <= 1) { why = "it's the only place you have"; return false; }
		for (int i = 0; i < c.props.Count; i++) {
			if (c.props[i].id != id) continue;
			PropertyKind k = propertyKind(c.props[i].kind);
			c.money += k.price * 0.6;
			c.props.RemoveAt(i);
			if (c.here == id) c.here = c.props[0].id;
			sumStations(c);
			while (c.staff.Count > staffRoom(c)) popBack(c.staff);   // (no room for them now)
			return true;
		}
		return false;
	}
	// a property's city, and a made-up street address there
	public static void setLocation(Career c, Property p, int city) {
		if (city < 0 || city >= places.cities().Count) return;
		p.city = city;
		p.address = places.address((uint)(p.id * 7919 + city * 104729) + c.rng % 9973u, city, p.kind == "retail" || p.kind == "warehouse");
	}
	public static string propertyAddress(Property p) { return p.city >= 0 ? p.address : ""; }   // "" if it has no place yet
	public static bool buyAccessories(Career c, int boxes) { string why = null; return buyAccessories(c, boxes, ref why); }
	public static bool buyAccessories(Career c, int boxes, ref string why) {
		double cost = boxes * ACC_COST;
		if (boxes <= 0) return false;
		if (cost > c.money) { why = "you need " + L.money(cost); return false; }
		c.money -= cost; c.taxable -= cost; c.accessories += boxes;
		return true;
	}
	public static bool buyAmmo(Career c, int boxes) { string why = null; return buyAmmo(c, boxes, ref why); }
	public static bool buyAmmo(Career c, int boxes, ref string why) {
		double cost = boxes * AMMO_COST;
		if (boxes <= 0) return false;
		if (cost > c.money) { why = "you need " + L.money(cost); return false; }
		c.money -= cost; c.taxable -= cost; c.ammo += boxes;
		return true;
	}
	public static double taxRate(Career c) {   // percent of profit, this week
		string st = "";
		foreach (var p in c.props) if (p.city >= 0) { st = places.cities()[p.city].state; break; }
		return places.FEDERAL_TAX + places.stateTax(st).business;
	}
	// the chance a customer in this store buys a box (accessory stands help)
	public static double accessoryChance(Property p) { return min(0.6, 0.18 + 0.06 * clamp(p.rating, 0.0, 5.0)); }
	public static string placeName(string kind) { return propertyKind(kind).name; }   // a property kind's name
	public static string tierName(double r) {   // how well known you are
		return r >= 80 ? "Defense supplier" : r >= 60 ? "National brand" : r >= 35 ? "Regional maker" : r >= 15 ? "Local gunsmith" : "Garage gunsmith";
	}
	// Your working day plus your staff's, as today's workstations allow (per employee: their hours, and whether their
	// station suits them)
	public static double workHours(Career c) { return L.crewToday(c).hours; }
	public static void refreshCandidates(Career c) {   // a new few people looking for work (each week, or when asked)
		c.candidates.Clear();
		int first = L.rndInt(c, 0, 2);
		for (int k = 0; k < 3; k++) {   // (one of each kind, so there's always a choice)
			Employee e = new Employee();
			string last = L.pick(c, L.LAST_STAFF);   // (GCC: the right of the + first)
			e.name = L.pick(c, L.FIRST) + " " + last;
			e.specialty = L.SPEC[(first + k) % 3];
			e.skill = min(0.95, 0.2 + 0.5 * L.rnd(c) + c.reputation / 400);
			e.wage = round((90 + 260 * e.skill) / 5) * 5;
			c.candidates.Add(e);
		}
		c.candidatesDay = c.day;
	}
	public static bool hire(Career c, int i) { string why = null; return hire(c, i, ref why); }
	public static bool hire(Career c, int i, ref string why) {
		if (i < 0 || i >= c.candidates.Count) return false;
		int stations = 0;
		foreach (var kv in c.stations) if (kv.Key != "counter") stations += kv.Value;
		stations = min(stations, c.props.Count == 0 ? shopStations(c.shopTier) : stationRoom(c));
		if (c.props.Count > 0 && c.staff.Count >= staffRoom(c)) {
			why = staffRoom(c) == 0 ? "a home garage has no room for employees: buy a shack or bigger (and set it to make guns)"
			                        : "no room for more staff in your workshops: buy a bigger place";
			return false;
		}
		if (c.staff.Count + 1 >= stations + 0) {   // (you take a bench too)
			why = "no free workstation: place another in your workshop (a bench, a lathe, a mill or a test bench)";
			return false;
		}
		c.staff.Add(c.candidates[i]);
		c.candidates.RemoveAt(i);
		return true;
	}
	public static void letGo(Career c, int i) { if (i >= 0 && i < c.staff.Count) c.staff.RemoveAt(i); }

	// (tests, screenshots) n more customers at that property's counter
	public static void addWalkins(Career c, int n, int prop) { for (int i = 0; i < n; i++) { Walkin w = L.walkin(c); w.prop = prop; c.walkins.Add(w); } }
	public static Career newCareer(uint seed) {
		Career c = new Career();
		c.on = true;
		c.rng = seed != 0 ? seed : 12345;
		for (int k = 0; k < 2; k++) c.contracts.Add(L.offer(c));   // (a couple of customers waiting on day 1)
		c.stations = newMap<int>(); c.stations["bench"] = 1; c.stations["counter"] = 1;   // (your workshop: a bench and a counter, until you build it up)
		{ Property p = new Property(); p.id = 1; p.kind = "garage"; p.role = "both"; p.stations = copyMap(c.stations); c.props.Add(p); c.here = 1; }
		refreshCandidates(c);
		for (int i = 0; i < 2; i++) c.walkins.Add(L.walkin(c));
		{   // and two who don't need a gun you've made: money on day one
			bool clean = false, ammo = false;
			for (int tries = 0; tries < 40 && !(clean && ammo); tries++) {
				Walkin x = L.errand(c);
				bool isClean = x.want == "cleaning";   // (bool& got = cleaning ? clean : ammo)
				if (x.want == "accessory" || (isClean ? clean : ammo)) continue;
				if (isClean) clean = true; else ammo = true;
				c.walkins.Add(x);
			}
		}
		c.ammo = 12; c.accessories = 4;   // (a little stock to start with)
		c.news = new List<string> {"Day 1. You've opened your shop. Design a gun, rate it on the bench, build some copies and list them in your online store.",
		                           "Until then: sell ammunition and accessories at the counter, and take in guns to clean.",
		                           "Customers' orders are under Contracts."};
		return c;
	}

	// The end of the day: the day's hours go into the builds in order; online buyers order (from stock) and some leave
	// reviews; new contracts come in, overdue ones lapse. Reported in c.news.
	public static void endDay(Career c) {
		c.news.Clear();
		// the day's work: copies in order, by you and your staff; some come out flawed, and a finisher catches most
		L.Crew crew = L.crewToday(c);
		double hours = crew.hours;
		// guns taken in to clean go first (their owners are waiting); paid when done
		for (int ji = 0; ji < c.jobs.Count; ji++) {
			Job jb = c.jobs[ji];
			double use = min(jb.hours - jb.done, hours);
			if (use <= 0) continue;
			jb.done += use; hours -= use;
			c.jobs[ji] = jb;
			if (jb.done >= jb.hours - 1e-9) {
				c.money += jb.pay; c.taxable += jb.pay; c.reputation = min(100.0, c.reputation + 0.2);
				c.news.Add(L.buf(sprintf("Cleaned %s's %s: paid %s.", jb.who, jb.what, L.money(jb.pay)), 256));
			}
		}
		c.jobs.RemoveAll(x => x.done >= x.hours - 1e-9);
		// the machines' night: each does its step for as many copies as it can, in order, at a steady quality
		foreach (var mk in machineKinds()) {
			int cap = machinesWorking(c, mk.id) * mk.perNight, did = 0;
			if (cap <= 0) continue;
			foreach (var bd in c.builds) {
				if (!c.sheets.TryGetValue(bd.gun, out var it)) continue;
				StepNeed n = L.findStep(it, mk.step);
				if (n == null) continue;
				bool hand = bd.doneSteps.Contains(mk.step);
				int have = L.ix(bd.ahead, mk.step), room = bd.qty - (hand ? 1 : 0) - have;
				int give = min(room, cap);
				if (give <= 0) continue;
				if (!hand && have == 0) bd.hoursDone = min(max(0.5, it.buildHours), bd.hoursDone + n.hours);   // (the copy on the bench)
				bd.ahead[mk.step] = have + give;
				cap -= give; did += give;
			}
			if (did != 0) c.news.Add(L.buf(sprintf("Your %s did the %s for %d cop%s.", mk.name, stepName(mk.step), did, did == 1 ? "y" : "ies"), 256));
		}
		// copies the machines (and anything you did by hand) have done every step of come off the bench now
		foreach (var bd in c.builds) {
			if (!c.sheets.TryGetValue(bd.gun, out var it)) continue;
			while (bd.qty > 0 && L.allCovered(bd, it)) {
				L.finishCopy(c, bd, it);
				c.news.Add(L.buf(sprintf("Finished a %s (machine made).", bd.gun), 256));
			}
		}
		{
			double up = 0;
			foreach (var kv in c.machines) { MachineKind? m = machineKind(kv.Key); if (m != null) up += m.Value.upkeep * kv.Value; }
			if (up > 0) { c.money -= up; c.taxable -= up; c.news.Add(L.buf(sprintf("Power and upkeep for your machines: %s.", L.money(up)), 256)); }
		}
		int caught = 0, slipped = 0;
		foreach (var bd in c.builds) {
			bool has = c.sheets.TryGetValue(bd.gun, out var it);
			double per = has ? max(0.5, it.buildHours) : 4;
			while (bd.qty > 0 && hours > 0) {
				double need = per - bd.hoursDone, use = min(need, hours);
				bd.hoursDone += use; hours -= use;
				if (bd.hoursDone >= per - 1e-9) {
					if (has) L.finishCopy(c, bd, it);   // (off the bench: its hand work's own chance of a flaw, then the crew's)
					else { bd.qty--; bd.hoursDone = 0; L.add(c.stock, bd.gun, 1); }
					c.news.Add(L.buf(sprintf("Finished a %s.", bd.gun), 256));
					if (L.rnd(c) < crew.flaw) {
						if (L.rnd(c) < crew.qc) caught++;            // (put right before it left the bench)
						else { L.add(c.flawed, bd.gun, 1); slipped++; }
					}
				}
			}
		}
		c.builds.RemoveAll(x => x.qty <= 0);
		if (caught != 0) c.news.Add(L.buf(sprintf("Your finisher caught %d flawed cop%s and put %s right.", caught, caught == 1 ? "y" : "ies", caught == 1 ? "it" : "them"), 256));
		// (slipped: nobody knows yet: the buyers find out)
		foreach (int i in crew.idle) c.news.Add(L.buf(sprintf("%s had no workstation to work at today.", c.staff[i].name), 256));
		// wages, and your people get better at it
		double wages = 0;
		for (int ei = 0; ei < c.staff.Count; ei++) { Employee e = c.staff[ei]; wages += e.wage; e.days++; e.skill = min(0.95, e.skill + 0.003); c.staff[ei] = e; }
		if (wages > 0) { c.money -= wages; c.taxable -= wages; c.news.Add(L.buf(sprintf("Paid %s in wages.", L.money(wages)), 256)); }
		if (c.candidates.Count == 0 || c.day - c.candidatesDay >= 7) refreshCandidates(c);
		// the online store: buyers look at each listing; the better it is for its price, the likelier they buy
		double income = 0;
		for (int li = 0; li < c.listings.Count; li++) {
			Listing lst = c.listings[li];   // (C++'s L: the file's helpers are L here)
			if (!lst.active || lst.price <= 0) continue;
			if (!c.sheets.TryGetValue(lst.gun, out var s)) continue;
			int lookers = 1 + (int)(c.reputation / 20) + (L.rnd(c) < 0.5 ? 1 : 0);
			double p = min(0.85, 0.3 * Math.Pow(s.value() / lst.price, 3.0));
			for (int k = 0; k < lookers; k++) {
				if (L.ix(c.stock, lst.gun) <= 0) break;
				if (L.rnd(c) >= p) continue;
				bool bad = L.ix(c.flawed, lst.gun) > 0 && L.rnd(c) * L.ix(c.stock, lst.gun) < L.ix(c.flawed, lst.gun);   // (one of the flawed ones?)
				if (bad) L.add(c.flawed, lst.gun, -1);
				L.add(c.stock, lst.gun, -1); lst.sold++; c.money += lst.price; c.taxable += lst.price; income += lst.price;
				c.listings[li] = lst;
				string who = L.buyer(c);
				c.news.Add(L.buf(sprintf("Sold a %s online for %s to %s.", lst.gun, L.money(lst.price), who), 256));
				if (L.rnd(c) < 0.5) {   // and maybe tells everyone what they think
					double vfm = L.clamp01(s.value() / lst.price * 0.8);
					GunSheet got = s.Clone();
					if (bad) got.jamRate += 10;   // a flawed copy: it jams a lot more than the design should
					double score = 1 + 4 * (0.6 * (got.rated ? L.clamp01(1 - got.jamRate / 8) : 0.5) + 0.2 * (s.moa > 0 ? L.clamp01((8 - s.moa) / 7) : 0.7) + 0.2 * vfm) + (L.rnd(c) - 0.5) * 1.2;
					int stars = max(1, min(5, (int)lround(score)));
					Review r = new Review(c.day, lst.gun, who, L.reviewText(c, got, stars, lst.price) + (bad ? " Mine must be a lemon." : ""), stars);
					c.reviews.Add(r);
					c.reputation = max(0.0, min(100.0, c.reputation + (stars - 3) * 0.8));
					c.news.Add(L.buf(sprintf("New %d-star review of the %s.", stars, lst.gun), 256));
				}
			}
		}
		if (c.reviews.Count > 200) c.reviews.RemoveRange(0, c.reviews.Count - 200);
		// contracts: accepted ones past their day lapse; old offers go elsewhere; new ones come in
		for (int ki = 0; ki < c.contracts.Count; ki++) {
			Contract k = c.contracts[ki];
			if ((k.state == 1 || k.state == 4) && c.day >= k.dueDay) {
				k.state = 3; k.verdict = "Not delivered in time.";
				c.contracts[ki] = k;
				c.reputation = max(0.0, c.reputation - 3);
				c.news.Add(L.buf(sprintf("Missed the deadline: %s for %s. Your reputation took a knock.", k.title, k.client), 256));
			}
		}
		c.contracts.RemoveAll(k => k.state == 0 && c.day >= k.dueDay - 4);
		int offered = 0;
		foreach (var k in c.contracts) if (k.state == 0) offered++;
		if (offered < 4 && (offered < 2 || L.rnd(c) < 0.5)) {
			Contract k = L.offer(c);
			c.news.Add(L.buf(sprintf("New contract offered: %s (%s, %s).", k.title, k.client, L.money(k.pay)), 256));
			c.contracts.Add(k);
		}
		if (c.contracts.Count > 60) c.contracts.RemoveRange(0, c.contracts.Count - 60);
		// tomorrow's customers at your counter (if you have one): yesterday's who didn't buy have gone
		c.walkins.Clear();
		if (c.props.Count == 0) {
			if (c.stations.ContainsKey("counter") && c.stations["counter"] > 0) {
				int n = min(5, 1 + (int)(c.reputation / 25) + (L.rnd(c) < 0.5 ? 1 : 0));
				for (int i = 0; i < n; i++) c.walkins.Add(L.walkin(c));
			}
		} else foreach (var p in c.props) {   // each store: more come in the better it looks, and some ask after what's on display
			if (!p.sells() || !p.stations.ContainsKey("counter") || p.stations["counter"] <= 0) continue;
			double @base = 1 + c.reputation / 25 + (L.rnd(c) < 0.5 ? 1 : 0);
			int n = min(8, (int)lround(@base * (0.75 + 0.25 * clamp(p.rating, 0.0, 5.0))));   // (bare: three quarters of before; five stars: twice)
			for (int i = 0; i < n; i++) {
				Walkin w = L.walkin(c);
				w.prop = p.id;
				w.budget = round(w.budget * (1 + 0.04 * clamp(p.rating, 0.0, 5.0)) / 10) * 10;
				if (p.shown.Count > 0 && L.rnd(c) < 0.35 + 0.08 * p.rating) w.interest = p.shown[L.rndInt(c, 0, p.shown.Count - 1)];
				c.walkins.Add(w);
			}
			for (int i = 0, m = 1 + (L.rnd(c) < 0.6 ? 1 : 0) + (int)(c.reputation / 40); i < m; i++) { Walkin w = L.errand(c); w.prop = p.id; c.walkins.Add(w); }   // (ammo, accessories, cleaning)
		}
		if (c.props.Count > 0 && c.accessories > 0) {   // accessories: the day's customers (and people who only came in for ammo)
			int sold = 0;
			foreach (var p in c.props) {
				if (!p.sells() || !p.stations.ContainsKey("counter")) continue;
				int people = 0;
				foreach (var w in c.walkins) if (w.prop == p.id) people++;
				people += 1 + (int)(p.rating) + (L.rnd(c) < 0.5 ? 1 : 0);   // (browsers who don't want a gun)
				double priceK = clamp(Math.Pow(45.0 / max(1.0, c.accPrice), 1.5), 0.1, 1.6);   // (dearer: fewer buy)
				for (int i = 0; i < people && c.accessories > 0; i++) if (L.rnd(c) < accessoryChance(p) * priceK) { c.accessories--; sold++; }
			}
			if (sold > 0) {
				double got = sold * c.accPrice;
				c.money += got; c.taxable += got;
				c.news.Add(L.buf(sprintf("Sold %d box%s of accessories (magazines, ammunition, holsters...): %s.", sold, sold == 1 ? "" : "es", L.money(got)), 256));
			}
		}
		if (c.props.Count > 0) {   // what your places cost to keep
			double u = dailyUpkeep(c);
			if (u > 0) { c.money -= u; c.taxable -= u; c.news.Add(L.buf(sprintf("Rent and upkeep on your properties: %s.", L.money(u)), 160)); }
		}
		if (c.badForms > 0 && L.rnd(c) < 0.08) {   // a records inspection: every transfer form with mistakes costs you
			double fine = 750.0 * c.badForms;
			c.money -= fine; c.reputation = max(0.0, c.reputation - c.badForms);
			c.news.Add(L.buf(sprintf("A compliance inspector went through your transfer records: %d form%s with mistakes. Fined %s.", c.badForms, c.badForms == 1 ? "" : "s", L.money(fine)), 256));
			c.badForms = 0;
		}
		if (c.day - c.taxDay >= 7) {   // the week's taxes on what you made
			double rate = taxRate(c), tax = max(0.0, c.taxable) * rate / 100;
			string b;
			if (tax > 0) {
				c.money -= tax; c.taxesPaid += tax;
				b = L.buf(sprintf("Taxes for the week: %s (%.1f%% of %s profit).", L.money(tax), rate, L.money(c.taxable)), 256);
			} else b = L.buf(sprintf("No tax this week: no profit (%s).", L.money(c.taxable)), 256);
			c.news.Add(b);
			c.taxable = 0; c.taxDay = c.day;
		}
		c.day++;
		c.news.Insert(0, L.buf(sprintf("Day %d.%s", c.day, income > 0 ? " Online sales yesterday: " + L.money(income) + "." : ""), 256));
	}

	// Hand a contract the copies (from stock) of a gun whose sheet was just tested. Paid if it meets the brief; if not, the
	// copies come back and the verdict says why. True if paid.
	public static bool deliver(Career c, int id, string gun, GunSheet tested) {
		for (int ki = 0; ki < c.contracts.Count; ki++) {
			Contract k = c.contracts[ki];
			if (k.id != id || k.state != 1) continue;
			if (L.ix(c.stock, gun) < k.qty) { k.verdict = "You need " + toStr(k.qty) + " built and in stock."; c.contracts[ki] = k; return false; }
			var miss = shortfalls(k, tested);
			if (miss.Count > 0) {
				k.verdict = "Turned down: ";
				for (int i = 0; i < miss.Count; i++) k.verdict += (i != 0 ? "; " : "") + miss[i];
				k.verdict += ".";
				c.contracts[ki] = k;
				return false;
			}
			c.sheets[gun] = tested.Clone();
			if (k.demo) {   // a big order: now they want to see it shot
				k.state = 4; k.delivered = gun;
				k.verdict = L.buf(sprintf("Passed their bench test. Now the range demonstration: hit the paper %d times in %d rounds.", DEMO_HITS, DEMO_SHOTS), 200);
				c.contracts[ki] = k;
				return false;
			}
			L.handOver(c, ref k, gun);
			c.contracts[ki] = k;
			return true;
		}
		return false;
	}

	// A sale refused at the counter is fine; a sale to someone who failed the check is a fine and a hit to reputation
	// (the owner's choice: no harsher consequence in a cozy game). (Used by the storefront, stage 3.)
	public static void soldToProhibited(Career c) {
		c.money -= 2500;
		c.reputation = max(0.0, c.reputation - 8);
		c.news.Add("You sold to someone who failed the check: a $2,500 fine, and word gets around.");
	}

	// ---------------------------------------------------------------- saving
	// a save from the Neon city career, which is gone (energy weapons are sandbox only): not offered
	public static bool retiredCareer(string text) {
		Json o = Json.parse(text, false);
		return o.is_object() && o.value("kind", "") == "neon";
	}
	public static string careerToJson(Career c) {
		Json o = new Json();
		o["gunsmithCareer"] = 1;
		o["money"] = c.money; o["day"] = c.day; o["reputation"] = c.reputation; o["hoursPerDay"] = c.hoursPerDay;
		o["rng"] = c.rng; o["nextId"] = c.nextId;
		Json S = Json.@object();
		foreach (var kv in c.sheets) {
			GunSheet s = kv.Value;
			Json j = Json.@object();
			j["rated"] = s.rated; j["jamRate"] = s.jamRate; j["fired"] = s.fired; j["manual"] = s.manual; j["cheats"] = s.cheats; j["caliber"] = s.caliber; j["energy"] = s.energy;
			j["velocity"] = s.velocity; j["massKg"] = s.massKg; j["recoil"] = s.recoil; j["barrelMm"] = s.barrelMm; j["moa"] = s.moa; j["capacity"] = s.capacity;
			j["twoHands"] = s.twoHands; j["posed"] = s.posed; j["parts"] = s.parts; j["buildHours"] = s.buildHours; j["materialCost"] = s.materialCost;
			S[kv.Key] = j;
		}
		foreach (var kv in c.sheets) {
			GunSheet s = kv.Value;
			if (s.steps.Count == 0) continue;
			Json A = Json.array();
			foreach (var n in s.steps) {
				Json sh = Json.array();
				foreach (var q in n.shape) sh.push_back(Json.array(q.x, q.y));
				Json x = Json.@object();
				x["kind"] = n.kind; x["parts"] = n.parts; x["hours"] = n.hours; x["part"] = n.part; x["shape"] = sh;
				A.push_back(x);
			}
			S[kv.Key]["steps"] = A;
		}
		o["sheets"] = S;
		Json st = Json.@object();
		foreach (var kv in c.stock) if (kv.Value > 0) st[kv.Key] = kv.Value;
		o["stock"] = st;
		Json Ls = Json.array();   // (C++'s L)
		foreach (var l in c.listings) { Json x = Json.@object(); x["gun"] = l.gun; x["price"] = l.price; x["active"] = l.active; x["sold"] = l.sold; Ls.push_back(x); }
		o["listings"] = Ls;
		Json B = Json.array();
		foreach (var b in c.builds) {
			Json jb = Json.@object();
			jb["gun"] = b.gun; jb["qty"] = b.qty; jb["hoursDone"] = b.hoursDone;
			if (b.doneSteps.Count > 0) jb["doneSteps"] = L.strArr(b.doneSteps);
			if (b.risk > 0) jb["risk"] = b.risk;
			if (b.ahead.Count > 0) jb["ahead"] = L.intMap(b.ahead);
			B.push_back(jb);
		}
		o["builds"] = B;
		Json R = Json.array();
		foreach (var r in c.reviews) { Json x = Json.@object(); x["day"] = r.day; x["gun"] = r.gun; x["who"] = r.who; x["text"] = r.text; x["stars"] = r.stars; R.push_back(x); }
		o["reviews"] = R;
		Json K = Json.array();
		foreach (var k in c.contracts) {
			Json x = Json.@object();
			x["id"] = k.id; x["client"] = k.client; x["title"] = k.title; x["brief"] = k.brief; x["minEnergy"] = k.minEnergy; x["maxEnergy"] = k.maxEnergy;
			x["maxJam"] = k.maxJam; x["maxKg"] = k.maxKg; x["minCapacity"] = k.minCapacity; x["hands"] = k.hands; x["maxMoa"] = k.maxMoa; x["qty"] = k.qty;
			x["pay"] = k.pay; x["dueDay"] = k.dueDay; x["state"] = k.state; x["delivered"] = k.delivered; x["verdict"] = k.verdict; x["demo"] = k.demo;
			K.push_back(x);
		}
		o["contracts"] = K;
		Json staffJ(List<Employee> v) {
			Json a = Json.array();
			foreach (var e in v) { Json x = Json.@object(); x["name"] = e.name; x["specialty"] = e.specialty; x["skill"] = e.skill; x["wage"] = e.wage; x["days"] = e.days; a.push_back(x); }
			return a;
		}
		o["staff"] = staffJ(c.staff); o["candidates"] = staffJ(c.candidates); o["candidatesDay"] = c.candidatesDay; o["shopTier"] = c.shopTier;
		Json st2 = Json.@object(); foreach (var kv in c.stations) st2[kv.Key] = kv.Value; o["stations"] = st2;
		Json fl = Json.@object(); foreach (var kv in c.flawed) if (kv.Value > 0) fl[kv.Key] = kv.Value; o["flawed"] = fl;
		Json W = Json.array();
		foreach (var w in c.walkins) {
			Json x = Json.@object();
			x["id"] = w.id; x["name"] = w.name; x["idName"] = w.idName; x["request"] = w.request; x["hands"] = w.hands; x["minEnergy"] = w.minEnergy; x["maxEnergy"] = w.maxEnergy;
			x["budget"] = w.budget; x["dob"] = w.dob; x["idDob"] = w.idDob; x["idExpires"] = w.idExpires; x["trouble"] = w.trouble; x["checked"] = w.@checked; x["result"] = w.result; x["state"] = w.state;
			x["prop"] = w.prop; x["interest"] = w.interest; x["address"] = w.address; x["idAddress"] = w.idAddress; x["idNumber"] = w.idNumber; x["idState"] = w.idState;
			x["sex"] = w.sex; x["height"] = w.height; x["weight"] = w.weight; x["birthPlace"] = w.birthPlace; x["answers"] = w.answers; x["signed"] = w.signedForm;
			x["flaws"] = L.strArr(w.flaws); x["scanned"] = w.scanned; x["scan"] = w.scan; x["txn"] = w.txn; x["badPaper"] = w.badPaper;
			W.push_back(x);
		}
		for (int i = 0; i < c.walkins.Count; i++) {
			Walkin w = c.walkins[i];
			Json j = W[i];
			if (w.want != "gun") { j["want"] = w.want; j["qty"] = w.qty; }
			if (w.want == "cleaning") { j["theirGun"] = w.theirGun; j["jobHours"] = w.jobHours; j["jobPay"] = w.jobPay; }
			if (!empty(w.typed[0]) || !empty(w.typed[1]) || !empty(w.typed[2]) || !empty(w.typed[3])) j["typed"] = Json.array(w.typed[0], w.typed[1], w.typed[2], w.typed[3]);
			if (w.step != 0) j["step"] = w.step;
		}
		o["walkins"] = W;
		Json Jb = Json.array();
		foreach (var jb in c.jobs) { Json x = Json.@object(); x["id"] = jb.id; x["who"] = jb.who; x["what"] = jb.what; x["hours"] = jb.hours; x["done"] = jb.done; x["pay"] = jb.pay; Jb.push_back(x); }
		o["jobs"] = Jb; o["ammo"] = c.ammo; o["ammoPrice"] = c.ammoPrice;
		Json P = Json.array();
		foreach (var p in c.props) {
			Json pst = Json.@object(); foreach (var kv in p.stations) pst[kv.Key] = kv.Value;
			Json x = Json.@object();
			x["id"] = p.id; x["kind"] = p.kind; x["role"] = p.role; x["name"] = p.name; x["stations"] = pst; x["rating"] = p.rating; x["shown"] = L.strArr(p.shown); x["city"] = p.city; x["address"] = p.address;
			P.push_back(x);
		}
		o["properties"] = P; o["here"] = c.here;
		o["badForms"] = c.badForms;
		if (c.machines.Count > 0) o["machines"] = L.intMap(c.machines);
		o["taxable"] = c.taxable; o["taxesPaid"] = c.taxesPaid; o["taxDay"] = c.taxDay; o["accessories"] = c.accessories; o["accPrice"] = c.accPrice;
		o["news"] = L.strArr(c.news);
		return o.dump(1);
	}

	public static bool careerFromJson(string text, ref Career @out) {
		Json o = Json.parse(text, false);
		if (o.is_discarded() || !o.is_object() || !o.contains("gunsmithCareer")) return false;
		Career c = new Career();
		c.on = true;
		c.money = o.value("money", 6000.0); c.day = o.value("day", 1); c.reputation = o.value("reputation", 0.0); c.hoursPerDay = o.value("hoursPerDay", 8.0);
		c.rng = o.value("rng", 12345u); c.nextId = o.value("nextId", 1);
		if (o.contains("sheets") && o["sheets"].is_object())
			foreach (var kv in o["sheets"].items()) {
				string k = kv.Key; Json j = kv.Value;
				GunSheet s = new GunSheet(); s.name = k;
				s.rated = j.value("rated", false); s.jamRate = j.value("jamRate", 0.0); s.fired = j.value("fired", 0); s.manual = j.value("manual", false); s.cheats = j.value("cheats", "");
				s.caliber = j.value("caliber", ""); s.energy = j.value("energy", 0.0); s.velocity = j.value("velocity", 0.0); s.massKg = j.value("massKg", 0.0);
				s.recoil = j.value("recoil", 0.0); s.barrelMm = j.value("barrelMm", 0.0); s.moa = j.value("moa", 0.0); s.capacity = j.value("capacity", 0);
				s.twoHands = j.value("twoHands", false); s.posed = j.value("posed", true); s.parts = j.value("parts", 0); s.buildHours = j.value("buildHours", 1.0); s.materialCost = j.value("materialCost", 0.0);
				if (j.contains("steps") && j["steps"].is_array())
					foreach (var x in j["steps"]) {
						StepNeed n = new StepNeed(); n.kind = x.value("kind", ""); n.parts = x.value("parts", 0); n.hours = x.value("hours", 0.0); n.part = x.value("part", "");
						if (x.contains("shape") && x["shape"].is_array()) foreach (var q in x["shape"]) if (q.is_array() && q.size() == 2) n.shape.Add(new V2(q[0].getDouble(), q[1].getDouble()));
						if (!empty(n.kind)) s.steps.Add(n);
					}
				c.sheets[k] = s;
			}
		if (o.contains("stock") && o["stock"].is_object()) foreach (var kv in o["stock"].items()) c.stock[kv.Key] = kv.Value.getInt();
		foreach (var j in o.value("listings", Json.array())) c.listings.Add(new Listing(j.value("gun", ""), j.value("price", 0.0), j.value("active", true), j.value("sold", 0)));
		foreach (var j in o.value("builds", Json.array())) {
			Build b = new Build(); b.gun = j.value("gun", ""); b.qty = j.value("qty", 0); b.hoursDone = j.value("hoursDone", 0.0);
			if (j.contains("doneSteps") && j["doneSteps"].is_array()) foreach (var x in j["doneSteps"]) if (x.is_string()) b.doneSteps.Add(x.getString());
			b.risk = j.value("risk", 0.0);
			if (j.contains("ahead") && j["ahead"].is_object()) foreach (var kv in j["ahead"].items()) if (kv.Value.is_number()) b.ahead[kv.Key] = kv.Value.getInt();
			c.builds.Add(b);
		}
		foreach (var j in o.value("reviews", Json.array())) c.reviews.Add(new Review(j.value("day", 0), j.value("gun", ""), j.value("who", ""), j.value("text", ""), j.value("stars", 3)));
		foreach (var j in o.value("contracts", Json.array())) {
			Contract k = new Contract();
			k.id = j.value("id", 0); k.client = j.value("client", ""); k.title = j.value("title", ""); k.brief = j.value("brief", "");
			k.minEnergy = j.value("minEnergy", 0.0); k.maxEnergy = j.value("maxEnergy", 0.0); k.maxJam = j.value("maxJam", 0.0); k.maxKg = j.value("maxKg", 0.0);
			k.minCapacity = j.value("minCapacity", 0); k.hands = j.value("hands", 0); k.maxMoa = j.value("maxMoa", 0.0); k.qty = j.value("qty", 1);
			k.pay = j.value("pay", 0.0); k.dueDay = j.value("dueDay", 0); k.state = j.value("state", 0); k.delivered = j.value("delivered", ""); k.verdict = j.value("verdict", "");
			k.demo = j.value("demo", false);
			c.contracts.Add(k);
		}
		void staffR(Json a, List<Employee> v) {
			if (!a.is_array()) return;
			foreach (var j in a) { Employee e = new Employee(); e.name = j.value("name", ""); e.specialty = j.value("specialty", "assembler"); e.skill = j.value("skill", 0.5); e.wage = j.value("wage", 150.0); e.days = j.value("days", 0); v.Add(e); }
		}
		if (o.contains("staff")) staffR(o["staff"], c.staff);
		if (o.contains("candidates")) staffR(o["candidates"], c.candidates);
		c.candidatesDay = o.value("candidatesDay", 0); c.shopTier = o.value("shopTier", 0);
		if (o.contains("stations") && o["stations"].is_object()) foreach (var kv in o["stations"].items()) c.stations[kv.Key] = kv.Value.getInt();
		if (o.contains("flawed") && o["flawed"].is_object()) foreach (var kv in o["flawed"].items()) c.flawed[kv.Key] = kv.Value.getInt();
		foreach (var j in o.value("walkins", Json.array())) {
			Walkin w = new Walkin();
			w.id = j.value("id", 0); w.name = j.value("name", ""); w.idName = j.value("idName", ""); w.request = j.value("request", ""); w.hands = j.value("hands", 0);
			w.minEnergy = j.value("minEnergy", 0.0); w.maxEnergy = j.value("maxEnergy", 0.0); w.budget = j.value("budget", 0.0); w.dob = j.value("dob", ""); w.idDob = j.value("idDob", "");
			w.idExpires = j.value("idExpires", ""); w.trouble = j.value("trouble", ""); w.@checked = j.value("checked", false); w.result = j.value("result", ""); w.state = j.value("state", 0);
			w.prop = j.value("prop", 1); w.interest = j.value("interest", "");
			w.address = j.value("address", ""); w.idAddress = j.value("idAddress", w.address); w.idNumber = j.value("idNumber", ""); w.idState = j.value("idState", "");
			w.sex = j.value("sex", ""); w.height = j.value("height", ""); w.weight = j.value("weight", ""); w.birthPlace = j.value("birthPlace", "");
			w.answers = j.value("answers", new string('N', formQuestions().Count)); if (!empty(w.answers) && !j.contains("answers")) w.answers = L.setAt(w.answers, 0, 'Y');
			w.signedForm = j.value("signed", true);
			if (j.contains("flaws") && j["flaws"].is_array()) foreach (var f in j["flaws"]) if (f.is_string()) w.flaws.Add(f.getString());
			w.scanned = j.value("scanned", false); w.scan = j.value("scan", ""); w.txn = j.value("txn", ""); w.badPaper = j.value("badPaper", false);
			w.want = j.value("want", "gun"); w.qty = j.value("qty", 1);
			w.theirGun = j.value("theirGun", ""); w.jobHours = j.value("jobHours", 0.0); w.jobPay = j.value("jobPay", 0.0);
			if (j.contains("typed") && j["typed"].is_array()) for (int i = 0; i < 4 && i < j["typed"].size(); i++) if (j["typed"][i].is_string()) w.typed[i] = j["typed"][i].getString();
			w.step = j.value("step", 0);
			c.walkins.Add(w);
		}
		if (o.contains("news") && o["news"].is_array()) foreach (var n in o["news"]) if (n.is_string()) c.news.Add(n.getString());
		foreach (var j in o.value("properties", Json.array())) {
			Property p = new Property();
			p.id = j.value("id", 1); p.kind = j.value("kind", "garage"); p.role = j.value("role", "both"); p.name = j.value("name", "");
			if (j.contains("stations") && j["stations"].is_object()) foreach (var kv in j["stations"].items()) p.stations[kv.Key] = kv.Value.getInt();
			p.rating = j.value("rating", 0.0);
			if (j.contains("shown") && j["shown"].is_array()) foreach (var g in j["shown"]) if (g.is_string()) p.shown.Add(g.getString());
			p.city = j.value("city", -1); p.address = j.value("address", "");
			c.props.Add(p);
		}
		c.here = o.value("here", 1);
		c.badForms = o.value("badForms", 0);
		c.taxable = o.value("taxable", 0.0); c.taxesPaid = o.value("taxesPaid", 0.0); c.taxDay = o.value("taxDay", c.day);
		c.accessories = o.value("accessories", 0); c.accPrice = o.value("accPrice", 45.0);
		if (o.contains("machines") && o["machines"].is_object()) foreach (var kv in o["machines"].items()) if (kv.Value.is_number()) c.machines[kv.Key] = kv.Value.getInt();
		c.ammo = o.value("ammo", 0); c.ammoPrice = o.value("ammoPrice", 24.0);
		foreach (var j in o.value("jobs", Json.array())) {
			Job jb = new Job(); jb.id = j.value("id", 0); jb.who = j.value("who", ""); jb.what = j.value("what", "");
			jb.hours = j.value("hours", 1.0); jb.done = j.value("done", 0.0); jb.pay = j.value("pay", 0.0);
			c.jobs.Add(jb);
		}
		if (c.stations.Count == 0) {   // a career from before the workshop (0.5): it starts with what a new one has (once the
		                               // workshop is built, its map is counted instead)
			c.stations = newMap<int>(); c.stations["bench"] = 1; c.stations["counter"] = 1;
			if (c.candidates.Count == 0) refreshCandidates(c);
			if (c.walkins.Count == 0) for (int i = 0; i < 2; i++) c.walkins.Add(L.walkin(c));
		}
		ensureProperties(c);   // (an older career: its shop becomes its first property)
		@out = c;
		return true;
	}

	// ---------------------------------------------------------------- stage 3: the counter
	// The transfer form's questions (a made-up form, in plain words). The first must be answered Yes; the rest No: any
	// other answer means they can't buy.
	public static List<string> formQuestions() {
		return L.questions ??= new List<string> {
			"Are you buying this firearm for yourself (not on behalf of someone else)?",
			"Are you facing charges for a crime that could send you to prison for more than a year?",
			"Have you ever been convicted of a crime that could have sent you to prison for more than a year?",
			"Are you a fugitive from justice?",
			"Do you unlawfully use, or are you addicted to, any controlled substance?",
			"Has a court ever found you mentally incompetent, or committed you to a mental institution?",
			"Were you discharged from the armed forces under dishonorable conditions?",
			"Are you subject to a court order restraining you from harassing or threatening a partner or child?",
			"Are you in the country unlawfully?"};
	}
	// Run the check (as if their ID's details were typed in right)
	public static void runCheck(Career c, int id) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.@checked) return;
		string nm = w.idName;
		string first = L.firstWord(nm), last = substr(nm, rfind(nm, ' ') + 1);
		submitCheck(c, id, last, first, w.idDob, w.idNumber);
	}
	// hand their form back: they correct its mistakes (true if there were any)
	public static bool fixForm(Career c, int id) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.flaws.Count == 0) return false;
		foreach (var f in w.flaws) {
			if (f == "blank") for (int i = 0; i < w.answers.Length; i++) if (w.answers[i] == ' ') w.answers = L.setAt(w.answers, i, i == 0 ? 'Y' : 'N');
			if (f == "unsigned") w.signedForm = true;
			if (f == "address") w.address = w.idAddress;
			if (f == "dob") w.dob = w.idDob;
		}
		w.flaws.Clear();
		return true;
	}
	public static string scanId(Career c, int id) {   // VALID, EXPIRED or NOT VALID
		Walkin w = L.findWalkin(c, id);
		if (w == null) return "";
		w.scanned = true;
		w.scan = w.trouble == "fakeid" ? "NOT VALID" : w.trouble == "expired" ? "EXPIRED" : "VALID";
		return w.scan;
	}
	// the check system: what you typed in. NO MATCH (a typo, or details that aren't on their ID: try again), or PROCEED,
	// DELAYED (not today) or DENIED for the person on the ID
	public static string submitCheck(Career c, int id, string last, string first, string dob, string idNo) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0) return "";
		if (w.@checked) return w.result;
		string nm = w.idName;
		string f0 = L.firstWord(nm), l0 = substr(nm, rfind(nm, ' ') + 1);
		if (L.trimLower(last) != L.trimLower(l0) || L.trimLower(first) != L.trimLower(f0) || L.trimLower(dob) != L.trimLower(w.idDob) || L.trimLower(idNo) != L.trimLower(w.idNumber))
			return "NO MATCH";   // (a typo, or details that aren't the ID's: the system can't find them)
		w.@checked = true;
		w.txn = places.transferNumber((uint)w.id * 7u + (uint)c.day);
		w.result = w.trouble == "denied" ? "DENIED" : L.rnd(c) < 0.03 ? "DELAYED" : "PROCEED";   // (an ID that doesn't match the
		                                                              // form, a fake or one that's run out: the check doesn't see that. You do, if you look.)
		return w.result;
	}
	public static bool sellToWalkin(Career c, int id, string gun, double price) { string why = null; return sellToWalkin(c, id, gun, price, ref why); }
	public static bool sellToWalkin(Career c, int id, string gun, double price, ref string why) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0) { why = "they've gone"; return false; }
		if (w.want != "gun") { why = "they're not after a gun"; return false; }
		if (!w.@checked) { why = "run the background check first"; return false; }
		if (w.result == "DELAYED") { why = "the check came back DELAYED: not today"; return false; }
		if (w.result == "DENIED") { why = "the check DENIED them"; return false; }
		if (L.ix(c.stock, gun) <= 0) { why = "none in stock"; return false; }
		if (!c.sheets.TryGetValue(gun, out var s)) { why = "rate it first"; return false; }
		if (w.hands == 1 && (!s.posed || s.twoHands)) { why = "\"I'm after a handgun.\""; return false; }
		if (w.hands == 2 && (!s.posed || !s.twoHands)) { why = "\"I wanted a long gun.\""; return false; }
		if (w.minEnergy > 0 && s.energy < w.minEnergy) { why = "\"Bit light for what I need.\""; return false; }
		if (w.maxEnergy > 0 && s.energy > w.maxEnergy) { why = "\"That's more gun than I want.\""; return false; }
		bool wanted = !empty(w.interest) && w.interest == gun;   // the one they saw on display
		if (price > w.budget * (wanted ? 1.15 : 1.0)) { why = "\"That's more than I can spend.\""; return false; }
		bool bad = L.ix(c.flawed, gun) > 0 && L.rnd(c) * L.ix(c.stock, gun) < L.ix(c.flawed, gun);
		if (bad) L.add(c.flawed, gun, -1);
		L.add(c.stock, gun, -1);
		c.money += price; c.taxable += price;
		w.state = 1;
		if (w.flaws.Count > 0) { w.badPaper = true; c.badForms++; }   // (the form still has mistakes on it: on record)
		c.reputation = min(100.0, c.reputation + (wanted ? 0.5 : 0.3));
		c.news.Add(L.buf(sprintf("Sold a %s over the counter to %s for %s.", gun, w.name, L.money(price)), 200));
		if (!empty(w.trouble)) soldToProhibited(c);   // (they shouldn't have had it)
		return true;
	}
	// send them away, or call the police
	public static void refuseWalkin(Career c, int id, bool police) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0) return;
		w.state = police ? 3 : 2;
		if (!empty(w.trouble) && police) { c.reputation = min(100.0, c.reputation + 2); c.news.Add("The deputies came for " + w.name + ". The sheriff thanks you for the call."); }
		else if (empty(w.trouble) && police) { c.reputation = max(0.0, c.reputation - 2); c.news.Add("You called the police on " + w.name + ", who'd done nothing wrong. Awkward."); }
		else if (empty(w.trouble)) c.reputation = max(0.0, c.reputation - 0.3);   // (a customer turned away for nothing)
	}

	// a customer after ammunition or accessories: sold from stock at your price (no paperwork). True if they bought.
	public static bool sellSupplies(Career c, int id, int boxes) { string why = null; return sellSupplies(c, id, boxes, ref why); }
	public static bool sellSupplies(Career c, int id, int boxes, ref string why) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0) { why = "they've gone"; return false; }
		bool ammo = w.want == "ammo";
		if (!ammo && w.want != "accessory") { why = "they're not after that"; return false; }
		int stock = ammo ? c.ammo : c.accessories;   // (int& stock: written back below)
		double price = ammo ? c.ammoPrice : c.accPrice;
		if (stock <= 0) { why = ammo ? "no ammunition in stock: order some on the computer (Online store)" : "no accessories in stock: order some on the computer (Online store)"; return false; }
		boxes = clamp(boxes, 1, min(stock, w.qty));
		double typical = ammo ? 24 : 45;
		if (price > typical * 2.2) { why = "\"How much? I'll get it online.\""; return false; }
		stock -= boxes;
		if (ammo) c.ammo = stock; else c.accessories = stock;
		double got = boxes * price;
		c.money += got; c.taxable += got;
		w.state = 1;
		c.reputation = min(100.0, c.reputation + 0.05);
		c.news.Add(L.buf(sprintf("Sold %s %d box%s of %s for %s.", w.name, boxes, boxes == 1 ? "" : "es", ammo ? "ammunition" : "accessories", L.money(got)), 200));
		return true;
	}
	// a customer's gun to clean: taken in as a job (paid when it's done, at the end of a day)
	public static bool takeJob(Career c, int id) { string why = null; return takeJob(c, id, ref why); }
	public static bool takeJob(Career c, int id, ref string why) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0 || w.want != "cleaning") { why = "they've gone"; return false; }
		Job jb = new Job(); jb.id = c.nextId++; jb.who = w.name; jb.what = w.theirGun; jb.hours = max(0.25, w.jobHours); jb.pay = w.jobPay;
		c.jobs.Add(jb);
		w.state = 1;
		c.news.Add(L.buf(sprintf("Took in %s's %s to clean (%.2g h, %s when it's done).", w.name, w.theirGun, jb.hours, L.money(jb.pay)), 200));
		return true;
	}
	// Plain words for what's wrong with their paperwork (empty: nothing to see): mistakes on the form, an ID that doesn't
	// match it or has run out, the scanner's answer, answers that mean they can't buy. For players who'd rather not read
	// every line (Settings > Interface > Paperwork help).
	public static List<string> paperworkProblems(Walkin w) {
		var p = new List<string>();
		if (w.want != "gun") return p;
		for (int i = 0; i < w.answers.Length; i++) {
			string q = toStr(i + 9);   // (the form numbers them 9 to 17, after its own details)
			if (w.answers[i] == ' ') p.Add("Question " + q + " is left blank. Hand the form back.");
			else if (i == 0 && w.answers[i] != 'Y') p.Add("They say they're NOT buying it for themselves (question 9). They can't buy.");
			else if (i > 0 && w.answers[i] == 'Y') p.Add("They answered Yes to question " + q + ". They can't buy.");
		}
		if (!w.signedForm) p.Add("The form isn't signed. Hand it back.");
		if (w.name != w.idName) p.Add("The name on the ID (" + w.idName + ") is not the name on the form (" + w.name + "). Don't sell.");
		if (w.dob != w.idDob) p.Add("The date of birth on the form is not the one on the ID. Hand the form back.");
		if (w.address != w.idAddress) p.Add("The address on the form is not the one on the ID. Hand the form back.");
		if (w.scanned && w.scan == "EXPIRED") p.Add("The ID has run out. Don't sell.");
		if (w.scanned && w.scan == "NOT VALID") p.Add("The scanner says the ID is NOT VALID: a fake. Don't sell.");
		if (w.@checked && w.result == "DENIED") p.Add("The check DENIED them. Don't sell.");
		if (w.@checked && w.result == "DELAYED") p.Add("The check came back DELAYED: not today.");
		return p;
	}
	// The paperwork done for you: the form handed back if it has mistakes, the ID scanned, the check filled in from the
	// ID and submitted. Returns the check's answer.
	public static string doPaperwork(Career c, int id) {
		Walkin w = L.findWalkin(c, id);
		if (w == null || w.state != 0 || w.want != "gun") return "";
		// a form with mistakes they can put right goes back to them (a name that isn't theirs stays: that's for you to see)
		fixForm(c, id);
		if (!w.scanned) scanId(c, id);
		string nm = w.idName;
		w.typed[0] = substr(nm, rfind(nm, ' ') + 1); w.typed[1] = L.firstWord(nm); w.typed[2] = w.idDob; w.typed[3] = w.idNumber;
		w.step = 3;
		return submitCheck(c, id, w.typed[0], w.typed[1], w.typed[2], w.typed[3]);
	}

	// ---------------------------------------------------------------- stage 4: the range demonstration
	// A big order's range demonstration: hits on paper out of the rounds fired. Paid if it passes.
	public static bool demoResult(Career c, int id, string gun, int hits, int shots) {
		for (int ki = 0; ki < c.contracts.Count; ki++) {
			Contract k = c.contracts[ki];
			if (k.id != id || k.state != 4) continue;
			if (L.ix(c.stock, gun) < k.qty) { k.verdict = "You need " + toStr(k.qty) + " built and in stock."; c.contracts[ki] = k; return false; }
			if (hits >= DEMO_HITS) {
				L.handOver(c, ref k, gun);
				k.verdict += L.buf(sprintf(" The demonstration went well: %d hits in %d rounds.", hits, shots), 240);
				c.contracts[ki] = k;
				c.reputation = min(100.0, c.reputation + 2);
				return true;
			}
			k.state = 4;
			k.verdict = L.buf(sprintf("The demonstration fell short: %d hits in %d rounds (they want %d). You can try again before the deadline.", hits, shots, DEMO_HITS), 240);
			c.contracts[ki] = k;
			c.reputation = max(0.0, c.reputation - 1);
			return false;
		}
		return false;
	}
}

file static class L {
	public static List<MachineKind> machines;          // (machineKinds()'s static list)
	public static List<PropertyKind> kinds;            // (propertyKinds()'s static list)
	public static List<string> questions;              // (formQuestions()'s static list)

	public static double clamp01(double v) { return max(0.0, min(1.0, v)); }
	public static uint nextRand(ref uint s) { s = s * 1664525u + 1013904223u; return s >> 8; }
	public static double rnd(Career c) { return (nextRand(ref c.rng) & 0xFFFFFF) / (double)0x1000000; }   // 0 .. 1
	public static int rndInt(Career c, int lo, int hi) { return lo + (int)(rnd(c) * (hi - lo + 1) * 0.99999); }
	public static T pick<T>(Career c, List<T> v) { return v[min(v.Count - 1, (int)(rnd(c) * v.Count))]; }
	public static string money(double v) { return buf(sprintf("$%.0f", v), 32); }
	// what a gun of a round this strong sells for, before its quality (pistols a few hundred, rifles about a thousand)
	public static string TextLine(string fmt, double v) { return buf(sprintf(fmt, v), 64); }
	public static double baseValue(double energy, bool twoHands, int capacity) {
		return 250 + 120 * Math.Log2(1 + max(0.0, energy) / 100) + (twoHands ? 250 : 0) + 4 * min(capacity, 30);
	}
	// snprintf into a char[n]: at most n - 1 characters
	public static string buf(string s, int n) => s.Length > n - 1 ? s.Substring(0, n - 1) : s;
	// std::map's m[k]: the value, the key added as 0 when it's missing
	public static int ix(SortedDictionary<string, int> m, string k) { if (!m.TryGetValue(k, out int v)) m[k] = v = 0; return v; }
	public static double ix(SortedDictionary<string, double> m, string k) { if (!m.TryGetValue(k, out double v)) m[k] = v = 0; return v; }
	public static void add(SortedDictionary<string, int> m, string k, int n) { m[k] = ix(m, k) + n; }   // m[k] += n
	// s[i] = ch
	public static string setAt(string s, int i, char ch) { char[] a = s.ToCharArray(); a[i] = ch; return new string(a); }
	// name.substr(0, name.find(' ')): the whole name when it has no space
	public static string firstWord(string s) { int sp = find(s, ' '); return sp < 0 ? s : substr(s, 0, sp); }
	public static Json strArr(List<string> v) { Json a = Json.array(); foreach (var x in v) a.push_back(x); return a; }
	public static Json intMap(SortedDictionary<string, int> m) { Json o = Json.@object(); foreach (var kv in m) o[kv.Key] = kv.Value; return o; }

	public static List<V2> shapeOf(BodyDef b) {   // a part's outline about its middle, at most ~48 corners
		List<V2> o = outlineOf(b), @out = new List<V2>();
		if (o.Count == 0) return @out;
		V2 c = centroidOf(b);
		int step = max(1, o.Count / 48);
		for (int i = 0; i < o.Count; i += step) @out.Add(new V2(round((o[i].x - c.x) * 10) / 10, round((o[i].y - c.y) * 10) / 10));
		return @out;
	}
	public static StepNeed findStep(GunSheet s, string k) {
		foreach (var n in s.steps) if (n.kind == k) return n;
		return null;
	}
	// the current copy: is this step already done (by hand, or by a machine ahead of it)?
	public static bool coveredNow(Build bd, string k) {
		if (bd.doneSteps.Contains(k)) return true;
		return bd.ahead.TryGetValue(k, out int a) && a > 0;
	}
	// the copy on the bench is finished: into stock (flawed by the chance its hand work left), the next one starts with
	// what the machines have already done for it
	public static bool finishCopy(Career c, Build bd, GunSheet s) {
		bool flawed = bd.risk > 0 && rnd(c) < min(0.9, bd.risk);   // (no roll without hand work: older careers run as before)
		bd.qty--; add(c.stock, bd.gun, 1);
		if (flawed) add(c.flawed, bd.gun, 1);
		foreach (var k in new List<string>(bd.ahead.Keys)) {
			int n = bd.ahead[k];
			if (n > 0 && !bd.doneSteps.Contains(k)) bd.ahead[k] = n - 1;
		}
		bd.doneSteps.Clear(); bd.risk = 0;
		bd.hoursDone = 0;
		foreach (var n in s.steps) if (coveredNow(bd, n.kind)) bd.hoursDone += n.hours;   // (the machines' share, already done)
		return flawed;
	}
	public static bool allCovered(Build bd, GunSheet s) {
		if (s.steps.Count == 0) return false;
		foreach (var n in s.steps) if (!coveredNow(bd, n.kind)) return false;
		return true;
	}
	public static bool provesOut(string kind) { return kind == "retail" || kind == "warehouse"; }

	public static readonly List<string> MEN = new() { "Dale", "Hank", "Wendell", "Earl", "Luis", "Rusty", "Gus", "Floyd", "Otis", "Delbert", "Kenji", "Darnell", "Tomas", "Ravi", "Arturo", "Bo" };
	public static readonly List<string> WOMEN = new() { "Marisol", "Priya", "Tamsin", "Bea", "Corinne", "Aiyana", "Nadia", "Yvette", "Mei", "Ingrid", "Lucia", "Shonda" };
	public static readonly List<string> EITHER = new() { "Jo", "Kim", "Sam", "Alex" };
	public static readonly List<string> FIRST = MEN.Concat(WOMEN).Concat(EITHER).ToList();
	public static readonly List<string> PLACE = new() { "Amarillo, TX", "Boise, ID", "Dothan, AL", "Bangor, ME", "Casper, WY", "Flagstaff, AZ", "Duluth, MN",
	                                                    "Tulsa, OK", "Macon, GA", "Billings, MT", "Erie, PA", "Spokane, WA", "Paducah, KY", "Ely, NV" };
	// (refreshCandidates' LAST and SPEC)
	public static readonly List<string> LAST_STAFF = new() { "Hensley", "Okafor", "Brandt", "Castillo", "Mbeki", "Larsen", "Duval", "Petrov", "Nakamura", "Quinlan", "Ruiz", "Abernathy" };
	public static readonly List<string> SPEC = new() { "machinist", "assembler", "finisher" };

	public static string buyer(Career c) {
		// (GCC: pick(c, PLACE), then the letter, then pick(c, FIRST): the + chain from its right)
		string place = pick(c, PLACE);
		string letter = ((char)('A' + rndInt(c, 0, 25))).ToString();
		string first = pick(c, FIRST);
		return first + " " + letter + ". (" + place + ")";
	}

	public static string reviewText(Career c, GunSheet s, int stars, double price) {
		var bits = new List<string>();
		// what it did in their hands: the bench's jam rate, as a few hundred rounds would show it
		int rounds = 150 + rndInt(c, 0, 350), jams = 0;
		for (int i = 0; i < rounds; i++) if (rnd(c) * 100 < s.jamRate) jams++;
		string b;
		if (s.manual) b = sprintf("Worked the action through %d rounds%s.", rounds, jams == 0 ? " and it never missed a beat" : jams < 3 ? ", a couple of hiccups" : " and it kept choking");
		else if (jams == 0) {
			string[] clean = {"Ran %d rounds without a single stoppage.", "%d rounds of cheap range ammo, zero malfunctions.", "Put %d through it this weekend. Not one hiccup.",
			                  "Fed everything I tried, %d rounds and counting.", "%d rounds in and it hasn't missed once."};
			b = sprintf(clean[rndInt(c, 0, 4)], rounds);
		}
		else if (jams < 3) b = sprintf("%d stoppage%s in %d rounds. Not bad.", jams, jams == 1 ? "" : "s", rounds);
		else if (jams < 10) b = sprintf("Jammed %d times in %d rounds. Needs work.", jams, rounds);
		else b = sprintf("Couldn't get through a magazine without a jam (%d in %d rounds).", jams, rounds);
		bits.Add(buf(b, 200));
		if (rnd(c) < 0.4) bits.Add(pick(c, new List<string>{"Fit and finish are clean.", "Trigger breaks nice and crisp.", "Took it to the range with my dad, he wants one now.",
		                                                     "Shipped fast, well packed.", "Sights were right on out of the box.", "Feels good in the hand.", "Took a while to break in."}));
		if (s.moa > 0 && s.moa < 2) bits.Add(pick(c, new List<string>{"Groups like a laser.", "Tight little groups at 100.", "More accurate than I am."}));
		else if (s.moa > 5) bits.Add(pick(c, new List<string>{"Accuracy is minute-of-barn.", "Couldn't keep it on paper past 15 yards.", "Spreads them all over."}));
		double kickLimit = s.twoHands ? 5 : 6;
		if (s.recoil > kickLimit) bits.Add(pick(c, new List<string>{"Kicks like a mule.", "My wrist is still sore.", "Recoil is brutal."}));
		else if (s.recoil < kickLimit * 0.5) bits.Add(pick(c, new List<string>{"Soft shooter.", "Barely moves when it fires.", "Gentle on the hands."}));
		if (!s.twoHands && s.massKg > 1.4) bits.Add("Heavy to carry all day.");
		if (s.twoHands && s.massKg > 10) bits.Add("A boat anchor.");
		double vfm = s.value() / max(1.0, price);
		if (vfm > 1.25) bits.Add("A steal at this price.");
		else if (vfm < 0.8) bits.Add("Overpriced for what it is.");
		string open = stars >= 5 ? pick(c, new List<string>{"Love it.", "Outstanding work.", "Buying another."})
		            : stars == 4 ? pick(c, new List<string>{"Solid gun.", "Happy with it.", "Good piece."})
		            : stars == 3 ? pick(c, new List<string>{"It's okay.", "Mixed feelings.", "Does the job, mostly."})
		            : stars == 2 ? pick(c, new List<string>{"Disappointed.", "Not great.", "Expected better."})
		            : pick(c, new List<string>{"Avoid.", "Sent it back.", "What a mess."});
		string t = open;
		foreach (var x in bits) t += " " + x;
		return t;
	}

	// a contract's template; premium: what the client pays per gun over the shelf price. Agencies, armies and security
	// firms pay big: they want guns that run, on time, with paperwork, spares and support.
	public struct Tpl {
		public string title; public string brief; public double minE, maxE, maxJam, maxKg; public int minCap, hands; public double maxMoa; public int qMin, qMax; public double rep; public bool demo; public double premium;
		public Tpl(string title, string brief, double minE, double maxE, double maxJam, double maxKg, int minCap, int hands, double maxMoa, int qMin, int qMax, double rep, bool demo = false, double premium = 1) {
			this.title = title; this.brief = brief; this.minE = minE; this.maxE = maxE; this.maxJam = maxJam; this.maxKg = maxKg; this.minCap = minCap; this.hands = hands;
			this.maxMoa = maxMoa; this.qMin = qMin; this.qMax = qMax; this.rep = rep; this.demo = demo; this.premium = premium;
		}
	}
	public static readonly List<Tpl> TPL = new() {   // (offer's T)
		new Tpl("A pocket pistol", "Something small and light I can carry every day. It has to work every time.", 150, 700, 3, 1.0, 6, 1, 0, 1, 1, 0),
		new Tpl("A deer rifle", "A rifle for whitetail out to 200 yards. Accuracy matters more than anything.", 1800, 0, 6, 0, 0, 2, 2.5, 1, 1, 0),
		new Tpl("A ranch carbine", "Something handy for coyotes and the truck. Light, holds a few.", 500, 2500, 5, 6.5, 5, 2, 0, 1, 1, 0),
		new Tpl("A competition pistol", "For steel matches: accurate, soft-shooting, and it must not jam.", 300, 800, 1.5, 0, 10, 1, 4, 1, 1, 0),
		new Tpl("Something cursed", "I run a YouTube channel. Build me the weirdest thing you can that still goes bang now and then.", 0, 0, 30, 0, 0, 0, 0, 1, 1, 0),
		new Tpl("A big-bore revolver substitute", "I want a handgun that hits like a truck. Weight and kick don't scare me.", 1000, 0, 8, 0, 0, 1, 0, 1, 1, 0),
		new Tpl("Guns for a security firm", "Sidearms for our guards: reliable above all, enough rounds.", 300, 800, 2, 1.3, 10, 1, 0, 3, 6, 15, false, 1.8),
		new Tpl("Rifles for a hunting lodge", "Loaner rifles for our guests. Accurate and dependable.", 1800, 0, 4, 9, 3, 2, 3, 3, 6, 25, false, 1.3),
		new Tpl("Armed guards for a bank chain", "Sidearms for an armored-car and branch security contract. Dependable and compact.", 300, 800, 1.5, 1.2, 12, 1, 0, 8, 16, 30, false, 2.0),
		// big orders: once you're known. They test it on the bench, then want to see it shot on the range.
		new Tpl("Sidearms for the county sheriff", "Duty pistols for our deputies. Dependable, enough rounds, not too heavy. We'll want to see it shot.", 300, 800, 1.5, 1.3, 12, 1, 0, 10, 20, 35, true, 2.4),
		new Tpl("Patrol rifles for the state police", "Rifles for our troopers' cars: accurate and reliable. A range demonstration first.", 1200, 3500, 2, 0, 20, 2, 3, 8, 15, 45, true, 2.6),
		new Tpl("Entry guns for a SWAT team", "Compact, hard-hitting and utterly reliable, for a city tactical unit. They'll test it themselves on the range.", 400, 2500, 1, 4.5, 15, 0, 3, 6, 12, 50, true, 3.0),
		new Tpl("Rifles for a private military contractor", "A contract overseas needs rifles that run in dust and heat. Bench test and a demonstration.", 1200, 3500, 1.5, 0, 20, 2, 3, 20, 40, 60, true, 3.2),
		new Tpl("Service pistols for the Army", "A sidearm for the troops. It has to run, every time. Bench test and a demonstration.", 300, 800, 1, 1.2, 15, 1, 0, 40, 80, 65, true, 3.4),
		new Tpl("Service rifles for the Marines", "A rifle for the infantry: accurate, tough, holds plenty. Bench test and a demonstration.", 1200, 3500, 1, 0, 20, 2, 2.5, 50, 120, 75, true, 3.6),
	};
	// a customer's brief, by what kind of order it is; bigger orders once you're better known
	public static Contract offer(Career c) {
		Contract k = new Contract();
		k.id = c.nextId++;
		var open = new List<Tpl>();
		foreach (var t0 in TPL) if (c.reputation >= t0.rep) open.Add(t0);
		Tpl t = open[min(open.Count - 1, (int)(rnd(c) * open.Count))];
		k.title = t.title; k.brief = t.brief;
		k.minEnergy = t.minE; k.maxEnergy = t.maxE; k.maxJam = t.maxJam; k.maxKg = t.maxKg; k.minCapacity = t.minCap; k.hands = t.hands; k.maxMoa = t.maxMoa;
		k.qty = rndInt(c, t.qMin, t.qMax);
		k.demo = t.demo;
		if (t.qMax > 1) {
			string tt = t.title;
			if (find(tt, "sheriff") >= 0) k.client = pick(c, new List<string>{"Travis County Sheriff's Office", "Maricopa Valley Sheriff", "Cascade County Sheriff", "Pine Hollow County Sheriff"});
			else if (find(tt, "state police") >= 0) k.client = pick(c, new List<string>{"State Highway Patrol", "State Police, Troop C", "Department of Public Safety"});
			else if (find(tt, "SWAT") >= 0) k.client = pick(c, new List<string>{"Metro PD Tactical Unit", "City SWAT, East Division", "Regional Special Response Team"});
			else if (find(tt, "Army") >= 0 || find(tt, "Marines") >= 0) k.client = pick(c, new List<string>{"Army Contracting Command", "Marine Corps Systems Command", "Defense Logistics Office"});
			else if (find(tt, "contractor") >= 0) k.client = pick(c, new List<string>{"Sandline Global", "Blackridge Solutions", "Vantage Risk Group"});
			else if (find(tt, "bank") >= 0) k.client = pick(c, new List<string>{"Armored Transit Co.", "Keystone Bank Security", "Union Courier Services"});
			else k.client = pick(c, new List<string>{"Ironwood Security", "Coldwater Lodge", "Redline Protection", "Big Sky Outfitters"});
		} else k.client = buyer(c);
		double e = t.maxE > 0 ? (t.minE + t.maxE) / 2 : max(t.minE, 600.0);
		double each = k.qty >= 3 ? baseValue(e, t.hands == 2, t.minCap) * t.premium * (0.95 + 0.25 * rnd(c))   // (agencies and firms: their premium over the shelf price)
		                         : baseValue(e, t.hands == 2, t.minCap) * (1.25 + 0.4 * rnd(c)) + 150;   // bespoke work pays better than the shelf
		k.pay = round(each * k.qty / 10) * 10;
		k.dueDay = c.day + rndInt(c, 6, 12) + (k.qty >= 10 ? k.qty / 2 + 10 : 2 * k.qty);
		return k;
	}

	// who works where today: each employee at a station that suits them (or a bench, slower), as far as your building allows
	public sealed record class Crew : ICloneable<Crew> {
		public double hours = 0, flaw = 0, qc = 0; public List<int> idle = new();
		Crew ICloneable<Crew>.Clone() { var c = this with { }; c.idle = copyList(idle); return c; }
	}
	public static Crew crewToday(Career c) {
		Crew w = new Crew();
		int get(string k) { return c.stations.TryGetValue(k, out int v) ? v : 0; }
		int bench = get("bench"), lathe = get("lathe"), mill = get("mill"), qc = get("qc");
		int room = c.props.Count == 0 ? shopStations(c.shopTier) : stationRoom(c);   // (stations past what your buildings hold don't count)
		void cut(ref int n) { int k = min(n, room); room -= k; n = k; }
		cut(ref bench); cut(ref lathe); cut(ref mill); cut(ref qc);
		double flawHours = 0;
		// you: your own day, at a bench if there is one
		if (bench > 0) bench--;
		w.hours = c.hoursPerDay; flawHours += c.hoursPerDay * 0.03;
		int machines = lathe + mill;
		for (int i = 0; i < c.staff.Count; i++) {
			Employee e = c.staff[i];
			double eff = 0;
			if (e.specialty == "machinist") { if (machines > 0) { machines--; eff = 1.15; } else if (bench > 0) { bench--; eff = 0.8; } }
			else if (e.specialty == "finisher") {
				if (qc > 0) { qc--; eff = 0.6; w.qc = max(w.qc, 0.5 + 0.45 * e.skill); }   // (checking copies takes most of their day)
				else if (bench > 0) { bench--; eff = 0.7; }
			} else { if (bench > 0) { bench--; eff = 1.1; } else if (machines > 0) { machines--; eff = 0.8; } }
			if (eff <= 0) { w.idle.Add(i); continue; }
			double h = 8 * (0.55 + 0.6 * e.skill) * eff;
			w.hours += h; flawHours += h * (1 - e.skill) * 0.2;
		}
		w.flaw = w.hours > 0 ? flawHours / w.hours : 0;
		return w;
	}

	// someone at your counter: what they want, their form and their ID. One in a hundred can't buy: the check denies them,
	// or their ID doesn't match the form, or it's run out
	public struct Want {
		public string text; public int hands; public double minE, maxE;
		public Want(string text, int hands, double minE, double maxE) { this.text = text; this.hands = hands; this.minE = minE; this.maxE = maxE; }
	}
	public static readonly List<string> LAST = new() { "Hensley", "Okafor", "Brandt", "Castillo", "Larsen", "Duval", "Petrov", "Quinlan", "Ruiz", "Abernathy", "Whitlock", "Sato" };
	public static readonly List<Want> W = new() {
		new Want("My first handgun. Something easy to shoot.", 1, 150, 700), new Want("Something for home defense.", 0, 400, 0), new Want("A deer rifle for the season.", 2, 1800, 0),
		new Want("Just something fun to plink with.", 0, 0, 500), new Want("A carry gun. Small, if you've got it.", 1, 150, 700), new Want("Anything with some real punch.", 0, 1500, 0),
		new Want("A truck gun. Nothing fancy.", 2, 400, 2500), new Want("Show me what you've got.", 0, 0, 0)};
	public static Walkin walkin(Career c) {
		Walkin w = new Walkin();
		w.id = c.nextId++;
		string first = pick(c, FIRST), last = pick(c, LAST);
		w.name = first + " " + ((char)('A' + rndInt(c, 0, 25))).ToString() + ". " + last;
		w.idName = w.name;
		Want want = pick(c, W);
		w.request = want.text; w.hands = want.hands; w.minEnergy = want.minE; w.maxEnergy = want.maxE;
		double e = want.maxE > 0 ? (want.minE + want.maxE) / 2 : max(want.minE, 500.0);
		w.budget = round(baseValue(e, want.hands == 2, 10) * (1.0 + 0.6 * rnd(c)) / 10) * 10;
		int y = 1950 + rndInt(c, 0, 55), m = rndInt(c, 1, 12), d = rndInt(c, 1, 28);
		w.dob = w.idDob = buf(sprintf("%02d/%02d/%d", m, d, y), 64);
		{ int ey = 2032 + rndInt(c, 0, 6), em = rndInt(c, 1, 12); w.idExpires = buf(sprintf("%02d/%d", em, ey), 64); }   // (GCC: the last argument first)
		// who they are, on their ID: an address near your shop (its state, if it's on the map), a made-up licence number
		int city = -1;
		foreach (var p in c.props) if (p.city >= 0) { city = p.city; break; }
		{
			var cs = places.cities();
			var near = new List<int>();
			if (city >= 0) for (int i = 0; i < cs.Count; i++) if (cs[i].state == cs[city].state) near.Add(i);
			int home = near.Count > 0 && rnd(c) < 0.85 ? near[rndInt(c, 0, near.Count - 1)] : rndInt(c, 0, cs.Count - 1);
			w.address = w.idAddress = places.address((uint)w.id * 2654435761u + c.rng, home);
			w.idState = cs[home].state;
			int born = rndInt(c, 0, cs.Count - 1);
			w.birthPlace = cs[born].name + ", " + cs[born].state;
		}
		w.idNumber = places.licenceNumber((uint)w.id * 40503u + c.rng);
		string body = bodyForName(w.name);
		w.sex = body == "female" ? "F" : body == "male" ? "M" : (rnd(c) < 0.5 ? "F" : "M");
		int inches = w.sex == "F" ? rndInt(c, 60, 70) : rndInt(c, 64, 76);
		w.height = buf(sprintf("%d' %d\"", inches / 12, inches % 12), 64);
		w.weight = buf(sprintf("%d lb", w.sex == "F" ? rndInt(c, 110, 210) : rndInt(c, 140, 260)), 64);
		w.answers = new string('N', formQuestions().Count);
		w.answers = setAt(w.answers, 0, 'Y');
		if (rnd(c) < 0.02) {   // the one or two in a hundred who can't buy
			int kind = rndInt(c, 0, 6);
			if (kind <= 1) w.trouble = "denied";
			else if (kind == 2) { w.trouble = "mismatch"; w.idName = pick(c, FIRST) + " " + substr(w.name, find(w.name, ' ') + 1); if (w.idName == w.name) w.idName = "J. " + last + "son"; }
			else if (kind == 3) { w.trouble = "expired"; int ey = 2024 + rndInt(c, 0, 5), em = rndInt(c, 1, 12); w.idExpires = buf(sprintf("%02d/%d", em, ey), 64); }   // (GCC: the last argument first)
			else if (kind == 4) { w.trouble = "prohibited"; w.answers = setAt(w.answers, rndInt(c, 1, w.answers.Length - 1), 'Y'); }   // (honest about it)
			else if (kind == 5) { w.trouble = "straw"; w.answers = setAt(w.answers, 0, 'N'); }   // buying it for someone else
			else w.trouble = "fakeid";
		}
		if (rnd(c) < 0.16) {   // mistakes on the form: they'll fix them if you hand it back
			int kind = rndInt(c, 0, 3);
			if (kind == 0) { w.flaws.Add("blank"); w.answers = setAt(w.answers, rndInt(c, 1, w.answers.Length - 1), ' '); }
			else if (kind == 1) { w.flaws.Add("unsigned"); w.signedForm = false; }
			else if (kind == 2) { w.flaws.Add("address"); w.address = places.address((uint)w.id * 977u + 3, rndInt(c, 0, places.cities().Count - 1)); }   // (an old address)
			else {   // (a slip of the pen)
				w.flaws.Add("dob");
				char[] t = w.dob.ToCharArray(); (t[3], t[4]) = (t[4], t[3]);
				if (new string(t) == w.dob) t[9] = t[9] == '0' ? '1' : '0';
				w.dob = new string(t);
			}
		}
		return w;
	}
	// someone who isn't after one of your guns: ammunition, an accessory, or their own gun cleaned (no paperwork)
	public static readonly List<string> T_AMMO = new() { "A couple of boxes of ammo, please.", "Just here for ammunition.", "Range day tomorrow: I need ammo.",
	                                                     "Whatever ammo you've got on the shelf.", "Stocking up. Ammo, please." };
	public static readonly List<string> T_ACC = new() { "Need a holster and a spare magazine.", "Got any slings?", "Looking for a cleaning kit.", "A case for my rifle, if you have one." };
	public static readonly List<string> GUNS = new() { "lever-action rifle", "service revolver", "bird gun", "bolt rifle", "old pistol", "grandad's shotgun", "deer rifle" };   // (errand's G)
	public static readonly List<string> T_CLEAN = new() { "Could you give my %s a proper clean? It's filthy.", "My %s's been sitting in the closet for years. Can you clean it up?",
	                                                      "The %s keeps jamming. I think it just needs a good clean.", "Clean and oil my %s before the season?" };
	public static Walkin errand(Career c) {
		Walkin w = walkin(c);
		w.trouble = ""; w.flaws.Clear(); w.interest = "";
		double r = rnd(c);
		if (r < 0.45) {
			w.want = "ammo"; w.qty = rndInt(c, 1, 4); w.request = pick(c, T_AMMO);
		} else if (r < 0.65) {
			w.want = "accessory"; w.qty = rndInt(c, 1, 2); w.request = pick(c, T_ACC);
		} else {
			w.want = "cleaning"; w.theirGun = pick(c, GUNS);
			w.request = buf(sprintf(pick(c, T_CLEAN), w.theirGun), 200);
			w.jobHours = round((0.75 + 1.75 * rnd(c)) * 4) / 4;
			w.jobPay = round((w.jobHours * 35 + 15) / 5) * 5;
		}
		w.budget = 0;
		return w;
	}

	// the copies go, the money comes; flawed copies among them come back as complaints
	public static void handOver(Career c, ref Contract k, string gun) {
		int bad = 0;
		for (int i = 0; i < k.qty; i++) if (ix(c.flawed, gun) > 0 && rnd(c) * ix(c.stock, gun) < ix(c.flawed, gun)) { add(c.flawed, gun, -1); bad++; }
		add(c.stock, gun, -k.qty);
		c.money += k.pay; c.taxable += k.pay;
		k.state = 2; k.delivered = gun; k.verdict = "Delivered and paid " + money(k.pay) + ".";
		c.reputation = min(100.0, c.reputation + 3 + min(10.0, k.qty * 0.5));
		if (bad != 0) {
			c.reputation = max(0.0, c.reputation - bad);
			string b = buf(sprintf("%s found %d flawed gun%s in the order: they're not pleased.", k.client, bad, bad == 1 ? "" : "s"), 200);
			c.news.Add(b);
			k.verdict += " " + b;
		}
	}

	public static Walkin findWalkin(Career c, int id) { foreach (var w in c.walkins) if (w.id == id) return w; return null; }
	public static string trimLower(string s) {
		var o = new System.Text.StringBuilder();
		foreach (char ch in s) if (ch != ' ' && ch != '.' && ch != ',') o.Append(ch >= 'A' && ch <= 'Z' ? (char)(ch + 32) : ch);   // (std::tolower in the "C" locale)
		return o.ToString();
	}
}
