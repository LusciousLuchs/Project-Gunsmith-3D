// (0.10.44) A part's range of motion, found through the physics: see motion.hpp
#include "motion.hpp"
#include "solver.hpp"
#include <algorithm>
#include <chrono>
#include <cmath>
#include <cctype>
#include <cstdio>
#include <cstdlib>
#include <map>
#include <memory>

namespace motion {
namespace {

// one way to push it: along a line (a track's way, or any way for a part nothing holds) or round a pin
struct Probe {
    int type = 0;                    // 0 push along, 1 turn about the pin
    V2 grip;                         // design mm, as drawn: where the hand takes hold
    V2 dir;                          // type 0: the way (design, unit); ignored for a track (its path is followed)
    V2 pin;                          // type 1: the pin (design mm)
    std::string other;               // the part across the joint ("" = the world): the track's or pin's holder
    const JointDef* track = nullptr; // type 0 along a track: its path is followed
    bool rider = true;               // the piece rides the track (else it carries it)
};

struct Run {
    End end;
    std::vector<V2> trail;           // the grab point, design mm, from rest outward
    double sep = 0;
};

sim::Body* rootOf(sim::Body* b) { return b->root ? b->root : b; }
V2 unit(V2 v) { double l = std::hypot(v.x, v.y); return l > 1e-12 ? V2{v.x / l, v.y / l} : V2{1, 0}; }

std::unique_ptr<sim::Sim> makeSim(const Design& d) {
    auto S = sim::build(d);
    if (!S) return S;
    sim::Sim& s = *S;
    // only the parts on their joints, as in Wiggle: nothing loaded, nothing can fire, nothing pulls it down
    s.chambered = false; s.rounds = 0; s.fcgOk = false;
    for (auto& c : s.chambers) c.chambered = false;
    for (auto& v : s.cyl) v = 0;
    for (auto& b : s.bodies) if (b.isMag || b.builtInMag) b.rounds = 0;
    s.frameAccel = {0, 0};
    s.cheatFeed = s.cheatForce = false;
    return S;
}

// where everything is, to put it back between one push and the next (building and settling again costs more than pushing)
struct Snap {
    struct B { double x, y, a, vx, vy, w, roll, wr, px, py, pa, pr, z, vz, sw, swv; bool swOut, asleep; int still; };
    struct J { bool engaged, attached, latched; double force; };
    std::vector<B> b; std::vector<J> j; bool held, holdArmed, searHeld;
};
Snap snap(const sim::Sim& s) {
    Snap o;
    for (auto& b : s.bodies) o.b.push_back({b.x, b.y, b.a, b.vx, b.vy, b.w, b.roll, b.wr, b.px, b.py, b.pa, b.pr, b.z, b.vz, b.sw, b.swv, b.swOut, b.asleep, b.still});
    for (auto& j : s.joints) o.j.push_back({j.engaged, j.attached, j.latched, j.force});
    o.held = s.held; o.holdArmed = s.holdArmed; o.searHeld = s.searHeld;
    return o;
}
void restore(sim::Sim& s, const Snap& o) {
    for (size_t i = 0; i < s.bodies.size() && i < o.b.size(); i++) {
        auto& b = s.bodies[i]; auto& q = o.b[i];
        b.x = q.x; b.y = q.y; b.a = q.a; b.vx = q.vx; b.vy = q.vy; b.w = q.w; b.roll = q.roll; b.wr = q.wr;
        b.px = q.px; b.py = q.py; b.pa = q.pa; b.pr = q.pr; b.z = q.z; b.vz = q.vz; b.sw = q.sw; b.swv = q.swv; b.swOut = q.swOut;
        b.asleep = q.asleep; b.still = q.still;
    }
    for (size_t i = 0; i < s.joints.size() && i < o.j.size(); i++) {
        auto& j = s.joints[i]; auto& q = o.j[i];
        j.engaged = q.engaged; j.attached = q.attached; j.latched = q.latched; j.force = q.force;
    }
    s.held = o.held; s.holdArmed = o.holdArmed; s.searHeld = o.searHeld;
    s.hand.on = false; s.rollHand.on = false;
}

// the nearest point of a path (world, m) and the path's way there
V2 nearestOnPath(const std::vector<V2>& P, V2 q, V2* way, double* endDist) {
    double best = 1e300; V2 bp = P[0], bw{1, 0};
    double toEnd = 1e300;
    for (size_t i = 0; i + 1 < P.size(); i++) {
        V2 a = P[i], b = P[i + 1];
        double dx = b.x - a.x, dy = b.y - a.y, L2 = dx * dx + dy * dy;
        double t = L2 > 1e-18 ? std::clamp(((q.x - a.x) * dx + (q.y - a.y) * dy) / L2, 0.0, 1.0) : 0;
        V2 p{a.x + dx * t, a.y + dy * t};
        double dd = std::hypot(q.x - p.x, q.y - p.y);
        if (dd < best) { best = dd; bp = p; bw = unit({dx, dy}); }
    }
    toEnd = std::min(std::hypot(bp.x - P.front().x, bp.y - P.front().y), std::hypot(bp.x - P.back().x, bp.y - P.back().y));
    if (way) *way = bw;
    if (endDist) *endDist = toEnd;
    return bp;
}

// the part just ahead of the piece the way it's pushed (touching it, or within a hair): what stopped it
std::string stopperOf(sim::Sim& S, sim::Body* R, V2 dirOrPin, int type, double sign) {
    std::map<sim::Body*, int> hits;
    auto ahead = [&](V2 w) -> V2 {   // a little further the way it was going at w (m)
        V2 u = dirOrPin;
        if (type == 1) u = unit({-(w.y - dirOrPin.y) * sign, (w.x - dirOrPin.x) * sign});
        return {w.x + u.x * 0.0004, w.y + u.y * 0.0004};
    };
    for (auto& p : S.bodies) {
        if (p.gone || rootOf(&p) != R) continue;
        for (auto& q : S.bodies) {
            if (q.gone || !q.d || q.isRound || rootOf(&q) == R || q.isMag) continue;
            if (std::fabs(q.z - p.z) >= q.zh + p.zh - 1e-5) continue;
            V2 bq; double dd;
            for (auto& s : p.samples) {
                V2 w = ahead(sim::wpt(p, s));
                if (sim::solidPoint(q, sim::lpt(q, w), bq, dd)) hits[rootOf(&q)]++;
            }
            for (auto& s : q.samples) {   // (its corner poking into the piece's way)
                V2 w = sim::wpt(q, s), a = ahead(w);
                V2 back{2 * w.x - a.x, 2 * w.y - a.y};
                if (sim::solidPoint(p, sim::lpt(p, back), bq, dd)) hits[rootOf(&q)]++;
            }
        }
    }
    sim::Body* best = nullptr; int n = 0;
    for (auto& [b, k] : hits) if (k > n) { n = k; best = b; }
    if (!best) return "";
    std::string nm = sim::partName(*best);
    return nm.empty() ? std::string("another part") : nm;
}

Run probeRun(const Design& d, sim::Sim& s, const Snap& built, const Snap& settled, const std::string& id, const Probe& pr, double sign, double pushN,
             int pins, int tracks) {
    Run out;
    restore(s, built);   // (as built: the points below are taken in their parts' frames as drawn)
    sim::Body* B = s.find(id);
    if (!B) return out;
    sim::Body* R = rootOf(B);
    sim::Body* H = pr.other.empty() || pr.other == "world" ? nullptr : s.find(pr.other);
    if (H) H = rootOf(H);
    // points in their parts' own frames, taken as built (as drawn)
    V2 gl = sim::lpt(*R, {pr.grip.x / 1000, pr.grip.y / 1000});
    V2 pinL = H ? sim::lpt(*H, {pr.pin.x / 1000, pr.pin.y / 1000}) : V2{pr.pin.x / 1000, pr.pin.y / 1000};
    auto toW = [&](V2 l) { return H ? sim::wpt(*H, l) : l; };
    // a track: its path on the part that carries it, the point that rides it on the other (either may be the piece)
    sim::Body* PB = pr.rider ? H : R;
    sim::Body* QB = pr.rider ? R : H;
    auto loc = [](sim::Body* b, V2 w) { return b ? sim::lpt(*b, w) : w; };
    auto wld = [](sim::Body* b, V2 l) { return b ? sim::wpt(*b, l) : l; };
    std::vector<V2> pathL;
    V2 riderL{};
    if (pr.track) {
        for (auto& p : pr.track->path) pathL.push_back(loc(PB, {p.x / 1000, p.y / 1000}));
        riderL = loc(QB, {pr.track->p.x / 1000, pr.track->p.y / 1000});
    }
    auto pathNow = [&]() { std::vector<V2> P; for (auto& l : pathL) P.push_back(wld(PB, l)); return P; };
    restore(s, settled);   // where it rests on its springs
    std::map<std::string, std::array<double, 4>> rest;
    for (auto& b : s.bodies) if (!b.gone && b.d && !b.slice && !b.isRound && !b.fixed) rest[b.id] = {b.x, b.y, b.a, b.roll};
    const double a0 = R->a;
    V2 g0 = sim::wpt(*R, gl);
    out.trail.push_back({g0.x * 1000, g0.y * 1000});
    s.handStrength = pushN;
    s.hand.on = true; s.hand.b = R; s.hand.l = gl; s.hand.t = g0; s.hand.zSet = false;
    // a part that turns about its length (a bolt, a locking handle) is turned open first and held there, as a hand does:
    // the hand keeps it where it rests meanwhile (turning a bolt cocks its striker, whose spring would shove it back)
    double rolled = 0;
    if (pr.type == 0 && R->invIr > 0 && std::fabs(R->rmax - R->rmin) > 1e-3) {
        double r0 = R->roll;
        s.rollHand = {true, R, R->rmax, 0};
        sim::run(s, 0.15);
        rolled = std::fabs(R->roll - r0) * 180 / M_PI;
    }
    const double lead = pushN / 30000.0 + 0.0008, speed = 0.25, dt = 0.002;
    V2 way = unit({pr.dir.x * sign, pr.dir.y * sign});
    double along = 0, aim = 0, turned = 0, lastA = R->a, t = 0;
    std::vector<std::pair<double, double>> hist;   // (time, along) to tell when it's stopped
    std::string stop;
    bool full = false;
    for (int k = 0; k < 600; k++) {
        V2 g = sim::wpt(*R, gl);
        // the way to push now
        if (pr.type == 1) {
            V2 c = toW(pinL);
            way = unit({-(g.y - c.y) * sign, (g.x - c.x) * sign});
        } else if (pr.track && pathL.size() >= 2) {
            V2 w; nearestOnPath(pathNow(), wld(QB, riderL), &w, nullptr);
            if (w.x * way.x + w.y * way.y < 0) w = {-w.x, -w.y};
            way = w;
        }
        aim = std::min(aim + speed * dt, along + lead);
        double ahead = std::max(0.0, aim - along);
        s.hand.t = {g.x + way.x * ahead, g.y + way.y * ahead};
        sim::run(s, dt);
        t += dt;
        V2 g2 = sim::wpt(*R, gl);
        double step = (g2.x - g.x) * way.x + (g2.y - g.y) * way.y;
        along += step;
        double da = R->a - lastA; lastA = R->a;
        turned += da;
        if (k % 4 == 0) out.trail.push_back({g2.x * 1000, g2.y * 1000});
        hist.push_back({t, along});
        // stopped: hardly gone anywhere in the last 40 ms (after the first 60)
        if (t > 0.08) {
            double was = along;
            for (auto it = hist.rbegin(); it != hist.rend(); ++it) if (t - it->first >= 0.04) { was = it->second; break; }
            if (along - was < 0.0001) break;
        }
        if (pr.type == 1 && std::fabs(turned) > 2 * M_PI * 0.97) { full = true; stop = "nothing: it goes all the way round"; break; }
        if (std::fabs(along) > 0.3) { stop = "nothing: it keeps going"; break; }
        if (R->gone || !std::isfinite(R->x)) break;
    }
    if (stop.empty() && std::fabs(along) < 0.0006) for (auto& J : s.joints) {   // held where it is: by a catch, or locked
        bool on = (J.A && rootOf(J.A) == R) || (J.B && J.B != &s.world && rootOf(J.B) == R);
        if (!on || J.merged) continue;
        if (J.type == sim::JT::Latch && J.j && J.j->holdShut) {
            stop = J.R ? "its latch (until " + sim::partName(*J.R) + " lets it go)" : std::string("its latch");
            break;
        }
        if ((J.type == sim::JT::Lug || J.type == sim::JT::AutoLug) && pr.type == 0 && rolled < 1) { stop = "its locking lugs"; break; }
    }
    if (stop.empty()) stop = stopperOf(s, R, pr.type == 1 ? toW(pinL) : way, pr.type, sign);
    if (stop.empty()) for (auto& j : d.joints) {   // any track on the piece at one of its ends
        if (j.type != "track" || j.path.size() < 2) continue;
        sim::Body* ja = s.find(j.a); sim::Body* jb = j.b == "world" ? nullptr : s.find(j.b);
        bool aIn = ja && rootOf(ja) == R, bIn = jb && rootOf(jb) == R;
        if (aIn == bIn || !ja) continue;
        sim::Body* pa = rootOf(ja); sim::Body* pb = jb ? rootOf(jb) : nullptr;
        // (their frames as built, from the snapshot: the points are design points)
        auto builtPose = [&](sim::Body* b, V2 w) {
            if (!b) return w;
            size_t i = b - &s.bodies[0];
            sim::Body tmp = *b; tmp.x = built.b[i].x; tmp.y = built.b[i].y; tmp.a = built.b[i].a; tmp.trigA = 1e300;
            return sim::wpt(*b, sim::lpt(tmp, w));
        };
        std::vector<V2> P; for (auto& q : j.path) P.push_back(builtPose(pb, {q.x / 1000, q.y / 1000}));
        double toEnd = 1;
        nearestOnPath(P, builtPose(pa, {j.p.x / 1000, j.p.y / 1000}), nullptr, &toEnd);
        if (toEnd < 0.0008) { stop = "the end of its track"; break; }
    }
    if (stop.empty()) {
        bool sprung = false;
        for (auto& j : d.joints) if (j.type == "spring") {
            sim::Body* a = s.find(j.a); sim::Body* b = s.find(j.b);
            if ((a && rootOf(a) == R) || (b && rootOf(b) == R)) sprung = true;
        }
        if (pins + tracks > 1) stop = pins && tracks ? "its pin and its track working against each other" : pins ? "its pins working against each other" : "its tracks working against each other";
        else stop = sprung ? "its spring (a hand's full push won't squeeze it further)" : "the way it's joined to the rest";
    }
    V2 ge = sim::wpt(*R, gl);
    out.trail.push_back({ge.x * 1000, ge.y * 1000});
    out.end.along = along * 1000;
    out.end.turned = -(R->a - a0) * 180 / M_PI;   // (the side view's y is down: a + turn in the physics is clockwise as seen)
    if (full) out.end.turned = 360;
    out.end.stop = stop;
    out.end.rolled = rolled;
    {   // which way it went, in the gun's words
        const BreechDef& br = d.breech;
        double fwd = br.hasFace && br.muzzle.x < br.face.x ? -1 : 1;
        double dx = out.trail.back().x - out.trail.front().x, dy = out.trail.back().y - out.trail.front().y;
        out.end.way = std::fabs(dx) >= std::fabs(dy) ? (dx * fwd > 0 ? "forward" : "back") : (dy > 0 ? "down" : "up");
    }
    {   // at rest: it hardly moved that way (pressing into a stop can still count a little "along")
        double dx = out.trail.back().x - out.trail.front().x, dy = out.trail.back().y - out.trail.front().y;
        out.end.atRest = std::hypot(dx, dy) < 0.6 && std::fabs(out.end.turned) < 1;
        if (out.end.atRest) out.end.along = 0, out.end.turned = 0;
    }
    // every part that moved: the piece itself first
    auto add = [&](const sim::Body& b) { out.end.poses.push_back({b.id, b.x * 1000, b.y * 1000, b.a, b.roll}); };
    for (auto& b : s.bodies) if (!b.gone && b.d && !b.slice && !b.isRound && rootOf(const_cast<sim::Body*>(&b)) == R) add(b);
    out.end.pieceN = (int)out.end.poses.size();
    for (auto& b : s.bodies) {
        if (b.gone || !b.d || b.slice || b.isRound || b.fixed || rootOf(const_cast<sim::Body*>(&b)) == R) continue;
        auto it = rest.find(b.id);
        if (it == rest.end()) continue;
        auto& r = it->second;
        if (std::hypot(b.x - r[0], b.y - r[1]) > 0.0003 || std::fabs(b.a - r[2]) > 0.009 || std::fabs(b.roll - r[3]) > 0.009) add(b);
    }
    return out;
}

// the piece's parts (design indices) and the joints that hold it to the rest
std::vector<Probe> probesFor(const Design& d, int part, const std::vector<int>& piece) {
    std::vector<Probe> out;
    auto inPiece = [&](const std::string& id) { int k = d.bodyIndex(id); return k >= 0 && std::find(piece.begin(), piece.end(), k) != piece.end(); };
    // the piece's point furthest from p (as drawn), to turn it by
    auto farFrom = [&](V2 p) {
        V2 best = p; double far = -1;
        for (int k : piece) for (auto& q : d.bodies[k].pts) { double r = std::hypot(q.x - p.x, q.y - p.y); if (r > far) { far = r; best = q; } }
        return best;
    };
    V2 mid = centroidOf(d.bodies[part]);
    for (auto& j : d.joints) {
        bool a = inPiece(j.a), b = inPiece(j.b);
        bool moreIn = false, moreOut = false;
        for (auto& m : j.more) (inPiece(m) ? moreIn : moreOut) = true;
        if (j.type == "pin") {
            if (!(a || b || moreIn)) continue;
            if ((a || moreIn) && b) continue;   // (both ends in the piece: it holds nothing)
            Probe p; p.type = 1; p.pin = j.p; p.grip = farFrom(j.p);
            p.other = a || moreIn ? j.b : j.a;
            if (std::hypot(p.grip.x - p.pin.x, p.grip.y - p.pin.y) < 1) continue;
            out.push_back(p);
        } else if (j.type == "track") {
            if (j.path.size() < 2 || a == b) continue;
            Probe p; p.type = 0; p.track = &j; p.rider = a;
            p.grip = a ? j.p : mid;
            p.other = a ? j.b : j.a;
            V2 w; std::vector<V2> P = j.path; nearestOnPath(P, j.p, &w, nullptr);
            p.dir = w;
            out.push_back(p);
        }
    }
    if (out.empty()) {   // held by nothing: push it each way in the side view
        for (V2 w : {V2{1, 0}, V2{0, 1}}) { Probe p; p.type = 0; p.grip = mid; p.dir = w; out.push_back(p); }
    }
    return out;
}

double separation(const End& a, const End& b) {
    if (a.poses.empty() || b.poses.empty()) return 0;
    const Pose &p = a.poses[0], &q = b.poses[0];
    return std::hypot(p.x - q.x, p.y - q.y) + std::fabs(p.a - q.a) * 50;
}

}  // namespace

Range rangeOf(const Design& d, int part, double pushN) {
    Range r;
    auto t0 = std::chrono::steady_clock::now();
    if (part < 0 || part >= (int)d.bodies.size()) { r.why = "Pick a part."; return r; }
    const BodyDef& b = d.bodies[part];
    if (b.magazine) { r.why = "A magazine goes in and out of its well: that's its way of moving."; return r; }
    std::vector<int> piece = weldedWith(d, part);
    bool fixed = false;
    for (int k : piece) if (d.bodies[k].fixed) fixed = true;
    if (fixed) { r.why = "It's part of the frame (Fixed): it doesn't move."; return r; }
    if (pushN <= 0) pushN = 250;
    std::vector<Probe> probes = probesFor(d, part, piece);
    bool held = false;
    int pins = 0, tracks = 0;
    for (auto& p : probes) { if (p.type == 1 || p.track) held = true; pins += p.type == 1; tracks += p.track != nullptr; }
    r.kind = !held ? 2 : probes[0].type == 1 ? 1 : 0;
    auto S = makeSim(d);
    if (!S) { r.why = "It couldn't be worked out."; return r; }
    Snap built = snap(*S);
    sim::run(*S, 0.08);   // settled on its springs: where it rests
    Snap settled = snap(*S);
    std::vector<Run> runs;
    for (auto& p : probes) for (double sg : {1.0, -1.0}) {
        Run run = probeRun(d, *S, built, settled, b.id, p, sg, pushN, pins, tracks);
        if (run.end.poses.empty()) continue;
        runs.push_back(std::move(run));
    }
    if (runs.empty()) { r.why = "It couldn't be worked out."; return r; }
    // the two ends furthest apart (one joint: its two ways)
    size_t bi = 0, bj = runs.size() > 1 ? 1 : 0; double far = -1;
    for (size_t i = 0; i < runs.size(); i++) for (size_t j = i + 1; j < runs.size(); j++) {
        double s = separation(runs[i].end, runs[j].end) + (i / 2 == j / 2 ? 1.0 : 0.0);   // (the two ways of one push, when it's as good)
        if (s > far) { far = s; bi = i; bj = j; }
    }
    r.end[0] = runs[bi].end; r.end[1] = runs[bj].end;
    // the way from end 0 through the rest to end 1
    for (auto it = runs[bi].trail.rbegin(); it != runs[bi].trail.rend(); ++it) r.path.push_back(*it);
    if (bj != bi) for (size_t k = 1; k < runs[bj].trail.size(); k++) r.path.push_back(runs[bj].trail[k]);
    for (size_t k = 1; k < r.path.size(); k++) r.travel += std::hypot(r.path[k].x - r.path[k - 1].x, r.path[k].y - r.path[k - 1].y);
    r.degrees = std::fabs(r.end[0].turned - r.end[1].turned);
    if (r.end[0].turned >= 360 || r.end[1].turned >= 360) r.degrees = 360;
    r.ok = true;
    r.ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
    return r;
}

std::string describe(const Range& r) {
    if (!r.ok) return r.why;
    auto opposite = [](const std::string& w) {
        return w == "forward" ? std::string("back") : w == "back" ? std::string("forward") : w == "up" ? std::string("down") : std::string("up");
    };
    const End *m0 = &r.end[0], *m1 = &r.end[1];
    if (m0->atRest && !m1->atRest) std::swap(m0, m1);   // (the end it goes to first)
    char t[600];
    std::string first;
    double rolled = std::max(r.end[0].rolled, r.end[1].rolled);
    if (rolled > 2 && r.kind == 0) first = "Turned open first (" + std::to_string((int)std::lround(rolled)) + " degrees about its length), it ";
    auto lead = [&](const char* verb) { return first.empty() ? std::string(verb) : first + char(std::tolower(verb[0])) + std::string(verb + 1); };
    if (r.kind == 1) {
        if (r.degrees >= 360) return "Turns all the way round on its pin: nothing stops it.";
        if (m1->atRest && m0->atRest) std::snprintf(t, sizeof t, "It can't turn: held by %s.", m0->stop.c_str());
        else if (m1->atRest)
            std::snprintf(t, sizeof t, "Turns %.0f degrees on its pin, its end going %s, stopped by %s. It rests against %s and can't turn the other way.",
                          std::fabs(m0->turned), m0->way.c_str(), m0->stop.c_str(), m1->stop.c_str());
        else std::snprintf(t, sizeof t, "Turns %.0f degrees on its pin: %.0f with its end going %s (stopped by %s) and %.0f going %s (stopped by %s).",
                           r.degrees, std::fabs(m0->turned), m0->way.c_str(), m0->stop.c_str(), std::fabs(m1->turned), m1->way.c_str(), m1->stop.c_str());
        return t;
    }
    if (r.kind == 2) {
        if (m0->stop.rfind("nothing", 0) == 0 || m1->stop.rfind("nothing", 0) == 0)
            return "Nothing holds it: no pin or track, and no part round it stops it moving off. It will fall away on the bench.";
        std::snprintf(t, sizeof t, "No pin or track holds it: only the parts round it. Pushed about, it moves %.1f mm, stopped by %s and by %s.",
                      r.travel, m0->stop.c_str(), m1->stop.c_str());
        return t;
    }
    if (m0->atRest && m1->atRest) std::snprintf(t, sizeof t, "%s can't slide: held by %s.", first.empty() ? "It" : (first + "still").c_str(), m0->stop.c_str());
    else if (m1->atRest)
        std::snprintf(t, sizeof t, "%s %.1f mm %s, stopped by %s. It rests against %s and can't go %s.", lead("Slides").c_str(), std::fabs(m0->along),
                      m0->way.c_str(), m0->stop.c_str(), m1->stop.c_str(), opposite(m0->way).c_str());
    else std::snprintf(t, sizeof t, "%s %.1f mm: %.1f %s (stopped by %s) and %.1f %s (stopped by %s) from where it rests.", lead("Slides").c_str(), r.travel,
                       std::fabs(m0->along), m0->way.c_str(), m0->stop.c_str(), std::fabs(m1->along), m1->way.c_str(), m1->stop.c_str());
    std::string out = t;
    double tip = std::max(std::fabs(r.end[0].turned), std::fabs(r.end[1].turned));
    if (tip > 3) out += " It tips as it goes.";
    return out;
}

}  // namespace motion
