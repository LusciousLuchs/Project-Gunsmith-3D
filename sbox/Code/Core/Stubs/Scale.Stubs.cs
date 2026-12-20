// Stubs for the functions scale.hpp declares (it has no types). Each is replaced by its translation from scale.cpp,
// which then removes the stub here. The signatures are the contract.
// Gunsmith3D - scaling parts (the Scale tool, and fitting an action kit to another cartridge).
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- scale.cpp
	// Scales parts about c (design mm) by sx, sy in the side view and sz through the depth, with everything attached at
	// points on them (pins, welds, tracks, magazine wells, spring ends, the breech face and muzzle, hands), their cuts,
	// engravings, depth shaping and mass you set. With `corners` (one part), only those corners move.
	// void scaleParts(Design& D, const std::vector<int>& parts, V2 c, double sx, double sy, double sz, const std::vector<int>& corners = {});
	// (D changed in place; corners null = none)
	public static void scaleParts(Design D, List<int> parts, V2 c, double sx, double sy, double sz, List<int> corners = null) { throw new NotImplementedException("scaleParts"); }
}
