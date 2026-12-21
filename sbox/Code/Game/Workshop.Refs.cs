// Reference pictures (app/refpics.cpp): a photo or drawing of the real gun laid behind the side view (or under the top
// view), set to the real gun's size and levelled, to trace over. The pictures are the player's own, copied into the
// References folder beside Blueprints (s&box games can't open files elsewhere, so it's a list of what's there). Each is
// drawn as a flat see-through picture: just behind the backmost part (side) or under the lowest point (top), or with
// "In front of the parts" just in front of the nearest part. Looks only, for editing.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public const string REFS = "References";
	public bool showRefs;                // the Reference pictures window
	public int refMode, refView;         // what a click does: 0 nothing, 1 drag the picture, 2 mark a known length, 3 mark a level line
	public int refClicks;
	public readonly V2[] refPts = new V2[2];
	V2 refDragStart, refOrigin0;

	public RefPicture RefOf(int view) => view == 1 ? doc.design.refTop : doc.design.refSide;
	public void SetRef(int view, RefPicture r) { if (view == 1) doc.design.refTop = r; else doc.design.refSide = r; }
	public void RefSetMode(int view, int m) { refView = view; refMode = m; refClicks = 0; if (dragKind == 14) dragKind = 0; }
	public bool RefMarked => refMode == 2 && refClicks == 2;
	public double RefMarkedMm => refClicks == 2 ? Math.Sqrt(Sq(refPts[1].x - refPts[0].x) + Sq(refPts[1].y - refPts[0].y)) : 0;
	static double Sq(double v) => v * v;

	// ---------------------------------------------------------------- the pictures
	static readonly Dictionary<string, Texture> refTex = new();
	public static Texture RefTexture(string file) {
		if (string.IsNullOrEmpty(file)) return null;
		if (refTex.TryGetValue(file, out var t)) return t;
		try { t = Texture.LoadFromFileSystem(REFS + "/" + file, FileSystem.Data, false); } catch (Exception) { t = null; }
		if (t != null && (t.Width <= 0 || t.Height <= 0)) t = null;
		refTex[file] = t;
		return t;
	}
	public bool RefPictureMissing(int view) { var r = RefOf(view); return r.on && RefTexture(r.file) == null; }
	// the pictures in References (s&box reads png and jpg)
	public static List<string> RefFiles() {
		files.makeDirs(REFS);
		var o = new List<string>();
		foreach (var f in files.list(REFS, "")) {
			string l = f.ToLowerInvariant();
			if (l.EndsWith(".png") || l.EndsWith(".jpg") || l.EndsWith(".jpeg")) o.Add(f);
		}
		return o;
	}
	// a picture loaded for a view: a first guess at its size (as long as the gun drawn so far, or 200 mm), over its middle
	public bool RefLoad(int view, string file) {
		refTex.Remove(file ?? "");
		var t = RefTexture(file);
		if (t == null) return false;
		RefLoadSized(view, file, t.Width, t.Height);
		return true;
	}
	public void RefLoadSized(int view, string file, int width, int height) {
		var keep = RefOf(view);
		var r = new RefPicture { on = true, file = file, opacity = keep.on ? keep.opacity : 0.55 };
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var b in doc.design.bodies) foreach (var p in b.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		if (x0 > x1 || x1 - x0 < 30) { x0 = 0; x1 = 200; y0 = -40; y1 = 60; }
		r.mm = (x1 - x0) / Math.Max(1, width);
		double cx = (x0 + x1) / 2, cy = view == 0 ? (y0 + y1) / 2 : 0;
		r.x = cx - width * r.mm / 2; r.y = cy - height * r.mm / 2;
		SetRef(view, r);
	}

	// ---------------------------------------------------------------- the planes they lie on (design mm)
	// the side picture: 3 mm behind the backmost part (or in front of the nearest one); the top one 5 mm under the
	// lowest point (or over the highest)
	double RefSideZ(bool front) {
		double back = 0, near = 0;
		foreach (var b in doc.design.bodies) { back = Math.Min(back, b.z - b.thick / 2); near = Math.Max(near, b.z + b.thick / 2); }
		return front ? near + 3 : back - 3;
	}
	double RefTopY(bool front) {
		double low = 0, high = 0;
		foreach (var b in doc.design.bodies) foreach (var p in b.pts) { low = Math.Max(low, p.y); high = Math.Min(high, p.y); }
		return front ? high - 5 : low + 5;
	}
	// a picture's pixel (u, v) in its plane's millimetres (side: design x, y; top: design x, z)
	public static V2 PixToPlane(RefPicture r, double u, double v) {
		double a = r.angle * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
		return new V2(r.x + (c * u - s * v) * r.mm, r.y + (s * u + c * v) * r.mm);
	}
	Vector3 RefPlaneToWorld(int view, V2 p, bool front) => view == 0 ? Space.FromDesign(p.x, p.y, RefSideZ(front)) : Space.FromDesign(p.x, RefTopY(front), p.y);
	bool RefMouseOnPlane(int view, out V2 p) {
		p = new V2(0, 0);
		if (!RayAt(Mouse.Position, out var ray)) return false;
		bool front = RefOf(view).front;
		if (view == 0) {
			float yw = (float)(-RefSideZ(front) * Space.MM);
			if (MathF.Abs(ray.Forward.y) < 1e-4f) return false;
			float t = (yw - ray.Position.y) / ray.Forward.y;
			if (t <= 0) return false;
			var d = Space.ToDesign(ray.Position + ray.Forward * t);
			p = new V2(d.x, d.y);
		} else {
			float zw = (float)(-RefTopY(front) * Space.MM);
			if (MathF.Abs(ray.Forward.z) < 1e-4f) return false;
			float t = (zw - ray.Position.z) / ray.Forward.z;
			if (t <= 0) return false;
			var d = Space.ToDesign(ray.Position + ray.Forward * t);
			p = new V2(d.x, d.z);
		}
		return true;
	}

	// ---------------------------------------------------------------- the mouse (refInput)
	// a press while a step is on: a drag (move) or a marked point; the right button ends the step
	bool RefPressed(int button) {
		if (refMode == 0 || mode != Mode.Build) return false;
		if (button == 1) { RefSetMode(refView, 0); return true; }
		if (button != 0) return false;
		var r = RefOf(refView);
		if (!r.on) { RefSetMode(refView, 0); return false; }
		if (!RefMouseOnPlane(refView, out V2 p)) return true;
		if (refMode == 1) { refDragStart = p; refOrigin0 = new V2(r.x, r.y); dragKind = 14; return true; }
		RefClick(p);
		return true;
	}
	public void RefClick(V2 p) {
		if (refClicks >= 2) refClicks = 0;
		refPts[refClicks++] = p;
		if (refMode == 3 && refClicks == 2) RefLevel();
	}
	// level: turn the picture about the first point so the line runs straight across
	void RefLevel() {
		var r = RefOf(refView);
		double th = Math.Atan2(refPts[1].y - refPts[0].y, refPts[1].x - refPts[0].x) * 180 / Math.PI;
		if (th > 90) th -= 180;
		if (th < -90) th += 180;
		double d = -th * Math.PI / 180, c = Math.Cos(d), s = Math.Sin(d);
		double ox = r.x - refPts[0].x, oy = r.y - refPts[0].y;
		r.x = refPts[0].x + c * ox - s * oy; r.y = refPts[0].y + s * ox + c * oy;
		r.angle -= th;
		SetRef(refView, r);
		doc.nextLabel = "Levelled the reference picture";
		doc.Commit(sel);
		Toast(sprintf("Levelled: turned %.1f degrees.", -th));
		RefSetMode(refView, 0);
	}
	// set the scale: what was marked is really realMm long (scaled about the first click)
	public void RefApplyLength(double realMm) {
		double now = RefMarkedMm;
		if (now < 1e-6 || realMm <= 0) return;
		var r = RefOf(refView);
		double k = realMm / now;
		r.mm *= k;
		r.x = refPts[0].x + (r.x - refPts[0].x) * k;
		r.y = refPts[0].y + (r.y - refPts[0].y) * k;
		SetRef(refView, r);
		doc.nextLabel = "Set the reference picture's scale";
		doc.Commit(sel);
		Toast("The picture is to scale now.");
		RefSetMode(refView, 0);
	}
	void RefDragFrame() {
		if (dragKind != 14) return;
		var r = RefOf(refView);
		if (held[0]) {
			if (RefMouseOnPlane(refView, out V2 p)) { r.x = refOrigin0.x + p.x - refDragStart.x; r.y = refOrigin0.y + p.y - refDragStart.y; SetRef(refView, r); }
			return;
		}
		dragKind = 0;
		doc.nextLabel = "Moved the reference picture";
		doc.Commit(sel);
	}
	bool RefKeys() {
		if (refMode == 0 || !Input.Keyboard.Pressed("escape")) return false;
		RefSetMode(refView, 0);
		return true;
	}
	// Trace a part over it: straight at the side, flat on, and the Outline tool
	public void RefTrace() {
		SnapView(ViewDir.Right);
		SetOrtho(true);
		foreach (var t in Enum.GetValues<Tool>()) {
			string n = t.ToString();
			if (n == "Outline" || n == "Body" || n == "Polygon") { SetTool(t); Toast("Click round the outline of a part on the picture, corner by corner. Click the first corner again (or Enter) to close it: it's a part at the picture's real size."); return; }
		}
		Toast("There's no Outline tool here yet: draw the part with Block and push its sides onto the picture.");
	}

	// ---------------------------------------------------------------- drawing
	GameObject[] refGo = new GameObject[2];
	ModelRenderer[] refR = new ModelRenderer[2];
	string[] refKey = new string[2];
	void RefsDraw() {
		RefDragFrame();
		bool building = mode == Mode.Build;
		for (int view = 0; view < 2; view++) {
			var r = RefOf(view);
			var tex = building && r.on && r.shown ? RefTexture(r.file) : null;
			if (tex == null) { if (refGo[view] != null && refGo[view].Enabled) refGo[view].Enabled = false; continue; }
			if (refGo[view] == null) {
				refGo[view] = new GameObject(GameObject, true, view == 0 ? "Reference picture (side)" : "Reference picture (top)");
				refR[view] = refGo[view].AddComponent<ModelRenderer>();
			}
			if (!refGo[view].Enabled) refGo[view].Enabled = true;
			double W = tex.Width, H = tex.Height;
			var c = new[] { PixToPlane(r, 0, 0), PixToPlane(r, W, 0), PixToPlane(r, W, H), PixToPlane(r, 0, H) };
			var w = new Vector3[4];
			for (int k = 0; k < 4; k++) w[k] = RefPlaneToWorld(view, c[k], r.front);
			string key = sprintf("%s|%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f|%d", r.file, w[0].x, w[0].y, w[0].z, w[1].x, w[1].y, w[1].z, w[2].x, w[2].y, w[2].z, w[3].x, w[3].y, w[3].z, r.flip ? 1 : 0);
			if (refKey[view] != key) { refKey[view] = key; refR[view].Model = RefQuad(w, r.flip, tex); }
			refR[view].Tint = new Color(1, 1, 1, (float)Math.Clamp(r.opacity, 0.02, 1));
		}
		if (building) RefOverlay();
	}
	static readonly Dictionary<string, Material> refMats = new();
	static Model RefQuad(Vector3[] w, bool flip, Texture tex) {
		Material mat = null;
		string mk = tex.GetHashCode().ToString();
		if (!refMats.TryGetValue(mk, out mat)) {
			try { mat = Looks.Clear?.CreateCopy(); mat?.Set("Color", tex); } catch (Exception) { mat = null; }
			refMats[mk] = mat;
		}
		float u0 = flip ? 1 : 0, u1 = flip ? 0 : 1;
		var uv = new[] { new Vector4(u0, 0, 0, 0), new Vector4(u1, 0, 0, 0), new Vector4(u1, 1, 0, 0), new Vector4(u0, 1, 0, 0) };
		var n = Vector3.Cross(w[1] - w[0], w[3] - w[0]).Normal;
		var t = (w[1] - w[0]).Normal;
		var verts = new List<Vertex>();
		var idx = new List<int>();
		void Tri(int a, int b, int c, Vector3 nn) { foreach (int k in new[] { a, b, c }) { idx.Add(verts.Count); verts.Add(new Vertex(w[k], nn, t, uv[k])); } }
		Tri(0, 1, 2, n); Tri(0, 2, 3, n);   // (both sides: seen from behind too)
		Tri(0, 2, 1, -n); Tri(0, 3, 2, -n);
		var lo = new Vector3(MathF.Min(MathF.Min(w[0].x, w[1].x), MathF.Min(w[2].x, w[3].x)), MathF.Min(MathF.Min(w[0].y, w[1].y), MathF.Min(w[2].y, w[3].y)), MathF.Min(MathF.Min(w[0].z, w[1].z), MathF.Min(w[2].z, w[3].z)));
		var hi = new Vector3(MathF.Max(MathF.Max(w[0].x, w[1].x), MathF.Max(w[2].x, w[3].x)), MathF.Max(MathF.Max(w[0].y, w[1].y), MathF.Max(w[2].y, w[3].y)), MathF.Max(MathF.Max(w[0].z, w[1].z), MathF.Max(w[2].z, w[3].z)));
		var mesh = new Mesh(mat ?? Models.Plain);
		mesh.CreateVertexBuffer(verts.Count, verts);
		mesh.CreateIndexBuffer(idx.Count, idx);
		mesh.Bounds = new BBox(lo - new Vector3(0.01f, 0.01f, 0.01f), hi + new Vector3(0.01f, 0.01f, 0.01f));
		return Model.Builder.AddMesh(mesh).Create();
	}
	// the line being marked, with its length on the picture now (or "level line")
	void RefOverlay() {
		if (refMode < 2 || refClicks == 0 || (Cam == null && projectOverride == null)) return;
		var r = RefOf(refView);
		Color c = refMode == 2 ? Color.FromBytes(255, 170, 40) : Color.FromBytes(90, 200, 255);
		V2 second = refPts[1];
		if (refClicks == 1) RefMouseOnPlane(refView, out second);
		var p0 = ProjectF(RefPlaneToWorld(refView, refPts[0], r.front));
		var p1 = ProjectF(RefPlaneToWorld(refView, second, r.front));
		if (p0 == null || p1 == null) return;
		Vector2 s0 = p0.Value, s1 = p1.Value;
		SThick(s0, s1, c, 2);
		SCircle(s0, 5, c); SCircle(s1, 5, c);
		double len = Math.Sqrt(Sq(second.x - refPts[0].x) + Sq(second.y - refPts[0].y));
		SText((s0 + s1) * 0.5f + new Vector2(8, -22), refMode == 2 ? Units.Len(len, 1) + " on the picture now" : "level line", 16, c);
	}
}
