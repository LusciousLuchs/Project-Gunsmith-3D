// (copy of the replica used to make Tests/ref/bench; build like polyref.cpp:
//   g++ -std=c++17 -O2 -Isrc/core -Ithird_party -o benchref sbox/tools/benchref.cpp build/libgunsmith_core.a -lpthread
//   ./benchref <preset> > sbox/Tests/ref/bench/<preset>.txt)
// The s&box GameRun bench sequence replayed in the C++ core: build, R (magazine), trigger held 0.08 s then 0.5 s off,
// the action worked when nothing's chambered (auto work action, 2.5 s), 1/60 s frames, no time budget.
#include "design.hpp"
#include "solver.hpp"
#include "reliability.hpp"
#include "ammo.hpp"
#include <cstdio>
#include <cmath>
using namespace sim;
static double carry = 0;   // as the s&box bench: whole steps of H, the rest carried to the next frame
static void frames(Sim& S, double secs, bool fire) {
    for (double t = 0; t < secs; t += 1.0 / 60) {
        S.trigger = fire; setKey(S, "fire", fire); S.magRelease = false;
        setKey(S, "k1", false); setKey(S, "k2", false); setKey(S, "k3", false); setKey(S, "k4", false);
        S.handStrength = 250;
        double want = carry + (double)(1.0f / 60);
        int n = (int)std::floor(want / H + 1e-9);
        carry = want - n * H;
        if (n > 0) run(S, n * H, 1200, 0);
        S.notices.clear();
        tidy(S, (double)(1.0f / 60), 10, 20, 6);   // (as the bench: real seconds)
        S.events.clear();
    }
}
static void say(Sim& S, const char* w) {
    Body* m = seatedMag(S);
    std::printf("   %s: t=%.2f shots=%d chambered=%d spent=%d mag=%d inBattery=%d\n", w, S.t, S.shots, (int)S.chambered, (int)S.spent, m ? m->rounds : -1, (int)inBattery(S));
}
int main(int argc, char** argv) {
    Design d = loadPreset(argv[1]);
    auto P = build(d); Sim& S = *P;
    carry = 0;
    S.handStrength = 250;
    say(S, "built");
    if (magwell(S)) quickReload(S);
    frames(S, 2.0, false); say(S, "after R");
    for (int shot = 0; shot < 6; shot++) {
        if (!S.chambered) {
            ammo::knockOut(S);
            Animation a = autoWorkAction(S);
            S.design.anims["auto:work_action"] = a;
            playAnim(S, "auto:work_action");
            frames(S, 2.5, false); say(S, "worked");
        }
        S.trigger = true; S.pressed = true;
        frames(S, 0.08, true); frames(S, 0.5, false); say(S, "pulled");
    }
}
