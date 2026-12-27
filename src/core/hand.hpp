// Gunsmith3D - the hand skeleton: palm, thumb and four fingers, each with three joints that bend, and a spread.
// This is the framework a modelled hand attaches to: every bone has a name (thumb_01 .. pinky_03, palm), a start, an
// end and an up direction, so a skinned mesh can follow it. No graphics here.
//
// Hand space, millimetres: origin in the middle of the palm; x along the fingers when the hand is flat; y out of the
// palm (the way the fingers curl); z along the knuckles, from the index finger toward the little finger.
#pragma once
#include "design.hpp"
#include <string>
#include <vector>

struct HV { double x = 0, y = 0, z = 0; };
struct HandBone {
    std::string name;       // thumb_01, index_02, ..., palm_index (the palm's long bones), wrist
    int digit = -1, seg = 0;  // DIGIT_THUMB .. DIGIT_PINKY (-1: the palm), and which joint from the base (0..2)
    HV a, b, up;             // start (the joint), end, and the bone's up (the back of the finger)
    double radius = 9;       // mm, for a simple stand-in drawing
};
const char* digitName(int d);   // "Thumb", "Index", ...
const char* handPresets();      // "\0"-separated: the preset names, in preset-id order
const char* handPresetId(int i);
// The pose of the digits as posed, or a preset that suits the hand ("firing" holds the trigger, "support" wraps). With
// the gun given, a hand that hasn't been posed gets its fingers closed round what it holds: cradling a part
// (cradleDigits) or round a grip (gripDigits; triggerOn: the firing hand's index finger on the trigger, else along the
// frame; other: the other hand, when both are on one grip; a support hand takes the gun's firing hand by default).
void digitsOf(const HandHold& h, const std::string& which, DigitPose out[DIGIT_COUNT], const Design* d = nullptr, bool triggerOn = true,
              const HandHold* other = nullptr);
// A cradling hand's digits: each finger curled from straight until it meets the part, or its tip reaches the part's top
// edge (it doesn't hook over the top); the thumb likewise up the near side. Cached by the hold and the part's shape.
void cradleDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT]);
// A hand round a grip (not cradling): each finger closes until it meets the grip or the other hand's fingers; the
// firing hand's index finger on the trigger (or straight along the frame above it, triggerOn false); the firing thumb
// round the back onto the far side, high; a support hand's thumb forward along its own side, under it. Cached.
void gripDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT], bool triggerOn = true, const HandHold* other = nullptr);
// The part a trigger finger goes on: a control worked as the trigger (the fire key, or a trigger control), else the
// fire control group's part; -1 with none. triggerSpot: where the finger's pad goes on it (the front of its blade,
// two thirds of the way down; design mm), and its top.
int triggerPart(const Design& d);
bool triggerSpot(const Design& d, double& x, double& y, double& z, double* top = nullptr);
void applyHandPreset(HandHold& h, const std::string& which, const std::string& preset);
// (0.10.29) Holds worked out from the gun's shape (not its type): the firing hand round whatever grip or stock wrist
// sits a trigger's reach behind the trigger (or behind the breech, with none drawn), at the angle that wraps the hand
// round it; a stock's butt where the gun runs on well behind the hand and stands tall enough; the support hand under
// the fore-end of a shouldered or long gun, else on the grip with the firing hand, thumbs forward. False if no grip.
bool autoHolds(Design& d);
// The grip line's angle that wraps a firing hand best round the gun at this spot, within `spread` degrees of `near`.
double fitGripAngle(const Design& d, V2 at, double near = 110, double spread = 60);
// The support hand on the grip below the firing hand, thumbs forward (a handgun's two-handed hold); resting in the
// palm under the gun well ahead of the firing hand (a fore-end); or whichever suits the gun (a stock or a long gun:
// the fore-end). False (s untouched) if there's nowhere for it.
bool supportOnGrip(const Design& d, HandHold& s);
bool supportUnderForeEnd(const Design& d, HandHold& s);
// (0.10.30) lying prone with the gun rested (a bipod, a bag): the support hand back under the stock near the butt,
// as a shooter squeezes a rear bag; false when there's no butt
bool supportUnderButt(const Design& d, HandHold& s);
bool usualSupport(const Design& d, HandHold& s);
// (0.10.37) a pistol stance (PSTYLE_*) taken up: the style kept on the gun, the body's holds worked out again from it,
// and the support hand where the style puts it: off the gun as a fist (duelling on the hip, one hand at the chest), on
// the grip with the firing hand (two hands, and standing easy). False (nothing changed) for a gun with a stock.
bool applyPistolStyle(Design& d, int style);
std::vector<HandBone> handBones(const DigitPose digits[DIGIT_COUNT]);
HV handWrist();                 // where the wrist joint is, in hand space
// How far each joint of a digit goes, like a real hand (degrees): [0] spread, [1..3] the bends from the base, [4] the
// thumb's swing across the palm.
void digitLimits(int digit, double lo[5], double hi[5]);
void clampDigit(int digit, DigitPose& p);
// Moves one digit, within its limits, so its tip comes as near `target` (hand space) as it can; the others stay. Small
// moves are preferred, so the rest of its pose is kept where it doesn't need to change. Returns the distance left (mm).
double reachDigit(DigitPose digits[DIGIT_COUNT], int digit, HV target, int iterations = 30);
HV digitTip(const DigitPose digits[DIGIT_COUNT], int digit);
// The same for any joint: the end of bone `seg` (0 the first knuckle past the base, 2 the tip), moving only the joints
// before it (and the spread; the thumb's swing too), so a knuckle can be placed and the rest of the finger kept.
double reachJoint(DigitPose digits[DIGIT_COUNT], int digit, int seg, HV target, int iterations = 30);
HV digitJoint(const DigitPose digits[DIGIT_COUNT], int digit, int seg);

// The hand's skin as one smooth surface (hand space, mm): the palm and every finger blended where they meet, each
// finger tapering to a rounded tip, the fingers kept apart from each other. Triangles wound outward; `digit` says which
// digit each corner belongs to (-1 the palm), for highlighting one. Built in a few milliseconds; cache it by pose.
struct HandSurface { std::vector<float> v, n; std::vector<unsigned> idx; std::vector<signed char> digit; };
// armDir: the way the forearm leaves the wrist (hand space, toward the elbow): the wrist bends to meet it.
HandSurface handSurface(const DigitPose digits[DIGIT_COUNT], double cell = 2.5, HV armDir = {-1, 0, 0});

// ---------------------------------------------------------------- the hand on the gun (gun millimetres, 3D)
// The hand's frame where a HandHold puts it: the palm against the side of whatever is held there, the knuckles along
// the grip line (index finger at its upper / forward end), the fingers reaching across, curling over the far side.
// A point in hand space p sits at o + X p.x + Y p.y + Z p.z (design mm: y runs down, z toward the gun's right).
struct HandFrame { bool on = false; HV o, X, Y, Z; };
V2 wristOff(double angleDeg);   // where the wrist is for a hand round this grip line: off the side away from the gun
void gunSpan(const Design& d, V2 at, const std::string& part, double& zc, double& half);   // the gun's width where a hand holds it
HandFrame handFrame(const Design& d, const HandHold& h, int side);   // side: +1 the firing hand (the gun's right), -1 support
// Which way the elbow points for this hold, in the body's frame (forward, up, right): down and out to the side, back a
// little; a hand cradling a fore-end keeps its elbow down under the gun (not winged out); the firing hand of a gun in the
// shoulder raises its elbow out to the side, about level with the shoulder.
void elbowPole(const HandHold& h, int side, double out[3], bool shouldered = false, int stance = 0);   // stance: core stance.hpp STANCE_*
inline HV handToGun(const HandFrame& f, HV p) {
    return {f.o.x + f.X.x * p.x + f.Y.x * p.y + f.Z.x * p.z, f.o.y + f.X.y * p.x + f.Y.y * p.y + f.Z.y * p.z, f.o.z + f.X.z * p.x + f.Y.z * p.y + f.Z.z * p.z};
}
