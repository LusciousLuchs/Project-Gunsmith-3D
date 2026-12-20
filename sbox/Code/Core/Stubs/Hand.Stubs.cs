// Stubs for the functions hand.hpp declares (Hand.Types.cs has its types and inline functions). Each is replaced by its
// translation from hand.cpp, which then removes the stub here. The signatures are the contract.
// DigitPose is a record class: a `DigitPose out[DIGIT_COUNT]` is a DigitPose[] of DIGIT_COUNT the function fills (with
// copies: `out[d] = p` in C++ copies the pose).
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- hand.cpp
	// const char* digitName(int d);   // "Thumb", "Index", ...
	public static string digitName(int d) { throw new NotImplementedException("digitName"); }
	// const char* handPresets();      // "\0"-separated: the preset names, in preset-id order
	public static string handPresets() { throw new NotImplementedException("handPresets"); }
	// const char* handPresetId(int i);
	public static string handPresetId(int i) { throw new NotImplementedException("handPresetId"); }
	// The pose of the digits as posed, or a preset that suits the hand ("firing" holds the trigger, "support" wraps). With
	// the gun given, a hand that hasn't been posed gets its fingers closed round what it holds: cradling a part
	// (cradleDigits) or round a grip (gripDigits; triggerOn: the firing hand's index finger on the trigger, else along the
	// frame; other: the other hand, when both are on one grip; a support hand takes the gun's firing hand by default).
	// void digitsOf(const HandHold& h, const std::string& which, DigitPose out[DIGIT_COUNT], const Design* d = nullptr, bool triggerOn = true,
	//               const HandHold* other = nullptr);
	public static void digitsOf(HandHold h, string which, DigitPose[] @out, Design d = null, bool triggerOn = true, HandHold other = null) { throw new NotImplementedException("digitsOf"); }
	// A cradling hand's digits: each finger curled from straight until it meets the part, or its tip reaches the part's top
	// edge (it doesn't hook over the top); the thumb likewise up the near side. Cached by the hold and the part's shape.
	// void cradleDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT]);
	public static void cradleDigits(Design d, HandHold h, int side, DigitPose[] @out) { throw new NotImplementedException("cradleDigits"); }
	// A hand round a grip (not cradling): each finger closes until it meets the grip or the other hand's fingers; the
	// firing hand's index finger on the trigger (or straight along the frame above it, triggerOn false); the firing thumb
	// round the back onto the far side, high; a support hand's thumb forward along its own side, under it. Cached.
	// void gripDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT], bool triggerOn = true, const HandHold* other = nullptr);
	public static void gripDigits(Design d, HandHold h, int side, DigitPose[] @out, bool triggerOn = true, HandHold other = null) { throw new NotImplementedException("gripDigits"); }
	// The part a trigger finger goes on: a control worked as the trigger (the fire key, or a trigger control), else the
	// fire control group's part; -1 with none. triggerSpot: where the finger's pad goes on it (the front of its blade,
	// two thirds of the way down; design mm), and its top.
	// int triggerPart(const Design& d);
	public static int triggerPart(Design d) { throw new NotImplementedException("triggerPart"); }
	// bool triggerSpot(const Design& d, double& x, double& y, double& z, double* top = nullptr);
	// (x, y, z and top are written only when it returns true; the form without top is in Hand.Types.cs)
	public static bool triggerSpot(Design d, ref double x, ref double y, ref double z, ref double top) { throw new NotImplementedException("triggerSpot"); }
	// void applyHandPreset(HandHold& h, const std::string& which, const std::string& preset);
	public static void applyHandPreset(HandHold h, string which, string preset) { throw new NotImplementedException("applyHandPreset"); }
	// (0.10.29) Holds worked out from the gun's shape (not its type): the firing hand round whatever grip or stock wrist
	// sits a trigger's reach behind the trigger (or behind the breech, with none drawn), at the angle that wraps the hand
	// round it; a stock's butt where the gun runs on well behind the hand and stands tall enough; the support hand under
	// the fore-end of a shouldered or long gun, else on the grip with the firing hand, thumbs forward. False if no grip.
	// bool autoHolds(Design& d);
	public static bool autoHolds(Design d) { throw new NotImplementedException("autoHolds"); }
	// The grip line's angle that wraps a firing hand best round the gun at this spot, within `spread` degrees of `near`.
	// double fitGripAngle(const Design& d, V2 at, double near = 110, double spread = 60);
	public static double fitGripAngle(Design d, V2 at, double near = 110, double spread = 60) { throw new NotImplementedException("fitGripAngle"); }
	// The support hand on the grip below the firing hand, thumbs forward (a handgun's two-handed hold); resting in the
	// palm under the gun well ahead of the firing hand (a fore-end); or whichever suits the gun (a stock or a long gun:
	// the fore-end). False (s untouched) if there's nowhere for it.
	// bool supportOnGrip(const Design& d, HandHold& s);
	public static bool supportOnGrip(Design d, HandHold s) { throw new NotImplementedException("supportOnGrip"); }
	// bool supportUnderForeEnd(const Design& d, HandHold& s);
	public static bool supportUnderForeEnd(Design d, HandHold s) { throw new NotImplementedException("supportUnderForeEnd"); }
	// (0.10.30) lying prone with the gun rested (a bipod, a bag): the support hand back under the stock near the butt,
	// as a shooter squeezes a rear bag; false when there's no butt
	// bool supportUnderButt(const Design& d, HandHold& s);
	public static bool supportUnderButt(Design d, HandHold s) { throw new NotImplementedException("supportUnderButt"); }
	// bool usualSupport(const Design& d, HandHold& s);
	public static bool usualSupport(Design d, HandHold s) { throw new NotImplementedException("usualSupport"); }
	// std::vector<HandBone> handBones(const DigitPose digits[DIGIT_COUNT]);
	public static List<HandBone> handBones(DigitPose[] digits) { throw new NotImplementedException("handBones"); }
	// HV handWrist();                 // where the wrist joint is, in hand space
	public static HV handWrist() { throw new NotImplementedException("handWrist"); }
	// How far each joint of a digit goes, like a real hand (degrees): [0] spread, [1..3] the bends from the base, [4] the
	// thumb's swing across the palm.
	// void digitLimits(int digit, double lo[5], double hi[5]);   (lo, hi: double[5], filled)
	public static void digitLimits(int digit, double[] lo, double[] hi) { throw new NotImplementedException("digitLimits"); }
	// void clampDigit(int digit, DigitPose& p);
	public static void clampDigit(int digit, DigitPose p) { throw new NotImplementedException("clampDigit"); }
	// Moves one digit, within its limits, so its tip comes as near `target` (hand space) as it can; the others stay. Small
	// moves are preferred, so the rest of its pose is kept where it doesn't need to change. Returns the distance left (mm).
	// double reachDigit(DigitPose digits[DIGIT_COUNT], int digit, HV target, int iterations = 30);
	public static double reachDigit(DigitPose[] digits, int digit, HV target, int iterations = 30) { throw new NotImplementedException("reachDigit"); }
	// HV digitTip(const DigitPose digits[DIGIT_COUNT], int digit);
	public static HV digitTip(DigitPose[] digits, int digit) { throw new NotImplementedException("digitTip"); }
	// The same for any joint: the end of bone `seg` (0 the first knuckle past the base, 2 the tip), moving only the joints
	// before it (and the spread; the thumb's swing too), so a knuckle can be placed and the rest of the finger kept.
	// double reachJoint(DigitPose digits[DIGIT_COUNT], int digit, int seg, HV target, int iterations = 30);
	public static double reachJoint(DigitPose[] digits, int digit, int seg, HV target, int iterations = 30) { throw new NotImplementedException("reachJoint"); }
	// HV digitJoint(const DigitPose digits[DIGIT_COUNT], int digit, int seg);
	public static HV digitJoint(DigitPose[] digits, int digit, int seg) { throw new NotImplementedException("digitJoint"); }
	// armDir: the way the forearm leaves the wrist (hand space, toward the elbow): the wrist bends to meet it.
	// HandSurface handSurface(const DigitPose digits[DIGIT_COUNT], double cell = 2.5, HV armDir = {-1, 0, 0});
	// (the form without armDir is in Hand.Types.cs)
	public static HandSurface handSurface(DigitPose[] digits, double cell, HV armDir) { throw new NotImplementedException("handSurface"); }
	// V2 wristOff(double angleDeg);   // where the wrist is for a hand round this grip line: off the side away from the gun
	public static V2 wristOff(double angleDeg) { throw new NotImplementedException("wristOff"); }
	// void gunSpan(const Design& d, V2 at, const std::string& part, double& zc, double& half);   // the gun's width where a hand holds it
	public static void gunSpan(Design d, V2 at, string part, out double zc, out double half) { throw new NotImplementedException("gunSpan"); }
	// HandFrame handFrame(const Design& d, const HandHold& h, int side);   // side: +1 the firing hand (the gun's right), -1 support
	public static HandFrame handFrame(Design d, HandHold h, int side) { throw new NotImplementedException("handFrame"); }
	// Which way the elbow points for this hold, in the body's frame (forward, up, right): down and out to the side, back a
	// little; a hand cradling a fore-end keeps its elbow down under the gun (not winged out); the firing hand of a gun in the
	// shoulder raises its elbow out to the side, about level with the shoulder.
	// void elbowPole(const HandHold& h, int side, double out[3], bool shouldered = false, int stance = 0);   // stance: core stance.hpp STANCE_*
	public static void elbowPole(HandHold h, int side, double[] @out, bool shouldered = false, int stance = 0) { throw new NotImplementedException("elbowPole"); }
}
