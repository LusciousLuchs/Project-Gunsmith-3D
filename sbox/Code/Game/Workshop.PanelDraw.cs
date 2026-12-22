// What the side panel's settings show in the view: the gun's mirror planes in the designer (overlay.cpp
// drawMirrorPlanes: each shown plane as a sheet round the gun in its axis's colour, X red, Y green, Z blue, with its
// coordinate; the one just picked in the panel bright, even when hidden), and ammo counters on their parts everywhere
// (engrave.cpp counterValue, counterFull, counterOn: glowing digits, a bar or a battery gauge on the faces picked, live
// on the bench). Drawn as overlay lines through each part's own place, so they ride along with it.
using Sandbox;

namespace PolyGun;

public sealed partial class Workshop {
	public void PanelDraw() {
		if (mode == Mode.Build) DrawMirrorPlanes();
		DrawCounters();
	}

	// ---------------------------------------------------------------- mirror planes
	void DrawMirrorPlanes() {
		var D = doc.design;
		bool hot = MirrorPlanes.HotNow;
		if (D.mirrorPlanes.Count == 0 && !hot) return;
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9, z0 = 1e9, z1 = -1e9;
		foreach (var b in D.bodies) {
			if (!partShown(D, b)) continue;
			foreach (var p in outlineOf(b)) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
			z0 = Math.Min(z0, b.z - b.thick / 2); z1 = Math.Max(z1, b.z + b.thick / 2);
		}
		if (x0 > x1) { x0 = -50; x1 = 50; y0 = -30; y1 = 30; z0 = -10; z1 = 10; }
		const double m = 15;
		x0 -= m; x1 += m; y0 -= m; y1 += m; z0 -= m; z1 += m;
		void one(int axis, double at, bool bright) {
			var c = new Vector3[4];
			if (axis == 0) { c[0] = Space.FromDesign(at, y0, z0); c[1] = Space.FromDesign(at, y1, z0); c[2] = Space.FromDesign(at, y1, z1); c[3] = Space.FromDesign(at, y0, z1); }
			else if (axis == 1) { c[0] = Space.FromDesign(x0, at, z0); c[1] = Space.FromDesign(x1, at, z0); c[2] = Space.FromDesign(x1, at, z1); c[3] = Space.FromDesign(x0, at, z1); }
			else { c[0] = Space.FromDesign(x0, y0, at); c[1] = Space.FromDesign(x1, y0, at); c[2] = Space.FromDesign(x1, y1, at); c[3] = Space.FromDesign(x0, y1, at); }
			Color col = axis == 0 ? Color.FromBytes(235, 80, 70) : axis == 1 ? Color.FromBytes(90, 200, 90) : Color.FromBytes(80, 140, 255);
			Color edge = col.WithAlpha(bright ? 1f : 150 / 255f), fill = col.WithAlpha(bright ? 60 / 255f : 22 / 255f);
			for (int k = 0; k < 4; k++) DebugOverlay.Line(c[k], c[(k + 1) % 4], edge, 0, default, false);
			const int N = 10;   // (the see-through sheet: a light grid across it)
			for (int i = 1; i < N; i++) {
				float t = i / (float)N;
				DebugOverlay.Line(c[0] + (c[1] - c[0]) * t, c[3] + (c[2] - c[3]) * t, fill, 0, default, false);
				DebugOverlay.Line(c[0] + (c[3] - c[0]) * t, c[1] + (c[2] - c[1]) * t, fill, 0, default, false);
			}
			if (Project(c[0], out var s)) SText(s + new Vector2(6, -18), MirrorPlanes.Label(axis, at), 13, edge);
		}
		bool listed = false;
		foreach (var p in D.mirrorPlanes) {
			bool isHot = hot && p.axis == MirrorPlanes.hotAxis && Math.Abs(p.at - MirrorPlanes.hotAt) < 1e-6;
			listed |= isHot;
			if (p.shown || isHot) one(p.axis, p.at, isHot);
		}
		if (hot && !listed) one(MirrorPlanes.hotAxis, MirrorPlanes.hotAt, true);   // (a plane picked in the panel that isn't saved: the gun's middle, a part's end)
	}

	// ---------------------------------------------------------------- ammo counters
	// what it shows now: an energy weapon's shots, else (no gun running) what it holds full, else the seated magazine's
	// rounds and what's chambered
	public static int CounterValue(Design D, sim.Sim S, EnergyBench running = null) {
		if (D.energy.on) return running?.Shown(D) ?? D.energy.shots;
		if (S == null) {
			int n = 0;
			foreach (var b in D.bodies) if (b.magazine) n = Math.Max(n, b.magCap > 0 ? b.magCap : 0);
			return n + (D.breech.on ? 1 : 0);
		}
		var m = sim.seatedMag(S);
		return (m != null ? m.rounds : 0) + sim.chamberedCount(S);
	}
	// what a full one shows: an energy weapon's battery, else the magazine (seated, or the biggest drawn) and the chamber
	public static int CounterFull(Design D, sim.Sim S) {
		if (D.energy.on) return D.energy.kind == "rail" ? heat.rail(D).shots : D.energy.shots;
		if (S != null && sim.hasCylinder(S)) return S.cyl.Count;
		int cap = 0;
		if (S != null) { var m = sim.seatedMag(S); if (m != null && m.d != null) cap = m.d.magCap; }
		if (cap <= 0) foreach (var b in D.bodies) if (b.magazine) cap = Math.Max(cap, b.magCap);
		return Math.Max(1, cap + (D.breech.on ? 1 : 0));
	}
	// the words a counter shows (engrave.cpp counterOn's text), and how full it is
	public static string CounterText(BodyDef d, Design D, sim.Sim S, int value, int full, out double frac, EnergyBench running = null) {
		var L = d.cnt;
		frac = clamp((double)value / Math.Max(1, full), 0.0, 1.0);
		bool heatShow = L.show == "heat";
		double heatV = D.energy.on ? running?.HeatPct ?? 0 : (S != null ? S.barrelC : heat.AMBIENT);
		if (heatShow) frac = D.energy.on ? clamp(heatV / 100.0, 0.0, 1.0) : clamp((heatV - heat.AMBIENT) / (heat.RUINED - heat.AMBIENT), 0.0, 1.0);
		string pad(int v) { string t = v.ToString(); while (t.Length < L.digits) t = "0" + t; return t; }
		if (heatShow) return pad((int)round(heatV)) + (D.energy.on ? "%" : "C");
		if (L.show == "both") return pad(value) + "/" + full;
		if (L.show == "percent") return pad((int)round(frac * 100)) + "%";
		return pad(value);
	}
	public string lastCounter = "";   // (the checks: what the last one drawn said)
	public int countersDrawn;   // (the checks: counters drawn this frame)
	void DrawCounters() {
		countersDrawn = 0;
		var D = doc.design;
		bool any = false;
		foreach (var b in D.bodies) if (b.counter && b.pts.Count >= 3) { any = true; break; }
		if (!any) return;
		var S = mode != Mode.Build ? bench?.S : null;
		var running = D.energy.on && S != null ? bench.energy : null;   // (an energy weapon on the bench: its charge and heat as they are now)
		int value = Math.Max(0, CounterValue(D, S, running)), full = Math.Max(1, CounterFull(D, S));
		foreach (var s in view.shown) {
			if (s.tmpl < 0 || s.tmpl >= D.bodies.Count || s.go == null) continue;
			var b = D.bodies[s.tmpl];
			if (!b.counter || b.pts.Count < 3) continue;
			CounterOn(b, D, S, s.go, value, full, running);
			countersDrawn++;
		}
	}
	static P3d PAdd(P3d a, P3d b) => new P3d(a.x + b.x, a.y + b.y, a.z + b.z);
	static P3d PMul(P3d a, double k) => new P3d(a.x * k, a.y * k, a.z * k);
	static P3d PCross(P3d a, P3d b) => new P3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	static P3d FlipY(P3d v) => new P3d(v.x, -v.y, v.z);
	// one counter part drawn where its object is (its model's frame: the outline's middle, the part's own depth)
	void CounterOn(BodyDef d, Design D, sim.Sim S, GameObject go, int value, int full, EnergyBench running) {
		var L = d.cnt;
		string txt = CounterText(d, D, S, value, full, out double frac, running);
		lastCounter = txt;
		bool gauge = L.show == "bar" || L.show == "battery";
		// its colour: low (by what's left, or for heat by how hot) in its low colour, flashing if asked
		uint cc = d.counterColor;
		bool low = L.lowAt > 0 && (L.show == "heat" ? frac * 100 >= 100 - L.lowAt : frac * 100 <= L.lowAt);
		if (low) cc = L.lowColor;
		if (low && L.flash && (Time.Now % 0.6f) < 0.3f) return;
		Color col = Color.FromBytes((int)((cc >> 24) & 255), (int)((cc >> 16) & 255), (int)((cc >> 8) & 255));
		V2 c = centroidOf(d);
		Vector3 pos = go.WorldPosition;
		Rotation rot = go.WorldRotation;
		Vector3 W(P3d p) => pos + rot * Space.FromDraw((float)(p.x - c.x) * partmesh.U, -(float)(p.y - c.y) * partmesh.U, (float)(p.z - d.z) * partmesh.U);
		Vector3 Nw(P3d n) => rot * Space.DirFromDraw((float)n.x, -(float)n.y, (float)n.z).Normal;
		// a line on the face, as wide as `width` (mm): the middle and two strokes beside it, a hair above the face
		void strip(List<MarkPt> l, double width, Color k) {
			for (int q = 0; q + 1 < l.Count; q++) {
				Vector3 a = W(l[q].p), b = W(l[q + 1].p), n = Nw(l[q].n);
				Vector3 dir = b - a;
				if (dir.Length < 1e-7f) continue;
				Vector3 side = Vector3.Cross(n, dir).Normal * (float)(width * Space.MM / 2);
				Vector3 lift = n * (0.08f * Space.MM);
				DebugOverlay.Line(a + lift, b + lift, k, 0, default, false);
				DebugOverlay.Line(a + lift + side * 0.6f, b + lift + side * 0.6f, k, 0, default, false);
				DebugOverlay.Line(a + lift - side * 0.6f, b + lift - side * 0.6f, k, 0, default, false);
			}
		}
		void line(List<P3d> ps, P3d n, double width) {
			var m = new MarkDef { pts = ps, width = width };
			m.n = new List<P3d>(); for (int i = 0; i < ps.Count; i++) m.n.Add(n);
			foreach (var l in markLines(m)) strip(l, width, col);
		}
		// the faces it's on
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var q in d.pts) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
		double xm = (x0 + x1) / 2, ym = (y0 + y1) / 2, zn = d.z + d.thick / 2, zf = d.z - d.thick / 2;
		var faces = new List<(P3d o, P3d n, P3d r, double w, double h)>();
		void add(string f) {
			if (f == "near") faces.Add((new P3d(xm, ym, zn), new P3d(0, 0, 1), new P3d(1, 0, 0), x1 - x0, y1 - y0));
			else if (f == "far") faces.Add((new P3d(xm, ym, zf), new P3d(0, 0, -1), new P3d(-1, 0, 0), x1 - x0, y1 - y0));
			else if (f == "top") faces.Add((new P3d(xm, y0, d.z), new P3d(0, -1, 0), new P3d(1, 0, 0), x1 - x0, d.thick));
			else if (f == "bottom") faces.Add((new P3d(xm, y1, d.z), new P3d(0, 1, 0), new P3d(1, 0, 0), x1 - x0, d.thick));
			else if (f == "back") faces.Add((new P3d(x0, ym, d.z), new P3d(-1, 0, 0), new P3d(0, 0, 1), d.thick, y1 - y0));
			else if (f == "front") faces.Add((new P3d(x1, ym, d.z), new P3d(1, 0, 0), new P3d(0, 0, -1), d.thick, y1 - y0));
		}
		if (L.face == "sides" || string.IsNullOrEmpty(L.face)) { add("near"); add("far"); } else add(L.face);
		foreach (var f in faces) {
			// the way it reads, turned on the face; "up" as the lettering has it (marks.cpp lays glyphs in a y-up frame)
			P3d up0 = FlipY(PCross(FlipY(f.n), FlipY(f.r)));
			double t = L.turn * Math.PI / 180;
			P3d r = PAdd(PMul(f.r, Math.Cos(t)), PMul(up0, Math.Sin(t)));
			P3d up = FlipY(PCross(FlipY(f.n), FlipY(r)));
			double Wd = f.w, H = f.h;
			if (L.turn == 90 || L.turn == 270) (Wd, H) = (H, Wd);
			P3d o = PAdd(f.o, PAdd(PMul(r, L.dx), PMul(up, L.dy)));
			if (L.panel) {   // a backing screen: its outline and a few lines across, a hair above the face and under the digits
				uint pc = L.panelColor;
				Color pcol = Color.FromBytes((int)((pc >> 24) & 255), (int)((pc >> 16) & 255), (int)((pc >> 8) & 255));
				Vector3 nl = Nw(f.n) * (0.04f * Space.MM);
				Vector3 at(double a, double bb) => W(PAdd(o, PAdd(PMul(r, a), PMul(up, bb)))) + nl;
				double pw = Wd * 0.94, ph = H * 0.9;
				for (int i = 0; i <= 8; i++) { double yy = -ph / 2 + ph * i / 8; DebugOverlay.Line(at(-pw / 2, yy), at(pw / 2, yy), pcol, 0, default, false); }
				DebugOverlay.Line(at(-pw / 2, -ph / 2), at(-pw / 2, ph / 2), pcol, 0, default, false);
				DebugOverlay.Line(at(pw / 2, -ph / 2), at(pw / 2, ph / 2), pcol, 0, default, false);
			}
			bool labelled = !string.IsNullOrEmpty(L.label);
			double mainH = labelled ? H * 0.58 : H;   // (the label takes the top part)
			P3d mainO = labelled ? PAdd(o, PMul(up, -H * 0.17)) : o;
			if (labelled) {
				double lh = Math.Min(H * 0.22, L.size > 0 ? L.size * 0.6 : 1e9);
				strokeText(L.label, lh, out double lw);
				if (lw > Wd * 0.85) lh *= Wd * 0.85 / Math.Max(1e-6, lw);
				var m = new MarkDef { text = L.label, size = lh, width = Math.Max(0.2, lh * 0.14) * L.weight, right = r };
				m.pts = new List<P3d> { PAdd(o, PMul(up, H * 0.31)) }; m.n = new List<P3d> { f.n };
				foreach (var l in markLines(m)) strip(l, m.width, col);
			}
			if (gauge) {   // a bar, or a battery: an outline, a nub at its end, cells that empty as it runs down
				bool batt = L.show == "battery";
				double bw = Wd * (batt ? 0.76 : 0.84), bh = Math.Min(mainH * 0.62, bw * (batt ? 0.42 : 0.3));
				if (L.size > 0) bh = Math.Min(bh, L.size);
				double lw = Math.Max(0.25, bh * 0.09) * L.weight;
				P3d bo = PAdd(mainO, PMul(r, batt ? -Wd * 0.03 : 0));
				P3d pt(double a, double bb) => PAdd(bo, PAdd(PMul(r, a), PMul(up, bb)));
				line(new List<P3d> { pt(-bw / 2, -bh / 2), pt(bw / 2, -bh / 2), pt(bw / 2, bh / 2), pt(-bw / 2, bh / 2), pt(-bw / 2, -bh / 2) }, f.n, lw);
				if (batt) {   // the terminal
					double nw = bh * 0.14, nh = bh * 0.42;
					line(new List<P3d> { pt(bw / 2 + lw / 2 + nw / 2, -nh / 2), pt(bw / 2 + lw / 2 + nw / 2, nh / 2) }, f.n, nw);
				}
				double iw = bw - lw * 3, ih = bh - lw * 3;
				if (iw > 0 && ih > 0) {
					if (batt) {
						int n = Math.Max(2, L.barCells), lit = (int)Math.Ceiling(frac * n - 1e-9);
						double gap = lw * 0.8, cw = (iw - gap * (n - 1)) / n;
						if (cw > 0) for (int k = 0; k < lit; k++) { double a = -iw / 2 + k * (cw + gap); line(new List<P3d> { pt(a, 0), pt(a + cw, 0) }, f.n, ih); }
					} else if (frac > 0) line(new List<P3d> { pt(-iw / 2, 0), pt(-iw / 2 + iw * frac, 0) }, f.n, ih);
				}
				continue;
			}
			double h = L.size > 0 ? L.size : mainH * 0.62;
			strokeText(txt, h, out double tw);
			if (L.size <= 0 && tw > Wd * 0.85) h *= Wd * 0.85 / Math.Max(1e-6, tw);
			var md = new MarkDef { text = txt, size = h, width = Math.Max(0.25, h * 0.14) * L.weight, right = r };
			md.pts = new List<P3d> { mainO }; md.n = new List<P3d> { f.n };
			foreach (var l in markLines(md)) strip(l, md.width, col);
		}
	}
}
