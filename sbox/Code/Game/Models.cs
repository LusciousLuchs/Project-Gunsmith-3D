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
		for (int i = 0; i < n; i++) {
			var p = Space.FromDraw(m.v[i * 3], m.v[i * 3 + 1], m.v[i * 3 + 2]);
			Vector3 nr = i * 3 + 2 < m.n.Count ? Space.DirFromDraw(m.n[i * 3], m.n[i * 3 + 1], m.n[i * 3 + 2]) : new Vector3(0, 0, 1);
			float u = i * 2 + 1 < m.uv.Count ? m.uv[i * 2] : 0, v = i * 2 + 1 < m.uv.Count ? m.uv[i * 2 + 1] : 0;
			verts.Add(new Vertex(p, nr, Tangent(nr), new Vector4(u, v, 0, 0)));
			idx.Add(i);
			pm.tris.Add(p);
			lx = MathF.Min(lx, p.x); ly = MathF.Min(ly, p.y); lz = MathF.Min(lz, p.z);
			hx = MathF.Max(hx, p.x); hy = MathF.Max(hy, p.y); hz = MathF.Max(hz, p.z);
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

	static Vector3 Tangent(Vector3 n) {   // any direction across the normal (the plain material has no picture to line up)
		var a = MathF.Abs(n.z) < 0.9f ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
		var t = Vector3.Cross(a, n);
		float l = t.Length;
		return l > 1e-6f ? t / l : new Vector3(1, 0, 0);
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
