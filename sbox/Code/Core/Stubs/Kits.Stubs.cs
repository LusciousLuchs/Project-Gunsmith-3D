// Stubs for the functions kits.hpp declares (Kits.Types.cs has its types). Each is replaced by its translation
// from kits.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- kits.cpp
	// const std::vector<KitInfo>& actionKits();
	public static List<KitInfo> actionKits() { throw new NotImplementedException("actionKits"); }
	// Design kitDesign(const std::string& key);    // the kit's mechanism (the example it comes from, as it is)
	public static Design kitDesign(string key) { throw new NotImplementedException("kitDesign"); }

	// Everything in the design moved by (dx, dy) mm in the side view: outlines, cuts, mounts, engravings, meshes, joints,
	// the breech's points, the hands.
	// void translateDesign(Design& d, double dx, double dy);   (d changed in place)
	public static void translateDesign(Design d, double dx, double dy) { throw new NotImplementedException("translateDesign"); }
	// Adds `kit` to `D`, its breech face moved to `at`. Returns the index of the first part added (-1 if the kit is empty).
	// D's breech is replaced by the kit's (renamed); D's own pose stays unless it has no firing hand yet.
	// int insertKit(Design& D, const Design& kit, V2 at);   (D changed in place)
	public static int insertKit(Design D, Design kit, V2 at) { throw new NotImplementedException("insertKit"); }
	// A new gun still as it started (just the blank frame's bar, nothing else): a kit takes the bar's place, since the bar
	// sits right where an action's trigger and magazine go (measured: 9 of the 11 kits stopped working on it).
	// bool untouchedBlank(const Design& D);
	public static bool untouchedBlank(Design D) { throw new NotImplementedException("untouchedBlank"); }

	// A kit made for another cartridge: every part scaled by the ratio of the cartridges' overall lengths (about the breech
	// face), the distances in its settings with it (springs' lengths and coils, latches, cams, feed, cocking, hold-open,
	// gas, cylinder stroke), fitted magazines refitted to the new round, and the springs made stiffer or softer so they
	// soak up the new round's push on the scaled parts (`springK` multiplies that on top: 1 = as worked out).
	// Design fitKitTo(const Design& kit, const Cartridge& c, double springK = 1);
	public static Design fitKitTo(Design kit, Cartridge c, double springK = 1) { throw new NotImplementedException("fitKitTo"); }
	// double kitScale(const Design& kit, const Cartridge& c);     // that ratio
	public static double kitScale(Design kit, Cartridge c) { throw new NotImplementedException("kitScale"); }
	// double kitSpringScale(const Design& kit, const Cartridge& c);   // the springs' factor (before springK)
	public static double kitSpringScale(Design kit, Cartridge c) { throw new NotImplementedException("kitSpringScale"); }
}
