// The view's own controls (app/view.cpp, app/input.cpp, the dock's view buttons in toolbar.cpp): orthographic or
// perspective, looking straight at a side (number pad: 1 front, 3 right, 7 top, 5 orthographic; Ctrl the opposite
// side; V the side view, again for perspective), X-ray (parts marked see-through drawn as ghosts) and cutaway (the near
// skin drawn as a ghost), the hover help line, and the settings that change how the mouse turns and zooms the view.
using Sandbox;

namespace PolyGun;

public enum ViewDir { Right, Left, Top, Bottom, Front, Back }

public sealed partial class Workshop {
	public bool ortho;                    // no perspective: what you see keeps its size whatever its distance
	public bool xray = true, cutaway;     // see-through parts as ghosts; the near-side parts as ghosts
	public Tutorials tut;                 // the lessons (Tutorials.cs)

	// ---------------------------------------------------------------- at start and every frame
	void ViewStart() {
		if (!Prefs.loaded) Prefs.Load();
		Prefs.ToWorkshop(this);
		tut ??= new Tutorials(this);
	}
	void ViewFrame() {
		Prefs.Sync(this);
		if (keyLight != null) { var l = keyLight.GetComponent<DirectionalLight>(); if (l != null && l.Shadows != Prefs.shadows) l.Shadows = Prefs.shadows; }
		var ao = Cam?.GameObject?.GetComponent<AmbientOcclusion>();
		if (ao != null) { float k = Prefs.ao ? 0.8f : 0; if (ao.Intensity != k) ao.Intensity = k; }
		RefsDraw();
		HoverHelp();
		tut?.Tick();
	}
	// how long the designer waits between autosaves (Settings > Designer > Autosave)
	float AutosaveEvery => Prefs.autosave switch { 1 => 60, 2 => 300, 3 => float.MaxValue, _ => 5 };

	// ---------------------------------------------------------------- the camera
	// Orthographic keeps what you see the same size as it was (the height of the view is what the perspective camera
	// sees at the target's distance), so turning it on and off doesn't jump
	public void SetOrtho(bool on) { ortho = on; }
	float FovNow => Cam != null ? Cam.FieldOfView : 60;
	public float OrthoHeight => (float)(dist * 2 * Math.Tan(Math.PI / 180 * FovNow / 2));
	void OrthoApply(CameraComponent cam, Rotation rot) {
		cam.Orthographic = ortho && mode != Mode.Pose;
		if (!cam.Orthographic) return;
		cam.OrthographicHeight = OrthoHeight;
		cam.WorldPosition = target - rot.Forward * (dist + 200);   // (well back: nothing in front of the target is cut off)
		cam.ZNear = 1;
		cam.ZFar = MathF.Max(2000f, dist * 40f);
	}
	// look straight at a side (snapView): orthographic on, as the original
	public void SnapView(ViewDir v) {
		switch (v) {
			case ViewDir.Right: yaw = 90; pitch = 0; break;
			case ViewDir.Left: yaw = -90; pitch = 0; break;
			case ViewDir.Top: yaw = 90; pitch = 90; break;
			case ViewDir.Bottom: yaw = 90; pitch = -90; break;
			case ViewDir.Front: yaw = 180; pitch = 0; break;
			case ViewDir.Back: yaw = 0; pitch = 0; break;
		}
		if (mode == Mode.Pose && rig != null) target = Space.FromDraw(rig.gunMidWorld().x, rig.gunMidWorld().y, rig.gunMidWorld().z);
		ortho = true;
	}
	static float Wrap(float a) { a %= 360; if (a > 180) a -= 360; if (a <= -180) a += 360; return a; }
	public bool SideOn => MathF.Abs(Wrap(yaw - 90)) < 1e-3f && MathF.Abs(pitch) < 1e-3f;
	// V: the side view (orthographic); in it already, back to perspective
	public void VKey() { if (ortho && SideOn) SetOrtho(false); else SnapView(ViewDir.Right); }

	// the mouse buttons that turn and slide the view (Settings > Designer > Camera: Orbit with)
	int OrbitBtn => Prefs.orbitMiddle ? 2 : 1;
	int PanBtn => Prefs.orbitMiddle ? 1 : 2;
	int OrbitOrPan(int button) => button == OrbitBtn ? 1 : 2;
	float ZoomSteps(float w) => w * (float)Prefs.zoomSpeed * (Prefs.invertZoom ? -1 : 1);

	// ---------------------------------------------------------------- keys
	// number pad as in most 3D programs, X-ray and cutaway; not while a number is being typed for a drag
	bool ViewKeys() {
		if (RefKeys()) return true;
		if (moveTyped == "" && typedNum == "") {
			if (Input.Keyboard.Pressed("KP_5")) { SetOrtho(!ortho); return true; }
			if (Input.Keyboard.Pressed("KP_1")) { SnapView(Ctrl ? ViewDir.Back : ViewDir.Front); return true; }
			if (Input.Keyboard.Pressed("KP_3")) { SnapView(Ctrl ? ViewDir.Left : ViewDir.Right); return true; }
			if (Input.Keyboard.Pressed("KP_7")) { SnapView(Ctrl ? ViewDir.Bottom : ViewDir.Top); return true; }
		}
		if (mode == Mode.Pose || Ctrl) return false;
		if (Input.Keyboard.Pressed("x")) { xray = !xray; return true; }
		if (Input.Keyboard.Pressed("c")) { cutaway = !cutaway; return true; }
		return false;
	}

	// ---------------------------------------------------------------- ghosts (render.cpp isGhost and the ghost pass)
	// How solid part i is drawn (its own opacity a): a clear part its own; in the designer a faint layer's parts 0.13; a
	// picked spring or pin shows everything as ghosts; cutaway ghosts the near skin and X-ray the parts marked see-through
	// (0.26, 0.42 under the mouse). The selected part stays solid unless it's a magazine (its rounds show).
	public float GhostAlpha(Design D, int i, float a, bool hovered) {
		if (i < 0 || i >= D.bodies.Count) return a;
		var d = D.bodies[i];
		bool building = mode == Mode.Build;
		bool ghost;
		if (d.opacity < 0.99) ghost = true;
		else if (building && partFaint(D, d)) ghost = true;
		else if (building && i == sel && !d.magazine) ghost = false;
		else if (building && selJoint >= 0 && selJoint < D.joints.Count && (D.joints[selJoint].type == "spring" || D.joints[selJoint].type == "pin")) ghost = true;
		else if (cutaway && CutAwayPart(D, i)) ghost = true;
		else ghost = xray && d.ghost;
		if (!ghost) return a;
		float ga = hovered && !building ? 0.42f : 0.26f;
		bool xr = (xray && d.ghost) || (cutaway && CutAwayPart(D, i));
		if (d.opacity < 0.99) ga = xr ? MathF.Min(ga, (float)d.opacity) : (float)d.opacity;
		if (building && partFaint(D, d)) ga = MathF.Min(ga, 0.13f);
		return ga;
	}
	// the near skin: a part wholly on the near side whose near face is within 3 mm of the outermost (not a small part
	// inside it)
	public static bool CutAwayPart(Design D, int i) {
		if (i < 0 || i >= D.bodies.Count) return false;
		var d = D.bodies[i];
		if (d.z - d.thick / 2 <= 0.5) return false;
		double outer = -1e9;
		foreach (var b in D.bodies) if (!b.magazine) outer = Math.Max(outer, b.z + b.thick / 2);
		return d.z + d.thick / 2 >= outer - 3;
	}

	// ---------------------------------------------------------------- hover help (editor.cpp drawHoverHelp)
	// When the mouse rests a moment in the designer, a line by it says what a click or a drag will do there
	Vector2 helpLast;
	float helpSince;
	public string HoverHelpText() {
		var D = doc.design;
		string Nm(int i) => string.IsNullOrEmpty(D.bodies[i].name) ? "this part" : D.bodies[i].name;
		if (tool == Tool.Push) {
			var h = hoverFace;
			if (h.Ok && h.body < D.bodies.Count) {
				string n = Nm(h.body);
				if (h.kind == 0) return "Drag: push or pull this side of " + n + ". Ctrl-drag pulls out a new piece. Type a number for an exact size";
				if (h.kind == 1 || h.kind == 2) return "Drag: make " + n + " thicker or thinner (this face moves). Ctrl-drag pulls out a new piece";
				if (h.kind == 3) return "Drag: make " + n + " longer or shorter from this end";
				return "Drag: make " + n + " thicker or thinner all round (it stays on its middle line)";
			}
			if (hover >= 0 && hover < D.bodies.Count) return "Click to select " + Nm(hover) + " (its faces can't be pushed: type its sizes in the panel)";
		} else if (tool == Tool.Move && hover >= 0 && hover < D.bodies.Count) {
			bool picked = sel >= 0 && sel < D.bodies.Count && weldedWith(D, sel).Contains(hover);
			return picked ? "Drag: move " + Nm(hover) + " (and what's welded to it). It snaps to other parts' edges and middles (Alt: free). Type a number while dragging for an exact distance"
				: "Click to select " + Nm(hover) + ", then drag to move it";
		}
		return "";
	}
	void HoverHelp() {
		var m = Mouse.Position;
		if ((m - helpLast).Length > 2 || held[0] || held[1] || held[2]) { helpLast = m; helpSince = Time.Now; return; }
		if (!Prefs.hoverHelp || mode != Mode.Build || Time.Now - helpSince < 0.7f || dragKind != 0 || push != null || shaping) return;
		if (hud != null && !hud.MouseInView) return;
		string t = HoverHelpText();
		if (t == "") return;
		var at = m + new Vector2(18, 20);
		SText(at + new Vector2(1, 1), t, 14, SShade);
		SText(at, t, 14, Color.FromBytes(225, 228, 235));
	}
}
