// Gunsmith3D - the hand skeleton (types and inline functions from hand.hpp; the rest is in Hand.cs and
// Stubs/Hand.Stubs.cs): palm, thumb and four fingers, each with three joints that bend, and a spread.
// This is the framework a modelled hand attaches to: every bone has a name (thumb_01 .. pinky_03, palm), a start, an
// end and an up direction, so a skinned mesh can follow it. No graphics here.
//
// Hand space, millimetres: origin in the middle of the palm; x along the fingers when the hand is flat; y out of the
// palm (the way the fingers curl); z along the knuckles, from the index finger toward the little finger.
namespace PolyGun;

public partial struct HV {
	public double x, y, z;
	public HV(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }   // {x, y, z}
	public override string ToString() => sprintf("(%g, %g, %g)", x, y, z);
}

public partial struct HandBone {
	public string name = "";        // thumb_01, index_02, ..., palm_index (the palm's long bones), wrist
	public int digit = -1, seg = 0; // DIGIT_THUMB .. DIGIT_PINKY (-1: the palm), and which joint from the base (0..2)
	public HV a, b, up;             // start (the joint), end, and the bone's up (the back of the finger)
	public double radius = 9;       // mm, for a simple stand-in drawing
	public HandBone() { }
}

// The hand's skin as one smooth surface (hand space, mm): the palm and every finger blended where they meet, each
// finger tapering to a rounded tip, the fingers kept apart from each other. Triangles wound outward; `digit` says which
// digit each corner belongs to (-1 the palm), for highlighting one. Built in a few milliseconds; cache it by pose.
public partial record class HandSurface : ICloneable<HandSurface> {
	public List<float> v = new(), n = new();
	public List<uint> idx = new();
	public List<sbyte> digit = new();
	HandSurface ICloneable<HandSurface>.Clone() {
		var c = this with { };
		c.v = copyList(v); c.n = copyList(n);
		c.idx = copyList(idx);
		c.digit = copyList(digit);
		return c;
	}
}

// ---------------------------------------------------------------- the hand on the gun (gun millimetres, 3D)
// The hand's frame where a HandHold puts it: the palm against the side of whatever is held there, the knuckles along
// the grip line (index finger at its upper / forward end), the fingers reaching across, curling over the far side.
// A point in hand space p sits at o + X p.x + Y p.y + Z p.z (design mm: y runs down, z toward the gun's right).
public partial struct HandFrame { public bool on; public HV o, X, Y, Z; }

public static partial class G {
	// inline HV handToGun(const HandFrame& f, HV p)
	public static HV handToGun(HandFrame f, HV p) {
		return new HV(f.o.x + f.X.x * p.x + f.Y.x * p.y + f.Z.x * p.z, f.o.y + f.X.y * p.x + f.Y.y * p.y + f.Z.y * p.z, f.o.z + f.X.z * p.x + f.Y.z * p.y + f.Z.z * p.z);
	}

	// Overloads standing in for C++ default arguments that C# can't take (the full forms are in Stubs/Hand.Stubs.cs, then Hand.cs).
	// HandSurface handSurface(const DigitPose digits[DIGIT_COUNT], double cell = 2.5, HV armDir = {-1, 0, 0});
	public static HandSurface handSurface(DigitPose[] digits, double cell = 2.5) => handSurface(digits, cell, new HV(-1, 0, 0));
	// bool triggerSpot(const Design& d, double& x, double& y, double& z, double* top = nullptr);  (without top)
	public static bool triggerSpot(Design d, ref double x, ref double y, ref double z) { double top = 0; return triggerSpot(d, ref x, ref y, ref z, ref top); }
}
