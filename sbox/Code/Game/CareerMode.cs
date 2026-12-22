// Career mode on foot (shop3d.cpp): put this on a GameObject with a ScreenPanel in a scene that has s&box's
// PlayerController and some ShopThings. It holds the career (CareerFiles), counts the shop's workstations and its store
// rating from the ShopThings standing in the scene (the original read them from the workshop map), shows the day, money
// and standing, and a prompt when you look at a thing within 2 m; E (s&box's use key) or F opens its screen. While a
// screen is open the player can't look or walk, and Esc closes it. With no career being played it shows the list of
// your careers first.
// Customers walk in and queue as s&box citizens (ShopPeople.cs), the papers are laid on the counter (CounterPapers.cs),
// your guns stand on the displays (Displays.cs) and the machines' steps are played as minigames (Minigames.cs). A big
// contract's range demonstration is another scene (DemoRange.cs); its result is told when you're back.
// (Not here: the level editor's build mode: the shop is built in the s&box editor instead.)
using Sandbox;
using Sandbox.UI;
using static PolyGun.career;
using static PolyGun.CareerFiles;

namespace PolyGun;

[Title("PolyGun career")]
public sealed class CareerMode : Component {
	public const string DESIGNER_SCENE = "scenes/designer.scene";
	// set while the designer was opened from the career: the designer's Back to the shop button goes there
	public static string ReturnScene;
	public static void BackToShop() {
		string s = string.IsNullOrEmpty(ReturnScene) ? "scenes/career.scene" : ReturnScene;
		ReturnScene = null;
		Game.ChangeScene(s);
	}

	// the player walking about (its look and walking are switched off while a screen is open)
	[Property] public PlayerController Player { get; set; }
	// this scene's file, for coming back from the designer
	[Property] public string ThisScene { get; set; } = "scenes/career.scene";
	// where contracts' range demonstrations are shot
	[Property] public string RangeScene { get; set; } = "scenes/range.scene";
	// the building of each kind of property you can own ("" = this scene stands in for it)
	[Property] public string GarageScene { get; set; } = "";
	[Property] public string ShackScene { get; set; } = "";
	[Property] public string RetailScene { get; set; } = "";
	[Property] public string WarehouseScene { get; set; } = "";
	// the people in the shop: s&box's citizen (models/citizen/citizen.vmdl); without one they're worked out but not shown
	[Property] public Model CitizenModel { get; set; }

	public static CareerMode Current { get; private set; }
	public readonly CareerScreens screens = new();
	readonly Im im = new();
	CareerHud hud;
	static double shopHour = 8;       // the shop's clock: 8:00 at opening, a whole day in 20 minutes, it stops at 24
	float gunsT, noteT, toastT;
	string toastText = "";
	const double INCHES_A_METRE = 39.3700787;
	// the shop's people, the guns on its displays, the minigame at a machine, and the plain shapes they draw with
	public ShopPeople people;
	IdPhotos photos;
	public Displays displays;
	public readonly Minigame mini = new();
	ShopShapes shapes;
	MiniHud miniHud;
	string displaysFor = "";
	Vector3 startAt;
	bool miniCam; float camFov;

	protected override void OnStart() {
		Current = this;
		files = new DataFiles();
		setUserCartridgesDir("Rounds");
		toast = s => { toastText = s; toastT = 5; };
		openDesigner = OpenDesigner;
		goTo = GoTo;
		leave = () => { careerLeave(); screens.Open(4); };
		newDay = NewDay;
		gunsStale = true;
		CareerScreens.startMini = st => StartMini(st);
		shapes = new ShopShapes(GameObject);
		CareerScreens.startDemo = StartDemo;
		people = new ShopPeople(GameObject) { Citizen = CitizenModel, Blocked = WallBetween };
		photos = new IdPhotos(GameObject) { Citizen = CitizenModel };
		IdCardPaper.Photo = w => photos.Of(w.name, w.id);
		displays = new Displays(GameObject);
		if (Player != null) startAt = Player.WorldPosition;
		var sp = Components.Get<ScreenPanel>();
		if (sp != null) { hud = new CareerHud(); sp.GetPanel().AddChild(hud); sp.GetPanel().AddChild(miniHud = new MiniHud()); }
		if (!active) screens.Open(4);   // (no career being played: pick one first)
		else NoteThings();
		if (DemoCall.verdict.Length > 0) { Toast(DemoCall.verdict); toastT = 9; DemoCall.verdict = ""; }   // (back from a demonstration)
	}
	void StartDemo(int contract) {
		if (!DemoCall.Ask(contract)) return;
		careerSave();
		ReturnScene = ThisScene;
		Game.ChangeScene(RangeScene);
	}

	// is a wall (or anything that isn't one of the shop's things or you) in the way between two spots on the floor? Asked
	// with a ball as wide as a person's middle at knee and chest height
	SceneTrace walls; bool wallsReady;
	void ReadyWalls() {
		wallsReady = Scene != null;
		if (!wallsReady) return;
		walls = Scene.Trace.IgnoreDynamic();
		if (Player?.GameObject != null) walls = walls.IgnoreGameObjectHierarchy(Player.GameObject);
		foreach (var t in ShopThing.All) if (t.GameObject != null) walls = walls.IgnoreGameObjectHierarchy(t.GameObject);
	}
	bool WallBetween(double ax, double az, double bx, double bz) {
		if (!wallsReady) return false;
		float floor = people.Floor;
		foreach (float h in new[] { 20f, 48f }) {
			Vector3 a = ShopPeople.World(ax, az, floor + h), b = ShopPeople.World(bx, bz, floor + h);
			var r = walls.Ray(a, b).Radius(7).Run();
			if (r.StartedSolid) r = walls.Ray(a, b).Radius(0).Run();   // (already touching something: only a wall right across counts)
			if (r.Hit) return true;
		}
		return false;
	}

	protected override void OnDestroy() {
		careerSave();
		if (Current == this) Current = null;
	}

	protected override void OnUpdate() {
		float dt = Time.Delta;
		careerTestPoll();
		if ((gunsT += dt) > 1.5f) { gunsT = 0; gunsStale = true; }
		if (active) {
			if ((noteT += dt) > 1) { noteT = 0; NoteThings(); }
			shopHour = Math.Min(24.0, shopHour + dt * 24.0 / (20 * 60));
		}
		// the shop's people, displays and papers; a machine's minigame (it has the camera and the mouse meanwhile)
		float floorZ = Player != null ? Player.WorldPosition.z : 0;
		bool held = Input.Down("attack1") || Input.Keyboard.Down("space");
		if (mini.on) {
			var h = new Minigame.Hands {
				esc = Input.EscapePressed, accept = Input.Keyboard.Pressed("enter"), held = held,
				quench = Input.Pressed("attack2") || Input.Keyboard.Pressed("q"),
				mouseOn = y => { var cam = Scene?.Camera; if (cam == null) return null; var r = cam.ScreenPixelToRay(Mouse.Position); return mini.RayOn(r.Position, r.Forward, y); },
			};
			if (h.esc) Input.EscapePressed = false;
			mini.Update(dt, h);
		}
		MiniCamera();
		ShopFrame(dt, floorZ, held);
		bool open = screens.thing >= 0;
		ShopThing look = null;
		if (open) {
			if (Input.EscapePressed && screens.thing != 4) { Input.EscapePressed = false; screens.Close(); }
		} else if (active && !mini.on) {
			look = Facing();
			if (look != null && (Input.Pressed("use") || Input.Keyboard.Pressed("f"))) Use(look);
		}
		open = screens.thing >= 0 || mini.on;
		if (Player != null) {
			Player.UseInputControls = !open;
			if (open) Player.WishVelocity = Vector3.Zero;
		}
		Mouse.Visibility = open ? MouseVisibility.Visible : MouseVisibility.Hidden;   // (a minigame: the mouse points at the work)
		if (toastT > 0) toastT -= dt;
		miniHud?.Update(mini);
		if (hud == null) return;
		im.Begin(hud.body);
		bool still = screens.Draw(im);
		im.End();
		hud.window.SetClass("hidden", !still);
		Set(hud.top, active && !mini.on ? TopLine() : "");
		hud.top.SetClass("hidden", mini.on);
		Set(hud.prompt, !still && look != null ? "E  " + PromptFor(look) : "");
		hud.prompt.SetClass("hidden", still || look == null);
		hud.dot.SetClass("hidden", still || !active || mini.on);
		Set(hud.help, still || !active || mini.on ? "" : "WASD walk    E (or F) use    Esc menu");
		hud.toastBox.SetClass("hidden", toastT <= 0 || toastText.Length == 0);
		Set(hud.toastText, toastText);
	}
	static void Set(Label l, string s) { if (l != null && l.Text != s) l.Text = s; }

	// ---------------------------------------------------------------- the things in the shop
	void NoteThings() { if (active && ShopThing.All.Count > 0) careerNoteThings(ShopThing.All, CAREER.here); }
	// what you're looking at, close enough to use (shop3d.cpp facing): from the camera, along the floor
	ShopThing Facing() {
		var cam = Scene?.Camera;
		if (cam == null) return null;
		Vector3 eye = cam.WorldPosition, f = cam.WorldRotation.Forward;
		double fl = Math.Sqrt(f.x * f.x + f.y * f.y);
		if (fl < 1e-6) return null;
		ShopThing best = null; double bd = 1e9;
		foreach (var t in ShopThing.All) {
			if (ShopThing.thingOf(t.Type) < 0 && displaySlots(t.Type) <= 0) continue;   // (a display: its guns are chosen there)
			var p = t.WorldPosition;
			double dx = (p.x - eye.x) / INCHES_A_METRE, dy = (p.y - eye.y) / INCHES_A_METRE, d = Math.Sqrt(dx * dx + dy * dy);
			if (d > 2.0) continue;
			double look = d < 1e-6 ? 1 : (dx * f.x + dy * f.y) / (d * fl);
			if (d > 0.9 && look < 0.45) continue;   // (right beside it counts; further off you have to face it)
			double score = d - look;
			if (score < bd) { bd = score; best = t; }
		}
		return best;
	}
	static string PromptFor(ShopThing t) {
		if (displaySlots(t.Type) > 0) return "Choose the guns on show (" + Displays.NameOf(t.Type) + ")";
		string mp = CareerScreens.machinePrompt(t.Type);
		if (mp.Length > 0) return mp;
		int waiting = 0;
		foreach (var w in CAREER.walkins) if (w.state == 0 && (CAREER.props.Count == 0 || w.prop == CAREER.here)) waiting++;
		switch (ShopThing.thingOf(t.Type)) {
			case 0: return "Use the computer: online store, contracts, staff";
			case 1: return t.Type == "station_bench" ? "Your guns: rate them, build copies" : "Your guns (at the workstation)";
			case 2: return waiting > 0 ? sprintf("Serve at the counter (%d waiting)", waiting) : "The counter (nobody waiting)";
			case 3: return "Close up for the day";
		}
		return "";
	}
	void Use(ShopThing t) {
		string type = t.Type;
		if (displaySlots(type) > 0) { screens.OpenDisplay(t); return; }
		if (CareerScreens.machinePrompt(type).Length > 0 && StartMini(type, t)) return;   // (a machine with work waiting: its minigame)
		if (CareerScreens.kindsAt(type) != null) Toast("Nothing on your workbench needs this machine right now.");
		screens.Open(ShopThing.thingOf(type));
	}
	// ---------------------------------------------------------------- the shop's people, displays, papers and the minigame
	void ShopFrame(float dt, float floorZ, bool held) {
		if (shapes == null) return;
		if (active && CAREER.here + "|" + careerDir() != displaysFor) {   // (a career begun or another property: its displays' guns)
			displaysFor = CAREER.here + "|" + careerDir();
			Displays.Load();
			NoteThings();
		}
		ReadyWalls();
		photos?.Step(dt);
		shapes.Begin();
		if (active) {
			var things = ShopPeople.ThingsNow();
			people.Citizen ??= CitizenModel;
			people.Step(Math.Min(dt, 0.1f), things, CAREER, (startAt.x / INCHES_A_METRE, -startAt.y / INCHES_A_METRE), floorZ);
			people.Show();
			var at = people.AtCounter(things);
			foreach (var c in ShopThing.All)
				if (at != null && c.Type == "shop_counter") {
					CounterPapers.Draw(shapes, new Vector3(c.WorldPosition.x, c.WorldPosition.y, floorZ), c.WorldRotation.Forward, ShopPeople.World(at.x, at.z, floorZ), (float)at.idle);
					break;
				}
			displays.Update(floorZ, Time.Now);
		}
		if (mini.on) mini.Draw(shapes, held);
		shapes.End();
	}
	// a machine's minigame (miniStart): at the machine standing here (or the first of its kind)
	bool StartMini(string type, ShopThing at = null) {
		if (at == null) foreach (var t in ShopThing.All) if (t.Type == type) { at = t; break; }
		if (at == null) return false;
		float floorZ = Player != null ? Player.WorldPosition.z : at.WorldPosition.z;
		return mini.Start(type, new Vector3(at.WorldPosition.x, at.WorldPosition.y, floorZ), at.WorldRotation.Forward);
	}
	// while a minigame runs the camera looks at the work from the machine's own place (miniCamera; the original's view is
	// 55 degrees high), the player stands still and the mouse is free; after, it's the player's camera again
	void MiniCamera() {
		var cam = Scene?.Camera;
		if (mini.on) {
			if (Player != null) { Player.UseCameraControls = false; Player.UseLookControls = false; Player.UseInputControls = false; Player.WishVelocity = Vector3.Zero; }
			if (cam != null) {
				if (!miniCam) camFov = cam.FieldOfView;
				var (from, to) = mini.Camera();
				cam.WorldPosition = from;
				cam.WorldRotation = Rotation.LookAt(to - from, new Vector3(0, 0, 1));
				float aspect = Screen.Height > 0 ? Screen.Width / Screen.Height : 16f / 9f;
				cam.FieldOfView = 2 * MathF.Atan(MathF.Tan(27.5f * MathF.PI / 180) * aspect) * 180 / MathF.PI;   // (s&box's is across)
			}
			miniCam = true;
		} else if (miniCam) {
			miniCam = false;
			if (cam != null) cam.FieldOfView = camFov;
			if (Player != null) { Player.UseCameraControls = true; Player.UseLookControls = true; }
		}
	}

	string TopLine() {
		var C = CAREER;
		string where = "";
		var hp = propertyById(C, C.here);
		if (hp != null) {
			where = string.IsNullOrEmpty(hp.name) ? placeName(hp.kind) : hp.name;
			if (hp.sells()) where += sprintf("   store %.1f / 5", hp.rating);
		}
		double h = shopHour % 24.0;
		int hh = (int)h, mm = (int)((h - hh) * 60);
		return sprintf("Day %d  %02d:%02d%s    $%.0f    %s    %s", C.day, hh, mm, shopHour >= 24 ? " (closed: end the day at the door)" : "", C.money, tierName(C.reputation), where);
	}

	// ---------------------------------------------------------------- what the screens ask for
	void NewDay() {
		shopHour = 8;
		int waiting = 0;
		foreach (var w in CAREER.walkins) if (w.state == 0) waiting++;
		Toast(sprintf("Day %d. ", CAREER.day) + (waiting > 0 ? sprintf("%d customer%s at the counter.", waiting, waiting == 1 ? "" : "s") : "Nobody at the counter yet."));
	}
	// the designer, with this gun open in it (as the original's openDesignInEditor: it takes the designer's place, and
	// saving it saves the blueprint); its Back to the shop button comes back here
	void OpenDesigner(Design d, string name) {
		careerSave();
		if (d != null) {
			files.write("autosave.json", designToJson(d));   // (the designer opens what it last had: Workshop.OnStart)
			files.write("autosave.name", name ?? "");
		}
		ReturnScene = string.IsNullOrEmpty(ThisScene) ? "scenes/career.scene" : ThisScene;
		Game.ChangeScene(DESIGNER_SCENE);
	}
	string SceneFor(string kind) => kind switch { "shack" => ShackScene, "retail" => RetailScene, "warehouse" => WarehouseScene, _ => GarageScene };
	// to one of your properties (careerGoTo): its own building if it has a scene, else this one stands in for it
	void GoTo(int id) {
		var p = propertyById(CAREER, id);
		if (p == null) return;
		CAREER.here = id;
		careerSave();
		string sc = SceneFor(p.kind);
		if (!string.IsNullOrEmpty(sc) && sc != ThisScene) { Game.ChangeScene(sc); return; }
		NoteThings();
		Toast("You're at your " + (string.IsNullOrEmpty(p.name) ? placeName(p.kind) : p.name) + ".");
	}
}

// the screen: the day and money top left, a dot where you look, the prompt under it, the open thing's window, messages
public sealed class CareerHud : Panel {
	public readonly Label top, prompt, help, toastText;
	public readonly Panel dot, window, body, toastBox;
	const string CSS = @"
CareerHud { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; font-size: 15px; color: #e8eaee; font-family: Poppins; }
.ctop { position: absolute; left: 12px; top: 12px; padding: 6px 12px; background-color: #14171caa; border-radius: 6px; }
.cdot { position: absolute; left: 50%; top: 50%; width: 5px; height: 5px; margin-left: -2px; margin-top: -2px; border-radius: 3px; background-color: #f0f0f0c8; }
.cprompt { position: absolute; left: 0; right: 0; top: 50%; margin-top: 40px; justify-content: center; }
.cprompt .label { padding: 6px 14px; background-color: #14171cbe; border-radius: 6px; color: #ffd678; }
.chelp { position: absolute; left: 0; right: 0; bottom: 18px; justify-content: center; color: #c8ccd4aa; font-size: 12px; }
.cwindow { position: absolute; left: 6%; right: 6%; top: 5%; bottom: 5%; padding: 16px; background-color: #1b1e24f4; border-radius: 8px; border-top: 3px solid #ee7a20; flex-direction: column; overflow: scroll; pointer-events: all; gap: 6px; }
.cbody { flex-direction: column; gap: 6px; flex-shrink: 0; }
.ctoast { position: absolute; bottom: 48px; left: 0; right: 0; justify-content: center; }
.ctoast .msg { padding: 8px 16px; background-color: #1b1e24f2; border-radius: 6px; border-left: 3px solid #ee7a20; max-width: 900px; }
.hidden { display: none; }
";
	public CareerHud() {
		StyleSheet.Parse(CSS);
		StyleSheet.Parse(Im.CSS);
		top = AddChild(new Label("", "ctop"));
		dot = AddChild(new Panel(this, "cdot"));
		var pr = AddChild(new Panel(this, "cprompt"));
		prompt = pr.AddChild(new Label("", "label"));
		help = AddChild(new Label("", "chelp"));
		window = AddChild(new Panel(this, "cwindow"));
		body = window.AddChild(new Panel(window, "cbody"));
		toastBox = AddChild(new Panel(this, "ctoast"));
		toastText = toastBox.AddChild(new Label("", "msg"));
	}
}
