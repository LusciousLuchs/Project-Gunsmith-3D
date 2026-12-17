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
// the gun given, a hand cradling a part that hasn't been posed gets its fingers curled round that part (cradleDigits).
void digitsOf(const HandHold& h, const std::string& which, DigitPose out[DIGIT_COUNT], const Design* d = nullptr);
// A cradling hand's digits: each finger curled from straight until it meets the part, or its tip reaches the part's top
// edge (it doesn't hook over the top); the thumb likewise up the near side. Cached by the hold and the part's shape.
void cradleDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT]);
void applyHandPreset(HandHold& h, const std::string& which, const std::string& preset);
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
// little; a hand cradling a fore-end keeps its elbow down under the gun (not winged out).
void elbowPole(const HandHold& h, int side, double out[3]);
inline HV handToGun(const HandFrame& f, HV p) {
    return {f.o.x + f.X.x * p.x + f.Y.x * p.y + f.Z.x * p.z, f.o.y + f.X.y * p.x + f.Y.y * p.y + f.Z.y * p.z, f.o.z + f.X.z * p.x + f.Y.z * p.y + f.Z.z * p.z};
}
