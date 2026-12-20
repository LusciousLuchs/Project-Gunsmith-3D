// The screen: a view underneath that takes the mouse for the 3D work, a top bar, the selected part's card (designer)
// or the bench's card (test bench), a line of hints, messages, and the Open screen where your own guns from the original
// game are listed (or pasted in). Built in code so it needs nothing but the engine's panels.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class Hud : Panel {
	readonly Workshop w;
	readonly ViewPanel viewPanel;
	readonly Panel bar, card, benchCard, hint, toastBox, rail, opts, liveBox;
	readonly Label title, cardText, benchText, hintText, toastText, liveText;
	readonly List<(Tool t, Button b)> toolBtns = new();
	Tool optsFor = (Tool)(-1);
	readonly List<(Func<bool> on, Button b)> optBtns = new();
	readonly Button buildBtn, testBtn;
	public readonly OpenScreen open;
	public bool fireHeld;
	public bool Busy => open.Showing;
	public bool MouseInView => viewPanel.HasHovered;

	const string CSS = @"
Hud { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; font-size: 15px; color: #e8eaee; font-family: Poppins; }
ViewPanel { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: all; }
.bar { position: absolute; left: 0; top: 0; right: 0; height: 44px; padding: 6px 10px; background-color: #1b1e24ee; flex-direction: row; align-items: center; gap: 6px; pointer-events: all; }
.bar .title { margin-left: 14px; color: #aab2c0; }
.button { padding: 5px 12px; background-color: #2c313b; border-radius: 4px; color: #e8eaee; pointer-events: all; cursor: pointer; flex-shrink: 0; }
.button:hover { background-color: #3a414e; }
.button.on { background-color: #ee7a20; color: #ffffff; }
.button.disabled { opacity: 0.4; }
.sep { width: 1px; height: 26px; background-color: #3a414e; margin: 0 6px; }
.card { position: absolute; right: 12px; top: 56px; width: 320px; padding: 12px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: column; gap: 8px; pointer-events: all; border-left: 3px solid #ee7a20; }
.card .row { flex-direction: row; flex-wrap: wrap; gap: 6px; }
.card .text { white-space: pre-line; color: #d6dae2; }
.hint { position: absolute; left: 12px; bottom: 10px; right: 360px; color: #aab2c0; font-size: 13px; }
.toast { position: absolute; bottom: 44px; left: 0; right: 0; justify-content: center; }
.toast .msg { padding: 8px 16px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; max-width: 900px; }
.hidden { display: none; }
.rail { position: absolute; left: 10px; top: 56px; width: 112px; padding: 8px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: column; gap: 4px; pointer-events: all; }
.rail .group { color: #7d8594; font-size: 11px; margin-top: 6px; }
.rail .button { padding: 5px 8px; }
.opts { position: absolute; left: 132px; top: 56px; padding: 6px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: row; gap: 4px; pointer-events: all; }
.opts .label { color: #aab2c0; margin: 0 6px; align-self: center; }
.live { position: absolute; right: 12px; bottom: 44px; padding: 6px 12px; background-color: #1b1e24f2; border-radius: 6px; color: #ffd65a; }
OpenScreen { position: absolute; left: 0; top: 0; width: 100%; height: 100%; background-color: #0e1014f0; pointer-events: all; justify-content: center; align-items: center; }
OpenScreen .box { width: 980px; max-height: 90%; padding: 20px; background-color: #1b1e24; border-radius: 8px; flex-direction: column; gap: 10px; border-top: 3px solid #ee7a20; }
OpenScreen .h1 { font-size: 24px; font-weight: bold; }
OpenScreen .h2 { font-size: 16px; color: #ee7a20; margin-top: 6px; }
OpenScreen .note { color: #aab2c0; white-space: normal; }
OpenScreen .files { flex-direction: row; flex-wrap: wrap; gap: 6px; overflow: scroll; max-height: 300px; }
OpenScreen .paste { height: 120px; background-color: #0e1014; border-radius: 4px; padding: 6px; font-size: 12px; color: #d6dae2; pointer-events: all; }
OpenScreen .row { flex-direction: row; gap: 8px; align-items: center; }
";

	public Hud(Workshop w) {
		this.w = w;
		StyleSheet.Parse(CSS);
		viewPanel = AddChild(new ViewPanel(w));

		bar = AddChild(new Panel(this, "bar"));
		bar.AddChild(new Button("Open", () => open.Show()));
		bar.AddChild(new Button("Save", () => w.doc.Save()));
		bar.AddChild(new Button("New", () => { w.doc.NewGun(); w.Loaded(); w.Toast("A new gun."); }));
		bar.AddChild(new Panel(bar, "sep"));
		buildBtn = bar.AddChild(new Button("Designer", () => w.SetMode(Mode.Build)));
		testBtn = bar.AddChild(new Button("Test bench", () => w.SetMode(Mode.Test)));
		bar.AddChild(new Panel(bar, "sep"));
		bar.AddChild(new Button("Undo", () => { if (w.mode == Mode.Build) { w.doc.Undo(); w.sel = -1; } }));
		bar.AddChild(new Button("Redo", () => { if (w.mode == Mode.Build) { w.doc.Redo(); w.sel = -1; } }));
		bar.AddChild(new Button("Side view", () => w.SideView()));
		bar.AddChild(new Button("Fit", () => w.FitView()));
		title = bar.AddChild(new Label("", "title"));

		card = AddChild(new Panel(this, "card"));
		cardText = card.AddChild(new Label("", "text"));
		var cr = card.AddChild(new Panel(card, "row"));
		cr.AddChild(new Button("Fixed / moves", () => ToggleFixed()));
		cr.AddChild(new Button("Delete", () => w.DeleteSelected()));

		benchCard = AddChild(new Panel(this, "card"));
		benchText = benchCard.AddChild(new Label("", "text"));
		var br = benchCard.AddChild(new Panel(benchCard, "row"));
		br.AddChild(new HoldButton("Fire", v => { fireHeld = v; if (v) w.bench.FirePressed(); }));
		br.AddChild(new Button("Reload", () => w.bench.Reload(w.doc.design)));
		br.AddChild(new Button("Work the action", () => w.bench.WorkAction(w.doc.design)));
		br.AddChild(new Button("Loose round", () => w.bench.SpawnRound(w.doc.design)));
		br.AddChild(new Button("Pause", () => w.bench.running = !w.bench.running));
		br.AddChild(new Button("Restart", () => w.Restart()));

		rail = AddChild(new Panel(this, "rail"));
		foreach (var (t, label, group) in new[] {
			(Tool.Move, "Move", ""), (Tool.Push, "Push/pull", ""),
			(Tool.Block, "Block", "ADD"), (Tool.Circle, "Circle", ""), (Tool.Barrel, "Barrel", ""),
			(Tool.Holes, "Holes", "SHAPE"),
			(Tool.Pin, "Pin", "JOIN"), (Tool.Track, "Track", ""), (Tool.Spring, "Spring", ""), (Tool.Weld, "Weld", "") }) {
			if (group != "") rail.AddChild(new Label(group, "group"));
			var tt = t;
			toolBtns.Add((t, rail.AddChild(new Button(label, () => w.SetTool(tt)))));
		}
		opts = AddChild(new Panel(this, "opts"));
		liveBox = AddChild(new Panel(this, "live"));
		liveText = liveBox.AddChild(new Label("", ""));

		hint = AddChild(new Panel(this, "hint"));
		hintText = hint.AddChild(new Label("", ""));
		toastBox = AddChild(new Panel(this, "toast"));
		toastText = toastBox.AddChild(new Label("", "msg"));

		open = AddChild(new OpenScreen(w));
	}

	void ToggleFixed() {
		if (w.sel < 0 || w.sel >= w.doc.design.bodies.Count) return;
		foreach (int i in w.doc.Piece(w.sel)) w.doc.design.bodies[i].@fixed = !w.doc.design.bodies[w.sel].@fixed;
		w.doc.Commit(w.sel);
	}

	static void Set(Label l, string s) { if (l.Text != s) l.Text = s; }

	// the strip beside the rail: the tool in hand's choices (what kind of block, round along or across, the barrel's kind...)
	void Options() {
		optsFor = w.tool;
		opts.DeleteChildren(true);
		optBtns.Clear();
		void Opt(string label, Func<bool> on, Action pick) => optBtns.Add((on, opts.AddChild(new Button(label, pick))));
		switch (w.tool) {
			case Tool.Block:
				foreach (var (k, l) in new[] { (0, "Plain"), (1, "Rounded"), (2, "Wedge"), (3, "Slotted") }) { int kk = k; Opt(l, () => w.blockKind == kk, () => w.blockKind = kk); }
				break;
			case Tool.Circle:
				Opt("Lengthwise (rod)", () => w.circleLong, () => w.circleLong = true);
				Opt("Round plate", () => !w.circleLong, () => w.circleLong = false);
				Opt("Hollow (tube)", () => w.circleTube, () => w.circleTube = !w.circleTube);
				break;
			case Tool.Barrel:
				foreach (var (k, l) in new[] { (BK_RIFLED, "Rifled"), (BK_SMOOTH, "Smooth bore"), (BK_MUSKET, "Musket"), (BK_RIFLED_MUSKET, "Rifled musket") }) { int kk = k; Opt(l, () => w.barrelKind == kk, () => w.barrelKind = kk); }
				break;
			case Tool.Holes:
				Opt("Round", () => w.holeShape == "circle", () => w.holeShape = "circle");
				Opt("Square", () => w.holeShape == "rect", () => w.holeShape = "rect");
				Opt("Right through", () => w.holeThrough, () => w.holeThrough = true);
				Opt("4 mm deep", () => !w.holeThrough && w.holeDepth == 4, () => { w.holeThrough = false; w.holeDepth = 4; });
				Opt("10 mm deep", () => !w.holeThrough && w.holeDepth == 10, () => { w.holeThrough = false; w.holeDepth = 10; });
				break;
		}
	}

	public override void Tick() {
		base.Tick();
		var d = w.doc.design;
		Set(title, (string.IsNullOrEmpty(w.doc.fileName) ? d.name : w.doc.fileName) + (w.doc.dirty ? "  (not saved)" : ""));
		buildBtn.SetClass("on", w.mode == Mode.Build);
		testBtn.SetClass("on", w.mode == Mode.Test);

		bool partCard = w.mode == Mode.Build && w.sel >= 0 && w.sel < d.bodies.Count;
		card.SetClass("hidden", !partCard);
		if (partCard) Set(cardText, PartText(d, w.sel));
		benchCard.SetClass("hidden", w.mode != Mode.Test);
		if (w.mode == Mode.Test) Set(benchText, BenchText());

		bool build = w.mode == Mode.Build;
		rail.SetClass("hidden", !build);
		foreach (var (t, b) in toolBtns) b.SetClass("on", w.tool == t);
		if (optsFor != w.tool) Options();
		opts.SetClass("hidden", !build || optBtns.Count == 0);
		foreach (var (on, b) in optBtns) b.SetClass("on", on());
		liveBox.SetClass("hidden", !build || string.IsNullOrEmpty(w.liveText));
		Set(liveText, w.liveText);
		Set(hintText, build
			? w.ToolHint() + "   Right: turn the view   Middle: slide it   Wheel: zoom   Esc: back to Move   Tab: test bench"
			: "Space: fire   R: reload   B: work the action   L: a loose round   Drag parts and rounds with the left button (wheel: across)   Backspace: restart   Tab: designer");
		toastBox.SetClass("hidden", w.toastT <= 0 || string.IsNullOrEmpty(w.toastText));
		Set(toastText, w.toastText);
	}

	static string PartText(Design d, int i) {
		var b = d.bodies[i];
		var lines = new List<string>();
		lines.Add(string.IsNullOrEmpty(b.name) ? b.id : b.name);
		lines.Add((b.@fixed ? "Part of the frame" : "Moves") + (string.IsNullOrEmpty(b.material) ? "   steel" : "   " + b.material));
		var o = outlineOf(b);
		double x0 = 1e30, x1 = -1e30, y0 = 1e30, y1 = -1e30;
		foreach (var p in o) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		if (o.Count > 0) lines.Add($"{x1 - x0:0.#} long, {y1 - y0:0.#} high, {b.thick:0.#} thick (mm)");
		int welded = weldedWith(d, i).Count - 1;
		if (welded > 0) lines.Add($"Welded to {welded} other part{(welded == 1 ? "" : "s")}");
		if (b.magazine) lines.Add("A magazine");
		if (b.barrel.on) lines.Add("A barrel (" + b.barrel.cart.name + ")");
		return string.Join("\n", lines);
	}

	string BenchText() {
		var S = w.bench.S;
		if (S == null) return "";
		var lines = new List<string>();
		lines.Add(w.bench.running ? "Running" : "Paused");
		lines.Add(S.chambered ? "A round in the chamber" : S.spent ? "A fired case in the chamber" : "Chamber empty");
		var m = sim.seatedMag(S);
		if (m != null) lines.Add($"Magazine: {m.rounds} round{(m.rounds == 1 ? "" : "s")}");
		else if (sim.magwell(S) != null) lines.Add("No magazine in it");
		lines.Add($"Shots fired: {S.shots}");
		if (!string.IsNullOrEmpty(S.wrecked)) lines.Add("Broken: " + S.wrecked);
		return string.Join("\n", lines);
	}
}

// The 3D view's mouse: presses, releases and the wheel go to the workshop
public sealed class ViewPanel : Panel {
	readonly Workshop w;
	public ViewPanel(Workshop w) { this.w = w; }
	static int Which(MousePanelEvent e) => e.MouseButton == MouseButtons.Right ? 1 : e.MouseButton == MouseButtons.Middle ? 2 : 0;
	protected override void OnMouseDown(MousePanelEvent e) { w.ViewPressed(Which(e)); e.StopPropagation(); }
	protected override void OnMouseUp(MousePanelEvent e) { w.ViewReleased(Which(e)); e.StopPropagation(); }
	public override void OnMouseWheel(Vector2 value) { if (value.y != 0) w.ViewWheel(-MathF.Sign(value.y)); }
}

// a button that says when it's held down and let go (the trigger)
public sealed class HoldButton : Panel {
	readonly Action<bool> on;
	public HoldButton(string text, Action<bool> on) {
		this.on = on;
		AddClass("button");
		AddChild(new Label(text, ""));
	}
	protected override void OnMouseDown(MousePanelEvent e) { on(true); e.StopPropagation(); }
	protected override void OnMouseUp(MousePanelEvent e) { on(false); e.StopPropagation(); }
}

// Opening a gun: a new one, your own blueprints (copied over from the original game, or saved here), or one pasted in
public sealed class OpenScreen : Panel {
	readonly Workshop w;
	readonly Panel list;
	readonly Label where;
	readonly TextEntry paste;
	public bool Showing => !HasClass("hidden");

	public OpenScreen(Workshop w) {
		this.w = w;
		AddClass("hidden");
		var box = AddChild(new Panel(this, "box"));
		box.AddChild(new Label("Open a gun", "h1"));
		where = box.AddChild(new Label("", "note"));
		var top = box.AddChild(new Panel(box, "row"));
		top.AddChild(new Button("A new gun", () => { w.doc.NewGun(); w.Loaded(); Hide(); w.Toast("A new gun."); }));
		top.AddChild(new Button("Look again", () => Fill()));
		top.AddChild(new Button("Close", () => Hide()));
		list = box.AddChild(new Panel(box, "col"));
		box.AddChild(new Label("Or paste a blueprint", "h2"));
		box.AddChild(new Label("Open a blueprint (.json) from the original game in a text editor, copy all of it and paste it here.", "note"));
		paste = box.AddChild(new TextEntry());
		paste.AddClass("paste");
		paste.Multiline = true;
		var pr = box.AddChild(new Panel(box, "row"));
		pr.AddChild(new Button("Open what's pasted", () => OpenPasted(false)));
		pr.AddChild(new Button("Open it and keep a copy in Blueprints", () => OpenPasted(true)));
	}

	public void Show() { Fill(); SetClass("hidden", false); }
	public void Hide() { SetClass("hidden", true); }

	void Fill() {
		files.makeDirs(Doc.BLUEPRINTS);
		string disk = DataFiles.whereOnDisk(Doc.BLUEPRINTS);
		where.Text = "Your guns from the original PolyGun open here as they are. Copy the .json files from Documents\\OAB Foundry\\Gunsmith\\User\\Blueprints into "
			+ (string.IsNullOrEmpty(disk) ? "this game's Blueprints folder" : disk)
			+ " (energy weapons into \"Energy weapons\", attachments into \"Attachments\" beside it), then press Look again. Reference pictures and your own finish pictures come over the same way, into References and Textures.";
		list.DeleteChildren(true);
		int n = 0;
		foreach (var (dir, label) in new[] { (Doc.BLUEPRINTS, "Your guns"), (Doc.ENERGY, "Energy weapons"), (Doc.ATTACHMENTS, "Attachments") }) {
			var names = Doc.List(dir);
			if (names.Count == 0) continue;
			list.AddChild(new Label(label, "h2"));
			var row = list.AddChild(new Panel(list, "files"));
			foreach (var f in names) {
				string file = f;
				row.AddChild(new Button(file.EndsWith(".json") ? file.Substring(0, file.Length - 5) : file, () => {
					if (w.doc.Open(dir, file)) { w.Loaded(); Hide(); }
				}));
				n++;
			}
		}
		if (n == 0) list.AddChild(new Label("No blueprints here yet.", "note"));
	}

	void OpenPasted(bool keep) {
		if (!Doc.Parse(paste.Text, out var d, out var err)) { w.Toast(err); return; }
		w.doc.Replace(d, "");
		w.doc.dirty = true;
		if (keep) w.doc.Save(d.name);
		w.Loaded();
		Hide();
		string note = blueprintVersionNote(d);
		if (!keep) w.Toast(string.IsNullOrEmpty(note) ? "Opened " + d.name + ". Ctrl+S keeps it in your Blueprints." : note);
	}
}
