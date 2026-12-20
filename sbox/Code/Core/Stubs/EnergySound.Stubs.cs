// Stubs for the functions energysound.hpp declares (EnergySound.Types.cs has its constants). Each is replaced by its
// translation from energysound.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class esound {
	// ---------------------------------------------------------------- energysound.cpp
	// which: "bolt" (a laser bolt), "scatter" (a spread of them), "plasma", "beam" (one second that loops seamlessly),
	// "beamoff" (the beam letting go), "empty" (nothing left: a soft click and a low two-note blip), "swapout" (the
	// battery unlatched and pulled), "swapin" (a fresh one seated and charging up)
	// std::vector<float> make(const std::string& which);
	public static List<float> make(string which) { throw new NotImplementedException("make"); }
}
