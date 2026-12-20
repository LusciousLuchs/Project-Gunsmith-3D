// Stubs for the functions csg.hpp declares (Csg.Types.cs has its types). Each is replaced by its translation from csg.cpp,
// which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class csg {
	// ---------------------------------------------------------------- csg.cpp
	// double dot(P3 a, P3 b);
	public static double dot(P3 a, P3 b) { throw new NotImplementedException("csg.dot"); }
	// P3 cross(P3 a, P3 b);
	public static P3 cross(P3 a, P3 b) { throw new NotImplementedException("csg.cross"); }
	// P3 unit(P3 a);
	public static P3 unit(P3 a) { throw new NotImplementedException("csg.unit"); }
	// P3 lerp(P3 a, P3 b, double t);
	public static P3 lerp(P3 a, P3 b, double t) { throw new NotImplementedException("csg.lerp"); }
	// Poly makePoly(std::vector<Vert> v);              // works out the plane from the winding (counter-clockwise = front)
	// (v by value in C++: the function may keep or change it, so callers pass a list they don't use again, or a copy)
	public static Poly makePoly(List<Vert> v) { throw new NotImplementedException("csg.makePoly"); }
	// A minus B. Both must be closed solids with outward-facing polygons.
	// std::vector<Poly> subtract(const std::vector<Poly>& a, const std::vector<Poly>& b);
	public static List<Poly> subtract(List<Poly> a, List<Poly> b) { throw new NotImplementedException("csg.subtract"); }
}
