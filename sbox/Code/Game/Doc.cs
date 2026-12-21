// The design being worked on: loading and saving blueprints (the same JSON as the original game, so a player's own
// blueprints copied over open as they are), every change tidied and kept for undo (app.cpp commit/undo/redo), and the
// edits that move parts with what's attached to them (editor.cpp moveBody).
using Sandbox;

namespace PolyGun;

public sealed class Doc {
	public const string BLUEPRINTS = "Blueprints", ENERGY = "Energy weapons", ATTACHMENTS = "Attachments";

	public Design design = loadPreset("blank");
	public string fileName = "";     // the blueprint it came from or was saved as ("" = not saved yet)
	public int version = 1;          // goes up with every change (part models are built again)
	public int activeLayer = 0;
	public bool dirty;
	string lastSnap;
	readonly List<string> hist = new(), future = new();
	readonly List<string> histLabel = new(), futureLabel = new();   // what each step did, in words (the History list)
	public string nextLabel;         // set just before a Commit to name the step (else it's worked out from the change)
	public Action<string> toast = _ => { };

	public Doc() { lastSnap = designToJson(design); }

	public void Replace(Design d, string file) {
		design = d;
		fileName = file ?? "";
		hist.Clear(); future.Clear(); histLabel.Clear(); futureLabel.Clear();
		lastSnap = designToJson(design);
		dirty = false;
		version++;
	}
	public void NewGun() { Replace(loadPreset("blank"), ""); }
	// another design in its place as one step Undo brings back (panel_build.cpp loadDesign: opening, New...)
	public void Load(Design d, string file, string label) { hist.Add(lastSnap); histLabel.Add(label); future.Clear(); futureLabel.Clear(); design = d; syncBarrels(design); fileName = file ?? ""; lastSnap = designToJson(design); dirty = false; version++; }
	public void NewAttachment() { var d = new Design(); d.name = "New attachment"; d.attach.on = true; d.attach.job = "optic"; Replace(d, ""); }   // (New > A new attachment)

	// ---------------------------------------------------------------- opening and saving
	public static string DirOf(Design d) => d.attach.on ? ATTACHMENTS : d.energy.on ? ENERGY : BLUEPRINTS;
	public static string SafeFileName(string s) {
		var o = new System.Text.StringBuilder();
		foreach (char c in s ?? "") o.Append("<>:\"/\\|?*".IndexOf(c) >= 0 || c < 32 ? '-' : c);
		string r = o.ToString().TrimEnd(' ', '.');
		return r.Length == 0 ? "Untitled" : r;
	}
	// A blueprint's text as a design: the original game's files, or JSON pasted in. err says why not.
	public static bool Parse(string text, out Design d, out string err) {
		d = new Design();
		err = null;
		if (string.IsNullOrWhiteSpace(text)) { err = "There's nothing there."; return false; }
		try {
			if (!designFromJson(text, ref d, ref err)) { err ??= "That isn't a blueprint."; return false; }
			syncBarrels(d);
			return true;
		} catch (Exception e) { err = "That blueprint couldn't be read: " + e.Message; return false; }
	}
	public bool Open(string dir, string file) {
		string text = files.read(dir + "/" + file);
		if (text == null) { toast("Couldn't read " + file + "."); return false; }
		if (!Parse(text, out var d, out var err)) { toast(file + ": " + err); return false; }
		Replace(d, file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 5) : file);
		string note = blueprintVersionNote(d);
		toast(string.IsNullOrEmpty(note) ? "Opened " + fileName + "." : note);
		return true;
	}
	public bool Save(string name = null) {
		name = SafeFileName(string.IsNullOrEmpty(name) ? (string.IsNullOrEmpty(fileName) ? design.name : fileName) : name);
		string dir = DirOf(design);
		if (!files.write(dir + "/" + name + ".json", designToJson(design, true))) { toast("Couldn't save " + name + "."); return false; }
		fileName = name;
		dirty = false;
		toast("Saved " + name + (design.attach.on ? " to your Attachments folder." : design.energy.on ? " to your Energy weapons folder." : " to your Blueprints folder."));
		return true;
	}
	public static List<string> List(string dir) => files.list(dir, ".json");

	// ---------------------------------------------------------------- every change
	// What the original's commit() does after each edit, then a step to undo
	public void Commit(int sel = -1) {
		EdLayer al = layerOf(design, activeLayer);
		int into = al.id == activeLayer && !al.locked ? activeLayer : 0;
		foreach (var b in design.bodies) if (b.edLayer < 0) b.edLayer = into;
		magazineLayer(design);
		foreach (var b in design.bodies) normalizeDepth(b);
		foreach (var b in design.bodies) meshSync(b);
		foreach (var b in design.bodies) followMarks(b);
		bool mirrored = false;
		foreach (var b in design.bodies) if (!string.IsNullOrEmpty(b.mirror)) { mirrored = true; break; }
		if (mirrored) {
			Design prev = new Design();
			if (designFromJson(lastSnap, ref prev)) syncMirrors(design, prev, sel);
		}
		syncBarrels(design);
		autoNameParts(design);
		autoAttach(design);
		foreach (var b in design.bodies) {   // a fitted magazine reshaped by hand keeps its new shape
			if (!b.gen.on || b.gen.byHand || b.gen.pts0.Count == 0) continue;
			bool same = b.pts.Count == b.gen.pts0.Count;
			for (int k = 0; same && k < b.pts.Count; k++) same = Math.Abs(b.pts[k].x - b.gen.pts0[k].x) < 0.02 && Math.Abs(b.pts[k].y - b.gen.pts0[k].y) < 0.02;
			if (!same) { freezeMagazine(b, design.breech.cart); toast("Reshaped by hand: the magazine keeps this shape, and its rounds keep their place."); }
		}
		string label = !string.IsNullOrEmpty(nextLabel) ? nextLabel : StepLabel(lastSnap, design);
		nextLabel = null;
		hist.Add(lastSnap);
		histLabel.Add(label);
		if (hist.Count > 120) { hist.RemoveAt(0); histLabel.RemoveAt(0); }
		future.Clear(); futureLabel.Clear();
		lastSnap = designToJson(design);
		dirty = true;
		version++;
	}
	public bool CanUndo => hist.Count > 0;
	public bool CanRedo => future.Count > 0;
	public void Undo() {
		if (hist.Count == 0) return;
		future.Add(lastSnap);
		futureLabel.Add(histLabel.Count > 0 ? histLabel[^1] : "");
		var d = new Design();
		if (designFromJson(hist[^1], ref d)) design = d;
		hist.RemoveAt(hist.Count - 1);
		if (histLabel.Count > 0) histLabel.RemoveAt(histLabel.Count - 1);
		lastSnap = designToJson(design);
		version++;
	}
	public void Redo() {
		if (future.Count == 0) return;
		hist.Add(lastSnap);
		histLabel.Add(futureLabel.Count > 0 ? futureLabel[^1] : "");
		var d = new Design();
		if (designFromJson(future[^1], ref d)) design = d;
		future.RemoveAt(future.Count - 1);
		if (futureLabel.Count > 0) futureLabel.RemoveAt(futureLabel.Count - 1);
		lastSnap = designToJson(design);
		version++;
	}
	// the History list (oldest first): what each step did, and the undone steps waiting to be redone (the next one last)
	public IReadOnlyList<string> HistLabels => histLabel;
	public IReadOnlyList<string> FutureLabels => futureLabel;
	public string LastSnap => lastSnap;
	// back to `before` without keeping the step for redo (a move made exact by a typed number replaces it)
	public bool ReplaceLastStep(string before) {
		var d = new Design();
		if (!designFromJson(before, ref d)) return false;
		if (hist.Count > 0 && hist[^1] == before) { hist.RemoveAt(hist.Count - 1); if (histLabel.Count > 0) histLabel.RemoveAt(histLabel.Count - 1); }
		design = d;
		lastSnap = before;
		version++;
		return true;
	}

	// What a step did, in words, from the design before it and after (app.cpp stepLabel): for the History list when
	// nothing named it
	static string PartWord(BodyDef b) => string.IsNullOrEmpty(b.name) ? "a part" : b.name;
	public static string StepLabel(string beforeJson, Design now) {
		var was = new Design();
		if (!designFromJson(beforeJson, ref was)) return "Changed the gun";
		var P = was.bodies; var N = now.bodies;
		if (N.Count > P.Count) {
			foreach (var b in N) if (!P.Exists(o => o.id == b.id)) return "Added " + PartWord(b) + (N.Count - P.Count > 1 ? " (and more)" : "");
			return "Added parts";
		}
		if (N.Count < P.Count) {
			foreach (var o in P) if (!N.Exists(b => b.id == o.id)) return "Removed " + PartWord(o) + (P.Count - N.Count > 1 ? " (and more)" : "");
			return "Removed parts";
		}
		int moved = 0; string movedName = "";
		for (int i = 0; i < N.Count; i++) {
			BodyDef o = P[i], b = N[i];
			if (o.pts.Count != b.pts.Count) return "Reshaped " + PartWord(b);
			bool same = true, shifted = b.pts.Count > 0;
			double dx = b.pts.Count == 0 ? 0 : b.pts[0].x - o.pts[0].x, dy = b.pts.Count == 0 ? 0 : b.pts[0].y - o.pts[0].y;
			for (int k = 0; k < b.pts.Count; k++) {
				if (Math.Abs(b.pts[k].x - o.pts[k].x) > 1e-6 || Math.Abs(b.pts[k].y - o.pts[k].y) > 1e-6) same = false;
				if (Math.Abs(b.pts[k].x - o.pts[k].x - dx) > 1e-6 || Math.Abs(b.pts[k].y - o.pts[k].y - dy) > 1e-6) shifted = false;
			}
			if (!same && shifted) { if (moved++ == 0) movedName = PartWord(b); continue; }
			if (!same) return "Reshaped " + PartWord(b);
			if (Math.Abs(o.z - b.z) > 1e-9 && Math.Abs(o.thick - b.thick) < 1e-9) { if (moved++ == 0) movedName = PartWord(b); continue; }
			if (Math.Abs(o.thick - b.thick) > 1e-9) return "Changed the thickness of " + PartWord(b);
			if (o.carves.Count != b.carves.Count) return (b.carves.Count > o.carves.Count ? "Cut into " : "Filled a cut in ") + PartWord(b);
			if (o.color != b.color || o.material != b.material || o.texture != b.texture) return "Changed the look of " + PartWord(b);
			if (o.name != b.name) return "Renamed " + PartWord(b);
			if (o.round != b.round || o.mesh.v.Count != b.mesh.v.Count || o.tiltX != b.tiltX || o.tiltY != b.tiltY) return "Reshaped " + PartWord(b);
		}
		if (moved > 0) return "Moved " + movedName + (moved > 1 ? " (and its piece)" : "");
		if (now.joints.Count > was.joints.Count) return "Added a " + now.joints[^1].type;
		if (now.joints.Count < was.joints.Count) return "Removed a joint";
		for (int i = 0; i < now.joints.Count; i++) {
			JointDef o = was.joints[i], j = now.joints[i];
			if (o.p.x != j.p.x || o.p.y != j.p.y || o.pa.x != j.pa.x || o.pa.y != j.pa.y || o.pb.x != j.pb.x || o.pb.y != j.pb.y || o.path.Count != j.path.Count) return "Moved a " + j.type;
			if (o.k != j.k || o.rest != j.rest) return "Changed a " + j.type;
		}
		return "Changed a setting";
	}

	// back to the design as last committed (a drag given up)
	public void Revert() {
		var d = new Design();
		if (designFromJson(lastSnap, ref d)) design = d;
		version++;
	}

	// ---------------------------------------------------------------- moving parts (editor.cpp)
	// A part moved in the side view, with everything attached at points on it
	public void MoveBody(int i, double dx, double dy) {
		BodyDef d = design.bodies[i];
		for (int k = 0; k < d.pts.Count; k++) d.pts[k] = new V2(d.pts[k].x + dx, d.pts[k].y + dy);
		for (int k = 0; k < d.roundPath.Count; k++) d.roundPath[k] = new V2(d.roundPath[k].x + dx, d.roundPath[k].y + dy);
		if (d.gen.on) {
			d.gen.top = new V2(d.gen.top.x + dx, d.gen.top.y + dy);
			for (int k = 0; k < d.gen.pts0.Count; k++) d.gen.pts0[k] = new V2(d.gen.pts0[k].x + dx, d.gen.pts0[k].y + dy);
		}
		carve.moveCarves(d, dx, dy);
		mounts.moveMounts(d, dx, dy);
		if (d.swing.on) d.swing.at = new V2(d.swing.at.x + dx, d.swing.at.y + dy);
		V2 mv(V2 p) => new V2(p.x + dx, p.y + dy);
		foreach (var j in design.joints) {
			if ((j.type == "pin" || j.type == "weld") && j.a == d.id) j.p = mv(j.p);
			if (j.type == "track") { if (j.a == d.id) j.p = mv(j.p); if (j.b == d.id) for (int k = 0; k < j.path.Count; k++) j.path[k] = mv(j.path[k]); }
			if (j.type == "magwell" && j.a == d.id) { j.p = mv(j.p); for (int k = 0; k < j.path.Count; k++) j.path[k] = mv(j.path[k]); }
			if (j.type == "spring") { if (j.a == d.id) j.pa = mv(j.pa); if (j.b == d.id) j.pb = mv(j.pb); }
		}
		var br = design.breech;
		if (br.on) { if (br.breech == d.id && br.hasFace) br.face = mv(br.face); if (br.chamber == d.id && br.hasMuzzle) br.muzzle = mv(br.muzzle); }
		foreach (var h in new[] { design.pose.firing, design.pose.support, design.pose.butt }) if (h.on && h.part == d.id) h.at = mv(h.at);
		if (br.on) foreach (var c in br.more) {
			if ((string.IsNullOrEmpty(c.breech) ? br.breech : c.breech) == d.id) c.face = mv(c.face);
			if (c.chamber == d.id && c.hasMuzzle) c.muzzle = mv(c.muzzle);
		}
	}
	// A part turned in the side view about c by deg (editor.cpp rotateBody), with everything attached at points on it
	public void RotateBody(int i, V2 c, double deg) {
		BodyDef d = design.bodies[i];
		d.rotZ = Math.IEEERemainder(d.rotZ - deg, 360.0);   // (0.9.39) shown as its absolute Z: + anticlockwise as you look at it
		turnRoundAxis(d, deg);   // (a round part's axis turns with it: else it's spun about the old line, an hourglass)
		double a = deg * 3.14159265358979 / 180, cs = Math.Cos(a), sn = Math.Sin(a);
		V2 rot(V2 p) { double x = p.x - c.x, y = p.y - c.y; return new V2(c.x + x * cs - y * sn, c.y + x * sn + y * cs); }
		for (int k = 0; k < d.pts.Count; k++) d.pts[k] = rot(d.pts[k]);
		for (int k = 0; k < d.depthOff.Count; k++) { double x = d.depthOff[k].x, y = d.depthOff[k].y; d.depthOff[k] = new V2(x * cs - y * sn, x * sn + y * cs); }   // (the far face turns with it)
		if (d.depthRef.Count > 0) d.depthRef = copyList(d.pts);
		for (int k = 0; k < d.roundPath.Count; k++) d.roundPath[k] = rot(d.roundPath[k]);
		if (d.swing.on) { d.swing.at = rot(d.swing.at); d.swing.dir = Math.IEEERemainder(d.swing.dir + deg, 360.0); }   // (its hinge turns with it)
		if (d.gen.on) { d.gen.top = rot(d.gen.top); d.gen.angle -= deg; for (int k = 0; k < d.gen.pts0.Count; k++) d.gen.pts0[k] = rot(d.gen.pts0[k]); }   // a fitted magazine turned: still fitted, at its new angle
		mounts.rotateMounts(d, c, deg);
		for (int k = 0; k < d.carves.Count; k++) {
			var cv = d.carves[k];
			cv.at = rot(cv.at);
			double dx = cv.dx * cs - cv.dy * sn, dy = cv.dx * sn + cv.dy * cs;
			cv.dx = dx; cv.dy = dy;
			if (Math.Abs(cv.dz) > 0.7) cv.spin += deg * (cv.dz > 0 ? 1 : -1);  // a cut from the side turns with it
			d.carves[k] = cv;
		}
		foreach (var j in design.joints) {
			if ((j.type == "pin" || j.type == "weld") && j.a == d.id) j.p = rot(j.p);
			if (j.type == "track") { if (j.a == d.id) j.p = rot(j.p); if (j.b == d.id) for (int k = 0; k < j.path.Count; k++) j.path[k] = rot(j.path[k]); }
			if (j.type == "magwell" && j.a == d.id) { j.p = rot(j.p); for (int k = 0; k < j.path.Count; k++) j.path[k] = rot(j.path[k]); }
			if (j.type == "spring") { if (j.a == d.id) j.pa = rot(j.pa); if (j.b == d.id) j.pb = rot(j.pb); }
		}
		var br = design.breech;
		if (br.on) { if (br.breech == d.id && br.hasFace) br.face = rot(br.face); if (br.chamber == d.id && br.hasMuzzle) br.muzzle = rot(br.muzzle); }
		foreach (var h in new[] { design.pose.firing, design.pose.support, design.pose.butt }) if (h.on && h.part == d.id) { h.at = rot(h.at); h.angle += deg; }
		if (br.on) foreach (var cm in br.more) {
			if ((string.IsNullOrEmpty(cm.breech) ? br.breech : cm.breech) == d.id) cm.face = rot(cm.face);
			if (cm.chamber == d.id && cm.hasMuzzle) cm.muzzle = rot(cm.muzzle);
		}
		fixShape(d);
	}
	// shown at once while a panel number is dragged (the models are built again); committed when it's let go
	public void Touch() { version++; dirty = true; }
	// a part and every part welded to it
	public List<int> Piece(int i) {
		var w = weldedWith(design, i);
		if (!w.Contains(i)) w.Insert(0, i);
		return w;
	}
}
