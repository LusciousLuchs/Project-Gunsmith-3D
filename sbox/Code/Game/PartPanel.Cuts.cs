// The selected part's rail, attachment points and cuts (panel_build.cpp railSection, mountsSection, carvesSection): a
// Picatinny rail's face and length; each attachment point's kind, turn and place; each cut's name, shape, size, depth,
// aim and place, and copies of it (Duplicate, each a step on, and mirrored X, Y or Z across the part).
using Sandbox;

namespace PolyGun;

public sealed partial class PartPanel {
	// (the original keeps these in App: A.selCarve, A.selMount, A.mountType, A.dupCount, A.dupStep)
	public static int selCarve = -1, selMount = -1;    // the cut and attachment point picked in the lists (of the part cutsFor)
	static string cutsFor = "";
	public static string mountType = "Bayonet lug";      // the kind the Mount tool puts down next (the last one typed or picked)
	static int dupCount = 1;
	static readonly double[] dupStep = { 0, 0, 0 };

	static string ShapeName(string s) => s == "half" ? "Half circle" : s == "rect" ? "Rectangle" : s == "tri" ? "Triangle" : s == "cove" ? "Round-over" : "Circle";

	void cutsSections(Im im, BodyDef b) {
		if (b.id != cutsFor) { cutsFor = b.id; selCarve = -1; selMount = -1; }   // (another part: nothing picked in its lists)
		railSection(im, b);
		if (all || b.mounts.Count > 0) mountsSection(im, b);
		if (all || b.carves.Count > 0 || w.tool == Tool.Holes) carvesSection(im, b);
	}

	// ---------------------------------------------------------------- a Picatinny rail
	void railSection(Im im, BodyDef b) {
		if (!b.rail.on || !im.Section("Picatinny rail", true)) return;
		double L = hypot(b.rail.b.x - b.rail.a.x, b.rail.b.y - b.rail.a.y);
		im.Muted(sprintf("%s long, %d slots (MIL-STD-1913: 10.01 mm apart, 21.2 mm wide).", Mm(L), mounts.railSlots(b).Count));
		int f = b.rail.face;
		if (im.Combo("Faces##railface", ref f, new[] { "On top", "Underneath", "On the right side", "On the left side" }, "Which way attachments on it point. On a side, the rail lies flat against the part it's welded to.") && f != b.rail.face) {
			int bi = D.bodyIndex(b.rail.@base);
			double z = bi >= 0 ? mounts.sideRailZ(D.bodies[bi], f) : b.z;
			if ((f <= 1) != (b.rail.face <= 1) && bi < 0) z = b.z;
			b.rail.face = f; b.z = z;
			mounts.regenRail(b);
			edited = true;
		}
		double len = L;
		if (im.Num("Length##rail", ref len, 1, "%.1f mm", "Longer or shorter, from where it starts: the slots are cut again to match.", 10) && len >= 10 && L > 1e-9) {
			b.rail.b = new V2(b.rail.a.x + (b.rail.b.x - b.rail.a.x) * len / L, b.rail.a.y + (b.rail.b.y - b.rail.a.y) * len / L);
			mounts.regenRail(b);
			edited = true;
		}
		im.Muted("Attachments clamp on anywhere along it, slot to slot. It's a real part: it has weight, and it's welded to what it sits on.");
	}

	// ---------------------------------------------------------------- attachment points on this part: their kinds, which way attachments face
	void mountsSection(Im im, BodyDef b) {
		bool mountTool = Enum.TryParse<Tool>("Mount", out var mt) && w.tool == mt;
		if (b.mounts.Count == 0 && !mountTool) return;
		if (!im.Section(b.mounts.Count == 0 ? "Attachment points###mounts" : sprintf("Attachment points (%d)###mounts", b.mounts.Count), true)) return;
		if (b.mounts.Count == 0) { im.Muted("None yet: click this part's surface with the Mount tool."); return; }
		if (selMount >= b.mounts.Count) selMount = -1;
		for (int k = 0; k < b.mounts.Count; k++)
			if (im.Selectable(b.mounts[k].type + "###mt" + k, selMount == k)) selMount = selMount == k ? -1 : k;
		if (selMount < 0) { im.Muted("Click one to change it."); return; }
		var m = b.mounts[selMount];
		bool ch = false;
		string ty = m.type;
		if (im.InputDone("Kind##mtype", ref ty, null, "Attachments fit points of the same kind. Pick a common one or type your own\n(a maker's own mount, say): the attachment designer will offer the same names.") && !string.IsNullOrWhiteSpace(ty)) {
			m.type = ty.Trim(); mountType = m.type; ch = true;
		}
		var types = mounts.commonMountTypes();
		var tnames = new List<string>(types);
		int ti = types.IndexOf(m.type);
		if (ti < 0) { tnames.Add("Common kinds..."); ti = tnames.Count - 1; }
		if (im.Combo("Common kinds##mtypes", ref ti, tnames) && ti < types.Count) { m.type = types[ti]; mountType = m.type; ch = true; }
		ch |= im.Num("Turn##mount", ref m.spin, 5, "%.0f\u00b0", "Which way an attachment on it faces, turned about the point.");
		ch |= im.Num("X##mount", ref m.at.x, 0.5, "%.1f mm", "Along the gun: + toward the muzzle.");
		double y = -m.at.y;
		if (im.Num("Y##mount", ref y, 0.5, "%.1f mm", "+ up.")) { m.at.y = -y; ch = true; }
		ch |= im.Num("Z##mount", ref m.atZ, 0.5, "%.1f mm", "Across, from the part's middle: + toward the gun's right side.");
		if (ch) { b.mounts[selMount] = m; edited = true; }
		if (im.Button("Remove##mount", null, false, true)) { b.mounts.RemoveAt(selMount); selMount = -1; edited = true; }
	}

	// ---------------------------------------------------------------- the part's cuts: pick one to change it
	static readonly string[] CUT_SHAPES = { "circle", "half", "rect", "tri", "cove" };
	static readonly string[] CUT_SHAPE_NAMES = { "Circle", "Half", "Rect", "Tri", "Round-over" };
	void carvesSection(Im im, BodyDef b) {
		bool holes = w.tool == Tool.Holes;
		if (!im.Section(b.carves.Count == 0 ? "Carves###carves" : sprintf("Carves (%d)###carves", b.carves.Count), b.carves.Count > 0 || holes)) return;
		if (b.carves.Count == 0) { im.Muted("None yet. Pick the Carve tool, then click this part's surface to cut a hole, slot or pocket."); return; }
		if (selCarve >= b.carves.Count) selCarve = -1;
		if (b.rollOn || b.magazine)
			im.Warn(b.rollOn ? "This part turns on the bore: for now its cuts only change how it looks. The physics uses the plain outline."
			                 : "On magazines, cuts only change the look for now. The physics uses the plain outline.");
		for (int k = 0; k < b.carves.Count; k++) {
			var c = b.carves[k];
			string t = ShapeName(c.shape) + " " + Mm(c.w);
			if (c.shape != "circle" || c.h != c.w) t += " x " + Mm(c.h);
			t += c.depth > 0 ? ", " + Mm(c.depth) + " deep" : ", right through";
			if (!string.IsNullOrEmpty(c.name)) t = c.name + "   (" + t + ")";
			if (im.Selectable(t + "###cv" + k, selCarve == k)) selCarve = selCarve == k ? -1 : k;
		}
		if (selCarve < 0) { im.Muted("Click one to change it, or pick it in the view. Del removes the selected one."); return; }
		var cv = b.carves[selCarve];
		bool ch = false;
		{   // its name
			string nm = cv.name;
			if (im.InputDone("Name##cutname", ref nm, "Cut " + (selCarve + 1), "Your name for this cut: \"Front serrations\", \"Ejection port\". Shown in the list and in the view.")) { cv.name = nm ?? ""; ch = true; }
		}
		im.BeginRow("cutshape");
		for (int i = 0; i < CUT_SHAPES.Length; i++) {
			if (im.Button(CUT_SHAPE_NAMES[i] + "##cut", i == 4 ? "The space between a square's corner and the circle through it (a fillet's opposite).\n" +
			                                                     "Put it on an edge to round the edge over; Turn picks which corner it takes." : null, cv.shape == CUT_SHAPES[i]) && cv.shape != CUT_SHAPES[i]) {
				cv.shape = CUT_SHAPES[i];
				if (cv.shape == "circle") cv.h = cv.w;
				ch = true;
			}
		}
		im.EndRow();
		if (cv.shape == "circle" && cv.h == cv.w) { if (im.Num("Diameter##cut", ref cv.w, 0.5, "%.1f mm", null, 0.2)) { cv.h = cv.w; ch = true; } }
		else {
			ch |= im.Num("Width##cut", ref cv.w, 0.5, "%.1f mm", null, 0.2);
			ch |= im.Num("Height##cut", ref cv.h, 0.5, "%.1f mm", null, 0.2);
		}
		bool through = cv.depth <= 0;
		if (im.Check("Right through##cut", ref through, "Cut all the way through the part.")) { cv.depth = through ? 0 : 4; ch = true; }
		if (!through) ch |= im.Num("Depth##cut", ref cv.depth, 0.5, "%.1f mm", "How deep it goes, straight in from where it starts.", 0);
		// aim: which way it goes in. 0, 0 is straight into the near side.
		double L = Math.Sqrt(cv.dx * cv.dx + cv.dy * cv.dy + cv.dz * cv.dz);
		double ddx = cv.dx, ddy = cv.dy, ddz = cv.dz;
		if (L < 1e-9) { ddx = 0; ddy = 0; ddz = -1; L = 1; }
		double tilt = Math.Asin(clamp(ddy / L, -1.0, 1.0)) * 180 / Math.PI, turn = Math.Atan2(ddx / L, -ddz / L) * 180 / Math.PI;
		if (Math.Abs(Math.Abs(tilt) - 90) < 1e-6) turn = 0;
		bool aim = im.Num("Turn##cut", ref turn, 5, "%.1f\u00b0", "Which way it points, seen from above: 0 cuts into the near side, 180 into the far side,\n" +
		                                                          "90 from the back toward the muzzle, -90 from the muzzle end backward.");
		aim |= im.Num("Tilt##cut", ref tilt, 5, "%.1f\u00b0", "Up or down: 90 cuts straight down from the top, -90 straight up from below.");
		if (aim) {
			tilt = clamp(tilt, -90.0, 90.0);
			double tr = turn * Math.PI / 180, pr = tilt * Math.PI / 180;
			cv.dx = Math.Cos(pr) * Math.Sin(tr); cv.dy = Math.Sin(pr); cv.dz = -Math.Cos(pr) * Math.Cos(tr);
			ch = true;
		}
		ch |= im.Num("Spin##cut", ref cv.spin, 5, "%.1f\u00b0", "Turns the shape about the way it goes in.");
		if (im.Section("Position (X, Y, Z)###cutpos", true)) {   // where the cut starts, on the face it goes in from
			ch |= im.Num("X##cut", ref cv.at.x, 0.5, "%.1f mm", "Along the gun: + toward the muzzle.");
			double y = -cv.at.y;   // shown with + up
			if (im.Num("Y##cut", ref y, 0.5, "%.1f mm", "Up and down: + is up.")) { cv.at.y = -y; ch = true; }
			ch |= im.Num("Z##cut", ref cv.atZ, 0.5, "%.1f mm", "Across the gun, from the part's middle: + is the gun's right side (toward you in the side view).");
		}
		if (ch) {
			cv.w = Math.Max(0.2, cv.w); cv.h = Math.Max(0.2, cv.h); cv.depth = Math.Max(0.0, cv.depth);
			b.carves[selCarve] = cv;
			edited = true;
		}
		// copies: as many as you like, each a set step on from the last (0 = right on top of it, to move by hand)
		if (!im.Section("Duplicate and mirror###cutdup", true)) return;
		if (im.NumInt("Copies##dupn", ref dupCount, 1, 100, "%d", "How many copies Duplicate makes.")) dupCount = clamp(dupCount, 1, 100);
		im.Num("Step X##dup", ref dupStep[0], 0.5, "%.1f mm", "Each copy this far on from the last: + toward the muzzle.");
		double sy = -dupStep[1];
		if (im.Num("Step Y##dup", ref sy, 0.5, "%.1f mm", "+ up.")) dupStep[1] = -sy;
		im.Num("Step Z##dup", ref dupStep[2], 0.5, "%.1f mm", "+ toward the gun's right side.");
		im.BeginRow("cutdup");
		if (im.Button((dupCount > 1 ? sprintf("Duplicate x%d", dupCount) : "Duplicate") + "###dupcut", "Copies of this cut, each Step on from the last.\nWith the step at 0 the copy sits exactly on the original: drag it where you want it.")) {
			var bs = cv;
			for (int n = 1; n <= dupCount; n++) {
				var d = bs;
				d.at = new V2(bs.at.x + dupStep[0] * n, bs.at.y + dupStep[1] * n);
				d.atZ = bs.atZ + dupStep[2] * n;
				if (!string.IsNullOrEmpty(d.name)) d.name += " " + (n + 1);
				b.carves.Add(d);
			}
			selCarve = b.carves.Count - 1; edited = true;
			im.EndRow();
			return;
		}
		if (im.Button("Remove##cut")) { b.carves.RemoveAt(selCarve); selCarve = -1; edited = true; im.EndRow(); return; }
		im.EndRow();
		// mirror: a copy the other way round, across the part's middle
		double[] lo = { 1e9, 1e9 }, hi = { -1e9, -1e9 };
		foreach (var p in b.pts) { lo[0] = Math.Min(lo[0], p.x); hi[0] = Math.Max(hi[0], p.x); lo[1] = Math.Min(lo[1], p.y); hi[1] = Math.Max(hi[1], p.y); }
		string[] lab = { "Mirror X##cut", "Mirror Y##cut", "Mirror Z##cut" };
		string[] tip = { "A copy mirrored front to back, across the middle of the part.",
		                 "A copy mirrored top to bottom, across the middle of the part.",
		                 "A copy mirrored across the gun, onto the other side of the part (left to right)." };
		im.BeginRow("cutmirror");
		for (int a = 0; a < 3; a++) {
			if (im.Button(lab[a], tip[a]) && b.pts.Count > 0) {
				var m = carve.mirrored(cv, a, a == 2 ? 0 : (lo[a] + hi[a]) / 2);
				if (!string.IsNullOrEmpty(m.name)) m.name += " (mirrored)";
				b.carves.Add(m); selCarve = b.carves.Count - 1; edited = true;
				im.EndRow();
				return;
			}
		}
		im.EndRow();
	}
}
