// The screen: a view underneath that takes the mouse for the 3D work, a top bar, the selected part's card (designer)
// or the bench's card (test bench), a line of hints, messages, and the Open screen where your own guns from the original
// game are listed (or pasted in). Built in code so it needs nothing but the engine's panels.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class Hud : Panel {
	readonly Workshop w;
	readonly ViewPanel viewPanel;
	readonly Panel bar, card, benchCard, hint, toastBox, rail, opts, liveBox, dock;
	readonly Button undoBtn, redoBtn, moveBtn, rotBtn, scaleBtn, arrowsBtn, histBtn, sizesBtn;
	readonly Panel histPop, histBody;
	readonly Im histIm = new();
	bool histOpen;
	readonly Label title, hintText, toastText, liveText;
	readonly Panel partBody;
	readonly Im im = new();
	readonly DesignPanel designPanel;
	readonly PosePanel posePanel;
	public bool Typing => im.typing || benchIm.typing;
	readonly List<(Tool t, Button b)> toolBtns = new();
	Tool optsFor = (Tool)(-1);
	readonly List<(Func<bool> on, Button b)> optBtns = new();
	readonly Button buildBtn, testBtn, poseBtn, wiggleBtn, fitBtn;
	readonly Panel benchBody, benchRow;   // the bench's card: its keys' buttons, then BenchPanel.cs
	readonly Im benchIm = new();
	readonly BenchPanel benchPanel;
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
.card { position: absolute; right: 12px; top: 56px; width: 360px; max-height: 88%; overflow: scroll; padding: 12px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: column; gap: 8px; pointer-events: all; border-left: 3px solid #ee7a20; }
.card .row { flex-direction: row; flex-wrap: wrap; gap: 6px; }
.card .text { white-space: pre-line; color: #d6dae2; }
.hint { position: absolute; left: 12px; bottom: 58px; right: 360px; color: #aab2c0; font-size: 13px; }
.toast { position: absolute; bottom: 92px; left: 0; right: 0; justify-content: center; }
.dock { position: absolute; left: 10px; bottom: 10px; padding: 6px; background-color: #1b1e24e8; border-radius: 8px; flex-direction: row; align-items: center; gap: 3px; pointer-events: all; }
.dock .button { padding: 5px 10px; }
.histbody { flex-direction: column; gap: 4px; }
.histpop { position: absolute; left: 10px; bottom: 58px; width: 340px; max-height: 60%; overflow: scroll; padding: 10px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 4px; pointer-events: all; }
.toast .msg { padding: 8px 16px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; max-width: 900px; }
.hidden { display: none; }
.rail { position: absolute; left: 10px; top: 56px; width: 112px; padding: 8px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: column; gap: 4px; pointer-events: all; }
.rail .group { color: #7d8594; font-size: 11px; margin-top: 6px; }
.rail .button { padding: 5px 8px; }
.opts { position: absolute; left: 132px; top: 56px; padding: 6px; background-color: #1b1e24e8; border-radius: 6px; flex-direction: row; gap: 4px; pointer-events: all; }
.opts .label { color: #aab2c0; margin: 0 6px; align-self: center; }
.live { position: absolute; right: 12px; bottom: 58px; padding: 6px 12px; background-color: #1b1e24f2; border-radius: 6px; color: #ffd65a; }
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
		StyleSheet.Parse(Im.CSS);
		designPanel = new DesignPanel(w);
		posePanel = new PosePanel(w);
		viewPanel = AddChild(new ViewPanel(w));

		bar = AddChild(new Panel(this, "bar"));
		if (CareerMode.ReturnScene != null) bar.AddChild(new Button("Back to the shop", () => CareerMode.BackToShop()));
		bar.AddChild(new Button("Open", () => open.Show()));
		bar.AddChild(new Button("Save", () => w.doc.Save()));
		bar.AddChild(new Button("New", () => { w.doc.NewGun(); w.Loaded(); w.Toast("A new gun."); }));
		bar.AddChild(new Button("New attachment", () => { w.doc.NewAttachment(); w.Loaded(); w.Toast("A new attachment: draw it with the same tools as a gun. What it is and how it mounts are in the Attachment tab."); }));
		bar.AddChild(new Panel(bar, "sep"));
		buildBtn = bar.AddChild(new Button("Designer", () => w.SetMode(Mode.Build)));
		wiggleBtn = bar.AddChild(new Button("Wiggle", () => w.WigglePressed()));   // (Workshop.Bench.cs)
		testBtn = bar.AddChild(new Button("Test bench", () => w.TestBenchPressed()));
		poseBtn = bar.AddChild(new Button("Pose", () => w.SetMode(Mode.Pose)));
		poseBtn.Tooltip = "Pose: how the gun is held (hands, the butt, the body) and its animations, on a posable mannequin.";
		fitBtn = bar.AddChild(new Button("Attachments", () => w.FittingPressed()));
		fitBtn.Tooltip = "Fit attachments from your Attachments folder to this gun's rails and attachment points.\nThey aren't part of the gun's blueprint: save them as a loadout.";
		bar.AddChild(new Panel(bar, "sep"));
		bar.AddChild(new Button("Side view", () => w.SideView()));
		bar.AddChild(new Button("Fit", () => { if (w.mode == Mode.Pose) w.PoseCamera(); else w.FitView(); }));
		title = bar.AddChild(new Label("", "title"));

		card = AddChild(new Panel(this, "card"));
		partBody = card.AddChild(new Panel(card, "im"));

		benchCard = AddChild(new Panel(this, "card"));
		var br = benchRow = benchCard.AddChild(new Panel(benchCard, "row"));
		br.AddChild(new HoldButton("Fire", v => { fireHeld = v; if (v) w.bench.FirePressed(); }));
		br.AddChild(new Button("Reload", () => w.bench.Reload(w.doc.design)));
		br.AddChild(new Button("Work the action", () => w.bench.WorkAction(w.doc.design)));
		br.AddChild(new Button("Loose round", () => w.bench.SpawnRound(w.doc.design)));
		br.AddChild(new Button("Pause", () => w.bench.running = !w.bench.running));
		br.AddChild(new Button("Restart", () => w.Restart()));
		benchBody = benchCard.AddChild(new Panel(benchCard, "im"));
		benchPanel = new BenchPanel(w);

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
		// the dock (bottom left, as the original's): undo and redo, and what dragging the selected part does
		dock = AddChild(new Panel(this, "dock"));
		undoBtn = dock.AddChild(new Button("Undo", () => w.Undo())); undoBtn.Tooltip = "Undo (Ctrl+Z)";
		redoBtn = dock.AddChild(new Button("Redo", () => w.Redo())); redoBtn.Tooltip = "Redo (Ctrl+Y)";
		histBtn = dock.AddChild(new Button("History", () => histOpen = !histOpen));
		histBtn.Tooltip = "Every change you've made, oldest at the top: click one to go back (or forward) to just after it.";
		dock.AddChild(new Panel(dock, "sep"));
		moveBtn = dock.AddChild(new Button("Move", () => w.SetTool(Tool.Move)));
		moveBtn.Tooltip = "Move: pick parts and drag them about. The selected part's arrows move it only along, up or across.";
		rotBtn = dock.AddChild(new Button("Rotate", () => w.SetTool(Tool.Rotate)));
		rotBtn.Tooltip = "Rotate: rings round the selected part. Drag a ring to turn it about that axis (Ctrl: 15 degree steps):\nthe blue one turns it in the side view, red and green lean it toward or away from you.";
		scaleBtn = dock.AddChild(new Button("Scale", () => w.SetTool(Tool.Scale)));
		scaleBtn.Tooltip = "Scale: a box round the selected part. Drag a corner to make it bigger or smaller (Shift: stretch freely),\nor an edge to stretch it one way. Ctrl scales about its middle. Pins, slots and springs on it go with it.";
		dock.AddChild(new Panel(dock, "sep"));
		arrowsBtn = dock.AddChild(new Button("Arrows", () => w.editArrows = !w.editArrows));
		arrowsBtn.Tooltip = "Move arrows on the selected part: drag one to slide it that way only. Click to switch them off or on.";
		sizesBtn = dock.AddChild(new Button("Sizes", () => w.sizeLabels = !w.sizeLabels));
		sizesBtn.Tooltip = "Sizes: a selected part shows each edge's length and its thickness beside it. Click to switch them off or on.";
		histPop = AddChild(new Panel(this, "histpop"));
		histBody = histPop.AddChild(new Panel(histPop, "histbody"));

		opts = AddChild(new Panel(this, "opts"));
		liveBox = AddChild(new Panel(this, "live"));
		liveText = liveBox.AddChild(new Label("", ""));

		hint = AddChild(new Panel(this, "hint"));
		hintText = hint.AddChild(new Label("", ""));
		toastBox = AddChild(new Panel(this, "toast"));
		toastText = toastBox.AddChild(new Label("", "msg"));

		open = AddChild(new OpenScreen(w));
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
			case Tool.Scale:
				Opt("Thickness too", () => w.scaleDepth, () => w.scaleDepth = !w.scaleDepth);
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
		poseBtn.SetClass("on", w.mode == Mode.Pose);
		bool att = d.attach.on;   // the attachment designer: no test bench or pose (attachments are tried on a gun's mounts), Wiggle
		testBtn.SetClass("on", w.mode == Mode.Test && !w.bench.wiggle && !w.bench.fitting);
		wiggleBtn.SetClass("on", w.mode == Mode.Test && w.bench.wiggle);
		fitBtn.SetClass("on", w.mode == Mode.Test && w.bench.fitting);
		foreach (var b in new[] { testBtn, poseBtn, fitBtn }) b.SetClass("hidden", att);
		string bt = att ? "Attachment designer" : "Designer";
		if (buildBtn.Text != bt) buildBtn.Text = bt;
		buildBtn.Tooltip = att ? "You're designing an attachment. It's saved in your Attachments folder;\nNew > A new gun (or Open) goes back to guns." : null;
		wiggleBtn.Tooltip = att ? "Try its moving parts: drag any part and it moves as its pins, slots and springs allow.\nThe attachment designer button goes back to building."
			: "Try the moving parts where you're building: drag any part and it moves as its pins, slots and\nsprings allow. It's empty and nothing fires: the Test bench is for that. Designer goes back to building.";

		bool designCard = w.mode == Mode.Build, poseCard = w.mode == Mode.Pose;
		card.SetClass("hidden", !designCard && !poseCard);
		im.Begin(partBody);
		if (designCard) designPanel.Draw(im);
		else if (poseCard) posePanel.Draw(im);
		im.End();
		benchCard.SetClass("hidden", w.mode != Mode.Test);
		benchRow.SetClass("hidden", w.bench.wiggle || w.bench.fitting || att);
		benchIm.Begin(benchBody);
		if (w.mode == Mode.Test) benchPanel.Draw(benchIm);
		benchIm.End();

		bool build = w.mode == Mode.Build;
		rail.SetClass("hidden", !build);
		dock.SetClass("hidden", w.mode == Mode.Test);
		foreach (var b in new[] { moveBtn, rotBtn, scaleBtn, arrowsBtn }) b.SetClass("hidden", !build);
		undoBtn.SetClass("disabled", !w.doc.CanUndo); redoBtn.SetClass("disabled", !w.doc.CanRedo);
		moveBtn.SetClass("on", w.tool == Tool.Move); rotBtn.SetClass("on", w.tool == Tool.Rotate); scaleBtn.SetClass("on", w.tool == Tool.Scale);
		arrowsBtn.SetClass("on", w.editArrows);
		sizesBtn.SetClass("on", w.sizeLabels); sizesBtn.SetClass("hidden", !build);
		histBtn.SetClass("on", histOpen);
		histPop.SetClass("hidden", !histOpen || w.mode == Mode.Test);
		if (histOpen && w.mode != Mode.Test) {
			histIm.Begin(histBody);
			HistoryList(histIm);
			histIm.End();
		}
		foreach (var (t, b) in toolBtns) b.SetClass("on", w.tool == t);
		if (optsFor != w.tool) Options();
		opts.SetClass("hidden", !build || optBtns.Count == 0);
		foreach (var (on, b) in optBtns) b.SetClass("on", on());
		liveBox.SetClass("hidden", !build || string.IsNullOrEmpty(w.liveText));
		Set(liveText, w.liveText);
		Set(hintText, build
			? w.ToolHint() + "   Right: turn the view   Middle: slide it   Wheel: zoom   Esc: back to Move   Tab: test bench"
			: w.mode == Mode.Pose
			? "Click a dot to pick it, then drag it (fingers drag at once; Shift-drag curls one, the wheel over one bends it)   Right: turn the view   Middle: slide it   Wheel: zoom   F: look again   Tab: designer"
			: "Space: fire   R: reload   B: work the action   L: a loose round   Drag parts and rounds with the left button (wheel: across)   Backspace: restart   Tab: designer");
		toastBox.SetClass("hidden", w.toastT <= 0 || string.IsNullOrEmpty(w.toastText));
		Set(toastText, w.toastText);
	}

	// the history (toolbar.cpp historyPopup): where you started, every step since (the one you're at marked), and the
	// undone ones after it; a click goes back or forward to just after that step
	void HistoryList(Im im) {
		var past = w.doc.HistLabels;
		var fut = w.doc.FutureLabels;
		im.Heading("History (oldest at the top)");
		int goTo = int.MinValue;   // how many steps to go: - back, + forward
		if (im.Selectable("Where you started##h0", past.Count == 0, "Back to before the first change.")) goTo = -past.Count;
		for (int k = 0; k < past.Count; k++) {
			bool now = k == past.Count - 1;
			string t = (string.IsNullOrEmpty(past[k]) ? "A change" : past[k]) + (now ? "   (now)" : "");
			if (im.Selectable(t + "##hp" + k, now)) goTo = k - (past.Count - 1);
		}
		for (int k = 0; k < fut.Count; k++) {
			string t = "(undone) " + (string.IsNullOrEmpty(fut[fut.Count - 1 - k]) ? "A change" : fut[fut.Count - 1 - k]);
			if (im.Selectable(t + "##hf" + k, false, "Redo up to here.", true)) goTo = k + 1;
		}
		if (past.Count == 0 && fut.Count == 0) im.Muted("Nothing changed yet.");
		if (goTo == int.MinValue || goTo == 0) return;
		for (int k = 0; k < -goTo; k++) w.Undo();
		for (int k = 0; k < goTo; k++) w.Redo();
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
