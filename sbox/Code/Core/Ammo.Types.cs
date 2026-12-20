// Ammunition (types from ammo.hpp; the functions are in Ammo.cs and Stubs/Ammo.Stubs.cs). (0.10.31, the owner's list:
// "propellant types: black powder (lots of smoke, fouling that builds up shot by shot and makes actions stick, slower
// and weaker, sparks), smokeless powders of different burn rates, cordite (hot, wears the bore)"; "case materials: brass,
// copper and steel cases with their own friction and spring-back"; "badly designed cartridges are unreliable: weak or
// overpressure loads, thin case walls: misfires, split cases, pierced primers, and an overloaded round can burst";
// "badly designed guns fail: a .50 BMG in a straight blowback should not survive: case ruptures, cracked slides and
// bolts, blown-out chambers, from the pressure and the parts' strength").
//
// Everything here is off for older cartridges: powder "" keeps the velocity as typed in any barrel, a brass case at the
// usual charge and walls never splits, sticks or bursts in a gun that holds it. What still applies to every gun is what
// was always true of the design: an unsupported case in a breech that opens under pressure (the rupture check) and a
// breech slamming into its stop far faster than its material takes (the crack check); no example comes near either.
namespace PolyGun;

public static partial class ammo {

	public partial struct Powder {
		public string id; public string name; public string blurb;
		public double strength;   // energy from the same charge against modern smokeless (black powder much less)
		public double durK;       // how long its push lasts against the gun's usual pressure time (slow powders push longer)
		public double falloff;    // how fast the pressure falls along the bore (fast powders: high near the chamber, little at a far port)
		public double burnR;      // how far down the bore (bore volume / case volume) before it has mostly burnt; 0: always all
		public double fouling;    // fouling left a shot
		public double heatK;      // barrel heat a shot against the usual
		public double flashK;     // muzzle flash
		public double smoke;      // smoke a shot (0..1)
		public double wear;       // bore wear a shot
		// id, name, blurb, strength, durK, falloff, burnR, fouling, heatK, flashK, smoke, wear
		public Powder(string id, string name, string blurb, double strength, double durK, double falloff, double burnR, double fouling, double heatK, double flashK, double smoke, double wear) {
			this.id = id; this.name = name; this.blurb = blurb; this.strength = strength; this.durK = durK; this.falloff = falloff; this.burnR = burnR;
			this.fouling = fouling; this.heatK = heatK; this.flashK = flashK; this.smoke = smoke; this.wear = wear;
		}
	}

	public partial struct CaseMat {
		public string id; public string name; public string blurb;
		public double stick;      // how hard it grips the chamber once fired (brass springs back: 1)
		public double strength;   // how much it holds against brass
		public uint color;        // RGBA
		public CaseMat(string id, string name, string blurb, double stick, double strength, uint color) {
			this.id = id; this.name = name; this.blurb = blurb; this.stick = stick; this.strength = strength; this.color = color;
		}
	}
}
