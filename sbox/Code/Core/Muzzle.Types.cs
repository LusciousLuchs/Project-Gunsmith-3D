// Muzzle loaders and percussion caps (types from muzzle.hpp; the functions are in Muzzle.cs and Stubs/Muzzle.Stubs.cs).
// (0.10.2, the owner's: "muzzle loaders with powder and ball and percussion caps, which should be standardised, and paper
// cartridges; variable calibre rather than a set ammo type; being soft lead, a slightly larger ball should still fit").
//
// A barrel loaded from the muzzle (BarrelDef::kind "muzzle") has no chamber: a breech plug closes its back end. Its load
// is worked out here from the bore, the powder and the ball, not picked from a list, and handed to the rest of the game
// as an ordinary Cartridge (kind "muzzle") so firing, recoil, sound and the range need nothing special. Loading is done
// by hand, step by step (powder, ball, ram, cap), each taking its time; mistakes (no ball, two charges, a ball not rammed
// home, a ball down a dry barrel) do what they would. Caps come in the standard sizes; the nipple takes one size.
namespace PolyGun;

public static partial class muzzle {

	public partial struct CapSize {
		public string id; public string name; public double dia; public double seconds; public double misfire;
		public CapSize(string id, string name, double dia, double seconds, double misfire) { this.id = id; this.name = name; this.dia = dia; this.seconds = seconds; this.misfire = misfire; }
	}
	public partial struct Caliber {
		public string name; public double mm;
		public Caliber(string name, double mm) { this.name = name; this.mm = mm; }
	}

	public partial struct Fit {
		public double over = 0;        // mm the ball (with its patch) is bigger than the bore (< 0: windage, it rattles)
		public bool goes = true;       // it can be started down the bore at all
		public double rams = 1;        // how much longer it takes to ram (tight is slow)
		public double loss = 1;        // share of the speed it keeps (gas blows past a loose ball)
		public double spread = 0;      // radians either way (smoothbore, a ball the rifling doesn't take, windage)
		public bool grips = true;      // the rifling takes it (spins it)
		public string words = "";      // in game terms
		public Fit() { }
	}

	// enum Step { Powder, Ball, Paper, Ram, Cap, Cock, PullBall, STEPS };   (steps are ints: Sim::LoadStep::kind)
	public const int Powder = 0, Ball = 1, Paper = 2, Ram = 3, Cap = 4, Cock = 5, PullBall = 6, STEPS = 7;
}
