// The Look tab (panel_build.cpp lookTab): the selected part's colour, material, finish picture, rust and grime,
// surface (see-through, smooth shading) and glow; with nothing picked, buttons for the whole gun.
using Sandbox;

namespace PolyGun;

// a tab of settings: edits shown live while a number is dragged, one undo step when it's let go
public abstract class PanelTab {
	protected readonly Workshop w;
	protected bool edited;
	bool pending;
	protected PanelTab(Workshop w) { this.w = w; }
	protected Design D => w.doc.design;
	public void Draw(Im im) {
		edited = false;
		Body(im);
		if (edited) { if (im.dragging) { w.doc.Touch(); pending = true; } else Commit(); }
		else if (pending && !im.dragging) Commit();
	}
	protected abstract void Body(Im im);
	protected void Commit() { w.doc.Commit(w.sel); edited = false; pending = false; }
	protected bool Picked => w.sel >= 0 && w.sel < D.bodies.Count;
}

public sealed class LookPanel : PanelTab {
	public LookPanel(Workshop w) : base(w) { }
	static int finishGroup = -1;       // the finish picker's open group (-1: the one the part's finish or material suggests)
	static int finishFor = -1;
	static readonly string[] GROUPS = { "Metal", "Wood", "Polymer", "Rubber", "Yours" };

	protected override void Body(Im im) {
		if (!Picked) { Nothing(im); return; }
		var b = D.bodies[w.sel];
		var piece = weldedWith(D, w.sel);
		var mt = materialOf(b.material);
		im.Heading(string.IsNullOrEmpty(b.name) ? "This part" : b.name);
		if (piece.Count > 1) im.Muted(sprintf("One of a welded piece of %d parts: the buttons marked Whole piece do them all.", piece.Count));

		if (im.Section("Colour")) {
			string col = string.IsNullOrEmpty(b.color) ? "#8a8d93" : b.color;
			if (im.Color("Colour", ref col, "The part's paint. A finish picture is tinted by it.")) { b.color = col; edited = true; }
			im.BeginRow("usual");
			if (im.Button("As " + mt.name + " looks##usual", "Its material's usual colour.")) { b.color = mt.color; edited = true; }
			if (piece.Count > 1 && im.Button("Paint the whole piece this colour")) { foreach (int k in piece) D.bodies[k].color = b.color; edited = true; }
			im.EndRow();
		}

		if (im.Section("Material")) {
			var ids = new List<(string value, string text)>();
			foreach (var m in materials()) {
				if (m.space && !D.energy.on && m.id != mt.id) continue;   // (space-age materials: for energy weapons)
				ids.Add((m.id, m.name));
			}
			string cur = string.IsNullOrEmpty(b.material) ? "steel" : b.material;
			if (im.Combo("Made of", ref cur, ids, "What the part is made of. It sets how heavy the part is (and so how the gun kicks and how fast its parts move),\n" +
			                                     "how it slides against other parts, and what it costs to make in career mode.")) {
				b.material = cur == "steel" ? "" : cur; edited = true;
				if ((cur == "glass" || cur == "clear") && b.opacity > 0.99) { b.opacity = cur == "glass" ? 0.25 : 0.4; b.color = materialOf(cur).color; b.texture = ""; }   // (clear things look clear)
				mt = materialOf(b.material);
			}
			im.Muted(sprintf("%.2f g/cm3, %s against steel.", mt.density, Slides(mt.friction)));
			if (piece.Count > 1 && im.Button(sprintf("Make the whole piece %s (%d parts)", mt.name, piece.Count), null, false, true)) {
				foreach (int k in piece) D.bodies[k].material = b.material;
				edited = true;
				w.Toast("The whole piece is " + mt.name + " now.");
			}
		}

		if (im.Section("Finish")) {
			string was = b.texture ?? "";
			string file = was;
			if (FinishTiles(im, ref file, b, mt)) {
				b.texture = file; edited = true;
				foreach (var f in Looks.FINISHES) if ("builtin:" + f.id == file && file != was) {
					b.texScale = f.scale;
					string oc = ownFinishColour(file);   // (tinted like the others; picked, the part takes its usual colour)
					if (!string.IsNullOrEmpty(oc)) b.color = oc;
					else if (file == "builtin:black_polymer") { b.color = "#ffffff"; w.Toast("The part's colour is set to white so the finish shows true. Pick a colour to tint it."); }
					else if (b.color == "#ffffff") b.color = mt.color;   // (a grey grain on a white part: the material's own colour)
				}
			}
			if (!string.IsNullOrEmpty(b.texture)) {
				if (im.Num("Picture size", ref b.texScale, 5, "%.0f mm", "How big one copy of the picture is before it repeats.", 1, 5000)) edited = true;
				im.BeginRow("angle");
				if (im.Num("Picture angle", ref b.texAngle, 5, "%.0f\u00B0", "Turns the picture on the part: the grain or pattern along the part, across it, or at any angle.", -180, 180)) edited = true;
				if (im.SmallButton("0##ta0", "Back as it was")) { b.texAngle = 0; edited = true; }
				if (im.SmallButton("90##ta90", "A quarter turn")) { b.texAngle = Math.IEEERemainder(b.texAngle + 90, 360.0); edited = true; }
				im.EndRow();
				double r = b.bump * 100;
				if (im.Num("Relief", ref r, 5, r < 0.5 ? "Flat" : "%.0f%%", "How deep the finish's grain, stippling or machining looks: the light catches its ridges and hollows.\n" +
				                                                         "0: flat, like a printed picture. Looks only. (The original game shows it; here the picture is drawn flat for now.)", 0, 100)) { b.bump = clamp(r / 100, 0.0, 1.0); edited = true; }
				if (piece.Count > 1 && im.Button("The whole piece this finish", null, false, true)) {
					foreach (int k in piece) { var q = D.bodies[k]; q.texture = b.texture; q.texScale = b.texScale; q.texAngle = b.texAngle; q.bump = b.bump; }
					edited = true;
				}
			}
		}

		if (im.Section("Rust and grime", b.wear > 0)) {
			string[] HOW = {
				"Steel rusts: brown blotches, pits, scratches through to bare metal. Rust also makes it grip harder.",
				"Copper and its alloys darken and go green. A little grippier.",
				"Aluminum and titanium go dull with a white bloom, and scratch.",
				"Wood gets scratched, dented, pitted and split along the grain.",
				"Plastics fade, scratch white, pit and craze with cracks.",
				"Glass gets grimy and scratched." };
			double pct = b.wear * 100;
			if (im.Num("How worn", ref pct, 5, pct < 0.5 ? "Clean" : "%.0f%%", "A neglected gun, a customer's gun in for cleaning, or just a style.\n(Here a worn part goes dull and rough; the rust and scratch pictures are the original game's for now.)", 0, 100)) {
				b.wear = clamp(Math.Round(pct / 5) * 0.05, 0.0, 1.0); edited = true;
			}
			im.Muted(HOW[wearKind(b.material)]);
			im.BeginRow("wear");
			im.BeginDisabled(piece.Count < 2);
			if (im.Button("Whole piece##wrp")) { foreach (int k in piece) D.bodies[k].wear = b.wear; edited = true; }
			im.EndDisabled();
			if (im.Button(D.attach.on ? "All of it##wrg" : "Whole gun##wrg", D.attach.on ? "Every part of the attachment as worn as this one" : "Every part of the gun as worn as this one")) { foreach (var q in D.bodies) q.wear = b.wear; edited = true; }
			if (im.Button(D.attach.on ? "Clean it all##wrc" : "Clean gun##wrc", "Take the rust and grime off every part")) {
				int n = 0;
				foreach (var q in D.bodies) if (q.wear > 0) { q.wear = 0; n++; }
				if (n > 0) { edited = true; w.Toast("Cleaned: " + n + " parts like new."); }
			}
			im.EndRow();
		}

		if (im.Section("Surface", b.opacity < 1 || b.shade > 0)) {
			double pct = b.opacity * 100;
			if (im.Num("Opacity", ref pct, 5, "%.0f%%", "How solid it looks. Lower it for glass, a see-through magazine, a window: what's behind and inside shows through.\n" +
			                                          "Looks only: it doesn't change how it moves or collides.", 5, 100)) { b.opacity = clamp(pct / 100, 0.05, 1.0); edited = true; }
			bool on = b.shade > 0;
			if (im.Check("Smooth shading", ref on, "Lights the part as a smooth surface where its faces meet at a gentle angle,\nso curves and 3D-shaped parts look round instead of faceted. Corners sharper than\n" +
			                                       "the angle below stay crisp. Looks only.")) { b.shade = on ? 40 : 0; edited = true; }
			if (b.shade > 0 && im.Num("Corners sharper than", ref b.shade, 5, "%.0f\u00B0", "Faces meeting at more than this angle keep a crisp edge between them.", 5, 90)) edited = true;
			im.BeginRow("smooth");
			if (im.Button("Smooth the whole piece##shp")) { foreach (int k in piece) D.bodies[k].shade = b.shade > 0 ? b.shade : 40; edited = true; }
			if (im.Button("Smooth every part##sha")) { double v = b.shade > 0 ? b.shade : 40; foreach (var q in D.bodies) q.shade = v; edited = true; }
			im.EndRow();
		}

		if (!b.magazine && im.Section("Glow", b.glows)) {
			if (im.Check("It glows", ref b.glows, "Tritium, glow paint: it shines by itself in its own colour, day or night: tritium sight dots, glow paint, lit strips.\n" +
			                                     "It also casts a little light round it in the dark (on the original game's range).")) edited = true;
			if (b.glows) {
				string hex = RgbaHex(b.glowColor);
				if (im.Color("Glow colour", ref hex)) { b.glowColor = HexRgba(hex); edited = true; }
				im.BeginRow("kinds");
				foreach (var (name, c) in new[] { ("Tritium green", 0x46FF6EFFu), ("Yellow-green", 0xC8FF3CFFu), ("Orange", 0xFF8C28FFu), ("Ice blue", 0x5AC8FFFFu), ("Red", 0xFF3C3CFFu) })
					if (im.Button(name + "##gk", null, b.glowColor == c)) { b.glowColor = c; edited = true; }
				im.EndRow();
				double lt = b.glowLight * 100;
				if (im.Num("Light it gives", ref lt, 5, "%.0f%%", "How much it lights what's round it in the dark. 0: it only glows itself.", 0, 100)) { b.glowLight = lt / 100; edited = true; }
			}
		}
	}

	void Nothing(Im im) {
		im.Heading("Nothing selected");
		im.Muted("Click a part to choose its colour, material, finish, wear and glow.");
		bool anyWorn = false;
		foreach (var q in D.bodies) anyWorn |= q.wear > 0;
		string what = D.attach.on ? "attachment" : "gun";
		if (im.Section(D.attach.on ? "The whole attachment" : "The whole gun")) {
			if (im.Button("Smooth shading on every part", null, false, true)) { foreach (var q in D.bodies) if (q.shade <= 0) q.shade = 40; edited = true; }
			im.BeginDisabled(!anyWorn);
			if (im.Button("Clean the " + what + " (no rust or grime)", null, false, true)) { foreach (var q in D.bodies) q.wear = 0; edited = true; w.Toast("Cleaned: every part like new."); }
			im.EndDisabled();
		}
	}

	static string Slides(double f) => f > 1.5 ? "grips" : f > 1.05 ? "rubs a little harder" : f < 0.95 ? "slides easily" : "slides as steel does";

	// common.cpp finishTiles: a tab per group (opening on the finish it has, else its material's), the plain colour first
	bool FinishTiles(Im im, ref string file, BodyDef b, MaterialInfo mt) {
		bool ch = false;
		if (finishFor != w.sel) { finishFor = w.sel; finishGroup = -1; }
		if (finishGroup < 0) {
			int wk = wearKind(b.material);
			string g = wk <= 2 ? "Metal" : wk == 3 ? "Wood" : b.material == "rubber" ? "Rubber" : "Polymer";
			foreach (var f in Looks.FINISHES) if ("builtin:" + f.id == file) g = f.group;
			if (!string.IsNullOrEmpty(file) && !file.StartsWith("builtin:", StringComparison.Ordinal)) g = "Yours";
			finishGroup = Array.IndexOf(GROUPS, g);
		}
		im.Accent(string.IsNullOrEmpty(file) ? "Plain: just the colour" : Looks.FinishName(file));
		im.Tabs("fingroups", GROUPS, ref finishGroup);
		Color tint = Models.Hex(b.color, Color.White);
		var tiles = new List<(string file, string name, string label)> { ("", "Plain: just the colour", "Plain") };
		if (finishGroup < 4) {
			foreach (var f in Looks.FINISHES) if (f.group == GROUPS[finishGroup]) tiles.Add(("builtin:" + f.id, f.name, ShortName(f.name)));
		} else {
			foreach (var f in files.list(Looks.TEXTURES, "")) {
				string low = f.ToLowerInvariant();
				if (low.EndsWith(".png") || low.EndsWith(".jpg") || low.EndsWith(".jpeg")) tiles.Add((f, f, ShortName(f.Substring(0, f.LastIndexOf('.')))));
			}
		}
		im.BeginPictures("fin" + finishGroup);
		foreach (var t in tiles) {
			Color tc = tint;
			if (!string.IsNullOrEmpty(t.file)) {
				string oc = ownFinishColour(t.file);
				if (!string.IsNullOrEmpty(oc) && b.color == "#ffffff") tc = Models.Hex(oc, tint);
				if (t.file == "builtin:black_polymer") tc = Color.White;   // (a coloured picture: shown as it is)
			}
			if (im.PictureTile(t.label + "##" + t.file, Looks.Picture(t.file), tc, t.file == file, t.name) && t.file != file) { file = t.file; ch = true; }
		}
		im.EndPictures();
		if (finishGroup == 4 && tiles.Count == 1)
			im.Muted("Your own pictures go in the Textures folder in this game's data folder (copy them over from the original game's User\\Textures).");
		return ch;
	}
	static string ShortName(string n) {
		int c = n.IndexOf(": ", StringComparison.Ordinal); if (c >= 0) n = n.Substring(c + 2);
		int b = n.IndexOf(" (", StringComparison.Ordinal); if (b >= 0) n = n.Substring(0, b);
		int sl = n.IndexOf(" / ", StringComparison.Ordinal); if (sl >= 0) n = n.Substring(0, sl);
		int g = n.IndexOf(" grain", StringComparison.Ordinal); if (g > 0) n = n.Substring(0, g);
		if (n == "Brushed metal") n = "Brushed";
		if (n == "Stained wood") n = "Stained";
		if (n == "Black polymer") n = "Black";
		if (n == "quartersawn") n = "Quarter";
		if (n.Length > 0) n = char.ToUpperInvariant(n[0]) + n.Substring(1);
		return n;
	}
	static string RgbaHex(uint c) => sprintf("#%02x%02x%02x", (int)(c >> 24), (int)((c >> 16) & 255), (int)((c >> 8) & 255));
	static uint HexRgba(string h) {
		var c = Models.Hex(h, Color.White);
		return ((uint)(c.r * 255 + 0.5f) << 24) | ((uint)(c.g * 255 + 0.5f) << 16) | ((uint)(c.b * 255 + 0.5f) << 8) | 255u;
	}
}
