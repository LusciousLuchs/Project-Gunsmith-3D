// Gunsmith3D - carves: cutters pushed into a part from any direction (see CarveDef). Types from carve.hpp; the functions
// are in Carve.cs / Round.cs and Stubs/Carve.Stubs.cs.
// The physics sees a carved part as thin slices through its depth, each the side outline with the cuts' cross
// sections taken out (as "cavities"). The display cuts the real 3D solid (csg.hpp).
using P3 = PolyGun.csg.P3;   // (using csg::P3)

namespace PolyGun;

public static partial class carve {

	// The cutter as a solid: the shape at its start and at its end (design mm; z absolute, as BodyDef::z).
	public partial record class Prism : ICloneable<Prism> {
		public List<P3> lo = new(), hi = new();
		Prism ICloneable<Prism>.Clone() {
			var c = this with { };
			c.lo = copyList(lo); c.hi = copyList(hi);
			return c;
		}
	}

	// Round (turned) parts: the outline spun about its long middle line.
	public partial struct RoundAxis { public V2 o, dir; public double R; }   // a point on the axis, its direction (unit), the largest radius

	public partial record class Slice : ICloneable<Slice> {
		public double z0 = 0, z1 = 0;                  // depth range (absolute mm)
		public List<List<V2>> outlines = new();        // the side outline(s) at this depth; empty = the part's own outline
		public List<List<V2>> cav = new();             // the cuts at this depth (design mm, convex)
		Slice ICloneable<Slice>.Clone() {
			var c = this with { };
			c.outlines = copyLists(outlines);
			c.cav = copyLists(cav);
			return c;
		}
	}

	// A 3 x 3 matrix for tiltMatrix to fill (C++: `double R[3][3];` on the stack), read R[i][j] as in C++.
	public static double[][] mat3() => new double[][] { new double[3], new double[3], new double[3] };
}
