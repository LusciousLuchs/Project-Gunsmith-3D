// The photo on a customer's ID card (careermode.cpp careerRenderPortraits): a little studio far below the shop, with a
// grey backdrop and two lamps, where a citizen dressed as that customer stands in front of a camera of its own. The
// picture goes onto the card (CounterPapers.cs); until their clothes have loaded, the card shows a plain silhouette.
// One customer at a time: only one card is ever open.
using Sandbox;
using Sandbox.Citizen;

namespace PolyGun;

public sealed class IdPhotos {
	const float WAIT = 0.4f, SETTLE = 3f, EVERY = 0.25f;   // seconds: before the first picture; until everything has surely loaded; between pictures
	static readonly Vector3 AT = new(0, 0, -3000);          // where the studio stands (inches)
	public Model Citizen;
	readonly GameObject parent;
	GameObject room, who, camGo;
	SkinnedModelRenderer body;
	CitizenAnimationHelper anim;
	CameraComponent cam;
	Texture photo;
	string of = "";
	float t, sincePhoto;
	bool taken;
	int asked;                           // frames since the card last asked
	public int pictures;                 // (the checks: taken so far)
	public IdPhotos(GameObject parent) { this.parent = parent; }

	void Build() {
		room = new GameObject(parent, true, "ID photo studio");
		room.WorldPosition = AT;
		who = new GameObject(room, true, "Sitter");
		body = who.AddComponent<SkinnedModelRenderer>();
		body.UseAnimGraph = true;
		anim = who.AddComponent<CitizenAnimationHelper>();
		anim.Target = body;
		var sh = new ShopShapes(room);   // the backdrop, behind them (they face +x)
		sh.Begin();
		sh.Box(AT + new Vector3(-24, 0, 50), new Vector3(2, 160, 160), new Vector3(1, 0, 0), new Vector3(0, 0, 1), Color.FromBytes(176, 184, 192));
		sh.End();
		foreach (var (x, y, z, k) in new[] { (60f, 45f, 90f, 2.2f), (55f, -50f, 65f, 1.2f) }) {
			var lamp = new GameObject(room, true, "Studio lamp");
			lamp.WorldPosition = AT + new Vector3(x, y, z);
			var l = lamp.AddComponent<PointLight>();
			l.LightColor = new Color(k, k * 0.98f, k * 0.94f);
			l.Radius = 260;
			l.Shadows = false;
		}
		camGo = new GameObject(room, true, "ID photo camera");
		cam = camGo.AddComponent<CameraComponent>(false);   // (switched off: it only takes pictures when asked)
		cam.IsMainCamera = false;
		cam.FieldOfView = 24;
		cam.ZNear = 4; cam.ZFar = 200;
		cam.BackgroundColor = Color.FromBytes(176, 184, 192);
	}

	// the card asks each frame it's shown: the picture of this customer, or null while there isn't one yet
	public Texture Of(string name, int person) {
		if (Citizen == null) return null;
		asked = 0;
		string k = name + "#" + person;
		if (k != of) {
			of = k; t = 0; sincePhoto = 0; taken = false;
			if (room == null) Build();
			room.Enabled = true;
			body.Model = Citizen;
			float s = ShopPeople.Outfit(who, body, name, person, false);
			who.WorldPosition = AT;
			who.WorldRotation = Rotation.From(0, 0, 0);
			// head and shoulders: the camera level with the face, 42 inches in front
			var eye = AT + new Vector3(42, 0, 62 * s);
			camGo.WorldPosition = eye;
			camGo.WorldRotation = Rotation.LookAt(new Vector3(-1, 0, 0), new Vector3(0, 0, 1));
		}
		return taken ? photo : null;
	}
	// each frame: another picture while their clothes and hair may still be loading, then the studio is switched off
	public void Step(float dt) {
		if (room == null || !room.Enabled) return;
		if (++asked > 3) { room.Enabled = false; of = ""; return; }   // (the card was put away)
		if (t > SETTLE) return;
		t += dt; sincePhoto += dt;
		anim.IsGrounded = true;
		anim.WithVelocity(Vector3.Zero);
		anim.WithLook(new Vector3(1, 0, 0), 1, 1, 0);
		if (t < WAIT || (taken && sincePhoto < EVERY)) return;
		sincePhoto = 0;
		photo ??= Texture.CreateRenderTarget("polygun_id_photo", ImageFormat.RGBA8888, new Vector2(284, 356));
		if (cam.RenderToTexture(photo)) { taken = true; pictures++; }
	}
}
