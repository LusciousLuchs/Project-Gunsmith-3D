// Rotation rings and move arrows (the original's gizmo.cpp): a part's or joint's own turning axes drawn as coloured
// circles round it (drag along one to turn it about that axis; Ctrl: 15 degree steps), and three coloured arrows out of
// a point (red X, green Y, blue Z; drag one to slide along that axis only). Positions are world (s&box units); `proj`
// puts a world point on the screen in pixels (false: behind the camera). Drawn with lines on top of the view.
using System;
using Sandbox;

namespace PolyGun;


public sealed class Rings {
	public Vector3 c;                                    // the pivot (world)
	public Vector3[] ax = new Vector3[3];                // the axes (world, unit); one with no length isn't shown
	public string[] label = new string[3];
	public float r;                                      // the radius (world), from Fit
	public int hot = -1, axis = -1;                      // the ring under the mouse; the one being dragged
	public Vector2 press, tan;                           // where the drag began; the ring's way round there (pixels per radian)
	public double deg;                                   // how far it's turned since the press (+: the right-hand way)
}

public sealed class Arrows {
	public Vector3 c;
	public Vector3[] ax = new Vector3[3];
	public string[] label = { "X", "Y", "Z" };
	public float len;                                    // the arrows' length (world), from Fit
	public int hot = -1, axis = -1;
	public Vector2 press, dir;                           // where the drag began; the arrow on screen (pixels per world unit)
	public double moved;                                 // world units along the axis since the press
}

public static class Gizmo {
	// a point on the screen, false when it's behind the camera (s&box allows no delegate types of our own, so a Func)
	public static bool P(Func<Vector3, Vector2?> ts, Vector3 w, out Vector2 s) { var r = ts(w); s = r ?? default; return r.HasValue; }
	public static readonly Color[] COL = { Color.FromBytes(235, 80, 80), Color.FromBytes(100, 210, 110), Color.FromBytes(80, 140, 245) };
	public static readonly Color HOT = Color.FromBytes(255, 225, 90);
	const int SEG = 72;

	static float Dot2(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
	static void Basis(Vector3 a, out Vector3 u, out Vector3 v) {   // two directions across the axis
		var t = MathF.Abs(a.z) < 0.9f ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
		u = Vector3.Cross(a, t).Normal;
		v = Vector3.Cross(a, u);
	}
	static bool Has(Vector3 a) => a.Length > 0.5f;
	static float SegDist(Vector2 p, Vector2 a, Vector2 b) {
		var ab = b - a;
		float l2 = Dot2(ab, ab);
		float t = l2 > 0 ? Math.Clamp(Dot2(p - a, ab) / l2, 0f, 1f) : 0;
		return (p - (a + ab * t)).Length;
	}

	// ---------------------------------------------------------------- rings
	public static Vector3 RingPt(Rings g, int k, int i) {
		Basis(g.ax[k], out var u, out var v);
		float t = 2 * MathF.PI * i / SEG;
		return g.c + u * (g.r * MathF.Cos(t)) + v * (g.r * MathF.Sin(t));
	}
	// a radius about `px` pixels on screen
	public static void Fit(Rings g, Func<Vector3, Vector2?> ts, float px = 70) {
		if (!P(ts, g.c, out var c)) { g.r = 1; return; }
		float best = 0;
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k])) continue;
			Basis(g.ax[k], out var u, out var v);
			foreach (var d in new[] { u, v }) if (P(ts, g.c + d, out var s)) best = MathF.Max(best, (s - c).Length);
		}
		g.r = best > 1e-4f ? px / best : 1;
	}
	// the ring under the mouse (within 7 px), or -1. (C#: a ring seen edge on is a line through the middle that ends on
	// the others; where they meet, the ring that shows round wins, else the side view's blue ring couldn't be taken at
	// its left and right or its top and bottom)
	public static int Pick(Rings g, Func<Vector3, Vector2?> ts, Vector2 m) {
		int best = -1; float bd = 7, bscore = 1e9f;
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k])) continue;
			float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f, dk = 1e9f;
			bool okP = P(ts, RingPt(g, k, 0), out var prev);
			for (int i = 1; i <= SEG; i++) {
				bool ok = P(ts, RingPt(g, k, i), out var s);
				if (ok) { x0 = MathF.Min(x0, s.x); x1 = MathF.Max(x1, s.x); y0 = MathF.Min(y0, s.y); y1 = MathF.Max(y1, s.y); }
				if (ok && okP) dk = MathF.Min(dk, SegDist(m, prev, s));
				prev = s; okP = ok;
			}
			// how wide it shows across its narrowest way (an edge-on ring: a few pixels)
			float c0x = (x0 + x1) / 2, c0y = (y0 + y1) / 2, narrow = 1e9f;
			for (int i = 0; i < SEG / 2; i++) {
				P(ts, RingPt(g, k, i), out var a); P(ts, RingPt(g, k, i + SEG / 2), out var b);
				narrow = MathF.Min(narrow, (a - b).Length);
			}
			float score = dk + (narrow < 12 ? 5 : 0);
			if (dk < bd && score < bscore) { bscore = score; best = k; }
		}
		return best;
	}
	public static void Begin(Rings g, int axis, Func<Vector3, Vector2?> ts, Vector2 m) {
		g.axis = axis; g.press = m; g.deg = 0;
		int bi = 0; float bd = 1e9f;   // the point on the ring nearest the mouse, and which way round the ring goes there on the screen
		for (int i = 0; i < SEG; i++) if (P(ts, RingPt(g, axis, i), out var s) && (s - m).Length < bd) { bd = (s - m).Length; bi = i; }
		var p = RingPt(g, axis, bi);
		var t = Vector3.Cross(g.ax[axis], p - g.c);   // the right-hand way round, a radius long
		P(ts, p, out var a); P(ts, p + t * 0.05f, out var b);
		g.tan = (b - a) * (1 / 0.05f);
	}
	// degrees since the press
	public static double Drag(Rings g, Vector2 m, bool snap) {
		var d = m - g.press;
		float l = g.tan.Length;
		double rad = l < 15 ? d.x * 0.01 : Dot2(d, g.tan * (1 / l)) / MathF.Max(l, 40f);   // (seen edge on there: across the screen turns it)
		double deg = rad * 180 / Math.PI;
		if (snap) deg = Math.Round(deg / 15) * 15;
		g.deg = deg;
		return deg;
	}
	// the near half bright, the far half faint; how far while turning
	public static void Draw(Rings g, Func<Vector3, Vector2?> ts, Vector3 eye, DebugOverlaySystem o) {
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k])) continue;
			bool hot = g.axis == k || (g.axis < 0 && g.hot == k);
			if (g.axis >= 0 && g.axis != k) continue;   // (only the one being turned)
			var c = hot ? HOT : COL[k];
			var pprev = RingPt(g, k, 0);
			for (int i = 1; i <= SEG; i++) {
				var p = RingPt(g, k, i);
				var mid = (p + pprev) * 0.5f;
				bool near = Vector3.Dot(mid - g.c, eye - g.c) >= -1e-6f;
				var col = near ? c : c.WithAlpha(hot ? 0.45f : 0.22f);
				o.Line(pprev, p, col, 0, default, true);
				if (hot && near) o.Line(g.c + (pprev - g.c) * 1.02f, g.c + (p - g.c) * 1.02f, col, 0, default, true);   // (thicker)
				pprev = p;
			}
		}
		if (!P(ts, g.c, out var s)) return;
		if (g.axis >= 0) o.ScreenText(s + new Vector2(14, -26), $"{g.label[g.axis]}{(g.deg >= 0 ? "+" : "")}{g.deg:0}°", 14, TextFlag.Left | TextFlag.Top, COL[g.axis]);
		else if (g.hot >= 0 && g.label[g.hot] != null) o.ScreenText(s + new Vector2(14, -26), g.label[g.hot], 13, TextFlag.Left | TextFlag.Top, COL[g.hot]);
	}
	// which way a value turns things: +1 if raising it by one moves `probe` the right-hand way about `axis` round `c`
	public static double Sign(Func<double, Vector3> probe, Vector3 c, Vector3 axis) {
		Vector3 p0 = probe(0), p1 = probe(1);
		var want = Vector3.Cross(axis, p0 - c);
		return Vector3.Dot(p1 - p0, want) >= 0 ? 1 : -1;
	}

	// ---------------------------------------------------------------- arrows
	static Vector3 Tip(Arrows g, int k) => g.c + g.ax[k] * g.len;
	public static void Fit(Arrows g, Func<Vector3, Vector2?> ts, float px = 64) {
		if (!P(ts, g.c, out var c)) { g.len = 1; return; }
		float best = 0;   // pixels per world unit, from the axis that shows longest (an arrow pointing at you stays short)
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k])) continue;
			Basis(g.ax[k], out var u, out var v);
			foreach (var d in new[] { g.ax[k], u, v }) if (P(ts, g.c + d, out var s)) best = MathF.Max(best, (s - c).Length);
		}
		g.len = best > 1e-4f ? px / best : 1;
	}
	// the arrow under the mouse (within 8 px), or -1
	public static int Pick(Arrows g, Func<Vector3, Vector2?> ts, Vector2 m) {
		int best = -1; float bd = 8;
		if (!P(ts, g.c, out var c)) return -1;
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k]) || !P(ts, Tip(g, k), out var t) || (t - c).Length < 6) continue;   // (end on: can't be grabbed)
			var a = c + (t - c) * 0.18f;                                                        // (not right at the point)
			float d = SegDist(m, a, t);
			if (d < bd) { bd = d; best = k; }
		}
		return best;
	}
	public static void Begin(Arrows g, int axis, Func<Vector3, Vector2?> ts, Vector2 m) {
		g.axis = axis; g.press = m; g.moved = 0;
		P(ts, g.c, out var a); P(ts, g.c + g.ax[axis] * g.len, out var b);
		g.dir = (b - a) * (1 / g.len);
	}
	// world units along the axis since the press
	public static double Drag(Arrows g, Vector2 m) {
		float l2 = Dot2(g.dir, g.dir);
		double d = l2 > 1e-6f ? Dot2(m - g.press, g.dir) / l2 : 0;
		g.moved = d;
		return d;
	}
	// shafts and cone heads; the distance while dragging (in `unit`, `perUnit` of them a world unit)
	public static void Draw(Arrows g, Func<Vector3, Vector2?> ts, DebugOverlaySystem o, string unit, double perUnit) {
		if (!P(ts, g.c, out var c)) return;
		for (int k = 0; k < 3; k++) {
			if (!Has(g.ax[k]) || !P(ts, Tip(g, k), out var t) || (t - c).Length < 6) continue;
			bool hot = g.axis == k || (g.axis < 0 && g.hot == k);
			var col = hot ? HOT : COL[k];
			if (g.axis >= 0 && g.axis != k) col = col.WithAlpha(0.27f);   // (the others fade while one is dragged)
			var a = g.ax[k];
			float head = g.len * 0.22f;
			var tip = Tip(g, k);
			var b = tip - a * head;
			o.Line(g.c + a * (g.len * 0.08f), b, col, 0, default, true);
			Basis(a, out var u, out var v);
			const int N = 8;
			for (int i = 0; i < N; i++) {
				float t0 = i * 2 * MathF.PI / N, t1 = (i + 1) * 2 * MathF.PI / N;
				var p0 = b + (u * MathF.Cos(t0) + v * MathF.Sin(t0)) * (head * 0.42f);
				var p1 = b + (u * MathF.Cos(t1) + v * MathF.Sin(t1)) * (head * 0.42f);
				o.Line(p0, tip, col, 0, default, true);
				o.Line(p0, p1, col, 0, default, true);
			}
			if (hot) o.Line(g.c + (u * 0.01f) * g.len + a * (g.len * 0.08f), b + u * (0.01f * g.len), col, 0, default, true);   // (thicker)
		}
		if (g.axis >= 0) {
			double v = g.moved * perUnit;
			o.ScreenText(c + new Vector2(14, 10), $"{g.label[g.axis]} {(v >= 0 ? "+" : "")}{v:0.0} {unit}", 14, TextFlag.Left | TextFlag.Top, COL[g.axis]);
		} else if (g.hot >= 0) o.ScreenText(c + new Vector2(14, 10), g.label[g.hot] + ": drag along it", 13, TextFlag.Left | TextFlag.Top, COL[g.hot]);
	}
}
