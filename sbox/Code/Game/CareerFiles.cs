// careermode.cpp: your careers (each its own folder under Career/), saving and loading one, your guns (the Blueprints
// folder, as the designer saves them) and the bench test that rates a gun (fired 30 times, as the reliability test does).
// No scene here: CareerMode (the shop on foot) and the career's screens use it, and so do the checks outside s&box.
// (C++ names kept. The original's bench test ran on a thread; here it runs on GameTask's worker thread and is picked up
// by careerTestPoll on a later frame.)
using Sandbox;
using static PolyGun.career;

namespace PolyGun;

public sealed class CareerSlot { public string name = ""; public int day = 1; public double money = 0, reputation = 0; }
public sealed class CareerGun { public string name = ""; public Design d; public GunSheet fresh; }

public static class CareerFiles {
	public static Career CAREER = new();
	public static bool active;                     // a career is being played (the original's gIn)
	static string gSlot = "";                      // the career being played: its folder under Career/
	const string ROOT = "Career";
	static string careerRoot() => ROOT;
	public static string careerDir() => careerRoot() + "/" + (gSlot.Length == 0 ? "My shop" : gSlot);
	static string careerFile() => careerDir() + "/career.json";
	public static string careerName() => gSlot;

	// ---------------------------------------------------------------- what the screens ask of the scene (CareerMode sets these)
	public static Action<string> toast = _ => { };
	public static string lastToast = "";
	public static void Toast(string s) { lastToast = s ?? ""; if (lastToast.Length > 0) toast(lastToast); }
	public static Action<Design, string> openDesigner = (d, name) => { };  // the designer, with this gun (its blueprint's name) open; null: as it was
	public static Action<int> goTo = id => { };                             // to another of your properties
	public static Action leave = () => { };                                 // saved: back to the list of careers
	public static Action newDay = () => { };                                // the day ended at the door (the shop's clock)

	// paperwork help at the counter (the original's Settings > Interface > Accessibility): 0 by hand, 1 typed in for you
	// and the problems spelled out, 2 one button does the lot
	static int gPaperHelp = -1;
	public static int paperHelp {
		get { if (gPaperHelp < 0) { int.TryParse((files?.read(ROOT + "/paperhelp.txt") ?? "0").Trim(), out int v); gPaperHelp = clamp(v, 0, 2); } return gPaperHelp; }
		set { gPaperHelp = clamp(value, 0, 2); files?.write(ROOT + "/paperhelp.txt", gPaperHelp.ToString()); }
	}

	// ---------------------------------------------------------------- the careers
	// before there were several careers, the one career lived straight in Career/: it becomes "My shop"
	static void migrateCareer() {
		string root = careerRoot();
		if (!files.exists(root + "/career.json")) return;
		string to = root + "/My shop";
		files.makeDirs(to);
		if (!files.exists(to + "/career.json")) files.rename(root + "/career.json", to + "/career.json");
	}
	static bool retiredSlot(string name) => retiredCareer(files.read(careerRoot() + "/" + name + "/career.json") ?? "");   // (a Neon city save)
	// the careers in the order they were last played (the original sorts by the file's time: s&box's data folder doesn't
	// say, so the order is kept in Career/order.txt)
	static List<string> playedOrder() {
		var o = new List<string>();
		foreach (var l in (files.read(careerRoot() + "/order.txt") ?? "").Split('\n')) { string n = l.Trim(); if (n.Length > 0 && !o.Contains(n)) o.Add(n); }
		return o;
	}
	static string lastSlot() {
		string name = (files.read(careerRoot() + "/last.txt") ?? "").Split('\n')[0].Trim();
		if (name.Length > 0 && files.exists(careerRoot() + "/" + name + "/career.json") && !retiredSlot(name)) return name;
		var all = careerSlots();
		return all.Count == 0 ? "" : all[0].name;
	}
	static void useSlot(string name) {
		gSlot = name;
		files.makeDirs(careerDir());
		files.write(careerRoot() + "/last.txt", name);
		var o = playedOrder();
		o.Remove(name); o.Insert(0, name);
		files.write(careerRoot() + "/order.txt", string.Join("\n", o));
	}
	static string slotName(string want) {   // a folder name from what the player typed (and not one in use)
		var b = new System.Text.StringBuilder();
		foreach (char ch in want ?? "") if ("/\\:*?\"<>|".IndexOf(ch) < 0 && ch >= 32) b.Append(ch);
		string n = b.ToString().TrimEnd(' ', '.').TrimStart(' ');
		if (n.Length == 0) n = "My shop";
		string bas = n;
		for (int k = 2; files.exists(careerRoot() + "/" + n); k++) n = bas + " " + k;
		return n;
	}

	public static List<CareerSlot> careerSlots() {
		migrateCareer();
		var outp = new List<CareerSlot>();
		var order = playedOrder();
		var names = new List<string>();
		foreach (var d in files.dirs(careerRoot())) if (files.exists(careerRoot() + "/" + d + "/career.json")) names.Add(d);
		names.Sort((a, b) => {   // (last played first; never played: by name, after)
			int ia = order.IndexOf(a), ib = order.IndexOf(b);
			if (ia < 0) ia = int.MaxValue; if (ib < 0) ib = int.MaxValue;
			return ia != ib ? ia.CompareTo(ib) : string.CompareOrdinal(a, b);
		});
		foreach (var name in names) {
			string text = files.read(careerRoot() + "/" + name + "/career.json") ?? "";
			if (retiredCareer(text)) continue;   // (the Neon city career is gone: its saves are left on disk, not offered)
			var c = new CareerSlot { name = name };
			var k = new Career();
			try { if (careerFromJson(text, ref k)) { c.day = k.day; c.money = k.money; c.reputation = k.reputation; } } catch (Exception) { }
			outp.Add(c);
		}
		return outp;
	}
	public static bool careerExists() => careerSlots().Count > 0;
	public static void careerContinue(string name) {
		useSlot(name);
		enterCareer();
	}
	public static void careerBegin(string name, int city) {
		useSlot(slotName(name));
		careerStartNew();
		if (CAREER.props.Count > 0) setLocation(CAREER, CAREER.props[0], city);
		careerSave();
		enterCareer();
	}
	public static bool careerDelete(string name) {
		if (string.IsNullOrEmpty(name) || name.Contains('/') || name.Contains('\\') || name == "." || name == "..") return false;
		string p = careerRoot() + "/" + name;
		if (!files.exists(p + "/career.json")) return false;
		removeTree(p);
		var o = playedOrder();
		if (o.Remove(name)) files.write(careerRoot() + "/order.txt", string.Join("\n", o));
		if (gSlot == name) { gSlot = ""; active = false; }
		return !files.exists(p);
	}
	static void removeTree(string p) {   // (the data folder deletes empty folders only)
		foreach (var d in files.dirs(p)) removeTree(p + "/" + d);
		foreach (var f in files.list(p, "")) files.remove(p + "/" + f);
		files.remove(p);
	}
	public static void careerSave() {
		if (!active && !CAREER.on) return;
		files.write(careerFile(), careerToJson(CAREER));
	}
	public static bool careerLoad() {
		string t = files.read(careerFile());
		if (t == null) return false;
		var c = new Career();
		try { if (!careerFromJson(t, ref c)) return false; } catch (Exception) { return false; }
		CAREER = c;
		return true;
	}
	public static void careerStartNew() {
		CAREER = newCareer((uint)(DateTime.Now.Ticks / 10000) ^ 0x5bd1e995u);
		careerSave();
	}
	public static void enterCareer() {
		migrateCareer();
		if (gSlot.Length == 0 || retiredSlot(gSlot)) { string l = lastSlot(); useSlot(l.Length == 0 ? slotName("My shop") : l); }
		if (!careerLoad()) careerStartNew();
		ensureProperties(CAREER);
		sumStations(CAREER);
		active = true;
		gunsStale = true;
	}
	public static void careerLeave() { if (active) careerSave(); active = false; }

	// ---------------------------------------------------------------- the shop's things: workstations, the counter, displays
	// careerNoteMap: the property you're in, from the things placed in its building (the original read them from its map)
	public static void careerNoteThings(List<ShopThing> things, int id) {
		var p = propertyById(CAREER, id);
		if (p == null) return;
		var st = newMap<int>();
		foreach (var t in things) {
			string ty = t.Type;
			if (ty.StartsWith("station_", StringComparison.Ordinal)) { string k = ty.Substring(8); st[k] = (st.TryGetValue(k, out int n) ? n : 0) + 1; }
			else if (ty == "shop_counter") st["counter"] = (st.TryGetValue("counter", out int n) ? n : 0) + 1;
		}
		p.stations = st;
		p.rating = storeRating(things, null);
		p.shown.Clear();
		foreach (var t in things) {
			if (displaySlots(t.Type) <= 0 || !t.InStorefront) continue;
			foreach (var g in displayGuns(t)) if (g.Length > 0) {
				p.shown.Add(g);
				if (t.Type == "display_pedestal") p.shown.Add(g);   // (the showpiece: asked for twice as often)
			}
		}
		sumStations(CAREER);
	}
	// map.cpp's display helpers and storeRating, over the things in the scene
	public static bool isDisplay(string t) => displaySlots(t) > 0 || t == "display_stand";
	public static int displaySlots(string t) {
		if (t == "display_case" || t == "display_rack" || t == "display_pedestal") return 1;
		if (t == "display_tallrack") return 6;
		if (t == "display_shortrack") return 4;
		if (t == "display_cabinet") return 3;
		return 0;
	}
	public static List<string> displayGuns(ShopThing t) {
		int n = displaySlots(t.Type);
		var o = new List<string>();
		if (n <= 0) return o;
		foreach (var g in (t.Guns ?? "").Split('|')) o.Add(g.Trim());
		while (o.Count < n) o.Add("");
		while (o.Count > n) o.RemoveAt(o.Count - 1);
		return o;
	}
	public static int displayGunCount(ShopThing t) { int n = 0; foreach (var g in displayGuns(t)) if (g.Length > 0) n++; return n; }
	public static bool isDecor(string t) => t.StartsWith("decor_", StringComparison.Ordinal);
	public static double storeRating(List<ShopThing> things, List<string> tips) {
		double guns = 0, empty = 0, acc = 0, decor = 0, lights = 0;
		bool counter = false;
		var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
		foreach (var e in things) {
			if (!e.InStorefront) continue;
			string ty = e.Type;
			if (ty == "shop_counter") counter = true;
			else if (ty == "display_stand") acc++;
			else if (isDisplay(ty)) {
				int n = displayGunCount(e);
				if (n == 0) empty++;
				else guns += ty == "display_pedestal" ? 2 : n;   // (a showpiece on its own turning stand draws the eye)
				if (ty != "display_case" && ty != "display_rack") kinds[ty] = (kinds.TryGetValue(ty, out int k) ? k : 0) + 1;   // (different kinds of display count as variety)
			}
			else if (isDecor(ty)) { decor++; kinds[ty] = (kinds.TryGetValue(ty, out int k) ? k : 0) + 1; }
			else if (ty == "light") lights++;
		}
		// each thing adds less than the one before (a shop full of plants isn't five stars), and variety counts
		double soft(double n, double k) => k * (1 - Math.Exp(-n / k));
		double score = soft(guns, 2.2) * 0.9 + soft(empty, 1.0) * 0.25 + soft(acc, 1.5) * 0.45 + soft(decor, 2.5) * 0.5
		             + min((double)kinds.Count, 5) * 0.12 + soft(lights, 1.5) * 0.35 + (counter ? 0.4 : 0);
		double stars = clamp(score, 0.0, 5.0);
		if (tips != null) {
			tips.Clear();
			if (!counter) tips.Add("Put your counter in the storefront");
			if (guns < 2) tips.Add(empty > 0 ? "Put guns on your displays" : "Add gun displays: cases, cabinets, racks, a showpiece stand");
			if (acc < 1) tips.Add("An accessory stand");
			if (decor < 3) tips.Add("Decorate: plants, posters, rugs, signs, seats");
			else if (kinds.Count < 3) tips.Add("More kinds of decoration");
			if (lights < 2) tips.Add("More light in the storefront");
		}
		return stars;
	}

	// ---------------------------------------------------------------- your guns: the Blueprints folder
	public static bool gunsStale = true;   // read the folder again (CareerMode sets it every 1.5 s, as the original looked)
	static List<CareerGun> gGuns = new();
	static readonly Dictionary<string, string> gSeen = new();   // each blueprint's text when it was last read
	public static List<CareerGun> careerGuns() {
		if (!gunsStale) return gGuns;
		gunsStale = false;
		var now = new List<CareerGun>();
		var seen = new Dictionary<string, string>();
		foreach (var f in files.list(Doc.BLUEPRINTS, ".json")) {
			string name = f.Substring(0, f.Length - 5);
			string text = files.read(Doc.BLUEPRINTS + "/" + f);
			if (text == null) continue;
			seen[name] = text;
			CareerGun old = null;
			foreach (var g in gGuns) if (g.name == name) old = g;
			if (old != null && gSeen.TryGetValue(name, out var was) && was == text) { now.Add(old); continue; }
			var cg = new CareerGun { name = name, d = new Design() };
			try {
				if (!designFromJson(text, ref cg.d) || cg.d.attach.on || cg.d.npcGun.on || !cg.d.breech.on) continue;   // (guns only: not attachments, not NPC guns)
				if (cg.d.energy.on) continue;   // (real guns only: energy weapons are for the sandbox)
				cg.fresh = sheetOf(cg.d);
			} catch (Exception) { continue; }
			cg.fresh.name = name;
			now.Add(cg);
		}
		now.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
		gGuns = now;
		gSeen.Clear();
		foreach (var kv in seen) gSeen[kv.Key] = kv.Value;
		return gGuns;
	}
	public static CareerGun careerGun(string name) {
		foreach (var g in careerGuns()) if (g.name == name) return g;
		return null;
	}

	// ---------------------------------------------------------------- the bench test
	public const int TEST_ROUNDS = 30;
	struct TestOut { public GunSheet sheet; public bool stalled; }
	sealed class Test {
		public System.Threading.Tasks.Task<TestOut> task;
		public bool running, cancel;
		public int done, target = TEST_ROUNDS, contract = -1;
		public string gun = "";
	}
	static readonly Test T = new();
	public static void careerTestStart(string gun, int contractId = -1) {
		if (T.running) return;
		var g = careerGun(gun);
		if (g == null) return;
		T.cancel = false; T.done = 0; T.running = true;
		T.gun = gun; T.contract = contractId; T.target = TEST_ROUNDS;
		Design d = g.d;
		GunSheet bas = g.fresh;
		var o = new sim.ReliabilityOptions();
		o.rounds = TEST_ROUNDS;
		o.seed = unchecked((uint)(CAREER.day * 7919 + contractId * 31 + 1));   // (each test day its own luck)
		o.stallSeconds = 10;   // (a gun that can't fire and reload in 10 s fails the test instead of testing forever)
		Func<TestOut> work = () => {
			var r = sim.runReliability(d, o, n => T.done = n, () => T.cancel);
			var s = cloneOf(bas);
			s.rated = !r.gaveUp || r.fired > 0;
			s.jamRate = r.gaveUp && r.fired == 0 ? 100 : r.jamRate();
			if (r.gaveUp && r.fired < o.rounds) s.jamRate = max(s.jamRate, 100.0 * (o.rounds - r.fired) / o.rounds);   // (stuck for good)
			s.fired = r.fired;
			s.cheats = r.cheats;
			s.manual = r.manual;
			return new TestOut { sheet = s, stalled = r.gaveUp && r.note.StartsWith("Gave up", StringComparison.Ordinal) };
		};
		try { T.task = GameTask.RunInThreadAsync(work); }
		catch (Exception e) { T.running = false; Toast("The bench test couldn't start: " + e.Message); }
	}
	static GunSheet cloneOf(GunSheet s) => ((ICloneable<GunSheet>)s).Clone();
	public static bool careerTestRunning(out float progress, out string gun) {
		progress = T.target > 0 ? (float)T.done / T.target : 0;
		gun = T.gun;
		return T.running;
	}
	public static bool careerTestRunning() => T.running;
	public static void careerTestPoll() {
		if (!T.running || T.task == null || !T.task.IsCompleted) return;
		T.running = false;
		var task = T.task; T.task = null;
		if (task.IsFaulted) { Toast("The bench test stopped: " + (task.Exception?.InnerException?.Message ?? "something went wrong") + "."); return; }
		var res = task.Result;
		var s = res.sheet;
		if (T.contract < 0) {
			CAREER.sheets[T.gun] = s;
			if (res.stalled) Toast(sprintf("The %s couldn't fire and reload within 10 seconds on the bench: rated on the %d round%s it fired.", T.gun, s.fired, s.fired == 1 ? "" : "s"));
			else Toast(sprintf("Rated the %s: %.1f%% jams over %d rounds, worth about $%.0f.", T.gun, s.jamRate, s.fired, s.value()));
		} else {
			deliver(CAREER, T.contract, T.gun, s);
			foreach (var k in CAREER.contracts) if (k.id == T.contract) Toast(k.verdict);
		}
		careerSave();
	}
	public static void careerShutdown() { T.cancel = true; }
}
