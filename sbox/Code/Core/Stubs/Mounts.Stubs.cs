// Stubs for the functions mounts.hpp declares (Mounts.Types.cs has its constants). Each is replaced by its translation
// from mounts.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class mounts {
	// ---------------------------------------------------------------- mounts.cpp
	// A rail from a to b (side view, design mm) whose mounting face looks `face` way (RailDef), its middle at depth z.
	// On top or underneath, a -> b is the surface it stands on (it rises 9.4 mm from it); on a side, its middle line.
	// Real geometry: the bar, the cross slots and the dovetail grooves are cuts, so it shows and collides as it is.
	// BodyDef makeRail(V2 a, V2 b, int face, double z);
	public static BodyDef makeRail(V2 a, V2 b, int face, double z) { throw new NotImplementedException("makeRail"); }
	// The same rail again after its ends or face changed (keeps its id, name, look, base, weld and mounts)
	// void regenRail(BodyDef& rail);   (rail changed in place)
	public static void regenRail(BodyDef rail) { throw new NotImplementedException("regenRail"); }
	// Where its slots are: distance of each slot's middle from a, along a -> b (mm)
	// std::vector<double> railSlots(const BodyDef& rail);
	public static List<double> railSlots(BodyDef rail) { throw new NotImplementedException("railSlots"); }
	// int railSlotCount(double length);
	public static int railSlotCount(double length) { throw new NotImplementedException("railSlotCount"); }
	// The depth (z) a side rail sits at on this base part, so it lies on its side face
	// double sideRailZ(const BodyDef& base, int face);
	public static double sideRailZ(BodyDef @base, int face) { throw new NotImplementedException("sideRailZ"); }
	// Common attachment point types (the player can type any other): attachments fit points with the same type
	// const std::vector<std::string>& commonMountTypes();
	public static List<string> commonMountTypes() { throw new NotImplementedException("commonMountTypes"); }

	// carried along when a part moves, turns or is scaled (with the outline)
	// void moveMounts(BodyDef& d, double dx, double dy);   (d changed in place)
	public static void moveMounts(BodyDef d, double dx, double dy) { throw new NotImplementedException("moveMounts"); }
	// void rotateMounts(BodyDef& d, V2 c, double deg);   (d changed in place)
	public static void rotateMounts(BodyDef d, V2 c, double deg) { throw new NotImplementedException("rotateMounts"); }
}
