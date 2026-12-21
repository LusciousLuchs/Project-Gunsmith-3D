// The Engrave tool (engrave.cpp): an engraving pen for drawing lines and writing text on any part's surface, from any
// side. The first click picks the part; then Draw follows the pen while it's on the part (off it, the line ends and a new
// one starts where it comes back), Text puts the panel's words where clicked (lying on the surface, reading along the
// gun unless turned), Erase removes the line or word nearest the click. Looks only: engravings never change how a part
// moves or collides, and they go with their part (followMarks). Every part's engravings are drawn here too, as thin
// lines lying a hair above its surface, riding on the part wherever it is (the bench's moving parts included).
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public int engraveMode = 0;               // 0 draw, 1 text, 2 erase
	public double engraveWidth = 0.4, engraveSize = 4, engraveTurn = 0;
	public string engraveColor = "#dcd8d0", engraveText = "CAL. 9MM";
	bool engraving;                           // a line being drawn
	int engraveBody = -1, engraveMarks0;
	MarkDef engraveCur = new();

	// a surface point the mouse is over (design mm, z absolute) and the surface's outward way
	bool SurfaceAt(out int body, out P3d p, out P3d n) {
		p = default; n = default;
		if (!CarvePick(out body, out var q, out var nn)) return false;
		p = new P3d(q.x, q.y, q.z);
		n = new P3d(nn.x, nn.y, nn.z);
		return true;
	}
	static double Dist3(P3d a, P3d b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
	static void KeepMarkRef(BodyDef b) { if (b.marks.Count == 0) { b.markRef = new List<V2>(b.pts); b.markRefZ = b.z; b.markRefThick = b.thick; } }
	void FinishLine() {
		var D = doc.design;
		if (engraving && engraveBody >= 0 && engraveBody < D.bodies.Count && engraveCur.pts.Count >= 2) {
			var b = D.bodies[engraveBody];
			KeepMarkRef(b);
			b.marks.Add(engraveCur);
		}
		engraveCur = new MarkDef();
		engraving = false;
	}
	MarkDef TextMark(P3d p, P3d n) {
		var m = new MarkDef();
		m.pts = new List<P3d> { p }; m.n = new List<P3d> { n };
		m.text = engraveText; m.size = engraveSize; m.width = engraveWidth; m.color = engraveColor;
		m.right = textRightFor(n, engraveTurn);
		return m;
	}

	bool EngravePressed(Ray ray) {
		var D = doc.design;
		if (!SurfaceAt(out int i, out var p, out var n)) { Toast("Click on a part to engrave it."); return true; }
		if (sel != i) {   // the first click picks the part
			SelectPart(i);
			Toast(engraveMode == 1 ? "Picked. Now click where the text goes." : engraveMode == 2 ? "Picked. Now click a line or a word to erase it." : "Picked. Now draw on it.");
			return true;
		}
		var b = D.bodies[i];
		if (engraveMode == 0) {
			engraving = true; engraveBody = i; engraveMarks0 = b.marks.Count;
			engraveCur = new MarkDef { width = engraveWidth, color = engraveColor };
			engraveCur.pts.Add(p); engraveCur.n.Add(n);
			dragKind = 5;
		} else if (engraveMode == 1) {
			if (string.IsNullOrEmpty(engraveText)) { Toast("Type the text in the panel first."); return true; }
			KeepMarkRef(b);
			b.marks.Add(TextMark(p, n));
			doc.nextLabel = "Wrote \"" + engraveText + "\" on " + PartName(i);
			doc.Commit(sel);
		} else {   // erase: the line or word nearest the click, on the screen
			var m = Mouse.Position;
			int best = -1; float bd = 10;
			for (int k = 0; k < b.marks.Count; k++)
				foreach (var l in markLines(b.marks[k]))
					for (int q = 0; q + 1 < l.Count; q++) {
						if (!Project(Space.FromDesign(l[q].p.x, l[q].p.y, l[q].p.z), out var a) || !Project(Space.FromDesign(l[q + 1].p.x, l[q + 1].p.y, l[q + 1].p.z), out var e)) continue;
						var ab = e - a;
						float ll = ab.x * ab.x + ab.y * ab.y;
						float t = ll > 0 ? Math.Clamp(((m.x - a.x) * ab.x + (m.y - a.y) * ab.y) / ll, 0f, 1f) : 0;
						float dd = (m - (a + ab * t)).Length;
						if (dd < bd) { bd = dd; best = k; }
					}
			if (best < 0) { Toast("Nothing engraved there."); return true; }
			b.marks.RemoveAt(best);
			doc.nextLabel = "Erased an engraving on " + PartName(i);
			doc.Commit(sel);
		}
		return true;
	}
	// drawing a line: follow the pen while it's on the part
	void EngraveDrag() {
		bool on = SurfaceAt(out int i, out var p, out var n) && i == engraveBody;
		if (!on) {   // off the part: this line ends; another starts where the pen comes back on
			if (engraveCur.pts.Count >= 2) { int keep = engraveBody; FinishLine(); engraving = true; engraveBody = keep; }
			else engraveCur = new MarkDef();
			return;
		}
		if (engraveCur.pts.Count == 0) { engraveCur.width = engraveWidth; engraveCur.color = engraveColor; }
		if (engraveCur.pts.Count == 0 || Dist3(p, engraveCur.pts[^1]) > Math.Max(0.25, engraveWidth * 0.6)) { engraveCur.pts.Add(p); engraveCur.n.Add(n); }
		doc.version++;
	}
	void EngraveReleased() {
		int i = engraveBody;
		FinishLine();
		if (CountMarks(i) > engraveMarks0) {
			doc.nextLabel = "Engraved " + PartName(i);
			doc.Commit(sel);
		}
		engraveBody = -1;
	}
	int CountMarks(int i) => i >= 0 && i < doc.design.bodies.Count ? doc.design.bodies[i].marks.Count : 0;
	void EngraveCancel() { engraving = false; engraveBody = -1; engraveCur = new MarkDef(); }

	// ---------------------------------------------------------------- drawing every part's engravings
	// a point of a design part (design mm) where that part shows now: through its piece's place in the world
	static Vector3 OnPiece(GunView.Shown s, BodyDef d, V2 c, P3d p) => s.go.WorldPosition + s.go.WorldRotation * Space.FromDesign(p.x - c.x, p.y - c.y, p.z - d.z);
	void Strip(List<MarkPt> l, GunView.Shown s, BodyDef d, V2 c, double width, Color col) {
		for (int q = 0; q + 1 < l.Count; q++) {
			var a = OnPiece(s, d, c, l[q].p);
			var b = OnPiece(s, d, c, l[q + 1].p);
			var nd = l[q].n;
			var n = s.go.WorldRotation * DirW(nd.x, nd.y, nd.z);
			float nl = n.Length;
			if (nl > 1e-6f) n /= nl;
			var dir = b - a;
			if (dir.Length < 1e-7f) continue;
			var lift = n * (0.08f * Space.MM);   // (a hair above the surface, so it shows)
			var side = Vector3.Cross(n, dir);
			float sl = side.Length;
			side = sl > 1e-9f ? side * ((float)width * Space.MM / 2 / sl) : Vector3.Zero;
			DebugOverlay.Line(a + lift, b + lift, col, 0, default, false);
			if (width > 0.3) { DebugOverlay.Line(a + lift + side, b + lift + side, col, 0, default, false); DebugOverlay.Line(a + lift - side, b + lift - side, col, 0, default, false); }
		}
	}
	void EngraveDraw() {
		if (view == null || mode == Mode.Pose) return;
		var D = doc.design;
		foreach (var s in view.shown) {
			if (s.tmpl < 0 || s.tmpl >= D.bodies.Count) continue;
			var d = D.bodies[s.tmpl];
			bool live = engraving && engraveBody == s.tmpl;
			if (d.marks.Count == 0 && !live) continue;
			var c = centroidOf(d);
			foreach (var m in d.marks) { var col = Models.Hex(m.color, Color.White); foreach (var l in markLines(m)) Strip(l, s, d, c, m.width, col); }
			if (live) { var col = Models.Hex(engraveCur.color, Color.White); foreach (var l in markLines(engraveCur)) Strip(l, s, d, c, engraveCur.width, col); }
		}
		// Text: the words, faint, where a click would put them
		if (tool != Tool.Engrave || mode != Mode.Build || engraveMode != 1 || string.IsNullOrEmpty(engraveText) || !PartSel || dragKind != 0) return;
		if (!SurfaceAt(out int i, out var p, out var n) || i != sel) return;
		var sh = view.shown.FirstOrDefault(x => x.tmpl == i);
		if (sh == null) return;
		var dd = D.bodies[i];
		var tm = TextMark(p, n);
		var pc = Models.Hex(tm.color, Color.White).WithAlpha(140 / 255f);
		foreach (var l in markLines(tm)) Strip(l, sh, dd, centroidOf(dd), tm.width, pc);
	}
}
