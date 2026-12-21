// The view's controls on screen (toolbar.cpp bottomDock's right end, ui/refwindow.cpp, ui/menu.cpp settingsWindow,
// ui/tutorials.cpp): on the dock the snap magnet with its typed step and common steps, the mm | in switch (a second
// click on the metric side picks mm, cm, dm, m or by size), the reference pictures, the view menu (orthographic, look
// straight at a side), fit, X-ray and cutaway; on the top bar Tutorials and Settings; the Reference pictures window,
// the Settings screen, the lesson list and the lesson in progress. In the designer these go on the end of the dock;
// on the test bench, where the dock is put away, on a dock of their own with only the units and the view.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class ViewHud : Panel {
	readonly Workshop w;
	readonly Panel hud, hint;
	readonly Panel dockIn, dockOwn, pop, popBody, refWin, refBody, setScreen, setBody, listScreen, listBody, card, cardBody;
	readonly Im imIn = new(), imOwn = new(), imPop = new(), imRef = new(), imSet = new(), imList = new(), imCard = new();
	readonly Button tutBtn, setBtn;
	public readonly SettingsScreen settings;
	int popOpen;          // 0 none, 1 the snap steps, 2 the metric lengths, 3 the view
	int refTab;           // the Reference pictures window's tab: 0 side, 1 top
	double realLen;       // the known length typed in (mm)
	public bool Busy => settings.open || (w.tut != null && w.tut.showList);

	public const string CSS = @"
ViewHud { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; }
.vd { flex-direction: row; align-items: center; gap: 3px; }
.vd .im-prop { gap: 0px; }
.vd .im-plabel { display: none; }
.vd .im-entry { width: 84px; flex-grow: 0; }
.vdock { position: absolute; left: 10px; bottom: 10px; padding: 6px; background-color: #1b1e24e8; border-radius: 8px; flex-direction: row; align-items: center; gap: 3px; pointer-events: all; }
.vpop { position: absolute; left: 10px; bottom: 58px; width: 300px; max-height: 70%; overflow: scroll; padding: 10px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 4px; pointer-events: all; }
.vwin { position: absolute; left: 132px; top: 100px; width: 390px; max-height: 80%; overflow: scroll; padding: 12px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 6px; pointer-events: all; }
.vscreen { position: absolute; left: 0; top: 0; width: 100%; height: 100%; background-color: #0e1014d0; pointer-events: all; justify-content: center; align-items: center; }
.vbox { width: 640px; max-height: 88%; overflow: scroll; padding: 20px; background-color: #1b1e24; border-radius: 8px; border-top: 3px solid #ee7a20; flex-direction: column; gap: 8px; }
.vbox .im-sel { white-space: pre-line; }
.tutcard { position: absolute; left: 132px; bottom: 64px; width: 400px; padding: 14px 16px; background-color: #1b1e24f7; border-radius: 8px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 6px; pointer-events: all; }
.tutcard .im-heading { font-size: 17px; color: #ffffff; font-weight: bold; border-bottom: 0px; }
.tut-glow { border: 2px solid #e9a13b; border-radius: 5px; }
";

	public ViewHud(Workshop w, Panel hud, Panel bar, Panel dock, Panel hint) {
		this.w = w; this.hud = hud; this.hint = hint;
		hud.StyleSheet.Parse(CSS);
		settings = new SettingsScreen(w);
		if (w.tut == null) w.tut = new Tutorials(w);
		tutBtn = bar.AddChild(new Button("Tutorials", () => { w.tut.showList = !w.tut.showList; settings.open = false; }));
		tutBtn.Tooltip = "Short lessons, a few minutes each. Start at the top, or pick what you need.";
		setBtn = bar.AddChild(new Button("Settings", () => { settings.open = !settings.open; w.tut.showList = false; }));
		dock.AddChild(new Panel(dock, "sep"));
		dockIn = dock.AddChild(new Panel(dock, "vd"));
		dockOwn = AddChild(new Panel(this, "vdock vd"));
		pop = AddChild(new Panel(this, "vpop"));
		popBody = pop.AddChild(new Panel(pop, "im"));
		refWin = AddChild(new Panel(this, "vwin"));
		refBody = refWin.AddChild(new Panel(refWin, "im"));
		card = AddChild(new Panel(this, "tutcard"));
		cardBody = card.AddChild(new Panel(card, "im"));
		listScreen = AddChild(new Panel(this, "vscreen"));
		var lb = listScreen.AddChild(new Panel(listScreen, "vbox"));
		listBody = lb.AddChild(new Panel(lb, "im"));
		setScreen = AddChild(new Panel(this, "vscreen"));
		var sb = setScreen.AddChild(new Panel(setScreen, "vbox"));
		setBody = sb.AddChild(new Panel(sb, "im"));
	}

	public override void Tick() {
		base.Tick();
		bool build = w.mode == Mode.Build, test = w.mode == Mode.Test;
		// the dock's view end
		dockOwn.SetClass("hidden", !test);
		if (test) { imIn.Clear(); imOwn.Begin(dockOwn); Dock(imOwn); imOwn.End(); }
		else { imOwn.Clear(); imIn.Begin(dockIn); Dock(imIn); imIn.End(); }
		if (popOpen == 1 && !build) popOpen = 0;
		pop.SetClass("hidden", popOpen == 0);
		if (popOpen != 0) { imPop.Begin(popBody); Popup(imPop); imPop.End(); } else imPop.Clear();
		// the Reference pictures window (the designer only)
		bool refs = w.showRefs && build;
		refWin.SetClass("hidden", !refs);
		if (refs) { imRef.Begin(refBody); RefWindow(imRef); imRef.End(); }
		else { imRef.Clear(); if (w.refMode != 0) w.RefSetMode(refTab, 0); }
		// Settings and Tutorials
		setBtn.SetClass("on", settings.open);
		tutBtn.SetClass("on", w.tut.showList || w.tut.lesson >= 0);
		setScreen.SetClass("hidden", !settings.open);
		if (settings.open) { imSet.Begin(setBody); settings.Draw(imSet); imSet.End(); if (Input.Keyboard.Pressed("escape") && !imSet.typing) settings.Close(); }
		else imSet.Clear();
		listScreen.SetClass("hidden", !w.tut.showList);
		if (w.tut.showList) { imList.Begin(listBody); w.tut.DrawList(imList); imList.End(); if (Input.Keyboard.Pressed("escape")) w.tut.showList = false; }
		else imList.Clear();
		bool lessonOn = w.tut.lesson >= 0 && !w.tut.showList;
		card.SetClass("hidden", !lessonOn);
		if (lessonOn) { imCard.Begin(cardBody); w.tut.DrawCard(imCard); imCard.End(); } else imCard.Clear();
		hint?.SetClass("hidden", !Prefs.hints);
		Glow();
	}

	// ---------------------------------------------------------------- the dock
	void Dock(Im im) {
		bool build = w.mode == Mode.Build;
		if (build) {
			bool on = Prefs.snapOn;
			if (im.Button("Snap##snapmag", on ? "Snap is on: corners and parts jump to the step beside it" : "Snap is off: corners and parts move freely", on)) { Prefs.snapOn = !on; Prefs.Save(); }
			im.BeginDisabled(!Prefs.snapOn);
			string shown = Units.Typed(Prefs.snap), typed = shown;
			if (im.InputDone("##snapstep", ref typed, null, "Snap step. Type it in any unit: 0.5 mm, 1/16 in, 0.02\", 1 mm + 1/32 in.\nA number alone is in the unit shown (mm or in, on the right).") && typed != shown) SetSnapStep(typed);
			im.EndDisabled();
			if (im.Button("\u25BE##snappick", "Common snap steps, metric and imperial", popOpen == 1)) popOpen = popOpen == 1 ? 0 : 1;
		}
		UnitsSwitch(im);
		if (build) {
				if (im.Button("Pictures##refs", "Reference pictures: a photo of the real thing to trace over", w.showRefs)) w.showRefs = !w.showRefs;
		}
		if (im.Button("View##viewmenu", "View: side, top, front... and orthographic (V: side view)", w.ortho)) popOpen = popOpen == 3 ? 0 : 3;
		if (im.Button("Fit##viewfit", "Fit the view (F)")) { if (w.mode == Mode.Pose) w.PoseCamera(); else w.FitView(); }
		if (im.Button("X-ray##xray", "X-ray: see-through parts drawn as ghosts (X)", w.xray)) w.xray = !w.xray;
		if (im.Button("Cutaway##cutaway", "Cutaway: near-side parts drawn as ghosts (C)", w.cutaway)) w.cutaway = !w.cutaway;
	}
	// a typed snap step (any unit; a number alone in the unit shown)
	public bool SetSnapStep(string typed) {
		if (Units.TryParseLen(typed, out double mm) && mm > 0) { Prefs.snap = Math.Clamp(mm, 0.001, 200.0); Prefs.Save(); return true; }
		w.Toast("Couldn't read that snap step. Try 0.5 mm, 1/16 in or 0.02\".");
		return false;
	}
	// mm | in (common.cpp unitsSwitch)
	void UnitsSwitch(Im im) {
		bool imp = Prefs.imperial;
		string ml = Prefs.metricLen == 4 ? "m.." : Units.MetricLenName(Prefs.metricLen);
		if (im.Button(ml + "###metric", $"Show measurements in metric ({ml}, g, m/s). Click again to pick mm, cm, dm, m or by size.\nYou can type any unit into a box: 3/8 in, 4.5 cm, 0.2 m.", !imp)) {
			if (imp) { Prefs.imperial = false; Prefs.Save(); }
			else popOpen = popOpen == 2 ? 0 : 2;
		}
		if (im.Button("in##imperial", "Show measurements in imperial (inches, grains, ft/s).\nYou can still type millimetres into any box: 9.5 mm.", imp) && !imp) { Prefs.imperial = true; Prefs.Save(); }
	}
	static readonly double[] SNAP_MM = { 0.1, 0.25, 0.5, 1, 2, 5, 10 };   // (10 mm = 1 cm)
	static readonly string[] SNAP_IN = { "1/32 in", "1/16 in", "1/8 in", "1/4 in", "1/2 in", "1 in" };
	static readonly (string l, ViewDir v, string k)[] VIEWS = {
		("Right side", ViewDir.Right, "V, Numpad 3"), ("Left side", ViewDir.Left, "Ctrl+Numpad 3"), ("Top", ViewDir.Top, "Numpad 7"),
		("Bottom", ViewDir.Bottom, "Ctrl+Numpad 7"), ("Front (muzzle)", ViewDir.Front, "Numpad 1"), ("Back", ViewDir.Back, "Ctrl+Numpad 1") };
	void Popup(Im im) {
		switch (popOpen) {
			case 1: {
				var ci = System.Globalization.CultureInfo.InvariantCulture;
				im.Muted("Metric");
				foreach (double m in SNAP_MM)
					if (im.Selectable(m.ToString(ci) + " mm##sm" + m.ToString(ci), Prefs.snapOn && Math.Abs(Prefs.snap - m) < 1e-9)) { Prefs.snap = m; Prefs.snapOn = true; Prefs.Save(); popOpen = 0; }
				im.Muted("Imperial");
				foreach (string t in SNAP_IN) {
					Units.TryParse(t, out double v);
					if (im.Selectable(t + "##si", Prefs.snapOn && Math.Abs(Prefs.snap - v) < 1e-9)) { Prefs.snap = v; Prefs.snapOn = true; Prefs.Save(); popOpen = 0; }
				}
				break;
			}
			case 2:
				for (int i = 0; i < 5; i++)
					if (im.Selectable(SettingsScreen.METRIC[i] + "##ml" + i, Prefs.metricLen == i)) { Prefs.metricLen = i; Prefs.Save(); popOpen = 0; }
				break;
			case 3: {
				bool o = w.ortho;
				if (im.Check("Orthographic (no perspective)", ref o, "Parallel lines stay parallel and sizes don't shrink with distance:\nfor lining things up exactly. Turn the view to any angle. (Numpad 5)")) w.SetOrtho(o);
				im.Muted("Look straight at");
				foreach (var v in VIEWS)
					if (im.Selectable(v.l + "      " + v.k + "##look" + v.l, false)) { w.SnapView(v.v); popOpen = 0; }
				break;
			}
		}
	}

	// ---------------------------------------------------------------- the Reference pictures window (refwindow.cpp)
	void RefWindow(Im im) {
		im.Heading("Reference pictures");
		im.Text("Put a picture of the real gun behind your work, set it to its real size, then trace over it.");
		int was = refTab;
		im.Tabs("refviews", new[] { "Side view", "Top view" }, ref refTab);
		if (refTab != was) w.RefSetMode(was, 0);
		RefView(im, refTab);
		if (im.Button("Close##refclose")) { w.showRefs = false; w.RefSetMode(refTab, 0); }
	}
	void RefView(Im im, int view) {
		var r = w.RefOf(view);
		// (s&box opens no file box: the pictures are the ones in the References folder)
		var names = Workshop.RefFiles();
		im.Muted((r.on ? "Change the picture: " : "Load a picture: ") + (names.Count == 0 ? "none in your References folder yet." : "pick one from your References folder."));
		string disk = DataFiles.whereOnDisk(Workshop.REFS);
		if (names.Count == 0) im.Muted("Copy a picture (.png or .jpg) into " + (string.IsNullOrEmpty(disk) ? "this game's References folder" : disk) + ", then look again.");
		foreach (var f in names)
			if (im.Selectable(f + "##rf" + view, r.on && r.file == f)) {
				if (w.RefLoad(view, f)) { w.doc.nextLabel = "Loaded a reference picture"; w.doc.Commit(w.sel); } else w.Toast("That picture couldn't be read.");
			}
		if (!r.on) {
			im.Text(view == 0 ? "A side-on photo or drawing of the real gun (muzzle either way: you can flip it)."
				: "A photo or drawing of the real gun from above.");
			return;
		}
		if (w.RefPictureMissing(view)) im.Warn("The picture " + r.file + " isn't in your References folder.");
		else im.Muted(r.file);
		bool ch = false;
		im.BeginRow("refflags");
		ch |= im.Check("Show it##rs" + view, ref r.shown);
		ch |= im.Check("In front of the parts##rfr" + view, ref r.front);
		ch |= im.Check("Flip##rfl" + view, ref r.flip);
		im.EndRow();
		double op = r.opacity;
		if (im.Num("See-through##rop" + view, ref op, 0.01, "%.2f", null, 0.05, 1)) { r.opacity = op; w.SetRef(view, r); if (!im.dragging) ch = true; }
		// the three steps, in order
		int mode = w.refView == view ? w.refMode : 0;
		void StepBtn(string label, int m, string help) {
			bool on = mode == m;
			if (im.Button(label, null, on, true)) w.RefSetMode(view, on ? 0 : m);
			im.Muted(help);
		}
		StepBtn("1  Set the scale: mark a length you know##rstep1", 2, "Click both ends of something you know the size of\n(the barrel, the whole gun, the magazine), then type it.");
		if (w.refView == view && w.RefMarked) {
			im.Text("That's " + Units.Len(w.RefMarkedMm) + " on the picture now. Really:");
			if (realLen <= 0) realLen = w.RefMarkedMm;
			im.BeginRow("refreal");
			im.Num("##real", ref realLen, 1, "%.1f mm");
			if (im.Button("Set##refset", null, true)) { w.RefApplyLength(realLen); realLen = 0; }
			im.EndRow();
		} else realLen = 0;
		StepBtn("2  Level it: mark a line that runs straight##rstep2", 3, view == 0 ? "Click two points along the bore or the top of the slide." : "Click two points along the barrel.");
		StepBtn("3  Move it: drag it into place##rstep3", 1, view == 0 ? "Drag it so the bore sits on your barrel, the breech\nface on your breech. Right-click or Esc when done." : "Drag it so the barrel lines up. Right-click or Esc when done.");
		if (view == 0 && im.Button("Trace a part over it##reftrace", "Looks straight at the side and picks Outline: click round a part on the picture (the slide, the grip, the trigger)\nand it becomes a part at its real size. Then push and pull its thickness.", false, true)) w.RefTrace();
		im.BeginRow("refend");
		if (im.Button((view == 0 ? "Look from the side" : "Look from above") + "##reflook")) w.SnapView(view == 0 ? ViewDir.Right : ViewDir.Top);
		if (im.Button("Remove the picture##refremove")) { r = new RefPicture(); w.RefSetMode(view, 0); ch = true; }
		im.EndRow();
		if (ch) { w.SetRef(view, r); w.doc.nextLabel = "Changed the reference picture"; w.doc.Commit(w.sel); }
	}

	// ---------------------------------------------------------------- pointing at things (tutorials.cpp highlight)
	// a glowing outline round the buttons and rows carrying the words the step points at
	readonly HashSet<Panel> glowing = new();
	void Glow() {
		var words = w.tut.lesson >= 0 && !w.tut.showList ? w.tut.GlowWords() : null;
		var now = new HashSet<Panel>();
		if (words != null && words.Count > 0) Walk(hud, words, now);
		foreach (var p in glowing) if (!now.Contains(p)) p.SetClass("tut-glow", false);
		foreach (var p in now) if (!glowing.Contains(p)) p.SetClass("tut-glow", true);
		glowing.Clear();
		foreach (var p in now) glowing.Add(p);
	}
	static string Clean(string t) {
		if (t == null) return null;
		t = t.Trim();
		if (t.StartsWith("\u25BE") || t.StartsWith("\u25B8")) t = t.Substring(1).Trim();
		if (t.EndsWith("\u25BE")) t = t.Substring(0, t.Length - 1).Trim();
		return t;
	}
	static void Walk(Panel p, HashSet<string> words, HashSet<Panel> hits) {
		var kids = p?.Children;
		if (kids == null) return;
		foreach (var c in kids) {
			string t = c is Button b ? b.Text : c is Label l ? l.Text : null;
			if (t != null && words.Contains(Clean(t))) {
				var g = c;
				var up = c.Parent;
				if (c is Label && up != null && (up is Button || up is TilePanel || up.HasClass("im-prop"))) g = up;
				hits.Add(g);
			}
			Walk(c, words, hits);
		}
	}
}
