// Gunsmith3D - First-person movement through a map: a floating camera with a body for collision.
// Quake-style "slide move": the body is an upright box swept against the map's brushes, sliding along whatever it
// hits, stepping up stairs and kerbs, with gravity, jumping, sprinting, crouching, going prone and leaning.
// No graphics here; the app reads the eye position and draws from it.
#pragma once
#include "map.hpp"

namespace gmap {

enum class Stance { Stand, Crouch, Prone };

struct PlayerInput {
    double forward = 0, right = 0;   // -1..1
    bool jump = false, sprint = false;
    Stance want = Stance::Stand;
    double lean = 0;                 // -1 left .. 1 right
};

struct Player {
    V3 feet;                         // bottom centre of the body
    V3 vel;
    double yaw = 0, pitch = 0;       // radians; yaw 0 looks along +X, pitch up is positive
    Stance stance = Stance::Stand;
    double eye = 1.62;               // eye height above the feet (eases between stances)
    double lean = 0;                 // eased lean amount
    bool onGround = false;
};

struct PlayerTuning {
    double halfWidth = 0.24;
    double standH = 1.80, crouchH = 1.20, proneH = 0.50;
    double standEye = 1.62, crouchEye = 1.05, proneEye = 0.32;
    double walk = 3.6, sprint = 6.2, crouchSpeed = 1.9, proneSpeed = 0.8;
    double accel = 12, airAccel = 1.5, friction = 7;
    double gravity = 9.81, jumpSpeed = 3.6, stepHeight = 0.42;
    double leanDist = 0.38, leanRollDeg = 12;
};

void playerSpawn(Player& p, const Map& m);  // at the map's player start (or the origin)
void playerStep(Player& p, const Map& m, const PlayerInput& in, double dt, const PlayerTuning& T = {});
// Where the eye is, with the lean applied (and pulled back if a wall is in the way), and the lean's roll in radians.
V3 playerEye(const Player& p, const Map& m, double* roll = nullptr, const PlayerTuning& T = {});
V3 playerForward(const Player& p);

// (0.10.43, the owner's: "walking feels kinda flat"): how walking feels. The head drops a little at each footfall and
// sways over the foot it's on, rolls a touch into a strafe, dips and springs back when you land, glides over stair
// steps instead of jumping, breathes when you stand still, and the view widens a little at a sprint. Also says when a
// foot comes down (for its sound) and when you land. Looks only: the body's movement is playerStep's.
struct WalkFeel {
    double phase = 0;                // stride: a footfall each pi
    double amp = 0;                  // how much you're walking (eased; 1 = walking pace)
    double land = 0, landV = 0;      // the landing dip (m), a damped spring
    double stepY = 0;                // a step up or down still being glided over (m)
    double roll = 0, sprint = 0, t = 0;
    double lastY = 0, airVy = 0;
    bool wasGround = true, started = false;
    int foot = 0;                    // footfalls so far (odd: right)
};
struct WalkFx {
    V3 off;                          // added to the eye (world)
    double roll = 0, pitch = 0;      // radians, added to the view
    double fovAdd = 0;               // degrees
    int step = 0;                    // a foot came down this frame: 1 left, 2 right
    double stepLoud = 0;             // 0..1
    double landed = 0;               // you landed this frame: how hard (0..1)
};
WalkFx walkFeelStep(WalkFeel& w, const Player& p, double dt, double strength = 1, const PlayerTuning& T = {});
// What's under your feet, for its sound: 0 hard (concrete, tile, stone), 1 wood, 2 metal, 3 grass and earth,
// 4 gravel and sand, 5 carpet; -1 nothing (in the air)
int footSurface(const Map& m, V3 feet);

}  // namespace gmap
