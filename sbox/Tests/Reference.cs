// The same outputs as the C++ reference tool (polyref), so the two can be compared line for line:
//   dotnet run -c Release --no-build -- ref json <preset or blueprint file>
//   ... ref rel <preset> [rounds] [seed]      ... ref trace <preset>      ... ref career <seed>
using System.IO;
using PolyGun;
using static PolyGun.sim;
using static PolyGun.career;

static partial class Checks {
	static Design refLoad(string k) {
		if (File.Exists(k)) {
			Design d = new Design(); string err = "";
			if (!designFromJson(File.ReadAllText(k), ref d, ref err)) Console.Error.WriteLine("load failed: " + err);
			return d;
		}
		return loadPreset(k);
	}
	// 60 days of a career played by a fixed script (the same in tools/polyref.cpp): every money flow, the counter, the
	// paperwork, builds and steps by hand, contracts, staff, properties and a machine. Prints the news each day and the
	// save at the end of days 1, 10, 30 and 60.
	static string gunFor(int hands) { return hands == 2 ? "Rifle" : "Pistol"; }
	static int careerRef(uint seed, StringWriter o) {
		Career c = newCareer(seed);
		// the places tables and the made-up numbers first
		var cs = places.cities();
		for (int i = 0; i < cs.Count; i++) {
			places.StateTax t = places.stateTax(cs[i].state);
			o.Write(sprintf("city %d %s | %s | %s %.9g %.9g tax %.9g %.9g near %d named %d\n", i, places.cityLine(i), cs[i].name, cs[i].zip, cs[i].lat, cs[i].lon, t.sales, t.business,
			                places.nearestCity(cs[i].lat + 0.4, cs[i].lon - 0.3), places.cityByName(cs[i].name, cs[i].state)));
		}
		o.Write(sprintf("tax ?? %.9g %.9g named %d\n", places.stateTax("??").sales, places.stateTax("??").business, places.cityByName("Nowhere", "TX")));
		foreach (var q in places.usOutline()) o.Write(sprintf("outline %.9g %.9g\n", q.Item1, q.Item2));
		for (uint k = 0; k < 40; k++) {
			uint x = seed * 2654435761u + k * 40503u;
			o.Write(sprintf("made %u %s | %s | %s | %s\n", k, places.streetLine(x, k % 2 == 1), places.address(x + 1, (int)(k % (uint)cs.Count), k % 3 == 0),
			                places.licenceNumber(x), places.transferNumber(x)));
		}
		GunSheet rated(string key, string name, double jam, int fired) {
			GunSheet s = sheetOf(loadPreset(key));
			s.name = name; s.rated = true; s.jamRate = jam; s.fired = fired;
			return s;
		}
		c.sheets["Pistol"] = rated("blowback", "Pistol", 1.5, 30);
		c.sheets["Rifle"] = rated("boltaction", "Rifle", 3.0, 30);
		c.listings.Add(new Listing("Pistol", 450, true, 0));
		c.listings.Add(new Listing("Rifle", 1150, true, 0));
		setLocation(c, c.props[0], 5);
		o.Write(sprintf("retired %d %d %d\n", retiredCareer("{\"kind\":\"neon\",\"gunsmithCareer\":1}") ? 1 : 0, retiredCareer(careerToJson(c)) ? 1 : 0, retiredCareer("not json") ? 1 : 0));
		o.Write(sprintf("value %.9g %.9g quality %.9g %.9g\n", c.sheets["Pistol"].value(), c.sheets["Rifle"].value(), c.sheets["Pistol"].quality(), c.sheets["Rifle"].quality()));
		string[] kinds = { "mill", "turn", "print", "weld", "fold", "heat" };
		double[] scores = { 0.9, 0.55, 0.3, 0.1, 0.75 };
		int contract = -1, demoContract = -1;
		bool shack = false, store = false, machine = false;
		int b2i(bool v) => v ? 1 : 0;
		for (int day = 1; day <= 60; day++) {
			string why;
			o.Write(sprintf("== day %d\n", day));
			if (day % 5 == 1) { why = ""; bool ok = startBuild(c, "Pistol", 3, ref why); o.Write(sprintf("build pistols %d %s\n", b2i(ok), why)); }
			if (day % 7 == 2) { why = ""; bool ok = startBuild(c, "Rifle", 2, ref why); o.Write(sprintf("build rifles %d %s\n", b2i(ok), why)); }
			if (day % 4 == 0) { why = ""; bool ok = buyAccessories(c, 5, ref why); o.Write(sprintf("accessories %d %s\n", b2i(ok), why)); }
			if (day % 6 == 0) { why = ""; bool ok = buyAmmo(c, 6, ref why); o.Write(sprintf("ammo %d %s\n", b2i(ok), why)); }
			if (day == 30) { var l = c.listings[0]; l.price = 520; c.listings[0] = l; }
			if (day % 3 == 0)
				for (int k = 0; k < 6; k++) {
					if (k == 0 && day >= 27 && day % 2 == 1) continue;   // (some days the mill is left to the machine)
					int bi = buildNeeding(c, kinds[k]);
					if (bi < 0) continue;
					StepResult r = doStep(c, bi, kinds[k], scores[(day + k) % 5]);
					o.Write(sprintf("step %s %d %d %d %d %.9g: %s\n", kinds[k], b2i(r.done), b2i(r.scrapped), b2i(r.copyFinished), b2i(r.flawed), r.lost, r.msg));
				}
			if (day == 42) { c.reputation = 70; o.Write("featured: reputation 70\n"); }
			if (day == 3) { refreshCandidates(c); why = ""; bool ok = hire(c, 0, ref why); o.Write(sprintf("hire %d %s\n", b2i(ok), why)); }
			if (!shack && day >= 15) {
				if (c.money < 20000) { c.money += 25000; o.Write("loan 25000\n"); }
				why = ""; shack = buyProperty(c, "shack", "both", ref why);
				o.Write(sprintf("shack %d %s\n", b2i(shack), why));
				if (shack) {
					Property p = back(c.props);
					p.stations = newMap<int>(); p.stations["bench"] = 2; p.stations["lathe"] = 1; p.stations["mill"] = 1; p.stations["qc"] = 1; p.stations["cnc"] = 1; p.stations["counter"] = 1;
					p.rating = 2.5; p.shown = new List<string> { "Pistol" };
					setLocation(c, p, 5);
					sumStations(c);
					o.Write(sprintf("address %s\n", propertyAddress(p)));
					for (int i = 0; i < 2; i++) { why = ""; bool ok = hire(c, 0, ref why); o.Write(sprintf("hire %d %s\n", b2i(ok), why)); }
				}
			}
			if (shack && !machine && day >= 25) {
				if (c.money < 21000) { c.money += 20000; o.Write("loan 20000\n"); }
				why = ""; machine = buyMachine(c, "cnc", ref why);
				o.Write(sprintf("machine %d %s working %d\n", b2i(machine), why, machinesWorking(c, "cnc")));
			}
			if (!store && day >= 40) {
				c.money += 70000; o.Write("loan 70000\n");
				why = ""; store = buyProperty(c, "retail", "store", ref why);
				o.Write(sprintf("store %d %s here %d props %d\n", b2i(store), why, c.here, c.props.Count));
				if (store) {
					Property p = back(c.props);
					p.stations = newMap<int>(); p.stations["counter"] = 1;
					p.rating = 4.0; p.shown = new List<string> { "Rifle", "Pistol" };
					setLocation(c, p, 12);
					sumStations(c);
					o.Write(sprintf("address %s\n", propertyAddress(p)));
				}
			}
			if (day == 50 && c.staff.Count > 1) { letGo(c, 1); o.Write(sprintf("let go, staff %d\n", c.staff.Count)); }
			// the counter: the first two waiting
			int served = 0;
			for (int i = 0; i < c.walkins.Count && served < 2; i++) {
				if (c.walkins[i].state != 0) continue;
				served++;
				Walkin w = c.walkins[i].Clone();
				int id = w.id;
				why = "";
				if (w.want == "ammo" || w.want == "accessory") { bool ok1 = sellSupplies(c, id, w.qty, ref why); o.Write(sprintf("counter %d %s %d: %d %s\n", id, w.want, w.qty, b2i(ok1), why)); continue; }
				if (w.want == "cleaning") { bool ok1 = takeJob(c, id, ref why); o.Write(sprintf("counter %d cleaning: %d %s\n", id, b2i(ok1), why)); continue; }
				string res;
				if (served == 2) {
					foreach (var p in paperworkProblems(w)) o.Write(sprintf("  problem %s\n", p));
					res = doPaperwork(c, id);
					o.Write(sprintf("counter %d paperwork %s\n", id, res));
				} else {
					bool fixedForm = fixForm(c, id);
					string scan = scanId(c, id);
					string nm = w.idName;
					int sp = find(nm, ' ');
					string first = sp < 0 ? nm : substr(nm, 0, sp), last = substr(nm, rfind(nm, ' ') + 1);
					res = submitCheck(c, id, last, first, w.idDob, w.idNumber);
					o.Write(sprintf("counter %d form %d scan %s check %s\n", id, b2i(fixedForm), scan, res));
				}
				if (!empty(w.trouble)) { refuseWalkin(c, id, true); o.Write(sprintf("counter %d refused (%s)\n", id, w.trouble)); continue; }
				string gun = gunFor(w.hands);
				double price = round(w.budget * 0.9);
				why = "";
				bool ok = sellToWalkin(c, id, gun, price, ref why);
				o.Write(sprintf("counter %d sell %s %.0f: %d %s\n", id, gun, price, b2i(ok), why));
				if (!ok) refuseWalkin(c, id, false);
			}
			// contracts: take the first offered, deliver it every other day until it's done
			int ki = -1;
			for (int i = 0; i < c.contracts.Count; i++) if (c.contracts[i].id == contract) ki = i;
			if (ki < 0 || c.contracts[ki].state == 2 || c.contracts[ki].state == 3) {
				contract = -1;
				for (int i = 0; i < c.contracts.Count; i++) {
					Contract k = c.contracts[i];
					if (k.state != 0) continue;
					k.state = 1; contract = k.id; c.contracts[i] = k;
					o.Write(sprintf("accepted %d %s (%s) x%d hands %d demo %d\n", k.id, k.title, k.client, k.qty, k.hands, b2i(k.demo)));
					break;
				}
			} else if (c.contracts[ki].state == 1 && day % 2 == 0) {
				string gun = gunFor(c.contracts[ki].hands);
				bool ok = deliver(c, contract, gun, c.sheets[gun]);
				o.Write(sprintf("deliver %d %s: %d %s\n", contract, gun, b2i(ok), c.contracts[ki].verdict));
			} else if (c.contracts[ki].state == 4) {
				bool ok = demoResult(c, contract, c.contracts[ki].delivered, 14, 20);
				o.Write(sprintf("demo %d: %d %s\n", contract, b2i(ok), c.contracts[ki].verdict));
			}
			// and from day 42 a big order with a range demonstration (given the stock, delivered with a better test sheet)
			if (day >= 42) {
				int di = -1;
				for (int i = 0; i < c.contracts.Count; i++) if (c.contracts[i].id == demoContract) di = i;
				if (di >= 0) { string g = gunFor(c.contracts[di].hands); c.stock[g] = Math.Max(c.stock.TryGetValue(g, out int have) ? have : 0, c.contracts[di].qty); }
				if (di < 0 || c.contracts[di].state == 2 || c.contracts[di].state == 3) {
					demoContract = -1;
					for (int i = 0; i < c.contracts.Count; i++) {
						Contract k = c.contracts[i];
						if (!(k.state == 0 && k.demo)) continue;
						k.state = 1; demoContract = k.id; c.contracts[i] = k;
						o.Write(sprintf("accepted demo %d %s (%s) x%d hands %d\n", k.id, k.title, k.client, k.qty, k.hands));
						break;
					}
				} else if (c.contracts[di].state == 1) {
					string gun = gunFor(c.contracts[di].hands);
					GunSheet t = c.sheets[gun].Clone();
					t.jamRate = 0.5; t.capacity = 30; t.moa = 1.5; t.massKg = Math.Min(t.massKg, 1.0);
					bool ok = deliver(c, demoContract, gun, t);
					o.Write(sprintf("deliver demo %d %s: %d %s\n", demoContract, gun, b2i(ok), c.contracts[di].verdict));
				} else if (c.contracts[di].state == 4) {
					bool ok = demoResult(c, demoContract, c.contracts[di].delivered, day % 2 == 0 ? 14 : 9, 20);
					o.Write(sprintf("demo %d: %d %s\n", demoContract, b2i(ok), c.contracts[di].verdict));
				}
			}
			endDay(c);
			foreach (var n in c.news) o.Write(sprintf("news %s\n", n));
			if (day == 1 || day == 10 || day == 30 || day == 60) {
				o.Write(sprintf("status work %.9g tax %.9g tier %s room %d staff room %d upkeep %.9g chance %.9g\n", workHours(c), taxRate(c), tierName(c.reputation),
				                stationRoom(c), staffRoom(c), dailyUpkeep(c), accessoryChance(back(c.props))));
				o.Write(sprintf("json day %d\n%s\n", day, careerToJson(c)));
			}
		}
		string js = careerToJson(c);
		Career cb = new Career();
		bool rt = careerFromJson(js, ref cb);
		o.Write(sprintf("roundtrip %d %d retired %d\n", b2i(rt), b2i(careerToJson(cb) == js), b2i(retiredCareer(js))));
		return 0;
	}
	static int RefMain(string[] args) {
		if (args.Length < 3) return 1;
		string cmd = args[1], key = args[2];
		if (cmd == "career") { var oc = new StringWriter(); int rc = careerRef(uint.Parse(key), oc); Console.Write(oc.ToString()); return rc; }
		Design d = refLoad(key);
		var o = new StringWriter();
		if (cmd == "json") { o.Write(designToJson(d, true) + "\n"); }
		else if (cmd == "rel") {
			var opt = new ReliabilityOptions();
			opt.rounds = args.Length > 3 ? int.Parse(args[3]) : 20; opt.seed = args.Length > 4 ? uint.Parse(args[4]) : 1;
			var r = runReliability(d, opt);
			o.Write(sprintf("fired %d attempts %d jams %d reloads %d gaveUp %d manual %d single %d\n", r.fired, r.attempts, r.jams, r.reloads, r.gaveUp ? 1 : 0, r.manual ? 1 : 0, r.singleLoad ? 1 : 0));
			foreach (var e in r.events) o.Write(sprintf("event shot %d malf %d power %.9g limp %.9g\n", e.shot, (int)e.malf, e.power, e.limp));
			o.Write("note " + r.note + "\n");
		} else if (cmd == "anim") {   // an animation made for you: its keys, and how long it took (stderr)
			string slot = args.Length > 3 ? args[3] : "work_action";
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var a = autoAnimate(d, slot, out var rep);
			Console.Error.WriteLine(sprintf("autoAnimate %s: %.0f ms", slot, sw.Elapsed.TotalMilliseconds));
			o.Write(sprintf("ok %d clips %d %d opened %.6g needed %.6g body %d %d keys %d\nnote %s\n", rep.ok ? 1 : 0, rep.clipsBefore, rep.clipsAfter, rep.opened, rep.needed, rep.bodyChecked ? 1 : 0, rep.bodyHits, a.keys.Count, rep.note));
			foreach (var k in a.keys)
				o.Write(sprintf("key %.6g F %d %s %.6g %.6g %.6g %d S %d %s %.6g %.6g %.6g %d ev %s gun %.6g %.6g %.6g %.6g %.6g %.6g\n", k.t, k.firing.on ? 1 : 0, k.firing.part, k.firing.at.x, k.firing.at.y, k.firing.angle, k.gripF ? 1 : 0,
				                k.support.on ? 1 : 0, k.support.part, k.support.at.x, k.support.at.y, k.support.angle, k.gripS ? 1 : 0, k.@event, k.gun[0], k.gun[1], k.gun[2], k.gun[3], k.gun[4], k.gun[5]));
		} else if (cmd == "trace") {
			var S = build(d);
			run(S, 0.003);
			S.pressed = true; S.trigger = true; setKey(S, "fire", true);
			for (int i = 0; i < 600; i++) {
				run(S, 0.0001);
				if (i == 150) { setKey(S, "fire", false); S.trigger = false; }
				if (i % 25 == 24) {
					o.Write(sprintf("t %d shots %d chambered %d\n", i, S.shots, S.chambered ? 1 : 0));
					foreach (var b in S.bodies) if (b.d != null) o.Write(sprintf("  %s %.9g %.9g %.9g\n", b.d.id, b.x, b.y, b.a));
				}
			}
		} else return 1;
		Console.Write(o.ToString());
		return 0;
	}
}
