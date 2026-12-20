// Gunsmith3D - solid geometry (types from csg.hpp; the functions are in Csg.cs and Stubs/Csg.Stubs.cs): subtract one
// closed polygon mesh from another (BSP trees, after the classic csg.js method). Used to cut carves out of a part's mesh
// for display and picking; the physics never needs it.
namespace PolyGun;

public static partial class csg {

	public partial struct P3 {
		public double x, y, z;
		public P3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }   // {x, y, z}
		public static P3 operator +(P3 a, P3 o) => new P3(a.x + o.x, a.y + o.y, a.z + o.z);
		public static P3 operator -(P3 a, P3 o) => new P3(a.x - o.x, a.y - o.y, a.z - o.z);
		public static P3 operator *(P3 a, double s) => new P3(a.x * s, a.y * s, a.z * s);
		public override string ToString() => sprintf("(%g, %g, %g)", x, y, z);
	}

	public partial struct Vert {                            // position and shading normal
		public P3 p, n;
		public Vert(P3 p, P3 n) { this.p = p; this.n = n; }   // {p, n}
	}

	public partial record class Poly : ICloneable<Poly> {   // convex, planar; plane pn.x = pw (outward pn)
		public List<Vert> v = new();
		public P3 pn;
		public double pw = 0;
		Poly ICloneable<Poly>.Clone() {
			var c = this with { };
			c.v = copyList(v);
			return c;
		}
	}
}
