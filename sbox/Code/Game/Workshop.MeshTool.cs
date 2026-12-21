// The 3D vertices tool (meshtool.cpp). A part made a free 3D mesh (MeshDef) shows all its corners and edges: click a
// corner to pick it (Shift adds more), click a face to pick its corners; drag what's picked in the plane the view faces
// most (from the side: up and along; from the top: along and in depth; from the front: up and in depth; hold Z for depth
// from any view). Shift-click picks more faces; E pushes the picked faces out together, M joins the picked corners into
// one, J draws an edge across a face between two picked corners, Delete removes them, Ctrl+A picks all; an edge's
// middle (a small diamond) splits it there. Arrows on the picked corners move them along, up or in depth. The panel
// adds rings of corners round the part (to cave in or bulge out its sides), scales and moves the picked ones. A click
// on a flat part makes it a mesh straight away; G (Shape it freely in 3D) does it from any tool.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	string meshPart = "";                     // the part the picks belong to (its id)
	public readonly List<int> meshSel = new(); // picked corners
	public readonly List<int> meshFaces = new();   // picked faces (Shift-click adds more)
	public double meshExtrude = 5;            // how far E pushes faces out
	int mHoverV = -1, mHoverF = -1, mHoverEa = -1, mHoverEb = -1;
	bool meshDragging, meshLive, meshArrowDrag;
	int meshPlane = 2;                        // the plane a drag moves in: 0 faces x (y-z), 1 faces y (x-z), 2 faces z (x-y)
	List<P3d> meshOrig = new();               // the corners as they were at the press
	P3d meshAnchor;                           // the corner (or face middle) the mouse holds
	double meshZDrag;
	Vector2 meshLastMouse;
	readonly Arrows meshA = new();

	static readonly Color MPick = Color.FromBytes(255, 205, 60), MEdge = Color.FromBytes(120, 200, 255), MSplit = Color.FromBytes(120, 230, 200);

	int SelMesh() => PartSel && meshShaped(doc.design.bodies[sel]) ? sel : -1;
	static Vector3 VW(P3d p) => Space.FromDesign(p.x, p.y, p.z);
	void MeshKeepValid(int i) {
		string id = i >= 0 ? doc.design.bodies[i].id : PartSel ? doc.design.bodies[sel].id : "";
		if (id != meshPart) { meshSel.Clear(); meshFaces.Clear(); meshPart = id; }
		if (i < 0) return;
		int n = doc.design.bodies[i].mesh.v.Count, nf = doc.design.bodies[i].mesh.f.Count;
		meshSel.RemoveAll(v => v < 0 || v >= n);
		meshFaces.RemoveAll(f => f < 0 || f >= nf);
	}
	static P3d MiddleOf(MeshDef m, List<int> vs) {
		double x = 0, y = 0, z = 0;
		foreach (int v in vs) { x += m.v[v].x; y += m.v[v].y; z += m.v[v].z; }
		int n = Math.Max(1, vs.Count);
		return new P3d(x / n, y / n, z / n);
	}
	// how many screen pixels a millimetre is at a world point (the longest of the three axes as seen)
	float PxMM(Vector3 at) {
		if (!Project(at, out var a)) return 1;
		float best = 0;
		foreach (var d in new[] { DirW(1, 0, 0), DirW(0, 1, 0), DirW(0, 0, 1) })
			if (Project(at + d * Space.MM, out var b)) best = MathF.Max(best, (b - a).Length);
		return MathF.Max(1e-3f, best);
	}

	// ---------------------------------------------------------------- hover
	void MeshHover(Ray ray) {
		mHoverV = mHoverF = mHoverEa = mHoverEb = -1;
		int i = SelMesh();
		MeshKeepValid(i);
		if (i < 0 || dragKind != 0 || (hud != null && !hud.MouseInView)) return;
		if (MeshArrowsShown(i)) { MeshArrowsSetup(i); meshA.hot = Gizmo.Pick(meshA, ProjectF, Mouse.Position); if (meshA.hot >= 0) return; }
		var m = doc.design.bodies[i].mesh;
		var mp = Mouse.Position;
		float best = 1e9f;
		for (int v = 0; v < m.v.Count; v++) {   // a corner within 8 px; of corners on top of each other, the nearest
			var w = VW(m.v[v]);
			if (!Project(w, out var s)) continue;
			float d = (s - mp).Length;
			if (d > 8) continue;
			float score = MathF.Floor(d / 3) * 1000 + (w - ray.Position).Length / Space.MM;
			if (score < best) { best = score; mHoverV = v; }
		}
		if (mHoverV >= 0) return;
		float bestE = 1e9f;   // an edge's middle within 7 px (the nearest to the eye of those on top of each other)
		foreach (var f in m.f)
			for (int k = 0; k < f.Count; k++) {
				int a = f[k], b = f[(k + 1) % f.Count];
				if (a > b) continue;   // (each edge once: faces wind opposite ways along a shared edge)
				var w = VW(new P3d((m.v[a].x + m.v[b].x) / 2, (m.v[a].y + m.v[b].y) / 2, (m.v[a].z + m.v[b].z) / 2));
				if (!Project(w, out var s) || !Project(VW(m.v[a]), out var sa) || !Project(VW(m.v[b]), out var sb) || (sb - sa).Length < 22) continue;
				float d = (s - mp).Length;
				if (d > 7) continue;
				float score = MathF.Floor(d / 3) * 1000 + (w - ray.Position).Length / Space.MM;
				if (score < bestE) { bestE = score; mHoverEa = a; mHoverEb = b; }
			}
		if (mHoverEa >= 0) return;
		var tri = new List<int>(); var faceOf = new List<int>();
		meshTriangles(m, tri, faceOf);
		float bt = 1e30f;
		for (int t = 0; t + 2 < tri.Count; t += 3) {
			float h = RayTri(ray, VW(m.v[tri[t]]), VW(m.v[tri[t + 1]]), VW(m.v[tri[t + 2]]));
			if (h > 0 && h < bt) { bt = h; mHoverF = faceOf[t / 3]; }
		}
	}
	static float RayTri(Ray r, Vector3 a, Vector3 b, Vector3 c) {   // either winding (Moller-Trumbore); -1 if missed
		var e1 = b - a; var e2 = c - a;
		var p = Vector3.Cross(r.Forward, e2);
		float det = Vector3.Dot(e1, p);
		if (MathF.Abs(det) < 1e-9f) return -1;
		float inv = 1 / det;
		var s = r.Position - a;
		float u = Vector3.Dot(s, p) * inv;
		if (u < 0 || u > 1) return -1;
		var q = Vector3.Cross(s, e1);
		float v = Vector3.Dot(r.Forward, q) * inv;
		if (v < 0 || u + v > 1) return -1;
		return Vector3.Dot(e2, q) * inv;
	}

	// ---------------------------------------------------------------- arrows on the picked corners
	bool MeshArrowsShown(int i) => i >= 0 && meshSel.Count > 0 && !meshDragging && editArrows;
	void MeshArrowsSetup(int i) {
		meshA.c = VW(MiddleOf(doc.design.bodies[i].mesh, meshSel));
		meshA.ax[0] = DirW(1, 0, 0); meshA.ax[1] = DirW(0, -1, 0); meshA.ax[2] = DirW(0, 0, 1);
		meshA.label[0] = "Along"; meshA.label[1] = "Up"; meshA.label[2] = "Depth";
		Gizmo.Fit(meshA, ProjectF, 64);
	}

	// ---------------------------------------------------------------- the press, the drag and the release
	void MeshBeginDrag(int i, P3d anchor) {
		meshDragging = true; meshLive = false; meshArrowDrag = false; meshZDrag = 0;
		meshLastMouse = Mouse.Position;
		meshOrig = new List<P3d>(doc.design.bodies[i].mesh.v); meshAnchor = anchor;
		if (RayAt(Mouse.Position, out var r)) {   // the plane to drag in: the one the view looks at most
			var v = DirD(r.Forward);
			double vx = Math.Abs(v.x), vy = Math.Abs(v.y), vz = Math.Abs(v.z);
			meshPlane = vz >= vx && vz >= vy ? 2 : vy >= vx ? 1 : 0;
		}
		dragKind = 5;
	}
	bool MeshPressed(Ray ray) {
		var D = doc.design;
		int i = SelMesh();
		MeshKeepValid(i);
		var m0 = Mouse.Position;
		if (MeshArrowsShown(i)) {
			MeshArrowsSetup(i);
			int k = Gizmo.Pick(meshA, ProjectF, m0);
			if (k >= 0) {
				meshOrig = new List<P3d>(D.bodies[i].mesh.v);
				Gizmo.Begin(meshA, k, ProjectF, m0);
				meshDragging = true; meshArrowDrag = true; meshLive = false;
				dragKind = 5;
				return true;
			}
		}
		MeshHover(ray);
		if (i >= 0 && mHoverV >= 0) {
			int at = meshSel.IndexOf(mHoverV);
			if (Shift) { if (at >= 0) { meshSel.RemoveAt(at); return true; } meshSel.Add(mHoverV); }
			else if (at < 0) { meshSel.Clear(); meshSel.Add(mHoverV); }
			meshFaces.Clear();
			MeshBeginDrag(i, D.bodies[i].mesh.v[mHoverV]);
			return true;
		}
		if (i >= 0 && mHoverEa >= 0) {   // an edge's middle: split it there, pick the new corner and hold it
			int nv = meshSplitEdge(D.bodies[i].mesh, mHoverEa, mHoverEb);
			if (nv < 0) return true;
			meshSel.Clear(); meshSel.Add(nv); meshFaces.Clear();
			doc.nextLabel = "Split an edge";
			doc.Commit(sel);
			i = SelMesh();
			if (i >= 0 && nv < D.bodies[i].mesh.v.Count) MeshBeginDrag(i, D.bodies[i].mesh.v[nv]);
			return true;
		}
		if (i >= 0 && mHoverF >= 0) {
			var m = D.bodies[i].mesh;
			int fit = meshFaces.IndexOf(mHoverF);
			if (Shift && fit >= 0) {   // Shift-click a picked face: let it go (and the corners no other picked face has)
				meshFaces.RemoveAt(fit);
				meshSel.Clear();
				foreach (int f in meshFaces) foreach (int v in m.f[f]) if (!meshSel.Contains(v)) meshSel.Add(v);
				return true;
			}
			if (Shift) { foreach (int v in m.f[mHoverF]) if (!meshSel.Contains(v)) meshSel.Add(v); meshFaces.Add(mHoverF); }
			else if (fit < 0) { meshSel.Clear(); meshSel.AddRange(m.f[mHoverF]); meshFaces.Clear(); meshFaces.Add(mHoverF); }
			MeshBeginDrag(i, meshFaceCentre(m, mHoverF));
			return true;
		}
		// anywhere else: pick the part there (or nothing)
		var h = view.Pick(ray, out _, Pickable);
		if (h != null) SelectPart(h.tmpl);
		else if (!Shift) SelectPart(-1);
		meshSel.Clear(); meshFaces.Clear();
		meshPart = PartSel ? D.bodies[sel].id : "";
		if (h != null && !meshShaped(D.bodies[h.tmpl])) MeshMakeFromSelected();   // (straight into 3D: no extra step)
		return true;
	}
	void MeshDrag() {
		int i = SelMesh();
		if (i < 0) { meshDragging = false; return; }
		var mp = Mouse.Position;
		var d = doc.design.bodies[i];
		if (meshArrowDrag) {
			if (meshA.axis < 0 || meshOrig.Count != d.mesh.v.Count) return;
			bool snap = !Alt || Ctrl;
			double mm = Snapv(Gizmo.Drag(meshA, mp) / Space.MM, !snap);
			meshA.moved = mm * Space.MM;
			meshLive = Math.Abs(mm) > 1e-9;
			d.mesh.v = new List<P3d>(meshOrig);
			foreach (int v in meshSel) if (v >= 0 && v < d.mesh.v.Count) {
				var p = d.mesh.v[v];
				if (meshA.axis == 0) p.x += mm;
				if (meshA.axis == 1) p.y -= mm;   // (y runs down in the designer's numbers)
				if (meshA.axis == 2) p.z += mm;
				d.mesh.v[v] = p;
			}
			doc.version++;
			liveText = $"{meshA.label[meshA.axis]} {mm:0.##} mm";
			return;
		}
		if (!meshLive && (mp - pressAt).Length >= 5) meshLive = true;
		var delta = new P3d(0, 0, 0);
		if (Input.Keyboard.Down("z")) {   // in depth: the mouse's up and down
			meshZDrag -= (mp.y - meshLastMouse.y) / PxMM(VW(meshAnchor));
			delta.z = Snapv(meshZDrag, Alt);
		} else if (meshLive) {
			if (!RayAt(mp, out var r)) return;
			var o = Space.ToDesign(r.Position);
			var dir = DirD(r.Forward);
			int ax = meshPlane;
			double dv = ax == 0 ? dir.x : ax == 1 ? dir.y : dir.z, org = ax == 0 ? o.x : ax == 1 ? o.y : o.z;
			double at = ax == 0 ? meshAnchor.x : ax == 1 ? meshAnchor.y : meshAnchor.z;
			if (Math.Abs(dv) < 0.05) { meshLastMouse = mp; return; }
			double t = (at - org) / dv;
			if (t <= 0) { meshLastMouse = mp; return; }
			double hx = o.x + dir.x * t, hy = o.y + dir.y * t, hz = o.z + dir.z * t;
			delta = new P3d(Snapv(hx - meshAnchor.x, Alt), Snapv(hy - meshAnchor.y, Alt), Snapv(hz - meshAnchor.z, Alt));
			if (ax == 0) delta.x = 0;
			if (ax == 1) delta.y = 0;
			if (ax == 2) delta.z = Snapv(meshZDrag, Alt);
		}
		meshLastMouse = mp;
		if (!meshLive) return;
		d.mesh.v = new List<P3d>(meshOrig);
		foreach (int v in meshSel) if (v >= 0 && v < d.mesh.v.Count) { var p = d.mesh.v[v]; p.x += delta.x; p.y += delta.y; p.z += delta.z; d.mesh.v[v] = p; }
		doc.version++;
		var c = MiddleOf(d.mesh, meshSel);
		liveText = $"X {c.x:0.0}  Y {-c.y:0.0}  Z {c.z:0.0} mm";
	}
	void MeshReleased() {
		meshDragging = false;
		meshA.axis = -1;
		liveText = "";
		if (!meshLive) return;
		doc.nextLabel = meshSel.Count == 1 ? "Moved a corner of " + PartName(sel) : $"Moved {meshSel.Count} corners of " + PartName(sel);
		doc.Commit(sel);
	}
	void MeshCancelDrag() {   // Esc while dragging: back as they were
		int i = SelMesh();
		if (i >= 0 && meshOrig.Count == doc.design.bodies[i].mesh.v.Count) doc.design.bodies[i].mesh.v = new List<P3d>(meshOrig);
		meshDragging = false; meshLive = false; meshA.axis = -1;
		liveText = "";
		doc.version++;
		dragKind = 0;
	}
	void MeshCancel() { if (meshDragging) MeshCancelDrag(); }

	bool MeshKeys() {
		int i = SelMesh();
		if (i < 0) return false;
		if (Input.Keyboard.Pressed("e")) { MeshExtrudePicked(); return true; }
		if (Input.Keyboard.Pressed("del") || Input.Keyboard.Pressed("backspace")) { MeshRemovePicked(); return true; }
		if (Ctrl && Input.Keyboard.Pressed("a")) { meshSel.Clear(); for (int v = 0; v < doc.design.bodies[i].mesh.v.Count; v++) meshSel.Add(v); return true; }
		if (Input.Keyboard.Pressed("m")) { MeshJoinPicked(); return true; }
		if (Input.Keyboard.Pressed("j")) { MeshConnectPicked(); return true; }
		if (Input.Keyboard.Pressed("escape") && (meshSel.Count > 0 || meshFaces.Count > 0)) { meshSel.Clear(); meshFaces.Clear(); return true; }
		return false;
	}

	// ---------------------------------------------------------------- what the keys and the panel do
	public void MeshMakeFromSelected() {
		if (!PartSel) return;
		var b = doc.design.bodies[sel];
		if (b.round || b.tiltX != 0 || b.tiltY != 0) { Toast("Turned and leaned parts can't be made 3D meshes yet."); return; }
		fixShape(b);
		meshFromPart(b);
		if (!meshShaped(b)) { Toast("This part couldn't be made a 3D mesh."); return; }
		meshSel.Clear(); meshFaces.Clear(); meshPart = b.id;
		tool = Tool.Mesh;
		doc.nextLabel = "Made " + PartName(sel) + " a 3D mesh";
		doc.Commit(sel);
		b = doc.design.bodies[sel];
		Toast($"{b.name} is a 3D mesh now ({b.mesh.v.Count} corners): drag corners anywhere, Shift-click faces and press E to push them out. Back to a flat part in the panel undoes it.");
	}
	public void MeshPickCorners(List<int> vs) {
		if (!PartSel) return;
		meshPart = doc.design.bodies[sel].id;
		meshSel.Clear(); meshSel.AddRange(vs); meshFaces.Clear();
	}
	public void MeshFlatten() {
		int i = SelMesh();
		if (i < 0) return;
		var b = doc.design.bodies[i];
		b.mesh = new MeshDef(); b.meshRef.Clear();
		meshSel.Clear(); meshFaces.Clear();
		doc.nextLabel = "Made " + PartName(i) + " a flat part again";
		doc.Commit(sel);
	}
	public void MeshAddRing(int axis, double at) {
		int i = SelMesh();
		if (i < 0) return;
		var added = meshCut(doc.design.bodies[i].mesh, axis, at);
		if (added.Count == 0) { Toast("That plane doesn't cross the part."); return; }
		meshSel.Clear(); meshSel.AddRange(added); meshFaces.Clear(); meshPart = doc.design.bodies[i].id;
		doc.nextLabel = "Added a ring of corners round " + PartName(i);
		doc.Commit(sel);
	}
	public void MeshExtrudePicked() {
		int i = SelMesh();
		if (i < 0 || meshFaces.Count == 0) { Toast("Pick a face first (click it; Shift-click picks more)."); return; }
		var r = meshExtrudeFaces(doc.design.bodies[i].mesh, meshFaces, meshExtrude);   // (the picked faces keep their places in the list: still picked)
		meshSel.Clear(); meshSel.AddRange(r);
		meshPart = doc.design.bodies[i].id;
		int n = meshFaces.Count;
		doc.nextLabel = $"Pushed out {n} face{(n == 1 ? "" : "s")}";
		doc.Commit(sel);
		Toast($"Pushed out {n} face{(n == 1 ? "" : "s")} by {meshExtrude:0.0} mm. Drag them to pull further.");
	}
	public void MeshRemovePicked() {
		int i = SelMesh();
		if (i < 0 || meshSel.Count == 0) return;
		if (!meshRemoveVerts(doc.design.bodies[i].mesh, meshSel)) { Toast("A part needs at least four corners."); return; }
		meshSel.Clear(); meshFaces.Clear();
		doc.nextLabel = "Removed corners from " + PartName(i);
		doc.Commit(sel);
	}
	public void MeshJoinPicked() {
		int i = SelMesh();
		if (i < 0 || meshSel.Count < 2) { Toast("Pick two or more corners to join (Shift-click them), then press M."); return; }
		var m = doc.design.bodies[i].mesh;
		int n = meshSel.Count;
		int v = meshMergeVerts(m, meshSel, MiddleOf(m, meshSel));
		if (v < 0) { Toast("Joining those would leave too little of the part."); return; }
		meshSel.Clear(); meshSel.Add(v); meshFaces.Clear();
		doc.nextLabel = $"Joined {n} corners";
		doc.Commit(sel);
		Toast($"Joined {n} corners into one, half way between them.");
	}
	public void MeshConnectPicked() {
		int i = SelMesh();
		if (i < 0 || meshSel.Count != 2) { Toast("Pick exactly two corners on the same face, then press J to draw an edge between them."); return; }
		if (!meshConnect(doc.design.bodies[i].mesh, meshSel[0], meshSel[1])) { Toast("Those two corners aren't across a face from each other (or they're already joined by an edge)."); return; }
		meshFaces.Clear();
		doc.nextLabel = "Connected two corners";
		doc.Commit(sel);
		Toast("A new edge across the face: it's two faces now.");
	}
	public void MeshScalePicked(double sx, double sy, double sz) {
		int i = SelMesh();
		if (i < 0 || meshSel.Count == 0) return;
		var m = doc.design.bodies[i].mesh;
		var c = MiddleOf(m, meshSel);
		foreach (int v in meshSel) { var p = m.v[v]; p.x = c.x + (p.x - c.x) * sx; p.y = c.y + (p.y - c.y) * sy; p.z = c.z + (p.z - c.z) * sz; m.v[v] = p; }
		doc.nextLabel = "Scaled corners of " + PartName(i);
		doc.Commit(sel);
	}
	public void MeshMovePicked(double dx, double dy, double dz) {
		int i = SelMesh();
		if (i < 0 || meshSel.Count == 0) return;
		var m = doc.design.bodies[i].mesh;
		foreach (int v in meshSel) { var p = m.v[v]; p.x += dx; p.y += dy; p.z += dz; m.v[v] = p; }
		doc.nextLabel = "Moved corners of " + PartName(i);
		doc.Commit(sel);
	}

	// ---------------------------------------------------------------- drawing
	void MeshDraw() {
		if (mode != Mode.Build || tool != Tool.Mesh) return;
		int i = SelMesh();
		var mp = Mouse.Position;
		if (i < 0) { if (hud == null || hud.MouseInView) SText(mp + new Vector2(16, 16), "Click a part to shape it in 3D", 14, MPick.WithAlpha(220 / 255f)); return; }
		var m = doc.design.bodies[i].mesh;
		var s = new Vector2[m.v.Count];
		var ok = new bool[m.v.Count];
		for (int v = 0; v < m.v.Count; v++) ok[v] = Project(VW(m.v[v]), out s[v]);
		void Wash(int f, Color c) {   // a face's outline, its corners' loop drawn in 3D on top
			if (f < 0 || f >= m.f.Count) return;
			var l = new List<(double, double, double)>();
			foreach (int v in m.f[f]) l.Add((m.v[v].x, m.v[v].y, m.v[v].z));
			Loop(l, c);
		}
		if (mHoverF >= 0 && !meshDragging) Wash(mHoverF, MPick.WithAlpha(0.55f));
		foreach (int f in meshFaces) Wash(f, PickedFace);
		var edges = new HashSet<(int, int)>();
		foreach (var f in m.f) for (int k = 0; k < f.Count; k++) { int a = f[k], b = f[(k + 1) % f.Count]; edges.Add((Math.Min(a, b), Math.Max(a, b))); }
		var picked = new HashSet<int>(meshSel);
		foreach (var (a, b) in edges) {
			if (!ok[a] || !ok[b]) continue;
			bool hot = picked.Contains(a) && picked.Contains(b);
			if (hot) SThick(s[a], s[b], MPick, 2); else SLine(s[a], s[b], MEdge.WithAlpha(150 / 255f));
		}
		foreach (var (a, b) in edges) {   // each edge's middle: a press splits it there
			if (!ok[a] || !ok[b] || (s[b] - s[a]).Length < 22) continue;   // (too short on screen: it would sit on the corners)
			bool hot = (a == mHoverEa && b == mHoverEb) || (b == mHoverEa && a == mHoverEb);
			SDiamond((s[a] + s[b]) * 0.5f, hot ? 5 : 3, MSplit.WithAlpha(hot ? 1f : 150 / 255f), true);
		}
		for (int v = 0; v < m.v.Count; v++) {
			if (!ok[v]) continue;
			bool on = picked.Contains(v), hot = v == mHoverV;
			float r = hot ? 6 : on ? 4.5f : 3.5f;
			if (on) SSquare(s[v], r * 2, MPick, true);
			SCircle(s[v], r, on ? Color.FromBytes(255, 240, 180) : MEdge);
		}
		if (meshA.axis >= 0 || (MeshArrowsShown(i) && dragKind == 0)) { if (meshA.axis < 0) MeshArrowsSetup(i); Gizmo.Draw(meshA, ProjectF, DebugOverlay, "mm", 1 / Space.MM); }
		if (meshDragging && meshLive && meshSel.Count > 0) {
			var c = MiddleOf(m, meshSel);
			SText(mp + new Vector2(-220, -34), $"X {c.x:0.0}  Y {-c.y:0.0}  Z {c.z:0.0} mm", 16, MPick);
		} else if (mHoverV >= 0) SText(mp + new Vector2(14, 14), "Corner: click to pick, drag to move (Shift adds)", 13, MPick.WithAlpha(220 / 255f));
		else if (mHoverEa >= 0) SText(mp + new Vector2(14, 14), "Edge: click to split it here (a new corner), drag to pull it", 13, MSplit);
		else if (mHoverF >= 0) SText(mp + new Vector2(14, 14), "Face: click to pick, Shift-click to pick more, drag to move; E pushes them out", 13, MPick.WithAlpha(220 / 255f));
	}
}
