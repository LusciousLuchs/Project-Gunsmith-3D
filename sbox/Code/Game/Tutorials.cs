// Tutorials (ui/tutorials.cpp): short guided lessons, one mechanic at a time.
// Each lesson opens a blank frame and walks through it one small step at a time. A step can point at the button or
// setting it's about (a glowing outline round the panel rows and buttons that carry its words), select the part it
// talks about, and watch for what it asks you to do: when you've done it, it ticks off and moves on by itself.
// You can always go back or skip. Finished lessons are remembered (Settings: tutorialsDone).
// The lessons' words are the original's (Tutorials.Lessons.cs); a step whose check watches something this port
// doesn't have only explains (Next moves on).
using Sandbox;
using CheckFn = System.Func<PolyGun.TutState, PolyGun.TutState, bool>;

namespace PolyGun;

// ---------------------------------------------------------------- what a step can check
// A snapshot of the things steps watch, taken when the step starts, so "do X" means "do X from here".
public sealed class TutState {
	public int bodies, joints, verts, curved;
	public int pins, welds, tracks, springs, fixedParts, controls, solidOff;
	public float yaw, pitch, dist;
	public Vector3 target;
	public bool ortho, xray, cutaway;
	public Mode mode = Mode.Build;
	public int shots, malfs, looseMags, magRounds, looseRounds, selKind;
	public bool seatedMag, chambered;
	public string ignition = "", snap = "", fireMode = "";
	public double cockAt;
	// for building a gun: the parts and settings it needs, recognised by what they are rather than by name
	public int movingParts, heavyMoving, tubeRounds;
	public int carves, carvesAcross, carvesThrough;
	public bool carveTool;
	public bool breechOn, hasFace, hasMuzzle, chamberOk, handFeed, fireControl;
	// the building tools
	public Tool tool;
	public int barrels, mirrors, marks, shapedDepth, textured;
	// posing and animations
	public bool posing, animEdit, animPlaying;
	public string animSlot = "";
	public int animKeys, gripKeys, animEvents;
	// the reworked editor and the newer lessons
	public int selMode, picked, pickedVs, pickedEdges, pickedFaces;
	public bool rotate, refs, sights, energy;
	public int hist, layers, worn, glows, counters, mags, mounts, muzzleBarrels;
	public string colours = "", materials = "", cart = "";
	public double venturi;

	public static TutState Of(Workshop w) {
		var t = new TutState();
		var D = w.doc.design;
		t.bodies = D.bodies.Count; t.joints = D.joints.Count;
		foreach (var b in D.bodies) {
			t.verts += b.pts.Count;
			foreach (double r in b.rad) if (r > 0.01) t.curved++;
			foreach (double q in b.bulge) if (Math.Abs(q) > 0.01) t.curved++;
			if (b.smooth > 0) t.curved++;
			if (b.@fixed) t.fixedParts++;
			if (b.ctrl != "none") t.controls++;
			if (b.layer == "none") t.solidOff++;
			if (!string.IsNullOrEmpty(b.weld)) t.welds++;
			foreach (var c in b.carves) {
				t.carves++;
				double l = Math.Sqrt(c.dx * c.dx + c.dy * c.dy + c.dz * c.dz);
				if (l > 0 && Math.Abs(c.dz) / l < 0.7) t.carvesAcross++;
				if (c.depth <= 0) t.carvesThrough++;
			}
		}
		foreach (var b in D.bodies) if (!b.@fixed && !b.magazine) { t.movingParts++; if (b.mass >= 250) t.heavyMoving++; }
		{
			var br = D.breech;
			t.breechOn = br.on; t.hasFace = br.on && br.hasFace; t.hasMuzzle = br.on && br.hasMuzzle;
			int ci = D.bodyIndex(br.chamber);
			t.chamberOk = br.on && ci >= 0 && D.bodies[ci].@fixed && br.chamber != "frame";
			t.handFeed = br.on && br.feedMode == "single" && br.physicalFeed;
			t.fireControl = br.on && hasFireControl(D);
		}
		foreach (var j in D.joints) {
			if (j.type == "pin") t.pins++;
			if (j.type == "track") t.tracks++;
			if (j.type == "spring") t.springs++;
		}
		foreach (var b in D.bodies) {
			if (b.barrel.on) t.barrels++;
			if (!string.IsNullOrEmpty(b.mirror)) t.mirrors++;
			t.marks += b.marks.Count;
			if (depthShaped(b)) t.shapedDepth++;
			if (!string.IsNullOrEmpty(b.texture)) t.textured++;
		}
		t.tool = w.tool;
		t.posing = w.mode == Mode.Pose;
		if (w.rig != null) { t.animEdit = w.rig.animEdit; t.animSlot = w.rig.animSlot ?? ""; }
		foreach (var kv in D.anims) {
			t.animKeys += kv.Value.keys.Count;
			foreach (var k in kv.Value.keys) { if (k.gripF || k.gripS) t.gripKeys++; if (!string.IsNullOrEmpty(k.@event)) t.animEvents++; }
		}
		t.selMode = w.selMode; t.rotate = w.tool == Tool.Rotate;
		t.picked = w.sel >= 0 ? 1 + w.selMore.Count : 0;
		t.pickedVs = w.selVs.Count; t.pickedEdges = w.selEdges.Count; t.pickedFaces = w.selFaces.Count;
		t.hist = w.doc.HistLabels.Count; t.layers = D.layers.Count; t.refs = w.showRefs; t.sights = D.sights.on; t.energy = D.energy.on;
		foreach (var b in D.bodies) {
			t.colours += b.color + ";"; t.materials += b.material + ";";
			if (b.wear > 0) t.worn++;
			if (b.glows) t.glows++;
			if (b.counter) t.counters++;
			if (b.magazine) t.mags++;
			t.mounts += b.mounts.Count + (b.rail.on ? 1 : 0);
			if (b.barrel.muzzle()) t.muzzleBarrels++;
		}
		t.cart = D.breech.cart.name; t.venturi = D.breech.on ? D.breech.venturi : 0;
		t.yaw = w.yaw; t.pitch = w.pitch; t.dist = w.dist; t.target = w.target;
		t.carveTool = w.tool == Tool.Holes;
		t.ortho = w.ortho; t.xray = w.xray; t.cutaway = w.cutaway; t.mode = w.mode; t.selKind = w.sel >= 0 ? 1 : w.selJoint >= 0 ? 2 : 0;
		t.ignition = D.breech.ignition; t.fireMode = D.breech.fireMode; t.cockAt = D.breech.cockAt;
		t.snap = w.doc.LastSnap ?? "";
		var S = w.mode != Mode.Build ? w.bench?.S : null;
		if (S != null) {
			t.shots = S.shots; t.chambered = S.chambered;
			for (int m = 1; m < S.malfCount.Length; m++) t.malfs += S.malfCount[m];
			t.seatedMag = sim.seatedMag(S) != null;
			foreach (var b in S.bodies) {
				if (b.gone) continue;
				if (b.isMag) { t.magRounds += b.rounds; if (b.loose) t.looseMags++; }
				if (b.builtInMag) t.tubeRounds += b.rounds;
			}
			t.looseRounds = sim.looseRounds(S);
			t.animPlaying = sim.animPlaying(S);
		}
		return t;
	}
}

public sealed class Step {
	public string title, text;
	public CheckFn done;              // ticks the step off (and moves on) when it returns true
	public string tryIt;              // the short "do this" line
	public string target;             // what to point at, "a|b" for either
	public string part, spring;       // part id to select and show (or the spring on it)
	public int tab = -1;              // designer panel tab (the original's numbers: 0 Part, 1 Parts, 2 Operation, 3 Layers, 5 Bolt, 6 Look)
	public int mode = -1;             // 0 the designer, 1 the bench, when the step starts
	public Action helper;             // "Do it for me": makes the step's part or setting, for anyone stuck
	public bool sideView;
	public string act, stage;         // a working-action lesson's step: which action, and which of its stages
	public Step(string t, string x) { title = t; text = x; }
	// (a check this port can't watch is null: the step only explains, and Next moves on)
	public Step Check(CheckFn c, string t) { done = c; tryIt = c != null ? t : null; return this; }
	public Step At(string w) { target = w; return this; }
	public Step Show(string id) { part = id; return this; }
	public Step ShowSpring(string id) { spring = id; return this; }
	public Step OnTab(int t) { tab = t; return this; }
	public Step Bench() { mode = 1; return this; }
	public Step Designer() { mode = 0; return this; }
	public Step DoIt(Action h) { helper = h; return this; }
	public Step Side() { sideView = true; return this; }
	public Step Builds(string a, string s, string t, Tutorials host) { act = a; stage = s; done = Tutorials.stageDone; tryIt = t; helper = host.HelpStage; return this; }
}

public sealed class Lesson {
	public string id, title, blurb, example;
	public List<Step> steps;
	public Lesson(string id, string title, string blurb, string example, Step[] steps) { this.id = id; this.title = title; this.blurb = blurb; this.example = example; this.steps = new List<Step>(steps); }
}

public sealed partial class Tutorials {
	readonly Workshop w;
	public readonly List<Lesson> lessons;
	public int lesson = -1, step = 0;
	public bool showList;
	public int wantTab = -1;          // the designer panel's tab to open (DesignPanel picks it up)
	TutState was;
	public bool stepDone;
	float doneAt, enteredAt;
	static Tutorials current;         // (for stageDone, a check that needs the lesson in progress)

	public Tutorials(Workshop w) { this.w = w; lessons = Make(); }

	public Lesson Now => lesson >= 0 && lesson < lessons.Count ? lessons[lesson] : null;
	public Step StepNow => Now != null && step >= 0 && step < Now.steps.Count ? Now.steps[step] : null;

	// the headings the lesson list is sorted under: the first lesson of each group
	public static string GroupStarting(string id) => id switch {
		"camera" => "Start here", "moretools" => "Building", "breech" => "Making it fire", "act_blowback" => "Working actions",
		"bench" => "Testing and playing", "launchers" => "Bigger and stranger", _ => null };

	// ---------------------------------------------------------------- the working-action lessons
	// a step is done once its stage is in the gun (made by hand or for you), and "Do it for me" makes it with the same
	// builders the tests check fire and cycle
	public static bool stageDone(TutState was, TutState now) => current != null && current.CurrentStageDone();
	public bool CurrentStageDone() { var st = StepNow; return st != null && st.act != null && st.stage != null && actlessons.done(w.doc.design, st.act, st.stage); }
	public void HelpStage() {
		var st = StepNow;
		if (st == null || st.act == null || st.stage == null) return;
		if (w.mode != Mode.Build) w.SetMode(Mode.Build);
		string why = actlessons.build(w.doc.design, st.act, st.stage);
		if (!string.IsNullOrEmpty(why)) { w.Toast(why); return; }
		w.doc.nextLabel = "Lesson: " + st.title;
		w.doc.Commit(w.sel);
	}

	// ---------------------------------------------------------------- progress
	public static bool IsDone(string id) => Prefs.IsDone(id);
	public int DoneCount() { int n = 0; foreach (var l in lessons) if (IsDone(l.id)) n++; return n; }

	// ---------------------------------------------------------------- moving through a lesson
	public void EnterStep(int s) {
		var L = Now;
		if (L == null) return;
		step = Math.Clamp(s, 0, L.steps.Count - 1);
		var st = L.steps[step];
		if (st.mode == 0 && w.mode != Mode.Build) w.SetMode(Mode.Build);
		if (st.mode == 1 && w.mode != Mode.Test) w.SetMode(Mode.Test);
		if ((st.part != null || st.spring != null) && w.mode == Mode.Test) w.SetMode(Mode.Build);   // parts are shown in the designer
		if (st.part != null) {
			int i = w.doc.design.bodyIndex(st.part);
			if (i >= 0) { w.SelectPart(i); wantTab = 0; }
		}
		if (st.spring != null)
			for (int j = 0; j < w.doc.design.joints.Count; j++) {
				var jd = w.doc.design.joints[j];
				if (jd.type == "spring" && (jd.a == st.spring || jd.b == st.spring)) { w.SelectPart(-1); w.selJoint = j; wantTab = 0; break; }
			}
		if (st.tab >= 0) wantTab = PortTab(st.tab);
		if (st.sideView && !w.ortho) { w.SnapView(ViewDir.Right); w.FitView(); }
		was = TutState.Of(w);
		stepDone = false;
		enteredAt = Time.Now;
	}
	// the original's tab numbers in this port's panel (Part, Look, Operation, Parts, Layers): the Magazine and Bolt
	// tabs are in Operation here, as they are in the original since 0.10.16
	static int PortTab(int t) => t switch { 0 => 0, 1 => 3, 2 => 2, 3 => 4, 4 => 2, 5 => 2, 6 => 1, _ => 0 };

	public void Start(int i) {
		if (i < 0 || i >= lessons.Count) return;
		var L = lessons[i];
		showList = false;
		if (w.mode != Mode.Build) w.SetMode(Mode.Build);
		// a blank frame, as a step that can be undone: Ctrl+Z brings the design back
		w.doc.design = loadPreset("blank");
		w.doc.fileName = "";
		w.doc.nextLabel = "Lesson: " + L.title;
		w.doc.Commit();
		w.Loaded();
		w.Toast("Opened a blank frame for the lesson \"" + L.title + "\". Ctrl+Z brings back your design.");
		if (L.example == "barrel") AddLessonBarrel();
		lesson = i;
		current = this;
		EnterStep(0);
	}
	public void Close() { lesson = -1; }

	// every frame: tick the step off when it's done, and move on 1.2 s later
	public void Tick() {
		var L = Now;
		if (L == null) return;
		current = this;
		var st = L.steps[step];
		bool last = step + 1 >= L.steps.Count;
		if (st.done != null && !stepDone && st.done(was, TutState.Of(w))) { stepDone = true; doneAt = Time.Now; }
		if (stepDone && !last && Time.Now - doneAt > 1.2f) EnterStep(step + 1);
	}
	// what to point at now ("" when the step is done)
	public string Target => StepNow != null && !stepDone ? StepNow.target ?? "" : "";

	// Next (or Skip, or Finish)
	public void Next() {
		var L = Now;
		if (L == null) return;
		if (step + 1 >= L.steps.Count) {
			Prefs.MarkDone(L.id);
			lesson = -1;
			w.Toast("Finished \"" + L.title + "\".");
			showList = true;
		} else EnterStep(step + 1);
	}
	public void Back() { if (step > 0) EnterStep(step - 1); }

	// ---------------------------------------------------------------- what steps watch for
	static readonly CheckFn orbited = (w, n) => Math.Abs(n.yaw - w.yaw) + Math.Abs(n.pitch - w.pitch) > 17f;   // (0.3 radians)
	static readonly CheckFn zoomed = (w, n) => Math.Abs(n.dist - w.dist) > w.dist * 0.15f;
	static readonly CheckFn panned = (w, n) => (n.target - w.target).Length > 0.4f;   // (10 mm)
	static readonly CheckFn sideToggled = (w, n) => n.ortho != w.ortho;
	static readonly CheckFn lookInside = (w, n) => n.xray != w.xray || n.cutaway != w.cutaway;
	static readonly CheckFn onBench = (w, n) => n.mode == Mode.Test;
	static readonly CheckFn newPart = (w, n) => n.bodies > w.bodies;
	static readonly CheckFn rounded = (w, n) => n.curved > w.curved;
	static readonly CheckFn newPin = (w, n) => n.pins > w.pins;
	static readonly CheckFn newWeld = (w, n) => n.welds > w.welds;
	static readonly CheckFn newTrack = (w, n) => n.tracks > w.tracks;
	static readonly CheckFn newSpring = (w, n) => n.springs > w.springs;
	static readonly CheckFn fired = (w, n) => n.shots > w.shots;
	static readonly CheckFn firedTwice = (w, n) => n.shots >= w.shots + 2;
	static readonly CheckFn firedThree = (w, n) => n.shots >= w.shots + 3;
	static readonly CheckFn newCarve = (w, n) => n.carves > w.carves;
	static readonly CheckFn roundsHandled = (w, n) => n.looseRounds > w.looseRounds || n.magRounds > w.magRounds;
	// the building tools
	static readonly CheckFn newBarrel = (w, n) => n.barrels > w.barrels;
	static readonly CheckFn newMirror = (w, n) => n.mirrors > w.mirrors;
	static readonly CheckFn newMark = (w, n) => n.marks > w.marks;
	static readonly CheckFn finished = (w, n) => n.textured > w.textured;
	static readonly CheckFn facesPushed = (w, n) => n.tool == Tool.Push && n.snap != w.snap;
	// posing and animations
	static readonly CheckFn posingNow = (w, n) => n.posing;
	static readonly CheckFn poseChanged = (w, n) => n.posing && n.snap != w.snap;
	static readonly CheckFn editingAnim = (w, n) => n.animEdit;
	static readonly CheckFn reloadPicked = (w, n) => n.animEdit && n.animSlot == "reload";
	static readonly CheckFn newKey = (w, n) => n.animKeys > w.animKeys;
	static readonly CheckFn newEvent = (w, n) => n.animEvents > w.animEvents;
	static readonly CheckFn animPlayed = (w, n) => n.animPlaying;
	// shaping, joining and the newer lessons
	static readonly CheckFn movedPart = (w, n) => n.tool == Tool.Move && n.snap != w.snap && n.bodies == w.bodies;
	static readonly CheckFn pickedPoints = (w, n) => n.selMode == 1 && n.pickedVs > 0;
	static readonly CheckFn pickedEdges = (w, n) => n.selMode == 2 && n.pickedEdges > 0;
	static readonly CheckFn pickedFaces = (w, n) => n.selMode == 3 && n.pickedFaces > 0;
	static readonly CheckFn turnedOrScaled = (w, n) => (n.rotate || n.tool == Tool.Scale) && n.snap != w.snap;
	static readonly CheckFn severalPicked = (w, n) => n.picked >= 2;
	static readonly CheckFn undid = (w, n) => n.hist < w.hist;
	static readonly CheckFn newJoint = (w, n) => n.joints > w.joints;
	static readonly CheckFn newLayer = (w, n) => n.layers > w.layers;
	static readonly CheckFn refsOpen = (w, n) => n.refs;
	static readonly CheckFn recoloured = (w, n) => n.colours != w.colours && n.bodies == w.bodies;
	static readonly CheckFn newMaterial = (w, n) => n.materials != w.materials && n.bodies == w.bodies;
	static readonly CheckFn worn = (w, n) => n.worn > w.worn;
	static readonly CheckFn glowing = (w, n) => n.glows > w.glows;
	static readonly CheckFn counterMade = (w, n) => n.counters > w.counters;
	static readonly CheckFn newCartridge = (w, n) => n.cart != w.cart;
	static readonly CheckFn newMagazine = (w, n) => n.mags > w.mags;
	static readonly CheckFn sightsOn = (w, n) => n.sights;
	static readonly CheckFn newMount = (w, n) => n.mounts > w.mounts;
	static readonly CheckFn venting = (w, n) => n.venturi > 0;
	static readonly CheckFn newMuzzleBarrel = (w, n) => n.muzzleBarrels > w.muzzleBarrels;
	static readonly CheckFn energyOn = (w, n) => n.energy;
	// building a gun
	static readonly CheckFn newFixed = (w, n) => n.fixedParts > w.fixedParts;
	static readonly CheckFn newMoving = (w, n) => n.movingParts > w.movingParts;
	static readonly CheckFn heavyBolt = (w, n) => n.heavyMoving > 0;
	static readonly CheckFn faceSet = (w, n) => n.hasFace;
	static readonly CheckFn muzzleSet = (w, n) => n.hasMuzzle;
	static readonly CheckFn chamberSet = (w, n) => n.chamberOk;
	static readonly CheckFn handFed = (w, n) => n.handFeed;
	static readonly CheckFn reloaded = (w, n) => n.mode == Mode.Test && n.chambered;
	static readonly CheckFn fcgSet = (w, n) => n.fireControl;
	// what the original watches that this port doesn't have: the Measure tool's line, Wiggle, the live stability
	// check, the 3D vertices tool and the 3D round designer (those steps only explain)
	static readonly CheckFn measuredIt = null, wiggling = null, liveChecked = null, meshing = null, round3dOpen = null;

	// ---------------------------------------------------------------- "Do it for me"
	// each makes its piece where it fits whatever is already there (the player's own parts, if drawn)
	struct Box { public double x0, y0, x1, y1; public double cx => (x0 + x1) / 2; public double cy => (y0 + y1) / 2; }
	static Box BoxOf(BodyDef b) {
		var r = new Box { x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9 };
		foreach (var p in b.pts) { r.x0 = Math.Min(r.x0, p.x); r.y0 = Math.Min(r.y0, p.y); r.x1 = Math.Max(r.x1, p.x); r.y1 = Math.Max(r.y1, p.y); }
		return r;
	}
	static List<V2> RectPts(double x0, double y0, double x1, double y1) => new() { new V2(x0, y0), new V2(x1, y0), new V2(x1, y1), new V2(x0, y1) };
	Design D => w.doc.design;
	int FramePart() { int i = D.bodyIndex("frame"); if (i >= 0) return i; for (int k = 0; k < D.bodies.Count; k++) if (D.bodies[k].@fixed) return k; return -1; }
	int BarrelPart() {   // the longest fixed part that isn't the frame
		int best = -1, f = FramePart(); double bw = 0;
		for (int k = 0; k < D.bodies.Count; k++) {
			if (!D.bodies[k].@fixed || k == f) continue;
			var b = BoxOf(D.bodies[k]);
			if (b.x1 - b.x0 > bw && b.x1 - b.x0 > 2 * (b.y1 - b.y0)) { bw = b.x1 - b.x0; best = k; }
		}
		return best;
	}
	int BoltPart() { for (int k = D.bodies.Count - 1; k >= 0; k--) if (!D.bodies[k].@fixed && !D.bodies[k].magazine) return k; return -1; }
	Box BarrelBox() { int i = BarrelPart(); return i >= 0 ? BoxOf(D.bodies[i]) : new Box { x0 = 120, y0 = 22, x1 = 300, y1 = 38 }; }
	BodyDef AddPart(string name, List<V2> pts, bool isFixed, double thick, string color) {
		var b = new BodyDef { id = Building.Uid(D), name = name, @fixed = isFixed, layer = "ABC", thick = thick, color = color, pts = pts };
		fixShape(b);
		D.bodies.Add(b);
		return b;
	}
	void Commit() { w.doc.Commit(w.sel); }
	void helpBarrel() { if (BarrelPart() < 0) AddPart("Barrel", RectPts(120, 22, 300, 38), true, 16, "#c9ccd2"); Commit(); }
	void helpBolt() {
		int i = BoltPart();
		if (i < 0) { var bb = BarrelBox(); double bore = bb.cy; AddPart("Bolt", RectPts(bb.x0 - 60, bore - 10, bb.x0, bore + 3), false, 14, "#3f7fe0").mass = 400; }
		else D.bodies[i].mass = 400;
		Commit();
	}
	void helpTrack() {
		int i = BoltPart(), f = FramePart();
		if (i < 0) { helpBolt(); i = BoltPart(); }
		var bo = BoxOf(D.bodies[i]); var bb = BarrelBox();
		double y = Math.Clamp(bb.cy - 3, bo.y0 + 1, bo.y1 - 1), cx = bo.cx;
		var j = new JointDef { type = "track", a = D.bodies[i].id, b = f >= 0 ? D.bodies[f].id : "world", p = new V2(cx, y), lockRot = true };
		j.path = new List<V2> { new V2(cx - 50, y), new V2(cx, y) };
		D.joints.Add(j);
		Commit();
	}
	void helpFace() {
		var br = D.breech; int i = BoltPart();
		if (!br.on) { br = new BreechDef(); br.on = true; D.breech = br; }
		var bb = BarrelBox();
		if (i >= 0) { br.breech = D.bodies[i].id; br.face = new V2(BoxOf(D.bodies[i]).x1, bb.cy); }
		else br.face = new V2(bb.x0, bb.cy);
		br.hasFace = true;
		Commit();
	}
	void helpMuzzle() { if (!D.breech.on) helpFace(); var bb = BarrelBox(); D.breech.muzzle = new V2(bb.x1, bb.cy); D.breech.hasMuzzle = true; Commit(); }
	void helpChamber() { if (!D.breech.on) helpFace(); int b = BarrelPart(); if (b >= 0) D.breech.chamber = D.bodies[b].id; Commit(); }
	void helpFeed() { if (!D.breech.on) helpFace(); D.breech.feedMode = "single"; D.breech.physicalFeed = true; D.breech.loaded = true; Commit(); }
	void helpFcg() {   // the frame carries the fire control group (the trigger, sear and hammer, nothing drawn)
		foreach (var b in D.bodies) b.fcg = b.id == "frame";
		bool any = false; foreach (var b in D.bodies) any |= b.fcg;
		if (!any) foreach (var b in D.bodies) if (b.@fixed) { b.fcg = true; break; }
		D.breech.ignition = "button";
		Commit();
	}
	void helpEjector() {
		int i = BoltPart();
		if (i < 0) return;
		var bo = BoxOf(D.bodies[i]);
		double travel = 50;
		foreach (var j in D.joints) if (j.type == "track" && j.a == D.bodies[i].id && j.path.Count >= 2) travel = Math.Abs(j.path[^1].x - j.path[0].x);
		double front = bo.x1 - travel + 12;   // the bolt's face when it's all the way open, plus a little: the case meets it just before
		AddPart("Ejector", RectPts(front - 4, bo.y1 + 0.6, front, bo.y1 + 5), true, 4, "#3f4654");
		Commit();
	}
	void helpMovingBlock() { helpTrack(); }   // a heavy block on a track: something that moves

	// the lessons about firing open with a barrel drawn on the blank frame (as the Barrel tool draws it), so the
	// Operation tab has a firing system to show: not an example gun, just the one part they're about
	public void AddLessonBarrel() {
		foreach (var b in D.bodies) if (b.barrel.on) return;
		int f = FramePart();
		var fb = f >= 0 ? BoxOf(D.bodies[f]) : new Box { x0 = 0, y0 = 60, x1 = 200, y1 = 80 };
		var cart = D.breech.on ? D.breech.cart : cartridgePresets()[0];
		double y = fb.y0 - 8.5;   // (resting on the frame's top)
		var br = makeBarrelPart(new V2(fb.cx, y), new V2(fb.x1 + 30, y), cart, BK_RIFLED);
		br.id = Building.Uid(D); br.name = "Barrel"; br.nameAuto = true;
		D.bodies.Add(br);
		syncBarrels(D);
		w.SelectPart(D.bodies.Count - 1);
		w.doc.nextLabel = "Lesson: a barrel";
		Commit();
	}

	// ---------------------------------------------------------------- pointing at things
	// a step's anchors and the words on the buttons and rows they mean in this port's panels
	public static readonly Dictionary<string, string[]> ANCHORS = new() {
		["view:fit"] = new[] { "Fit" }, ["view:side"] = new[] { "Side view", "View" }, ["view:xray"] = new[] { "X-ray" }, ["view:cutaway"] = new[] { "Cutaway" },
		["undo"] = new[] { "Undo" }, ["dock:history"] = new[] { "History" }, ["dock:refs"] = new[] { "Pictures" }, ["snap"] = new[] { "Snap" },
		["mode:test"] = new[] { "Test bench" }, ["mode:pose"] = new[] { "Pose" }, ["mode:wiggle"] = new[] { "Wiggle" },
		["tool:Rectangle"] = new[] { "Block" }, ["tool:Select"] = new[] { "Move" }, ["tool:Faces"] = new[] { "Push/pull" }, ["tool:Circle"] = new[] { "Circle" },
		["tool:Barrel"] = new[] { "Barrel" }, ["tool:Carve"] = new[] { "Holes" }, ["tool:Pin"] = new[] { "Pin" }, ["tool:Track"] = new[] { "Track" },
		["tool:Spring"] = new[] { "Spring" }, ["tool:Weld"] = new[] { "Weld" }, ["tool:Rotate"] = new[] { "Rotate" }, ["tool:Scale"] = new[] { "Scale" },
		["tool:Measure"] = new[] { "Measure" }, ["tool:Knife"] = new[] { "Knife" }, ["tool:Mirror"] = new[] { "Mirror" }, ["tool:Engrave"] = new[] { "Engrave" },
		["tool:Rail"] = new[] { "Rail" }, ["tool:Mount"] = new[] { "Mount" }, ["tool:Polygon"] = new[] { "Outline" }, ["tool:3D"] = new[] { "3D vertices" },
		["sel:Part"] = new[] { "Part" }, ["sel:Points"] = new[] { "Points" }, ["sel:Edges"] = new[] { "Edges" }, ["sel:Faces"] = new[] { "Faces" },
		["part:size"] = new[] { "Size and place" }, ["part:corners"] = new[] { "Corners and edges" }, ["part:fixed"] = new[] { "Fixed" }, ["part:bolt"] = new[] { "Bolt" },
		["part:fcg"] = new[] { "Fire control group" }, ["part:counter"] = new[] { "Ammo counter" }, ["part:mass"] = new[] { "Mass" }, ["part:surface"] = new[] { "Surface", "Finish" },
		["tab:Firing"] = new[] { "Operation" }, ["tab:Energy"] = new[] { "Energy" }, ["tab:Layers"] = new[] { "Layers" },
		["firing:add"] = new[] { "Add a firing system" }, ["firing:chamber"] = new[] { "Chamber" }, ["firing:breechface"] = new[] { "Breech and barrel" },
		["firing:muzzle"] = new[] { "Breech and barrel" }, ["firing:cartridge"] = new[] { "Cartridge" }, ["firing:feeding"] = new[] { "Feeding", "Feeds from" },
		["firing:physical"] = new[] { "Rounds and cases" }, ["firing:control"] = new[] { "Fire control" }, ["firing:gas"] = new[] { "Gas" },
		["firing:sights"] = new[] { "Sights" }, ["firing:boltcatch"] = new[] { "Bolt catch" }, ["firing:vent"] = new[] { "Vent" }, ["firing:round3d"] = new[] { "Design it in 3D" },
		["mag:lips"] = new[] { "Lips let go at" }, ["mag:release"] = new[] { "Released by" }, ["mag:spring"] = new[] { "Spring strength" }, ["mag:roundpath"] = new[] { "Round path" },
		["motion:section"] = new[] { "How it moves" }, ["motion:slides"] = new[] { "Slides" }, ["motion:pin"] = new[] { "Turns on a pin" }, ["motion:stable"] = new[] { "Is it stable?" },
		["look:colour"] = new[] { "Colour" }, ["look:material"] = new[] { "Material" }, ["look:wear"] = new[] { "Rust and grime" }, ["look:glow"] = new[] { "Glow" },
		["barrel:cart"] = new[] { "Cartridge" }, ["barrel:kinds"] = new[] { "Rifled", "Smooth bore", "Musket", "Rifled musket" },
		["circle:ways"] = new[] { "Lengthwise (rod)", "Round plate", "Hollow (tube)" },
		["carve:shape"] = new[] { "Round", "Square" }, ["carve:through"] = new[] { "Right through" },
		["file:new"] = new[] { "New" }, ["file:save"] = new[] { "Save" },
		["anim:section"] = new[] { "Animations" }, ["anim:edit"] = new[] { "Edit an animation" },
		["pose:holds"] = new[] { "Hands and shoulder" }, ["pose:fingers"] = new[] { "Fingers" },
		["fire"] = new[] { "Fire" }, ["bench:reliability"] = new[] { "Reliability" }, ["bench:fitting"] = new[] { "Attachments" },
	};
	// the words to glow round, for the step in progress
	public HashSet<string> GlowWords() {
		var r = new HashSet<string>();
		foreach (var a in Target.Split('|', StringSplitOptions.RemoveEmptyEntries))
			if (ANCHORS.TryGetValue(a, out var ws)) foreach (var s in ws) r.Add(s);
		return r;
	}

	// ---------------------------------------------------------------- the lesson list (tutorialsWindow)
	public void DrawList(Im im) {
		im.Heading("Tutorials");
		im.Muted($"  {DoneCount()} of {lessons.Count} done");
		im.Muted("Short lessons, a few minutes each. Start at the top, or pick what you need.");
		for (int i = 0; i < lessons.Count; i++) {
			var L = lessons[i];
			string g = GroupStarting(L.id);
			if (g != null) im.Accent(g);
			bool done = IsDone(L.id);
			string head = (done ? "\u2713" : (i + 1).ToString()) + "   " + L.title + "   (" + L.steps.Count + " steps)\n" + L.blurb;
			if (im.Selectable(head + "##lesson" + i, false)) { Start(i); return; }
		}
		if (im.Button("Close##tutlist")) showList = false;
	}

	// ---------------------------------------------------------------- the lesson in progress (tutorialPanel)
	public void DrawCard(Im im) {
		var L = Now;
		if (L == null) return;
		var st = L.steps[step];
		bool last = step + 1 >= L.steps.Count;
		string dots = "";
		for (int k = 0; k < L.steps.Count; k++) dots += k < step ? "\u25CF" : k == step ? "\u25C9" : "\u25CB";
		im.Muted(L.title + "    " + dots);
		im.Heading(st.title);
		im.Text(st.text);
		if (st.tryIt != null) {
			if (stepDone) im.Accent("\u2713  Nice!");
			else im.Accent("\u261B  " + st.tryIt);
		}
		if (st.helper != null && !stepDone) {
			if (im.SmallButton("Do it for me", "Makes this step's part or setting for you, so you can carry on.")) st.helper();
		}
		im.BeginRow("tutnav");
		if (step > 0 && im.Button("\u2190##tutback")) Back();
		bool primary = st.tryIt == null || stepDone;   // a step that only explains: Next is the thing to press
		if (im.Button((last ? "Finish  \u2713" : primary ? "Next  \u2192" : "Skip  \u2192") + "###tutnext", null, primary)) Next();
		if (im.Button("Lessons##tutlessons")) showList = true;
		if (im.Button("\u2715##tutclose", "Close the lesson")) Close();
		im.EndRow();
	}
}
