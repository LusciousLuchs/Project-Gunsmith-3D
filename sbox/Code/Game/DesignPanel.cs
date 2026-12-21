// The designer's side panel (panel_build.cpp buildPanel): the gun's name, then tabs: Part (the selected part or joint),
// Look (colour, material, finish), Operation (firing, feeding, the magazine, the bolt; Energy for an energy weapon),
// Parts (everything listed), Layers. A pick in the view shows on the Part tab; the other tabs stay where they are.
using Sandbox;

namespace PolyGun;

public sealed class DesignPanel {
	readonly Workshop w;
	readonly PartPanel part;
	readonly LookPanel look;
	readonly OutlinePanel outline;
	readonly LayersPanel layers;
	readonly JointPanel joint;
	readonly OperationPanel operation;
	public int tab = 0;
	static readonly string[] TABS = { "Part", "Look", "Operation", "Parts", "Layers" }, ETABS = { "Part", "Look", "Energy", "Parts", "Layers" }, ATABS = { "Part", "Look", "Attachment", "Parts", "Layers" };

	public DesignPanel(Workshop w) {
		this.w = w;
		part = new PartPanel(w);
		look = new LookPanel(w);
		outline = new OutlinePanel(w);
		layers = new LayersPanel(w);
		joint = new JointPanel(w);
		operation = new OperationPanel(w);
	}
	Design D => w.doc.design;

	public void Draw(Im im) {
		if (w.selJoint >= D.joints.Count) w.selJoint = -1;
		if (w.sel >= D.bodies.Count) w.sel = -1;

		string nm = D.name;
		if (im.Input("Gun##gunname", ref nm, "The design's name", "The design's name.")) { D.name = nm; w.doc.Touch(); }
		if (w.mode == Mode.Build) ModeStrip(im);
		if (w.tut != null && w.tut.wantTab >= 0) { tab = w.tut.wantTab; w.tut.wantTab = -1; }   // (a lesson's step opens its tab)
		if (PartPanel.wantTab >= 0) { tab = PartPanel.wantTab; PartPanel.wantTab = -1; }   // (a button in the part's card opens another tab)
		im.Tabs("design", D.attach.on ? ATABS : D.energy.on ? ETABS : TABS, ref tab);
		switch (tab) {
			case 0: PartTab(im); break;
			case 1: look.Draw(im); break;
			case 2: operation.Draw(im); break;
			case 3: outline.Draw(im); break;
			case 4: layers.Draw(im); break;
		}
	}

	// what a press in the view picks (panel_build.cpp selectModeStrip): whole parts, or the selected part's corners, edges or faces
	static readonly (string icon, string label, string tip)[] MODES = {
		("\u25A3", "Part", "Click a part to pick it, drag it to move it (its welded piece comes along).\nShift-click picks more parts. The arrows on it move it along, up, or across the gun (its Z offset)."),
		("\u2022", "Points", "Pick the selected part's corners: click one, Shift-click to add more,\nor drag a box over them. Drag a picked one to move them all. Double-click an edge for a new corner."),
		("\u2571", "Edges", "Pick the selected part's edges: click one, Shift-click to add more,\nor drag a box over them. Drag a picked one to move them all. Ctrl-drag one edge pulls out a new step."),
		("\u25A0", "Faces", "Pick the selected part's faces: click one, Shift-click to add more,\nor drag a box over its sides. Drag a picked face to push or pull them all together. Ctrl-drag extrudes one."),
	};
	void ModeStrip(Im im) {
		im.BeginRow("selmodes");
		for (int k = 0; k < MODES.Length; k++) {
			bool on = w.tool == Tool.Move && w.selMode == k;
			if (im.Tile(MODES[k].icon, MODES[k].label + "##selmode" + k, on, MODES[k].tip)) { w.SetSelMode(k); tab = 0; }
		}
		im.EndRow();
	}

	// several parts picked (panel_build.cpp pickedCard): what they share, set for them all
	void PickedCard(Im im) {
		var parts = w.PickedParts();
		if (parts.Count < 2) return;
		im.Heading($"{parts.Count} parts picked");
		var first = D.bodies[parts[0]];
		bool edited = false;
		string col = first.color;
		if (im.Color("Colour##picked", ref col, "Every picked part's colour.")) { foreach (int k in parts) D.bodies[k].color = col; edited = true; }
		var ids = new List<(string value, string text)>();
		foreach (var m in materials()) if (!m.space || D.energy.on) ids.Add((m.id, m.name));
		string cur = string.IsNullOrEmpty(first.material) ? "steel" : first.material;
		bool same = true; foreach (int k in parts) same &= (string.IsNullOrEmpty(D.bodies[k].material) ? "steel" : D.bodies[k].material) == cur;
		if (!same) ids.Insert(0, ("", "(a mix)"));
		if (!same) cur = "";
		if (im.Combo("Made of##picked", ref cur, ids, "What every picked part is made of.") && cur != "") { foreach (int k in parts) D.bodies[k].material = cur == "steel" ? "" : cur; edited = true; }
		int fixedN = 0; foreach (int k in parts) if (D.bodies[k].@fixed) fixedN++;
		bool fx = fixedN == parts.Count;
		if (im.Check(fixedN > 0 && fixedN < parts.Count ? "Fixed (some are)##picked" : "Fixed##picked", ref fx, "Part of the frame: they don't move.")) { foreach (int k in parts) D.bodies[k].@fixed = fx; edited = true; }
		if (D.layers.Count > 1) {
			var ls = new List<(string value, string text)> { ("", "Move them to...") };
			foreach (var l in D.layers) ls.Add((l.id.ToString(), l.name));
			string lc = "";
			if (im.Combo("Layer##picked", ref lc, ls, "Puts every picked part (and what's welded to it) in that layer.") && lc != "" && int.TryParse(lc, out int lid)) {
				foreach (int k in w.PickedPieces()) D.bodies[k].edLayer = lid;
				edited = true;
			}
		}
		im.BeginRow("pickedbtns");
		if (im.Button("Weld them together", "They become one piece: they move as one.")) {
			string tag = "w-" + Building.Uid(D);
			var old = new HashSet<string>();
			foreach (int k in w.PickedPieces()) if (!string.IsNullOrEmpty(D.bodies[k].weld)) old.Add(D.bodies[k].weld);
			foreach (var b in D.bodies) if (old.Contains(b.weld)) b.weld = tag;
			foreach (int k in parts) D.bodies[k].weld = tag;
			w.doc.nextLabel = $"Welded {parts.Count} parts together";
			w.doc.Commit(w.sel);
			w.Toast($"{parts.Count} parts welded together: they move as one now.");
		}
		if (im.Button("Unweld them", "Each picked part becomes a part on its own.")) {
			foreach (int k in parts) D.bodies[k].weld = "";
			w.doc.nextLabel = $"Unwelded {parts.Count} parts";
			w.doc.Commit(w.sel);
		}
		im.EndRow();
		im.BeginRow("pickedbtns2");
		if (im.Button("Copy them", "Ctrl+D: copies, 10 mm along and down.")) w.DuplicateSel();
		if (im.Button("Delete them", "Delete: every picked part goes (Ctrl+Z brings them back).")) { w.DeleteSel(); im.EndRow(); return; }
		if (im.Button("Just this one", "Only " + (string.IsNullOrEmpty(D.bodies[w.sel].name) ? "the selected part" : D.bodies[w.sel].name) + " stays picked.")) w.selMore.Clear();
		im.EndRow();
		if (edited) w.doc.Commit(w.sel);
		im.Muted("The settings below are " + (string.IsNullOrEmpty(D.bodies[w.sel].name) ? "the selected part" : D.bodies[w.sel].name) + "'s.");
	}

	void PartTab(Im im) {
		ToolPanels.Draw(w, im);   // (the tool in hand's own settings, as panel_build.cpp's tool panels)
		if (w.sel >= 0 && w.selMore.Count > 0) PickedCard(im);
		if (w.sel >= 0) {
			part.Draw(im);   // (Duplicate and Delete at its foot, as the original's)
			return;
		}
		if (w.selJoint >= 0) { joint.Draw(im); return; }
		im.Heading("Nothing selected");
		im.Muted("Click a part or a joint in the view, or pick one from the Parts tab.");
		PartPanel.HeldSummary(im, D);
	}
}
