// The designer's side panel (panel_build.cpp buildPanel): the gun's name, then tabs: Part (the selected part or joint),
// Look (colour, material, finish), Parts (everything listed), Layers. A new pick in the view opens the Part tab.
using Sandbox;

namespace PolyGun;

public sealed class DesignPanel {
	readonly Workshop w;
	readonly PartPanel part;
	readonly LookPanel look;
	readonly OutlinePanel outline;
	readonly LayersPanel layers;
	public int tab = 0;
	int lastSel = -2, lastJoint = -2;
	static readonly string[] TABS = { "Part", "Look", "Parts", "Layers" };

	public DesignPanel(Workshop w) {
		this.w = w;
		part = new PartPanel(w);
		look = new LookPanel(w);
		outline = new OutlinePanel(w);
		layers = new LayersPanel(w);
	}
	Design D => w.doc.design;

	public void Draw(Im im) {
		if (w.selJoint >= D.joints.Count) w.selJoint = -1;
		if (w.sel >= D.bodies.Count) w.sel = -1;
		bool newPick = (w.sel != lastSel && w.sel >= 0) || (w.selJoint != lastJoint && w.selJoint >= 0);
		if (newPick && tab != 1 && tab != 2 && tab != 3) tab = 0;   // (a pick from the Parts or Layers list stays on that list)
		lastSel = w.sel; lastJoint = w.selJoint;

		string nm = D.name;
		if (im.Input("Gun##gunname", ref nm, "The design's name", "The design's name.")) { D.name = nm; w.doc.Touch(); }
		im.Tabs("design", TABS, ref tab);
		switch (tab) {
			case 0: PartTab(im); break;
			case 1: look.Draw(im); break;
			case 2: outline.Draw(im); break;
			case 3: layers.Draw(im); break;
		}
	}

	void PartTab(Im im) {
		if (w.sel >= 0) {
			im.BeginRow("partbtns");
			if (im.Button("Delete", "Deletes this part (and its joints).")) { w.DeleteSelected(); im.EndRow(); return; }
			im.EndRow();
			part.Draw(im);
			return;
		}
		if (w.selJoint >= 0) {
			var j = D.joints[w.selJoint];
			im.Heading(outline.jointDesc(j));
			im.BeginRow("jointbtns");
			if (im.Button("Delete this joint")) { D.joints.RemoveAt(w.selJoint); w.selJoint = -1; w.doc.Commit(-1); }
			im.EndRow();
			im.Muted("Its settings come next in the port: for now change it in the original game, or delete it and join the parts again.");
			return;
		}
		im.Heading("Nothing selected");
		im.Muted("Click a part or a joint in the view, or pick one from the Parts tab.");
	}
}
