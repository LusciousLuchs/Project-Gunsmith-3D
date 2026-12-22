// The paperwork as paper (panel_career.cpp paper::form, paper::idCard): the transfer form and the ID card drawn like the
// real things, a printed form (a made-up agency, AFRaC, and its Form 7140) filled in by hand in blue ink, and a plastic
// licence with the customer's photo. Panels, laid out once per walk-in and their details (rebuilt when those change),
// shown in the counter's Form and ID steps. And the papers on the counter in 3D (shop3d.cpp drawCounterPapers): the
// customer standing at the counter lays the form down, then the ID a moment later, slid across to you.
// (The photo is a likeness drawn in their skin tone: the original drew their face from the character maker, which this
// port leaves to s&box's citizens.)
using Sandbox;
using Sandbox.UI;
using static PolyGun.career;

namespace PolyGun;

public sealed class FormPaper : Panel {
	// what it shows (the checks read these): each boxed field's printed label and what's written in it
	public readonly List<(string label, string value)> Fields = new();
	public string Answers = "";
	public bool Signed;
	string key;
	const string CSS = @"
FormPaper { position: relative; flex-direction: column; flex-shrink: 0; width: 820px; max-width: 100%; padding: 18px; background-color: #fbf9f2; border-radius: 2px; box-shadow: 5px 6px 4px #0000005a; color: #141416; font-size: 15px; font-family: Poppins; }
FormPaper .fhead { flex-direction: row; align-items: flex-start; }
FormPaper .agency { flex-direction: column; width: 200px; }
FormPaper .agency .l1 { font-size: 10.8px; font-weight: 700; }
FormPaper .agency .l2 { font-size: 9.9px; color: #5f5f64; margin-top: 2px; }
FormPaper .ftitle { flex-grow: 1; flex-direction: column; align-items: center; }
FormPaper .ftitle .t { font-size: 24px; font-weight: 700; }
FormPaper .ftitle .s { font-size: 12px; color: #5f5f64; }
FormPaper .fno { width: 118px; height: 37px; flex-direction: column; padding: 3px 6px; border: 1.5px solid #141416; }
FormPaper .fno .n { font-size: 14px; font-weight: 700; }
FormPaper .fno .r { font-size: 9.9px; color: #5f5f64; }
FormPaper .warn { font-size: 10.5px; color: #5f5f64; margin: 6px 0 5px 0; }
FormPaper .bar { height: 22px; padding-left: 6px; align-items: center; background-color: #141416; color: #ffffff; font-size: 13.8px; font-weight: 700; }
FormPaper .frow { flex-direction: row; height: 34px; }
FormPaper .field { flex-direction: column; background-color: #e8eef8; border: 1px solid #3c3c42; overflow: hidden; }
FormPaper .field .lab { font-size: 10.2px; color: #5f5f64; margin: 2px 0 0 4px; }
FormPaper .field .val { font-size: 16.2px; color: #1c3096; margin: 0 0 0 8px; white-space: nowrap; }
FormPaper .gap { height: 8px; flex-shrink: 0; }
FormPaper .yn { flex-direction: row; justify-content: flex-end; padding-right: 22px; gap: 26px; font-size: 10.8px; font-weight: 700; margin-top: 2px; }
FormPaper .q { flex-direction: row; align-items: center; padding: 4px 0 4px 6px; border-bottom: 1px solid #bebcb4; }
FormPaper .q.alt { background-color: #f0eee6; }
FormPaper .q .qt { flex-grow: 1; flex-shrink: 1; font-size: 12.9px; white-space: normal; padding-right: 22px; }
FormPaper .box { position: relative; width: 14px; height: 14px; flex-shrink: 0; margin: 0 21px 0 21px; background-color: #ffffff; border: 1.2px solid #141416; }
FormPaper .box .xa { position: absolute; left: -2px; top: 6px; width: 18px; height: 2.2px; background-color: #1c3096; transform: rotate(40deg); }
FormPaper .box .xb { position: absolute; left: -2px; top: 6px; width: 18px; height: 2.2px; background-color: #1c3096; transform: rotate(-40deg); }
FormPaper .cert { font-size: 11.7px; white-space: normal; margin: 5px 0 6px 0; }
FormPaper .sign { flex-direction: row; height: 39px; }
FormPaper .scrawl { font-size: 20px; font-weight: 700; font-style: italic; color: #1c3096; margin: 0 0 0 16px; }
FormPaper .flourish { height: 1.6px; width: 60%; margin-left: 12px; background-color: #1c3096; transform: rotate(-2deg); }
FormPaper .blank { font-size: 11.2px; color: #aa3c32; margin: 4px 0 0 16px; }
FormPaper .foot { flex-direction: row; justify-content: space-between; margin-top: 10px; font-size: 9.9px; color: #5f5f64; }
";
	public FormPaper() { StyleSheet.Parse(CSS); }
	static Label L(Panel p, string text, string cls) => p.AddChild(new Label(text, cls));
	static Panel P(Panel p, string cls) => p.AddChild(new Panel(p, cls));
	static void Width(Panel p, float share) { if (p.Style != null) p.Style.Width = Length.Percent(share * 100); }

	// shows this walk-in's form (on this day of the career)
	public static FormPaper Shown;   // (the last one shown: the checks)
	public void Show(Walkin w, int day) {
		Shown = this;
		string k = string.Join("|", w.name, w.sex, w.height, w.weight, w.address, w.dob, w.birthPlace, w.answers, w.signedForm, day);
		if (k == key) return;
		key = k;
		DeleteChildren(true);
		Fields.Clear();
		Answers = w.answers; Signed = w.signedForm;
		// the heading: the agency on the left, the title in the middle, the form number boxed on the right
		var head = P(this, "fhead");
		var ag = P(head, "agency");
		L(ag, "AGENCY OF FIREARM\nREGULATION AND CONTROL", "l1");
		L(ag, "AFRaC", "l2");
		var ti = P(head, "ftitle");
		L(ti, "Firearm Transfer Record", "t");
		L(ti, "Part I: over-the-counter transfer", "s");
		var no = P(head, "fno");
		L(no, "Form 7140", "n");
		L(no, "Revised March 2030", "r");
		L(this, "Print in ink. Read every question before answering. A false answer on this record is a criminal offence.", "warn");
		// Section A
		L(this, "Section A  -  To be filled in, in person, by the buyer", "bar");
		void row(params (float share, string label, string value)[] cells) {
			var r = P(this, "frow");
			foreach (var c in cells) field(r, c.share, c.label, c.value);
		}
		row((0.58f, "1. Full name (first, middle, last)", w.name), (0.12f, "2. Sex", w.sex), (0.15f, "3. Height", w.height), (0.15f, "4. Weight", w.weight));
		row((0.72f, "5. Home address (number, street, city, state, ZIP)", w.address), (0.28f, "6. Date of birth (MM/DD/YYYY)", w.dob));
		row((0.55f, "7. Place of birth (city and state, or country)", w.birthPlace), (0.45f, "8. Today's date", "day " + day + ", 2031"));
		P(this, "gap");
		// Section B: the questions, with Yes and No boxes on the right
		L(this, "Section B  -  Mark every question with an X under Yes or No", "bar");
		var yn = P(this, "yn");
		L(yn, "Yes", ""); L(yn, "No", "");
		var Q = formQuestions();
		for (int i = 0; i < Q.Count; i++) {
			char a = i < w.answers.Length ? w.answers[i] : ' ';
			var q = P(this, "q");
			q.SetClass("alt", i % 2 == 1);
			L(q, (i + 9) + ".  " + Q[i], "qt");
			box(q, a == 'Y');
			box(q, a == 'N');
		}
		P(this, "gap");
		// Section C: the signature
		L(this, "Section C  -  Certification", "bar");
		L(this, "I certify that every answer I have given in Sections A and B is true, correct and complete, that I am the person "
		        + "buying the firearm and not buying it for anyone else, and that I understand a false answer is a crime.", "cert");
		var sg = P(this, "sign");
		var sf = field(sg, 0.7f, "Buyer's signature", "");
		if (w.signedForm) {   // a slanted scrawl of their name, underlined with a flourish
			L(sf, w.name, "scrawl");
			P(sf, "flourish");
		} else L(sf, "(left blank)", "blank");
		field(sg, 0.3f, "Date signed", w.signedForm ? "day " + day : "");
		var ft = P(this, "foot");
		L(ft, "AFRaC Form 7140 (Rev. 03/2030)", "");
		L(ft, "Page 1 of 1", "");
	}
	// a boxed field: a small printed label in the corner, what they wrote in ink below it
	Panel field(Panel row, float share, string label, string value) {
		var f = P(row, "field");
		Width(f, share);
		L(f, label, "lab");
		if (value.Length > 0) L(f, value, "val");
		Fields.Add((label, value));
		return f;
	}
	static void box(Panel q, bool x) {
		var b = P(q, "box");
		if (x) { P(b, "xa"); P(b, "xb"); }   // a hand-drawn X, a little past the box
	}
	public string Value(string labelStart) { foreach (var (l, v) in Fields) if (l.StartsWith(labelStart, StringComparison.Ordinal)) return v; return null; }
}

public sealed class IdCardPaper : Panel {
	public readonly List<(string label, string value)> Fields = new();
	public Color Band, Skin;
	string key;
	const string CSS = @"
IdCardPaper { position: relative; flex-shrink: 0; width: 470px; height: 296px; border-radius: 14px; border: 1.5px solid #78787d; background: linear-gradient(to right, #ecf2f6, #f6f0e4); box-shadow: 4px 6px 4px #00000064; overflow: hidden; font-family: Poppins; color: #141416; }
IdCardPaper .wave { position: absolute; left: 0; width: 100%; height: 1px; background-color: #96aabe46; }
IdCardPaper .band { position: absolute; left: 0; top: 0; width: 100%; height: 19%; flex-direction: row; justify-content: space-between; align-items: center; padding: 0 14px; color: #ffffff; }
IdCardPaper .band .st { font-size: 20px; font-weight: 700; }
IdCardPaper .band .dl { font-size: 15.8px; font-weight: 700; color: #ffffffeb; }
IdCardPaper .photo { position: absolute; left: 14px; top: 25%; width: 142px; height: 178px; background-color: #b4b4b9; border: 1px solid #5a5a5f; overflow: hidden; }
IdCardPaper .photo .shot { position: absolute; left: 0; top: 0; width: 100%; height: 100%; background-size: cover; background-position: center; }
IdCardPaper .photo .head { position: absolute; left: 30%; top: 16%; width: 40%; height: 38%; border-radius: 50%; }
IdCardPaper .photo .neck { position: absolute; left: 42%; top: 48%; width: 16%; height: 14%; }
IdCardPaper .photo .shoulders { position: absolute; left: 8%; top: 60%; width: 84%; height: 60%; border-radius: 45% 45% 0 0; }
IdCardPaper .photo .hair { position: absolute; left: 28%; top: 12%; width: 44%; height: 16%; border-radius: 50% 50% 20% 20%; }
IdCardPaper .details { position: absolute; left: 172px; top: 25%; right: 12px; flex-direction: column; gap: 6px; }
IdCardPaper .drow { flex-direction: row; gap: 14px; }
IdCardPaper .item { flex-direction: column; }
IdCardPaper .item .l { font-size: 9.3px; font-weight: 700; color: #af2828; }
IdCardPaper .item .v { font-size: 14.7px; }
IdCardPaper .item .v.b { font-weight: 700; }
IdCardPaper .item .v.addr { font-size: 13.5px; white-space: normal; }
IdCardPaper .sig { position: absolute; left: 18px; top: 89%; font-size: 15px; font-weight: 700; font-style: italic; color: #1c3096; white-space: nowrap; }
";
	public IdCardPaper() { StyleSheet.Parse(CSS); }
	static Label L(Panel p, string text, string cls) => p.AddChild(new Label(text, cls));
	static Panel P(Panel p, string cls) => p.AddChild(new Panel(p, cls));
	static uint fnv(string s) { uint h = 2166136261u; foreach (char c in s ?? "") h = (h ^ (byte)c) * 16777619u; return h; }
	// a skin tone for their photo: one of ten, by their number (the original's lookFor draws ten tones evenly)
	public static Color SkinOf(int id) {
		int[][] tones = { new[] { 247, 216, 192 }, new[] { 236, 196, 165 }, new[] { 226, 182, 146 }, new[] { 214, 166, 128 }, new[] { 198, 145, 108 },
		                  new[] { 176, 122, 88 }, new[] { 150, 100, 70 }, new[] { 122, 80, 56 }, new[] { 96, 62, 44 }, new[] { 74, 48, 34 } };
		ulong z = (ulong)id * 0x9E3779B97F4A7C15UL; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z ^= z >> 27;
		var t = tones[(int)(z % 10)];
		return Color.FromBytes(t[0], t[1], t[2]);
	}

	// their picture (IdPhotos.cs), null while there isn't one yet: the silhouette stands in
	public static Func<Walkin, Texture> Photo;
	Panel photoBox;
	public bool HasPhoto { get; private set; }
	void PutPhoto(Walkin w) {
		if (Photo == null || photoBox == null) return;
		var t = Photo(w);   // (asked every frame the card is shown: the studio is only lit meanwhile)
		if (t == null || HasPhoto) return;
		HasPhoto = true;
		var s = P(photoBox, "shot");
		if (s.Style != null) s.Style.BackgroundImage = t;
	}
	public static IdCardPaper Shown;   // (the last one shown: the checks)
	public void Show(Walkin w) {
		Shown = this;
		string k = string.Join("|", w.id, w.idState, w.idNumber, w.idExpires, w.idName, w.idAddress, w.idDob, w.sex, w.height, w.weight);
		if (k == key) { PutPhoto(w); return; }
		key = k;
		DeleteChildren(true);
		Fields.Clear();
		HasPhoto = false;
		uint h = fnv(w.idState);
		Band = new Color(0.15f + (h & 63) / 255.0f, 0.25f + ((h >> 6) & 63) / 255.0f, 0.45f + ((h >> 12) & 63) / 255.0f, 1);
		Skin = SkinOf(w.id);
		// the security print: fine lines across the card
		for (int i = 0; i < 14; i++) { var wv = P(this, "wave"); if (wv.Style != null) wv.Style.Top = Length.Percent(22 + i * 5.8f); }
		var band = P(this, "band");
		if (band.Style != null) band.Style.BackgroundColor = Band;
		L(band, w.idState, "st");
		L(band, "DRIVER LICENSE", "dl");
		// the photo
		var ph = P(this, "photo");
		var dark = Skin.Darken(0.12f);
		foreach (var (cls, col) in new[] { ("shoulders", Color.FromBytes(70, 84, 104)), ("neck", dark), ("head", Skin), ("hair", Color.FromBytes(52, 40, 32)) }) {
			var part = P(ph, cls);
			if (part.Style != null) part.Style.BackgroundColor = col;
		}
		photoBox = ph;
		PutPhoto(w);
		// the details
		var d = P(this, "details");
		var r1 = P(d, "drow");
		item(r1, "DL NO.", w.idNumber, true);
		item(r1, "EXP", w.idExpires, true);
		item(d, "NAME", w.idName, true);
		item(d, "ADDRESS", w.idAddress, false, "addr");
		var r3 = P(d, "drow");
		item(r3, "DOB", w.idDob);
		item(r3, "SEX", w.sex);
		item(r3, "HGT", w.height);
		item(r3, "WGT", w.weight);
		// the signature strip under the photo
		L(this, w.idName, "sig");
	}
	void item(Panel p, string label, string value, bool bold = false, string extra = "") {
		var it = P(p, "item");
		L(it, label, "l");
		L(it, value, "v" + (bold ? " b" : "") + (extra.Length > 0 ? " " + extra : ""));
		Fields.Add((label, value));
	}
	public string Value(string label) { foreach (var (l, v) in Fields) if (l == label) return v; return null; }
}

// the papers on the counter in 3D: the customer standing at it lays the form down, the ID 0.7 s later
public static class CounterPapers {
	const float IPM = 39.3700787f;
	public static int Laid;   // (how many were laid this frame: the checks)
	// counterAt: the counter's floor point (world inches); front: the way its front faces (s&box, along the floor);
	// customer: where the one standing at it is (world inches); idle: seconds they've stood there
	public static void Draw(ShopShapes sh, Vector3 counterAt, Vector3 front, Vector3 customer, float idle) {
		Laid = 0;
		var f = new Vector3(front.x, front.y, 0);
		if (f.Length < 1e-6f) return;
		f = f / f.Length;
		var side = new Vector3(f.y, -f.x, 0);   // (the counter's local z: along it)
		var up = new Vector3(0, 0, 1);
		float sg = Vector3.Dot(customer - counterAt, f) > 0 ? 1.0f : -1.0f;   // (their side)
		Vector3 Loc(float x, float y, float z) => counterAt + (f * x + up * y + side * z) * IPM;
		void lay(float delay, float x, float z, float turnDeg, float w, float len, Action<Action<float, float, float, float, float, Color>> marks) {
			float t = clamp((idle - delay) / 0.6f, 0.0f, 1.0f);
			if (t <= 0) return;
			Laid++;
			float e = 1 - (1 - t) * (1 - t);                                  // (eased: put down, slid over)
			float xx = sg * (x + (1 - e) * 0.3f), lift = 0.12f * MathF.Sin(t * MathF.PI) * (1 - t);
			float a = turnDeg * MathF.PI / 180;
			// the paper's own axes in the counter's frame: u toward the customer (the top of the page), v along the counter
			var uAx = f * MathF.Cos(a) - side * MathF.Sin(a);
			var vAx = f * MathF.Sin(a) + side * MathF.Cos(a);
			var c = Loc(xx, 1.012f + lift, z);
			void put(float u, float v, float su, float sv, float h, Color col) {
				var mid = c + (uAx * (sg * u) + vAx * v + up * h) * IPM;
				sh.Box(mid, new Vector3(su, sv, 0.0008f) * IPM, uAx, up, col);
			}
			put(0, 0, len, w, 0, Color.FromBytes(247, 245, 238));
			marks(put);
		}
		// the form: a black heading, ruled boxes, ink, a column of tick boxes, a signature
		lay(0.0f, 0.08f, -0.28f, sg * 4.0f, 0.216f, 0.279f, put => {
			Color ink = Color.FromBytes(40, 60, 160), blk = Color.FromBytes(25, 25, 28), rule = Color.FromBytes(150, 150, 155), fill = Color.FromBytes(226, 232, 244);
			put(0.118f, 0, 0.018f, 0.12f, 0.0006f, blk);                                // the title
			put(0.095f, 0, 0.008f, 0.19f, 0.0006f, blk);                                // Section A's bar
			for (int r = 0; r < 3; r++) { put(0.075f - r * 0.017f, 0, 0.014f, 0.19f, 0.0006f, fill); put(0.073f - r * 0.017f, -0.03f + 0.01f * r, 0.0025f, 0.08f, 0.0012f, ink); }
			put(0.02f, 0, 0.008f, 0.19f, 0.0006f, blk);                                 // Section B's bar
			for (int q = 0; q < 9; q++) {
				float u = 0.006f - q * 0.0095f;
				put(u, -0.03f, 0.0018f, 0.13f, 0.0006f, rule);
				put(u, 0.075f, 0.005f, 0.005f, 0.0009f, q == 0 ? blk : rule);
				put(u, 0.088f, 0.005f, 0.005f, 0.0009f, q == 0 ? rule : blk);
			}
			put(-0.092f, 0, 0.008f, 0.19f, 0.0006f, blk);                               // Section C
			put(-0.115f, -0.035f, 0.003f, 0.09f, 0.0012f, ink);                         // the signature
		});
		// the ID card, a moment later
		lay(0.7f, 0.12f, 0.06f, -sg * 9.0f, 0.054f, 0.086f, put => {
			put(0.035f, 0, 0.014f, 0.054f, 0.0006f, Color.FromBytes(50, 80, 150));            // its coloured band
			put(-0.006f, -0.014f, 0.032f, 0.022f, 0.0008f, Color.FromBytes(150, 115, 90));    // the photo
			for (int r = 0; r < 4; r++) put(0.012f - r * 0.008f, 0.012f, 0.002f, 0.022f, 0.0008f, Color.FromBytes(60, 60, 66));
		});
	}
}
