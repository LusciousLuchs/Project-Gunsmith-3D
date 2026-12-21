// PolyGun (s&box port) - the test bench's view work (app/input.cpp, bench.cpp, toolbar.cpp, fitbench.cpp,
// panel_test.cpp traceWindow): Wiggle (the bench empty, nothing fires), the keys the bench adds (N a new magazine,
// T top up, K the slide catch, J the selector), a bolt worked by its handle in one drag, the fitting bench (placing
// attachments on rails and points, picking fitted ones, its overlay), the attachments, bolt handles and an energy
// weapon's shots drawn, and the travel graph.
using Sandbox;
using P = PolyGun.partmesh;

namespace PolyGun;

public sealed partial class Workshop {
	public FitBench fitBench = new();
	public AttachView attachView;
	public BoltHandles boltHandles;
	public bool showTrace;              // the travel graph (the original's Statistics: Engineering)
	sim.Body handleBody;                // a bolt worked by its handle (dragKind 20)
	sim.Body handleHover;
	bool rightWas;

	// ---------------------------------------------------------------- the top bar's Wiggle, Test bench and Attachments
	public void WigglePressed() {
		var d = doc.design;
		if (d.attach.on) {   // the attachment designer: Wiggle, or back to building
			if (mode == Mode.Build) { bench.wiggle = true; SetMode(Mode.Test); Toast("Wiggle: drag its parts to see how they move on their pins, slots and springs (a folding bipod, a flip-up sight)."); }
			else SetMode(Mode.Build);
			return;
		}
		if (mode == Mode.Build) { bench.wiggle = true; SetMode(Mode.Test); Toast("Wiggle: drag any part to see how it moves as its joints allow. It's empty and doesn't fire here."); }
		else if (bench.wiggle && mode == Mode.Test) SetMode(Mode.Build);
		else { if (mode == Mode.Pose) SetMode(Mode.Test); LeaveFitting(); bench.wiggle = true; Restart(); }   // (from the Test bench: built again, empty)
	}
	public void TestBenchPressed() {
		if (mode == Mode.Build) { bench.wiggle = false; SetMode(Mode.Test); }
		else if (bench.wiggle) { bench.wiggle = false; if (mode == Mode.Test) Restart(); else SetMode(Mode.Test); }   // (from Wiggle: built again, loaded)
		else SetMode(Mode.Test);
	}
	public void FittingPressed() {
		if (bench.fitting) { LeaveFitting(); bench.running = true; return; }
		if (doc.design.attach.on) return;
		if (mode != Mode.Test) SetMode(Mode.Test);
		if (mode != Mode.Test) return;
		bench.wiggle = false;
		Restart();
		EnterFitting();
	}
	public void EnterFitting() { bench.fitting = true; bench.running = false; fitBench.Refit(doc.design, bench.fitItems); }
	public void LeaveFitting() { bench.fitting = false; fitBench.Leave(); }

	// ---------------------------------------------------------------- keys (each frame in Test, before the bench's own)
	public void BenchFrame(bool typing) {
		bool kb = !typing;
		bench.SlideCatch(kb && Input.Keyboard.Down("k"), kb && Input.Keyboard.Pressed("k"));
		bench.Selector(doc.design, kb && Input.Keyboard.Down("j"), kb && Input.Keyboard.Pressed("j"));
		if (held[1] && !rightWas && !string.IsNullOrEmpty(fitBench.pick)) fitBench.pick = "";   // (right-click stops placing)
		rightWas = held[1];
		FitHover();
	}
	// presses in Test mode (Keys): true when they're the bench's alone (Wiggle, the fitting bench)
	public bool BenchKeys() {
		if (bench.fitting) {
			if (Input.Keyboard.Pressed("escape")) fitBench.pick = "";
			return true;
		}
		if (bench.wiggle) {   // wiggling: only start over or pause
			if (Input.Keyboard.Pressed("backspace")) Restart();
			if (Input.Keyboard.Pressed("p")) bench.running = !bench.running;
			if (Input.Keyboard.Pressed("r") || Input.Keyboard.Pressed("b") || Input.Keyboard.Pressed("l") || Input.Keyboard.Pressed("n"))
				Toast("Wiggle is only for moving parts: the Test bench loads and fires it.");
			return true;
		}
		if (Input.Keyboard.Pressed("n")) bench.SpareMag(doc.design);
		if (Input.Keyboard.Pressed("t")) bench.TopUp();
		return false;
	}

	// ---------------------------------------------------------------- the mouse in Test mode
	// a press: the fitting bench takes it, else a bolt handle (they stick out in front of everything). True when taken
	public bool BenchPressed(Ray ray) {
		if (bench.fitting) { FitPressed(); dragKind = 0; return true; }
		var h = BoltHandleUnderMouse();
		if (h == null) return false;
		handleBody = h;
		bench.running = true;
		dragKind = 20;
		BoltHandleDrag();
		return true;
	}
	sim.Body BoltHandleUnderMouse() {
		if (view == null || bench.S == null) return null;
		var m = Mouse.Position;
		foreach (var rb in view.list) {
			if (rb.sb == null || rb.sb.@fixed || !BoltHandles.Find(doc.design, rb, out var h)) continue;
			if (!Project(Space.FromDraw(h.at.x, h.at.y, h.at.z), out var a) || !Project(Space.FromDraw(h.tip.x, h.tip.y, h.tip.z), out var b)) continue;
			var ab = b - a;
			float l2 = ab.x * ab.x + ab.y * ab.y;
			float t = l2 > 1e-6f ? Math.Clamp(((m.x - a.x) * ab.x + (m.y - a.y) * ab.y) / l2, 0, 1) : 0;
			float d = (m - (a + ab * t)).Length;
			if ((m - b).Length < 16 || (d < 8 && (m - a).Length > 12)) return rb.sb;
		}
		return null;
	}
	// dragKind 20: working a bolt by its handle: the mouse ray meets the cylinder its knob sweeps round the bore
	public void BoltHandleDrag() {
		var S = bench.S;
		var b = handleBody;
		bool ok = false;
		if (S != null && b != null && RayAt(Mouse.Position, out var ray))
			foreach (var rb in view.list) {
				if (rb.sb != b || !BoltHandles.Find(doc.design, rb, out var h)) continue;
				var (o, d) = DrawRay(ray);
				BoltHandles.Target(h, o, d, out double roll, out V2 ax);
				while (roll - b.roll > Math.PI) roll -= 2 * Math.PI;   // the nearest way round
				while (roll - b.roll < -Math.PI) roll += 2 * Math.PI;
				S.rollHand.on = true; S.rollHand.b = b; S.rollHand.t = roll;
				S.rollHand.arm = h.radius / P.U / 1000;
				S.hand.on = true; S.hand.b = b; S.hand.l = new V2(h.localMM / 1000, 0); S.hand.t = new V2(ax.x / 1000, ax.y / 1000);
				ok = true;
			}
		if (!ok) BoltHandleLetGo();
	}
	public void BoltHandleLetGo() {
		if (bench.S != null) { bench.S.hand.on = false; bench.S.rollHand.on = false; }
		handleBody = null;
		if (dragKind == 20) dragKind = 0;
	}

	// ---------------------------------------------------------------- the fitting bench's mouse (fitInput)
	Vector2 Scr(fit.P3 p) { Project(Space.FromDesign(p.x, p.y, p.z), out var s); return s; }
	static fit.P3 Along(fit.Site s, double v) => new fit.P3(s.at.x + s.along.x * v, s.at.y + s.along.y * v, s.at.z + s.along.z * v);
	void FitHover() {
		var F = fitBench;
		F.hoverOn = false;
		if (!bench.fitting || string.IsNullOrEmpty(F.pick)) return;
		var m = Mouse.Position;
		var ss = fit.sites(doc.design, bench.fitItems);
		int best = -1; double bestAlong = 0; float bd = 40;
		for (int i = 0; i < ss.Count; i++) {
			var s = ss[i];
			if (s.rail) {
				foreach (double v in s.slots) {
					float d = (Scr(Along(s, v)) - m).Length;
					if (d < bd) { bd = d; best = i; bestAlong = v; }
				}
			} else {
				float d = (Scr(s.at) - m).Length;
				if (d < bd) { bd = d; best = i; bestAlong = 0; }
			}
		}
		if (best < 0) return;
		F.hoverOn = true; F.hoverSite = best; F.hoverAlong = bestAlong;
		F.hoverWhy = fit.check(doc.design, bench.fitItems, F.pickD, ss[best], bestAlong) ?? "";
	}
	public void FitPressed() {
		var F = fitBench;
		if (!string.IsNullOrEmpty(F.pick)) {
			FitHover();
			if (!F.hoverOn) return;
			string msg = F.Place(doc.design, bench.fitItems, Shift, out bool mag);
			if (mag) Restart();
			if (msg != null) Toast(msg);
			return;
		}
		int best = -1; float bd = 30;   // a fitted one, by where it's mounted
		var m = Mouse.Position;
		for (int k = 0; k < bench.fitItems.Count; k++) {
			float d = (Scr(bench.fitItems[k].xf.O) - m).Length;
			if (d < bd) { bd = d; best = k; }
		}
		F.sel = best;
	}
	void FitOverlay() {
		var F = fitBench;
		var items = bench.fitItems;
		var ss = fit.sites(doc.design, items);
		bool placing = !string.IsNullOrEmpty(F.pick);
		foreach (var s in ss) {   // every place to mount things; when placing, the ones that take it stand out
			bool ok = !placing || (s.rail ? F.pickD.attach.mount == "Picatinny" : fit.kindsMatch(F.pickD.attach.mount, s.type));
			Color c = ok ? Color.FromBytes(120, 220, 255, 230) : Color.FromBytes(120, 130, 140, 110);
			if (s.rail) {
				SThick(Scr(s.at), Scr(Along(s, s.length)), c, ok ? 3 : 1.5f);
				foreach (double v in s.slots) SSquare(Scr(Along(s, v)), ok ? 5 : 3, c, true);
			} else {
				var p = Scr(s.at);
				SDiamond(p, 6, c, false);
				SText(p + new Vector2(9, -18), s.type, 12, c);
			}
		}
		for (int k = 0; k < items.Count; k++) {   // the fitted ones: their names where they're mounted
			var p = Scr(items[k].xf.O);
			Color c = k == F.sel ? Color.FromBytes(255, 190, 70) : Color.FromBytes(230, 233, 238, 200);
			SSquare(p, k == F.sel ? 10 : 7, c, true);
			SText(p + new Vector2(8, 6), items[k].att.name, 12, c);
		}
		if (placing) {
			var m = Mouse.Position;
			if (F.hoverOn && F.hoverSite >= 0 && F.hoverSite < ss.Count) {
				var s = ss[F.hoverSite];
				var q = s.rail ? Along(s, F.hoverAlong) : s.at;
				bool ok = string.IsNullOrEmpty(F.hoverWhy);
				Color c = ok ? Color.FromBytes(110, 230, 140) : Color.FromBytes(255, 100, 80);
				SCircle(Scr(q), 9, c);
				SText(m + new Vector2(16, 10), ok ? "Click to fit the " + F.pickD.name + " here" : F.hoverWhy, 13, c);
			} else SText(m + new Vector2(16, 10), "Placing the " + F.pickD.name + ": point at a rail's slot or a matching point (right-click to stop)", 13, Color.FromBytes(230, 233, 238, 220));
		}
	}

	// ---------------------------------------------------------------- drawing (after the gun, every frame)
	public void BenchDraw() {
		bench.rel.Poll(Toast);
		if (view == null) return;
		attachView ??= new AttachView(view.Root);
		boltHandles ??= new BoltHandles(view.Root);
		var d = doc.design;
		bool test = mode == Mode.Test && bench.S != null;
		// for the next frame's gun: an extended magazine stands in for the gun's own; an energy weapon's battery out in a swap
		view.batteryU = test && d.energy.on ? bench.energy.BatteryOut(d, out _) : 0;
		var items = bench.fitItems;
		view.magSwapped = test && items.Count > 0 ? t => { foreach (var it in items) if (FitBench.SwappedMagPart(d, it) == t) return true; return false; } : null;
		if (mode == Mode.Test && dragKind == 0) handleHover = BoltHandleUnderMouse();
		else if (mode != Mode.Test) handleHover = null;
		boltHandles.Update(d, view.list, mode == Mode.Build, r => r.sb != null && (r.sb == handleBody || r.sb == handleHover));
		attachView.Update(d, bench.S, mode == Mode.Test ? items : new List<fit.Item>(), view.list, fitBench, bench.fitting && mode == Mode.Test);
		if (Cam != null || projectOverride != null) AttachDraw();   // (Workshop.Attach.cs: an attachment's handles and reticle, in Build)
		if (!test) return;
		if (d.energy.on) bench.energy.Draw(d, DebugOverlay);
		if (bench.fitting) FitOverlay();
		if (showTrace) TraceGraph();
	}

	// the travel graph (traceWindow): each main moving part's travel over the last moments, bottom right
	void TraceGraph() {
		var tr = bench.trace;
		if (tr.Count < 2 || bench.S == null) return;
		float W = Screen.Width, H = Screen.Height;
		var p0 = new Vector2(W - 400, H - 236);
		var sz = new Vector2(362, 92);
		double t0 = tr[0].t, t1 = tr[^1].t;
		float mn = -1, mx = 1;
		foreach (var r in tr) foreach (float v in r.row) { mn = MathF.Min(mn, v); mx = MathF.Max(mx, v); }
		float X(double t) => p0.x + (float)((t - t0) / Math.Max(1e-9, t1 - t0)) * sz.x;
		float Y(float v) => p0.y + sz.y - (v - mn) / (mx - mn) * sz.y;
		var bg = Color.FromBytes(15, 18, 26, 235);
		for (float y = -26; y <= sz.y + 26; y += 1.5f) SLine(new Vector2(p0.x - 14, p0.y + y), new Vector2(p0.x + sz.x + 14, p0.y + y), bg);
		SText(p0 + new Vector2(0, -24), sprintf("Travel (mm), last %.0f ms", (t1 - t0) * 1000), 13, Color.FromBytes(220, 224, 232));
		SLine(new Vector2(p0.x, Y(0)), new Vector2(p0.x + sz.x, Y(0)), Color.FromBytes(255, 255, 255, 50));
		var movable = new List<sim.Body>();
		foreach (var b in bench.S.bodies) if (Bench.MainPart(b)) movable.Add(b);
		float lx = p0.x;
		for (int k = 0; k < movable.Count; k++) {
			Color c = Models.Hex(movable[k].d.color, Color.White);
			Vector2? prev = null;
			foreach (var r in tr) {
				if (k >= r.row.Count) continue;
				var q = new Vector2(X(r.t), Y(r.row[k]));
				if (prev is Vector2 pv) SThick(pv, q, c, 2);
				prev = q;
			}
			SText(new Vector2(lx, p0.y + sz.y + 6), movable[k].d.name, 12, c);
			lx += 10 + 7 * movable[k].d.name.Length;
		}
		SText(new Vector2(p0.x + sz.x - 44, p0.y + sz.y - 18), sprintf("%.0f", mn), 12, Color.FromBytes(180, 190, 210));
	}
}
