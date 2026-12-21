// Files (panel_build.cpp fileButtons and blueprintWindow): the top bar's Save, Save as..., Open, Parts and New, the
// blueprint browser in the Open screen (your blueprints, energy weapons and attachments: what each is, and Open, Rename,
// Duplicate, Delete), and the windows that float over the view (the Save as, Parts and New lists, the cartridge
// designer, the 3D round designer's panel).
//
// s&box's file system keeps no file times, so the list is A to Z (the original put the newest first) and the "Saved"
// date is left out. It can't open a folder on the computer either: those buttons say where the folder is instead.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

// ---------------------------------------------------------------- opening, saving and starting again
public static class FileOps {
	static bool InCareer => CareerMode.ReturnScene != null;   // (careerNoEnergy: the career works on real guns only)
	public static bool NoEnergy => InCareer;

	static string Stem(string file) => file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 5) : file;
	// another design in its place, one step Undo brings back (loadDesign)
	public static void Load(Workshop w, Design nd, string file, string msg) {
		w.doc.Load(nd, file, "Opened " + (string.IsNullOrEmpty(nd.name) ? "another design" : nd.name));
		w.Loaded();
		w.Toast(msg);
	}
	// a blueprint from a folder (openFile): Ctrl+S saves back to the same file
	public static bool OpenFile(Workshop w, string dir, string file) {
		string n = Stem(file);
		string text = files?.read(dir + "/" + n + ".json");
		var nd = new Design();
		string err = null;
		bool ok = false;
		if (text == null) err = "it isn't there";
		else try { ok = designFromJson(text, ref nd, ref err); } catch (Exception e) { err = e.Message; }
		if (!ok) { w.Toast("Couldn't read " + n + ": " + (err ?? "that isn't a blueprint")); return false; }
		// (the owner's) the career works on real guns only: energy weapons are for the sandbox
		if (NoEnergy && nd.energy.on) { w.Toast(n + " is an energy weapon: those are for the sandbox, not your gun shop."); return false; }
		string vn = blueprintVersionNote(nd);
		Load(w, nd, n, string.IsNullOrEmpty(vn) ? "Opened " + n + ". Undo brings back what you had." : vn);
		return true;
	}
	public static void NewGun(Workshop w) => Load(w, loadPreset("blank"), "", "A new design. Undo brings back what you had (and your last one is still in Open if you saved it).");
	public static void NewEnergy(Workshop w) => Load(w, newEnergyWeapon(), "", "A new energy weapon: sci-fi, so it needs no cartridge, breech or feeding. Shape it however you like; how it shoots is in the Energy tab.");
	public static void NewRailgun(Workshop w) => Load(w, newRailgun(), "", "A new railgun: magnets throw a slug down the rails. More coils and longer rails make it faster; keeping it cool is the hard part (Energy tab).");
	public static bool CanMakeEnergy(Design d) => !d.energy.on && !d.attach.on && d.bodies.Count > 0;
	public static void EnergyFromThis(Workshop w) {
		if (!CanMakeEnergy(w.doc.design)) return;
		Load(w, energyFromGun(w.doc.design), "", "Made into an energy weapon: the same parts, shots along its bore, its magazine the battery. Your gun is unchanged; this is a new blueprint (Energy weapons folder).");
	}
	public static string SaveName(Workshop w) => !string.IsNullOrEmpty(w.doc.fileName) ? w.doc.fileName : Doc.SafeFileName(w.doc.design.name);
	public static bool SaveAs(Workshop w, string name) => w.doc.Save(string.IsNullOrWhiteSpace(name) ? null : name);

	// in the browser: a file renamed, copied or deleted (in its own folder)
	public static string Rename(Workshop w, string dir, string from, string to) {   // null when done, else why not
		string nn = Doc.SafeFileName(to?.Trim() ?? "");
		if (string.IsNullOrWhiteSpace(to)) return "Give it a name.";
		if (nn != from && files.exists(dir + "/" + nn + ".json")) return "There's already a blueprint called " + nn + ".";
		if (nn == from) return null;
		if (!files.rename(dir + "/" + from + ".json", dir + "/" + nn + ".json")) return "Couldn't rename it.";
		if (w.doc.fileName == from && Doc.DirOf(w.doc.design) == dir) w.doc.fileName = nn;
		return null;
	}
	public static string Duplicate(string dir, string name) {   // the copy's name, or null
		string text = files.read(dir + "/" + name + ".json");
		if (text == null) return null;
		string nn = name + " copy";
		for (int k = 2; files.exists(dir + "/" + nn + ".json"); k++) nn = name + " copy " + k;
		return files.write(dir + "/" + nn + ".json", text) ? nn : null;
	}
	public static bool Delete(Workshop w, string dir, string name) {
		if (!files.remove(dir + "/" + name + ".json")) return false;
		if (w.doc.fileName == name && Doc.DirOf(w.doc.design) == dir) w.doc.fileName = "";
		return true;
	}
}

// ---------------------------------------------------------------- the top bar's buttons and the windows over the view
public sealed class FilesUi : Panel {
	public static FilesUi Current;
	readonly Workshop w;
	readonly Panel pop, popBody;
	public readonly Im popIm = new();
	public string popup = "";                     // the list open under the bar: "saveas", "parts", "new" or ""
	public string saveAsName = "";
	public readonly CartWindow cart;
	public readonly Round3DPanel round;
	static Button saveBtn;

	const string CSS = @"
FilesUi { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; }
.filepop { position: absolute; left: 10px; top: 50px; width: 330px; max-height: 75%; overflow: scroll; padding: 10px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 4px; pointer-events: all; }
.cartwin { position: absolute; left: 132px; top: 104px; width: 470px; max-height: 82%; overflow: scroll; padding: 12px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 6px; pointer-events: all; }
.cwhead { flex-direction: row; align-items: center; gap: 8px; }
.cwtitle { font-size: 18px; font-weight: bold; flex-grow: 1; }
.cartprev { width: 436px; height: 150px; flex-shrink: 0; position: relative; background-size: 100% 100%; border-radius: 4px; }
.cpoal { position: absolute; left: 10px; bottom: 4px; font-size: 12px; color: #c8cdd7; }
.r3panel { position: absolute; right: 12px; top: 56px; bottom: 12px; width: 372px; overflow: scroll; padding: 12px; background-color: #1b1e24; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; pointer-events: all; }
.hidden { display: none; }
";

	public FilesUi(Workshop w) {
		this.w = w;
		Current = this;
		StyleSheet.Parse(CSS);
		round = AddChild(new Round3DPanel(w));
		cart = AddChild(new CartWindow(w));
		pop = AddChild(new Panel(this, "filepop"));
		popBody = pop.AddChild(new Panel(pop, "im"));
		pop.AddClass("hidden");
	}

	// Save, Save as..., Open, Parts, New (fileButtons), and Rounds: into the top bar
	public static void BarButtons(Panel bar, Workshop w, Action open) {
		saveBtn = bar.AddChild(new Button("Save", () => w.doc.Save()));
		bar.AddChild(new Button("Save as...", () => Current?.Toggle("saveas")));
		var ob = bar.AddChild(new Button("Open", () => { Current?.Toggle(""); open(); }));
		ob.Tooltip = "Your saved blueprints and the examples: open, rename or delete them.";
		var pb = bar.AddChild(new Button("Parts", () => Current?.Toggle("parts")));
		pb.Tooltip = "Your parts library: parts and assemblies you saved with Save to my parts.";
		var nb = bar.AddChild(new Button("New", () => Current?.Toggle("new")));
		nb.Tooltip = "Start a new gun on a blank frame, or a new attachment. Undo brings back what you had.";
		var rb = bar.AddChild(new Button("Rounds", () => { Current?.Toggle(""); CartDesign.Open2D(w.doc.design.breech.cart); }));
		rb.Tooltip = "The cartridge designer, on the round this gun fires: change it, save your own, share them.";
	}

	public void Toggle(string which) {
		popup = popup == which ? "" : which;
		if (popup == "saveas") saveAsName = FileOps.SaveName(w);
	}

	public override void Tick() { Frame(); }
	// every frame: the open list, the cartridge designer and the 3D round designer's panel (public: the checks call it)
	public void Frame() {
		if (saveBtn != null) {
			string tip = "Save to your Blueprints folder (Ctrl+S, from anywhere).\nSaving as: " + FileOps.SaveName(w);
			if (saveBtn.Tooltip != tip) saveBtn.Tooltip = tip;
		}
		pop.SetClass("hidden", popup == "");
		if (popup == "") popIm.Clear();
		else {
			popIm.Begin(popBody);
			bool done = false;
			if (popup == "saveas") done = SaveAsList(popIm);
			else if (popup == "parts") done = PartsLibrary.Popup(popIm, w);
			else if (popup == "new") done = NewList(popIm);
			if (popIm.SmallButton("Close")) done = true;
			popIm.End();
			if (done) popup = "";
		}
		cart.Update();
		round.Update();
	}

	bool SaveAsList(Im im) {
		im.Muted("Save as");
		bool go = im.InputDone("###fname", ref saveAsName, null);
		if (im.Button("Save") || go) { FileOps.SaveAs(w, saveAsName); return true; }
		im.Muted("Saved in your Blueprints folder (Settings > Files shows where).");
		return false;
	}
	bool NewList(Im im) {
		if (im.Selectable("A new gun", false)) { FileOps.NewGun(w); return true; }
		if (!FileOps.NoEnergy) {
			if (im.Selectable("A new energy weapon", false, "Plasma, laser bolts, laser beams, scatter guns. Powered by a battery that plugs into its socket,\nor by a power source inside it. Kept in its own Energy weapons folder.")) { FileOps.NewEnergy(w); return true; }
			if (im.Selectable("A new railgun", false, "An energy weapon that throws a real slug very fast: tungsten rails, superconducting magnet coils.")) { FileOps.NewRailgun(w); return true; }
			if (FileOps.CanMakeEnergy(w.doc.design)
				&& im.Selectable("An energy weapon made from this gun", false, "A copy of this gun as an energy weapon (a blaster built on a real gun): it keeps every part as its looks,\nshoots laser bolts along its bore, and its magazine becomes the battery. Change what it shoots in the Energy tab.")) { FileOps.EnergyFromThis(w); return true; }
		}
		if (im.Selectable("A new attachment", false, "Optics, grips, bipods, bayonets, lights, muzzle devices, rail adapters...\nSaved in your Attachments folder, apart from your guns, and fitted to guns' rails and mounts.")) {
			var d = new Design(); d.name = "New attachment"; d.attach.on = true; d.attach.job = "optic";
			FileOps.Load(w, d, "", "A new attachment: draw it with the same tools as a gun. What it is and how it mounts are in the Attachment tab.");
			return true;
		}
		return false;
	}
}

// ---------------------------------------------------------------- the blueprint browser (in the Open screen)
public sealed class BlueprintBrowser : Panel {
	readonly Workshop w;
	readonly Action close;
	readonly Func<bool> shown;
	readonly Panel listP, infoP;
	public readonly Im listIm = new(), infoIm = new();
	public string filter = "", picked = "", pickedDir = "", renameTo = "";
	public bool renaming, deleting;
	float clickAt = -10;
	public sealed class Info { public string name = "", cart = "", held = "", err = ""; public int parts; public bool ok, energy, attach; public double kg, mm; }
	public Info info;
	readonly Dictionary<string, List<string>> lists = new();

	const string CSS = @"
BlueprintBrowser { flex-direction: row; gap: 10px; height: 430px; flex-shrink: 0; }
.bplist { width: 46%; overflow: scroll; padding: 8px; background-color: #14161b; border-radius: 4px; flex-direction: column; }
.bpinfo { flex-grow: 1; overflow: scroll; padding: 8px; background-color: #14161b; border-radius: 4px; flex-direction: column; }
";

	public BlueprintBrowser(Workshop w, Action close, Func<bool> shown = null) {
		this.w = w; this.close = close; this.shown = shown;
		StyleSheet.Parse(CSS);
		listP = AddChild(new Panel(this, "bplist im"));
		infoP = AddChild(new Panel(this, "bpinfo im"));
	}

	public static readonly (string dir, string head, string empty)[] FOLDERS = {
		(Doc.BLUEPRINTS, "Your blueprints", "None saved yet. Save in the top bar keeps your design here."),
		(Doc.ENERGY, "Your energy weapons", "None yet: New > A new energy weapon."),
		(Doc.ATTACHMENTS, "Your attachments", "None yet: New > A new attachment."),
	};
	// the files again (the Open screen shows, or one was renamed, copied or deleted)
	public void Refresh() {
		lists.Clear();
		foreach (var (dir, _, _) in FOLDERS) {
			var names = new List<string>();
			if (files != null) {
				files.makeDirs(dir);
				foreach (var f in files.list(dir, ".json")) names.Add(f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 5) : f);
			}
			names.Sort(StringComparer.OrdinalIgnoreCase);
			lists[dir] = names;
		}
		if (picked != "" && (!lists.TryGetValue(pickedDir, out var l) || !l.Contains(picked))) { picked = ""; info = null; }
	}
	public IReadOnlyList<string> Listed(string dir) => lists.TryGetValue(dir, out var l) ? l : new List<string>();

	// readBlueprint: what's in the file
	public static Info Read(string dir, string name) {
		var i = new Info();
		string text = files?.read(dir + "/" + name + ".json");
		var d = new Design();
		string err = null;
		if (text == null) err = "it isn't there";
		else try { i.ok = designFromJson(text, ref d, ref err); } catch (Exception e) { err = e.Message; }
		if (!i.ok) { i.err = err ?? "that isn't a blueprint"; return i; }
		syncBarrels(d);
		i.name = d.name; i.parts = d.bodies.Count;
		i.cart = d.breech.on ? d.breech.cart.name : "";
		i.held = heldWith(d);
		i.energy = d.energy.on; i.attach = d.attach.on;
		needsTripod(d, out i.kg, out i.mm);
		return i;
	}
	public void Pick(string dir, string name) {
		if (picked == name && pickedDir == dir) return;
		picked = name; pickedDir = dir; renaming = deleting = false;
		info = Read(dir, name);
	}

	public override void Tick() { if (shown == null || shown()) Draw(); }
	public void Draw() {
		if (lists.Count == 0) Refresh();
		listIm.Begin(listP);
		listIm.Input("###bpfilter", ref filter, "Search");
		string f = filter.Trim().ToLowerInvariant();
		foreach (var (dir, head, empty) in FOLDERS) {
			listIm.Heading(head);
			var names = Listed(dir);
			if (dir == Doc.ENERGY && FileOps.NoEnergy) { listIm.Muted("Your gun shop works on real guns only (energy weapons are for the sandbox)."); continue; }
			if (names.Count == 0) listIm.Muted(empty);
			foreach (var n in names) {
				if (f != "" && !n.ToLowerInvariant().Contains(f)) continue;
				bool on = picked == n && pickedDir == dir;
				if (listIm.Selectable(n + "###bp:" + dir + "/" + n, on)) {
					if (on && Time.Now - clickAt < 0.45f) Open();   // (a double-click opens it)
					else Pick(dir, n);
					clickAt = Time.Now;
				}
			}
		}
		listIm.End();

		infoIm.Begin(infoP);
		if (picked == "" || info == null) infoIm.Muted("Pick a blueprint on the left to see it here. Double-click opens it.");
		else {
			infoIm.Heading(picked);
			if (!info.ok) infoIm.Bad("This file can't be read: " + info.err);
			else {
				if (info.name != "" && info.name != picked) infoIm.Muted("Design name: " + info.name);
				infoIm.Muted(sprintf("%d part%s", info.parts, info.parts == 1 ? "" : "s"));
				if (info.parts > 0) infoIm.Muted(sprintf("About %.2f kg, %.0f mm long", info.kg, info.mm));
				if (info.cart != "") infoIm.Muted("Fires " + info.cart);
				if (info.held != "") infoIm.Muted("Held with " + info.held);
			}
			infoIm.BeginDisabled(!info.ok);
			if (infoIm.Button("Open", null, true, true)) Open();
			infoIm.EndDisabled();
			if (!renaming) {
				if (infoIm.Button("Rename", null, false, true)) { renaming = true; renameTo = picked; }
			} else {
				bool go = infoIm.InputDone("###bpren", ref renameTo, null);
				infoIm.BeginRow("bpren");
				if (infoIm.Button("Rename it") || go) {
					string why = FileOps.Rename(w, pickedDir, picked, renameTo);
					if (why != null) w.Toast(why);
					else { string nn = Doc.SafeFileName(renameTo.Trim()); Refresh(); picked = ""; Pick(pickedDir, nn); }
				}
				if (infoIm.Button("Cancel")) renaming = false;
				infoIm.EndRow();
			}
			if (infoIm.Button("Duplicate", "A copy of this blueprint beside it, to change without losing the first.", false, true)) {
				string nn = FileOps.Duplicate(pickedDir, picked);
				if (nn == null) w.Toast("Couldn't copy it.");
				else { w.Toast("Copied to " + nn + "."); Refresh(); picked = ""; Pick(pickedDir, nn); }
			}
			if (!deleting) { if (infoIm.Button("Delete", null, false, true)) deleting = true; }
			else {
				infoIm.Text("Delete " + picked + "?");
				infoIm.Muted("The file is removed from your " + (pickedDir == Doc.BLUEPRINTS ? "Blueprints" : pickedDir) + " folder. This can't be undone.");
				infoIm.BeginRow("bpdel");
				if (infoIm.Button("Delete it")) {
					if (!FileOps.Delete(w, pickedDir, picked)) w.Toast("Couldn't delete it.");
					else { w.Toast("Deleted " + picked + "."); picked = ""; info = null; Refresh(); }
					deleting = false;
				}
				if (infoIm.Button("Keep it")) deleting = false;
				infoIm.EndRow();
			}
		}
		if (infoIm.Button("Open the guns folder", null, false, true)) {
			files?.makeDirs(Doc.BLUEPRINTS);
			string disk = DataFiles.whereOnDisk(Doc.BLUEPRINTS);
			w.Toast("Your guns are in " + (string.IsNullOrEmpty(disk) ? "the Blueprints folder" : disk) + ".");
		}
		infoIm.End();
	}
	void Open() {
		if (picked == "" || info == null || !info.ok) return;
		if (FileOps.OpenFile(w, pickedDir, picked)) close?.Invoke();
	}
}
