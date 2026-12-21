// Move arrows, Rotate rings and the Scale box (Workshop.Gizmos.cs), worked with a pretend mouse and camera: an
// orthographic camera at any angle, 10 pixels a millimetre. Each drag is checked against what the hand did on the
// screen (a part follows the arrow, a ring turns the way the mouse goes round it, a corner scales the piece), and is
// one undo step.
using System;
using System.Collections.Generic;
using PolyGun;
using static PolyGun.G;
using Sandbox;
using V3 = global::Vector3;
using V2s = global::Vector2;

static partial class Run {
	sealed class OrthoCam {
		public V3 f, r, u;
		public const float K = 10f * 25.4f;   // pixels per world unit (s&box units are inches): 10 px a millimetre
		public OrthoCam(double yawDeg, double pitchDeg) {   // yaw 0: looking at the gun's near side; + yaw swings round toward its muzzle
			double y = yawDeg * Math.PI / 180, p = pitchDeg * Math.PI / 180;
			// the near side is world -y; look along +y, swung about the up axis (world z), then tipped down
			f = new V3((float)(Math.Sin(y) * Math.Cos(p)), (float)(Math.Cos(y) * Math.Cos(p)), (float)-Math.Sin(p));
			var up = new V3(0, 0, 1);
			r = V3.Cross(f, up).Normal;
			u = V3.Cross(r, f);
		}
		public V2s? ProjF(V3 w) { Proj(w, out var s); return s; }
		public bool Proj(V3 w, out V2s s) { s = new V2s(600 + V3.Dot(w, r) * K, 400 - V3.Dot(w, u) * K); return true; }
		public Ray RayAt(V2s m) {
			var p = r * ((m.x - 600) / K) + u * (-(m.y - 400) / K) - f * 1000;
			return new Ray { Position = p, Forward = f };
		}
	}
	static V2s Scr(OrthoCam c, V3 w) { c.Proj(w, out var s); return s; }
	static void Drag(Workshop w, V2s from, V2s to, Action during = null) {
		Mouse.Position = from;
		w.Hover();
		w.ViewPressed(0);
		for (int k = 1; k <= 4; k++) { Mouse.Position = from + (to - from) * (k / 4f); w.MouseWork(); }
		during?.Invoke();
		w.ViewReleased(0);
	}

	static partial void GizmoChecks() {
		var w = new Workshop { doc = new Doc() };
		var cam = new OrthoCam(0, 0);
		w.projectOverride = cam.ProjF;
		w.rayOverride = cam.RayAt;
		w.mode = Mode.Build;
		w.doc.Replace(loadPreset("blowback"), "");
		Design D() => w.doc.design;
		int slide = D().bodies.FindIndex(b => b.name.StartsWith("Slide"));
		if (slide < 0) slide = 1;

		// 1. Move: the along arrow, dragged 100 pixels to the right: the slide and its welded piece go 10 mm forward
		w.SetTool(Tool.Move);
		w.sel = slide;
		Mouse.Position = new V2s(0, 0); w.Hover();
		var A = w.PartArrows;
		var piece = w.doc.Piece(slide);
		var before = new List<V2>(); foreach (int i in piece) before.Add(centroidOf(D().bodies[i]));
		var c0 = Scr(cam, A.c);
		Drag(w, c0 + new V2s(50, 0), c0 + new V2s(150, 0));
		bool allMoved = true; double moved = 0;
		for (int k = 0; k < piece.Count; k++) {
			var now = centroidOf(D().bodies[piece[k]]);
			allMoved &= Near(now.x - before[k].x, 10, 1e-6) && Near(now.y - before[k].y, 0, 1e-6);
			if (k == 0) moved = now.x - before[k].x;
		}
		CHECK(piece.Count >= 1 && allMoved, $"Move: the along arrow dragged 100 px moves the slide and its {piece.Count - 1} welded parts {moved:0.##} mm forward");
		w.doc.Undo();
		CHECK(Near(centroidOf(D().bodies[slide]).x, before[0].x, 1e-6), "...one undo puts it back");

		// the up arrow, 50 px up: 5 mm up (the design's y runs down)
		Mouse.Position = new V2s(0, 0); w.Hover();
		c0 = Scr(cam, w.PartArrows.c);
		double y0 = centroidOf(D().bodies[slide]).y;
		double py0 = D().bodies[slide].pts[0].y;
		Drag(w, c0 + new V2s(0, -50), c0 + new V2s(0, -100));
		CHECK(Near(D().bodies[slide].pts[0].y - py0, -5, 1e-9), $"the up arrow dragged 50 px up: {py0 - D().bodies[slide].pts[0].y:0.######} mm up");
		w.doc.Undo();

		// a typed number while dragging: exactly that
		Mouse.Position = new V2s(0, 0); w.Hover();
		c0 = Scr(cam, w.PartArrows.c);
		double x0 = centroidOf(D().bodies[slide]).x;
		Drag(w, c0 + new V2s(50, 0), c0 + new V2s(83, 0), () => { w.typedNum = "12.25"; w.MouseWork(); });
		CHECK(Near(centroidOf(D().bodies[slide]).x - x0, 12.25, 1e-6), $"12.25 typed while dragging the arrow: moved {centroidOf(D().bodies[slide]).x - x0:0.###} mm");
		w.doc.Undo();

		// the across arrow, from a camera turned 35 degrees and looking down 25: the part's Z changes, nothing else
		var cam2 = new OrthoCam(35, 25);
		w.projectOverride = cam2.ProjF; w.rayOverride = cam2.RayAt;
		Mouse.Position = new V2s(0, 0); w.Hover();
		A = w.PartArrows;
		var cc = Scr(cam2, A.c);
		var tipAcross = Scr(cam2, A.c + A.ax[2] * A.len * 0.7f);
		var dirAcross = tipAcross - cc;
		double z0 = D().bodies[slide].z;
		var cx0 = centroidOf(D().bodies[slide]);
		Drag(w, tipAcross, tipAcross + dirAcross * (1 / dirAcross.Length) * 60);
		double dz = D().bodies[slide].z - z0;
		var cx1 = centroidOf(D().bodies[slide]);
		CHECK(dz > 0.5 && Near(cx1.x, cx0.x, 1e-9) && Near(cx1.y, cx0.y, 1e-9), $"the across arrow (turned view) dragged outward: Z {dz:+0.##;-0.##} mm, the side view unchanged");
		w.doc.Undo();
		CHECK(Near(D().bodies[slide].z, z0, 1e-9), "...and back with one undo");

		// 2. Rotate: the blue ring in the side view, turned anticlockwise on the screen: the part turns anticlockwise
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
		w.SetTool(Tool.Rotate);
		w.sel = slide;
		Mouse.Position = new V2s(0, 0); w.Hover();
		var R = w.PartRings;
		var rc = Scr(cam, R.c);
		var right = Scr(cam, Gizmo.RingPt(R, 2, 0));
		// the ring point due right on the screen
		V2s grab = right; double bestX = -1e9;
		for (int i = 0; i < 72; i++) { var s = Scr(cam, Gizmo.RingPt(R, 2, i)); if (s.x > bestX) { bestX = s.x; grab = s; } }
		var p0 = D().bodies[slide].pts[0];
		double Ang(V2 p) { var s = Scr(cam, Space.FromDesign(p.x, p.y, 0)); return Math.Atan2(-(s.y - rc.y), s.x - rc.x); }
		double a0 = Ang(p0), rot0 = D().bodies[slide].rotZ;
		Drag(w, grab, grab + new V2s(0, -40));
		double a1 = Ang(D().bodies[slide].pts[0]);
		double turned = Math.IEEERemainder(a1 - a0, 2 * Math.PI) * 180 / Math.PI;
		CHECK(turned > 5, $"Rotate: the blue ring dragged up from its right side turns the part anticlockwise on the screen ({turned:0.#} degrees), rotZ {rot0:0.#} -> {D().bodies[slide].rotZ:0.#}");
		w.doc.Undo();
		// typed: exactly 30 degrees, the way the mouse went
		Mouse.Position = new V2s(0, 0); w.Hover();
		var pc = centroidOf(D().bodies[slide]);
		var q0 = D().bodies[slide].pts[0];
		Drag(w, grab, grab + new V2s(0, -20), () => { w.typedNum = "30"; w.MouseWork(); });
		var q1 = D().bodies[slide].pts[0];
		double t0 = Math.Atan2(q0.y - pc.y, q0.x - pc.x), t1 = Math.Atan2(q1.y - pc.y, q1.x - pc.x);
		double turnedTyped = Math.Abs(Math.IEEERemainder(t1 - t0, 2 * Math.PI)) * 180 / Math.PI;
		CHECK(Near(turnedTyped, 30, 1e-6), $"30 typed while turning: turned {turnedTyped:0.###} degrees about its middle");
		w.doc.Undo();

		// the red and green rings from a turned camera: the point grabbed on the ring follows the mouse
		foreach (int axis in new[] { 0, 1 }) {
			w.projectOverride = cam2.ProjF; w.rayOverride = cam2.RayAt;
			w.SetTool(Tool.Rotate); w.sel = slide;
			Mouse.Position = new V2s(-5000, -5000); w.Hover();
			R = w.PartRings;
			int bi = 0; float bl = 0;   // where the ring shows its way round longest on the screen
			for (int i = 0; i < 72; i++) {
				var p = Gizmo.RingPt(R, axis, i);
				var t = V3.Cross(R.ax[axis], p - R.c);
				float l = (Scr(cam2, p + t * 0.05f) - Scr(cam2, p)).Length;
				if (l > bl) { bl = l; bi = i; }
			}
			var G = Gizmo.RingPt(R, axis, bi);
			var gs = Scr(cam2, G);
			var tan = V3.Cross(R.ax[axis], G - R.c);
			var tdir = Scr(cam2, G + tan * 0.05f) - gs; tdir = tdir * (1 / tdir.Length);
			var b0 = D().bodies[slide].Clone();
			Drag(w, gs, gs + tdir * 40);
			var b1 = D().bodies[slide];
			// where G went: undo the old lean, apply the new one (both about the part's middle)
			var c = centroidOf(b1);
			var Gd = Space.ToDesign(G);
			double[] rel = { Gd.x - c.x, Gd.y - c.y, Gd.z - b1.z };
			var R0 = carve.mat3(); carve.tiltMatrix(b0, R0);
			var R1 = carve.mat3(); carve.tiltMatrix(b1, R1);
			var flat = new double[3]; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) flat[i] += R0[j][i] * rel[j];   // (R0 is a rotation: its transpose undoes it)
			var now = new double[3]; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) now[i] += R1[i][j] * flat[j];
			var gNow = Scr(cam2, Space.FromDesign(c.x + now[0], c.y + now[1], b1.z + now[2]));
			var mv = gNow - gs;
			double along = (mv.x * tdir.x + mv.y * tdir.y);
			CHECK(along > 5, $"the {(axis == 0 ? "red (lean X)" : "green (lean Y)")} ring dragged 40 px round it: the grabbed point goes {along:0} px the same way (tilt {b0.tiltX:0.#},{b0.tiltY:0.#} -> {b1.tiltX:0.#},{b1.tiltY:0.#})");
			w.doc.Undo();
		}

		// 3. Scale: the bottom right corner picked, then dragged to 1.2 times: the whole welded piece, thickness too
		w.projectOverride = cam.ProjF; w.rayOverride = cam.RayAt;
		w.SetTool(Tool.Scale);
		w.sel = slide;
		piece = w.doc.Piece(slide);
		Workshop.ScaleBox(D(), piece, out var lo, out var hi);
		double th0 = D().bodies[slide].thick;
		double fz = D().bodies[slide].z + D().bodies[slide].thick / 2;
		var hs = Scr(cam, Space.FromDesign(hi.x, hi.y, fz));
		Mouse.Position = hs; w.Hover(); w.ViewPressed(0); w.ViewReleased(0);
		CHECK(w.scaleHandle == 2, $"Scale: the first click on the box's bottom right corner picks it (handle {w.scaleHandle})");
		var target = new V2(lo.x + (hi.x - lo.x) * 1.2, lo.y + (hi.y - lo.y) * 1.2);
		Drag(w, hs, Scr(cam, Space.FromDesign(target.x, target.y, fz)));
		Workshop.ScaleBox(D(), piece, out var lo2, out var hi2);
		double kx = (hi2.x - lo2.x) / (hi.x - lo.x), ky = (hi2.y - lo2.y) / (hi.y - lo.y), kt = D().bodies[slide].thick / th0;
		CHECK(Math.Abs(kx - 1.2) < 0.01 && Math.Abs(ky - 1.2) < 0.01 && Math.Abs(kt - 1.2) < 0.01 && Near(lo2.x, lo.x, 0.05) && Near(lo2.y, lo.y, 0.05),
			$"...pressed again and dragged to 1.2 times: {kx:0.###} x {ky:0.###}, thickness x{kt:0.###}, the top left corner stays");
		w.doc.Undo();
		Workshop.ScaleBox(D(), piece, out lo2, out hi2);
		CHECK(Near(hi2.x, hi.x, 1e-9) && Near(D().bodies[slide].thick, th0, 1e-9), "...one undo puts it back");
		// the right edge: longer only
		var es = Scr(cam, Space.FromDesign(hi.x, (lo.y + hi.y) / 2, fz));
		Mouse.Position = es; w.Hover(); w.ViewPressed(0); w.ViewReleased(0);
		Drag(w, es, Scr(cam, Space.FromDesign(lo.x + (hi.x - lo.x) * 1.5, (lo.y + hi.y) / 2, fz)));
		Workshop.ScaleBox(D(), piece, out lo2, out hi2);
		kx = (hi2.x - lo2.x) / (hi.x - lo.x); ky = (hi2.y - lo2.y) / (hi.y - lo.y);
		CHECK(Math.Abs(kx - 1.5) < 0.01 && Near(ky, 1, 1e-9) && Near(D().bodies[slide].thick, th0, 1e-9), $"the right edge dragged: {kx:0.###} times as long, the same height and thickness");
		w.doc.Undo();
		w.SetTool(Tool.Move);
	}
}
