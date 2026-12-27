// Gunsmith3D - reliability test: shoot a design many times with the small differences real shooting has
// (ammunition that is a little hot or weak, a dirty or clean action, a firm or loose hold), clear each jam
// the way a shooter would, and count what went wrong.
#pragma once
#include "solver.hpp"

#include <atomic>
#include <string>
#include <vector>

namespace sim {

struct ReliabilityOptions {
    int rounds = 50;              // rounds to fire
    unsigned seed = 1;            // the same seed gives the same run
    double powerSpread = 0.05;    // ammunition power, +- this fraction (1 standard deviation)
    double frictionSpread = 0.3;  // action friction from clean to dirty: up to this fraction more
    double limpMax = 0.25;        // the loosest hold, 0 firm .. 1 a gun held by nothing
    double stallSeconds = 0;      // give up when this long (real time) goes by without a shot; 0: never
};

struct ReliabilityEvent {
    int shot;                     // after this many rounds fired
    Malf malf;
    double power, limp;           // the round and the hold when it happened
};

struct ReliabilityReport {
    bool manual = false;          // the action is worked by hand (bolt, single shot)
    bool singleLoad = false;      // rounds go in one at a time by hand
    int fired = 0;                // rounds that went off
    int attempts = 0;             // trigger pulls
    int jams = 0;                 // malfunctions in all
    int byType[(int)Malf::Count] = {0};
    int reloads = 0;
    std::vector<ReliabilityEvent> events;
    bool gaveUp = false;          // a jam that could not be cleared: the test stopped
    std::string note;             // why it stopped, or anything else worth saying
    std::string cheats;           // cheats it ran with ("auto feed, brute force"), "" for none: not the gun's own result
    double jamRate() const { return fired + jams > 0 ? 100.0 * jams / (fired + jams) : 0; }  // % of rounds that jammed
    double mrbf() const { return jams > 0 ? (double)fired / jams : fired; }                  // mean rounds between failures
};

// (0.10.36) How a shooter works this gun's action, read off its parts the way the reliability test works it: the part
// taken hold of (a part marked "worked by hand", else the breech's assembly), how far it comes back, whether it turns
// about the bore first or swings open about a pin, and whether its own spring closes it. For the moves (core moves.hpp).
struct ActionInfo {
    bool ok = false;
    Body* B = nullptr;            // the assembly the hand works (its root)
    const BodyDef* handle = nullptr;   // the part marked "worked by hand", if that's what it's worked by
    V2 dir{1, 0};                 // the bore (toward the muzzle)
    double stroke = 0;            // m it comes back
    bool rolling = false;         // turns about the bore first
    bool camTurned = false;       // ...turned by a cam as it moves (a self-loader's rotating bolt), not by the hand
    double rollDeg = 0;           // ...by this much
    bool hinged = false;
    V2 hinge, grab0;              // the pin, and where the hand holds it (world, m, as drawn)
    double sign = 1;              // which way it swings open
    bool sprung = false;          // let go, its spring closes it
};
ActionInfo actionOf(Sim& S);

// Runs headless; can take a while for many rounds, so `done` reports progress (rounds fired) and `cancel` stops it.

ReliabilityReport runReliability(const Design& d, const ReliabilityOptions& o, std::atomic<int>* done = nullptr,
                                 const std::atomic<bool>* cancel = nullptr);

}  // namespace sim
