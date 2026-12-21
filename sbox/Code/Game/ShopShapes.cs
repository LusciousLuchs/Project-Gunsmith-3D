// Plain shapes drawn in the shop, frame by frame: what the original drew with raylib's drawBox, drawCyl and
// drawSphereLit for the minigames' work pieces and tools and the papers laid on the counter. Each is a renderer kept in
// a pool and moved, so a frame only places them; the ones not used this frame are hidden. One white material, tinted.
using Sandbox;

namespace PolyGun;

public sealed class ShopShapes {
	static Model cube, cyl, ball;
	readonly GameObject root;
	readonly List<(GameObject go, ModelRenderer r, int kind)> pool = new();
	int used;
	public int Drawn => used;                     // (the checks count what a frame drew)
	public readonly List<(int kind, Vector3 at, Color c)> log = new();   // (and what: 0 box, 1 cylinder, 2 ball)
	public bool keepLog;

	public ShopShapes(GameObject parent) { root = new GameObject(parent, true, "Shop shapes"); }

	public void Begin() { used = 0; if (keepLog) log.Clear(); }
	public void End() {
		for (int i = used; i < pool.Count; i++) if (pool[i].go.Enabled) pool[i].go.Enabled = false;
	}

	(GameObject go, ModelRenderer r) Take(int kind) {
		// (a renderer of the same kind is reused where it can be: its model stays)
		for (int i = used; i < pool.Count; i++)
			if (pool[i].kind == kind) {
				if (i != used) (pool[i], pool[used]) = (pool[used], pool[i]);
				var p = pool[used++];
				if (!p.go.Enabled) p.go.Enabled = true;
				return (p.go, p.r);
			}
		var go = new GameObject(root, true, "shape");
		var r = go.AddComponent<ModelRenderer>();
		r.Model = kind == 0 ? CubeM : kind == 1 ? CylM : BallM;
		pool.Add((go, r, kind));
		if (pool.Count - 1 != used) (pool[^1], pool[used]) = (pool[used], pool[^1]);
		used++;
		return (go, r);
	}

	// a box: its middle, its size along its own x, y, z (inches), turned so its x runs along `x` and its z along `up`
	public void Box(Vector3 mid, Vector3 size, Vector3 x, Vector3 up, Color c) {
		var (go, r) = Take(0);
		go.WorldPosition = mid;
		go.WorldRotation = Rotation.LookAt(x, up);
		go.LocalScale = size;
		r.Tint = c;
		if (keepLog) log.Add((0, mid, c));
	}
	// a round bar from a to b, radius r (inches)
	public void Cyl(Vector3 a, Vector3 b, float rad, Color c) {
		var d = b - a;
		float l = d.Length;
		if (l < 1e-5f) return;
		var (go, r) = Take(1);
		go.WorldPosition = a;
		var dir = d / l;
		go.WorldRotation = Rotation.LookAt(dir, MathF.Abs(dir.z) < 0.95f ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0));
		go.LocalScale = new Vector3(l, rad, rad);
		r.Tint = c;
		if (keepLog) log.Add((1, a, c));
	}
	public void Ball(Vector3 at, float rad, Color c) {
		var (go, r) = Take(2);
		go.WorldPosition = at;
		go.WorldRotation = Rotation.Identity;
		go.LocalScale = new Vector3(rad, rad, rad);
		r.Tint = c;
		if (keepLog) log.Add((2, at, c));
	}

	// ---------------------------------------------------------------- the three shapes, made once
	static Model CubeM => cube ??= Make(CubeTris());
	static Model CylM => cyl ??= Make(CylTris(24));
	static Model BallM => ball ??= Make(BallTris(16, 12));

	static Model Make(List<(Vector3 p, Vector3 n)> t) {
		var verts = new List<Vertex>(t.Count);
		var idx = new List<int>(t.Count);
		Vector3 lo = new(1e9f, 1e9f, 1e9f), hi = new(-1e9f, -1e9f, -1e9f);
		for (int i = 0; i < t.Count; i++) {
			var (p, n) = t[i];
			var a = MathF.Abs(n.z) < 0.9f ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
			var tg = Vector3.Cross(a, n).Normal;
			verts.Add(new Vertex(p, n, tg, new Vector4(0, 0, 0, 0)));
			idx.Add(i);
			lo = new Vector3(MathF.Min(lo.x, p.x), MathF.Min(lo.y, p.y), MathF.Min(lo.z, p.z));
			hi = new Vector3(MathF.Max(hi.x, p.x), MathF.Max(hi.y, p.y), MathF.Max(hi.z, p.z));
		}
		var mesh = new Mesh(Models.Plain);
		mesh.CreateVertexBuffer(verts.Count, verts);
		mesh.CreateIndexBuffer(idx.Count, idx);
		mesh.Bounds = new BBox(lo, hi);
		return Model.Builder.AddMesh(mesh).Create();
	}
	// (triangles counter-clockwise seen from outside, as s&box takes the front)
	static void Quad(List<(Vector3, Vector3)> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n) {
		t.Add((a, n)); t.Add((b, n)); t.Add((c, n));
		t.Add((a, n)); t.Add((c, n)); t.Add((d, n));
	}
	static List<(Vector3, Vector3)> CubeTris() {   // a unit cube about its middle
		var t = new List<(Vector3, Vector3)>();
		float h = 0.5f;
		Vector3 P(float x, float y, float z) => new(x * h, y * h, z * h);
		Quad(t, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), new Vector3(1, 0, 0));
		Quad(t, P(-1, 1, -1), P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), new Vector3(-1, 0, 0));
		Quad(t, P(1, 1, -1), P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), new Vector3(0, 1, 0));
		Quad(t, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), new Vector3(0, -1, 0));
		Quad(t, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), new Vector3(0, 0, 1));
		Quad(t, P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), P(-1, -1, -1), new Vector3(0, 0, -1));
		return t;
	}
	static List<(Vector3, Vector3)> CylTris(int n) {   // radius 1 round its x axis, x from 0 to 1, capped
		var t = new List<(Vector3, Vector3)>();
		for (int i = 0; i < n; i++) {
			float a0 = MathF.PI * 2 * i / n, a1 = MathF.PI * 2 * (i + 1) / n;
			Vector3 r0 = new(0, MathF.Cos(a0), MathF.Sin(a0)), r1 = new(0, MathF.Cos(a1), MathF.Sin(a1));
			var x1 = new Vector3(1, 0, 0);
			t.Add((r0, r0)); t.Add((r1, r1)); t.Add((r1 + x1, r1));
			t.Add((r0, r0)); t.Add((r1 + x1, r1)); t.Add((r0 + x1, r0));
			t.Add((x1, x1)); t.Add((r0 + x1, x1)); t.Add((r1 + x1, x1));
			var b = new Vector3(-1, 0, 0);
			t.Add((Vector3.Zero, b)); t.Add((r1, b)); t.Add((r0, b));
		}
		return t;
	}
	static List<(Vector3, Vector3)> BallTris(int cols, int rows) {   // radius 1
		var t = new List<(Vector3, Vector3)>();
		Vector3 P(int i, int j) {
			float a = MathF.PI * 2 * i / cols, b = MathF.PI * j / rows - MathF.PI / 2;
			return new Vector3(MathF.Cos(b) * MathF.Cos(a), MathF.Cos(b) * MathF.Sin(a), MathF.Sin(b));
		}
		for (int j = 0; j < rows; j++)
			for (int i = 0; i < cols; i++) {
				Vector3 a = P(i, j), b = P(i + 1, j), c = P(i + 1, j + 1), d = P(i, j + 1);
				t.Add((a, a)); t.Add((b, b)); t.Add((c, c));
				t.Add((a, a)); t.Add((c, c)); t.Add((d, d));
			}
		return t;
	}
}
