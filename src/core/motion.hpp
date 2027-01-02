// (0.10.44, the owner's: "a ghost feature that tells a part's range of motion, to help making building mechanisms
// easier") How far a part can move: its welded piece pushed both ways through the physics by a hand, along its track
// or round its pin (or every way, when nothing holds it), until something stops it. Other parts it pushes move too, so
// the ends show the mechanism as it is there. No graphics: the designer draws the ends as ghosts.
#pragma once
#include "design.hpp"
#include <string>
#include <vector>

namespace motion {

struct Pose { std::string id; double x = 0, y = 0, a = 0, roll = 0; };   // a part's middle (design mm) and turn (rad)

struct End {
    std::vector<Pose> poses;         // every part that moved (the piece itself first), where it is at this end
    int pieceN = 0;                  // how many of them are the piece itself (the rest are parts it pushed)
    double along = 0;                // mm the grab point went from where the part rests (+ the probe's way)
    double turned = 0;               // degrees the piece turned from rest (+ anticlockwise as seen from the side)
    std::string stop;                // what stopped it, in words ("the Frame", "the end of its track", ...)
    bool atRest = false;             // this end is where it rests (it doesn't go that way)
    std::string way;                 // which way the grab point went: forward, back, up, down
    double rolled = 0;               // degrees it was turned about its length first (a bolt turned open)
};

struct Range {
    bool ok = false;
    std::string why;                 // when not ok: why nothing was worked out ("it's part of the frame")
    int kind = 0;                    // 0 slides, 1 turns, 2 moves freely (held by nothing)
    End end[2];
    std::vector<V2> path;            // the grab point's way from end 0 through the rest to end 1 (design mm)
    double travel = 0;               // mm along its way from one end to the other
    double degrees = 0;              // degrees turned from one end to the other
    double ms = 0;                   // how long working it out took
};

// part: index into d.bodies. pushN: the hand's most force (0 = a firm hand, 250 N)
Range rangeOf(const Design& d, int part, double pushN = 0);
std::string describe(const Range& r);   // one line: "Slides 97.5 mm: stopped by the Frame at the back, ..."

}  // namespace motion
