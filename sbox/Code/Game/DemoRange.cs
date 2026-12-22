// The range for a contract's demonstration (range.cpp's demonstration, rangeRender and rangeHud): a big order's client
// watches you put 12 of 20 rounds on paper with the gun they tested. Put this on a GameObject with a ScreenPanel in a
// scene with s&box's PlayerController standing at the firing line, looking along +x (scenes/range.scene). It builds a
// practice range there, unless the scene has targets of its own (RangeTarget.cs); the scene's walls stop bullets.
// The shooting itself is RangeShoot.cs. Left mouse fires, right aims, R reloads, B works the action; Esc leaves, and
// what you've shot counts. Opened on its own (no demonstration asked for) it's just a range: the gun you last had open
// in the designer. The original's first-person arms aren't here: the gun is held by nobody you can see.
using Sandbox;
using Sandbox.UI;
using static PolyGun.career;

namespace PolyGun;

[Title("PolyGun range")]
public sealed class DemoRange : Component, ICameraModifier {
	[Property] public PlayerController Player { get; set; }

	public RangeShoot shoot;
	GameObject world, holder, casesRoot;
	GunView view;
	BenchFx fx;
	ShopShapes fixedShapes, live;
	RangeHud hud;
	readonly List<(GameObject go, ModelRenderer r)> casePool = new();
	string toastText = ""; float toastT, askLeave;
	bool leaving, fireHeld;
	float look = 1;
	int holesDrawn = -1;

	protected override void OnStart() {
		if (files == null || files is not DataFiles) files = new DataFiles();
		world = new GameObject(GameObject, true, "Range");
		holder = new GameObject(GameObject, true, "Gun in hand");
		casesRoot = new GameObject(GameObject, true, "Cases");
		view = new GunView(holder);
		fx = new BenchFx(holder) { toWorld = FromGun };
		fixedShapes = new ShopShapes(world);
		live = new ShopShapes(world);
		var bench = new Bench(Toast) { fx = fx };
		shoot = new RangeShoot(TheGun(), bench) { limit = DemoCall.on ? DEMO_SHOTS : 0, wall = Wall };
		if (Player != null) look = Player.LookSensitivity;
		if (RangeTarget.All.Count > 0) foreach (var t in RangeTarget.All) shoot.papers.Add(t.Make());
		else {
			shoot.BuildPracticeRange(Player != null ? D3.From(Player.WorldPosition) + new D3(0.6, 0, 0) : new D3(0, 0, 0));
			BuildSolids();
		}
		var sp = Components.Get<ScreenPanel>();
		if (sp != null) sp.GetPanel().AddChild(hud = new RangeHud());
		Mouse.Visibility = MouseVisibility.Hidden;
		if (DemoCall.on) Toast(sprintf("%s wants to see it shoot: %d hits on paper in %d rounds. Take your time.", DemoCall.client, DEMO_HITS, DEMO_SHOTS));
		if (shoot.rest) Toast("Too heavy for the shoulder: it's set on a rest.");
	}
	static Design TheGun() {
		if (DemoCall.on) {
			var g = CareerFiles.careerGun(DemoCall.gun);
			if (g?.d != null) return g.d.Clone();
		}
		string s = files.read("autosave.json");
		if (s != null && Doc.Parse(s, out var d, out _) && d.breech.on && !d.energy.on && !d.attach.on) return d;
		return loadPreset("blowback");
	}
	void Toast(string s) { toastText = s ?? ""; toastT = MathF.Min(8f, 2.5f + toastText.Length / 40f); }

	// the built range as things the player walks into, and its shapes (drawn once: they don't move)
	void BuildSolids() {
		fixedShapes.Begin();
		foreach (var b in shoot.blocks) {
			D3 mid = (b.lo + b.hi) * 0.5, size = b.hi - b.lo;
			if (b.hidden) continue;
			fixedShapes.Box(mid.World, size.World, new Vector3(1, 0, 0), new Vector3(0, 0, 1), b.color);
			if (mid.x - shoot.blocks[0].lo.x > 70) continue;   // (down the range nobody walks: only the bullets need those)
			var go = new GameObject(world, true, "solid");
			go.WorldPosition = mid.World;
			var c = go.AddComponent<BoxCollider>();
			c.Static = true;
			c.Scale = size.World;
		}
		fixedShapes.End();
	}
	(bool, double, D3) Wall(D3 from, D3 dir, double len) {
		if (Scene == null) return (false, len, dir);
		var t = Scene.Trace.Ray(from.World, (from + dir * len).World);
		if (Player?.GameObject != null) t = t.IgnoreGameObjectHierarchy(Player.GameObject);
		var r = t.Run();
		return r.Hit && !r.StartedSolid ? (true, len * r.Fraction, D3.Dir(r.Normal)) : (false, len, dir);
	}
	Vector3 FromGun(Vector3 w) {   // a point in the gun's own frame (as GunView draws it) -> where it is in the world
		var (x, y, z) = Space.ToDesign(w);
		return shoot.ToWorld(x, y, z).World;
	}

	protected override void OnUpdate() {
		if (shoot == null || leaving) return;
		float dt = MathF.Min(Time.Delta, 0.05f);
		if (toastT > 0) toastT -= dt;
		if (askLeave > 0) askLeave -= dt;
		if (Input.EscapePressed) {
			Input.EscapePressed = false;
			if (!DemoCall.on || askLeave > 0) { Leave(); return; }
			askLeave = 4;
			Toast(shoot.shots >= shoot.limit ? "Press Esc again to go back to the shop." : sprintf("Leave the range? What you've shot counts: %d hits in %d rounds. Press Esc again to leave.", shoot.hits, shoot.shots));
		}
		bool fire = Input.Down("attack1"), press = fire && !fireHeld;
		fireHeld = fire;
		var b = shoot.bench;
		if (shoot.placed) {
			b.Keys(shoot.design, fire, Input.Keyboard.Down("m"), Input.Keyboard.Down("1"), Input.Keyboard.Down("2"), Input.Keyboard.Down("3"), Input.Keyboard.Down("4"));
			if (press) b.FirePressed();
		}
		b.SlideCatch(Input.Keyboard.Down("k"), Input.Keyboard.Pressed("k"));
		b.Selector(shoot.design, Input.Keyboard.Down("j"), Input.Keyboard.Pressed("j"));
		if (Input.Keyboard.Pressed("r")) shoot.Reload();
		if (Input.Keyboard.Pressed("b")) b.WorkAction(shoot.design);
		shoot.crouched = Player != null && Player.IsDucking;
		shoot.Step(dt, Input.Down("attack2"));
		if (Player != null) Player.LookSensitivity = look * (float)(1 - 0.45 * shoot.aim);
		DrawLive();
		hud?.Update(shoot, toastT > 0 ? toastText : "");
		if (DemoCall.on && shoot.Over) Leave();
	}

	void Leave() {
		if (leaving) return;
		leaving = true;
		if (Player != null) Player.LookSensitivity = look;
		bool career = DemoCall.on;
		DemoCall.Done(shoot.hits, shoot.shots);
		if (career) CareerMode.BackToShop(); else Game.ChangeScene(CareerMode.DESIGNER_SCENE);
	}

	// ---------------------------------------------------------------- the camera: closer when aiming, and the gun put in front of it
	int ICameraModifier.CameraOrder => 200;
	void ICameraModifier.ModifyCamera(CameraComponent camera, ref CameraView v) {
		if (shoot == null || Scene?.Camera != camera) return;
		v.FieldOfView -= (float)(12 * shoot.aim);
		v.ZNear = MathF.Min(v.ZNear, 1);   // (the gun's rear is close to your eye)
	}
	void ICameraModifier.PostCameraSetup(CameraComponent camera, in CameraView v) {
		if (shoot == null || leaving || Scene?.Camera != camera) return;
		float dt = MathF.Min(Time.Delta, 0.05f);
		shoot.Place(D3.From(v.Position), D3.Dir(v.Rotation.Forward), D3.Dir(v.Rotation.Up), dt);
		holder.WorldPosition = shoot.ToWorld(0, 0, 0).World;
		holder.WorldRotation = Rotation.LookAt(shoot.gx.Way, shoot.gy.Way);
		var S = shoot.bench.S;
		view.Update(shoot.design, 1, false, S, false, -1, -1, null);
		// an animation moving the gun (a reload that tips it): turned about the firing hand
		var M = partmesh.MatrixIdentity();
		if (S != null && sim.animPlaying(S)) {
			var h = sim.animHandsNow(S);
			var P = shoot.design.pose;
			int fi = P.firing.on ? shoot.design.bodies.FindIndex(q => q.id == P.firing.part) : -1;
			if (gunMoved(h.gun)) M = partmesh.PoseRig.gunMoveMatrix(h.gun, new((float)(P.firing.at.x * partmesh.U), (float)(-P.firing.at.y * partmesh.U), fi >= 0 ? (float)(shoot.design.bodies[fi].z * partmesh.U) : 0));
		}
		Space.Place(view.Root, M);
		fx.Update(shoot.design, S, true, dt);
	}

	// ---------------------------------------------------------------- what moves: papers and their holes, bullets you can see, cases
	void DrawLive() {
		live.Begin();
		foreach (var t in shoot.papers) DrawPaper(live, t);
		foreach (var b in shoot.bullets) if (b.len > 0) live.Cyl(b.p.World, (b.p - b.v.Unit * b.len).World, (float)(Math.Max(b.dia, 0.012) / 2 * D3.IPM), b.color);
		live.End();
		int n = 0;
		foreach (var k in shoot.cases) {
			var rm = Rounds.Of(k.cart);
			var pm = k.cart.kind == "shotshell" && rm.hullFired != null ? rm.hullFired : rm.@case;
			if (pm?.model == null) continue;
			if (n >= casePool.Count) { var g = new GameObject(casesRoot, true, "case"); casePool.Add((g, g.AddComponent<ModelRenderer>())); }
			var (go, r) = casePool[n++];
			if (!go.Enabled) go.Enabled = true;
			if (r.Model != pm.model) r.Model = pm.model;
			bool hull = pm == rm.hullFired;
			r.Tint = hull ? Rounds.HullColor(k.cart) : Rounds.CaseColor(k.cart);
			r.MaterialOverride = hull ? Rounds.HullLook(k.cart) : Rounds.CaseLook(k.cart);
			go.WorldPosition = (k.p - k.axis * (k.len / 2)).World;
			go.WorldRotation = Rotation.LookAt(k.axis.Way, Math.Abs(k.axis.z) < 0.95 ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0));
		}
		for (int i = n; i < casePool.Count; i++) if (casePool[i].go.Enabled) casePool[i].go.Enabled = false;
	}
	public static void DrawPaper(ShopShapes sh, RangeShoot.Paper t) {
		Color paper = Color.FromBytes(238, 234, 222), dark = Color.FromBytes(30, 30, 32), red = Color.FromBytes(200, 60, 40);
		double h = t.size / 2;
		D3 side = t.Side;
		sh.Box(t.at.World, new Vector3(0.004f, (float)t.size, (float)t.size) * (float)D3.IPM, t.n.Way, new Vector3(0, 0, 1), paper);
		void disc(double r, double front, Color c, double ox = 0, double oz = 0) {
			D3 m = t.at + side * ox + D3.Up * oz;
			sh.Cyl(m.World, (m + t.n * front).World, (float)(r * D3.IPM), c);
		}
		for (int ring = 5; ring >= 1; ring--) disc(h * ring / 5 * 0.95, 0.004 + (5 - ring) * 0.0015, ring % 2 == 1 ? dark : paper);
		disc(h * 0.05, 0.0115, red);
		foreach (var (ox, oz) in t.holes) disc(0.006, 0.013, Color.FromBytes(8, 8, 8), ox, oz);
	}
}

// the screen: the demonstration's count at the top, what the last shot hit, the rounds in the gun, messages
public sealed class RangeHud : Panel {
	public readonly Label demo, end, hit, rounds, help, toastText;
	readonly Panel dot, toastBox;
	const string CSS = @"
RangeHud { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; font-size: 15px; color: #e8eaee; font-family: Poppins; }
RangeHud .row { position: absolute; left: 0; right: 0; justify-content: center; }
RangeHud .row .label { padding: 6px 14px; background-color: #14171cd2; border-radius: 6px; }
RangeHud .demo { top: 48px; } RangeHud .demo .label { font-size: 17px; color: #ffdc8c; } RangeHud .demo.won .label { color: #82e696; }
RangeHud .end { top: 36%; } RangeHud .end .label { font-size: 22px; }
RangeHud .hit { top: 58%; } RangeHud .hit .label { color: #ffd678; }
RangeHud .help { bottom: 18px; } RangeHud .help .label { background-color: transparent; color: #c8ccd4aa; font-size: 12px; }
RangeHud .toast { bottom: 56px; } RangeHud .toast .label { max-width: 900px; border-left: 3px solid #ee7a20; }
RangeHud .rounds { position: absolute; right: 24px; bottom: 24px; padding: 6px 14px; font-size: 22px; background-color: #14171caa; border-radius: 6px; }
RangeHud .dot { position: absolute; left: 50%; top: 50%; width: 5px; height: 5px; margin-left: -2px; margin-top: -2px; border-radius: 3px; background-color: #f0f0f0c8; }
RangeHud .hidden { display: none; }
";
	readonly Panel demoRow, endRow, hitRow;
	public RangeHud() {
		StyleSheet.Parse(CSS);
		dot = AddChild(new Panel(this, "dot"));
		Label row(string cls, out Panel p) { p = AddChild(new Panel(this, "row " + cls)); return p.AddChild(new Label("", "label")); }
		demo = row("demo", out demoRow);
		end = row("end", out endRow);
		hit = row("hit", out hitRow);
		help = row("help", out _);
		toastText = row("toast", out toastBox);
		rounds = AddChild(new Label("", "rounds"));
	}
	static void Set(Label l, string s) { if (l.Text != s) l.Text = s; }
	public void Update(RangeShoot R, string toast) {
		bool on = R.limit > 0;
		Set(demo, on ? R.DemoLine(DemoCall.client) : "");
		demoRow.SetClass("hidden", !on);
		demoRow.SetClass("won", R.HasPassed);
		bool done = on && R.shots >= R.limit;
		Set(end, done ? (R.HasPassed ? "That's the course. They're impressed." : "That's the course. They don't look convinced.") : "");
		endRow.SetClass("hidden", !done);
		Set(hit, R.lastHitT > 0 ? R.lastHit : "");
		hitRow.SetClass("hidden", R.lastHitT <= 0);
		Set(rounds, R.RoundsLine());
		Set(help, "Left mouse fire    Right mouse aim    R reload    B work the action    Ctrl crouch (steadier)    Esc leave");
		Set(toastText, toast);
		toastBox.SetClass("hidden", toast.Length == 0);
		dot.SetClass("hidden", R.aim > 0.3);
	}
}
