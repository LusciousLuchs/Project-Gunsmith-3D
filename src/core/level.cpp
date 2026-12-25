// Level logic: see level.hpp.
#include "level.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>

namespace level {
using gmap::V3;

bool hasExit(const gmap::Map& m) {
    for (auto& e : m.ents) if (e.type == "trigger" && e.trig.win) return true;
    return false;
}
bool goalsOn(const gmap::Map& m) { return m.goal.clear || m.goal.survive > 0 || hasExit(m); }

bool inTrigger(const gmap::Entity& e, V3 feet) {
    if (e.type != "trigger") return false;
    double a = e.yaw * 3.14159265358979 / 180;
    V3 f{std::cos(a), 0, std::sin(a)}, side{-f.z, 0, f.x}, d = feet - e.pos;
    double u = gmap::dot(d, f), v = gmap::dot(d, side);
    return std::fabs(u) <= e.trig.size.x / 2 && std::fabs(v) <= e.trig.size.z / 2 && d.y >= -0.3 && d.y <= e.trig.size.y;
}

int named(const gmap::Map& m, const std::string& type, const std::string& name) {
    if (name.empty()) return -1;
    for (int i = 0; i < (int)m.ents.size(); i++) if (m.ents[i].type == type && m.ents[i].label == name) return i;
    return -1;
}
std::vector<int> allNamed(const gmap::Map& m, const std::string& type, const std::string& name) {
    std::vector<int> out;
    if (name.empty()) return out;
    for (int i = 0; i < (int)m.ents.size(); i++) if (m.ents[i].type == type && m.ents[i].label == name) out.push_back(i);
    return out;
}
std::string freeName(const gmap::Map& m, const std::string& stem) {
    for (int n = 1;; n++) {
        std::string s = stem + " " + std::to_string(n);
        bool used = false;
        for (auto& e : m.ents) if (e.label == s) { used = true; break; }
        if (!used) return s;
    }
}

bool othersDone(const gmap::Map& m, const World& w) {
    if (m.goal.clear && (w.standing > 0 || w.moreToCome)) return false;
    if (m.goal.survive > 0 && w.t < m.goal.survive) return false;
    return true;
}

Action step(const gmap::Map& m, State& s, V3 feet, const World& w) {
    Action act;
    s.inside.resize(m.ents.size(), 0);
    s.fired.resize(m.ents.size(), 0);
    bool inExit = false;
    for (int i = 0; i < (int)m.ents.size(); i++) {
        const auto& e = m.ents[i];
        if (e.type != "trigger") continue;
        bool in = w.alive && inTrigger(e, feet);
        if (in && e.trig.win) inExit = true;
        bool entered = in && !s.inside[i];
        s.inside[i] = in;
        if (!entered || s.result != 0) continue;
        if (e.trig.win && !othersDone(m, w)) act.messages.push_back(m.goal.clear && (w.standing > 0 || w.moreToCome) ? "Not yet: clear the area first"
                                                                                                                 : "Not yet: stay alive a little longer");
        if (e.trig.once && s.fired[i]) continue;
        s.fired[i] = 1;
        for (auto& n : e.trig.start) for (int k : allNamed(m, "npc_spawn", n)) act.wake.push_back(k);
        for (auto& n : e.trig.open) for (int k : allNamed(m, "door", n)) act.open.push_back(k);
        for (auto& n : e.trig.shut) for (int k : allNamed(m, "door", n)) act.shut.push_back(k);
        if (!e.trig.message.empty()) act.messages.push_back(e.trig.message);
    }
    s.reached = inExit;
    return act;
}

void judge(const gmap::Map& m, State& s, const World& w) {
    if (s.result != 0 || !goalsOn(m) || !w.alive) return;
    bool exit = hasExit(m);
    if (othersDone(m, w) && (!exit || s.reached)) {
        s.result = 1; s.endT = w.t;
        s.why = exit ? "You got out" : m.goal.clear ? "Area clear" : "You stayed alive";
        return;
    }
    if (m.goal.limit > 0 && w.t >= m.goal.limit) { s.result = -1; s.endT = m.goal.limit; s.why = "Out of time"; }
}

std::string clockText(double sec) {
    int t = (int)std::ceil(std::max(0.0, sec));
    char b[24];
    if (t >= 3600) std::snprintf(b, sizeof b, "%d:%02d:%02d", t / 3600, t / 60 % 60, t % 60);
    else std::snprintf(b, sizeof b, "%d:%02d", t / 60, t % 60);
    return b;
}

std::vector<std::string> goalLines(const gmap::Map& m, const State& s, const World& w) {
    std::vector<std::string> out;
    if (!goalsOn(m)) return out;
    char b[160];
    double t = s.result != 0 ? s.endT : w.t;
    if (m.goal.clear) {
        if (w.standing == 0 && !w.moreToCome) out.push_back("Done: area clear");
        else if (w.endless) { std::snprintf(b, sizeof b, "Clear the area: %d up, and they keep coming", w.standing); out.push_back(b); }
        else if (w.moreToCome && w.standing == 0) out.push_back("Clear the area: more to come");
        else if (w.moreToCome) { std::snprintf(b, sizeof b, "Clear the area: %d up, more to come", w.standing); out.push_back(b); }
        else { std::snprintf(b, sizeof b, "Clear the area: %d left", w.standing); out.push_back(b); }
    }
    if (m.goal.survive > 0) {
        if (t >= m.goal.survive) out.push_back("Done: you stayed alive");
        else out.push_back("Stay alive: " + clockText(m.goal.survive - t) + " to go");
    }
    if (hasExit(m)) out.push_back(s.result == 1 ? "Done: you got out" : othersDone(m, w) ? "Get to the way out" : "Then get to the way out");
    if (m.goal.limit > 0) out.push_back("Time left " + clockText(m.goal.limit - t));
    return out;
}

Score score(const gmap::Map& m, const State& s, const Stats& st, double health) {
    Score r;
    if (s.result != 1) return r;
    r.kills = st.kills * 100;
    r.acc = st.shots > 0 ? std::min(1.0, (double)st.hits / st.shots) : 0;
    r.accuracy = (int)std::lround(500 * r.acc);
    r.health = (int)std::lround(std::clamp(health, 0.0, 100.0) * 3);
    r.time = m.goal.limit > 0 ? (int)std::lround(std::max(0.0, m.goal.limit - s.endT) * 5) : 0;
    r.total = r.kills + r.accuracy + r.health + r.time;
    return r;
}

}  // namespace level
