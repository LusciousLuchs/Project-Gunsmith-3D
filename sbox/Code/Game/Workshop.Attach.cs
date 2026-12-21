// PolyGun (s&box port) - an attachment's handles in the view (carvetool.cpp attachHandlesInput, drawMountOverlay's
// attachment part): the sight line's (or beam's) two ends, the line itself (moves both), and where it mounts, dragged
// in the plane of the attachment's mount, across the view; they snap to the grid (Alt is free) and are one undo step
// when let go. And the reticle (panel_build.cpp reticleEditor): the original draws it on a round canvas in the panel;
// here the canvas is drawn in the view beside the panel while the Attachment tab shows an optic's Reticle section,
// edited with the mouse there (Line, Dot, Ring, Erase and the thickness are picked in the panel).
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	int attHot = -1, attDrag = -1;    // 0 rear end, 1 front end, 2 the whole line, 3 the mount spot; 10 drawing on the reticle
	V2 attGrab, attRear0, attFront0, attAt0;
	public int retAsk;                // the Attachment tab shows the reticle: the canvas is drawn (counted down each frame)
	public int retTool;               // 0 line, 1 dot, 2 ring, 3 erase
	public double retWidth = 0.3;
	Vector2 retFrom;

	static bool LineJob(AttachDef a) => a.job == "optic" || a.job == "light" || a.job == "laser";
	bool AttScreen(V2 p, double zMM, out Vector2 s) => Project(Space.FromDesign(p.x, p.y, zMM), out s);

	int AttHandleUnderMouse() {
		var a = doc.design.attach;
		var m = Mouse.Position;
		bool near(V2 p) => AttScreen(p, a.atZ, out var s) && (s - m).Length < 9;
		if (LineJob(a)) {
			if (near(a.optic.rear)) return 0;
			if (near(a.optic.front)) return 1;
		}
		if (near(a.at)) return 3;
		if (LineJob(a) && AttScreen(a.optic.rear, a.atZ, out var r) && AttScreen(a.optic.front, a.atZ, out var f)) {   // on the line between
			var d = f - r;
			float l2 = d.x * d.x + d.y * d.y;
			if (l2 > 1) {
				float t = Math.Clamp(((m.x - r.x) * d.x + (m.y - r.y) * d.y) / l2, 0f, 1f);
				if ((r + d * t - m).Length < 6) return 2;
			}
		}
		return -1;
	}

	// a press in Build: true when it took an attachment's handle (or the reticle canvas)
	bool AttachHandlesPressed() {
		var D = doc.design;
		if (!D.attach.on || mode != Mode.Build) { attHot = attDrag = -1; return false; }
		autoAttach(D);
		var a = D.attach;
		if (RetCanvas(out var c, out _, out float side) && (Mouse.Position - c).Length < side / 2) {
			retFrom = Mouse.Position;
			attDrag = 10;
			dragKind = 21;
			return true;
		}
		attHot = AttHandleUnderMouse();
		if (attHot < 0) return false;
		if (!MouseOnPlane(a.atZ, out V2 p)) return false;
		attDrag = attHot; attGrab = p;
		attRear0 = a.optic.rear; attFront0 = a.optic.front; attAt0 = a.at;
		dragKind = 21;
		return true;
	}
	void AttachHandleDrag() {
		var a = doc.design.attach;
		if (attDrag < 0 || attDrag == 10) return;
		if (!MouseOnPlane(a.atZ, out V2 p)) return;
		var d = new V2(p.x - attGrab.x, p.y - attGrab.y);
		bool free = Alt;
		V2 sn(V2 q) => Snap(q, free);
		if (attDrag == 0) { a.optic.rear = sn(new V2(attRear0.x + d.x, attRear0.y + d.y)); a.optic.lensSet = true; }
		else if (attDrag == 1) { a.optic.front = sn(new V2(attFront0.x + d.x, attFront0.y + d.y)); a.optic.lensSet = true; }
		else if (attDrag == 2) {
			var r = sn(new V2(attRear0.x + d.x, attRear0.y + d.y));
			var move = new V2(r.x - attRear0.x, r.y - attRear0.y);
			a.optic.rear = r; a.optic.front = new V2(attFront0.x + move.x, attFront0.y + move.y); a.optic.lensSet = true;
		} else { a.at = sn(new V2(attAt0.x + d.x, attAt0.y + d.y)); a.atSet = true; }
		doc.Touch();
	}
	void AttachHandleReleased() {
		if (attDrag == 10) RetFinish();
		else if (attDrag >= 0) doc.Commit(sel);
		attDrag = -1;
		dragKind = 0;
	}

	// ---------------------------------------------------------------- the reticle canvas
	// where it's drawn: left of the panel, under the top bar (side 280 px, as the original's)
	bool RetCanvas(out Vector2 c, out double k, out float side) {
		var a = doc.design.attach;
		side = 280; c = default; k = 1;
		if (retAsk <= 0 || mode != Mode.Build || !a.on || a.job != "optic") return false;
		double R = a.optic.kind == "reflex" ? 15 : 20;      // mrad from the middle to the canvas's edge
		k = side / 2 / R;                                   // pixels a milliradian
		c = new Vector2(Screen.Width - 12 - 360 - 16 - side / 2, 56 + 12 + side / 2);
		return true;
	}
	(double x, double y) ToMrad(Vector2 q, Vector2 c, double k) {
		double x = (q.x - c.x) / k, y = -(q.y - c.y) / k;
		return (Math.Round(x * 10) / 10, Math.Round(y * 10) / 10);
	}
	void RetFinish() {
		if (!RetCanvas(out var c, out double k, out _)) return;
		var op = doc.design.attach.optic;
		var a = ToMrad(retFrom, c, k);
		var b = ToMrad(Mouse.Position, c, k);
		double width = retWidth;
		bool edited = false;
		if (retTool == 0 && Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y)) > 0.2) {
			if (Shift) { if (Math.Abs(b.x - a.x) > Math.Abs(b.y - a.y)) b.y = a.y; else b.x = a.x; }   // level or upright
			op.reticle.Add(new ReticleMark(0, a.x, a.y, b.x, b.y, width)); edited = true;
		} else if (retTool == 1) { op.reticle.Add(new ReticleMark(1, a.x, a.y, 0, 0, width)); edited = true; }
		else if (retTool == 2) {
			double r = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
			if (r > 0.2) { op.reticle.Add(new ReticleMark(2, a.x, a.y, Math.Round(r * 10) / 10, 0, width)); edited = true; }
		} else if (retTool == 3) {   // the mark nearest the click
			int best = -1; double bd = 1.0;
			for (int i = 0; i < op.reticle.Count; i++) {
				var q = op.reticle[i];
				double d;
				if (q.kind == 0) {
					double vx = q.x1 - q.x0, vy = q.y1 - q.y0, L2 = vx * vx + vy * vy;
					double t = L2 > 0 ? Math.Clamp(((a.x - q.x0) * vx + (a.y - q.y0) * vy) / L2, 0.0, 1.0) : 0;
					d = Math.Sqrt(Math.Pow(a.x - (q.x0 + vx * t), 2) + Math.Pow(a.y - (q.y0 + vy * t), 2));
				} else if (q.kind == 1) d = Math.Sqrt(Math.Pow(a.x - q.x0, 2) + Math.Pow(a.y - q.y0, 2));
				else d = Math.Abs(Math.Sqrt(Math.Pow(a.x - q.x0, 2) + Math.Pow(a.y - q.y0, 2)) - q.x1);
				if (d < bd) { bd = d; best = i; }
			}
			if (best >= 0) { op.reticle.RemoveAt(best); edited = true; }
		}
		if (edited) doc.Commit(sel);
	}
	static Color RgbaColor(uint c, byte alpha = 255) => Color.FromBytes((int)((c >> 24) & 255), (int)((c >> 16) & 255), (int)((c >> 8) & 255), alpha);
	void DiscFilled(Vector2 s, float r, Color c) {
		for (float y = -r + 0.5f; y < r; y += 1) { float w = MathF.Sqrt(MathF.Max(0, r * r - y * y)); SLine(s + new Vector2(-w, y), s + new Vector2(w, y), c); }
	}
	void RetDraw() {
		if (!RetCanvas(out var c, out double k, out float side)) return;
		var op = doc.design.attach.optic;
		DiscFilled(c, side / 2, op.kind == "reflex" ? Color.FromBytes(150, 170, 180) : Color.FromBytes(205, 214, 222));   // the view through it
		double R = op.kind == "reflex" ? 15 : 20;
		var grid = Color.FromBytes(0, 0, 0, 40);
		for (int g = -(int)R; g <= (int)R; g += 5) {   // a faint grid every 5 mrad
			float o = (float)(g * k), h = MathF.Sqrt(MathF.Max(0, side * side / 4 - o * o));
			SLine(new Vector2(c.x + o, c.y - h), new Vector2(c.x + o, c.y + h), grid);
			SLine(new Vector2(c.x - h, c.y + o), new Vector2(c.x + h, c.y + o), grid);
		}
		var col = RgbaColor(op.color);
		Vector2 P(double x, double y) => new Vector2(c.x + (float)(x * k), c.y - (float)(y * k));
		foreach (var m in op.reticle) {
			float w = MathF.Max(1f, (float)(m.size * k));
			if (m.kind == 0) SThick(P(m.x0, m.y0), P(m.x1, m.y1), col, MathF.Round(w));
			else if (m.kind == 1) DiscFilled(P(m.x0, m.y0), MathF.Max(1.5f, w / 2), col);
			else for (float o = -(w - 1) / 2; o <= (w - 1) / 2 + 1e-3f; o += 1) SCircle(P(m.x0, m.y0), (float)(m.x1 * k) + o, col);
		}
		for (float o = 0; o < 3; o += 1) SCircle(c, side / 2 + o, Color.FromBytes(20, 22, 26));
		var mp = Mouse.Position;
		if (attDrag == 10 && retTool != 3) {
			var ink = Color.FromBytes(60, 160, 255, 200);
			if (retTool == 0) SThick(retFrom, mp, ink, MathF.Max(1f, MathF.Round((float)(retWidth * k))));
			if (retTool == 2) SCircle(retFrom, (mp - retFrom).Length, ink);
		}
		if ((mp - c).Length < side / 2) {
			var q = ToMrad(mp, c, k);
			SText(new Vector2(c.x - side / 2, c.y + side / 2 + 6), sprintf("%.1f, %.1f mrad\n(1 mrad = 10 cm at 100 m; Shift keeps a line level or upright)", q.x, q.y), 12, Color.FromBytes(230, 232, 238));
		}
	}

	// ---------------------------------------------------------------- the overlay (Build mode, an attachment)
	public void AttachDraw() {
		if (retAsk > 0) retAsk--;
		var D = doc.design;
		if (mode != Mode.Build || !D.attach.on) { attHot = -1; return; }
		autoAttach(D);
		var a = D.attach;
		if (dragKind == 0) attHot = hud != null && !hud.MouseInView ? -1 : AttHandleUnderMouse();
		var g = Color.FromBytes(110, 230, 140);
		if (AttScreen(a.at, a.atZ, out var s)) {
			if (a.mount == "Picatinny") {
				if (AttScreen(new V2(a.at.x - a.clamp / 2, a.at.y), a.atZ, out var l) && AttScreen(new V2(a.at.x + a.clamp / 2, a.at.y), a.atZ, out var r)) {
					SThick(l, r, g, 3);
					SThick(new Vector2(l.x, l.y - 5), new Vector2(l.x, l.y + 5), g, 2); SThick(new Vector2(r.x, r.y - 5), new Vector2(r.x, r.y + 5), g, 2);
				}
				SText(s + new Vector2(10, 8), sprintf("Clamps on a rail here (%s)", sprintf("%.1f mm", a.clamp)), 12, g);
			} else SText(s + new Vector2(10, 8), "Fits a " + a.mount + " here", 12, g);
			SDiamond(s, 6, g, false);
			if (attHot == 3 || attDrag == 3) { SCircle(s, 10, g); if (attDrag < 0) SText(s + new Vector2(12, -22), "Drag to move where it mounts", 12, g); }
		}
		if (a.job == "optic") {
			var op = a.optic;
			var o = Color.FromBytes(255, 120, 90);
			if (AttScreen(op.rear, a.atZ, out var rr) && AttScreen(op.front, a.atZ, out var ff)) {
				SThick(rr, ff, o, 2);
				SCircle(rr, 5, o); SCircle(ff, 5, o);
				double L = Math.Sqrt((op.front.x - op.rear.x) * (op.front.x - op.rear.x) + (op.front.y - op.rear.y) * (op.front.y - op.rear.y));
				if (op.kind == "scope" && L > 1e-6) {   // where the eye goes
					var e = new V2(op.rear.x - (op.front.x - op.rear.x) / L * op.eyeRelief, op.rear.y - (op.front.y - op.rear.y) / L * op.eyeRelief);
					if (AttScreen(e, a.atZ, out var es)) {
						for (int q = 0; q < 10; q++) { float t0 = q / 10f, t1 = t0 + 0.05f; SThick(es + (rr - es) * t0, es + (rr - es) * t1, o, 2); }
						DiscFilled(es, 4, o);
						SText(es + new Vector2(-40, -20), sprintf("Eye (%s behind)", sprintf("%.0f mm", op.eyeRelief)), 12, o);
					}
				}
				if (attHot == 0 || attDrag == 0) SCircle(rr, 9, o);
				if (attHot == 1 || attDrag == 1) SCircle(ff, 9, o);
				if (attHot == 2 || attDrag == 2) SThick(rr, ff, o, 4);
				if (attHot >= 0 && attHot <= 2 && attDrag < 0) SText(rr + new Vector2(-10, 12), attHot == 2 ? "Drag to move the sight line" : "Drag to move this end", 12, o);
				SText(ff + new Vector2(8, -8), op.kind == "scope" ? sprintf("Sight line, %.1fx", op.mag) + (op.magMax > op.mag ? sprintf("-%.1fx", op.magMax) : "") : "Sight line", 12, o);
			}
		}
		if (a.job == "light" || a.job == "laser") {   // its beam: out of the front end
			var op = a.optic;
			var o = RgbaColor(beamColorOf(a));
			if (AttScreen(op.rear, a.atZ, out var rr) && AttScreen(op.front, a.atZ, out var ff)) {
				SThick(rr, ff, o, 2);
				SCircle(rr, 4, o); DiscFilled(ff, 5, o);
				var dv = ff - rr;
				float dl = dv.Length;
				var d = dl > 1e-4f ? dv * (1 / dl) : new Vector2(1, 0);
				if (a.job == "laser") SThick(ff, ff + d * 120, o, 2);
				else {
					float sp = MathF.Tan((float)(a.beamDeg * Math.PI / 180 / 2));
					var nrm = new Vector2(-d.y, d.x);
					SThick(ff, ff + d * 120 + nrm * (120 * sp), o, 2);
					SThick(ff, ff + d * 120 - nrm * (120 * sp), o, 2);
				}
				if (attHot == 0 || attDrag == 0) SCircle(rr, 9, o);
				if (attHot == 1 || attDrag == 1) SCircle(ff, 9, o);
				if (attHot == 2 || attDrag == 2) SThick(rr, ff, o, 4);
				SText(ff + new Vector2(8, -20), a.job == "laser" ? "Laser" : sprintf("Beam, %.0f deg", a.beamDeg), 12, o);
			}
		}
		RetDraw();
	}
}
