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
	static readonly string[] TABS = { "Part", "Look", "Operation", "Parts", "Layers" }, ETABS = { "Part", "Look", "Energy", "Parts", "Layers" };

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
		im.Tabs("design", D.energy.on ? ETABS : TABS, ref tab);
		switch (tab) {
			case 0: PartTab(im); break;
			case 1: look.Draw(im); break;
			case 2: operation.Draw(im); break;
			case 3: outline.Draw(im); break;
			case 4: layers.Draw(im); break;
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
		if (w.selJoint >= 0) { joint.Draw(im); return; }
		im.Heading("Nothing selected");
		im.Muted("Click a part or a joint in the view, or pick one from the Parts tab.");
	}
}
