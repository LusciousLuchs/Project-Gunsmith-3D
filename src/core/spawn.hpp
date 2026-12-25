#pragma once
// Enemy spawners (0.10.34, the owner's: "enemy spawners with programmable behaviour such as waves, constants, or just
// random, so that some levels are playable with your own guns"). An npc_spawn's SpawnPlan (map.hpp) says how its
// NPCs come; this works out, moment by moment, how many to send and which. No graphics: the range does the placing.
#include "map.hpp"
#include <cstdint>
#include <string>
#include <vector>

namespace spawn {

struct State {               // one spawner's progress through a level
    bool started = false;    // the first have come
    int wave = 0;            // waves: how many have been sent
    int sent = 0;            // how many it has sent in all
    double next = 0;         // timed waves / random: when the next come
    double downAt = -1;      // waves that wait / keep: since when it has been short (-1: it isn't)
    bool done = false;       // it has sent all it will and they're all down
};

struct Order {               // send these now
    std::vector<std::string> who;   // which NPC each is (`ref` or one of `pool`)
};

// One step at `t` seconds into the level, with `standing` of this spawner's NPCs still up and room for `room` more
// on the map (the NPC limit). Mode 0 (all at the start) sends nothing here: the level places those itself.
Order tick(const gmap::Entity& e, State& s, double t, int standing, int room, uint64_t& rng);

int mostAtOnce(const gmap::Entity& e);   // the most of its NPCs up at one time (for the NPC limit warning)
const char* modeName(int mode);          // "All at the start", "In waves", ...
// a line for the screen: the wave, how many are left, when the next comes ("" for spawners with nothing to say)
std::string status(const gmap::Entity& e, const State& s, double t, int standing);

}  // namespace spawn
