// Pose (the original's app/pose.cpp, on the bench): a plain posable mannequin holds the gun. Its hands, the butt, the
// elbows, the fingers and the body are dragged by their dots in the view; the Pose panel (PosePanel) sets the rest and
// records animations. The core (partmesh.PoseRig) works out where everything is and how a drag moves it; this part draws
// it in the scene and turns the mouse into its drags.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public partmesh.PoseRig rig;

	GameObject manRoot;
	readonly List<GameObject> manGo = new();
	readonly List<ModelRenderer> manR = new();
	int manUsed;
	readonly Dictionary<string, Model> manModels = new();     // a piece's model by its key (the body's are kept; hands come and go)
	readonly List<string> handKeys = new();                    // hand models, least lately used first
	readonly Model[] lastHand = new Model[2];                  // each hand's last model, shown while its new pose's is built
	const int HAND_MODELS = 48, HAND_BUILDS_A_FRAME = 2;
	int handBuilds;

	public List<partmesh.PoseHandle> poseHandles = new();
	readonly List<partmesh.PoseLine> poseLines = new();
	readonly List<Vector2> poseHandleAt = new();               // where each handle is on the screen
	readonly List<bool> poseHandleBehind = new();
	public int poseHover = -1;

	public bool PosePlaying => bench?.S != null && sim.animPlaying(bench.S);

	// ---------------------------------------------------------------- in and out
	public partmesh.PoseRig Rig() {
		rig ??= new partmesh.PoseRig(doc.design);
		rig.design = doc.design;
		rig.S = bench?.S;
		return rig;
	}
	void EnterPose() {
		var r = Rig();
		bench.running = false;   // (still: an animation played on the gun runs it)
		bool had = doc.design.pose.firing.on;
		r.poseDefaultHands();
		if (!had && doc.design.pose.firing.on) doc.Commit(-1);
		r.posePicked = r.poseDrag = -1;
		r.animPreview = false;
		PoseCamera();
	}
	void LeavePose() {
		if (rig != null) { rig.poseDrag = -1; rig.posePicked = -1; rig.animPreview = false; }
		HideMannequin();
		poseHandles.Clear();
		view.Root.LocalPosition = Vector3.Zero;
		view.Root.LocalRotation = Rotation.Identity;
		FitView();
	}
	// the camera as the original's poseView: looking at the chest and the firing hand, from the right side and front
	public void PoseCamera() {
		Rig().poseView(out var t, out float y, out float p, out float d);
		SetCameraFromOriginal(t, y, p, d);
	}
	public void PoseFocusHand(int hand) {
		if (Rig().poseFocusHand(hand, out var t, out float y, out float p, out float d)) SetCameraFromOriginal(t, y, p, d);
	}
	// the original's orbit (target in the drawing frame; yaw and pitch in radians, 0 from the near side; distance in drawing
	// units) as this camera's
	void SetCameraFromOriginal(partmesh.Vector3 t, float yawRad, float pitchRad, float distDraw) {
		target = Space.FromDraw(t.x, t.y, t.z);
		yaw = 90 + yawRad * 180 / MathF.PI;
		pitch = pitchRad * 180 / MathF.PI;
		dist = distDraw * Space.K;
	}

	// ---------------------------------------------------------------- every frame in Pose
	public void PoseUpdate() {
		var r = Rig();
		if (r.animPreview) {   // the hands move along the timeline; it stops at the end
			double len = doc.design.anims.TryGetValue(r.animSlot, out var a) ? animLength(a) : 0;
			r.animT += Time.Delta;
			if (r.animT > len) { r.animT = len; r.animPreview = false; }
		}
		Space.Place(view.Root, r.poseGunMatrix());   // the gun as the hold (and an animation) puts it
		DrawMannequin();
		DrawPoseHandles();
	}

	GameObject TakeMan(out ModelRenderer mr) {
		manRoot ??= new GameObject(GameObject, true, "Mannequin");
		if (manUsed >= manGo.Count) {
			var go = new GameObject(manRoot, true, "piece");
			manGo.Add(go);
			manR.Add(go.AddComponent<ModelRenderer>());
		}
		var g = manGo[manUsed];
		mr = manR[manUsed];
		manUsed++;
		if (!g.Enabled) g.Enabled = true;
		return g;
	}
	void HideMannequin() {
		for (int i = 0; i < manGo.Count; i++) if (manGo[i].Enabled) manGo[i].Enabled = false;
		manUsed = 0;
	}

	// the model for a piece: made once per key; a hand's skin (a new pose of its fingers) is made at most two a frame,
	// the hand showing its last one meanwhile, and the oldest hand models let go past 48
	Model PoseModel(partmesh.PosePiece p, int handIdx) {
		bool hand = p.key.StartsWith("pose:hand:", StringComparison.Ordinal);
		if (manModels.TryGetValue(p.key, out var m)) {
			if (hand) { handKeys.Remove(p.key); handKeys.Add(p.key); if (handIdx < 2) lastHand[handIdx] = m; }
			return m;
		}
		if (hand) {
			if (handBuilds >= HAND_BUILDS_A_FRAME && handIdx < 2 && lastHand[handIdx] != null) return lastHand[handIdx];
			handBuilds++;
		}
		PartModel pm;
		try { pm = Models.FromMesh(p.make()); } catch (Exception e) { Log.Warning($"Pose piece {p.key} couldn't be built: {e.Message}"); pm = new PartModel(); }
		manModels[p.key] = pm.model;
		if (hand) {
			handKeys.Add(p.key);
			while (handKeys.Count > HAND_MODELS) { manModels.Remove(handKeys[0]); handKeys.RemoveAt(0); }
			if (handIdx < 2) lastHand[handIdx] = pm.model;
		}
		return pm.model;
	}

	public int poseHandsBuilt;   // (for the checks: hand skins made so far)
	void DrawMannequin() {
		manUsed = 0;
		handBuilds = 0;
		int handIdx = 0;
		foreach (var p in rig.pieces()) {
			bool hand = p.key.StartsWith("pose:hand:", StringComparison.Ordinal);
			int had = handBuilds;
			var m = PoseModel(p, hand ? handIdx++ : -1);
			if (handBuilds > had) poseHandsBuilt++;
			if (m == null) continue;
			var go = TakeMan(out var mr);
			if (mr.Model != m) mr.Model = m;
			Color c = Models.Rgba(p.rgba);
			mr.Tint = c;
			var mat = c.a < 0.99f ? Looks.Clear : null;
			if (mr.MaterialOverride != mat) mr.MaterialOverride = mat;
			Space.Place(go, p.M);
			go.LocalScale = new Vector3(1, 1, p.stretch);   // (a limb's length: its mesh runs along the drawing's y, the model's z)
		}
		for (int i = manUsed; i < manGo.Count; i++) if (manGo[i].Enabled) manGo[i].Enabled = false;
	}

	// ---------------------------------------------------------------- the dots
	static Vector3 W(partmesh.Vector3 v) => Space.FromDraw(v.x, v.y, v.z);
	static Color C(uint rgba) => Models.Rgba(rgba);

	void PoseHandlesNow() {
		poseLines.Clear();
		poseHandles = rig.handles(poseLines);
		poseHandleAt.Clear(); poseHandleBehind.Clear();
		foreach (var h in poseHandles) {
			Vector2 s = default; bool behind = true;
			if (Cam != null) s = Cam.PointToScreenPixels(W(h.at), out behind);
			poseHandleAt.Add(s); poseHandleBehind.Add(behind);
		}
	}
	int PoseHandleAt(Vector2 m, bool fingersOnly = false) {
		float best = 12;
		int id = -1;
		for (int i = 0; i < poseHandles.Count; i++) {
			if (poseHandleBehind[i] || (fingersOnly && !poseHandles[i].finger)) continue;
			float d = (poseHandleAt[i] - m).Length;
			if (d < best) { best = d; id = poseHandles[i].id; }
		}
		return id;
	}

	void ScreenDot(Vector3 at, float px, Color c) {   // a ring facing the camera, px across
		if (Cam == null) return;
		float r = px / 2 / PxPerMM(at) * Space.MM;
		var rot = Cam.WorldRotation;
		Vector3 a = rot.Left, b = rot.Up;
		const int N = 14;
		for (int k = 0; k < N; k++) {
			float a0 = k * 2 * MathF.PI / N, a1 = (k + 1) * 2 * MathF.PI / N;
			DebugOverlay.Line(at + (a * MathF.Cos(a0) + b * MathF.Sin(a0)) * r, at + (a * MathF.Cos(a1) + b * MathF.Sin(a1)) * r, c, 0, default, true);
		}
	}

	void DrawPoseHandles() {
		PoseHandlesNow();
		if (Cam == null) return;
		foreach (var l in poseLines) DebugOverlay.Line(W(l.a), W(l.b), C(l.rgba), 0, default, true);
		var los = rig.lineOfSight();
		DebugOverlay.Line(W(los.a), W(los.b), C(los.rgba).WithAlpha(0.8f), 0, default, false);
		for (int i = 0; i < poseHandles.Count; i++) {
			var h = poseHandles[i];
			if (poseHandleBehind[i]) continue;
			bool hot = h.id == poseHover || h.id == rig.poseDrag, picked = h.id == rig.posePicked;
			Color c = C(h.rgba);
			if (hot) c = Color.Lerp(c, Color.White, 0.4f);
			var at = W(h.at);
			float px = h.small ? 7 : 11;
			ScreenDot(at, px, c);
			ScreenDot(at, px * 0.45f, c);
			if (picked) ScreenDot(at, px + 6, GunView.Accent);
			string label = hot || picked ? h.hotLabel : h.label;
			if (!string.IsNullOrEmpty(label) && (hot || !h.finger))
				DebugOverlay.ScreenText(poseHandleAt[i] + new Vector2(10, -8), label, hot ? 14 : 12, TextFlag.Left | TextFlag.Top, hot ? Color.White : c);
		}
	}

	// ---------------------------------------------------------------- the mouse (dragKind 7: a pose dot)
	(partmesh.Vector3 o, partmesh.Vector3 d) DrawRay(Ray ray) {
		var (ox, oy, oz) = Space.ToDraw(ray.Position);
		var f = ray.Forward;
		float l = MathF.Sqrt(f.x * f.x + f.y * f.y + f.z * f.z);
		if (l < 1e-9f) l = 1;
		return (new partmesh.Vector3(ox, oy, oz), new partmesh.Vector3(f.x / l, f.z / l, -f.y / l));   // (as ToDraw: drawing x = world x, y = world z, z = -world y)
	}

	// The first click picks a dot; press on it again to drag it, so picking never moves anything. A finger's dots drag at
	// once (the hand is already picked, and fingers are what's posed most).
	void PosePressed(Ray ray) {
		var r = Rig();
		dragKind = 0;
		if (PosePlaying) return;   // playing on the gun: nothing to grab
		PoseHandlesNow();
		int id = PoseHandleAt(Mouse.Position);
		if (id == 0) r.poseHand = 0;
		if (id == 2) r.poseHand = 1;
		if (partmesh.PoseRig.fingerId(id, out int fd, out _)) r.poseDigit = fd;
		if (id < 0 || (id != r.posePicked && !partmesh.PoseRig.isFinger(id))) { r.posePicked = id; return; }
		r.posePicked = id;
		r.poseDrag = id;
		var (o, d) = DrawRay(ray);
		r.beginDrag(id, o, d);
		dragKind = 7;
	}
	void PoseDragTo(Vector2 delta) {
		if (!dragLive || rig == null || rig.poseDrag < 0 || Cam == null) return;
		var ray = Cam.ScreenPixelToRay(Mouse.Position);
		var (o, d) = DrawRay(ray);
		var m = Mouse.Position;
		rig.dragTo(rig.poseDrag, o, d, m.x - pressAt.x, m.y - pressAt.y, delta.y, Shift);
		doc.dirty = true;
	}
	void PoseReleased() {
		if (rig != null) {
			if (dragLive && rig.poseDrag >= 0) doc.Commit(-1);
			rig.poseDrag = -1;
		}
		dragKind = 0;
	}
	// the wheel over a finger's dot bends that joint (Shift: spreads it)
	bool PoseWheel(float w) {
		if (rig == null || PosePlaying || Cam == null) return false;
		PoseHandlesNow();
		int id = PoseHandleAt(Mouse.Position, true);
		if (id < 0) return false;
		if (!rig.wheelFinger(id, w, Shift)) return false;
		doc.Commit(-1);
		return true;
	}
	void PoseHover() {
		poseHover = -1;
		if ((hud != null && !hud.MouseInView) || Cam == null || rig == null) return;
		poseHover = PoseHandleAt(Mouse.Position);
	}
}
