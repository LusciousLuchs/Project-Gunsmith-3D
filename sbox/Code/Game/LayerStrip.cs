// The layers at a glance in the view (panel_build.cpp layerStrip: top right, beside the part's card), once a gun has
// more than one: click a name to draw into it, the eye to cycle shown / faint / hidden. The Layers tab has the rest.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class LayerStrip : Panel {
	readonly Workshop w;
	readonly Im im = new();

	const string CSS = @"
LayerStrip { position: absolute; right: 384px; top: 56px; padding: 4px 8px; background-color: #1b1e24cc; border-radius: 6px; flex-direction: row; align-items: center; gap: 4px; pointer-events: all; }
LayerStrip.hidden { display: none; }
";

	public LayerStrip(Workshop w) {
		this.w = w;
		StyleSheet.Parse(CSS);
	}

	public override void Tick() {
		base.Tick();
		bool on = w.mode == Mode.Build && w.doc.design.layers.Count >= 2;
		SetClass("hidden", !on);
		im.Begin(this);
		if (on) Draw(im, w);
		im.End();
	}

	public static void Draw(Im im, Workshop w) {
		var D = w.doc.design;
		bool changed = false;
		im.Muted("Layers");
		for (int i = 0; i < D.layers.Count; i++) {
			EdLayer l = D.layers[i];
			string eye = !l.visible ? "○" : l.faint ? "◐" : "◉";
			if (im.SmallButton(eye + "###leye" + l.id, !l.visible ? l.name + ": hidden" : l.faint ? l.name + ": faint" : l.name + ": shown")) {
				if (l.visible && !l.faint) l.faint = true; else if (l.visible) { l.faint = false; l.visible = false; } else l.visible = true;
				changed = true;
				D.layers[i] = l;   // (EdLayer is a value: put the change back)
			}
			bool active = w.doc.activeLayer == l.id;
			string label = l.name + (l.locked ? " (locked)" : "");
			if (im.Button(label + "###lname" + l.id, active ? "New parts go into " + l.name : "Click: new parts go into " + l.name, active))
				w.doc.activeLayer = l.id;
		}
		if (changed) {
			if (w.sel >= 0 && w.sel < D.bodies.Count && !partPickable(D, D.bodies[w.sel])) w.SelectPart(-1);
			w.doc.nextLabel = "Changed a layer";
			w.doc.Commit(w.sel);
		}
	}
}
