// The selected joint's settings (panel_build.cpp inspectJoint): which parts it joins, and per kind: a pin's look and
// further parts on it, a track's shape and length, a spring's stiffness, coil and guide rod, a cam's profile, lugs and
// catches. Numbers are in mm, N/mm, N, degrees.
using Sandbox;

namespace PolyGun;

public sealed class JointPanel : PanelTab {
	public JointPanel(Workshop w) : base(w) { }

	public static string JT_LABEL(string t) => t switch {
		"pin" => "Pin", "weld" => "Weld", "track" => "Track / cam slot", "spring" => "Spring", "cam" => "Helical cam",
		"lug" => "Locking lugs", "latch" => "Catch", "magwell" => "Magazine well", _ => "?" };
	string bname(string id) {
		if (id == "world") return "Ground (fixed)";
		if (string.IsNullOrEmpty(id)) return "None";
		foreach (var b in D.bodies) if (b.id == id) return b.name;
		return id;
	}

	protected override void Body(Im im) {
		if (w.selJoint < 0 || w.selJoint >= D.joints.Count) return;
		int ji = w.selJoint;
		var j = D.joints[ji];
		im.Heading(JT_LABEL(j.type));
		im.Muted(OutlinePanel.jointDesc(D, j));
		foreach (var pr in mechanismProblems(D)) if (pr.joint == ji) { if (pr.serious) im.Bad("\u26A0  " + pr.text); else im.Warn("\u26A0  " + pr.text); }

		if (j.type == "pin") Pin(im, j);
		if (j.type == "track") Track(im, j);
		if (j.type == "magwell") { PBody(im, "Magazine", ref j.a, false); PBody(im, "Well is in", ref j.b, true); im.Muted("Select the magazine part to set its capacity, travel and angle."); }
		if (j.type == "spring") Spring(im, j);
		if (j.type == "cam") Cam(im, j);
		if (j.type == "lug") {
			PBody(im, "Turning part", ref j.a, false); PBody(im, "Locks into", ref j.b, true);
			if (im.Num("Unlocks past", ref j.unlock, 5, "%.0f\u00B0")) edited = true;
			if (im.Check("Only locks home", ref j.blockOpen)) edited = true;
			im.Muted("The turning part and the part it locks into move as one until it has turned past this; it only turns back once it's home.\n" +
			         "(Lugs welded to a bolt also lock by their shape.)");
		}
		if (j.type == "latch") {
			PBody(im, "Held part", ref j.a, false); PBody(im, "Measured from", ref j.b, true);
			if (im.Num("Catches at", ref j.catchAt, 0.5, "%.1f mm")) edited = true;
			PBody(im, "Released by", ref j.rel, false);
			if (im.Num("at travel", ref j.releaseAt, 0.5, "%.1f mm")) edited = true;
			if (im.Check("Holds it closed", ref j.holdShut, "An action lock: the held part can't go back past where it catches (a shot can't blow it open)\n" +
			                                               "until the release part has been drawn back this far against it (a pump's fore-end moving\n" +
			                                               "in its free play before it takes the bolt along). It catches again when it comes home.")) edited = true;
		}
		if (j.type == "weld") { PBody(im, "Part", ref j.a, false); PBody(im, "Welded to", ref j.b, true); }
		if (im.Button("Delete joint", null, false, true)) {
			D.joints.RemoveAt(ji);
			w.selJoint = -1;
			edited = true;
		}
	}

	// a part picked from a list (common.cpp pBody / bodyCombo)
	bool PBody(Im im, string label, ref string id, bool withWorld) {
		var items = new List<(string value, string text)>();
		if (withWorld) items.Add(("world", "Ground (fixed)"));
		foreach (var b in D.bodies) items.Add((b.id, b.name));
		string v = id ?? "";
		if (!im.Combo(label, ref v, items)) return false;
		id = v; edited = true;
		return true;
	}
	bool ColourRow(Im im, string label, ref string hex, string usual) {
		string h = string.IsNullOrEmpty(hex) ? usual : hex;
		bool ch = false;
		im.BeginRow("col" + label);
		if (im.Color(label, ref h)) { hex = h; ch = true; }
		if (!string.IsNullOrEmpty(hex) && im.SmallButton("Usual##" + label, "Back to the usual colour")) { hex = ""; ch = true; }
		im.EndRow();
		if (ch) edited = true;
		return ch;
	}

	void Pin(Im im, JointDef j) {
		PBody(im, "Part", ref j.a, false); PBody(im, "Joined to", ref j.b, true);
		// (0.9.37, the owner's: "a pin can pin two or more pieces as needed") further parts on the same pin
		for (int k = 0; k < j.more.Count; k++) {
			im.BeginRow("more" + k);
			string m = j.more[k];
			if (PBody(im, "Also " + (k + 1) + "###more" + k, ref m, false)) j.more[k] = m;
			if (im.SmallButton("\u2715###x" + k, "Take this part off the pin.")) { j.more.RemoveAt(k); edited = true; im.EndRow(); break; }
			im.EndRow();
		}
		if (im.Button("+  Add a part to this pin", "Pins as many parts as you like: each turns on this same spot. Pick which in the row it adds.", false, true)) {
			// the nearest part over the pin's spot not already on it, else any part not on it
			string pick = "";
			var on = jointParts(j);
			foreach (var o in D.bodies) {
				if (on.Contains(o.id) || o.magazine) continue;
				if (pick == "") pick = o.id;
				bool @in = false;
				for (int a = 0, b = o.pts.Count - 1; a < o.pts.Count; b = a++)
					if ((o.pts[a].y > j.p.y) != (o.pts[b].y > j.p.y) &&
					    j.p.x < (o.pts[b].x - o.pts[a].x) * (j.p.y - o.pts[a].y) / (o.pts[b].y - o.pts[a].y) + o.pts[a].x) @in = !@in;
				if (@in) { pick = o.id; break; }
			}
			if (pick != "") { j.more.Add(pick); edited = true; }
		}
		if (im.Num("Diameter", ref j.pinDia, 0.5, "%.1f mm", "How thick the pin is drawn. The parts pivot about its centre either way.", 0.3, 40)) edited = true;
		if (im.Combo("Look", ref j.pinHead, new[] { "Plain rod", "Flat heads", "Round heads", "Roll pin", "Hidden" }, "How the pin looks. Hidden pins still join the parts; they're only drawn while picked.")) edited = true;
		bool autoLen = j.pinLen <= 0;
		if (im.Check("Through both parts", ref autoLen, "Exactly as long as the two parts it joins are thick, flush with their outer faces.")) {
			if (autoLen) j.pinLen = 0;
			else {   // start from the length it has now
				double z0 = 1e9, z1 = -1e9;
				foreach (var pid in jointParts(j)) {
					int bi = D.bodyIndex(pid); if (bi < 0) continue;
					var o = D.bodies[bi];
					z0 = Math.Min(z0, o.z - o.thick / 2); z1 = Math.Max(z1, o.z + o.thick / 2);
				}
				j.pinLen = z1 > z0 ? z1 - z0 : 10;
			}
			edited = true;
		}
		if (!autoLen && im.Num("Length", ref j.pinLen, 0.5, "%.1f mm", "Centred on the two parts.", 0.5, 400)) edited = true;
		ColourRow(im, "Colour", ref j.pinColor, "#c4cad4");
	}

	void Track(Im im, JointDef j) {
		PBody(im, "Rider", ref j.a, true); PBody(im, "Track is in", ref j.b, true);
		{   // (0.9.37) a frame part riding in a moving part's track: the moving part goes the opposite way along the path
			int ia = D.bodyIndex(j.a), ib = D.bodyIndex(j.b);
			if (ia >= 0 && ib >= 0 && D.bodies[ia].@fixed && !D.bodies[ib].@fixed) {
				im.Warn("The rider is part of the frame, so " + bname(j.b) + " moves the opposite way along this path from how it's drawn.");
				if (im.Button("Make the moving part the rider", bname(j.b) + " then slides along the path as drawn.", false, true)) { (j.a, j.b) = (j.b, j.a); edited = true; }
			}
		}
		if (im.Check("No turning", ref j.lockRot, "The rider keeps its angle, like a slide on a straight rail.")) edited = true;
		im.Muted(j.path.Count + " points. The ends are hard stops.");
		// (0.9.9, the owner's: tracks went off true while being dragged) exact: straighten it, its length, each point
		if (j.path.Count < 2) return;
		im.BeginRow("trackbtns");
		if (im.Button("Level", "Every point level with the rider's dot: a straight slot along the side view.")) {
			for (int k = 0; k < j.path.Count; k++) j.path[k] = new V2(j.path[k].x, j.p.y);
			edited = true;
		}
		if (im.Button("Along the bore", "Every point on a line through the rider's dot, parallel to the bore.") && D.breech.on) {
			double bx = D.breech.muzzle.x - D.breech.face.x, by = D.breech.muzzle.y - D.breech.face.y, bl = Math.Sqrt(bx * bx + by * by);
			if (bl > 1e-6) {
				bx /= bl; by /= bl;
				for (int k = 0; k < j.path.Count; k++) {
					var q = j.path[k];
					double t = (q.x - j.p.x) * bx + (q.y - j.p.y) * by;
					j.path[k] = new V2(j.p.x + bx * t, j.p.y + by * t);
				}
				edited = true;
			}
		}
		im.EndRow();
		if (j.path.Count == 2) {   // its length: the end nearer the rider's dot stays, the other moves along the slot
			V2 a = j.path[0], b = j.path[1];
			bool aNear = Math.Sqrt((a.x - j.p.x) * (a.x - j.p.x) + (a.y - j.p.y) * (a.y - j.p.y)) <= Math.Sqrt((b.x - j.p.x) * (b.x - j.p.x) + (b.y - j.p.y) * (b.y - j.p.y));
			V2 keep = aNear ? a : b, far = aNear ? b : a;
			double L = Math.Sqrt((far.x - keep.x) * (far.x - keep.x) + (far.y - keep.y) * (far.y - keep.y)), L0 = L;
			if (im.Num("Length", ref L, 0.5, "%.1f mm", "How far the rider can travel. The end by its dot stays put.", 0.1) && L0 > 1e-6 && L > 0.05) {
				far = new V2(keep.x + (far.x - keep.x) * L / L0, keep.y + (far.y - keep.y) * L / L0);
				j.path[aNear ? 1 : 0] = far;
				edited = true;
			}
		}
		if (im.Section("Its points", false)) {
			for (int k = 0; k < j.path.Count; k++) {
				double x = j.path[k].x, up = -j.path[k].y;
				bool ch = im.Num(sprintf("Point %d along###pa%d", k + 1, k), ref x, 0.5, "%.1f mm");
				ch |= im.Num(sprintf("Point %d up###pu%d", k + 1, k), ref up, 0.5, "%.1f mm");
				if (ch) { j.path[k] = new V2(x, -up); edited = true; }
			}
		}
	}

	void Spring(Im im, JointDef j) {
		int kind = j.kind == "leaf" ? 1 : 0;
		if (im.Combo("Kind", ref kind, new[] { "Coil", "Leaf" })) { j.kind = kind == 1 ? "leaf" : "coil"; edited = true; }
		if (j.kind != "leaf") {
			PBody(im, "End 1", ref j.a, true); PBody(im, "End 2", ref j.b, true);
			if (im.Num("Stiffness", ref j.k, 0.1, "%.2f N/mm", null, 0)) edited = true;
			if (im.Num("Free length", ref j.rest, 1, "%.1f mm", null, 0)) edited = true;
			if (im.Section("Coil", false)) {
				if (im.Num("Coil diameter", ref j.coilDia, 0.5, "%.1f mm", null, 0.3)) edited = true;
				if (im.Num("Wire", ref j.wire, 0.1, "%.2f mm", null, 0.05)) edited = true;
				if (im.Num("Turns", ref j.turns, 1, "%.0f", null, 1)) edited = true;
				if (im.Num("Damping", ref j.damp, 1, "%.1f N s/m", null, 0)) edited = true;
				ColourRow(im, "Colour", ref j.springColor, "#b0bed0");
				var items = new List<(string value, string text)> { ("", "None") };
				foreach (var o in D.bodies) items.Add((o.id, o.name));
				string g = j.guide ?? "";
				if (im.Combo("Guide rod part", ref g, items, "A part you drew as the guide rod (the spring rides on it).")) { j.guide = g; edited = true; }
			}
			if (string.IsNullOrEmpty(j.guide) && im.Section("Guide rod", j.rod)) {   // its own rod (0.9.34): no part to draw
				if (im.Check("Has a guide rod", ref j.rod, "A rod inside the coil, fixed to one end. It keeps the spring from bowing out sideways\n" +
				                                          "when it covers nearly all of it; a short rod only steadies the part it reaches.")) edited = true;
				if (j.rod) {
					if (im.Combo("Fixed to", ref j.rodAt, new[] { "End 1", "End 2" }, "End 1: " + bname(j.a) + ".  End 2: " + bname(j.b) + ".")) edited = true;
					double inner = Math.Max(0.3, j.coilDia - 2 * j.wire);
					double dia = springRodDia(j), len = springRodLen(j);
					if (im.Num("Diameter##rod", ref dia, 0.1, "%.2f mm", "The rod's thickness. It has to fit inside the coil.", 0.3)) { j.rodDia = Math.Max(0.3, dia); edited = true; }
					if (im.Num("Length##rod", ref len, 0.5, "%.1f mm", "From the end it's fixed to, along the spring.", 0.5)) { j.rodLen = Math.Max(0.5, len); edited = true; }
					if (im.SmallButton("Fit it to the spring", "Just inside the coil, a little shorter than the spring as drawn.")) { j.rodDia = 0; j.rodLen = 0; edited = true; }
					ColourRow(im, "Rod colour", ref j.rodColor, "#969ca6");
					if (dia > inner) im.Bad(sprintf("Thicker than the inside of the coil (%.2f mm): it can't fit.", inner));
					double Ld = Math.Sqrt((j.pb.x - j.pa.x) * (j.pb.x - j.pa.x) + (j.pb.y - j.pa.y) * (j.pb.y - j.pa.y));
					if (len > Ld + 0.01) im.Muted("Longer than the spring as drawn: it goes through the far end's part (fine for a rod that passes through a hole).");
				}
			}
			double L = Math.Sqrt((j.pb.x - j.pa.x) * (j.pb.x - j.pa.x) + (j.pb.y - j.pa.y) * (j.pb.y - j.pa.y)), F = j.k * (j.rest - L), solid = (j.turns + 2) * j.wire;
			im.Muted(sprintf("%.1f N %s as drawn. Solid at %.1f mm.", Math.Abs(F), F >= 0 ? "pushing" : "pulling", solid));
			if (string.IsNullOrEmpty(j.guide)) {
				double sk = springBuckleAt(j);
				if (j.rod) {   // a rod covers more of the spring the more it's squeezed: find the first squeeze where it bows
					sk = 1e9;
					for (int i = 1; i <= 200; i++) {
						double sq = (j.rest - solid) * i / 200;
						if (sq > 0 && springBuckleAt(j, j.rest - sq) < sq) { sk = sq; break; }
					}
				}
				if (sk < j.rest) {
					string m = (j.rod ? "With its rod this short, it" : "With nothing inside it, it") + sprintf(" bows out sideways once squeezed more than %.1f mm", sk) +
					           " (" + (int)Math.Round(100 * sk / j.rest) + "% of its length) and goes soft. " + (j.rod ? "A longer rod stops that." : "A guide rod stops that.");
					if (j.rest - L > sk) im.Bad(m); else im.Muted(m);
				}
			}
			if (L < solid) im.Bad("Drawn shorter than its solid height, so it can't fit. Use thinner wire or fewer turns.");
		} else {
			PBody(im, "Clamped to", ref j.a, true); PBody(im, "Presses on", ref j.b, true);
			if (im.Num("Stiffness", ref j.k, 0.1, "%.2f N/mm", null, 0)) edited = true;
			if (im.Num("Preload", ref j.preload, 0.25, "%.2f mm")) edited = true;
			if (im.Check("Push the other way", ref j.flip)) edited = true;
			im.Muted("A flat spring: its tip pushes on the other part and never pulls. For triggers, sears and tight spaces.");
		}
	}

	void Cam(Im im, JointDef j) {
		PBody(im, "Turning part", ref j.a, false); PBody(im, "Cam is in", ref j.b, true);
		if (j.table.Count == 3) {   // the usual shape: still, then turning, then fully turned
			double start = -j.table[1].x, end = -j.table[2].x, turn = j.table[2].y - j.table[0].y;
			bool ch = false;
			ch |= im.Num("Starts turning", ref start, 0.5, "%.1f mm", "How far it slides back (relative to the cam's part) before the cam starts turning it.", -500);
			ch |= im.Num("Fully turned at", ref end, 0.5, "%.1f mm", "How far back it is when it's turned all the way.", -500);
			ch |= im.Num("Turns", ref turn, 1, "%.0f\u00B0", "How far the cam turns it.");
			if (ch) {
				if (Math.Abs(end - start) < 0.2) end = start + (end >= start ? 0.2 : -0.2);
				double y0 = j.table[0].y;
				j.table = new List<V2> { new V2(0, y0), new V2(-start, y0), new V2(-end, y0 + turn) };
				int a = D.bodyIndex(j.a);
				if (a >= 0) { var t = D.bodies[a]; t.rollMax = Math.Max(t.rollMax, t.rollMin + turn); }
				edited = true;
			}
		}
		string now = "";
		for (int i = 0; i < j.table.Count; i++) now += (i > 0 ? ", " : "") + sprintf("%g:%g", j.table[i].x, j.table[i].y);
		string typed = now;
		if (im.InputDone("Profile", ref typed, "0:0, -10:0, -20:45", "Travel in mm : rotation in degrees, comma separated. Negative travel is rearward.")) {
			var tab = new List<V2>();
			foreach (var item in typed.Split(',')) {
				var parts = item.Split(':');
				if (parts.Length == 2 && double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double a)
				    && double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double b2)) tab.Add(new V2(a, b2));
			}
			bool same = tab.Count == j.table.Count;
			for (int i = 0; same && i < tab.Count; i++) same = tab[i].x == j.table[i].x && tab[i].y == j.table[i].y;
			if (tab.Count > 0 && !same) { j.table = tab; edited = true; }
		}
	}
}
