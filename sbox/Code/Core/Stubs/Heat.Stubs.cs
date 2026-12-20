// Stubs for the functions heat.hpp declares (Heat.Types.cs has its types). Each is replaced by its translation from
// heat.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class heat {
	// ---------------------------------------------------------------- heat.cpp
	// MatHeat matHeat(const std::string& material);
	public static MatHeat matHeat(string material) { throw new NotImplementedException("heat.matHeat"); }
	// double partMassKg(const BodyDef& b);
	public static double partMassKg(BodyDef b) { throw new NotImplementedException("heat.partMassKg"); }

	// energy weapons
	// Energy energy(const Design& d);
	public static Energy energy(Design d) { throw new NotImplementedException("heat.energy"); }
	// a shot (frac 1) or a beam's slice of a second (frac dt): may it fire? Fires and Fizzles add the heat.
	// Shot shoot(State& s, const Energy& e, const EnergyDef& def, double frac = 1);
	public static Shot shoot(ref State s, Energy e, EnergyDef def, double frac = 1) { throw new NotImplementedException("heat.shoot"); }
	// void cool(State& s, const Energy& e, double dt);
	public static void cool(ref State s, Energy e, double dt) { throw new NotImplementedException("heat.cool"); }

	// a railgun
	// Rail rail(const Design& d, double heatPct = 0);
	public static Rail rail(Design d, double heatPct = 0) { throw new NotImplementedException("heat.rail"); }

	// guns
	// Barrel barrel(const Design& d);
	public static Barrel barrel(Design d) { throw new NotImplementedException("heat.barrel"); }
}
