// The tools' own panels (panel_build.cpp carveToolPanel, measureToolPanel, meshToolPanel, engraveToolPanel), shown at
// the top of the Part tab while that tool is in hand, the Mount tool's kind, the buttons in the Operation tab that
// pick a point tool (place the breech face, the muzzle, a further chamber's, the striker's tip, draw a magazine's round
// path), the Holes tool's strip beside the rail, the rail's tips, and the rail's More popup (toolbar.cpp RAIL_MORE):
// 3D vertices, Knife, Mirror, Engrave, Rail, Mount.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public static class ToolPanels {
	// ---------------------------------------------------------------- the Part tab's top, while a tool is in hand
	public static void Draw(Workshop w, Im im) {
		if (w.mode != Mode.Build) return;
		if (w.tool == Tool.Holes) Carve(w, im);
		if (w.tool == Tool.Engrave) Engrave(w, im);
		if (w.tool == Tool.Mesh) Mesh(w, im);
		if (w.tool == Tool.Mount) Mount(w, im);
		if (w.tool == Tool.Measure || (w.measureKeep && w.measured)) Measure(w, im);
	}

	static readonly string[] SHAPES = { "circle", "half", "rect", "tri", "cove" };
	static readonly string[] SHAPE_NAMES = { "Circle", "Half", "Rect", "Tri", "Round-over" };
	const string COVE_TIP = "The space between a square's corner and the circle through it (a fillet's opposite).\nPut it on an edge to round the edge over; Turn picks which corner it takes.";

	// The Carve tool's own settings: what the next cut will be.
	static void Carve(Workshop w, Im im) {
		im.Heading("Carve tool");
		im.Muted("Click a part's surface to cut into it, or drag to size the cut. It goes straight in from the face you click: " +
		         "turn the view to cut from the top, the ends or the far side.");
		im.BeginRow("carveshape");
		for (int i = 0; i < SHAPES.Length; i++)
			if (im.Button(SHAPE_NAMES[i] + "##tool" + i, i == 4 ? COVE_TIP : null, w.holeShape == SHAPES[i])) w.holeShape = SHAPES[i];
		im.EndRow();
		const string SIZE_TIP = "Used for a plain click. Dragging sets the size instead.";
		if (w.holeShape == "circle") im.Num("Diameter##tool", ref w.holeSize, 0.5, "%.1f mm", SIZE_TIP);
		else {
			im.Num("Width##tool", ref w.holeSize, 0.5, "%.1f mm", SIZE_TIP);
			im.Num("Height##tool", ref w.holeH, 0.5, "%.1f mm");
		}
		im.Check("Right through##tool", ref w.holeThrough, "Cut all the way through whatever is in the way of this part.");
		if (!w.holeThrough) im.Num("Depth##tool", ref w.holeDepth, 0.5, "%.1f mm", "How deep the cut goes, measured straight in from where you click.");
		w.holeSize = Math.Max(0.2, w.holeSize); w.holeH = Math.Max(0.2, w.holeH); w.holeDepth = Math.Max(0.1, w.holeDepth);
	}

	// the Holes tool's strip beside the rail (Hud.Options): the shape, and through or a usual depth
	public static void HoleOptions(Workshop w, Action<string, Func<bool>, Action> opt) {
		for (int i = 0; i < SHAPES.Length; i++) { string s = SHAPES[i]; opt(SHAPE_NAMES[i], () => w.holeShape == s, () => w.holeShape = s); }
		opt("Right through", () => w.holeThrough, () => w.holeThrough = true);
		opt("4 mm deep", () => !w.holeThrough && w.holeDepth == 4, () => { w.holeThrough = false; w.holeDepth = 4; });
		opt("10 mm deep", () => !w.holeThrough && w.holeDepth == 10, () => { w.holeThrough = false; w.holeDepth = 10; });
	}

	// The Measure tool: the line's numbers, and keeping it shown while you move parts with the other tools
	static void Measure(Workshop w, Im im) {
		im.Heading("Measure");
		if (!w.measured) { im.Muted("Drag between two points to measure them. It snaps to corners and joints."); return; }
		double dx = w.measureB.x - w.measureA.x, dy = w.measureA.y - w.measureB.y, L = Math.Sqrt(dx * dx + dy * dy);
		void Row(string k, double v) => im.Text(sprintf("%-8s %.2f mm   %.3f in   %s", k, v, v / 25.4, FracInch(v)));
		Row("Length", L); Row("Across", dx); Row("Up", dy);
		im.Text(sprintf("%-8s %.1f\u00b0", "Angle", Math.Atan2(dy, dx) * 180 / Math.PI));
		im.BeginRow("measurekeep");
		im.Check("Keep it shown##measure", ref w.measureKeep, "Keep the measuring line on screen when you switch tools,\nso you can move a part and see it line up. (It stays where you drew it.)");
		if (im.SmallButton("Clear##measure")) { w.measured = false; w.measureKeep = false; }
		im.EndRow();
	}
	// the nearest 32nd of an inch, as a fraction ("1 3/8\"", "~5/16\"")
	public static string FracInch(double mm) {
		double inch = Math.Abs(mm) / 25.4;
		long n = (long)Math.Round(inch * 32);
		long whole = n / 32, r = n % 32, den = 32;
		while (r > 0 && r % 2 == 0) { r /= 2; den /= 2; }
		string s = Math.Abs(inch * 32 - n) > 0.01 ? "~" : "";
		if (mm < 0 && n != 0) s += "-";
		if (r == 0) return s + whole + "\"";
		return whole > 0 ? s + whole + " " + r + "/" + den + "\"" : s + r + "/" + den + "\"";
	}

	// The 3D vertices tool: make the selected part a free 3D mesh, add rings of corners round it, and change the picked
	// corners (scale, move, push a face out, remove)
	static int ringAxis = 2;
	static double ringWhere = 0.5;
	static double scX = 100, scY = 100, scZ = 100, mvX, mvY, mvZ;
	static void Mesh(Workshop w, Im im) {
		var D = w.doc.design;
		im.Heading("3D vertices");
		if (!(w.sel >= 0 && w.sel < D.bodies.Count)) { im.Muted("Click a part to shape it as a free 3D mesh."); return; }
		var b = D.bodies[w.sel];
		if (!meshShaped(b)) {
			im.Muted("This part is an outline pushed through its thickness. Make it a 3D mesh and every corner can go anywhere in 3D: cave its sides in, bulge them out, taper it, or pull faces out in any direction. Its shape stays as it is now.");
			if (b.round || carve.tilted(b)) { im.Muted("Turned and leaned parts can't be made meshes yet."); return; }
			if (im.Button("Make a 3D mesh (G)", null, false, true)) w.MeshMakeFromSelected();
			return;
		}
		var sel = w.meshSel;
		var m = b.mesh;
		im.Text(sprintf("%d corners, %d faces", m.v.Count, m.f.Count));
		var faces = w.meshFaces;
		if (sel.Count == 0) im.Muted("Click a corner to pick it (Shift: more), or a face (Shift: more faces). Drag to move them. Ctrl+A picks every corner.");
		else if (faces.Count > 0) im.Text(sprintf("%d face%s picked (%d corners)", faces.Count, faces.Count == 1 ? "" : "s", sel.Count));
		else im.Text(sprintf("%d corner%s picked", sel.Count, sel.Count == 1 ? "" : "s"));

		im.Heading("Add a ring of corners");
		im.Muted("Cuts round the whole part, adding a corner wherever the cut crosses an edge, and picks the new ring. Then make it smaller to cave the sides in, or bigger to bulge them out.");
		im.BeginRow("ringaxis");
		if (im.Button("Through its thickness##ra2", null, ringAxis == 2)) ringAxis = 2;
		if (im.Button("Front to back##ra0", null, ringAxis == 0)) ringAxis = 0;
		if (im.Button("Top to bottom##ra1", null, ringAxis == 1)) ringAxis = 1;
		im.EndRow();
		double lo = 1e18, hi = -1e18;
		foreach (var p in m.v) { double c = ringAxis == 0 ? p.x : ringAxis == 1 ? p.y : p.z; lo = Math.Min(lo, c); hi = Math.Max(hi, c); }
		im.Num("Where##ring", ref ringWhere, 0.05, "%.2f", "How far along: 0.5 is the middle.", 0.02, 0.98);
		if (im.Button("Add the ring", null, false, true)) w.MeshAddRing(ringAxis, lo + (hi - lo) * ringWhere);

		im.Heading("Picked corners");
		im.BeginDisabled(sel.Count == 0);
		{   // smaller or bigger across the picked corners' own flat (a ring round the part shrinks toward its middle)
			double[] mn = { 1e18, 1e18, 1e18 }, mx = { -1e18, -1e18, -1e18 }, e = { 0, 0, 0 };
			foreach (int v in sel) { if (v < 0 || v >= m.v.Count) continue; var p = m.v[v]; double[] c = { p.x, p.y, p.z }; for (int k = 0; k < 3; k++) { mn[k] = Math.Min(mn[k], c[k]); mx[k] = Math.Max(mx[k], c[k]); } }
			for (int k = 0; k < 3; k++) e[k] = sel.Count == 0 ? 0 : mx[k] - mn[k];
			int flat = e[0] <= e[1] && e[0] <= e[2] ? 0 : e[1] <= e[2] ? 1 : 2;
			void Across(double f) => w.MeshScalePicked(flat == 0 ? 1 : f, flat == 1 ? 1 : f, flat == 2 ? 1 : f);
			const string SB = "10% at a time, toward or away from their middle, keeping to their own flat\n(a ring through the thickness shrinks round the part: the sides cave in).";
			im.BeginRow("smallbig");
			if (im.Button("Smaller", SB)) Across(0.9);
			if (im.Button("Bigger", SB)) Across(1 / 0.9);
			im.EndRow();
			im.Muted("Scale % (front to back, top to bottom, in depth)");
			im.BeginRow("meshscale");
			im.Cell("X##msx", ref scX, 0.5, "%.0f", null, 1, 1000);
			im.Cell("Y##msy", ref scY, 0.5, "%.0f", null, 1, 1000);
			im.Cell("Z##msz", ref scZ, 0.5, "%.0f", null, 1, 1000);
			if (im.Button("Apply##meshscale", "Front to back, top to bottom, and in depth, about their middle.")) { w.MeshScalePicked(scX / 100, scY / 100, scZ / 100); scX = scY = scZ = 100; }
			im.EndRow();
			im.Muted("Move mm (forward, up, toward you)");
			im.BeginRow("meshmove");
			im.Cell("X##mmx", ref mvX, 0.1, "%.1f", null, -500, 500);
			im.Cell("Y##mmy", ref mvY, 0.1, "%.1f", null, -500, 500);
			im.Cell("Z##mmz", ref mvZ, 0.1, "%.1f", null, -500, 500);
			if (im.Button("Apply##meshmove", "Forward, up, and toward you.")) { w.MeshMovePicked(mvX, -mvY, mvZ); mvX = mvY = mvZ = 0; }
			im.EndRow();
			im.BeginRow("meshjoin");
			im.BeginDisabled(sel.Count < 2);
			if (im.Button("Join into one (M)", "The picked corners become a single corner, half way between them.\nThe faces round them close up (a face left with fewer than three corners goes).")) w.MeshJoinPicked();
			im.EndDisabled();
			im.BeginDisabled(sel.Count != 2);
			if (im.Button("Connect (J)", "Two picked corners on the same face: a new edge between them splits the face in two,\nso you can fold or shape each half on its own.")) w.MeshConnectPicked();
			im.EndDisabled();
			im.EndRow();
			if (im.Button("Remove them (Delete)", "The faces round them close up.", false, true)) w.MeshRemovePicked();
		}
		im.EndDisabled();
		im.Heading("Picked faces");
		im.BeginDisabled(faces.Count == 0);
		im.Num("Push out by##extrudeby", ref w.meshExtrude, 0.1, "%.1f mm", null, -200, 200);
		if (im.Button((faces.Count > 1 ? "Push them out (E)" : "Push the face out (E)") + "###meshpush",
		              "Pushes the picked faces out this far, all together: faces next to each other stay joined,\nwith new side faces only round the outside. Shift-click faces to pick more. Drag them on from there.", false, true)) w.MeshExtrudePicked();
		im.EndDisabled();
		if (im.SmallButton("Back to a flat part", "Drop the mesh: the part becomes an outline again, its biggest cross-section,\npushed straight through its thickness.")) w.MeshFlatten();
	}

	// The engraving pen: draw, write or erase; the line, the letters and what shows in the cut
	static readonly string[] INK_NAMES = { "Bright (bare metal)", "Dark", "Gold inlay", "White fill", "Red fill" };
	static readonly string[] INK_HEX = { "#dcd8d0", "#161616", "#d4a640", "#f2f2ee", "#b83228" };
	static void Engrave(Workshop w, Im im) {
		im.Heading("Engraving pen");
		im.Muted("Click a part to pick it, then draw on it, or write on it. Any face, from any side: turn the view to engrave the top or the far side. Engravings are looks only.");
		im.BeginRow("engmode");
		string[] modes = { "Draw", "Text", "Erase" };
		for (int k = 0; k < 3; k++) if (im.Button(modes[k] + "##emode", null, w.engraveMode == k)) w.engraveMode = k;
		im.EndRow();
		if (w.engraveMode == 1) {
			im.Input("Text##etext", ref w.engraveText, null, "Capitals, figures and the usual signs (. , - / : # and more). Small letters are written as capitals.");
			im.Num("Letter height", ref w.engraveSize, 0.5, "%.1f mm", "How tall the capitals are.");
			im.Num("Turn##eturn", ref w.engraveTurn, 5, "%.0f\u00b0", "Turns the text on the surface. 0 reads along the gun.");
			w.engraveSize = clamp(w.engraveSize, 0.5, 100.0);
		}
		if (w.engraveMode != 2) {
			im.Num("Line width", ref w.engraveWidth, 0.1, "%.1f mm", "How wide the pen cuts.");
			w.engraveWidth = clamp(w.engraveWidth, 0.1, 5.0);
			int ci = Array.IndexOf(INK_HEX, w.engraveColor);
			var names = new List<string>(INK_NAMES);
			if (ci < 0) { names.Add("Your own"); ci = names.Count - 1; }
			if (im.Combo("Colour##ecol", ref ci, names, "What shows in the cut: bare metal, a dark fill, gold inlay or a white fill.") && ci < INK_HEX.Length) w.engraveColor = INK_HEX[ci];
			string hex = w.engraveColor;
			if (im.Color("Your own##ecolpick", ref hex)) w.engraveColor = hex;
		}
		var D = w.doc.design;
		if (w.sel >= 0 && w.sel < D.bodies.Count) {
			var b = D.bodies[w.sel];
			im.Muted(sprintf("%d engraving%s on this part.", b.marks.Count, b.marks.Count == 1 ? "" : "s"));
			if (b.marks.Count > 0 && im.Button("Clear this part's engravings", null, false, true)) {
				b.marks.Clear();
				w.doc.nextLabel = "Cleared " + w.PartName(w.sel) + "'s engravings";
				w.doc.Commit(w.sel);
			}
		}
	}

	// The Mount tool: what kind of point the next click puts down (a picked point's own kind is in its part's section)
	static void Mount(Workshop w, Im im) {
		im.Heading("Attachment point");
		im.Muted("Click a part's surface to put an attachment point there. Attachments made for the same kind fit it.");
		var kinds = new List<(string value, string text)>();
		foreach (var t in mounts.commonMountTypes()) kinds.Add((t, t));
		im.Combo("Kind##mountkind", ref PartPanel.mountType, kinds, "Attachments fit points of the same kind. Pick a common one or type your own\n(a maker's own mount, say): the attachment designer will offer the same names.");
		im.Input("Your own##mountown", ref PartPanel.mountType, "A kind of your own");
	}

	// ---------------------------------------------------------------- the Operation tab's point buttons
	// "Place breech face" / "Place muzzle": the next click in the side view puts it there (chamber -1: the first)
	public static void PlaceButtons(Im im, Workshop w, int chamber) {
		im.BeginRow("place" + chamber);
		if (im.Button("Place breech face###pf" + chamber, "Click in the view where the cartridge head sits against the breech.", w.tool == Tool.Face && w.chamberEdit == chamber, true)) w.PlaceTool(Tool.Face, chamber);
		if (im.Button("Place muzzle###pm" + chamber, "Click the muzzle in the view.", w.tool == Tool.Muzzle && w.chamberEdit == chamber, true)) w.PlaceTool(Tool.Muzzle, chamber);
		im.EndRow();
	}
	// a magazine's round path, clicked in (the magazine is selected so the path goes on it)
	public static void RoundPathButton(Im im, Workshop w, BodyDef b) {
		if (!im.Button("Draw the round path###drawpath", "Click along the inside of the magazine in the view, starting where rounds are fed from. Enter (or a double-click) finishes.", w.tool == Tool.RoundPath, true)) return;
		int i = w.doc.design.bodyIndex(b.id);
		if (i >= 0) w.SelectPart(i);
		w.draft.Clear();
		w.PlaceTool(Tool.RoundPath);
	}

	// ---------------------------------------------------------------- the rail
	static readonly Dictionary<Tool, string> RAIL_TIPS = new() {
		{ Tool.Outline, "Click corners to draw any outline (trace a reference picture). Click the first\ncorner again, or press Enter, to close it." },
		{ Tool.Measure, "Drag between two points to measure: the length, how far across and up, and the angle.\nSnaps to corners and joints. The line stays until you measure again;\ntick Keep it shown (right) to see it while you move parts." },
		{ Tool.Holes, "Cut a hole, slot or pocket into a part from any side: circles, half circles,\nrectangles and triangles, to any depth." },
	};
	public static void RailTips(List<(Tool t, Button b)> btns) {
		foreach (var (t, b) in btns) if (RAIL_TIPS.TryGetValue(t, out var tip)) b.Tooltip = tip;
	}
	public static readonly (Tool t, string label, string tip)[] MORE = {
		(Tool.Mesh, "3D vertices", "Shape a part freely in 3D (G with a part selected): drag any corner anywhere, pick faces\n(Shift: more) and push them out together (E), join corners (M), connect them (J),\nadd rings of corners round it to cave its sides in or bulge them out."),
		(Tool.Knife, "Knife", "Drag a line across parts to cut them into separate pieces."),
		(Tool.Mirror, "Mirror", "Drag a line to make a mirrored copy of the selected part.\nIt stays a live mirror: change either one and the other follows."),
		(Tool.Engrave, "Engrave", "An engraving pen: draw designs or write text on any face of a part,\nlike roll marks, serial numbers or scrollwork. Looks only."),
		(Tool.Rail, "Rail", "A Picatinny rail: drag along the top of a part, as long as you want it.\nSlotted to the standard (10 mm apart) and welded to the part; attachments clamp on anywhere.\nIt makes a handy ruler too."),
		(Tool.Mount, "Mount", "An attachment point: click a part's surface to put one there, of a kind you name\n(bayonet lug, side rail, muzzle thread, your own). Attachments fit points of the same kind."),
	};
}

// The rail's More button (toolbar.cpp): it shows the tool in hand when that's one of the rest, and opens a list of them
public sealed class MoreTools : Panel {
	readonly Workshop w;
	readonly Button btn;
	readonly Panel pop;
	readonly List<(Tool t, Button b)> items = new();
	public bool open;
	const string CSS = @"
MoreTools { flex-direction: column; position: relative; }
MoreTools .morepop { position: absolute; left: 104px; top: -60px; width: 150px; padding: 6px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; flex-direction: column; gap: 3px; pointer-events: all; }
MoreTools .cap { color: #7d8594; font-size: 11px; margin-bottom: 2px; }
MoreTools .hidden { display: none; }
";
	public MoreTools(Workshop w) {
		this.w = w;
		StyleSheet.Parse(CSS);
		btn = AddChild(new Button("More", () => open = !open));
		btn.Tooltip = "More tools: 3D vertices, knife, mirror, engraving, rails, mounts";
		pop = AddChild(new Panel(this, "morepop"));
		pop.AddChild(new Label("More tools", "cap"));
		foreach (var (t, label, tip) in ToolPanels.MORE) {
			var tt = t;
			var b = pop.AddChild(new Button(label, () => Pick(tt)));
			b.Tooltip = tip;
			items.Add((t, b));
		}
	}
	public void Pick(Tool t) { w.SetTool(t); open = false; }
	public override void Tick() {
		base.Tick();
		string cur = null;
		foreach (var (t, label, _) in ToolPanels.MORE) if (w.tool == t) cur = label;
		string text = cur ?? "More";
		if (btn.Text != text) btn.Text = text;
		btn.SetClass("on", cur != null);
		foreach (var (t, b) in items) b.SetClass("on", w.tool == t);
		pop.SetClass("hidden", !open || w.mode != Mode.Build);
	}
}
