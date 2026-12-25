#pragma once
// Level logic (0.10.35, from the plan for levels: "triggers (walk into an area, open a door), pickups (ammo, guns,
// health), objectives, a score"). A map's Goal (map.hpp) says what it asks of you: clear every enemy, stay alive a
// while, get to the way out (a trigger with `win`), in a time limit if it has one. Triggers are areas that, when you
// walk in, set spawners going, open or shut doors, show a message, or end the level. No graphics: the range plays it.
#include "map.hpp"
#include <string>
#include <vector>

namespace level {

struct Stats {               // how you did, for the score
    int shots = 0;           // rounds you fired (each pull that went bang)
    int hits = 0;            // of them, the ones that hit an enemy
    int kills = 0;           // enemies down
};

struct State {
    std::vector<char> inside;   // per thing on the map: you were in this trigger last step
    std::vector<char> fired;    // per thing: this trigger has gone off
    bool reached = false;       // you have stood in a way out
    int result = 0;             // 0 playing, 1 done (every goal met), -1 failed (out of time)
    double endT = 0;            // when it ended (seconds into the level)
    std::string why;            // how it ended, in words
};

struct Action {                 // what triggers asked for this step
    std::vector<int> wake;      // spawners (things on the map) to set going
    std::vector<int> open, shut;   // doors to open, or shut
    std::vector<std::string> messages;
};

struct World {                  // the level as it stands, from the range
    double t = 0;               // seconds into the level
    int standing = 0;           // enemies up now
    bool moreToCome = false;    // a spawner (waiting or going) will still send some
    bool endless = false;       // a spawner that is going never stops (so "clear" can't be done while it runs)
    bool alive = true;
};

// the level asks something of you (a goal, or a way out to reach); else it's free play, as maps were before
bool goalsOn(const gmap::Map& m);
bool hasExit(const gmap::Map& m);
// feet (the bottom of you) inside this trigger's area (its box turned by its yaw; you count from just below its floor)
bool inTrigger(const gmap::Entity& e, gmap::V3 feet);
// the thing on the map of this type carrying this name (`label`), or -1
int named(const gmap::Map& m, const std::string& type, const std::string& name);
// every thing of this type carrying this name (several spawners or doors can share one: a trigger sets them all off)
std::vector<int> allNamed(const gmap::Map& m, const std::string& type, const std::string& name);
// a name not used by any other thing ("Spawner 2", "Door 3"...)
std::string freeName(const gmap::Map& m, const std::string& stem);

// every goal but the way out is met (the way out is open)
bool othersDone(const gmap::Map& m, const World& w);
// one step: the triggers you walked into (each once unless it goes off every time), and what they do
Action step(const gmap::Map& m, State& s, gmap::V3 feet, const World& w);
// the goals checked: done when every one asked is met, failed when the time runs out first
void judge(const gmap::Map& m, State& s, const World& w);
// lines for the screen: each goal and how it's going ("Clear the area: 3 left", "Get to the way out", "Time 1:20")
std::vector<std::string> goalLines(const gmap::Map& m, const State& s, const World& w);
std::string clockText(double seconds);   // "1:05"

struct Score {
    int total = 0;
    int kills = 0, accuracy = 0, health = 0, time = 0;   // the parts it's made of
    double acc = 0;                                      // hits / shots
};
// kills x 100, accuracy (hits / shots) up to 500, health left x 3, and with a time limit 5 for each second to spare;
// only a finished level scores (0 otherwise)
Score score(const gmap::Map& m, const State& s, const Stats& st, double health);

}  // namespace level
