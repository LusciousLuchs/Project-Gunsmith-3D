// Enemy spawners: see spawn.hpp.
#include "spawn.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>

namespace spawn {
namespace {
uint64_t next(uint64_t& r) {   // xorshift64*
    if (!r) r = 0x9E3779B97F4A7C15ull;
    r ^= r >> 12; r ^= r << 25; r ^= r >> 27;
    return r * 2685821657736338717ull;
}
double unit(uint64_t& r) { return (next(r) >> 11) * (1.0 / 9007199254740992.0); }
int between(uint64_t& r, int a, int b) { return b <= a ? a : a + (int)(next(r) % (uint64_t)(b - a + 1)); }

Order send(const gmap::Entity& e, State& s, int n, int room, uint64_t& rng) {
    Order o;
    n = std::min(n, std::max(0, room));
    std::vector<const std::string*> names;
    if (!e.ref.empty()) names.push_back(&e.ref);
    for (auto& p : e.plan.pool) if (!p.empty()) names.push_back(&p);
    if (names.empty()) return o;
    for (int i = 0; i < n; i++) o.who.push_back(*names[names.size() == 1 ? 0 : next(rng) % names.size()]);
    s.sent += (int)o.who.size();
    return o;
}
int waveSize(const gmap::SpawnPlan& p, int wave) { return std::max(1, p.first + p.grow * wave); }   // (wave from 0)
}  // namespace

Order tick(const gmap::Entity& e, State& s, double t, int standing, int room, uint64_t& rng) {
    const gmap::SpawnPlan& p = e.plan;
    if (s.done) return {};
    if (p.wait) { if (!s.woken) return {}; t -= s.from; }   // (0.10.35) waiting for a trigger; then its times count from it
    if (p.mode == 0) {   // all at once: placed by the level at the start, unless it waits for a trigger
        if (!p.wait || t < p.start) return {};
        if (!s.started) { Order o = send(e, s, std::max(1, e.count), room, rng); if (!o.who.empty()) s.started = true; return o; }
        if (standing == 0) s.done = true;
        return {};
    }
    if (t < p.start) return {};
    if (p.mode == 1) {   // waves
        bool allSent = p.waves > 0 && s.wave >= p.waves;
        if (allSent) { if (standing == 0) s.done = true; return {}; }
        bool go = false;
        if (!s.started) go = true;
        else if (p.clear) {
            if (standing > 0) s.downAt = -1;
            else { if (s.downAt < 0) s.downAt = t; go = t - s.downAt >= p.gap; }
        } else go = t >= s.next;
        if (!go) return {};
        Order o = send(e, s, waveSize(p, s.wave), room, rng);
        if (o.who.empty()) return o;   // (no room on the map: it tries again next step)
        s.started = true; s.wave++; s.next = t + p.gap; s.downAt = -1;
        return o;
    }
    int left = p.total > 0 ? std::max(0, p.total - s.sent) : 1 << 30;
    if (p.mode == 2) {   // keep some standing
        if (p.total > 0 && left == 0) { if (standing == 0) s.done = true; return {}; }
        int missing = std::min(p.keep - standing, left);
        if (missing <= 0) { s.downAt = -1; return {}; }
        if (s.started) {   // a fallen one is replaced after the delay
            if (s.downAt < 0) s.downAt = t;
            if (t - s.downAt < p.delay) return {};
        }
        Order o = send(e, s, missing, room, rng);
        if (!o.who.empty()) { s.started = true; s.downAt = -1; }
        return o;
    }
    // at random
    if (p.total > 0 && left == 0) { if (standing == 0) s.done = true; return {}; }
    if (s.started && t < s.next) return {};
    Order o = send(e, s, std::min(between(rng, p.minN, p.maxN), left), room, rng);
    if (!o.who.empty() || !s.started) {
        s.started = true;
        s.next = t + p.minGap + (p.maxGap - p.minGap) * unit(rng);
    }
    return o;
}

void wake(State& s, double t) { if (!s.woken) { s.woken = true; s.from = t; } }
bool endless(const gmap::Entity& e) {
    const gmap::SpawnPlan& p = e.plan;
    return (p.mode == 1 && p.waves == 0) || ((p.mode == 2 || p.mode == 3) && p.total == 0);
}
bool sentAll(const gmap::Entity& e, const State& s) {
    const gmap::SpawnPlan& p = e.plan;
    if (s.done) return true;
    switch (p.mode) {
    case 0: return s.started || !p.wait;
    case 1: return p.waves > 0 && s.wave >= p.waves;
    default: return p.total > 0 && s.sent >= p.total;
    }
}
bool isSpawner(const gmap::Entity& e) { return e.type == "npc_spawn" && !e.ref.empty() && (e.plan.mode != 0 || e.plan.wait); }

int mostAtOnce(const gmap::Entity& e) {
    const gmap::SpawnPlan& p = e.plan;
    switch (p.mode) {
    case 1: {   // timed waves pile up; waves that wait for the last don't
        int big = waveSize(p, std::max(0, (p.waves > 0 ? p.waves : 10) - 1));
        if (!p.clear) { int sum = 0; for (int w = 0; w < (p.waves > 0 ? p.waves : 10); w++) sum += waveSize(p, w); return sum; }
        return big;
    }
    case 2: return p.total > 0 ? std::min(p.keep, p.total) : p.keep;
    case 3: return p.total > 0 ? p.total : std::max(p.maxN, (int)std::ceil(p.maxN * 30.0 / std::max(1.0, p.minGap)));
    default: return std::max(0, e.count);
    }
}

const char* modeName(int mode) {
    switch (mode) {
    case 1: return "In waves";
    case 2: return "Keep some coming";
    case 3: return "At random";
    default: return "All at the start";
    }
}

std::string status(const gmap::Entity& e, const State& s, double t, int standing) {
    const gmap::SpawnPlan& p = e.plan;
    char b[160];
    if (p.mode != 1) return "";
    if (p.wait) { if (!s.woken) return ""; t -= s.from; }
    if (s.done) return "All waves cleared";
    if (!s.started) { std::snprintf(b, sizeof b, "The first wave in %.0f s", std::max(0.0, std::ceil(p.start - t))); return b; }
    std::string of = p.waves > 0 ? " of " + std::to_string(p.waves) : "";
    bool allSent = p.waves > 0 && s.wave >= p.waves;
    if (standing > 0 || allSent) { std::snprintf(b, sizeof b, "Wave %d%s: %d left", s.wave, of.c_str(), standing); return b; }
    double in = p.clear ? (s.downAt < 0 ? p.gap : p.gap - (t - s.downAt)) : s.next - t;
    std::snprintf(b, sizeof b, "Wave %d%s cleared: the next in %.0f s", s.wave, of.c_str(), std::max(0.0, std::ceil(in)));
    return b;
}

}  // namespace spawn
