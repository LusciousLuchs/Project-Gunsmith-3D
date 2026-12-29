// PolyGun - moves: the hands' animations, made by the game for each gun (0.10.36).
//
// The owner's: "a series of generic reloads, a generic pistol slide reload, a generic magazine insert, a generic stripper
// clip reload, a generic bolt animation, a generic bolt handle animation, rather than having them manually keyed, and then
// have it so that the player can adjust the positions", and "get it to assume where the player wants the thing held, but
// then allow them to adjust it", after the way Spore animated creatures nobody had made yet: each animation was made once,
// for no creature in particular, against parts of a body ("the hand to the mouth"), and fitted to whatever was built.
//
// So a move here is written once, against the parts of a gun and not any one gun: "take the slide near its back end, pull
// it back as far as it goes, let it go". Each gun is read for those parts (core `read`: the part the action is worked by,
// how far it comes back, whether it turns or swings open, where the magazine's base is and the line it goes in along,
// where a clip sits, where rounds go in by hand) and the move is laid out on them, its timing from the distances the hands
// travel. The game picks the move that suits each slot and guesses every spot it uses; the player can pick another move
// that suits, drag any spot (`Design::moves`: offsets from the guess) and change its settings (speed, how far the gun is
// tipped toward the hand...). Nothing is keyed by hand. The result is hand keys (AnimKey) that the physics plays: the
// hands take hold of the parts and move them, so a move works the gun for real on the bench. No graphics here.
#pragma once
#include "design.hpp"
#include "hand.hpp"
#include <string>
#include <vector>

namespace sim { struct Sim; }

namespace moves {

// (0.10.41) CYL a revolver's cylinder (swung out or through a gate), FRONT cap and ball, MUZZLE powder and ball down
// the muzzle, BELT a belt laid in, and the drills for a jam: SWEEP (a stovepipe), CLEAR (lock, strip, rack: a double
// feed), PUSH (an action that stopped short), ROD (a rod down the bore: a squib, a stuck case)
enum Kind { RACK, PULL, BOLT, SWING, MAG, CLIP, LOAD, INSPECT, PRESS, CYL, FRONT, MUZZLE, BELT, SWEEP, CLEAR, PUSH, ROD, KIND_COUNT };
struct KindInfo { const char* key; const char* name; const char* blurb; };
const KindInfo& kindInfo(int k);
int kindFromKey(const std::string& key);   // -1 if none

// What a gun has for the moves to use (gun millimetres as drawn, y down).
struct Gun {
    bool ok = false;
    // the action, and the part a hand works it by
    bool action = false;
    std::string part;              // the part the hand takes hold of
    V2 grab;                       // where it takes it (the guess)
    V2 dir{1, 0};                  // along the bore, toward the muzzle
    double stroke = 0;             // how far it comes back (mm)
    bool turns = false;            // a bolt that turns about the bore: lifted first...
    double turnDeg = 0;            // ...by this much
    bool hinged = false;           // swung open about a pin (a break-open barrel, a tip-up frame)
    V2 hinge;
    double swingSign = 1;
    bool sprung = false;           // let go, its own spring closes it
    bool slide = false;            // a slide (the breech's own body, not a handle or a bolt): taken overhand
    bool handlePart = false;       // worked by a part marked "worked by hand" (a charging handle, a pump's fore-end)
    double knobOut = 0;            // a bolt's handle sticks out this far past the gun's side (mm)
    int worker = 1;                // which hand works it: 0 the firing hand, 1 the support hand
    bool holdOpen = false;         // a catch holds it open once the magazine is empty
    bool workerHolds = false;      // the working hand already holds that part where it's posed (a pump's fore-end)
    // feeding
    bool well = false;             // a removable magazine in a well
    std::string mag;               // that magazine (or the built-in one)
    V2 magBase, magOut{0, 1};      // where a hand takes the magazine (near its base), and the way out of the well
    V2 magTop;                     // its top round
    bool clip = false;             // it's loaded with stripper clips
    int clipSize = 5;
    bool builtIn = false;          // a built-in magazine (loaded in place)
    int cap = 1;
    V2 clipAt;                     // where a clip is set (over the magazine, on the gun's top)
    V2 port; std::string portPart; // where rounds are pushed in by hand
    bool muzzleLoaded = false, cylinder = false;   // loaded their own way (the powder and ball steps; the cylinder)
    double gunMid = 0;             // the gun's middle across (mm)
    // (0.10.41) loaded from the muzzle, or a cylinder from the front: what it takes now, step by step (muzzle::Step,
    // its chamber, a cylinder's chamber or -1, the usual seconds); read from a design, as if it had just been fired
    struct Step { int kind = 0, chamber = 0, cyl = -1; double dur = 0; };
    std::vector<Step> loadSteps;
    std::vector<V2> muzzles, faces;     // each chamber's muzzle and breech face
    std::vector<std::string> barrels;   // ...the part it's bored through
    std::vector<V2> nipples;            // ...where its cap (or its pan's priming) goes
    bool pan = false;                   // primed in a pan (a flint, wheel or match lock)
    std::string lock;                   // "" percussion, flint, wheel, match
    bool handCocked = false;            // its hammer is drawn back by the thumb
    bool longGun = false;               // stocked or long: stood on its butt to be loaded
    double boreLen = 0;                 // the first bore, face to muzzle (mm)
    std::vector<double> rodRun, barrelZ;   // ...how far a ramrod goes down each one (to the powder), its depth
    double boreDia = 10;
    // a revolving cylinder: its part, chambers, axis (a point on it at the breech face, and along the bore), how far
    // the chambers are from it, its outside, its front and back along the axis, and what each chamber holds now (0
    // empty, 1 live, 2 fired) with the one in line
    std::string cylPart;
    int cylN = 0, cylAt = 0;
    V2 cylFoot, cylU{1, 0};
    double cylR = 0, cylOutR = 0, cylZ = 0, cylFront = 0, cylBack = 0;
    std::vector<int> cylState;
    bool frontCyl = false;
    // a belt: the feed tray's top round, and a cover over it (a part on a pin above the tray), if there is one
    bool belt = false;
    std::string cover;
    V2 coverGrab, coverHinge;
    // the controls a thumb presses: the magazine catch and the slide stop (drawn parts with those keys)
    std::string magRelease, slideStop;
    V2 magReleaseAt, slideStopAt;
    int malf = 0;                       // the jam it's in now (sim::Malf), 0 none
};
Gun read(sim::Sim& S);             // from a simulation of the gun (as drawn: where its parts sit at rest)
Gun read(const Design& d);         // builds one to read it

// The moves that suit a slot ("work_action", "reload", "reload_empty", "clear_jam", "inspect", "control:<part id>"):
// the first is the game's pick. `chosen` is what plays: the player's choice when it suits, else the pick (-1: none).
std::vector<int> fits(const Design& d, const Gun& g, const std::string& slot);
int chosen(const Design& d, const Gun& g, const std::string& slot);

// The spots a slot's move uses, where they are (the guess moved by the player's offset). On the gun: gun mm (z across,
// + the gun's right), on `part`; off it: body frame mm from the aiming eye (forward, up, right).
struct Spot {
    std::string key, name, tip;
    bool onGun = true;
    std::string part;
    HV at, guess;
};
std::vector<Spot> spots(const Design& d, const Gun& g, const std::string& slot);
// Its settings (the player's value, or the default)
struct Setting {
    std::string key, name, unit, tip;
    double value = 0, def = 0, lo = 0, hi = 1;
    bool toggle = false;           // on/off (1/0)
};
std::vector<Setting> settings(const Design& d, const Gun& g, const std::string& slot);
double setting(const Design& d, const Gun& g, const std::string& slot, const std::string& key);

// The hands' keys for a slot (empty: nothing to play, the plain action happens instead).
Animation make(const Design& d, const Gun& g, const std::string& slot);
// In plain words: what the slot's move does, or why there's none.
std::string describe(const Design& d, const Gun& g, const std::string& slot);

// Where a hand is (its wrist), in the aiming hold's world (x forward, y up, z the gun's right, mm): for the hand handles
// and for timing the moves.
HV wristWorld(const Design& d, const HandHold& h, int side);
HV gunToWorld(V2 p, double z);                      // a point of the gun, as drawn (no gun move)
HV bodyToWorld(const Design& d, const double pos[3]);   // a point in the body's frame (from the aiming eye)

}  // namespace moves
