// Gunsmith3D - How a shot and a moving part sound, worked out from the gun (types from shotsound.hpp; the functions are
// in ShotSound.cs and Stubs/ShotSound.Stubs.cs; no audio here; app/audio.cpp plays it).
//
// The recordings are the owner's: a .380 pistol (the "pistol" set) and an AR-15 (the "rifle" set). A shot is a blend of
// the two, chosen by the cartridge's energy, each recording pitched for how big the round is compared with the one it
// was recorded from (bigger is lower, and plays longer, so its echo rings on). A bullet faster than sound adds the
// crack; a short barrel with a lot of energy behind it adds blast. Nothing here knows what kind of gun it is.
namespace PolyGun;

public partial struct ShotMix {
	public float pistolGain = 0, pistolPitch = 1;   // the .380 recordings
	public float rifleGain = 0, riflePitch = 1;     // the AR-15 recordings
	public float crackGain = 0;                     // the supersonic crack, layered on
	public float boomGain = 0, boomPitch = 1;       // made up: the low thump that gives a shot its weight
	public float tailGain = 0, tailPitch = 1;       // made up: the echo off a covered range (the pistol recordings are cut
	                                                // short, before the brass catcher's clang; this is their tail)
	public double energy = 0, blast = 1;            // (for the record: muzzle energy J, blast factor)
	public ShotMix() { }
}

public partial struct ActionMix {
	public float gain = 0.8f, pitch = 1;
	public ActionMix() { }
	public ActionMix(float gain, float pitch) { this.gain = gain; this.pitch = pitch; }
}

public static partial class G {
	// The recordings' own cartridges (muzzle energy, J) and moving part (kg): what pitch 1 means
	public const double SHOT_PISTOL_REF_J = 270;    // .380 ACP from the Thunder
	public const double SHOT_RIFLE_REF_J = 1700;    // 5.56 from the AR-15
	public const double ACTION_REF_KG = 0.25;       // the Thunder's slide
}
