// Gunsmith3D - heat (types from heat.hpp; the functions are in Heat.cs and Stubs/Heat.Stubs.cs). (0.9.24, the owner's:
// "all weapons, even guns, need cooling; too hot and the weapon fails; too hot and it melts and breaks, especially
// plasma; heat should be the biggest challenge of energy weapons").
//
// Energy weapons: every shot leaves waste heat in the gun (more for the inefficient kinds: plasma most). The heat is a
// percentage of what the gun can take: its parts' mass x their material's heat capacity holds it, their surface sheds
// it (better for materials that carry heat well, three times for parts marked as heat sinks). At 100% the safety
// cut-out stops it until it's down to 40%; with the cut-out off it keeps firing, misfires more and more, and past its
// melting point (set by the emitter's material: the breech's chamber part) it melts and is broken.
// Guns: the barrel (the chamber part and everything welded to it) warms by a share of each shot's energy and cools
// slowly. Hot (350 C) shots wander; past 500 C it starts refusing to fire until it cools; past 750 C the barrel is ruined.
namespace PolyGun;

public static partial class heat {
	public partial struct MatHeat {   // J/(kg K), W/(m K), how much hotter than steel it melts (1)
		public double cp; public double cond; public double melt;
		public MatHeat(double cp, double cond, double melt) { this.cp = cp; this.cond = cond; this.melt = melt; }   // {cp, cond, melt}
	}

	// energy weapons --------------------------------------------------------------------------------------------------
	public partial struct Energy {
		public double eff = 0.4;          // share of the energy that becomes the shot
		public double perShot = 0;        // heat % a shot (a beam: a second of it)
		public double capacity = 0;       // J per % of heat (the whole gun)
		public double cool = 0;           // per second: the share of its heat it sheds
		public double meltAt = 160;       // heat % at which it melts
		public int shotsToCutout = 0;     // from cold, firing flat out (a beam: tenths of a second)
		public double coolSeconds = 0;    // from 100% down to 40%
		public Energy() { }
	}
	public partial struct State {
		public double heat = 0; public bool venting = false, melted = false; public uint rng = 0x9E3779B9u;
		public State() { }
	}
	public enum Shot { Fires, Blocked, Fizzles }

	// a railgun --------------------------------------------------------------------------------------------------------
	public partial struct Rail {
		public double lengthMm = 0;       // the rails: breech face to muzzle
		public int coils = 0;             // parts marked magnet
		public double superFrac = 0;      // the share of them that superconduct
		public double eff = 0;            // at this heat
		public double velocity = 0;       // m/s
		public double joules = 0;         // the slug's energy
		public int shots = 0;             // a battery's worth (at most the slugs a magazine holds)
		public Rail() { }
	}

	// guns --------------------------------------------------------------------------------------------------------------
	public partial struct Barrel { public double perShot; public double cool; public double massKg; }   // C a shot, share shed a second
	public const double AMBIENT = 20, HOT = 350, FAILS = 500, RUINED = 750;
}
