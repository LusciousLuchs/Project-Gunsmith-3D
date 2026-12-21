// The player's settings (app/settings.cpp CFG): read from settings.json in the game's data folder at start, written
// whenever one changes (in the Settings screen or by a switch on the dock). Only the settings that do something in
// this port are here; the keys are the original's, so the same names mean the same things.
using Sandbox;

namespace PolyGun;

public static class Prefs {
	public const string FILE = "settings.json";

	// measurements (the dock's mm | in switch)
	public static bool imperial { get => Units.imperial; set => Units.imperial = value; }   // CFG.units
	public static int metricLen { get => Units.metricLen; set => Units.metricLen = Math.Clamp(value, 0, 4); }
	// snapping (toolbar.cpp snapControls): corners and parts land on this step (mm), or move freely
	public static bool snapOn = true;
	public static double snap = 0.5;
	// the designer
	public static bool editArrows = true, sizeLabels = true, panelAll = false;
	public static bool hoverHelp = false;   // (saved as "hoverHelp2": off by default since 0.10.9)
	public static bool hints = true;        // the how-to line over the 3D view
	public static int autosave = 0;         // 0 after every change, 1 every minute, 2 every 5 minutes, 3 off
	// the camera
	public static bool orbitMiddle = false; // orbit with the middle button (the right one pans)
	public static double zoomSpeed = 1;
	public static bool invertZoom = false;
	// how it looks
	public static bool shadows = true, ao = true;
	// cheats (everywhere; reports say so)
	public static bool cheatAutoFeed = false, cheatBruteForce = false;
	// the lessons finished ("camera,shaping,...")
	public static string tutorialsDone = "";

	// where a dragged corner or part lands: the step, or a hundredth of a mm with snap off
	public static double Grid => snapOn && snap > 0 ? snap : 0.01;
	// the arrow keys' nudge: the step (at least 0.1 mm), snap on or off
	public static double Nudge => Math.Max(0.1, snap > 0 ? snap : 0.5);

	public static bool loaded;
	static string lastText;

	static T Get<T>(Json j, string key, T def) { try { return j.value(key, def); } catch (Exception) { return def; } }

	public static void Load() {
		loaded = true;
		string t = files?.read(FILE);
		if (string.IsNullOrEmpty(t)) { Apply(); return; }
		var j = Json.parse(t, false);
		if (j == null || !j.is_object()) { Apply(); return; }
		imperial = Get(j, "units", 0) == 1;
		metricLen = Get(j, "metricLen", 0);
		snap = Math.Clamp(Get(j, "snap", 0.5), 0.001, 200.0);
		snapOn = Get(j, "snapOn", true);
		editArrows = Get(j, "editArrows", true);
		sizeLabels = Get(j, "sizeLabels", true);
		panelAll = Get(j, "panelAll", false);
		hoverHelp = Get(j, "hoverHelp2", false);
		hints = Get(j, "hints", true);
		autosave = Math.Clamp(Get(j, "autosave", 0), 0, 3);
		orbitMiddle = Get(j, "orbitMiddle", false);
		zoomSpeed = Math.Clamp(Get(j, "zoomSpeed", 1.0), 0.25, 3.0);
		invertZoom = Get(j, "invertZoom", false);
		shadows = Get(j, "shadows", true);
		ao = Get(j, "ao", true);
		cheatAutoFeed = Get(j, "cheatAutoFeed", false);
		cheatBruteForce = Get(j, "cheatBruteForce", false);
		tutorialsDone = Get(j, "tutorialsDone", "");
		Apply();
		lastText = Text();
	}

	// everything as the file has it (settings the port doesn't use are kept as they were: a file shared with the
	// original game loses nothing)
	static string Text() {
		Json j = Json.@object();
		string t0 = files?.read(FILE);
		if (!string.IsNullOrEmpty(t0)) { var o = Json.parse(t0, false); if (o != null && o.is_object()) j = o; }
		j["units"] = imperial ? 1 : 0;
		j["metricLen"] = metricLen;
		j["snap"] = snap;
		j["snapOn"] = snapOn;
		j["editArrows"] = editArrows;
		j["sizeLabels"] = sizeLabels;
		j["panelAll"] = panelAll;
		j["hoverHelp2"] = hoverHelp;
		j["hints"] = hints;
		j["autosave"] = autosave;
		j["orbitMiddle"] = orbitMiddle;
		j["zoomSpeed"] = zoomSpeed;
		j["invertZoom"] = invertZoom;
		j["shadows"] = shadows;
		j["ao"] = ao;
		j["cheatAutoFeed"] = cheatAutoFeed;
		j["cheatBruteForce"] = cheatBruteForce;
		j["tutorialsDone"] = tutorialsDone;
		return j.dump(2);
	}
	public static void Save() {
		Apply();
		string t = Text();
		if (t == lastText) return;
		files?.write(FILE, t);
		lastText = t;
	}

	// what the settings change outside this class
	public static void Apply() {
		ref var c = ref sim.cheats();
		c.autoFeed = cheatAutoFeed;
		c.bruteForce = cheatBruteForce;
		PartPanel.all = panelAll;
	}

	// the dock's switches and the panel's Every setting live on the workshop: copied in at start, and saved when
	// they're flipped (each frame compares)
	public static void ToWorkshop(Workshop w) { w.editArrows = editArrows; w.sizeLabels = sizeLabels; }
	public static void Sync(Workshop w) {
		if (w.editArrows == editArrows && w.sizeLabels == sizeLabels && PartPanel.all == panelAll) return;
		editArrows = w.editArrows; sizeLabels = w.sizeLabels; panelAll = PartPanel.all;
		Save();
	}

	// lessons
	public static bool IsDone(string id) => ("," + tutorialsDone + ",").Contains("," + id + ",", StringComparison.Ordinal);
	public static void MarkDone(string id) {
		if (IsDone(id)) return;
		if (tutorialsDone != "") tutorialsDone += ",";
		tutorialsDone += id;
		Save();
	}
}
