// The Settings screen (ui/menu.cpp settingsWindow): the pages that mean something in this port, each setting as the
// original words it, saved to settings.json as soon as it changes (Prefs). Left out: the window, sound, controls,
// files, test bench and first-person pages (s&box has its own), tooltips, interface size, bumpy and deep finishes.
using Sandbox;

namespace PolyGun;

public sealed class SettingsScreen {
	readonly Workshop w;
	public bool open;
	public int page;
	public static readonly string[] PAGES = { "Display", "Interface", "Designer", "Cheats" };
	public SettingsScreen(Workshop w) { this.w = w; }

	public void Draw(Im im) {
		im.Heading("Settings");
		im.Tabs("settingspages", PAGES, ref page);
		bool ch = false;
		switch (page) {
			case 0: ch = DisplayPage(im); break;
			case 1: ch = InterfacePage(im); break;
			case 2: ch = DesignerPage(im); break;
			case 3: ch = CheatsPage(im); break;
		}
		if (ch) Prefs.Save();
		im.Muted("Changes are saved automatically. Only the cheats change how guns behave.");
		if (im.Button("Done##settingsdone")) Close();
	}
	public void Close() { open = false; Prefs.Save(); }

	static bool DisplayPage(Im im) {
		bool ch = false;
		im.Heading("Rendering");
		ch |= im.Check("Sun shadows", ref Prefs.shadows, "Walls, roofs and furniture cast shadows in sunlight on maps. Off: a little faster on slow computers.");
		ch |= im.Check("Shading in corners", ref Prefs.ao, "Corners, crevices and where parts meet are shaded, as a real room's light can't reach into them. Off: faster on slow computers.");
		return ch;
	}

	static bool InterfacePage(Im im) {
		bool ch = false;
		im.Heading("Look");
		ch |= im.Check("Hover help", ref Prefs.hoverHelp, "In the designer, when the mouse rests a moment, a line by it says what a click or a drag will do there.");
		im.Heading("Information");
		ch |= im.Check("How-to hints", ref Prefs.hints, "The short line over the 3D view that says what the current tool does.");
		im.Heading("Accessibility");
		int ph = CareerFiles.paperHelp;
		if (im.Combo("Paperwork help (career)##ph", ref ph, new[] { "By hand", "Fill it in for me", "Do it for me" },
			"At your shop's counter, selling a gun takes paperwork: reading their form and ID and typing their details into the check.\n"
			+ "Fill it in for me: the check is typed in for you, and anything wrong is spelled out in plain words.\n"
			+ "Do it for me: one button does the whole lot; you just read the answer and decide.")) CareerFiles.paperHelp = ph;   // (saved with the career's own settings)
		return ch;
	}

	bool DesignerPage(Im im) {
		bool ch = false;
		im.Heading("Editing");
		ch |= im.Combo("Autosave##as", ref Prefs.autosave, new[] { "After every change", "Every minute", "Every 5 minutes", "Off" });
		bool all = PartPanel.all;
		if (im.Check("Every setting", ref all, "Show every setting for this part.")) { PartPanel.all = all; Prefs.panelAll = all; ch = true; }
		if (im.Check("Move arrows", ref w.editArrows, w.editArrows ? "Move arrows: on. Picked corners and 3D vertices get red, green and blue arrows;\ndrag one to slide them that way only. Click to switch them off."
			: "Move arrows: off. Click to show arrows on picked corners and 3D vertices.")) { Prefs.editArrows = w.editArrows; ch = true; }
		if (im.Check("Sizes", ref w.sizeLabels, w.sizeLabels ? "Sizes: on. A selected part shows each edge's length and its thickness beside it. Click to switch them off."
			: "Sizes: off. Click to show a selected part's edge lengths and thickness again.")) { Prefs.sizeLabels = w.sizeLabels; ch = true; }
		im.Heading("Measurements");
		int u = Prefs.imperial ? 1 : 0;
		if (im.Combo("Units##units", ref u, new[] { "Metric", "Imperial" }, "Show measurements in metric (mm, g, m/s) or imperial (inches, grains, ft/s).\nYou can type any unit into a box: 3/8 in, 4.5 cm, 0.2 m.")) { Prefs.imperial = u == 1; ch = true; }
		int ml = Prefs.metricLen;
		if (im.Combo("Metric lengths##ml", ref ml, METRIC)) { Prefs.metricLen = ml; ch = true; }
		ch |= im.Check("Snap", ref Prefs.snapOn, Prefs.snapOn ? "Snap is on: corners and parts jump to the step beside it" : "Snap is off: corners and parts move freely");
		double st = Prefs.snap;
		if (im.Num("Snap step##snapstep", ref st, 0.1, "%.3f mm", "Snap step. Type it in any unit: 0.5 mm, 1/16 in, 0.02\", 1 mm + 1/32 in.\nA number alone is in the unit shown (mm or in, on the right).", 0.001, 200)) { Prefs.snap = st; ch = true; }
		im.Heading("Camera");
		int ob = Prefs.orbitMiddle ? 1 : 0;
		if (im.Combo("Orbit with##ob", ref ob, new[] { "Right mouse button (middle pans)", "Middle mouse button (right pans)" })) { Prefs.orbitMiddle = ob == 1; ch = true; }
		ch |= im.Num("Zoom speed##zs", ref Prefs.zoomSpeed, 0.05, "%.2fx", null, 0.25, 3.0);
		ch |= im.Check("Invert zoom", ref Prefs.invertZoom);
		return ch;
	}
	public static readonly string[] METRIC = { "Millimetres (mm)", "Centimetres (cm)", "Decimetres (dm)", "Metres (m)", "By size (mm, cm, m)" };

	static bool CheatsPage(Im im) {
		bool ch = false;
		im.Heading("Cheats");
		im.Muted("Not realistic, just fun. They work everywhere: the test bench, the range, reliability tests and career mode. "
			+ "Anything tested with a cheat on says so in its report.");
		ch |= im.Check("Auto feed", ref Prefs.cheatAutoFeed, "Every time the action opens far enough, a round goes from the magazine into the chamber, whatever the\n"
			+ "magazine and the feed path are like (and the empty case is thrown clear). The action still has to move.");
		ch |= im.Check("Brute force", ref Prefs.cheatBruteForce, "An action that didn't cycle after a shot, or that jams, is worked at once by an unseen strong hand:\n"
			+ "self-loaders that can't run themselves keep going, and a bolt action or a pump works itself.");
		return ch;
	}
}
