// PolyGun - the pose editor (Test bench > Pose): how a person holds the gun.
// A plain upper-body mannequin stands with the gun. You drag the hands and the stock's butt onto the gun, and for each
// hold (aim, hip, lowered) place the body against it. The arms bend to reach the hands and turn red when they can't.
// What it edits is Design::pose (core/design.hpp); the first-person mode uses the same pose.
#pragma once
#include "raylib.h"
#include <string>

struct PoseReport {
    double rightShort = 0, leftShort = 0;   // mm the arm is short of the hand (0: it reaches)
    bool buttIn = false;                    // the butt is in the shoulder pocket
    double buttOff = 0;                     // mm the shoulder pocket is from the butt plate
};

void enterPose();
void leavePose();
void poseView();                 // aim the camera at the mannequin and the gun
Matrix poseGunMatrix();          // gun (bench world) -> pose world: the current hold's muzzle tilt about the eye
void drawPoseBody();             // the mannequin, its arms and hands (call outside the gun's matrix)
bool poseFloorY(float& y);       // (0.10.30) the ground under your character as posed (world y); false: none (the mannequin)
void drawFirstPersonArms(Vector3 eye, Vector3 fwd, Vector3 up);
extern int gFPStance;     // (0.10.30) drawFirstPersonArms: the range's stance (core stance.hpp STANCE_*), and the gun rested (prone)
extern bool gFPRested;
extern bool gTriggerOn;   // drawFirstPersonArms: the index finger on the trigger (else straight along the frame)   // the range: your arms on the gun (in the gun's frame)
void drawPoseOverlay();          // handles and labels
void poseInput(bool overUI);
bool poseWantsWheel();   // the mouse is over a finger joint: the wheel bends it, not the view
PoseReport poseReport();
void poseDefaultHands();
struct Stance;
const Stance& poseStance();      // (0.10.28) how the body takes up the gun in the current hold: lean, head, shoulder
bool viewGun(double g[6]);       // the gun moved by a move (playing on the gun, or shown in Pose > Moves)
Matrix gunMoveMatrix(const double g[6], Vector3 pivot);
struct Pose; struct Animation; struct HandHold; struct AnimKey;
Pose viewPose();                 // the pose as shown: the hold, or a move where it has got to
HandHold* editHand(int which);   // the hold's hand that dragging edits (0 firing, 1 support, 2 butt)
// (0.10.36) the hands' moves (core moves.hpp): what the game read off the gun (read again when the design changes), the
// move shown in Pose > Moves (A.moveSlot, made again when it or its changes change), and its spots in the view
namespace moves { struct Gun; }
const moves::Gun& movesGun();
const Animation& moveShownAnim();
bool moveHandsNow(struct AnimHands& h);   // (0.10.41) a move's hands now (playing or shown in Pose); false: none
void drawMoveSpots();
void moveSpotsInput(bool overUI);
void poseRingTest(int id, int axis, double deg);
void poseArrowTest(int id, int axis, double mm);   // (tests) slide a point along one of its move arrows   // (tests) turn a joint's ring as a drag would
void poseFocusHand(int hand);   // close up on a hand (0 firing, 1 support)         // put any missing firing hand where a hand would most likely go
