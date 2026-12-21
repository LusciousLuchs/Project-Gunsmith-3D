// PolyGun (s&box port) - the attachment designer's tab (panel_build.cpp attachmentTab, reticleEditor): what it is (its
// job, with that job's own settings), how it mounts (a Picatinny clamp or an attachment point, which side meets it,
// where), an optic's sight (reflex or scope, magnification, eye relief, its sight line, the reticle) and a light's or
// laser's beam line. The reticle's canvas is drawn in the view beside this panel (Workshop.Attach.cs); its tools, the
// thickness, the starting reticles and the colour are here. Numbers are in mm.
using Sandbox;

namespace PolyGun;

public sealed class AttachmentPanel : PanelTab {
	public AttachmentPanel(Workshop w) : base(w) { }

	static string Hex(uint c) => sprintf("#%02x%02x%02x", (int)((c >> 24) & 255), (int)((c >> 16) & 255), (int)((c >> 8) & 255));
	static bool FromHex(string hex, out uint c) {
		c = 0;
		if (string.IsNullOrEmpty(hex)) return false;
		string h = hex.TrimStart('#');
		if (h.Length != 6) return false;
		try { c = (Convert.ToUInt32(h, 16) << 8) | 255u; return true; } catch (FormatException) { return false; }
	}

	protected override void Body(Im im) {
		var a = D.attach;
		autoAttach(D);
		im.Heading("What it is");
		var jobs = new List<(string value, string text)>();
		foreach (var j in attachJobs()) jobs.Add((j, attachJobName(j)));
		string job = a.job;
		if (im.Combo("##job", ref job, jobs)) { a.job = job; edited = true; }
		if (a.job == "adapter") im.Muted("Draw rails (Rail tool) and attachment points (Mount tool) on it: fitted to a gun, they become more places to mount things (a side-rail conversion to Picatinny, say).");
		else if (a.job == "muzzle") {
			im.Muted("It goes on the muzzle: make its mount a Muzzle thread (or your own kind), meeting it with its back end, and put that point on your guns' muzzles.");
			string[] kinds = { "brake", "compensator", "suppressor", "flashhider" };
			string[] names = { "Brake", "Compensator", "Suppressor", "Flash hider" };
			string[] tips = { "Throws the gas sideways and back: less kick.", "Throws the gas up: the muzzle climbs less.",
			                  "Much quieter, no flash, and NPCs only hear it from close by.", "A much smaller flash." };
			im.BeginRow("muzzlekind");
			for (int k = 0; k < 4; k++) if (im.Button(names[k], tips[k], a.muzzleKind == kinds[k])) { a.muzzleKind = kinds[k]; edited = true; }
			im.EndRow();
		}
		else if (a.job == "grip") im.Muted("A grip steadies your aim: the gun sways less when you aim.");
		else if (a.job == "stock") im.Muted("A stock or brace puts a one-handed gun in the shoulder: steadier, and it kicks less.");
		else if (a.job == "other") im.Muted("Its weight still counts once it's on a gun.");
		else if (a.job == "magazine") im.Muted("Goes in a gun's magazine well in place of its own magazine (fitted on the test bench or from a crate): its top round where the gun's was. Make one from a gun's Magazine tab (Make an extended magazine), then reshape it here; it has to take the gun's round and lie at the same angle.");
		else if (a.job == "tripod") im.Muted("A tripod isn't fitted to a gun: it stands in the world where it's put. Take it from a weapon crate, " +
		                                     "an attachment crate or the gun spawner (or place it in the Level editor); on the range U sets it down where you face " +
		                                     "and F at it puts the gun in your hands on it. It swivels 60 degrees either way with almost no sway or kick.\n" +
		                                     "Its mount spot is the head the gun sits on; its feet are its lowest point as drawn. " +
		                                     "A gun sits on it by a Tripod mount point if it has one, else under its balance point.");
		else if (a.job == "bipod") im.Muted("Legs down (on the range: Alt, then its button), aim with its feet near something to rest on (a bench, a wall, the floor when you're prone): the gun hardly sways and kicks less.\nIts feet are its lowest point as drawn: draw the legs down.");
		else if (a.job == "bayonet") {
			im.Muted("V stabs on the range. The blade's point is its front end; it reaches as far as it sticks out past the muzzle.");
			if (im.Num("Stab damage", ref a.stab, 1, a.stab > 0 ? "%.0f" : "from its length", "What a stab does to an NPC (they have 100 health; weak spots and armour count as for bullets).\n0: worked out from how far the blade sticks out.", 0, 1000)) edited = true;
		}
		else if (a.job == "light" || a.job == "laser") {
			bool light = a.job == "light";
			im.Muted(light ? "Shines along its beam line, out of its front end. T switches it on and off on the range (or Alt, then its button)."
			               : "A dot where its line meets something. T switches it on and off on the range (or Alt, then its button).");
			if (light) {
				if (im.Num("Beam width", ref a.beamDeg, 0.5, "%.1f deg", "How wide the beam opens, edge to edge: a narrow throw or a wide flood.", 1, 120)) edited = true;
				if (im.Num("Brightness", ref a.lumens, 25, "%.0f lm", "Brighter lights reach farther.", 10, 10000)) edited = true;
			}
			string hex = Hex(beamColorOf(a));
			if (im.Color("Colour##beamc", ref hex, light ? "The light's colour." : "Red, green, or anything (infrared would need night vision, not in the game yet).") && FromHex(hex, out uint c)) { a.beamColor = c; edited = true; }
			if (!light) {
				im.BeginRow("lasercol");
				if (im.SmallButton("Red")) { a.beamColor = 0xFF2A1EFFu; edited = true; }
				if (im.SmallButton("Green")) { a.beamColor = 0x30FF50FFu; edited = true; }
				im.EndRow();
			}
		}

		im.Heading("How it mounts");
		bool pic = a.mount == "Picatinny";
		im.BeginRow("mountkind");
		if (im.Button("Picatinny clamp", null, pic)) { a.mount = "Picatinny"; edited = true; }
		if (im.Button("An attachment point", null, !pic)) { if (pic) a.mount = "Warsaw Pact side rail"; edited = true; }
		im.EndRow();
		if (pic) {
			if (im.Num("Clamp length", ref a.clamp, 1, "%.1f mm", "How much rail it takes: nothing else can clamp on that stretch.", 3, 600)) edited = true;
			im.Muted(sprintf("Takes about %d slots of a rail.", Math.Max(1, (int)Math.Round(a.clamp / mounts.SLOT_PITCH))));
		} else {
			string mt = a.mount;
			if (im.InputDone("Kind##amount", ref mt, null, "It fits attachment points of this kind on a gun (named in the gun designer's Mount tool).")) { a.mount = mt; edited = true; }
			var kinds = new List<string>(mounts.commonMountTypes());
			int ki = kinds.IndexOf(a.mount);
			if (ki < 0) { kinds.Insert(0, a.mount); ki = 0; }
			if (im.Combo("##amounts", ref ki, kinds)) { a.mount = kinds[ki]; edited = true; }
		}
		{   // which side meets the mount
			string[] faces = { "under", "top", "rear", "front" };
			var names = new List<string> { "Its underside (sits on top of a rail)", "Its top (hangs under a rail, like a grip)",
			                               "Its back end (onto a muzzle)", "Its front end" };
			int fi = 0; for (int k = 0; k < 4; k++) if (a.face == faces[k]) fi = k;
			if (im.Combo("Meets it with##aface", ref fi, names, "Which side of it goes against the rail or the point. It's turned on the gun so that side faces the mount.")) { a.face = faces[fi]; a.atSet = false; edited = true; }
		}
		string[] spotName = { "the middle of its underside", "the middle of its top", "the middle of its back end", "the middle of its front end" };
		int sfi = a.face == "top" ? 1 : a.face == "rear" ? 2 : a.face == "front" ? 3 : 0;
		im.Muted(a.atSet ? "Where it meets the mount (set by hand):" : sprintf("Where it meets the mount: %s.", spotName[sfi]));
		double ax = a.at.x, ay = -a.at.y;
		bool mv = false;
		if (im.Num("X##att", ref ax, 0.5, "%.1f mm", "+ toward the front.")) { a.at = new V2(ax, a.at.y); mv = true; }
		if (im.Num("Y##att", ref ay, 0.5, "%.1f mm", "+ up.")) { a.at = new V2(a.at.x, -ay); mv = true; }
		if (im.Num("Z##att", ref a.atZ, 0.5, "%.1f mm", "Across: + toward the right side.")) mv = true;
		if (mv) { a.atSet = true; edited = true; }
		if (a.atSet && im.SmallButton(sprintf("Back to %s", spotName[sfi]))) { a.atSet = false; edited = true; }

		if (a.job == "optic") {
			var op = a.optic;
			im.Heading("The sight");
			bool refl = op.kind == "reflex";
			im.BeginRow("opkind");
			if (im.Button("Reflex sight", "A lit dot on a window: no magnification, your eye can be anywhere behind it.", refl)) { if (!refl) { op.kind = "reflex"; op.mag = 1; op.magMax = 0; op.reticle = defaultReticle("reflex"); } edited = true; }
			if (im.Button("Scope", "Magnified, in a tube: your eye has to sit at the right distance behind it (eye relief).", !refl)) { if (refl) { op.kind = "scope"; op.mag = 4; op.reticle = defaultReticle("scope"); } edited = true; }
			im.EndRow();
			if (!refl) {
				if (im.Num("Magnification", ref op.mag, 0.25, "%.2fx", "How much bigger things look through it.", 1, 60)) edited = true;
				bool vr = op.magMax > op.mag;
				if (im.Check("Variable##mag", ref vr, "It zooms, from its magnification up to a highest one.")) { op.magMax = vr ? op.mag * 3 : 0; edited = true; }
				if (op.magMax > op.mag || vr) {
					if (im.Num("Up to", ref op.magMax, 0.25, "%.2fx")) edited = true;
					op.magMax = Math.Clamp(op.magMax, op.mag + 0.25, 60.0);
				}
				if (im.Num("Eye relief", ref op.eyeRelief, 2, "%.0f mm", "How far behind the rear lens your eye has to be to see the whole picture.\nWhere the scope sits on the rail decides if that works for the gun's hold.")) edited = true;
				if (im.Num("Front lens", ref op.objective, 1, "%.0f mm", "The objective's diameter: bigger is brighter and heavier.")) edited = true;
				if (im.Check("Grows with zoom", ref op.ffp, "First focal plane: the reticle's marks stay true at every magnification.\nOff (second focal plane): it stays the same size; its marks are true only at the highest.")) edited = true;
			}
			im.Muted(op.lensSet ? "Its sight line (set by hand):" : "Its sight line: through its longest part, end to end.");
			if (LensRows(im, op, "lens", "Rear", null)) edited = true;
			if (op.lensSet && im.SmallButton("Back to its ends")) { op.lensSet = false; edited = true; }
			im.Muted("On a gun, aiming puts your eye on this line (behind it by the eye relief), whatever the gun's pose says.");
			im.Heading("Reticle");
			ReticleEditor(im, op);
		}
		if (a.job == "light" || a.job == "laser") {
			var op = a.optic;
			im.Heading("Its beam line");
			im.Muted(op.lensSet ? "Set by hand:" : "Through its longest part, end to end (it comes out of the front).");
			if (LensRows(im, op, "beam", "Back", "Where it comes out.")) edited = true;
			if (op.lensSet && im.SmallButton("Back to its ends##beam")) { op.lensSet = false; edited = true; }
		}
	}

	// the two ends of the sight (or beam) line, typed; true when one was changed (it's set by hand then)
	static bool LensRows(Im im, OpticDef op, string tag, string back, string frontTip) {
		double rx = op.rear.x, ry = -op.rear.y, fx = op.front.x, fy = -op.front.y;
		bool lm = false;
		if (im.Num(back + " X##" + tag, ref rx, 0.5, "%.1f mm")) { op.rear = new V2(rx, op.rear.y); lm = true; }
		if (im.Num(back + " Y##" + tag, ref ry, 0.5, "%.1f mm", "+ up.")) { op.rear = new V2(op.rear.x, -ry); lm = true; }
		if (im.Num("Front X##" + tag, ref fx, 0.5, "%.1f mm", frontTip)) { op.front = new V2(fx, op.front.y); lm = true; }
		if (im.Num("Front Y##" + tag, ref fy, 0.5, "%.1f mm", "+ up.")) { op.front = new V2(op.front.x, -fy); lm = true; }
		if (lm) op.lensSet = true;
		return lm;
	}

	// ---------------------------------------------------------------- the reticle
	// A reticle, drawn in milliradians: lines, dots and rings, edited on a round canvas like the view through the sight
	// (in the view beside this panel).
	void ReticleEditor(Im im, OpticDef op) {
		w.retAsk = 3;
		im.Muted("Draw on the round picture beside this panel: drag a line or a ring, click a dot, click a mark to erase it.");
		string[] tools = { "Line", "Dot", "Ring", "Erase" };
		im.BeginRow("rettools");
		for (int t = 0; t < 4; t++) if (im.Button(tools[t] + "##rettool", null, w.retTool == t)) w.retTool = t;
		im.EndRow();
		im.Num("Thickness##ret", ref w.retWidth, 0.05, "%.2f mrad", "How thick the next line or ring is, or how big the next dot.", 0.05, 5.0);
		var presets = new List<string> { "Start from...", "Dot", "Dot and ring", "Crosshair", "Duplex", "Chevron", "Mil-dot" };
		int pi = 0;
		if (im.Combo("##retpreset", ref pi, presets) && pi > 0) {
			int i = pi - 1;
			var r = new List<ReticleMark>();
			if (i == 0) r = new List<ReticleMark> { new(1, 0, 0, 0, 0, 0.58) };
			if (i == 1) r = defaultReticle("reflex");
			if (i == 2) r = new List<ReticleMark> { new(0, -15, 0, 15, 0, 0.1), new(0, 0, -15, 0, 15, 0.1) };
			if (i == 3) r = defaultReticle("scope");
			if (i == 4) r = new List<ReticleMark> { new(0, -1.5, -1.5, 0, 0, 0.25), new(0, 0, 0, 1.5, -1.5, 0.25), new(0, 0, -1.6, 0, -8, 0.25) };
			if (i == 5) {
				r = new List<ReticleMark> { new(0, -15, 0, 15, 0, 0.08), new(0, 0, -15, 0, 15, 0.08) };
				for (int d = -5; d <= 5; d++) if (d != 0) { r.Add(new ReticleMark(1, d, 0, 0, 0, 0.25)); r.Add(new ReticleMark(1, 0, d, 0, 0, 0.25)); }
			}
			op.reticle = r; edited = true;
		}
		string hex = Hex(op.color);
		if (im.Color("Colour##retcol", ref hex) && FromHex(hex, out uint c)) { op.color = c; edited = true; }
		if (op.kind == "scope" && im.Check("Lit##ret", ref op.lit, "It glows (illuminated), instead of black etched lines.")) edited = true;
		if (im.SmallButton("Clear the reticle")) { op.reticle.Clear(); edited = true; }
	}
}
