// The manufacturing minigames at the shop's machines (minigame.cpp): walk up to a milling machine, lathe, welding
// table, brake press or furnace with a copy on your workbench that needs it and press E (or F): you do that step
// yourself instead of waiting for the hours or paying someone. Each is played at the machine in 3D, in the machine's
// own frame (x out of its front, y up, z along it, metres from the floor in front of it, as the original), and the
// quality you get is the step's score: core doStep marks the step done on the build (or scraps the part under 15%).
//   mill / print: trace the part's outline with the cutter (coverage, less time off the line)
//   turn: take the bar down to the drawing's profile (too deep spoils it)
//   weld: run the arc along the seam at the right speed (heat per bit of seam), without spatter
//   fold: press each bend past its angle so that it springs back to it
//   heat: hold the steel in the band long enough, then quench it
// The machine's own model is whatever the map's maker put there; the work pieces and tools are drawn here with plain
// shapes, as the original drew them.
using Sandbox;
using Sandbox.UI;
using static PolyGun.career;
using static PolyGun.CareerFiles;

namespace PolyGun;

public sealed class Minigame {
	public struct MV {   // a point on the machine's table: local (x, z) metres (raylib's Vector2 in the original)
		public float x, y;
		public MV(float x, float y) { this.x = x; this.y = y; }
		public static MV operator +(MV a, MV b) => new(a.x + b.x, a.y + b.y);
		public static MV operator -(MV a, MV b) => new(a.x - b.x, a.y - b.y);
		public static MV operator *(MV a, float k) => new(a.x * k, a.y * k);
		public float Len => MathF.Sqrt(x * x + y * y);
		public static float Dist(MV a, MV b) => (a - b).Len;
		public static float Dot(MV a, MV b) => a.x * b.x + a.y * b.y;
		public static MV Lerp(MV a, MV b, float u) => new(a.x + (b.x - a.x) * u, a.y + (b.y - a.y) * u);
	}
	// what the hands do this frame
	public struct Hands {
		public bool esc, accept, held, quench;
		public Func<float, MV?> mouseOn;   // the mouse on a level plane at this local height (null: off it)
	}

	public bool on;
	public string kind = "", gun = "", part = "", station = "";
	public int build = -1;
	public float t, limit = 60;
	public double score;
	// the bot (the checks and measuring): plays it, perfectly or with an error
	public float botFor, botErr; public bool botToEnd;
	List<V2> shape = new();
	int parts = 1;
	uint seed = 1;
	// mill / print
	public readonly List<MV> path = new();
	public readonly List<bool> hit = new();
	public MV tool = new(0.25f, 0);
	public float plateY = 1.035f, cutTime, offTime;
	MV plateLo, plateHi;
	readonly List<(MV p, bool off)> trail = new();
	// turn
	public float[] cur = Array.Empty<float>(), tgt = Array.Empty<float>();
	public float tz = 0.4f, tr = 0.05f, spin;
	// weld
	public float[] heat = Array.Empty<float>(), lastHot = Array.Empty<float>();
	public MV torch = new(0.2f, 0), torchWas = new(0.2f, 0);
	public float vS, spatter; public bool arc;
	// fold
	public int bend, bends = 1;
	public float[] targets = { 90, 90, 90 }, spring = { 6, 6, 6 }, results = { 0, 0, 0 };
	public float angle, ramU; bool pressed; public int presses;
	public float showFor;
	// heat
	public float T = 20, E, soak, over, quenchT = -1, quenchAnim;
	// where: the machine's place on the floor (world inches), its front and its right along the floor
	Vector3 baseW, F = new(1, 0, 0), Rt = new(0, -1, 0);
	public StepResult last;   // (the step's result, once finished)

	public const float MILL_TOL = 0.007f;
	public const int TURN_N = 60;
	public const float TURN_Z0 = -0.27f, TURN_Z1 = 0.33f, TURN_Y = 1.12f, STOCK_R = 0.038f;
	public const int WELD_N = 64;
	public const float WELD_X = 0.03f, WELD_Z0 = -0.32f, WELD_Z1 = 0.32f, WELD_Y = 0.886f, WELD_V = 0.045f;
	public const float BAND_LO = 815, BAND_HI = 865, SOAK = 5, OVERHEAT = 905;
	const float IPM = 39.3700787f;   // inches a metre

	static uint hashOf(string s) { uint h = 2166136261u; foreach (char c in s) h = (h ^ (byte)c) * 16777619u; return h; }
	static float frand(ref uint s) { s = s * 1664525u + 1013904223u; return (s >> 8) / 16777216.0f; }

	// ---------------------------------------------------------------- the machine's frame
	public Vector3 L(float x, float y, float z) => baseW + (F * x + new Vector3(0, 0, 1) * y + Rt * z) * IPM;
	Vector3 W(Vector3 v) => F * v.x + new Vector3(0, 0, 1) * v.y + Rt * v.z;
	// a box in the machine's frame: its middle, its size along its own axes (x, y up, z), those axes (local)
	void LBox(ShopShapes sh, Vector3 c, Vector3 size, Vector3 ax, Vector3 ay, Color col) =>
		sh.Box(L(c.x, c.y, c.z), new Vector3(size.x, size.z, size.y) * IPM, W(ax), W(ay), col);
	void LBox(ShopShapes sh, Vector3 c, Vector3 size, Color col) => LBox(sh, c, size, new Vector3(1, 0, 0), new Vector3(0, 1, 0), col);
	// a world ray (inches) as the mouse on a level plane at local height y
	public MV? RayOn(Vector3 pos, Vector3 dir, float y) {
		var o = (pos - baseW) / IPM;
		var Z = new Vector3(0, 0, 1);
		float ox = Vector3.Dot(o, F), oy = Vector3.Dot(o, Z), oz = Vector3.Dot(o, Rt);
		float dx = Vector3.Dot(dir, F), dy = Vector3.Dot(dir, Z), dz = Vector3.Dot(dir, Rt);
		if (MathF.Abs(dy) < 1e-5f) return null;
		float k = (y - oy) / dy;
		if (k <= 0) return null;
		return new MV(ox + dx * k, oz + dz * k);
	}
	static MV toward(MV from, MV to, float most) {
		var d = to - from;
		float l = d.Len;
		return l <= most || l < 1e-9f ? to : from + d * (most / l);
	}
	static float segDist(MV p, MV a, MV b) {
		var ab = b - a;
		float l2 = MV.Dot(ab, ab);
		float u = l2 < 1e-12f ? 0 : clamp(MV.Dot(p - a, ab) / l2, 0.0f, 1.0f);
		return MV.Dist(p, a + ab * u);
	}
	float pathDist(MV p) {
		float best = 1e9f;
		for (int i = 0; i < path.Count; i++) best = MathF.Min(best, segDist(p, path[i], path[(i + 1) % path.Count]));
		return best;
	}
	void segBox(ShopShapes sh, MV a, MV b, float y, float w, float h, Color c) {
		var d = b - a;
		float len = d.Len;
		if (len < 1e-5f) return;
		var m = (a + b) * 0.5f;
		LBox(sh, new Vector3(m.x, y, m.y), new Vector3(len + w * 0.5f, h, w), new Vector3(d.x / len, 0, d.y / len), new Vector3(0, 1, 0), c);
	}
	static Color C(int r, int g, int b) => Color.FromBytes(r, g, b);
	static Color glowOf(float T) {   // steel's colour as it heats
		if (T < 450) return C(110, 112, 118);
		float u = clamp((T - 450) / 650, 0.0f, 1.0f);
		return C((int)(byte)(110 + 145 * MathF.Min(1.0f, u * 1.6f)), (int)(byte)(50 + 190 * u * u), (int)(byte)(30 + 120 * MathF.Max(0.0f, u - 0.7f) * 3));
	}

	// ---------------------------------------------------------------- setting each one up
	void setupMill() {
		var s = shape;
		if (s.Count < 3) s = new List<V2> { new(-60, -15), new(60, -15), new(60, 15), new(-60, 15) };
		double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
		foreach (var p in s) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		double w = Math.Max(1.0, x1 - x0), h = Math.Max(1.0, y1 - y0), cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
		float k = (float)Math.Min(0.74 / w, 0.26 / h);   // metres per mm: the part fills the table (it's a job, not to scale)
		var raw = new List<MV>();
		foreach (var p in s) raw.Add(new MV(0.25f - (float)(p.y - cy) * k, -(float)(p.x - cx) * k));
		double per = 0;
		for (int i = 0; i < raw.Count; i++) per += MV.Dist(raw[i], raw[(i + 1) % raw.Count]);
		int n = clamp((int)(per / 0.012), 40, 200);
		path.Clear();
		double step = per / n, along;
		int seg = 0; double segAt = 0;
		for (int i = 0; i < n; i++) {
			along = i * step;
			while (seg < raw.Count) {
				double l = MV.Dist(raw[seg], raw[(seg + 1) % raw.Count]);
				if (along <= segAt + l || seg + 1 == raw.Count) {
					float u = l < 1e-9 ? 0 : (float)clamp((along - segAt) / l, 0.0, 1.0);
					path.Add(MV.Lerp(raw[seg], raw[(seg + 1) % raw.Count], u));
					break;
				}
				segAt += l; seg++;
			}
		}
		hit.Clear(); foreach (var _ in path) hit.Add(false);
		plateLo = new MV(1e9f, 1e9f); plateHi = new MV(-1e9f, -1e9f);
		foreach (var p in path) { plateLo = new MV(MathF.Min(plateLo.x, p.x), MathF.Min(plateLo.y, p.y)); plateHi = new MV(MathF.Max(plateHi.x, p.x), MathF.Max(plateHi.y, p.y)); }
		plateLo = plateLo - new MV(0.025f, 0.025f); plateHi = plateHi + new MV(0.025f, 0.025f);
		tool = new MV(plateHi.x + 0.03f, 0);
		limit = 60;
	}
	void setupTurn() {
		cur = Enumerable.Repeat(STOCK_R, TURN_N).ToArray();
		tgt = Enumerable.Repeat(0.02f, TURN_N).ToArray();
		var s = shape;
		var r = new float[TURN_N];
		bool ok = s.Count >= 3;
		if (ok) {
			double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
			foreach (var p in s) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
			bool alongX = x1 - x0 >= y1 - y0;
			double a0 = alongX ? x0 : y0, a1 = alongX ? x1 : y1;
			for (int i = 0; i < TURN_N; i++) {
				double at = a0 + (a1 - a0) * (i + 0.5) / TURN_N, lo = 1e9, hi = -1e9;
				for (int k = 0; k < s.Count; k++) {
					V2 p = s[k], q = s[(k + 1) % s.Count];
					double pa = alongX ? p.x : p.y, qa = alongX ? q.x : q.y, pb = alongX ? p.y : p.x, qb = alongX ? q.y : q.x;
					if ((pa <= at) != (qa <= at)) { double b = pb + (qb - pb) * (at - pa) / (qa - pa); lo = Math.Min(lo, b); hi = Math.Max(hi, b); }
				}
				r[i] = hi > lo ? (float)(hi - lo) / 2 : 0;
			}
			float mx = r.Max(), mn = 1e9f;
			foreach (float v in r) if (v > 0) mn = MathF.Min(mn, v);
			ok = mx > 0 && (mx - mn) / mx > 0.15f;
			if (ok) for (int i = 0; i < TURN_N; i++) tgt[i] = 0.009f + 0.024f * MathF.Max(0.0f, r[i]) / mx;
		}
		if (!ok)   // a plain bar: the usual barrel blank's job, a thick end, a step, a taper to the muzzle
			for (int i = 0; i < TURN_N; i++) {
				float u = (i + 0.5f) / TURN_N;
				tgt[i] = u < 0.3f ? 0.031f : u < 0.36f ? 0.031f - (u - 0.3f) / 0.06f * 0.009f : 0.022f - (u - 0.36f) / 0.64f * 0.006f;
			}
		tz = TURN_Z1 + 0.04f; tr = 0.055f;
		limit = 60;
	}
	void setupWeld() {
		heat = new float[WELD_N]; lastHot = Enumerable.Repeat(-99f, WELD_N).ToArray();
		torch = torchWas = new MV(WELD_X + 0.12f, WELD_Z1 + 0.04f);
		limit = 45;
	}
	void setupFold() {
		bends = clamp(parts, 1, 3);
		float[] choice = { 90, 60, 120, 45, 105 };
		uint s = seed;
		for (int i = 0; i < 3; i++) { targets[i] = choice[(int)(frand(ref s) * 5) % 5]; spring[i] = 4.5f + 3.0f * frand(ref s); }
		bend = 0; angle = 0; presses = 0;
		limit = 30.0f + 10.0f * bends;
	}
	void setupHeat() { T = 20; E = 0; soak = 0; over = 0; quenchT = -1; quenchAnim = 0; limit = 50; }

	// ---------------------------------------------------------------- scoring
	public double scoreMill() {
		int n = hit.Count(h => h);
		double cov = hit.Count == 0 ? 0 : (double)n / hit.Count;
		double off = cutTime > 0 ? offTime / cutTime : 0;
		return clamp(cov * (1 - 0.9 * off), 0.0, 1.0);
	}
	public double stationTurn(int i) {
		float d = cur[i] - tgt[i];
		if (d < -0.0012f) return MathF.Max(0.0f, 1 - (-d - 0.0012f) / 0.0028f);
		if (d <= 0.0025f) return 1;
		return MathF.Max(0.0f, 1 - (d - 0.0025f) / 0.010f) * 0.7;
	}
	public double scoreTurn() { double s = 0; for (int i = 0; i < TURN_N; i++) s += stationTurn(i); return s / TURN_N; }
	double segWeld(int i) {
		float h = heat[i];
		if (h < 1) return clamp((h - 0.2f) / 0.8f, 0.0f, 1.0f);
		if (h <= 1.4f) return 1;
		return clamp(1 - (h - 1.4f) / 0.8f, 0.0f, 1.0f);
	}
	public double scoreWeld() { double s = 0; for (int i = 0; i < WELD_N; i++) s += segWeld(i); return s / WELD_N * (1 - Math.Min(0.5, (double)spatter / 5.0)); }
	public static double bendScore(float got, float want) => clamp(1 - MathF.Abs(got - want) / 12.0f, 0.0f, 1.0f);
	public double scoreFold() {
		double s = 0;
		for (int i = 0; i < bends; i++) s += i < bend ? bendScore(results[i], targets[i]) : i == bend && presses != 0 ? bendScore(angle, targets[i]) : 0;
		return s / bends;
	}
	public double scoreHeat() {
		double sk = Math.Min(1.0, (double)soak / SOAK);
		double q = quenchT < 0 ? 0.2 : quenchT >= BAND_LO && quenchT <= BAND_HI ? 1.0 : quenchT >= 780 && quenchT <= OVERHEAT ? 0.6 : 0.25;
		return clamp(sk * q * (1 - Math.Min(0.7, (double)over / 4.0)), 0.0, 1.0);
	}
	public double scoreNow() {
		if (kind == "mill" || kind == "print") return scoreMill();
		if (kind == "turn") return scoreTurn();
		if (kind == "weld") return scoreWeld();
		if (kind == "fold") return scoreFold();
		return scoreHeat();
	}

	void finish(bool keep) {
		on = false;
		if (!keep) { Toast("Stopped. Nothing used up: come back to it any time."); return; }
		double s = scoreNow();
		score = s;
		var r = doStep(CAREER, build, kind, s);
		last = r;
		careerSave();
		string msg = r.msg;
		if (r.copyFinished) msg += r.flawed ? " It has a flaw." : " It came out clean.";
		Toast(msg);
	}

	// ---------------------------------------------------------------- each frame
	void stepMill(float dt, bool held, MV want) {
		tool = toward(tool, want, 0.3f * dt);
		if (!held) return;
		cutTime += dt;
		bool overPlate = tool.x > plateLo.x - 0.01f && tool.x < plateHi.x + 0.01f && tool.y > plateLo.y - 0.01f && tool.y < plateHi.y + 0.01f;
		if (!overPlate) { cutTime -= dt; return; }   // cutting air
		float d = pathDist(tool);
		bool off = d > MILL_TOL;
		if (off) offTime += dt;
		for (int i = 0; i < path.Count; i++) if (MV.Dist(tool, path[i]) < MILL_TOL * 1.3f) hit[i] = true;
		if (trail.Count == 0 || MV.Dist(trail[^1].p, tool) > 0.003f) {
			if (trail.Count > 4000) trail.RemoveAt(0);
			trail.Add((tool, off));
		}
	}
	public static float turnZ(int i) => TURN_Z0 + (TURN_Z1 - TURN_Z0) * (i + 0.5f) / TURN_N;
	void stepTurn(float dt, bool held, MV want) {
		spin += dt * 40;
		if (!held) return;
		tz += clamp(clamp(want.y, TURN_Z0 - 0.04f, TURN_Z1 + 0.06f) - tz, -0.25f * dt, 0.25f * dt);
		tr += clamp(clamp(want.x, 0.004f, 0.06f) - tr, -0.05f * dt, 0.05f * dt);
		for (int i = 0; i < TURN_N; i++) if (MathF.Abs(turnZ(i) - tz) < 0.0045f) cur[i] = MathF.Min(cur[i], tr);   // (the tip is narrower than a step: it only cuts where it is)
	}
	public static float weldZ(int i) => WELD_Z0 + (WELD_Z1 - WELD_Z0) * (i + 0.5f) / WELD_N;
	void stepWeld(float dt, bool held, MV want) {
		torchWas = torch;
		torch = toward(torch, want, 0.6f * dt);
		float v = MV.Dist(torch, torchWas) / MathF.Max(dt, 1e-4f);
		vS += (v - vS) * MathF.Min(1.0f, dt * 6);
		arc = held;
		if (!held) return;
		float dx = MathF.Abs(torch.x - WELD_X);
		bool onSeam = dx < 0.008f && torch.y > WELD_Z0 - 0.005f && torch.y < WELD_Z1 + 0.005f;
		if (!onSeam) { spatter += dt; return; }
		float seg = (WELD_Z1 - WELD_Z0) / WELD_N, dwell = seg / WELD_V;
		float[] w = { 0.1f, 0.2f, 0.4f, 0.2f, 0.1f };
		int c = (int)MathF.Floor((torch.y - WELD_Z0) / seg);
		for (int k = -2; k <= 2; k++) {
			int i = c + k;
			if (i < 0 || i >= WELD_N) continue;
			heat[i] += dt * w[k + 2] / dwell;
			lastHot[i] = t;
		}
	}
	void stepFold(float dt, bool held) {
		if (showFor > 0) {   // a bend just taken: a look at it, then the next one
			showFor -= dt;
			ramU = MathF.Max(0.0f, ramU - dt * 3);
			if (showFor <= 0) {
				if (bend >= bends) { finish(true); return; }
				angle = 0; presses = 0;
			}
			return;
		}
		if (held) {
			ramU = MathF.Min(1.0f, ramU + dt * 5);
			if (ramU > 0.95f) { angle = MathF.Min(170.0f, angle + 38 * dt); pressed = true; }
		} else {
			if (pressed) {   // let go: it springs back (less if it was already bent)
				angle = MathF.Max(0.0f, angle - spring[bend] * (presses == 0 ? 1.0f : 0.5f));
				presses++;
				pressed = false;
			}
			ramU = MathF.Max(0.0f, ramU - dt * 3);
		}
	}
	void takeBend() {
		if (presses == 0 || pressed || showFor > 0 || bend >= bends) return;
		results[bend++] = angle;
		showFor = 1.2f;
	}
	void stepHeat(float dt, bool held) {
		if (quenchT >= 0) {
			quenchAnim += dt;
			T = MathF.Max(20.0f, T - dt * 600);
			if (quenchAnim > 1.8f) finish(true);
			return;
		}
		E += ((held ? 1.0f : 0.0f) - E) * MathF.Min(1.0f, dt / 1.2f);
		T += (170 * E - 0.13f * (T - 20)) * dt;
		if (T >= BAND_LO && T <= BAND_HI) soak += dt;
		if (T > OVERHEAT) over += dt;
	}
	void quench() { if (quenchT < 0 && kind == "heat") { quenchT = T; quenchAnim = 0; } }

	// the bot's hands: where it points and whether it holds the button
	void botPlay(ref MV want, ref bool held, ref bool accept, ref bool q) {
		float e = botErr;
		uint s = (uint)(t * 1000) + 7;
		float n1 = (frand(ref s) - 0.5f) * 2 * e, n2 = (frand(ref s) - 0.5f) * 2 * e;
		if (kind == "mill" || kind == "print") {
			float per = 0; for (int i = 0; i < path.Count; i++) per += MV.Dist(path[i], path[(i + 1) % path.Count]);
			float along = (MathF.Max(0.0f, t - 0.6f) * 0.2f) % (per * 1.02f);
			int k = 0; float acc = 0;
			while (k < path.Count) { float l = MV.Dist(path[k], path[(k + 1) % path.Count]); if (acc + l >= along) { want = MV.Lerp(path[k], path[(k + 1) % path.Count], (along - acc) / MathF.Max(l, 1e-6f)); break; } acc += l; k++; }
			if (t < 0.6f) want = path[0];
			want = want + new MV(n1 * 0.02f, n2 * 0.02f);
			held = MV.Dist(tool, path[0]) < 0.01f || t > 0.6f;
			accept = hit.All(h => h);
		} else if (kind == "turn") {
			float pass = MathF.Min(t * 0.12f, 0.7f);   // (one pass, then lift: going back across at depth would cut it all)
			want.y = TURN_Z1 + 0.03f - pass;
			int i = clamp((int)((want.y - TURN_Z0) / (TURN_Z1 - TURN_Z0) * TURN_N), 0, TURN_N - 1);
			want.x = tgt[i] + 0.0008f + n1 * 0.004f;
			held = true;
			accept = t > 0.7f / 0.12f + 0.2f;
		} else if (kind == "weld") {
			float z = WELD_Z1 + 0.01f - MathF.Max(0.0f, t - 1.0f) * WELD_V * (1 + n1);
			want = new MV(WELD_X + n2 * 0.01f, t < 1 ? WELD_Z1 + 0.003f : z);
			held = t >= 1 && z > WELD_Z0 - 0.004f;
			accept = z < WELD_Z0 - 0.01f;
		} else if (kind == "fold") {
			held = showFor <= 0 && presses == 0 && angle < targets[bend] + spring[bend] * (1 + e) - 0.4f;
			accept = presses > 0 && !held;
		} else {
			held = T < 838 + e * 30;
			q = soak >= SOAK + 0.2f;
		}
	}

	// ---------------------------------------------------------------- starting one: the machine's station type, where it stands
	// (its floor point, world inches) and which way its front faces. False (with a toast) when nothing needs it.
	public bool Start(string type, Vector3 floorAt, Vector3 front) {
		string k = CareerScreens.pendingAt(type, out int b);
		if (k.Length == 0) { if (CareerScreens.kindsAt(type) != null) Toast("Nothing on your workbench needs this machine right now."); return false; }
		var n = CareerScreens.needOf(b, k);
		float bf = botFor, be = botErr; bool bte = botToEnd;
		Reset();
		botFor = bf; botErr = be; botToEnd = bte;
		on = true; kind = k; build = b; station = type;
		gun = CAREER.builds[b].gun;
		part = n != null && n.part.Length > 0 ? n.part : "parts";
		shape = n != null ? new List<V2>(n.shape) : new List<V2>();
		parts = n != null ? n.parts : 1;
		seed = hashOf(gun + k) | 1;
		baseW = floorAt;
		var f = new Vector3(front.x, front.y, 0);
		F = f.Length > 1e-6f ? f / f.Length : new Vector3(1, 0, 0);
		Rt = new Vector3(F.y, -F.x, 0);   // (its right, seen from in front of it: the original's local z)
		if (k == "mill" || k == "print") setupMill();
		else if (k == "turn") setupTurn();
		else if (k == "weld") setupWeld();
		else if (k == "fold") setupFold();
		else setupHeat();
		return true;
	}
	void Reset() {
		on = false; kind = gun = part = station = ""; build = -1; t = 0; limit = 60; score = 0; botFor = 0; botErr = 0; botToEnd = false;
		shape = new(); parts = 1; seed = 1; path.Clear(); hit.Clear(); tool = new MV(0.25f, 0); plateY = 1.035f; cutTime = offTime = 0;
		trail.Clear(); cur = tgt = Array.Empty<float>(); tz = 0.4f; tr = 0.05f; spin = 0; heat = lastHot = Array.Empty<float>();
		torch = torchWas = new MV(0.2f, 0); vS = spatter = 0; arc = false; bend = 0; bends = 1; targets = new float[] { 90, 90, 90 };
		spring = new float[] { 6, 6, 6 }; results = new float[] { 0, 0, 0 }; angle = ramU = 0; pressed = false; presses = 0; showFor = 0;
		T = 20; E = soak = over = 0; quenchT = -1; quenchAnim = 0; last = default;
	}

	// where the camera looks from and at, world inches (miniCamera; the original's fov 55 up and down)
	public (Vector3 from, Vector3 to) Camera() {
		if (kind == "mill" || kind == "print") return (L(0.78f, 1.62f, 0), L(0.24f, 1.03f, 0));
		if (kind == "turn") return (L(0.36f, 1.6f, 0.03f), L(0.0f, 1.12f, 0.03f));
		if (kind == "weld") return (L(0.62f, 1.42f, 0), L(0.04f, 0.88f, 0));
		if (kind == "fold") return (L(0.36f, 1.17f, 0.5f), L(0.1f, 1.07f, 0));
		return (L(1.55f, 1.55f, 0.25f), L(0.15f, 0.92f, 0.2f));
	}

	// a frame (miniUpdate): Esc stops with nothing used, Enter finishes, the left button (or Space) works it, the right
	// button (or Q) quenches or takes a bend
	public bool Update(float dtIn, Hands h) {
		if (!on) return false;
		if (h.esc) { finish(false); return true; }
		bool accept = h.accept, held = h.held, q = h.quench;
		float dt = botToEnd ? 0.25f : MathF.Min(dtIn, 0.1f);   // (measuring: the bot plays it through quickly)
		int steps = Math.Max(1, (int)MathF.Ceiling(dt / (1 / 120.0f)));
		float hh = dt / steps;
		for (int s = 0; s < steps && on; s++) {
			float y = kind == "turn" ? TURN_Y : kind == "weld" ? WELD_Y : plateY;
			MV? m = h.mouseOn?.Invoke(y);
			MV want = m ?? (kind == "weld" ? torch : kind == "turn" ? new MV(tr, tz) : tool);
			bool bAccept = false;
			if (botFor > 0 || botToEnd) {
				bool bq = false;
				botPlay(ref want, ref held, ref bAccept, ref bq);
				if (bq) quench();
				botFor -= hh;
				if (!botToEnd && botFor <= 0) { botFor = 0; held = false; }
			}
			t += hh;
			if (kind == "mill" || kind == "print") stepMill(hh, held, want);
			else if (kind == "turn") stepTurn(hh, held, want);
			else if (kind == "weld") stepWeld(hh, held, want);
			else if (kind == "fold") stepFold(hh, held);
			else stepHeat(hh, held);
			if (!on) return true;
			if (bAccept) { if (kind == "fold") takeBend(); else if (kind != "heat") { finish(true); return true; } }
		}
		if (q) { if (kind == "fold") takeBend(); else quench(); }
		if (accept) { if (kind == "fold") { if (presses != 0) takeBend(); else finish(true); } else if (kind == "heat") quench(); else finish(true); return true; }
		score = scoreNow();
		// done on its own
		if (kind == "mill" || kind == "print") { if (hit.All(c => c) && hit.Count > 0 && !held) finish(true); }
		else if (kind == "turn") { bool all = true; for (int i = 0; i < TURN_N; i++) all = all && stationTurn(i) >= 1; if (all && !held) finish(true); }
		if (on && t >= limit) { if (kind == "heat") { if (quenchT < 0) finish(true); } else finish(true); }
		return true;
	}

	// ---------------------------------------------------------------- drawing (miniDraw3D)
	public void Draw(ShopShapes sh, bool mouseHeld) {
		if (!on) return;
		Color steel = C(168, 172, 178), dark = C(40, 42, 46), marker = C(40, 90, 200);
		float IR(float r) => r * IPM;
		bool working = mouseHeld || botFor > 0 || botToEnd;
		if (kind == "mill" || kind == "print") {
			bool plastic = kind == "print";
			MV c = (plateLo + plateHi) * 0.5f, sz = plateHi - plateLo;
			LBox(sh, new Vector3(c.x, 1.02f + 0.0075f, c.y), new Vector3(sz.x, 0.015f, sz.y), plastic ? C(70, 72, 76) : steel);
			foreach (float zz in new[] { plateLo.y + 0.008f, plateHi.y - 0.008f }) LBox(sh, new Vector3(c.x, 1.045f, zz), new Vector3(sz.x + 0.04f, 0.02f, 0.02f), dark);   // clamps, on its ends
			for (int i = 0; i < path.Count; i++) {   // the layout line, and where it's been cut
				MV a = path[i], b = path[(i + 1) % path.Count];
				bool cut = hit[i] && hit[(i + 1) % path.Count];
				segBox(sh, a, b, plateY + 0.0006f, cut ? 0.006f : 0.0022f, 0.0012f, cut ? C(230, 232, 236) : marker);
			}
			for (int i = 1; i < trail.Count; i++)
				if (trail[i].off && MV.Dist(trail[i].p, trail[i - 1].p) < 0.02f) segBox(sh, trail[i - 1].p, trail[i].p, plateY + 0.0009f, 0.006f, 0.0012f, C(150, 60, 50));
			float lift = working ? 0 : 0.012f;
			sh.Cyl(L(tool.x, plateY - 0.002f + lift, tool.y), L(tool.x, plateY + 0.07f + lift, tool.y), IR(0.005f), plastic ? C(230, 200, 60) : C(200, 190, 120));
			sh.Cyl(L(tool.x, plateY + 0.07f + lift, tool.y), L(tool.x, plateY + 0.2f + lift, tool.y), IR(0.022f), C(64, 92, 78));
			if (working) for (int k = 0; k < 4; k++) {   // chips
				float a = t * 23 + k * 1.7f;
				sh.Ball(L(tool.x + 0.012f * MathF.Cos(a), plateY + 0.004f + 0.006f * k, tool.y + 0.012f * MathF.Sin(a)), IR(0.0018f), plastic ? C(80, 80, 84) : C(210, 200, 170));
			}
		} else if (kind == "turn") {
			float dz = (TURN_Z1 - TURN_Z0) / TURN_N;
			sh.Cyl(L(0, TURN_Y, TURN_Z0 - 0.04f), L(0, TURN_Y, TURN_Z0), IR(STOCK_R), steel);   // in the chuck
			sh.Cyl(L(0, TURN_Y, TURN_Z1), L(0, TURN_Y, TURN_Z1 + 0.25f), IR(0.012f), dark);      // the tailstock centre
			for (int i = 0; i < TURN_N; i++) {
				double s = stationTurn(i);
				float d = cur[i] - tgt[i];
				Color col = d < -0.0012f ? C(200, 80, 70) : s >= 1 ? C(200, 214, 200) : steel;
				float z = turnZ(i);
				sh.Cyl(L(0, TURN_Y, z - dz / 2), L(0, TURN_Y, z + dz / 2), IR(cur[i]), col);
				if (i % 3 == 0) LBox(sh, new Vector3(tgt[i] + 0.0004f, TURN_Y, z), new Vector3(0.0012f, 0.0012f, dz * 0.8f), C(238, 122, 32));   // the drawing's line, showing as you cut down to it
			}
			// the tool post and its cutter
			LBox(sh, new Vector3(tr + 0.045f, TURN_Y - 0.01f, tz), new Vector3(0.07f, 0.04f, 0.04f), C(96, 102, 110));
			LBox(sh, new Vector3(tr + 0.006f, TURN_Y, tz), new Vector3(0.014f, 0.006f, 0.008f), C(220, 200, 90));
			if (working) for (int k = 0; k < 3; k++) sh.Ball(L(tr + 0.01f + 0.01f * k, TURN_Y + 0.008f * k, tz + 0.004f * MathF.Sin(t * 30 + k)), IR(0.0016f), C(220, 205, 160));
		} else if (kind == "weld") {
			LBox(sh, new Vector3(WELD_X - 0.1f, 0.88f, 0), new Vector3(0.196f, 0.012f, 0.66f), C(150, 154, 160));
			LBox(sh, new Vector3(WELD_X + 0.1f, 0.88f, 0), new Vector3(0.196f, 0.012f, 0.66f), C(140, 144, 150));
			for (int i = 0; i < WELD_N; i++) {
				float hv = heat[i];
				if (hv < 0.05f) continue;
				float age = t - lastHot[i];
				Color c = hv < 0.6f ? C(120, 124, 128) : hv <= 1.4f ? C(196, 186, 150) : C(60, 50, 70);
				if (age < 2) { float u = 1 - age / 2; c = Color.Lerp(c, C(255, 150, 50), u * u); }
				sh.Ball(L(WELD_X, WELD_Y, weldZ(i)), IR(0.0028f + 0.0022f * MathF.Min(hv, 1.6f)), c);
			}
			sh.Cyl(L(torch.x, WELD_Y + 0.008f, torch.y), L(torch.x + 0.06f, WELD_Y + 0.11f, torch.y + 0.03f), IR(0.007f), C(40, 40, 44));
			sh.Cyl(L(torch.x + 0.06f, WELD_Y + 0.11f, torch.y + 0.03f), L(torch.x + 0.2f, WELD_Y + 0.16f, torch.y + 0.08f), IR(0.012f), C(30, 30, 34));
			if (arc) {
				uint s = (uint)(t * 240);
				sh.Ball(L(torch.x, WELD_Y + 0.003f, torch.y), IR(0.006f + 0.003f * frand(ref s)), C(255, 255, 240));
				for (int k = 0; k < 5; k++) sh.Ball(L(torch.x + (frand(ref s) - 0.5f) * 0.05f, WELD_Y + frand(ref s) * 0.03f, torch.y + (frand(ref s) - 0.5f) * 0.05f), IR(0.0012f), C(255, 200, 80));
			}
		} else if (kind == "fold") {
			float a = (showFor > 0 ? results[bend - 1] : angle) * 0.5f * MathF.PI / 180;
			float by = 1.022f + 0.002f;
			Color sheet = C(176, 180, 186);
			foreach (int side in new[] { 1, -1 }) {
				var dir = new Vector3(side * MathF.Cos(a), MathF.Sin(a), 0);
				LBox(sh, new Vector3(0.1f + dir.x * 0.07f, by + dir.y * 0.07f, 0), new Vector3(0.14f, 0.004f, 0.22f),
				     new Vector3(MathF.Cos(side * a), MathF.Sin(side * a), 0), new Vector3(-MathF.Sin(side * a), MathF.Cos(side * a), 0), sheet);
			}
			float bottom = 1.23f + (1.026f - 1.23f) * ramU;
			LBox(sh, new Vector3(0.1f, bottom + 0.06f, 0), new Vector3(0.012f, 0.12f, 0.3f), C(110, 116, 124));
		} else {
			Color g = glowOf(T);
			LBox(sh, new Vector3(0.395f, 1.05f, -0.25f), new Vector3(0.025f, 0.2f, 0.3f), T > 450 ? g : C(60, 40, 30));
			if (quenchT < 0) LBox(sh, new Vector3(0.42f, 1.0f, -0.25f), new Vector3(0.06f, 0.025f, 0.03f), g);   // the parts on their rack, poking out
			else {
				float u = MathF.Min(1.0f, quenchAnim / 0.6f), d = MathF.Max(0.0f, quenchAnim - 0.6f);
				var p = new Vector3(0.42f + (0.05f - 0.42f) * u, 1.0f + (0.95f - 1.0f) * u, -0.25f + (0.65f + 0.25f) * u);
				p.y -= MathF.Min(0.2f, d * 0.4f);
				LBox(sh, p, new Vector3(0.12f, 0.025f, 0.03f), glowOf(T + 400 * (1 - u)));
				if (d > 0) for (int k = 0; k < 8; k++) {   // steam
					uint s = (uint)(99 + k);
					float tt = (quenchAnim * 0.8f + frand(ref s)) % 1.0f;
					var c = Color.Lerp(C(235, 238, 240), C(150, 154, 160), tt);
					sh.Ball(L(0.05f + (frand(ref s) - 0.5f) * 0.3f, 0.82f + tt * 0.4f, 0.65f + (frand(ref s) - 0.5f) * 0.3f), IR(0.02f + 0.03f * tt), c);
				}
			}
		}
	}

	// ---------------------------------------------------------------- the words on screen (miniHud)
	public string Title => stepName(kind) + ": " + part + " for a " + gun;
	public string How => kind == "mill" ? "Hold the left button and run the cutter along the blue line. Stay on it: cuts off the line spoil the part."
		: kind == "print" ? "Hold the left button and run the cutter along the blue line, all the way round."
		: kind == "turn" ? "Hold the left button to move the cutter. Take the bar down to the orange line, no deeper."
		: kind == "weld" ? "Hold the left button to strike the arc and run it along the seam, steadily. Too slow burns through, too fast leaves it thin."
		: kind == "fold" ? "Hold the left button (or Space) to press. Let go and it springs back a little. Enter takes the bend."
		: "Hold the left button to fire the furnace. Keep it in the green band to soak, then quench (right button or Q).";
	public string QualityWord => score >= 0.85 ? "Perfect" : score >= 0.7 ? "Good" : score >= 0.4 ? "Rough" : score >= 0.15 ? "Poor" : "Scrap";
}

// The minigame's screen: what it is and how to play it at the top, the quality so far and the time left top right, the
// job's own gauge at the bottom, the keys under it.
public sealed class MiniHud : Panel {
	readonly Label title, how, quality, time, gaugeText, gaugeText2, keys;
	readonly Panel top, qbox, gbox, bar, barBack, band, band2, mark, mark2, profile;
	readonly List<(Panel col, Panel line)> cols = new();
	const string CSS = @"
MiniHud { position: absolute; left: 0; top: 0; width: 100%; height: 100%; pointer-events: none; color: #ebeef2; font-family: Poppins; }
.mtop { position: absolute; left: 50%; top: 14px; width: 760px; margin-left: -380px; padding: 8px 14px; flex-direction: column; align-items: center; background-color: #14171cc8; border-radius: 8px; gap: 4px; }
.mtitle { font-size: 17px; }
.mhow { font-size: 12.5px; color: #bec4ce; white-space: normal; text-align: center; }
.mq { position: absolute; right: 20px; top: 90px; width: 230px; padding: 10px 12px; flex-direction: column; background-color: #14171cc8; border-radius: 8px; gap: 8px; font-size: 14px; }
.mq .good { color: #6ec878; } .mq .ok { color: #ee7a20; } .mq .bad { color: #dc5a50; }
.mg { position: absolute; left: 50%; bottom: 86px; width: 620px; margin-left: -310px; padding: 10px 14px; flex-direction: column; background-color: #14171cc8; border-radius: 8px; gap: 6px; font-size: 13px; }
.mg .back { position: relative; height: 12px; background-color: #3c4048; border: 1px solid #bec4ce60; }
.mg .fill { position: absolute; left: 0; top: 0; height: 100%; background-color: #ee7a20; }
.mg .zone { position: absolute; top: 0; height: 100%; background-color: #3c8246; }
.mg .zone2 { position: absolute; top: 0; height: 100%; background-color: #8c322c; }
.mg .mark { position: absolute; top: -4px; width: 4px; height: 20px; margin-left: -2px; background-color: #fafafa; }
.mg .mark2 { position: absolute; top: -4px; width: 4px; height: 20px; margin-left: -2px; background-color: #ee7a20; }
.mg .profile { position: relative; height: 80px; flex-direction: row; align-items: flex-end; }
.mg .pcol { position: relative; flex-grow: 1; height: 100%; }
.mg .pbar { position: absolute; left: 0; right: 0; bottom: 0; background-color: #969ca6; }
.mg .pline { position: absolute; left: 0; right: 0; height: 2px; background-color: #ee7a20; }
.mg .dim { color: #bec4ce; font-size: 12px; }
.mkeys { position: absolute; left: 0; right: 0; bottom: 22px; justify-content: center; color: #c8ccd4be; font-size: 12px; }
.hidden { display: none; }
";
	public MiniHud() {
		StyleSheet.Parse(CSS);
		top = AddChild(new Panel(this, "mtop"));
		title = top.AddChild(new Label("", "mtitle"));
		how = top.AddChild(new Label("", "mhow"));
		qbox = AddChild(new Panel(this, "mq"));
		quality = qbox.AddChild(new Label("", "good"));
		time = qbox.AddChild(new Label("", ""));
		gbox = AddChild(new Panel(this, "mg"));
		gaugeText = gbox.AddChild(new Label("", ""));
		profile = gbox.AddChild(new Panel(gbox, "profile"));
		for (int i = 0; i < Minigame.TURN_N; i++) {
			var c = profile.AddChild(new Panel(profile, "pcol"));
			cols.Add((c.AddChild(new Panel(c, "pbar")), c.AddChild(new Panel(c, "pline"))));
		}
		barBack = gbox.AddChild(new Panel(gbox, "back"));
		bar = barBack.AddChild(new Panel(barBack, "fill"));
		band = barBack.AddChild(new Panel(barBack, "zone"));
		band2 = barBack.AddChild(new Panel(barBack, "zone2"));
		mark2 = barBack.AddChild(new Panel(barBack, "mark2"));
		mark = barBack.AddChild(new Panel(barBack, "mark"));
		gaugeText2 = gbox.AddChild(new Label("", "dim"));
		keys = AddChild(new Label("Enter  finish now      Esc  stop (nothing used up)", "mkeys"));
	}
	static void Set(Label l, string s) { if (l.Text != s) l.Text = s; }
	static void X(Panel p, float left, float width) {   // a share of the bar (0..1)
		if (p.Style == null) return;
		p.Style.Left = Length.Percent(clamp(left, 0, 1) * 100);
		p.Style.Width = Length.Percent(clamp(width, 0, 1 - clamp(left, 0, 1)) * 100);
	}
	static void At(Panel p, float u) { if (p.Style != null) p.Style.Left = Length.Percent(clamp(u, 0, 1) * 100); }

	public void Update(Minigame m) {
		SetClass("hidden", !m.on);
		if (!m.on) return;
		Set(title, m.Title);
		Set(how, m.How);
		Set(quality, sprintf("Quality so far  %s  %d%%", m.QualityWord, (int)lround(m.score * 100)));
		quality.SetClass("good", m.score >= 0.7); quality.SetClass("ok", m.score >= 0.4 && m.score < 0.7); quality.SetClass("bad", m.score < 0.4);
		Set(time, sprintf("Time  %d s", Math.Max(0, (int)MathF.Ceiling(m.limit - m.t))));
		string k = m.kind;
		profile.SetClass("hidden", k != "turn");
		bool barOn = k != "turn";
		barBack.SetClass("hidden", !barOn);
		bar.SetClass("hidden", !(k == "mill" || k == "print" || k == "heat"));
		band.SetClass("hidden", !(k == "weld" || k == "heat"));
		band2.SetClass("hidden", k != "heat");
		mark.SetClass("hidden", !(k == "heat" || k == "fold" || (k == "weld" && m.arc)));
		mark2.SetClass("hidden", k != "fold");
		gaugeText2.SetClass("hidden", !(k == "heat" || k == "fold"));
		if (k == "mill" || k == "print") {
			int n = m.hit.Count(h => h);
			float cov = m.hit.Count == 0 ? 0 : (float)n / m.hit.Count;
			Set(gaugeText, sprintf("Cut %d%% of the outline    off the line %d%% of the time", (int)(cov * 100), m.cutTime > 0 ? (int)(100 * m.offTime / m.cutTime) : 0));
			X(bar, 0, cov);
		} else if (k == "turn") {   // the drawing: the bar's profile against the line it should have
			Set(gaugeText, "The drawing");
			for (int i = 0; i < Minigame.TURN_N; i++) {
				var (c, line) = cols[Minigame.TURN_N - 1 - i];   // (as you see it: the chuck on the right)
				float d = m.cur[i] - m.tgt[i];
				c.SetClass("hidden", false);
				if (c.Style != null) {
					c.Style.Height = Length.Percent(clamp(m.cur[i] / Minigame.STOCK_R, 0, 1) * 100);
					c.Style.BackgroundColor = d < -0.0012f ? Color.FromBytes(220, 90, 80) : m.stationTurn(i) >= 1 ? Color.FromBytes(110, 200, 120) : Color.FromBytes(150, 156, 166);
				}
				if (line.Style != null) line.Style.Top = Length.Percent((1 - clamp(m.tgt[i] / Minigame.STOCK_R, 0, 1)) * 100);
			}
		} else if (k == "weld") {
			float u = clamp(m.vS / (Minigame.WELD_V * 2.5f), 0.0f, 1.0f);
			float lo = 0.7f / 2.5f, hi = 1.4f / 2.5f;
			X(band, lo, hi - lo);
			At(mark, u);
			Set(gaugeText, !m.arc ? "Speed" : u < lo ? "Speed: too slow, it's burning in" : u > hi ? "Speed: too fast, the bead's thin" : "Speed: good");
		} else if (k == "fold") {
			int b = Math.Min(m.bend, m.bends - 1);
			Set(gaugeText, sprintf("Bend %d of %d: to %d degrees.  This steel springs back about %d degrees.", b + 1, m.bends, (int)m.targets[b], (int)lround((m.spring[0] + m.spring[1] + m.spring[2]) / 3)));
			float shown = m.showFor > 0 ? m.results[m.bend - 1] : m.angle, want = m.targets[b];
			At(mark2, want / 180);   // (the original's dial, laid out flat: 0 to 180 degrees)
			At(mark, shown / 180);
			Set(gaugeText2, sprintf("%d", (int)lround(shown)) + (m.presses != 0 && m.showFor <= 0 ? "    Enter: take it    hold again: bend a little more" : ""));
		} else {
			float at(float T) => clamp((T - 20) / 1080, 0.0f, 1.0f);
			X(band, at(Minigame.BAND_LO), at(Minigame.BAND_HI) - at(Minigame.BAND_LO));
			X(band2, at(Minigame.OVERHEAT), 1 - at(Minigame.OVERHEAT));
			At(mark, at(m.T));
			float su = MathF.Min(1.0f, m.soak / Minigame.SOAK);
			X(bar, 0, su * 0.0001f);
			Set(gaugeText, sprintf("%d C", (int)m.T));
			Set(gaugeText2, su >= 1 ? "Soaked: quench it now (right button or Q)" : sprintf("Soaking %d%%", (int)(su * 100)));
		}
	}
}
