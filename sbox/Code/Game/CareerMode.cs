// Career mode on foot (shop3d.cpp): put this on a GameObject with a ScreenPanel in a scene that has s&box's
// PlayerController and some ShopThings. It holds the career (CareerFiles), counts the shop's workstations and its store
// rating from the ShopThings standing in the scene (the original read them from the workshop map), shows the day, money
// and standing, and a prompt when you look at a thing within 2 m; E (s&box's use key) or F opens its screen. While a
// screen is open the player can't look or walk, and Esc closes it. With no career being played it shows the list of
// your careers first.
// (Not here yet: customers walking in and queueing as people, the minigames at the machines, the range demonstration,
// the level editor's build mode: the shop is built in the s&box editor instead.)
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
	// the building of each kind of property you can own ("" = this scene stands in for it)
	[Property] public string GarageScene { get; set; } = "";
	[Property] public string ShackScene { get; set; } = "";
	[Property] public string RetailScene { get; set; } = "";
	[Property] public string WarehouseScene { get; set; } = "";

	public static CareerMode Current { get; private set; }
	public readonly CareerScreens screens = new();
	readonly Im im = new();
	CareerHud hud;
	static double shopHour = 8;       // the shop's clock: 8:00 at opening, a whole day in 20 minutes, it stops at 24
	float gunsT, noteT, toastT;
	string toastText = "";
	const double INCHES_A_METRE = 39.3700787;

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
		var sp = Components.Get<ScreenPanel>();
		if (sp != null) { hud = new CareerHud(); sp.GetPanel().AddChild(hud); }
		if (!active) screens.Open(4);   // (no career being played: pick one first)
		else NoteThings();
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
		bool open = screens.thing >= 0;
		ShopThing look = null;
		if (open) {
			if (Input.EscapePressed && screens.thing != 4) { Input.EscapePressed = false; screens.Close(); }
		} else if (active) {
			look = Facing();
			if (look != null && (Input.Pressed("use") || Input.Keyboard.Pressed("f"))) Use(look);
		}
		open = screens.thing >= 0;
		if (Player != null) {
			Player.UseInputControls = !open;
			if (open) Player.WishVelocity = Vector3.Zero;
		}
		Mouse.Visibility = open ? MouseVisibility.Visible : MouseVisibility.Hidden;
		if (toastT > 0) toastT -= dt;
		if (hud == null) return;
		im.Begin(hud.body);
		bool still = screens.Draw(im);
		im.End();
		hud.window.SetClass("hidden", !still);
		Set(hud.top, active ? TopLine() : "");
		Set(hud.prompt, !still && look != null ? "E  " + PromptFor(look) : "");
		hud.prompt.SetClass("hidden", still || look == null);
		hud.dot.SetClass("hidden", still || !active);
		Set(hud.help, still || !active ? "" : "WASD walk    E (or F) use    Esc menu");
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
			if (ShopThing.thingOf(t.Type) < 0) continue;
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
		if (CareerScreens.machinePrompt(type).Length > 0) { screens.Open(5, type); return; }   // (a machine with work waiting)
		if (CareerScreens.kindsAt(type) != null) Toast("Nothing on your workbench needs this machine right now.");
		screens.Open(ShopThing.thingOf(type));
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
