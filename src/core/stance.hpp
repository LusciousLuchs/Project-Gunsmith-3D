// Gunsmith3D - how a person's body takes up a gun (0.10.28, the owner's: "why does she put it to her face like that?").
// A body standing bolt upright with its eye on the sights holds the stock in front of its jaw, nowhere near the
// shoulder. A shooter brings the head down to the stock instead: the chest leans in a little, the neck and head bend
// forward and tip toward the firing shoulder (the cheek on the comb), the face turns back to look down the bore when
// the body stands bladed, and the firing shoulder comes up into the butt. solveStance finds that bend for a character
// and a gun; npcStanced is the character bent so. No graphics.
#pragma once
#include "npc.hpp"
#include <vector>

// (0.10.30, the owner's references: standing, kneeling on one knee, sitting cross-legged, lying prone) how the body is
// set down under the gun: the legs and, lying down, the whole body tipped forward onto the ground
enum { STANCE_STAND = 0, STANCE_KNEEL, STANCE_SIT, STANCE_PRONE, STANCE_COUNT };
const char* stanceName(int kind);   // "Standing", "Kneeling", "Sitting", "Prone"

struct Stance {
    int kind = STANCE_STAND;
    double lean = 0;    // the chest tipped forward from the hips (degrees)
    double neck = 0;    // the neck bent forward (degrees)
    double head = 0;    // the head bent forward on the neck (degrees)
    double roll = 0;    // the head tipped toward the firing shoulder, neck and head together (degrees)
    double turn = 0;    // the face turned toward the firing side (+) or away from it, neck and head together (degrees)
    double shrug = 0;   // the firing shoulder raised (mm)
    double twist = 0;   // the chest turned further than the hips, the firing shoulder back (degrees; the face stays)
    double fwdR = 0, fwdL = 0;   // the firing (right) and support (left) shoulders brought forward round the chest, as an
                                 // arm reaching out does (mm)
    double pocketIn = -1, pocketUp = -25;   // where on the shoulder the butt sits: mm in from the joint (-1: a third of
                                            // the way to the middle) and up from it (a high stock rides on top of it)
    double miss = 0;    // (solved) how far the shoulder pocket is left from the butt plate (mm)
    double shortBy[2] = {0, 0};   // (solved) how far each hand ([0] firing, [1] support) is past its straight arm (mm; < 0: in reach)
    double kneeFix = 0, toeFix = 0;   // (solved, kneeling) the firing thigh and foot turned further so the knee and the
                                      // tucked toes come down on the ground the support foot stands on (degrees)
    int style = 0;      // (0.10.37) a pistol's stance (PSTYLE_* in design.hpp): its legs, and where the free hand goes
    bool offOn = false;             // (solved) the style puts the free hand somewhere: on the hip, a fist at the chest
    double off[3] = {0, 0, 0};      // ...its wrist, body frame mm from the eye
    double offPole[3] = {0, 0, 0};  // ...and the way its elbow points (body frame)
};

// What the gun asks of the body. Points are in the body's frame: mm from the aiming eye, forward, up and right.
struct StanceAim {
    bool butt = false;                                     // a stock to bed into the shoulder
    double buttA[3] = {0, 0, 0}, buttB[3] = {0, 0, 0};     // the butt plate: the pocket may sit anywhere on this line
    double yaw = 0;                                        // the body turned against the gun (the hold's, degrees)
    int kind = STANCE_STAND;                               // standing, kneeling, sitting or prone
    bool cheek = true;                                     // aiming: the cheek comes down to the stock (false: head up)
    // the hands on the gun: each wrist, and the arm's length shoulder to wrist (0: the character's own)
    bool hand[2] = {false, false};                         // [0] firing (right), [1] support (left)
    double wrist[2][3] = {{0, 0, 0}, {0, 0, 0}};
    double arm[2] = {0, 0};
    int style = 0;                                         // (0.10.37) a pistol's stance (PSTYLE_*; only without a stock)
};

// The character's aiming (right) eye and its firing shoulder's pocket (where a butt beds in: inside the shoulder
// joint, just under the collarbone, on the front of the chest), in its own frame, P from npcPose
void stanceEye(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3]);
void stancePocket(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3], double in = -1, double up = -25);
// +1 when the character's right is its frame's +x
double stanceSide(const NpcDef& n);
// the character bent into the stance (a copy; only bends, turns, twists and the firing shoulder's place change)
NpcDef npcStanced(const NpcDef& n, const Stance& s);
// the legs (and, prone, the pelvis tipped down to lie on the ground) set for a stance; only bends, turns and twists
void stanceLegs(NpcDef& m, int kind, double kneeFix = 0, double toeFix = 0, int style = 0);
// (0.10.37) where a pistol stance puts the hand that isn't on the gun (Stance::offOn/off/offPole), from the body bent so
void stanceOffHand(const NpcDef& n, Stance& s);
// kneeling: how much further the firing thigh and foot turn for the knee and the toes to touch down level with the
// support foot (each body's legs differ); 0 for the other stances
void stanceFitLegs(const NpcDef& n, int kind, double& kneeFix, double& toeFix);
// the ground under a body posed so (P from npcPose): its lowest point, legs, hips and chest (not the arms), mm in its frame
double stanceGround(const NpcDef& n, const std::vector<NpcBoneAt>& P);
// the stance for this gun: with a butt and the cheek down, solved so the pocket meets the butt plate as nearly as a
// body can (limits on every bend); otherwise standing easy, leaning in a little, the face turned down the bore. Either
// way a hand on the gun that's out of easy reach brings its shoulder forward (and with a stock, turns the chest).
Stance solveStance(const NpcDef& n, const StanceAim& aim);
// the pocket relative to the eye in the body's frame (forward, up, right mm) for this stance
void stancePocketFromEye(const NpcDef& n, const Stance& s, double out[3]);
// the shoulder joints ([0] right, [1] left) relative to the eye in the body's frame for this stance
void stanceShouldersFromEye(const NpcDef& n, const Stance& s, double out[2][3]);
