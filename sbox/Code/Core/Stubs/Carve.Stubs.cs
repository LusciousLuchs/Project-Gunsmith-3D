// Stubs for the functions carve.hpp declares (Carve.Types.cs has its types). Each is replaced by its translation from the
// .cpp file named in its section, which then removes the stub here. The signatures are the contract.
using P3 = PolyGun.csg.P3;

namespace PolyGun;

public static partial class carve {
	// ---------------------------------------------------------------- carve.cpp
	// The cutter's own axes: u and v across the shape, d the way it goes in (design axes: x fwd, y down, z near).
	// void frame(const CarveDef& c, P3& u, P3& v, P3& d);
	public static void frame(CarveDef c, out P3 u, out P3 v, out P3 d) { throw new NotImplementedException("carve.frame"); }
	// The cut mirrored across a plane through the part: axis 0 = X (front to back, about x = mid), 1 = Y (top to bottom,
	// about y = mid), 2 = Z (left to right, about the part's middle). Same shape the other way round: a slit leaning
	// forward on the right side leans forward on the left.
	// CarveDef mirrored(const CarveDef& c, int axis, double mid);
	public static CarveDef mirrored(CarveDef c, int axis, double mid) { throw new NotImplementedException("carve.mirrored"); }
	// CarveDef reflected(const CarveDef& c, P3 o, P3 n);   // (0.10.12) across any plane through o facing n (design mm, z = atZ): exact for every shape
	public static CarveDef reflected(CarveDef c, P3 o, P3 n) { throw new NotImplementedException("carve.reflected"); }
	// The shape across the cutter, in (u, v) mm, counter-clockwise; convex.
	// std::vector<V2> shape2D(const CarveDef& c, int segs = 32);
	public static List<V2> shape2D(CarveDef c, int segs = 32) { throw new NotImplementedException("carve.shape2D"); }
	// How far before the entry point the cutter starts, so a tilted cutter clears the surface (mm).
	// double leadIn(const CarveDef& c);
	public static double leadIn(CarveDef c) { throw new NotImplementedException("carve.leadIn"); }
	// Prism prism(const CarveDef& c, const BodyDef& b);
	public static Prism prism(CarveDef c, BodyDef b) { throw new NotImplementedException("carve.prism"); }
	// std::vector<Prism> prisms(const CarveDef& c, const BodyDef& b);   // convex pieces (a cove: wedges)
	public static List<Prism> prisms(CarveDef c, BodyDef b) { throw new NotImplementedException("carve.prisms"); }
	// Its outward-facing polygons (with smooth normals round curves), for csg::subtract.
	// std::vector<csg::Poly> prismPolys(const Prism& p, const CarveDef& c, bool fanCaps = false);
	public static List<csg.Poly> prismPolys(Prism p, CarveDef c, bool fanCaps = false) { throw new NotImplementedException("carve.prismPolys"); }
	// the display's cutter for a carve: one closed solid (a cove too)
	// std::vector<csg::Poly> cutPolys(const CarveDef& c, const BodyDef& b);
	public static List<csg.Poly> cutPolys(CarveDef c, BodyDef b) { throw new NotImplementedException("carve.cutPolys"); }
	// Where the cutter crosses the side-view plane at depth z: a convex polygon (design mm), or empty.
	// std::vector<V2> section(const Prism& p, double z);
	public static List<V2> section(Prism p, double z) { throw new NotImplementedException("carve.section"); }

	// Parts tilted out of the side view (BodyDef::tiltX, tiltY): the rotation, in design axes (x forward, y down, z the
	// gun's right), applied about the part's middle; and the side outline(s) of the tilted solid at depth z (absolute mm).
	// bool tilted(const BodyDef& b);
	public static bool tilted(BodyDef b) { throw new NotImplementedException("carve.tilted"); }
	// void tiltMatrix(const BodyDef& b, double R[3][3]);   (R from mat3(), filled)
	public static void tiltMatrix(BodyDef b, double[][] R) { throw new NotImplementedException("carve.tiltMatrix"); }
	// std::vector<std::vector<V2>> tiltSection(const BodyDef& b, double z);
	public static List<List<V2>> tiltSection(BodyDef b, double z) { throw new NotImplementedException("carve.tiltSection"); }
	// void tiltDepth(const BodyDef& b, double& z0, double& z1);   // the depth the tilted part spans
	public static void tiltDepth(BodyDef b, out double z0, out double z1) { throw new NotImplementedException("carve.tiltDepth"); }

	// A hollow part (BodyDef::hollow): its inside, as convex pieces (design mm), and the depth it spans (absolute mm).
	// Empty when not hollow (or round, or leaned).
	// bool hollowOn(const BodyDef& b);
	public static bool hollowOn(BodyDef b) { throw new NotImplementedException("carve.hollowOn"); }
	// std::vector<V2> hollowInside(const BodyDef& b);                // the inner outline (one loop)
	public static List<V2> hollowInside(BodyDef b) { throw new NotImplementedException("carve.hollowInside"); }
	// std::vector<std::vector<V2>> hollowPieces(const BodyDef& b);    // ...cut into convex pieces
	public static List<List<V2>> hollowPieces(BodyDef b) { throw new NotImplementedException("carve.hollowPieces"); }
	// void hollowDepth(const BodyDef& b, double& z0, double& z1);
	public static void hollowDepth(BodyDef b, out double z0, out double z1) { throw new NotImplementedException("carve.hollowDepth"); }

	// The part through its thickness. Empty for a plain slab (no carves, not round).
	// std::vector<Slice> slices(const BodyDef& b, int maxSlices = 16);
	public static List<Slice> slices(BodyDef b, int maxSlices = 16) { throw new NotImplementedException("carve.slices"); }
	// std::vector<std::vector<V2>> convexPieces(const std::vector<V2>& loop);   // any simple loop in convex pieces (ear clipping, then merged)
	public static List<List<V2>> convexPieces(List<V2> loop) { throw new NotImplementedException("carve.convexPieces"); }
	// void splitHoles(std::vector<std::vector<V2>>& loops, std::vector<std::vector<V2>>& cav);   // loops inside loops: holes into cav
	public static void splitHoles(List<List<V2>> loops, List<List<V2>> cav) { throw new NotImplementedException("carve.splitHoles"); }

	// Area, centroid and polar second moment (about the centroid) of `outline` minus `cav` (mm, mm^2, mm^4).
	// bool material(const std::vector<V2>& outline, const std::vector<std::vector<V2>>& cav, double& area, V2& c, double& J);
	// (area, c and J are written only when it returns true)
	public static bool material(List<V2> outline, List<List<V2>> cav, ref double area, ref V2 c, ref double J) { throw new NotImplementedException("carve.material"); }

	// bool inConvex(const std::vector<V2>& poly, V2 p);  // either winding
	public static bool inConvex(List<V2> poly, V2 p) { throw new NotImplementedException("carve.inConvex"); }
	// double volume(const BodyDef& b);                  // mm^3 of material left, carves taken out
	public static double volume(BodyDef b) { throw new NotImplementedException("carve.volume"); }

	// Keep carves with a part through edits: moved by (dx, dy); mirrored about x = ax (flipX) or y = ay (flipY).
	// void moveCarves(BodyDef& b, double dx, double dy);
	public static void moveCarves(BodyDef b, double dx, double dy) { throw new NotImplementedException("carve.moveCarves"); }
	// void mirrorCarves(BodyDef& b, V2 a, V2 c);    // mirrored across the side-view line a-c
	public static void mirrorCarves(BodyDef b, V2 a, V2 c) { throw new NotImplementedException("carve.mirrorCarves"); }
	// void flipCarvesZ(BodyDef& b);                  // mirrored across the part's middle plane (side to side)
	public static void flipCarvesZ(BodyDef b) { throw new NotImplementedException("carve.flipCarvesZ"); }
	// void rethick(BodyDef& b, double oldThick);     // carves on a face stay on that face when the thickness changes
	public static void rethick(BodyDef b, double oldThick) { throw new NotImplementedException("carve.rethick"); }

	// ---------------------------------------------------------------- round.cpp
	// RoundAxis roundAxis(const BodyDef& b);
	public static RoundAxis roundAxis(BodyDef b) { throw new NotImplementedException("carve.roundAxis"); }
	// std::vector<V2> roundProfile(const BodyDef& b, const RoundAxis& ax);  // (along, radius) stations, front to back; a step is two
	//                                                                      // stations at the same place
	public static List<V2> roundProfile(BodyDef b, RoundAxis ax) { throw new NotImplementedException("carve.roundProfile"); }
	// Its cross-section for a radius of 1: points (up, toward the near side), round the axis. `segs` for circles.
	// Wedges (sweep < 360) include the axis point. `smooth` (if given) marks points on curves, for shading.
	// std::vector<V2> roundShape(const BodyDef& b, int segs, std::vector<char>* smooth = nullptr);   (smooth: flags)
	public static List<V2> roundShape(BodyDef b, int segs, List<bool> smooth = null) { throw new NotImplementedException("carve.roundShape"); }
	// void syncRound(BodyDef& b);                                          // a round part's thickness is its width across
	public static void syncRound(BodyDef b) { throw new NotImplementedException("carve.syncRound"); }
	// std::vector<std::vector<V2>> roundSection(const BodyDef& b, double dz);  // side outline(s) at depth dz from its middle
	public static List<List<V2>> roundSection(BodyDef b, double dz) { throw new NotImplementedException("carve.roundSection"); }
}
