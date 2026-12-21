// The rest of the selected part's panel (panel_build.cpp inspectPart): Hollow, Shape, Motion, Barrel, Control, Advanced
// (behind "Every setting", as the original's CFG.panelAll), the magazine note, Duplicate and Delete; and in the Part
// section: Copy and keep (Save to my parts: pieces.cpp's parts library), the Mirror block (mirrorSection), Combine
// with another part (combineSection) and the ammo counter's look (counterSettings). Also Is it stable? (liveCheckCard)
// and Where it's held (heldSummary), which other panels show. The rail, attachment points and cuts: PartPanel.Cuts.cs.
using Sandbox;

namespace PolyGun;

public sealed partial class PartPanel {
	public static int wantTab = -1;                         // a button here asks the side panel for another tab (DesignPanel takes it)
	public static readonly List<int> meshPick = new();      // corners for the 3D vertices tool to pick (meshPickCorners), on...
	public static string meshPickPart = "";                 // ...this part
	public const string PARTS_DIR = "Parts";                // the parts library (pieces.cpp PARTS_DIR: the player's Parts folder)
	static double allR = 2;                                 // Shape: the amount Round corners / Chamfer use
	static bool saveOpen;                                   // Save to my parts: the name box is open
	static string saveName = "";

	static string Mm(double v, int dec = 1) => sprintf("%." + dec + "f mm", v);
	void cornerLimitToast() => w.Toast(sprintf("A part can have at most %d corners. Remove one (right-click a corner) to add another.", MAX_CORNERS));
	void MeshTool() { if (Enum.TryParse<Tool>("Mesh", out var t)) w.SetTool(t); }   // (the 3D vertices tool, when the port has it)

	// ---------------------------------------------------------------- Hollow
	void hollowSection(Im im, BodyDef b) {
		if (!all || b.round || b.magazine || !im.Section("Hollow", b.hollow.on)) return;   // a shell with walls (0.8.27)
		if (im.Check("Hollow", ref b.hollow.on, "Makes the part a shell: walls round an empty inside that other parts can sit and move in.\nLighter, and much quicker for the physics than carving the inside out with many cuts.")) edited = true;
		if (!b.hollow.on) return;
		if (carve.tilted(b)) im.Muted("Leaned parts can't be hollow yet: set Tilt X and Y back to 0.");
		if (im.Num("Wall", ref b.hollow.wall, 0.5, "%.1f mm", "How thick the walls are, all round (unless an edge has its own).", 0.2)) { b.hollow.wall = Math.Max(0.2, b.hollow.wall); edited = true; }
		double sides = b.hollow.sides < 0 ? b.hollow.wall : b.hollow.sides;
		if (im.Num("Side walls", ref sides, 0.5, "%.1f mm", "The walls on the gun's left and right (the part's front and back faces).\n0: open right through, like a frame you look into.", 0)) { b.hollow.sides = Math.Max(0.0, sides); edited = true; }
		// the picked corners' edges: their own wall, or open
		var picked = new List<int>();
		int n = b.pts.Count;
		for (int i = 0; i < n; i++) if ((w.selVs.Contains(i) && w.selVs.Contains((i + 1) % n)) || w.selEdges.Contains(i)) picked.Add(i);
		void setEdges(double v) {
			while (b.hollow.edges.Count < n) b.hollow.edges.Add(-1.0);   // (only when an edge is given its own wall)
			foreach (int e in picked) b.hollow.edges[e] = v;
			edited = true;
		}
		if (picked.Count == 0) im.Muted("Pick two neighbouring corners (Shift-click) to give the edge between them its own wall, or leave that side open (a slide's underside).");
		else {
			double e0 = picked[0] < b.hollow.edges.Count ? b.hollow.edges[picked[0]] : -1;
			double wv = e0 < 0 ? b.hollow.wall : e0;
			string lab = picked.Count == 1 ? "Wall on this edge" : "Wall on these " + picked.Count + " edges";
			if (im.Num(lab + "###edgewall", ref wv, 0.5, "%.1f mm", "Their own wall thickness. 0 leaves that side open.", 0)) setEdges(Math.Max(0.0, wv));
			im.BeginRow("hollowedges");
			if (im.Button("Open (no wall)")) setEdges(0);
			if (im.Button("Usual wall")) setEdges(-1);
			im.EndRow();
		}
		if (!carve.tilted(b) && carve.hollowInside(b).Count == 0) im.Warn("The walls are thicker than the part: nothing's hollow.");
	}

	// ---------------------------------------------------------------- Shape
	void shapeSection(Im im, BodyDef b) {
		if (!all || !im.Section("Shape", !b.gen.on)) return;
		int n = b.pts.Count;
		bool one = w.selVs.Count == 1 && w.selVs[0] >= 0 && w.selVs[0] < n && b.rad.Count == n && b.bulge.Count == n;
		if (one) {   // the picked corner
			int v = w.selVs[0];
			double x = b.pts[v].x, y = -b.pts[v].y, r = b.rad[v], bu = b.bulge[v];   // (y shown with + up)
			if (im.Num("X##corner", ref x, 0.5, "%.1f mm", "Along the gun: + toward the muzzle.")) { b.pts[v] = new V2(x, b.pts[v].y); edited = true; }
			if (im.Num("Y##corner", ref y, 0.5, "%.1f mm", "Up and down: + is up.")) { b.pts[v] = new V2(b.pts[v].x, -y); edited = true; }
			if (im.Num("Corner radius", ref r, 0.5, "%.1f mm", null, 0)) { b.rad[v] = Math.Max(0.0, r); edited = true; }
			if (im.Num("Edge curve", ref bu, 0.5, "%.1f mm", "Bows the edge to the next corner. Positive bows outward.")) { b.bulge[v] = bu; edited = true; }
		} else im.Muted("Click a corner (a square) to edit it. Shift-click or drag a box for several.");
		// edges whose two corners are both selected (clicking an edge's diamond selects it)
		var edges = new List<int>();
		for (int e = 0; e < n; e++) if ((w.selVs.Contains(e) && w.selVs.Contains((e + 1) % n) && (n > 2 || e == 0)) || w.selEdges.Contains(e)) edges.Add(e);
		im.BeginRow("split");
		im.BeginDisabled(edges.Count == 0);
		bool splitHit = im.Button((edges.Count > 1 ? "Split edges" : "Split edge") + "###splitedge",
			edges.Count == 0 ? "Click an edge's diamond to select it, then split it in half.\nOr right-click or double-click the diamond."
			                 : "Adds a corner halfway along the selected edge (right-click or double-click a diamond does the same).");
		im.EndDisabled();
		if (splitHit && edges.Count > 0) {
			var made = new List<int>();
			for (int k = edges.Count - 1; k >= 0; k--) {
				int nv = splitEdge(b, edges[k]);
				if (nv < 0) { cornerLimitToast(); break; }
				for (int q = 0; q < made.Count; q++) if (made[q] >= nv) made[q]++;
				made.Add(nv);
			}
			w.selVs.Clear(); w.selVs.AddRange(made); w.selEdges.Clear();
			edited = true;
		}
		if (im.Button("Split all edges", "Adds a corner halfway along every edge, for finer shaping.")) {
			if (subdivideBody(b) == 0) cornerLimitToast();
			else { w.selVs.Clear(); w.selEdges.Clear(); edited = true; }
		}
		im.EndRow();
		{   // the side edges: the lines across the thickness at each corner
			bool canSide = !b.round && b.tiltX == 0 && b.tiltY == 0;
			im.BeginRow("sidesplit");
			im.BeginDisabled(!canSide || w.selVs.Count == 0);
			bool sideHit = im.Button((w.selVs.Count > 1 ? "Split side edges" : "Split side edge") + "###splitside",
				!canSide ? "Turned and leaned parts can't have their side edges split yet."
				: w.selVs.Count == 0 ? "Pick corners (squares), then split the edge across the thickness at each of them.\nOr turn the view and click a side edge's blue diamond."
				: "Adds a corner half way through the thickness at each picked corner. The part becomes a 3D mesh,\nand the new corners are picked: drag them, or use the arrows, to bevel or point that side.");
			im.EndDisabled();
			im.BeginDisabled(!canSide);
			bool ringHit = im.Button("Split all side edges", "A ring of corners half way through the thickness, all round the part (it becomes a 3D mesh).\nPull the ring out for a rounded or pointed side, in for a waist.");
			im.EndDisabled();
			im.EndRow();
			if ((sideHit || ringHit) && canSide) {
				var made = new List<int>();
				if (ringHit) made = splitAllSideEdges(b);
				else {
					fixShape(b);
					var corners = new List<V2>();
					foreach (int v in w.selVs) if (v >= 0 && v < b.pts.Count) corners.Add(b.pts[v]);
					foreach (V2 c in corners) {   // (the corner numbers change once it's a mesh: found again by place)
						int best = -1; double bd = 1e30;
						for (int k = 0; k < b.pts.Count; k++) { double dd = hypot(b.pts[k].x - c.x, b.pts[k].y - c.y); if (dd < bd) { bd = dd; best = k; } }
						int nv = best >= 0 ? splitSideEdge(b, best) : -1;
						if (nv >= 0) made.Add(nv);
					}
				}
				if (made.Count == 0) w.Toast("Nothing to split there.");
				else {
					w.selVs.Clear(); w.selEdges.Clear();
					MeshTool();
					meshPick.Clear(); meshPick.AddRange(made); meshPickPart = b.id;
					w.doc.nextLabel = ringHit ? "Split all side edges" : "Split side edges";
					edited = true;
					w.Toast(sprintf("%d new corner%s across the thickness, picked: drag them or use the arrows. The part is a 3D mesh now.", made.Count, made.Count == 1 ? "" : "s"));
				}
			}
		}
		{
			int nc = b.pts.Count;
			if (nc > MAX_CORNERS) {
				im.Warn(sprintf("%d corners: more than the %d a part can have. So many slow the game down badly.", nc, MAX_CORNERS));
				if (im.Button(sprintf("Simplify to %d corners", MAX_CORNERS) + "###simplify", "Removes the corners that change the shape least.", false, true)) { simplifyBody(b); w.selVs.Clear(); w.selEdges.Clear(); edited = true; }
			} else if (nc == MAX_CORNERS) im.Warn(sprintf("%d of %d corners: the most a part can have.", nc, MAX_CORNERS));
			else im.Muted(sprintf("%d of %d corners.", nc, MAX_CORNERS));
		}
		// thickness corner by corner: the picked corners' own thickness, and where their middle sits across the gun
		if (w.selVs.Count > 0 && !b.round && !carve.tilted(b)) {
			n = b.pts.Count;
			int c0 = -1;
			foreach (int v in w.selVs) if (v >= 0 && v < n) { c0 = v; break; }
			if (c0 >= 0) {
				bool shaped = depthShaped(b);
				double half = Math.Max(0.5, b.thick) / 2;
				double zn = shaped ? b.depthZn[c0] : 0, zf = shaped ? b.depthZf[c0] : 0;
				double th = (b.z + half + zn) - (b.z - half + zf), mid = b.z + (zn + zf) / 2;
				double th0 = th, mid0 = mid;
				im.Heading(w.selVs.Count > 1 ? sprintf("The %d picked corners", w.selVs.Count) : "This corner");
				bool a1 = im.Num("Thickness here", ref th, 0.5, "%.1f mm", "How thick the part is at this corner. Between corners it tapers evenly, so different thicknesses\n" +
				                                                            "at different corners make wedges, tapers and odd shapes. The physics uses the real shape.");
				bool a2 = im.Num("Across##cmid", ref mid, 0.5, "%.1f mm", "Where the middle of the part sits across the gun at this corner (+ is the gun's right side).\n" +
				                                                          "Move it to bend or lean the part in depth.");
				th = Math.Max(0.1, th);
				if ((a1 || a2) && (th != th0 || mid != mid0)) {
					if (!shaped) {
						b.depthOff = new List<V2>(new V2[n]); b.depthZn = new List<double>(new double[n]); b.depthZf = new List<double>(new double[n]);
						b.depthRef = new List<V2>(b.pts);
					}
					foreach (int v in w.selVs) {
						if (v < 0 || v >= n) continue;
						double vzn = b.depthZn[v], vzf = b.depthZf[v];
						double vth = half * 2 + vzn - vzf, vmid = b.z + (vzn + vzf) / 2;
						if (th != th0) vth = th;            // every picked corner gets the thickness typed
						if (mid != mid0) vmid += mid - mid0;   // and moves across by the same amount
						b.depthZn[v] = vmid + vth / 2 - (b.z + half);
						b.depthZf[v] = vmid - vth / 2 - (b.z - half);
					}
					edited = true;
				}
			}
		} else if (w.selVs.Count == 0 && !b.round && !carve.tilted(b) && b.pts.Count >= 3)
			im.Muted("Pick a corner (or several) to give it its own thickness.");
		if (!b.round && !carve.tilted(b)) {   // the free 3D tool, one click away
			if (im.Button((meshShaped(b) ? "Shape in 3D (G)" : "Shape it freely in 3D (G)") + "###shape3d", "The 3D vertices tool on this part: drag any corner anywhere, pick faces (Shift: more) and push them out (E),\njoin corners (M), connect them (J). Back to a flat part undoes it.", false, true)) {
				if (meshShaped(b)) MeshTool();
				else if (MakeMesh(b)) return;
			}
		}
		if (depthShaped(b)) {   // corners placed on each face (the Faces tool)
			im.Muted("Shaped in depth: its front and back faces have their own corners. Edges are straight and corners sharp (Chamfer softens them).");
			if (one) {   // (the picked corner on each face: the original shows the one last dragged)
				int i = w.selVs[0];
				var N = new List<P3d>(); var F = new List<P3d>();
				depthRings(b, N, F);
				for (int face = 0; face < 2; face++) {
					bool far = face == 1;
					if (i >= (far ? F.Count : N.Count)) continue;
					P3d p = far ? F[i] : N[i];
					im.Heading(far ? "Back corner" : "Front corner");
					string s = far ? "##dcf" : "##dcn";
					double x = p.x, y = -p.y, z = p.z, x0 = x, y0 = y, z0 = z;
					bool ch = im.Num("X" + s, ref x, 0.5, "%.1f mm", "Along the gun: + toward the muzzle.");
					ch |= im.Num("Y" + s, ref y, 0.5, "%.1f mm", "Up and down: + is up.");
					ch |= im.Num("Z" + s, ref z, 0.5, "%.1f mm", "Across the gun: + is the gun's right side.");
					if (ch && (x != x0 || y != y0 || z != z0)) {
						double bse = far ? b.z - Math.Max(0.5, b.thick) / 2 : b.z + Math.Max(0.5, b.thick) / 2;
						if (far) { b.depthOff[i] = new V2(x - b.pts[i].x, -y - b.pts[i].y); b.depthZf[i] = z - bse; }
						else {
							var farP = new V2(b.pts[i].x + b.depthOff[i].x, b.pts[i].y + b.depthOff[i].y);
							b.pts[i] = new V2(x, -y); b.depthOff[i] = new V2(farP.x - x, farP.y + y); b.depthZn[i] = z - bse; b.depthRef = new List<V2>(b.pts);
						}
						edited = true;
					}
				}
			}
			if (im.Button("Straight through again", "Puts the back face's corners right behind the front face's again: one outline, straight through.", false, true)) {
				b.depthOff.Clear(); b.depthZn.Clear(); b.depthZf.Clear(); b.depthRef.Clear(); edited = true;
			}
		} else if (!b.round && !carve.tilted(b)) im.Muted("Shape it in depth with the Faces tool: drag a corner on the front or back face on its own.");
		im.BeginRow("flip");
		if (im.Button("Flip H")) { flipBody(b, true); edited = true; }
		if (im.Button("Flip V")) { flipBody(b, false); edited = true; }
		im.EndRow();
		im.BeginRow("allr");
		im.Num("Round corners##allr", ref allR, 0.5, "%.1f mm", null, 0);   // (the amount alone changes nothing, so it isn't an edit)
		if (im.Button("All##allr")) { for (int k = 0; k < b.rad.Count; k++) b.rad[k] = allR; edited = true; }
		if (im.Button("Sharp##allr")) { for (int k = 0; k < b.rad.Count; k++) b.rad[k] = 0; for (int k = 0; k < b.bulge.Count; k++) b.bulge[k] = 0; edited = true; }
		im.EndRow();
		{   // flat-cut corners, by the same amount
			bool some = w.selVs.Count > 0;
			if (im.Button((some ? "Chamfer the selected corners" : "Chamfer all corners") + "###chamfer", "Cuts the corners off flat, the amount above back along each edge: a bevel as seen from the side.\n" +
			                                                                                             "Select corners first (click them, Shift for more) to cut only those.", false, true)) {
				int k = chamferCorners(b, allR, some ? new List<int>(w.selVs) : null);
				w.selVs.Clear(); w.selEdges.Clear();
				if (k > 0) edited = true;
				else w.Toast(b.pts.Count >= MAX_CORNERS ? sprintf("No room: a part has at most %d corners.", MAX_CORNERS) : "Nothing to cut.");
			}
		}
		double sm = b.smooth * 100;
		if (im.Num("Smoothness", ref sm, 5, "%.0f%%", "Rounds the edges where the sides meet the front and back faces, like a grip, a stock\n" +
		                                             "or a dehorned slide. 100% makes the part round across its thickness.\n" +
		                                             "It only changes how the part looks: the physics uses the outline.", 0, 100)) { b.smooth = clamp(sm, 0.0, 100.0) / 100.0; edited = true; }
	}
	// meshtool.cpp meshMakeFromSelected: the part made a 3D mesh, and the 3D vertices tool on it
	bool MakeMesh(BodyDef b) {
		if (b.round || b.tiltX != 0 || b.tiltY != 0) { w.Toast("Turned and leaned parts can't be made 3D meshes yet."); return false; }
		fixShape(b);
		meshFromPart(b);
		if (!meshShaped(b)) { w.Toast("This part couldn't be made a 3D mesh."); return false; }
		meshPick.Clear(); meshPickPart = b.id;
		MeshTool();
		Commit();
		w.Toast(sprintf("%s is a 3D mesh now (%d corners): drag corners anywhere, Shift-click faces and press E to push them out. Back to a flat part in the panel undoes it.", b.name, b.mesh.v.Count));
		return true;
	}

	// ---------------------------------------------------------------- Motion (every setting)
	void motionAdvanced(Im im, BodyDef b) {
		if (!all || !im.Section("Motion", b.rollOn || b.damp > 0)) return;
		if (im.Check("Turns on the bore##motion", ref b.rollOn, "For rotating bolts: the part can also turn about the bore axis.")) edited = true;
		if (b.rollOn) {
			if (im.Num("From##roll", ref b.rollMin, 5, "%.0f\u00b0")) edited = true;
			if (im.Num("To##roll", ref b.rollMax, 5, "%.0f\u00b0")) edited = true;
			if (im.Num("Handle length##motion", ref b.handle, 1, "%.1f mm", "Draws a bolt handle you can grab and drag on the bench. 0 for none.", 0)) edited = true;
		}
		if (im.Num("Damping", ref b.damp, 0.5, "%.1f /s", "Friction-like slowing of this part on its own: buffers, heavy grease.", 0)) { b.damp = Math.Max(0.0, b.damp); edited = true; }
	}

	// ---------------------------------------------------------------- Barrel
	static readonly string[] SHOTS = { "ball", "minie", "conical", "iron", "shell" };
	void barrelSection(Im im, BodyDef b) {
		if (!b.barrel.on || !im.Section("Barrel", true)) return;
		var R = b.barrel;
		BarrelDef before = R.Clone();   // (0.10.14: a changed cartridge or bore refits the outline round it)
		{   // (0.10.14) one of four: bored through (a cartridge, from the breech) or a musket (from the muzzle), rifled or not
			int kind = barrelKindOf(R);
			var kinds = new List<string>();
			for (int k = 0; k < 4; k++) kinds.Add(barrelKindName(k));
			if (im.Combo("Kind##bkind", ref kind, kinds, "Bored through: open at the back and chambered for a cartridge, loaded from the breech.\n" +
			                                          "Musket: closed by a breech plug, loaded from the muzzle: powder, then a ball (or a paper cartridge),\n" +
			                                          "rammed down the bore, fired by a percussion cap on a nipple. Any bore you like.\n" +
			                                          "Rifled: spiral grooves spin the bullet so it flies point first. Smoothbore: for shot, slugs and round balls.")) {
				setBarrelKind(b, kind); w.doc.nextLabel = "Made it a " + barrelKindName(kind); edited = true;
				return;
			}
		}
		if (R.muzzle()) {
			double L = muzzle.boreLength(b);
			// the bore: a common size or any number
			var cals = muzzle.calibers();
			var names = new List<string>();
			int ci = -1;
			for (int i = 0; i < cals.Count; i++) { names.Add(sprintf("%s  (%.2f mm)", cals[i].name, cals[i].mm)); if (ci < 0 && Math.Abs(R.bore - cals[i].mm) < 0.01) ci = i; }
			if (ci < 0) { names.Add(muzzle.caliberName(R.bore) + "  (" + Mm(R.bore, 2) + ")"); ci = names.Count - 1; }
			if (im.Combo("Bore##mlbore", ref ci, names, "Across the lands, in hundredths of an inch (.54) or mm. Any size: the load is worked out from it.") && ci < cals.Count) { R.bore = cals[ci].mm; refitBarrel(b, before); edited = true; }
			double bore = R.bore;
			if (im.Num("Across the lands##mlboremm", ref bore, 0.05, "%.2f mm", null, 2, 250)) { R.bore = clamp(bore, 2.0, 250.0); refitBarrel(b, before); edited = true; }
			int sh = Math.Max(0, Array.IndexOf(SHOTS, R.shot));
			if (im.Combo("Projectile##mlshot", ref sh, new[] { "Round ball", "Minie ball", "Conical bullet", "Iron round shot (cannon)", "Explosive shell (cannon)" },
			             "Round ball: light, cheap, quick to load with a patch.\nMinie ball: a hollow-based conical bullet that goes down loose and flares into the rifling when it fires.\nConical: a solid bullet, heavier, pressed into the rifling.\n" +
			             "Iron round shot: a cannon's cast-iron ball. It rolls down loose and never grips rifling; the charge is about a third of its weight.\n" +
			             "Explosive shell: a hollow iron ball full of powder, lit by its fuse as it fires: it bursts where it lands.")) { R.shot = SHOTS[sh]; edited = true; }
			if (R.shot == "ball" && im.Check("Patched", ref R.patch, "A greased cloth patch round the ball: it takes the rifling and seals the bore. Without one a\nround ball rattles down a smooth bore (a musket) or has to be bigger than the bore to grip.")) edited = true;
			if (im.Check("Paper cartridges", ref R.paper, "Powder and ball wrapped together in paper: bite it open, pour, ram the ball and paper down. Quicker than a flask and a loose ball.")) edited = true;
			bool autoBall = R.ball <= 0;
			double bd = muzzle.ballDia(R);
			im.BeginRow("mlball");
			if (im.Num("Ball across##mlball", ref bd, 0.02, "%.2f mm", "The projectile's diameter. Soft lead: a little bigger than the bore still goes down (it rams harder),\nmost of a millimetre over won't start. Smaller rattles: gas blows past it and it goes wide.", 1, 250)) { R.ball = clamp(bd, 1.0, 250.0); edited = true; }
			if (im.Check("Usual##mlball", ref autoBall)) { R.ball = autoBall ? 0 : bd; edited = true; }
			im.EndRow();
			muzzle.Fit f = muzzle.fitOf(R);
			if (!f.goes) im.Bad(f.words);
			else if (f.loss < 0.9) im.Warn(f.words);
			else im.Muted(f.words);
			double usual = muzzle.usualGrains(R, L);
			double gr = muzzle.grains(R, L);
			im.BeginRow("mlpowder");
			if (im.Num("Powder##mlpowder", ref gr, 0.5, "%.0f gr", "Grains of black powder a load. More is faster, but each grain gives less; three times the usual bursts the barrel.", 1, 200000)) { R.powder = clamp(gr, 1.0, 200000.0); edited = true; }
			if (im.SmallButton(sprintf("Usual (%.0f)", usual) + "###mlusual")) { R.powder = 0; edited = true; }
			im.EndRow();
			double m = muzzle.ballMass(R), vel = muzzle.velocity(R, gr, m, L) * f.loss;
			im.Muted(sprintf("%.1f g (%.0f gr) %s at about %.0f m/s, %.0f J, from %s of bore.", m, m / 0.0648, muzzle.shotName(R.shot), vel, 0.5 * m / 1000 * vel * vel, Mm(L, 0)));
			if (gr > 3 * usual) im.Bad("Far too much powder: the barrel will burst.");
			{   // caps: the standard sizes, the nipple takes one
				var br = D.breech;
				muzzle.CapSize cap = muzzle.capOf(br.nipple, R.bore);
				var capList = muzzle.capSizes();
				var capNames = new List<string> { "The usual for this bore" };
				int cc = 0;
				foreach (var c in capList) { if (br.nipple == c.id) cc = capNames.Count; capNames.Add(c.name); }
				if (string.IsNullOrEmpty(br.nipple)) capNames[0] = "Usual: " + cap.name;
				if (im.Combo("Caps##mlcap", ref cc, capNames, "Percussion caps come in standard sizes; the nipple is made for one. The big winged musket cap is\nquickest to put on with cold fingers, a #10 the fiddliest. Now and then one pops without lighting the charge.")) {
					br.nipple = cc == 0 ? "" : capList[cc - 1].id; edited = true;
				}
				if (im.Check("Nipple placed by hand", ref br.nippleSet, "Off: it sits on a bolster over the back of the bore. On: drag its dot in the view\n(a drawn hammer has to come down on it).")) {
					if (br.nippleSet) br.nippleAt = muzzle.nippleAt(D, 0);
					edited = true;
				}
			}
			double tLoad = (R.paper ? 4.5 : 3.0 + (R.shot == "ball" && R.patch ? 2.5 : 1.4)) + (1.0 + L / 700) * f.rams + muzzle.capOf(D.breech.nipple, R.bore).seconds;
			im.Muted(sprintf("About %.0f s to load: %s, ram, cap%s.", tLoad, R.paper ? "bite and pour the cartridge" : "powder, ball", D.breech.ignition == "striker" ? "" : ", cock"));
		} else {   // a breech-loading barrel's cartridge
			var presets = cartridgePresets();
			var user = UserCarts();
			var names = new List<string>();
			int cur = -1;
			foreach (var c in presets) { if (cur < 0 && c.name == R.cart.name) cur = names.Count; names.Add(c.name); }
			foreach (var c in user) { if (cur < 0 && c.name == R.cart.name) cur = names.Count; names.Add(c.name); }
			int known = names.Count;
			if (cur < 0) { names.Add(R.cart.name); cur = names.Count - 1; }
			if (im.Combo("Chambered for##bcart", ref cur, names, "The cartridge its chamber is cut for. Each barrel can take its own.") && cur < known) {
				R.cart = (cur < presets.Count ? presets[cur] : user[cur - presets.Count]).Clone();
				refitBarrel(b, before);
				edited = true;
			}
			im.Muted(sprintf("Bore %s, chamber %s deep.", Mm(R.cart.bulletDia, 2), Mm(R.cart.caseLen, 1)));
		}
		if (R.rifled) {
			double inches = R.twist / 25.4;
			if (im.Num("Twist", ref inches, 0.5, "1 turn in %.1f\"", "How far the bullet travels down the bore for one turn of the rifling. Faster twists (fewer inches) suit longer, heavier bullets.")) { R.twist = clamp(inches, 2.0, 80.0) * 25.4; edited = true; }
			V2 r0 = default, m0 = default;
			double rifled = barrelEnds(b, ref r0, ref m0) ? Math.Max(0.0, hypot(m0.x - r0.x, m0.y - r0.y) - (R.muzzle() ? muzzle.plugLength(R) : R.cart.caseLen)) : 0;
			double turns = rifled / Math.Max(1.0, R.twist);
			if (im.Num("Turns", ref turns, 0.05, "%.2f along the bore", "How many times the rifling goes round from the chamber to the muzzle. Setting it sets the twist to match this barrel's length.") && turns > 0.01 && rifled > 1) {
				R.twist = clamp(rifled / turns, 2.0 * 25.4, 80.0 * 25.4); edited = true;
			}
			int g = R.grooves;
			if (im.NumInt("Grooves", ref g, 2, 16)) { R.grooves = clamp(g, 2, 16); edited = true; }
		}
		if (!R.muzzle()) {   // what it does to the bullet: spun fast enough, it flies point first
			double sg = spinStability(R.cart, R.twist, R.rifled);
			if (R.cart.shot()) im.Muted(R.rifled ? "Shot comes out of a rifled bore spinning, and spreads wider." : "Shot from a smooth bore: the usual pattern.");
			else if (R.cart.kind == "shotshell" && !R.rifled) im.Muted("A slug from a smooth bore: made for it, it flies straight enough.");
			else if (!R.rifled) im.Bad("A bullet from a smooth bore isn't spun: it tumbles and goes wide.");
			else if (sg >= 1.4) im.Text(sprintf("Spins the bullet well (stability %.1f): it flies point first.", sg));
			else if (sg >= 1.0) im.Warn(sprintf("Spins the bullet only just enough (stability %.2f): groups open up. A faster twist steadies it.", sg));
			else im.Bad(sprintf("Too slow for this bullet (stability %.2f): it tumbles and goes wide. Use a faster twist.", sg));
			im.Tip("From the bullet's weight, width and length and its speed (the Miller rule).\nAbout 1.4 and up flies point first; under 1 it tumbles. On the firing range it changes how far shots spread.");
		}
		im.BeginRow("barrelbtns");
		if (im.Button("Swap breech and muzzle")) { R.muzzleEnd = -R.muzzleEnd; edited = true; }
		if (im.Button("Not a barrel", "Keeps the shape as a plain round part.")) { R.on = false; edited = true; }
		im.EndRow();
	}
	static List<Cartridge> userCarts;
	static int userCartsAge;
	static List<Cartridge> UserCarts() {   // (the player's own rounds, read again now and then)
		if (userCarts == null || ++userCartsAge > 300) {
			userCartsAge = 0;
			try { userCarts = files != null ? loadUserCartridges() : new List<Cartridge>(); }
			catch (Exception) { userCarts = new List<Cartridge>(); }
		}
		return userCarts;
	}

	// ---------------------------------------------------------------- Control
	static readonly string[] CTRL_KINDS = { "none", "button", "lever", "trigger", "handle" };
	static readonly string[] CTRL_KEYS = { "none", "fire", "magrelease", "sliderelease", "empty", "k1", "k2", "k3", "k4", "selector" };
	static readonly string[] CTRL_KEY_NAMES = { "Hand only", "Fire", "Magazine release", "Slide release", "The empty magazine's follower", "Your control 1", "Your control 2", "Your control 3", "Your control 4", "Selector" };
	static readonly string[] CTRL_BOUND = { null, "Space", "M", "K", null, "1", "2", "3", "4", "J" };   // (the bench's keys for them)
	void controlSection(Im im, BodyDef b) {
		if (!(all || b.ctrl != "none") || !im.Section("Control", b.ctrl != "none")) return;
		int ki = Math.Max(0, Array.IndexOf(CTRL_KINDS, b.ctrl));
		if (im.Combo("Type##ctrl", ref ki, new[] { "Not a control", "Button", "Lever", "Trigger", "Worked by hand" },
		             "Worked by hand: the part a shooter grabs to work the action (a pump's fore-end, a charging handle,\n" +
		             "a bolt). The reliability test works the gun by this part. Without one, it works the breech itself.")) {
			b.ctrl = CTRL_KINDS[ki]; edited = true;
			if (ki > 0 && b.ctrlPt.x == 0 && b.ctrlPt.y == 0) b.ctrlPt = centroidOf(b);
			if (ki == 3 && b.key == "none") b.key = "fire";
			double td = 0;
			if (ki == 1 && trackDirection(D, b.id, ref td)) b.ctrlDir = td;   // a button: pushed the way its track goes
		}
		if (b.ctrl != "none" && b.@fixed) im.Warn("This part is Fixed, so it can't move when pressed. Untick Fixed and join it with a track or pin.");
		if (b.ctrl == "handle") im.Muted("Drag it on the bench to work the action. The reliability test pulls it all the way back along its track and pushes it home.");
		if (b.ctrl != "none" && b.ctrl != "handle") {
			int kk = Math.Max(0, Array.IndexOf(CTRL_KEYS, b.key));
			var items = new List<string>();
			for (int i = 0; i < CTRL_KEYS.Length; i++) items.Add(CTRL_KEY_NAMES[i] + (CTRL_BOUND[i] != null ? "  (" + CTRL_BOUND[i] + ")" : ""));
			if (im.Combo("Pressed by##key", ref kk, items, "What pushes it. The empty magazine's follower: it's pushed whenever the seated magazine is empty,\n" +
			                                              "as a follower lifts a bolt catch (hold-open) into the bolt's path. Draw the catch with a spring to push it back down.")) { b.key = CTRL_KEYS[kk]; edited = true; }
			{
				double dir = ((b.ctrlDir % 360) + 360) % 360;
				string way = dir < 22.5 || dir >= 337.5 ? "forward" : dir < 67.5 ? "forward and down" : dir < 112.5 ? "down" : dir < 157.5 ? "back and down"
				           : dir < 202.5 ? "back" : dir < 247.5 ? "back and up" : dir < 292.5 ? "up" : "forward and up";
				if (im.Num("Push direction", ref b.ctrlDir, 15, "%.0f\u00b0 (" + way + ")", "Which way the finger pushes: 0 forward (toward the muzzle), 90 down, 180 back, 270 up.\nThe arrow on the part in the view shows it. It has to be a way the part can move.")) edited = true;
				double td = 0;
				if (trackDirection(D, b.id, ref td) && Math.Abs(Math.IEEERemainder(td - b.ctrlDir, 360.0)) > 1) {
					if (im.Button(sprintf("Push along its track (%.0f\u00b0)", td) + "###pushtrack", "Points the push the way this part's track lets it slide.", false, true)) { b.ctrlDir = td; edited = true; }
				}
			}
			if (im.Num("Finger force", ref b.ctrlForce, 1, "%.0f N")) edited = true;
			if (Enum.TryParse<Tool>("CtrlPt", out var cp) && im.Button("Place the push point", null, false, true)) w.SetTool(cp);   // (once the port has the tool)
			im.Muted("Join it with a pin (levers, triggers) or a track (buttons), and give it a spring to return.");
		}
	}

	// ---------------------------------------------------------------- the magazine note, Advanced, Duplicate and Delete
	void tailSections(Im im, BodyDef b) {
		if (b.magazine) {   // (its settings are in the Operation tab)
			im.Muted(b.magFixed ? "A built-in magazine." : "A removable magazine.");
			if (im.Button("Edit it in the Operation tab", null, false, true)) wantTab = 2;
		}
		if (all && im.Section("Advanced", false) && b.layer != "none") {
			im.Heading("Collision groups");
			im.Tip("Solid parts only touch if they share a group. Depth usually does this job better.");
			bool la = b.layer.Contains('A'), lb = b.layer.Contains('B'), lc = b.layer.Contains('C');
			im.BeginRow("groups");
			bool ch = im.Check("A##la", ref la);
			ch |= im.Check("B##lb", ref lb);
			ch |= im.Check("C##lc", ref lc);
			im.EndRow();
			if (ch) { b.layer = (la ? "A" : "") + (lb ? "B" : "") + (lc ? "C" : ""); if (b.layer == "") b.layer = "none"; edited = true; }
		}
		im.BeginRow("dupdel");
		if (im.Button("Duplicate", "Ctrl+D")) { w.DuplicateSel(); im.EndRow(); return; }
		if (im.Button("Delete###partdelete")) { w.DeleteSel(); im.EndRow(); return; }
		im.EndRow();
	}

	// ---------------------------------------------------------------- Copy and keep
	void copyKeepRows(Im im, BodyDef b) {
		im.Heading("Copy and keep");
		im.BeginRow("copykeep");
		if (im.Button("Copy (Ctrl+C)", "Copies it, with its welded piece and the joints between them. Ctrl+V pastes it, here or in another gun.")) w.CopySelection();
		if (im.Button("Save to my parts", "Keeps it (with its welded piece) in your parts library, to drop into any gun from Parts in the top bar.")) { saveOpen = !saveOpen; saveName = b.name; }
		im.EndRow();
		if (!saveOpen) return;
		im.BeginRow("savepart");
		im.Input("Name##pname", ref saveName, b.name);
		if (im.Button("Save##savepart")) {
			string nm = string.IsNullOrWhiteSpace(saveName) ? b.name : saveName.Trim();
			w.Toast(SavePieceToLibrary(w, w.sel, nm) ? "Saved " + nm + " to your parts (your Parts folder)." : "Couldn't save it.");
			saveOpen = false;
		}
		im.EndRow();
	}
	// pieces.cpp savePieceToLibrary: the part, its welded piece and the joints inside it, in the parts library
	public static bool SavePieceToLibrary(Workshop w, int bi, string name) {
		if (files == null) return false;
		string t = w.PieceText(bi);
		if (string.IsNullOrEmpty(t)) return false;
		files.makeDirs(PARTS_DIR);
		return files.write(PARTS_DIR + "/" + Doc.SafeFileName(name) + ".json", t);
	}

	// ---------------------------------------------------------------- Mirror (0.10.9): over any of the three axes, at a plane you set
	static int mirAxis = 2;
	static readonly int[] mirPick = { 0, 0, 0 };
	// true when parts were added or replaced (the caller's references are stale)
	bool mirrorSection(Im im, BodyDef b) {
		im.Heading("Mirror");
		string[] names = { "Front-back X", "Up-down Y", "Sides Z" };
		string[] tips = { "Mirror front to back, over a plane across the gun at an X", "Mirror top to bottom, over a level plane at a Y", "Mirror side to side, over a plane along the gun at a Z (the gun's middle, or one you set)" };
		bool axisHit = false;
		im.BeginRow("miraxis");
		foreach (int k in new[] { 2, 0, 1 }) if (im.Button(names[k] + "###mirax" + k, tips[k], mirAxis == k)) { mirAxis = k; axisHit = true; }
		im.EndRow();
		int axis = mirAxis;
		// the planes to choose from: the saved ones on this axis, then the gun's middle (Z) or the part's own ends
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var q in outlineOf(b)) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
		var opts = new List<(string label, double at, bool saved)>();
		foreach (var p in D.mirrorPlanes) if (p.axis == axis) opts.Add(("Plane " + MirrorPlanes.Label(axis, p.at), p.at, true));
		if (axis == 2) {
			bool has0 = false;
			foreach (var o in opts) has0 |= Math.Abs(o.at) < 1e-9;
			if (!has0) opts.Insert(0, ("The gun's middle (Z 0)", 0, false));
			opts.Add(("Its near face (" + MirrorPlanes.Label(2, b.z + b.thick / 2) + ")", b.z + b.thick / 2, false));
			opts.Add(("Its far face (" + MirrorPlanes.Label(2, b.z - b.thick / 2) + ")", b.z - b.thick / 2, false));
		} else if (axis == 0) {
			opts.Add(("Its front end (" + MirrorPlanes.Label(0, x1) + ")", x1, false));
			opts.Add(("Its back end (" + MirrorPlanes.Label(0, x0) + ")", x0, false));
		} else {
			opts.Add(("Its top (" + MirrorPlanes.Label(1, y0) + ")", y0, false));
			opts.Add(("Its bottom (" + MirrorPlanes.Label(1, y1) + ")", y1, false));
		}
		int pk = clamp(mirPick[axis], 0, opts.Count - 1);
		var labels = new List<string>();
		foreach (var o in opts) labels.Add(o.label);
		bool overHit = im.Combo("Over##mirover", ref pk, labels, "The plane it's mirrored over. Save planes of your own in the Parts tab (Mirror planes), or add one here.");
		mirPick[axis] = pk;
		double at = opts[pk].at;
		if (axisHit || overHit) MirrorPlanes.Hot(axis, at);   // (the original lights the plane the mouse is over; here the one just picked)
		im.BeginRow("mirbtns");
		bool copy = im.Button("Mirrored copy", "Makes its mirror image over this plane, kept as a live mirror: change either one and the other follows\n(shape, cuts, depth, thickness, tilt and look). How each moves and what it's joined to stay its own.");
		bool flip = im.Button("Flip it here", "Turns this part into its own mirror image over this plane (no copy). Pins and slots on it stay where they are.");
		im.EndRow();
		if (!opts[pk].saved && im.SmallButton("Save this plane")) {
			D.mirrorPlanes.Add(new MirrorPlane { axis = axis, at = at });
			edited = true;
			w.Toast("Saved the plane " + MirrorPlanes.Label(axis, at) + " (Parts tab, Mirror planes).");
		}
		string label = MirrorPlanes.Label(axis, at);
		if (flip) {
			var r = reflectedOver(b, axis, at);
			r.id = b.id; r.name = b.name;
			D.bodies[w.sel] = r;
			w.doc.nextLabel = "Flipped " + r.name + " over " + label;
			Commit();
			return true;
		}
		if (copy) {
			// on the plane already (a part sitting astride it): the copy would land on itself
			bool astride = axis == 2 ? Math.Abs(b.z - at) < 1e-3 : axis == 0 ? (x0 < at - 1e-3 && x1 > at + 1e-3 && Math.Abs((x0 + x1) / 2 - at) < 1e-3)
			                                                               : (y0 < at - 1e-3 && y1 > at + 1e-3 && Math.Abs((y0 + y1) / 2 - at) < 1e-3);
			if (astride) { w.Toast("It's centred on that plane: its mirror image is itself. Pick another plane, or move it off."); return false; }
			string tag = "m-" + Building.Uid(D);
			b.mirror = tag;
			setMirrorPlane(b, axis, at);
			var cpy = mirrorImage(b);
			cpy.id = Building.Uid(D); cpy.name += axis == 2 && at == 0 ? " (other side)" : " (mirrored)"; cpy.magazine = false; cpy.weld = ""; cpy.ghost = false;
			cpy.mirror = tag; setMirrorPlane(cpy, axis, at);
			D.bodies.Add(cpy);
			w.SelectPart(D.bodies.Count - 1);
			w.doc.nextLabel = "Mirrored a copy over " + label;
			Commit();
			w.Toast("Made its mirror image over " + label + ". It's a live mirror: change either one and the other follows.");
			return true;
		}
		return false;
	}

	// ---------------------------------------------------------------- Combine with another part
	// Merge, keep the overlap, or cut away: this part's outline combined with another's. The other part goes unless kept.
	static string combOther = "";
	static bool keepOther = false;
	bool combineSection(Im im, BodyDef b) {
		if (!im.Section("Combine with another part", false)) return false;
		im.Tip("Merge two parts into one outline, keep only where they overlap, or cut one out of the other.");
		int oi = D.bodyIndex(combOther);
		if (oi < 0 || D.bodies[oi].id == b.id) { combOther = ""; oi = -1; }
		var ids = new List<string>(); var names = new List<string>();
		int cur = -1;
		foreach (var o in D.bodies) { if (o.id == b.id) continue; if (o.id == combOther) cur = ids.Count; ids.Add(o.id); names.Add(o.name); }
		if (cur < 0) { names.Add("Pick the other part..."); cur = names.Count - 1; }
		if (im.Combo("With##combwith", ref cur, names) && cur < ids.Count) { combOther = ids[cur]; oi = D.bodyIndex(combOther); }
		im.Check("Keep the other part", ref keepOther, "Off: the other part is used up (removed, with its joints). On: it stays as it is.");
		bool done = false;
		if (oi >= 0) {
			var o = D.bodies[oi];
			int op = -1;
			im.BeginRow("combine");
			if (im.Button("Merge", "One outline covering both. It takes the depth of both together.")) op = 0;
			if (im.Button("Keep overlap", "Only where the two overlap is left, in the depth they share.")) op = 1;
			if (im.Button("Cut away", "The other part's outline is cut out of this one, through its whole depth.\n(For a cut only partway in, use the Carve tool.)")) op = 2;
			im.EndRow();
			if (op >= 0) {
				var outp = new List<V2>(); var rad = new List<double>(); string why = "";
				double n0 = b.z - b.thick / 2, n1 = b.z + b.thick / 2, m0 = o.z - o.thick / 2, m1 = o.z + o.thick / 2;
				if (b.magazine && b.gen.on) w.Toast("This magazine's shape comes from its settings: turn off its generated shape first.");
				else if (op == 1 && Math.Min(n1, m1) - Math.Max(n0, m0) < 0.05) w.Toast("They don't overlap in depth: nothing would be left.");
				else if (!combineOutlines(b, o, op, outp, ref why, rad)) w.Toast("Can't: " + why + ".");
				else {
					if (meshShaped(b)) { b.mesh = new MeshDef(); b.meshRef.Clear(); w.Toast("Combined as flat outlines: the 3D mesh is now an ordinary part."); }
					b.pts = outp; b.rad = rad; b.bulge = new List<double>(new double[outp.Count]);
					if (op == 0) { b.z = (Math.Min(n0, m0) + Math.Max(n1, m1)) / 2; b.thick = Math.Max(n1, m1) - Math.Min(n0, m0); }
					if (op == 1) { double z0 = Math.Max(n0, m0), z1 = Math.Min(n1, m1); b.z = (z0 + z1) / 2; b.thick = z1 - z0; }
					string me = b.id, oid = o.id, oname = o.name;
					if (!keepOther) {
						D.bodies.RemoveAt(oi);
						dropPartJoints(D, oid);
						foreach (var h in new[] { D.pose.firing, D.pose.support, D.pose.butt }) if (h.part == oid) h.part = me;
					}
					w.SelectPart(D.bodyIndex(me));
					selCarve = -1;
					combOther = "";
					Commit();
					string verb = op == 0 ? "Merged with " : op == 1 ? "Kept the overlap with " : "Cut away ";
					bool depths = Math.Abs(n0 - m0) > 0.05 || Math.Abs(n1 - m1) > 0.05;
					string note = op == 0 && depths ? " They were at different depths: a part has one depth, so it now fills both all over (use Weld to keep them as they were)." : "";
					w.Toast(verb + oname + (string.IsNullOrEmpty(why) ? "." : ": " + why + ".") + note + " Ctrl+Z undoes it.");
					done = true;
				}
			}
			if (!done) im.Muted("The result is one outline. Corners keep their rounding where they survive; curved edges come back as short straight pieces.");
		}
		return done;
	}

	// ---------------------------------------------------------------- the ammo counter's look (0.9.28)
	static readonly string[] CNT_SHOWS = { "rounds", "both", "percent", "bar", "battery", "heat" };
	static readonly string[] CNT_FACES = { "sides", "near", "far", "top", "bottom", "back", "front" };
	static string Hex(uint c) => $"#{(c >> 24) & 255:x2}{(c >> 16) & 255:x2}{(c >> 8) & 255:x2}";
	static bool FromHex(string h, out uint c) {
		c = 0;
		h = (h ?? "").Trim().TrimStart('#');
		if (h.Length != 6 && h.Length != 8) return false;
		if (!uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out uint v)) return false;
		c = h.Length == 6 ? (v << 8) | 0xFF : v;
		return true;
	}
	bool colorRow(Im im, string label, ref uint c) {
		string hex = Hex(c);
		if (!im.Color(label, ref hex) || !FromHex(hex, out uint nc)) return false;
		c = nc;
		return true;
	}
	void counterSettings(Im im, BodyDef b) {
		im.BeginIndent("counter");
		int k = Math.Max(0, Array.IndexOf(CNT_SHOWS, b.cnt.show));
		if (im.Combo("Shows##ctrshow", ref k, new[] { "Rounds left", "Left / full (12/30)", "Percent left", "A bar", "A battery gauge", "Heat" }, "What the display shows. Heat: an energy weapon's heat in %, a gun's barrel in degrees C.")) { b.cnt.show = CNT_SHOWS[k]; edited = true; }
		k = Math.Max(0, Array.IndexOf(CNT_FACES, string.IsNullOrEmpty(b.cnt.face) ? "sides" : b.cnt.face));
		if (im.Combo("On##ctrface", ref k, new[] { "Both sides", "This side (toward you)", "The other side", "The top", "The bottom", "The back end", "The front end" }, "Which face of the part it's shown on.")) { b.cnt.face = CNT_FACES[k]; edited = true; }
		im.Heading("Turned");
		im.Tip("Turns it on the face in quarter turns (to read it the right way up, or along a tall display).");
		im.BeginRow("ctrturn");
		int[] turns = { 0, 90, 180, 270 };
		for (int i = 0; i < 4; i++) if (im.Button(turns[i] + "\u00b0##ctt" + i, null, b.cnt.turn == turns[i])) { b.cnt.turn = turns[i]; edited = true; }
		im.EndRow();
		bool fit = b.cnt.size <= 0;
		if (im.Check("Fit to the face", ref fit, "As big as fits. Off: you set the size.")) { b.cnt.size = fit ? 0 : 6; edited = true; }
		if (!fit && im.Num("Size##ctr", ref b.cnt.size, 0.25, "%.2f mm", "The digits' height (a gauge's height).", 0.5, 500)) { b.cnt.size = clamp(b.cnt.size, 0.5, 500.0); edited = true; }
		if (im.Num("Line thickness", ref b.cnt.weight, 0.05, "x%.2f", "How bold the digits and gauge lines are.", 0.2, 5)) { b.cnt.weight = clamp(b.cnt.weight, 0.2, 5.0); edited = true; }
		if (im.Num("Nudge across", ref b.cnt.dx, 0.25, "%.2f mm", "Moves it along the face.")) edited = true;
		if (im.Num("Nudge up", ref b.cnt.dy, 0.25, "%.2f mm", "Moves it up or down the face.")) edited = true;
		if (b.cnt.show != "bar" && b.cnt.show != "battery") {
			int dg = b.cnt.digits;
			if (im.NumInt("Digits at least", ref dg, 0, 6, "%d", "Leading zeros: 3 shows 007.")) { b.cnt.digits = clamp(dg, 0, 6); edited = true; }
		}
		if (b.cnt.show == "battery") {
			int cells = b.cnt.barCells;
			if (im.NumInt("Cells", ref cells, 2, 40, "%d", "How many segments the battery gauge has.")) { b.cnt.barCells = clamp(cells, 2, 40); edited = true; }
		}
		string lab = b.cnt.label;
		if (im.Input("Label above", ref lab, null, "A line of text over it, like AMMO or CELL. Empty for none.")) {
			string up = (lab ?? "").ToUpperInvariant();
			if (up != b.cnt.label) { b.cnt.label = up; edited = true; }
		}
		if (colorRow(im, "Colour##ctrcol", ref b.counterColor)) edited = true;
		int lo = b.cnt.lowAt;
		if (im.NumInt((b.cnt.show == "heat" ? "Warns in the top" : "Low at") + "###ctrlowat", ref lo, 0, 100, "%d%%",
		              b.cnt.show == "heat" ? "It turns its warning colour this close to the top (0: never)." : "It turns its low colour at or under this much left (0: never).")) { b.cnt.lowAt = clamp(lo, 0, 100); edited = true; }
		if (b.cnt.lowAt > 0) {
			if (colorRow(im, "Low colour##ctrlow", ref b.cnt.lowColor)) edited = true;
			if (im.Check("Flashes when low", ref b.cnt.flash)) edited = true;
		}
		if (im.Check("Backing screen", ref b.cnt.panel, "A screen behind the digits, in its own colour.")) edited = true;
		if (b.cnt.panel && colorRow(im, "Screen colour##ctrpanel", ref b.cnt.panelColor)) edited = true;
		if (im.SmallButton("Back to the usual look##ctr")) { b.cnt = new BodyDef.CounterLook(); b.counterColor = 0x40E0FFFF; edited = true; }
		im.EndIndent();
	}

	// ---------------------------------------------------------------- Is it stable? (0.10.17, Alpha 10)
	// "why is it unstable" from the running physics: the gun run untouched for a moment and what its parts did, in plain
	// words (core liveProblems), with a button to each part or joint. (The test bench's Wiggle card shows it too.)
	static List<MechProblem> liveFound = new();
	static string liveSnap;        // the design as it was when it was run (changed since: run it again)
	static bool liveRan;
	public static int liveChecks;  // (the tutorials watch for a run)
	public static void LiveCheckCard(Im im, Workshop w) {
		var D = w.doc.design;
		bool stale = liveRan && !ReferenceEquals(liveSnap, w.doc.LastSnap);
		if (im.Button((liveRan && !stale ? "Run it again" : "Run it and see what's unstable") + "###livecheck",
		              "Runs the gun for a moment, untouched (nothing fired, nobody holding it), and tells you what its\n" +
		              "parts actually did: what shakes and against what, what falls or drifts away, which pins and\n" +
		              "tracks are pulled apart, and what's drawn inside something else.", false, true)) {
			liveFound = liveProblems(D);
			liveSnap = w.doc.LastSnap; liveRan = true; stale = false; liveChecks++;
		}
		if (!liveRan) return;
		if (stale) { im.Muted("The design has changed since: run it again."); return; }
		if (liveFound.Count == 0) { im.Text("\u2713  Everything stays put: nothing unstable."); return; }
		for (int i = 0; i < liveFound.Count; i++) {
			var pr = liveFound[i];
			if (pr.serious) im.Bad("\u26A0  " + pr.text); else im.Warn("\u2139  " + pr.text);
			if (pr.joint >= 0 && pr.joint < D.joints.Count) {
				if (im.SmallButton("Pick that joint##lc" + i)) { if (w.mode != Mode.Build) w.SetMode(Mode.Build); w.SelectPart(-1); w.selJoint = pr.joint; }
			} else if (pr.part >= 0 && pr.part < D.bodies.Count) {
				if (im.SmallButton("Pick that part##lc" + i)) { if (w.mode != Mode.Build) w.SetMode(Mode.Build); w.SelectPart(pr.part); }
			}
		}
	}

	// ---------------------------------------------------------------- where it's held (posed on the bench)
	public static void HeldSummary(Im im, Design D) {
		im.Heading("Where it's held");
		string h = heldWith(D);
		if (string.IsNullOrEmpty(h)) im.Muted("Not posed yet: on the Test bench, press Pose to place the hands and shoulder.");
		else im.Muted(sprintf("Held with %s%s. Change it with Pose on the Test bench.", h, D.pose.butt.on ? ", against the shoulder" : ""));
	}
}
