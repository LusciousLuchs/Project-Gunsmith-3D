// The Pose panel (the original's ui/panel_test.cpp posePanel, handControls, armFreedom and animSection): which hold, the
// body's place against the gun, the hands and the butt, the fingers, and the animations (made for you, or recorded with
// keys on a timeline). The mannequin and its dots are in Workshop.Pose; the core is partmesh.PoseRig.
using Sandbox;

namespace PolyGun;

public sealed class PosePanel : PanelTab {
	public PosePanel(Workshop w) : base(w) { }
	partmesh.PoseRig R => w.Rig();

	static readonly string[] SL = { "work_action", "reload", "reload_empty", "inspect", "clear_jam" };
	static readonly string[] EVS = { "", "dropmag", "freshmag", "clipin", "strip", "clipout", "loadround", "loadfill", "lockback", "release" };
	static readonly string[] EV_NAMES = { "Nothing", "Drop it", "Fresh one in", "Clip in hand", "Strip the rounds in", "Throw the clip away", "Load a round", "Fill it up", "Lock the slide back", "Let the slide go" };
	readonly Dictionary<string, string> autoNotes = new();   // what each slot's maker said
	readonly Dictionary<string, double> spans = new();       // how long each timeline is shown (it grows with its keys)
	// (the original's gAutoJob) animations being worked out on a worker thread: each is played through the physics to
	// check it, which takes seconds, so the game goes on meanwhile and the result is put in when it's ready
	sealed class AutoJob { public List<string> slots = new(); public List<Animation> a = new(); public List<AutoAnimReport> r = new(); }
	System.Threading.Tasks.Task<AutoJob> autoJob;
	string autoSlot = "", autoNote = "";
	bool autoOk;
	public bool AutoBusy => autoJob != null;
	bool confirmClear;

	string Name(string id) { int i = D.bodyIndex(id); return i >= 0 ? (string.IsNullOrEmpty(D.bodies[i].name) ? id : D.bodies[i].name) : "nothing"; }
	HandHold Get(string which) => which == "firing" ? D.pose.firing : which == "support" ? D.pose.support : D.pose.butt;
	void Put(string which, HandHold h) { if (which == "firing") D.pose.firing = h; else if (which == "support") D.pose.support = h; else D.pose.butt = h; }
	static string Mm(double v) => sprintf("%.0f mm", v);

	protected override void Body(Im im) {
		var r = R;
		var P = D.pose;
		im.Heading("Pose");
		string held = heldWith(D);
		im.Muted(held == "" ? "Place the firing hand to hold it." : "Held with " + held + (P.butt.on ? ", against the shoulder." : "."));
		im.BeginRow("holds");
		for (int h = 0; h < HOLD_COUNT; h++)
			if (im.Button(holdName(h) + "##hold" + h, h == HOLD_AIM ? "Aiming down the sights." : h == HOLD_HIGH ? "High ready: the muzzle up, the gun close." : "Low ready: the muzzle down.", r.poseHold == h)) { r.poseHold = h; w.PoseCamera(); }
		im.EndRow();
		BodySection(im);
		if (im.Section("Hands and shoulder", !r.animEdit)) {
			im.Muted("Drag a green dot to move it onto any part, and the dot at the end of its line to turn it. All three holds share them. Click a dot to pick it, then drag it.");
			if (im.Button("Hold it the usual way", "Puts the hands where they go for this gun's shape: the firing hand high on its grip or stock wrist,\nthe index finger on the trigger; the support hand under the fore-end or round the firing hand;\nthe butt in the shoulder if it has a stock.", false, true)) {
				var t = D.Clone();
				if (autoHolds(t)) { P.firing = t.pose.firing.Clone(); P.support = t.pose.support.Clone(); P.butt = t.pose.butt.Clone(); edited = true; }
				else w.Toast("There's no grip to hold: nothing the hand can wrap round behind the trigger or the breech.");
			}
			HandControls(im, "Firing hand", "firing", "The hand on the trigger.");
			HandControls(im, "Support hand", "support", "The other hand. Off: held with one hand.");
			HandControls(im, "Stock in the shoulder", "butt", "Where the gun beds into the shoulder (a stock's butt). Off: nothing touches the shoulder.");
		}
		AnimSection(im);
		var rep = r.poseReport();
		if (rep.rightShort > 0.5) im.Bad("The firing arm can't reach: " + Mm(rep.rightShort) + " short.");
		if (rep.leftShort > 0.5) im.Bad("The support arm can't reach: " + Mm(rep.leftShort) + " short.");
		if (P.butt.on && r.poseHold != HOLD_HIGH) {
			if (rep.buttIn) im.Accent("The butt sits in the shoulder.");
			else {
				im.Warn("The butt is " + Mm(rep.buttOff) + " from the shoulder (the orange ball).");
				im.Muted("A body can only bend so far. Drag the body (the dot over the head) back along the gun, or give the stock more drop at the butt.");
			}
		}
		if (im.Button("Done posing", null, false, true)) w.SetMode(Mode.Test);
	}

	// ---------------------------------------------------------------- the body against the gun
	void BodySection(Im im) {
		var r = R;
		var P = D.pose;
		if (!im.Section("Body", !r.animEdit)) return;
		if (r.poseHold == HOLD_AIM) {   // how the body is set down: only a look at the hold
			im.Text("Stance");
			im.BeginRow("stance");
			for (int k = 0; k < STANCE_COUNT; k++)
				if (im.Button(stanceName(k) + "##stance" + k, k == STANCE_STAND ? "On your feet."
				                                             : k == STANCE_KNEEL ? "On the firing-side knee, the support foot forward and its elbow on that knee."
				                                             : k == STANCE_SIT ? "Sitting cross-legged, both elbows down inside the knees."
				                                             : "Lying on the ground, propped on both elbows.", r.poseStance == k)) r.poseStance = k;
			im.EndRow();
			if (r.poseStance == STANCE_PRONE && P.butt.on)
				im.Check("Rested on something", ref r.poseRested, "The gun's front on a bipod, a bag or a ledge: the support hand comes back under the stock by the butt.");
			im.Muted("Only a way to look at it: the hold is the same in every stance. The mannequin is only the upper body: the stance moves its elbows (down onto a knee, or onto the ground).");
		}
		im.Muted("Drag the orange dot over the head to move the body. Seen from the side it moves along and up the gun; turn the view to look from the front or above and it moves across, putting the gun off to the side. These numbers are where the aiming eye sits against the gun.");
		BodyHold b = P.hold[r.poseHold].set ? P.hold[r.poseHold] : holdOf(D, r.poseHold).Clone();
		bool ch = false;
		ch |= im.Num("Eye X", ref b.eye.x, 2, "%.0f mm", "Along the gun: + toward the muzzle.");
		double up = -b.eye.y;
		if (im.Num("Eye Y", ref up, 2, "%.0f mm", "Up and down: + is up.")) { b.eye.y = -up; ch = true; }
		ch |= im.Num("Eye Z", ref b.eyeZ, 2, "%.0f mm", "Across the gun: + is the gun's right side.");
		ch |= im.Num("Body turned", ref b.yaw, 1, "%.0f\u00b0", "The body turned against the gun (+ to the right). Rifle shooters stand bladed.");
		ch |= im.Num("Muzzle down", ref b.tilt, 1, "%.0f\u00b0", "The gun tipped against the body: about 35 for a lowered gun, 0 when aiming.");
		if (ch) { b.set = true; P.hold[r.poseHold] = b; edited = true; }
		{   // how the body takes up the gun: worked out from the stock and the eye, not set by hand
			var ln = r.lean();
			if (P.butt.on && r.poseHold != HOLD_HIGH && ln.on) {
				var parts = new List<string>();
				if (Math.Abs(ln.f) >= 1) parts.Add(Mm(Math.Abs(ln.f)) + (ln.f < 0 ? " back" : " forward"));
				if (Math.Abs(ln.u) >= 1) parts.Add(Mm(Math.Abs(ln.u)) + (ln.u < 0 ? " down" : " up"));
				if (Math.Abs(ln.r) >= 1) parts.Add(Mm(Math.Abs(ln.r)) + (ln.r < 0 ? " to the left" : " to the right"));
				im.Muted(parts.Count == 0 ? "The shoulder is right behind the butt: the body stands as it is." : "The shoulder comes to the stock: the body moved " + string.Join(", ", parts) + ".");
			} else im.Muted("Standing easy.");
		}
		if (im.Button("Reset this hold", null, false, true)) { var nb = new BodyHold(); P.hold[r.poseHold] = nb; nb.set = false; edited = true; w.PoseCamera(); }
	}

	// ---------------------------------------------------------------- a hand (or the butt)
	// The arm's freedom: the elbow's swing, the wrist's roll, the hand lifted off the gun, or placed anywhere off it
	void ArmFreedom(Im im, HandHold h, string which, string id) {
		if (which == "butt") return;
		if (!h.on) {
			if (im.Check("Placed (not hanging)##" + id, ref h.free, "Off the gun, the hand hangs at the side. Placed: it's wherever you put it\n(a pouch, a vest, holding a magazine up). Or drag the blue dot at the hand.")) edited = true;
			if (h.free) {
				edited |= im.Num("Forward##hand" + id, ref h.pos[0], 5, "%.0f mm", "The wrist, from the aiming eye: + forward.");
				edited |= im.Num("Up##hand" + id, ref h.pos[1], 5, "%.0f mm", "+ up (it's usually below the eye: negative).");
				edited |= im.Num("Right##hand" + id, ref h.pos[2], 5, "%.0f mm", "+ to the right.");
			}
		}
		edited |= im.Num("Elbow##" + id, ref h.elbow, 1, "%.0f\u00b0", "Swings the elbow round (+ up and out, - down and in). Or drag the blue dot at the elbow.", -180, 180);
		edited |= im.Num("Wrist roll##" + id, ref h.twist, 1, "%.0f\u00b0", h.on ? "Rolls the hand about the grip (to come over the top, or under)." : "Rolls the hand about the forearm.", -180, 180);
		if (h.on) edited |= im.Num("Off the gun's side##" + id, ref h.dz, 1, "%.0f mm", "Lifts the hand away from the side of the gun (a loose hold, fingers off a part).");
	}

	void HandControls(Im im, string title, string which, string tip) {
		var r = R;
		HandHold h = Get(which);
		bool on = h.on;
		if (im.Check(title + "##on" + which, ref on, tip)) {
			h.on = on;
			var usual = new HandHold();
			if (on && h.part == "" && which == "support" && usualSupport(D, usual)) { h = usual; Put(which, h); }   // where it usually goes
			else if (on && h.part == "" && which == "firing") {
				var t = D.Clone();
				t.pose.firing = new HandHold();
				if (autoHolds(t)) { h = t.pose.firing.Clone(); Put(which, h); }
			}
			if (on && h.part == "") {   // start it in the middle of the gun's side; drag it where it goes
				var br = D.breech;
				h.at = br.on && br.hasFace ? new V2(br.face.x + (which == "support" ? 120 : which == "butt" ? -250 : -40), br.face.y + 25) : new V2(0, 0);
				h.angle = defaultHandAngle(which);
				h.cradle = which == "support";   // (a fore-end: resting in the palm, the hand under it)
				h.under = false;
				for (int i = D.bodies.Count - 1; i >= 0; i--) if (sim.inPoly(h.at.x, h.at.y, D.bodies[i].pts)) { h.part = D.bodies[i].id; break; }
				if (h.part == "" && D.bodies.Count > 0) h.part = D.bodies[0].id;
			}
			edited = true;
		}
		if (which == "support" && h.on) {
			if (im.Check("Rests in the palm", ref h.cradle, "The part lies in the palm with the hand under it: the fingers up its far side, the thumb along\nthe near side, the elbow down under the gun. How a rifle's fore-end is held.")) { h.digitsSet = false; edited = true; }
			if (!h.cradle && im.Check("Knuckles at the top edge", ref h.under, "The hand slid down the fore-end's side until its knuckles are level with the top,\nso the fingers wrap over it instead of standing up past it into your sight picture.")) edited = true;
		}
		if (which != "butt" && im.Section((h.on ? "Arm and wrist" : "Where the hand is") + "##arm" + which, false)) {
			im.BeginIndent("arm" + which);
			ArmFreedom(im, h, which, which);
			im.EndIndent();
		}
		if (!h.on) return;
		if (which != "butt") {
			bool firing = which == "firing";
			double a0 = defaultHandAngle(which, ""), a1 = defaultHandAngle(which, firing ? "wrist" : "vertical");
			if (firing) {
				int st = Math.Abs(h.angle - a0) < 0.5 ? 0 : Math.Abs(h.angle - a1) < 0.5 ? 1 : 2, was = st;
				if (im.Combo("Style##" + which, ref st, new[] { "Pistol grip", "Rifle wrist", "Custom" }) && st != was && st < 2) { h.angle = st == 0 ? a0 : a1; h.digitsSet = false; edited = true; }
				im.BeginRow("grip" + which);
				if (im.Button("Fit it to the grip", "Turns the hand so its palm lies along the grip it's on, the fingers round the front.")) { h.angle = fitGripAngle(D, h.at, h.angle, 45); h.digitsSet = false; edited = true; }
				if (im.Button("Wrap the fingers##" + which, "The fingers close round the grip again, the index finger on the trigger, the thumb round the back.")) { h.digitsSet = false; edited = true; }
				im.EndRow();
			} else {   // under the fore-end, palm up; on its side; a vertical grip; or on the grip under the firing hand, thumbs forward
				HandHold F = D.pose.firing;
				bool flat = Math.Abs(h.angle - a0) < 0.5;
				bool onGrip = F.on && !h.cradle && h.part == F.part && !flat;
				int st = flat && h.cradle ? 0 : flat ? 1 : onGrip ? 3 : Math.Abs(h.angle - a1) < 0.5 && !h.cradle ? 2 : 4, was = st;
				if (im.Combo("Style##" + which, ref st, new[] { "Under the fore-end", "On the fore-end's side", "Vertical grip", "With the firing hand", "Custom" },
				             "Under the fore-end: it rests in the palm, fingers up the far side, thumb along the near side.\nOn the fore-end's side: the palm against its side, the fingers over the top.\nWith the firing hand: on the grip below it, wrapped round its fingers, the thumbs forward along the frame.") && st != was && st < 4) {
					var g = new HandHold();
					if (st == 3 && supportOnGrip(D, g)) { g.elbow = h.elbow; h = g; Put(which, h); }
					else if (st == 0 && h.part == F.part && !h.cradle && supportUnderForeEnd(D, g)) { h = g; Put(which, h); }   // (off the grip, onto a fore-end)
					else {
						h.angle = st == 2 ? a1 : a0;
						h.cradle = st == 0;
						h.under = st == 1;
					}
					h.digitsSet = false;   // (the fingers wrap round it again)
					edited = true;
				}
				if (im.Button("Wrap the fingers##" + which, null, false, true)) { h.digitsSet = false; edited = true; }
			}
		}
		edited |= im.Num("Angle##" + which, ref h.angle, 1, "%.0f\u00b0", "The line the fingers wrap round (the butt pad's line, for the butt). 0 points at the muzzle, 90 straight down.\nOr drag the dot at the end of its green line.");
		im.Muted("On: " + Name(h.part));
		if (which == "butt" || !im.Section("Fingers##" + which, false)) return;
		int hand = which == "firing" ? 0 : 1;
		r.poseHand = hand;   // (its fingertips show in the view)
		im.BeginIndent("fingers" + which);
		if (im.Button("Zoom to this hand##" + which, null, false, true)) w.PoseFocusHand(hand);
		if (!h.digitsSet) { digitsOf(h, which, h.digits, D); h.digitsSet = true; }
		var presets = new List<string> { "Choose..." };
		presets.AddRange(handPresets().Split('\0', StringSplitOptions.RemoveEmptyEntries));
		int pi = 0;
		if (im.Combo("Preset##" + which, ref pi, presets, "A starting point for the whole hand. Then drag any fingertip in the view where you want it (the joints follow, within what a real hand can do; Shift-drag just curls it), or pick a digit here and set its joints.") && pi > 0) {
			applyHandPreset(h, which, handPresetId(pi - 1));
			edited = true;
		}
		im.BeginRow("digits" + which);
		for (int d = 0; d < DIGIT_COUNT; d++) if (im.Button(digitName(d) + "##digit" + which + d, null, r.poseDigit == d)) r.poseDigit = d;
		im.EndRow();
		int dg = Math.Clamp(r.poseDigit, 0, DIGIT_COUNT - 1);
		DigitPose dp = h.digits[dg];
		string[] jn = { "Base joint", "Middle joint", "Tip joint" };
		if (dg == DIGIT_THUMB) { jn[0] = "Root (by the wrist)"; jn[1] = "Knuckle"; }
		bool fch = false;
		for (int k = 0; k < 3; k++) fch |= im.Num(jn[k] + "##" + which + k, ref dp.bend[k], 1, "%.0f\u00b0", "+ curls it toward the palm.");
		fch |= im.Num("Spread##" + which, ref dp.spread, 1, "%.0f\u00b0", dg == DIGIT_THUMB ? "+ opens the thumb out from the index finger, into an L." : "+ swings it toward the little finger.");
		if (dg == DIGIT_THUMB)
			fch |= im.Num("Across the palm##" + which, ref dp.oppose, 1, "%.0f\u00b0", "Swings the thumb round in front of the palm, turning it so its pad meets the fingers' pads (to touch the little finger, about 80).");
		if (fch) { clampDigit(dg, dp); edited = true; }
		im.EndIndent();
	}

	// ---------------------------------------------------------------- animations
	static string ClashNote(AutoAnimReport r) {
		string n = "";
		if (r.clipsBefore > 0 || r.clipsAfter > 0)
			n += r.clipsAfter == 0 ? " The hands stay clear of the gun." : sprintf(" The hands touch the gun in %d small spot%s: check them.", r.clipsAfter, r.clipsAfter == 1 ? "" : "s");
		if (r.bodyHits > 0) n += sprintf(" Moving parts still meet your arms or body in %d spot%s.", r.bodyHits, r.bodyHits == 1 ? "" : "s");
		else if (r.bodyChecked) n += " Nothing moving hits your arms, head or body.";
		return n;
	}
	void StartAuto(IEnumerable<string> slots) {
		if (autoJob != null) return;
		R.poseAnimBody();   // (the mannequin's shoulders and arms)
		var body = animBody().Clone();   // (each thread has its own: the worker is handed this one)
		var copy = D.Clone();
		var list = slots.ToList();
		Func<AutoJob> work = () => {
			setAnimBody(body);
			var j = new AutoJob();
			foreach (var s in list) { var a = autoAnimate(copy, s, out var r); j.slots.Add(s); j.a.Add(a); j.r.Add(r); }
			return j;
		};
		try { autoJob = GameTask.RunInThreadAsync(work); }
		catch (Exception e) { autoJob = null; w.Toast("Couldn't start working it out: " + e.Message); }
	}
	// (the original's autoAnimTick) once the worker is done, its animations go into the gun
	void AutoTick() {
		if (autoJob == null || !autoJob.IsCompleted) return;
		var task = autoJob; autoJob = null;
		if (task.IsFaulted) { w.Toast("Working it out stopped: " + (task.Exception?.InnerException?.Message ?? "something went wrong") + "."); return; }
		var j = task.Result;
		int made = 0, good = 0;
		for (int i = 0; i < j.slots.Count; i++) {
			string note = j.r[i].note;
			if (j.a[i].keys.Count > 0) { D.anims[j.slots[i]] = j.a[i]; made++; if (j.r[i].ok) good++; note += ClashNote(j.r[i]); }
			autoNotes[j.slots[i]] = note;
		}
		if (made > 0) edited = true;
		if (j.slots.Count == 1) {
			autoNote = autoNotes[j.slots[0]]; autoOk = j.r[0].ok;
			if (j.a[0].keys.Count > 0) { R.animSlot = autoSlot; R.animT = 0; R.animPreview = false; }
			w.Toast(autoNote);
		} else {
			autoNote = "";
			w.Toast(sprintf("Made %d of %d animations (%d checked working in the physics). Each one's note is in the list.", made, j.slots.Count, good));
		}
	}

	void AnimSection(Im im) {
		var r = R;
		bool open = im.Section("Animations", r.animEdit);
		AutoTick();
		if (!open) return;
		bool playing = w.PosePlaying;
		if (im.Check("Edit an animation", ref r.animEdit, "On: the hands you drag are the animation's, at the moment on its timeline.\nOff: they're the hold's again.")) { r.animPreview = false; if (!r.animEdit) r.animT = 0; }
		{   // every one the game can work out, in one place
			bool busy = AutoBusy;
			im.Accent("Made for you");
			foreach (string s in SL) {
				bool has = D.anims.TryGetValue(s, out var an0) && an0.keys.Count > 0;
				im.BeginRow("auto" + s);
				im.BeginDisabled(busy || playing);
				if (im.SmallButton((has ? "\u21bb" : "\u2728") + "##auto" + s, has ? "Make it again (replaces its keys; Undo brings them back)" : "Make it for me")) { autoSlot = s; autoNote = ""; StartAuto(new[] { s }); }
				im.EndDisabled();
				im.Text(animSlotName(D, s));
				im.Muted(has ? "made" : "plain");
				if (autoNotes.TryGetValue(s, out var nt)) im.Tip(nt);
				im.EndRow();
			}
			im.BeginDisabled(busy || playing);
			if (im.Button((busy ? "Working them out..." : "\u2728  Make the missing ones") + "###automissing",
			              "Works out working the action, reloading (a fresh magazine, a stripper clip, or rounds one by\none), inspecting and clearing a jam from the gun: hands kept out of the gun, your arms, head and\nbody clear of what moves, each played through the physics to check it does the job.", false, true)) {
				var miss = new List<string>();
				foreach (string s in SL) if (!D.anims.TryGetValue(s, out var a) || a.keys.Count == 0) miss.Add(s);
				if (miss.Count == 0) w.Toast("Every one is made already: the arrows next to them make one again.");
				else StartAuto(miss);
			}
			im.EndDisabled();
		}
		if (!r.animEdit) { im.Muted("Or record your own: reload, inspect, clear a jam, or work a control, with hands you place."); return; }
		var slots = animSlots(D);
		if (!slots.Contains(animBase(r.animSlot))) r.animSlot = slots[0];
		{
			var items = new List<(string value, string text)>();
			foreach (var s in slots) {
				int n = 0, made = 0;
				foreach (var v in animVersions(D, s)) if (D.anims.TryGetValue(v, out var a) && a.keys.Count > 0) { n += a.keys.Count; made++; }
				items.Add((s, animSlotName(D, s) + (made > 1 ? "  (" + made + " versions)" : n > 0 ? "  (" + n + (n == 1 ? " key)" : " keys)") : "  (not animated)")));
			}
			string cur = animBase(r.animSlot);
			if (im.Combo("Animation##aslot", ref cur, items) && cur != animBase(r.animSlot)) { r.animSlot = cur; r.animT = 0; r.animPreview = false; }
		}
		{   // versions of this animation: the game picks one at random each time it plays (a few reloads, for variety)
			var vers = animVersions(D, r.animSlot);
			if (!vers.Contains(r.animSlot)) r.animSlot = vers[0];
			im.BeginRow("versions");
			im.Muted("Version");
			for (int i = 0; i < vers.Count; i++)
				if (im.Button((i + 1) + "##ver" + i, "Make a few versions of this animation and the game picks one at random each time\n(versions with no keys are left out). Each is edited on its own timeline.", vers[i] == r.animSlot)) { r.animSlot = vers[i]; r.animT = 0; r.animPreview = false; }
			bool hasKeys = D.anims.TryGetValue(r.animSlot, out var cur) && cur.keys.Count > 0;
			if (im.SmallButton("+ New", "Another version, empty: record it on its own timeline")) { string v = newAnimVersion(D, r.animSlot); D.anims[v] = new Animation(); r.animSlot = v; r.animT = 0; edited = true; }
			if (hasKeys && im.SmallButton("+ Copy", "Another version starting as a copy of this one, to change a little")) { string v = newAnimVersion(D, r.animSlot); D.anims[v] = cur.Clone(); r.animSlot = v; r.animT = 0; edited = true; }
			if (r.animSlot.Contains('~') && im.SmallButton("Delete##version", "Delete this version (the others stay)")) { D.anims.Remove(r.animSlot); r.animSlot = animBase(r.animSlot); r.animT = 0; edited = true; }
			im.EndRow();
			int madeV = 0;
			foreach (var v in vers) if (D.anims.TryGetValue(v, out var a) && a.keys.Count > 0) madeV++;
			if (madeV > 1) im.Muted(sprintf("%d versions: the game picks one at random each time.", madeV));
		}
		if (canAutoAnimate(r.animSlot)) {   // worked out for you, the hands kept out of the gun, checked in the physics
			bool busy = AutoBusy;
			bool has = D.anims.TryGetValue(r.animSlot, out var a0) && a0.keys.Count > 0;
			im.BeginDisabled(busy || playing);
			if (im.Button((busy ? "Working it out..." : has ? "\u2728  Make it for me (replaces these keys)" : "\u2728  Make it for me") + "###automake",
			              "Works this animation out from the gun: where the hand takes hold, the fingers curled round\nthe part until they touch it, the hand lifted clear of the gun as it comes and goes.\nThen it's played through the physics to check it does the job (the action opens and\ncomes home, a fresh magazine goes in). Change any key afterwards. Undo brings yours back.", false, true)) {
				autoSlot = r.animSlot; autoNote = "";
				StartAuto(new[] { r.animSlot });
			}
			im.EndDisabled();
			if (!busy && autoNote != "" && autoSlot == r.animSlot) { if (autoOk) im.Accent(autoNote); else im.Warn(autoNote); }
		}
		if (!D.anims.TryGetValue(r.animSlot, out var an)) { an = new Animation(); D.anims[r.animSlot] = an; }
		double len = animLength(an), span = Math.Max(Math.Max(2.0, len + 0.5), spans.TryGetValue(r.animSlot, out var sp) ? sp : 0);
		if (an.keys.Count == 0) im.Muted("Not animated yet: on the bench the plain action happens. Move the time slider, then drag a hand: a key is made there. The hands start in the aiming hold.");
		else im.Muted(sprintf("%d %s, %.2f s long. Move the time and drag a hand to add a key; drag one at a key to change it. After the last key the hands stay put while you edit, so the next key starts from there; played, they go back to the hold.", an.keys.Count, an.keys.Count == 1 ? "key" : "keys", len));
		double t = r.animT;
		if (im.Num("Time##atime", ref t, 0.02, "%.2f s", "Where on the timeline the hands are. Drag the word, or type a time.", 0, span)) { r.animT = t; r.animPreview = false; }
		if (an.keys.Count > 0) {   // the keys, marked (the one here in brackets)
			var ks = new List<string>();
			foreach (var k in an.keys) ks.Add(Math.Abs(k.t - r.animT) < 0.03 ? "[" + sprintf("%.2f", k.t) + "]" : sprintf("%.2f", k.t));
			im.Muted("Keys at " + string.Join("  ", ks) + " s");
		}
		{
			double s = span;
			if (im.Num("Timeline", ref s, 0.1, "%.1f s", "How long the timeline is. Make it longer for a longer animation (up to 60 s).\nIt never gets shorter than its last key.")) spans[r.animSlot] = Math.Clamp(s, 0.5, 60.0);
		}
		im.BeginRow("keynav");
		if (im.Button("< Key")) { for (int i = an.keys.Count - 1; i >= 0; i--) if (an.keys[i].t < r.animT - 0.031) { r.animT = an.keys[i].t; break; } r.animPreview = false; }
		if (im.Button((r.animPreview ? "Stop" : "Preview") + "###preview", "Plays the hands only, the gun standing still.")) { r.animPreview = !r.animPreview; if (r.animPreview && r.animT >= len - 1e-3) r.animT = 0; }
		if (im.Button("Key >", "The next key. After the last one: 0.3 s on, ready for the next key\n(the hands stay where the last key left them; drag one to make it).")) {
			bool found = false;
			foreach (var k in an.keys) if (k.t > r.animT + 0.031) { r.animT = k.t; found = true; break; }
			if (!found && an.keys.Count > 0) r.animT = Math.Max(r.animT, an.keys[^1].t) + 0.3;   // past the last key: a moment later, the hands where they were
			r.animPreview = false;
		}
		im.EndRow();
		im.BeginDisabled(an.keys.Count == 0 || playing || w.bench.S == null);
		if (im.Button("Play on the gun", "Runs it for real: gripping hands pull their parts through the physics.\nIf the gun doesn't work that way, it shows (a slide not pulled back far enough won't chamber).", false, true)) {
			r.animPreview = false;
			w.bench.S.design.anims = cloneMap(D.anims);
			sim.playAnim(w.bench.S, r.animSlot, true);   // (this version, not a random one)
			w.bench.running = true;
		}
		im.EndDisabled();
		int ki = partmesh.PoseRig.animKeyAt(an, r.animT);
		if (ki >= 0) KeyEditor(im, an, ki);
		if (ki < 0 && im.Button("Add a key here", "A key at this moment, with the hands and the gun where they are now.\nThen move the gun or drag a hand.", false, true)) { r.editHand(0); edited = true; }
		if (an.keys.Count > 0) {
			if (!confirmClear) { if (im.Button("Clear this animation", null, false, true)) confirmClear = true; }
			else {
				im.Warn("Remove every key? (Undo brings them back.)");
				im.BeginRow("clear");
				if (im.Button("Clear it")) { an.keys.Clear(); r.animT = 0; confirmClear = false; edited = true; }
				if (im.Button("Keep them")) confirmClear = false;
				im.EndRow();
			}
		}
	}

	// the key at the timeline's moment
	void KeyEditor(Im im, Animation an, int ki) {
		var r = R;
		AnimKey k = an.keys[ki];
		im.Heading("This key");
		double kt = k.t;
		if (im.Num("Time##keytime", ref kt, 0.01, "%.2f s", "When the hands get here, from the start.", 0)) {
			k.t = Math.Max(0.0, kt); r.animT = k.t;
			var sorted = an.keys.OrderBy(x => x.t).ToList();   // (stable, as std::stable_sort)
			an.keys.Clear(); an.keys.AddRange(sorted);
			edited = true;
			ki = partmesh.PoseRig.animKeyAt(an, r.animT);
			if (ki < 0) return;
			k = an.keys[ki];
		}
		edited |= im.Check("Firing hand##keyF", ref k.firing.on, "On the gun at this key. Off: away from the gun (it hangs at the side).");
		if (k.firing.on) edited |= im.Check("  grips its part##gripF", ref k.gripF, "From here the hand holds the part it's on and moves it, until a key lets go.");
		edited |= im.Check("Support hand##keyS", ref k.support.on, "On the gun at this key. Off: away from the gun.");
		if (k.support.on) edited |= im.Check("  grips its part##gripS", ref k.gripS, "From here the hand holds the part it's on (a slide, a bolt handle, a catch)\nand moves it, until a key lets go.");
		// which part each gripping hand holds: any moving part (the slide, a bolt, a handle, the magazine, a lever)
		void Holds(string label, bool firing) {
			HandHold h = firing ? k.firing : k.support;
			var items = new List<(string value, string text)>();
			foreach (var b in D.bodies) if (!b.@fixed || b.id == h.part) items.Add((b.id, (string.IsNullOrEmpty(b.name) ? b.id : b.name) + (b.@fixed ? " (fixed: a hand can't move it)" : "")));
			string cur = h.part;
			if (im.Combo(label, ref cur, items, "The part this hand takes hold of and moves from this key on.") && cur != h.part) {
				h.part = cur;
				foreach (var k2 in an.keys) {   // the rest of this hold (until a key lets go) takes the same part
					if (k2.t <= k.t + 1e-9) continue;
					if (!(firing ? k2.gripF : k2.gripS)) break;
					(firing ? k2.firing : k2.support).part = cur;
				}
				edited = true;
			}
		}
		if (k.firing.on && k.gripF) Holds("Firing hand holds##hf", true);
		if (k.support.on && k.gripS) Holds("Support hand holds##hs", false);
		int ev = 0;
		for (int e = 1; e < EVS.Length; e++) if (k.@event == EVS[e]) ev = e;
		int wasEv = ev;
		if (im.Combo("Magazine##aev", ref ev, EV_NAMES, "What happens as the hands reach this key.\nDrop it: the magazine is let go and falls out (or slides out sideways).\n"
		             + "Fresh one in: a full magazine goes into the well.\nClip in hand: a stripper clip of rounds appears in the support hand.\n"
		             + "Strip the rounds in: they go into the magazine one by one, until the next key\n(push the support hand's thumb down over that time).\n"
		             + "Throw the clip away: the empty clip goes.\nLoad a round: one round pushed in by hand (a built-in magazine with room, else the open chamber).\n"
		             + "Fill it up: the built-in magazine topped up.\nLock the slide back: the bolt catch pushed up; the slide or bolt stays back once it's past the catch\n(the gun needs a bolt catch: Operation tab > Bolt catch).\nLet the slide go: the catch pressed down, the slide runs home.") && ev != wasEv) { k.@event = EVS[ev]; edited = true; }
		if (ev >= 3 && ev <= 5) {
			int left = clipAt(D, an, k.t + 1e-6);
			im.Muted(left >= 0 ? sprintf("Clip of %d (Rounds per clip, on the magazine): %d left here", clipSizeOf(D), left) : sprintf("Clip of %d: none in the hand here", clipSizeOf(D)));
		}
		if (im.Section("Arms at this key##karms", false)) {   // elbows, wrists, hands placed off the gun
			im.BeginIndent("karms");
			im.Muted("Firing hand"); ArmFreedom(im, k.firing, "firing", "kf");
			im.Muted("Support hand"); ArmFreedom(im, k.support, "support", "ks");
			im.EndIndent();
		}
		if (im.Section("The gun at this key##kgun", true)) {   // lifted to look at, tipped to see into the port
			im.BeginIndent("kgun");
			im.Muted("Moves the whole gun from where the hold has it, about the firing hand. Hands on it go with it. Or drag the pink Gun dot to move it, and the Aim dot to point it (Shift: roll).");
			edited |= im.Num("Forward##kg0", ref k.gun[0], 1, "%.0f mm", "+ away from you.");
			edited |= im.Num("Up##kg1", ref k.gun[1], 1, "%.0f mm", "+ up.");
			edited |= im.Num("Right##kg2", ref k.gun[2], 1, "%.0f mm", "+ toward the gun's right side.");
			edited |= im.Num("Muzzle up##kg3", ref k.gun[3], 1, "%.0f\u00b0", "+ raises the muzzle.");
			edited |= im.Num("Turn##kg4", ref k.gun[4], 1, "%.0f\u00b0", "+ swings the muzzle to the right.");
			edited |= im.Num("Roll##kg5", ref k.gun[5], 1, "%.0f\u00b0", "+ rolls the top of the gun to the right (to look into a port on the left, roll it right).");
			if (gunMoved(k.gun) && im.Button("Back to the hold##gun", null, false, true)) { for (int q = 0; q < 6; q++) k.gun[q] = 0; edited = true; }
			im.EndIndent();
		}
		if (im.Button("Delete this key", null, false, true)) { an.keys.RemoveAt(ki); edited = true; }
	}
}
