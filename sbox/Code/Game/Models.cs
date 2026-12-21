// Part solids as s&box models. The core builds each part's solid exactly as the original game did (partmesh: its outline
// extruded, turned or shaped in depth, its cuts made, smooth shading, leaned); here the triangles are turned into the
// world's frame (Space) and handed to s&box as a model. Colour comes from the renderer's tint, so one plain material
// does for every part.
using Sandbox;

namespace PolyGun;

public sealed class PartModel {
	public Model model;
	public List<Vector3> tris = new();   // the triangles in the model's own frame (inches), for picking
	public Vector3 lo, hi;               // their box
}

public static class Models {
	static Material plain;
	public static Material Plain => plain ??= Material.Load("materials/default/white.vmat");

	// A core mesh (drawing units, x along, y up, z near) as an s&box model and its triangles for picking
	public static PartModel FromMesh(partmesh.MeshData m, Material mat = null) {
		var pm = new PartModel();
		int n = m.vertexCount;
		var verts = new List<Vertex>(n);
		var idx = new List<int>(n);
		float lx = 1e30f, ly = 1e30f, lz = 1e30f, hx = -1e30f, hy = -1e30f, hz = -1e30f;
		var ps = new Vector3[n];
		for (int i = 0; i < n; i++) {
			var p = ps[i] = Space.FromDraw(m.v[i * 3], m.v[i * 3 + 1], m.v[i * 3 + 2]);
			pm.tris.Add(p);
			lx = MathF.Min(lx, p.x); ly = MathF.Min(ly, p.y); lz = MathF.Min(lz, p.z);
			hx = MathF.Max(hx, p.x); hy = MathF.Max(hy, p.y); hz = MathF.Max(hz, p.z);
		}
		for (int i = 0; i < n; i++) {
			Vector3 nr = i * 3 + 2 < m.n.Count ? Space.DirFromDraw(m.n[i * 3], m.n[i * 3 + 1], m.n[i * 3 + 2]) : new Vector3(0, 0, 1);
			float u = UV(m, i, 0), v = UV(m, i, 1);
			int t0 = i - i % 3;   // (each corner is its own triangle's: the mesh isn't indexed)
			var tg = t0 + 2 < n ? UvTangent(ps[t0], ps[t0 + 1], ps[t0 + 2], UV(m, t0, 0), UV(m, t0, 1), UV(m, t0 + 1, 0), UV(m, t0 + 1, 1), UV(m, t0 + 2, 0), UV(m, t0 + 2, 1), nr)
				: new Vector4(1, 0, 0, -1);
			var vx = new Vertex(ps[i], nr, new Vector3(tg.x, tg.y, tg.z), new Vector4(u, v, 0, 0));
			vx.Tangent = tg;
			verts.Add(vx);
			idx.Add(i);
		}
		if (n == 0) { lx = ly = lz = hx = hy = hz = 0; }
		pm.lo = new Vector3(lx, ly, lz); pm.hi = new Vector3(hx, hy, hz);
		if (n >= 3) {
			var mesh = new Mesh(mat ?? Plain);
			mesh.CreateVertexBuffer(n, verts);
			mesh.CreateIndexBuffer(n, idx);
			mesh.Bounds = new BBox(pm.lo, pm.hi);
			pm.model = Model.Builder.AddMesh(mesh).Create();
		}
		return pm;
	}

	static float UV(partmesh.MeshData m, int i, int k) => i * 2 + 1 < m.uv.Count ? m.uv[i * 2 + k] : 0;
	// The corner's tangent along increasing u, and in w which way v goes. s&box's shader makes the bitangent
	// cross(normal, tangent) x w and then turns the normal map's y against it (TransformNormal: "positive Y down", as
	// Source's tools made them), so w here is -1 when that cross product already runs along increasing v: the map's y
	// then runs down the picture, as Relief packs it, and the finish's bumps come out raised, not sunk (the engine's own
	// Vertex constructor uses -1). Without usable UVs: any direction across the normal.
	public static Vector4 UvTangent(Vector3 p0, Vector3 p1, Vector3 p2, float u0, float v0, float u1, float v1, float u2, float v2, Vector3 n) {
		Vector3 e1 = p1 - p0, e2 = p2 - p0;
		float du1 = u1 - u0, dv1 = v1 - v0, du2 = u2 - u0, dv2 = v2 - v0, det = du1 * dv2 - du2 * dv1;
		if (MathF.Abs(det) > 1e-12f) {
			var T = (e1 * dv2 - e2 * dv1) / det;
			var B = (e2 * du1 - e1 * du2) / det;
			var t = T - n * Vector3.Dot(n, T);
			float l = t.Length;
			if (l > 1e-9f) {
				t = t / l;
				float w = Vector3.Dot(Vector3.Cross(n, t), B) >= 0 ? -1 : 1;
				return new Vector4(t.x, t.y, t.z, w);
			}
		}
		var a = MathF.Abs(n.z) < 0.9f ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
		var c = Vector3.Cross(a, n);
		float cl = c.Length;
		c = cl > 1e-6f ? c / cl : new Vector3(1, 0, 0);
		return new Vector4(c.x, c.y, c.z, -1);
	}

	// ---------------------------------------------------------------- parts
	// One model per part, kept while the part (and what its cuts depend on: the breech's cartridge and chambers) is
	// unchanged. The key is the part saved on its own, so any change to it builds it again.
	static readonly Dictionary<string, PartModel> parts = new();
	public static string PartKey(Design d, int i) {
		var one = new Design();
		one.bodies.Add(d.bodies[i]);
		one.breech = d.breech;
		return designToJson(one);
	}
	public static PartModel Part(Design d, int i) {
		string key = PartKey(d, i);
		if (parts.TryGetValue(key, out var pm)) return pm;
		pm = FromMesh(partmesh.buildPartMesh(d.bodies[i], d));
		if (parts.Count > 600) parts.Clear();   // (a long session of edits: start the cache again)
		parts[key] = pm;
		return pm;
	}

	// ---------------------------------------------------------------- colours
	// "#rrggbb" or "#rrggbbaa" (the blueprints' part colours)
	public static Color Hex(string s, Color fallback) {
		if (string.IsNullOrEmpty(s)) return fallback;
		string h = s[0] == '#' ? s.Substring(1) : s;
		if (h.Length != 6 && h.Length != 8) return fallback;
		if (!uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out uint v)) return fallback;
		if (h.Length == 6) v = (v << 8) | 0xFF;
		return Color.FromBytes((int)(v >> 24), (int)((v >> 16) & 255), (int)((v >> 8) & 255), (int)(v & 255));
	}
	// a packed RGBA colour (cartridges' hull and paint colours)
	public static Color Rgba(uint v) => Color.FromBytes((int)(v >> 24), (int)((v >> 16) & 255), (int)((v >> 8) & 255), (int)(v & 255));
}
