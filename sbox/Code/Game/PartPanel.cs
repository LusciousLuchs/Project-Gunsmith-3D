// The selected part's settings: panel_build.cpp's inspectPart (the everyday view, and every setting behind a button),
// motionSection (How it moves), sizePlaceRows (Size and place) and quickShapeRows (Corners and edges), in Im's
// immediate style so they read as the original does. Numbers are in mm.
using Sandbox;

namespace PolyGun;

public sealed partial class PartPanel {
	readonly Workshop w;
	public PartPanel(Workshop w) { this.w = w; }
	public static bool all;            // CFG.panelAll: every setting, else the everyday ones
	bool edited;                       // editedAny: commit at the end of the frame (once a drag is let go)
	bool pending;                      // edits shown live during a drag, not yet committed
	int lockPick = -1;
	static double bevel = 1.5;

	Design D => w.doc.design;
	void Commit() { w.doc.Commit(w.sel); edited = false; pending = false; }

	// one frame of the panel; true while it's being drawn (a part is picked)
	public void Draw(Im im) {
		if (w.sel < 0 || w.sel >= D.bodies.Count) return;
		edited = false;
		inspectPart(im, D.bodies[w.sel]);
		if (w.sel < 0 || w.sel >= D.bodies.Count) return;   // (deleted or changed this frame)
		if (edited) { if (im.dragging) { w.doc.Touch(); pending = true; } else Commit(); }
		else if (pending && !im.dragging) Commit();
	}

	// ---------------------------------------------------------------- inspectPart
	void inspectPart(Im im, BodyDef b) {
		string col = string.IsNullOrEmpty(b.color) ? "#8a8d93" : b.color;
		if (im.Color("Colour", ref col)) { b.color = col; edited = true; }
		string nm = b.name;
		if (im.Input("Name", ref nm, "Name this part", b.nameAuto ? "Named from what it does (it follows along: a new cartridge or magazine size renames it).\nType a name of your own to keep it."
		                                                          : "The part's name: shown when you point at it, in the Outline, and in joint and firing settings.")) { b.name = nm; b.nameAuto = false; edited = true; }

		motionSection(im, b);   // (0.9.32, the owner's: how it moves at the top)
		if (w.sel < 0) return;
		{   // welded: one solid piece with other parts
			var piece = weldedWith(D, w.sel);
			if (piece.Count > 1) {
				string names = "";
				foreach (int k in piece) if (k != w.sel) names += (names == "" ? "" : ", ") + D.bodies[k].name;
				im.BeginRow("welded");
				im.Accent(sprintf("Welded to %d other part%s", piece.Count - 1, piece.Count > 2 ? "s" : ""));
				im.Tip("One solid piece with: " + names + ".\nThey move as one.");
				if (im.SmallButton("Unweld", "Makes this part separate again. The rest stay welded together.")) { unweld(D, b.id); edited = true; }
				im.EndRow();
			}
		}
		if (im.Section("Size and place")) sizePlaceRows(im, b);
		if (!all && !b.round && !b.magazine && !meshShaped(b) && im.Section("Corners and edges")) quickShapeRows(im, b);
		if (im.Section("Part")) {
			if (D.layers.Count > 0) {   // which editor layer it's in
				var names = new List<string>(); int cur = 0;
				for (int i = 0; i < D.layers.Count; i++) { names.Add(D.layers[i].name); if (D.layers[i].id == Math.Max(0, b.edLayer)) cur = i; }
				if (im.Combo("Layer", ref cur, names, "The editor layer it's in (the Layers tab hides or locks whole layers).")) {
					var l = D.layers[cur];
					b.edLayer = l.id; edited = true;
					if (!l.visible || l.locked) w.sel = -1;   // (into a hidden or locked layer: it can't stay picked)
				}
			}
			// (0.10.1) what it is, ticked in two columns; the settings of what's ticked follow below
			im.Heading("What it is");
			im.BeginGrid2("flags");
			if (im.Check("Fixed", ref b.@fixed, "Fixed parts are the frame: they don't move.")) edited = true;
			if (!b.magazine) {
				bool was = b.bolt;
				if (im.Check("Bolt", ref b.bolt, "Mark this part as a bolt: the part whose face holds the cartridge and closes the breech.")) {
					edited = true;
					if (b.bolt && !was && D.breech.on) D.breech.breech = b.id;   // (it closes the breech now)
				}
				if (!D.energy.on) {   // (an energy weapon needs no fire control)
					bool wasFcg = b.fcg;
					if (im.Check("Fire control", ref b.fcg, "Mark this part as the fire control group: the trigger, sear and hammer or striker, without drawing them.\n" +
					                                         "A gun needs one to fire (or its trigger, sear and hammer drawn as real parts).\nIts selector sets safe, semi, burst or full auto.")) {
						edited = true;
						if (b.fcg && !wasFcg) foreach (var o in D.bodies) if (!ReferenceEquals(o, b)) o.fcg = false;   // (one per gun)
						if (b.fcg && D.breech.ignition == "striker") D.breech.ignition = "button";                      // (the built-in hammer fires it now)
					}
				}
				if (im.Check("Ammo counter", ref b.counter, "This part is a display showing the rounds left (an energy weapon's shots left), in glowing digits on its sides.\nMake it a flat, dark part where you want the numbers.")) edited = true;
			}
			if (im.Check("Heat sink", ref b.heatSink, "Its surface sheds three times as much heat: for a barrel that's fired hard, or an energy weapon\n(where heat is the whole fight). Best in a material that carries heat well (aluminum, graphene).")) edited = true;
			if (D.energy.on && D.energy.kind == "rail" && im.Check("Magnet coil", ref b.magnet, "A railgun's coil along the rails: each one makes it more efficient (a faster slug).")) edited = true;
			if (all) {
				if (im.Check("See-through", ref b.ghost, "Drawn as a ghost while X-ray is on, so you can see what's inside it.\nOnly parts you tick (and magazines, so their rounds show) are see-through.")) edited = true;
				bool solid = b.layer != "none";
				if (im.Check("Solid", ref solid, "Solid parts push on each other wherever they overlap, in the side view and in depth.\nParts that aren't solid (grip panels, covers) pass through everything.")) { b.layer = solid ? "ABC" : "none"; edited = true; }
				bool wasRound = b.round;
				if (im.Check("Round", ref b.round, "Turns the part on a lathe: its outline is spun around its long middle line, so a rectangle\n" +
				                                   "becomes a round bar or barrel, and steps in the outline become shoulders. For barrels, bolts,\nfiring pins, rods and tubes. Its thickness becomes its diameter.") && b.round != wasRound) {
					double ot = b.thick;
					if (b.round) carve.syncRound(b);
					carve.rethick(b, ot);
					edited = true;
				}
			}
			im.EndGrid();
			if (!b.magazine) {   // what's ticked: its settings
				if (b.bolt) {
					var br = D.breech;
					int kind = b.@fixed ? 0 : br.openBolt && br.breech == b.id ? 2 : 1;
					if (im.Combo("Kind##boltkind", ref kind, new[] { "Fixed (standing breech face)", "Closed bolt", "Open bolt" },
					             "Fixed: a standing breech face that never moves (a revolver's frame, a break-open's standing breech).\n" +
					             "Closed bolt: it sits closed on a round and fires when the trigger lets the hammer or striker go.\n" +
					             "Open bolt: it's held back, open; the trigger lets it fly forward and it fires as it closes.")) {
						b.@fixed = kind == 0;
						if (kind == 0) b.rollOn = false;
						if (br.breech == b.id || string.IsNullOrEmpty(br.breech)) { br.breech = b.id; br.openBolt = kind == 2; }
						edited = true;
					}
					if (kind == 2 && br.breech != b.id) im.Muted("Open bolt applies to the part that closes the breech: pick this part as the Breech in the Operation tab.");
					if (kind != 0) {
						if (im.Check("Rotates", ref b.rollOn, "Turns about the bore to lock and unlock (a turn bolt, a rotating bolt).")) {
							if (b.rollOn && b.rollMax - b.rollMin < 1) { b.rollMin = 0; b.rollMax = 90; }
							edited = true;
						}
						if (b.rollOn) {
							double deg = b.rollMax - b.rollMin;
							if (im.Num("Degrees of rotation", ref deg, 5, "%.0f\u00b0", "How far it turns from locked to open.")) { b.rollMax = b.rollMin + clamp(deg, 1.0, 360.0); edited = true; }
							if (im.Num("Handle length", ref b.handle, 1, "%.1f mm", "Draws a bolt handle you can grab and drag on the bench. 0 for none.", 0)) edited = true;
						}
					}
					if (im.Button("More about the bolt: lugs, handle, straight pulls", null, false, true)) wantTab = 2;
				}
				if (b.counter) counterSettings(im, b);
				if (!D.energy.on && b.fcg) {
					// the fire control group: the built-in trigger, sear and hammer or striker live in this part (new guns
					// need one, or drawn fire control), and its selector's positions
					var br = D.breech;
					if (!br.on) im.Muted("Set up the Operation tab (the breech and chamber) for it to fire.");
					im.Heading("Selector: the positions it goes through (none ticked: it always fires as set below)");
					string[,] modes = { { "safe", "Safe" }, { "semi", "Semi" }, { "burst", "Burst" }, { "auto", "Auto" } };
					im.BeginGrid2("selector");
					for (int i = 0; i < 4; i++) {
						bool has = br.selector.Contains(modes[i, 0]);
						if (im.Check(modes[i, 1] + "##sel", ref has)) {
							var keep = new List<string>();
							for (int k = 0; k < 4; k++) {   // (always in this order)
								bool on = k == i ? has : br.selector.Contains(modes[k, 0]);
								if (on) keep.Add(modes[k, 0]);
							}
							br.selector = keep;
							if (keep.Count > 0 && !keep.Contains(br.fireMode)) br.fireMode = keep.Count > 1 && keep[0] == "safe" ? keep[1] : keep[0];
							br.autoFire = br.fireMode == "auto";
							edited = true;
						}
					}
					im.EndGrid();
					int cur = 1;
					for (int i = 0; i < 4; i++) if (br.fireMode == modes[i, 0]) cur = i;
					if (im.Combo("Set to##fcgmode", ref cur, new[] { "Safe", "Semi", "Burst", "Auto" }, "Where the selector is now (and how it fires).")) { br.fireMode = modes[cur, 0]; br.autoFire = br.fireMode == "auto"; edited = true; }
					if (br.fireMode == "burst" || br.selector.Contains("burst")) {
						int n = br.burst;
						if (im.NumInt("Shots per burst", ref n, 2, 10)) { br.burst = n; edited = true; }
					}
					im.Muted("On the bench, J turns the selector. To draw a real selector lever instead, make it a control pressed by Selector.");
				}
			}
			if (!D.energy.on) {
				string why = "";
				if (!hasFireControl(D, ref why)) im.Warn(why);
			}
			if (all) {
				double oldThick = b.thick;
				if (b.round) {
					carve.syncRound(b);
					if (oldThick != b.thick) carve.rethick(b, oldThick);
					// (a flat part's thickness: Size and place, T; a round part's across is there too)
					var axes = new[] { "Level (front to back)", "Upright", "Along its length", "Turned with the part" };
					int ra = b.roundAxis;
					if (im.Combo("Axis##raxis", ref ra, axes, "The line it turns about, through the middle of the outline.\nFor a lug: draw it right across the bolt, centred on the bore, then set Sweep.")) {
						b.roundAxis = ra;
						if (b.roundAxis == 3) b.roundAxisDeg = 0;
						edited = true;
					}
					if (b.roundAxis == 3 && im.Num("Axis angle", ref b.roundAxisDeg, 1, "%.1f\u00b0", "The axis's angle in the side view: 0 level, 90 upright. Rotating the part changes it for you.")) edited = true;
					int sl = b.roundSides >= 3 ? b.roundSides : 33;
					if (im.NumInt("Sides", ref sl, 3, 33, sl >= 33 ? "Circle" : "%d sides", "4 is the square bar as drawn, 6 a hex, 8 an octagon, and all the way up is a full circle.\nThe flats touch the outline you drew.")) { b.roundSides = sl >= 33 ? 0 : sl; edited = true; }
					if (im.Num("Sweep", ref b.roundSweep, 5, "%.0f\u00b0", "How far round it goes. 360 is all the way round. Less makes a wedge, like a locking lug,\npointing where Turned to says.", 1, 360)) edited = true;
					if ((b.roundSides >= 3 || b.roundSweep < 360) && im.Num("Turned to", ref b.roundTurn, 5, "%.1f\u00b0", "Turns the shape about its axis: 0 points up, 90 toward you, 180 down, -90 away.\nA square turned 45 is a diamond.")) edited = true;
					b.roundSweep = clamp(b.roundSweep, 1.0, 360.0);
					if (b.rollOn) im.Muted("This part turns on the bore: on the bench it still collides as a plain flat part for now.");
				}
			}
			{   // (0.10.9) its colour, material, finish and wear: the Look tab
				var mats = materials();
				var opts = new List<(string, string)>();
				foreach (var m in mats) if (!m.space || D.energy.on || m.id == b.material) opts.Add((m.id, m.name));
				string mat = b.material ?? "";
				if (im.Combo("Material", ref mat, opts, "What it's made of: it sets the part's weight and how it slides.")) { b.material = mat; edited = true; }
			}
			if (all && !b.@fixed) {
				double autoMass = carve.volume(b) * materialOf(b.material).density * 1e-3;
				if (im.Num("Mass", ref b.mass, 10, "%.1f g", "0 works it out from the shape and its material.", 0)) edited = true;
				if (b.mass <= 0) im.Muted(sprintf("Worked out from the shape: %.1f g.", autoMass));
			}
			copyKeepRows(im, b);
			int partner = mirrorPartner(D, w.sel);
			if (partner >= 0) {   // a live mirror
				im.Accent("Mirrored with " + D.bodies[partner].name + MirrorPlanes.PlaneText(b));
				im.Tip("Change either one and the other follows: shape, cuts, depth, thickness, tilt and look.\nHow each moves and what it's joined to stay its own.");
				im.BeginRow("mirror");
				if (im.Button("Select the other")) { w.SelectPart(partner); selCarve = -1; return; }
				if (im.Button("Unlink", "Stops the mirroring, so each side can be shaped on its own.")) {
					D.bodies[partner].mirror = ""; b.mirror = "";
					Commit(); w.Toast("Unlinked: the two are separate parts now.");
					im.EndRow();
					return;
				}
				im.EndRow();
			} else if (mirrorSection(im, b)) return;   // (0.10.9) over any of the three axes, at a plane you set
			if (all && combineSection(im, b)) return;   // parts went away: this frame's references are stale
			if (im.Button(all ? "Fewer settings" : "Every setting (round, mass, hollow, shape...)",
			              all ? "Show only the everyday settings. The rest stay as they are." : "Show every setting for this part: see-through, solid, thickness, round,\nposition, turning, mass, hollow, shape, surface, motion, control...", false, true)) all = !all;
		}
		fixShape(b);
		hollowSection(im, b);
		shapeSection(im, b);
		if (w.sel < 0 || w.sel >= D.bodies.Count || !ReferenceEquals(D.bodies[w.sel], b)) return;   // (made a mesh, or changed this frame)
		cutsSections(im, b);
		motionAdvanced(im, b);
		barrelSection(im, b);
		controlSection(im, b);
		tailSections(im, b);
	}

	// ---------------------------------------------------------------- How it moves
	static int holderOf(Design D, int me) {
		var piece = weldedWith(D, me);
		V2 c = centroidOf(D.bodies[me]);
		int best = -1; double bd = 1e18;
		for (int pass = 0; pass < 2 && best < 0; pass++)
			for (int k = 0; k < D.bodies.Count; k++) {
				if (piece.Contains(k) || D.bodies[k].magazine) continue;
				if (pass == 0 && !D.bodies[k].@fixed) continue;   // (a fixed part first: the frame)
				if (sim.inPoly(c.x, c.y, outlineOf(D.bodies[k]))) return k;
				V2 o = centroidOf(D.bodies[k]);
				double d = hypot(o.x - c.x, o.y - c.y);
				if (pass == 0 && d < bd) { bd = d; best = k; }
			}
		return best;
	}
	void Added(JointDef j) { D.joints.Add(j); w.selJoint = D.joints.Count - 1; Commit(); }

	void motionSection(Im im, BodyDef b) {
		if (b.magazine) return;   // (a magazine moves in its well: the Magazine tab)
		if (!im.Section("How it moves")) return;
		int me = w.sel;
		var piece = weldedWith(D, me);
		var ids = new List<string>();
		foreach (int k in piece) ids.Add(D.bodies[k].id);
		bool ours(string id) => ids.Contains(id);
		string nameOf(string id) { if (id == "world") return "the ground"; int k = D.bodyIndex(id); return k >= 0 ? D.bodies[k].name : id; }
		// what it does now
		bool any = false;
		for (int ji = 0; ji < D.joints.Count; ji++) {
			var j = D.joints[ji];
			if (j.type == "weld") continue;
			bool a = ours(j.a), bb = ours(j.b);
			if (!a && !bb) continue;
			string other = nameOf(a ? j.b : j.a), line;
			if (j.type == "track") line = a ? "Slides in a slot in " + other : other + " slides in a slot in it";
			else if (j.type == "pin") line = a ? "Turns on a pin in " + other : other + " turns on a pin in it";
			else if (j.type == "spring") line = "A spring to " + other;
			else if (j.type == "magwell") line = a ? "Sits in a magazine well in " + other : "Holds " + other + " (magazine well)";
			else if (j.type == "cam") line = a ? "Turned by a cam in " + other : "Turns " + other + " with a cam";
			else if (j.type == "lug") line = a ? sprintf("Locked to %s until turned %.0f\u00b0", other, j.unlock) : other + " locks into it";
			else line = "A " + j.type + " with " + other;
			any = true;
			im.BeginRow("joint" + ji);
			im.Text(line);
			if (j.type != "magwell" && im.SmallButton("Take it off##" + ji, "Take it off")) {
				D.joints.RemoveAt(ji); Commit();
				im.EndRow();
				return;
			}
			im.EndRow();
		}
		if (b.@fixed) { im.Muted("Fixed: part of the frame, it doesn't move."); any = true; }
		// (0.9.38, the owner's: "tell me why it's unstable") problems with how this piece is joined, from the drawing
		foreach (var pr in mechanismProblems(D)) {
			bool mineP = pr.part >= 0 && piece.Contains(pr.part);
			if (!mineP && pr.joint >= 0 && pr.joint < D.joints.Count) foreach (var id in jointParts(D.joints[pr.joint])) if (ours(id)) mineP = true;
			if (!mineP) continue;
			if (pr.serious) im.Bad(pr.text); else im.Warn(pr.text);
			if (pr.joint < 0 && pr.part >= 0 && D.bodies[pr.part].id != b.id && im.SmallButton("Pick that part##" + pr.part)) { w.sel = pr.part; return; }
		}
		if (!any) im.Muted("Loose: nothing holds it yet (it will fall on the bench).");
		if (im.Section("Is it stable? (runs the physics)", false)) LiveCheckCard(im, w);
		// set it up in a click
		int h = holderOf(D, me);
		string hid = h >= 0 ? D.bodies[h].id : "world", hname = h >= 0 ? D.bodies[h].name : "the ground";
		V2 c = centroidOf(b);
		double x0 = 1e9, x1 = -1e9;
		foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); }
		void unfix() { foreach (int k in piece) D.bodies[k].@fixed = false; }
		// (0.10.9, the owner's friend: "the how it moves options should be a bit bigger") big tiles, lit for what it does now
		bool hasTrack = false, hasPin = false, hasSpring = false;
		foreach (var j in D.joints) {
			if (!ours(j.a) && !ours(j.b)) continue;
			hasTrack |= j.type == "track"; hasPin |= j.type == "pin"; hasSpring |= j.type == "spring";
		}
		im.BeginRow("tiles");
		if (im.Tile("\u25A3", "Part of the frame", b.@fixed, b.@fixed ? "It stops being part of the frame, so it can move (give it a way to move below)." : "It becomes part of the frame: it doesn't move (receivers, frames, grips).")) {
			bool f = !b.@fixed;
			foreach (int k in piece) D.bodies[k].@fixed = f;
			Commit();
		}
		if (im.Tile("\u2194", "Slides", hasTrack, "It slides back and forth in a slot in " + hname + " (slides, bolts, carriers, triggers that slide).\nThe slot starts where it is and runs back.")) {
			double travel = clamp((x1 - x0) * 0.5, 5.0, 80.0);
			var j = new JointDef(); j.type = "track"; j.a = b.id; j.b = hid; j.p = new V2(round(c.x * 2) / 2, round(c.y * 2) / 2);
			j.path = new List<V2> { j.p, new V2(j.p.x - travel, j.p.y) };
			unfix();
			Added(j);
			w.Toast(b.name + " slides back up to " + sprintf("%.1f mm", travel) + " in " + hname + ".");
			im.EndRow();
			return;
		}
		if (im.Tile("\u21BB", "Turns on a pin", hasPin, "It turns about a pin in " + hname + " (triggers, hammers, sears, levers). The pin starts at its middle.")) {
			var j = new JointDef(); j.type = "pin"; j.a = b.id; j.b = hid; j.p = new V2(round(c.x * 2) / 2, round(c.y * 2) / 2);
			unfix();
			Added(j);
			w.Toast(b.name + " turns on a pin in " + hname + ".");
			im.EndRow();
			return;
		}
		if (im.Tile("\u223F", "Springs back", hasSpring, "A spring from " + hname + " pushes it forward, back home after it moves (recoil, striker, trigger springs).")) {
			var j = new JointDef(); j.type = "spring"; j.a = b.id; j.b = hid;
			j.pa = new V2(x0, c.y); j.pb = new V2(x0 - 15, c.y);
			j.rest = 22; j.k = 1; j.kind = "coil"; j.coilDia = 6; j.wire = 0.8; j.turns = 5;
			Added(j);
			w.Toast("A spring pushes " + b.name + " forward, home. Its strength is in its panel.");
			im.EndRow();
			return;
		}
		// (0.9.35, the owner's: "side to side motion of bolt pieces or actions is not possible") sliding across the gun
		bool across = b.acrossMin != 0 || b.acrossMax != 0;
		if (im.Tile("\u2195", "Slides sideways", across, "It can move sideways, across the gun (a cross-bolt safety, a sideways catch). It stops against any\npart in its way. On the bench: drag it and turn the mouse wheel.")) {
			if (across) { b.acrossMin = b.acrossMax = b.acrossK = 0; }
			else { b.acrossMin = -Math.Max(2.0, b.thick); b.acrossMax = Math.Max(2.0, b.thick); unfix(); }
			Commit();
			im.EndRow();
			return;
		}
		// (0.10.17, Alpha 10) swinging out across the gun about a hinge: a swing-out crane, a side-folding stock, a cover
		double x0b = 1e9, x1b = -1e9, y0b = 1e9, y1b = -1e9;
		foreach (var q in b.pts) { x0b = Math.Min(x0b, q.x); x1b = Math.Max(x1b, q.x); y0b = Math.Min(y0b, q.y); y1b = Math.Max(y1b, q.y); }
		void hinge(int edge, int side) {   // edge 0 bottom, 1 top, 2 front, 3 back; side 0 near, 1 middle, 2 far
			if (edge == 0) { b.swing.at = new V2((x0b + x1b) / 2, y1b); b.swing.dir = 0; }
			else if (edge == 1) { b.swing.at = new V2((x0b + x1b) / 2, y0b); b.swing.dir = 0; }
			else if (edge == 2) { b.swing.at = new V2(x1b, (y0b + y1b) / 2); b.swing.dir = 90; }
			else { b.swing.at = new V2(x0b, (y0b + y1b) / 2); b.swing.dir = 90; }
			b.swing.z = b.z + (side == 0 ? b.thick / 2 : side == 2 ? -b.thick / 2 : 0);
		}
		if (im.Tile("\u25E8", "Swings out", b.swing.on, "It turns out of the side view about a hinge (a swing-out crane, a side-folding stock, a flip-up cover).\nSwung out, it's held where it is and parts pass it by (a simplified treatment).")) {
			b.swing.on = !b.swing.on;
			if (b.swing.on) { hinge(0, 0); b.swing.min = 0; b.swing.max = 90; b.swing.k = 0; unfix(); if (b.rollOn) b.rollOn = false; }
			Commit();
			im.EndRow();
			return;
		}
		// (0.9.8, the owner's: rotating barrels) turning about the bore, by a cam as it slides, locked to another part
		if (im.Tile("\u27F3", "Turns on the bore", b.rollOn, "It can turn about the bore line (a rotating barrel, a bolt or bolt head). Then a cam can turn it as it\nslides, and it can be locked to another part until it has turned.")) {
			b.rollOn = !b.rollOn;
			if (b.rollOn && Math.Abs(b.rollMax - b.rollMin) < 1) { b.rollMin = 0; b.rollMax = 20; }
			Commit();
			im.EndRow();
			return;
		}
		im.EndRow();
		if (across) {
			double far = -b.acrossMin, nearv = b.acrossMax;
			if (im.Num("Toward you", ref nearv, 0.5, "%.1f mm", "How far it can move toward the near side (the side you see when you look at the gun from the side).", 0)) { b.acrossMax = Math.Max(0.0, nearv); edited = true; }
			if (im.Num("Away from you", ref far, 0.5, "%.1f mm", "How far it can move toward the far side.", 0)) { b.acrossMin = -Math.Max(0.0, far); edited = true; }
			if (im.Num("Spring back", ref b.acrossK, 0.05, "%.2f N/mm", "A spring pushing it back to where it's drawn (0: it stays where it's put).", 0)) edited = true;
			if (piece.Count > 1) im.Muted("Everything welded to it slides with it.");
			if (b.rollOn) im.Warn("A part that turns on the bore can't also slide across.");
		}
		if (b.swing.on) {
			var g = b.swing;
			int edge = Math.Abs(g.dir) < 45 || Math.Abs(Math.Abs(g.dir) - 180) < 45 ? (g.at.y > (y0b + y1b) / 2 ? 0 : 1) : (g.at.x > (x0b + x1b) / 2 ? 2 : 3);
			int side = g.z > b.z + 0.25 ? 0 : g.z < b.z - 0.25 ? 2 : 1;
			int e2 = edge, s2 = side;
			if (im.Combo("Hinge along##swedge", ref e2, new[] { "Its bottom edge", "Its top edge", "Its front edge", "Its back edge" }, "The edge the hinge runs along. Moving or turning the part takes the hinge with it.")) { hinge(e2, side); edited = true; }
			if (im.Combo("Hinge on the##swside", ref s2, new[] { "Near side", "Middle", "Far side" }, "Which face of the part the hinge sits on (near: the side you see).")) { hinge(edge, s2); edited = true; }
			double tw = b.swing.max, aw = -b.swing.min;
			if (im.Num("Toward you", ref tw, 1, "%.0f\u00b0", "How far it turns out toward the near side.", 0, 180)) { b.swing.max = clamp(tw, 0.0, 180.0); edited = true; }
			if (im.Num("Away from you##swaway", ref aw, 1, "%.0f\u00b0", "How far it turns out toward the far side.", 0, 180)) { b.swing.min = -clamp(aw, 0.0, 180.0); edited = true; }
			double sk = b.swing.k;
			if (im.Num("Spring back##swk", ref sk, 0.1, "%.2f N mm/\u00b0", "A spring turning it back to where it's drawn (0: it stays where it's put).", 0)) { b.swing.k = Math.Max(0.0, sk); edited = true; }
			if (piece.Count > 1) im.Muted("Everything welded to it swings with it.");
			if (across) im.Warn("A part that swings out can't also slide across: the swing wins.");
		}
		if (b.rollOn) {
			im.BeginRow("bore");
			if (im.Button("Turned by a cam", "A cam in " + hname + " (a lug on it in a twisted slot) turns it as it slides back: a Steyr-Hahn's or a\nBeretta Px4's barrel, a straight pull's bolt head.")) {
				var j = new JointDef(); j.type = "cam"; j.a = b.id; j.b = hid; j.p = c;
				double th = b.rollMax - b.rollMin;
				j.table = new List<V2> { new V2(0, b.rollMin), new V2(-1.5, b.rollMin), new V2(-5, b.rollMin + th) };
				Added(j);
				w.Toast(b.name + " is turned by a cam in " + hname + ": after 1.5 mm back it starts turning, fully turned at 5 mm.");
				im.EndRow();
				return;
			}
			im.EndRow();
			// locked to: the part it locks into until it has turned (a rotating barrel into its slide)
			var cands = new List<int>();
			for (int k = 0; k < D.bodies.Count; k++) {
				var o = D.bodies[k];
				if (o.@fixed || o.magazine || piece.Contains(k) || o.layer == "none") continue;
				cands.Add(k);
			}
			if (cands.Count > 0) {
				if (!cands.Contains(lockPick)) {
					lockPick = cands[0];
					foreach (int k in cands) if (D.breech.on && D.bodies[k].id == D.breech.breech) lockPick = k;
				}
				var names = new List<string>(); int cur = 0;
				for (int i = 0; i < cands.Count; i++) { names.Add(D.bodies[cands[i]].name); if (cands[i] == lockPick) cur = i; }
				if (im.Combo("Locks to##lockto", ref cur, names)) lockPick = cands[cur];
				if (im.Button("Lock it to that part", "Its lugs lock into the chosen part (a rotating barrel into its slide): the two move as one until\nit has turned far enough, and it only turns back once it's home.", false, true)) {
					var j = new JointDef(); j.type = "lug"; j.a = b.id; j.b = D.bodies[lockPick].id;
					j.unlock = Math.Max(3.0, Math.Abs(b.rollMax - b.rollMin) * 0.75); j.blockOpen = true;
					Added(j);
					w.Toast(b.name + " is locked to " + D.bodies[lockPick].name + " (they move as one) until it has turned " + sprintf("%.0f degrees.", j.unlock));
					return;
				}
			}
		}
	}

	// ---------------------------------------------------------------- Size and place
	void sizePlaceRows(Im im, BodyDef b) {
		int bi = w.sel;
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		if (x0 > x1) return;
		// where: its middle (X along the gun, Y up), and Z across (+ the gun's right side)
		V2 c = centroidOf(b);
		double px = c.x, py = -c.y, pz = b.z;
		im.BeginRow("where");
		bool mx = im.Cell("X", ref px, 0.5, "%.1f", "Where its middle is along the gun (+ toward the muzzle), mm. Moves its welded piece with it.");
		bool my = im.Cell("Y", ref py, 0.5, "%.1f", "Where its middle is, up and down (+ up), mm.");
		bool mz = im.Cell("Z", ref pz, 0.5, "%.1f", "Its offset across the gun, mm: 0 on the bore, + the gun's right side (toward you in the side view).\nParts only touch where they overlap across the gun too.");
		im.EndRow();
		if (mx || my) {
			px = clamp(px, -5000.0, 5000.0); py = clamp(py, -5000.0, 5000.0);
			double dx = px - c.x, dy = -py - c.y;
			foreach (int k in w.doc.Piece(bi)) w.doc.MoveBody(k, dx, dy);
			edited = true;
		}
		if (mz) { b.z = pz; edited = true; }
		// size: how long and high it is (scaled from its back and its top), and how thick
		double L = x1 - x0, Hh = y1 - y0, T = b.thick;
		im.BeginRow("size");
		bool sl = im.Cell("L", ref L, 0.5, "%.1f", "How long it is, front to back, mm (it grows from its back end). Its cuts and what's attached grow with it.", 0.1);
		bool sh = im.Cell("H", ref Hh, 0.5, "%.1f", "How tall it is, mm (it grows downward from its top).", 0.1);
		bool st = im.Cell("T", ref T, 0.5, "%.1f", b.round ? "How thick it is across, mm (a round part is as thick as it is wide)." : "How thick it is, across the gun (about its middle), mm.", 0.5);
		im.EndRow();
		if (sl && L > 0.1 && x1 - x0 > 1e-6) { scaleParts(D, new List<int> { bi }, new V2(x0, (y0 + y1) / 2), L / (x1 - x0), 1, 1); edited = true; return; }
		if (sh && Hh > 0.1 && y1 - y0 > 1e-6) { scaleParts(D, new List<int> { bi }, new V2((x0 + x1) / 2, y0), 1, Hh / (y1 - y0), 1); edited = true; return; }
		if (st && T > 0.2 && Math.Abs(T - b.thick) > 1e-6) {
			if (b.round) {   // across: the outline scaled about its middle line (its bore and cuts with it)
				int ax = b.roundAxis == 3 ? (Math.Abs(Math.IEEERemainder(b.roundAxisDeg, 180.0)) > 45 ? 1 : 0) : b.roundAxis;
				double k = T / b.thick;
				if (ax <= 1) {
					scaleParts(D, new List<int> { bi }, new V2((x0 + x1) / 2, (y0 + y1) / 2), ax == 1 ? k : 1, ax == 0 ? k : 1, 1);
					var nb = D.bodies[bi];
					double ot = nb.thick;
					carve.syncRound(nb);
					if (ot != nb.thick) carve.rethick(nb, ot);
				}
			} else { double old = b.thick; b.thick = T; carve.rethick(b, old); }
			edited = true;
			return;
		}
		// turned: absolute angles. Z in the side view (with its welded piece), X and Y leaning it out of the side view
		double rz = b.rotZ, rx = b.tiltX, ry = b.tiltY;
		im.BeginRow("turn");
		bool tz = im.Cell("Rz", ref rz, 0.5, "%.1f\u00b0", "Turned in the side view, about its middle (its welded piece and what's attached turn with it). Any angle.");
		bool tx = im.Cell("Rx", ref rx, 0.5, "%.1f\u00b0", "Leaned about the gun's length: + tips its top toward you. Any angle.");
		bool ty = im.Cell("Ry", ref ry, 0.5, "%.1f\u00b0", "Swung about the upright: + brings its front toward you. Any angle.");
		im.EndRow();
		if (tz) {
			double turn = Math.IEEERemainder(Math.IEEERemainder(rz, 360.0) - b.rotZ, 360.0);
			if (Math.Abs(turn) > 1e-9) foreach (int k in w.doc.Piece(bi)) w.doc.RotateBody(k, c, -turn);
			edited = true;
		}
		if (tx) { b.tiltX = Math.IEEERemainder(rx, 360.0); edited = true; }
		if (ty) { b.tiltY = Math.IEEERemainder(ry, 360.0); edited = true; }
		if (b.rotZ != 0 || carve.tilted(b)) {
			if (im.SmallButton("Turn it back to 0, 0, 0")) {
				b.tiltX = b.tiltY = 0;
				double turn = Math.IEEERemainder(-b.rotZ, 360.0);
				if (Math.Abs(turn) > 1e-9) foreach (int k in w.doc.Piece(bi)) w.doc.RotateBody(k, c, -turn);
				edited = true;
			}
			if (carve.tilted(b)) im.Muted("Leaned parts collide by their turned shape. Their cuts show but don't collide yet.");
		}
	}

	// ---------------------------------------------------------------- Corners and edges
	void quickShapeRows(Im im, BodyDef b) {
		if (b.round || b.magazine || meshShaped(b) || b.pts.Count < 3) return;
		fixShape(b);
		int n = b.pts.Count;
		var which = new List<int>();
		foreach (int v in w.selVs) if (v >= 0 && v < n && !which.Contains(v)) which.Add(v);
		bool some = which.Count > 0;
		if (!some) for (int i = 0; i < n; i++) which.Add(i);
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in b.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		double maxR = Math.Max(0.5, Math.Min(25.0, Math.Min(x1 - x0, y1 - y0) / 2));
		if (!depthShaped(b)) {
			double cur = 0;
			foreach (int v in which) cur = Math.Max(cur, b.rad[v]);
			double r = Math.Min(cur, maxR);
			if (im.Num((some ? "Round picked" : "Round corners") + "###qround", ref r, 0.25, r <= 0 ? "Sharp" : "%.1f mm",
			           some ? "Rounds the picked corners (in the side view). Pick none to round them all." :
			                  "Rounds every corner (in the side view). Pick corners first (click them, Shift for more) to round only those.", 0, maxR)) {
				double v = Math.Max(0.0, r);
				foreach (int k in which) b.rad[k] = v;
				if (v <= 0) foreach (int k in which) if (k < b.bulge.Count) b.bulge[k] = 0;
				bevel = Math.Max(0.3, v);
				w.doc.nextLabel = "Rounded corners of " + b.name;
				edited = true;
			}
		}
		double sm = b.smooth * 100;
		if (im.Num("Soften edges", ref sm, 5, sm < 0.5 ? "Sharp" : "%.0f%%", "Rounds the edges where the sides meet the front and back faces, like a grip, a stock\nor a dehorned slide. 100% makes the part round across its thickness. Looks only.", 0, 100)) { b.smooth = sm / 100.0; w.doc.nextLabel = "Softened " + b.name; edited = true; }
		if (!depthShaped(b)) {
			if (im.Button(sprintf(some ? "Bevel the picked corners (%.1f mm)" : "Bevel the corners (%.1f mm)", bevel) + "###qbevel", "Cuts the corners off flat instead of rounding them: a bevel as seen from the side.", false, true)) {
				int k = chamferCorners(b, bevel, some ? which : null);
				w.selVs.Clear(); w.selEdges.Clear();
				if (k > 0) { w.doc.nextLabel = "Bevelled " + b.name; edited = true; }
				else w.Toast(n >= MAX_CORNERS ? sprintf("No room: a part has at most %d corners.", MAX_CORNERS) : "Nothing to cut.");
			}
		}
		if (some && which.Count >= 2 && !depthShaped(b)) {   // (0.10.6, "shaping should be easier") tidy the picked corners
			double mx = 0, my = 0;
			foreach (int v in which) { mx += b.pts[v].x; my += b.pts[v].y; }
			mx /= which.Count; my /= which.Count;
			im.BeginRow("qtidy");
			if (im.Button("Level##qtidy", "Puts the picked corners at the same height (their average): a level edge.")) {
				foreach (int v in which) b.pts[v] = new V2(b.pts[v].x, my);
				w.doc.nextLabel = "Lined up corners of " + b.name; edited = true;
			}
			if (im.Button("Upright##qtidy", "Puts the picked corners one above the other (their average): an upright edge.")) {
				foreach (int v in which) b.pts[v] = new V2(mx, b.pts[v].y);
				w.doc.nextLabel = "Lined up corners of " + b.name; edited = true;
			}
			im.BeginDisabled(which.Count < 3);
			if (im.Button("Even##qtidy", "Puts the picked corners evenly on the straight line from the first to the last (three or more).")) {
				// spaced evenly on the straight line from the first picked corner to the last (in outline order)
				var o = new List<int>(which);
				o.Sort();
				int gapAt = 0, big = -1;   // (the run may wrap round the outline's start: begin after the biggest gap)
				for (int k = 0; k < o.Count; k++) { int g = (o[(k + 1) % o.Count] - o[k] + n) % n; if (g > big) { big = g; gapAt = (k + 1) % o.Count; } }
				var rot = new List<int>(); for (int k = 0; k < o.Count; k++) rot.Add(o[(gapAt + k) % o.Count]);
				V2 a = b.pts[rot[0]], e = b.pts[rot[rot.Count - 1]];
				for (int k = 1; k + 1 < rot.Count; k++) { double t = (double)k / (rot.Count - 1); b.pts[rot[k]] = new V2(a.x + (e.x - a.x) * t, a.y + (e.y - a.y) * t); }
				w.doc.nextLabel = "Spaced corners of " + b.name; edited = true;
			}
			im.EndDisabled();
			im.EndRow();
		}
	}
}
