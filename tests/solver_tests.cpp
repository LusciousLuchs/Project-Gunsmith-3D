// Headless checks that each example action actually cycles. Run: ./gunsmith3d_tests
#include "solver.hpp"
#include "scale.hpp"
#include "heat.hpp"
#include "moves.hpp"
#include "shotsound.hpp"
#include "npc.hpp"
#include "career.hpp"
#include "cleaning.hpp"
#include "places.hpp"
#include "npcai.hpp"
#include "player.hpp"
#include "spawn.hpp"
#include "level.hpp"
#include "charmesh.hpp"
#include "charpaint.hpp"
#include "rig.hpp"
#include <array>
#include <functional>
#include <map>
#include "doors.hpp"
#include "penetrate.hpp"
#include "map.hpp"
#include "defaults.hpp"
#include "nav.hpp"
#include <fstream>
#include <filesystem>
#include "reliability.hpp"
#include "version.hpp"
#include "carve.hpp"
#include "mounts.hpp"
#include "fitting.hpp"
#include "hand.hpp"
#include "stance.hpp"
#include <chrono>
#include "kits.hpp"
#include "actionlessons.hpp"
#include "ammo.hpp"
#include "airsoft.hpp"
#include "motion.hpp"
#include "muzzle.hpp"
#include "json.hpp"
#include <algorithm>
#include <array>
#include <functional>
#include <cmath>
#include <cstdio>
#include <set>
#include <chrono>
#include <memory>
#include <string>

static int failures = 0;
#define CHECK(cond, msg)                                              \
    do {                                                              \
        if (cond) std::printf("  ok    %s\n", msg);                   \
        else { std::printf("  FAIL  %s\n", msg); failures++; }        \
    } while (0)

#include <cstdarg>
// (0.10.36) the hands' move for a job (core moves.hpp), played through the physics until it's done (or `most` seconds)
static bool playMove(sim::Sim& S, const std::string& slot, double most = 6) {
    if (!sim::playAnim(S, slot)) return false;
    for (int i = 0; i < most * 100 && sim::animPlaying(S); i++) sim::run(S, 0.01);
    return true;
}
static const char* TextFmt(const char* f, ...) {   // (a formatted check message; a few kept so several can be in flight)
    static char buf[4][256]; static int k = 0;
    char* b = buf[k++ & 3];
    va_list ap; va_start(ap, f); std::vsnprintf(b, 256, f, ap); va_end(ap);
    return b;
}
static double travel(sim::Sim& S, const char* id) { auto* b = S.find(id); return (b->x - b->x0) * 1000; }

static void tilting() {
    std::printf("Tilting barrel\n");
    auto S = sim::build(loadPreset("legacy-tilting"));
    sim::run(*S, 0.003);
    S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
    double minSlide = 0, minAngle = 0, lockedTogether = 0;
    for (int i = 0; i < 400; i++) {
        sim::run(*S, 0.0001);
        double s = travel(*S, "slide"), b = travel(*S, "barrel");
        minSlide = std::min(minSlide, s);
        minAngle = std::min(minAngle, S->find("barrel")->a / sim::D2R);
        if (std::fabs(s - b) < 0.2 && s < -2) lockedTogether = std::min(lockedTogether, s);
        if (i == 150) { sim::setKey(*S, "fire", false); S->trigger = false; }  // a finger takes ~8 ms to pull 2 mm
    }
    CHECK(S->shots == 1, "fires one round");
    CHECK(lockedTogether < -2.0, "slide and barrel recoil locked together first");
    CHECK(minAngle < -1.5, "barrel tilts down to unlock");
    CHECK(minSlide < -30, "slide completes its stroke");
    CHECK(sim::inBattery(*S), "returns to battery");
    CHECK(S->chambered && sim::seatedMag(*S) && sim::seatedMag(*S)->rounds == 12, "chambers the next round from the seated magazine");
    CHECK(minSlide > -33, "slide stops on the frame's drawn rear stop");
}

static void longRecoil() {
    std::printf("Long recoil\n");
    auto S = sim::build(loadPreset("longrecoil"));
    sim::run(*S, 0.003);
    S->trigger = true; S->pressed = true;
    bool heldWhileBarrelReturned = false;
    for (int i = 0; i < 300; i++) {
        sim::run(*S, 0.001);
        if (travel(*S, "bolt") < -60 && travel(*S, "barrel") > -10) heldWhileBarrelReturned = true;
    }
    CHECK(heldWhileBarrelReturned, "catch holds the bolt while the barrel returns");
    CHECK(S->shots >= 3, "keeps firing in full-auto");
}

static void turnBolt() {
    std::printf("Turn bolt\n");
    auto S = sim::build(loadPreset("legacy-turnbolt"));
    auto* b = S->find("bolt");
    S->pressed = true; sim::run(*S, 0.02);
    CHECK(S->shots == 1, "fires when locked");
    S->hand = {true, b, {0, 0}, {b->x0 - 0.05, b->y0}}; sim::run(*S, 0.4); S->hand.on = false;
    CHECK(std::fabs(travel(*S, "bolt")) < 0.5, "cannot be pulled back while locked");
    S->rollHand = {true, b, 90 * sim::D2R}; sim::run(*S, 0.4); S->rollHand.on = false;
    S->hand = {true, b, {0, 0}, {b->x0 - 0.11, b->y0}}; sim::run(*S, 0.6);
    CHECK(travel(*S, "bolt") < -90, "opens after lifting the handle");
    S->rollHand = {true, b, 0}; sim::run(*S, 0.3); S->rollHand.on = false;
    CHECK(b->roll > 70 * sim::D2R, "handle cannot drop while the bolt is open");
    S->hand.t = {b->x0 + 0.01, b->y0}; sim::run(*S, 0.6); S->hand.on = false;
    S->rollHand = {true, b, 0}; sim::run(*S, 0.4); S->rollHand.on = false;
    CHECK(sim::inBattery(*S) && S->chambered, "closes and chambers a new round");
    S->pressed = true; sim::run(*S, 0.02);
    CHECK(S->shots == 2, "fires again");
}

// A bolt with one lug welded to it and a shoulder in the receiver: no lug joint, no unlock angle, just geometry.
static const char* LUG_TEST = R"({"name":"lug test","bodies":[
 {"id":"rcv","name":"Receiver","fixed":true,"layer":"none","thick":30,"pts":[[0,30],[140,30],[140,62],[0,62]]},
 {"id":"shoulder","name":"Locking shoulder","fixed":true,"layer":"ABC","thick":8,"z":0,"pts":[[100,33],[119.5,33],[119.5,38.6],[100,38.6]]},
 {"id":"barrel","name":"Barrel","fixed":true,"layer":"ABC","thick":16,"pts":[[139,38],[400,40],[400,52],[139,54]]},
 {"id":"bolt","name":"Bolt","layer":"ABC","thick":14,"mass":300,"damp":4,"roll":{"on":true,"min":0,"max":90,"handle":30},"pts":[[20,39],[138,39],[138,53],[20,53]]},
 {"id":"lug","name":"Lug","layer":"ABC","thick":6,"mass":10,"pts":[[120,35],[131,35],[131,39],[120,39]]}],
 "joints":[
 {"type":"track","a":"bolt","b":"rcv","p":[80,46],"path":[[-20,46],[80,46]],"lockRot":true},
 {"type":"weld","a":"lug","b":"bolt","p":[125,38]}],
 "breech":{"breech":"bolt","chamber":"barrel","face":[138,46],"muzzle":[400,46],"cartridge":"7.62x54mmR","loaded":true,"feedMode":"single"}})";

static void physicalLugs() {
    std::printf("Rotating bolt locked by geometry\n");
    Design d; designFromJson(LUG_TEST, d);
    auto S = sim::build(d);
    auto* b = S->find("bolt");
    auto* lug = S->find("lug");
    CHECK(lug && lug->rollParent == b, "a part welded to a rotating bolt turns with it");
    S->hand = {true, b, {0, 0}, {b->x0 - 0.08, b->y0}}; sim::run(*S, 0.4); S->hand.on = false;
    CHECK(travel(*S, "bolt") > -0.8, "with the lug up, it can't be pulled back: the lug sits on the shoulder");
    S->pressed = true; sim::run(*S, 0.05);
    CHECK(S->shots == 1 && travel(*S, "bolt") > -1.0, "a shot is held by the lug, not by a rule");
    S->rollHand = {true, b, 90 * sim::D2R}; sim::run(*S, 0.3);
    CHECK(std::fabs(lug->z) - lug->zh > 0.004, "turning the bolt swings the lug round to the side, clear of the shoulder");
    S->hand = {true, b, {0, 0}, {b->x0 - 0.08, b->y0}}; sim::run(*S, 0.5);
    CHECK(travel(*S, "bolt") < -60, "turned, the lug clears the shoulder and the bolt draws back");
    S->rollHand.t = 0; sim::run(*S, 0.3);
    S->hand.t = {b->x0 + 0.01, b->y0}; sim::run(*S, 0.5);
    CHECK(travel(*S, "bolt") < -10, "with the handle down while open, the lug hits the back of the shoulder and it won't close");
    S->rollHand.t = 90 * sim::D2R; sim::run(*S, 0.3); sim::run(*S, 0.5);
    S->rollHand.t = 0; sim::run(*S, 0.4); S->rollHand.on = false; S->hand.on = false;
    CHECK(std::fabs(travel(*S, "bolt")) < 0.8 && b->roll < 5 * sim::D2R, "pushed home and turned down, it locks again");
}

static void magazines() {
    std::printf("Magazines\n");
    auto S = sim::build(loadPreset("legacy-tilting"));
    auto* J = sim::magwell(*S);
    CHECK(J && sim::seatedMag(*S), "starts with a magazine latched in the well");
    // press the release: the magazine falls out under gravity and lands on the baseplate
    S->magRelease = true; sim::run(*S, 0.05); S->magRelease = false; sim::run(*S, 0.6);
    auto* old = S->find("mag");
    double bottom = -1e9;
    for (auto& l : old->lp) bottom = std::max(bottom, sim::wpt(*old, l).y);
    CHECK(!sim::seatedMag(*S) && old->loose, "release drops the magazine out of the well");
    CHECK(std::fabs(bottom - S->groundY) < 0.002, "dropped magazine comes to rest on the baseplate");
    // firing with no magazine: the chambered round fires, nothing feeds
    S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06);
    sim::setKey(*S, "fire", false); S->trigger = false; sim::run(*S, 0.1);
    CHECK(S->shots == 1 && !S->chambered, "fires the chambered round, then nothing to feed");
    // pick up a fresh magazine and push it home by hand
    auto* m = sim::spawnMagazine(*S, {120, groundLevelMM(S->design) - 52}, false);
    sim::run(*S, 0.4);
    V2 exitW = sim::wpt(*J->B, J->path.back()), seatW = sim::wpt(*J->B, J->path.front());
    S->hand.on = true; S->hand.b = m; S->hand.l = J->la;
    S->hand.t = {exitW.x, exitW.y + 0.01};
    sim::run(*S, 0.6);
    S->hand.t = {seatW.x, seatW.y - 0.003};
    sim::run(*S, 0.6);
    S->hand.on = false; sim::run(*S, 0.1);
    CHECK(sim::seatedMag(*S) == m && m->rounds == 13, "a fresh magazine pushed into the well latches");
    // rack the slide by hand to chamber a round
    auto* slide = S->find("slide");
    S->hand = {true, slide, {0, 0}, {slide->x0 - 0.035, slide->y0}};
    sim::run(*S, 0.5);
    S->hand.on = false; sim::run(*S, 0.3);
    CHECK(S->chambered && m->rounds == 12 && sim::inBattery(*S), "racking the slide by hand chambers a round");
    // quick reload swaps in a full magazine
    sim::quickReload(*S); sim::run(*S, 0.3);
    CHECK(sim::seatedMag(*S) && sim::seatedMag(*S) != m && sim::seatedMag(*S)->rounds == 13 && m->loose, "quick reload drops the old magazine and seats a full one");
}

// Sliding across the gun (0.9.35): a cross-bolt safety in a slider's way, pushed sideways by the hand until it stops
// against a wall, lets the slider past; its spring brings it back, and the slider beside it stops it on the way
static void swingTest() {   // (0.10.17, Alpha 10) parts that turn across the gun about a hinge in the side view
    std::printf("\n[swing] parts that swing out across the gun\n");
    auto make = [](bool wall, double k) {
        Design d = loadPreset("blank");
        BodyDef blk; blk.id = "blk"; blk.name = "Slider"; blk.pts = {{100, 20}, {120, 20}, {120, 40}, {100, 40}}; blk.thick = 4; blk.z = 0; blk.layer = "A"; fixShape(blk); d.bodies.push_back(blk);
        BodyDef g; g.id = "gate"; g.name = "Gate"; g.pts = {{60, 22}, {70, 22}, {70, 38}, {60, 38}}; g.thick = 6; g.z = 0; g.layer = "A"; fixShape(g);
        g.swing.on = true; g.swing.at = {65, 22}; g.swing.dir = 0; g.swing.z = 0; g.swing.min = 0; g.swing.max = 90; g.swing.k = k;
        d.bodies.push_back(g);
        if (wall) { BodyDef w; w.id = "wall"; w.name = "Wall"; w.fixed = true; w.pts = {{55, 10}, {75, 10}, {75, 50}, {55, 50}}; w.thick = 4; w.z = 12; w.layer = "A"; fixShape(w); d.bodies.push_back(w); }
        JointDef j; j.type = "track"; j.a = "blk"; j.b = "frame"; j.p = {110, 30}; j.path = {{20, 30}, {110, 30}}; j.lockRot = true; d.joints.push_back(j);
        JointDef js; js.type = "track"; js.a = "gate"; js.b = "frame"; js.p = {65, 30}; js.path = {{65, 30}, {65.2, 30}}; js.lockRot = true; d.joints.push_back(js);
        return d;
    };
    Design d = make(false, 0);
    auto S = sim::build(d);
    auto* b = S->find("blk"); auto* g = S->find("gate");
    CHECK(g && g->swDef && b && !b->swDef && g->swI > 0, "a part set to swing out has a hinge in the physics; the others don't");
    S->handStrength = 300;
    S->hand = {true, b, {0, 0}, {b->x0 - 0.06, b->y0}}; sim::run(*S, 0.4);
    CHECK(b->x * 1000 > 79, TextFmt("swung home it blocks the slider (stopped at %.1f mm)", b->x * 1000));
    S->hand = {true, g, {0, 0}, {g->x, g->y}, true, 0.02}; sim::run(*S, 0.6);
    double deg = g->sw * 180 / 3.14159265358979;
    CHECK(deg > 88 && deg <= 90.01 && g->swOut, TextFmt("pulled toward you it swings out to its stop (%.1f degrees)", deg));
    S->hand = {true, b, {0, 0}, {b->x0 - 0.06, b->y0}}; sim::run(*S, 0.4);
    CHECK(b->x * 1000 < 60, TextFmt("swung out, the slider goes past where it was (to %.1f mm)", b->x * 1000));
    CHECK(std::fabs(g->x * 1000 - 65) < 1 && std::fabs(g->y * 1000 - 30) < 1, TextFmt("swung out, it stays where it was in the side view (%.2f, %.2f)", g->x * 1000, g->y * 1000));
    // a wall beside it: the swing stops where its turned shape meets the wall
    auto W = sim::build(make(true, 0));
    auto* gw = W->find("gate");
    W->handStrength = 300;
    W->hand = {true, gw, {0, 0}, {gw->x, gw->y}, true, 0.02}; sim::run(*W, 0.6);
    double dw = gw->sw * 180 / 3.14159265358979;
    // the gate's far near corner (16 mm from the hinge, 3 mm toward you) reaches the wall's face (z 10) at about 27 degrees
    CHECK(dw > 22 && dw < 32, TextFmt("a wall beside it stops the swing where they meet (%.1f degrees)", dw));
    // a spring back
    auto K = sim::build(make(false, 5));
    auto* gk = K->find("gate");
    K->handStrength = 300;
    K->hand = {true, gk, {0, 0}, {gk->x, gk->y}, true, 0.02}; sim::run(*K, 0.5);
    double held = gk->sw * 180 / 3.14159265358979;
    K->hand.on = false; sim::run(*K, 1.0);
    double back = gk->sw * 180 / 3.14159265358979;
    CHECK(held > 30 && std::fabs(back) < 2 && !gk->swOut, TextFmt("with a spring it swings back home when let go (%.1f -> %.1f degrees)", held, back));
    // saved and loaded; an older part has none
    Design d3; designFromJson(designToJson(make(false, 5)), d3);
    const BodyDef& r = d3.bodies[d3.bodyIndex("gate")];
    CHECK(r.swing.on && r.swing.max == 90 && r.swing.k == 5 && r.swing.z == 0 && !d3.bodies[d3.bodyIndex("blk")].swing.on &&
          designToJson(loadPreset("blowback")).find("swing") == std::string::npos, "swinging saves and loads; older designs gain nothing");
}
static void liveProblemTests() {   // (0.10.17, Alpha 10) "why is it unstable" from the running physics
    std::printf("\n[liveproblems] what the running physics says is wrong\n");
    auto serious = [](const std::vector<MechProblem>& v) { int n = 0; for (auto& p : v) n += p.serious; return n; };
    auto has = [](const std::vector<MechProblem>& v, const char* w) { for (auto& p : v) if (p.text.find(w) != std::string::npos) return &p; return (const MechProblem*)nullptr; };
    for (const char* k : {"blowback", "tilting", "boltaction", "revolver", "pump"}) {
        auto v = liveProblems(loadPreset(k));
        std::string first = v.empty() ? std::string("-") : v[0].text;
        CHECK(serious(v) == 0, TextFmt("%s: nothing serious (%d notes; first: %s)", k, (int)v.size(), first.c_str()));
    }
    // a loose part with nothing holding it falls away
    {
        Design d = loadPreset("blank");
        BodyDef b; b.id = "loose"; b.name = "Loose block"; b.pts = {{50, 0}, {70, 0}, {70, 10}, {50, 10}}; b.thick = 4; b.layer = "A"; fixShape(b);
        b.pts = {{50, -30}, {70, -30}, {70, -20}, {50, -20}};   // (well above the frame)
        d.bodies.push_back(b);
        auto v = liveProblems(d);
        const MechProblem* p = has(v, "Loose block moves on its own");
        CHECK(p && p->serious && p->part == d.bodyIndex("loose"), TextFmt("a part with nothing holding it: told it moves on its own (%s)", v.empty() ? "-" : v[0].text.c_str()));
    }
    // a part drawn deep inside a fixed one
    {
        Design d = loadPreset("blank");
        BodyDef b; b.id = "sunk"; b.name = "Sunk block"; b.pts = {{50, 35}, {70, 35}, {70, 50}, {50, 50}}; b.thick = 4; b.layer = "A"; fixShape(b);
        d.bodies.push_back(b);
        BodyDef w; w.id = "stop"; w.name = "Stop"; w.fixed = true; w.pts = {{55, 20}, {65, 20}, {65, 45}, {55, 45}}; w.thick = 4; w.layer = "A"; fixShape(w); d.bodies.push_back(w);
        b.pts = {{50, 25}, {70, 25}, {70, 38}, {50, 38}};
        d.bodies[d.bodyIndex("sunk")].pts = b.pts;
        JointDef j; j.type = "track"; j.a = "sunk"; j.b = "frame"; j.p = {60, 30}; j.path = {{60, 30}, {60.2, 30}}; j.lockRot = true; d.joints.push_back(j);
        auto v = liveProblems(d);
        { std::string all; for (auto& p : v) all += p.text + " / "; CHECK(has(v, "Sunk block is drawn") != nullptr && has(v, "inside Stop") != nullptr, TextFmt("a part pinned deep inside another part: told it is stuck inside it (%s)", all.c_str())); }
    }
    // two pins fighting: a part pinned to two parts that move apart
    {
        Design d = loadPreset("blank");
        BodyDef a; a.id = "arm"; a.name = "Arm"; a.pts = {{40, 10}, {100, 10}, {100, 18}, {40, 18}}; a.thick = 4; a.layer = "B"; fixShape(a); d.bodies.push_back(a);
        BodyDef s2; s2.id = "slid"; s2.name = "Slider"; s2.pts = {{90, 0}, {110, 0}, {110, 30}, {90, 30}}; s2.thick = 4; s2.layer = "A"; fixShape(s2); d.bodies.push_back(s2);
        JointDef p1; p1.type = "pin"; p1.a = "arm"; p1.b = "frame"; p1.p = {45, 14}; d.joints.push_back(p1);
        JointDef p2; p2.type = "pin"; p2.a = "arm"; p2.b = "slid"; p2.p = {95, 14}; d.joints.push_back(p2);
        JointDef t; t.type = "track"; t.a = "slid"; t.b = "frame"; t.p = {100, 15}; t.path = {{60, 15}, {140, 15}}; t.lockRot = true; d.joints.push_back(t);
        JointDef sp; sp.type = "spring"; sp.a = "slid"; sp.b = "frame"; sp.pa = {110, 15}; sp.pb = {180, 15}; sp.rest = 10; sp.k = 20; d.joints.push_back(sp);
        auto v = liveProblems(d);
        CHECK(has(v, "pulled") != nullptr, TextFmt("a spring pulling a slider away from a pinned arm: told a joint is pulled apart (%d notes; first: %s)", (int)v.size(), v.empty() ? "-" : v[0].text.c_str()));
    }
}
static void acrossTest() {
    std::printf("\n[across] parts that slide across the gun\n");
    Design d = loadPreset("blank");
    BodyDef blk; blk.id = "blk"; blk.name = "Slider"; blk.pts = {{100, 20}, {120, 20}, {120, 40}, {100, 40}}; blk.thick = 4; blk.z = 0; blk.layer = "A"; fixShape(blk); d.bodies.push_back(blk);
    BodyDef sf; sf.id = "safety"; sf.name = "Safety"; sf.pts = {{60, 22}, {70, 22}, {70, 38}, {60, 38}}; sf.thick = 6; sf.z = 0; sf.layer = "A"; fixShape(sf);
    sf.acrossMin = 0; sf.acrossMax = 15; sf.acrossK = 0; d.bodies.push_back(sf);
    BodyDef wall; wall.id = "wall"; wall.name = "Wall"; wall.fixed = true; wall.pts = {{55, 10}, {75, 10}, {75, 50}, {55, 50}}; wall.thick = 4; wall.z = 12; wall.layer = "A"; fixShape(wall); d.bodies.push_back(wall);
    JointDef j; j.type = "track"; j.a = "blk"; j.b = "frame"; j.p = {110, 30}; j.path = {{20, 30}, {110, 30}}; j.lockRot = true; d.joints.push_back(j);
    JointDef js; js.type = "track"; js.a = "safety"; js.b = "frame"; js.p = {65, 30}; js.path = {{65, 30}, {65.2, 30}}; js.lockRot = true; d.joints.push_back(js);
    auto S = sim::build(d);
    auto* b = S->find("blk"); auto* sb = S->find("safety");
    CHECK(sb && sb->zFree && b && !b->zFree, "a part set to slide across is free across the gun; the others aren't");
    S->handStrength = 300;
    S->hand = {true, b, {0, 0}, {b->x0 - 0.06, b->y0}}; sim::run(*S, 0.4);
    double blockedAt = b->x * 1000;
    CHECK(blockedAt > 79, TextFmt("the safety where it's drawn blocks the slider (stopped at %.1f mm)", blockedAt));
    S->hand = {true, sb, {0, 0}, {sb->x, sb->y}, true, 0.015}; sim::run(*S, 0.4);
    double zs = sb->z * 1000;
    CHECK(zs > 6.5 && zs < 7.5, TextFmt("pushed across, it stops against the wall beside it (at %.2f mm, the wall's face at 7)", zs));
    S->hand = {true, b, {0, 0}, {b->x0 - 0.06, b->y0}}; sim::run(*S, 0.4);
    CHECK(b->x * 1000 < 60, TextFmt("moved aside, it lets the slider past (to %.1f mm)", b->x * 1000));
    // a spring back: it comes back toward where it's drawn and stops against the slider now beside it
    Design d2 = d; d2.bodies[d2.bodyIndex("safety")].acrossK = 0.5;
    JointDef pull; pull.type = "spring"; pull.a = "blk"; pull.b = "frame"; pull.pa = {100, 30}; pull.pb = {20, 30}; pull.rest = 30; pull.k = 0.5; pull.damp = 3; d2.joints.push_back(pull);
    auto S2 = sim::build(d2);
    auto* b2 = S2->find("blk"); auto* s2 = S2->find("safety");
    S2->handStrength = 300;
    sim::run(*S2, 0.3);
    CHECK(b2->x * 1000 > 79, "a spring pulling the slider back: the safety holds it");
    S2->hand = {true, s2, {0, 0}, {s2->x, s2->y}, true, 0.015}; sim::run(*S2, 0.4);
    CHECK(b2->x * 1000 < 74, TextFmt("held aside, the slider goes past (to %.1f mm; safety at %.2f mm)", b2->x * 1000, s2->z * 1000));
    S2->hand.on = false; sim::run(*S2, 0.4);
    double zHeld = s2->z * 1000;
    CHECK(zHeld > 4.9 && zHeld < 5.3, TextFmt("its spring pushes it back against the slider beside it (at %.2f mm; slider at %.1f)", zHeld, b2->x * 1000));
    S2->hand = {true, b2, {0, 0}, {b2->x0, b2->y0}}; sim::run(*S2, 0.6);   // the slider held home, clear of it
    CHECK(std::fabs(s2->z * 1000) < 0.3, TextFmt("with the slider home, the spring puts it back where it's drawn (%.2f mm)", s2->z * 1000));
    // saved and loaded; an older part without it isn't free
    Design d3; designFromJson(designToJson(d2), d3);
    const BodyDef& r = d3.bodies[d3.bodyIndex("safety")];
    CHECK(r.acrossMin == 0 && r.acrossMax == 15 && r.acrossK == 0.5 && d3.bodies[d3.bodyIndex("blk")].acrossMax == 0, "sliding across saves and loads");
    // a dropped magazine taken in the hand and moved across: it goes, and held off to the side it won't go into the well
    auto G = sim::build(loadPreset("blowback"));
    sim::run(*G, 0.1);
    sim::dropMagazine(*G); sim::run(*G, 0.6);
    sim::Body* M = nullptr;
    for (auto& b : G->bodies) if (b.isMag && b.loose && !b.gone) M = &b;
    CHECK(M != nullptr, "the blowback's magazine drops out");
    if (M) {
        double z0 = M->z;
        G->hand = {true, M, {0, 0}, {M->x, M->y - 0.01}, true, z0 + 0.03}; sim::run(*G, 0.5);
        double moved = (M->z - z0) * 1000;
        CHECK(std::fabs(moved - 30) < 1, TextFmt("a hand moves it 30 mm across (%.1f mm)", moved));
        sim::Joint* W = nullptr;
        for (auto& J : G->joints) if (J.type == sim::JT::Magwell) W = &J;
        V2 seat = W ? sim::wpt(*W->B, W->path.front()) : V2{M->x, M->y};
        V2 g = sim::wpt(*M, W ? W->la : V2{0, 0});
        G->hand = {true, M, W ? W->la : V2{0, 0}, {g.x + (seat.x - g.x), g.y + (seat.y - g.y)}, true, z0 + 0.03}; sim::run(*G, 0.6);
        CHECK(W && W->A != M, "pushed up off to the side of the well, it doesn't go in");
        G->hand.tz = z0; sim::run(*G, 0.4);
        double stopped = (M->z - z0) * 1000;
        CHECK(stopped > 5, TextFmt("brought back in line up there, it stops against the side of the grip (%.1f mm out)", stopped));
        G->hand.t = {G->hand.t.x, G->hand.t.y + 0.12}; sim::run(*G, 0.6);   // lower, clear of the gun, then in line
        double back = (M->z - z0) * 1000;
        CHECK(std::fabs(back) < 1, TextFmt("lower down, clear of the gun, it comes back in line (%.1f mm)", back));
    }
    // a loose round on the bench, taken in the hand and moved across; let go, it stays there
    auto R = sim::build(loadPreset("blowback"));
    sim::Body* rd = sim::spawnRound(*R, {60, 140});
    sim::run(*R, 0.3);
    CHECK(rd && rd->rs == sim::RS::Loose, "a round lies on the bench");
    if (rd) {
        R->hand = {true, rd, {0, 0}, {rd->x, rd->y - 0.005}, true, 0.025}; sim::run(*R, 0.4);
        double rz = rd->z * 1000;
        R->hand.on = false; R->hand.zSet = false; sim::run(*R, 0.3);
        CHECK(std::fabs(rz - 25) < 1 && std::fabs(rd->z * 1000 - 25) < 1, TextFmt("a hand moves a round 25 mm across, and it stays there (%.1f, then %.1f mm)", rz, rd->z * 1000));
    }
}

static void controlsAndSprings() {
    std::printf("Controls and springs\n");
    {   // the magazine catch is a real button: pressing it frees the magazine
        auto S = sim::build(loadPreset("legacy-tilting"));
        sim::run(*S, 0.05);
        sim::setKey(*S, "magrelease", true); sim::run(*S, 0.4); sim::setKey(*S, "magrelease", false); sim::run(*S, 0.3);
        CHECK(!sim::seatedMag(*S) && S->find("mag")->loose, "pressing the mag release button drops the magazine");
        CHECK(std::fabs(S->find("magbtn")->x - S->find("magbtn")->x0) < 0.0005, "its spring pushes the button back out");
    }
    {   // without pulling the trigger part far enough, nothing fires
        auto S = sim::build(loadPreset("legacy-tilting"));
        sim::run(*S, 0.05);
        S->pressed = true; S->trigger = true; sim::run(*S, 0.05);
        CHECK(S->shots == 0, "FIRE alone does nothing until the trigger part has been pulled");
        auto* tr = S->find("trigger");
        sim::setKey(*S, "fire", true); sim::run(*S, 0.05);
        double pulled = tr->a;
        sim::setKey(*S, "fire", false); S->trigger = false; sim::run(*S, 0.2);
        CHECK(S->shots == 1 && pulled > 0.1, "pulling the trigger part fires");
        CHECK(std::fabs(tr->a - pulled) > 0.1, "the leaf spring returns the trigger");
    }
    {   // coil springs: solid height is a hard stop, and a long unguided coil buckles
        Design d = loadPreset("blank");
        BodyDef b; b.id = "blk"; b.name = "Block"; b.pts = {{100, 20}, {120, 20}, {120, 40}, {100, 40}}; fixShape(b); d.bodies.push_back(b);
        JointDef j; j.type = "track"; j.a = "blk"; j.b = "frame"; j.p = {110, 30}; j.path = {{20, 30}, {110, 30}}; j.lockRot = true; d.joints.push_back(j);
        JointDef sp; sp.type = "spring"; sp.a = "blk"; sp.b = "frame"; sp.pa = {100, 30}; sp.pb = {0, 30}; sp.k = 2; sp.rest = 120; sp.kind = "coil"; sp.coilDia = 8; sp.wire = 1.5; sp.turns = 20; d.joints.push_back(sp);
        auto S = sim::build(d);
        auto* blk = S->find("blk");
        S->handStrength = 2000;
        S->hand = {true, blk, {0, 0}, {blk->x0 - 0.09, blk->y0}};
        sim::run(*S, 0.3);
        double len = (blk->x - 0.010) * 1000;  // spring end on the block is 10 mm behind its centre
        CHECK(len > 32.5, "a coil spring stops at its solid height");
        S->hand.t = {blk->x0 - 0.04, blk->y0}; sim::run(*S, 0.3);
        bool buckled = false;
        for (auto& J : S->joints) if (J.type == sim::JT::Spring) buckled = J.buckled;
        CHECK(buckled, "a long coil spring with no guide rod buckles");
        Design d2 = d;
        BodyDef rod; rod.id = "rod"; rod.name = "Rod"; rod.fixed = true; rod.pts = {{5, 29}, {95, 29}, {95, 31}, {5, 31}}; fixShape(rod); d2.bodies.push_back(rod);
        d2.joints.back().guide = "rod";
        auto S2 = sim::build(d2);
        auto* b2 = S2->find("blk");
        S2->hand = {true, b2, {0, 0}, {b2->x0 - 0.04, b2->y0}}; sim::run(*S2, 0.3);
        for (auto& J : S2->joints) if (J.type == sim::JT::Spring) buckled = J.buckled;
        CHECK(!buckled, "the same spring on a guide rod does not");
        // its own guide rod (0.9.34): no part to draw; a full-length one stops buckling, a short one doesn't
        auto squeezeWith = [&](double rodLen, double* force) {
            Design d3 = d;
            JointDef& s3 = d3.joints.back(); s3.rod = true; s3.rodAt = 1; s3.rodLen = rodLen;
            auto S3 = sim::build(d3);
            auto* b3 = S3->find("blk");
            S3->handStrength = 2000;
            S3->hand = {true, b3, {0, 0}, {b3->x0 - 0.04, b3->y0}}; sim::run(*S3, 0.3);
            bool bk = false;
            for (auto& J : S3->joints) if (J.type == sim::JT::Spring) { bk = J.buckled; if (force) *force = J.force; }
            return bk;
        };
        double fNone = 0, fFull = 0, fShort = 0;
        for (auto& J : S->joints) if (J.type == sim::JT::Spring) fNone = J.force;
        bool fullBk = squeezeWith(0, &fFull), shortBk = squeezeWith(20, &fShort);
        std::printf("  (squeezed 40 mm: no rod %.1f N buckled, rod over 90%% %.1f N, 20 mm rod %.1f N%s)\n", fNone, fFull, fShort, shortBk ? " buckled" : "");
        CHECK(!fullBk && fFull > fNone + 1, "its own full-length guide rod: no bowing out, it keeps pushing at full strength");
        CHECK(shortBk, "a 20 mm rod on a 120 mm spring doesn't stop it bowing out");
        JointDef t; t.type = "spring"; t.kind = "coil"; t.rest = 120; t.coilDia = 8; t.wire = 1.5;
        double free0 = springBuckleAt(t); t.rod = true; t.rodLen = 50; double half = springBuckleAt(t); t.rodLen = 110; double full = springBuckleAt(t);
        CHECK(half > free0 && full > 1e8, "a longer rod lets it squeeze further before it bows; over 90% of it, never");
        // saved and loaded: pin looks and the rod
        Design d4 = d; d4.joints.back().rod = true; d4.joints.back().rodAt = 1; d4.joints.back().rodDia = 4; d4.joints.back().rodLen = 70; d4.joints.back().rodColor = "#202020"; d4.joints.back().springColor = "#aa0000";
        JointDef pn; pn.type = "pin"; pn.a = "blk"; pn.b = "frame"; pn.p = {110, 30}; pn.pinHead = 3; pn.pinLen = 12; pn.pinColor = "#ffcc00"; d4.joints.push_back(pn);
        Design d5; designFromJson(designToJson(d4), d5);
        const JointDef& r5 = d5.joints[d5.joints.size() - 2]; const JointDef& p5 = d5.joints.back();
        CHECK(r5.rod && r5.rodAt == 1 && r5.rodDia == 4 && r5.rodLen == 70 && r5.rodColor == "#202020" && r5.springColor == "#aa0000" &&
              p5.pinHead == 3 && p5.pinLen == 12 && p5.pinColor == "#ffcc00", "a spring's rod and a pin's look save and load");
        Design d6; designFromJson(designToJson(d), d6);
        CHECK(!d6.joints.back().rod && d6.joints.back().springColor.empty(), "a spring without them saves without them");
    }
}

static void feedAndCartridges() {
    std::printf("Feeding, cartridges, magazine maker\n");
    {   // single shot: open, drop a round in by hand, close, fire
        auto S = sim::build(loadPreset("legacy-single"));
        auto* b = S->find("bolt");
        CHECK(!S->chambered && !sim::handLoad(*S), "single shot starts empty and cannot be loaded while closed");
        S->rollHand = {true, b, 90 * sim::D2R}; sim::run(*S, 0.4); S->rollHand.on = false;
        S->hand = {true, b, {0, 0}, {b->x0 - 0.09, b->y0}}; sim::run(*S, 0.6);
        CHECK(sim::handLoad(*S) && S->chambered, "a round can be dropped into the open chamber");
        S->hand.t = {b->x0 + 0.01, b->y0}; sim::run(*S, 0.6); S->hand.on = false;
        S->rollHand = {true, b, 0}; sim::run(*S, 0.4); S->rollHand.on = false;
        S->pressed = true; sim::run(*S, 0.02);
        CHECK(S->shots == 1, "closes and fires the hand-loaded round");
        S->rollHand = {true, b, 90 * sim::D2R}; sim::run(*S, 0.4); S->rollHand.on = false;
        S->hand = {true, b, {0, 0}, {b->x0 - 0.09, b->y0}}; sim::run(*S, 0.6);
        CHECK(!S->chambered && !S->inTransit, "nothing feeds by itself: it stays a single shot");
    }
    {   // single shot loaded with a physical round: pick it up, put it in the open action, close, fire
        auto S = sim::build(loadPreset("legacy-single"));
        auto* b = S->find("bolt");
        auto open = [&]() {
            S->rollHand = {true, b, 90 * sim::D2R}; sim::run(*S, 0.4); S->rollHand.on = false;
            S->hand = {true, b, {0, 0}, {b->x0 - 0.09, b->y0}}; sim::run(*S, 0.6); S->hand.on = false;
        };
        auto close = [&]() {
            S->hand = {true, b, {0, 0}, {b->x0 + 0.01, b->y0}}; sim::run(*S, 0.6); S->hand.on = false;
            S->rollHand = {true, b, 0}; sim::run(*S, 0.4); S->rollHand.on = false;
        };
        open();
        double ground = groundLevelMM(S->design);
        sim::Body* r = sim::spawnRound(*S, {60, ground - 20});
        sim::run(*S, 0.5);
        double low = -1e9;
        for (auto& l : r->lp) low = std::max(low, sim::wpt(*r, l).y);
        CHECK(r && r->loose && std::fabs(low - S->groundY) < 0.002, "a round put on the bench lies on the baseplate");
        // pick it up and hold it in the open action, just in front of the bolt face and in line with the bore
        sim::BoreLine L = sim::boreLine(*S);
        V2 grab = sim::wpt(*r, {0, 0});
        S->hand = {true, r, sim::lpt(*r, grab), grab};
        for (int k = 1; k <= 40; k++) {  // move the hand up to the port over 0.4 s
            V2 tgt{L.face.x - L.dir.x * 0.02 + (r->x - (r->x + std::cos(r->a) * r->headLx)), L.face.y - L.dir.y * 0.02};
            S->hand.t = {grab.x + (tgt.x - grab.x) * k / 40, grab.y + (tgt.y - grab.y) * k / 40};
            sim::run(*S, 0.01);
        }
        CHECK(r->staged && !S->chambered, "held in line with the bore in the open action, it drops into place");
        S->hand.on = false; sim::run(*S, 0.3);
        CHECK(r->staged, "it stays in the action when let go");
        close();
        CHECK(r->gone && S->chambered && sim::inBattery(*S), "closing the bolt pushes it into the chamber");
        S->pressed = true; sim::run(*S, 0.02);
        CHECK(S->shots == 1, "and it fires");
        open();
        CHECK(!S->chambered && sim::looseRounds(*S) == 0, "opening after the shot throws out only the empty case");
        // load again, close, then open without firing: the live round comes out and can be picked up
        sim::Body* r2 = sim::spawnRound(*S, {L.face.x * 1000 - 25, L.face.y * 1000});
        V2 g2 = sim::wpt(*r2, {0, 0});
        S->hand = {true, r2, sim::lpt(*r2, g2), g2}; sim::run(*S, 0.05); S->hand.on = false;
        CHECK(r2->staged, "a round placed straight into the open action drops in");
        close();
        CHECK(S->chambered, "and chambers");
        open(); sim::run(*S, 0.8);
        sim::Body* out = nullptr;
        for (auto& bb : S->bodies) if (bb.isRound && !bb.gone) out = &bb;
        CHECK(!S->chambered && out && out->loose && out->grounded, "opening a loaded action ejects the live round onto the bench");
    }
    {   // racking a loaded pistol throws out the chambered round and feeds the next
        auto S = sim::build(loadPreset("legacy-tilting"));
        auto* sl = S->find("slide");
        int before = sim::seatedMag(*S)->rounds;
        S->hand = {true, sl, {-0.06, -0.006}, {sl->x0 - 0.06 - 0.035, sl->y0 - 0.006}}; sim::run(*S, 0.25);
        S->hand.on = false; sim::run(*S, 0.4);
        CHECK(sim::looseRounds(*S) == 1 && S->chambered && sim::seatedMag(*S)->rounds == before - 1, "racking a loaded pistol ejects the live round and chambers the next");
    }
    {
        BreechDef br; br.cart = cartridgePresets()[5]; br.cartImpulse = true; applyCartridge(br);
        CHECK(br.cart.name == "7.62x54mmR" && br.roundLen > 77 && br.impulse > 9 && br.impulse < 13, "cartridge presets set round size and recoil");
    }
    {   // extended magazine: taller, still feeds
        Design d = loadPreset("legacy-tilting");
        int mi = d.bodyIndex("mag");
        double h13 = d.bodies[mi].gen.H;
        d.bodies[mi].magCap = 33; generateMagazine(d, mi);
        CHECK(d.bodies[mi].gen.H > h13 * 2, "a 33-round magazine is generated much longer");
        auto S = sim::build(d);
        CHECK(sim::seatedMag(*S) && sim::seatedMag(*S)->rounds == 33, "and it seats with 33 rounds");
        sim::run(*S, 0.05);
        S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06);
        sim::setKey(*S, "fire", false); S->trigger = false; sim::run(*S, 0.2);
        CHECK(S->shots == 1 && S->chambered && sim::seatedMag(*S)->rounds == 32, "and feeds the gun");
        d.bodies[mi].gen.curve = 25; generateMagazine(d, mi);
        auto S2 = sim::build(d);
        CHECK(sim::seatedMag(*S2) != nullptr, "a curved magazine also seats");
    }
    {   // rounded corners and curved edges change the real shape
        BodyDef b; b.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(b);
        double a0 = std::fabs(sim::polyArea(outlineOf(b)));
        b.rad = {5, 5, 5, 5};
        double a1 = std::fabs(sim::polyArea(outlineOf(b)));
        b.rad = {0, 0, 0, 0}; b.bulge = {0, 3, 0, 0};
        double a2 = std::fabs(sim::polyArea(outlineOf(b)));
        CHECK(a1 < a0 - 15 && a2 > a0 + 30, "fillets remove area and outward curves add it");
    }
}

static void blowbackAndEditing() {
    std::printf("Blowback pistol and editing tools\n");
    {
        auto S = sim::build(loadPreset("legacy-blowback"));
        sim::run(*S, 0.05);
        CHECK(sim::inBattery(*S) && S->chambered, "blowback pistol rests in battery with a round chambered");
        auto* sl = S->find("slide");
        double minSlide = 0;
        for (int shot = 0; shot < 3; shot++) {
            sim::setKey(*S, "fire", true); S->trigger = true; S->pressed = true;
            for (int i = 0; i < 60; i++) { sim::run(*S, 0.001); minSlide = std::min(minSlide, (sl->x - sl->x0) * 1000); }
            sim::setKey(*S, "fire", false); S->trigger = false;
            sim::run(*S, 0.2);
        }
        CHECK(S->shots == 3, "fires three shots, one per trigger pull");
        CHECK(minSlide < -25 && minSlide > -33, "the slide runs back on its drawn rails to the stop");
        CHECK(sim::inBattery(*S) && S->chambered && sim::seatedMag(*S)->rounds == 10, "feeds every shot from the magazine");
    }
    {   // knife: a frame drawn as one block, cut into a slide and a frame
        BodyDef b; b.pts = {{0, 0}, {100, 0}, {100, 40}, {0, 40}}; fixShape(b);
        auto pcs = splitBody(b, {-5, 20}, {105, 20});
        CHECK(pcs.size() == 2 && std::fabs(std::fabs(sim::polyArea(pcs[0].pts)) - 2000) < 1, "the knife cuts a block into two parts");
        BodyDef u; u.pts = {{0, 0}, {10, 0}, {10, 30}, {30, 30}, {30, 0}, {40, 0}, {40, 40}, {0, 40}}; fixShape(u);
        CHECK(splitBody(u, {-5, 15}, {45, 15}).size() == 3, "cutting across a U makes three pieces");
        BodyDef m = u; mirrorBody(m, {50, 0}, {50, 1});
        CHECK(std::fabs(std::fabs(sim::polyArea(m.pts)) - std::fabs(sim::polyArea(u.pts))) < 0.01 && m.pts[0].x >= 60, "mirroring keeps the shape and moves it across the axis");
        BodyDef f = u; flipBody(f, true);
        CHECK(std::fabs(std::fabs(sim::polyArea(f.pts)) - std::fabs(sim::polyArea(u.pts))) < 0.01 && sim::polyArea(f.pts) * sim::polyArea(u.pts) > 0, "flipping keeps the area and the winding");
        BodyDef sd = b; subdivideBody(sd);
        CHECK(sd.pts.size() == 8 && sd.rad.size() == 8 && std::fabs(sim::polyArea(sd.pts) - sim::polyArea(b.pts)) < 0.01, "subdividing doubles the vertices without changing the shape");
        BodyDef ci; ci.pts = circlePts({0, 0}, 10, &ci.bulge); fixShape(ci);
        auto halves = splitBody(ci, {-20, 0}, {20, 0});
        CHECK(halves.size() == 2 && std::fabs(std::fabs(sim::polyArea(halves[0].pts)) - 157) < 4, "cutting a circle keeps its curved edges");
    }
}

// The physical blowback pistol: every round, case, lip, ramp and the ejector is a real part. These check that the
// design as drawn runs, and that breaking the design breaks it the way it would break a real gun.
static BodyDef* findDef(Design& d, const std::string& id) { for (auto& b : d.bodies) if (b.id == id) return &b; return nullptr; }
static sim::Body* rootOf(sim::Body* b) { return b->root ? b->root : b; }
static std::unique_ptr<sim::Sim> shootPistol(const Design& d, int pulls = 7) {
    auto S = sim::build(d);
    sim::run(*S, 0.05);
    for (int s = 0; s < pulls && S->malf == sim::Malf::None; s++) {
        sim::setKey(*S, "fire", true); sim::run(*S, 0.08);
        sim::setKey(*S, "fire", false); sim::run(*S, 0.5);
    }
    return S;
}
static void rackSlide(sim::Sim& S) {
    sim::Body* sl = rootOf(S.find("slide"));
    S.hand = {true, sl, {0, 0}, {sl->x0 - 0.046, sl->y0}}; sim::run(S, 0.25);  // all the way back to the stop
    S.hand.on = false; sim::run(S, 0.3);
}
static void physicalPistol(const char* key) {
    const Design base = loadPreset(key);
    std::printf("%s (physical parts)\n", base.name.c_str());
    const bool tilting = std::string(key) == "tilting";
    int cap = 0;
    for (auto& b : base.bodies) if (b.magazine) cap = b.magCap;
    {
        auto S = shootPistol(base, cap + 1);
        CHECK(S->shots == cap + 1 && S->fed == cap && S->malf == sim::Malf::None, "as drawn it fires the chambered round and feeds every round from the magazine");
        int cases = 0;
        for (auto& b : S->bodies) if (b.isCase && !b.gone) cases++;
        CHECK(cases >= 7, "every empty case is thrown clear as a real part");
        CHECK(S->recoilImpulse > 1 && S->recoilImpulse < 10, "the frame feels a plausible recoil impulse");
    }
    if (tilting) {  // locked breech: barrel and slide recoil together, then the cam pulls the barrel down and stops it
        auto S = sim::build(base);
        sim::run(*S, 0.05);
        sim::Body *br = S->find("barrel"), *sl = rootOf(S->find("slide"));
        sim::setKey(*S, "fire", true);
        double minB = 0, minS = 0, gapAt2 = -1, dropMax = 0;
        for (int i = 0; i < 480; i++) {
            sim::substep(*S);
            minB = std::min(minB, (br->x - br->x0) * 1000); minS = std::min(minS, (sl->x - sl->x0) * 1000);
            if (gapAt2 < 0 && (sl->x - sl->x0) < -0.002) gapAt2 = sim::breechGap(*S);
            dropMax = std::max(dropMax, (br->y - br->y0) * 1000);
        }
        CHECK(gapAt2 >= 0 && gapAt2 < 0.6, "barrel and slide stay locked for the first 2 mm");
        CHECK(minB < -5.5 && minB > -8 && dropMax > 1.2, "then the cam drops the barrel and stops it about 6 mm back");
        CHECK(minS < -40, "while the slide runs on to its stop");
    }
    {
        auto S = sim::build(base);
        sim::run(*S, 0.05);
        sim::setKey(*S, "fire", true); sim::run(*S, 0.5);
        CHECK(S->shots == 1, "holding the trigger fires once: the connector drops the link off the sear");
        sim::setKey(*S, "fire", false); sim::run(*S, 0.1);
        sim::setKey(*S, "fire", true); sim::run(*S, 0.1);
        CHECK(S->shots == 2, "letting the trigger out resets it for the next shot");
    }
    {
        auto S = sim::build(base);
        sim::run(*S, 0.05);
        int before = sim::seatedMag(*S)->rounds, loose = sim::looseRounds(*S);
        rackSlide(*S);
        CHECK(S->chambered && sim::inBattery(*S) && sim::seatedMag(*S)->rounds == before - 1 && sim::looseRounds(*S) == loose + 1,
              "racking by hand throws out the live round and chambers the next");
    }
    {
        Design d = base;
        for (auto& b : d.bodies) if (b.magazine) { b.gen.top.y += 3.5; generateMagazine(d, (int)(&b - &d.bodies[0])); }
        auto S = shootPistol(d);
        CHECK(S->shots == 1 && S->malf == sim::Malf::FailureToFeed, "a magazine that sits too low: the slide passes over the round, failure to feed");
    }
    {
        Design d = base;
        for (size_t i = 0; i < d.bodies.size(); i++) if (d.bodies[i].id == "ejector") { d.bodies.erase(d.bodies.begin() + i); break; }
        auto S = shootPistol(d);
        if (!tilting) CHECK(S->shots == 1 && S->malf == sim::Malf::FailureToEject, "without an ejector the case rides back in: failure to eject");
        // the tilting gun's case swings off the extractor into the next round's way instead, so the next round doesn't feed
        else CHECK(S->shots == 1 && (S->malf == sim::Malf::FailureToEject || S->malf == sim::Malf::FailureToFeed), "without an ejector it jams on the next round");
        // clear it by hand: hold the slide back, pick the case off the breech face, let the slide go
        sim::Body* sl = rootOf(S->find("slide"));
        S->handStrength = 150;   // (a careful hand: a hard yank can flick the case off the claw)
        S->hand = {true, sl, {0, 0}, {sl->x0 - 0.046, sl->y0}}; sim::run(*S, 0.25);
        sim::Body* cs = nullptr;
        for (auto& b : S->bodies) if (b.isCase && !b.gone && b.rs != sim::RS::Loose) cs = &b;
        if (!tilting) CHECK(cs && cs->rs == sim::RS::Clawed, "with the slide held back the case is still on the extractor");
        // (on the tilting gun it usually falls off by itself once the slide is all the way back)
        if (cs) { V2 g = sim::wpt(*cs, {0, 0}); S->hand = {true, cs, {0, 0}, {g.x, g.y - 0.04}}; sim::run(*S, 0.3); }
        S->hand.on = false; sim::run(*S, 0.5);
        CHECK(S->chambered && S->malf == sim::Malf::None && sim::inBattery(*S), "picking the case out by hand clears it, and the slide chambers a round");
    }
    if (!tilting) {
        Design d = base;
        auto* w = findDef(d, "wall_r");
        w->pts = {{5, 8}, {70, 8}, {70, 26}, {76, 26}, {76, 8}, {152, 8}, {152, 27}, {5, 27}}; w->rad.clear(); w->bulge.clear(); fixShape(*w);
        auto* t = findDef(d, "slide");
        t->pts = {{5, 8}, {86, 8}, {86, 13.3}, {5, 13.3}}; t->rad.clear(); t->bulge.clear(); fixShape(*t);
        auto S = shootPistol(d);
        CHECK(S->shots == 1 && S->malf != sim::Malf::None, "an ejection port too small to pass the case jams the gun");
    }
}

// The bolt-action rifle: turn bolt locked by its lugs, cock-on-close striker, magazine, ejector, all real parts.
static void workBolt(sim::Sim& S, double stroke = 0.09) {  // fire, lift the handle, pull back, push home, turn down
    auto* b = S.find("bolt");
    sim::setKey(S, "fire", true); sim::run(S, 0.12); sim::setKey(S, "fire", false); sim::run(S, 0.1);
    S.rollHand = {true, b, 90 * sim::D2R, 0}; sim::run(S, 0.25);
    S.hand = {true, b, {0, 0}, {b->x0, b->y0}};
    for (int k = 1; k <= 50; k++) { S.hand.t = {b->x0 - stroke * k / 50, b->y0}; sim::run(S, 0.006); }  // about 1.5 m/s
    sim::run(S, 0.2);
    for (int k = 1; k <= 50; k++) { S.hand.t = {b->x0 - stroke + (stroke + 0.005) * k / 50, b->y0}; sim::run(S, 0.006); }
    sim::run(S, 0.3);
    S.rollHand.t = 0; sim::run(S, 0.3); S.rollHand.on = false; S.hand.on = false; sim::run(S, 0.1);
}
static void boltRifle() {
    std::printf("Bolt-action and single-shot rifles (physical parts)\n");
    const Design base = loadPreset("boltaction");
    {
        auto S = sim::build(base);
        sim::run(*S, 0.1);
        auto* b = S->find("bolt");
        S->hand = {true, b, {0, 0}, {b->x0 - 0.05, b->y0}}; sim::run(*S, 0.3); S->hand.on = false;
        CHECK(travel(*S, "bolt") > -1.0, "with the handle down the lugs sit behind their shoulders: the bolt won't come back");
        sim::run(*S, 0.2);
        for (int i = 0; i < 6; i++) { workBolt(*S); if (std::getenv("GUNSMITH_BOLTDBG")) std::printf("   cycle %d: shots %d fed %d chambered %d spent %d gap %.2f malf %s\n", i, S->shots, S->fed, (int)S->chambered, (int)S->spent, sim::breechGap(*S), sim::malfName(S->malf));
            if (std::getenv("GUNSMITH_BOLTDBG") && sim::breechGap(*S) > 1) for (auto& x : S->bodies) if (x.isRound && !x.gone) std::printf("     round rs %d case %d x %.1f y %.1f a %.1f tilt %.1f inCh %d\n", (int)x.rs, (int)x.isCase, x.x * 1000, x.y * 1000, x.a * 57.3, x.tilt * 57.3, (int)x.inChamber); }
        int cases = 0;
        for (auto& x : S->bodies) if (x.isCase && !x.gone && x.rs == sim::RS::Loose) cases++;
        std::printf("  bolt: shots %d fed %d malf %s\n", S->shots, S->fed, sim::malfName(S->malf));
        CHECK(S->shots == 6 && S->fed == 5 && S->malf == sim::Malf::None, "fires the chambered round and all five from the magazine, one per stroke of the bolt");
        CHECK(cases == 6, "every empty case is pulled out and thrown clear by the ejector");
    }
    {
        Design d = base;
        for (size_t i = 0; i < d.bodies.size(); i++) if (d.bodies[i].id == "ejector") { d.bodies.erase(d.bodies.begin() + i); break; }
        auto S = sim::build(d); sim::run(*S, 0.1);
        workBolt(*S);
        CHECK(S->shots == 1 && S->malf == sim::Malf::FailureToEject, "without an ejector the case stays on the bolt face: failure to eject");
    }
    {
        Design d = base;
        d.breech.feedHelp = 0;   // (only the parts as drawn)
        for (auto& b : d.bodies) if (b.magazine) { b.gen.top.y += 4; generateMagazine(d, (int)(&b - &d.bodies[0])); }
        auto S = sim::build(d); sim::run(*S, 0.1);
        workBolt(*S);
        CHECK(S->shots == 1 && S->malf == sim::Malf::FailureToFeed, "a magazine sitting too low: the bolt rides over the round, failure to feed");
        auto lowBy = [&](double low, double help) {
            Design e = base; e.breech.feedHelp = help;
            for (auto& b : e.bodies) if (b.magazine) { b.gen.top.y += low; generateMagazine(e, (int)(&b - &e.bodies[0])); }
            auto T = sim::build(e); sim::run(*T, 0.1); workBolt(*T);
            return T->shots == 1 && T->chambered && T->malf == sim::Malf::None;
        };
        CHECK(lowBy(4, 1) && !lowBy(6, 1), "feeding help: 4 mm low it still feeds, 6 mm low it jams");
    }
    {   // the single shot: open, put a round from the bench into the action by hand, close, fire
        auto S = sim::build(loadPreset("single"));
        sim::run(*S, 0.1);
        auto* b = S->find("bolt");
        CHECK(!sim::seatedMag(*S) && S->chambered, "the single shot has no magazine and starts with a round chambered");
        int ok = 0;
        for (int n = 0; n < 2; n++) {
            sim::setKey(*S, "fire", true); sim::run(*S, 0.12); sim::setKey(*S, "fire", false); sim::run(*S, 0.1);
            S->rollHand = {true, b, 90 * sim::D2R, 0}; sim::run(*S, 0.25);
            S->hand = {true, b, {0, 0}, {b->x0, b->y0}};
            for (int k = 1; k <= 50; k++) { S->hand.t = {b->x0 - 0.09 * k / 50, b->y0}; sim::run(*S, 0.006); }
            sim::run(*S, 0.3); S->hand.on = false;
            sim::Body* r = sim::spawnRound(*S, {60, groundLevelMM(S->design) - 20});
            sim::run(*S, 0.3);
            sim::BoreLine L = sim::boreLine(*S);
            V2 grab = sim::wpt(*r, {0, 0});
            S->hand = {true, r, sim::lpt(*r, grab), grab};
            for (int k = 1; k <= 40; k++) {
                V2 tgt{L.face.x - L.dir.x * 0.02 - std::cos(r->a) * r->headLx, L.face.y - L.dir.y * 0.02};
                S->hand.t = {grab.x + (tgt.x - grab.x) * k / 40, grab.y + (tgt.y - grab.y) * k / 40};
                sim::run(*S, 0.01);
            }
            S->hand.on = false; sim::run(*S, 0.2);
            S->hand = {true, b, {0, 0}, {b->x0 - 0.09, b->y0}};
            for (int k = 1; k <= 50; k++) { S->hand.t = {b->x0 - 0.09 + 0.095 * k / 50, b->y0}; sim::run(*S, 0.006); }
            sim::run(*S, 0.3);
            S->rollHand.t = 0; sim::run(*S, 0.3); S->rollHand.on = false; S->hand.on = false; sim::run(*S, 0.1);
            if (S->chambered && sim::inBattery(*S)) ok++;
        }
        sim::setKey(*S, "fire", true); sim::run(*S, 0.12);
        CHECK(ok == 2 && S->shots == 3, "each round loaded by hand is pushed into the chamber by the bolt and fires");
    }
}

static void roundTrip() {
    std::printf("Blueprint JSON\n");
    Design a = loadPreset("longrecoil"), b;
    bool ok = designFromJson(designToJson(a), b);
    CHECK(ok && b.bodies.size() == a.bodies.size() && b.joints.size() == a.joints.size(), "survives save and load");
    CHECK(b.format == GUNSMITH_BLUEPRINT_FORMAT && b.savedWith == std::string("PolyGun ") + version::text() && blueprintVersionNote(b).empty(),
          "records the version that saved it");
    std::string old = designToJson(a);
    auto cut = [&](const std::string& key) {  // remove "key":value, from the compact JSON
        size_t a = old.find("\"" + key + "\""), b = old.find(',', a);
        if (a != std::string::npos) old.erase(a, b - a + 1);
    };
    cut("format"); cut("savedWith");  // now it looks like a blueprint from before versioning
    Design c;
    CHECK(designFromJson(old, c) && c.savedWith.empty() && blueprintVersionNote(c).empty(), "still opens blueprints from before versioning");
    std::string newer = designToJson(a);
    newer.replace(newer.find("\"format\":1"), 10, "\"format\":99");
    Design e;
    CHECK(designFromJson(newer, e) && !blueprintVersionNote(e).empty(), "warns about blueprints from a newer version");
}

void mapTests(int& failures);

static double outlineArea(const BodyDef& b) {
    auto p = outlineOf(b);
    double a = 0;
    for (size_t i = 0, j = p.size() - 1; i < p.size(); j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
    return std::fabs(a) / 2;
}
static void edgeSplitting() {
    std::printf("Splitting edges\n");
    BodyDef b; b.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(b);
    int v = splitEdge(b, 0);
    CHECK(v == 1 && b.pts.size() == 5 && std::fabs(b.pts[1].x - 20) < 1e-9 && std::fabs(b.pts[1].y) < 1e-9, "a straight edge splits exactly halfway");
    CHECK(std::fabs(outlineArea(b) - 800) < 1e-6, "the shape doesn't change");
    BodyDef c; c.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(c);
    c.bulge[2] = 6;  // the bottom edge bows outward (y down)
    double before = outlineArea(c);
    splitEdge(c, 2);
    CHECK(c.pts.size() == 5 && std::fabs(c.pts[3].x - 20) < 0.01 && std::fabs(c.pts[3].y - 26) < 0.01, "a curved edge splits on the curve");
    CHECK(std::fabs(outlineArea(c) - before) < before * 0.005, "and the curve keeps its shape");
    BodyDef d; d.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(d);
    subdivideBody(d);
    CHECK(d.pts.size() == 8 && std::fabs(d.pts[1].x - 20) < 1e-9 && std::fabs(d.pts[3].y - 10) < 1e-9, "splitting all edges halves each one");
    BodyDef e; e.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(e);
    for (int k = 0; k < 10; k++) subdivideBody(e);
    CHECK((int)e.pts.size() == MAX_CORNERS && std::fabs(outlineArea(e) - 800) < 1e-6, "splitting over and over stops at the corner limit, with the shape unchanged");
    CHECK(splitEdge(e, 0) == -1 && subdivideBody(e) == 0 && (int)e.pts.size() == MAX_CORNERS, "a part at the limit takes no more corners");
    // one long edge on top, the bottom already in many small pieces: two corners' room left
    BodyDef f; f.pts = {{0, 0}, {60, 0}, {60, 2}};
    int bottom = MAX_CORNERS - 5;
    for (int k = 1; k < bottom; k++) f.pts.push_back({60 - 60.0 * k / bottom, 2});
    f.pts.push_back({0, 2}); fixShape(f);
    subdivideBody(f);
    double longest = 0;
    for (size_t i = 0; i < f.pts.size(); i++) { V2 p = f.pts[i], q = f.pts[(i + 1) % f.pts.size()]; longest = std::max(longest, std::hypot(q.x - p.x, q.y - p.y)); }
    CHECK((int)f.pts.size() == MAX_CORNERS && longest < 31, "when they can't all be split, the longest edges are split first");
    BodyDef g; g.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; fixShape(g);
    g.pts.clear();  // an old blueprint's part with far too many corners: a rectangle with a corner every 1 mm
    for (int x = 0; x < 40; x++) g.pts.push_back({(double)x, 0});
    for (int y = 0; y < 20; y++) g.pts.push_back({40, (double)y});
    for (int x = 40; x > 0; x--) g.pts.push_back({(double)x, 20});
    for (int y = 20; y > 0; y--) g.pts.push_back({0, (double)y});
    g.rad.clear(); g.bulge.clear(); fixShape(g);
    simplifyBody(g);
    CHECK((int)g.pts.size() <= MAX_CORNERS && std::fabs(outlineArea(g) - 800) < 1e-6, "simplifying an over-split part keeps its shape");
}

// The built-in hammer or striker: no parts, but the action has to cock it, and the fire mode decides follow-up shots.
static int pullAndHold(sim::Sim& S, double holdS, double releaseS = 0.1) {
    int before = S.shots;
    S.pressed = true; S.trigger = true;
    sim::run(S, holdS);
    S.trigger = false;
    sim::run(S, releaseS);
    return S.shots - before;
}
static void builtInFireControl() {
    std::printf("Built-in fire control\n");
    Design base = loadPreset("longrecoil");
    base.breech.ignition = "button";
    {
        Design d = base; d.breech.fireMode = "semi"; d.breech.autoFire = false; d.breech.cockAt = 20;
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(pullAndHold(*S, 0.3) == 1, "semi: holding the trigger fires once");
        CHECK(S->cocked, "semi: the action cocked it again");
        CHECK(pullAndHold(*S, 0.3) == 1, "semi: a fresh pull fires again");
    }
    {
        Design d = base; d.breech.fireMode = "semi"; d.breech.autoFire = false; d.breech.cockAt = 500;  // the bolt never opens that far
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(pullAndHold(*S, 0.3) == 1, "fires the first shot from a cocked start");
        CHECK(!S->cocked, "stays down when the action doesn't open far enough");
        CHECK(pullAndHold(*S, 0.3) == 0 && S->deadPull, "single action: a pull with it down does nothing");
        S->design.breech.doubleAction = true;
        CHECK(pullAndHold(*S, 0.3) == 1, "double action: the pull cocks and fires it");
    }
    {
        Design d = base; d.breech.fireMode = "burst"; d.breech.autoFire = false; d.breech.burst = 2; d.breech.cockAt = 20;
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(pullAndHold(*S, 0.6) == 2, "burst of two: holding fires exactly two");
        CHECK(pullAndHold(*S, 0.6) == 2, "burst of two: the next pull fires two more");
    }
    {
        Design d = base; d.breech.fireMode = "auto"; d.breech.cockAt = 20;
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(pullAndHold(*S, 0.3) >= 3, "full-auto: keeps firing while held");
    }
    {
        Design d = base; d.breech.fireMode = "semi"; d.breech.autoFire = false; d.breech.lockTime = 5;
        auto S = sim::build(d); sim::run(*S, 0.003);
        double t0 = S->t;
        S->pressed = true; S->trigger = true;
        sim::run(*S, 0.004);
        bool notYet = S->shots == 0;
        sim::run(*S, 0.003);
        CHECK(notYet && S->shots == 1 && S->fireT - t0 >= 0.0049, "lock time delays the shot");
    }
    {
        Design d = base; d.breech.fireMode = "burst"; d.breech.burst = 4; d.breech.cockAt = 12.5; d.breech.doubleAction = true;
        d.breech.lockTime = 2.5; d.breech.hammer = "hammer";
        Design r;
        bool ok = designFromJson(designToJson(d), r);
        auto& b = r.breech;
        CHECK(ok && b.fireMode == "burst" && b.burst == 4 && b.cockAt == 12.5 && b.doubleAction && b.lockTime == 2.5 && b.hammer == "hammer",
              "fire control settings survive saving");
        std::string old = designToJson(base);
        for (const char* k : {"\"cockAt\"", "\"fireMode\""}) {  // as written by older versions
            size_t at = old.find(k);
            if (at != std::string::npos) old.erase(at, old.find(',', at) - at + 1);
        }
        Design o;
        CHECK(designFromJson(old, o) && o.breech.cockAt == 0 && o.breech.fireMode == "auto", "older blueprints stay always-cocked and keep full-auto");
    }
}

// Magazines on the bench: loading one round at a time, topping up, and tidying away what's been left lying about.
static void benchHousekeeping() {
    std::printf("Bench housekeeping\n");
    {   // a long session: rounds and cases are reused, so the gun keeps feeding however many shots are fired
        sim::ReliabilityOptions o; o.rounds = 160;
        auto R = sim::runReliability(loadPreset("blowback"), o);
        CHECK(R.fired == 160, "fires 160 physical rounds without running out of room");
    }
    auto S = sim::build(loadPreset("blowback"));
    sim::run(*S, 0.01);
    sim::dropMagazine(*S);
    sim::run(*S, 1.0);
    sim::Body* M = nullptr;
    for (auto& b : S->bodies) if (b.isMag && b.loose && !b.gone) M = &b;
    CHECK(M != nullptr, "the dropped magazine lies on the bench");
    if (!M) return;
    int cap = M->d->magCap;
    M->rounds = cap - 2;
    CHECK(sim::fillMagazines(*S) == 2 && M->rounds == cap, "topping up fills it");
    M->rounds = 0;
    V2 lips;
    CHECK(sim::magLoadPoint(*S, *M, lips), "knows where its feed lips are");
    for (int k = 0; k < 3; k++) {  // pick a round up and push it in at the lips
        sim::Body* r = sim::spawnRound(*S, {lips.x * 1000 - 60, lips.y * 1000 - 40});
        if (!r) break;
        S->hand.on = true; S->hand.b = r; S->hand.l = {0, 0}; S->hand.t = {r->x, r->y};
        for (int i = 1; i <= 40; i++) { S->hand.t = {r->x + (lips.x - r->x) * i / 40.0, r->y + (lips.y - r->y) * i / 40.0}; sim::run(*S, 0.002); if (r->gone) break; }
        S->hand.on = false;
    }
    CHECK(M->rounds == 3, "three rounds pushed in one at a time");
    sim::tidy(*S, 15, 10, 30);
    CHECK(!M->gone, "a dropped magazine stays until its time is up");
    S->hand.on = true; S->hand.b = M; S->hand.l = {0, 0}; S->hand.t = {M->x, M->y};
    sim::tidy(*S, 20, 10, 30);
    CHECK(!M->gone, "picking it up starts its time again");
    S->hand.on = false;
    sim::tidy(*S, 31, 10, 30);
    CHECK(M->gone, "a magazine left alone (with rounds in it too) is cleared away");
    {   // at most so many lie out: a new one clears away the oldest, never the one in the hand
        int first = S->spawned;
        sim::Body* held = nullptr;
        for (int k = 0; k < 10; k++) {
            sim::Body* m = sim::spawnMagazine(*S, {80.0 + 45 * k, 60}, false);
            if (k == 0) held = m;
        }
        S->hand.on = true; S->hand.b = held; S->hand.l = {0, 0}; S->hand.t = {held->x, held->y};
        sim::tidy(*S, 0, 10, 30, 6);
        int oldest = 1 << 30; for (auto& b : S->bodies) if (b.isMag && b.loose && !b.gone && &b != held) oldest = std::min(oldest, b.born);
        CHECK(sim::looseMagazines(*S) == 6 && !held->gone && oldest == first + 5, "at most 6 lie out: the oldest went first, the held one stays");
        S->hand.on = false;
        sim::run(*S, 0.05);
        CHECK(sim::seatedMag(*S) || sim::magwell(*S), "(the gun is untouched)");
    }
    // spent cases
    auto P = sim::build(loadPreset("blowback"));
    sim::run(*P, 0.003);
    for (int shot = 0; shot < 3; shot++) {
        P->pressed = true; P->trigger = true; sim::setKey(*P, "fire", true);
        sim::run(*P, 0.06);
        P->pressed = false; P->trigger = false; sim::setKey(*P, "fire", false);
        sim::run(*P, 0.25);
    }
    sim::run(*P, 1.5);
    auto cases = [&] { int n = 0; for (auto& b : P->bodies) if (b.isCase && !b.gone) n++; return n; };
    int before = cases();
    sim::tidy(*P, 5);
    int mid = cases();
    sim::tidy(*P, 6);
    CHECK(before >= 2 && mid == before && cases() == 0, "spent cases are cleared after 10 seconds on the bench");
}

// Magazine springs and lips: a weak spring can't get the next round up in time; the defaults feed cleanly.
static void magazineSprings() {
    std::printf("Magazine springs and lips\n");
    auto burst = [](double spring, double lips) {
        Design d = loadPreset("tilting");
        d.breech.ignition = "button"; d.breech.fireMode = "auto"; d.breech.autoFire = true; d.breech.cockAt = 8;
        for (auto& b : d.bodies) if (b.magazine) { b.magSpring = spring; b.lipHeight = lips; }
        auto S = sim::build(d); sim::run(*S, 0.003);
        S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
        sim::run(*S, 1.0);
        return S;
    };
    auto good = burst(1, 0), weak = burst(0.3, 0);
    CHECK(good->shots == 9 && good->malf != sim::Malf::FailureToFeed, "full-auto with a standard spring feeds every round in the magazine");
    CHECK(weak->shots < 4 && weak->malf == sim::Malf::FailureToFeed, "a weak spring can't keep up: failure to feed");
    Design d = loadPreset("tilting");
    for (auto& b : d.bodies) if (b.magazine) { b.magSpring = 0.6; b.lipHeight = -0.5; }
    Design r;
    bool ok = designFromJson(designToJson(d), r);
    bool same = false;
    for (auto& b : r.bodies) if (b.magazine) same = std::fabs(b.magSpring - 0.6) < 1e-9 && std::fabs(b.lipHeight + 0.5) < 1e-9;
    CHECK(ok && same, "spring strength and lip height survive saving");
    // double stack: single position feeds from the centre, double position alternately from each side
    auto doubleStack = [](bool dbl) {
        Design d = loadPreset("tilting");
        for (size_t i = 0; i < d.bodies.size(); i++) if (d.bodies[i].magazine) { d.bodies[i].gen.stack = 2; d.bodies[i].magCap = 15; d.bodies[i].doubleFeed = dbl; generateMagazine(d, (int)i); }
        return d;
    };
    for (int dbl = 0; dbl < 2; dbl++) {
        auto S = sim::build(doubleStack(dbl)); sim::run(*S, 0.003);
        bool left = false, right = false, centre = false;
        int shots = 0;
        for (int k = 0; k < 4; k++) {
            for (auto& b : S->bodies) if (b.isRound && !b.gone && b.rs == sim::RS::Presented) { if (b.zFeed > 0) right = true; else if (b.zFeed < 0) left = true; else centre = true; }
            S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
            sim::run(*S, 0.06);
            S->pressed = false; S->trigger = false; sim::setKey(*S, "fire", false);
            sim::run(*S, 0.25);
            shots = S->shots;
        }
        if (dbl) CHECK(left && right && !centre && shots == 4, "double position: rounds come from both sides, and it feeds");
        else CHECK(centre && !left && !right && shots == 4, "single position: every round comes from the centre, and it feeds");
    }
    Design dd = doubleStack(true), rr;
    bool fb = false;
    if (designFromJson(designToJson(dd), rr)) for (auto& b : rr.bodies) if (b.magazine) fb = b.doubleFeed;
    CHECK(fb, "double-position feed survives saving");
}

// Bullet shapes: the drawn shape is the round's real outline, its weight can come from it, and it's saved.
static void bulletShapes() {
    std::printf("Bullet shapes\n");
    Cartridge c = cartridgePresets()[0];   // 9 mm
    auto tipOf = [](const Cartridge& k) { auto s = bulletShape(k); double r = 0; for (auto& p : s) if (p.x >= s.back().x - 1e-6) r = std::max(r, p.y); return r; };
    Cartridge sp = c; sp.nose = "spitzer";
    Cartridge wc = c; wc.nose = "wadcutter";
    CHECK(tipOf(sp) < 0.2 && tipOf(wc) > c.bulletDia * 0.4, "a spitzer ends in a point, a wadcutter in a flat as wide as the bullet");
    Cartridge rn = c; rn.nose = "round";
    double mr = bulletShapeMass(rn), mw = bulletShapeMass(wc);
    CHECK(mr > 5 && mr < 11 && mw > mr, "weight from shape: a 9 mm round nose weighs a believable amount, and a wadcutter more");
    Cartridge hp = c; hp.nose = "hollow";
    CHECK(bulletShapeMass(hp) < mr, "a hollow point's cavity makes it lighter");
    Cartridge bt = sp; bt.tailLen = 3;
    CHECK(ballisticCoefficient(bt) > ballisticCoefficient(sp) && ballisticCoefficient(sp) > ballisticCoefficient(rn) && ballisticCoefficient(rn) > ballisticCoefficient(wc),
          "sleeker shapes keep their speed better: boat-tail spitzer > spitzer > round nose > wadcutter");
    Cartridge cu = c; cu.nose = "custom"; cu.custom = {{0, 4.5}, {9, 4.5}, {12, 2.0}, {12.5, 0}};
    auto sh = bulletShape(cu);
    CHECK(sh.size() == 4 && std::fabs(sh[2].y - 2.0) < 1e-9, "a drawn bullet uses the drawn corners");
    Design d = loadPreset("blowback");
    d.breech.cart = cu; d.breech.cart.nose = "custom"; d.breech.cart.massFromShape = true;
    Design r;
    bool ok = designFromJson(designToJson(d), r);
    CHECK(ok && r.breech.cart.nose == "custom" && r.breech.cart.custom.size() == 4 && r.breech.cart.massFromShape, "a drawn bullet survives saving");
    Design old = loadPreset("blowback");
    old.breech.cart.nose = "auto";
    std::string js = designToJson(old);
    size_t at = js.find("\"nose\":");
    if (at != std::string::npos) js.erase(at, js.find(',', at) - at + 1);
    Design o;
    CHECK(designFromJson(js, o) && o.breech.cart.nose == "auto" && bulletShape(o.breech.cart).empty(), "older blueprints keep the original bullet shape");
}

// The gun the "Build your first gun" tutorial makes: a barrel, a heavy bolt on a track with no spring, an ejector.
// Firing blows the bolt open and throws the case; a round loaded by hand and the bolt pushed shut fires again.
static Design firstGun() {
    Design d = loadPreset("blank");
    auto box = [](double x0, double y0, double x1, double y1) { return std::vector<V2>{{x0, y0}, {x1, y0}, {x1, y1}, {x0, y1}}; };
    BodyDef barrel; barrel.id = "barrel"; barrel.fixed = true; barrel.layer = "ABC"; barrel.thick = 16; barrel.pts = box(120, 22, 300, 38);
    BodyDef bolt; bolt.id = "bolt"; bolt.layer = "ABC"; bolt.thick = 14; bolt.mass = 400; bolt.pts = box(60, 20, 120, 33);
    BodyDef ej; ej.id = "ejector"; ej.fixed = true; ej.layer = "ABC"; ej.thick = 4; ej.pts = box(78, 33.6, 82, 38);
    for (auto* b : {&barrel, &bolt, &ej}) { fixShape(*b); d.bodies.push_back(*b); }
    JointDef tr; tr.type = "track"; tr.a = "bolt"; tr.b = "frame"; tr.p = {90, 27}; tr.path = {{40, 27}, {90, 27}}; tr.lockRot = true;
    d.joints.push_back(tr);
    auto& br = d.breech; br = BreechDef(); br.on = true; br.breech = "bolt"; br.chamber = "barrel";
    br.hasFace = true; br.face = {120, 30}; br.hasMuzzle = true; br.muzzle = {300, 30};
    br.feedMode = "single"; br.physicalFeed = true; br.loaded = true;
    for (auto& b : d.bodies) b.fcg = b.id == "frame";   // (the tutorial's "The trigger" step)
    return d;
}
static void tutorialGun() {
    std::printf("The tutorial's first gun\n");
    auto S = sim::build(firstGun()); sim::run(*S, 0.05);
    auto* b = S->find("bolt");
    S->pressed = true; S->trigger = true; sim::run(*S, 0.05); S->pressed = false; S->trigger = false; sim::run(*S, 0.3);
    bool caseOut = false;
    for (auto& r : S->bodies) if (r.isCase && !r.gone && r.rs == sim::RS::Loose) caseOut = true;
    CHECK(S->shots == 1 && (b->x - b->x0) < -0.04 && caseOut, "it fires, the bolt blows open and stays open, and the case is thrown clear");
    int fired = 0;
    for (int k = 0; k < 2; k++) {   // load by hand: a round in front of the bolt, then push the bolt shut and fire
        sim::Body* r = sim::spawnRound(*S, {40, 70}); sim::run(*S, 0.1);
        V2 grab = sim::wpt(*r, {0, 0});
        S->hand = {true, r, sim::lpt(*r, grab), grab};
        sim::BoreLine L = sim::boreLine(*S);
        for (int i = 1; i <= 40; i++) { V2 t{L.face.x - L.dir.x * 0.015 - std::cos(r->a) * r->headLx, L.face.y}; S->hand.t = {grab.x + (t.x - grab.x) * i / 40, grab.y + (t.y - grab.y) * i / 40}; sim::run(*S, 0.01); }
        S->hand.on = false; sim::run(*S, 0.2);
        S->hand = {true, b, {0, 0}, {b->x0 + 0.002, b->y0}}; sim::run(*S, 0.4); S->hand.on = false; sim::run(*S, 0.1);
        int before = S->shots;
        S->pressed = true; S->trigger = true; sim::run(*S, 0.06); S->pressed = false; S->trigger = false; sim::run(*S, 0.3);
        fired += S->shots - before;
    }
    CHECK(fired == 2, "loaded by hand and pushed shut, it fires again, twice");
    sim::ReliabilityOptions o; o.rounds = 15;
    auto R = sim::runReliability(firstGun(), o);
    CHECK(R.fired == 15 && R.jams == 0, "the reliability test loads it by hand and pushes the un-sprung bolt shut: 15 of 15");
}

// (0.10.31) Ammunition: powders, case materials, loads, and guns that give way. Older rounds behave exactly as before.
static const Cartridge* cartNamed(const char* n) { for (auto& c : cartridgePresets()) if (c.name == n) return &c; return nullptr; }
static sim::ReliabilityReport relOf(const Design& d, int rounds) { sim::ReliabilityOptions o; o.rounds = rounds; return sim::runReliability(d, o); }
static void ammoTests() {
    std::printf("Ammunition: powders, cases, loads, guns that break\n");
    {   // every built-in round is as it was: nothing saved, velocity as typed in any barrel, nothing that splits or pierces
        bool same = true, quiet = true;
        for (const auto& c : cartridgePresets()) {
            Design d = loadPreset("blowback"); d.breech.cart = c;
            std::string js = designToJson(d);
            for (const char* k : {"\"powder\"", "\"caseMat\""}) if (js.find(k) != std::string::npos) same = false;
            if (!c.powder.empty() || !c.caseMat.empty() || c.load != 1 || c.wall != 1) same = false;
            for (double L : {50.0, 120.0, 600.0}) if (ammo::checked(c) && std::fabs(ammo::velocityIn(c, L) - c.velocity) > 1e-9) same = false;
            if (ammo::splitChance(c) > 0 || ammo::pierceChance(c) > 0 || ammo::squibChance(c) > 0) quiet = false;
        }
        CHECK(same, "older rounds: nothing new saved, and the velocity is what was typed whatever the barrel");
        CHECK(quiet, "no built-in round splits its case, pierces a primer or stops in the bore");
    }
    const Cartridge* nine = cartNamed("9x19mm"); const Cartridge* five = cartNamed("5.56x45mm");
    if (!nine || !five) { CHECK(false, "the 9 mm and 5.56 are built in"); return; }
    CHECK(std::fabs(ammo::pressureMPa(*nine) / 235 - 1) < 0.1 && std::fabs(ammo::pressureMPa(*five) / 380 - 1) < 0.1,
          "estimated pressures within 10% of the published ones (9 mm 235 MPa, 5.56 380)");
    {   // powders: a fast one gets its speed in a short barrel, a slow one needs a long one
        Cartridge f = *nine; f.powder = "fast"; Cartridge s = *nine; s.powder = "slow";
        double L = ammo::usualBarrelMM(*nine);
        double fLong = ammo::velocityIn(f, L * 2) / ammo::velocityIn(f, L), sLong = ammo::velocityIn(s, L * 2) / ammo::velocityIn(s, L);
        double fShort = ammo::velocityIn(f, L * 0.5) / ammo::velocityIn(f, L), sShort = ammo::velocityIn(s, L * 0.5) / ammo::velocityIn(s, L);
        CHECK(sLong > fLong && sShort < fShort, "a slow powder gains more from a long barrel and loses more in a short one than a fast powder");
        Cartridge r; bool ok = false;
        { Design d = loadPreset("blowback"); d.breech.cart = s; d.breech.cart.caseMat = "steel"; d.breech.cart.load = 1.2; d.breech.cart.wall = 0.8;
          Design back; ok = designFromJson(designToJson(d), back); r = back.breech.cart; }
        CHECK(ok && r.powder == "slow" && r.caseMat == "steel" && std::fabs(r.load - 1.2) < 1e-9 && std::fabs(r.wall - 0.8) < 1e-9, "powder, case, charge and walls survive saving");
    }
    Design bb = loadPreset("blowback");
    {   // case materials: brass springs back, steel and copper grip the chamber of a blowback that pulls them out early
        Design st = bb; st.breech.cart.caseMat = "steel";
        Design cu = bb; cu.breech.cart.caseMat = "copper";
        auto B = relOf(bb, 20), Sx = relOf(st, 20), C = relOf(cu, 20);
        std::printf("  brass %d, steel %d, copper %d failures to eject in 20\n", B.byType[(int)sim::Malf::FailureToEject], Sx.byType[(int)sim::Malf::FailureToEject], C.byType[(int)sim::Malf::FailureToEject]);
        CHECK(B.fired == 20 && B.jams == 0, "brass cases: the blowback pistol runs 20 of 20");
        CHECK(Sx.byType[(int)sim::Malf::FailureToEject] >= 1 && C.byType[(int)sim::Malf::FailureToEject] > Sx.byType[(int)sim::Malf::FailureToEject],
              "steel cases stick now and then, copper more often");
    }
    {   // black powder: fouling builds shot by shot, the action drags, and cleaning puts it right
        Design d = bb; d.breech.cart.powder = "black";
        auto S = sim::build(d); sim::run(*S, 0.05);
        for (int i = 0; i < 6; i++) {
            S->pressed = S->trigger = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06);
            S->trigger = false; sim::setKey(*S, "fire", false); sim::run(*S, 0.25);
        }
        double f = S->fouling;
        ammo::clean(*S);
        CHECK(f >= 5.5 && S->fouling == 0 && S->shots >= 6, "black powder: fouling builds each shot, and cleaning takes it away");
        auto R = relOf(d, 30);
        std::printf("  black powder, blowback: %d fired, %d jams in 30\n", R.fired, R.jams);
        CHECK(R.fired == 30 && R.byType[(int)sim::Malf::FailureToEject] >= 1, "black powder fouling makes a blowback start sticking");
    }
    {   // too little powder: the bullet stops in the bore, and a shot behind it bursts the barrel
        Design d = bb; d.breech.cart.load = 0.35;
        auto R = relOf(d, 10);
        CHECK(R.byType[(int)sim::Malf::Squib] == 1 && R.gaveUp && R.fired <= 2, "too little powder: a squib, and the test stops there");
        Design g = firstGun(); g.breech.cart.load = 0.35;   // (the tutorial's gun: a built-in hammer, loaded by hand)
        auto S = sim::build(g); sim::run(*S, 0.05);
        S->pressed = S->trigger = true; sim::run(*S, 0.05); S->pressed = S->trigger = false; sim::run(*S, 0.3);
        bool stuck = S->boreBlocked && S->squibShot;
        S->design.breech.cart.load = 1;   // a good round behind it (the case swapped for it by hand)
        auto* bolt = S->find("bolt");   // (the squib barely pushed it: it drifted open) pushed shut
        S->hand = {true, bolt, {0, 0}, {bolt->x0 + 0.002, bolt->y0}}; sim::run(*S, 0.4); S->hand.on = false; sim::run(*S, 0.1);
        S->spent = false; S->chambered = true; S->cocked = true;
        S->pressed = S->trigger = true; sim::run(*S, 0.05); S->pressed = S->trigger = false; sim::run(*S, 0.1);
        CHECK(stuck && S->wreckMalf == (int)sim::Malf::Burst && !S->wrecked.empty(), "a good round fired into the stuck bullet bursts the barrel");
    }
    {   // the chamber's material: aluminium doesn't hold even a .380
        Design d = bb;
        for (auto& p : d.bodies) if (p.id == d.breech.chamber) p.material = "aluminum";
        auto R = relOf(d, 5);
        CHECK(R.fired == 1 && R.byType[(int)sim::Malf::Burst] == 1, "an aluminium chamber bursts on the first shot");
    }
    {   // thin walls and a hot charge split cases
        Design d = bb; d.breech.cart.wall = 0.5; d.breech.cart.load = 1.6;
        auto R = relOf(d, 20);
        CHECK(R.byType[(int)sim::Malf::SplitCase] >= 5, "thin case walls and a hot charge: split cases");
    }
    {   // an overloaded 9 mm blows through primers, and each marks the pin
        Design d = firstGun(); d.breech.cart = *nine; d.breech.cart.load = 2.0;
        auto R = relOf(d, 10);
        CHECK(R.byType[(int)sim::Malf::PiercedPrimer] >= 5 && R.byType[(int)sim::Malf::Burst] == 0, "twice the charge: pierced primers, but a steel chamber holds");
    }
    {   // the gun's own strength: a light bolt slams into its stop and cracks; a .50 BMG in a straight blowback comes apart
        Design light = firstGun();
        for (auto& p : light.bodies) if (p.id == "bolt") p.mass = 100;
        auto L = relOf(light, 10);
        auto N = relOf(firstGun(), 10);
        CHECK(N.fired == 10 && N.jams == 0, "the tutorial's 400 g blowback bolt is fine with a 9 mm");
        CHECK(!L.note.empty() && L.byType[(int)sim::Malf::Cracked] == 1, "a 100 g bolt slams back so hard it cracks");
        Design big = bb; big.breech.cart = *cartNamed(".50 BMG"); big.breech.cartImpulse = true;
        auto B = relOf(big, 3);
        CHECK(B.fired == 1 && B.gaveUp && (B.byType[(int)sim::Malf::Cracked] + B.byType[(int)sim::Malf::Burst] + B.byType[(int)sim::Malf::CaseRupture]) >= 1,
              "a .50 BMG in the blowback pistol: it breaks on the first shot");
    }
    {   // full-auto and bursts drop the hammer only once the bolt is home, not while it's still running in
        auto S = sim::build(loadPreset("longrecoil")); sim::run(*S, 0.003);
        S->trigger = true; S->pressed = true; sim::run(*S, 0.3);
        CHECK(S->shots >= 3 && S->wrecked.empty() && S->malfCount[(int)sim::Malf::CaseRupture] == 0, "the long-recoil gun in full-auto: every shot from a closed, locked bolt");
    }
}

// Magazines of any shape: built in (loaded in place) or removable (swapped along an insertion path you shape),
// with the rounds laid out along a path you draw: side by side (a box) or nose to tail (a tube).
static Design builtInBox(const char* preset) {
    Design d = loadPreset(preset);
    for (auto& b : d.bodies) if (b.magazine) { b.magFixed = true; b.fixed = true; }
    d.joints.erase(std::remove_if(d.joints.begin(), d.joints.end(), [](const JointDef& j) { return j.type == "magwell"; }), d.joints.end());
    return d;
}
static void anyMagazine() {
    std::printf("Built-in and removable magazines\n");
    {   // the blowback pistol with its magazine made part of the gun: an internal box
        Design d = builtInBox("blowback");
        auto S = sim::build(d); sim::run(*S, 0.05);
        sim::Body* M = sim::seatedMag(*S);
        CHECK(M && M->builtInMag && M->rounds == 7 && !S->magTmpl, "a built-in magazine feeds the gun, and there's no spare to swap in");
        int shots = 0;
        for (int k = 0; k < 9; k++) { S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06); S->pressed = false; S->trigger = false; sim::setKey(*S, "fire", false); sim::run(*S, 0.25); }
        shots = S->shots;
        CHECK(shots == 8 && M->rounds == 0, "it fires the chambered round and all seven from the internal box");
        CHECK(sim::fillMagazines(*S) == 7 && M->rounds == 7, "topping up fills the built-in magazine in place");
        M->rounds = 3;
        V2 lips; bool lp = sim::magLoadPoint(*S, *M, lips);
        S->hand = {true, M, {0, 0}, {M->x, M->y}}; S->hand.on = false;
        sim::Body* r = lp ? sim::spawnRound(*S, {lips.x * 1000 - 40, lips.y * 1000 - 30}) : nullptr;
        if (r) {
            S->hand = {true, r, {0, 0}, {r->x, r->y}};
            for (int i = 1; i <= 40 && !r->gone; i++) { S->hand.t = {r->x + (lips.x - r->x) * i / 40.0, r->y + (lips.y - r->y) * i / 40.0}; sim::run(*S, 0.002); }
            S->hand.on = false;
        }
        CHECK(lp && M->rounds == 4, "a round pushed in at the feed end loads the built-in magazine by hand");
        sim::ReliabilityOptions o; o.rounds = 20;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 20 && R.jams == 0 && R.reloads >= 2, "the reliability test refills a built-in magazine in place: 20 rounds, no jams");
    }
    {   // a drawn round path: the top round is presented at its first point
        Design d = builtInBox("blowback");
        V2 lipsAuto;
        { auto S = sim::build(d); sim::run(*S, 0.01); sim::magLoadPoint(*S, *sim::seatedMag(*S), lipsAuto); }
        for (auto& b : d.bodies) if (b.magazine) b.roundPath = {{lipsAuto.x * 1000, lipsAuto.y * 1000}, {lipsAuto.x * 1000, lipsAuto.y * 1000 + 60}};
        auto S = sim::build(d); sim::run(*S, 0.01);
        V2 lp; sim::magLoadPoint(*S, *sim::seatedMag(*S), lp);
        CHECK(std::hypot(lp.x - lipsAuto.x, lp.y - lipsAuto.y) < 0.0005, "a round path drawn from the lips presents the top round there");
        sim::ReliabilityOptions o; o.rounds = 15;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 15 && R.jams == 0, "and the gun feeds from it: 15 rounds, no jams");
        Design r2;
        bool ok = designFromJson(designToJson(d), r2);
        bool same = false;
        for (auto& b : r2.bodies) if (b.magazine) same = b.magFixed && b.roundPath.size() == 2 && b.roundStyle == "side";
        CHECK(ok && same, "built-in magazines and their round paths survive saving");
    }
    {   // a tube: rounds nose to tail along the path
        Design d = builtInBox("blowback");
        for (auto& b : d.bodies) if (b.magazine) { b.roundStyle = "line"; b.roundPath = {{20, 60}, {20, 200}}; b.tubeFeed = "simple"; }
        auto S = sim::build(d); sim::run(*S, 0.05);
        for (int k = 0; k < 9; k++) { S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06); S->pressed = false; S->trigger = false; sim::setKey(*S, "fire", false); sim::run(*S, 0.25); }
        CHECK(S->shots == 8 && sim::seatedMag(*S)->rounds == 0, "a tube magazine set to feed the simple way feeds every round");
    }
    {   // a removable magazine that rocks in: tilted 20 degrees at the mouth of its well
        Design d = loadPreset("blowback");
        for (auto& j : d.joints) if (j.type == "magwell") {
            V2 a = j.path.front(), b = j.path.back();
            j.path = {a, {(a.x + b.x) / 2, (a.y + b.y) / 2}, b};
            j.pathAng = {0, 8, 20};
        }
        auto S = sim::build(d); sim::run(*S, 0.05);
        sim::Body* M = sim::seatedMag(*S);
        double seatedA = M->a;
        S->magRelease = true; sim::run(*S, 0.12);
        double outA = (M->a - seatedA) / sim::D2R;
        S->magRelease = false;
        Design r2; designFromJson(designToJson(d), r2);
        bool kept = false; for (auto& j : r2.joints) if (j.type == "magwell") kept = j.pathAng.size() == 3 && j.pathAng[2] == 20;
        CHECK(outA > 5 && kept, "a rock-in magazine tilts as it leaves along its path, and the tilt is saved");
    }
}

static double polysVolume(const std::vector<csg::Poly>& ps) {
    double v = 0;
    for (auto& p : ps)
        for (size_t i = 1; i + 1 < p.v.size(); i++) v += csg::dot(p.v[0].p, csg::cross(p.v[i].p, p.v[i + 1].p)) / 6;
    return v;
}
static void carving() {
    std::printf("Carving\n");
    {   // the solid geometry: a box with a 4 mm hole drilled through it
        std::vector<csg::Poly> box;
        double X = 10, Y = 5, Z = 4;
        auto q = [&](csg::P3 a, csg::P3 b, csg::P3 c, csg::P3 d) { box.push_back(csg::makePoly({{a, {}}, {b, {}}, {c, {}}, {d, {}}})); };
        q({-X, -Y, -Z}, {-X, Y, -Z}, {X, Y, -Z}, {X, -Y, -Z}); q({-X, -Y, Z}, {X, -Y, Z}, {X, Y, Z}, {-X, Y, Z});
        q({-X, -Y, -Z}, {X, -Y, -Z}, {X, -Y, Z}, {-X, -Y, Z}); q({-X, Y, -Z}, {-X, Y, Z}, {X, Y, Z}, {X, Y, -Z});
        q({-X, -Y, -Z}, {-X, -Y, Z}, {-X, Y, Z}, {-X, Y, -Z}); q({X, -Y, -Z}, {X, Y, -Z}, {X, Y, Z}, {X, -Y, Z});
        BodyDef b; b.thick = 8; b.pts = {{-10, -5}, {10, -5}, {10, 5}, {-10, 5}};
        CarveDef c; c.shape = "circle"; c.at = {0, 0}; c.atZ = 4; c.w = c.h = 4; c.depth = 0;
        double v0 = polysVolume(box), v1 = polysVolume(csg::subtract(box, carve::prismPolys(carve::prism(c, b), c)));
        double hole = 32 * 0.5 * 2 * 2 * std::sin(2 * 3.14159265 / 32) * 8;  // a 32-sided 4 mm hole, 8 mm long
        CHECK(std::fabs(v0 - 1600) < 1e-6 && std::fabs((v0 - v1) - hole) < 0.05, "cutting a hole through a solid takes away exactly the hole's volume");
        c.depth = 3;
        double v2 = polysVolume(csg::subtract(box, carve::prismPolys(carve::prism(c, b), c)));
        CHECK(std::fabs((v0 - v2) - hole * 3 / 8) < 0.05, "a 3 mm deep hole takes away 3 mm of it");
    }
    // a slider on a track runs 40 mm forward past a fixed block sitting at its near side
    auto rig = [](bool groove) {
        Design d;
        BodyDef s; s.id = "slider"; s.layer = "A"; s.thick = 10; s.pts = {{0, 0}, {30, 0}, {30, 10}, {0, 10}};
        s.rad = {0, 0, 0, 0}; s.bulge = {0, 0, 0, 0};
        if (groove) { CarveDef c; c.shape = "rect"; c.at = {15, 5}; c.atZ = 5; c.w = 34; c.h = 6; c.depth = 4; s.carves = {c}; }
        BodyDef e; e.id = "ejector"; e.fixed = true; e.layer = "A"; e.thick = 3; e.z = 3; e.pts = {{48, 3}, {52, 3}, {52, 7}, {48, 7}};
        e.rad = {0, 0, 0, 0}; e.bulge = {0, 0, 0, 0};
        d.bodies = {s, e};
        JointDef t; t.type = "track"; t.a = "slider"; t.b = "world"; t.p = {15, 5}; t.path = {{15, 5}, {75, 5}};
        d.joints = {t};
        return d;
    };
    auto travel = [](const Design& d) {
        auto S = sim::build(d);
        sim::Body* b = S->find("slider");
        S->hand = {true, b, {0, 0}, {0.09, 0.005}};
        sim::run(*S, 0.4);
        return (b->x - b->x0) * 1000;
    };
    double plain = travel(rig(false)), grooved = travel(rig(true));
    CHECK(plain < 20, "a solid slider is stopped by a block in its path");
    CHECK(grooved > 39, "with a groove carved in its side, the block runs in the groove and the slider goes by");
    {
        Design g = rig(true);
        auto S = sim::build(g);
        double m = S->find("slider")->m;  // the part's body carries its welded slices' weight
        CHECK(std::fabs(m * 1e6 / 7.85 - (3000 - 30 * 6 * 4)) < 15, "the groove takes its weight out of the part");
        Design r;
        bool ok = designFromJson(designToJson(g), r);
        CHECK(ok && r.bodies[0].carves.size() == 1 && r.bodies[0].carves[0].shape == "rect" && r.bodies[0].carves[0].depth == 4 && r.bodies[0].carves[0].atZ == 5,
              "carves are saved in the blueprint");
    }
}

static void roundParts() {
    std::printf("Round parts\n");
    BodyDef bar; bar.id = "bar"; bar.fixed = true; bar.layer = "A"; bar.pts = {{0, -8}, {100, -8}, {100, 8}, {0, 8}}; fixShape(bar);
    bar.round = true; carve::syncRound(bar);
    double v = carve::volume(bar), cyl = 3.14159265 * 64 * 100;
    CHECK(std::fabs(bar.thick - 16) < 1e-6, "a round part is as thick as it is wide");
    CHECK(std::fabs(v - cyl) < cyl * 0.03, "a 16 mm round bar has the volume of a cylinder, not a square bar");
    BodyDef step = bar; step.pts = {{0, -8}, {60, -8}, {60, -5}, {100, -5}, {100, 5}, {60, 5}, {60, 8}, {0, 8}}; fixShape(step); carve::syncRound(step);
    double vs = carve::volume(step), want = 3.14159265 * (64 * 60 + 25 * 40);
    CHECK(std::fabs(vs - want) < want * 0.04, "a stepped outline turns into a barrel with a shoulder");
    // a block dropped straight down onto the bar, out near its side (7.5 mm from the middle, the bar is 8 in radius):
    // a square bar stops it at its top face, a round one lets it down much further
    auto rig = [&](bool round) {
        Design d;
        BodyDef b = bar; b.round = round; if (!round) b.thick = 16;
        BodyDef k; k.id = "block"; k.layer = "A"; k.thick = 1; k.z = 7.5; k.pts = {{40, -20}, {60, -20}, {60, -15}, {40, -15}}; fixShape(k);
        d.bodies = {b, k};
        JointDef t; t.type = "track"; t.a = "block"; t.b = "world"; t.p = {50, -17.5}; t.path = {{50, -17.5}, {50, 10}};
        d.joints = {t};
        auto S = sim::build(d);
        sim::Body* m = S->find("block");
        m->vy = 0.5;  // thrown down at it
        for (int i = 0; i < 10; i++) sim::run(*S, 0.05);
        return -15 + (m->y - m->y0) * 1000;  // where the block's bottom ended up (mm, y down)
    };
    double sq = rig(false), rd = rig(true);
    CHECK(std::fabs(sq - -8) < 0.3, "dropped onto a square bar, a block stops on its flat top");
    CHECK(rd > -4.2 && rd < -2.8, "on a round bar, out near its side, it goes down to where the curve really is");
    {   // turned down to flats: square, octagon; turned; and a wedge
        BodyDef q = bar; q.roundSides = 4; carve::syncRound(q);
        double vq = carve::volume(q);
        CHECK(std::fabs(q.thick - 16) < 0.01 && std::fabs(vq - 16 * 16 * 100) < 16 * 16 * 100 * 0.01, "4 sides is the square bar as drawn");
        BodyDef o8 = bar; o8.roundSides = 8; carve::syncRound(o8);
        double v8 = carve::volume(o8), want8 = 8 * 64 * std::tan(3.14159265 / 8) * 100;  // flats 8 mm from the axis
        CHECK(std::fabs(v8 - want8) < want8 * 0.02, "8 sides is an octagon with its flats on the drawn outline");
        BodyDef d45 = q; d45.roundTurn = 45; carve::syncRound(d45);
        CHECK(std::fabs(d45.thick - 16 * std::sqrt(2.0)) < 0.05 && std::fabs(carve::volume(d45) - vq) < vq * 0.02,
              "a square turned 45 degrees is a diamond: as much metal, wider across");
        BodyDef w = bar; w.roundSweep = 60; carve::syncRound(w);
        double vw = carve::volume(w);
        CHECK(std::fabs(vw - cyl / 6) < cyl / 6 * 0.06, "a 60 degree sweep is a wedge, a sixth of the bar");
        auto up = carve::roundSection(w, 0.0);  // pointing up: at the middle depth it fills only above the axis
        double ymax = -1e9;
        for (auto& pl : up) for (auto& p : pl) ymax = std::max(ymax, p.y);
        CHECK(!up.empty() && ymax < 0.05, "a wedge turned to 0 points up");
        Design rt; BodyDef w2 = w; w2.roundSides = 6; w2.roundTurn = 30; rt.bodies = {w2};
        Design rb;
        CHECK(designFromJson(designToJson(rt), rb) && rb.bodies[0].roundSides == 6 && rb.bodies[0].roundTurn == 30 && rb.bodies[0].roundSweep == 60,
              "sides, turn and sweep are saved");
    }
    {
        Design pd; pd.bodies = {bar};
        JointDef pj; pj.type = "pin"; pj.a = "bar"; pj.p = {10, 0}; pj.pinDia = 5.5; pd.joints = {pj};
        Design pb;
        CHECK(designFromJson(designToJson(pd), pb) && pb.joints[0].pinDia == 5.5, "a pin's size is saved");
        Design old; std::string js = designToJson(pd); js.replace(js.find("\"dia\""), 5, "\"xxx\"");
        CHECK(designFromJson(js, old) && old.joints[0].pinDia == 3.2, "older pins keep the size they always had");
    }
    {
        Design td; BodyDef tb = bar; tb.texture = "walnut.jpg"; tb.texScale = 60; td.bodies = {tb};
        Design tr;
        CHECK(designFromJson(designToJson(td), tr) && tr.bodies[0].texture == "walnut.jpg" && tr.bodies[0].texScale == 60, "a part's texture is saved");
    }
    Design dd; dd.bodies = {bar};
    Design back;
    CHECK(designFromJson(designToJson(dd), back) && back.bodies[0].round, "round parts are saved in the blueprint");
}

static void welding() {
    std::printf("Welding\n");
    {
        bool noJoints = true, tagged = false;
        for (const char* key : {"blowback", "tilting", "boltaction", "single", "pump", "pumpshotgun", "derringer", "belted", "revolver", "gaspistol", "longrecoil", "straightpull", "tiltpull", "rotbarrel"}) {
            Design d = loadPreset(key);   // (the examples, kept for the tests though no longer offered to players)
            for (auto& j : d.joints) if (j.type == "weld") noJoints = false;
            for (auto& b : d.bodies) if (!b.weld.empty()) tagged = true;
        }
        CHECK(noJoints && tagged, "the examples' welds load as welded pieces, with no weld joints left");
    }
    BodyDef a; a.id = "a"; a.name = "A"; a.layer = "A"; a.pts = {{0, 0}, {20, 0}, {20, 10}, {0, 10}}; fixShape(a);
    BodyDef b = a; b.id = "b"; b.name = "B"; b.pts = {{20, 0}, {30, 0}, {30, 30}, {20, 30}}; fixShape(b);
    BodyDef c = a; c.id = "c"; c.name = "C"; c.pts = {{40, 0}, {50, 0}, {50, 10}, {40, 10}}; fixShape(c);
    Design d; d.bodies = {a, b, c};
    {   // an old blueprint with weld joints
        Design old = d;
        JointDef w; w.type = "weld"; w.a = "a"; w.b = "b"; w.p = {20, 5}; old.joints = {w};
        JointDef g; g.type = "weld"; g.a = "c"; g.b = "world"; g.p = {45, 5}; old.joints.push_back(g);
        Design back;
        CHECK(designFromJson(designToJson(old), back) && back.joints.empty() && !back.bodies[0].weld.empty() &&
              back.bodies[0].weld == back.bodies[1].weld && back.bodies[2].fixed,
              "older blueprints: weld joints become welded pieces, and a part welded to the ground is fixed");
    }
    weldParts(d, "a", "b");
    CHECK(weldedWith(d, 0).size() == 2 && weldedWith(d, 2).size() == 1, "welding two parts makes one piece");
    {   // pushed on one, the other comes along exactly
        auto S = sim::build(d);
        sim::Body *A = S->find("a"), *B = S->find("b");
        S->hand = {true, A, {0, 0}, {A->x + 0.02, A->y + 0.01}};
        sim::run(*S, 0.2);
        double da = std::hypot(A->x - A->x0, A->y - A->y0);
        double gap0 = std::hypot(A->x0 - B->x0, A->y0 - B->y0), gap = std::hypot(A->x - B->x, A->y - B->y);
        CHECK(da > 0.005 && std::fabs(gap - gap0) < 1e-6 && std::fabs(A->a - B->a) < 1e-9, "welded parts move as one piece: they stay locked together");
    }
    Design back;
    CHECK(designFromJson(designToJson(d), back) && back.bodies[0].weld == back.bodies[1].weld && !back.bodies[0].weld.empty(), "welds are saved");
    weldParts(d, "c", "b");
    CHECK(weldedWith(d, 2).size() == 3, "welding onto a welded piece adds to it");
    unweld(d, "c");
    CHECK(weldedWith(d, 2).size() == 1 && weldedWith(d, 0).size() == 2, "unwelding takes just that part out");
    unweld(d, "a");
    CHECK(d.bodies[1].weld.empty(), "the last part left on its own isn't welded to anything");
}

// A magazine's round angle, feed direction and stack, set by hand on any magazine (0.6.1)
static void magazineAngles() {
    std::printf("magazineAngles\n");
    Design d = loadPreset("blowback");
    int mi = -1;
    for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].magazine) { mi = i; break; }
    double rd = 0, fd = 0;
    CHECK(mi >= 0 && magFeedAngles(d, d.bodies[mi], rd, fd) && std::fabs(rd) < 0.5 && std::fabs(fd - 90) < 0.5, "a fitted pistol magazine: rounds level, fed straight up");
    sim::ReliabilityOptions o; o.rounds = 15;
    auto base = sim::runReliability(d, o);
    Design e = d; e.bodies[mi].roundSet = e.bodies[mi].feedSet = true; e.bodies[mi].roundAngle = rd; e.bodies[mi].feedAngle = fd;
    auto same = sim::runReliability(e, o);
    CHECK(base.fired == same.fired && base.jams == same.jams, "set by hand to the automatic angles: it feeds exactly as before");
    Design down = d; down.bodies[mi].roundSet = true; down.bodies[mi].roundAngle = -10;
    auto bad = sim::runReliability(down, o);
    std::printf("        (round level: %d jams in %d; nose down 10 degrees: %d jams)\n", base.jams, base.fired, bad.jams);
    CHECK(bad.jams > base.jams, "rounds lying nose down stub on the way in: the angle matters");
    Design h = d; freezeMagazine(h.bodies[mi], h.breech.cart); h.bodies[mi].magStack = 2;
    auto dbl = sim::runReliability(h, o);
    CHECK(magStackOf(h.bodies[mi]) == 2 && dbl.jams == 0 && dbl.fired == 15, "a magazine reshaped by hand can be double stack, and feeds");
    Design back;
    h.bodies[mi].roundSet = true; h.bodies[mi].roundAngle = 4; h.bodies[mi].feedSet = true; h.bodies[mi].feedAngle = 80;
    CHECK(designFromJson(designToJson(h), back) && back.bodies[mi].magStack == 2 && back.bodies[mi].roundSet && std::fabs(back.bodies[mi].roundAngle - 4) < 1e-9
          && back.bodies[mi].feedSet && std::fabs(back.bodies[mi].feedAngle - 80) < 1e-9 && !d.bodies[mi].roundSet, "stack and angles save and load (and older blueprints stay automatic)");
}
static void tubeFeeding() {
    std::printf("Tube feeding (the pump-action example)\n");
    Design d = loadPreset("pump");
    {
        auto S = sim::build(d); sim::run(*S, 0.3);
        sim::Body* M = sim::seatedMag(*S);
        bool held = false;
        for (auto& b : S->bodies) if (b.isRound && !b.gone && b.rs == sim::RS::Tube) held = sim::wpt(b, {b.headLx, 0}).x * 1000 > 100;
        CHECK(M && M->rounds == 6 && held, "closed, the lifter is up and holds the next round in the tube's mouth");
        S->pressed = true; sim::run(*S, 0.05); S->pressed = false; sim::run(*S, 0.1);
        sim::Body* B = S->find("bolt");
        CHECK(S->shots == 1 && std::fabs(B->x - B->x0) < 0.0005, "the action lock holds the bolt shut through the shot");
        sim::Body* F = S->find("forend");
        S->hand = {true, F, {0, 0}, {F->x, F->y}};
        for (int k = 1; k <= 40; k++) { S->hand.t = {F->x0 - 0.095 * k / 40, F->y0}; sim::run(*S, 0.0025); }
        sim::run(*S, 0.08);
        bool out = false;
        for (auto& b : S->bodies) if (b.isRound && !b.isCase && !b.gone && b.rs == sim::RS::Free) {
            V2 h = sim::wpt(b, {b.headLx, 0});
            out = std::fabs(h.x * 1000 - 70) < 1.5;
        }
        CHECK(out && M->rounds == 5, "pulled all the way back, the lifter drops and the spring pushes a real round out onto it");
        for (int k = 1; k <= 40; k++) { S->hand.t = {F->x0 - 0.095 + 0.1 * k / 40, F->y0}; sim::run(*S, 0.0025); }
        sim::run(*S, 0.1);
        CHECK(S->chambered, "pushing the fore-end home lifts the round and the bolt chambers it");
    }
    {
        sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 30 && R.jams == 0, "the pump fires 30 rounds from its tube without a jam (worked by its fore-end)");
        Design weak = d;
        for (auto& b : weak.bodies) if (b.magazine) b.magSpring = 0.01;
        auto W = sim::runReliability(weak, o);
        CHECK(W.byType[(int)sim::Malf::FailureToFeed] > 0, "a tube spring far too weak can't get the round out in time: failure to feed");
    }
    {   // an older blueprint's tube (no tubeFeed saved) keeps feeding the simple way
        Design t = builtInBox("blowback");
        for (auto& b : t.bodies) if (b.magazine) { b.roundStyle = "line"; b.roundPath = {{20, 60}, {20, 200}}; }
        std::string js = designToJson(t);
        size_t at = js.find("\"tubeFeed\"");
        if (at != std::string::npos) js.replace(at, 10, "\"tubeXeed\"");
        Design back;
        bool ok = designFromJson(js, back);
        bool simple = false;
        for (auto& b : back.bodies) if (b.magazine) simple = b.tubeFeed == "simple";
        CHECK(ok && simple, "older blueprints' tubes keep the simple feeding");
    }
}

static void ammoKinds() {
    std::printf("Kinds of ammunition: shotshells, rimfire, caseless, several projectiles\n");
    {   // an older cartridge (no kind saved) is centrefire with one bullet, and recoils exactly as before
        Design d = loadPreset("blowback");
        std::string js = designToJson(d);
        for (const char* k : {"\"kind\"", "\"projectiles\""}) { size_t at = js.find(k); if (at != std::string::npos) js[at + 1] = 'x'; }
        Design back;
        bool ok = designFromJson(js, back);
        const Cartridge& c = back.breech.cart;
        CHECK(ok && c.kind == "centerfire" && c.projectiles == 1 && std::fabs(c.impulse() - c.bulletMass / 1000 * c.velocity * 1.35) < 1e-9,
              "older cartridges load as centrefire with one bullet, recoil unchanged");
    }
    const Cartridge* buck = nullptr; const Cartridge* nine = nullptr;
    for (auto& c : cartridgePresets()) { if (c.name == "12 gauge 00 buck") buck = &c; if (c.name == "9x19mm") nine = &c; }
    CHECK(buck && std::fabs(buck->pelletMass() - 3.49) < 0.1 && std::fabs(buck->payloadMass() - 31.4) < 1, "nine 8.4 mm lead pellets: 3.5 g each, 31 g of shot");
    CHECK(buck && nine && buck->impulse() > 3 * nine->impulse() && cartridgeMass(*buck) > 38 && cartridgeMass(*buck) < 50,
          "a buckshot shell kicks over three times as hard as a 9 mm, and weighs about 45 g");
    {
        Cartridge two = *nine; two.projectiles = 2;
        CHECK(std::fabs(two.energy() - 2 * nine->energy()) < 1e-9, "two bullets carry twice the energy");
        Cartridge rt;
        Design d = loadPreset("blowback"); d.breech.cart = *buck;
        Design back; designFromJson(designToJson(d), back);
        rt = back.breech.cart;
        CHECK(rt.kind == "shotshell" && rt.projectiles == 9 && std::fabs(rt.shotDia - 8.38) < 1e-9 && rt.hullColor == buck->hullColor, "a shell saves and loads");
        auto o = cartridgeOutline(*buck);
        double front = 0; for (auto& p : o) front = std::max(front, p.x);
        CHECK(std::fabs(front - buck->caseLen) < 1e-6, "a shell is crimped shut: nothing stands out of the hull");
    }
    {   // the pump shotgun: the carbine's action redrawn for 12 gauge
        Design d = loadPreset("pumpshotgun");
        auto S = sim::build(d); sim::run(*S, 0.3);
        S->pressed = true; sim::run(*S, 0.05); S->pressed = false; sim::run(*S, 0.1);
        sim::Body* B = S->find("bolt");
        CHECK(S->shots == 1 && std::fabs(B->x - B->x0) < 0.0005, "the action lock holds the bolt shut through a 12 gauge shot");
        sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 30 && R.jams == 0, "the pump shotgun fires 30 shells from its tube without a jam");
    }
    {   // caseless: nothing to extract, and the next round goes straight in
        Design d = loadPreset("blowback");
        d.breech.cart.kind = "caseless";
        auto S = sim::build(d); sim::run(*S, 0.3);
        sim::setKey(*S, "fire", true); S->pressed = true; S->trigger = true; sim::run(*S, 0.08);
        sim::setKey(*S, "fire", false); S->pressed = false; S->trigger = false; sim::run(*S, 0.4);
        int cases = 0;
        for (auto& b : S->bodies) if (b.isCase && !b.gone) cases++;
        CHECK(S->shots == 1 && cases == 0 && S->chambered && S->malf == sim::Malf::None, "a caseless round leaves nothing to eject; the next one chambers");
    }
    {   // rimfire: a firing pin on the bore line hits the middle of the head, where there's no priming
        Design d = loadPreset("blowback");
        auto S0 = sim::build(d);
        if (S0->strikerIgnition) {
            d.breech.cart.kind = "rimfire";
            auto S = sim::build(d); sim::run(*S, 0.3);
            auto pull = [](sim::Sim& T) { sim::setKey(T, "fire", true); T.pressed = T.trigger = true; sim::run(T, 0.08); sim::setKey(T, "fire", false); T.pressed = T.trigger = false; sim::run(T, 0.2); };
            auto C = sim::build(loadPreset("blowback")); sim::run(*C, 0.3); pull(*C);
            pull(*S);
            CHECK(C->shots == 1 && S->shots == 0, "a rimfire round in a centre-striking gun doesn't fire");
        } else CHECK(true, "(the blowback example has no drawn striker: rimfire strike not checked)");
    }
}

static void severalChambers() {
    std::printf("Several chambers (the over-under derringer)\n");
    Design d = loadPreset("derringer");
    auto pull = [](sim::Sim& T) { sim::setKey(T, "fire", true); T.pressed = T.trigger = true; sim::run(T, 0.06); sim::setKey(T, "fire", false); T.pressed = T.trigger = false; sim::run(T, 0.1); };
    {
        auto S = sim::build(d); sim::run(*S, 0.3);
        CHECK(sim::chamberCount(*S) == 2 && sim::chamberedCount(*S) == 2, "two chambers, both loaded");
        sim::Body* B = S->find("block");
        CHECK(std::fabs(B->a) < 0.01, "gravity holds the barrels shut against the standing breech");
        pull(*S);
        int afterOne = S->shots, left = sim::chamberedCount(*S);
        pull(*S);
        int afterTwo = S->shots;
        int clicks = 0;
        for (auto& e : S->events) if (e.kind == sim::Ev::Click) clicks++;
        pull(*S);
        for (auto& e : S->events) if (e.kind == sim::Ev::Click) clicks--;
        CHECK(afterOne == 1 && left == 1 && afterTwo == 2 && S->shots == 2 && clicks < 0, "fires the top barrel, then the bottom one, then clicks");
    }
    {
        Design v = d; v.breech.fireOrder = "together";
        auto S = sim::build(v); sim::run(*S, 0.3);
        pull(*S);
        CHECK(S->shots == 2 && sim::chamberedCount(*S) == 0, "set to fire all at once, one pull fires both (a volley)");
    }
    {
        Design back;
        bool ok = designFromJson(designToJson(d), back);
        CHECK(ok && back.breech.more.size() == 1 && std::fabs(back.breech.more[0].face.y - d.breech.more[0].face.y) < 1e-9 && back.breech.fireOrder == "turn",
              "the further chambers save and load");
        Design old = loadPreset("boltaction");
        auto S = sim::build(old);
        CHECK(old.breech.more.empty() && sim::chamberCount(*S) == 1, "older blueprints have one chamber, as before");
    }
    {
        sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 30 && R.jams == 0, "30 rounds: tipped open, the empties drop out, both reloaded, no jams");
    }
}

// a reload animation with a stripper clip: taken in hand, stripped in one by one over the key's span, thrown away
// R with stripper clips (0.9.12): nothing goes in while the action's shut; open, one clip's worth; the auto-made reload
// opens it, strips a clip in and closes on the top round
// The physics failsafe (0.9.13): over its time budget the physics stops early; held over it for a second, the
// costliest thing goes (spare rounds first, else the costliest pair of parts stops colliding); runaways are calmed
// (0.10.40) loose things lying still on the bench sleep: they stay exactly put, and wake when taken or the gun tips.
// Nothing in the gun touches them, so firing gives the very same results with or without sleeping.
static void sleepingBodies() {
    std::printf("\n== loose things sleep on the bench\n");
    auto S = sim::build(loadPreset("blowback"));
    sim::run(*S, 0.1);
    sim::Body* r = sim::spawnRound(*S, {-40, -40}, 0, 0);
    CHECK(r != nullptr, "a loose round put out on the bench");
    if (!r) return;
    sim::run(*S, 1.0);
    bool slept = r->asleep; double x = r->x, y = r->y, a = r->a;
    sim::run(*S, 1.0);
    std::printf("  asleep after 1 s: %d, moved in the next second: %.3g mm\n", (int)slept, std::hypot(r->x - x, r->y - y) * 1000);
    CHECK(slept && r->asleep && r->x == x && r->y == y && r->a == a, "a round dropped on the bench lands, falls asleep and stays exactly where it is");
    S->hand = {true, r, {0, 0}, {r->x, r->y - 0.03}};
    sim::run(*S, 0.1);
    CHECK(!r->asleep && r->y < y - 0.01, "a hand takes it: it wakes and comes up");
    S->hand.on = false;
    sim::run(*S, 1.0);
    CHECK(r->asleep, "let go, it falls back and sleeps again");
    x = r->x;
    S->frameAccel = {4, 8.9};   // (on the range, the gun turned)
    sim::run(*S, 0.1);
    CHECK(!r->asleep && r->x != x, "the gun's frame tips: it wakes and slides");
    S->frameAccel = {0, 9.81};
    sim::dropMagazine(*S);
    sim::run(*S, 1.5);
    sim::Body* M = nullptr;
    for (auto& b : S->bodies) if (b.isMag && b.loose && !b.gone) M = &b;
    CHECK(M && M->asleep, "a dropped magazine lands and sleeps");
    // the same gun fired with and without sleeping: the very same shots
    auto fire = [](bool sleeping) {
        auto T = sim::build(loadPreset("blowback"));
        T->sleeping = sleeping;
        sim::run(*T, 0.1);
        for (int i = 0; i < 6; i++) sim::spawnRound(*T, {-60.0 + i * 8, -40}, 0, 0);
        sim::quickReload(*T); T->chambered = true;   // a full magazine, a round in the chamber
        sim::run(*T, 0.5);
        std::string trace;
        for (int i = 0; i < 6; i++) {
            sim::setKey(*T, "fire", true); T->pressed = T->trigger = true; sim::run(*T, 0.06);
            sim::setKey(*T, "fire", false); T->pressed = T->trigger = false; sim::run(*T, 0.4);
            char buf[96]; std::snprintf(buf, sizeof buf, "%d %.17g %.17g|", T->shots, T->BR ? T->BR->x : 0.0, T->BR ? T->BR->y : 0.0);
            trace += buf;
        }
        int asleep = 0; for (auto& b : T->bodies) if (b.asleep) asleep++;
        return std::make_pair(trace, asleep);
    };
    auto on = fire(true), off = fire(false);
    std::printf("  %d things asleep (sleeping on), %d (off); %s\n", on.second, off.second, on.first.substr(0, 60).c_str());
    CHECK(on.first == off.first && on.second > 0 && off.second == 0 && on.first.find("6 ") != std::string::npos,
          "fired six times with and without sleeping: the same shots, the slide in the very same places");
}
static void physicsFailsafe() {
    std::printf("\n== physics failsafe\n");
    {   // loose rounds piled on the bench, and an impossible budget: they're cleared, the gun's parts stay
        auto S = sim::build(loadPreset("blowback"));
        sim::run(*S, 0.1);
        for (int i = 0; i < 20; i++) sim::spawnRound(*S, {-40.0 + i * 6, -40}, 0, 0);
        int before = sim::looseRounds(*S);
        auto t0 = std::chrono::steady_clock::now();
        int steps = 0;
        // (0.10.39) the rounds are made the costliest thing outright: resting rounds became so cheap to work out that on
        // a fast machine they no longer were, and the test is of what the failsafe does then, not of this machine's timings
        for (int f = 0; f < 120; f++) { S->roundCost = std::max(S->roundCost, 1.0f); steps += sim::run(*S, 1.0 / 60, 1200, 0.0005); }
        double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
        int after = sim::looseRounds(*S);
        std::string said = S->notices.empty() ? "" : S->notices.front();
        std::printf("  loose rounds %d -> %d, %d substeps in 120 frames (%.0f ms), said: %s\n", before, after, steps, ms, said.c_str());
        CHECK(steps < 120 * 40, "over its budget the physics stops early each frame (slows down instead of freezing)");
        CHECK(after < before && !said.empty(), "held over budget, spare rounds are cleared away and the player is told");
    }
    {   // a normal gun far over budget (a slow computer): nothing is switched off, it just runs slower
        auto S = sim::build(loadPreset("blowback"));
        sim::run(*S, 0.1);
        for (int f = 0; f < 200; f++) sim::run(*S, 1.0 / 60, 1200, 0.0005);
        int off = 0; for (char c : S->pairOff) off += c;
        CHECK(off == 0, "a normal gun on a slow computer: nothing switched off, it only slows down");
    }
    {   // a drawn mistake: a 200-corner disc pinned inside the barrel. It hogs the physics, so it stops colliding with it
        Design d = loadPreset("blowback");
        BodyDef blob; blob.id = "blob"; blob.name = "Blob"; blob.fixed = false; blob.layer = "ABC"; blob.thick = 12; blob.z = 0;
        for (int i = 0; i < 24; i++) { double a = 6.2831853 * i / 24; blob.pts.push_back({110 + 9 * std::cos(a), 20 + 9 * std::sin(a)}); }
        for (int k = 0; k < 12; k++) {   // full of holes: cut into many depth slices
            CarveDef c; c.shape = "circle"; c.at = {104.0 + (k % 4) * 4, 15.0 + (k / 4) * 5}; c.w = c.h = 2; c.atZ = 6; c.depth = 1 + k % 10;
            blob.carves.push_back(c);
        }
        d.bodies.push_back(blob);
        JointDef pin; pin.type = "pin"; pin.a = "blob"; pin.b = "barrel"; pin.p = {110, 20}; d.joints.push_back(pin);
        auto S = sim::build(d);
        sim::run(*S, 0.1);
        for (int f = 0; f < 200; f++) sim::run(*S, 1.0 / 60, 1200, 0.0005);
        int off = 0; for (char c : S->pairOff) off += c;
        if (std::getenv("GUNSMITH_FSDBG")) { float all = 0; for (float c : S->pairCost) all += c; for (size_t i = 0; i < S->pairs.size(); i++) if (S->pairCost[i] > 0.05f * all) std::printf("    %s-%s %.3g of %.3g\n", S->pairs[i].first->id.c_str(), S->pairs[i].second->id.c_str(), S->pairCost[i], all); std::printf("    rounds %.3g overT %.2f\n", S->roundCost, S->overT); }
        std::string said; for (auto& n : S->notices) if (n.find("no longer collide") != std::string::npos) said = n;
        std::printf("  pairs stopped: %d, said: %s\n", off, said.c_str());
        CHECK(off > 0 && !said.empty(), "then the costliest pair of parts stops colliding, naming them");
    }
    {   // a part flung off with broken numbers is put back at rest; a normal budget leaves a working gun alone
        auto S = sim::build(loadPreset("blowback"));
        sim::run(*S, 0.1);
        sim::Body* sl = S->find("slide");
        sl->x = std::nan(""); sl->px = sl->x;
        sim::run(*S, 1.0 / 60, 1200, sim::PHYSICS_BUDGET_MS);
        CHECK(std::isfinite(sl->x) && std::fabs(sl->x - sl->x0) < 1e-9, "a part flung off (broken numbers) is put back where it was drawn");
        auto T = sim::build(loadPreset("blowback"));
        sim::run(*T, 0.1);
        sim::setKey(*T, "fire", true);
        for (int f = 0; f < 60; f++) sim::run(*T, 1.0 / 60, 1200, 1000);
        int off = 0; for (char c : T->pairOff) off += c;
        CHECK(T->shots >= 1 && off == 0 && T->notices.empty(), "within budget nothing is touched");
    }
}
// Feeding help (0.9.12): hard-to-feed variants with the help off and on
static void feedMeasure() {
    struct V { const char* name; std::function<void(Design&)> f; };
    auto noRamps = [](Design& d) { d.bodies.erase(std::remove_if(d.bodies.begin(), d.bodies.end(), [](const BodyDef& b) { return b.id.rfind("ramp", 0) == 0; }), d.bodies.end()); };
    auto angle = [](double deg) { return [deg](Design& d) { for (auto& b : d.bodies) if (b.magazine) { b.roundSet = true; b.roundAngle = deg; } }; };
    auto early = [](double r) { return [r](Design& d) { for (auto& b : d.bodies) if (b.magazine) b.lipRelease = r; }; };
    std::vector<std::pair<std::string, V>> vs = {
        {"blowback", {"as it comes", [](Design&) {}}},
        {"tilting", {"as it comes", [](Design&) {}}},
        {"gaspistol", {"as it comes", [](Design&) {}}},
        {"boltaction", {"as it comes", [](Design&) {}}},
        {"pump", {"as it comes", [](Design&) {}}},
        {"belted", {"as it comes", [](Design&) {}}},
        {"boltaction", {"no feed ramps", noRamps}},
        {"tilting", {"top round -25 deg", angle(-25)}},
        {"blowback", {"top round -20 deg", angle(-20)}},
        {"blowback", {"top round +12 deg", angle(12)}},
        {"tilting", {"lips let go at 0.2", early(0.2)}},
        {"boltaction", {"lips let go at 0.2", early(0.2)}},
    };
    int shots = std::getenv("GUNSMITH_FEEDN") ? std::atoi(std::getenv("GUNSMITH_FEEDN")) : 20;
    const char* only = std::getenv("GUNSMITH_FEEDONLY");
    for (auto& [key, v] : vs) {
        if (only && std::string(v.name).find(only) == std::string::npos) continue;
        int fired[2], jams[2];
        for (int h = 0; h < 2; h++) {
            Design d = loadPreset(key); v.f(d); d.breech.feedHelp = h;
            sim::ReliabilityOptions o; o.rounds = shots; o.seed = 3;
            auto R = sim::runReliability(d, o);
            fired[h] = R.fired; jams[h] = R.jams;
            if (std::getenv("GUNSMITH_FEEDWHY")) { std::printf("    help %d:", h); for (int t = 0; t < (int)sim::Malf::Count; t++) if (R.byType[t]) std::printf(" %s %d", sim::malfName((sim::Malf)t), R.byType[t]); std::printf(" | %s\n", R.note.c_str()); }
        }
        std::printf("  feed %-11s %-20s off: %2d fired %2d jams | on: %2d fired %2d jams\n", key.c_str(), v.name, fired[0], jams[0], fired[1], jams[1]);
    }
}
// Feeding a long way: the bolt-action example with its chamber moved 20 and 30 mm further ahead of the magazine
// (barrel, ramps, lugs' shoulders and ejector moved; bolt, striker, receiver and walls stretched). Before 0.9.36 the
// lips let the round go with its head still down at the magazine, the next round rising under it shoved it 4 mm in a
// step (12 m/s, spinning), and the action stuck after the first shot.
static Design farChamber(double D) {
    Design d = loadPreset("boltaction");
    auto movesAll = [](const std::string& id) { return id == "barrel" || id.rfind("ramp", 0) == 0 || id.rfind("shoulder", 0) == 0 || id == "fore" || id == "ejector" || id.rfind("lug_", 0) == 0; };
    auto stretch = [](const std::string& id) { return id == "bolt" || id == "striker" || id == "rcv" || id.rfind("wall", 0) == 0; };
    for (auto& b : d.bodies) {
        if (movesAll(b.id)) for (auto& p : b.pts) p.x += D;
        else if (stretch(b.id)) for (auto& p : b.pts) if (p.x >= (b.id == "bolt" ? 60 : 99)) p.x += D;
    }
    for (auto& b : d.bodies) if (b.id == "boltstop") for (auto& p : b.pts) p.x -= D;
    for (auto& j : d.joints) if (j.type == "track" && j.a == d.breech.breech) j.path.front().x -= D;
    d.breech.face.x += D; d.breech.muzzle.x += D; if (d.breech.strikerTip.x >= 99) d.breech.strikerTip.x += D;
    return d;
}
// (0.9.37, the owner's: "a pin can pin two or more pieces as needed") one pin through four parts
static void multiPin() {
    std::printf("One pin holds any number of parts\n");
    auto plate = [](const char* id, double z, double len, bool fixed) {
        BodyDef b; b.id = id; b.name = id; b.z = z; b.thick = 4; b.fixed = fixed;
        b.pts = {{-10, -5}, {len, -5}, {len, 5}, {-10, 5}};
        return b;
    };
    Design d;
    d.bodies = {plate("frame", -6, 30, true), plate("l1", 0, 60, false), plate("l2", 6, 80, false), plate("l3", 12, 50, false)};
    JointDef pj; pj.type = "pin"; pj.a = "l1"; pj.b = "frame"; pj.p = {0, 0}; pj.more = {"l2", "l3"};
    d.joints = {pj};
    Design rd;
    CHECK(designFromJson(designToJson(d), rd) && rd.joints.size() == 1 && rd.joints[0].more.size() == 2 && rd.joints[0].more[1] == "l3",
          "the further parts on a pin are saved");
    std::string plain; { Design p2 = d; p2.joints[0].more.clear(); plain = designToJson(p2); }
    CHECK(plain.find("\"more\"") == std::string::npos, "a two-part pin saves as before");
    auto S = sim::build(d);
    auto* l3 = S->find("l3");
    S->hand = {true, l3, {0.04, 0}, {0.0, 0.05}};   // swing l3's end straight up
    sim::run(*S, 0.6); S->hand.on = false; sim::run(*S, 0.3);   // (let go, settled)
    V2 pivot{0, 0};
    double worst = 0;
    for (const char* id : {"l1", "l2", "l3"}) {
        auto* b = S->find(id);
        V2 w = wpt(*b, {pivot.x - b->x0, pivot.y - b->y0});
        worst = std::max(worst, std::hypot(w.x, w.y) * 1000);
    }
    std::printf("  (l3 turned %.0f degrees, l1 %.0f; the pin spots at most %.2f mm apart)\n", S->find("l3")->a / sim::D2R, S->find("l1")->a / sim::D2R, worst);
    CHECK(worst < 0.3, "every part stays on the pin's spot");
    CHECK(S->find("l3")->a > 40 * sim::D2R, "a part on the pin turns about it");
    // a part deleted: the pin keeps the rest
    Design e = d; dropPartJoints(e, "l1");
    CHECK(e.joints.size() == 1 && e.joints[0].a == "l2" && e.joints[0].more.size() == 1, "taking a part away keeps the pin on the others");
    dropPartJoints(e, "l3"); dropPartJoints(e, "frame");
    CHECK(e.joints.empty(), "down to one part, the pin goes");
}
static void feedTravel() {
    for (double D : {20.0, 30.0}) {
        Design d = farChamber(D);
        sim::ReliabilityOptions o; o.rounds = 12; o.seed = 3;
        auto R = sim::runReliability(d, o);
        std::printf("  feed travel +%.0f mm: %d fired, %d jams%s\n", D, R.fired, R.jams, R.gaveUp ? " (gave up)" : "");
        CHECK(!R.gaveUp && R.fired == 12 && R.jams <= 1, "a chamber further from the magazine still feeds");
    }
}
static void stripperClipLoad() {
    Design st = loadPreset("boltaction");
    for (auto& b : st.bodies) if (b.magazine) { b.clip = "stripper"; b.clipSize = 5; }
    auto S = sim::build(st); sim::run(*S, 0.2);
    sim::Body* M = sim::seatedMag(*S);
    if (!M) { CHECK(false, "the bolt rifle has a magazine"); return; }
    M->rounds = 0; S->chambered = false;
    int shut = sim::stripClip(*S);
    CHECK(shut == 0, "no clip goes in while the bolt is shut");
    sim::Body* B = S->BR->root ? S->BR->root : S->BR;
    double gap0 = sim::breechGap(*S);
    // the bolt drawn back by hand as far as it goes
    CHECK(!sim::playAnim(*S, "x"), "a job that isn't one has no move");
    sim::playAnim(*S, "work_action");
    int got = 0; double most = 0;
    for (int i = 0; i < 400 && sim::animPlaying(*S); i++) { sim::run(*S, 0.01); most = std::max(most, sim::breechGap(*S)); if (!got) got = sim::stripClip(*S); }
    sim::run(*S, 0.5);
    if (std::getenv("GUNSMITH_BOLTDBG")) for (auto& x : S->bodies) if (x.isRound && !x.gone) std::printf("     round rs %d case %d x %.1f y %.1f a %.1f tilt %.1f inCh %d\n", (int)x.rs, (int)x.isCase, x.x * 1000, x.y * 1000, x.a * 57.3, x.tilt * 57.3, (int)x.inChamber);
    std::printf("  clip load: gap now %.1f malf %s\n", sim::breechGap(*S), sim::malfName(S->malf));
    std::printf("  clip load: shut %d, opened %.1f mm (from %.1f), %d in, chambered %d\n", shut, most, gap0, got, (int)S->chambered);
    CHECK(got == 5, "open, a whole clip goes in");
    CHECK(S->chambered, "closed on the top round");
    (void)B;
    {   // the reload move: the bolt opened, a clip set over the magazine and stripped in, the bolt shut on the top round
        auto T = sim::build(st); sim::run(*T, 0.2);
        sim::Body* m = sim::seatedMag(*T);
        moves::Gun g = moves::read(*T);
        int kind = moves::chosen(st, g, "reload");
        if (m) { m->rounds = 0; } T->chambered = false;
        bool played = playMove(*T, "reload", 10);
        sim::run(*T, 0.3);
        std::printf("  clip reload move: %s, played %d, magazine %d, chambered %d, malf %s\n", kind >= 0 ? moves::kindInfo(kind).name : "none", (int)played,
                    m ? m->rounds : -1, (int)T->chambered, sim::malfName(T->malf));
        CHECK(kind == moves::CLIP, "a magazine fed by stripper clips reloads with the clip move");
        CHECK(played && m && m->rounds >= 3 && T->chambered, "the clip move strips a clip in and chambers a round");
    }
}
// (0.10.20) no animation (the bench's R): the clip seated over the magazine and stripped round by round, then thrown
static void stripperClipBench() {
    Design st = loadPreset("boltaction");
    for (auto& b : st.bodies) if (b.magazine) { b.clip = "stripper"; b.clipSize = 5; }
    auto S = sim::build(st); sim::run(*S, 0.2);
    sim::Body* M = sim::seatedMag(*S);
    if (!M) { CHECK(false, "the bolt rifle has a magazine"); return; }
    M->rounds = 0; S->chambered = false;
    CHECK(sim::benchStrip(*S) == 0, "no clip seats while the bolt is shut");
    sim::playAnim(*S, "work_action");
    int n = 0;
    for (int i = 0; i < 400 && sim::animPlaying(*S) && !n; i++) { sim::run(*S, 0.01); n = sim::benchStrip(*S); }
    int seated = sim::clipSeatedLeft(*S), at0 = M->rounds;
    sim::run(*S, 0.42);
    int midIn = M->rounds, midLeft = sim::clipSeatedLeft(*S);
    bool out = false;
    for (int i = 0; i < 100 && !out; i++) { sim::run(*S, 0.01); for (auto& e : S->events) out |= e.kind == sim::Ev::ClipOut; S->events.clear(); }
    std::printf("  clip on the bench: %d to go, seated %d, %d in at once, %d in after 0.42 s (clip %d), all %d, thrown %d\n", n, seated, at0, midIn, midLeft, M->rounds, (int)out);
    CHECK(n == 5 && seated == 5 && at0 == 0, "open: a clip of five seats in its guides, none in at once");
    CHECK(midIn >= 1 && midIn <= 4 && midLeft == 5 - midIn, "pushed down round by round");
    CHECK(M->rounds == 5 && out && sim::clipSeatedLeft(*S) == -1, "all five in, then the empty clip is flicked out");
}
static void stripperClipAnim() {
    Design st = loadPreset("boltaction");
    for (auto& b : st.bodies) if (b.magazine) { b.clip = "stripper"; b.clipSize = 5; }
    Animation an;
    AnimKey k; k.firing = st.pose.firing; k.support = st.pose.support;
    k.t = 0.2; k.event = "clipin"; an.keys.push_back(k);
    k.t = 0.4; k.event = "strip"; an.keys.push_back(k);
    k.t = 1.4; k.event = ""; an.keys.push_back(k);
    k.t = 1.6; k.event = "clipout"; an.keys.push_back(k);
    CHECK(clipAt(st, an, 0.1) == -1 && clipAt(st, an, 0.3) == 5 && clipAt(st, an, 0.9) == 3 && clipAt(st, an, 1.5) == 0 && clipAt(st, an, 1.7) == -1,
          "the editor's clip: none, five, three halfway through stripping, empty, gone");
    auto S = sim::build(st); sim::run(*S, 0.1);
    sim::Body* M = sim::seatedMag(*S);
    bool ok = M != nullptr && M->d && M->d->magCap >= 5;
    if (!ok) { CHECK(false, "the bolt rifle has a magazine to strip into"); return; }
    auto inMag = [&]() { return M->rounds; };   // (the top round under the lips isn't counted, as fillMagazines counts it)
    M->rounds = 0;
    int base = 0;
    CHECK(sim::playAnimation(*S, an, "reload"), "the clip keys play");
    sim::run(*S, 0.3);
    int inHand = sim::clipInHand(*S), at03 = inMag() - base;
    sim::run(*S, 0.6);   // t 0.9: halfway through the stripping
    int mid = inMag() - base, midClip = sim::clipSeatedLeft(*S), midHand = sim::clipInHand(*S);
    sim::run(*S, 0.6);   // t 1.5
    int after = inMag() - base, afterClip = sim::clipSeatedLeft(*S);
    bool out = false;
    sim::run(*S, 0.2);
    for (auto& e : S->events) out |= e.kind == sim::Ev::ClipOut;
    std::printf("  stripper clip: in hand %d, magazine %d -> %d (clip %d) -> %d (clip %d), clip out %d\n", inHand, at03, mid, midClip, after, afterClip, (int)out);
    CHECK(inHand == 5 && at03 == 0, "a clip of five in the hand, none in yet");
    CHECK(mid >= 2 && mid <= 3 && midClip == 5 - mid && midHand == -1, "halfway: the clip in its guides over the magazine, rounds going in one by one, the rest still on it");
    CHECK(after == 5 && afterClip == 0, "all five in by the next key, the clip empty (still in its guides)");
    CHECK(out && sim::clipInHand(*S) == -1 && sim::clipSeatedLeft(*S) == -1, "the empty clip is thrown away");
    M->rounds = M->d->magCap - 2;   // nearly full: only two fit, the rest stay on the clip
    sim::playAnimation(*S, an, "reload"); sim::run(*S, 1.5);
    CHECK(inMag() == M->d->magCap && sim::clipSeatedLeft(*S) == 3, "a nearly full magazine takes what fits");
}

static void beltsAndClips() {
    std::printf("Belts and clips\n");
    Design d = loadPreset("belted");
    {
        sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 30 && R.jams == 0, "the belt-fed blowback: its slide moves the belt on, 30 rounds without a jam");
        Design far = d;
        for (auto& b : far.bodies) if (b.magazine) b.pawlStroke = 36;   // further than the slide can travel
        auto F = sim::runReliability(far, o);
        CHECK(F.byType[(int)sim::Malf::FailureToFeed] > 0 && F.fired < 5, "a pawl that can't reach the next link never moves the belt: failure to feed");
    }
    {
        auto S = sim::build(d); sim::run(*S, 0.3);
        sim::Body* M = sim::seatedMag(*S);
        bool trayFull = M && M->top;
        S->hand = {true, S->find("slide"), {0, 0}, {S->find("slide")->x - 0.012, S->find("slide")->y}};   // a short pull: not far enough
        sim::run(*S, 0.15); S->hand.on = false; sim::run(*S, 0.2);
        CHECK(trayFull && M->rounds == 50, "a round waits in the tray; a short pull doesn't move the belt");
        Design back; designFromJson(designToJson(d), back);
        bool kept = false;
        for (auto& b : back.bodies) if (b.magazine) kept = b.feedPawl == "slide" && std::fabs(b.pawlStroke - 26) < 1e-9;
        CHECK(kept, "the belt's pawl saves and loads");
    }
    {   // clips, on the bolt rifle's magazine
        Design r = loadPreset("boltaction");
        for (auto& b : r.bodies) if (b.magazine) { b.magFixed = true; b.clip = "enbloc"; }
        auto S = sim::build(r); sim::run(*S, 0.1);
        sim::Body* M = nullptr;
        for (auto& b : S->bodies) if ((b.isMag || b.builtInMag) && !b.gone) M = &b;
        bool ok = M != nullptr;
        if (ok) { M->rounds = 2; int added = sim::fillMagazines(*S); ok = added == 0 && M->rounds == 2; }
        if (ok) { M->rounds = 0; int added = sim::fillMagazines(*S); ok = added == M->d->magCap; }
        CHECK(ok, "an en-bloc clip can't be topped up: it only reloads once empty, and then with a full clip");
        Design st = loadPreset("boltaction");
        for (auto& b : st.bodies) if (b.magazine) { b.magFixed = true; b.clip = "stripper"; b.clipSize = 2; }
        auto T = sim::build(st); sim::run(*T, 0.1);
        sim::Body* N = nullptr;
        for (auto& b : T->bodies) if ((b.isMag || b.builtInMag) && !b.gone) N = &b;
        bool ok2 = N != nullptr;
        if (ok2) { N->rounds = 0; sim::fillMagazines(*T); ok2 = N->rounds == 2; sim::fillMagazines(*T); ok2 = ok2 && N->rounds == 4; }
        CHECK(ok2, "stripper clips go in one clip at a time");
    }
    stripperClipAnim();
    stripperClipLoad();
    stripperClipBench();
    physicsFailsafe();
    sleepingBodies();
}

static void grips() {
    std::printf("How it's held (the pose)\n");
    Design p = loadPreset("blowback"), r = loadPreset("boltaction");
    CHECK(heldWith(p) == "one hand" && heldWith(r) == "two hands" && r.pose.butt.on, "the pistol is held with one hand, the rifle with two and against the shoulder");
    Design back; designFromJson(designToJson(r), back);
    CHECK(back.pose.firing.on && back.pose.support.on && back.pose.butt.on && std::fabs(back.pose.firing.angle - 105) < 1e-9 && back.pose.firing.part == "stock",
          "grip markers from earlier versions become the pose's hands and butt, and save as a pose");
    CHECK(r.pose.support.cradle && back.pose.support.cradle && !r.pose.firing.cradle, "an older rifle's support hand holds the fore-end from under it (palm up), and keeps it when saved");
    r.pose.hold[HOLD_HIGH].set = true; r.pose.hold[HOLD_HIGH].eye = {12, -340}; r.pose.hold[HOLD_HIGH].yaw = 20;
    designFromJson(designToJson(r), back);
    CHECK(back.pose.hold[HOLD_HIGH].set && std::fabs(back.pose.hold[HOLD_HIGH].yaw - 20) < 1e-9 && !back.pose.hold[HOLD_AIM].set, "a posed hold saves; the others stay worked out from the gun");
    BodyHold aim = holdOf(r, HOLD_AIM), low = holdOf(r, HOLD_LOW);
    CHECK(std::fabs(aim.eye.x - (r.pose.butt.at.x + 150)) < 1e-6 && low.tilt > 20, "unposed: the eye sits over the stock when aiming, and the muzzle drops when lowered");
    {
        BodyHold high = holdOf(p, HOLD_HIGH);
        double t = -high.tilt * 3.14159265358979 / 180, fx = p.pose.firing.at.x - high.eye.x, fy = p.pose.firing.at.y - high.eye.y;
        double fwd = fx * std::cos(t) + fy * std::sin(t), down = fy * std::cos(t) - fx * std::sin(t);   // (the hand from the eye, once tipped)
        CHECK(high.tilt < -20 && std::fabs(fwd - 230) < 1 && std::fabs(down - 330) < 1, "unposed high ready: the muzzle up, the firing hand in front of the chest");
    }
    {   // the hand skeleton: named bones, and finger poses that save
        DigitPose dg[DIGIT_COUNT];
        digitsOf(r.pose.firing, "firing", dg);
        auto bones = handBones(dg);
        int named = 0; for (auto& b : bones) if (b.name == "index_03" || b.name == "thumb_01" || b.name == "pinky_02") named++;
        Design d2 = r;
        applyHandPreset(d2.pose.support, "support", "fist");
        d2.pose.support.digits[DIGIT_RING].bend[1] = 33;
        Design b2; designFromJson(designToJson(d2), b2);
        auto open = handBones([]{ static DigitPose z[DIGIT_COUNT]; return z; }());
        double tipOpen = 0, tipFist = 0;
        for (auto& b : open) if (b.name == "middle_03") tipOpen = b.b.x;
        DigitPose fist[DIGIT_COUNT]; digitsOf(b2.pose.support, "support", fist);
        for (auto& b : handBones(fist)) if (b.name == "middle_03") tipFist = b.b.x;
        CHECK(bones.size() == 19 && named == 3 && b2.pose.support.digitsSet && std::fabs(b2.pose.support.digits[DIGIT_RING].bend[1] - 33) < 1e-9 && tipFist < tipOpen - 60,
              "a hand has 19 named bones; bent fingers curl toward the palm; finger poses save and load");
    }
    Design none = p; none.pose = Pose();
    CHECK(heldWith(none).empty(), "a design with no firing hand has nowhere to hold it");
}

static void barrelsAndTilt() {
    std::printf("Barrels and tilted parts\n");
    Design d = loadPreset("single");
    const Cartridge* r556 = nullptr; const Cartridge* r22 = nullptr;
    for (auto& c : cartridgePresets()) { if (c.name == "5.56x45mm") r556 = &c; if (c.name == ".22 LR") r22 = &c; }
    V2 face0 = d.breech.face, muz0 = d.breech.muzzle;
    for (auto& b : d.bodies) if (b.id == "barrel") { b.barrel.on = true; b.barrel.cart = *r556; b.barrel.muzzleEnd = 1; }
    syncBarrels(d);
    CHECK(std::fabs(d.breech.face.x - face0.x) < 0.5 && std::fabs(d.breech.face.y - face0.y) < 0.5 && std::fabs(d.breech.muzzle.x - muz0.x) < 0.5 && d.breech.chamber == "barrel",
          "a barrel part sets the chamber mouth and muzzle from its own ends");
    {
        sim::ReliabilityOptions o; o.rounds = 20;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 20 && R.jams == 0, "the single-shot rifle, its chamber taken from a barrel part: 20 rounds, no jams");
    }
    {   // a second barrel, for another cartridge
        Design t = d;
        BodyDef b2;
        for (auto& b : t.bodies) if (b.id == "barrel") b2 = b;
        b2.id = "barrel2"; b2.name = "Barrel 2"; b2.barrel.cart = *r22;
        for (auto& p : b2.pts) p.y += 40;
        t.bodies.push_back(b2);
        t.breech.fireOrder = "together";
        t.breech.ignition = "button"; t.breech.cockAt = 0;   // the built-in hammer (one drawn firing pin only reaches one primer)
        syncBarrels(t);
        auto S = sim::build(t);
        bool own = t.breech.more.size() == 1 && t.breech.more[0].ownCart && S->chambers.size() == 2 && S->chambers[1].cart.name == ".22 LR" && S->design.breech.cart.name == "5.56x45mm";
        double i1 = S->chambers[1].impulse, i0 = S->design.breech.impulse;
        sim::run(*S, 0.2);
        sim::setKey(*S, "fire", true); S->pressed = S->trigger = true; sim::run(*S, 0.08); sim::setKey(*S, "fire", false); S->pressed = S->trigger = false; sim::run(*S, 0.1);
        CHECK(own && i1 < i0 * 0.5 && S->shots == 2, "each barrel is cut for its own cartridge, with its own recoil; fired together, both go off");
        Design back; designFromJson(designToJson(t), back);
        int bn = 0; for (auto& b : back.bodies) if (b.barrel.on) bn++;
        CHECK(bn == 2 && back.breech.more.size() == 1 && back.breech.more[0].cart.name == ".22 LR", "barrels and their cartridges save and load");
    }
    {   // tilted out of the side view: the physics slices the tilted shape
        BodyDef p; p.id = "plate"; p.pts = {{0, 0}, {60, 0}, {60, 20}, {0, 20}}; p.thick = 6; p.layer = "ABC";
        BodyDef q = p; q.tiltY = 40;
        double z0, z1; carve::tiltDepth(q, z0, z1);
        auto sl = carve::slices(q);
        double area0 = 0; for (auto& c : sl) for (auto& o : c.outlines) { double a, J; V2 cen; carve::material(o, {}, a, cen, J); area0 += a * (c.z1 - c.z0); }
        CHECK(carve::slices(p).empty() && sl.size() >= 3 && z1 - z0 > 40 && std::fabs(area0 - 60 * 20 * 6) < 0.12 * 60 * 20 * 6,
              "a plate swung 40 degrees spans much more depth, sliced into pieces that keep its volume");
    }
}

static void shapeTools() {
    std::printf("shapeTools\n");
    auto area = [](const std::vector<V2>& p) { double a = 0; for (size_t i = 0; i < p.size(); i++) { auto& u = p[i]; auto& v = p[(i + 1) % p.size()]; a += u.x * v.y - v.x * u.y; } return std::fabs(a / 2); };
    BodyDef a, b; a.pts = {{0, 0}, {100, 0}, {100, 40}, {0, 40}}; b.pts = {{60, 20}, {160, 20}, {160, 60}, {60, 60}};
    std::vector<V2> o;
    CHECK(combineOutlines(a, b, 0, o) && std::fabs(area(o) - 7200) < 60 && o.size() <= (size_t)MAX_CORNERS, "merge covers both (7200 mm2)");
    CHECK(combineOutlines(a, b, 1, o) && std::fabs(area(o) - 800) < 30, "keep overlap leaves 800 mm2");
    CHECK(combineOutlines(a, b, 2, o) && std::fabs(area(o) - 3200) < 40, "cut away leaves 3200 mm2");
    BodyDef hole; hole.pts = {{40, 10}, {60, 10}, {60, 30}, {40, 30}};
    std::string why;
    CHECK(!combineOutlines(a, hole, 2, o, &why) && why.find("Carve") != std::string::npos, "a cut that would only leave a hole points to the Carve tool");
    BodyDef abut; abut.pts = {{100, 0}, {150, 0}, {150, 40}, {100, 40}};
    CHECK(combineOutlines(a, abut, 0, o) && std::fabs(area(o) - 6000) < 60, "parts edge to edge merge");
    BodyDef c; c.pts = {{300, 0}, {320, 0}, {320, 20}};
    CHECK(!combineOutlines(a, c, 0, o), "parts that don't touch won't merge");
    BodyDef g; g.pts = circlePts({0, 0}, 30, &g.bulge); fixShape(g);   // a round part and a bar through it
    BodyDef bar; bar.pts = {{-80, -5}, {80, -5}, {80, 5}, {-80, 5}};
    CHECK(combineOutlines(g, bar, 0, o) && o.size() <= (size_t)MAX_CORNERS && area(o) > 2827 + 900, "a disc and a bar merge within the corner limit");
    BodyDef ch = a;
    CHECK(chamferCorners(ch, 5) == 4 && ch.pts.size() == 8 && std::fabs(area(ch.pts) - (4000 - 4 * 12.5)) < 0.01, "chamfering takes 12.5 mm2 off each corner");
    BodyDef one = a;
    CHECK(chamferCorners(one, 5, {2}) == 1 && one.pts.size() == 5, "only the selected corner is chamfered");
}
static void liveMirrors() {
    std::printf("liveMirrors\n");
    Design d;
    BodyDef a; a.id = "a"; a.name = "Grip panel"; a.pts = {{0, 0}, {30, 0}, {30, 60}, {0, 60}}; a.z = 8; a.thick = 3; fixShape(a);
    CarveDef c; c.at = {15, 30}; c.atZ = 1.5; c.dz = -1; a.carves.push_back(c);
    a.mirror = "m1"; a.mirrorKind = "depth";
    BodyDef b = mirrorImage(a); b.id = "b"; b.name = "Grip panel (other side)";
    d.bodies = {a, b};
    CHECK(std::fabs(d.bodies[1].z + 8) < 1e-9 && std::fabs(d.bodies[1].carves[0].atZ + 1.5) < 1e-9, "the other side sits across the gun, its cut from the far face");
    CHECK(mirrorPartner(d, 0) == 1 && mirrorPartner(d, 1) == 0, "each finds its partner");
    Design prev = d;
    d.bodies[0].pts[2] = {40, 70}; d.bodies[0].thick = 4;
    CHECK(syncMirrors(d, &prev) == 1 && std::fabs(d.bodies[1].pts[2].x - 40) < 1e-9 && std::fabs(d.bodies[1].thick - 4) < 1e-9, "changing one side changes the other");
    prev = d;
    d.bodies[1].pts[0] = {-5, -5};
    CHECK(syncMirrors(d, &prev) == 1 && std::fabs(d.bodies[0].pts[0].x + 5) < 1e-9 && std::fabs(d.bodies[0].z - 8) < 1e-9, "and the other way round");
    prev = d;
    d.bodies[1].fixed = true;
    CHECK(syncMirrors(d, &prev) == 0 && !d.bodies[0].fixed, "how a part moves isn't mirrored");
    Design back; designFromJson(designToJson(d), back);
    CHECK(mirrorPartner(back, 0) == 1 && back.bodies[0].mirrorKind == "depth", "the link is saved");
    // across a line in the side view
    Design e;
    BodyDef l; l.id = "l"; l.pts = {{10, 0}, {20, 0}, {20, 10}}; fixShape(l);
    l.mirror = "m2"; l.mirrorKind = "line"; l.mirrorA = {0, 0}; l.mirrorB = {0, 1};
    BodyDef r = mirrorImage(l); r.id = "r";
    e.bodies = {l, r};
    CHECK(std::fabs(e.bodies[1].pts[0].x + 20) < 1e-9, "a line mirror reflects across the line");
    e.bodies[0].pts[1] = {25, 0};
    CHECK(syncMirrors(e, nullptr, 0) == 1 && std::fabs(e.bodies[1].pts[1].x + 25) < 1e-9 && std::fabs(e.bodies[1].pts[0].x + 20) < 1e-9, "and follows the selected side");
    Design old; designFromJson(designToJson(loadPreset("blowback")), old);
    bool none = true; for (auto& x : old.bodies) none &= x.mirror.empty();
    CHECK(none, "older designs have no mirrors");
}
static void springBuckling() {
    std::printf("springBuckling\n");
    CHECK(bucklingSqueeze(16, 4, 0.6) > 1e6, "a spring short for its width never buckles");
    double mid = bucklingSqueeze(60, 10.6, 0.6), slim = bucklingSqueeze(100, 10.6, 0.6);   // 6 and 10 coil widths long
    CHECK(mid > 0.35 * 60 && mid < 0.5 * 60, "six coil widths long: it takes a good squeeze to buckle it (about 40%)");
    CHECK(slim > 0.08 * 100 && slim < 0.16 * 100, "ten coil widths long: it buckles early (about 12%)");
    // a long recoil spring with its guide rod taken out: it buckles, but keeps pushing and the gun still works
    Design d = loadPreset("blowback");
    for (auto& j : d.joints) if (j.type == "spring" && j.guide == "rod") j.guide.clear();
    auto S = sim::build(d); sim::run(*S, 0.3);
    bool buck = false; double F = 0, bow = 0;
    for (auto& J : S->joints) if (J.j && J.j->type == "spring" && J.j->a == "nose") { buck = J.buckled; F = J.force; bow = J.bow; }
    CHECK(buck && F > 5 && bow > 0 && bow <= 0.014 + 1e-9, "unguided, it bows out (no more than two coil widths) and still pushes");
}
static void magazinePositions() {
    std::printf("magazinePositions\n");
    // the blowback pistol's magazine turned to stick out of the left side: rounds come in sideways
    Design side = loadPreset("blowback");
    int mi = -1;
    for (int i = 0; i < (int)side.bodies.size(); i++) if (side.bodies[i].magazine && side.bodies[i].gen.on) mi = i;
    side.bodies[mi].gen.side = -1;
    generateMagazine(side, mi);
    CHECK(side.bodies[mi].z < -side.bodies[mi].thick / 2 && side.bodies[mi].thick > 40, "a side magazine sticks out across the gun");
    Design back; designFromJson(designToJson(side), back);
    CHECK(back.bodies[mi].gen.side == -1, "its side is saved");
    sim::ReliabilityOptions o; o.rounds = 20;
    auto R = sim::runReliability(side, o);
    CHECK(R.fired == 20 && R.jams == 0 && R.reloads >= 2, "fed from the side, it fires 20 of 20, reloading sideways");
    // the whole pistol upside down: its magazine on top, feeding down; the round still points at the muzzle
    Design up = loadPreset("blowback"), ref = up;
    double c = up.breech.face.y;
    auto fy = [&](V2& p) { p.y = 2 * c - p.y; };
    for (auto& b : up.bodies) { mirrorBody(b, {0, c}, {1, c}); for (auto& q : b.roundPath) fy(q); }
    for (auto& j : up.joints) { fy(j.p); fy(j.pa); fy(j.pb); for (auto& q : j.path) fy(q); for (auto& a : j.pathAng) a = -a; if (j.kind == "leaf") j.flip = !j.flip; }
    fy(up.breech.face); fy(up.breech.muzzle); fy(up.breech.strikerTip);
    up.bodies[mi].gen = ref.bodies[mi].gen; fy(up.bodies[mi].gen.top); up.bodies[mi].gen.angle = 180; generateMagazine(up, mi);
    auto S = sim::build(up);
    sim::run(*S, 0.3);
    for (int k = 0; k < 4; k++) { sim::setKey(*S, "fire", true); sim::run(*S, 0.05); sim::setKey(*S, "fire", false); sim::run(*S, 0.25); }
    CHECK(S->shots == 4, "a magazine on top feeds down: the upside-down pistol fires 4 of 4");
    R = sim::runReliability(up, o);
    CHECK(R.fired == 20 && R.jams <= 2, "and runs 20 rounds (the odd case falls back in through the port, now underneath)");
}
static void sideMagazines() {
    std::printf("sideMagazines\n");
    // any magazine swung out to the side (BodyDef::sideways): drawn below the gun as usual, fed across it
    Design d = loadPreset("blowback");
    int mi = -1;
    for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].magazine && d.bodies[i].gen.on) mi = i;
    d.bodies[mi].sideways = -1;
    Design back; designFromJson(designToJson(d), back);
    CHECK(back.bodies[mi].sideways == -1 && magSideOf(back.bodies[mi]) == -1, "a swung-out magazine's side is saved");
    CHECK(back.bodies[mi].pts.size() == d.bodies[mi].pts.size() && std::fabs(back.bodies[mi].pts[0].x - d.bodies[mi].pts[0].x) < 0.01, "...and it keeps the shape it was drawn with");
    auto S = sim::build(d);
    const BodyDef& sm = S->design.bodies[mi];
    CHECK(sm.gen.side == -1 && sm.z < 0 && sm.thick > 40, "the physics feeds it from the left, sticking out across the gun");
    sim::ReliabilityOptions o; o.rounds = 20;
    auto R = sim::runReliability(d, o);
    std::printf("  fitted, swung left: fired %d, jams %d, reloads %d\n", R.fired, R.jams, R.reloads);
    CHECK(R.fired == 20 && R.jams == 0 && R.reloads >= 2, "a fitted magazine swung to the left fires 20 of 20, reloading sideways");
    // drawn by hand: its own shape and round path (frozen from the fitted one, then bent like a Sterling's)
    Design h = loadPreset("blowback");
    BodyDef& m = h.bodies[mi];
    freezeMagazine(m, h.breech.cart);
    m.gen.on = false;
    V2 top = m.roundPath.front();
    for (auto& q : m.roundPath) { double t = q.y - top.y; q.x += 0.004 * t * t; }   // a curve away from the top round
    for (auto& q : m.pts) { double t = q.y - top.y; if (t > 0) q.x += 0.004 * t * t; }
    m.sideways = 1;
    V2 mid, f;
    bool mo = magMouth(h, m, mid, f);
    std::printf("  its top round: middle %.1f, %.1f, pointing %.2f, %.2f\n", mid.x, mid.y, f.x, f.y);
    CHECK(mo && f.x > 0.9, "its top round points at the muzzle");
    R = sim::runReliability(h, o);
    std::printf("  drawn by hand, curved, swung right: fired %d, jams %d, reloads %d\n", R.fired, R.jams, R.reloads);
    CHECK(R.fired == 20 && R.jams == 0, "a hand-drawn curved magazine swung to the right fires 20 of 20");
    // built in (fixed), swung out: no well, loaded in place
    Design b2 = loadPreset("blowback");
    b2.bodies[mi].sideways = -1; b2.bodies[mi].magFixed = true; b2.bodies[mi].fixed = true;
    for (size_t k = 0; k < b2.joints.size(); k++) if (b2.joints[k].type == "magwell") { b2.joints.erase(b2.joints.begin() + k); break; }
    o.rounds = 8;
    R = sim::runReliability(b2, o);
    std::printf("  built in, swung left: fired %d, jams %d (%d, %s)\n", R.fired, R.jams, R.events.empty() ? -1 : (int)R.events.front().malf, R.note.c_str());
    CHECK(R.fired == 8 && R.jams == 0, "a built-in magazine swung out feeds too");
}
static void handAnimations() {
    std::printf("handAnimations\n");
    Design d = loadPreset("blowback");
    d.breech.loaded = false;   // the magazine is in, the chamber empty: racking the slide must chamber a round
    auto key = [](double t, V2 at, bool grip) {
        AnimKey k; k.t = t;
        k.support.on = true; k.support.part = "slide"; k.support.at = at; k.support.angle = 90; k.gripS = grip;
        return k;
    };
    Animation rack;
    rack.keys = {key(0.25, {30, 14}, true), key(0.45, {-8, 14}, true), key(0.5, {-8, 14}, false)};   // grip, pull back, let go
    AnimHands mid = animAt(d, rack, 0.35);
    CHECK(mid.support.on && mid.support.at.x < 30 && mid.support.at.x > -8 && mid.gripS, "between keys the hand is on its way, still gripping");
    AnimHands a0 = animAt(d, rack, 0.3), a1 = animAt(d, rack, 0.4);
    CHECK(a1.support.at.x < a0.support.at.x, "and moving the way the keys go");
    auto S = sim::build(d);
    sim::run(*S, 0.3);
    CHECK(!S->chambered, "it starts with the chamber empty");
    CHECK(!sim::playAnim(*S, "nothing") && sim::playAnimation(*S, rack, "clear_jam"), "a job with no move doesn't play; keys do");
    double furthest = 0;
    for (int i = 0; i < 160 && sim::animPlaying(*S); i++) {
        sim::run(*S, 0.005);
        for (auto& b : S->bodies) if (b.id == "slide") furthest = std::max(furthest, (b.x0 - b.x) * 1000);
    }
    sim::run(*S, 0.3);
    CHECK(furthest > 25, "the gripping hand pulled the slide back through the physics");
    CHECK(S->chambered, "and racking it that way chambered a round");
    // racking a loaded gun by hand: the live round comes out and falls through the action without knocking the next
    // one down into the magazine, so the slide still picks it up
    Design ld = loadPreset("blowback");
    auto L = sim::build(ld);
    sim::run(*L, 0.3);
    sim::playAnimation(*L, rack, "clear_jam");
    while (sim::animPlaying(*L)) sim::run(*L, 0.01);
    sim::run(*L, 0.4);
    int out = 0;
    for (auto& b : L->bodies) if (b.isRound && !b.isCase && !b.gone && b.rs == sim::RS::Loose) out++;
    CHECK(out == 1 && L->chambered && L->malf == sim::Malf::None, "racking a loaded gun by hand throws the live round out and chambers the next");
    // working the action with the game's move: worked out from the parts, the way the reliability test works it
    for (const char* P : {"boltaction", "pumpshotgun", "blowback"}) {
        auto B = sim::build(loadPreset(P));
        sim::run(*B, 0.3);
        sim::setKey(*B, "fire", true); sim::run(*B, 0.05); sim::setKey(*B, "fire", false); sim::run(*B, 0.4);
        sim::Body* bolt = B->BR->root ? B->BR->root : B->BR;
        double turned = 0;
        bool played = sim::playAnim(*B, "work_action");
        for (int i = 0; i < 1600 && sim::animPlaying(*B); i++) { sim::run(*B, 0.005); turned = std::max(turned, std::fabs(bolt->roll)); }
        sim::run(*B, 0.4);
        bool turns = std::string(P) == "boltaction";
        CHECK(played && B->chambered && !B->spent && B->malf == sim::Malf::None && (!turns || turned > 80 * 3.14159 / 180),
              (std::string("the work-the-action move on the ") + P + (turns ? " (its bolt turned up and down)" : "") + " puts a fresh round in").c_str());
    }
    {   // a key's turn: eased between keys, only while the hand grips
        Animation t;
        AnimKey k0; k0.t = 0.2; k0.firing.on = true; k0.gripF = true; k0.turn = 0;
        AnimKey k1 = k0; k1.t = 0.4; k1.turn = 90;
        t.keys = {k0, k1};
        double mid = animAt(d, t, 0.3).turn;
        CHECK(mid > 30 && mid < 60 && animAt(d, t, 0.45).turn < 0, "a bolt's turn eases between keys, and stops when the hand lets go");
    }
    {   // (0.10.36) an older blueprint's hand-keyed animations are left out: the game's moves take their place
        std::string js = designToJson(loadPreset("pump"));
        size_t at = js.rfind('}');
        js.insert(at, ",\"anims\":{\"reload\":{\"keys\":[{\"t\":0.3}]}}");
        Design old;
        bool ok = designFromJson(js, old);
        CHECK(ok && old.moves.empty() && designToJson(old).find("\"anims\"") == std::string::npos, "an older gun's keyed animations aren't read (the game's moves are used)");
    }
}
static void benchBugs() {
    std::printf("Playtest bugs (0.2.1)\n");
    {   // the bench used to run out of room after about 200 reloads: no new magazine, the gun empty
        auto S = sim::build(loadPreset("blowback")); sim::run(*S, 0.3);
        bool ok = true;
        for (int i = 0; i < 300 && ok; i++) { sim::quickReload(*S); sim::run(*S, 0.05); ok = sim::seatedMag(*S) != nullptr; }
        CHECK(ok, "300 reloads in a row: a magazine always goes in (the oldest clutter on the bench is cleared away)");
    }
    {   // changing capacity re-read the magazine's direction from its well: a well pointing up turned it over
        Design d = loadPreset("blowback");
        int mi = -1; for (size_t i = 0; i < d.bodies.size(); i++) if (d.bodies[i].magazine) mi = (int)i;
        for (auto& j : d.joints) if (j.type == "magwell") j.path.back().y = j.path.front().y - 60;
        d.bodies[mi].magCap = 9; generateMagazine(d, mi);
        double top = 1e9, bot = -1e9; for (auto& p : d.bodies[mi].pts) { top = std::min(top, p.y); bot = std::max(bot, p.y); }
        CHECK(std::fabs(d.bodies[mi].gen.angle) < 1 && std::fabs(top - d.bodies[mi].gen.top.y) < 1 && bot > top + 50, "changing a magazine's capacity never turns it over");
    }
}

static void depthShaping() {
    std::printf("depthShaping\n");
    // a block whose back face is a lower, shorter shape than its front
    BodyDef w; w.id = "w"; w.name = "Wedge"; w.layer = "A"; w.fixed = true;
    w.pts = {{50, 0}, {60, 0}, {60, 40}, {50, 40}}; w.thick = 10; fixShape(w);
    CHECK(!depthShaped(w), "a part is straight through until a back corner is moved");
    w.depthOff = {{0, 0}, {0, 0}, {0, -30}, {0, -30}}; w.depthZn = {0, 0, 0, 0}; w.depthZf = {0, 0, 0, 0}; w.depthRef = w.pts;
    CHECK(depthShaped(w), "moving a back corner shapes it in depth");
    auto top = [](const std::vector<std::vector<V2>>& s) { double t = -1e9; for (auto& o : s) for (auto& p : o) t = std::max(t, p.y); return t; };
    CHECK(std::fabs(top(depthSection(w, 4.99)) - 40) < 0.1 && std::fabs(top(depthSection(w, -4.99)) - 10) < 0.1 &&
          std::fabs(top(depthSection(w, 0)) - 25) < 1e-6, "its cross-section changes evenly from the front face to the back");
    auto sl = carve::slices(w);
    CHECK(sl.size() >= 3 && std::fabs(top(sl.front().outlines) - top(sl.back().outlines)) > 15, "the physics sees it as slabs, each its own shape");
    Design back; Design d; d.bodies = {w};
    CHECK(designFromJson(designToJson(d), back) && back.bodies[0].depthOff.size() == 4 && std::fabs(back.bodies[0].depthOff[2].y + 30) < 1e-9,
          "the shape in depth is saved");
    {   // adding a corner keeps the shape: the new corner's offsets come from its neighbours
        BodyDef x = w; x.pts.insert(x.pts.begin() + 3, V2{55, 40}); normalizeDepth(x);
        CHECK(x.depthOff.size() == 5 && std::fabs(x.depthOff[3].y + 30) < 1e-6 && std::fabs(x.depthOff[2].y + 30) < 1e-6, "adding a corner keeps the shape");
        BodyDef y = w; y.depthOff.assign(4, {0, 0}); normalizeDepth(y);
        CHECK(!depthShaped(y) && y.depthOff.empty(), "put back straight, it's a plain part again");
    }
    {   // the mirror across the gun swaps its front and back faces
        BodyDef m = w; m.mirrorKind = "depth"; BodyDef img = mirrorImage(m);
        CHECK(std::fabs(top(depthSection(img, 4.99)) - 10) < 0.1 && std::fabs(top(depthSection(img, -4.99)) - 40) < 0.1, "the mirror image is shaped the other way round");
    }
    {   // thickness corner by corner: one corner only 4 mm thick (the rest 20), so the part tapers toward it
        BodyDef t; t.pts = {{0, 0}, {100, 0}, {100, 40}, {0, 40}}; t.thick = 20; fixShape(t);
        t.depthOff.assign(4, V2{0, 0}); t.depthZn = {0, -8, 0, 0}; t.depthZf = {0, 8, 0, 0}; t.depthRef = t.pts;
        auto area = [](const std::vector<std::vector<V2>>& sec) { double a = 0; for (auto& o : sec) for (size_t i = 0; i < o.size(); i++) { auto& u = o[i]; auto& v = o[(i + 1) % o.size()]; a += u.x * v.y - v.x * u.y; } return std::fabs(a / 2); };
        double mid = area(depthSection(t, 0)), outer = area(depthSection(t, 8));
        CHECK(std::fabs(mid - 4000) < 1 && outer < mid * 0.85, "a corner given its own thickness: the part tapers to it, and the physics sees the taper");
    }
    // a slider pushed at the wedge: at the front it hits the tall face, at the back it passes over the low one
    auto push = [&](double z) {
        BodyDef s; s.id = "s"; s.name = "Slider"; s.layer = "A"; s.pts = {{0, 20}, {20, 20}, {20, 30}, {0, 30}}; s.thick = 2; s.z = z; fixShape(s);
        Design e; e.bodies = {w, s};
        auto S = sim::build(e);
        sim::Body* B = S->find("s");
        S->hand = {true, B, {0, 0}, {B->x + 0.08, B->y}};
        sim::run(*S, 0.4);
        return (B->x - B->x0) * 1000;
    };
    double front = push(4), rear = push(-4);
    std::printf("    slider travel: front %.1f mm, back %.1f mm\n", front, rear);
    CHECK(front < 35 && rear > 60, "a part at the front stops on the tall face; at the back it clears the low one");
}

static void handMobility() {
    std::printf("handMobility\n");
    DigitPose dg[DIGIT_COUNT];
    HandHold h; applyHandPreset(h, "support", "open");
    for (int d = 0; d < DIGIT_COUNT; d++) dg[d] = h.digits[d];
    auto dist = [](HV a, HV b) { return std::sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z)); };
    {   // the thumb's root sits by the wrist, and only its two phalanges stand free
        auto bones = handBones(dg);
        HV root{}, knuckle{};
        for (auto& b : bones) if (b.name == "thumb_01") { root = b.a; knuckle = b.b; }
        CHECK(root.x < -25 && knuckle.x < 15, "the thumb's first bone runs from by the wrist to about the middle of the palm");
    }
    {   // opposition: the thumb's tip can meet each fingertip, the little finger's too
        int met = 0;
        for (int f = DIGIT_INDEX; f <= DIGIT_PINKY; f++) {
            DigitPose p[DIGIT_COUNT]; for (int d = 0; d < DIGIT_COUNT; d++) p[d] = dg[d];
            p[f].bend[0] = 60; p[f].bend[1] = 70; p[f].bend[2] = 35;   // the finger curls to meet it
            double left = reachDigit(p, DIGIT_THUMB, digitTip(p, f), 80);
            std::printf("    thumb to %s: %.1f mm left, across the palm %.0f\n", digitName(f), left, p[DIGIT_THUMB].oppose);
            if (left < 15) met++;   // the pads touch (they are about 17 mm across together)
        }
        CHECK(met == 4, "the thumb reaches every fingertip");
    }
    {   // reaching stays within what a hand can do, and a far-off target just gets as near as it can
        DigitPose p[DIGIT_COUNT]; for (int d = 0; d < DIGIT_COUNT; d++) p[d] = dg[d];
        reachDigit(p, DIGIT_INDEX, {300, 300, 300});
        double lo[5], hi[5]; digitLimits(DIGIT_INDEX, lo, hi);
        bool inside = p[DIGIT_INDEX].spread >= lo[0] - 1e-9 && p[DIGIT_INDEX].spread <= hi[0] + 1e-9;
        for (int k = 0; k < 3; k++) inside &= p[DIGIT_INDEX].bend[k] >= lo[k + 1] - 1e-9 && p[DIGIT_INDEX].bend[k] <= hi[k + 1] + 1e-9;
        CHECK(inside && p[DIGIT_INDEX].oppose == 0, "joints stay within their limits; only the thumb swings across the palm");
        DigitPose q[DIGIT_COUNT]; for (int d = 0; d < DIGIT_COUNT; d++) q[d] = dg[d];
        HV tip = digitTip(q, DIGIT_MIDDLE);
        double before = q[DIGIT_MIDDLE].bend[0];
        reachDigit(q, DIGIT_MIDDLE, tip);
        CHECK(std::fabs(q[DIGIT_MIDDLE].bend[0] - before) < 1e-9, "reaching where it already is moves nothing");
        q[DIGIT_THUMB].oppose = 45; reachDigit(q, DIGIT_MIDDLE, {tip.x - 10, tip.y + 15, tip.z});
        CHECK(dist(digitTip(q, DIGIT_MIDDLE), {tip.x - 10, tip.y + 15, tip.z}) < 1, "a fingertip goes where it's dragged");
    }
    {   // the swing across the palm saves; older hands load with none
        Design d = loadPreset("blowback");
        applyHandPreset(d.pose.firing, "firing", "grip");
        d.pose.firing.digits[DIGIT_THUMB].oppose = 37;
        Design back; designFromJson(designToJson(d), back);
        CHECK(std::fabs(back.pose.firing.digits[DIGIT_THUMB].oppose - 37) < 1e-9, "the thumb's swing across the palm is saved");
        std::string js = designToJson(d);
        size_t at = js.find("37");
        CHECK(at != std::string::npos, "(written)");
    }
}

static void engravings() {
    std::printf("engravings\n");
    BodyDef b; b.id = "s"; b.name = "Slide"; b.pts = {{0, 0}, {100, 0}, {100, 30}, {0, 30}}; b.thick = 20; b.z = 0; fixShape(b);
    MarkDef line; line.pts = {{10, 10, 10}, {40, 12, 10}}; line.n = {{0, 0, 1}, {0, 0, 1}};
    MarkDef text; text.pts = {{70, 15, 10}}; text.n = {{0, 0, 1}}; text.text = "CAL. 9MM"; text.size = 4; text.right = textRightFor({0, 0, 1}, 0);
    b.marks = {line, text}; followMarks(b);
    double w = 0;
    auto st = strokeText("CAL. 9MM", 4, &w);
    CHECK(st.size() == 8 && w > 20 && w < 50, "text is spelt out in strokes, about as wide as it should be");
    CHECK(std::fabs(text.right.x - 1) < 1e-9 && std::fabs(textRightFor({0, 0, -1}, 0).x + 1) < 1e-9, "text reads left to right on the near side, and on the far side seen from there");
    Design d; d.bodies = {b};
    Design back;
    CHECK(designFromJson(designToJson(d), back) && back.bodies[0].marks.size() == 2 && back.bodies[0].marks[1].text == "CAL. 9MM" &&
          std::fabs(back.bodies[0].marks[0].pts[1].x - 40) < 1e-9, "engravings are saved");
    BodyDef m = b;
    for (auto& p : m.pts) { p.x += 25; p.y -= 5; }
    followMarks(m);
    CHECK(std::fabs(m.marks[0].pts[0].x - 35) < 1e-9 && std::fabs(m.marks[0].pts[0].y - 5) < 1e-9, "moving the part takes its engravings along");
    BodyDef f = b; flipBody(f, true); followMarks(f);
    double cx = 50;   // flipped about its middle: a mark 40 mm in from the left is now 40 mm in from the right
    CHECK(std::fabs(f.marks[0].pts[0].x - (2 * cx - 10)) < 1e-6, "flipping the part flips its engravings");
    BodyDef r = b; r.pts[2].x = 140; followMarks(r);
    CHECK(std::fabs(r.marks[0].pts[0].x - 10) < 1e-9, "reshaping the outline leaves engravings where they are");
    BodyDef t2 = b; t2.thick = 30; followMarks(t2);
    CHECK(std::fabs(t2.marks[0].pts[0].z - 15) < 1e-9, "made thicker, its near face moves out and the engravings stay on it");
    BodyDef c = b; c.mirrorKind = "depth";
    CHECK(mirrorImage(c).marks.empty(), "a copy on the other side of the gun starts without engravings");
}

static void poseAndGunMoves() {
    std::printf("poseAndGunMoves\n");
    Design d = loadPreset("boltaction");
    // the shoulder pocket: kept with the gun, and older blueprints keep the old place
    d.pose.hold[HOLD_AIM] = holdOf(d, HOLD_AIM); d.pose.hold[HOLD_AIM].set = true;
    d.pose.hold[HOLD_AIM].pocket[0] = -70; d.pose.hold[HOLD_AIM].pocket[1] = -150;
    Design back; designFromJson(designToJson(d), back);
    CHECK(std::fabs(back.pose.hold[HOLD_AIM].pocket[0] + 70) < 1e-9 && std::fabs(back.pose.hold[HOLD_AIM].pocket[1] + 150) < 1e-9, "a moved shoulder pocket is saved");
    BodyHold def;
    CHECK(def.pocket[0] == -90 && def.pocket[1] == -120 && def.pocket[2] == 25, "an unmoved pocket is where it always was");
    // the gun moved by a move's keys: eased in from the hold and back to it
    Animation a;
    AnimKey k; k.t = 1.0; k.firing = d.pose.firing; k.support = d.pose.support; k.gun[1] = 80; k.gun[4] = -40;
    a.keys = {k};
    AnimKey k2 = k; k2.t = 5.0; k2.gun[1] = 60;
    a.keys.push_back(k2);
    CHECK(animLength(a) > 5.0, "an animation can run past 2 seconds");
    AnimHands h0 = animAt(d, a, 0), h1 = animAt(d, a, 1.0), hh = animAt(d, a, 0.5), he = animAt(d, a, animLength(a));
    CHECK(!gunMoved(h0.gun) && !gunMoved(he.gun), "it starts and ends in the hold");
    CHECK(std::fabs(h1.gun[1] - 80) < 1e-6 && hh.gun[1] > 5 && hh.gun[1] < 80, "it passes through the key, on its way between");
    {   // the look-it-over move: the gun brought up and turned, back in the hold at the end
        Animation ins = moves::make(d, moves::read(d), "inspect");
        bool turned = false;
        for (auto& q : ins.keys) turned |= std::fabs(q.gun[4]) > 20;
        CHECK(!ins.keys.empty() && gunMoved(ins.keys[0].gun) && turned && !gunMoved(ins.keys.back().gun), "every gun is looked over: brought up, turned, and back");
    }
}
// a free piston beside a rifle bore, pushed by a gas port: what it gets from one shot
static double gasShot(const char* cart, double barrel, double at, double port, double pdia, double stroke, double mass) {
    Design d = loadPreset("blank");
    d.bodies.clear(); d.joints.clear();
    d.fcgRequired = false;   // (gas measurements, not fire control)
    auto rect = [](std::string id, double x0, double y0, double x1, double y1, bool fixed, double m) {
        BodyDef b; b.id = id; b.name = id; b.pts = {{x0, y0}, {x1, y0}, {x1, y1}, {x0, y1}}; b.fixed = fixed; b.mass = m; b.thick = 10; b.layer = "ABC"; fixShape(b); return b; };
    d.bodies.push_back(rect("barrel", 0, -6, barrel, 6, true, 0));
    d.bodies.push_back(rect("brk", -30, -6, 0, 6, true, 0));
    d.bodies.push_back(rect("car", 100, 20, 160, 32, false, mass));
    JointDef t; t.type = "track"; t.a = "car"; t.b = "world"; t.p = {130, 26}; t.path = {{130, 26}, {-300, 26}}; t.lockRot = true; d.joints.push_back(t);
    BreechDef& br = d.breech; br.on = true; br.breech = "brk"; br.chamber = "barrel"; br.hasFace = true; br.face = {0, 0}; br.hasMuzzle = true; br.muzzle = {barrel, 0};
    for (auto& c : cartridgePresets()) if (c.name == cart) br.cart = c;
    br.cartImpulse = true; applyCartridge(br); br.loaded = true; br.feedMode = "single"; br.ignition = "button"; br.cockAt = 0;
    GasPortDef g; g.at = at; g.portDia = port; g.piston = "car"; g.pistonDia = pdia; g.stroke = stroke; br.gas.push_back(g);
    auto S = sim::build(d);
    sim::run(*S, 0.05);
    S->pressed = true; S->trigger = true;
    sim::run(*S, 0.02);
    return S->gas.empty() ? 0 : S->gas[0].impulse;
}
static void gasAndOpenBolt() {
    std::printf("gasAndOpenBolt\n");
    // gas: an AR-15-like setup gives its 300 g carrier what a real one gets (about 1.6 N s, 5 to 6 m/s)
    double ar = gasShot("5.56x45mm", 508, 330, 2.4, 12.7, 3.5, 300);
    std::printf("  (AR-15-like carrier: %.2f N s)\n", ar);
    CHECK(ar > 1.3 && ar < 2.1, "a rifle's gas port pushes its carrier about as hard as a real one");
    CHECK(gasShot("5.56x45mm", 508, 330, 1.5, 12.7, 3.5, 300) < ar && gasShot("5.56x45mm", 508, 330, 3.5, 12.7, 3.5, 300) > ar, "a bigger port pushes harder");
    CHECK(gasShot("5.56x45mm", 508, 180, 2.4, 12.7, 3.5, 300) > ar && gasShot("5.56x45mm", 508, 480, 2.4, 12.7, 3.5, 300) < ar, "nearer the chamber pushes harder, nearer the muzzle softer");
    CHECK(gasShot("5.56x45mm", 508, 330, 2.4, 12.7, 1.5, 300) < ar, "a shorter stroke vents sooner");
    CHECK(gasShot("5.56x45mm", 508, 600, 2.4, 12.7, 3.5, 300) == 0, "a port past the muzzle gets nothing");
    // saved with the gun; older blueprints have none
    {
        Design d = loadPreset("pump");
        CHECK(d.breech.gas.empty() && !d.breech.openBolt, "older guns have no gas ports and a closed bolt");
        GasPortDef g; g.at = 150; g.portDia = 3; g.piston = "bar"; g.pistonDia = 14; g.stroke = 20; g.dir = 5;
        d.breech.gas.push_back(g); d.breech.openBolt = true;
        Design back; designFromJson(designToJson(d), back);
        CHECK(back.breech.openBolt && back.breech.gas.size() == 1 && back.breech.gas[0].piston == "bar" && back.breech.gas[0].pistonDia == 14 && back.breech.gas[0].dir == 5, "gas ports and the open bolt are saved");
    }
    // open bolt: the long-recoil gun made to fire from an open bolt
    for (const char* mode : {"semi", "auto"}) {
        Design d = loadPreset("longrecoil");
        d.breech.openBolt = true; d.breech.fireMode = mode;
        auto S = sim::build(d);
        sim::run(*S, 0.2);
        CHECK(S->searHeld && !S->chambered && sim::breechGap(*S) > 20, "an open bolt starts held back, the chamber empty");
        S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
        // every shot with the bolt home against the breech face (not still running in, short of it)
        double worst = 0; int seen = S->shots;
        for (int k = 0; k < (std::string(mode) == "auto" ? 4500 : 800); k++) {
            sim::substep(*S);
            if (S->shots != seen) { worst = std::max(worst, sim::breechGap(*S)); seen = S->shots; }
        }
        std::printf("  (%s: %d shots, the bolt at most %.2f mm off the breech face when each fired)\n", mode, S->shots, worst);
        CHECK(S->shots > 0 && worst <= 0.15, "an open bolt fires only once it's home against the breech face");
        S->trigger = false; sim::setKey(*S, "fire", false);
        sim::run(*S, 0.2);
        if (std::string(mode) == "semi") CHECK(S->shots == 1 && S->searHeld, "semi: one shot per pull, then the sear holds the bolt open again");
        else CHECK(S->shots >= 3 && S->searHeld, "full-auto: it keeps firing while the trigger is held, and is caught when it's let go");
        sim::ReliabilityOptions o; o.rounds = 20;
        auto R = sim::runReliability(d, o);
        CHECK(R.fired == 20 && R.jams == 0, "it shoots 20 rounds without a stoppage");
    }
}
static void magazineShaping() {
    std::printf("magazineShaping\n");
    Design d = loadPreset("tilting");
    int mi = -1;
    for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].magazine) mi = i;
    CHECK(mi >= 0 && d.bodies[mi].gen.on, "the example's magazine is fitted to its cartridge");
    // a size of your own, kept with the gun
    double H0 = d.bodies[mi].gen.H;
    d.bodies[mi].gen.extraH = 12; d.bodies[mi].gen.extraW = 3;
    generateMagazine(d, mi);
    CHECK(std::fabs(d.bodies[mi].gen.H - H0 - 12) < 1e-6, "a fitted magazine can be made longer than it needs to be");
    Design back; designFromJson(designToJson(d), back);
    CHECK(back.bodies[mi].gen.extraH == 12 && back.bodies[mi].gen.extraW == 3, "its extra length and width are saved");
    // reshaped by hand: it keeps the shape, and its top round is presented where it was
    Design f = loadPreset("tilting");
    auto presented = [](const Design& dd) {
        auto S = sim::build(dd); sim::run(*S, 0.3);
        for (auto& r : S->bodies) if (r.isRound && r.rs == sim::RS::Presented) return V2{r.x * 1000, r.y * 1000};
        return V2{-1e9, -1e9};
    };
    V2 a = presented(f);
    freezeMagazine(f.bodies[mi], f.breech.cart);
    f.bodies[mi].pts[0].x -= 2;   // a corner moved by hand
    std::vector<V2> shaped = f.bodies[mi].pts;
    generateMagazine(f, mi);
    bool kept = f.bodies[mi].pts.size() == shaped.size();
    for (size_t k = 0; kept && k < shaped.size(); k++) kept = f.bodies[mi].pts[k].x == shaped[k].x && f.bodies[mi].pts[k].y == shaped[k].y;
    CHECK(kept, "a magazine reshaped by hand isn't refitted over what you did");
    V2 b = presented(f);
    CHECK(std::hypot(a.x - b.x, a.y - b.y) < 0.05, "its rounds keep their place (the top round is presented where it was)");
    designFromJson(designToJson(f), back);
    CHECK(back.bodies[mi].gen.byHand && back.bodies[mi].roundPath.size() >= 2, "the hand-made shape and the rounds' path are saved");
    CHECK(autoRoundPath(loadPreset("tilting").bodies[mi], f.breech.cart).size() >= 2, "an automatic layout has a feed spot and a direction to drag");
}
// Career mode: rating a gun, building copies, the online store, reviews, contracts, saving
// (0.8.47) money before your first gun: ammunition, accessories, cleaning jobs; the counter's progress kept; paperwork help
// the built-in home garage street: loads, has the shop's things, and isn't too heavy for walking and path-finding
static void garageStreet() {
    using namespace gmap;
    Map m = propertyShell("garage");
    int stations = 0; for (auto& e : m.ents) stations += e.type == "station_bench" || e.type == "shop_counter" || e.type == "shop_computer" || e.type == "shop_door";
    CHECK(m.brushes.size() > 500 && stations == 4 && m.build.on() && m.roofY > 2.5, "the garage street: hundreds of blocks, the shop's four things, a build area and ceiling");
    auto t0 = std::chrono::steady_clock::now();
    nav::Grid g = nav::build(m, nav::Agent{});
    double navMs = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
    t0 = std::chrono::steady_clock::now();
    int hits = 0;
    for (int i = 0; i < 2000; i++) { Hit h = sweepBox(m, {4.0 + 0.001 * i, 0.9, -8.5}, {12.0, 0.9, -8.5}, {0.3, 0.9, 0.3}); hits += h.brush >= 0; }
    double sweepUs = std::chrono::duration<double, std::micro>(std::chrono::steady_clock::now() - t0).count() / 2000;
    std::printf("  garage street: %zu blocks, path-finding grid %.0f ms, a walking step %.1f us\n", m.brushes.size(), navMs, sweepUs);
    CHECK(navMs < 4000 && sweepUs < 500, "the street is quick enough to walk and plan routes on");
}
static std::string TextLineD(const char* f, double v) { char b[64]; std::snprintf(b, sizeof b, f, v); return b; }
static void heatTests() {
    std::printf("heatTests\n");
    {   // a gun's barrel: warms with each shot, cools slowly; too hot, it stops; hotter, it's ruined
        Design d = loadPreset("blowback");
        heat::Barrel hb2 = heat::barrel(d);
        auto S = sim::build(d); sim::run(*S, 0.3);
        auto pull = [](sim::Sim& T) { sim::setKey(T, "fire", true); T.pressed = T.trigger = true; sim::run(T, 0.08); sim::setKey(T, "fire", false); T.pressed = T.trigger = false; sim::run(T, 0.2); };
        pull(*S);
        CHECK(S->shots == 1 && S->barrelC > 20 + hb2.perShot * 0.8, "a shot warms the barrel");
        double warm = S->barrelC; sim::run(*S, 30);
        CHECK(S->barrelC < warm && S->barrelC > 20, "it cools slowly");
        S->barrelC = 690;
        int clicks = 0;
        for (int i = 0; i < 12 && S->heatMisfires == 0; i++) { int was = S->shots; sim::quickReload(*S); pull(*S); clicks += S->shots == was; }
        std::printf("  a barrel at 690 C: misfired after %d pull(s)\n", clicks + S->shots);
        CHECK(S->heatMisfires >= 1 && S->malfCount[(int)sim::Malf::Overheated] == S->heatMisfires && !S->barrelRuined, "past 500 C rounds misfire from the heat");
        S->barrelC = 770; sim::run(*S, 0.05);
        CHECK(S->barrelRuined, "past 750 C the barrel is ruined");
        S->barrelC = 20; sim::run(*S, 0.05);
        CHECK(S->barrelRuined, "and stays ruined when it cools");
        auto C = sim::build(d); sim::run(*C, 0.3); C->barrelC = 300; int m0 = 0;
        for (int i = 0; i < 6; i++) { sim::quickReload(*C); pull(*C); }
        m0 = C->heatMisfires;
        CHECK(m0 == 0 && !C->barrelRuined, "under 500 C it fires every time");
        Design f = d; f.bodies[f.bodyIndex(f.breech.chamber)].heatSink = true;
        CHECK(heat::barrel(f).cool > hb2.cool, "a heat sink on the barrel cools it faster");
        {   // a block of fins welded to the barrel: it soaks up heat (each shot warms it less) and sheds more
            Design w = d;
            int ci = w.bodyIndex(w.breech.chamber);
            BodyDef fin; fin.id = "fin"; fin.name = "Fins"; fin.material = "aluminum"; fin.heatSink = true; fin.thick = 12; fin.z = 0;
            double x0 = 1e9, y0 = 1e9; for (auto& p : w.bodies[ci].pts) { x0 = std::min(x0, p.x); y0 = std::min(y0, p.y); }
            fin.pts = {{x0, y0 - 8}, {x0 + 30, y0 - 8}, {x0 + 30, y0}, {x0, y0}};
            w.bodies.push_back(fin);
            heat::Barrel loose = heat::barrel(w);
            weldParts(w, w.bodies[ci].id, "fin");
            heat::Barrel welded = heat::barrel(w);
            std::printf("  barrel %.3f kg: %.2f C a shot, sheds %.4f/s; loose fins the same; welded fins: %.3f kg, %.2f C a shot, %.4f/s\n",
                        hb2.massKg, hb2.perShot, hb2.cool, welded.massKg, welded.perShot, welded.cool);
            CHECK(std::fabs(loose.perShot - hb2.perShot) < 1e-9, "fins not welded on do nothing for the barrel");
            CHECK(welded.massKg > hb2.massKg && welded.perShot < hb2.perShot && welded.cool > hb2.cool, "fins welded to the barrel take its heat and shed it");
        }
        Design t30 = d; sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(t30, o);
        CHECK(R.jams == 0, "thirty rounds through a pistol is nothing to its barrel: no overheating");
    }
}
static void tripodAndLooks() {
    std::printf("tripodAndLooks\n");
    Design d = loadPreset("blowback");
    double kg = 0, mm = 0;
    CHECK(!needsTripod(d, &kg, &mm) && kg > 0 && mm > 0, "a pistol doesn't need a tripod");
    Design h = d; int ci = h.bodyIndex(h.breech.chamber); h.bodies[ci].mass = 20000;
    CHECK(needsTripod(h, &kg, &mm) && kg > TRIPOD_KG, "a 20 kg gun needs one");
    Design l = loadPreset("boltaction");
    CHECK(!needsTripod(l), "a rifle of ordinary size and weight doesn't");
    bool job = false; for (auto& j : attachJobs()) job = job || j == "tripod";
    CHECK(job, "tripod is an attachment job");
    Design c = d; BodyDef& b = c.bodies[0];
    b.counter = true; b.cnt.show = "battery"; b.cnt.face = "top"; b.cnt.label = "CELL"; b.cnt.barCells = 7;
    b.glows = true; b.glowColor = 0xFF8800FF; b.glowLight = 0.6;
    Design back;
    CHECK(designFromJson(designToJson(c), back) && back.bodies[0].cnt == b.cnt && back.bodies[0].glows && back.bodies[0].glowColor == 0xFF8800FF
          && std::fabs(back.bodies[0].glowLight - 0.6) < 1e-9, "counter looks and glowing parts save and load");
    Design o; CHECK(designFromJson(designToJson(d), o) && !o.bodies[0].glows && o.bodies[0].cnt == BodyDef::CounterLook{}, "older guns keep plain counters and no glow");
}
// (0.9.30) rust and grime: saved, carried by mirrors, and rust makes parts grip; three new metals
static void wearAndMetals() {
    std::printf("wearAndMetals\n");
    for (const char* m : {"copper", "bronze", "gunmetal"}) {
        const MaterialInfo& mi = materialOf(m);
        CHECK(std::string(mi.id) == m && mi.density > 8 && materialStrengthMPa(m) < 900 && heat::matHeat(m).cp < 400, (std::string(m) + " is a material with its own numbers").c_str());
    }
    CHECK(materialOf("bronze").friction < 1 && materialOf("copper").friction > 1, "bronze slides on steel, copper grabs a little");
    Design d = loadPreset("blowback");
    d.bodies[0].wear = 0.65;
    Design back;
    CHECK(designFromJson(designToJson(d), back) && std::fabs(back.bodies[0].wear - 0.65) < 1e-9 && back.bodies[1].wear == 0, "rust and grime save and load");
    CHECK(designToJson(loadPreset("blowback")).find("\"wear\"") == std::string::npos, "clean parts save nothing new");
    {   // a live mirror carries it to the other side
        Design m = loadPreset("blowback");
        int r = m.bodyIndex("grip_r"), l = m.bodyIndex("grip_l");
        m.bodies[r].mirror = m.bodies[l].mirror = "gm"; m.bodies[r].mirrorKind = m.bodies[l].mirrorKind = "depth";
        m.bodies[r].wear = 0.4;
        syncMirrors(m, nullptr, r);
        CHECK(std::fabs(m.bodies[l].wear - 0.4) < 1e-9, "a mirrored part is just as worn");
    }
    BodyDef st; st.wear = 1; BodyDef wd = st; wd.material = "wood"; BodyDef cl;
    CHECK(wearFriction(cl) == 1 && wearFriction(st) > 1.5 && wearFriction(wd) < wearFriction(st), "rusty steel grips harder; worn wood a little; clean nothing");
    CHECK(wearKind("") == 0 && wearKind("gunmetal") == 1 && wearKind("alloy") == 2 && wearKind("wood") == 3 && wearKind("polymer") == 4, "each material wears its own way");
    for (const char* g : {"blowback", "tilting", "boltaction"}) {   // measured: what a fully rusted gun does
        sim::ReliabilityOptions o; o.rounds = 20;
        auto clean = sim::runReliability(loadPreset(g), o);
        Design r = loadPreset(g); for (auto& q : r.bodies) q.wear = 1;
        auto rusty = sim::runReliability(r, o);
        std::printf("  %s: clean %d fired %d jams, rusted %d fired %d jams\n", g, clean.fired, clean.jams, rusty.fired, rusty.jams);
    }
}
static void energyGone() {   // (the owner's, 0.10.34) energy weapons are gone from the game: older blueprints still open
    std::printf("energyGone\n");
    const char* old = R"({"name":"Old blaster","bodies":[{"id":"receiver","pts":[[0,0],[120,0],[120,30],[0,30]],"thick":20,"fixed":true},
        {"id":"coil","pts":[[20,-10],[40,-10],[40,0],[20,0]],"thick":10,"magnet":true,"material":"superconductor"}],"joints":[],
        "energy":{"kind":"rail","shots":12,"rate":1,"auto":false,"damage":0,"speed":1500,"battery":"","slugGrams":10,"shotKJ":40,"batteryKJ":600}})";
    Design d;
    CHECK(designFromJson(old, d) && d.bodies.size() == 2 && d.name == "Old blaster", "an old energy weapon's blueprint still opens, its parts as they were");
    std::string again = designToJson(d);
    CHECK(again.find("\"energy\"") == std::string::npos && again.find("\"magnet\"") == std::string::npos, "and saves without its energy settings");
    auto S = sim::build(d); sim::run(*S, 0.2);
    CHECK(S->shots == 0, "it has nothing to fire");
    CHECK(std::string(materialOf("superconductor").id) == "steel" && std::string(materialOf("graphene").id) == "steel", "the sci-fi materials are gone (read as steel)");
    for (const char* m : {"titanium", "tungsten", "ceramic", "carbon"}) CHECK(std::string(materialOf(m).id) == m, (std::string(m) + " is still a material for any gun").c_str());
}
static void neonGone() {   // (the owner's) the Neon city career is gone
    std::printf("neonGone\n");
    using namespace career;
    Career c = newCareer(777);
    CHECK(!c.contracts.empty(), "a new career is the gunsmith's: contracts on day one");
    CHECK(retiredCareer("{\"gunsmithCareer\":1,\"kind\":\"neon\",\"day\":4}") && !retiredCareer(careerToJson(c)) && !retiredCareer("not json"),
          "an old Neon city save is told apart (left on disk, not offered); a gunsmith's isn't");
    Career old;
    CHECK(careerFromJson("{\"gunsmithCareer\":1,\"kind\":\"neon\",\"day\":4,\"strangerServed\":true}", old) && old.day == 4, "its file still reads without trouble");
}
static void walkingFeel() {   // (0.10.43) the head's bob and sway, footfalls, landings, stair glides, the footstep sounds
    gmap::Map m;
    m.brushes.push_back(gmap::makeBox({-50, -0.2, -5}, {50, 0, 5}, gmap::materialIndex("concrete")));
    m.brushes.push_back(gmap::makeBox({20, 0, -5}, {50, 0.3, 5}, gmap::materialIndex("wood_planks")));    // a step up at x 20
    gmap::Player p; p.feet = {0, 0.05, 0}; p.yaw = 0;
    gmap::WalkFeel w;
    gmap::PlayerInput in; in.forward = 1;
    const double dt = 1.0 / 60;
    for (int i = 0; i < 30; i++) { gmap::playerStep(p, m, in, dt); gmap::walkFeelStep(w, p, dt); }   // (up to speed)
    double x0 = p.feet.x, lo = 1, hi = -1, sideLo = 1, sideHi = -1; int steps = 0;
    for (int i = 0; i < 180; i++) {
        gmap::playerStep(p, m, in, dt);
        gmap::WalkFx fx = gmap::walkFeelStep(w, p, dt);
        if (p.feet.x > 18) break;
        lo = std::min(lo, fx.off.y); hi = std::max(hi, fx.off.y);
        sideLo = std::min(sideLo, fx.off.z); sideHi = std::max(sideHi, fx.off.z);
        steps += fx.step != 0;
    }
    double walked = p.feet.x - x0;
    std::printf("  walking %.1f m: %d footfalls (%.2f m a step), head %.1f mm up and down, %.1f mm side to side\n", walked, steps, walked / std::max(1, steps), (hi - lo) * 1000, (sideHi - sideLo) * 1000);
    CHECK(steps > 0 && walked / steps > 0.8 && walked / steps < 1.5, "a footfall about every metre at walking pace");
    CHECK(hi - lo > 0.015 && hi - lo < 0.04, "the head bobs a couple of centimetres");
    CHECK(sideHi - sideLo > 0.01 && sideHi - sideLo < 0.05, "and sways over each foot");
    CHECK(gmap::footSurface(m, p.feet) == 0, "concrete underfoot sounds hard");
    // the step up at x 20: the view glides up instead of jumping
    double before = p.feet.y, jump = 0, eyePrev = p.feet.y + p.eye;
    for (int i = 0; i < 400 && p.feet.x < 22; i++) {
        gmap::playerStep(p, m, in, dt);
        gmap::WalkFx fx = gmap::walkFeelStep(w, p, dt);
        double eye = p.feet.y + p.eye + fx.off.y;
        jump = std::max(jump, eye - eyePrev);
        eyePrev = eye;
    }
    std::printf("  a 30 cm step: the feet went up %.0f mm (at x %.2f), the view at most %.0f mm in a frame\n", (p.feet.y - before) * 1000, p.feet.x, jump * 1000);
    CHECK(p.feet.y - before > 0.25 && jump < 0.1, "stepping up a stair glides the view up");
    CHECK(gmap::footSurface(m, p.feet) == 1, "the boards sound like wood");
    // standing still: only breathing
    in.forward = 0;
    double still = 0;
    for (int i = 0; i < 240; i++) { gmap::playerStep(p, m, in, dt); gmap::WalkFx fx = gmap::walkFeelStep(w, p, dt); if (i > 120) still = std::max(still, std::fabs(fx.off.y - w.stepY)); }
    CHECK(still < 0.006, "standing still the head only breathes");
    // a drop off a ledge: a landing, and a dip that springs back
    gmap::Map drop;
    drop.brushes.push_back(gmap::makeBox({-5, -0.2, -5}, {5, 0, 5}, gmap::materialIndex("gravel")));
    gmap::Player q; q.feet = {0, 2.0, 0}; q.vel = {0, 0, 0};
    gmap::WalkFeel wq; gmap::PlayerInput none;
    double landed = 0, dip = 0, back = 1;
    for (int i = 0; i < 180; i++) {
        gmap::playerStep(q, drop, none, dt);
        gmap::WalkFx fx = gmap::walkFeelStep(wq, q, dt);
        landed = std::max(landed, fx.landed);
        dip = std::min(dip, fx.off.y);
        if (i == 179) back = fx.off.y;
    }
    std::printf("  a 2 m drop: landing %.2f, the head dipped %.0f mm, %.1f mm off after 3 s\n", landed, -dip * 1000, back * 1000);
    CHECK(landed > 0.3 && dip < -0.04 && dip > -0.3 && std::fabs(back) < 0.006, "landing dips the view and it springs back");
    CHECK(gmap::footSurface(drop, q.feet) == 4, "gravel underfoot");
    gmap::WalkFeel wz; gmap::WalkFx z = gmap::walkFeelStep(wz, p, dt, 0);
    CHECK(gmap::len(z.off) == 0 && z.roll == 0 && z.fovAdd == 0, "head bob off: nothing moves");
    // the sounds: something there, no clicks at the ends, each surface different
    std::vector<float> first;
    bool ok = true, differ = true;
    for (int k = 0; k < 6; k++) for (int v = 0; v < 4; v++) {
        auto y = synthFootstep(k, v, 48000);
        float pk = 0; for (float f : y) { if (!std::isfinite(f)) ok = false; pk = std::max(pk, std::fabs(f)); }
        if (y.empty() || pk < 0.3f || std::fabs(y.back()) > 0.01f) ok = false;
        if (v == 0) { if (k > 0 && y.size() == first.size() && std::equal(y.begin(), y.end(), first.begin())) differ = false; if (k == 0) first = y; }
    }
    CHECK(ok && differ, "24 footstep sounds, clean, each surface its own");
}
static void thingPlacement() {   // (0.10.43) workstations and displays: the space they take, walls, each other, walking into them
    gmap::Map m;
    m.brushes.push_back(gmap::makeBox({-5, -0.2, -5}, {5, 0, 5}, 0));     // a floor
    m.brushes.push_back(gmap::makeBox({-5, 0, 2}, {5, 3, 2.2}, 0));       // a wall along z = 2
    gmap::ThingBox b;
    CHECK(gmap::thingBox("station_bench", b) && b.solid && gmap::thingBox("decor_poster", b) && b.wall && !b.solid, "every kind of thing has its space");
    // a bench clicked right at the wall, centred on it: standing in it
    CHECK(!gmap::thingBoxFree(m, "station_bench", {0, 0, 2.0}, 90), "a bench centred on a wall stands in it");
    // its back against the wall: facing out (-z, yaw 270), its back 0.375 from its middle
    CHECK(gmap::thingBoxFree(m, "station_bench", {0, 0, 2.0 - 0.38}, 270), "with its back to the wall it fits");
    gmap::Entity counter; counter.type = "shop_counter"; counter.pos = {0, 0, 0}; counter.yaw = 0; m.ents.push_back(counter);
    CHECK(!gmap::thingBoxFree(m, "display_case", {0.2, 0, 0.5}, 0), "a display on top of the counter doesn't fit");
    CHECK(gmap::thingBoxFree(m, "display_case", {0, 0, -2.5}, 0), "beside it, it does");
    CHECK(gmap::thingBoxFree(m, "shop_counter", {0, 0, 0}, 0, 0), "a thing doesn't count against itself");
    // walking into the counter: pushed out the nearest side, not into the wall
    gmap::V3 feet{0.1, 0, 0.3};
    bool pushed = gmap::pushOutOfThings(m, feet, 0.24, 1.7);
    std::printf("  walked into the counter at 0.1, 0.3: put at %.2f, %.2f\n", feet.x, feet.z);
    CHECK(pushed && std::fabs(feet.x) >= 0.31 + 0.24 - 1e-6, "you can't walk through a counter");
    gmap::V3 clear{3, 0, 0};
    CHECK(!gmap::pushOutOfThings(m, clear, 0.24, 1.7), "away from it nothing happens");
}
static void gunDisplays() {
    std::printf("gunDisplays\n");
    using namespace gmap;
    Map m;
    m.store.x0 = -10; m.store.x1 = 10; m.store.z0 = -10; m.store.z1 = 10;
    Entity old; old.type = "display_case"; old.ref = "Old gun";   // (a display from before: one gun by its plain name)
    auto g = displayGuns(old);
    CHECK(g.size() == 1 && g[0] == "Old gun", "an older one-gun display still shows its gun");
    Entity rack; rack.type = "display_tallrack";
    setDisplayGun(rack, 2, "Rifle A"); setDisplayGun(rack, 5, "Rifle B");
    g = displayGuns(rack);
    CHECK(g.size() == 6 && g[2] == "Rifle A" && g[5] == "Rifle B" && g[0].empty() && displayGunCount(rack) == 2, "a tall rack holds six, each place its own gun");
    setDisplayGun(rack, 5, "");
    CHECK(rack.ref == "||Rifle A", "an emptied place is dropped from the end");
    Entity ped; ped.type = "display_pedestal"; ped.ref = "Pride"; ped.playing = false;
    m.ents = {old, rack, ped};
    Map back;
    CHECK(mapFromJson(mapToJson(m), back) && back.ents.size() == 3 && displayGuns(back.ents[1])[2] == "Rifle A" && !back.ents[2].playing && back.ents[0].ref == "Old gun",
          "displays, their guns and a still showpiece save and load");
    double withPed = storeRating(m);
    m.ents.pop_back();
    double without = storeRating(m);
    std::printf("  store rating %.2f with the showpiece, %.2f without\n", withPed, without);
    CHECK(withPed > without, "a showpiece raises the store's rating");
    CHECK(displaySlots("display_shortrack") == 4 && displaySlots("display_cabinet") == 3 && isDisplay("display_cabinet") && displaySlots("display_stand") == 0,
          "every kind of display holds its number of guns");
}
// (0.10.38, the owner's: "a minigame for cleaning guns: sanding wood, de-rusting with a sand blaster, bluing or refinishing,
// and just wiping with a cloth")
static double cleanRun(clean::Work& w, double err, double rounds = 1) {
    for (int r = 0; r < (int)std::ceil(rounds); r++) {
        double T = clean::botTime(w) * (rounds - r < 1 ? rounds - r : 1), t = 0;
        while (t < T) { V2 at; bool held, f; clean::botAt(w, t, err, at, held, f); if (f) clean::fold(w); clean::tick(w, 1 / 60.0, at, held); t += 1 / 60.0; }
    }
    return clean::score(w);
}
static void careerCleaning() {
    std::printf("careerCleaning\n");
    for (const char* kind : {"lever-action rifle", "service revolver", "grandad's shotgun", "old pistol"}) {
        clean::Condition c; c.grime = 0.8; c.rust = 0.8; c.worn = 0.8; c.seed = 11;
        for (const char* st : {"sand", "blast", "refinish", "wipe"}) {
            clean::Condition cc = c;
            if (std::string(st) == "refinish" || std::string(st) == "wipe") cc.blasted = cc.sanded = true;
            if (std::string(st) == "wipe") cc.refinished = true;
            clean::Work idle = clean::start(st, kind, cc), good = idle, rough = idle;
            double s0 = clean::score(idle), sGood = cleanRun(good, 0), sRough = cleanRun(rough, 0.5);
            std::printf("  %-18s %-9s as it came %.2f, careful %.2f, sloppy %.2f (%.0f s, limit %.0f)\n", kind, st, s0, sGood, sRough, clean::botTime(good), good.limit);
            char msg[200];
            std::snprintf(msg, sizeof msg, "%s, %s: untouched it's poor, done carefully it's good, sloppily worse, in the time", kind, st);
            CHECK(s0 < 0.4 && sGood >= 0.85 && sRough < sGood && clean::botTime(good) < good.limit, msg);
        }
    }
    {   // overdoing it is punished
        clean::Condition c; c.rust = 0.8; c.worn = 0.8; c.seed = 11;
        clean::Work b = clean::start("blast", "deer rifle", c), s = clean::start("sand", "deer rifle", c);
        double b1 = cleanRun(b, 0), b3 = cleanRun(b, 0, 2);
        double s1 = cleanRun(s, 0), s4 = cleanRun(s, 0, 3);
        std::printf("  blasting once %.2f, three times %.2f (pitted); sanding once %.2f, four times %.2f (dips)\n", b1, b3, s1, s4);
        CHECK(b3 < b1 - 0.2 && s4 < s1 - 0.2, "blasting bare metal pits it, sanding on past the finish dips the wood");
        clean::Condition cc; cc.blasted = cc.sanded = true; cc.seed = 11;
        clean::Work r = clean::start("refinish", "deer rifle", cc);
        double r1 = cleanRun(r, 0), r2 = cleanRun(r, 0, 1);
        std::printf("  bluing once %.2f, twice over %.2f (blotchy)\n", r1, r2);
        CHECK(r2 < r1 - 0.3, "too much bluing goes blotchy");
        clean::Work w = clean::start("wipe", "deer rifle", cc);
        double t = 0;   // a cloth never folded smears
        while (t < clean::botTime(w)) { V2 at; bool held, f; clean::botAt(w, t, 0, at, held, f); clean::tick(w, 1 / 60.0, at, held); t += 1 / 60.0; }
        clean::Work w2 = clean::start("wipe", "deer rifle", cc);
        double folded = cleanRun(w2, 0);
        std::printf("  wiping without folding the cloth %.2f, folding it %.2f\n", clean::score(w), folded);
        CHECK(clean::score(w) < folded - 0.05, "a dirty cloth smears: folding it to a clean side matters");
    }
    // the career: what a job needs, the steps in order, paid when the last is done
    career::Career c = career::newCareer(5);
    career::Job jb; jb.id = 77; jb.who = "A customer"; jb.what = "deer rifle"; jb.hours = 2; jb.pay = 100;
    career::Job same = jb;
    career::cleanSetup(jb, "It's been sitting in the closet for years.");
    career::cleanSetup(same, "It's been sitting in the closet for years.");
    std::string needs; for (auto& n : jb.needs) needs += n + " ";
    std::printf("  job 77's deer rifle needs: %s(grime %.2f rust %.2f worn %.2f)\n", needs.c_str(), jb.grime, jb.rust, jb.worn);
    bool refin = std::find(jb.needs.begin(), jb.needs.end(), "refinish") != jb.needs.end();
    bool strip = std::find(jb.needs.begin(), jb.needs.end(), "sand") != jb.needs.end() || std::find(jb.needs.begin(), jb.needs.end(), "blast") != jb.needs.end();
    CHECK(same.needs == jb.needs && jb.needs.back() == "wipe" && refin == strip, "a job's needs are the same every time, the wipe-down last, refinishing after stripping");
    int many = 0, blasts = 0;
    for (int id = 1; id <= 200; id++) { career::Job j; j.id = id; j.what = "bolt rifle"; career::cleanSetup(j, ""); many += j.needs.size() > 1; blasts += std::find(j.needs.begin(), j.needs.end(), "blast") != j.needs.end(); }
    std::printf("  200 jobs: %d need more than a wipe, %d need blasting\n", many, blasts);
    CHECK(many > 60 && many < 190 && blasts > 30, "some guns only need a wipe, many need more");
    // a job that needs everything, done by hand
    jb.needs = {"sand", "blast", "refinish", "wipe"};
    c.jobs.push_back(jb);
    std::string st;
    CHECK(career::jobNeeding(c, "station_clean", &st) == 0 && st == "sand", "the cleaning bench: sand first");
    CHECK(!career::cleanPending(c.jobs[0], "refinish") && !career::cleanPending(c.jobs[0], "wipe"), "no refinishing before stripping, no wipe-down before the rest");
    double m0 = c.money, r0 = c.reputation;
    career::doCleanStep(c, 0, "sand", 0.95);
    CHECK(career::jobNeeding(c, "station_clean", &st) == -1 && career::jobNeeding(c, "station_blast", &st) == 0 && st == "blast", "then the blast cabinet");
    career::doCleanStep(c, 0, "blast", 0.92);
    CHECK(career::jobNeeding(c, "station_clean", &st) == 0 && st == "refinish", "then bluing and oiling");
    std::string j1 = career::careerToJson(c);
    career::Career back; careerFromJson(j1, back);
    CHECK(back.jobs.size() == 1 && back.jobs[0].needs == c.jobs[0].needs && back.jobs[0].did == c.jobs[0].did && back.jobs[0].scores.size() == 2, "saved and loaded with what's been done");
    career::doCleanStep(c, 0, "refinish", 0.9);
    std::string said = career::doCleanStep(c, 0, "wipe", 0.93);
    std::printf("  %s (money %+.0f, reputation %+.2f)\n", said.c_str(), c.money - m0, c.reputation - r0);
    CHECK(c.jobs.empty() && c.money - m0 > jb.pay && c.reputation > r0 + 0.5, "all done by hand, well: paid at once with a tip, reputation up");
    // done badly
    career::Job bad = jb; bad.id = 78; c.jobs.push_back(bad);
    m0 = c.money; r0 = c.reputation;
    for (const char* s2 : {"sand", "blast", "refinish", "wipe"}) career::doCleanStep(c, 0, s2, 0.2);
    std::printf("  done badly: money %+.0f, reputation %+.2f\n", c.money - m0, c.reputation - r0);
    CHECK(c.jobs.empty() && c.money - m0 < bad.pay && c.reputation < r0, "done badly: they haggle and you lose reputation");
    // half by hand, the rest by the day's hours
    career::Job half = jb; half.id = 79; c.jobs.push_back(half);
    career::doCleanStep(c, 0, "sand", 0.9);
    CHECK(c.jobs.size() == 1 && c.jobs[0].done > 0 && c.jobs[0].done < c.jobs[0].hours, "a step done by hand does its share of the hours");
    // an older job (no needs): no minigame, paid at the end of the day as before
    career::Career o = career::newCareer(5);
    career::Job old; old.id = 5; old.who = "Someone"; old.what = "bird gun"; old.hours = 1; old.pay = 60;
    o.jobs.push_back(old);
    CHECK(career::jobNeeding(o, "station_clean") < 0 && career::jobNeeding(o, "station_blast") < 0, "an older job has nothing to do by hand");
    std::string oj = career::careerToJson(o);
    auto oo = nlohmann::json::parse(oj);
    CHECK(oo["jobs"].size() == 1 && !oo["jobs"][0].contains("needs") && !oo["jobs"][0].contains("did"), "an older job saves as it did");
}

static void careerManufacturing() {
    std::printf("careerManufacturing\n");
    Design d = loadPreset("blowback");
    career::GunSheet sh = career::sheetOf(d);
    std::string kinds;
    for (auto& n : sh.steps) kinds += n.kind + "(" + std::to_string(n.parts) + ") ";
    std::printf("  blowback's steps: %s\n", kinds.c_str());
    auto has = [&](const char* k) { for (auto& n : sh.steps) if (n.kind == k) return true; return false; };
    CHECK(has("mill") && has("heat") && !sh.steps.empty(), "a gun's steps come from its parts: milled parts, springs to harden");
    double stepHours = 0; for (auto& n : sh.steps) stepHours += n.hours;
    std::printf("  step hours %.2f of the build's %.2f\n", stepHours, sh.buildHours);
    CHECK(stepHours > 0 && stepHours <= sh.buildHours * 0.85 + 1e-6, "the steps share the copy's build hours");
    career::Career c = career::newCareer(7);
    sh.name = "Test gun"; sh.rated = true;
    c.sheets[sh.name] = sh;
    std::string why;
    CHECK(career::startBuild(c, sh.name, 3, &why), "three copies started");
    int bi = career::buildNeeding(c, "mill");
    CHECK(bi == 0, "the build needs milling");
    double m0 = c.money;
    auto r = career::doStep(c, bi, "mill", 0.05);
    CHECK(r.scrapped && c.money < m0 && career::stepPending(c, 0, "mill"), "a botched step is scrapped: material lost, still to do");
    int done = 0;
    for (auto& n : sh.steps) { r = career::doStep(c, 0, n.kind, 0.95); done += r.done; }
    CHECK(done == (int)sh.steps.size() && r.copyFinished && !r.flawed && c.stock["Test gun"] == 1 && c.builds[0].qty == 2,
          "every step done by hand, well: the copy is finished at once, clean");
    for (auto& n : sh.steps) r = career::doStep(c, 0, n.kind, 0.3);
    CHECK(r.copyFinished && c.stock["Test gun"] == 2, "done badly it's still finished (likelier flawed)");
    // a CNC mill bought and placed: it mills the last copy overnight
    c.money += 50000;
    CHECK(career::buyMachine(c, "cnc", &why) && c.machines["cnc"] == 1, "a CNC mill bought");
    c.stations["cnc"] = 1;
    CHECK(career::machinesWorking(c, "cnc") == 1, "...placed, it works");
    career::Career saved; career::careerFromJson(career::careerToJson(c), saved);
    CHECK(saved.machines["cnc"] == 1 && saved.sheets["Test gun"].steps.size() == sh.steps.size(), "machines and steps are saved");
    c.hoursPerDay = 0; c.staff.clear();   // (no hand work tonight: only the machine)
    career::endDay(c);
    CHECK(!c.builds.empty() && !career::stepPending(c, 0, "mill") && career::stepPending(c, 0, "heat"), "overnight the CNC milled the copy on the bench; the rest is still to do");
    for (auto& n : sh.steps) if (n.kind != "mill") r = career::doStep(c, 0, n.kind, 0.9);
    CHECK(r.copyFinished && c.builds.empty() && c.stock["Test gun"] >= 3, "the rest by hand: the last copy finished");
}
// (0.10.42) airsoft customers at the counter: no form, no ID, no check; their own draws, so a career goes on as before
static void careerCustomers() {   // (0.10.43) how many come in: random, none up to a cap from the store's size, its rating and your name
    career::Career c = career::newCareer(21);
    career::Property& g = c.props.front();
    int cap0 = career::customerCap(c, g);
    career::Property big = g; big.kind = "warehouse"; big.rating = 5;
    career::Career famous = c; famous.reputation = 100;
    int capBig = career::customerCap(famous, big), capRated = 0;
    { career::Property r = g; r.rating = 5; capRated = career::customerCap(c, r); }
    std::printf("  most a day: new garage %d, five-star garage %d, famous five-star warehouse %d\n", cap0, capRated, capBig);
    CHECK(cap0 >= 2 && capRated > cap0 && capBig > capRated, "a bigger, better-rated store and a better name let more people in");
    std::map<int, int> seen;
    int over = 0;
    for (int d = 0; d < 300; d++) {
        career::endDay(c);
        int n = 0;
        for (auto& w : c.walkins) if (w.prop == g.id) n++;
        seen[n]++;
        if (n > career::customerCap(c, c.props.front())) over++;
        c.money = 1e6;   // (keep the lights on)
    }
    std::printf("  300 days:"); for (auto& [n, k] : seen) std::printf(" %d people %d days,", n, k); std::printf("\n");
    CHECK(over == 0, "never more than the cap");
    CHECK(seen.count(0) && seen.size() >= 3, "the number is random: some days nobody, some days a few");
}
static void careerAirsoft() {
    career::Career c = career::newCareer(7);
    int n = 0, days = 0, pistols = 0, rifles = 0;
    {   // (0.10.43) a random share of each day's customers
        career::Career t = career::newCareer(7);
        for (int d = 1; d <= 40; d++) {
            career::endDay(t);
            int k = 0;
            for (auto& w : t.walkins) if (w.want == "airsoft") { k++; pistols += w.hands == 1; rifles += w.hands == 2; }
            n += k; days += k > 0;
        }
    }
    std::printf("  airsoft customers in 40 days: %d (on %d days), %d after pistols, %d after rifles\n", n, days, pistols, rifles);
    CHECK(n >= 4 && n <= 45 && pistols > 0 && rifles > 0, "airsoft customers come in now and then, some after pistols and some after rifles");
    // an airsoft gun's sheet
    Design gas = loadPreset("airsoft:gas"), aeg = loadPreset("airsoft:electric");
    career::GunSheet sg = career::sheetOf(gas), se = career::sheetOf(aeg);
    sg.rated = se.rated = true; sg.jamRate = se.jamRate = 0; sg.posed = se.posed = true; sg.twoHands = false; se.twoHands = false;
    std::printf("  gas pistol: %s, %.2f J, %.0f m/s, worth $%.0f; electric %.2f J worth $%.0f\n", sg.caliber.c_str(), sg.energy, sg.velocity, sg.value(), se.energy, se.value());
    CHECK(sg.airsoft && se.airsoft && sg.airPower == "gas" && se.airPower == "electric", "an airsoft gun's sheet says so");
    CHECK(sg.energy > 0.4 && sg.energy < 1.2 && sg.value() > 60 && sg.value() < 450, "it's rated in BB joules and priced like an airsoft gun");
    career::GunSheet real = career::sheetOf(loadPreset("blowback")); real.rated = true; real.posed = true; real.twoHands = false;
    CHECK(!real.airsoft, "a real gun isn't airsoft");
    c.sheets["Gas pistol"] = sg; c.sheets["Real pistol"] = real; c.stock["Gas pistol"] = 2; c.stock["Real pistol"] = 1;
    career::Walkin w;
    w.id = c.nextId++; w.name = "Test Buyer"; w.want = "airsoft"; w.hands = 1; w.maxEnergy = 1.0; w.budget = 400; w.prop = 1;
    c.walkins.push_back(w);
    std::string why;
    CHECK(!career::sellToWalkin(c, w.id, "Real pistol", 300, &why), "an airsoft player won't take a real gun");
    double m0 = c.money;
    bool sold = career::sellToWalkin(c, w.id, "Gas pistol", 200, &why);
    std::printf("  sold %d (%s), money %+.0f\n", (int)sold, why.c_str(), c.money - m0);
    CHECK(sold && c.stock["Gas pistol"] == 1 && c.money - m0 == 200, "sold over the counter with no paperwork");
    career::Walkin hot = w; hot.id = c.nextId++; hot.maxEnergy = 0.3; hot.state = 0; c.walkins.push_back(hot);
    CHECK(!career::sellToWalkin(c, hot.id, "Gas pistol", 100, &why) && why.find("too hot") != std::string::npos, "a gun over their field's limit is turned down");
    career::Walkin real1; real1.id = c.nextId++; real1.want = "gun"; real1.checked = true; real1.result = "PROCEED"; real1.budget = 2000; real1.prop = 1;
    c.walkins.push_back(real1);
    CHECK(!career::sellToWalkin(c, real1.id, "Gas pistol", 100, &why), "someone after a real gun won't take an airsoft one");
    career::Contract k; k.minEnergy = 0;
    CHECK(!career::shortfalls(k, sg).empty(), "contracts want real guns");
    career::Career back; career::careerFromJson(career::careerToJson(c), back);
    bool kept = back.sheets.count("Gas pistol") && back.sheets["Gas pistol"].airsoft && back.sheets["Gas pistol"].airPower == "gas" && !back.sheets["Real pistol"].airsoft;
    CHECK(kept, "airsoft sheets are saved");
    // a whole day: the airsoft customers come in with the rest
    career::Career d = career::newCareer(11);
    int seen = 0;
    for (int i = 0; i < 6; i++) { career::endDay(d); for (auto& x : d.walkins) seen += x.want == "airsoft"; }
    CHECK(seen >= 2, "airsoft customers come into the shop over a few days");
}
static void careerEarlyIncome() {
    career::Career c = career::newCareer(5);
    career::Walkin* clean = nullptr; career::Walkin* ammo = nullptr; career::Walkin* gun = nullptr;
    for (auto& w : c.walkins) { if (w.want == "cleaning") clean = &w; if (w.want == "ammo") ammo = &w; if (w.want == "gun" && w.trouble.empty() && !gun) gun = &w; }
    CHECK(clean && ammo && gun, "day one: a gun to clean and an ammunition buyer besides the gun buyers");
    if (!clean || !ammo || !gun) return;
    double m0 = c.money; int a0 = c.ammo;
    std::string why;
    CHECK(career::sellSupplies(c, ammo->id, ammo->qty, &why) && c.ammo == a0 - std::min(a0, ammo->qty) && c.money > m0, "ammunition sold from stock, no paperwork");
    double pay = clean->jobPay; std::string who = clean->name;
    CHECK(career::takeJob(c, clean->id, &why) && c.jobs.size() == 1 && pay > 0, "a gun taken in to clean");
    std::string gunName = gun->name; int gid = gun->id;
    gun->typed[0] = "Half"; gun->step = 2;
    career::Career back; career::careerFromJson(career::careerToJson(c), back);
    bool kept = false;
    for (auto& w : back.walkins) if (w.id == gid) kept = w.typed[0] == "Half" && w.step == 2;
    CHECK(kept && back.jobs.size() == 1 && back.ammo == c.ammo, "what you'd typed at the counter, the step, jobs and ammunition are saved");
    std::string r = career::doPaperwork(c, gid);
    career::Walkin* g = nullptr; for (auto& w : c.walkins) if (w.id == gid) g = &w;
    CHECK(g && g->checked && (r == "PROCEED" || r == "DELAYED") && g->scanned && g->flaws.empty(), "the paperwork done for you: form fixed, ID scanned, check run");
    career::Walkin bad = *g; bad.idName = "Someone Else"; bad.scan = "EXPIRED";
    auto probs = career::paperworkProblems(bad);
    CHECK(probs.size() >= 2, "paperwork help spells out a name that doesn't match and an ID that's run out");
    double m1 = c.money;
    career::endDay(c);
    bool paid = false; for (auto& n : c.news) paid |= n.find("Cleaned " + who) != std::string::npos;
    std::printf("  cleaning paid %.0f (news %d), money %.0f -> %.0f, errands tomorrow %d\n", pay, (int)paid, m1, c.money,
                (int)std::count_if(c.walkins.begin(), c.walkins.end(), [](const career::Walkin& w) { return w.want != "gun"; }));
    CHECK(paid && c.jobs.empty(), "the cleaning is done at the end of the day and paid");
    int errands = 0;   // (0.10.43: the day's customers are random now, so over a few days)
    for (int d = 0; d < 8 && !errands; d++) { errands = (int)std::count_if(c.walkins.begin(), c.walkins.end(), [](const career::Walkin& w) { return w.want == "ammo" || w.want == "accessory" || w.want == "cleaning"; }); if (!errands) career::endDay(c); }
    CHECK(errands >= 1, "more errands over the next few days");
}
static void careerRules() {
    std::printf("Career mode\n");
    using namespace career;
    Design pistol = loadPreset("blowback"), rifle = loadPreset("boltaction");
    GunSheet p = sheetOf(pistol), r = sheetOf(rifle);
    CHECK(!p.twoHands && r.twoHands && p.energy > 100 && r.energy > p.energy, "a pistol and a rifle are told apart by how they're held and their rounds");
    CHECK(p.massKg > 0.2 && p.massKg < 3 && p.buildHours > 1 && p.materialCost > 5 && p.capacity > 0, "a sheet has weight, hours to build, material cost, capacity");
    CHECK(r.moa > 0 && r.moa < p.moa, "a long barrel groups tighter than a short one");
    GunSheet good = p, bad = p; good.rated = bad.rated = true; good.jamRate = 0; bad.jamRate = 12;
    CHECK(good.value() > bad.value() * 1.3 && good.value() > p.value(), "a reliable gun is worth more than a jammy one (and than an untested one)");
    Career c = newCareer(7);
    int offers = 0; for (auto& k : c.contracts) if (k.state == 0) offers++;
    CHECK(c.day == 1 && c.money > 0 && offers >= 2, "a new career: day 1, some money, customers waiting");
    p.rated = true; p.jamRate = 0; p.name = "P";
    c.sheets["P"] = p;
    double before = c.money;
    CHECK(startBuild(c, "P", 3) && std::fabs(c.money - (before - 3 * p.materialCost)) < 1e-6, "building copies pays for their material up front");
    std::string why;
    CHECK(!startBuild(c, "Nothing", 1, &why) && !why.empty(), "a gun not yet rated can't be built");
    int days = 0;
    while (c.stock["P"] < 3 && days < 20) { endDay(c); days++; }
    int expect = (int)std::ceil(3 * p.buildHours / c.hoursPerDay);
    CHECK(c.stock["P"] == 3 && days <= expect + 1, "the copies are made from your working hours, day by day");
    // the store: cheap sells, dear doesn't
    Career cheap = c, dear = c;
    cheap.listings.push_back({"P", p.value() * 0.5, true, 0});
    dear.listings.push_back({"P", p.value() * 4, true, 0});
    for (int d = 0; d < 15; d++) { endDay(cheap); endDay(dear); }
    CHECK(cheap.listings[0].sold == 3 && cheap.money > c.money, "priced below its worth, every copy sells");
    CHECK(dear.listings[0].sold == 0, "priced at four times its worth, none do");
    // reviews follow how it really works
    auto avgStars = [&](double jam) {
        Career t = newCareer(3); GunSheet s = p; s.jamRate = jam; t.sheets["P"] = s; t.stock["P"] = 400; t.listings.push_back({"P", s.value() * 0.6, true, 0});
        for (int d = 0; d < 60; d++) endDay(t);
        double sum = 0; int n = 0; for (auto& rv : t.reviews) { sum += rv.stars; n++; }
        return n ? sum / n : 0.0;
    };
    double fine = avgStars(0), jammy = avgStars(15);
    std::printf("        (average stars: reliable %.2f, jammy %.2f)\n", fine, jammy);
    CHECK(fine > jammy + 1.0, "buyers of a jammy gun leave worse reviews");
    // contracts
    Contract k; k.id = 99; k.state = 1; k.hands = 2; k.qty = 2; k.pay = 3000; k.dueDay = c.day + 10;
    CHECK(!shortfalls(k, p).empty() && shortfalls(k, r).empty(), "a one-handed gun doesn't meet a brief for a long gun");
    Design unposed = rifle; unposed.pose = Pose();
    GunSheet u = sheetOf(unposed);
    auto miss = shortfalls(k, u);
    CHECK(!u.posed && miss.size() == 1 && miss[0].find("Pose") != std::string::npos, "a gun with no hold set isn't guessed at: the brief says to set it in Pose");
    Contract k2 = k; k2.id = 100; k2.hands = 1;
    c.contracts.push_back(k2);
    c.stock["P"] = 1;
    CHECK(!deliver(c, 100, "P", p), "not enough copies built: not delivered");
    c.stock["P"] = 2;
    double m0 = c.money;
    CHECK(deliver(c, 100, "P", p) && std::fabs(c.money - (m0 + 3000)) < 1e-6 && c.stock["P"] == 0, "delivered: paid, and the copies leave stock");
    Contract k3 = k2; k3.id = 101; k3.maxJam = 1;
    c.contracts.push_back(k3); c.stock["P"] = 2;
    CHECK(!deliver(c, 101, "P", bad) && c.stock["P"] == 2, "a gun that fails the test is turned down and the copies stay");
    Contract k4 = k2; k4.id = 102; k4.dueDay = c.day + 1; c.contracts.push_back(k4);
    double rep0 = c.reputation; endDay(c); endDay(c);   // (due by tomorrow: you have today and tomorrow)
    bool lapsed = false; for (auto& x : c.contracts) if (x.id == 102) lapsed = x.state == 3;
    CHECK(lapsed && c.reputation <= rep0, "a contract not delivered in time lapses, and costs reputation");
    // saving
    Career back;
    CHECK(careerFromJson(careerToJson(c), back) && back.day == c.day && std::fabs(back.money - c.money) < 1e-6 && back.contracts.size() == c.contracts.size() &&
          back.sheets.size() == c.sheets.size() && back.reviews.size() == c.reviews.size(), "a career saves and loads whole");
    double m1 = c.money, r1 = c.reputation + 10; c.reputation = r1;
    soldToProhibited(c);
    CHECK(std::fabs(c.money - (m1 - 2500)) < 1e-6 && c.reputation < r1, "selling to someone who failed the check: a fine and some reputation, nothing worse");
}

// Career mode, stages 2-4: staff and workstations, flaws and checks, the counter, big orders with a range demonstration
static void careerStages() {
    std::printf("Career mode: staff, the counter, big orders\n");
    using namespace career;
    Career c = newCareer(11);
    c.props[0].kind = "shack";   // (a garage has no room for staff: these are about workstations)
    auto setSt = [](Career& k, std::map<std::string, int> st) { k.props[0].stations = st; sumStations(k); };
    CHECK(c.stations["bench"] == 1 && c.stations["counter"] == 1 && c.candidates.size() == 3 && !c.walkins.empty(), "you start with a bench, a counter, people looking for work and customers");
    std::string why;
    CHECK(!hire(c, 0, &why) && why.find("workstation") != std::string::npos, "nobody can be hired with no free workstation (you're at the only bench)");
    setSt(c, {{"bench", 2}, {"lathe", 1}, {"counter", 1}});
    double alone = workHours(c);
    Employee mach; mach.name = "M"; mach.specialty = "machinist"; mach.skill = 0.6; mach.wage = 200;
    c.candidates = {mach, mach, mach};
    CHECK(hire(c, 0) && hire(c, 0) && !hire(c, 0, &why), "three workstations: you and two staff, and no more");
    double withM = workHours(c);
    Career c2 = c; setSt(c2, {{"bench", 3}, {"counter", 1}});
    std::printf("        (hours a day: you alone %.1f, with a machinist at a lathe %.1f, at a bench %.1f)\n", alone, withM, workHours(c2));
    CHECK(withM > alone + 6 && workHours(c2) < withM, "a machinist adds a day's work, more at a lathe than at a bench");
    c.accessories = 0;   // (no stock selling meanwhile: just the wages)
    double m0 = c.money; endDay(c);
    CHECK(c.money <= m0 - 400 + 1e-6, "wages are paid at the end of each day");
    // flaws: an unskilled crew makes flawed copies; a finisher at a test bench catches most
    auto flawRate = [&](double skill, bool finisher) {
        Career t = newCareer(5); t.props[0].kind = "warehouse"; setSt(t, {{"bench", 6}, {"qc", 1}});
        for (int i = 0; i < 4; i++) { Employee e; e.name = "A"; e.specialty = "assembler"; e.skill = skill; e.wage = 0; t.staff.push_back(e); }
        if (finisher) { Employee f; f.name = "F"; f.specialty = "finisher"; f.skill = 0.9; f.wage = 0; t.staff.push_back(f); }
        GunSheet g = sheetOf(loadPreset("blowback")); g.rated = true; g.name = "G"; t.sheets["G"] = g; t.money = 1e9;
        startBuild(t, "G", 400);
        for (int d = 0; d < 400 && t.stock["G"] < 400; d++) endDay(t);
        return (double)t.flawed["G"] / std::max(1, t.stock["G"]);
    };
    double raw = flawRate(0.1, false), checked = flawRate(0.1, true), good = flawRate(0.9, false);
    std::printf("        (flawed copies: green crew %.1f%%, with a finisher checking %.1f%%, skilled crew %.1f%%)\n", raw * 100, checked * 100, good * 100);
    CHECK(raw > good * 2 && checked < raw * 0.5, "green hands make more flawed copies; a finisher at a test bench catches most of them");
    // the counter: one in a hundred can't buy
    Career q = newCareer(17); int trouble = 0, n = 0;
    q.props[0].stations["counter"] = 1; sumStations(q);
    for (int d = 0; d < 1500; d++) { endDay(q); for (auto& w : q.walkins) { n++; if (!w.trouble.empty()) trouble++; } }
    std::printf("        (%d customers, %d couldn't buy: %.2f%%)\n", n, trouble, 100.0 * trouble / n);
    CHECK(n > 2000 && trouble > 0 && 100.0 * trouble / n < 2.5 && 100.0 * trouble / n > 0.3, "about one customer in a hundred can't buy");
    Career s = newCareer(23);
    GunSheet pist = sheetOf(loadPreset("blowback")); pist.rated = true; pist.name = "P"; s.sheets["P"] = pist; s.stock["P"] = 5;
    Walkin w; w.id = 900; w.name = "Clean"; w.idName = "Clean"; w.hands = 1; w.budget = 5000; s.walkins = {w};
    CHECK(!sellToWalkin(s, 900, "P", 400, &why) && why.find("check") != std::string::npos, "no sale before the background check");
    runCheck(s, 900);
    double sm = s.money;
    CHECK(s.walkins[0].result == "PROCEED" && sellToWalkin(s, 900, "P", 400) && std::fabs(s.money - (sm + 400)) < 1e-6 && s.stock["P"] == 4, "checked and clean: sold over the counter");
    Walkin bad = w; bad.id = 901; bad.trouble = "denied"; s.walkins.push_back(bad);
    runCheck(s, 901);
    double r0 = s.reputation;
    CHECK(s.walkins[1].result == "DENIED", "the check denies someone who can't buy");
    refuseWalkin(s, 901, true);
    CHECK(s.reputation > r0 && s.walkins[1].state == 3, "refusing them and calling the police: the sheriff thanks you");
    Walkin bad2 = w; bad2.id = 902; bad2.trouble = "mismatch"; bad2.idName = "Someone Else"; s.walkins.push_back(bad2);
    runCheck(s, 902);
    double m2 = s.money, r2 = s.reputation;
    CHECK(s.walkins[2].result == "PROCEED", "an ID that doesn't match the form gets past the check: you have to spot it");
    sellToWalkin(s, 902, "P", 400);
    CHECK(s.money < m2 && s.reputation < r2, "selling to them anyway: a fine and some reputation");
    // big orders: the bench test, then the range demonstration
    Career b = newCareer(31);
    Contract k; k.id = 950; k.state = 1; k.hands = 1; k.qty = 10; k.pay = 9000; k.dueDay = b.day + 30; k.demo = true; b.contracts.push_back(k);
    b.sheets["P"] = pist; b.stock["P"] = 10;
    double bm = b.money;
    CHECK(!deliver(b, 950, "P", pist) && b.contracts.back().state == 4 && std::fabs(b.money - bm) < 1e-6 && b.stock["P"] == 10, "a big order that passes the bench test waits for its demonstration, unpaid");
    CHECK(!demoResult(b, 950, "P", 7, 20) && b.contracts.back().state == 4, "too few hits: not yet (you can try again)");
    CHECK(demoResult(b, 950, "P", 15, 20) && b.contracts.back().state == 2 && std::fabs(b.money - (bm + 9000)) < 1e-6 && b.stock["P"] == 0, "a good demonstration: delivered and paid");
    CHECK(std::string(tierName(0)) != tierName(70), "reputation brings a name");
    Career back;
    CHECK(careerFromJson(careerToJson(c), back) && back.staff.size() == c.staff.size() && back.stations["lathe"] == 1 && back.walkins.size() == c.walkins.size(), "staff, stations and customers save and load");
    {   // a career saved by 0.5 (no workshop yet) loads with a bench, a counter, people to hire and customers
        Career old = newCareer(5); std::string t = careerToJson(old);
        auto o = nlohmann::json::parse(t); o.erase("stations"); o.erase("candidates"); o.erase("walkins"); o.erase("staff");
        Career back; CHECK(careerFromJson(o.dump(), back) && back.stations["bench"] == 1 && back.stations["counter"] == 1 && !back.candidates.empty() && !back.walkins.empty(),
              "a career saved before the workshop gets a bench, a counter, people looking for work and customers");
    }
}


// (0.10.6) the test pass on features released compiled but untested (0.9.38-0.10.5)
static double polyArea(const std::vector<V2>& p) { double a = 0; for (size_t i = 0; i < p.size(); i++) { const V2& q = p[i]; const V2& r = p[(i + 1) % p.size()]; a += q.x * r.y - r.x * q.y; } return std::fabs(a) / 2; }
static void alphaTenChecks() {
    std::printf("alpha10 checks\n");
    auto plate = [](const char* id, double w, double h, bool fixed) {
        BodyDef b; b.id = id; b.name = id; b.thick = 20; b.fixed = fixed; b.z = -10;
        b.pts = {{-w / 2, -h / 2}, {w / 2, -h / 2}, {w / 2, h / 2}, {-w / 2, h / 2}};
        b.rad.assign(4, 0.0); b.bulge.assign(4, 0.0);
        return b;
    };
    // ---- ready-made mechanisms: each sits still, moves when pushed, comes back, and the check finds nothing serious
    for (const char* kind : {"toggle", "lever", "cam"}) {
        Design d; d.bodies = {plate("frame", 240, 120, true)};
        auto made = addMechanism(d, kind, {0, 0});
        int serious = 0; for (auto& m : mechanismProblems(d)) if (m.serious) { serious++; std::printf("    %s: %s\n", kind, m.text.c_str()); }
        CHECK(!made.empty() && serious == 0, (std::string(kind) + ": put in with nothing wrong found").c_str());
        auto S = sim::build(d);
        std::map<std::string, std::array<double, 3>> at0;
        sim::run(*S, 0.4);
        for (auto& id : made) { auto* b = S->find(id); at0[id] = {b->x, b->y, b->a}; }
        sim::run(*S, 0.4);
        double drift = 0;
        for (auto& id : made) { auto* b = S->find(id); drift = std::max({drift, std::hypot(b->x - at0[id][0], b->y - at0[id][1]) * 1000, std::fabs(b->a - at0[id][2]) / sim::D2R}); }
        std::printf("  %s: drift at rest %.2f\n", kind, drift);
        CHECK(drift < 1.0, (std::string(kind) + ": stays put at rest").c_str());
        // pushed: the toggle's bolt and the cam's slide back 20 mm, the lever's end down 15 mm
        std::string driven = kind == std::string("toggle") ? made[2] : made[0];
        auto* D = S->find(driven);
        double x0 = D->x, y0 = D->y, a0 = D->a;
        V2 l{0, 0}, t{D->x - 0.02, D->y};
        if (kind == std::string("lever")) { l = {0.03, 0}; V2 w = wpt(*D, l); t = {w.x, w.y - 0.015}; }
        S->hand = {true, D, l, t};
        sim::run(*S, 0.5);
        double moved = std::hypot(D->x - x0, D->y - y0) * 1000, turned = std::fabs(D->a - a0) / sim::D2R;
        double other = 0;   // the part it drives
        if (made.size() > 1) { const std::string& oid = made[kind == std::string("toggle") ? 0 : 1]; auto* o = S->find(oid); other = std::fabs(o->a - at0[oid][2]) / sim::D2R + std::hypot(o->x - at0[oid][0], o->y - at0[oid][1]) * 1000; }
        S->hand.on = false;
        sim::run(*S, 0.8);
        double back = std::hypot(D->x - x0, D->y - y0) * 1000 + std::fabs(D->a - a0) / sim::D2R;
        std::printf("  %s: pushed %.1f mm / %.1f deg, driven part %.1f, after letting go off by %.2f\n", kind, moved, turned, other, back);
        CHECK(moved > 10 || turned > 10, (std::string(kind) + ": moves when pushed").c_str());
        if (made.size() > 1) CHECK(other > 3, (std::string(kind) + ": drives its other part").c_str());
        CHECK(back < 2.0, (std::string(kind) + ": the spring brings it back").c_str());
    }
    // ---- the mechanism check: a loose moving part is named; the examples come out clean
    {
        Design d; d.bodies = {plate("frame", 200, 60, true), plate("loose", 30, 10, false)};
        bool named = false; for (auto& m : mechanismProblems(d)) if (m.serious && m.part == 1) named = true;
        CHECK(named, "a moving part held by nothing is named");
        for (const char* key : {"blowback", "tilting", "boltaction", "pump", "revolver"}) {
            int serious = 0; for (auto& m : mechanismProblems(loadPreset(key))) if (m.serious) { serious++; std::printf("    %s: %s\n", key, m.text.c_str()); }
            CHECK(serious == 0, (std::string(key) + ": no serious mechanism problems").c_str());
        }
    }
    // ---- sights: laid along the top, the aiming eye on the line, saved; off by default
    for (const char* key : {"blowback", "boltaction"}) {
        Design d = loadPreset(key);
        CHECK(!d.sights.on, (std::string(key) + ": no sights unless asked for").c_str());
        autoSights(d);
        const auto& s = d.sights;
        BodyHold h = holdOf(d, HOLD_AIM);
        V2 on = sightPointAtX(s, h.eye.x);
        std::printf("  %s sights: rear %.1f,%.1f front %.1f,%.1f face y %.1f; eye %.1f,%.1f (line %.1f)\n", key, s.rear.x, s.rear.y, s.front.x, s.front.y, d.breech.face.y, h.eye.x, h.eye.y, on.y);
        CHECK(s.on && s.rear.x < s.front.x - 30 && s.rear.y < d.breech.face.y && s.front.y < d.breech.muzzle.y, (std::string(key) + ": sights laid over the bore, rear behind front").c_str());
        CHECK(std::fabs(on.y - h.eye.y) < 0.5 && std::fabs(h.eyeZ - s.z) < 0.5, (std::string(key) + ": the aiming eye is on the sight line").c_str());
        d.sights.z = -14; d.sights.zeroM = 50;
        Design b; CHECK(designFromJson(designToJson(d), b) && b.sights.on && std::fabs(b.sights.z + 14) < 1e-9 && std::fabs(b.sights.zeroM - 50) < 1e-9
                        && std::fabs(b.sights.rear.x - s.rear.x) < 1e-6, (std::string(key) + ": sights save and load").c_str());
    }
    // ---- leaned past 85 degrees: the physics still has the whole part
    {
        BodyDef b = plate("p", 80, 20, false); b.thick = 10; b.z = -5;
        double vol = 80 * 20 * 10;
        for (double deg : {0.0, 60.0, 89.0, 90.0, 120.0, 180.0}) {
            BodyDef t = b; t.tiltX = deg;
            auto sl = carve::slices(t);
            double v = 0;
            if (sl.empty()) v = polyArea(t.pts) * t.thick;
            for (auto& q : sl) { double a = 0; for (auto& o : q.outlines) a += polyArea(o); if (q.outlines.empty()) a = polyArea(t.pts); for (auto& c : q.cav) a -= polyArea(c); v += a * (q.z1 - q.z0); }
            std::printf("  leaned %.0f: %zu slices, volume %.0f of %.0f\n", deg, sl.size(), v, vol);
            CHECK(std::fabs(v - vol) < vol * 0.2, ("leaned " + std::to_string((int)deg) + " degrees: the physics keeps its volume").c_str());
        }
    }
    // ---- a stripper clip loaded by R (the clip move)
    {
        Design st = loadPreset("boltaction");
        for (auto& b : st.bodies) if (b.magazine) { b.clip = "stripper"; b.clipSize = 5; }
        auto S = sim::build(st); sim::run(*S, 0.2);
        sim::Body* M = sim::seatedMag(*S);
        if (M) { M->rounds = 0; S->chambered = false; }
        bool played = playMove(*S, "reload", 8);
        sim::run(*S, 0.5);
        int in = M ? M->rounds : 0;
        std::printf("  clip reload: %d in the magazine, chambered %d, gap %.1f\n", in, (int)S->chambered, sim::breechGap(*S));
        CHECK(played && (in + (S->chambered ? 1 : 0)) >= 4, "R's clip reload strips a clip into the magazine");
        CHECK(sim::breechGap(*S) < 2, "...and closes the bolt");
    }
    // ---- a gun loaded by hand reloads by hand
    {
        Design sg = loadPreset("single");
        auto S = sim::build(sg); sim::run(*S, 0.2);
        S->chambered = false;
        int kind = moves::chosen(sg, moves::read(*S), "reload");
        bool played = playMove(*S, "reload", 8);
        sim::run(*S, 0.4);
        std::printf("  single-shot reload: %s, chambered %d\n", kind >= 0 ? moves::kindInfo(kind).name : "none", (int)S->chambered);
        CHECK(kind == moves::LOAD && played && S->chambered, "a single-shot's reload opens it, pushes a round in and closes it");
    }
    // ---- held open: a hand pulling the slide back past the catch lets it go
    {
        Design d = loadPreset("blowback"); d.breech.holdOpen = true;
        auto S = sim::build(d); sim::run(*S, 0.1);
        for (int g = 0; g < 40; g++) {
            S->trigger = true; S->pressed = true; sim::setKey(*S, "fire", true); sim::run(*S, 0.06);
            S->trigger = false; S->pressed = false; sim::setKey(*S, "fire", false); sim::run(*S, 0.25);
            sim::Body* M = sim::seatedMag(*S); if (M && M->rounds == 0 && !S->chambered) break;
        }
        sim::run(*S, 0.3);
        bool was = S->held;
        sim::Body* B = S->BR->root ? S->BR->root : S->BR;
        S->hand = {true, B, {0, 0}, {B->x - 0.004, B->y}};
        sim::run(*S, 0.15); S->hand.on = false; sim::run(*S, 0.4);
        std::printf("  hold-open pulled: held before %d, after %d, in battery %d\n", (int)was, (int)S->held, (int)sim::inBattery(*S));
        CHECK(was && !S->held && sim::inBattery(*S), "pulling the held slide back lets it go home");
    }
    // ---- tripods: the ready-made one, and where a gun sits on one
    {
        Design t = builtinTripod();
        CHECK(t.attach.on && t.attach.job == "tripod" && tripodFootY(t) > 500 && tripodFootY(t) > tripodHead(t).y + 500, "the ready-made tripod stands on its feet, head on top");
        Design g = loadPreset("boltaction");
        double z = 0; V2 p = gunTripodPoint(g, &z);
        double x0 = 1e9, x1 = -1e9; for (auto& b : g.bodies) for (auto& q : b.pts) { x0 = std::min(x0, q.x); x1 = std::max(x1, q.x); }
        std::printf("  rifle on a tripod at %.0f,%.0f (gun %.0f..%.0f)\n", p.x, p.y, x0, x1);
        CHECK(p.x > x0 && p.x < x1, "a gun sits on a tripod under its middle");
        int bi = g.bodyIndex(g.breech.chamber);
        MountDef m; m.type = "Tripod"; m.at = {p.x + 40, p.y - 5}; g.bodies[bi].mounts.push_back(m);
        V2 q = gunTripodPoint(g, &z);
        CHECK(std::fabs(q.x - p.x - 40) < 1e-6 && std::fabs(q.y - p.y + 5) < 1e-6, "...or on its Tripod mount point");
    }
}

// (0.10.6) the working-action lessons: every action built from its "Do it for me" steps on the blank frame fires and cycles
// (0.10.6) an extended magazine made from a gun's own: it fits that gun's well, holds more, and the gun fires them all
static int shotsFromOneMagazine(const Design& d) {
    auto S = sim::build(d);
    sim::fillMagazines(*S);
    sim::run(*S, 0.3);
    sim::playAnim(*S, "work_action");   // (the hands work the action: a round into the chamber)
    for (int i = 0; i < 600 && sim::animPlaying(*S); i++) sim::run(*S, 0.01);
    sim::run(*S, 0.3);
    int misses = 0;
    for (int g = 0; g < 200 && misses < 3; g++) {
        int before = S->shots;
        S->trigger = true; S->pressed = true; sim::setKey(*S, "fire", true);
        for (int i = 0; i < 300; i++) { if (i == 40) { S->trigger = false; S->pressed = false; sim::setKey(*S, "fire", false); } sim::run(*S, 0.001); }
        misses = S->shots > before ? 0 : misses + 1;
    }
    if (std::getenv("GUNSMITH_XMAGDBG")) { sim::Body* M = sim::seatedMag(*S); std::printf("    shots %d, chambered %d, seated %d (%d left)\n", S->shots, sim::chamberedCount(*S), M != nullptr, M ? M->rounds : -1); }
    return S->shots;
}
static void extendedMagazineTests() {
    std::printf("Extended magazines\n");
    for (const char* key : {"blowback", "tilting"}) {
        Design g = loadPreset(key);
        int mi = fit::gunMagazine(g);
        CHECK(mi >= 0, (std::string(key) + ": its magazine is found").c_str());
        if (mi < 0) continue;
        int cap0 = g.bodies[mi].magCap;
        std::string err;
        Design x = fit::makeExtendedMagazine(g, 10, &err);
        int xm = -1; for (size_t i = 0; i < x.bodies.size(); i++) if (x.bodies[i].magazine) xm = (int)i;
        auto span = [](const BodyDef& b) { double y0 = 1e9, y1 = -1e9; for (auto& p : outlineOf(b)) { y0 = std::min(y0, p.y); y1 = std::max(y1, p.y); } return y1 - y0; };
        CHECK(err.empty() && xm >= 0 && x.attach.job == "magazine" && x.bodies[xm].magCap == cap0 + 10, (std::string(key) + ": made, ten more rounds").c_str());
        if (xm < 0) continue;
        std::printf("  %s: %d -> %d rounds, %.1f -> %.1f mm long\n", key, cap0, x.bodies[xm].magCap, span(g.bodies[mi]), span(x.bodies[xm]));
        CHECK(span(x.bodies[xm]) > span(g.bodies[mi]) + 20, (std::string(key) + ": and longer").c_str());
        Design xr; designFromJson(designToJson(x), xr);
        CHECK(xr.attach.job == "magazine" && !xr.bodies.empty(), (std::string(key) + ": saved and read back").c_str());
        auto ss = fit::sites(g, {});
        const fit::Site* ms = nullptr; for (auto& s : ss) if (s.mag) ms = &s;
        CHECK(ms && fit::check(g, {}, x, *ms, 0).empty(), (std::string(key) + ": fits the gun's magazine well").c_str());
        if (!ms) continue;
        Design wrong = x; wrong.breech.cart.oal += 20;
        CHECK(!fit::check(g, {}, wrong, *ms, 0).empty(), (std::string(key) + ": one for another round doesn't").c_str());
        bool railRefused = true;
        for (auto& s : ss) if (!s.mag && fit::check(g, {}, x, s, 0).empty()) railRefused = false;
        CHECK(railRefused, (std::string(key) + ": and it goes nowhere else").c_str());
        fit::Item it; it.file = "x"; it.att = x; it.site = ms->key(); it.xf = fit::place(x, *ms, 0);
        Design gx = g; fit::applyMagazines(gx, {it});
        int gm = gx.bodyIndex(g.bodies[mi].id);
        V2 m0, f0, m1, f1;
        magMouth(g, g.bodies[mi], m0, f0); magMouth(gx, gx.bodies[gm], m1, f1);
        CHECK(gm >= 0 && gx.bodies[gm].magCap == cap0 + 10 && std::hypot(m1.x - m0.x, m1.y - m0.y) < 0.05, (std::string(key) + ": swapped in, its top round where the old one's was").c_str());
        int plain = shotsFromOneMagazine(g), longer = shotsFromOneMagazine(gx);
        std::printf("  %s: one magazine fires %d, the extended one %d\n", key, plain, longer);
        CHECK(longer >= plain + 10, (std::string(key) + ": fires all ten more").c_str());
        sim::ReliabilityOptions ro; ro.rounds = std::getenv("GUNSMITH_XMAGN") ? std::atoi(std::getenv("GUNSMITH_XMAGN")) : 30;
        auto rr = sim::runReliability(gx, ro);
        auto r0 = sim::runReliability(g, ro);
        std::printf("  %s with it: %d fired, %d jams (its own magazine: %d fired, %d jams); kinds", key, rr.fired, rr.jams, r0.fired, r0.jams);
        for (int m = 0; m < (int)sim::Malf::Count; m++) if (rr.byType[m]) std::printf(" %d:%d", m, rr.byType[m]);
        std::printf("\n");
        CHECK(rr.fired >= 30 && rr.jams <= r0.jams + 1, (std::string(key) + ": 30 rounds through the reliability test with it, about as reliable as its own").c_str());
    }
}

static void actionLessonTests() {
    std::printf("Working-action lessons\n");
    for (auto& L : actlessons::actionLessons()) {
        Design d = actlessons::buildAll(L.key);
        {   // each step is seen as done once made, and not before
            Design p = loadPreset("blank");
            bool ok = true;
            for (const char* st : L.stages) {
                if (actlessons::done(p, L.key, st)) { ok = false; std::printf("    %s: %s done before it's made\n", L.key, st); }
                actlessons::build(p, L.key, st);
                if (!actlessons::done(p, L.key, st)) { ok = false; std::printf("    %s: %s not done after it's made\n", L.key, st); }
            }
            CHECK(ok, (std::string(L.title) + ": each step ticks off once made").c_str());
        }
        int serious = 0;
        for (auto& m : mechanismProblems(d)) if (m.serious) { serious++; std::printf("    %s: %s\n", L.key, m.text.c_str()); }
        auto S = sim::build(d);
        sim::run(*S, 0.5);
        bool hand = std::string(L.key) == "boltaction";
        int want = 6, malfs = 0;
        double widest = 0;
        for (int g = 0; g < want; g++) {
            int before = S->shots;
            S->trigger = true; S->pressed = true;
            int fireAt = -1;
            for (int i = 0; i < 450; i++) {
                if (i == 50) { S->trigger = false; S->pressed = false; }
                sim::run(*S, 0.001); widest = std::max(widest, sim::breechGap(*S));
                if (fireAt < 0 && S->shots > before) fireAt = i;
                if (g == 0 && fireAt >= 0 && i < fireAt + 30 && std::getenv("GUNSMITH_LESSONDBG") && std::string(L.key) == std::getenv("GUNSMITH_LESSONDBG")) {
                    std::printf("      t %.3f gap %.1f", S->t, sim::breechGap(*S));
                    for (auto& b : S->bodies) if (b.d && !b.fixed && !b.root && !b.isRound) std::printf("  %s x%.1f v%.2f", b.d->id.c_str(), (b.x - b.x0) * 1000, b.vx);
                    std::printf("\n");
                }
            }
            if (hand) {   // worked by hand: open it, drop a round in, close it
                sim::playAnim(*S, "work_action");   // (the hands work the action: a round into the chamber)
                bool loaded = false;
                for (int i = 0; i < 600 && sim::animPlaying(*S); i++) {
                    sim::run(*S, 0.01);
                    widest = std::max(widest, sim::breechGap(*S));
                    if (!loaded && sim::handLoad(*S)) loaded = true;
                }
                sim::run(*S, 0.4);
            }
            if (S->shots == before) std::printf("    %s: shot %d didn't fire (gap %.1f)\n", L.key, g + 1, sim::breechGap(*S));
        }
        for (int m = 1; m < (int)sim::Malf::Count; m++) malfs += S->malfCount[m];
        std::printf("  %s: %d of %d fired, %d jams, opened %.1f mm, in battery %d\n", L.key, S->shots, want, malfs, widest, (int)sim::inBattery(*S));
        CHECK(serious == 0, (std::string(L.title) + ": nothing wrong in its mechanism").c_str());
        CHECK(S->shots == want && malfs == 0, (std::string(L.title) + ": built from the lesson's steps, it fires every time").c_str());
        CHECK(widest > 20, (std::string(L.title) + ": and opens to feed").c_str());
        sim::ReliabilityOptions ro; ro.rounds = 20;
        sim::ReliabilityReport rr = sim::runReliability(d, ro);
        std::printf("  %s reliability: %d fired, %d jams\n", L.key, rr.fired, rr.jams);
        CHECK(rr.fired >= 20 && rr.jams == 0, (std::string(L.title) + ": 20 rounds through the reliability test, no jams").c_str());
    }
}

// (0.10.19) the beginners' whole guns: built from the lesson's steps on the blank frame, they feed from their
// magazines for real and fire every round
static void gunLessonTests() {
    std::printf("Beginners' gun lessons\n");
    for (auto& L : actlessons::gunLessons()) {
        Design d = actlessons::buildAll(L.key);
        {
            Design p = loadPreset("blank");
            bool ok = true;
            for (const char* st : L.stages) {
                if (actlessons::done(p, L.key, st)) { ok = false; std::printf("    %s: %s done before it's made\n", L.key, st); }
                std::string why = actlessons::build(p, L.key, st);
                if (!why.empty()) { ok = false; std::printf("    %s: %s: %s\n", L.key, st, why.c_str()); }
                if (!actlessons::done(p, L.key, st)) { ok = false; std::printf("    %s: %s not done after it's made\n", L.key, st); }
            }
            CHECK(ok, (std::string(L.title) + ": each step ticks off once made").c_str());
        }
        int serious = 0;
        for (auto& m : mechanismProblems(d)) if (m.serious) { serious++; std::printf("    %s: %s\n", L.key, m.text.c_str()); }
        std::string why;
        CHECK(hasFireControl(d, &why), (std::string(L.title) + ": it has fire control").c_str());
        auto S = sim::build(d);
        sim::run(*S, 0.5);
        bool hand = std::string(L.key) == "rifle";
        int cap = d.breech.rounds, want = cap + 1, malfs = 0;
        double widest = 0;
        for (int g = 0; g < want; g++) {
            int before = S->shots;
            S->trigger = true; S->pressed = true;
            for (int i = 0; i < 450; i++) {
                if (i == 50) { S->trigger = false; S->pressed = false; }
                sim::run(*S, 0.001); widest = std::max(widest, sim::breechGap(*S));
                if (const char* dp = std::getenv("GUNSMITH_GUNDBG")) if (std::atoi(dp) == g + 1 && (i < 60) && std::string(L.key) == "pistol") {
                    std::printf("      %3d gap %5.1f ch %d tr %d malf %d n%d |", i, sim::breechGap(*S) * 1000, (int)S->chambered, (int)S->inTransit, (int)S->malf, S->malfCount[1]);
                    for (auto& b : S->bodies) if (b.isRound && !b.gone && !b.isCase && b.rs != sim::RS::Staged) std::printf(" r%d(%.1f,%.1f a%.0f)", (int)b.rs, b.x * 1000, b.y * 1000, b.a * 57.3);
                    std::printf("\n");
                }
            }
            if (hand) {
                sim::playAnim(*S, "work_action");   // (the hands work the action: a round into the chamber)
                for (int i = 0; i < 600 && sim::animPlaying(*S); i++) {
                    for (int q = 0; q < 10; q++) {
                    sim::run(*S, 0.001); widest = std::max(widest, sim::breechGap(*S));
                    if (const char* dp = std::getenv("GUNSMITH_GUNDBG")) if (std::atoi(dp) == g + 1 && i >= 75 && i < 79) {
                        std::printf("      w%3d gap %5.1f ch %d malf %d |", i, sim::breechGap(*S) * 1000, (int)S->chambered, (int)S->malf);
                        for (auto& b : S->bodies) if (b.isRound && !b.gone && b.rs != sim::RS::Staged) std::printf(" %s%d(%.1f,%.1f a%.0f v%.2f,%.2f w%.0f)", b.isCase ? "c" : "r", (int)b.rs, b.x * 1000, b.y * 1000, b.a * 57.3, b.vx, b.vy, b.w);
                        for (auto& b : S->bodies) if (b.d && !b.fixed && !b.isRound && !b.isMag) std::printf(" %s(%.1f,%.1f a%.0f)", b.d->id.c_str(), b.x * 1000, b.y * 1000, b.a * 57.3);
                        std::printf("\n");
                    }
                    }
                }
                sim::run(*S, 0.4);
            }
            if (std::getenv("GUNSMITH_LESSONDBG")) {
                int mm = 0; for (int m = 1; m < (int)sim::Malf::Count; m++) mm += S->malfCount[m];
                sim::Body* M = sim::seatedMag(*S);
                std::printf("    %s: pull %d %s (gap %.1f) malfs %d mag %d chambered %d\n", L.key, g + 1, S->shots == before ? "no shot" : "fired", sim::breechGap(*S), mm, M ? M->rounds : -1, (int)S->chambered);
            }
        }
        for (int m = 1; m < (int)sim::Malf::Count; m++) { malfs += S->malfCount[m]; if (S->malfCount[m]) std::printf("    malf %d x%d\n", m, S->malfCount[m]); }
        std::printf("  %s: %d fired of %d (chambered + %d in the magazine), %d jams, opened %.1f mm\n", L.key, S->shots, want, cap, malfs, widest);
        CHECK(serious == 0, (std::string(L.title) + ": nothing wrong in its mechanism").c_str());
        CHECK(S->shots == want && malfs == 0, (std::string(L.title) + ": it fires the chambered round and the whole magazine").c_str());
        sim::ReliabilityOptions ro; ro.rounds = 20;
        sim::ReliabilityReport rr = sim::runReliability(d, ro);
        std::printf("  %s reliability: %d fired, %d jams\n", L.key, rr.fired, rr.jams);
        CHECK(rr.fired >= 20 && rr.jams == 0, (std::string(L.title) + ": 20 rounds through the reliability test, no jams").c_str());
        // drawn by hand, not quite as Do it for me puts them: the ejector a plain block (12 mm thick, in the middle), the
        // magazine's top a little high or low, the bolt's underside a little off
        struct Var { const char* what; double ejThick, magDy, boltDy; };
        int good = 0, tried = 0;
        for (Var v : {Var{"a thick ejector", 12, 0, 0}, Var{"magazine 1 mm high", 3, -1, 0}, Var{"magazine 1 mm low", 3, 1, 0},
                      Var{"bolt 0.5 mm higher", 3, 0, -0.5}, Var{"bolt 0.5 mm lower", 3, 0, 0.5}}) {
            if (const char* only = std::getenv("GUNSMITH_GUNVAR")) if (std::string(v.what).find(only) == std::string::npos) continue;
            Design e = d;
            for (auto& b : e.bodies) {
                if (b.name == "Ejector") { b.thick = v.ejThick; if (v.ejThick > 6) b.z = 0; for (auto& q : b.pts) q.y += v.boltDy; }  // drawn under the bolt as it is
                if (b.magazine) { for (auto& q : b.pts) q.y += v.magDy; b.gen.top.y += v.magDy; for (auto& j : e.joints) if (j.type == "magwell" && j.a == b.id) { j.p.y += v.magDy; for (auto& q : j.path) q.y += v.magDy; } }
                if (b.bolt && v.boltDy != 0) { double ymax = -1e9; for (auto& q : b.pts) ymax = std::max(ymax, q.y); for (auto& q : b.pts) if (q.y > ymax - 0.01) q.y += v.boltDy; }
            }
            sim::ReliabilityReport rv = sim::runReliability(e, ro);
            tried++; if (rv.fired >= 20 && rv.jams <= 1) good++;
            std::printf("    %s, %s: %d fired, %d jams%s%s\n", L.key, v.what, rv.fired, rv.jams, rv.gaveUp ? " gave up: " : "", rv.note.c_str());
            for (int k = 0; k < (int)sim::Malf::Count; k++) if (rv.byType[k]) std::printf("      malf %d x%d\n", k, rv.byType[k]);
        }
        CHECK(good == tried, (std::string(L.title) + ": still works drawn a little differently").c_str());
    }
}
static void holdOpenTest() {
    std::printf("holdOpen\n");
    for (const char* key : {"blowback", "tilting"}) {
        Design d = loadPreset(key);
        d.breech.holdOpen = true;
        auto S = sim::build(d);
        sim::run(*S, 0.1);
        int guard = 0;
        while (guard++ < 40) {   // fire until the magazine runs dry and the last round has gone
            S->trigger = true; S->pressed = true; sim::setKey(*S, "fire", true);
            sim::run(*S, 0.06);
            S->trigger = false; S->pressed = false; sim::setKey(*S, "fire", false);
            sim::run(*S, 0.25);
            sim::Body* M = sim::seatedMag(*S);
            if (M && M->rounds == 0 && !S->chambered) break;
        }
        sim::run(*S, 0.3);
        double at = std::min(sim::holdPoint(d), d.breech.cart.oal + 6);   // (0.10.45: an unplaced catch may sit further back)
        std::printf("  %s: held at %.1f mm\n", key, sim::breechGap(*S));
        CHECK(S->held && sim::breechGap(*S) >= at - 0.5, (std::string(key) + ": the empty gun is held open").c_str());
        S->slideRelease = true; sim::run(*S, 0.05); S->slideRelease = false; sim::run(*S, 0.3);
        CHECK(!S->held && sim::inBattery(*S), (std::string(key) + ": the slide release sends it home").c_str());
        // again, with a loaded magazine letting it go, and a round chambered on the way
        Design d2 = d; d2.breech.holdReleaseMag = true;
        auto S2 = sim::build(d2);
        sim::run(*S2, 0.1);
        guard = 0;
        while (guard++ < 40) {
            S2->trigger = true; S2->pressed = true; sim::setKey(*S2, "fire", true);
            sim::run(*S2, 0.06);
            S2->trigger = false; S2->pressed = false; sim::setKey(*S2, "fire", false);
            sim::run(*S2, 0.25);
            sim::Body* M = sim::seatedMag(*S2);
            if (M && M->rounds == 0 && !S2->chambered) break;
        }
        sim::run(*S2, 0.3);
        bool heldBefore = S2->held;
        sim::quickReload(*S2); sim::run(*S2, 0.5);
        CHECK(heldBefore && !S2->held && sim::inBattery(*S2) && S2->chambered, (std::string(key) + ": a loaded magazine sends it home on a round").c_str());
    }
    {   // without the setting, nothing changes: it closes on the empty chamber
        auto S = sim::build(loadPreset("blowback"));
        CHECK(!S->held, "off by default");
    }
    // (0.10.45) where the catch sits unset: behind the top round's head (a catch in front of it let the slide go forward
    // onto nothing on a player's pistol: released empty, nothing chambered), and within the breech's own travel
    for (const char* key : {"blowback", "tilting", "gaspistol", "boltaction"}) {
        Design d = loadPreset(key);
        double clear = sim::feedClearance(d), at = sim::holdPoint(d);
        double travel = -1;
        for (auto& j : d.joints)
            if (j.type == "track" && j.a == d.breech.breech && j.path.size() >= 2) {
                double lo = 1e9, hi = -1e9;
                for (auto& p : j.path) { lo = std::min(lo, p.x); hi = std::max(hi, p.x); }
                travel = hi - lo;
            }
        std::printf("  %s: top round's head %.1f mm behind the face, catch at %.1f, travel %.1f\n", key, clear, at, travel);
        CHECK(at >= d.breech.cart.oal + 6 - 1e-9, (std::string(key) + ": never nearer than before").c_str());
        CHECK(clear <= 0 || at >= clear + 0.4 || (travel > 0 && at >= travel - 0.31), (std::string(key) + ": the catch is behind the top round").c_str());
        CHECK(travel <= 0 || at <= std::max(d.breech.cart.oal + 6, travel - 0.3) + 1e-9, (std::string(key) + ": within the breech's travel").c_str());
        d.breech.holdAt = 40;
        CHECK(std::fabs(sim::holdPoint(d) - 40) < 1e-9, (std::string(key) + ": a set catch stays where it was set").c_str());
    }
}
static void reliabilityTimeout() {
    std::printf("reliabilityTimeout\n");
    sim::ReliabilityOptions o;
    o.rounds = 30;
    o.stallSeconds = 1e-6;   // (far too short for any machine: it must give up at once, with the reason)
    auto t0 = std::chrono::steady_clock::now();
    auto R = sim::runReliability(loadPreset("blowback"), o);
    double took = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
    CHECK(R.gaveUp && R.note.rfind("Gave up", 0) == 0, "a test that can't keep up gives up, saying why");
    CHECK(R.fired < 30, "it stopped early");
    CHECK(took < 3, "and promptly");
    o.stallSeconds = 10;
    o.rounds = 10;
    auto R2 = sim::runReliability(loadPreset("blowback"), o);
    CHECK(!R2.gaveUp && R2.fired == 10, "a working gun is untouched by the limit");
}
static void propertiesTest() {
    std::printf("properties\n");
    career::Career c = career::newCareer(7);
    CHECK(c.props.size() == 1 && c.props[0].kind == "garage", "a new career starts in the home garage");
    CHECK(career::staffRoom(c) == 0, "no room for staff in a garage");
    c.candidates.clear(); career::refreshCandidates(c);
    c.props[0].stations = {{"bench", 3}, {"counter", 1}}; career::sumStations(c);
    std::string why;
    CHECK(!career::hire(c, 0, &why) && why.find("garage") != std::string::npos, "hiring in a garage is refused, saying why");
    CHECK(!career::buyProperty(c, "warehouse", "both", &why), "a warehouse is too dear on day 1");
    c.money = 100000;
    CHECK(career::buyProperty(c, "shack", "workshop", &why) && c.props.size() == 2, "a shack bought, as a workshop");
    c.props[1].stations = {{"bench", 4}, {"lathe", 2}}; career::sumStations(c);
    CHECK(career::staffRoom(c) == 3, "the shack has room for 3 staff");
    CHECK(career::stationRoom(c) == 3 + 5, "workstations count up to each building's size (3 + 5)");
    CHECK(career::hire(c, 0, &why), "now someone can be hired");
    c.props[1].role = "store"; career::sumStations(c);
    CHECK(career::staffRoom(c) == 0 && career::stationRoom(c) == 3, "set as a store only: its benches and staff room don't count");
    c.props[1].role = "both"; career::sumStations(c);
    // a store that looks good gets more customers
    auto walkinsWith = [&](double rating) {
        career::Career k = c; k.props[0].rating = rating; k.props[0].stations["counter"] = 1; k.props[1].stations.erase("counter");
        int n = 0;
        for (int d = 0; d < 20; d++) { career::endDay(k); for (auto& w : k.walkins) if (w.prop == k.props[0].id && w.want == "gun") n++; }   // (gun buyers: errands come anyway)
        return n;
    };
    int plain = walkinsWith(0), smart = walkinsWith(5);
    std::printf("    walk-ins over 20 days: rating 0 -> %d, rating 5 -> %d\n", plain, smart);
    CHECK(smart > plain * 1.7, "a five-star store gets close to twice the walk-ins of a bare one");
    double before = c.money;
    CHECK(career::sellProperty(c, c.props[1].id, &why) && c.props.size() == 1 && c.money > before, "selling the shack gives money back");
    CHECK(!career::sellProperty(c, c.props[0].id, &why), "the last place can't be sold");
    // a shell's walls are locked, and its storefront rating grows with displays
    gmap::Map m = gmap::propertyShell("retail");
    bool locked = !m.brushes.empty(); for (auto& b : m.brushes) locked = locked && b.locked;
    CHECK(locked && m.build.on() && m.store.on(), "a retail unit's walls come locked, with its build area and storefront");
    double r0 = gmap::storeRating(m);
    for (int i = 0; i < 3; i++) { gmap::Entity e; e.type = "display_case"; e.ref = "Gun"; e.pos = {-3, 0, -2.0 + i * 1.5}; m.ents.push_back(e); }
    for (const char* d : {"decor_plant", "decor_rug", "decor_poster", "decor_sign"}) { gmap::Entity e; e.type = d; e.pos = {-2, 0, 0}; m.ents.push_back(e); }
    double r1 = gmap::storeRating(m);
    std::printf("    store rating: bare %.2f, decorated %.2f\n", r0, r1);
    CHECK(r1 > r0 + 1.5 && r1 <= 5, "displays and decoration raise the store's rating");
    gmap::Map back; gmap::mapFromJson(gmap::mapToJson(m), back);
    CHECK(back.build.on() && back.brushes[0].locked && std::fabs(back.roofY - m.roofY) < 1e-9, "zones, locked walls and the roof survive saving");
    // an older career's shop becomes its first property
    career::Career old = career::newCareer(3); old.props.clear(); old.shopTier = 1;
    career::Career loaded; career::careerFromJson(career::careerToJson(old), loaded);
    CHECK(loaded.props.size() == 1 && loaded.props[0].kind == "shack", "an older career's shop (tier 1) becomes a shack");
    // the home garage is only the starter: a retail unit or warehouse moves you out of it (a shack doesn't)
    {
        career::Career g = career::newCareer(9); g.money = 500000;
        int home = g.props[0].id; g.here = home;
        career::buyProperty(g, "shack", "workshop", &why);
        bool keptWithShack = career::propertyById(g, home) != nullptr;
        career::buyProperty(g, "retail", "both", &why);
        bool gone = career::propertyById(g, home) == nullptr, moved = g.here != home && career::propertyById(g, g.here) && career::propertyById(g, g.here)->kind == "retail";
        CHECK(keptWithShack && gone && moved && g.props.size() == 2, "buying a retail unit moves you out of the garage (and into the new place); a shack doesn't");
        career::Career both = career::newCareer(9); career::Property w; w.id = 7; w.kind = "warehouse"; both.props.push_back(w);
        career::Career lb; career::careerFromJson(career::careerToJson(both), lb);
        bool noGarage = true; for (auto& q : lb.props) noGarage &= q.kind != "garage";
        CHECK(noGarage && lb.props.size() == 1, "an older save with a garage and a warehouse loses the garage");
    }
}
static void taxesAndAccessories() {
    std::printf("taxes and accessories\n");
    career::Career c = career::newCareer(41);
    career::setLocation(c, c.props[0], places::cityByName("Austin", "TX"));
    CHECK(c.props[0].address.find("Austin, TX 78705") != std::string::npos, "the garage gets a made-up street address in Austin, TX 78705");
    CHECK(std::fabs(career::taxRate(c) - 21) < 1e-9, "Texas: no state tax on profit, so 21% federal");
    career::setLocation(c, c.props[0], places::cityByName("Los Angeles", "CA"));
    CHECK(career::taxRate(c) > 29, "California adds its own");
    c.money = 100000; c.taxable = 0;
    c.taxable = 10000;
    double m0 = c.money;
    for (int d = 0; d < 8; d++) career::endDay(c);
    CHECK(c.taxesPaid > 0 && c.money < m0, "a week's profit is taxed at the week's end");
    CHECK(!career::buyAccessories(c, 1000000), "can't buy more accessories than you can pay for");
    c.money = std::max(c.money, 5000.0); c.accessories = 0;   // (the week's takings and sales are random now: a fresh start)
    CHECK(career::buyAccessories(c, 100) && c.accessories == 100, "a hundred boxes of accessories in stock");
    double before = c.money;
    for (int d = 0; d < 10; d++) career::endDay(c);
    std::printf("    accessories sold in 10 days: %d\n", 100 - c.accessories);
    CHECK(c.accessories < 100, "the store sells accessories each day");
    (void)before;
    career::Career back; career::careerFromJson(career::careerToJson(c), back);
    CHECK(back.props[0].city == c.props[0].city && back.accessories == c.accessories && std::fabs(back.taxesPaid - c.taxesPaid) < 1e-6, "location, accessories and taxes save and load");
}
static void paperworkTest() {
    std::printf("paperwork\n");
    career::Career c = career::newCareer(77);
    career::setLocation(c, c.props[0], places::cityByName("Austin", "TX"));
    career::Walkin w;
    int found = 0, flawed = 0;
    for (int i = 0; i < 400; i++) { career::endDay(c); for (auto& x : c.walkins) { if (x.trouble.empty() && x.flaws.empty() && !found) { w = x; found = 1; } if (!x.flaws.empty()) flawed++; } }
    CHECK(found, "a clean customer turns up");
    CHECK(w.idNumber.size() == 12 && w.idNumber[2] == '-', "their licence number is in the game's own format");
    c.walkins = {w};
    std::string first = w.idName.substr(0, w.idName.find(' ')), last = w.idName.substr(w.idName.rfind(' ') + 1);
    CHECK(career::submitCheck(c, w.id, last + "x", first, w.idDob, w.idNumber) == "NO MATCH", "a typo in the check system: no match, try again");
    std::string r = career::submitCheck(c, w.id, last, first, w.idDob, w.idNumber);
    CHECK(r == "PROCEED" || r == "DELAYED", "their ID's details typed in right: the check answers");
    CHECK(career::scanId(c, w.id) == "VALID", "a good ID scans as valid");
    // a form with mistakes: handed back, they fix it; sold anyway, it's on record
    career::Walkin f = w; f.id = 9001; f.flaws = {"unsigned"}; f.signedForm = false; f.checked = true; f.result = "PROCEED";
    c.walkins.push_back(f);
    CHECK(career::fixForm(c, 9001) && c.walkins.back().signedForm && c.walkins.back().flaws.empty(), "handed back, they sign it");
    career::Walkin g = w; g.id = 9002; g.flaws = {"blank"}; g.answers[3] = ' '; g.checked = true; g.result = "PROCEED"; g.hands = 0; g.budget = 1e6; g.minEnergy = g.maxEnergy = 0; g.trouble.clear();
    c.walkins.push_back(g);
    career::GunSheet sh = career::sheetOf(loadPreset("blowback")); sh.rated = true; sh.name = "P"; c.sheets["P"] = sh; c.stock["P"] = 2;
    CHECK(career::sellToWalkin(c, 9002, "P", 500) && c.badForms == 1, "sold on a form with a blank answer: it's on record");
    career::Walkin d = w; d.id = 9003; d.trouble = "fakeid"; c.walkins.push_back(d);
    CHECK(career::scanId(c, 9003) == "NOT VALID", "a fake ID doesn't scan");
    std::printf("    customers with mistakes on their form: %d\n", flawed);
    CHECK(flawed > 0, "some forms come with mistakes to catch");
    career::Career back; career::careerFromJson(career::careerToJson(c), back);
    CHECK(back.walkins.size() == c.walkins.size() && back.walkins[0].idNumber == c.walkins[0].idNumber && back.badForms == 1, "the paperwork saves and loads");
}
static void shopChecks() {
    std::printf("shopChecks\n");
    gmap::Map m = gmap::defaultWorkshop();
    CHECK(gmap::shopMissing(m).empty(), "the starting workshop has everything");
    // take the bench, the counter, the door and the start away
    std::vector<gmap::Entity> keep;
    for (auto& e : m.ents) if (e.type != "station_bench" && e.type != "shop_counter" && e.type != "shop_door" && e.type != "player_start" && e.type != "light") keep.push_back(e);
    m.ents = keep;
    CHECK(gmap::shopMissing(m).size() == 5, "missing: start, bench, counter, door, a light");
    int n = gmap::shopRepair(m);
    CHECK(n == 5, "five put back");
    CHECK(gmap::shopMissing(m).empty(), "nothing missing after the repair");
    for (auto& e : m.ents) if (e.type == "station_bench") CHECK(std::fabs(e.pos.y) < 0.05, "the bench stands on the floor");
    CHECK(gmap::shopRepair(m) == 0, "a second repair adds nothing");
}
static void npcRotate() {
    std::printf("npcRotate\n");
    NpcDef n = npcPreset("human");
    int arm = -1;
    for (int i = 0; i < (int)n.bones.size(); i++) if (n.bones[i].name == "Upper arm (left)") arm = i;
    CHECK(arm > 0, "the human has a left upper arm");
    auto before = npcPose(n);
    double ax[3] = {before[arm].z[0], before[arm].z[1], before[arm].z[2]};   // about its own front axis
    NpcDef m = n;
    npcRotateBone(m, arm, ax, 30);
    auto after = npcPose(m);
    double c = 0; for (int k = 0; k < 3; k++) c += before[arm].y[k] * after[arm].y[k];
    double dz = 0; for (int k = 0; k < 3; k++) dz += before[arm].z[k] * after[arm].z[k];
    std::printf("        (the arm turned %.1f degrees; its axis kept %.4f)\n", std::acos(std::min(1.0, c)) * 180 / 3.14159265, dz);
    CHECK(std::fabs(std::acos(std::min(1.0, c)) * 180 / 3.14159265 - 30) < 0.5 && dz > 0.9999, "turning a bone 30 degrees about an axis turns it exactly that much, about that axis");
    double tw[3] = {before[arm].y[0], before[arm].y[1], before[arm].y[2]};
    NpcDef t = n; npcRotateBone(t, arm, tw, 40);
    auto tp = npcPose(t);
    double same = 0; for (int k = 0; k < 3; k++) same += before[arm].y[k] * tp[arm].y[k];
    CHECK(same > 0.9999 && std::fabs(t.bones[arm].twist - n.bones[arm].twist) > 30, "about its own length: it only twists");
    NpcDef r = m; npcRotateBone(r, arm, ax, -30);
    auto rp = npcPose(r);
    double err = 0; for (size_t i = 0; i < rp.size(); i++) for (int k = 0; k < 3; k++) err = std::max(err, std::fabs(rp[i].b[k] - before[i].b[k]));
    CHECK(err < 0.01, "turned back, every bone is where it was");
}
static void npcDesigns() {
    std::printf("npcDesigns\n");
    for (auto& [k, label] : npcPresets()) {
        NpcDef n = npcPreset(k);
        auto P = npcPose(n);
        double low = 1e9;
        for (auto& b : P) low = std::min({low, b.a[1], b.b[1]});
        CHECK(!n.bones.empty() && low > -60, (label + ": stands on the ground, not through it").c_str());
    }
    NpcDef h = npcPreset("human");
    CHECK(std::fabs(npcHeight(h) - 1780) < 120, "the human is about a person's height");
    NpcDef back;
    CHECK(npcFromJson(npcToJson(h), back) && back.bones.size() == h.bones.size() && back.bones[3].vital == h.bones[3].vital && back.name == h.name, "an NPC is saved and read back whole");
    int n0 = (int)h.bones.size();
    npcMirrorBone(h, 4);   // the left arm (3 bones) copied
    CHECK((int)h.bones.size() == n0 + 3, "mirroring a limb copies it and everything on it");
    npcRemoveBone(h, n0);
    CHECK((int)h.bones.size() == n0, "deleting a bone takes what hangs off it too");
    double dir[3] = {0, 0, 1};   // point the left forearm straight forward
    npcAimBone(h, 5, dir);
    auto P = npcPose(h);
    CHECK(P[5].y[2] > 0.999, "dragging a bone's end points it where you drag");
}
static void mapsCarryNpcs() {
    std::printf("mapsCarryNpcs\n");
    gmap::Map m = gmap::builtinRange();
    gmap::Entity e; e.type = "npc_spawn"; e.ref = "Crawler"; e.count = 4; e.pos = {10, 0, 2}; e.yaw = 180;
    gmap::Entity g; g.type = "gun_spawner"; g.pos = {1, 0, 1};
    m.ents.push_back(e); m.ents.push_back(g);
    m.npcs = {{"Crawler", npcToJson(npcPreset("crawler"))}};
    gmap::Map back;
    CHECK(gmap::mapFromJson(gmap::mapToJson(m), back), "a map with NPCs and a gun spawner saves and loads");
    int spawns = 0, spawners = 0;
    for (auto& x : back.ents) { if (x.type == "npc_spawn" && x.ref == "Crawler" && x.count == 4) spawns++; if (x.type == "gun_spawner") spawners++; }
    CHECK(spawns == 1 && spawners == 1, "its NPC spawn (which and how many) and gun spawner come back");
    NpcDef c;
    CHECK(back.npcs.size() == 1 && npcFromJson(back.npcs[0].second, c) && c.bones.size() == npcPreset("crawler").bones.size(), "the map file carries a full copy of its NPC");
    gmap::Map old;
    CHECK(gmap::mapFromJson(gmap::mapToJson(gmap::builtinRange()), old) && old.npcs.empty(), "maps without NPCs are as before");
    // guns made for NPCs
    Design d = loadPreset("blowback");
    CHECK(!d.npcGun.on, "guns are for players unless marked");
    d.npcGun.on = true; d.npcGun.rpm = 600; d.npcGun.burst = 3; d.npcGun.spread = 4;
    Design db; designFromJson(designToJson(d), db);
    CHECK(db.npcGun.on && db.npcGun.rpm == 600 && db.npcGun.burst == 3 && db.npcGun.spread == 4, "an NPC gun keeps its rate, burst and spread");
    // the character maker
    CharLook L; L.on = true;
    NpcDef ch = characterFromLook(L);
    auto has = [&](const NpcDef& n, const std::string& nm) { for (auto& b : n.bones) if (b.name == nm) return true; return false; };
    int fingers = 0; for (auto& b : ch.bones) if (b.name.rfind("Index", 0) == 0 || b.name.rfind("Middle", 0) == 0 || b.name.rfind("Ring", 0) == 0 || b.name.rfind("Little", 0) == 0 || b.name.rfind("Thumb", 0) == 0) fingers++;
    // (0.10.23: one modelled hand everywhere, posed by its own skeleton: no finger pieces)
    CHECK(fingers == 0 && charmesh::mesh("hand"), "the maker's hands are the one modelled hand, not finger pieces");
    bool core = true; for (auto& b : npcPreset("human").bones) core &= has(ch, b.name);
    CHECK(core, "it keeps every bone a human has (the poser finds the arms and the head by name)");
    std::vector<float> earP, earN; { const NpcBone* hd0 = nullptr; for (auto& b : ch.bones) if (b.name == "Head") hd0 = &b; if (hd0) npcEar(*hd0, -1, earP, earN); }
    auto wears = [](const CharLook& l, const std::string& pc) { for (auto& p : charpaint::piecesOf(l)) if (p == pc) return true; return false; };
    CHECK(has(ch, "Eye (left)") && earP.size() > 300 && wears(L, "belt") && has(ch, "Ear cup (right)") && !has(ch, "Cap"), "a face, ears and the chosen extras");
    {   // the sculpted head (its nose, sockets, chin and lips are its own shape; the hair a shell drawn over it)
        const NpcBone* hd = nullptr; for (auto& b : ch.bones) if (b.name == "Head") hd = &b;
        bool sculpted = hd && hd->body && !has(ch, "Nose") && !has(ch, "Hair");
        // (0.10.21: measured where the measured head has them, npcFace)
        const NpcFace F = hd ? npcFace(*hd) : NpcFace{};
        const double ex = hd ? F.eyeAx * hd->r0 * hd->width : 0;
        double nose = hd ? npcHeadFront(*hd, F.noseT, 0) : 0, cheek = hd ? npcHeadFront(*hd, F.noseT, 30) : 0;
        double socket = hd ? npcHeadFront(*hd, F.eyeT, ex) : 0, brow = hd ? npcHeadFront(*hd, F.browT, ex) : 0;
        double back = 0, sideX = 0, frontZ = 0; if (hd) { npcHeadPoint(*hd, 0.5, 3.14159265, sideX, back); npcHeadPoint(*hd, 0.5, 0, sideX, frontZ); }
        std::printf("  (head: nose tip %.0f mm forward, cheek beside it %.0f, eye socket %.0f under the brow %.0f, back of the head %.0f)\n", nose, cheek, socket, brow, back);
        CHECK(sculpted && nose > cheek + 15 && socket < brow - 3 && back < 0 && frontZ > 0, "the head is sculpted: the nose stands out, the eyes sit in sockets under the brow");
    }
    L.body = "female"; L.hair = "ponytail"; L.hat = true; L.glasses = true; L.top = "tank"; L.pants = "shorts";
    NpcDef fem = characterFromLook(L);
    CHECK(!has(fem, "Bust (left)") && fem.look.body == "female" && wears(L, "hair_ponytail") && has(fem, "Cap") && has(fem, "Lens (right)"), "a female body (the chest shaped in the one-piece body, not pieces), a ponytail, a cap and glasses");
    double hip = 0, hipF = 0; for (auto& b : ch.bones) if (b.name == "Pelvis") hip = b.r1 * b.width; for (auto& b : fem.bones) if (b.name == "Pelvis") hipF = b.r1 * b.width;
    CHECK(hipF > hip * 0.95, "a female body's hips aren't narrower");
    // your own gear stays when the choices change; the look saves and loads
    NpcBone vest; vest.name = "Vest"; vest.parent = 1; vest.color = "#333333";
    for (int i = 0; i < (int)fem.bones.size(); i++) if (fem.bones[i].name == "Chest") vest.parent = i;
    fem.bones.push_back(vest);
    L.hair = "bun";
    NpcDef again = characterFromLook(L, &fem);
    // (0.10.23: the maker no longer adds gear, but an older character's own still comes along)
    CHECK(has(again, "Vest") && wears(L, "hair_bun") && !wears(L, "hair_ponytail"), "an older character's own gear stays when the choices change");
    NpcDef rt;
    CHECK(npcFromJson(npcToJson(again), rt) && rt.look.on && rt.look.body == "female" && rt.look.hair == "bun" && rt.bones.size() == again.bones.size(), "the character's choices save and load");
    NpcDef oldh; npcFromJson(npcToJson(npcPreset("human")), oldh);
    CHECK(!oldh.look.on && npcToJson(npcPreset("human")).find("\"look\"") == std::string::npos, "NPCs and older characters save as before");
    double eyeOut = 0; auto P = npcPose(ch);
    for (size_t i = 0; i < ch.bones.size(); i++) if (ch.bones[i].name == "Iris (left)") eyeOut = P[i].b[2];
    double headFront = 0; for (size_t i = 0; i < ch.bones.size(); i++) if (ch.bones[i].name == "Head") headFront = P[i].a[2] + ch.bones[i].r0 * ch.bones[i].depth * 0.9;
    CHECK(eyeOut > headFront, "the eyes sit out on the face, not inside the head");
}
// 0.10.23 (the owner's: "model the clothing so that it doesn't apply at the skin level but as a layer"): shirts and
// trousers are their own meshes over the body, cut for the look (hems, short sleeves, shorts)
// an apron hangs flat in front below the hips, and a leg stepping forward pushes it out instead of coming through
static void apronHangs() {
    std::printf("apronHangs\n");
    for (const char* body : {"male", "female"}) {
        const charmesh::Mesh* bm = charmesh::mesh(std::string(body) + "_body");
        const charmesh::Skeleton* sk = charmesh::skeleton(body);
        for (const char* kind : {"shop", "leather"}) {
            const charmesh::Mesh* am = charmesh::mesh(std::string(body) + "_apron_" + kind);
            CHECK(bm && am && sk, "the body, its apron and skeleton are there");
            if (!bm || !am || !sk) return;
            const charmesh::BoneAt* th = charmesh::boneAt(*sk, "Thigh (right)");
            const charmesh::BoneAt* kn = charmesh::boneAt(*sk, "Shin (right)");
            if (!th || !kn) return;
            // flat: front-facing corners at one height, well below the hips, are all equally far forward
            double worst = 0;
            int rows = 0;
            {
                std::vector<std::pair<double, double>> yz;   // (front-facing corners well below the hips: height, forward)
                for (int v = 0; v < am->corners(); v++) {
                    const float* p = &am->pos[(size_t)v * 3];
                    if (p[1] < kn->a[1] + 60 || p[1] > th->a[1] - 120 || std::fabs(am->nrm[(size_t)v * 3 + 2]) < 0.9f || std::fabs(p[0]) > 160) continue;
                    yz.push_back({p[1], p[2]});
                }
                std::sort(yz.begin(), yz.end());
                for (size_t i = 0; i < yz.size();) {   // (a row: corners within 3 mm of each other's height)
                    size_t j = i + 1;
                    double lo = yz[i].second, hi = lo;
                    while (j < yz.size() && yz[j].first - yz[j - 1].first < 3) { lo = std::min(lo, yz[j].second); hi = std::max(hi, yz[j].second); j++; }
                    if (j - i >= 3) { worst = std::max(worst, hi - lo); rows++; }
                    i = j;
                }
            }
            CHECK(rows >= 3 && worst < 4, (std::string(body) + " " + kind + " apron: flat across below the hips (" + std::to_string(rows) + " heights, " + std::to_string(worst) + " mm)").c_str());
            // a stride: the right thigh swung 35 degrees forward about the hip (its shin with it)
            auto bonesFor = [&](const charmesh::Mesh& m) {
                std::vector<charmesh::Xf> out(m.bones.size());
                const double a = 35 * M_PI / 180, c = std::cos(a), sn = std::sin(a);
                for (size_t i = 0; i < m.bones.size(); i++) {
                    if (m.bones[i] != "Thigh (right)" && m.bones[i] != "Shin (right)" && m.bones[i] != "Foot (right)") continue;
                    charmesh::Xf f;   // (about the x axis through the hip: down turns forward)
                    f.r[4] = c; f.r[5] = sn; f.r[7] = -sn; f.r[8] = c;
                    const double* h = th->a;
                    f.t[0] = 0; f.t[1] = h[1] - (c * h[1] + sn * h[2]); f.t[2] = h[2] - (-sn * h[1] + c * h[2]);
                    out[i] = f;
                }
                return out;
            };
            std::vector<float> bp, bn, ap, an;
            charmesh::skin(*bm, bonesFor(*bm), bp, bn);
            const auto legs = charmesh::legCorners(*bm);
            std::vector<float> legPts;
            for (size_t v = 0; v < legs.size(); v++) if (legs[v]) legPts.insert(legPts.end(), bp.begin() + v * 3, bp.begin() + v * 3 + 3);
            const auto ab = bonesFor(*am);
            charmesh::skin(*am, ab, ap, an);
            // leg corners in front of the apron: under its front corners (within 15 mm across and up), further forward
            auto through = [&](const std::vector<float>& P) {
                int n = 0;
                for (size_t i = 0; i + 2 < legPts.size(); i += 3) {
                    double front = -1e9;
                    for (int v = 0; v < am->corners(); v++) {
                        if (am->pos[(size_t)v * 3 + 1] > th->a[1] || std::fabs(am->nrm[(size_t)v * 3 + 2]) < 0.5f) continue;
                        if (std::fabs(P[(size_t)v * 3] - legPts[i]) < 15 && std::fabs(P[(size_t)v * 3 + 1] - legPts[i + 1]) < 15) front = std::max(front, (double)P[(size_t)v * 3 + 2]);
                    }
                    if (front > -1e8 && legPts[i + 2] > front) n++;
                }
                return n;
            };
            const int before = through(ap);
            charmesh::clearLegs(*am, *sk, ab, ap, legPts, charmesh::neighbours(*am));
            const int after = through(ap);
            CHECK(before > 0 && after == 0, (std::string(body) + " " + kind + " apron: a knee stepping forward pushes it out (" + std::to_string(before) + " leg corners through it, then " + std::to_string(after) + ")").c_str());
        }
    }
}

static void clothesLayers() {
    std::printf("clothesLayers\n");
    for (const char* body : {"male", "female"}) {
        const charmesh::Mesh* bm = charmesh::mesh(std::string(body) + "_body");
        CHECK(bm != nullptr, "the body model is there");
        if (!bm) return;
        CharLook L; L.on = true; L.body = body;
        bool all = true;
        for (auto& t : charpaint::tops()) {
            L.top = t.id;
            bool top = false, trousers = false;
            for (auto& pc : charpaint::piecesOf(L)) {
                const charmesh::Mesh* m = charmesh::mesh(std::string(body) + "_" + charpaint::pieceMesh(pc));
                if (!m) { all = false; std::printf("  %s: no mesh for %s\n", t.id, pc.c_str()); continue; }
                top |= pc.rfind("top_", 0) == 0; trousers |= pc == "trousers";
            }
            all &= top && trousers;
        }
        CHECK(all, (std::string(body) + ": every top is a shirt layer over trousers, each with its mesh").c_str());
        // how far a mesh's corners reach: down, and out to the side
        auto low = [](const charmesh::Mesh& m) { double y = 1e9; for (int v = 0; v < m.corners(); v++) y = std::min(y, (double)m.pos[(size_t)v * 3 + 1]); return y; };
        auto wide = [](const charmesh::Mesh& m) { double x = 0; for (int v = 0; v < m.corners(); v++) x = std::max(x, std::fabs((double)m.pos[(size_t)v * 3])); return x; };
        const charmesh::Mesh* crew = charmesh::mesh(std::string(body) + "_top_crew");
        const charmesh::Mesh* tr = charmesh::mesh(std::string(body) + "_trousers");
        L.top = "longsleeve"; L.belt = false;
        charmesh::Mesh lng = charpaint::dressPiece(L, "top_crew", *crew, *bm);
        L.top = "tshirt";
        charmesh::Mesh tee = charpaint::dressPiece(L, "top_crew", *crew, *bm);
        L.belt = true;
        charmesh::Mesh tucked = charpaint::dressPiece(L, "top_crew", *crew, *bm);
        std::printf("  %s: shirt reaches %.0f mm out (T-shirt %.0f), hem at %.0f (tucked %.0f, as made %.0f)\n", body, wide(lng), wide(tee), low(tee), low(tucked), low(*crew));
        CHECK(wide(tee) < wide(lng) - 80, (std::string(body) + ": a T-shirt's sleeves are cut short").c_str());
        CHECK(low(lng) > low(*crew) + 40 && low(tucked) > low(tee) + 20, (std::string(body) + ": the hem is cut, higher when tucked in").c_str());
        L.pants = "shorts";
        charmesh::Mesh sh = charpaint::dressPiece(L, "trousers", *tr, *bm);
        L.pants = "jeans";
        charmesh::Mesh jn = charpaint::dressPiece(L, "trousers", *tr, *bm);
        std::printf("  %s: trousers to %.0f mm off the ground, shorts to %.0f\n", body, low(jn), low(sh));
        CHECK(low(sh) > low(jn) + 250 && sh.idx.size() < jn.idx.size(), (std::string(body) + ": shorts are the trousers cut above the knee").c_str());
        // the clothes stand off the body: each shirt corner on the trunk is outside the skin
        int inside = 0, tested = 0;
        for (int v = 0; v < crew->corners(); v += 7) {
            const float* p = &crew->pos[(size_t)v * 3];
            if (charmesh::weightOf(*crew, v, {"Upper arm (left)", "Forearm (left)", "Hand (left)", "Upper arm (right)", "Forearm (right)", "Hand (right)"}) > 0.2) continue;
            double best = 1e18; int bi = -1;
            for (int u = 0; u < bm->corners(); u++) {
                const float* q = &bm->pos[(size_t)u * 3];
                const double d = (p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]);
                if (d < best) { best = d; bi = u; }
            }
            const float* q = &bm->pos[(size_t)bi * 3]; const float* n = &bm->nrm[(size_t)bi * 3];
            tested++;
            if ((p[0] - q[0]) * n[0] + (p[1] - q[1]) * n[1] + (p[2] - q[2]) * n[2] < -1.0) inside++;
        }
        std::printf("  %s: %d of %d shirt corners tested are under the skin\n", body, inside, tested);
        CHECK(tested > 100 && inside * 50 < tested, (std::string(body) + ": the shirt is a layer over the skin").c_str());
    }
    CharLook L; L.on = true; L.top = "openflannel";
    bool under = false, open = false;
    for (auto& pc : charpaint::piecesOf(L)) { under |= pc == "top_crew#under"; open |= pc == "top_open"; }
    CHECK(under && open, "an open flannel is worn over a T-shirt");
    NpcDef n = characterFromLook(L), b;
    CHECK(npcToJson(n).find("underColor") == std::string::npos, "the T-shirt's colour isn't saved until it's changed");
    n.look.underColor = "#202020";
    CHECK(npcFromJson(npcToJson(n), b) && b.look.underColor == "#202020", "a changed T-shirt colour saves and loads");
}
static void npcsAlive() {
    std::printf("npcsAlive\n");
    gmap::Map m; m.brushes.push_back(gmap::makeBox({-50, -1, -50}, {50, 0, 50}, 0));   // a flat floor
    unsigned rng = 1;
    std::vector<npcai::Event> ev;
    gmap::V3 youFeet{10, 0, 0}, youEye{10, 1.62, 0};
    // a chaser: it sees you, walks to you, hits you
    NpcDef h = npcPreset("human"); h.behaviour = "chase"; h.attack = "melee"; h.reach = 1.2; h.damage = 25;
    std::vector<npcai::Actor> A{npcai::spawn(h, {0, 0, 0}, 0, nullptr)};
    double meleeAt = -1, d0 = 10;
    for (int k = 0; k < 600 && meleeAt < 0; k++) {
        ev.clear(); npcai::think(A, m, youEye, youFeet, true, 1.0 / 60, ev, rng);
        for (auto& e : ev) if (e.kind == npcai::Event::Melee) meleeAt = k / 60.0;
    }
    double d1 = gmap::len(gmap::V3{youFeet.x - A[0].body.feet.x, 0, youFeet.z - A[0].body.feet.z});
    std::printf("  (walked from %.0f m to %.1f m, first blow after %.1f s)\n", d0, d1, meleeAt);
    CHECK(A[0].aware && d1 < 1.3, "a chasing NPC sees you and walks up to you");
    CHECK(meleeAt > 0 && meleeAt < 9, "and strikes when you're in reach");
    // a wall between: it doesn't see you
    gmap::Map walled = m; walled.brushes.push_back(gmap::makeBox({4, 0, -10}, {4.5, 4, 10}, 0));
    std::vector<npcai::Actor> B{npcai::spawn(h, {0, 0, 0}, 0, nullptr)};
    for (int k = 0; k < 120; k++) { ev.clear(); npcai::think(B, walled, youEye, youFeet, true, 1.0 / 60, ev, rng); }
    CHECK(!B[0].aware, "with a wall in between it doesn't notice you");
    // but a gunshot carries: it hears you and comes round the wall's end
    gmap::Map shortWall = m; shortWall.brushes.push_back(gmap::makeBox({4, 0, -2}, {4.5, 4, 2}, 0));
    std::vector<npcai::Actor> B2{npcai::spawn(h, {0, 0, 0}, 0, nullptr)};
    npcai::hear(B2, youFeet, 50);
    bool struck = false;
    for (int k = 0; k < 900 && !struck; k++) { ev.clear(); npcai::think(B2, shortWall, youEye, youFeet, true, 1.0 / 60, ev, rng); for (auto& e : ev) if (e.kind == npcai::Event::Melee) struck = true; }
    std::printf("  (heard a shot, went round a 4 m wall: %s, ended %.1f m away)\n", struck ? "struck" : "didn't reach", gmap::len(youFeet - B2[0].body.feet));
    CHECK(struck, "it hears a gunshot and walks round what's in its way to reach you");
    // a shooter with a gun made for NPCs
    Design g = loadPreset("tilting"); g.npcGun.on = true; g.npcGun.rpm = 300; g.npcGun.burst = 3;
    NpcDef s = npcPreset("human"); s.behaviour = "stand"; s.attack = "ranged"; s.reach = 40;
    std::vector<npcai::Actor> C{npcai::spawn(s, {0, 0, 0}, 0, &g)};
    int shots = 0;
    for (int k = 0; k < 300; k++) { ev.clear(); npcai::think(C, m, youEye, youFeet, true, 1.0 / 60, ev, rng); for (auto& e : ev) if (e.kind == npcai::Event::Shot) shots++; }
    std::printf("  (%d shots in 5 s)\n", shots);
    CHECK(shots >= 6 && shots <= 25, "an NPC with a gun shoots at you in bursts");
    // damage: a 9 mm in the chest, and in the head
    double body = npcai::bulletDamage(0.00745, 360, false, 0), head = npcai::bulletDamage(0.00745, 360, true, 0);
    std::printf("  (9 mm: %.0f to the body, %.0f to the head)\n", body, head);
    CHECK(body > 15 && body < 40 && std::fabs(head - body * 3) < 1e-6, "damage follows the bullet's energy, weak spots x3");
    CHECK(npcai::bulletDamage(0.004, 940, false, 0.5) < npcai::bulletDamage(0.004, 940, false, 0), "armour stops its share");
    npcai::Actor v = npcai::spawn(h, {0, 0, 0}, 0, nullptr);
    bool killed = false;
    for (int k = 0; k < 10 && !killed; k++) killed = npcai::hurt(v, body, {1, 0, 0});
    CHECK(killed && v.dead, "enough hits kill it");
    std::vector<npcai::Actor> D{v};
    for (int k = 0; k < 60; k++) { ev.clear(); npcai::think(D, m, youEye, youFeet, true, 1.0 / 60, ev, rng); }
    double top = 0; for (auto& b : npcai::bones(D[0])) top = std::max({top, b.a.y, b.b.y});
    CHECK(top < 0.6, "and it falls down");
}
static void npcPaths() {
    std::printf("npcPaths\n");
    NpcDef h = npcPreset("human"); h.behaviour = "chase"; h.attack = "melee"; h.reach = 1.2; h.speed = 2.5;
    gmap::Map floor; floor.brushes.push_back(gmap::makeBox({-30, -1, -30}, {30, 0, 30}, 0));
    // run until it strikes (or time runs out); where it ended
    auto chase = [&](const gmap::Map& m, gmap::V3 start, gmap::V3 you, double secs, bool useNav, bool& struck) {
        std::vector<npcai::Actor> A{npcai::spawn(h, start, 0, nullptr)};
        nav::Cache C; unsigned rng = 3; std::vector<npcai::Event> ev; struck = false;
        for (int k = 0; k < secs * 60 && !struck; k++) {
            if (k % 120 == 0) npcai::hear(A, you, 100);   // (you keep shooting)
            ev.clear();
            npcai::think(A, m, you + gmap::V3{0, 1.62, 0}, you, true, 1.0 / 60, ev, rng, useNav ? &C : nullptr);
            for (auto& e : ev) if (e.kind == npcai::Event::Melee) struck = true;
        }
        return A[0].body.feet;
    };
    // a long wall with the way round at one end: it has to walk 14 m away from you first
    gmap::Map wall = floor;
    wall.brushes.push_back(gmap::makeBox({4, 0, -20}, {4.4, 3, 12}, 0));
    bool struck = false, struckNav = false;
    chase(wall, {0, 0, 0}, {9, 0, 0}, 30, false, struck);
    chase(wall, {0, 0, 0}, {9, 0, 0}, 30, true, struckNav);
    std::printf("  (a 32 m wall between: without paths %s, with paths %s)\n", struck ? "reached you" : "stuck", struckNav ? "reached you" : "stuck");
    CHECK(struckNav, "it finds the way round a long wall");
    // a U: the way out is behind it
    gmap::Map cup = floor;
    cup.brushes.push_back(gmap::makeBox({3, 0, -4}, {3.4, 3, 4}, 0));
    cup.brushes.push_back(gmap::makeBox({-6, 0, -4.4}, {3.4, 3, -4}, 0));
    cup.brushes.push_back(gmap::makeBox({-6, 0, 4}, {3.4, 3, 4.4}, 0));
    chase(cup, {0, 0, 0}, {8, 0, 0}, 30, false, struck);
    chase(cup, {0, 0, 0}, {8, 0, 0}, 30, true, struckNav);
    std::printf("  (in a dead end, you beyond its far wall: without paths %s, with paths %s)\n", struck ? "reached you" : "stuck", struckNav ? "reached you" : "stuck");
    CHECK(struckNav, "and out of a dead end, backwards");
    // upstairs: a platform 2.4 m up, stairs at one end
    gmap::Map up = floor;
    up.brushes.push_back(gmap::makeBox({6, 0, -3}, {10, 2.4, 5}, 0));
    for (auto& b : gmap::makeStairs({1, 0, 3.2}, {6, 2.4, 5}, 12, 0, 0)) up.brushes.push_back(b);
    gmap::V3 end = chase(up, {0, 0, -2}, {8, 2.4, 0}, 30, true, struckNav);
    std::printf("  (you upstairs: it ended at height %.2f m)\n", end.y);
    CHECK(struckNav && end.y > 2.0, "it climbs the stairs to reach you upstairs");
    // you on a box it can't climb: it comes as close as it can and waits
    gmap::Map box = floor;
    box.brushes.push_back(gmap::makeBox({6, 0, -1}, {8, 2, 1}, 0));
    end = chase(box, {0, 0, 0}, {7, 2, 0}, 12, true, struckNav);
    double gap = std::hypot(end.x - 7, end.z);
    std::printf("  (you on a 2 m box: it waits %.1f m from you)\n", gap);
    CHECK(gap < 2.0, "out of reach, it waits as close as it can get");
    // down: it steps off a ledge to come to you
    gmap::Map ledge = floor;
    ledge.brushes.push_back(gmap::makeBox({-4, 0, -4}, {4, 1.5, 4}, 0));
    end = chase(ledge, {0, 1.5, 0}, {9, 0, 0}, 20, true, struckNav);
    CHECK(struckNav, "it drops off a ledge to reach you below");
    // the grids are quick to make: the practice range
    auto t0 = std::chrono::steady_clock::now();
    nav::Grid G = nav::build(gmap::builtinRange(), {0.2, 1.8, 0.45});
    double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
    std::printf("  (practice range grid: %zu spots, %.0f ms)\n", G.nodes(), ms);
    CHECK(G.nodes() > 20000 && ms < 2000, "a map's path grid takes moments to make");
    // a crowd: the limit's worth of NPCs chasing you round the practice range stays quick
    {
        gmap::Map R = gmap::builtinRange();
        std::vector<npcai::Actor> A;
        for (int i = 0; i < npcai::NPC_LIMIT; i++) A.push_back(npcai::spawn(h, {15.0 + (i % 10) * 3, 0, -9.0 + (i / 10) * 2}, 180, nullptr));
        nav::Cache C; unsigned rng = 1; std::vector<npcai::Event> ev;
        for (auto& a : A) C.get(R, npcai::agentOf(a));
        double total = 0;
        for (int k = 0; k < 300; k++) {
            auto t1 = std::chrono::steady_clock::now();
            ev.clear(); npcai::think(A, R, {-3, 1.62, 0}, {-3, 0, 0}, true, 1.0 / 60, ev, rng, &C);
            total += std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t1).count();
        }
        std::printf("  (%d NPCs chasing you: %.2f ms a frame)\n", npcai::NPC_LIMIT, total / 300);
        CHECK(total / 300 < 8, "the most NPCs a map can have think and move in well under a frame");
    }
}
static void armFreedom() {
    std::printf("armFreedom\n");
    Design d = loadPreset("boltaction");
    AnimKey k1; k1.t = 0.6; k1.firing = d.pose.firing; k1.support = d.pose.support;
    k1.support.on = false; k1.support.free = true; k1.support.pos[0] = -120; k1.support.pos[1] = -470; k1.support.pos[2] = -170; k1.support.twist = 30;
    k1.firing.elbow = 40; k1.firing.dz = 6;
    AnimKey k2 = k1; k2.t = 1.3; k2.support = d.pose.support;
    Animation an; an.keys = {k1, k2};
    Design placed = d; placed.pose.support = k1.support; placed.pose.firing = k1.firing;
    Design r;
    CHECK(designFromJson(designToJson(placed, true), r), "a gun with placed hands loads");
    const Pose& rk = r.pose;
    CHECK(rk.support.free && !rk.support.on && rk.support.pos[1] == -470 && rk.support.twist == 30, "a hand placed off the gun keeps its place and roll");
    CHECK(rk.firing.elbow == 40 && rk.firing.dz == 6 && rk.firing.on, "the elbow's swing and the hand's lift are kept");
    AnimHands h = animAt(d, an, 0.3);
    CHECK(h.uS > 0 && h.uS < 1 && h.toS.free, "on its way off the gun, the support hand is between the gun and its place");
    CHECK(h.firing.elbow > 0 && h.firing.elbow < 40, "the elbow swings smoothly toward its key");
    // older blueprints: no new fields, nothing changes
    Design old = loadPreset("boltaction"), o2;
    designFromJson(designToJson(old, true), o2);
    CHECK(o2.pose.firing.elbow == 0 && o2.pose.firing.twist == 0 && o2.pose.firing.dz == 0 && !o2.pose.support.free, "older poses load unchanged");
}
static void cartridgeSharing() {
    std::printf("cartridgeSharing\n");
    Cartridge c = cartridgePresets()[0];
    c.name = "Test round"; c.velocity = 433; c.nose = "spitzer"; c.custom = {{1, 2}, {3, 4}};
    std::string code = cartridgeShareCode(c);
    std::printf("  (share code: %zu characters)\n", code.size());
    Cartridge a, b, d;
    CHECK(cartridgeFromText(code, a) && a.name == "Test round" && a.velocity == 433 && a.custom.size() == 2, "a share code brings the cartridge back exactly");
    CHECK(cartridgeFromText("  " + code + "\n", d) && d.name == c.name, "with spaces round it too (pasted from a message)");
    CHECK(cartridgeFromText(cartridgeFileText(c), b) && b.nose == c.nose && b.bulletMass == c.bulletMass, "an exported file brings it back");
    Cartridge x;
    CHECK(!cartridgeFromText("GS3D-CART1:notacode!!", x) && !cartridgeFromText("hello", x), "anything else isn't taken for a cartridge");
}
static void controlButtons() {
    std::printf("controlButtons\n");
    // a frame, and a button on a short track: it can only slide 4 mm forward from where it sits
    auto make = [](double dir) {
        Design d;
        BodyDef f; f.id = "frame"; f.name = "Frame"; f.fixed = true; f.layer = "B"; f.pts = {{-50, -50}, {50, -50}, {50, 50}, {-50, 50}}; fixShape(f);
        BodyDef b; b.id = "btn"; b.name = "Bolt release"; b.layer = "A"; b.pts = {{0, 0}, {10, 0}, {10, 6}, {0, 6}}; b.thick = 4; fixShape(b);
        b.ctrl = "button"; b.key = "k1"; b.ctrlPt = {5, 3}; b.ctrlDir = dir; b.ctrlForce = 25;
        JointDef j; j.type = "track"; j.a = "btn"; j.b = "frame"; j.p = {5, 3}; j.path = {{5, 3}, {9, 3}}; j.lockRot = true;
        d.bodies = {f, b}; d.joints = {j};
        return d;
    };
    double td = 0;
    Design d0 = make(180);
    CHECK(trackDirection(d0, "btn", td) && std::fabs(td) < 1e-9, "a button's track tells which way it's pushed (forward here)");
    auto press = [](const Design& d) {
        auto S = sim::build(d);
        sim::run(*S, 0.05);
        sim::Body* B = S->find("btn");
        double x0 = B->x;
        sim::setKey(*S, "k1", true);
        sim::run(*S, 0.4);
        double moved = (B->x - x0) * 1000;
        double held = 0, along = 0;
        for (auto& p : S->pushers) if (p.key == "k1") { held = p.heldT; along = p.moved * 1000; }
        return std::array<double, 3>{moved, held, along};
    };
    auto wrong = press(d0), right = press(make(td));
    std::printf("    pushed back: moved %.2f mm; pushed along its track: moved %.2f mm\n", wrong[0], right[0]);
    CHECK(std::fabs(wrong[0]) < 0.3 && wrong[1] > 0.35 && wrong[2] < 0.3, "pushed a way it can't go, the key does nothing (and the game can tell)");
    CHECK(right[0] > 3.5, "pushed along its track, the key slides it all the way");
}

// Mirrored cuts: the same shape, the other way round, and mirroring twice gives the cut back
static void mirroredCuts() {
    std::printf("Mirrored cuts\n");
    CarveDef r; r.shape = "rect"; r.at = {131, -3}; r.atZ = 10; r.dx = 0; r.dy = 0; r.dz = -1; r.spin = -13; r.w = 3; r.h = 15.5; r.depth = 0.7;
    CarveDef l = carve::mirrored(r, 2, 0);
    CHECK(std::fabs(l.atZ + 10) < 1e-9 && std::fabs(l.dz - 1) < 1e-9 && std::fabs(std::remainder(l.spin - 13, 180)) < 1e-6,   // (a rectangle turned half round is the same rectangle)
          "a slit on the right, mirrored across: the same slit on the left (as drawn by hand on the SOG P300)");
    for (const char* shape : {"rect", "tri", "half", "circle", "cove"})
        for (int axis = 0; axis < 3; axis++) {
            CarveDef c; c.shape = shape; c.at = {40, 12}; c.atZ = 3; c.dx = 0.3; c.dy = -0.4; c.dz = -std::sqrt(0.75); c.spin = 27; c.w = 8; c.h = 5;
            CarveDef m = carve::mirrored(c, axis, axis == 2 ? 0 : 25);
            // every outline point of the mirror is the reflection of an outline point of the original
            auto pts = [](const CarveDef& k) {
                carve::P3 u, v, d; carve::frame(k, u, v, d); std::vector<carve::P3> o;
                for (auto& q : carve::shape2D(k, 24)) o.push_back(carve::P3{k.at.x, k.at.y, k.atZ} + u * q.x + v * q.y);
                return o;
            };
            auto a = pts(c), b = pts(m);
            double worst = 0;
            for (auto& q : a) {
                carve::P3 rq = q;
                if (axis == 0) rq.x = 50 - q.x; else if (axis == 1) rq.y = 50 - q.y; else rq.z = -q.z;
                double best = 1e9;
                for (auto& w : b) best = std::min(best, std::sqrt((w.x - rq.x) * (w.x - rq.x) + (w.y - rq.y) * (w.y - rq.y) + (w.z - rq.z) * (w.z - rq.z)));
                worst = std::max(worst, best);
            }
            CarveDef back = carve::mirrored(m, axis, axis == 2 ? 0 : 25);
            bool same = std::fabs(back.at.x - c.at.x) < 1e-9 && std::fabs(back.at.y - c.at.y) < 1e-9 && std::fabs(back.atZ - c.atZ) < 1e-9 &&
                        std::fabs(back.dx - c.dx) < 1e-9 && std::fabs(back.dy - c.dy) < 1e-9 && std::fabs(back.dz - c.dz) < 1e-9 &&
                        std::fabs(std::remainder(back.spin - c.spin, 360)) < 1e-6;
            if (worst > 1e-6 || !same) CHECK(false, (std::string(shape) + " mirrored on axis " + std::to_string(axis) + ": the exact reflection, and back again").c_str());
        }
    CHECK(true, "every shape, mirrored on X, Y and Z, is the exact reflection, and mirroring twice gives it back");
}

// Picatinny rails and attachment points: real slots at the standard spacing, kept on save, and old blueprints unchanged
static void railsAndMounts() {
    std::printf("Rails and attachment points\n");
    BodyDef r = mounts::makeRail({0, 0}, {100, 0}, 0, 0);
    auto sl = mounts::railSlots(r);
    int slots = 0; for (auto& c : r.carves) if (c.name == "Slot") slots++;
    CHECK(sl.size() == 10 && slots == 10 && std::fabs(sl[1] - sl[0] - 10.01) < 1e-9, "a 100 mm rail: 10 slots, 10.01 mm apart (MIL-STD-1913)");
    bool along = true, onTop = true;
    for (auto& c : r.carves) if (c.name == "Slot") {
        carve::P3 u, v, d; carve::frame(c, u, v, d);
        if (std::fabs(std::fabs(u.x) - 1) > 1e-6) along = false;          // its width runs along the rail
        if (std::fabs(c.at.y + 9.4) > 1e-9 || d.y < 0.99) onTop = false;   // cut from the top face, straight down
    }
    CHECK(along && onTop, "the slots are cut across the top, straight down");
    double ymin = 1e9, ymax = -1e9; for (auto& p : r.pts) { ymin = std::min(ymin, p.y); ymax = std::max(ymax, p.y); }
    CHECK(std::fabs(ymin + 9.4) < 1e-9 && std::fabs(ymax) < 1e-9 && std::fabs(r.thick - 21.2) < 1e-9, "the bar: 21.2 mm wide, 9.4 mm tall, standing on the line drawn");
    BodyDef angled = mounts::makeRail({0, 0}, {60, -60}, 0, 0);
    bool alongA = true;
    for (auto& c : angled.carves) if (c.name == "Slot") { carve::P3 u, v, d; carve::frame(c, u, v, d); if (std::fabs(std::fabs((u.x - u.y) * std::sqrt(0.5)) - 1) > 1e-6) alongA = false; }
    CHECK(alongA, "a rail drawn at an angle: its slots still run across it");
    BodyDef base; base.z = 0; base.thick = 30;
    BodyDef side = mounts::makeRail({0, 20}, {80, 20}, 2, mounts::sideRailZ(base, 2));
    CHECK(std::fabs(side.z - (15 + 4.7)) < 1e-9 && std::fabs(side.thick - 9.4) < 1e-9, "a side rail lies flat against the part's right side");
    Design d = loadPreset("bolt");
    BodyDef rr = mounts::makeRail({20, -30}, {120, -30}, 0, 0); rr.id = "rail1"; rr.rail.base = "x";
    MountDef m; m.type = "Bayonet lug"; m.at = {200, 10}; m.atZ = 0; m.nx = 0; m.ny = 1; m.nz = 0; m.spin = 15;
    rr.mounts.push_back(m);
    d.bodies.push_back(rr);
    Design back;
    bool ok = designFromJson(designToJson(d), back);
    const BodyDef* b2 = nullptr; for (auto& b : back.bodies) if (b.id == "rail1") b2 = &b;
    CHECK(ok && b2 && b2->rail.on && b2->rail.face == 0 && b2->rail.base == "x" && b2->mounts.size() == 1 && b2->mounts[0].type == "Bayonet lug" && std::fabs(b2->mounts[0].spin - 15) < 1e-9,
          "rails and attachment points are saved with the gun");
    Design plain = loadPreset("bolt");
    CHECK(designToJson(plain).find("\"rail\"") == std::string::npos && designToJson(plain).find("\"mounts\"") == std::string::npos, "guns without them save as before");
    {   // a rail welded on top of the bolt action's receiver: the gun works just the same
        Design g = loadPreset("boltaction");
        BodyDef top = mounts::makeRail({-60, 9}, {100, 9}, 0, 0); top.id = "railtop"; top.rail.base = "rcv"; top.fixed = true;
        g.bodies.push_back(top); weldParts(g, "railtop", "rcv");
        sim::ReliabilityOptions o; o.rounds = 5;
        auto R0 = sim::runReliability(loadPreset("boltaction"), o), R1 = sim::runReliability(g, o);
        CHECK(R1.fired == R0.fired && R1.fired > 0, "a rail on the receiver: the bolt action still feeds and fires as before");
    }
    mounts::regenRail(rr);
    CHECK(rr.id == "rail1" && rr.mounts.size() == 1 && rr.rail.base == "x", "rebuilding a rail keeps what's attached to it");
}

// Attachments: saved apart from guns' data, read back whole; worked-out mount spot and lenses
static void attachmentsData() {
    std::printf("Attachments\n");
    Design a; a.name = "Red dot";
    BodyDef body; body.id = "b"; body.pts = {{0, -30}, {40, -30}, {40, 0}, {0, 0}}; body.thick = 25; a.bodies.push_back(body);
    a.attach.on = true; a.attach.job = "optic"; a.attach.mount = "Picatinny"; a.attach.clamp = 25;
    a.attach.optic.kind = "reflex";
    autoAttach(a);
    CHECK(std::fabs(a.attach.at.x - 20) < 1e-9 && std::fabs(a.attach.at.y) < 1e-9, "where it mounts: worked out as the middle of its underside");
    CHECK(std::fabs(a.attach.optic.rear.x) < 1e-9 && std::fabs(a.attach.optic.front.x - 40) < 1e-9 && std::fabs(a.attach.optic.rear.y + 15) < 1e-9, "its lenses: worked out at its ends, through its longest part");
    CHECK(!a.attach.optic.reticle.empty(), "a reflex sight starts with a dot and ring");
    a.attach.optic.reticle.push_back({0, -1, 0, 1, 0, 0.2});
    a.attach.optic.mag = 4; a.attach.optic.magMax = 12; a.attach.optic.ffp = true;
    Design b;
    bool ok = designFromJson(designToJson(a), b);
    CHECK(ok && b.attach.on && b.attach.job == "optic" && std::fabs(b.attach.clamp - 25) < 1e-9 && b.attach.optic.reticle.size() == a.attach.optic.reticle.size() &&
          std::fabs(b.attach.optic.magMax - 12) < 1e-9 && b.attach.optic.ffp, "an attachment saves and loads whole (job, mount, optic, reticle)");
    Design g = loadPreset("boltaction");
    CHECK(designToJson(g).find("\"attachment\"") == std::string::npos, "guns save as before");
    // lights, lasers, bayonets: their settings save and load; a loadout keeps what's switched off
    Design l = a; l.attach.job = "light"; l.attach.beamDeg = 30; l.attach.lumens = 1200; l.attach.optic.lensSet = true; l.attach.optic.front = {55, -12};
    Design l2;
    ok = designFromJson(designToJson(l), l2);
    CHECK(ok && std::fabs(l2.attach.beamDeg - 30) < 1e-9 && std::fabs(l2.attach.lumens - 1200) < 1e-9 && l2.attach.optic.lensSet && std::fabs(l2.attach.optic.front.x - 55) < 1e-9,
          "a light keeps its beam width, brightness and beam line");
    CHECK(beamColorOf(l2.attach) == 0xFFF2DCFFu, "a light shines warm white unless coloured");
    Design z = a; z.attach.job = "laser"; z.attach.beamColor = 0x30FF50FFu;
    Design z2; designFromJson(designToJson(z), z2);
    CHECK(beamColorOf(z2.attach) == 0x30FF50FFu, "a laser keeps its colour");
    Design k = a; k.attach.job = "bayonet"; k.attach.stab = 70;
    Design k2; designFromJson(designToJson(k), k2);
    CHECK(std::fabs(k2.attach.stab - 70) < 1e-9, "a bayonet keeps its stab damage");
    std::vector<fit::Item> its(2); its[0].file = "Light"; its[0].on = false; its[1].file = "Dot";
    std::string lj = fit::loadoutToJson("Gun", its), gn;
    std::vector<fit::LoadoutEntry> es;
    CHECK(fit::loadoutFromJson(lj, gn, es) && es.size() == 2 && !es[0].on && es[1].on, "a loadout keeps which attachments are switched off");
}

// Fitting attachments: where they sit, and every reason one may not go there
static void fittingAttachments() {
    std::printf("Fitting attachments\n");
    Design gun = loadPreset("boltaction");
    BodyDef rail = mounts::makeRail({-60, 9}, {100, 9}, 0, 0); rail.id = "rail1"; rail.rail.base = "rcv"; rail.fixed = true;
    gun.bodies.push_back(rail); weldParts(gun, "rail1", "rcv");
    MountDef lug; lug.type = "Bayonet lug"; lug.at = {395, 27}; lug.nx = 0; lug.ny = 1; lug.nz = 0;
    gun.bodies[gun.bodyIndex("barrel")].mounts.push_back(lug);
    Design dot; dot.name = "Red dot";
    { BodyDef h; h.id = "h"; h.pts = {{0, -38}, {45, -38}, {45, -10}, {0, -10}}; h.thick = 30; dot.bodies.push_back(h);
      BodyDef b; b.id = "b"; b.pts = {{8, -10}, {40, -10}, {40, 0}, {8, 0}}; b.thick = 24; dot.bodies.push_back(b); }
    dot.attach.on = true; dot.attach.job = "optic"; dot.attach.clamp = 22; autoAttach(dot);
    std::vector<fit::Item> items;
    auto ss = fit::sites(gun, items);
    const fit::Site* rs = nullptr; const fit::Site* ls = nullptr;
    int mounts = 0;
    for (auto& x : ss) { if (x.mag) continue; mounts++; if (x.rail) rs = &x; else ls = &x; }   // (0.10.6: its magazine is a site too)
    CHECK(rs && ls && mounts == 2, "the gun offers its rail and its bayonet lug");
    double mid = fit::snapAlong(*rs, 80);
    fit::Xf xf = fit::place(dot, *rs, mid);
    fit::P3 g = xf.apply({dot.attach.at.x, dot.attach.at.y, dot.attach.atZ}, {dot.attach.at.x, dot.attach.at.y, dot.attach.atZ});
    CHECK(std::fabs(g.y - (9 - 9.4)) < 1e-9 && std::fabs(g.x - (-60 + mid)) < 1e-9 && std::fabs(xf.R[0][0] - 1) < 1e-9 && std::fabs(xf.R[1][1] - 1) < 1e-9,
          "on the rail: its clamp sits on the rail's top, upright, at a slot");
    { bool onSlot = false; for (double v : rs->slots) if (std::fabs(v - mid) < 1e-9) onSlot = true;
      CHECK(onSlot && std::fabs(mid - 80) <= 10.01 / 2 + 1e-6, "clamps snap to the rail's nearest slot"); }
    CHECK(fit::check(gun, items, dot, *rs, mid).empty(), "a red dot on the rail: it fits");
    CHECK(!fit::check(gun, items, dot, *rs, rs->slots[0]).empty(), "at the very end: its clamp runs off the rail");
    fit::Item it; it.file = "dot"; it.att = dot; it.site = rs->key(); it.along = mid; it.xf = xf; items.push_back(it);
    std::string why = fit::check(gun, items, dot, *rs, fit::snapAlong(*rs, mid + 10));
    CHECK(why.find("runs into") != std::string::npos, "a second one right next to it: they would overlap");
    CHECK(fit::check(gun, items, dot, *rs, fit::snapAlong(*rs, mid - 60)).empty(), "far enough along: both fit");
    CHECK(!fit::check(gun, items, dot, *ls, 0).empty(), "a clamp-on sight on a bayonet lug: the wrong kind of mount");
    Design bay; bay.name = "Bayonet";
    { BodyDef bl; bl.id = "bl"; bl.pts = {{0, 0}, {200, 0}, {200, 12}, {0, 12}}; bl.thick = 4; bay.bodies.push_back(bl); }
    bay.attach.on = true; bay.attach.job = "bayonet"; bay.attach.mount = "bayonet LUG "; bay.attach.face = "top"; autoAttach(bay);
    CHECK(fit::check(gun, items, bay, *ls, 0).empty(), "a bayonet on the lug (kinds match whatever the capitals): it fits, hanging under the barrel");
    // a slide on a track that runs forward over the rail: an attachment there would be in its way
    Design g2; { BodyDef fr; fr.id = "frame"; fr.fixed = true; fr.pts = {{-100, 0}, {150, 0}, {150, 30}, {-100, 30}}; fr.thick = 20; g2.bodies.push_back(fr);
                 BodyDef sl; sl.id = "slide"; sl.name = "Slide"; sl.pts = {{-90, -40}, {-50, -40}, {-50, -12}, {-90, -12}}; sl.thick = 20; g2.bodies.push_back(sl);
                 BodyDef r2 = mounts::makeRail({0, 0}, {100, 0}, 0, 0); r2.id = "r2"; r2.fixed = true; g2.bodies.push_back(r2);
                 JointDef j; j.type = "track"; j.a = "slide"; j.b = "frame"; j.p = {-70, -26}; j.path = {{-70, -26}, {40, -26}}; g2.joints.push_back(j); }
    auto s2 = fit::sites(g2, {});
    std::string w2 = fit::check(g2, {}, dot, s2[0], fit::snapAlong(s2[0], 30));
    CHECK(w2.find("in the way of the Slide") != std::string::npos, "under a slide's travel: in the way of the moving part");
    // a rail adapter on the lug: it brings its own rail
    Design ad; ad.name = "Adapter";
    { BodyDef ab; ab.id = "ab"; ab.pts = {{0, 0}, {60, 0}, {60, 8}, {0, 8}}; ab.thick = 10; ad.bodies.push_back(ab);
      BodyDef ar = mounts::makeRail({0, 20}, {60, 20}, 1, 0); ar.id = "ar"; ad.bodies.push_back(ar); }
    ad.attach.on = true; ad.attach.job = "adapter"; ad.attach.mount = "Bayonet lug"; ad.attach.face = "top"; autoAttach(ad);
    std::vector<fit::Item> two;
    fit::Item ai; ai.file = "adapter"; ai.att = ad; ai.site = ls->key(); ai.xf = fit::place(ad, *ls, 0); two.push_back(ai);
    auto s3 = fit::sites(gun, two);
    bool found = false; for (auto& x : s3) if (x.owner == 0 && x.rail) found = true;
    CHECK(found, "a rail adapter, once fitted, offers its own rail");
    {   // their weight is real: on a blowback pistol's slide it slows the slide; on the frame the action runs as before
        auto peak = [](Design d) {
            auto S = sim::build(d);
            sim::run(*S, 0.003);
            S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
            double v = 0;
            for (int i = 0; i < 300; i++) {
                sim::run(*S, 0.0001);
                v = std::max(v, -S->find("slide")->vx);
                if (i == 150) { sim::setKey(*S, "fire", false); S->trigger = false; }
            }
            return v;
        };
        Design p0 = loadPreset("blowback"), pS = p0, pF = p0;
        pS.addMass.push_back({"slide", 150});
        pF.addMass.push_back({"grip_l", 150});
        double v0 = peak(p0), vS = peak(pS), vF = peak(pF);
        std::printf("    slide speed: plain %.2f m/s, 150 g on the slide %.2f, 150 g on the frame %.2f\n", v0, vS, vF);
        CHECK(vS < v0 * 0.93 && std::fabs(vF - v0) < v0 * 0.02, "150 g on the slide slows it; on the frame it changes nothing");
    }
    {   // materials: a slide's weight follows its material, and so does how fast the action runs; old designs are steel
        auto peak = [](Design d) {
            auto S = sim::build(d);
            sim::run(*S, 0.003);
            S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
            double v = 0;
            for (int i = 0; i < 300; i++) {
                sim::run(*S, 0.0001);
                v = std::max(v, -S->find("slide")->vx);
                if (i == 150) { sim::setKey(*S, "fire", false); S->trigger = false; }
            }
            return v;
        };
        // the whole slide: every part welded to it, each weighed by its material (a typed-in weight would override it)
        Design st = loadPreset("blowback");
        std::set<std::string> ids;
        {
            auto S = sim::build(st);
            sim::Body* sl = S->find("slide"); sim::Body* root = sl->root ? sl->root : sl;
            for (auto& b : S->bodies) if (&b == root || b.root == root) ids.insert(b.d ? b.d->id : b.id);
        }
        for (auto& b : st.bodies) if (ids.count(b.id)) b.mass = 0;
        Design al = st, br = st;
        for (auto& b : al.bodies) if (ids.count(b.id)) b.material = "aluminum";
        for (auto& b : br.bodies) if (ids.count(b.id)) b.material = "brass";
        double vSt = peak(st), vAl = peak(al), vBr = peak(br);
        std::printf("    slide speed: steel %.2f m/s, brass %.2f, aluminum %.2f\n", vSt, vBr, vAl);
        CHECK(vAl > vSt * 1.3 && vBr < vSt, "an aluminum slide (a third the weight) flies back much faster; a brass one a little slower");
        Design plain = loadPreset("blowback"); Design back;
        CHECK(designToJson(plain).find("\"material\"") == std::string::npos && designFromJson(designToJson(al), back) &&
              [&] { for (auto& b : back.bodies) if (b.id == "slide") return b.material == "aluminum"; return false; }(), "materials save and load; older designs save as before (steel)");
        CHECK(std::fabs(densityOf(BodyDef()) - 7.85e-6) < 1e-12 && materialOf("wood").density < 1 && materialOf("rubber").friction > 2, "no material is steel; wood floats; rubber grips");
    }
    {   // a suppressor screwed on a muzzle thread (its back end against a point facing forward): it carries on forward
        Design sup; sup.name = "Suppressor";
        { BodyDef b; b.id = "can"; b.pts = {{0, -15}, {150, -15}, {150, 15}, {0, 15}}; b.round = true; b.thick = 30; sup.bodies.push_back(b); }
        sup.attach.on = true; sup.attach.job = "muzzle"; sup.attach.muzzleKind = "suppressor"; sup.attach.mount = "Muzzle thread"; sup.attach.face = "rear"; autoAttach(sup);
        Design g3 = loadPreset("boltaction");
        MountDef th; th.type = "Muzzle thread"; th.at = {420, 20}; th.nx = 1; th.ny = 0; th.nz = 0;
        g3.bodies[g3.bodyIndex("barrel")].mounts.push_back(th);
        auto s3 = fit::sites(g3, {});
        fit::Xf x3 = fit::place(sup, s3[0], 0);
        fit::P3 tip = x3.apply({150, 0, sup.attach.atZ}, sup.bodies.empty() ? fit::P3{} : fit::P3{sup.attach.at.x, sup.attach.at.y, sup.attach.atZ});
        CHECK(std::fabs(tip.x - 570) < 1e-6 && std::fabs(tip.y - 20) < 1e-6 && fit::check(g3, {}, sup, s3[0], 0).empty(),
              "a suppressor on a muzzle thread: it goes on straight forward from the muzzle, 150 mm long");
        Design back;
        CHECK(designFromJson(designToJson(sup), back) && back.attach.muzzleKind == "suppressor" && back.attach.face == "rear", "a muzzle device keeps its kind and the side that meets the mount");
    }
    std::string gname; std::vector<fit::LoadoutEntry> le;
    CHECK(fit::loadoutFromJson(fit::loadoutToJson("Bolt-action rifle", items), gname, le) && gname == "Bolt-action rifle" && le.size() == 1 && le[0].site == rs->key() && std::fabs(le[0].along - mid) < 1e-9,
          "a loadout saves which attachment goes where");
}

// Shot sounds come from the cartridge and barrel: the recordings play as recorded for their own rounds, bigger is lower
// (0.10.33, a player's rifle read 21.9 kg and needed a tripod: its hollow stock, grip and receiver and its cut-out
// handguard were weighed as solid blocks) the weight the designer, tripod check, career sheet and heat use is the physics'
static void partWeights() {
    std::printf("partWeights\n");
    auto physicsKg = [](BodyDef b) {   // the part alone, held still (so no welded piece folds into it)
        Design d; b.fixed = true; b.weld.clear(); b.rollOn = false; b.magazine = false; d.bodies = {b}; d.breech.on = false;
        auto S = sim::build(d);
        double m = 0;
        for (auto& x : S->bodies) if (x.d) m += x.m;
        return m;
    };
    int n = 0, off = 0; double worst = 0; std::string worstName;
    for (const char* key : {"blowback", "tilting", "boltaction", "pumpshotgun", "revolver", "gaspistol", "derringer", "longrecoil"}) {
        Design g = loadPreset(key); syncBarrels(g);
        for (auto& b : g.bodies) {
            if (b.mass > 0 || b.rollOn || b.magazine) continue;   // (typed weights; turning bolts and magazines are boxes in the physics)
            double a = partMassKgOf(b), p = physicsKg(b);
            if (p <= 0) continue;
            double e = std::fabs(a - p) / p;
            n++;
            if (e > 0.005) off++;
            if (e > worst) { worst = e; worstName = std::string(key) + ":" + b.id; }
        }
    }
    std::printf("  (%d parts of the examples weighed both ways: %d more than 0.5%% apart, worst %.3f%% (%s))\n", n, off, worst * 100, worstName.c_str());
    CHECK(n > 60 && off == 0, "every example part weighs the same in the designer as in the physics");
    {   // a hollow stock 500 x 150 x 40 with 2 mm walls: about 3.1 kg of steel, not the 23.5 kg of a solid block
        Design d;
        BodyDef s; s.id = "stock"; s.fixed = true; s.thick = 40; s.pts = {{0, 0}, {500, 0}, {500, 150}, {0, 150}};
        s.hollow.on = true; s.hollow.wall = 2;
        BodyDef c = s; c.id = "block"; c.hollow.on = false; c.pts = {{0, 200}, {500, 200}, {500, 350}, {0, 350}};
        CarveDef hole; hole.shape = "rect"; hole.at = {250, 275}; hole.dz = -1; hole.w = 400; hole.h = 100; hole.depth = 0;
        c.carves = {hole};
        d.bodies = {s};
        double kg = 0, mm = 0;
        bool tri = needsTripod(d, &kg, &mm);
        double walls = (500.0 * 150 * 40 - 496.0 * 146 * 36) * 7.85e-6;
        std::printf("  (hollow stock: %.2f kg, its walls alone %.2f kg, a solid block would be %.2f kg; needs a tripod: %s)\n", kg, walls, 500.0 * 150 * 40 * 7.85e-6, tri ? "yes" : "no");
        CHECK(!tri && std::fabs(kg - walls) < walls * 0.02, "a hollow part weighs only its walls, and a light gun doesn't need a tripod");
        double cut = partMassKgOf(c), want = (500.0 * 150 - 400.0 * 100) * 40 * 7.85e-6;
        std::printf("  (block with a 400 x 100 mm hole right through: %.3f kg, expected %.3f)\n", cut, want);
        CHECK(std::fabs(cut - want) < want * 0.01, "a hole cut through a part takes its metal out of the weight");
        BodyDef r; r.id = "rod"; r.round = true; r.thick = 20; r.pts = {{0, 0}, {300, 0}, {300, 20}, {0, 20}};
        double rod = partMassKgOf(r), rodWant = 3.14159265 / 4 * 20 * 20 * 300 * 7.85e-6;
        CHECK(std::fabs(rod - rodWant) < rodWant * 0.03, "a turned rod weighs as a cylinder");
        BodyDef heavy = c; heavy.mass = 750;
        CHECK(std::fabs(partMassKgOf(heavy) - 0.75) < 1e-9, "a weight typed in wins");
        BodyDef poly = c; poly.material = "polymer";
        CHECK(std::fabs(partMassKgOf(poly) - want * 1.4 / 7.85) < want * 0.01, "and its material sets it");
    }
}

// (0.10.32, a player's report: "when disabling collisions on parts you can't re-enable it"; "add dedicated collision
// toggles") collisions off and on again, and two parts set to pass through each other while staying solid to the rest
static void collisionToggles() {
    std::printf("collisionToggles\n");
    auto rig = [](double wallAt) {
        Design d;
        BodyDef t; t.id = "block"; t.name = "Block"; t.fixed = true; t.layer = "ABC"; t.thick = 20; t.pts = {{0, 0}, {100, 0}, {100, 20}, {0, 20}};
        t.rad = {0, 0, 0, 0}; t.bulge = {0, 0, 0, 0};
        BodyDef s; s.id = "slider"; s.name = "Slider"; s.layer = "ABC"; s.thick = 8; s.pts = {{-60, 7}, {-30, 7}, {-30, 13}, {-60, 13}};
        s.rad = {0, 0, 0, 0}; s.bulge = {0, 0, 0, 0};
        d.bodies = {t, s};
        if (wallAt > 0) {   // a second block further on
            BodyDef w = t; w.id = "wall"; w.name = "Wall"; w.pts = {{wallAt, 0}, {wallAt + 10, 0}, {wallAt + 10, 20}, {wallAt, 20}};
            d.bodies.push_back(w);
        }
        JointDef j; j.type = "track"; j.a = "slider"; j.b = "world"; j.p = {-45, 10}; j.path = {{-45, 10}, {135, 10}};
        d.joints = {j};
        return d;
    };
    auto travel = [](const Design& d) {
        auto S = sim::build(d);
        sim::Body* b = S->find("slider");
        S->hand = {true, b, {0, 0}, {0.14, 0.010}};
        sim::run(*S, 0.8);
        return (b->x - b->x0) * 1000;
    };
    Design solid = rig(0), off = rig(0), back = rig(0), through = rig(0), other = rig(0), walled = rig(110);
    off.bodies[0].layer = "none";
    back.bodies[0].layer = "none"; back.bodies[0].layer = "ABC";   // (turned off, then on again, as the Collisions switch does)
    through.bodies[0].passThrough = {"slider"};
    other.bodies[1].passThrough = {"block"};
    walled.bodies[1].passThrough = {"block"};
    double tS = travel(solid), tO = travel(off), tB = travel(back), tT = travel(through), tX = travel(other), tW = travel(walled);
    std::printf("  (slider travel: solid block %.0f mm, block not colliding %.0f, turned back on %.0f, block passes through the slider %.0f,\n"
                "   the slider passes through the block %.0f, through the block but not the wall at 110 mm %.0f)\n", tS, tO, tB, tT, tX, tW);
    CHECK(tS < 60 && tB < 60 && std::fabs(tS - tB) < 0.5, "a solid block stops the slider, and stops it again once its collisions are turned back on");
    CHECK(tO > 160, "with the block's collisions off the slider runs straight through it");
    CHECK(tT > 160 && tX > 160, "set to pass through each other (whichever part holds the setting), the slider runs through the block");
    CHECK(std::fabs((tW - 140) - (tS - 30)) < 1, "...and still stops at a second block it wasn't set to pass through, exactly as the first one stopped it");
    CHECK(passesThrough(through.bodies[0], through.bodies[1]) && passesThrough(through.bodies[1], through.bodies[0]) && !partsTouch(through.bodies[0], through.bodies[1])
          && partsTouch(solid.bodies[0], solid.bodies[1]) && !partsTouch(off.bodies[0], off.bodies[1]), "passing through goes both ways; parts touch only when both are solid and not set to pass");
    {   // saved and read back; older blueprints have no list and none is written for a part without one
        Design r; designFromJson(designToJson(through), r);
        CHECK(r.bodies[0].passThrough.size() == 1 && r.bodies[0].passThrough[0] == "slider" && r.bodies[1].passThrough.empty(), "the parts a part passes through are saved in the blueprint");
        std::string txt = designToJson(solid);
        CHECK(txt.find("passThrough") == std::string::npos, "a gun with none writes nothing new (older blueprints load and run the same)");
    }
    {   // the design check: a moving part drawn into another is a problem, unless they're set to pass through each other
        Design d = rig(0);
        for (auto& p : d.bodies[1].pts) p.x += 70;   // (the slider drawn inside the block)
        d.joints[0].p.x += 70;
        auto count = [](const Design& x) { int n = 0; for (auto& m : mechanismProblems(x)) if (m.text.find("into each other") != std::string::npos) n++; return n; };
        int before = count(d);
        d.bodies[1].passThrough = {"block"};
        int after = count(d);
        std::printf("  (drawn into the block: %d problem(s); set to pass through it: %d)\n", before, after);
        CHECK(before >= 1 && after == 0, "a part drawn into another is named, and not once they're set to pass through each other");
    }
}

static void hollowParts() {
    std::printf("hollowParts\n");
    // a fixed tube (100 x 20 mm side, 20 thick), open at both ends, and a slider pushed along a track through it
    auto rig = [](bool hollow, double wall, double topBottom) {
        Design d;
        BodyDef t; t.id = "tube"; t.fixed = true; t.layer = "A"; t.thick = 20; t.pts = {{0, 0}, {100, 0}, {100, 20}, {0, 20}};
        t.rad = {0, 0, 0, 0}; t.bulge = {0, 0, 0, 0};
        if (hollow) { t.hollow.on = true; t.hollow.wall = wall; t.hollow.sides = wall; t.hollow.edges = {topBottom, 0, topBottom, 0}; }
        BodyDef s; s.id = "slider"; s.layer = "A"; s.thick = 8; s.pts = {{-60, 7}, {-30, 7}, {-30, 13}, {-60, 13}};
        s.rad = {0, 0, 0, 0}; s.bulge = {0, 0, 0, 0};
        d.bodies = {t, s};
        JointDef j; j.type = "track"; j.a = "slider"; j.b = "world"; j.p = {-45, 10}; j.path = {{-45, 10}, {135, 10}};
        d.joints = {j};
        return d;
    };
    auto travel = [](const Design& d) {
        auto S = sim::build(d);
        sim::Body* b = S->find("slider");
        S->hand = {true, b, {0, 0}, {0.14, 0.010}};
        sim::run(*S, 0.8);
        return (b->x - b->x0) * 1000;
    };
    {   // (0.10.17) scaled, the walls go with it: across each edge by how much the part stretches across it
        Design d = rig(true, 3, -1);   // (top/bottom: the usual wall, ends open)
        scaleParts(d, {0}, {0, 0}, 2, 1, 2, {});
        const auto& H = d.bodies[0].hollow;
        CHECK(H.edges.size() == 4 && std::fabs(H.edges[0] - 3) < 1e-9 && H.edges[1] == 0 && std::fabs(H.edges[2] - 3) < 1e-9 && std::fabs(H.sides - 6) < 1e-9,
              "stretched long: top and bottom walls the same, the ends still open, the side walls twice as thick");
        Design u = rig(true, 3, 5); scaleParts(u, {0}, {0, 0}, 2, 2, 2, {});
        CHECK(std::fabs(u.bodies[0].hollow.wall - 6) < 1e-9 && std::fabs(u.bodies[0].hollow.edges[0] - 10) < 1e-9, "scaled evenly: every wall twice as thick");
        Design t = rig(true, 3, -1); t.bodies[0].hollow.edges = {-1, -1, -1, -1};
        scaleParts(t, {0}, {0, 0}, 1, 3, 1, {});
        CHECK(std::fabs(t.bodies[0].hollow.edges[1] - 3) < 1e-9 && std::fabs(t.bodies[0].hollow.edges[0] - 9) < 1e-9, "stretched tall: the top wall thicker, the ends as they were");
    }
    double solid = travel(rig(false, 0, 0)), hollow = travel(rig(true, 3, -1)), thick = travel(rig(true, 3, 8));
    std::printf("  (slider travel: into a solid block %.0f mm, through the hollow tube %.0f mm, through one with 8 mm top and bottom walls %.0f mm)\n", solid, hollow, thick);
    CHECK(solid < 60, "a slider is stopped by a solid block");
    CHECK(hollow > 160, "made hollow (3 mm walls, open ends), the block is a tube and the slider runs right through it");
    CHECK(thick < 40, "with 8 mm top and bottom walls the opening is only 4 mm high: the 6 mm slider can't get in");
    {   // the walls carry the weight: 100 x 20 x 20 solid, less the inside 100 x 14 x 14 (open ends: it runs the full length)
        auto weigh = [](const Design& d) {
            auto S = sim::build(d);
            const sim::Body* t = S->find("tube");
            double m = 0;
            for (auto& b : S->bodies) if (&b == t || b.root == t) m += b.m;
            return m * 1000;
        };
        double m = weigh(rig(true, 3, -1)), solidM = weigh(rig(false, 0, 0));
        double want = (100 * 20 * 20 - 100 * 14 * 14) * 7.85e-3;
        std::printf("  (tube %.1f g, solid block %.1f g; the walls alone should weigh %.1f g)\n", m, solidM, want);
        CHECK(std::fabs(m - want) < want * 0.03 && std::fabs(solidM - 314) < 3, "a hollow part weighs only its walls");
    }
    {   // an L-shaped outline (concave): its inside comes in convex pieces that cover it
        BodyDef L; L.id = "l"; L.thick = 10; L.pts = {{0, 0}, {60, 0}, {60, 20}, {20, 20}, {20, 60}, {0, 60}};
        L.hollow.on = true; L.hollow.wall = 2;
        auto in = carve::hollowInside(L);
        auto pc = carve::hollowPieces(L);
        double ai = 0, ap = 0;
        auto area = [](const std::vector<V2>& q) { double a = 0; for (size_t i = 0; i < q.size(); i++) a += q[i].x * q[(i + 1) % q.size()].y - q[(i + 1) % q.size()].x * q[i].y; return std::fabs(a) / 2; };
        ai = area(in); for (auto& q : pc) ap += area(q);
        std::printf("  (L shape: inside %.1f mm2 in %zu convex pieces covering %.1f)\n", ai, pc.size(), ap);
        CHECK(in.size() == 6 && std::fabs(ai - (56 * 16 + 16 * 40)) < 0.5 && pc.size() >= 2 && std::fabs(ap - ai) < 0.5, "a concave part's inside: its outline brought in by the wall, split into convex pieces that cover it exactly");
    }
    {   // saved and read back
        Design d = rig(true, 2.5, 6), back; designFromJson(designToJson(d), back);
        const auto& h = back.bodies[0].hollow;
        CHECK(h.on && std::fabs(h.wall - 2.5) < 1e-9 && h.edges.size() == 4 && h.edges[1] == 0 && h.edges[0] == 6, "a hollow part's walls are saved in the blueprint");
        Design plain = rig(false, 0, 0); designFromJson(designToJson(plain), back);
        CHECK(!back.bodies[0].hollow.on, "a plain part stays solid");
    }
}

// Cheats: auto feed makes a gun with a bad feed path feed; brute force keeps a self-loader that can't run itself going,
// and works a bolt action by itself. Reports say they were on. (Switched off again after.)
// Fire control groups (0.8.39): new guns need one (a part marked, or drawn fire control); the selector picks the mode
static void fireControlTest() {
    std::printf("\n== fire control groups\n");
    sim::ReliabilityOptions o; o.rounds = 6; o.stallSeconds = 3;
    Design rv = loadPreset("revolver");
    std::string why;
    CHECK(rv.fcgRequired && hasFireControl(rv), "the revolver example needs a fire control group, and its trigger is one");
    auto r0 = sim::runReliability(rv, o);
    Design none = rv; for (auto& b : none.bodies) b.fcg = false;
    auto r1 = sim::runReliability(none, o);
    Design old = none; old.fcgRequired = false;   // (a blueprint from before: it never needed one)
    auto r2 = sim::runReliability(old, o);
    CHECK(r0.fired == 6 && r1.fired == 0 && r2.fired == 6 && !hasFireControl(none, &why) && !why.empty(),
          ("with its fire control group it fires (" + std::to_string(r0.fired) + "/6), without it doesn't (" + std::to_string(r1.fired) + "), an older blueprint still does (" + std::to_string(r2.fired) + ")").c_str());
    Design safe = rv; safe.breech.selector = {"safe", "semi"}; safe.breech.fireMode = "safe";
    CHECK(sim::runReliability(safe, o).fired == 0, "on safe the trigger does nothing");
    CHECK(nextSelector(safe.breech) == "semi" && (safe.breech.fireMode = "semi", nextSelector(safe.breech)) == "safe" && nextSelector(BreechDef()).empty(),
          "the selector goes round its positions (and a gun without one has none)");
    Design back;
    CHECK(designFromJson(designToJson(safe), back) && back.fcgRequired && back.breech.selector.size() == 2 && back.breech.fireMode == "semi" &&
          std::any_of(back.bodies.begin(), back.bodies.end(), [](const BodyDef& b) { return b.fcg; }), "saved and loaded: the fire control group, the selector and its position");
    Design drawn = loadPreset("blowback"); for (auto& b : drawn.bodies) b.fcg = false;   // (its hammer and sear are drawn parts)
    CHECK(drawn.breech.ignition == "striker" && hasFireControl(drawn), "drawn fire control needs no marked group");
    Design blank = loadPreset("blank");
    CHECK(blank.fcgRequired, "a new gun needs a fire control group");
}
// Editor layers (0.8.40): parts grouped to hide or lock while editing; saved; the physics ignores them

// A modelled character (as a 3D artist would make one: a T-pose, Mixamo's joint names) fitted onto a person's bones.
static void rigTest() {
    std::printf("\n== modelled characters on the bones\n");
    std::vector<rig::Joint> J;
    auto add = [&](const char* nm, const char* parent, double x, double y, double z) {
        rig::Joint j; j.name = nm; j.bind.p[0] = x; j.bind.p[1] = y; j.bind.p[2] = z;
        for (int i = 0; i < (int)J.size(); i++) if (J[i].name == parent) j.parent = i;
        J.push_back(j);
    };
    add("Armature", "", 0, 0, 0);
    add("mixamorig:Hips", "Armature", 0, 1.0, 0);
    add("mixamorig:Spine", "mixamorig:Hips", 0, 1.1, 0); add("mixamorig:Spine1", "mixamorig:Spine", 0, 1.2, 0); add("mixamorig:Spine2", "mixamorig:Spine1", 0, 1.32, 0);
    add("mixamorig:Neck", "mixamorig:Spine2", 0, 1.5, 0); add("mixamorig:Head", "mixamorig:Neck", 0, 1.6, 0); add("mixamorig:HeadTop_End", "mixamorig:Head", 0, 1.8, 0);
    for (int sgn : {1, -1}) {   // (glTF: the model's left is +x)
        std::string S = sgn > 0 ? "Left" : "Right";
        auto N = [&](const char* w) { return "mixamorig:" + S + w; };
        add(N("Shoulder").c_str(), "mixamorig:Spine2", sgn * 0.06, 1.45, 0);
        add(N("Arm").c_str(), N("Shoulder").c_str(), sgn * 0.18, 1.45, 0);
        add(N("ForeArm").c_str(), N("Arm").c_str(), sgn * 0.46, 1.45, 0);
        add(N("Hand").c_str(), N("ForeArm").c_str(), sgn * 0.72, 1.45, 0);
        add(N("HandMiddle1").c_str(), N("Hand").c_str(), sgn * 0.82, 1.45, 0);
        add(N("UpLeg").c_str(), "mixamorig:Hips", sgn * 0.1, 0.95, 0);
        add(N("Leg").c_str(), N("UpLeg").c_str(), sgn * 0.1, 0.52, 0);
        add(N("Foot").c_str(), N("Leg").c_str(), sgn * 0.1, 0.08, 0);
        add(N("ToeBase").c_str(), N("Foot").c_str(), sgn * 0.1, 0.0, 0.13);
    }
    CharLook L; L.on = true;
    NpcDef n = characterFromLook(L);
    auto map = rig::mapJoints(J, n);
    std::string rep = rig::mapReport(J, map, n);
    std::printf("  (%s)\n", rep.c_str());
    auto idx = [&](const char* nm) { for (int i = 0; i < (int)J.size(); i++) if (J[i].name == nm) return i; return -1; };
    auto boneOf = [&](const char* nm) { int j = idx(nm); return j >= 0 && map[j] >= 0 ? n.bones[map[j]].name : std::string("-"); };
    CHECK(rep.rfind("16 of the 16", 0) == 0 && boneOf("mixamorig:LeftHandMiddle1") == "-" && boneOf("mixamorig:LeftShoulder") == "-",
          "Mixamo's joints are found: hips, spine, neck, head, arms and legs; fingers and collarbones ride along");
    auto P = npcPose(n);
    int lArm = idx("mixamorig:LeftArm");
    double npcSideOfThatArm = P[map[lArm]].a[0];
    CHECK(npcSideOfThatArm > 0, "an arm follows the bone on the same side of the body, whatever the names say");
    auto X = rig::poseJoints(J, map, n, P);
    auto at = [&](const char* nm) { const double* p = X[idx(nm)].p; return std::array<double, 3>{p[0], p[1], p[2]}; };
    auto sh = at("mixamorig:LeftArm"), el = at("mixamorig:LeftForeArm"), hd = at("mixamorig:LeftHand");
    std::printf("  (standing: shoulder %.2f m up, elbow %.2f, hand %.2f; head %.2f; feet %.2f)\n", sh[1], el[1], hd[1], at("mixamorig:Head")[1], at("mixamorig:LeftFoot")[1]);
    CHECK(el[1] < sh[1] - 0.2 && hd[1] < el[1] - 0.15, "the T-posed arms hang down at the sides, as the person stands");
    CHECK(std::fabs(std::hypot(el[0] - sh[0], el[1] - sh[1], el[2] - sh[2]) - 0.28) < 0.002, "an arm keeps its own length (the model keeps its size)");
    CHECK(at("mixamorig:Head")[1] > at("mixamorig:Neck")[1] && at("mixamorig:LeftFoot")[1] < 0.2 && at("mixamorig:LeftFoot")[1] > -0.05, "the head stays on top and the feet near the floor");
    NpcDef w = npcai::walking(n, 0.25, 1.4);
    auto Xw = rig::poseJoints(J, map, w, npcPose(w));
    double lz = Xw[idx("mixamorig:LeftFoot")].p[2], rz = Xw[idx("mixamorig:RightFoot")].p[2];
    std::printf("  (walking: one foot %.2f m forward, the other %.2f)\n", lz, rz);
    CHECK(std::fabs(lz - rz) > 0.15, "walking: its legs stride as the person's do");
    // the skinning matrix: a point on the bound joint moves with it
    float m[16]; rig::skinMatrix(J[idx("mixamorig:LeftHand")].bind, X[idx("mixamorig:LeftHand")], m);
    double px = 0.72, py = 1.45, pz = 0;
    double qx = m[0] * px + m[4] * py + m[8] * pz + m[12], qy = m[1] * px + m[5] * py + m[9] * pz + m[13], qz = m[2] * px + m[6] * py + m[10] * pz + m[14];
    CHECK(std::hypot(qx - hd[0], qy - hd[1], qz - hd[2]) < 1e-6, "the skin moves with its joints");
}

static void layersTest() {
    std::printf("\n== editor layers\n");
    Design d = loadPreset("blowback");
    d.layers = {EdLayer(), EdLayer{1, "Internals", false, true}};
    for (auto& b : d.bodies) b.edLayer = b.fixed ? 0 : 1;
    const BodyDef* inner = nullptr; const BodyDef* outer = nullptr;
    for (auto& b : d.bodies) { if (b.edLayer == 1 && !inner) inner = &b; if (b.edLayer == 0 && !outer) outer = &b; }
    CHECK(inner && outer && !partShown(d, *inner) && partLocked(d, *inner) && partShown(d, *outer) && !partLocked(d, *outer),
          "a hidden, locked layer's parts are hidden and locked; Main's aren't");
    Design back;
    CHECK(designFromJson(designToJson(d), back) && back.layers.size() == 2 && back.layers[1].name == "Internals" && !back.layers[1].visible && back.layers[1].locked &&
          std::count_if(back.bodies.begin(), back.bodies.end(), [](const BodyDef& b) { return b.edLayer == 1; }) == std::count_if(d.bodies.begin(), d.bodies.end(), [](const BodyDef& b) { return b.edLayer == 1; }),
          "saved and loaded: the layers and which part is in which");
    BodyDef stray; stray.edLayer = 7;   // (a layer that's gone: Main)
    CHECK(layerOf(d, 7).id == 0 && partShown(d, stray), "a part in a layer that's gone counts as Main");
    Design older = loadPreset("blowback");
    CHECK(older.layers.empty() && std::all_of(older.bodies.begin(), older.bodies.end(), [&](const BodyDef& b) { return partShown(older, b) && !partLocked(older, b); }),
          "an older blueprint: no layers, everything shown");
    sim::ReliabilityOptions o; o.rounds = 6; o.stallSeconds = 5;
    auto r0 = sim::runReliability(older, o), r1 = sim::runReliability(d, o);
    CHECK(r0.fired == r1.fired && r0.jams == r1.jams, ("the test bench uses every part, hidden or not (" + std::to_string(r1.fired) + " fired either way)").c_str());
}
static void cheatsTest() {
    std::printf("\n== cheats\n");
    sim::ReliabilityOptions o; o.rounds = 10; o.stallSeconds = 20;
    Design bad = loadPreset("tilting");
    for (auto& b : bad.bodies) if (b.magazine) { b.roundSet = true; b.roundAngle = -25; }   // the top round nose down: it can't feed
    Design noGas = loadPreset("gaspistol"); noGas.breech.gas.clear();                       // nothing to unlock and cycle it
    auto r0 = sim::runReliability(bad, o), g0 = sim::runReliability(noGas, o);
    CHECK(r0.fired < 5 && r0.cheats.empty(), ("a tilting pistol with its top round nose down hardly fires (" + std::to_string(r0.fired) + "/10)").c_str());
    CHECK(g0.jams >= 8, ("the gas pistol with no gas port jams every shot (" + std::to_string(g0.jams) + " jams)").c_str());
    sim::cheats().autoFeed = true;
    auto r1 = sim::runReliability(bad, o);
    CHECK(r1.fired == 10 && r1.jams == 0 && r1.cheats == "auto feed", ("auto feed: it feeds every round (" + std::to_string(r1.fired) + "/10, " + std::to_string(r1.jams) + " jams), flagged").c_str());
    sim::cheats().autoFeed = false; sim::cheats().bruteForce = true;
    auto g1 = sim::runReliability(noGas, o);
    CHECK(g1.fired == 10 && g1.jams <= 1 && g1.cheats == "brute force", ("brute force: the gas pistol keeps going (" + std::to_string(g1.jams) + " jams), flagged").c_str());
    {   // a bolt action fired again and again, nobody touching the bolt
        auto S = sim::build(loadPreset("boltaction"));
        sim::run(*S, 0.2);
        if (S->magTmpl) { sim::quickReload(*S); sim::run(*S, 0.2); }
        sim::playAnim(*S, "work_action"); sim::run(*S, 2.5);
        int shots0 = S->shots;
        for (int i = 0; i < 6; i++) {
            sim::setKey(*S, "fire", true); S->pressed = S->trigger = true; sim::run(*S, 0.08);
            sim::setKey(*S, "fire", false); S->pressed = S->trigger = false;
            if (std::getenv("GUNSMITH_BOLTDBG")) { double mx = 0; for (int q = 0; q < 130; q++) { sim::run(*S, 0.01); mx = std::max(mx, sim::breechGap(*S));
                if (q % 5 == 0) { int fr = 0; for (auto& x : S->bodies) if (x.isRound && !x.gone && !x.isCase && x.rs == sim::RS::Free) { fr++; std::printf("      t%.2f free x %.1f y %.1f a %.1f inCh %d gap %.1f\n", S->t, x.x * 1000, x.y * 1000, x.a * 57.3, (int)x.inChamber, sim::breechGap(*S)); } } }
                std::printf("   pull %d: roll %.1f cocked %d inB %d anim %d malf %s | shots %d fed %d ch %d mag %d maxgap %.1f\n", i, (S->BR->root ? S->BR->root : S->BR)->roll * 57.3, (int)S->cocked, (int)sim::inBattery(*S), (int)sim::animPlaying(*S), sim::malfName(S->malf), S->shots, S->fed, (int)S->chambered, sim::seatedMag(*S) ? sim::seatedMag(*S)->rounds : -1, mx); }
            else sim::run(*S, 1.3);
        }
        if (std::getenv("GUNSMITH_BOLTDBG")) { for (int t = 0; t < (int)sim::Malf::Count; t++) if (S->malfCount[t]) std::printf("   bf malf %s %d\n", sim::malfName((sim::Malf)t), S->malfCount[t]);
            for (auto& x : S->bodies) if (x.isRound && !x.gone && x.rs != sim::RS::Loose) std::printf("     round rs %d case %d x %.1f y %.1f a %.1f inCh %d\n", (int)x.rs, (int)x.isCase, x.x * 1000, x.y * 1000, x.a * 57.3, (int)x.inChamber);
            std::printf("   gap %.1f\n", sim::breechGap(*S)); }
        CHECK(S->shots - shots0 >= 4, ("brute force: a bolt action works itself (" + std::to_string(S->shots - shots0) + " of 6 pulls fired)").c_str());
    }
    sim::cheats() = sim::Cheats();
}
// Furniture on maps: its blocks are solid parts of the map, kept inside it; files keep it whole
// (0.8.47) the level editor's rotation rings: blocks turned about any axis; glass lets bullets and sight through
static void mapRotateGlass() {
    using namespace gmap;
    {   // the developer build's own defaults: a built-in map from the Defaults folder comes first
        std::string dir = "/tmp/gs_defaults_test";
        std::filesystem::create_directories(dir + "/maps");
        Map mine; mine.name = "My garage street"; mine.brushes.push_back(makeBox({0, 0, 0}, {1, 1, 1}, 1));
        std::ofstream(dir + "/maps/garage.gsmap") << mapToJson(mine);
        std::string before = propertyShell("garage").name;
        defaults::setOverrideDir(dir);
        std::string after = propertyShell("garage").name, shack = propertyShell("shack").name;
        defaults::setOverrideDir("");
        std::filesystem::remove_all(dir);
        CHECK(after == "My garage street" && before != after && shack == "Workshop shack", "a built-in map set in the developer build replaces only that one");
    }
    Brush a = makeBox({0, 0, 0}, {2, 1, 0.5}, 1), b = a;
    rotateY(a, 0.7, {1, 0.5, 0.25});
    rotateAxis(b, {0, 1, 0}, 0.7, {1, 0.5, 0.25});
    V3 a0, a1, b0, b1; brushBounds(a, a0, a1); brushBounds(b, b0, b1);
    CHECK(len(a0 - b0) < 1e-9 && len(a1 - b1) < 1e-9, "turning about up matches the old 90-degree turn's maths");
    Brush c = makeBox({0, 0, 0}, {2, 1, 0.5}, 1);
    rotateAxis(c, {1, 0, 0}, 3.14159265358979 / 2, {1, 0.5, 0.25});
    V3 c0, c1; brushBounds(c, c0, c1);
    std::printf("  box 2 x 1 x 0.5 turned about X: %.3f x %.3f x %.3f\n", c1.x - c0.x, c1.y - c0.y, c1.z - c0.z);
    CHECK(std::fabs((c1.x - c0.x) - 2) < 1e-6 && std::fabs((c1.y - c0.y) - 0.5) < 1e-6 && std::fabs((c1.z - c0.z) - 1) < 1e-6, "a block turned on its side about X");
    Map m;
    m.brushes.push_back(makeBox({4, 0, -1}, {4.05, 2, 1}, glassMaterial()));
    m.brushes.push_back(makeBox({8, 0, -1}, {8.2, 2, 1}, 1));
    Hit h1 = rayMap(m, {0, 1, 0}, {1, 0, 0}, 50), h2 = rayMap(m, {0, 1, 0}, {1, 0, 0}, 50, true);
    CHECK(h1.brush == 0 && h2.brush == 1 && std::fabs(h2.t - 8) < 1e-6, "a window stops a plain ray (walking into it) but not a bullet or a look");
    Map back; mapFromJson(mapToJson(m), back);
    CHECK(back.brushes.size() == 2 && isGlass(back.brushes[0]) && !isGlass(back.brushes[1]), "glass saves and loads by name");
    {   // corners: a block rebuilt round its own corners is the same; one corner dragged makes a new shape; new shapes
        Brush bx = makeBox({0, 0, 0}, {2, 1, 1}, 3);
        bx.faces[0].color = 0x3E7CA8FFu;
        auto v = brushVertices(bx);
        Brush same; bool ok = brushFromPoints(v, 1, same, &bx);
        V3 a0, a1, b0, b1; brushBounds(bx, a0, a1); brushBounds(same, b0, b1);
        CHECK(v.size() == 8 && ok && same.faces.size() == 6 && len(a1 - b1) < 1e-9 && len(a0 - b0) < 1e-9, "a block rebuilt from its 8 corners is the same block");
        bool kept = false; for (auto& f : same.faces) kept |= f.color == 0x3E7CA8FFu && f.mat == 3;
        CHECK(kept, "the rebuilt faces keep their texture and colour");
        for (auto& p : v) if (p.x > 1.9 && p.y > 0.9 && p.z > 0.9) p.y += 1;   // one top corner pulled up a metre
        Brush pulled; bool ok2 = brushFromPoints(v, 1, pulled, &bx);
        V3 c0, c1; brushBounds(pulled, c0, c1);
        CHECK(ok2 && std::fabs(c1.y - 2) < 1e-9 && pulled.faces.size() > 6 && brushVertices(pulled).size() == 8, "dragging one corner reshapes the block");
        Brush py = makePyramid({0, 0, 0}, {2, 2, 2}, 1), co = makeCone({0, 0, 0}, {2, 2, 2}, 12, 1), sp = makeSphere({0, 0, 0}, {2, 2, 2}, 10, 1);
        std::printf("  shapes: pyramid %zu faces, cone %zu, sphere %zu\n", py.faces.size(), co.faces.size(), sp.faces.size());
        CHECK(brushValid(py) && py.faces.size() == 5 && brushValid(co) && co.faces.size() == 13 && brushValid(sp) && sp.faces.size() > 30, "pyramids, cones and balls");
    }
    {   // an invisible wall: walked into like any wall, but bullets and sight go through
        Map w; w.brushes.push_back(makeBox({2, 0, -1}, {2.2, 2, 1}, invisibleMaterial()));
        Hit a = rayMap(w, {0, 1, 0}, {1, 0, 0}, 10), b = rayMap(w, {0, 1, 0}, {1, 0, 0}, 10, true);
        bool blocks = !boxFree(w, {2.1, 1, 0}, {0.2, 0.5, 0.2});
        CHECK(a.brush == 0 && b.brush < 0 && blocks && isInvisible(w.brushes[0]), "an invisible wall stops you but not a bullet or a look");
    }
    m.brushes[1].faces[2].color = 0x3E7CA8FFu;
    Map back2; mapFromJson(mapToJson(m), back2);
    CHECK(back2.brushes[1].faces[2].color == 0x3E7CA8FFu && back2.brushes[1].faces[0].color == 0xFFFFFFFFu, "a painted face's colour saves and loads (the rest stay plain)");
}
static void furnitureTest() {
    std::printf("\n== furniture\n");
    gmap::Map m = gmap::builtinRange();
    int furn = 0, items = 0;
    for (auto& e : m.ents) if (e.type == "furniture") { furn++; items += (int)e.items.size(); }
    int baked = 0;
    for (auto& b : m.brushes) if (b.furn) baked++;
    CHECK(furn == 2 && items >= 10 && baked > 5, "the practice range has a shelf and a table, with things on them, solid in the map");
    gmap::Map back;
    CHECK(gmap::mapFromJson(gmap::mapToJson(m), back) && back.brushes.size() == m.brushes.size() && back.ents.size() == m.ents.size(),
          "saved and read back: the same blocks (furniture's from inside it) and things");
    // a shelf turned to face +Z: its blocks are turned with it
    gmap::Entity sh = gmap::builtinFurniture()[0].e;
    sh.pos = {10, 0, 5}; sh.yaw = 90;
    gmap::Map t; t.ents.push_back(sh); gmap::bakeFurniture(t);
    gmap::V3 mn{1e9, 1e9, 1e9}, mx{-1e9, -1e9, -1e9};
    for (auto& b : t.brushes) { gmap::V3 a, c; gmap::brushBounds(b, a, c); mn = {std::min(mn.x, a.x), std::min(mn.y, a.y), std::min(mn.z, a.z)}; mx = {std::max(mx.x, c.x), std::max(mx.y, c.y), std::max(mx.z, c.z)}; }
    CHECK(std::fabs((mx.x - mn.x) - 1.0) < 0.01 && std::fabs((mx.z - mn.z) - 0.4) < 0.01, "turned 90 degrees: 1 m wide across X now, 0.4 deep along Z");
    gmap::Hit h = gmap::rayMap(t, {10, 5, 5}, {0, -1, 0}, 10);
    CHECK(h.brush >= 0 && std::fabs(5 - h.t - 1.78) < 0.01, "you land on its top board, 1.78 m up");
    // blocks made into a piece round their floor, and a file of it read back
    std::vector<gmap::Brush> bs = {gmap::makeBox({1, 0, 1}, {1.5, 0.5, 1.5}, 0)};
    gmap::Entity p = gmap::makeFurniture(bs, {1.25, 0, 1.25}, "prop", "Box");
    gmap::Entity q;
    CHECK(gmap::entityFromJson(gmap::entityToJson(p), q) && q.parts.size() == 1 && q.type == "prop" && q.ref == "Box", "a prop saved on its own and read back");
    CHECK(std::fabs(gmap::propMass(q) - 37.5) < 0.1, "its weight from its size: a 0.5 m box, 37.5 kg (mostly air)");
}
// Action kits fitted to other rounds (core fitKitTo): resized along the bore by the round's length, up and across by
// the bigger of that and its thickness; recoil springs only on guns a spring closes; small springs push sqrt(s) harder
static void kitFittingTest() {
    std::printf("\n== kit fitting\n");
    auto cart = [](const char* n) { for (auto& c : cartridgePresets()) if (c.name == n) return c; return Cartridge(); };
    struct Case { const char* kit; const char* round; } cases[] = {{"blowback", ".45 ACP"}, {"blowback", "9x19mm"}, {"boltaction", "7.62x39mm"},
                                                                  {"boltaction", "7.62x54mmR"}, {"revolver", "9x19mm"}, {"pump", "9x19mm"}};
    for (auto& c : cases) {
        Design k = kitDesign(c.kit);
        Design f = fitKitTo(k, cart(c.round));
        sim::ReliabilityOptions o; o.rounds = 8; o.stallSeconds = 20;
        auto r = sim::runReliability(f, o);
        if (std::getenv("GUNSMITH_BOLTDBG")) { for (int t = 0; t < (int)sim::Malf::Count; t++) if (r.byType[t]) std::printf("   %s: %s %d\n", c.round, sim::malfName((sim::Malf)t), r.byType[t]); }
        char b[200]; std::snprintf(b, sizeof b, "the %s kit fitted to %s (%.0f%% as long): %d/8 fired, %d jams", c.kit, c.round, 100 * kitScale(k, cart(c.round)), r.fired, r.jams);
        // (the bolt kit on 7.62x54R jams now and then: 13 in 48 over six seeds before 0.9.36, 11 after; up to 2 in 8)
        int most = std::string(c.round) == "7.62x54mmR" ? 2 : 0;
        CHECK(r.fired == 8 && r.jams <= most && f.breech.cart.name == c.round, b);
    }
    Design k = kitDesign("blowback");
    Design same = fitKitTo(k, k.breech.cart);
    sim::ReliabilityOptions o; o.rounds = 8; o.stallSeconds = 20;
    auto a = sim::runReliability(k, o), b = sim::runReliability(same, o);
    CHECK(a.fired == b.fired && a.jams == b.jams, "fitted to its own round: it fires exactly as it came");
}
// Time of day on maps: the sun follows the hour, nights are dark, older maps unchanged, the time saved with the map
static void dayNightTest() {
    std::printf("\n== day and night\n");
    gmap::Look b; b.time = 12; b.daylight = 1;
    auto at = [&](double h) { return gmap::lookAtHour(b, h); };
    CHECK(at(12).daylight > 0.95 && at(0).daylight < 0.1 && at(6.5).daylight > at(5).daylight, "bright at noon, dark at midnight, lighter after sunrise");
    CHECK(at(12).sunPitch > 55 && at(7).sunPitch < 25 && std::fabs(at(9).sunYaw - at(15).sunYaw) > 80, "high at noon, low in the morning, and it crosses the sky");
    CHECK(at(6.8).skyHorizon[0] > at(12).skyHorizon[0] - 0.01 && at(6.8).skyHorizon[2] < at(12).skyHorizon[2], "a warm horizon at dawn");
    gmap::Look old; old.daylight = 0.3;
    gmap::Look o2 = gmap::lookAtHour(old, 3);
    CHECK(o2.daylight == 0.3 && o2.sunYaw == old.sunYaw, "a map without a time of day looks as it always did");
    gmap::Map m = gmap::builtinRange(), r;
    CHECK(gmap::mapFromJson(gmap::mapToJson(m), r) && r.look.time == 14 && r.look.dayMinutes == 0, "the practice range is a fixed time of day (its Day / Night choice), saved with it");
    CHECK(gmap::clockText(17.5) == "17:30" && gmap::clockText(24) == "00:00", "the clock reads right");
}
// A round part rotated in the side view keeps its shape: its turning axis goes round with it (it used to stay level and
// spin the turned outline into an hourglass)
static void spawnerTest() {   // (the owner's, 0.10.34) enemy spawners: waves, keep some coming, at random
    std::printf("\n== spawners\n");
    uint64_t rng = 7;
    gmap::Entity e; e.type = "npc_spawn"; e.ref = "Grunt";
    auto n = [&](spawn::State& s, double t, int standing, int room = 64) { return (int)spawn::tick(e, s, t, standing, room, rng).who.size(); };
    {   // waves that wait for the last: 2, then 3, then 4, a 5 s break between
        e.plan = gmap::SpawnPlan(); e.plan.mode = 1; e.plan.waves = 3; e.plan.first = 2; e.plan.grow = 1; e.plan.gap = 5; e.plan.clear = true; e.plan.start = 1;
        spawn::State s;
        bool ok = n(s, 0.5, 0) == 0 && n(s, 1, 0) == 2 && n(s, 2, 2) == 0 && n(s, 3, 0) == 0 && n(s, 7.9, 0) == 0 && n(s, 8, 0) == 3;
        CHECK(ok, "waves: none before the start, 2 at 1 s, the next 3 only 5 s after the last went down");
        std::string mid = spawn::status(e, s, 9, 3);
        ok = n(s, 10, 0) == 0 && n(s, 15, 0) == 4 && !s.done && n(s, 16, 4) == 0 && n(s, 17, 0) == 0 && s.done;
        CHECK(ok && s.sent == 9, "waves: the third is 4, then nothing more, and once they're down it's cleared");
        CHECK(mid == "Wave 2 of 3: 3 left" && spawn::status(e, s, 18, 0) == "All waves cleared", TextFmt("waves: what the screen says (%s)", mid.c_str()));
        CHECK(npcai::npcCount([&] { gmap::Map m; m.ents.push_back(e); return m; }()) == 4, "waves: the most up at once is the biggest wave");
    }
    {   // timed waves come whether you've finished the last or not
        e.plan = gmap::SpawnPlan(); e.plan.mode = 1; e.plan.waves = 0; e.plan.first = 2; e.plan.grow = 1; e.plan.gap = 5; e.plan.clear = false;
        spawn::State s;
        bool ok = n(s, 0, 0) == 2 && n(s, 4.9, 2) == 0 && n(s, 5, 2) == 3 && n(s, 10, 5) == 4;
        CHECK(ok, "timed waves: one every 5 s with the others still up");
    }
    {   // keep 3 up, a fallen one replaced 2 s later, 7 in all
        e.plan = gmap::SpawnPlan(); e.plan.mode = 2; e.plan.keep = 3; e.plan.delay = 2; e.plan.total = 7;
        spawn::State s;
        bool ok = n(s, 0, 0) == 3 && n(s, 0.5, 3) == 0 && n(s, 1, 2) == 0 && n(s, 2.9, 2) == 0 && n(s, 3, 2) == 1 && n(s, 4, 0) == 0 && n(s, 6, 0) == 3;
        CHECK(ok && s.sent == 7, "keep: 3 at once, a fallen one back after 2 s, stops at 7 in all");
        ok = n(s, 10, 0) == 0 && s.done;
        CHECK(ok, "keep: done once all 7 are down");
        spawn::State s2; e.plan.total = 0;
        CHECK(n(s2, 0, 0, 2) == 2 && n(s2, 0.1, 2, 0) == 0, "keep: no more than the map has room for");
    }
    {   // random: groups of 1-3 every 2-4 s, picked from two NPCs
        e.plan = gmap::SpawnPlan(); e.plan.mode = 3; e.plan.minGap = 2; e.plan.maxGap = 4; e.plan.minN = 1; e.plan.maxN = 3; e.plan.pool = {"Runner"};
        spawn::State s;
        int groups = 0, small = 99, big = 0, grunts = 0, runners = 0; double last = -1, gapLo = 99, gapHi = 0;
        for (int k = 0; k <= 2000; k++) {
            double t = k * 0.05;
            auto o = spawn::tick(e, s, t, 0, 64, rng);
            if (o.who.empty()) continue;
            groups++; small = std::min(small, (int)o.who.size()); big = std::max(big, (int)o.who.size());
            for (auto& w : o.who) (w == "Grunt" ? grunts : runners)++;
            if (last >= 0) { gapLo = std::min(gapLo, t - last); gapHi = std::max(gapHi, t - last); }
            last = t;
        }
        CHECK(groups >= 25 && groups <= 52 && small >= 1 && big <= 3 && big >= 2, TextFmt("random: %d groups in 100 s, %d-%d in each", groups, small, big));
        char gb[96]; std::snprintf(gb, sizeof gb, "random: %.2f to %.2f s between groups", gapLo, gapHi);
        CHECK(gapLo >= 1.99 && gapHi <= 4.06, gb);
        CHECK(grunts > 10 && runners > 10, TextFmt("random: both kinds come (%d / %d)", grunts, runners));
    }
    {   // saved with the map; an older map's spawn points are all at the start, as before
        gmap::Map m; e.plan = gmap::SpawnPlan(); e.plan.mode = 2; e.plan.keep = 6; e.plan.delay = 1.5; e.plan.total = 40; e.plan.radius = 3; e.plan.hunt = false; e.plan.pool = {"Runner"};
        m.ents.push_back(e);
        gmap::Map back;
        bool ok = gmap::mapFromJson(gmap::mapToJson(m), back) && back.ents.size() == 1;
        const auto& p = back.ents[0].plan;
        CHECK(ok && p.mode == 2 && p.keep == 6 && p.delay == 1.5 && p.total == 40 && p.radius == 3 && !p.hunt && p.pool.size() == 1, "saved and opened again as it was");
        gmap::Map old;
        ok = gmap::mapFromJson(R"({"format":"gunsmith3d-map","brushes":[],"entities":[{"type":"npc_spawn","pos":[0,0,0],"ref":"Grunt","count":3}]})", old);
        CHECK(ok && old.ents[0].plan.mode == 0 && old.ents[0].count == 3 && gmap::mapToJson(old).find("\"spawn\"") == std::string::npos, "an older map: all at the start, nothing new saved");
    }
}
static void levelTest() {   // (0.10.35) level logic: triggers, spawners that wait for them, goals, the score
    std::printf("\n== levels\n");
    uint64_t rng = 9;
    {   // a spawner that waits: nothing until a trigger wakes it, then its own times count from then
        gmap::Entity e; e.type = "npc_spawn"; e.ref = "Grunt";
        e.plan.mode = 1; e.plan.waves = 2; e.plan.first = 2; e.plan.grow = 0; e.plan.gap = 3; e.plan.start = 1; e.plan.wait = true;
        spawn::State s;
        auto n = [&](double t, int standing) { return (int)spawn::tick(e, s, t, standing, 64, rng).who.size(); };
        bool ok = n(0, 0) == 0 && n(30, 0) == 0 && spawn::status(e, s, 30, 0).empty();
        spawn::wake(s, 40); spawn::wake(s, 50);
        ok = ok && n(40.5, 0) == 0 && n(41, 0) == 2 && n(42, 2) == 0 && n(43, 0) == 0 && n(46, 0) == 2;
        CHECK(ok && s.from == 40, "a waiting spawner: nothing for 40 s, then woken: its first wave 1 s later, the next as usual");
        gmap::Entity a; a.type = "npc_spawn"; a.ref = "Grunt"; a.count = 4; a.plan.wait = true;
        spawn::State sa;
        bool ok2 = spawn::isSpawner(a) && spawn::tick(a, sa, 5, 0, 64, rng).who.empty();
        spawn::wake(sa, 5);
        bool notYet = !spawn::sentAll(a, sa);
        ok2 = ok2 && spawn::tick(a, sa, 5, 0, 64, rng).who.size() == 4 && spawn::tick(a, sa, 6, 4, 64, rng).who.empty() && !sa.done && notYet && spawn::sentAll(a, sa);
        spawn::tick(a, sa, 9, 0, 64, rng);
        CHECK(ok2 && sa.done, "all at once, waiting: the 4 come when woken (an ambush), done once they're down");
        gmap::Entity b; b.type = "npc_spawn"; b.ref = "Grunt";
        CHECK(!spawn::isSpawner(b) && !spawn::endless(b), "a plain spawn point is placed at the start, as before");
        b.plan.mode = 2; b.plan.total = 0;
        CHECK(spawn::endless(b), "keep some coming with no total never ends");
    }
    {   // an area, turned: you're in it inside its box, not outside it
        gmap::Entity t; t.type = "trigger"; t.pos = {10, 0, 5}; t.yaw = 90; t.trig.size = {4, 2.5, 1};
        bool ok = level::inTrigger(t, {10, 0, 6.9}) && level::inTrigger(t, {10.4, 1, 5}) && !level::inTrigger(t, {11, 0, 5}) && !level::inTrigger(t, {10, 0, 7.2})
                  && !level::inTrigger(t, {10, 3, 5}) && !level::inTrigger(t, {10, -1, 5});
        CHECK(ok, "a 4 x 1 m area turned a quarter: 4 m along z, 1 m along x, 2.5 m up");
    }
    gmap::Map m;
    {
        gmap::Entity sp; sp.type = "npc_spawn"; sp.ref = "Grunt"; sp.label = "Back room"; sp.plan.wait = true; sp.count = 3; m.ents.push_back(sp);
        gmap::Entity d; d.type = "door"; d.label = "Back door"; m.ents.push_back(d);
        gmap::Entity t; t.type = "trigger"; t.label = "Hall"; t.pos = {5, 0, 0}; t.trig.size = {2, 2.5, 2};
        t.trig.start = {"Back room"}; t.trig.open = {"Back door"}; t.trig.message = "They heard you"; m.ents.push_back(t);
        gmap::Entity x; x.type = "trigger"; x.label = "Exit"; x.pos = {20, 0, 0}; x.trig.win = true; x.trig.shown = true; m.ents.push_back(x);
        gmap::Entity bell; bell.type = "trigger"; bell.pos = {0, 0, 10}; bell.trig.once = false; bell.trig.message = "Ding"; bell.trig.shut = {"Back door"}; m.ents.push_back(bell);
        m.goal.clear = true; m.goal.limit = 120; m.goal.brief = "Clear it and get out";
    }
    {
        CHECK(level::goalsOn(m) && level::hasExit(m) && level::named(m, "door", "Back door") == 1 && level::named(m, "door", "Back room") == -1,
              "the level asks something of you, things found by name and kind");
        {
            gmap::Map q = m; gmap::Entity sp2 = q.ents[0]; q.ents.push_back(sp2);
            level::State s2; level::World w2; w2.t = 1;
            auto a2 = level::step(q, s2, {5, 0, 0}, w2);
            CHECK(a2.wake.size() == 2 && a2.wake[1] == (int)q.ents.size() - 1, "two spawners sharing a name: the trigger sets both going");
        }
        CHECK(level::freeName(m, "Door") == "Door 1" && level::freeName([&] { gmap::Map q = m; q.ents[1].label = "Door 1"; return q; }(), "Door") == "Door 2", "a free name");
        level::State s; level::World w; w.moreToCome = true;
        auto a = level::step(m, s, {0, 0, 0}, w);
        bool ok = a.wake.empty() && a.messages.empty();
        w.t = 3; a = level::step(m, s, {5, 0, 0.5}, w);
        ok = ok && a.wake.size() == 1 && a.wake[0] == 0 && a.open.size() == 1 && a.open[0] == 1 && a.messages.size() == 1 && a.messages[0] == "They heard you";
        a = level::step(m, s, {5.2, 0, 0}, w); bool still = a.wake.empty() && a.messages.empty();
        level::step(m, s, {0, 0, 0}, w); a = level::step(m, s, {5, 0, 0}, w); bool once = a.wake.empty() && a.messages.empty();
        CHECK(ok && still && once, "walking into the hall wakes the back room, opens its door, says so; standing in it or coming back does nothing more");
        a = level::step(m, s, {0, 0, 10}, w); level::step(m, s, {0, 0, 14}, w); auto a2 = level::step(m, s, {0, 0, 10}, w);
        CHECK(a.messages.size() == 1 && a2.messages.size() == 1 && a2.shut.size() == 1, "a trigger that goes off every time you go back in");
        w.standing = 3; w.t = 20;
        a = level::step(m, s, {20, 0, 0}, w); level::judge(m, s, w);
        CHECK(s.result == 0 && s.reached && a.messages.size() == 1 && a.messages[0] == "Not yet: clear the area first", "the way out with enemies up: not yet");
        auto lines = level::goalLines(m, s, w);
        CHECK(lines.size() == 3 && lines[0] == "Clear the area: 3 up, more to come" && lines[1] == "Then get to the way out" && lines[2] == "Time left 1:40",
              TextFmt("what the screen says (%s | %s)", lines.empty() ? "" : lines[0].c_str(), lines.size() > 2 ? lines[2].c_str() : ""));
        w.standing = 0; w.moreToCome = false; w.t = 30; level::judge(m, s, w);
        CHECK(s.result == 1 && s.endT == 30 && s.why == "You got out", "all down while standing in the way out: done");
        level::Stats st; st.shots = 20; st.hits = 15; st.kills = 3;
        auto sc = level::score(m, s, st, 80);
        CHECK(sc.kills == 300 && sc.accuracy == 375 && sc.health == 240 && sc.time == 450 && sc.total == 1365,
              TextFmt("the score: kills 300, accuracy 375, health 240, time 450 = %d", sc.total));
        level::State late; w.t = 121; w.standing = 1; level::judge(m, late, w);
        CHECK(late.result == -1 && late.why == "Out of time" && level::score(m, late, st, 80).total == 0, "past the time limit: failed, no score");
        level::State dead; w.alive = false; w.t = 10; level::judge(m, dead, w);
        CHECK(dead.result == 0, "down: the level doesn't end itself (you start again)");
    }
    {   // stay alive, no way out
        gmap::Map q; q.goal.survive = 60;
        level::State s; level::World w; w.t = 59; w.standing = 5;
        level::judge(q, s, w); bool before = s.result == 0 && level::goalLines(q, s, w)[0] == "Stay alive: 0:01 to go";
        w.t = 60; level::judge(q, s, w);
        CHECK(before && s.result == 1 && s.why == "You stayed alive", "stay alive 60 s: done at 60");
    }
    {   // saved with the map, and older maps as they were
        gmap::Entity hp; hp.type = "health_pack"; hp.count = 2; hp.heal = 25; hp.respawn = 30; m.ents.push_back(hp);
        gmap::Map back;
        bool ok = gmap::mapFromJson(gmap::mapToJson(m), back) && back.ents.size() == m.ents.size();
        ok = ok && back.goal.clear && back.goal.limit == 120 && back.goal.brief == "Clear it and get out" && back.goal.survive == 0;
        ok = ok && back.ents[0].label == "Back room" && back.ents[0].plan.wait && back.ents[0].plan.mode == 0 && back.ents[0].count == 3 && back.ents[1].label == "Back door";
        const auto& t = back.ents[2].trig;
        ok = ok && back.ents[2].label == "Hall" && t.start.size() == 1 && t.open[0] == "Back door" && t.message == "They heard you" && t.once && !t.win;
        ok = ok && back.ents[3].trig.win && back.ents[3].trig.shown && !back.ents[4].trig.once && back.ents[4].trig.shut.size() == 1;
        ok = ok && back.ents[5].heal == 25 && back.ents[5].count == 2 && back.ents[5].respawn == 30;
        CHECK(ok, "triggers, names, a waiting spawn point, health packs and the goal saved and opened again");
        gmap::Map old;
        ok = gmap::mapFromJson(R"({"format":"gunsmith3d-map","brushes":[],"entities":[{"type":"npc_spawn","pos":[0,0,0],"ref":"Grunt","count":3},{"type":"door","pos":[1,0,0],"width":1}]})", old);
        std::string j = gmap::mapToJson(old);
        CHECK(ok && !level::goalsOn(old) && !old.ents[0].plan.wait && j.find("\"goal\"") == std::string::npos && j.find("\"label\"") == std::string::npos && j.find("\"spawn\"") == std::string::npos,
              "an older map: free play, nothing new saved");
        CHECK(!level::goalsOn(gmap::builtinRange()), "the practice range stays free play");
    }
}
static void radioGone() {   // (the owner's, 0.10.34) the radios are gone: the browser plays music instead
    std::printf("\n== radios gone\n");
    gmap::Map m;
    CHECK(gmap::mapFromJson(R"({"format":"gunsmith3d-map","brushes":[],"entities":[{"type":"radio","pos":[1,0,2],"ref":"https://x.example/s","radio":{"label":"X","volume":0.3,"reach":12,"on":false}},
        {"type":"player_start","pos":[0,0,0]}]})", m) && m.ents.size() == 1 && m.ents[0].type == "player_start", "a map with a radio on it still opens, without the radio");
    int radios = 0; for (auto& x : gmap::builtinRange().ents) if (x.type == "radio") radios++;
    CHECK(radios == 0, "the practice range has no radio");
}
static void roundTurnTest() {
    std::printf("\n== round parts turned\n");
    BodyDef b; b.id = "bar"; b.round = true; b.thick = 10;
    b.pts = {{0, 0}, {100, 0}, {100, 10}, {0, 10}}; b.rad.assign(4, 0); b.bulge.assign(4, 0);
    auto turn = [](BodyDef& d, double deg) {
        turnRoundAxis(d, deg);
        V2 c = centroidOf(d); double a = deg * 3.14159265358979 / 180;
        for (auto& p : d.pts) { double x = p.x - c.x, y = p.y - c.y; p = {c.x + x * std::cos(a) - y * std::sin(a), c.y + x * std::sin(a) + y * std::cos(a)}; }
    };
    BodyDef t = b; turn(t, 30);
    carve::RoundAxis ax = carve::roundAxis(t);
    CHECK(std::fabs(std::atan2(ax.dir.y, ax.dir.x) * 180 / 3.14159265358979 - 30) < 0.01 && std::fabs(ax.R - 5) < 0.01, "turned 30 degrees: its axis turns too, still 10 mm thick");
    BodyDef u = b; turn(u, 90);
    CHECK(u.roundAxis == 1 && std::fabs(carve::roundAxis(u).R - 5) < 0.01, "turned upright: the plain Upright setting");
    BodyDef v = b; turn(v, 30); turn(v, -30);
    CHECK(v.roundAxis == 0, "turned and back: Level again");
    BodyDef w = t; flipBody(w, true);
    CHECK(std::fabs(roundAxisAngle(w) + 30) < 0.01, "flipped: the axis is mirrored with it");
    Design d; d.bodies = {t}; Design r;
    CHECK(designFromJson(designToJson(d), r) && r.bodies[0].roundAxis == 3 && std::fabs(r.bodies[0].roundAxisDeg - 30) < 1e-6, "the turned axis is saved");
}
static void actionKitsTest() {
    std::printf("actionKits\n");
    for (auto& k : ::actionKits()) {
        Design kit = kitDesign(k.key);
        sim::ReliabilityOptions o; o.rounds = 15; o.stallSeconds = 20;
        auto r0 = sim::runReliability(kit, o);
        Design g; g.name = "My gun";   // an empty gun, the kit dropped in somewhere else entirely
        int first = insertKit(g, kit, {300, -120});
        bool moved = first == 0 && std::fabs(g.breech.face.x - 300) < 1e-6 && std::fabs(g.breech.face.y + 120) < 1e-6;
        auto r1 = sim::runReliability(g, o);
        // twice into one gun: the second set of parts gets its own names, and the breech is the second kit's
        Design two = g; insertKit(two, kit, {300, -120});
        std::set<std::string> ids; bool unique = true;
        for (auto& b : two.bodies) unique &= ids.insert(b.id).second;
        bool second = two.bodies.size() == 2 * kit.bodies.size() && two.breech.breech != g.breech.breech;
        Design fresh = loadPreset("blank");   // a new gun from the menu: the kit takes the starting bar's place
        bool wasBlank = untouchedBlank(fresh);
        if (wasBlank) fresh.bodies.clear();
        insertKit(fresh, kit, kit.breech.face);
        auto r2 = sim::runReliability(fresh, o);
        std::printf("  (%s: example fired %d of 15, %d jams; dropped into an empty gun %d, %d jams; into a new gun %d, %d jams)\n", k.key, r0.fired, r0.jams, r1.fired, r1.jams, r2.fired, r2.jams);
        CHECK(wasBlank && !untouchedBlank(fresh) && r2.fired == r0.fired && std::abs(r2.jams - r0.jams) <= (std::string(k.key) == "boltaction" ? 2 : 0), (std::string(k.label) + ": into a new gun, it takes the starting bar's place and works").c_str());
        // (the bolt-action rifle's feeding is chaotic: the same kit placed elsewhere gave 2, 1, 4, 0 jams in 15 before
        // 0.9.36, so its jams may differ by 2; the others match exactly)
        int slack = std::string(k.key) == "boltaction" ? 2 : 0;
        CHECK(moved && unique && second && r1.fired == r0.fired && std::abs(r1.jams - r0.jams) <= slack,
              (std::string(k.label) + ": dropped into another gun, moved and renamed, it works exactly as the example does").c_str());
    }
}

static void handLoadedReliability() {
    std::printf("handLoadedReliability\n");
    for (const char* fm : {"single", "magazine", "internal"}) {
        Design d = loadPreset("single"); d.breech.feedMode = fm;   // (a new gun starts on "Magazine", even with none drawn)
        sim::ReliabilityOptions o; o.rounds = 15; o.stallSeconds = 20;
        auto r = sim::runReliability(d, o);
        std::printf("  (feeds from %s: fired %d of 15)\n", fm, r.fired);
        CHECK(r.fired == 15 && r.jams == 0, "a single shot with no magazine is loaded by hand by the test, whatever Feeds from says");
    }
    // (0.8.56) self-loaders with their magazines taken off: loaded by hand, a round at a time (they used to fire one)
    for (const char* k : {"tilting", "gaspistol", "longrecoil", "blowback"}) {
        Design d = loadPreset(k);
        std::vector<BodyDef> keep; for (auto& b : d.bodies) if (!b.magazine) keep.push_back(b);
        d.bodies = keep;
        sim::ReliabilityOptions o; o.rounds = 8; o.stallSeconds = 20;
        auto r = sim::runReliability(d, o);
        std::printf("  (%s with no magazine: fired %d of 8, %d jams)\n", k, r.fired, r.jams);
        CHECK(r.fired == 8 && r.singleLoad, "a self-loader with no magazine is loaded by hand, every shot");
    }
}

static void gasPistol() {
    std::printf("gasPistol\n");
    Design d = loadPreset("gaspistol");
    CHECK(d.breech.gas.size() == 1 && d.breech.gas[0].piston == "oprod", "the gas pistol has a port driving its operating rod");
    sim::ReliabilityOptions o; o.rounds = 30;
    auto r = sim::runReliability(d, o);
    std::printf("  (gas-operated: fired %d of 30, %d jams)\n", r.fired, r.jams);
    CHECK(r.fired == 30 && r.jams == 0, "the gas-operated pistol fires 30 of 30");
    Design nogas = d; nogas.breech.gas.clear();
    auto n = sim::runReliability(nogas, o);
    std::printf("  (no gas: %d jams, %d failures to eject)\n", n.jams, n.byType[(int)sim::Malf::FailureToEject]);
    CHECK(n.byType[(int)sim::Malf::FailureToEject] >= 20, "without gas its locked slide never opens: the case stays in");
    Design small = d; small.breech.gas[0].portDia = 3.0;
    auto s3 = sim::runReliability(small, o);
    std::printf("  (3 mm port: %d jams)\n", s3.jams);
    CHECK(s3.jams > 0, "too small a port and it doesn't cycle properly");
}

static void revolverCylinder() {
    std::printf("revolverCylinder\n");
    Design d = loadPreset("revolver");
    CHECK(d.breech.cylinder.on && d.breech.cylinder.chambers == 6, "the revolver has a six-chamber cylinder");
    Design back; CHECK(designFromJson(designToJson(d), back) && back.breech.cylinder.on && back.breech.cylinder.chambers == 6, "the cylinder saves and loads");
    auto Sp = sim::build(d);
    sim::Sim& S = *Sp;
    CHECK(sim::hasCylinder(S) && sim::cylinderLive(S) == 6, "loaded: six live rounds");
    sim::run(S, 0.05);
    int clicks = 0, indexes = 0;
    auto pull = [&]() {
        S.events.clear();
        S.pressed = true; S.trigger = true; sim::run(S, 0.05);
        S.pressed = false; S.trigger = false; sim::run(S, 0.15);
        for (auto& e : S.events) { if (e.kind == sim::Ev::Click) clicks++; if (e.kind == sim::Ev::Index) indexes++; }
    };
    for (int k = 0; k < 6; k++) pull();
    std::printf("  (six pulls: %d shots, %d turns, %d left)\n", S.shots, indexes, sim::cylinderLive(S));
    CHECK(S.shots == 6 && indexes == 6 && sim::cylinderLive(S) == 0, "six pulls: the cylinder turns each time and all six fire");
    CHECK(S.spent && sim::chamberedCount(S) == 0, "the fired cases stay in their chambers");
    pull();
    CHECK(S.shots == 6 && clicks >= 1, "a seventh pull just clicks");
    int added = sim::cylinderReload(S);
    CHECK(added == 6 && sim::cylinderLive(S) == 6 && !S.spent, "reloading dumps the cases and fills all six");
    pull();
    CHECK(S.shots == 7, "and it fires again");
    // hand loading: one round at a time into the empty chambers
    auto Hp = sim::build(d); sim::Sim& H = *Hp;
    for (auto& c : H.cyl) c = 0;
    H.chambered = false;
    CHECK(sim::handLoad(H) && sim::handLoad(H) && sim::cylinderLive(H) == 2, "rounds can be put in one at a time");
    sim::ReliabilityOptions o; o.rounds = 30;
    auto r = sim::runReliability(d, o);
    std::printf("  (reliability: fired %d of 30, %d reloads, %d jams)\n", r.fired, r.reloads, r.jams);
    CHECK(r.fired == 30 && r.jams == 0, "the bench test fires 30 of 30, reloading the cylinder");
}

// Several faces pushed out together, corners joined into one, an edge drawn across a face (the 3D vertices tool)
// (0.10.17) a hole through a 3D-vertex part is a hole in the physics: a bar slides through a square frame
static void meshHoles() {
    std::printf("Holes through 3D-vertex parts\n");
    auto rig = [](bool withHole) {
        Design d;
        BodyDef t; t.id = "frame"; t.fixed = true; t.layer = "A"; t.thick = 20; t.pts = {{0, 0}, {40, 0}, {40, 40}, {0, 40}};
        t.rad = {0, 0, 0, 0}; t.bulge = {0, 0, 0, 0};
        if (withHole) {
            double o[4][2] = {{0, 0}, {40, 0}, {40, 40}, {0, 40}}, in[4][2] = {{10, 10}, {30, 10}, {30, 30}, {10, 30}};
            for (auto* q : {o, in}) for (double zz : {10.0, -10.0}) for (int k = 0; k < 4; k++) t.mesh.v.push_back({q[k][0], q[k][1], zz});
            auto on = [](int k) { return k % 4; }; auto of = [](int k) { return 4 + k % 4; };
            auto inn = [](int k) { return 8 + k % 4; }; auto inf = [](int k) { return 12 + k % 4; };
            for (int k = 0; k < 4; k++) {
                t.mesh.f.push_back({on(k), on(k + 1), inn(k + 1), inn(k)});
                t.mesh.f.push_back({of(k), inf(k), inf(k + 1), of(k + 1)});
                t.mesh.f.push_back({on(k), of(k), of(k + 1), on(k + 1)});
                t.mesh.f.push_back({inn(k), inn(k + 1), inf(k + 1), inf(k)});
            }
            meshOrient(t.mesh);
        } else meshFromPart(t);
        BodyDef b; b.id = "bar"; b.layer = "A"; b.thick = 8; b.pts = {{14, 17}, {26, 17}, {26, 23}, {14, 23}};   // (a peg in the hole)
        b.rad = {0, 0, 0, 0}; b.bulge = {0, 0, 0, 0};
        d.bodies = {t, b};
        JointDef j; j.type = "track"; j.a = "bar"; j.b = "world"; j.p = {20, 20}; j.path = {{20, 20}, {100, 20}};
        d.joints = {j};
        return d;
    };
    auto travel = [](const Design& d) {
        auto S = sim::build(d);
        sim::Body* b = S->find("bar");
        S->hand = {true, b, {0, 0}, {0.12, 0.020}};
        sim::run(*S, 0.8);
        return (b->x - b->x0) * 1000;
    };
    double solid = travel(rig(false)), hole = travel(rig(true));
    std::printf("  (a peg pushed along: drawn inside a solid block %.0f mm (it starts overlapping, so they never touch), in the frame's hole %.1f mm)\n", solid, hole);
    CHECK(solid > 20, "a peg drawn inside a solid part is left alone");
    CHECK(hole > 2 && hole < 9, "a peg in the hole moves to the hole's edge (4 mm, a little more pushed hard) and stops there");
    auto sl = carve::slices(rig(true).bodies[0]);
    bool cut = !sl.empty();
    for (auto& x : sl) cut = cut && x.outlines.size() == 1 && !x.cav.empty();
    CHECK(cut, "every slab of the frame: one outline, the hole among its cuts");
}
static void meshEditing() {
    std::printf("\n== 3D mesh editing\n");
    auto box = []() { BodyDef b; b.id = "m"; b.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; b.thick = 10; b.z = 0; fixShape(b); meshFromPart(b); return b.mesh; };
    auto volume = [](const MeshDef& m) {
        std::vector<int> t; meshTriangles(m, t);
        double s = 0;
        for (size_t k = 0; k + 2 < t.size(); k += 3) {
            const P3d &a = m.v[t[k]], &c = m.v[t[k + 1]], &d = m.v[t[k + 2]];
            s += a.x * (c.y * d.z - c.z * d.y) - a.y * (c.x * d.z - c.z * d.x) + a.z * (c.x * d.y - c.y * d.x);
        }
        return std::fabs(s / 6);
    };
    auto closed = [](const MeshDef& m) {   // every edge used once each way: no holes, no doubled walls
        std::map<std::pair<int, int>, int> e;
        for (auto& f : m.f) for (size_t k = 0; k < f.size(); k++) e[{f[k], f[(k + 1) % f.size()]}]++;
        for (auto& [k, n] : e) if (n != 1 || !e.count({k.second, k.first})) return false;
        return true;
    };
    // the face toward +z (the near face), split corner to corner into two faces, both pushed out 5 mm together
    MeshDef m = box();
    int near = -1; for (int f = 0; f < (int)m.f.size(); f++) if (meshFaceNormal(m, f).z > 0.9) near = f;
    std::vector<int> L = near >= 0 ? m.f[near] : std::vector<int>{};
    bool split = L.size() == 4 && meshConnect(m, L[0], L[2]);
    int other = (int)m.f.size() - 1;
    CHECK(split && m.f.size() == 7 && closed(m), "an edge drawn across a face splits it in two, the part still closed");
    CHECK(!meshConnect(m, L[0], L[1]), "two corners already joined by an edge: nothing to connect");
    size_t v0 = m.v.size(), f0 = m.f.size();
    auto moved = meshExtrudeFaces(m, {near, other}, 5);
    std::printf("  (two faces pushed out: %zu new corners, %zu new faces, volume %.0f -> %.0f mm3)\n", m.v.size() - v0, m.f.size() - f0, 8000.0, volume(m));
    CHECK(moved.size() == 4 && m.v.size() - v0 == 4 && m.f.size() - f0 == 4 && closed(m) && std::fabs(volume(m) - (8000 + 40 * 20 * 5)) < 1,
          "two faces side by side pushed out together: one block, walls only round the outside, the volume grown by area x 5 mm");
    // two faces on opposite sides pushed out at once: each grows its own walls
    MeshDef m2 = box();
    int far = -1; for (int f = 0; f < (int)m2.f.size(); f++) { double z = meshFaceNormal(m2, f).z; if (z > 0.9) near = f; if (z < -0.9) far = f; }
    meshExtrudeFaces(m2, {near, far}, 3);
    CHECK(m2.v.size() == 16 && m2.f.size() == 14 && closed(m2) && std::fabs(volume(m2) - 8000 * 1.6) < 1, "the near and far faces pushed out at once: thicker by 3 mm on each side");
    // two corners at either end of an edge joined into one: the box becomes a wedge, still closed
    MeshDef m3 = box();
    int a = -1, b = -1;
    for (auto& f : m3.f) for (size_t k = 0; k < f.size() && a < 0; k++) { a = f[k]; b = f[(k + 1) % f.size()]; }
    P3d mid{(m3.v[a].x + m3.v[b].x) / 2, (m3.v[a].y + m3.v[b].y) / 2, (m3.v[a].z + m3.v[b].z) / 2};
    int j = meshMergeVerts(m3, {a, b}, mid);
    CHECK(j >= 0 && m3.v.size() == 7 && m3.f.size() == 6 && closed(m3) && std::fabs(m3.v[j].x - mid.x) < 1e-9 && volume(m3) < 8000,
          "two corners joined into one, half way between: 7 corners, the faces closed round it");
    MeshDef m4 = box();
    std::vector<int> all; for (int v = 0; v < (int)m4.v.size(); v++) all.push_back(v);
    CHECK(meshMergeVerts(m4, all, {0, 0, 0}) < 0 && m4.v.size() == 8, "joining every corner is refused: the part is left as it was");
    // side edges (across the thickness) split on a flat part: one at a corner, then pulled out; then a ring all round
    {
        BodyDef p; p.id = "s"; p.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; p.thick = 10; p.z = 0; fixShape(p);
        int nv = splitSideEdge(p, 1);   // the corner at (40, 0)
        bool ok = nv >= 0 && meshShaped(p) && p.mesh.v.size() == 9 && closed(p.mesh);
        P3d c = ok ? p.mesh.v[nv] : P3d{};
        std::printf("  (side edge split: new corner at %.1f %.1f %.1f, volume %.0f)\n", c.x, c.y, c.z, ok ? volume(p.mesh) : 0.0);
        CHECK(ok && std::fabs(c.x - 40) < 1e-6 && std::fabs(c.y) < 1e-6 && std::fabs(c.z) < 1e-6 && std::fabs(volume(p.mesh) - 8000) < 1,
              "a side edge split: the part a 3D mesh, a corner half way through the thickness, the same solid");
        int faces5 = 0; for (auto& f : p.mesh.f) if (std::find(f.begin(), f.end(), nv) != f.end()) faces5++;
        CHECK(faces5 == 2, "the new corner is on both side faces that share the edge");
        p.mesh.v[nv].x += 6; meshSync(p);
        double vv = volume(p.mesh);
        std::printf("  (pulled out 6 mm: volume %.0f, length %.1f)\n", vv, p.pts.empty() ? 0.0 : [&] { double a = 1e9, b = -1e9; for (auto& q : p.pts) { a = std::min(a, q.x); b = std::max(b, q.x); } return b - a; }());
        CHECK(closed(p.mesh) && vv > 8000 + 1, "pulling it out points that corner's side: the part grows");
        BodyDef r; r.id = "r"; r.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; r.thick = 10; r.z = 2; fixShape(r);
        auto ring = splitAllSideEdges(r);
        bool mid = ring.size() == 4;
        for (int v : ring) mid = mid && std::fabs(r.mesh.v[v].z - 2) < 1e-6;
        CHECK(mid && closed(r.mesh) && r.mesh.f.size() == 10 && std::fabs(volume(r.mesh) - 8000) < 1,
              "every side edge split: a ring of 4 corners at the middle of the thickness, each side face in two, the same solid");
        BodyDef t = r; t.round = true; t.mesh = {};
        CHECK(splitSideEdge(t, 0) < 0, "a turned part's side edges aren't split");
    }
}

static void meshParts() {
    std::printf("meshParts\n");
    BodyDef b; b.id = "m"; b.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; b.thick = 10; b.z = 0;
    fixShape(b);
    // the same convention as parts shaped in depth: their triangles turn outward the same way
    auto vol = [](const std::vector<P3d>& v, const std::vector<int>& t) {
        double s = 0;
        for (size_t k = 0; k + 2 < t.size(); k += 3) {
            const P3d &a = v[t[k]], &c = v[t[k + 1]], &d = v[t[k + 2]];
            s += a.x * (c.y * d.z - c.z * d.y) - a.y * (c.x * d.z - c.z * d.x) + a.z * (c.x * d.y - c.y * d.x);
        }
        return s / 6;
    };
    BodyDef ds = b; ds.depthOff.assign(4, V2{0, 0}); ds.depthZn = {1, 0, 0, 0}; ds.depthZf.assign(4, 0.0); ds.depthRef = ds.pts;
    std::vector<P3d> dv; std::vector<int> dt; depthTriangles(ds, dv, dt);
    meshFromPart(b);
    CHECK(meshShaped(b) && b.mesh.v.size() == 8 && b.mesh.f.size() == 6, "a box becomes 8 corners and 6 faces");
    std::vector<int> mt; meshTriangles(b.mesh, mt);
    double vm = vol(b.mesh.v, mt), vd = vol(dv, dt);
    std::printf("  (box volume %.0f mm3; shaped-in-depth volume %.0f)\n", vm, vd);
    CHECK(std::fabs(std::fabs(vm) - 8000) < 1 && (vm > 0) == (vd > 0), "its faces turn outward, the same way as parts shaped in depth");
    auto sec = meshSection(b.mesh, 0.3);
    double a = 0; if (!sec.empty()) for (size_t i = 0; i < sec[0].size(); i++) { auto &p = sec[0][i], &q = sec[0][(i + 1) % sec[0].size()]; a += p.x * q.y - q.x * p.y; }
    CHECK(sec.size() == 1 && sec[0].size() == 4 && std::fabs(std::fabs(a / 2) - 800) < 1e-6, "cut through its depth: the 40 x 20 outline");
    // a ring through the middle of its thickness, made smaller: the sides cave in
    auto ring = meshCut(b.mesh, 2, 0.0);
    CHECK(ring.size() == 4, "a ring through the thickness adds a corner on each of the 4 side edges");
    for (int v : ring) { auto& p = b.mesh.v[v]; p.x = 20 + (p.x - 20) * 0.5; p.y = 10 + (p.y - 10) * 0.5; }
    meshOrient(b.mesh);
    auto mid = meshSection(b.mesh, 0.0), face = meshSection(b.mesh, 4.9);
    auto ar = [](const std::vector<V2>& s) { double a = 0; for (size_t i = 0; i < s.size(); i++) { auto &p = s[i], &q = s[(i + 1) % s.size()]; a += p.x * q.y - q.x * p.y; } return std::fabs(a / 2); };
    double am = mid.empty() ? 0 : ar(mid[0]), af = face.empty() ? 0 : ar(face[0]);
    std::printf("  (caved in: %.0f mm2 at the middle, %.0f near a face)\n", am, af);
    CHECK(std::fabs(am - 200) < 1 && af > 700, "caved in at the middle, full size at the faces");
    meshSync(b);
    auto sl = carve::slices(b);
    double mn = 1e9, mx = 0;
    for (auto& s : sl) for (auto& o : s.outlines) { mn = std::min(mn, ar(o)); mx = std::max(mx, ar(o)); }
    std::printf("  (%d slabs for the physics, %.0f to %.0f mm2)\n", (int)sl.size(), mn, mx);
    CHECK(sl.size() >= 6 && mn < 400 && mx > 650, "the physics' slabs follow the waist");
    CHECK(std::fabs(b.thick - 10) < 1e-9 && b.pts.size() == 4, "its outline is its biggest cross-section; its thickness the mesh's");
    // moved as a whole (the Select tool moves the outline): the mesh goes along
    for (auto& p : b.pts) p.x += 5;
    meshSync(b);
    double minx = 1e9; for (auto& p : b.mesh.v) minx = std::min(minx, p.x);
    CHECK(std::fabs(minx - 5) < 1e-9, "moving the part moves the mesh");
    // pushed out: a face extruded 6 mm
    b.mesh = {}; b.pts = {{5, 0}, {45, 0}, {45, 20}, {5, 20}}; fixShape(b); meshFromPart(b);   // (a plain box again)
    int top = -1;
    for (int f = 0; f < (int)b.mesh.f.size(); f++) { P3d n = meshFaceNormal(b.mesh, f); if (n.x > 0.9) top = f; }
    CHECK(top >= 0, "the front end face points forward");
    size_t nf = b.mesh.f.size();
    auto moved = meshExtrude(b.mesh, top, 6);
    double maxx = -1e9; for (auto& p : b.mesh.v) maxx = std::max(maxx, p.x);
    CHECK(!moved.empty() && b.mesh.f.size() > nf && std::fabs(maxx - 51) < 1e-9, "pushing the front face out 6 mm makes it longer, with new side faces");
    // saved and read back
    Design D; D.bodies.push_back(b);
    Design R;
    CHECK(designFromJson(designToJson(D), R) && R.bodies.size() == 1 && R.bodies[0].mesh.v.size() == b.mesh.v.size() && R.bodies[0].mesh.f == b.mesh.f, "a mesh part saves and loads");
    // corners removed: the faces close up
    MeshDef box = b.mesh;
    size_t nv = box.v.size();
    CHECK(meshRemoveVerts(box, {0}) && box.v.size() == nv - 1, "a corner can be taken away");
    std::vector<int> bt; meshTriangles(box, bt);
    CHECK(vol(box.v, bt) > 0, "and the part stays closed");
    // a real gun with its slide made a mesh still runs
    for (int meshed = 0; meshed < 2; meshed++) {
        Design g = loadPreset("blowback");
        if (meshed) for (auto& p : g.bodies) if (p.id == "slide" || p.id == "slide_f") { fixShape(p); meshFromPart(p); }
        sim::ReliabilityOptions o; o.rounds = 10;
        auto r = sim::runReliability(g, o);
        std::printf("  (blowback, slide %s: fired %d of 10)\n", meshed ? "a 3D mesh" : "as drawn", r.fired);
        if (meshed) CHECK(r.fired >= 9, "the blowback pistol still cycles with its slide made a 3D mesh");
    }
}

static void woodPenetration() {
    std::printf("woodPenetration\n");
    struct R { const char* name; double g, mm, v; } rs[] = {{".22 LR", 2.6, 5.7, 370}, {".380", 6.2, 9.0, 290}, {"9 mm", 7.45, 9.01, 360},
                                                          {"00 buck pellet", 3.5, 8.4, 400}, {"5.56", 4.0, 5.7, 940}, {".308", 9.5, 7.82, 850}};
    for (auto& r : rs) std::printf("  (%s: through %.0f cm of wood; out of a 19 mm board at %.0f m/s)\n", r.name,
                                   100 * pen::reach(r.g / 1000, r.mm / 1000, r.v), pen::exitSpeed(r.g / 1000, r.mm / 1000, r.v, 0.019));
    double p9 = pen::reach(0.00745, 0.00901, 360), r556 = pen::reach(0.004, 0.0057, 940), p22 = pen::reach(0.0026, 0.0057, 370);
    CHECK(p9 > 0.1 && p9 < 0.3, "a 9 mm goes through 10-30 cm of wood");
    CHECK(r556 > p9 && r556 < 0.6, "a rifle round goes further, but not through half a metre");
    CHECK(p22 < p9, "a .22 doesn't get as far as a 9 mm");
    CHECK(pen::exitSpeed(0.00745, 0.00901, 360, 0.045) > 200, "a 9 mm goes through a wooden door and keeps most of its speed");
    CHECK(pen::exitSpeed(0.00745, 0.00901, 360, 0.5) == 0, "but not through a thick beam");
    CHECK(pen::woodLike("plywood") && pen::woodLike("door_wood") && !pen::woodLike("concrete") && !pen::woodLike("steel"), "only wood");
    gmap::Brush b = gmap::makeBox({0, 0, 0}, {0.02, 2, 2}, 0);   // a 2 cm board
    CHECK(std::fabs(pen::brushExit(b, {0, 1, 1}, {1, 0, 0}) - 0.02) < 1e-9, "straight through a board: its thickness");
    double sl = pen::brushExit(b, {0, 1, 1}, gmap::norm(gmap::V3{1, 0, 1}));
    CHECK(std::fabs(sl - 0.02 * std::sqrt(2.0)) < 1e-9, "at an angle: a longer way through");
}

static void doorsBlock() {
    std::printf("doorsBlock\n");
    // a wall across the way with a 1 m doorway, a wooden door in it
    gmap::Map m; m.brushes.push_back(gmap::makeBox({-50, -1, -50}, {50, 0, 50}, 0));
    m.brushes.push_back(gmap::makeBox({4, 0, -10}, {4.5, 3, -0.5}, 0));
    m.brushes.push_back(gmap::makeBox({4, 0, 0.5}, {4.5, 3, 10}, 0));
    m.brushes.push_back(gmap::makeBox({4, 2.2, -0.5}, {4.5, 3, 0.5}, 0));
    gmap::Entity d; d.type = "door"; d.pos = {4.25, 0, 0}; d.yaw = 0; d.width = 1.0; d.ref = "wood";
    m.ents.push_back(d);
    double t = doors::ray(m, {0, 1.5, 0}, {1, 0, 0}, 20);
    CHECK(std::fabs(t - 4.25) < 0.01, "a shut door stops a bullet");
    CHECK(doors::ray(m, {0, 2.5, 0}, {1, 0, 0}, 20) < 0, "but not over its top");
    gmap::Map glass = m; glass.ents[0].ref = "glass";
    CHECK(doors::ray(glass, {0, 1.5, 0}, {1, 0, 0}, 20) < 0, "a glass door lets bullets and sight through");
    // an NPC behind it doesn't see you
    unsigned rng = 1; std::vector<npcai::Event> ev;
    gmap::V3 youFeet{10, 0, 0}, youEye{10, 1.62, 0};
    NpcDef h = npcPreset("human"); h.behaviour = "chase"; h.attack = "melee"; h.reach = 1.2; h.damage = 25;
    std::vector<npcai::Actor> A{npcai::spawn(h, {0, 0, 0}, 0, nullptr)};
    for (int k = 0; k < 120; k++) { doors::swing(m, 1.0 / 60); ev.clear(); npcai::think(A, m, youEye, youFeet, true, 1.0 / 60, ev, rng); }
    CHECK(!A[0].aware, "an NPC doesn't see you through a shut door");
    // it hears a shot, opens the door and comes through
    npcai::hear(A, youFeet, 50);
    bool struck = false, opened = false;
    for (int k = 0; k < 900 && !struck; k++) {
        doors::swing(m, 1.0 / 60); ev.clear(); npcai::think(A, m, youEye, youFeet, true, 1.0 / 60, ev, rng);
        opened = opened || doors::isOpen(m, 0);
        for (auto& e : ev) if (e.kind == npcai::Event::Melee) struck = true;
    }
    std::printf("  (door opened: %s, reached you: %s, at x %.1f)\n", opened ? "yes" : "no", struck ? "yes" : "no", A[0].body.feet.x);
    CHECK(opened && struck, "an NPC opens a shut door in its way and comes through");
    // the player is kept out of a shut one
    gmap::Map m2 = m; gmap::Player p; p.feet = {4.1, 0, 0};
    doors::step(m2, p, 1.0 / 60);
    CHECK(p.feet.x < 4.25 - 0.29, "a shut door keeps you out");
}

static void shotSounds() {
    std::printf("Shot sounds\n");
    auto cart = [](const char* n) { for (auto& c : cartridgePresets()) if (c.name == n) return c; return Cartridge(); };
    ShotMix p = shotMix(cart(".380 ACP"), 89), r = shotMix(cart("5.56x45mm"), 406);
    CHECK(p.rifleGain == 0 && std::fabs(p.pistolPitch - 1) < 0.03, ".380 in a short barrel: the pistol recording, as recorded");
    CHECK(r.pistolGain == 0 && std::fabs(r.riflePitch - 1) < 0.03 && std::fabs(r.blast - 1) < 0.1, "5.56 in 16 inches: the rifle recording, as recorded");
    CHECK(shotMix(cart("7.62x54mmR"), 700).riflePitch < r.riflePitch - 0.08, "a bigger rifle round sounds lower");
    CHECK(shotMix(cart(".22 LR"), 150).pistolPitch > p.pistolPitch + 0.05, "a .22 sounds higher than a .380");
    ShotMix nine = shotMix(cart("9x19mm"), 100);
    CHECK(nine.pistolGain > nine.rifleGain && nine.rifleGain > 0, "9 mm: mostly pistol, a little rifle");
    CHECK(shotMix(cart("5.56x45mm"), 180).blast > r.blast * 1.8, "a short barrel on a rifle round: more blast");
    CHECK(shotMix(400, 420, 100).crackGain > shotMix(400, 300, 100).crackGain, "a supersonic pistol bullet adds the crack");
    CHECK(shotMix(cart("7.62x54mmR"), 700).boomGain > shotMix(cart(".22 LR"), 150).boomGain, "the thump grows with the round");
    CHECK(p.tailGain > 0.2f && r.tailGain > 0.2f, "both cut-short recordings get the made-up echo");
    CHECK(synthBoom(0, 48000).size() > 10000 && synthTail(1, 48000).size() > 60000, "the made-up layers are built");
    CHECK(actionMix(1.0, -1).pitch < actionMix(0.1, -1).pitch && actionMix(0.25, 8).gain > actionMix(0.25, 1).gain, "heavier parts deeper, faster louder");
}

// (0.10.36, the owner's: "a series of generic reloads ... rather than having them manually keyed, and have it so that
// the player can adjust the positions"; and Spore's way: moves made once against generic parts, fitted to any body):
// the game's moves on the examples, through the physics
static void movesTest() {
    std::printf("\n== the hands' moves\n");
    auto gapOf = [](sim::Sim& S) { return sim::breechGap(S); };
    // ---- the action worked by the game's move on every example that has one: it opens as far as the reliability
    // test opens it, and it comes home with a round in
    for (const char* key : {"blowback", "tilting", "boltaction", "pumpshotgun", "gaspistol", "longrecoil", "belted", "derringer", "straightpull", "single"}) {
        Design d = loadPreset(key);
        auto S = sim::build(d); sim::run(*S, 0.3);
        moves::Gun g = moves::read(*S);
        int kind = moves::chosen(d, g, "work_action");
        if (kind < 0) { std::printf("  %s: no action to work\n", key); continue; }
        sim::setKey(*S, "fire", true); sim::run(*S, 0.05); sim::setKey(*S, "fire", false); sim::run(*S, 0.5);
        S->malf = sim::Malf::None;
        bool chambered0 = S->chambered;
        double most = 0;
        bool played = sim::playAnim(*S, "work_action");
        int steps = 0;
        for (; steps < 1200 && sim::animPlaying(*S); steps++) { sim::run(*S, 0.005); most = std::max(most, gapOf(*S)); }
        sim::run(*S, 0.5);
        std::printf("  %-12s %-22s stroke %5.1f mm: opened %5.1f mm in %.2f s, home %d, chambered %d->%d, malf %s\n", key, moves::kindInfo(kind).name, g.stroke, most,
                    steps * 0.005, (int)sim::inBattery(*S), (int)chambered0, (int)S->chambered, sim::malfName(S->malf));
        // (the long-recoil example's bolt only parts from its barrel under recoil, its catch holding the bolt as the barrel
        // runs home: a hand draws both back together, the same as the reliability test's hand did)
        if (std::string(key) == "longrecoil") std::printf("  (long recoil: bolt and barrel come back together by hand)\n");
        else if (kind == moves::SWING) CHECK(played && most >= d.breech.cart.oal * 0.4, TextFmt("%s: the %s move swings it open", key, moves::kindInfo(kind).name));
        else CHECK(played && most >= std::min(g.stroke * 0.85, d.breech.cart.oal + 2), TextFmt("%s: the %s move opens it far enough to feed", key, moves::kindInfo(kind).name));
        CHECK(sim::inBattery(*S), TextFmt("%s: it comes home", key));
    }
    // ---- a magazine changed by the game's move: the old one out, a fresh one in; empty, the slide goes forward on a round
    for (const char* key : {"blowback", "tilting", "gaspistol"}) {
        Design d = loadPreset(key);
        auto S = sim::build(d); sim::run(*S, 0.3);
        moves::Gun g = moves::read(*S);
        CHECK(moves::chosen(d, g, "reload") == moves::MAG, TextFmt("%s: a gun with a magazine well changes the magazine", key));
        sim::Body* M = sim::seatedMag(*S);
        if (M) M->rounds = 2;
        bool played = playMove(*S, "reload");
        sim::Body* N = sim::seatedMag(*S);
        std::printf("  %-10s reload: played %d, seated %d with %d rounds (cap %d)\n", key, (int)played, N != nullptr, N ? N->rounds : -1, g.cap);
        CHECK(played && N && N != M && N->rounds >= g.cap - 1, TextFmt("%s: the reload move seats a fresh magazine", key));
        // empty: the magazine and the chamber, then the empty reload
        if (N) N->rounds = 0;
        S->chambered = false;
        played = playMove(*S, "reload_empty");
        sim::run(*S, 0.4);
        std::printf("  %-10s empty reload: played %d, chambered %d, malf %s\n", key, (int)played, (int)S->chambered, sim::malfName(S->malf));
        CHECK(played && S->chambered, TextFmt("%s: the empty reload chambers a round", key));
    }
    // ---- hand loading: rounds pushed in one at a time
    for (const char* key : {"pumpshotgun", "single"}) {
        Design d = loadPreset(key);
        auto S = sim::build(d); sim::run(*S, 0.3);
        moves::Gun g = moves::read(*S);
        int kind = moves::chosen(d, g, "reload");
        for (auto& b : S->bodies) if (b.builtInMag) b.rounds = 0;
        S->chambered = false;
        bool played = playMove(*S, "reload", 12);
        sim::run(*S, 0.4);
        int in = 0; for (auto& b : S->bodies) if (b.builtInMag && !b.gone) in += b.rounds;
        std::printf("  %-12s %s: played %d, %d in the magazine, chambered %d\n", key, kind >= 0 ? moves::kindInfo(kind).name : "none", (int)played, in, (int)S->chambered);
        CHECK(kind == moves::LOAD && played && (in > 0 || S->chambered), TextFmt("%s: loaded by hand, round by round", key));
    }
    // ---- inspect fits everything
    {
        Design r = loadPreset("revolver");
        CHECK(moves::chosen(r, moves::read(r), "inspect") == moves::INSPECT, "every gun can be looked over");
    }
    // ---- (0.10.41) the moves that were missing: revolvers, cap and ball, muzzle loaders, belts, jam drills
    {
        auto bangs = [](sim::Sim& S) { int n = 0; for (auto& e : S.events) n += e.kind == sim::Ev::Bang; return n; };
        auto fire = [&](sim::Sim& S, int n) {
            int b0 = bangs(S);
            for (int i = 0; i < n; i++) {
                sim::setKey(S, "fire", true); S.pressed = S.trigger = true; sim::run(S, 0.06);
                sim::setKey(S, "fire", false); S.pressed = S.trigger = false; sim::run(S, 0.45);
            }
            return bangs(S) - b0;
        };
        auto play = [](sim::Sim& S, const std::string& slot, double most) {
            if (!sim::playAnim(S, slot)) return -1.0;
            double len = animLength(S.anim);
            for (int i = 0; i < most * 100 && sim::animPlaying(S); i++) sim::run(S, 0.01);
            sim::run(S, 0.3);
            return len;
        };
        auto loose = [](sim::Sim& S) { int n = 0; for (auto& b : S.bodies) n += !b.gone && b.isRound && b.rs == sim::RS::Loose; return n; };
        auto cylStr = [](sim::Sim& S) { std::string t; for (int j = 0; j < (int)S.cyl.size(); j++) t += char('0' + sim::cylinderState(S, j)); return t; };
        for (int gate = 0; gate < 2; gate++) for (int sl = 0; sl < 2; sl++) {   // a revolver: swung out or through its gate
            if (gate && sl) continue;
            Design d = loadPreset("revolver");
            d.moves["reload"].set["gate"] = gate; d.moves["reload"].set["speedloader"] = sl;
            auto S = sim::build(d); sim::run(*S, 0.3);
            int f1 = fire(*S, 4), l0 = loose(*S);
            std::string before = cylStr(*S);
            int kind = moves::chosen(d, moves::read(*S), "reload");
            double len = play(*S, "reload", 60);
            std::string after = cylStr(*S);
            int out = loose(*S) - l0, f2 = fire(*S, 6);
            std::printf("  revolver (%s): fired %d, cylinder %s -> %s, %d cases out, %.1f s, then fired %d of 6\n",
                        gate ? "loading gate" : sl ? "swung out, speedloader" : "swung out, two at a time", f1, before.c_str(), after.c_str(), out, len, f2);
            CHECK(kind == moves::CYL && after == std::string(after.size(), '1') && out >= f1 && f2 == 6, TextFmt("a revolver reloaded %s fires six again", gate ? "through its gate" : "swung out"));
        }
        {   // cap and ball: powder, ball and lever for each chamber, then a cap on each
            Design d = loadPreset("capandball");
            auto S = sim::build(d); sim::run(*S, 0.3);
            muzzle::loadNow(*S); sim::run(*S, 0.2);
            int f1 = fire(*S, 3);
            int kind = moves::chosen(d, moves::read(*S), "reload");
            double len = play(*S, "reload", 200);
            std::string after = cylStr(*S);
            int caps = 0; for (auto c : S->capped) caps += c;
            int f2 = fire(*S, 6);
            std::printf("  cap and ball: fired %d, loaded %s with %d caps in %.1f s, then fired %d of 6\n", f1, after.c_str(), caps, len, f2);
            CHECK(kind == moves::FRONT && after == std::string(after.size(), '1') && caps >= 6 && f2 >= 5, "cap and ball: each chamber loaded from the front and capped");
        }
        for (const char* key : {"musket", "musket:flint", "musket:wheel", "musket:match"}) {   // powder, ball, ramrod, prime, cock
            Design d = loadPreset(key);
            auto S = sim::build(d); sim::run(*S, 0.3);
            muzzle::loadNow(*S); sim::run(*S, 0.2);
            int f1 = fire(*S, 1);
            int kind = moves::chosen(d, moves::read(*S), "reload");
            double len = play(*S, "reload", 200);
            bool rammed = !S->charge.empty() && S->charge[0].rammed && S->charge[0].balls == 1 && S->charge[0].grains > 10;
            int caps = 0; for (auto c : S->capped) caps += c;
            int f2 = fire(*S, 1);
            std::printf("  %-13s fired %d, loaded %d (rammed %d, primed %d) in %.1f s, then fired %d\n", key, f1, (int)S->chambered, (int)rammed, caps, len, f2);
            CHECK(kind == moves::MUZZLE && rammed && caps >= 1 && (f2 == 1 || std::string(key) != "musket"), TextFmt("%s: loaded down the muzzle by hand, rammed and primed", key));
        }
        {   // a belt laid in
            Design d = loadPreset("belted");
            auto S = sim::build(d); sim::run(*S, 0.3);
            for (auto& b : S->bodies) if (b.builtInMag) b.rounds = 0;
            S->chambered = false;
            int kind = moves::chosen(d, moves::read(*S), "reload");
            double len = play(*S, "reload", 60);
            int in = 0; for (auto& b : S->bodies) if (b.builtInMag && !b.gone) in += b.rounds;
            int f2 = fire(*S, 5);
            std::printf("  belt: %d in the belt, chambered %d, %.1f s, then fired %d of 5\n", in, (int)S->chambered, len, f2);
            CHECK(kind == moves::BELT && in > 0 && f2 == 5, "a belt is laid in and charged");
        }
        {   // the drill suits the jam
            Design d = loadPreset("blowback");
            auto S = sim::build(d); sim::run(*S, 0.3);
            S->malf = sim::Malf::Stovepipe;
            int a = moves::chosen(d, moves::read(*S), "clear_jam");
            S->malf = sim::Malf::DoubleFeed;
            int b = moves::chosen(d, moves::read(*S), "clear_jam");
            S->malf = sim::Malf::Squib;
            int c = moves::chosen(d, moves::read(*S), "clear_jam");
            CHECK(a == moves::SWEEP && b == moves::CLEAR && c == moves::ROD, "a stovepipe is swept, a double feed stripped, a squib rodded out");
        }
        for (const char* key : {"blowback", "tilting", "boltaction", "pumpshotgun"}) for (const char* drill : {"sweep", "clear", "push", "rod"}) {
            if (std::string(key) == "pumpshotgun" && std::string(drill) == "push") continue;   // (pushing a pump home doesn't cycle it)
            Design d = loadPreset(key);
            d.moves["clear_jam"].kind = drill;
            auto S = sim::build(d); sim::run(*S, 0.3);
            fire(*S, 1);
            if (std::string(drill) == "rod") S->boreBlocked = true;
            double len = play(*S, "clear_jam", 60);
            bool home = sim::inBattery(*S), blocked = S->boreBlocked;
            int f2 = fire(*S, 1);
            std::printf("  %-12s %-5s %.1f s, home %d, bore blocked %d, then fired %d\n", key, drill, len, (int)home, (int)blocked, f2);
            bool needsWork = std::string(key) == "boltaction" && std::string(drill) == "push";   // (a bolt pushed home over nothing)
            CHECK(len > 0 && home && !blocked && (f2 == 1 || needsWork), TextFmt("%s: the %s drill leaves it home and firing", key, drill));
        }
    }
    // ---- the player's changes: a spot moved goes into the keys, follows the gun when it's moved, and is saved
    {
        Design d = loadPreset("blowback");
        moves::Gun g = moves::read(d);
        auto sp = moves::spots(d, g, "work_action");
        CHECK(!sp.empty() && sp[0].key == "grab", "the slide's grab is a spot the player can move");
        Animation a0 = moves::make(d, g, "work_action");
        d.moves["work_action"].spots["grab"] = {-6, 2, 0};
        d.moves["work_action"].set["back"] = 8;
        Animation a1 = moves::make(d, g, "work_action");
        double dx = 1e9;
        for (size_t i = 0; i < a0.keys.size() && i < a1.keys.size(); i++)
            if (a0.keys[i].gripS && a1.keys[i].gripS) { dx = a1.keys[i].support.at.x - a0.keys[i].support.at.x; break; }
            else if (a0.keys[i].gripF && a1.keys[i].gripF) { dx = a1.keys[i].firing.at.x - a0.keys[i].firing.at.x; break; }
        std::printf("  the grab moved 6 mm back: the gripping key moved %.1f mm\n", dx);
        CHECK(std::fabs(dx + 6) < 0.6, "a moved spot moves the hand there");
        Design back;
        CHECK(designFromJson(designToJson(d), back) && back.moves.count("work_action") && std::fabs(back.moves["work_action"].spots["grab"][0] + 6) < 1e-9 &&
                  std::fabs(back.moves["work_action"].set["back"] - 8) < 1e-9, "the player's changes are saved with the gun");
        d.moves["reload"].kind = "clip";   // a move that doesn't suit this gun is ignored
        CHECK(moves::chosen(d, g, "reload") == moves::MAG, "a move picked that doesn't suit the gun falls back to the game's pick");
        CHECK(designToJson(loadPreset("blowback")).find("\"moves\"") == std::string::npos, "a gun nobody changed saves no moves");
        // moved: the guess follows the gun, the nudge stays the nudge
        Design mv = loadPreset("blowback");
        translateDesign(mv, 25, 0);
        moves::Gun g2 = moves::read(mv);
        auto s2 = moves::spots(mv, g2, "work_action");
        CHECK(!s2.empty() && std::fabs(s2[0].guess.x - sp[0].guess.x - 25) < 1, "moving the whole gun moves the guessed spot with it");
        auto setsN = moves::settings(d, g, "work_action");
        CHECK(!setsN.empty(), "the move has settings to nudge");
    }
    // ---- the speed setting: quicker moves finish sooner
    {
        Design d = loadPreset("blowback");
        moves::Gun g = moves::read(d);
        auto lastKey = [](const Animation& a) { return a.keys.empty() ? 0.0 : a.keys.back().t; };   // (the way back to the hold after it isn't the move's)
        double t1 = lastKey(moves::make(d, g, "reload"));
        d.moves["reload"].set["speed"] = 2;
        double t2 = lastKey(moves::make(d, g, "reload"));
        std::printf("  reload: %.2f s, at twice the speed %.2f s\n", t1, t2);
        CHECK(t2 < t1 * 0.6, "twice the speed takes about half the time");
    }
}
// (0.8.58) the hand's skin is one smooth closed surface; a knuckle can be placed on its own
// (0.10.27) a rifle's support hand under the fore-end: palm up, the fingers up the far side, the thumb along the near side,
// the elbow down; hands built the right way round; older blueprints' untouched holds upgraded, chosen ones kept
static void cradleHoldTest() {
    std::printf("\n== support hand cradling the fore-end\n");
    auto fmt1 = [](double v) { char b[32]; std::snprintf(b, sizeof b, "%.1f", v); return std::string(b); };
    using nlohmann::json;
    // every hand is its own side's hand: (X x Y) . Z = side in the gun's coordinates
    {
        Design d = loadPreset("boltaction");
        int bad = 0;
        for (double ang : {0.0, 30.0, 95.0, 105.0, 145.0, 180.0})
            for (int side : {1, -1})
                for (int cr = 0; cr < 2; cr++) {
                    HandHold h = d.pose.support; h.angle = ang; h.cradle = cr; h.under = false;
                    HandFrame f = handFrame(d, h, side);
                    HV c{f.X.y * f.Y.z - f.X.z * f.Y.y, f.X.z * f.Y.x - f.X.x * f.Y.z, f.X.x * f.Y.y - f.X.y * f.Y.x};
                    double det = c.x * f.Z.x + c.y * f.Z.y + c.z * f.Z.z;
                    if (!f.on || std::fabs(det - side) > 0.05) bad++;
                }
        CHECK(bad == 0, ("every hand frame is its own side's hand (none mirrored): " + std::to_string(bad) + " wrong").c_str());
    }
    for (const char* pr : {"boltaction", "pumpshotgun"}) {
        Design d = loadPreset(pr);
        const HandHold& h = d.pose.support;
        CHECK(h.on && h.cradle && !h.under, (std::string(pr) + ": its support hand rests the fore-end in the palm").c_str());
        const BodyDef* fore = nullptr;
        for (auto& b : d.bodies) if (b.id == h.part) fore = &b;
        if (!fore) { CHECK(false, (std::string(pr) + ": the fore-end is there").c_str()); continue; }
        double ylo = 1e9, yhi = -1e9;
        for (auto& p : fore->pts) { ylo = std::min(ylo, p.y); yhi = std::max(yhi, p.y); }
        double zNear = fore->z - fore->thick / 2, zFar = fore->z + fore->thick / 2;   // (the support hand's side is -z)
        HandFrame f = handFrame(d, h, -1);
        DigitPose dg[DIGIT_COUNT];
        digitsOf(h, "support", dg, &d);
        HV palm = handToGun(f, {0, 0, 0});
        CHECK(palm.y > yhi - 2 && f.Y.y < -0.9, (std::string(pr) + ": the palm is under it, facing up (palm at " + fmt1(palm.y) + ", its bottom " + fmt1(yhi) + ")").c_str());
        int deep = 0, farUp = 0, thumbNear = 0;
        double worst = 0;
        for (auto& b : handBones(dg)) {
            HV a = handToGun(f, b.a), e = handToGun(f, b.b);
            for (double s : {0.5, 1.0}) {
                HV q{a.x + (e.x - a.x) * s, a.y + (e.y - a.y) * s, a.z + (e.z - a.z) * s};
                for (auto& o : d.bodies) {
                    if (o.magazine || o.pts.size() < 3) continue;
                    double in = std::min(q.z - (o.z - o.thick / 2), (o.z + o.thick / 2) - q.z);
                    if (in > 0 && sim::inPoly(q.x, q.y, o.pts)) { deep++; worst = std::max(worst, in); }
                }
            }
            if (b.digit > 0 && b.seg == 0 && e.z > zFar && e.y < (ylo + yhi) / 2) farUp++;   // up the far side
            if (b.digit == 0 && b.seg == 1 && e.z < zNear) thumbNear++;                        // along the near side,
            if (b.digit == 0 && b.seg == 2 && e.y > ylo - 6) thumbNear++;                        // not up over the top
        }
        CHECK(deep == 0, (std::string(pr) + ": no finger inside the gun (" + std::to_string(deep) + ", deepest " + fmt1(worst) + " mm)").c_str());
        CHECK(farUp >= 3, (std::string(pr) + ": the fingers go up its far side (" + std::to_string(farUp) + " of 4)").c_str());
        CHECK(thumbNear == 2, (std::string(pr) + ": the thumb lies along its near side, not over the top").c_str());
        double pole[3], plain[3];
        elbowPole(h, -1, pole);
        HandHold side = h; side.cradle = false; side.under = true;
        elbowPole(side, -1, plain);
        CHECK(pole[1] < -0.9 && std::fabs(pole[2]) < std::fabs(plain[2]), (std::string(pr) + ": the elbow is kept down under the gun, not out to the side").c_str());
    }
    // older blueprints: a support hand left as the game put it on a fore-end becomes a cradle;
    // one the player put on the side (saved from now on) or turned stays as it was
    {
        Design d = loadPreset("boltaction");
        d.pose.support.cradle = false; d.pose.support.under = true;
        std::string text = designToJson(d);
        json o = json::parse(text);
        o["pose"]["support"].erase("cradle");                       // (as an older game saved it)
        Design old;
        CHECK(designFromJson(o.dump(), old) && old.pose.support.cradle && !old.pose.support.under, "an older blueprint's untouched fore-end hold now cradles it");
        Design kept;
        CHECK(designFromJson(text, kept) && !kept.pose.support.cradle && kept.pose.support.under,
              "a hand put on the fore-end's side (and saved) stays on its side");
        json o2 = o; o2["pose"]["support"]["twist"] = 20;
        Design turned;
        CHECK(designFromJson(o2.dump(), turned) && !turned.pose.support.cradle, "an older hold the player turned stays as it was");
        Design c = loadPreset("boltaction"), back;
        CHECK(designFromJson(designToJson(c), back) && back.pose.support.cradle, "a cradling hand saves and loads");
    }
}

// (0.10.29) holds worked out from the gun's shape: the firing hand high on a pistol grip along its back strap, the
// wrist behind it; a rifle's on the stock wrist with the butt and a cradled support hand; the index finger on the
// trigger (or straight along the frame), no finger inside the gun
static void gripHoldTest() {
    std::printf("\n== holds worked out from the gun\n");
    auto fmt1 = [](double v) { char b[32]; std::snprintf(b, sizeof b, "%.1f", v); return std::string(b); };
    {
        int bad = 0;
        for (double a = 85; a <= 150; a += 5) if (wristOff(a).x >= 0) bad++;
        CHECK(bad == 0, "the wrist stays behind a grip raked anywhere from 85 to 150 degrees (a rifle wrist's 145 too)");
    }
    auto fingersIn = [&](const Design& d, const HandHold& h, int side, const char* which, double& worst, HV* indexTip = nullptr, double* indexBend = nullptr) {
        HandFrame f = handFrame(d, h, side);
        DigitPose dg[DIGIT_COUNT];
        digitsOf(h, which, dg, &d, true);
        int deep = 0;
        for (auto& b : handBones(dg)) {
            HV a = handToGun(f, b.a), e = handToGun(f, b.b);
            if (b.digit == DIGIT_INDEX && b.seg == 2 && indexTip) *indexTip = e;
            for (double s : {0.5, 1.0}) {
                HV q{a.x + (e.x - a.x) * s, a.y + (e.y - a.y) * s, a.z + (e.z - a.z) * s};
                for (auto& o : d.bodies) {
                    if (o.magazine || o.pts.size() < 3) continue;
                    double in = std::min(q.z - (o.z - o.thick / 2), (o.z + o.thick / 2) - q.z);
                    if (in > 1.0 && sim::inPoly(q.x, q.y, o.pts)) {
                        deep++; worst = std::max(worst, in);
                        if (getenv("GUNSMITH_HANDDBG")) std::printf("    (%s digit %d bone %d into %s by %.1f at %.0f, %.0f, %.0f)\n", which, b.digit, b.seg, o.id.c_str(), in, q.x, q.y, q.z);
                    }
                }
            }
        }
        if (indexBend) *indexBend = dg[DIGIT_INDEX].bend[0] + dg[DIGIT_INDEX].bend[1] + dg[DIGIT_INDEX].bend[2];
        return deep;
    };
    {   // a pistol: the lesson's (a slab of a grip under a frame, no trigger drawn)
        Design d = loadPreset("lesson:pistol");
        d.pose = Pose{};
        CHECK(autoHolds(d), "the lesson pistol gets its holds worked out");
        const HandHold& F = d.pose.firing;
        const BodyDef* grip = nullptr;
        for (auto& b : d.bodies) if (b.id == F.part) grip = &b;
        CHECK(grip && grip->name == "Grip", "the firing hand is on the grip");
        // the back strap's angle: the grip's two back corners
        double strap = 0;
        if (grip) {
            std::vector<V2> p = grip->pts;
            std::sort(p.begin(), p.end(), [](V2 a, V2 b) { return a.x < b.x; });
            V2 a = p[0], b = p[1];
            if (a.y > b.y) std::swap(a, b);
            strap = std::atan2(b.y - a.y, b.x - a.x) * 180 / 3.14159265358979;
        }
        std::printf("  (firing hand at %.1f, %.1f, %.0f deg; the back strap %.0f deg)\n", F.at.x, F.at.y, F.angle, strap);
        CHECK(std::fabs(F.angle - strap) < 8, ("the palm lies along the back strap (" + fmt1(F.angle) + " against " + fmt1(strap) + ")").c_str());
        double ytop = 1e9;
        if (grip) for (auto& q : grip->pts) ytop = std::min(ytop, q.y);
        V2 n = wristOff(F.angle), tp{n.y, -n.x};
        double webY = F.at.y - tp.y * 34;
        CHECK(webY < ytop + 12, ("high on the grip: the web " + fmt1(webY - ytop) + " mm under the frame").c_str());
        const HandHold& S = d.pose.support;
        CHECK(S.on && !S.cradle && S.part == F.part && S.at.y > F.at.y, "the support hand on the grip below the firing hand");
        double w1 = 0, w2 = 0;
        int d1 = fingersIn(d, F, 1, "firing", w1), d2 = fingersIn(d, S, -1, "support", w2);
        CHECK(d1 == 0 && d2 == 0, ("no finger inside the gun (" + std::to_string(d1) + " / " + std::to_string(d2) + ", deepest " + fmt1(std::max(w1, w2)) + " mm)").c_str());
        // the support thumb lies forward along the frame
        HandFrame f = handFrame(d, S, -1);
        DigitPose dg[DIGIT_COUNT];
        digitsOf(S, "support", dg, &d, true);
        HV tb{0, 0, 0}, tt{0, 0, 0};
        for (auto& b : handBones(dg)) if (b.digit == DIGIT_THUMB) { if (b.seg == 1) tb = handToGun(f, b.a); if (b.seg == 2) tt = handToGun(f, b.b); }
        std::printf("  (support thumb from %.0f, %.0f to %.0f, %.0f)\n", tb.x, tb.y, tt.x, tt.y);
        CHECK(tt.x - tb.x > 15 && tt.x - tb.x > std::fabs(tt.y - tb.y), "the support thumb points forward along the frame");
    }
    {   // a rifle: the lesson's (a stock with a wrist, no pistol grip)
        Design d = loadPreset("lesson:rifle");
        d.pose = Pose{};
        CHECK(autoHolds(d), "the lesson rifle gets its holds worked out");
        const HandHold &F = d.pose.firing, &B = d.pose.butt, &S = d.pose.support;
        std::string fp;
        for (auto& b : d.bodies) if (b.id == F.part) fp = b.name;
        std::printf("  (firing hand on %s at %.1f, %.1f, %.0f deg; butt %d at %.0f; support at %.0f)\n", fp.c_str(), F.at.x, F.at.y, F.angle, B.on, B.at.x, S.at.x);
        CHECK(fp == "Stock" && F.angle > 130 && F.angle < 165, "the firing hand round the stock's wrist");
        CHECK(B.on && B.at.x < F.at.x - 120, "the butt in the shoulder, well behind the hand");
        CHECK(S.on && S.cradle && S.at.x > F.at.x + 150, "the support hand cradles the gun well ahead");
        double w = 0;
        int dd = fingersIn(d, F, 1, "firing", w);
        CHECK(dd == 0, ("no firing finger inside the stock (" + std::to_string(dd) + ", deepest " + fmt1(w) + " mm)").c_str());
    }
    {   // a revolver: a raked grip
        Design d = loadPreset("revolver");
        d.pose = Pose{};
        CHECK(autoHolds(d), "the revolver gets its holds worked out");
        const HandHold& F = d.pose.firing;
        std::printf("  (revolver: firing hand at %.1f, %.1f, %.0f deg)\n", F.at.x, F.at.y, F.angle);
        CHECK(F.angle > 95 && F.angle < 118, "along its raked grip, not across it");
    }
    {   // a pistol drawn to a real one's size: a grip raked 101 degrees, the trigger 70 mm ahead of the back strap's top
        Design d;
        auto part = [&](const char* id, std::vector<V2> pts, double thick) {
            BodyDef b; b.id = id; b.name = id; b.pts = pts; b.thick = thick; b.fixed = true; d.bodies.push_back(b);
            return (int)d.bodies.size() - 1;
        };
        part("slide", {{0, 18}, {190, 18}, {190, 40}, {0, 40}}, 26);
        part("frame", {{0, 40}, {190, 40}, {190, 60}, {0, 60}}, 28);
        part("grip", {{20, 60}, {58, 60}, {40, 150}, {2, 150}}, 30);
        part("guard", {{64, 82}, {104, 82}, {104, 60}, {108, 60}, {108, 87}, {64, 87}}, 10);
        int t = part("trigger", {{88, 60}, {93, 60}, {94, 79}, {90, 79}}, 6);
        d.bodies[t].key = "fire";
        d.breech.on = true; d.breech.hasFace = true; d.breech.face = {70, 30}; d.breech.hasMuzzle = true; d.breech.muzzle = {190, 30};
        CHECK(autoHolds(d), "a plain pistol gets its holds worked out");
        const HandHold& F = d.pose.firing;
        double tx, ty, tz;
        CHECK(triggerSpot(d, tx, ty, tz), "its trigger is found");
        HV tip{0, 0, 0};
        double bend = 0, w = 0;
        int deep = fingersIn(d, F, 1, "firing", w, &tip, &bend);
        double off = std::hypot(tip.x - (tx + 6.5), tip.y - (ty + 5));
        std::printf("  (firing hand at %.1f, %.1f, %.0f deg; index tip %.1f, %.1f, %.1f; the trigger %.1f, %.1f; %.1f mm off in the side view)\n",
                    F.at.x, F.at.y, F.angle, tip.x, tip.y, tip.z, tx, ty, off);
        CHECK(F.part == "grip" && F.angle > 95 && F.angle < 112, "the hand along the grip");
        CHECK(off < 10 && std::fabs(tip.z - tz) < 12, "the index finger on the trigger");
        CHECK(deep == 0, ("no finger inside it (" + std::to_string(deep) + ", deepest " + fmt1(w) + " mm)").c_str());
        DigitPose dg[DIGIT_COUNT];
        digitsOf(F, "firing", dg, &d, false);
        double straight = dg[DIGIT_INDEX].bend[0] + dg[DIGIT_INDEX].bend[1] + dg[DIGIT_INDEX].bend[2];
        CHECK(straight < bend - 30, ("off the trigger it lies straighter along the frame (" + fmt1(straight) + " against " + fmt1(bend) + " degrees of bend)").c_str());
    }
}

static void handSkinTest() {
    std::printf("\n== hand skin and joints\n");
    for (const char* pr : {"grip", "trigger", "open", "fist"}) {
        HandHold h; applyHandPreset(h, "firing", pr);
        HandSurface s = handSurface(h.digits);
        double vol = 0;
        for (size_t t = 0; t + 2 < s.idx.size(); t += 3) {
            const float *a = &s.v[s.idx[t] * 3], *b = &s.v[s.idx[t + 1] * 3], *c = &s.v[s.idx[t + 2] * 3];
            vol += (a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0])) / 6;
        }
        std::map<long long, int> edges;
        for (size_t t = 0; t + 2 < s.idx.size(); t += 3)
            for (int e = 0; e < 3; e++) { unsigned a = s.idx[t + e], b = s.idx[t + (e + 1) % 3]; edges[(long long)std::min(a, b) * 1000000 + std::max(a, b)]++; }
        int loose = 0;
        for (auto& kv : edges) if (kv.second != 2) loose++;
        int fingers[DIGIT_COUNT] = {0};
        for (auto d : s.digit) if (d >= 0) fingers[(int)d]++;
        std::printf("  (%s: %zu corners, %.0f cm3, %d odd edges of %zu)\n", pr, s.v.size() / 3, vol / 1000, loose, edges.size());
        CHECK(vol > 150000 && vol < 500000, "the hand's skin encloses about a hand's volume, wound outward");
        CHECK(loose * 200 < (int)edges.size(), "the skin is closed: almost every edge is shared by two faces");
        CHECK(s.v.size() / 3 < 65535, "few enough corners to draw in one piece");
        bool all = true; for (int d = 0; d < DIGIT_COUNT; d++) if (fingers[d] < 100) all = false;
        CHECK(all, "every finger has its own skin");
    }
    HandHold h; applyHandPreset(h, "firing", "grip");
    DigitPose before = h.digits[DIGIT_INDEX];
    HV want;
    {   // somewhere it can reach: where it is with the base joint straightened 30 degrees and spread 10
        HandHold t = h; t.digits[DIGIT_INDEX].bend[0] -= 30; t.digits[DIGIT_INDEX].spread += 10;
        want = digitJoint(t.digits, DIGIT_INDEX, 0);
    }
    double left = reachJoint(h.digits, DIGIT_INDEX, 0, want);
    std::printf("  (index's first knuckle moved: %.1f mm left; end joints %.0f/%.0f -> %.0f/%.0f)\n", left, before.bend[1], before.bend[2], h.digits[DIGIT_INDEX].bend[1], h.digits[DIGIT_INDEX].bend[2]);
    CHECK(left < 1.0, "a knuckle reaches where it's dragged");
    CHECK(h.digits[DIGIT_INDEX].bend[1] == before.bend[1] && h.digits[DIGIT_INDEX].bend[2] == before.bend[2], "the joints past it keep their bend");
}
// (0.9.7, the owner's emergency: "the bolt can move when locked") a plain turning bolt in a tube, nothing drawn to lock it
static const char* PLAIN_BOLT = R"({"name":"plain turn bolt","bodies":[
 {"id":"rcv","name":"Receiver","fixed":true,"layer":"none","thick":30,"pts":[[0,30],[140,30],[140,62],[0,62]]},
 {"id":"barrel","name":"Barrel","fixed":true,"layer":"ABC","thick":16,"pts":[[139,38],[400,40],[400,52],[139,54]]},
 {"id":"bolt","name":"Bolt","layer":"ABC","thick":14,"mass":300,"damp":4,"bolt":true,"roll":{"on":true,"min":0,"max":90,"handle":30},"pts":[[20,39],[138,39],[138,53],[20,53]]}],
 "joints":[{"type":"track","a":"bolt","b":"rcv","p":[80,46],"path":[[-20,46],[80,46]],"lockRot":true}],
 "breech":{"breech":"bolt","chamber":"barrel","face":[138,46],"muzzle":[400,46],"cartridge":"7.62x54mmR","loaded":true,"feedMode":"single"}})";
static void plainBoltLocks() {
    std::printf("A turning bolt with nothing drawn to lock it still locks\n");
    Design d; designFromJson(PLAIN_BOLT, d);
    auto S = sim::build(d);
    auto* b = S->find("bolt");
    S->hand = {true, b, {0, 0}, {b->x0 - 0.08, b->y0}}; sim::run(*S, 0.5); S->hand.on = false;
    std::printf("  (pulled with the handle down: %.2f mm)\n", travel(*S, "bolt"));
    CHECK(travel(*S, "bolt") > -0.5, "handle down: it can't be pulled back");
    S->pressed = true; sim::run(*S, 0.05); S->pressed = false;
    CHECK(S->shots == 1 && travel(*S, "bolt") > -0.5, "a shot doesn't blow it back");
    S->rollHand = {true, b, 45 * sim::D2R}; sim::run(*S, 0.3);
    S->hand = {true, b, {0, 0}, {b->x0 - 0.08, b->y0}}; sim::run(*S, 0.5);
    CHECK(travel(*S, "bolt") > -0.5, "half turned it's still locked");
    S->rollHand.t = 90 * sim::D2R; sim::run(*S, 0.3); sim::run(*S, 0.5);
    CHECK(travel(*S, "bolt") < -60, "turned up, it draws back");
    S->rollHand.t = 0; sim::run(*S, 0.3);
    CHECK(b->roll > 60 * sim::D2R, "open, the handle can't be turned down");
    S->hand.t = {b->x0 + 0.01, b->y0}; sim::run(*S, 0.6); S->hand.on = false;
    S->rollHand.t = 0; sim::run(*S, 0.4); S->rollHand.on = false;
    CHECK(std::fabs(travel(*S, "bolt")) < 0.5 && b->roll < 5 * sim::D2R, "pushed home it turns down and locks");
    S->hand = {true, b, {0, 0}, {b->x0 - 0.08, b->y0}}; sim::run(*S, 0.5); S->hand.on = false;
    CHECK(travel(*S, "bolt") > -0.5, "and holds again");
}
// (0.9.7) bolts designed in the Bolt tab: the turn, the lugs, straight pulls
static int boltIndex(const Design& d) { return d.bodyIndex(d.breech.breech); }
static void boltDesigner() {
    std::printf("Bolt designer: lugs, throw, straight pulls\n");
    sim::ReliabilityOptions o; o.rounds = 15; o.stallSeconds = 20;
    {
        auto R = sim::runReliability(loadPreset("boltaction"), o);
        std::printf("  (the bolt-action example: %d of %d fired, %d jams)\n", R.fired, o.rounds, R.jams);
    }
    {   // designed lugs, strong enough: as before
        Design d = loadPreset("boltaction");
        BodyDef& b = d.bodies[boltIndex(d)];
        b.lugs.on = true; b.lugs.count = 2; b.lugs.length = 9; b.lugs.height = 3; b.lugs.width = 40;
        double k = lugStrength(d, b);
        auto R = sim::runReliability(d, o);
        std::printf("  (designed lugs %.1fx strong enough: %d of %d fired, %d jams)\n", k, R.fired, o.rounds, R.jams);
        CHECK(k > 1 && R.fired >= o.rounds - 1, "lugs strong enough for the round: it fires and cycles as before");
    }
    {   // tiny polymer lugs: they shear on the first shot
        Design d = loadPreset("boltaction");
        BodyDef& b = d.bodies[boltIndex(d)];
        b.lugs.on = true; b.lugs.count = 1; b.lugs.length = 1; b.lugs.height = 0.5; b.lugs.width = 6; b.material = "polymer";
        auto S = sim::build(d); sim::run(*S, 0.1);
        sim::setKey(*S, "fire", true); sim::run(*S, 0.15);
        std::printf("  (tiny polymer lugs %.2fx; after the shot the bolt is %.1f mm back)\n", lugStrength(d, b), travel(*S, "bolt"));
        CHECK(S->malf == sim::Malf::LugsSheared, "lugs far too small: they shear on the shot");
    }
    {   // lugs wider than the throw: it can't be opened
        Design d = loadPreset("boltaction");
        BodyDef& b = d.bodies[boltIndex(d)];
        b.lugs.on = true; b.lugs.width = 75; b.rollMax = b.rollMin + 60;
        auto S = sim::build(d); sim::run(*S, 0.1);
        auto* bb = S->find("bolt");
        S->rollHand = {true, bb, 60 * sim::D2R}; sim::run(*S, 0.3);
        S->hand = {true, bb, {0, 0}, {bb->x0 - 0.08, bb->y0}}; sim::run(*S, 0.5);
        CHECK(travel(*S, "bolt") > -1, "lugs 75 degrees wide on a 60 degree turn never clear: it won't open");
    }
    {   // a 60 degree throw with lugs that fit it opens
        Design d = loadPreset("boltaction");
        BodyDef& b = d.bodies[boltIndex(d)];
        b.lugs.on = true; b.lugs.width = 45; b.rollMax = b.rollMin + 60;
        auto S = sim::build(d); sim::run(*S, 0.1);
        auto* bb = S->find("bolt");
        S->rollHand = {true, bb, 60 * sim::D2R}; sim::run(*S, 0.3);
        S->hand = {true, bb, {0, 0}, {bb->x0 - 0.08, bb->y0}}; sim::run(*S, 0.5);
        std::printf("  (60 degree throw, 45 degree lugs: drawn back %.1f mm)\n", -travel(*S, "bolt"));
        CHECK(travel(*S, "bolt") < -40, "a 60 degree turn with lugs that fit it: it opens");
    }
    for (int kind = 0; kind < 2; kind++) {   // the straight-pull examples, made from the bolt-action by the Bolt tab's conversions
        Design d = loadPreset(kind == 0 ? "straightpull" : "tiltpull");
        CHECK(boltActionKind(d, d.bodyIndex("bolt")) == (kind == 0 ? "straight" : "tilt"), "the example's bolt is the kind it says");
        Design back; designFromJson(designToJson(d), back);
        CHECK(designToJson(back) == designToJson(d), "it saves and loads the same");
        auto R = sim::runReliability(d, o);
        std::printf("  (%s: %d of %d fired, %d jams%s%s)\n", kind == 0 ? "turning head" : "tilting bolt", R.fired, o.rounds, R.jams, R.note.empty() ? "" : ": ", R.note.c_str());
        CHECK(R.fired >= o.rounds - 1 && R.jams <= 1, kind == 0 ? "the straight pull (turning head) cycles by hand" : "the straight pull (tilting bolt) cycles by hand");
        auto S = sim::build(d); sim::run(*S, 0.1);
        auto* bb = S->find("bolt");
        S->hand = {true, bb, {0, 0}, {bb->x0 - 0.08, bb->y0}}; sim::run(*S, 0.5); S->hand.on = false;
        CHECK(travel(*S, "bolt") > -1.5, "pulling the bolt itself (not its handle) doesn't open it");
        Design t = d;   // and back to a turn bolt
        makeTurnBolt(t, t.bodyIndex("bolt"));
        CHECK(boltActionKind(t, t.bodyIndex("bolt")) == "turn" && t.bodies.size() == d.bodies.size() - 1, "made a turn bolt again: its body or handle part goes");
    }
    {   // a rotating barrel (short recoil, Steyr-Hahn): locked to the slide until the frame's cam has turned it
        Design d = loadPreset("rotbarrel");
        auto S = sim::build(d); sim::run(*S, 0.1);
        auto *b = S->find("barrel"), *sl = S->find("slide");
        sim::setKey(*S, "fire", true);
        double sepAt = 0, maxRoll = 0;
        for (int i = 0; i < 40; i++) {
            sim::run(*S, 0.0005);
            double bx = (b->x - b->x0) * 1000, sx = (sl->x - sl->x0) * 1000;
            maxRoll = std::max(maxRoll, b->roll * 57.2958);
            if (sepAt == 0 && sx - bx < -0.5) sepAt = -bx;
        }
        std::printf("  (rotating barrel: slide and barrel part after %.1f mm, the barrel turned %.0f degrees)\n", sepAt, maxRoll);
        CHECK(sepAt > 1.4 && maxRoll > 19, "the barrel recoils locked to the slide, then the cam turns it and the slide runs on alone");
        auto R = sim::runReliability(d, o);
        std::printf("  (rotating barrel: %d of %d fired, %d jams)\n", R.fired, o.rounds, R.jams);
        CHECK(R.fired >= o.rounds - 1 && R.jams <= 1, "the rotating-barrel pistol cycles itself");
    }
}
// (0.9.8, the owner's: "inverted circle cuts") a round-over: a square's corner less the circle through it
static void roundOverCut() {
    std::printf("Round-over cut\n");
    auto inPoly = [](const std::vector<V2>& p, V2 q) { bool in = false; for (size_t i = 0, j = p.size() - 1; i < p.size(); j = i++) if (((p[i].y > q.y) != (p[j].y > q.y)) && (q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)) in = !in; return in; };
    BodyDef b; b.pts = {{0, 0}, {100, 0}, {100, 40}, {0, 40}}; b.thick = 20; b.layer = "ABC";
    CarveDef c; c.shape = "cove"; c.w = 20; c.h = 20; c.at = {90, 10}; c.atZ = 10; c.dz = -1; c.depth = 0;
    b.carves.push_back(c);
    auto S = carve::slices(b);
    CHECK(!S.empty(), "the part is sliced for the physics");
    if (S.empty()) return;
    auto cut = [&](V2 q) { for (auto& cv : S[S.size() / 2].cav) if (inPoly(cv, q)) return true; return false; };
    CHECK(cut({99, 1}) && cut({97, 3}), "the corner outside the 20 mm circle is cut away");
    CHECK(!cut({90, 10}) && !cut({95, 15}) && !cut({99.5, 19}), "inside the circle stays solid: the edge is rounded over");
    // (0.9.37, the owner's: "this cut doesn't work properly": teeth and slivers along the rounded edge) the display cuts
    // it as one solid: the volume taken is the cove's, and no slivers are left on the part
    {
        using csg::P3;
        auto box = [](P3 lo, P3 hi) {
            std::vector<csg::Poly> o;
            auto q = [&](P3 a, P3 b, P3 c, P3 d) { o.push_back(csg::makePoly({{a, {}}, {b, {}}, {c, {}}, {d, {}}})); };
            q({lo.x, lo.y, lo.z}, {lo.x, hi.y, lo.z}, {hi.x, hi.y, lo.z}, {hi.x, lo.y, lo.z});
            q({lo.x, lo.y, hi.z}, {hi.x, lo.y, hi.z}, {hi.x, hi.y, hi.z}, {lo.x, hi.y, hi.z});
            q({lo.x, lo.y, lo.z}, {hi.x, lo.y, lo.z}, {hi.x, lo.y, hi.z}, {lo.x, lo.y, hi.z});
            q({lo.x, hi.y, lo.z}, {lo.x, hi.y, hi.z}, {hi.x, hi.y, hi.z}, {hi.x, hi.y, lo.z});
            q({lo.x, lo.y, lo.z}, {lo.x, lo.y, hi.z}, {lo.x, hi.y, hi.z}, {lo.x, hi.y, lo.z});
            q({hi.x, lo.y, lo.z}, {hi.x, hi.y, lo.z}, {hi.x, hi.y, hi.z}, {hi.x, lo.y, hi.z});
            return o;
        };
        auto vol = [](const std::vector<csg::Poly>& ps) {
            double v = 0;
            for (auto& p : ps) for (size_t i = 1; i + 1 < p.v.size(); i++) v += csg::dot(p.v[0].p, csg::cross(p.v[i].p, p.v[i + 1].p)) / 6;
            return v;
        };
        auto slivers = [](const std::vector<csg::Poly>& ps) {
            int n = 0;
            for (auto& p : ps) {
                double a = 0;
                for (size_t i = 1; i + 1 < p.v.size(); i++) { auto c = csg::cross(p.v[i].p - p.v[0].p, p.v[i + 1].p - p.v[0].p); a += std::sqrt(csg::dot(c, c)) / 2; }
                if (a < 1e-4) n++;
            }
            return n;
        };
        auto solid = box({0, 0, -10}, {100, 40, 10});
        auto one = csg::subtract(solid, carve::cutPolys(c, b));
        std::vector<csg::Poly> wedges;
        for (auto& pr : carve::prisms(c, b)) { auto w = carve::prismPolys(pr, c); wedges.insert(wedges.end(), w.begin(), w.end()); }
        auto old = solid;
        for (auto& pr : carve::prisms(c, b)) old = csg::subtract(old, carve::prismPolys(pr, c));
        std::printf("  (faces left on the part: one solid %zu, as wedges %zu)\n", one.size(), old.size());
        double taken = vol(solid) - vol(one), want = (400 - 3.14159265 * 100) * 20;
        std::printf("  (display: %.1f mm3 taken, a true cove %.1f; slivers %d, cut as wedges %d)\n", taken, want, slivers(one), slivers(old));
        CHECK(std::fabs(taken - want) < want * 0.05, "the display takes the cove's volume");
        CHECK(slivers(one) == 0, "no slivers left along the rounded edge");
    }
}

// (0.10.2) Muzzle loaders: a stock and a barrel loaded from the muzzle (or several), built-in hammer cocked by the thumb
static Design muzzleGun(double bore, double len, int barrels = 1, bool rifled = false) {
    Design d;
    d.name = "Test musket";
    BodyDef st; st.id = "stock"; st.name = "Stock"; st.pts = {{-320, -6}, {10, -6}, {10, 24}, {-320, 70}}; st.fixed = true; st.thick = 34; st.material = "wood";
    fixShape(st); d.bodies.push_back(st);
    for (int i = 0; i < barrels; i++) {
        double y0 = -20 - i * (bore + 9), rc = bore / 2 + 4;
        BodyDef b; b.id = i ? "barrel" + std::to_string(i + 1) : "barrel"; b.name = b.id;
        b.pts = {{0, y0 - rc}, {len, y0 - rc}, {len, y0 + rc}, {0, y0 + rc}};
        b.round = true; b.roundAxis = 0; b.thick = 2 * rc; b.fixed = true;
        b.barrel.on = true; b.barrel.kind = "muzzle"; b.barrel.bore = bore; b.barrel.rifled = rifled;
        fixShape(b); d.bodies.push_back(b);
    }
    syncBarrels(d);
    d.breech.ignition = "button"; d.breech.hammer = "hammer"; d.breech.fireMode = "semi";
    if (barrels > 1) d.breech.fireOrder = "turn";
    return d;
}
static void muzzleLoaders() {
    std::printf("Muzzle loaders, percussion caps, paper cartridges\n");
    {   // the loads come out about right, from the bore, the powder and the barrel's length alone
        auto speed = [](double bore, double len, const char* shot, bool patch, double gr) {
            Design d = muzzleGun(bore, len); BodyDef& b = d.bodies[1];
            b.barrel.shot = shot; b.barrel.patch = patch; b.barrel.powder = gr; b.barrel.rifled = true;
            return muzzle::velocity(b.barrel, gr, muzzle::ballMass(b.barrel), muzzle::boreLength(b)) * muzzle::fitOf(b.barrel).loss;
        };
        double v50 = speed(12.70, 711 + 13, "ball", true, 70), v58 = speed(14.73, 1016 + 14, "minie", false, 60), v36 = speed(9.14, 190 + 9, "ball", false, 25);
        std::printf("  .50 patched ball 70 gr, 28\": %.0f m/s;  .58 Minie 60 gr, 40\": %.0f m/s;  .36 ball 25 gr, 7.5\": %.0f m/s\n", v50, v58, v36);
        CHECK(v50 > 470 && v50 < 620, ".50 round ball from a long rifle: about 1700-1900 ft/s");
        CHECK(v58 > 250 && v58 < 350, ".58 Minie ball: about 950 ft/s");
        CHECK(v36 > 230 && v36 < 380, ".36 revolver-sized ball from a short barrel");
        Design d = muzzleGun(13.72, 900); BodyDef& b = d.bodies[1];
        CHECK(std::fabs(muzzle::ballMass(b.barrel) - 4.18879 * std::pow(muzzle::ballDia(b.barrel) / 20, 3) * 11.34) < 1e-6, "a round ball weighs its lead sphere");
        CHECK(d.breech.cart.kind == "muzzle" && d.breech.breech == "barrel" && d.breech.cart.velocity > 300, "the barrel makes its own load (no cartridge picked)");
    }
    {   // soft lead: a slightly big ball still goes (rams harder); much too big won't start
        Design d = muzzleGun(17.53, 1000); BarrelDef& B = d.bodies[1].barrel;   // .69 smooth bore
        B.patch = false; B.ball = B.bore + 0.3;
        muzzle::Fit f = muzzle::fitOf(B);
        CHECK(f.goes && f.rams > 1.5, "0.3 mm over the bore: it goes, ramming takes longer");
        B.ball = B.bore + 1.0;
        CHECK(!muzzle::fitOf(B).goes, "a millimetre over: it won't start down the bore");
        B.ball = B.bore - 1.0;
        muzzle::Fit lo = muzzle::fitOf(B);
        CHECK(lo.goes && lo.loss < 0.6 && lo.spread > 0.01, "a millimetre under: gas blows past, slower and wider");
        B.ball = 0; B.patch = true;
        CHECK(muzzle::fitOf(B).goes && muzzle::fitOf(B).loss > 0.99, "the usual patched ball fits");
    }
    {   // the bench: starts loaded, capped and cocked; the thumb cocks it; no cap, no shot
        Design d = muzzleGun(13.72, 900);
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(S->handCocked && S->cocked && S->chambered, "starts loaded and cocked");
        CHECK(pullAndHold(*S, 0.2) == 1, "the trigger fires it");
        double mv, mg; int nb;
        CHECK(muzzle::lastShot(*S, 0, mv, mg, nb) && nb == 1 && mv > 300, "one ball out at its speed");
        CHECK(!S->spent, "nothing left to extract");
        CHECK(!S->cocked && pullAndHold(*S, 0.2) == 0, "the hammer stays down: a pull does nothing");
        muzzle::cock(*S);
        size_t ev = S->events.size();
        CHECK(pullAndHold(*S, 0.2) == 0, "cocked but no cap and nothing in it: no shot");
        bool click = false; for (size_t i = ev; i < S->events.size(); i++) if (S->events[i].kind == sim::Ev::Click) click = true;
        CHECK(click, "the hammer clicks on a bare nipple");
        // R: powder, ball, ram, cap, cock, taking their time
        CHECK(muzzle::reload(*S) == 1, "reloading queues one load");
        sim::run(*S, 5.0);
        CHECK(!S->chambered || !S->capped[0] || !S->cocked, "not ready after 5 s");
        sim::run(*S, 10.0);
        std::printf("  loaded by hand: %s\n", muzzle::state(*S, 0).c_str());
        CHECK(S->chambered && S->capped[0] && S->cocked && !muzzle::busy(*S), "after 15 s: loaded, rammed, capped, cocked");
        CHECK(pullAndHold(*S, 0.2) == 1, "and it fires");
    }
    {   // mistakes: the ball down first, powder on top
        Design d = muzzleGun(13.72, 900); d.breech.loaded = false;
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(!S->chambered, "starts empty when the design says so");
        muzzle::queue(*S, muzzle::Ball, 0); muzzle::queue(*S, muzzle::Ram, 0); muzzle::queue(*S, muzzle::Powder, 0, 60);
        muzzle::queue(*S, muzzle::Cap, 0); muzzle::queue(*S, muzzle::Cock, 0);
        sim::run(*S, 15);
        CHECK(pullAndHold(*S, 0.2) == 1, "powder poured on top of a dry ball goes bang");
        double mv, mg; int nb;
        muzzle::lastShot(*S, 0, mv, mg, nb);
        CHECK(nb == 0 && S->charge[0].balls == 1 && S->charge[0].grains == 0, "but the ball stays stuck down the bore");
        muzzle::queue(*S, muzzle::Cap, 0); muzzle::queue(*S, muzzle::Cock, 0); sim::run(*S, 3);
        size_t ev = S->events.size();
        CHECK(pullAndHold(*S, 0.2) == 0, "capped again: no powder under the ball, no shot");
        bool pop = false; for (size_t i = ev; i < S->events.size(); i++) if (S->events[i].kind == sim::Ev::Cap) pop = true;
        CHECK(pop, "just the cap's pop");
        CHECK(muzzle::reload(*S) == 1 && S->loading.front().kind == muzzle::PullBall, "reloading pulls the stuck ball first");
        sim::run(*S, 30);
        CHECK(S->chambered && S->charge[0].balls == 1 && S->charge[0].rammed && S->charge[0].grains > 0, "then loads it properly");
    }
    {   // too much powder bursts the barrel; a ball left short of the powder can bulge it
        Design d = muzzleGun(13.72, 900); d.breech.loaded = false;
        auto S = sim::build(d); sim::run(*S, 0.003);
        double use = muzzle::usualGrains(S->design.bodies[1].barrel, muzzle::boreLength(S->design.bodies[1]));
        muzzle::queue(*S, muzzle::Powder, 0, use * 3.5); muzzle::queue(*S, muzzle::Ball, 0); muzzle::queue(*S, muzzle::Ram, 0);
        muzzle::queue(*S, muzzle::Cap, 0); muzzle::queue(*S, muzzle::Cock, 0);
        sim::run(*S, 20);
        CHECK(pullAndHold(*S, 0.2) == 1 && S->barrelRuined, "three and a half charges: the barrel bursts");
        Design e = muzzleGun(13.72, 900); e.breech.loaded = false;
        auto T = sim::build(e); sim::run(*T, 0.003);
        muzzle::queue(*T, muzzle::Powder, 0); muzzle::queue(*T, muzzle::Ball, 0); muzzle::queue(*T, muzzle::Ball, 0); muzzle::queue(*T, muzzle::Ram, 0);
        muzzle::queue(*T, muzzle::Cap, 0); muzzle::queue(*T, muzzle::Cock, 0);
        sim::run(*T, 20);
        pullAndHold(*T, 0.2);
        double v2, m2; int n2; muzzle::lastShot(*T, 0, v2, m2, n2);
        CHECK(n2 == 2 && v2 < T->design.breech.cart.velocity * 0.85, "two balls go out together, slower");
    }
    {   // two barrels: each its own load and cap, fired in turn
        Design d = muzzleGun(15.75, 760, 2);
        CHECK(d.breech.more.size() == 1 && d.breech.more[0].breech == "barrel2" && d.breech.more[0].cart.kind == "muzzle", "the second barrel has its own plug and load");
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(pullAndHold(*S, 0.2) == 1, "first barrel");
        muzzle::cock(*S);
        CHECK(pullAndHold(*S, 0.2) == 1, "second barrel");
        CHECK(muzzle::reload(*S) == 2, "both barrels to load");
    }
    {   // the reliability test loads it, caps and cocks it every time
        Design d = muzzleGun(13.72, 900);
        sim::ReliabilityOptions o; o.rounds = 20;
        auto R = sim::runReliability(d, o);
        std::printf("  reliability: %d of %d fired, %d misfires%s%s\n", R.fired, o.rounds, R.jams, R.note.empty() ? "" : ": ", R.note.c_str());
        CHECK(R.fired == 20 && R.jams <= 2, "a muzzle loader passes the reliability test");
    }
    {   // saved and loaded; an older barrel stays a cartridge barrel
        Design d = muzzleGun(14.73, 1000);
        d.bodies[1].barrel.shot = "minie"; d.bodies[1].barrel.powder = 60; d.bodies[1].barrel.paper = true; d.breech.nipple = "musket";
        Design e;
        CHECK(designFromJson(designToJson(d), e), "loads back");
        const BarrelDef& B = e.bodies[1].barrel;
        CHECK(B.muzzle() && std::fabs(B.bore - 14.73) < 1e-9 && B.shot == "minie" && B.powder == 60 && B.paper && e.breech.nipple == "musket", "kept: bore, projectile, powder, paper, cap size");
        Design old = loadPreset("boltaction");
        Design o2;
        designFromJson(designToJson(old), o2);
        bool anyML = false; for (auto& b : o2.bodies) if (b.barrel.muzzle()) anyML = true;
        CHECK(!anyML && o2.breech.nipple.empty(), "older guns stay as they were");
    }
    {   // a paper cartridge in a breech-loader: it burns away (nothing to extract) and a cap fires it
        Design d = loadPreset("longrecoil");
        d.breech.ignition = "button"; d.breech.cockAt = 20;
        for (auto& c : cartridgePresets()) if (c.kind == "paper") d.breech.cart = c;
        CHECK(d.breech.cart.kind == "paper" && d.breech.cart.capFired() && d.breech.cart.burnsAway(), "the paper cartridge is in the list");
        auto S = sim::build(d); sim::run(*S, 0.05);
        CHECK(S->capped.size() >= 1 && S->capped[0], "capped as it's chambered");
        CHECK(pullAndHold(*S, 0.3) == 1 && !S->spent, "fires and leaves no case");
    }
}
// (0.10.34) Locks before the cap (flint, wheel, match) and cap-and-ball revolvers loaded from the front
static void muzzleLocks() {
    std::printf("Flintlocks, wheellocks, matchlocks, cap and ball\n");
    struct Stat { int pulls = 0, bangs = 0, flashes = 0, longHangs = 0; std::vector<double> delay; };
    auto trial = [](const char* lock, int n, int flintUses) {
        Stat st;
        Design d = muzzleGun(17.53, 1000); d.breech.lock = lock;
        auto S = sim::build(d); sim::run(*S, 0.003);
        for (int i = 0; i < n; i++) {
            muzzle::loadNow(*S);
            if (flintUses >= 0) S->flintUses = flintUses;
            size_t ev = S->events.size();
            S->pressed = true; S->trigger = true; sim::run(*S, 0.06); S->trigger = false; sim::run(*S, 1.4);
            double tCap = -1, tBang = -1;
            for (size_t e = ev; e < S->events.size(); e++) {
                if (S->events[e].kind == sim::Ev::Cap && tCap < 0) tCap = S->events[e].t;
                if (S->events[e].kind == sim::Ev::Bang && tBang < 0) tBang = S->events[e].t;
            }
            st.pulls++;
            if (tBang >= 0) { st.bangs++; double dl = tCap >= 0 ? tBang - tCap : 0; st.delay.push_back(dl); if (dl > 0.2) st.longHangs++; }
            else if (tCap >= 0) st.flashes++;
        }
        std::sort(st.delay.begin(), st.delay.end());
        return st;
    };
    auto med = [](const Stat& s) { return s.delay.empty() ? -1.0 : s.delay[s.delay.size() / 2]; };
    Stat flint = trial("flint", 300, 0), wheel = trial("wheel", 300, -1), match = trial("match", 300, -1), cap = trial("", 300, -1), dull = trial("flint", 200, 45);
    auto line = [&](const char* nm, const Stat& s) { std::printf("  %-9s %3d pulls: %3d bangs, %2d flashes in the pan, %2d hang fires, delay %.0f ms\n", nm, s.pulls, s.bangs, s.flashes, s.longHangs, med(s) * 1000); };
    line("cap", cap); line("flint", flint); line("dull flint", dull); line("wheel", wheel); line("match", match);
    CHECK(cap.flashes <= 8 && med(cap) < 0.002, "a percussion cap: the charge goes with the cap (a dud cap now and then)");
    CHECK(flint.flashes >= 18 && flint.flashes <= 60, "a flintlock flashes in the pan about one pull in eight");
    CHECK(med(flint) > 0.03 && med(flint) < 0.07, "a flintlock fires some 40 ms after the flint falls");
    CHECK(flint.longHangs >= 4 && flint.longHangs <= 30, "now and then a hang fire");
    CHECK(dull.flashes > dull.pulls / 4, "a dull flint flashes in the pan far more");
    CHECK(wheel.flashes < flint.flashes && med(wheel) > med(flint), "a wheellock: surer than a flint, slower to go off");
    CHECK(med(match) > med(wheel), "a matchlock: slowest");
    {   // the matchlock has nothing to cock; the wheellock is wound; a dull flint is changed when reloading
        Design d = muzzleGun(17.53, 1000); d.breech.lock = "match";
        auto S = sim::build(d); sim::run(*S, 0.003);
        CHECK(!S->handCocked && S->cocked, "a matchlock: nothing to cock");
        int shots = 0;
        for (int i = 0; i < 6; i++) { muzzle::loadNow(*S); shots += pullAndHold(*S, 0.06, 1.4); }
        CHECK(shots >= 4, "fires pull after pull with no cocking between");
        Design w = muzzleGun(17.53, 1000); w.breech.lock = "wheel"; w.breech.loaded = false;
        auto T = sim::build(w); sim::run(*T, 0.003);
        T->cocked = false;
        muzzle::reload(*T);
        bool wound = false; double secs = 0;
        for (auto& stp : T->loading) { secs += stp.dur; if (stp.kind == muzzle::Cock && muzzle::stepWords(*T, stp.kind, stp.chamber, stp.cyl) == "Winding the wheel" && stp.dur > 2) wound = true; }
        CHECK(T->handCocked && wound, "a wheellock is wound with the spanner as it's loaded");
        CHECK(muzzle::stepWords(*T, muzzle::Cap, 0, -1) == "Priming the pan", "its priming goes in the pan");
        sim::run(*T, secs + 0.5);
        CHECK(T->chambered && T->cocked && T->capped[0], "loaded, primed, wound");
        Design f = muzzleGun(17.53, 1000); f.breech.lock = "flint";
        auto F = sim::build(f); sim::run(*F, 0.003);
        F->flintUses = muzzle::FLINT_LIFE + 3; F->charge[0] = {}; F->chambered = false;
        muzzle::reload(*F);
        bool changed = false; for (auto& stp : F->loading) if (stp.kind == muzzle::Flint) changed = true;
        sim::run(*F, 40);
        CHECK(changed && F->flintUses == 0, "a dull flint is changed as it's reloaded");
    }
    {   // cap and ball: the revolver's cylinder loaded from the front, a cap on each chamber
        Design d = loadPreset("revolver");
        d.breech.cylinder.frontLoad = true;
        auto S = sim::build(d); sim::run(*S, 0.003);
        const Cartridge& c = S->design.breech.cart;
        std::printf("  cap and ball: %s, %.1f g at %.0f m/s (%.0f J)\n", c.name.c_str(), c.bulletMass, c.velocity, c.energy());
        CHECK(c.kind == "muzzle" && c.velocity > 180 && c.velocity < 380, "its own load: a lead ball at revolver speed");
        int n = (int)S->cyl.size();
        CHECK(sim::cylinderLive(*S) == n, "starts with every chamber loaded");
        int shots = 0; for (int i = 0; i < n + 1; i++) shots += pullAndHold(*S, 0.3, 0.3);
        CHECK(shots == n, "fires once a chamber, then clicks");
        CHECK(muzzle::reload(*S) == n, "reloading loads every chamber from the front");
        double secs = 0; for (auto& stp : S->loading) secs += stp.dur;
        std::printf("  reloading six chambers by hand: %.0f s (%s)\n", secs, muzzle::stepWords(*S, S->loading.front().kind, 0, S->loading.front().cyl).c_str());
        CHECK(secs > 20 && secs < 60, "half a minute or so to load and cap six chambers");
        sim::run(*S, 3);
        CHECK(sim::cylinderLive(*S) < n, "not all loaded in 3 s");
        sim::run(*S, secs);
        std::printf("  %s\n", muzzle::state(*S, 0).c_str());
        CHECK(sim::cylinderLive(*S) == n && !muzzle::busy(*S), "then all six");
        shots = 0; for (int i = 0; i < n; i++) shots += pullAndHold(*S, 0.3, 0.3);
        CHECK(shots == n, "and all six fire");
        sim::ReliabilityOptions o; o.rounds = 30;
        auto R = sim::runReliability(d, o);
        std::printf("  greased, the balls shaved: %d of %d fired, %d chain fires\n", R.fired, o.rounds, R.byType[(int)sim::Malf::ChainFire]);
        CHECK(R.fired == 30 && R.byType[(int)sim::Malf::ChainFire] == 0, "loaded properly: no chain fires");
        Design loose = d; loose.breech.cylinder.ball = muzzle::cylinderBore(d) - 0.15; loose.breech.cylinder.grease = false;
        auto L = sim::runReliability(loose, o);
        std::printf("  balls too small, no grease: %d of %d fired, %d chain fires\n", L.fired, o.rounds, L.byType[(int)sim::Malf::ChainFire]);
        CHECK(L.byType[(int)sim::Malf::ChainFire] >= 1, "small balls and no grease: chain fires");
        Design big = d; big.breech.cylinder.ball = muzzle::cylinderBore(d) + 0.8;
        CHECK(!muzzle::cylinderFit(big).goes, "a ball far too big won't press in");
    }
    {   // saved and loaded; older guns write nothing new
        Design d = loadPreset("revolver");
        d.breech.cylinder.frontLoad = true; d.breech.cylinder.bore = 11.18; d.breech.cylinder.powder = 28; d.breech.cylinder.grease = false; d.breech.lock = "flint";
        Design e; CHECK(designFromJson(designToJson(d), e), "loads back");
        CHECK(e.breech.cylinder.frontLoad && e.breech.cylinder.bore == 11.18 && e.breech.cylinder.powder == 28 && !e.breech.cylinder.grease && e.breech.lock == "flint", "kept: front loading, bore, powder, grease, lock");
        std::string j = designToJson(loadPreset("revolver"));
        CHECK(j.find("\"front\"") == std::string::npos && j.find("\"lock\"") == std::string::npos, "an older revolver writes nothing new");
    }
}
// (0.10.14) Barrels: four kinds, refitted round a new cartridge (a 12 gauge chamber in a 9 mm barrel took the whole
// barrel away), a cartridge per chamber, and parts named from what they do
static void barrelRework() {
    std::printf("Barrel kinds, refitting, calibers per chamber, names\n");
    const Cartridge* nine = nullptr; const Cartridge* twelve = nullptr; const Cartridge* rifle = nullptr;
    for (auto& c : cartridgePresets()) {
        if (!nine && c.name.find("9x19") != std::string::npos) nine = &c;
        if (!twelve && c.kind == "shotshell") twelve = &c;
        if (!rifle && c.name.find("5.56") != std::string::npos) rifle = &c;
    }
    CHECK(nine && twelve && rifle, "9 mm, a shotshell and 5.56 are in the list");
    if (!nine || !twelve || !rifle) return;
    auto wallOK = [](const BodyDef& b) {   // the chamber and bore stay inside the outline
        carve::RoundAxis ax = carve::roundAxis(b);
        Cartridge c = barrelProfileCart(b.barrel);
        double minR = 1e9;
        for (auto& p : outlineOf(b)) minR = std::min(minR, std::fabs(ax.dir.x * (p.y - ax.o.y) - ax.dir.y * (p.x - ax.o.x)));
        double needBore = (b.barrel.muzzle() ? b.barrel.bore : c.bulletDia) / 2 + 1, needCh = std::max(c.baseDia, c.shoulderDia) / 2 + 1;
        return minR >= needBore && ax.R >= needCh;
    };
    for (int k = 0; k < 4; k++) {
        BodyDef b = makeBarrelPart({0, 0}, {300, 0}, *nine, k);
        CHECK(barrelKindOf(b.barrel) == k, (std::string("the tool makes a ") + barrelKindName(k)).c_str());
        CHECK(wallOK(b), (std::string(barrelKindName(k)) + ": bore inside its walls").c_str());
    }
    {   // drawn for 9 mm, changed to 12 gauge: redrawn round it
        BodyDef b = makeBarrelPart({0, 0}, {300, 0}, *nine, BK_RIFLED);
        BarrelDef before = b.barrel; b.barrel.cart = *twelve;
        CHECK(!wallOK(b), "a 12 gauge chamber doesn't fit the 9 mm barrel's outline");
        CHECK(refitBarrel(b, before) && wallOK(b), "refitted: the 12 gauge's chamber and bore are inside the walls");
        BodyDef fresh = makeBarrelPart({0, 0}, {300, 0}, *twelve, BK_RIFLED);
        bool same = fresh.pts.size() == b.pts.size();
        for (size_t i = 0; same && i < b.pts.size(); i++) same = std::fabs(fresh.pts[i].x - b.pts[i].x) < 0.01 && std::fabs(fresh.pts[i].y - b.pts[i].y) < 0.01;
        CHECK(same && std::fabs(fresh.thick - b.thick) < 0.01, "the tool's own outline is drawn again as if drawn for 12 gauge");
    }
    {   // a barrel shaped by hand (a plain bar): only thickened where it would break through
        BodyDef b = makeBarrelPart({0, 0}, {300, 0}, *nine, BK_RIFLED);
        b.pts = {{0, -7}, {300, -7}, {300, 7}, {0, 7}}; fixShape(b); b.thick = 14;
        BarrelDef before = b.barrel; b.barrel.cart = *rifle;
        CHECK(!refitBarrel(b, before) && wallOK(b), "5.56 still fits inside a 14 mm bar: left alone");
        before = b.barrel; b.barrel.cart = *twelve;
        CHECK(refitBarrel(b, before) && wallOK(b) && b.pts.size() == 4, "a hand-shaped barrel keeps its corners, pushed out round 12 gauge");
        double x0 = 1e9, x1 = -1e9; for (auto& p : b.pts) { x0 = std::min(x0, p.x); x1 = std::max(x1, p.x); }
        CHECK(std::fabs(x0) < 1e-6 && std::fabs(x1 - 300) < 1e-6, "its length unchanged");
        before = b.barrel; b.barrel.cart = *nine;
        CHECK(!refitBarrel(b, before), "a smaller cartridge leaves a hand-shaped barrel alone");
    }
    {   // made into a musket and back
        BodyDef b = makeBarrelPart({0, 0}, {800, 0}, *nine, BK_SMOOTH);
        setBarrelKind(b, BK_RIFLED_MUSKET);
        CHECK(b.barrel.muzzle() && b.barrel.rifled && b.barrel.shot == "minie" && std::fabs(b.barrel.bore - std::round(nine->bulletDia * 100) / 100) < 1e-6 && wallOK(b),
              "a rifled musket: a Minie ball, the bore it had, inside its walls");
        setBarrelKind(b, BK_MUSKET);
        CHECK(b.barrel.muzzle() && !b.barrel.rifled && b.barrel.shot == "ball" && wallOK(b), "a smoothbore musket: a round ball");
        BarrelDef before = b.barrel; b.barrel.bore = 25.4;
        CHECK(refitBarrel(b, before) && wallOK(b), "a 1 inch bore: the barrel grows round it");
        setBarrelKind(b, BK_RIFLED);
        CHECK(!b.barrel.muzzle() && b.barrel.rifled, "back to bored through and rifled");
    }
    {   // two barrels, each its own cartridge: both fire, each with its own
        Design d = loadPreset("derringer");
        d.breech.more[0].ownCart = true; d.breech.more[0].cart = *nine;
        Design back; CHECK(designFromJson(designToJson(d), back) && back.breech.more[0].ownCart && back.breech.more[0].cart.name == nine->name, "the second chamber's cartridge is saved");
        auto S = sim::build(d); sim::run(*S, 0.05);
        int shots = pullAndHold(*S, 0.3); shots += pullAndHold(*S, 0.3);
        CHECK(shots == 2, "both chambers fire");
        CHECK(S->chambers.size() == 2 && S->chambers[1].cart.name == nine->name && S->design.breech.cart.name != nine->name, "the second is cut for 9 mm, the first for its own");
    }
    {   // names from what parts do
        Design d = loadPreset("blowback");
        int slide = d.bodyIndex(d.breech.breech), mag = -1;
        for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].magazine) mag = i;
        std::string slideName = d.bodies[slide].name;
        d.bodies[mag].name = "Part 12";
        autoNameParts(d);
        CHECK(d.bodies[slide].name == slideName, "a part you named keeps its name");
        CHECK(d.bodies[mag].nameAuto && d.bodies[mag].name.rfind("Magazine (", 0) == 0 && d.bodies[mag].name.find(d.breech.cart.name) != std::string::npos,
              ("an unnamed magazine is named from what it holds: " + d.bodies[mag].name).c_str());
        d.bodies[mag].magCap += 5; autoNameParts(d);
        CHECK(d.bodies[mag].name.find(std::to_string(d.bodies[mag].magCap)) != std::string::npos, "it follows its size");
        d.bodies[slide].name = "Part 3"; autoNameParts(d);
        CHECK(d.bodies[slide].name.rfind("Bolt (", 0) == 0, ("the part closing the breech is the bolt: " + d.bodies[slide].name).c_str());
        d.bodies[mag].magazine = false; autoNameParts(d);
        CHECK(!d.bodies[mag].nameAuto && defaultPartName(d.bodies[mag].name), "no longer a magazine: a plain name again");
        Design e; CHECK(designFromJson(designToJson(d), e) && e.bodies[slide].nameAuto, "kept as named-from-its-job when saved");
    }
}

// (0.10.17) Heavy ordnance: recoilless rounds, rockets, explosive fills, cannon shot
static void ordnanceTests() {
    std::printf("Recoilless, rockets, explosives\n");
    auto find = [](const std::string& n) { for (auto& c : cartridgePresets()) if (c.name == n) return c; return Cartridge(); };
    Cartridge rr = find("84mm recoilless HE"), rk = find("66mm rocket HEAT"), bmg = find(".50 BMG");
    CHECK(rr.kind == "recoilless" && rk.rocket() && bmg.velocity > 0, "the heavy presets are there");
    double p = rr.payloadMass() / 1000.0 * rr.velocity;
    VentShot shut = ventShot(rr, 0), open = ventShot(rr, rr.bulletDia), wide = ventShot(rr, rr.bulletDia * 1.4);
    std::printf("  84 mm: shut %.0f N*s, vented %.1f, wide %.1f (shot %.0f); speed x%.2f / x%.2f; back-blast %.0f kJ\n",
        shut.push, open.push, wide.push, p, open.velK, wide.velK, open.blastJ / 1000);
    CHECK(std::fabs(shut.push - 2 * p) < 1e-6, "a shut recoilless breech kicks with about twice the shot's momentum");
    CHECK(std::fabs(open.push) < 1e-6 && open.blastJ > 0, "a vent the bore's size cancels the recoil and blows out the back");
    CHECK(wide.push < 0 && wide.velK < 1, "a bigger vent pushes the gun forward and the shot is slower");
    VentShot rs = ventShot(rk, 0), ro = ventShot(rk, rk.baseDia);
    CHECK(ro.push < 0.1 * rs.push && ro.vented > 0.99, "a rocket tube open at the back barely pushes");
    CHECK(std::fabs(ventShot(bmg, 10).push - bmg.impulse()) < 1e-9 && ventShot(bmg, 10).blastJ == 0, "a case seals: a vent does nothing");
    CHECK(rk.motorImpulse() > 100, "the motor's impulse");
    Cartridge he = rr; he.fill = "he"; he.fillGrams = 8; Blast b8 = blastOf(he);
    he.fillGrams = 64; Blast b64 = blastOf(he);
    CHECK(std::fabs(b64.radius / b8.radius - 2) < 1e-9, "blast grows with the cube root of the charge");
    CHECK(blastOf(bmg).radius == 0, "no fill, no blast");
    // round trip: the heavy fields and the vent survive saving
    Design d = loadPreset("blowback"); d.breech.cart = rk; d.breech.venturi = 70; d.breech.cart.tracer = true;
    Design e; CHECK(designFromJson(designToJson(d), e), "saves and loads");
    const Cartridge& c = e.breech.cart;
    CHECK(e.breech.venturi == 70 && c.kind == "rocket" && c.fill == rk.fill && std::fabs(c.fillGrams - rk.fillGrams) < 1e-9
          && std::fabs(c.motorGrams - rk.motorGrams) < 1e-9 && c.fins == rk.fins && c.tracer, "the rocket's motor, fins, fill and the vent are kept");
    Design old = loadPreset("blowback"); Design o2; designFromJson(designToJson(old), o2);
    for (const char* rn : {"84mm recoilless HE", "66mm rocket HEAT"}) {   // a plain tube: loaded from behind, fires, loads again
        Design L = loadPreset(std::string("launcher:") + rn);
        CHECK(openBack(L.breech), (std::string(rn) + ": the tube's back is open").c_str());
        double kg = 0, mm = 0; bool trip = needsTripod(L, &kg, &mm);
        std::printf("  %s tube: %.1f kg, %.0f mm\n", rn, kg, mm);
        CHECK(!trip, "a hollow tube is light enough for the shoulder");
        auto S = sim::build(L); sim::run(*S, 0.003);
        int f1 = pullAndHold(*S, 0.2);
        CHECK(f1 == 1, (std::string(rn) + ": the tube fires " + std::to_string(f1)).c_str());
        CHECK(sim::handLoad(*S) && pullAndHold(*S, 0.2) == 1, (std::string(rn) + ": loaded again from behind and fires again").c_str());
    }
    CHECK(designToJson(o2).find("venturi") == std::string::npos && o2.breech.cart.fill.empty(), "older designs gain nothing");
}

// (0.10.28) a shooter takes up the gun: with a stock, the cheek comes down onto it and the butt sits in the shoulder
// (standing bolt upright the stock floats in front of the jaw); a hand out of easy reach brings its shoulder forward;
// a pistol stands easy; at the ready the head stays up
static void stanceTest() {
    std::printf("\n== taking up the gun (the stance)\n");
    auto fmt1 = [](double v) { char b[32]; std::snprintf(b, sizeof b, "%.1f", v); return std::string(b); };
    auto toBody = [](double qx, double qy, double qz, const BodyHold& h, double o[3]) {   // gun mm -> body frame from the eye
        const double dx = qx - h.eye.x, dy = -(qy - h.eye.y), dz = qz - h.eyeZ, y = h.yaw * M_PI / 180;
        o[0] = dx * std::cos(y) + dz * std::sin(y); o[1] = dy; o[2] = -dx * std::sin(y) + dz * std::cos(y);
    };
    auto aimFor = [&](const Design& d, bool cheek) {
        const BodyHold h = holdOf(d, HOLD_AIM);
        const Pose& P = d.pose;
        StanceAim a;
        a.butt = P.butt.on; a.yaw = h.yaw; a.cheek = cheek;
        if (a.butt) {
            const double an = P.butt.angle * M_PI / 180, dx = std::cos(an), dy = std::sin(an);
            toBody(P.butt.at.x - dx * 30, P.butt.at.y - dy * 30, 0, h, a.buttA);
            toBody(P.butt.at.x + dx * 30, P.butt.at.y + dy * 30, 0, h, a.buttB);
        }
        for (int k = 0; k < 2; k++) {
            const HandHold& hh = k == 0 ? P.firing : P.support;
            if (!hh.on || hh.free) continue;
            HandFrame f = handFrame(d, hh, k == 0 ? 1 : -1);
            HV w = handWrist();
            toBody(f.o.x + f.X.x * w.x + f.Y.x * w.y + f.Z.x * w.z, f.o.y + f.X.y * w.x + f.Y.y * w.y + f.Z.y * w.z,
                   f.o.z + f.X.z * w.x + f.Y.z * w.y + f.Z.z * w.z, h, a.wrist[k]);
            a.hand[k] = true;
        }
        return a;
    };
    for (const char* body : {"female", "male"}) {
        CharLook L; L.on = true; L.body = body;
        const NpcDef n = characterFromLook(L);
        for (const char* g : {"boltaction", "pumpshotgun"}) {
            const Design d = loadPreset(g);
            const StanceAim a = aimFor(d, true);
            Stance up; up.turn = -a.yaw;   // standing bolt upright, the eye where it is
            double p[3], q[3] = {0, 0, 0};
            stancePocketFromEye(n, up, p);
            {   // the nearest point on the plate
                double dd[3] = {a.buttB[0] - a.buttA[0], a.buttB[1] - a.buttA[1], a.buttB[2] - a.buttA[2]};
                double L2 = dd[0] * dd[0] + dd[1] * dd[1] + dd[2] * dd[2];
                double t = std::clamp(((p[0] - a.buttA[0]) * dd[0] + (p[1] - a.buttA[1]) * dd[1] + (p[2] - a.buttA[2]) * dd[2]) / L2, 0.0, 1.0);
                for (int k = 0; k < 3; k++) q[k] = a.buttA[k] + dd[k] * t;
            }
            const double upright = std::sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]));
            auto t0 = std::chrono::steady_clock::now();
            const Stance s = solveStance(n, a);
            const double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
            const std::string who = std::string(body) + " with the " + g + ": ";
            std::printf("  %s upright %.0f mm off; lean %.1f neck %.1f head %.1f roll %.1f twist %.1f shrug %.1f fwd %.0f/%.0f miss %.1f short %.0f/%.0f (%.2f ms)\n",
                        who.c_str(), upright, s.lean, s.neck, s.head, s.roll, s.twist, s.shrug, s.fwdR, s.fwdL, s.miss, s.shortBy[0], s.shortBy[1], ms);
            CHECK(upright > 40, (who + "standing upright the butt is well off the shoulder (" + fmt1(upright) + " mm)").c_str());
            CHECK(s.miss < 15, (who + "the butt sits in the shoulder (" + fmt1(s.miss) + " mm off)").c_str());
            const double pitch = s.lean + s.neck + s.head;
            CHECK(pitch > 15 && pitch < 40 && s.roll > 3, (who + "the head comes down and tips onto the stock (" + fmt1(pitch) + " degrees down, " + fmt1(s.roll) + " tipped)").c_str());
            CHECK(s.shortBy[0] < 10 && s.shortBy[1] < 10, (who + "both hands in reach (" + fmt1(s.shortBy[0]) + ", " + fmt1(s.shortBy[1]) + " mm past a straight arm)").c_str());
            CHECK(ms < 25, (who + "worked out quickly (" + fmt1(ms) + " ms)").c_str());
            const Stance r = solveStance(n, aimFor(d, false));
            CHECK(r.lean + r.neck + r.head < 8, (who + "at the ready the head stays up").c_str());
        }
        const Design pd = loadPreset("blowback");
        const Stance ps = solveStance(n, aimFor(pd, true));
        std::printf("  %s with a pistol: lean %.1f neck %.1f head %.1f fwd %.0f short %.0f\n", body, ps.lean, ps.neck, ps.head, ps.fwdR, ps.shortBy[0]);
        CHECK(std::fabs(ps.lean + ps.neck + ps.head) < 6 && ps.lean > 4 && ps.lean < 12, (std::string(body) + " with a pistol stands easy, leaning in, the face about level").c_str());
        CHECK(ps.shortBy[0] < 70, (std::string(body) + " reaches the pistol (with the shoulder pushed out: " + fmt1(ps.shortBy[0]) + " mm past a straight arm)").c_str());
        // nothing on the gun asks for a reach: the shoulders stay where they are
        StanceAim none = aimFor(pd, true);
        none.hand[0] = none.hand[1] = false;
        const Stance ns = solveStance(n, none);
        CHECK(ns.fwdR == 0 && ns.fwdL == 0, (std::string(body) + ": no hand out of reach, no shoulder brought forward").c_str());
    }
    // (0.10.30) kneeling, sitting cross-legged and prone: the legs set down on the ground, the butt still in the shoulder
    for (const char* body : {"female", "male"}) {
        CharLook L; L.on = true; L.body = body;
        const NpcDef n = characterFromLook(L);
        auto at = [&](const NpcDef& m, const std::vector<NpcBoneAt>& P, const char* nm, bool end) {
            for (int i = 0; i < (int)m.bones.size(); i++) if (m.bones[i].name == nm) return end ? P[i].b[1] : P[i].a[1];
            return 0.0;
        };
        for (const char* g : {"boltaction", "pumpshotgun"}) {
            const Design d = loadPreset(g);
            double eyeH[STANCE_COUNT];
            for (int kind = 0; kind < STANCE_COUNT; kind++) {
                StanceAim a = aimFor(d, true);
                a.kind = kind;
                const Stance s = solveStance(n, a);
                const NpcDef m = npcStanced(n, s);
                const auto P = npcPose(m);
                double e[3];
                stanceEye(m, P, e);
                const double gr = stanceGround(m, P);
                eyeH[kind] = e[1] - gr;
                const std::string who = std::string(body) + " " + stanceName(kind) + " with the " + g + ": ";
                std::printf("  %s eye %.0f mm up, miss %.1f, lean %.0f neck %.0f head %.0f\n", who.c_str(), eyeH[kind], s.miss, s.lean, s.neck, s.head);
                CHECK(s.kind == kind && s.miss < 15, (who + "the butt sits in the shoulder (" + fmt1(s.miss) + " mm off)").c_str());
                CHECK(s.shortBy[0] < 30 && s.shortBy[1] < 30, (who + "both hands in reach").c_str());
                const double kneeR = at(m, P, "Shin (right)", false) - gr, kneeL = at(m, P, "Shin (left)", false) - gr;
                const double footL = at(m, P, "Foot (left)", true) - gr, footR = at(m, P, "Foot (right)", true) - gr;
                const double seat = at(m, P, "Pelvis", false) - gr;
                if (kind == STANCE_KNEEL) {
                    std::printf("    knee down %.0f, support foot %.0f, support knee %.0f, seat %.0f\n", kneeR, footL, kneeL, seat);
                    CHECK(kneeR < 70 && footL < 60 && kneeL > 380 && seat > 250 && seat < 500, (who + "on the firing knee, the support foot planted, its knee up").c_str());
                } else if (kind == STANCE_SIT) {
                    std::printf("    seat %.0f, knees %.0f / %.0f, feet %.0f / %.0f\n", seat, kneeL, kneeR, footL, footR);
                    CHECK(seat < 130 && kneeL < 160 && kneeR < 160, (who + "sitting on the ground, the knees down by the sides").c_str());
                } else if (kind == STANCE_PRONE) {
                    std::printf("    hips %.0f, knees %.0f / %.0f, feet %.0f / %.0f\n", seat, kneeL, kneeR, footL, footR);
                    CHECK(seat < 200 && kneeL < 150 && kneeR < 150 && footL < 220 && footR < 220, (who + "lying on the ground, legs and all").c_str());
                    CHECK(s.lean < -5 && s.neck + s.head < -20, (who + "propped up, the head lifted to look ahead").c_str());
                }
            }
            CHECK(eyeH[STANCE_STAND] > eyeH[STANCE_KNEEL] + 300 && eyeH[STANCE_KNEEL] > eyeH[STANCE_SIT] + 150 && eyeH[STANCE_SIT] > eyeH[STANCE_PRONE] + 150 && eyeH[STANCE_PRONE] > 250 && eyeH[STANCE_PRONE] < 520,
                  (std::string(body) + " with the " + g + ": each stance lower than the last (" + fmt1(eyeH[0]) + ", " + fmt1(eyeH[1]) + ", " + fmt1(eyeH[2]) + ", " + fmt1(eyeH[3]) + " mm)").c_str());
        }
    }
    {   // standing is as it was: the legs untouched
        CharLook L; L.on = true; L.body = "male";
        const NpcDef n = characterFromLook(L);
        NpcDef m = n;
        stanceLegs(m, STANCE_STAND);
        bool same = true;
        for (size_t i = 0; i < n.bones.size(); i++) same &= m.bones[i].bend == n.bones[i].bend && m.bones[i].turn == n.bones[i].turn && m.bones[i].twist == n.bones[i].twist;
        CHECK(same, "standing leaves the legs as they were");
        // prone with the gun rested: the support hand back under the stock, behind the firing hand
        const Design d = loadPreset("boltaction");
        HandHold S;
        const bool ok = supportUnderButt(d, S);
        std::printf("  rested support: %s at %.0f, %.0f on %s (firing hand at %.0f, butt at %.0f)\n", ok ? "yes" : "no", S.at.x, S.at.y, S.part.c_str(), d.pose.firing.at.x, d.pose.butt.at.x);
        CHECK(ok && S.cradle && S.at.x < d.pose.firing.at.x - 40 && S.at.x > d.pose.butt.at.x, "prone and rested, the support hand goes under the stock by the butt");
        double pf[3], ps[3];
        elbowPole(d.pose.firing, 1, pf, true, STANCE_PRONE);
        elbowPole(d.pose.support, -1, ps, true, STANCE_PRONE);
        CHECK(pf[1] < -0.5 && ps[1] < -0.5 && pf[2] > 0 && ps[2] < 0, "prone, both elbows go down onto the ground");
        const Design p = loadPreset("blowback");
        HandHold S2;
        CHECK(!supportUnderButt(p, S2), "a pistol has no butt to hold under");
    }
    // an unset hold puts the eye 150 mm ahead of the butt (on the comb); a set one keeps its own
    {
        Design d = loadPreset("boltaction");
        CHECK(std::fabs(holdOf(d, HOLD_AIM).eye.x - (d.pose.butt.at.x + 150)) < 0.01, "an unset aiming hold's eye sits on the comb");
        d.pose.hold[HOLD_AIM].set = true; d.pose.hold[HOLD_AIM].eye = {-240, -6};
        CHECK(std::fabs(holdOf(d, HOLD_AIM).eye.x + 240) < 0.01, "a hold the player set keeps its eye");
    }
}
// (0.10.37, the owner's: "the pistol stances should be an older style fencing pose, a typical one handed self defense
// pose, or a military/police tactical two handed pose")
static void pistolStanceTest() {
    std::printf("\n== pistol stances\n");
    auto toBody = [](double qx, double qy, double qz, const BodyHold& h, double o[3]) {   // gun mm -> body frame from the eye
        const double dx = qx - h.eye.x, dy = -(qy - h.eye.y), dz = qz - h.eyeZ, y = h.yaw * M_PI / 180;
        o[0] = dx * std::cos(y) + dz * std::sin(y); o[1] = dy; o[2] = -dx * std::sin(y) + dz * std::cos(y);
    };
    auto aimFor = [&](const Design& d) {
        const BodyHold h = holdOf(d, HOLD_AIM);
        StanceAim a;
        a.yaw = h.yaw; a.cheek = true; a.style = pistolStyle(d);
        for (int k = 0; k < 2; k++) {
            const HandHold& hh = k == 0 ? d.pose.firing : d.pose.support;
            if (!hh.on || hh.free) continue;
            HandFrame f = handFrame(d, hh, k == 0 ? 1 : -1);
            HV w = handWrist();
            toBody(f.o.x + f.X.x * w.x + f.Y.x * w.y + f.Z.x * w.z, f.o.y + f.X.y * w.x + f.Y.y * w.y + f.Z.y * w.z,
                   f.o.z + f.X.z * w.x + f.Y.z * w.y + f.Z.z * w.z, h, a.wrist[k]);
            a.hand[k] = true;
        }
        return a;
    };
    auto dist = [](const double a[3], const double b[3]) { return std::sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2])); };
    for (const char* body : {"male", "female"}) {
        CharLook L; L.on = true; L.body = body;
        const NpcDef n = characterFromLook(L);
        auto boneI = [&](const NpcDef& m, const char* nm) { for (int i = 0; i < (int)m.bones.size(); i++) if (m.bones[i].name == nm) return i; return -1; };
        const double armF = n.bones[boneI(n, "Upper arm (right)")].len + n.bones[boneI(n, "Forearm (right)")].len;
        const double armS = n.bones[boneI(n, "Upper arm (left)")].len + n.bones[boneI(n, "Forearm (left)")].len;
        double eyeH[PSTYLE_COUNT] = {0};
        for (const char* gun : {"blowback", "lesson:pistol"}) {
            for (int st = 0; st < PSTYLE_COUNT; st++) {
                Design d = loadPreset(gun);
                if (!d.pose.firing.on) autoHolds(d);
                CHECK(applyPistolStyle(d, st), TextFmt("%s: a gun without a stock takes up the %s stance", gun, pistolStyleName(st)));
                const BodyHold h = holdOf(d, HOLD_AIM);
                const Stance s = solveStance(n, aimFor(d));
                double sh[2][3];
                stanceShouldersFromEye(n, s, sh);
                const NpcDef m = npcStanced(n, s);
                const auto P = npcPose(m);
                double e[3];
                stanceEye(m, P, e);
                const double gr = stanceGround(m, P);
                if (!std::strcmp(gun, "blowback")) eyeH[st] = e[1] - gr;
                const int fl = boneI(m, "Foot (left)"), fr = boneI(m, "Foot (right)"), sr = boneI(m, "Shin (right)");
                const double spreadX = std::fabs(P[fr].a[0] - P[fl].a[0]), toeX = P[fr].b[0] - P[fr].a[0], toeZ = P[fr].b[2] - P[fr].a[2];
                const double kneeAhead = P[sr].a[2] - P[fr].a[2];   // (the firing knee in front of its ankle: bent)
                const std::string who = std::string(body) + " " + pistolStyleName(st) + " with the " + gun + ": ";
                std::printf("  %s turned %.0f, face %.0f, lean %.1f, shoulders %.0f/%.0f, short %.0f/%.0f, feet %.0f apart (toes %.0f, %.0f), knee %.0f ahead, eye %.0f up",
                            who.c_str(), h.yaw, s.turn, s.lean, s.fwdR, s.fwdL, s.shortBy[0], s.shortBy[1], spreadX, toeX, toeZ, kneeAhead, e[1] - gr);
                if (s.offOn) std::printf(", free hand %.0f %.0f %.0f", s.off[0], s.off[1], s.off[2]);
                std::printf("\n");
                CHECK(s.style == st, (who + "the body knows its stance").c_str());
                CHECK(s.shortBy[0] < 30, (who + "the firing hand within reach (" + std::to_string((int)s.shortBy[0]) + " mm past a straight arm)").c_str());
                if (st == PSTYLE_NONE) {
                    CHECK(h.yaw == 0 && std::fabs(h.eye.x - (d.pose.firing.at.x - 440)) < 0.01 && !s.offOn, (who + "as it always was").c_str());
                } else if (st == PSTYLE_DUEL) {
                    CHECK(h.yaw < -60 && s.turn > 60, (who + "side on, the face turned to look along the arm").c_str());
                    CHECK(s.shortBy[0] > -25, (who + "the firing arm held out straight (" + std::to_string((int)s.shortBy[0]) + " mm)").c_str());
                    CHECK(s.lean <= 2 && !d.pose.support.on && s.offOn, (who + "standing tall, one hand on the gun").c_str());
                    CHECK(s.off[1] < sh[1][1] - 200 && dist(s.off, sh[1]) < armS, (who + "the free fist down on the hip, within the arm's reach").c_str());
                    CHECK(spreadX > 200 && toeX > 100, (who + "the feet along the line of fire, the leading toes toward the mark").c_str());
                } else if (st == PSTYLE_DEFENCE) {
                    CHECK(h.yaw < -10 && h.yaw > -40 && s.lean > 8 && kneeAhead > 40, (who + "turned a little, leaning in over bent knees").c_str());
                    CHECK(!d.pose.support.on && s.offOn && s.off[1] > sh[1][1] - 260 && s.off[1] < sh[1][1] - 40 && s.off[0] > sh[1][0] + 40 && dist(s.off, sh[1]) < armS,
                          (who + "the free fist held up in front of the chest").c_str());
                } else {
                    CHECK(h.yaw == 0 && s.lean > 12 && kneeAhead > 50, (who + "square on, leaning in over flexed knees").c_str());
                    CHECK(d.pose.support.on && s.shortBy[1] < 30 && !s.offOn, (who + "both hands on the gun, both arms out").c_str());
                    CHECK(spreadX > 230 && spreadX < 520, (who + "feet about shoulder width (" + std::to_string((int)spreadX) + " mm)").c_str());
                }
            }
        }
        CHECK(eyeH[PSTYLE_TACTICAL] < eyeH[PSTYLE_NONE] - 30 && eyeH[PSTYLE_DUEL] > eyeH[PSTYLE_DEFENCE] + 25,
              (std::string(body) + ": crouched lower with two hands, tallest duelling").c_str());
        (void)armF;
    }
    {   // a gun with a stock has no pistol stance; an older blueprint none
        Design r = loadPreset("boltaction");
        CHECK(!applyPistolStyle(r, PSTYLE_DUEL) && pistolStyle(r) == PSTYLE_NONE, "a shouldered gun has no pistol stance");
        r.pose.style = "duel";
        CHECK(pistolStyle(r) == PSTYLE_NONE, "even marked, a stocked gun stands as it did");
        Design p = loadPreset("blowback");
        const std::string old = designToJson(p);
        CHECK(old.find("\"style\"") == std::string::npos, "no stance chosen, nothing new saved");
        applyPistolStyle(p, PSTYLE_DEFENCE);
        Design q; designFromJson(designToJson(p), q);
        CHECK(pistolStyle(q) == PSTYLE_DEFENCE && holdOf(q, HOLD_AIM).yaw == -20, "the stance is saved with the gun");
        Design o; designFromJson(old, o);
        CHECK(pistolStyle(o) == PSTYLE_NONE && o.pose.style.empty(), "an older gun loads standing as it did");
        double rest[3];
        CHECK(pistolRestSpot(q, -1, rest) && !pistolRestSpot(q, 1, rest) && !pistolRestSpot(o, -1, rest), "only the free hand of a one-handed stance rests somewhere");
        // the moves still change the magazine with the free hand, coming from the chest
        applyPistolStyle(p, PSTYLE_DUEL);
        auto S = sim::build(p); sim::run(*S, 0.3);
        sim::Body* M = sim::seatedMag(*S);
        if (M) M->rounds = 2;
        const bool played = sim::playAnim(*S, "reload");
        for (int k = 0; k < 1600 && sim::animPlaying(*S); k++) sim::run(*S, 0.005);
        sim::Body* N = sim::seatedMag(*S);
        std::printf("  duelling reload: played %d, a fresh magazine %d with %d rounds\n", (int)played, N && N != M, N ? N->rounds : -1);
        CHECK(played && N && N != M && N->rounds >= 6, "duelling, the free hand comes off the hip and changes the magazine");
    }
}

// (0.10.42) the designer's 3D points: every corner on both faces moves along, up and across
// (0.10.42) Airsoft: BBs fired by a spring, gas or a motor (airsoft.hpp). The numbers against real ones, then the guns
// through the physics: a gas blowback's slide cycles when it's light and soft-sprung and short-strokes as drawn in steel,
// the gas cools shot by shot, an electric gun fires full auto from its magazine and locks up on a spring too stiff.
static void airsoftTest() {
    std::printf("Airsoft\n");
    Cartridge bb20, bb28;
    for (auto& c : cartridgePresets()) { if (c.name == "6mm BB 0.20 g") bb20 = c; if (c.name == "6mm BB 0.28 g") bb28 = c; }
    CHECK(bb20.bb() && bb20.burnsAway() && std::fabs(bb20.bulletMass - 0.20) < 1e-9, "the BB rounds are in the list");
    {
        AirDef g; g.power = "gas";
        double p20 = air::gasBar(g, 20), p5 = air::gasBar(g, 5);
        AirDef c = g; c.gas = "co2";
        std::printf("  green gas %.2f bar at 20 C, %.2f at 5 C; CO2 %.1f bar\n", p20, p5, air::gasBar(c, 20));
        CHECK(p20 > 6.5 && p20 < 7.5 && p5 < p20 * 0.75, "green gas: about 7 bar at room temperature, far less when cold");
        CHECK(air::gasBar(c, 20) > 50 && air::gasBar(c, 20) < 60, "CO2: some 56 bar");
    }
    {   // the hop-up: lift = gravity at the muzzle for 0.20 g at 100 m/s with the hop at a half; a heavier BB needs more
        AirDef a; a.hop = 0.5;
        CHECK(std::fabs(air::liftK(a, 100, 0.20) * 100 - 9.81) < 0.05, "half the hop holds a 0.20 g BB at 100 m/s level");
        CHECK(air::hopFor(100, 0.28) > 0.65, "a 0.28 g BB needs more hop");
    }
    auto fire = [](Design d, int pulls, double hold, double gap, int* fedAfter = nullptr, double* slideBack = nullptr, std::vector<double>* speeds = nullptr) {
        auto S = sim::build(d); sim::run(*S, 0.05);
        int bi = S->design.bodyIndex(S->design.breech.breech);
        double x0 = bi >= 0 ? S->bodies[bi].x : 0, most = 0;
        int fed = 0;
        for (int i = 0; i < pulls; i++) {
            int before = S->shots;
            S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
            for (int k = 0; k < (int)(hold / 0.002); k++) { sim::run(*S, 0.002); if (bi >= 0) most = std::max(most, x0 - S->bodies[bi].x); }
            S->trigger = false; sim::setKey(*S, "fire", false);
            for (int k = 0; k < (int)(gap / 0.002); k++) { sim::run(*S, 0.002); if (bi >= 0) most = std::max(most, x0 - S->bodies[bi].x); }
            if (S->shots > before && S->chambered) fed++;
            if (speeds && S->shots > before) speeds->push_back(S->airSpeed);
        }
        if (fedAfter) *fedAfter = fed;
        if (slideBack) *slideBack = most * 1000;
        return S->shots;
    };
    {   // gas blowback: aluminium slide, soft spring; and as drawn in steel
        Design gb = loadPreset("airsoft:gas"), steel = loadPreset("airsoft:gas:steel");
        double v = air::velocity(gb, gb.breech.cart);
        std::printf("  gas blowback: %.0f m/s (%.0f fps), %.2f J, push on the slide %.3f N s over %.1f ms\n", v, air::fps(v), air::joules(gb, gb.breech.cart), gb.breech.impulse, gb.breech.dur);
        CHECK(v > 75 && v < 100, "a green gas pistol: some 80-95 m/s (260-310 fps)");
        int fed = 0; double back = 0; std::vector<double> sp;
        int shots = fire(gb, 15, 0.15, 0.25, &fed, &back, &sp);
        std::printf("  aluminium slide: %d shots of 15 pulls, chambered after %d, the slide went back %.1f mm; first %.0f last %.0f m/s\n", shots, fed, back, sp.empty() ? 0 : sp.front(), sp.empty() ? 0 : sp.back());
        CHECK(shots >= 14 && fed >= 13, "the light slide cycles: every pull a shot");
        CHECK(sp.size() > 5 && sp.back() < sp.front() - 2, "shot after shot the gas cools and the BBs slow");
        int sfed = 0; double sback = 0;
        int sshots = fire(steel, 6, 0.15, 0.25, &sfed, &sback);
        std::printf("  steel slide, 9 mm spring: %d shots of 6 pulls, chambered after %d, the slide went back %.1f mm\n", sshots, sfed, sback);
        CHECK(sshots <= 2 && sback < 15, "the heavy steel slide short-strokes: no next BB");
        sim::ReliabilityOptions o; o.rounds = 20; o.stallSeconds = 20;
        auto r = sim::runReliability(gb, o);
        std::printf("  reliability: %d fired, %d jams%s", r.fired, r.jams, r.gaveUp ? " (gave up)" : "");
        for (int m = 1; m < (int)sim::Malf::Count; m++) if (r.byType[m]) std::printf(", %d %s", r.byType[m], sim::malfName((sim::Malf)m));
        std::printf("\n");
        CHECK(r.fired >= 18 && r.jams <= 1, "the gas blowback runs through the reliability test");
    }
    {   // electric: full auto from the magazine; a stiff spring locks it up; a small battery slows it
        Design e = loadPreset("airsoft:electric"), stiff = loadPreset("airsoft:electric:stiff"), small = loadPreset("airsoft:electric:7v");
        std::printf("  electric: %.1f shots a second, %.0f m/s; 7.4 V %.1f a second; stiff spring %s\n", air::rateOf(e.breech.air), air::velocity(e, e.breech.cart),
                    air::rateOf(small.breech.air), air::locksUp(stiff.breech.air) ? "locks up" : "runs");
        auto S = sim::build(e); sim::run(*S, 0.05);
        int b0 = S->shots;
        S->trigger = true; S->pressed = true; sim::run(*S, 1.0); S->trigger = false; sim::run(*S, 0.2);
        int burst = S->shots - b0;
        std::printf("  held 1 s: %d shots\n", burst);
        CHECK(burst >= 12 && burst <= 17, "held for a second it fires its rate");
        auto T = sim::build(stiff); sim::run(*T, 0.05);
        T->trigger = true; T->pressed = true; sim::run(*T, 0.5); T->trigger = false;
        CHECK(T->shots == 0 && T->malfCount[(int)sim::Malf::LockedUp] == 1, "a spring too stiff for the motor: it locks up");
        CHECK(air::rateOf(small.breech.air) < air::rateOf(e.breech.air) * 0.75, "a smaller battery fires slower");
        sim::ReliabilityOptions o; o.rounds = 20; o.stallSeconds = 20;
        auto r = sim::runReliability(e, o);
        std::printf("  reliability: %d fired, %d jams%s\n", r.fired, r.jams, r.gaveUp ? " (gave up)" : "");
        CHECK(r.fired >= 18 && r.jams == 0, "the electric gun runs through the reliability test");
    }
    {   // spring: cocked by working the bolt
        Design sp = loadPreset("airsoft:spring");
        double v = air::velocity(sp, sp.breech.cart);
        std::printf("  spring rifle: %.0f m/s (%.0f fps) %.2f J, cylinder/barrel %.2f\n", v, air::fps(v), air::joules(sp, sp.breech.cart), air::volumeRatio(sp));
        CHECK(std::fabs(v - 130) < 3, "a 130 m/s spring gives a 0.20 g BB 130 m/s with a suited cylinder");
        Design small = sp; small.breech.air.cylinder = air::cylinderCC(sp) * 0.4;
        CHECK(air::velocity(small, small.breech.cart) < v * 0.8, "a cylinder too small for the barrel: slower");
        Design heavy = sp; heavy.breech.cart = bb28;
        CHECK(air::joules(heavy, bb28) > air::joules(sp, bb20) && air::velocity(heavy, bb28) < v, "a heavier BB: a little more energy, less speed");
        sim::ReliabilityOptions o; o.rounds = 10; o.stallSeconds = 20;
        auto r = sim::runReliability(sp, o);
        std::printf("  reliability (worked between shots): %d fired, %d jams%s\n", r.fired, r.jams, r.gaveUp ? " (gave up)" : "");
        CHECK(r.fired >= 9 && r.jams <= 1, "the spring rifle runs through the reliability test, cocked by its bolt");
    }
    {   // saved and read back; an older blueprint has no air
        Design gb = loadPreset("airsoft:gas");
        gb.breech.air.hop = 0.7; gb.breech.air.gas = "co2";
        Design back; designFromJson(designToJson(gb), back);
        CHECK(back.breech.air.on && back.breech.air.power == "gas" && back.breech.air.gas == "co2" && std::fabs(back.breech.air.hop - 0.7) < 1e-9 && back.breech.cart.bb(), "saved and read back");
        Design old = loadPreset("blowback");
        CHECK(!old.breech.air.on && designToJson(old).find("\"air\"") == std::string::npos, "an older gun has no air and saves none");
    }
}
static void motionRanges() {   // (0.10.44) range of motion: each moving part pushed both ways through the physics
    auto idx = [](const Design& d, const char* id) { return d.bodyIndex(id); };
    auto has = [](const std::string& s, const char* w) { return s.find(w) != std::string::npos; };
    {
        Design d = loadPreset("blowback");
        motion::Range r = motion::rangeOf(d, idx(d, "slide"));
        const motion::End& far = r.end[0].atRest ? r.end[1] : r.end[0];
        const motion::End& home = r.end[0].atRest ? r.end[0] : r.end[1];
        std::printf("  blowback slide: %s (%.0f ms)\n", motion::describe(r).c_str(), r.ms);
        CHECK(r.ok && r.kind == 0 && home.atRest && far.way == "back" && std::fabs(far.along) > 33 && std::fabs(far.along) < 37 && has(far.stop, "Frame"),
              "the blowback's slide goes about 35 mm back, stopped by the frame, and rests against it going forward");
        CHECK(far.pieceN >= 8 && far.poses.size() >= (size_t)far.pieceN, "its ghost is the whole welded slide");
        motion::Range t = motion::rangeOf(d, idx(d, "trigger"));
        std::printf("  blowback trigger: %s\n", motion::describe(t).c_str());
        CHECK(t.ok && t.kind == 1 && t.degrees > 38 && t.degrees < 54 && has(t.end[0].stop, "Trigger stop") && has(t.end[1].stop, "Trigger stop"),
              "the trigger turns between its two stops");
        int fr = -1;
        for (int i = 0; i < (int)d.bodies.size() && fr < 0; i++) if (d.bodies[i].fixed && !d.bodies[i].magazine) fr = i;
        motion::Range f = motion::rangeOf(d, fr);
        CHECK(!f.ok && has(f.why, "Fixed"), "a frame part isn't run: it doesn't move");
        int mag = -1;
        for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].magazine) mag = i;
        CHECK(mag >= 0 && !motion::rangeOf(d, mag).ok, "a magazine isn't run (it goes in and out of its well)");
    }
    {
        Design d = loadPreset("boltaction");
        motion::Range r = motion::rangeOf(d, idx(d, "bolt"));
        std::printf("  bolt action bolt: %s (%.0f ms)\n", motion::describe(r).c_str(), r.ms);
        double rolled = std::max(r.end[0].rolled, r.end[1].rolled);
        CHECK(r.ok && r.kind == 0 && rolled > 60 && r.travel > 70 && r.travel < 82, "the turning bolt is turned open first, then slides about 76 mm back");
    }
    {
        Design d = loadPreset("gaspistol");
        motion::Range r = motion::rangeOf(d, idx(d, "slide"));
        std::printf("  gas pistol slide: %s\n", motion::describe(r).c_str());
        CHECK(r.ok && r.end[0].atRest && r.end[1].atRest && has(r.end[0].stop, "latch"), "a latched slide can't move: held by its latch");
        motion::Range o = motion::rangeOf(d, idx(d, "oprod"));
        CHECK(o.ok && o.travel > 30 && o.travel < 44, "the operating rod slides back its stroke");
    }
    {   // a block on its own: nothing holds it
        Design d = loadPreset("blowback");
        BodyDef b; b.id = "loose_block"; b.name = "Loose block"; b.pts = {{-40, -90}, {-20, -90}, {-20, -80}, {-40, -80}}; b.thick = 10;
        d.bodies.push_back(b);
        motion::Range r = motion::rangeOf(d, (int)d.bodies.size() - 1);
        std::printf("  loose block: %s\n", motion::describe(r).c_str());
        CHECK(r.ok && r.kind == 2 && has(motion::describe(r), "Nothing holds it"), "a part with nothing round it and no pin or track: said to be held by nothing");
    }
}

static void points3DTest() {
    std::printf("\n== 3D points (Points and Edges in the designer)\n");
    auto block = []() { BodyDef b; b.id = "p"; b.name = "Block"; b.pts = {{0, 0}, {40, 0}, {40, 20}, {0, 20}}; b.thick = 10; b.z = 3; fixShape(b); return b; };
    BodyDef b = block();
    auto p = partPoints(b);
    CHECK(p.size() == 8 && std::fabs(p[0].z - 8) < 1e-9 && std::fabs(p[4].z + 2) < 1e-9, "a plain part's points: its corners on the near face (z + half) then the far face");
    BodyDef c = b; setPartPoints(c, p);
    CHECK(!depthShaped(c) && std::fabs(c.z - 3) < 1e-9 && std::fabs(c.thick - 10) < 1e-9, "put back unmoved: still a plain part, same place and thickness");
    // every near corner out 2, every far corner in 2 (what Symmetry does with all of them picked): a plain part, 4 thicker
    auto q = p; for (int k = 0; k < 4; k++) { q[k].z += 2; q[4 + k].z -= 2; }
    c = b; setPartPoints(c, q);
    CHECK(!depthShaped(c) && std::fabs(c.thick - 14) < 1e-9 && std::fabs(c.z - 3) < 1e-9, "all corners out alike: a plain part 4 mm thicker, on the same middle");
    // the whole part across
    q = p; for (auto& v : q) v.z += 5;
    c = b; setPartPoints(c, q);
    CHECK(!depthShaped(c) && std::fabs(c.z - 8) < 1e-9, "every point moved across: the part moved across");
    // a taper: the front end's corners out 3 on each side (seen from the top: wider at the front)
    q = p; for (int k : {1, 2}) { q[k].z += 3; q[4 + k].z -= 3; }
    c = b; setPartPoints(c, q);
    double v0 = solidVolume(b), v1 = solidVolume(c);
    std::printf("  taper: shaped in depth %d, volume %.0f -> %.0f mm3 (expected %.0f)\n", (int)depthShaped(c), v0, v1, 40.0 * 20 * 13);
    CHECK(depthShaped(c) && std::fabs(v1 - 40.0 * 20 * 13) < 40, "wider at the front: shaped in depth, its volume the average width x length x height");
    auto r = partPoints(c);
    bool same = r.size() == q.size();
    for (size_t k = 0; same && k < q.size(); k++) same = std::fabs(r[k].x - q[k].x) < 1e-6 && std::fabs(r[k].y - q[k].y) < 1e-6 && std::fabs(r[k].z - q[k].z) < 1e-6;
    CHECK(same, "the tapered part's points read back exactly as they were set");
    CHECK(pointPartner(c, 1) == 5 && pointPartner(c, 6) == 2, "each corner's partner is the same corner on the other face");
    CHECK(pointEdges(b).size() == 12, "a box has 12 edges: 4 round each face, 4 through it");
    // a corner moved along on one face only: the side seen from above leans
    q = p; q[1].x += 6;
    c = b; setPartPoints(c, q);
    CHECK(depthShaped(c) && std::fabs(partPoints(c)[1].x - 46) < 1e-6 && std::fabs(partPoints(c)[5].x - 40) < 1e-6, "one face's corner moved along alone: only that face's corner moves");
    // rounded corners become real ones (only straight edges shape in depth); the shape is kept
    BodyDef rnd = block(); rnd.rad.assign(4, 5);
    double area0 = solidVolume(rnd);
    std::vector<int> from;
    bool baked = bakeCurves(rnd, &from);
    double area1 = solidVolume(rnd);
    std::printf("  rounded block baked: %d corners, volume %.1f -> %.1f\n", (int)rnd.pts.size(), area0, area1);
    CHECK(baked && rnd.pts.size() > 4 && from.size() == rnd.pts.size() && std::fabs(area1 - area0) / area0 < 0.01, "rounded corners made real corners: the same shape within 1%");
    BodyDef circ; circ.pts = circlePts({0, 0}, 10, &circ.bulge); circ.thick = 6; fixShape(circ);
    double ca0 = solidVolume(circ);
    bool cb = bakeCurves(circ, nullptr);
    double ca1 = solidVolume(circ);
    std::printf("  circle baked: %d corners, volume %.1f -> %.1f (pi r2 t %.1f)\n", (int)circ.pts.size(), ca0, ca1, 3.14159265 * 100 * 6);
    CHECK(cb && std::fabs(ca1 - ca0) / ca0 < 0.02, "a circle made of real corners keeps its size within 2%");
    // drawn from the top: a box lies flat; a triangle is pushed straight through as a 3D mesh
    BodyDef top = partFromView(1, {{0, -5}, {30, -5}, {30, 5}, {0, 5}}, -6, 6);
    CHECK(!meshShaped(top) && top.pts.size() == 4 && std::fabs(top.thick - 10) < 1e-9 && std::fabs(top.z) < 1e-9 && std::fabs(solidVolume(top) - 30 * 10 * 12) < 1, "a block drawn from the top: a plain part 30 long, 10 across, 12 tall");
    BodyDef front = partFromView(0, {{-4, 0}, {4, 0}, {4, 20}, {-4, 20}}, 10, 22);
    CHECK(!meshShaped(front) && std::fabs(front.thick - 8) < 1e-9 && std::fabs(solidVolume(front) - 8 * 20 * 12) < 1, "a block drawn from the front: 8 across, 20 tall, 12 along");
    BodyDef tri = partFromView(1, {{0, 0}, {30, 0}, {0, 20}}, -5, 5);
    double tv = solidVolume(tri);
    std::printf("  triangle from the top: mesh %d, volume %.0f (expected %.0f)\n", (int)meshShaped(tri), tv, 0.5 * 30 * 20 * 10);
    CHECK(meshShaped(tri) && std::fabs(tv - 3000) < 60, "a triangle drawn from the top: a 3D mesh part of the right size");
    BodyDef mm = block(); meshFromPart(mm);
    CHECK(pointPartner(mm, 2) == 6 && pointPartner(mm, 7) == 3, "a 3D mesh part's corner's partner: the one mirrored across its middle");
    // the physics takes a tapered slide
    Design D = loadPreset("blowback");
    int si = D.bodyIndex("slide_f");
    bool ran = false, finite = true;
    if (si >= 0) {
        BodyDef& s = D.bodies[si];
        bakeCurves(s, nullptr);
        auto sp = partPoints(s);
        int n = (int)s.pts.size();
        for (int k = 0; k < n; k++) if (s.pts[k].x > centroidOf(s).x) { sp[k].z += 1.5; sp[n + k].z -= 1.5; }
        setPartPoints(s, sp);
        auto S = sim::build(D);
        if (S) {
            sim::run(*S, 0.003);
            S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
            double most = 0;
            for (int i = 0; i < 400; i++) {
                sim::run(*S, 0.0001);
                most = std::min(most, travel(*S, "slide_f"));
                if (i == 150) { sim::setKey(*S, "fire", false); S->trigger = false; }
            }
            ran = true;
            for (auto& bd : S->bodies) finite = finite && std::isfinite(bd.x) && std::isfinite(bd.y);
            std::printf("  tapered slide: %s, %d shot, the slide went back %.1f mm, chambered again %d\n", depthShaped(s) ? "shaped in depth" : "plain", S->shots, -most, (int)S->chambered);
            CHECK(S->shots == 1 && most < -20 && S->chambered, "the blowback pistol with its front slide tapered from the top fires and cycles");
        }
    }
    CHECK(ran && finite, "a slide tapered from the top still runs in the physics");
}
int main() {
    if (const char* only = std::getenv("GUNSMITH_TESTONLY")) {   // (one quick group while working on it)
        std::string o = only;
        if (o == "pistolstance") pistolStanceTest(); else
        if (o == "springs") controlsAndSprings(); else
        if (o == "npcs") { mapsCarryNpcs(); clothesLayers(); apronHangs(); } else
        if (o == "across") acrossTest(); else
        if (o == "swing") swingTest(); else
        if (o == "liveproblems") liveProblemTests(); else
        if (o == "mesh") { meshParts(); meshEditing(); meshHoles(); }
        else if (o == "points3d") points3DTest();
        else if (o == "airsoft") airsoftTest();
        else if (o == "revolver") revolverCylinder();
        else if (o == "sidemags") sideMagazines();
        else if (o == "gas") gasPistol();
        else if (o == "handload") handLoadedReliability();
        else if (o == "wood") woodPenetration();
        else if (o == "doors") doorsBlock();
        else if (o == "pose") grips();
        else if (o == "kits") actionKitsTest();
        else if (o == "kitfit") kitFittingTest();
        else if (o == "daynight") dayNightTest();
        else if (o == "roundturn") roundTurnTest();
        else if (o == "radio") radioGone();
        else if (o == "spawners") spawnerTest();
        else if (o == "level") levelTest();
        else if (o == "fcg") fireControlTest();
        else if (o == "layers") layersTest();
        else if (o == "rig") rigTest();
        else if (o == "hollow") hollowParts();
        else if (o == "collide") collisionToggles();
        else if (o == "weight") partWeights();
        else if (o == "cheats") cheatsTest();
        else if (o == "furniture") furnitureTest();
        else if (o == "feedmeasure") feedMeasure();
        else if (o == "feedtravel") { multiPin(); feedTravel(); }
        else if (o == "failsafe") { physicsFailsafe(); sleepingBodies(); }
        else if (o == "sleep") sleepingBodies();
        else if (o == "holdopen") holdOpenTest();
        else if (o == "clips") { stripperClipAnim(); stripperClipLoad(); stripperClipBench(); }
        else if (o == "boltlock") { plainBoltLocks(); turnBolt(); physicalLugs(); boltRifle(); }
        else if (o == "bolts") boltDesigner();
        else if (o == "cove") { roundOverCut(); mirroredCuts(); }
        else if (o == "welding") welding();
        else if (o == "careerrules") careerRules();
        else if (o == "properties") { propertiesTest(); taxesAndAccessories(); }
        else if (o == "walk") walkingFeel();
        else if (o == "motion") motionRanges();
        else if (o == "career") { careerEarlyIncome(); careerCustomers(); careerAirsoft(); careerManufacturing(); careerCleaning(); gunDisplays(); thingPlacement(); }
        else if (o == "cleaning") careerCleaning();
        else if (o == "tripod") tripodAndLooks();
        else if (o == "alpha10") alphaTenChecks();
        else if (o == "lessons") actionLessonTests();
        else if (o == "guns") gunLessonTests();
        else if (o == "xmag") extendedMagazineTests();
        else if (o == "wear") wearAndMetals();
        else if (o == "energy") { energyGone(); neonGone(); }
        else if (o == "heat") { heatTests(); }
        else if (o == "maprot") mapRotateGlass();
        else if (o == "garage") garageStreet();
        else if (o == "moves") movesTest();
        else if (o == "animedit") poseAndGunMoves();
        else if (o == "hand") { handSkinTest(); cradleHoldTest(); gripHoldTest(); }
        else if (o == "stance") stanceTest();
        else if (o == "muzzle") { muzzleLoaders(); muzzleLocks(); }
        else if (o == "barrels") barrelRework();
        else if (o == "ordnance") ordnanceTests();
        else if (o == "ammo") ammoTests();
        std::printf(failures ? "\n%d check(s) failed\n" : "\nAll checks passed\n", failures);
        return failures ? 1 : 0;
    }
    shotSounds();
    points3DTest();
    airsoftTest();
    ordnanceTests();
    meshHoles();
    muzzleLoaders();
    muzzleLocks();
    barrelRework();
    handSkinTest();
    cradleHoldTest();
    gripHoldTest();
    stanceTest();
    pistolStanceTest();
    fittingAttachments();
    attachmentsData();
    railsAndMounts();
    mirroredCuts();
    tilting();
    longRecoil();
    turnBolt();
    plainBoltLocks();
    boltDesigner();
    roundOverCut();
    physicalLugs();
    magazines();
    multiPin(); feedTravel();
    controlsAndSprings();
    acrossTest();
    swingTest();
    liveProblemTests();
    feedAndCartridges();
    blowbackAndEditing();
    physicalPistol("blowback");
    physicalPistol("tilting");
    boltRifle();
    roundTrip();
    builtInFireControl();
    edgeSplitting();
    benchHousekeeping();
    magazineSprings();
    bulletShapes();
    tutorialGun();
    anyMagazine();
    carving();
    roundParts();
    welding();
    magazineAngles();
    tubeFeeding();
    ammoKinds();
    ammoTests();
    severalChambers();
    beltsAndClips();
    grips();
    barrelsAndTilt();
    benchBugs();
    shapeTools();
    liveMirrors();
    springBuckling();
    magazinePositions();
    sideMagazines();
    handAnimations();
    depthShaping();
    handMobility();
    engravings();
    controlButtons();
    poseAndGunMoves();
    gasAndOpenBolt();
    magazineShaping();
    npcRotate();
    shopChecks();
    reliabilityTimeout();
    holdOpenTest();
    propertiesTest();
    taxesAndAccessories();
    paperworkTest();
    npcDesigns();
    careerRules();
    careerEarlyIncome();
    careerCustomers();
    careerAirsoft();
    careerManufacturing();
    careerCleaning();
    gunDisplays();
    thingPlacement();
    walkingFeel();
    motionRanges();
    energyGone();
    tripodAndLooks();
    alphaTenChecks();
    actionLessonTests();
    gunLessonTests();
    extendedMagazineTests();
    wearAndMetals();
    heatTests();
    neonGone();
    mapRotateGlass();
    garageStreet();
    movesTest();
    careerStages();
    mapsCarryNpcs();
    clothesLayers();
    apronHangs();
    npcsAlive();
    doorsBlock();
    woodPenetration();
    meshParts();
    meshEditing();
    revolverCylinder();
    gasPistol();
    handLoadedReliability();
    actionKitsTest();
    kitFittingTest();
    dayNightTest();
    roundTurnTest();
    radioGone();
    spawnerTest();
    levelTest();
    fireControlTest();
    layersTest();
    rigTest();
    hollowParts();
    collisionToggles();
    partWeights();
    cheatsTest();
    furnitureTest();
    npcPaths();
    armFreedom();
    cartridgeSharing();
    mapTests(failures);
    std::printf(failures ? "\n%d check(s) failed\n" : "\nAll checks passed\n", failures);
    return failures ? 1 : 0;
}
