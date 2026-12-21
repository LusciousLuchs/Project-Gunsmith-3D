// The parts library and the ready-made mechanisms (pieces.cpp libraryParts/insertLibraryPart and panel_build.cpp's Parts
// popup): parts and assemblies the player saved (Save to my parts in a part's panel: the same "gunsmithPiece" blueprint
// text as copy and paste, one file each in the Parts folder), put back into the gun where they were saved; and three
// mechanisms to drop in and reshape (core addMechanism: a toggle lock, a lever, a cam slot).
using Sandbox;

namespace PolyGun;

public static class PartsLibrary {
	public const string PARTS = "Parts";

	// the saved parts' names (the files' names less .json), A to Z
	public static List<string> Names() {
		var o = new List<string>();
		if (files == null) return o;
		foreach (var f in files.list(PARTS, ".json")) o.Add(f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 5) : f);
		o.Sort(StringComparer.OrdinalIgnoreCase);
		return o;
	}
	// a saved part into the gun, where it was when it was saved (drag it into place): new ids, selected, one step to undo
	public static bool Insert(Workshop w, string name) {
		string text = files?.read(PARTS + "/" + name + ".json");
		return text != null && w.InsertPiece(text, 0, 0);
	}
	public static void InsertAndSay(Workshop w, string name) {
		if (Insert(w, name)) w.Toast("Added " + name + ". It's selected: drag it into place.");
		else w.Toast("Couldn't read " + name + ".");
	}

	public static readonly (string kind, string label, string tip)[] MECHANISMS = {
		("toggle", "A toggle lock", "Two links on three pins and a bolt sliding back on a track, a spring pushing it home.\nPush the bolt back and the knee folds up (a Luger's or a Borchardt's)."),
		("lever", "A lever", "A bar turning on a pin in the frame, a spring bringing it back (a trigger, a sear, a catch)."),
		("cam", "A cam slot", "A slide on a track with a slanted slot: as it goes back, the follower riding in the slot\nclimbs its own upright slot in the frame (a lifter, a bolt unlocking)."),
	};
	// (0.10.0, the owner's backlog: ready-made mechanisms to drop in and reshape) at the selected part's middle, else the
	// middle of the whole gun
	public static List<string> AddMechanism(Workshop w, string kind, string label) {
		var D = w.doc.design;
		V2 at = new V2(0, 0);
		if (w.sel >= 0 && w.sel < D.bodies.Count) at = centroidOf(D.bodies[w.sel]);
		else if (D.bodies.Count > 0) {
			double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
			foreach (var b in D.bodies) foreach (var p in b.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
			at = new V2((x0 + x1) / 2, (y0 + y1) / 2);
		}
		at = new V2(Math.Round(at.x), Math.Round(at.y));
		var ids = addMechanism(D, kind, at);
		if (ids.Count > 0) w.SelectPart(D.bodyIndex(ids[0]));
		w.doc.nextLabel = "Added " + label;
		w.doc.Commit(w.sel);
		w.Toast(label + " added. Move or reshape its parts; Wiggle on the top bar shows how it moves. Its parts pass through others until you give them Solid layers.");
		return ids;
	}

	// the Parts popup's contents (true when something was done: the popup closes)
	public static bool Popup(Im im, Workshop w) {
		bool done = false;
		im.Muted("Your parts");
		var names = Names();
		if (names.Count == 0) im.Muted("None yet. Select a part and press Save to my parts in its panel.");
		foreach (var n in names) if (im.Selectable(n + "###lib:" + n, false)) { InsertAndSay(w, n); done = true; }
		im.Muted("Ready-made mechanisms");
		foreach (var (kind, label, tip) in MECHANISMS)
			if (im.Selectable(label, false, tip)) { AddMechanism(w, kind, label); done = true; }
		im.Muted(" ");
		if (im.Selectable("Paste (Ctrl+V)", false)) { w.PasteClipboard(); done = true; }
		if (im.Selectable("Open the parts folder", false, "Where your Parts folder is on this computer.")) {
			files?.makeDirs(PARTS);
			string disk = DataFiles.whereOnDisk(PARTS);
			w.Toast("Your parts are in " + (string.IsNullOrEmpty(disk) ? "the Parts folder" : disk) + ".");
			done = true;
		}
		return done;
	}
}
