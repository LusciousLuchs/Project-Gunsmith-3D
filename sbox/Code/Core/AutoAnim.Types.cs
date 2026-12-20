// Gunsmith3D - animations made for you (types from autoanim.hpp; the functions are in AutoAnim.cs and
// Stubs/AutoAnim.Stubs.cs): working the action, reloading, inspecting, with the hands kept out of the gun.
//
// The hands are taken as their finger and palm bones (round, about a finger thick) placed where the hold puts them on
// the gun (core hand.cpp handFrame); the gun as its parts' outlines and thicknesses. A hand that grips gets its fingers
// curled until they touch the part, no further; a hand moving between keys that would pass through the gun is lifted
// off the gun's side for that stretch. The result is played through the physics to check it does the job (the action
// opens as far as the plain way opens it and comes home; a fresh magazine seats), trying a longer, slower pull if not.
// No graphics here.
namespace PolyGun;

public partial struct AutoAnimReport {
	public bool ok = false;          // made, and it did its job in the physics
	public string note = "";         // what it did, or why it couldn't (plain words for the player)
	public int clipsBefore = 0;      // bits of hand inside the gun over the whole animation, the plain way (where there is one)
	public int clipsAfter = 0;       // ...and in the one made here
	public double opened = 0;        // mm the action opened when played (working the action)
	public double needed = 0;        // ...and what the plain way opens it
	public bool bodyChecked = false; // (0.10.0) the arms, head and body were checked against the gun as it moves
	public int bodyHits = 0;         // ...spots where a moving part still meets them (0 = clear)
	public AutoAnimReport() { }
}

// (0.10.0) the body the animations are checked against: the shoulders (forward, up, right of the aiming eye, mm) and the
// arms' lengths, [0] the firing (right) arm, [1] the support arm. The mannequin's unless the app sets the player's own.
public partial record class AnimBody : ICloneable<AnimBody> {
	public double[][] shoulder = { new double[] { -140, -215, 153 }, new double[] { -140, -215, -217 } };
	public double[] upper = { 320, 320 }, fore = { 290, 290 };
	AnimBody ICloneable<AnimBody>.Clone() {
		var c = this with { };
		c.shoulder = new double[][] { shoulder[0].ToArray(), shoulder[1].ToArray() };
		c.upper = upper.ToArray();
		c.fore = fore.ToArray();
		return c;
	}
}

public static partial class G {
	// Animation autoAnimate(const Design& d, const std::string& slot, AutoAnimReport* rep = nullptr);   (without the report;
	// the full form is in Stubs/AutoAnim.Stubs.cs, then AutoAnim.cs)
	public static Animation autoAnimate(Design d, string slot) => autoAnimate(d, slot, out _);
}
