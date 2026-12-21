// The workshop: the designer and the test bench in one scene, as in the original game. It holds the design (Doc), the
// bench (Bench), the gun as drawn (GunView), the camera that orbits the gun, the lights, and the screen (Hud). Put it on
// a GameObject with a ScreenPanel; the scene's main camera is the one it moves.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public enum Mode { Build, Test, Pose }

[Title("PolyGun workshop")]
public sealed partial class Workshop : Component {
	public static Workshop Current { get; private set; }

	public Doc doc;
	public Bench bench;
	public GunView view;
	public BenchFx fx;
	public Mode mode = Mode.Build;
	public int sel = -1, hover = -1;           // the selected and hovered design part (designer)
	public int selJoint = -1;                  // a joint picked in the view or the Parts tab (its settings show in the Part tab)
	public sim.Body hoverBody;                  // the hovered live body (bench)
	public string toastText = "";
	public float toastT = 0;
	Hud hud;
	GameObject lights, keyLight;

	// ---------------------------------------------------------------- the camera: orbits a point on the gun
	public Vector3 target;
	public float yaw = 90, pitch = 0, dist = 20;   // degrees; inches (yaw 90: the gun's right side, muzzle to the right)
	CameraComponent Cam => Scene?.Camera;

	// ---------------------------------------------------------------- the mouse
	// The viewport panel tells us about presses and releases; Mouse.Position says where it is
	public bool[] held = new bool[3];               // left, right, middle held in the view
	Vector2 last, pressAt;
	int dragKind = 0;                               // 0 none, 1 orbit, 2 pan, 3 move a part (designer), 4 the hand (bench), 5 a tool's drag, 6 a joint's point, 7 a pose dot
	bool dragLive;                                  // past the 5 px that tell a drag from a click
	V2 moveFrom;                                    // design mm where a part move started
	double moveZ;                                   // the depth (mm) of the plane it moves in
	List<int> movePiece = new();
	double grabZ;                                   // the bench hand's depth (mm)

	float autosaveT = 0;
	const string AUTOSAVE = "autosave.json";

	protected override void OnStart() {
		Current = this;
		files = new DataFiles();
		setUserCartridgesDir("Rounds");
		ViewStart();   // (Workshop.View.cs: the settings)
		Mouse.Visibility = MouseVisibility.Visible;
		doc = new Doc { toast = Toast };
		bench = new Bench(Toast);
		view = new GunView(GameObject);
		fx = new BenchFx(GameObject);
		bench.fx = fx;
		Sounds.Load();
		string auto = files.read(AUTOSAVE);
		if (auto != null && Doc.Parse(auto, out var d, out _)) { doc.Replace(d, files.read("autosave.name") ?? ""); doc.dirty = true; }
		MakeLights();
		var sp = Components.Get<ScreenPanel>();
		if (sp != null) { hud = new Hud(this); sp.GetPanel().AddChild(hud); }
		FitView();
	}

	protected override void OnDestroy() {
		Autosave();
		if (Current == this) Current = null;
	}

	void MakeLights() {
		lights = new GameObject(GameObject, true, "Lights");
		var amb = lights.AddComponent<AmbientLight>();
		amb.Color = new Color(0.32f, 0.34f, 0.38f);
		keyLight = new GameObject(lights, true, "Key light");
		var key = keyLight.AddComponent<DirectionalLight>();
		key.LightColor = new Color(1.05f, 1.0f, 0.94f);
		key.Shadows = true;
		var fill = new GameObject(lights, true, "Fill light");
		fill.WorldRotation = Rotation.From(-35, -60, 0);
		var f = fill.AddComponent<DirectionalLight>();
		f.LightColor = new Color(0.28f, 0.32f, 0.40f);
		f.Shadows = false;
		MakeSurroundings();
	}

	// What makes metal look like metal and corners look solid (s&box's own pieces, set up as its sample scenes do): a
	// sky for shiny parts to reflect (also the backdrop), tone mapping, and shading in corners (the original's 25 mm
	// reach: one inch here). Each is left out quietly if s&box won't make it.
	public const string SKY = "materials/skybox/skybox_workshop.vmat";
	void MakeSurroundings() {
		try {
			var sky = new GameObject(GameObject, true, "Sky");
			var sb = sky.AddComponent<SkyBox2D>();
			var m = Material.Load(SKY);
			if (sb != null && m != null) sb.SkyMaterial = m;
		} catch (Exception) { }
		var cam = Cam?.GameObject;
		if (cam == null) return;
		try {
			var tm = cam.GetComponent<Tonemapping>() ?? cam.AddComponent<Tonemapping>();
			if (tm != null) { tm.Mode = Tonemapping.TonemappingMode.ACES; tm.AutoExposureEnabled = false; tm.ExposureCompensation = 0; }
		} catch (Exception) { }
		try {
			var ao = cam.GetComponent<AmbientOcclusion>() ?? cam.AddComponent<AmbientOcclusion>();
			if (ao != null) { ao.Radius = 1; ao.Intensity = 0.8f; }
		} catch (Exception) { }
	}

	public void Toast(string t) { toastText = t ?? ""; toastT = MathF.Min(8f, 2.5f + toastText.Length / 40f); }

	// ---------------------------------------------------------------- modes
	public void SetMode(Mode m) {
		if (m == mode) return;
		if (m != Mode.Build && doc.design.attach.on && !(m == Mode.Test && bench.wiggle)) { Toast("This is an attachment: it's tried on a gun's rails and mounts, not on the test bench."); return; }
		CancelTool();
		var was = mode;
		mode = m;
		dragKind = 0;
		hoverBody = null;
		if (m == Mode.Build) { bench.Clear(); bench.wiggle = false; LeaveFitting(); }
		else if (bench.S == null || was == Mode.Build) bench.Build(doc.design);   // (the bench and Pose share one gun)
		if (was == Mode.Pose) LeavePose();
		if (m == Mode.Pose) EnterPose();
		else if (was == Mode.Pose) bench.running = true;
	}
	public void Restart() { if (mode != Mode.Build) bench.Build(doc.design); if (mode == Mode.Pose) bench.running = false; }
	public void Loaded() {   // a different design: start again on it
		CancelTool();
		sel = hover = -1;
		hoverBody = null;
		if (mode != Mode.Build) bench.Build(doc.design);
		if (mode == Mode.Pose) { if (rig != null) { rig.animEdit = false; rig.animT = 0; } EnterPose(); return; }
		FitView();
	}

	// ---------------------------------------------------------------- every frame
	protected override void OnUpdate() {
		if (toastT > 0) toastT -= Time.Delta;
		bool typing = InputFocus.Current is TextEntry || (hud != null && hud.Busy);
		if (!typing) Keys();
		MouseWork();
		CameraUpdate();
		if (mode == Mode.Test) {
			BenchFrame(typing);   // (Workshop.Bench.cs: K, J, the fitting bench)
			bool fire = !typing && Input.Keyboard.Down("space") || (hud != null && hud.fireHeld);
			bench.Keys(doc.design, fire, !typing && Input.Keyboard.Down("m"), !typing && Input.Keyboard.Down("1"), !typing && Input.Keyboard.Down("2"), !typing && Input.Keyboard.Down("3"), !typing && Input.Keyboard.Down("4"));
			bench.Step(Time.Delta);
		}
		else if (mode == Mode.Pose) bench.Step(Time.Delta);   // (still, unless an animation plays on the gun)
		if (mode == Mode.Pose) PoseUpdate();
		if (mode == Mode.Build) SelectTidy();
		bool freeze = (dragKind == 3 && dragLive) || (dragKind == 8 && partA.axis >= 0) || dragKind == 9 || dragKind == 10 || dragKind == 12;
		view.Update(doc.design, doc.version, freeze, mode != Mode.Build ? bench.S : null, mode == Mode.Build, mode == Mode.Build ? sel : -1, mode == Mode.Build ? hover : -1, mode == Mode.Test ? hoverBody : null);
		ToolDraw();
		GizmoDraw();
		if (mode == Mode.Build) SelectDraw();
		if (mode != Mode.Pose) DrawJoints();
		Round3DUpdate();
		BenchDraw();   // (Workshop.Bench.cs: bolt handles, attachments, energy shots, the fitting bench, the travel graph)
		PanelDraw();   // (Workshop.PanelDraw.cs: mirror planes, ammo counters)
		fx.Update(doc.design, mode == Mode.Test ? bench.S : null, mode == Mode.Test, Time.Delta);
		if (mode == Mode.Test && bench.Holding) DrawHand();
		ViewFrame();   // (Workshop.View.cs)
		autosaveT += Time.Delta;
		if (autosaveT > AutosaveEvery) { autosaveT = 0; if (doc.dirty) Autosave(); }
	}

	void Autosave() {
		if (doc == null || !doc.dirty || Prefs.autosave == 3) return;
		files.write(AUTOSAVE, designToJson(doc.design));
		files.write("autosave.name", doc.fileName);
	}

	bool Ctrl => Input.Keyboard.Down("ctrl") || Input.Keyboard.Down("rctrl");
	bool Shift => Input.Keyboard.Down("shift") || Input.Keyboard.Down("rshift");

	public void Keys() {   // (public: checks press keys through it)
		if (dragKind == 8) { GizmoKeys(); return; }   // (a number typed for an arrow or a ring)
		if (dragKind == 3 || dragKind == 6 || dragKind == 9) { DragKeys(); return; }   // (X/Y/Z, a typed distance)
		if (dragKind == 10) { SelArrowsKeys(); return; }
		if (dragKind == 12) { MultiKeys(); return; }
		if (dragKind == 5 && ToolDragKeys()) return;   // (a typed push, Esc: Workshop.Draft.cs)
		if (Ctrl && Input.Keyboard.Pressed("s")) { doc.Save(); return; }
		if (Ctrl && Input.Keyboard.Pressed("z")) { Undo(); return; }
		if (Ctrl && Input.Keyboard.Pressed("y")) { Redo(); return; }
		if (Input.Keyboard.Pressed("tab")) SetMode(mode == Mode.Build ? Mode.Test : Mode.Build);
		if (Input.Keyboard.Pressed("f")) { if (mode == Mode.Pose) PoseCamera(); else FitView(); }
		if (Input.Keyboard.Pressed("v")) VKey();
		if (ViewKeys()) return;   // (Workshop.View.cs: number pad, X-ray, cutaway)
		if (mode == Mode.Pose) { if (Input.Keyboard.Pressed("escape") && rig != null) rig.posePicked = -1; return; }
		if (mode == Mode.Test) {
			if (BenchKeys()) return;   // (Workshop.Bench.cs: Wiggle, the fitting bench, N, T)
			if (Input.Keyboard.Pressed("space")) bench.FirePressed();
			if (Input.Keyboard.Pressed("r")) bench.Reload(doc.design);
			if (Input.Keyboard.Pressed("b")) bench.WorkAction(doc.design);
			if (Input.Keyboard.Pressed("i")) bench.Inspect(doc.design);
			if (Input.Keyboard.Pressed("l")) bench.SpawnRound(doc.design);
			if (Input.Keyboard.Pressed("p")) bench.running = !bench.running;
			if (Input.Keyboard.Pressed("backspace")) Restart();
		} else {
			if (dragKind == 0 && ExtraToolKeys()) return;   // (Enter, G, the tools' own keys: Workshop.Draft.cs)
			if (dragKind == 0) EditKeys();   // (copy, paste, delete, nudge, a typed distance after a move)
			if (Input.Keyboard.Pressed("escape") && moveTyped == "") {   // a half-done tool, then the picked corners, back to Move, then nothing
				bool busy = push != null || shaping || holing || jHas || trackPath.Count > 0 || weldFirst >= 0;
				if (busy) CancelTool();
				else if (tool != Tool.Move) tool = Tool.Move;
				else if (selVs.Count > 0 || selEdges.Count > 0 || selFaces.Count > 0 || armedKind >= 0) { selVs.Clear(); selEdges.Clear(); selFaces.Clear(); armedKind = -1; }
				else { SelectPart(-1); selJoint = -1; }
			}
		}
	}

	// undo and redo: the designer and Pose (the bench runs the gun as it was built)
	public void Undo() {
		if (mode == Mode.Build) { CancelTool(); doc.Undo(); SelectPart(-1); armedKind = -1; lastMove = null; }
		else if (mode == Mode.Pose) { doc.Undo(); if (rig != null) rig.posePicked = -1; }
	}
	public void Redo() {
		if (mode == Mode.Build) { CancelTool(); doc.Redo(); SelectPart(-1); armedKind = -1; lastMove = null; }
		else if (mode == Mode.Pose) { doc.Redo(); if (rig != null) rig.posePicked = -1; }
	}

	// ---------------------------------------------------------------- the view's mouse
	public void ViewPressed(int button) {
		held[button] = true;
		if (button == 0 && enterHold) return;   // (Enter finished a drag while the button was still down)
		pressAt = last = Mouse.Position;
		dragLive = false;
		if (RefPressed(button)) return;   // (Workshop.Refs.cs: a reference picture's step)
		if (round3d && Round3DPressed(button)) return;   // (Workshop.Round3D.cs)
		if (button == 1 || button == 2) { dragKind = OrbitOrPan(button); return; }
		if (!RayAt(Mouse.Position, out var ray)) { dragKind = 0; return; }
		if (mode == Mode.Pose) { PosePressed(ray); return; }
		if (mode == Mode.Test) {
			if (BenchPressed(ray)) return;   // (Workshop.Bench.cs: the fitting bench, a bolt handle)
			var hit = view.Pick(ray, out float t, s => s.sb != null);
			if (hit == null) { dragKind = 0; return; }
			var w = Space.ToDesign(ray.Position + ray.Forward * t);
			grabZ = w.z;
			bench.Grab(hit.sb, new V2(w.x, w.y));
			dragKind = 4;
			return;
		}
		if (mode == Mode.Build && AttachHandlesPressed()) return;   // (Workshop.Attach.cs: an attachment's sight line and mount spot)
		if (mode == Mode.Build && GizmoPressed()) return;
		if (mode == Mode.Build && (CutPickPressed() || ExtraPressFirst())) return;   // (a cut picked in the view, a depth corner, a follow-extrude's click)
		if (tool != Tool.Move && ToolPressed(ray)) return;
		if (tool == Tool.Move) { SelectPressed(ray); return; }   // (Workshop.Select.cs)
		// Rotate and Scale: a press off the rings or the box picks a part, and a drag moves it
		var h = view.Pick(ray, out float dist, Pickable);
		if (h == null) { SelectPart(-1); selJoint = -1; dragKind = 0; return; }
		SelectPart(h.tmpl);
		var at = Space.ToDesign(ray.Position + ray.Forward * dist);
		moveZ = at.z;
		moveFrom = new V2(at.x, at.y);
		movePiece = doc.Piece(sel);
		moveLast = new V2(0, 0);
		moveMoved = false; moveTyped = ""; pressNext = -1;
		dragKind = 3;
	}
	public void ViewReleased(int button) {
		held[button] = false;
		if (button == 0) enterHold = false;
		if (dragKind == 8 && button == 0) GizmoReleased();
		if (dragKind == 13 && button == 0) Round3DReleased();
		if (dragKind == 3 && button == 0) MoveReleased();
		if (dragKind == 9 && button == 0) HandleReleased();
		if (dragKind == 10 && button == 0) SelArrowsReleased();
		if (dragKind == 11 && button == 0) BoxReleased();
		if (dragKind == 12 && button == 0) MultiReleased();
		if (dragKind == 4 && button == 0) bench.LetGo();
		if (dragKind == 20 && button == 0) BoltHandleLetGo();
		if (dragKind == 21 && button == 0) AttachHandleReleased();
		if (dragKind == 5 && button == 0) { ToolReleased(); dragKind = 0; }
		if (dragKind == 6 && button == 0) { JointReleased(); dragKind = 0; }
		if (dragKind == 7 && button == 0) PoseReleased();
		if ((dragKind == 1 && button == OrbitBtn) || (dragKind == 2 && button == PanBtn) || ((dragKind == 3 || dragKind == 4) && button == 0)) dragKind = 0;
	}
	public void ViewWheel(float w) {
		if (mode == Mode.Pose && dragKind == 0 && PoseWheel(w)) return;
		if (dragKind == 4 && bench.Holding) { bench.Across(w * 2); return; }   // across the gun, 2 mm a click
		dist *= MathF.Pow(0.88f, ZoomSteps(w));
		dist = Math.Clamp(dist, 0.5f, 400f);
	}

	// the mouse on the plane at a depth across the gun (design mm), or false when it runs along it
	public bool MouseOnPlane(double zMM, out V2 mm) {
		mm = new V2(0, 0);
		if (!RayAt(Mouse.Position, out var ray)) return false;
		float yPlane = (float)(-zMM * Space.MM);
		if (MathF.Abs(ray.Forward.y) < 1e-4f) return false;
		float t = (yPlane - ray.Position.y) / ray.Forward.y;
		if (t <= 0) return false;
		var d = Space.ToDesign(ray.Position + ray.Forward * t);
		mm = new V2(d.x, d.y);
		return true;
	}

	public void MouseWork() {
		var m = Mouse.Position;
		var delta = m - last;
		last = m;
		if (!dragLive && (m - pressAt).Length > 5) dragLive = true;
		switch (dragKind) {
			case 1:   // orbit
				yaw -= delta.x * 0.3f;
				pitch = Math.Clamp(pitch + delta.y * 0.3f, -89f, 89f);
				break;
			case 2: {   // pan, at the target's distance
				if (Cam == null) break;
				var rot = Rotation.From(pitch, yaw, 0);
				float scale = dist * 2 * MathF.Tan(MathF.PI / 180 * Cam.FieldOfView / 2) / MathF.Max(1, Screen.Width);
				target += rot.Left * delta.x * scale + rot.Up * delta.y * scale;
				break;
			}
			case 3:   // move the picked parts and what's welded to them
				MoveDrag(delta);
				break;
			case 9:   // a corner, an edge or a point (Workshop.Select.cs)
				HandleDrag();
				break;
			case 10:   // the arrows on picked corners or a picked point
				SelArrowsDrag();
				break;
			case 11:   // a box (drawn in SelectDraw)
				break;
			case 12:   // several faces pushed together
				MultiDrag();
				break;
			case 4:   // pull with the hand
				if (MouseOnPlane(grabZ, out V2 q)) bench.Pull(q);
				break;
			case 5:   // a tool's drag (push/pull, a new shape, a hole)
				ToolDrag();
				break;
			case 6:   // a joint's point (a pin's pivot, a spring's end, a track's point)
				JointDragTo();
				break;
			case 7:   // a pose dot (a hand, the butt, an elbow, a finger, the body, the gun in an animation)
				PoseDragTo(delta);
				break;
			case 8:   // an arrow, a ring or the scale box's handle
				GizmoDrag();
				break;
			case 13:   // the 3D round designer: a handle, or turning the round
				Round3DDrag(delta);
				break;
			case 20:   // a bolt worked by its handle (Workshop.Bench.cs)
				BoltHandleDrag();
				break;
			case 21:   // an attachment's sight line or mount spot (Workshop.Attach.cs)
				AttachHandleDrag();
				break;
		}
		if (dragKind == 0) Hover();
	}

	public void Hover() {
		hover = -1; hoverBody = null; hoverFace = Building.Face.None; hoverJoint = -1;
		if (hud != null && !hud.MouseInView) { partA.hot = partR.hot = -1; return; }
		if (mode == Mode.Build) GizmoHover();
		if ((Cam == null && projectOverride == null) || view == null) return;
		if (mode == Mode.Pose) { PoseHover(); return; }
		if (!RayAt(Mouse.Position, out var ray)) return;
		if (mode == Mode.Test) {
			var h = view.Pick(ray, out _, s => s.sb != null);
			hoverBody = h?.sb;
		} else {
			var h = view.Pick(ray, out _, s => s.tmpl >= 0 && partPickable(doc.design, doc.design.bodies[s.tmpl]));
			hover = h?.tmpl ?? -1;
			ToolHover(ray);
			JointHover();
			if (mode == Mode.Build) SelArrowsHover();
		}
	}

	void DrawHand() {   // a line from where the part was taken hold of to where the hand pulls it
		var s = bench.S;
		V2 g = bench.HandFrom;
		var a = Space.FromDesign(g.x * 1000, g.y * 1000, grabZ);
		var b = Space.FromDesign(s.hand.t.x * 1000, s.hand.t.y * 1000, grabZ);
		DebugOverlay.Line(a, b, new Color(1f, 0.82f, 0.31f));
		DebugOverlay.Sphere(new Sphere(b, 0.06f), new Color(1f, 0.92f, 0.75f));
	}

	// ---------------------------------------------------------------- camera
	void CameraUpdate() {
		var cam = Cam;
		if (cam == null) return;
		var rot = Rotation.From(pitch, yaw, 0);
		cam.WorldRotation = rot;
		cam.WorldPosition = target - rot.Forward * dist;
		cam.ZNear = MathF.Max(0.05f, dist * 0.02f);
		cam.ZFar = MathF.Max(500f, dist * 40f);
		OrthoApply(cam, rot);
		if (keyLight != null) keyLight.WorldRotation = Rotation.From(pitch + 35, yaw + 25, 0);   // the key light follows the view, from above and to the left
	}
	public void SideView() { yaw = 90; pitch = 0; if (mode == Mode.Pose && rig != null) target = Space.FromDraw(rig.gunMidWorld().x, rig.gunMidWorld().y, rig.gunMidWorld().z); }
	public void FitView() {
		if (round3d) { Round3DFit(); return; }
		var d = doc.design;
		double x0 = 1e30, y0 = 1e30, x1 = -1e30, y1 = -1e30, z0 = 1e30, z1 = -1e30;
		foreach (var b in d.bodies) {
			if (!partShown(d, b)) continue;
			foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
			z0 = Math.Min(z0, b.z - b.thick / 2); z1 = Math.Max(z1, b.z + b.thick / 2);
		}
		if (x0 > x1) { x0 = -50; x1 = 150; y0 = -30; y1 = 60; z0 = -10; z1 = 10; }
		target = Space.FromDesign((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
		double span = Math.Max(x1 - x0, y1 - y0) * Space.MM;
		float fov = Cam != null ? Cam.FieldOfView : 60;
		dist = (float)(span * 0.62 / Math.Tan(Math.PI / 180 * fov / 2)) + 2;
		SideView();
	}

	// ---------------------------------------------------------------- editing (more tools come over from the original in stages)
	public void DeleteSelected() {
		if (sel < 0 || sel >= doc.design.bodies.Count) return;
		string id = doc.design.bodies[sel].id;
		dropPartJoints(doc.design, id);
		foreach (var h in new[] { doc.design.pose.firing, doc.design.pose.support, doc.design.pose.butt }) if (h.part == id) h.on = false;   // (a hand on it lets go)
		string nm = PartName(sel);
		doc.design.bodies.RemoveAt(sel);
		SelectPart(-1);
		doc.nextLabel = "Deleted " + nm;
		doc.Commit();
		Toast("Part deleted (Ctrl+Z brings it back).");
	}
}
