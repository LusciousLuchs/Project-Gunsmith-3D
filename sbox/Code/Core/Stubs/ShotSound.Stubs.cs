// Stubs for the functions shotsound.hpp declares (ShotSound.Types.cs has its types). Each is replaced by its translation
// from shotsound.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- shotsound.cpp
	// energy J, bullet speed m/s, barrel length mm (face to muzzle; <= 0 if unknown)
	// ShotMix shotMix(double energy, double velocity, double barrelMm);
	public static ShotMix shotMix(double energy, double velocity, double barrelMm) { throw new NotImplementedException("shotMix"); }
	// ShotMix shotMix(const Cartridge& c, double barrelMm);
	public static ShotMix shotMix(Cartridge c, double barrelMm) { throw new NotImplementedException("shotMix"); }

	// The made-up layers, mono float samples at `rate` (variant 0..2 differ a little). Built once, pitched when played.
	// std::vector<float> synthBoom(int variant, int rate);
	public static List<float> synthBoom(int variant, int rate) { throw new NotImplementedException("synthBoom"); }
	// std::vector<float> synthTail(int variant, int rate);
	public static List<float> synthTail(int variant, int rate) { throw new NotImplementedException("synthTail"); }

	// A part of the action slamming home or a case flying out: mass kg of what moved, its speed m/s (<0 if unknown)
	// ActionMix actionMix(double massKg, double speed);
	public static ActionMix actionMix(double massKg, double speed) { throw new NotImplementedException("actionMix"); }
}
