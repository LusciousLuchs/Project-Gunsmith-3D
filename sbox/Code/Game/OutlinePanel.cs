// The Parts tab (panel_build.cpp outlineTab): every part and joint listed, a click picks it, a filter; and the Layers
// tab (layersTab): groups of parts to show, make faint, hide or lock while working on the rest.
using Sandbox;

namespace PolyGun;

public sealed class OutlinePanel : PanelTab {
	public OutlinePanel(Workshop w) : base(w) { }
	static string filter = "";
	static int renaming = -1;
	static string rbuf = "";

	static string JT_LABEL(string t) => JointPanel.JT_LABEL(t);
	static string bname(Design D, string id) {
		if (id == "world") return "the world";
		foreach (var b in D.bodies) if (b.id == id) return b.name;
		return id;
	}
	// common.cpp jointDesc: what a joint joins, in words
	public static string jointDesc(Design D, JointDef j) {
		if (j.type == "track") return bname(D, j.a) + " rides on " + bname(D, j.b);
		if (j.type == "cam") return bname(D, j.a) + " turned by " + bname(D, j.b);
		if (j.type == "lug") return bname(D, j.a) + " locks into " + bname(D, j.b);
		if (j.type == "latch") return bname(D, j.a) + " held, released by " + bname(D, j.rel);
		if (j.type == "magwell") return bname(D, j.a) + " seats in " + bname(D, j.b);
		string r = bname(D, j.a) + " + " + bname(D, j.b);
		if (j.type == "pin") foreach (var m in j.more) r += " + " + bname(D, m);
		return r;
	}
	static bool Match(string s) => string.IsNullOrEmpty(filter) || (s ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

	protected override void Body(Im im) {
		im.Input("Filter", ref filter, "Filter");
		if (im.Section("Mirror planes", D.mirrorPlanes.Count > 0)) edited |= MirrorPlanes.Editor(im, w);   // (0.10.9)
		if (renaming >= 0 && (renaming >= D.bodies.Count || w.sel != renaming)) renaming = -1;
		if (im.Section("Parts")) {
			for (int i = 0; i < D.bodies.Count; i++) {
				var b = D.bodies[i];
				if (!Match(b.name)) continue;
				if (renaming == i) {   // renaming in place
					if (im.InputDone("##rename" + i, ref rbuf)) {
						string t = rbuf.Trim();
						if (t != "" && b.name != t) { b.name = t; b.nameAuto = false; edited = true; }
						renaming = -1;
					}
					continue;
				}
				bool off = !partPickable(D, b);   // (in a hidden, locked or faint editor layer: listed, not pickable)
				string tag = b.@fixed ? "frame" : b.magazine ? "magazine" : b.rollOn ? "turns" : !string.IsNullOrEmpty(b.weld) ? "welded" : b.layer == "none" ? "not solid" : "";
				string label = "\u25CF  " + b.name + (tag != "" ? "   \u00B7 " + tag : "") + "###p" + i;
				bool was = w.sel == i && w.selJoint < 0;
				if (im.Selectable(label, was, "Click to pick it out in the view. Click it again to rename it.", off)) {
					if (off) w.Toast("That part's layer is hidden or locked: show or unlock it in the Layers tab.");
					else if (was) { renaming = i; rbuf = b.name; }   // (the original renames on a double-click; panels here take single clicks)
					else { w.sel = i; w.selJoint = -1; }
				}
			}
		}
		if (im.Section("Joints and springs")) {
			for (int i = 0; i < D.joints.Count; i++) {
				var j = D.joints[i];
				string d = jointDesc(D, j);
				if (!Match(d) && !Match(JT_LABEL(j.type))) continue;
				if (im.Selectable(d + "###j" + i, w.selJoint == i, JT_LABEL(j.type))) { w.selJoint = i; w.sel = -1; }
			}
			if (D.joints.Count == 0) im.Muted("No joints yet: pin, track, spring and weld parts with the JOIN tools.");
		}
		if (im.Section("Rule-based joints", false)) {
			im.Muted("From the older examples. New designs lock and cam with real shapes instead.");
			im.BeginRow("logic");
			if (im.Button("Cam")) AddLogic("cam");
			if (im.Button("Lugs")) AddLogic("lug");
			if (im.Button("Catch")) AddLogic("latch");
			im.EndRow();
		}
	}
	void AddLogic(string type) {
		int rb = -1, fr = -1;
		for (int i = 0; i < D.bodies.Count; i++) { if (D.bodies[i].rollOn && rb < 0) rb = i; if (D.bodies[i].@fixed && fr < 0) fr = i; }
		if (rb < 0) for (int i = 0; i < D.bodies.Count; i++) if (!D.bodies[i].@fixed) { rb = i; break; }
		if (rb < 0) { w.Toast("Draw a moving part first."); return; }
		var jn = new JointDef { type = type, a = D.bodies[rb].id, b = fr >= 0 ? D.bodies[fr].id : "world" };
		if (jn.type == "cam") jn.table = new List<V2> { new V2(0, 0), new V2(-10, 0), new V2(-20, 45) };
		if (jn.type == "latch") jn.rel = jn.a;
		if (jn.type != "latch" && !D.bodies[rb].rollOn) { D.bodies[rb].rollOn = true; D.bodies[rb].rollMax = 90; }
		D.joints.Add(jn);
		w.selJoint = D.joints.Count - 1;
		edited = true;
	}
}

public sealed class LayersPanel : PanelTab {
	public LayersPanel(Workshop w) : base(w) { }
	static readonly HashSet<int> open = new();
	static int renaming = -1;
	static string nameBuf = "";

	protected override void Body(Im im) {
		if (D.layers.Count == 0) D.layers.Add(new EdLayer());   // (Main, holding everything so far)
		bool hasMain = false; foreach (var l in D.layers) hasMain |= l.id == 0;
		if (!hasMain) D.layers.Insert(0, new EdLayer());
		bool known = false; foreach (var l in D.layers) known |= l.id == w.doc.activeLayer;
		if (!known) w.doc.activeLayer = 0;
		im.Muted("Layers split a gun into groups you can work on apart: put the internals in one and the receiver in another, then make one " +
		         "faint or hide it while you shape the other. New parts go into the orange layer. Layers are only for editing: the test bench always uses every part.");
		bool haveSel = Picked;
		int selLayer = haveSel ? layerOf(D, Math.Max(0, D.bodies[w.sel].edLayer)).id : -1;
		for (int i = 0; i < D.layers.Count; i++) {
			EdLayer l = D.layers[i];
			var parts = new List<int>();
			for (int k = 0; k < D.bodies.Count; k++) if (layerOf(D, Math.Max(0, D.bodies[k].edLayer)).id == l.id) parts.Add(k);
			bool isOpen = open.Contains(l.id);
			bool active = w.doc.activeLayer == l.id;
			im.BeginRow("layer" + l.id);
			if (im.SmallButton((isOpen ? "\u25BE" : "\u25B8") + "##open", "Its parts")) { if (isOpen) open.Remove(l.id); else open.Add(l.id); }
			string eye = !l.visible ? "Hidden" : l.faint ? "Faint" : "Shown";
			if (im.SmallButton(eye + "##eye", !l.visible ? "Hidden. Click: shown" : l.faint ? "Faint: see-through, can't be picked. Click: hidden" : "Shown. Click: faint (see-through, can't be picked)")) {
				if (l.visible && !l.faint) l.faint = true;
				else if (l.visible) { l.faint = false; l.visible = false; }
				else l.visible = true;
				edited = true;
			}
			if (im.SmallButton((l.locked ? "Locked" : "Open") + "##lock", l.locked ? "Locked: shows but can't be picked or changed. Click: unlock" : "Click: lock (shows, but can't be picked or changed)")) { l.locked = !l.locked; edited = true; }
			if (renaming == l.id) {
				if (im.Input("##rn", ref nameBuf)) { }
				if (im.SmallButton("OK##rnok")) { if (nameBuf.Trim() != "") { l.name = nameBuf.Trim(); edited = true; } renaming = -1; }
			} else {
				if (im.Selectable(l.name + "  (" + parts.Count + ")" + (active ? "  \u270E" : "") + "###nm", active,
				                  active ? "New parts go into this layer." : "Click: new parts go here.")) w.doc.activeLayer = l.id;
				if (im.SmallButton("Rename##rn")) { renaming = l.id; nameBuf = l.name; }
			}
			if (im.SmallButton("Only this##solo", "Work on this layer only: the others go faint (see-through, can't be picked). Show everything brings them back.")) {
				for (int k = 0; k < D.layers.Count; k++) { var o = D.layers[k]; bool me = o.id == l.id; o.visible = true; o.faint = !me; if (me) o.locked = false; D.layers[k] = o; }
				l = D.layers[i];
				w.doc.activeLayer = l.id; edited = true;
			}
			im.BeginDisabled(!haveSel || selLayer == l.id);
			if (im.SmallButton("Move here##mv", haveSel ? "Move " + D.bodies[w.sel].name + " (and anything welded to it) into " + l.name : "Select a part, then click here to move it into this layer")) {
				string wt = D.bodies[w.sel].weld;
				var me = D.bodies[w.sel];
				foreach (var b in D.bodies) if (ReferenceEquals(b, me) || (!string.IsNullOrEmpty(wt) && b.weld == wt)) b.edLayer = l.id;
				edited = true;
			}
			im.EndDisabled();
			im.EndRow();
			D.layers[i] = l;   // (EdLayer is a value: put the changes back)
			if (isOpen) {
				im.BeginIndent("parts" + l.id);
				if (parts.Count == 0) im.Muted("(no parts)");
				foreach (int k in parts) {
					bool pick = partPickable(D, D.bodies[k]);
					if (im.Selectable(D.bodies[k].name + "###lp" + k, haveSel && w.sel == k, null, !pick)) {
						if (pick) { w.sel = k; w.selJoint = -1; }
						else w.Toast("That part's layer is hidden, faint or locked: show it or unlock it to pick it.");
					}
				}
				im.EndIndent();
			}
		}
		im.BeginRow("layerbtns");
		if (im.Button("+  New layer")) {
			int id = 1; foreach (var l in D.layers) id = Math.Max(id, l.id + 1);
			var nl = new EdLayer { id = id, name = D.layers.Count == 1 ? "Internals" : D.layers.Count == 2 ? "Receiver" : "Layer " + id };
			D.layers.Add(nl);
			w.doc.activeLayer = id; edited = true;
			if (haveSel) w.Toast("New layer " + nl.name + ". Use Move here on its row to move the selected part into it.");
		}
		if (im.Button("Show everything", "Every layer shown fully and unlocked")) {
			for (int k = 0; k < D.layers.Count; k++) { var o = D.layers[k]; o.visible = true; o.locked = false; o.faint = false; D.layers[k] = o; }
			edited = true;
		}
		im.EndRow();
		im.BeginDisabled(w.doc.activeLayer == 0);
		if (im.Button("Delete the orange layer", "Removes the orange layer; its parts go back to Main (nothing is deleted).", false, true)) {
			int id = w.doc.activeLayer;
			foreach (var b in D.bodies) if (b.edLayer == id) b.edLayer = 0;
			D.layers.RemoveAll(l => l.id == id);
			w.doc.activeLayer = 0; edited = true;
		}
		im.EndDisabled();
		if (edited && Picked && !partPickable(D, D.bodies[w.sel])) w.sel = -1;
	}
}
