// Gunsmith3D - recorded hand animations (see AnimKey in design.hpp): the slots, and where the hands are at a moment.
// The hands start in the aiming hold, pass smoothly through the keys (a curve through the points, not straight
// lines between them) and come back to the hold at the end.
#include <cstdlib>
#include <algorithm>
#include "design.hpp"
#include "hand.hpp"
#include <algorithm>
#include <cmath>

std::vector<std::string> animSlots(const Design& d) {
    std::vector<std::string> s = {"work_action", "inspect", "reload", "reload_empty", "clear_jam"};
    for (auto& b : d.bodies)
        if (b.ctrl != "none" && b.ctrl != "trigger" && b.key != "fire") s.push_back("control:" + b.id);
    return s;
}
std::string animBase(const std::string& slot) { size_t p = slot.find('~'); return p == std::string::npos ? slot : slot.substr(0, p); }
static int versionNo(const std::string& slot) { size_t p = slot.find('~'); return p == std::string::npos ? 1 : std::max(1, std::atoi(slot.c_str() + p + 1)); }
std::vector<std::string> animVersions(const Design& d, const std::string& slot) {
    std::string base = animBase(slot);
    std::vector<std::string> v = {base};
    for (auto& [k, a] : d.anims) if (k.size() > base.size() + 1 && k.compare(0, base.size() + 1, base + "~") == 0) v.push_back(k);
    std::sort(v.begin() + 1, v.end(), [](const std::string& a, const std::string& b) { return versionNo(a) < versionNo(b); });
    return v;
}
std::string newAnimVersion(const Design& d, const std::string& slot) {
    int n = 1;
    for (auto& v : animVersions(d, slot)) n = std::max(n, versionNo(v));
    return animBase(slot) + "~" + std::to_string(n + 1);
}
std::string animSlotName(const Design& d, const std::string& slotIn) {
    if (slotIn.find('~') != std::string::npos) return animSlotName(d, animBase(slotIn)) + " (" + std::to_string(versionNo(slotIn)) + ")";
    const std::string& slot = slotIn;
    if (slot == "work_action") return "Work the action";
    if (slot == "inspect") return "Inspect";
    if (slot == "reload") return "Reload";
    if (slot == "reload_empty") return "Reload (empty)";
    if (slot == "clear_jam") return "Clear a jam";
    if (slot.rfind("control:", 0) == 0) {
        int i = d.bodyIndex(slot.substr(8));
        return "Work: " + (i >= 0 ? d.bodies[i].name : std::string("a removed control"));
    }
    return slot;
}

bool gunMoved(const double g[6]) { for (int q = 0; q < 6; q++) if (std::fabs(g[q]) > 1e-9) return true; return false; }
static const double BACK = 0.4;   // seconds to return to the hold after the last key
int clipSizeOf(const Design& d) {
    for (auto& b : d.bodies) if (b.magazine && b.clip == "stripper") return std::max(1, b.clipSize);
    for (auto& b : d.bodies) if (b.magazine) return std::max(1, b.clipSize);
    return 5;
}
int clipAt(const Design& d, const Animation& a, double t) {
    int left = -1, cap = 1 << 20;
    for (auto& b : d.bodies) if (b.magazine) { cap = b.magCap; break; }
    for (size_t i = 0; i < a.keys.size() && a.keys[i].t <= t; i++) {
        const std::string& e = a.keys[i].event;
        if (e == "clipin") left = clipSizeOf(d);
        else if (e == "clipout") left = -1;
        else if (e == "strip") {
            if (left < 0) left = clipSizeOf(d);
            double t0 = a.keys[i].t, t1 = i + 1 < a.keys.size() ? std::max(t0 + 0.02, a.keys[i + 1].t) : t0 + 0.35;
            int n = std::min(left, cap);
            int gone = (int)std::floor(n * std::clamp((t - t0) / (t1 - t0), 0.0, 1.0) + 1e-9);
            left -= gone;
        }
    }
    return t > animLength(a) ? -1 : left;
}
double animLength(const Animation& a) { return a.keys.empty() ? 0 : a.keys.back().t + (gunMoved(a.keys.back().gun) ? 0.7 : BACK); }

namespace {
struct Pt { double t; const HandHold* h; };
double smooth(double u) { return u * u * (3 - 2 * u); }
// a curve through the points (Catmull-Rom with uneven spacing): it passes every key, without corners
double curve(double t, const std::vector<Pt>& P, size_t i, double (*get)(const HandHold&)) {
    auto at = [&](size_t k) { return get(*P[k].h); };
    double t0 = P[i].t, t1 = P[i + 1].t, h = std::max(1e-6, t1 - t0), u = std::clamp((t - t0) / h, 0.0, 1.0);
    double p0 = at(i), p1 = at(i + 1);
    double m0 = i > 0 ? (p1 - at(i - 1)) / std::max(1e-6, t1 - P[i - 1].t) * h : 0;
    double m1 = i + 2 < P.size() ? (at(i + 2) - p0) / std::max(1e-6, P[i + 2].t - t0) * h : 0;
    double u2 = u * u, u3 = u2 * u;
    return (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1;
}
HandHold handAt(const Design& d, const HandHold& base, const std::vector<AnimKey>& keys, bool firing, double t, double end, HandHold* from, HandHold* to, double* uOut) {
    // the points this hand passes: the hold, every key where the hand is on the gun, the hold again
    std::vector<HandHold> holds;
    std::vector<double> times;
    holds.push_back(base); times.push_back(0);
    for (auto& k : keys) { holds.push_back(firing ? k.firing : k.support); times.push_back(k.t); }
    holds.push_back(base); times.push_back(end);
    size_t i = 0;
    while (i + 2 < holds.size() && t >= times[i + 1]) i++;
    const HandHold &a = holds[i], &b = holds[i + 1];
    double ue = smooth(std::clamp((t - times[i]) / std::max(1e-6, times[i + 1] - times[i]), 0.0, 1.0));
    if (!a.on && !b.on && a.free && b.free) {   // placed off the gun at both keys: a curve through those places
        size_t lo = i, hi = i + 1;
        while (lo > 0 && !holds[lo - 1].on && holds[lo - 1].free) lo--;
        while (hi + 1 < holds.size() && !holds[hi + 1].on && holds[hi + 1].free) hi++;
        std::vector<Pt> P;
        for (size_t k = lo; k <= hi; k++) P.push_back({times[k], &holds[k]});
        size_t j = i - lo;
        HandHold out = ue < 0.5 ? a : b;
        out.pos[0] = curve(t, P, j, [](const HandHold& h) { return h.pos[0]; });
        out.pos[1] = curve(t, P, j, [](const HandHold& h) { return h.pos[1]; });
        out.pos[2] = curve(t, P, j, [](const HandHold& h) { return h.pos[2]; });
        out.elbow = a.elbow + (b.elbow - a.elbow) * ue;
        out.twist = a.twist + (b.twist - a.twist) * ue;
        return out;
    }
    if (!a.on || !b.on) {   // off the gun: it lets go or takes hold at the nearer key (the drawing moves it between)
        if (from) *from = a;
        if (to) *to = b;
        if (uOut) *uOut = ue;
        return t - times[i] < times[i + 1] - t ? a : b;
    }
    // the run of keys around this one where the hand stays on the gun: the curve goes through them
    size_t lo = i, hi = i + 1;
    while (lo > 0 && holds[lo - 1].on) lo--;
    while (hi + 1 < holds.size() && holds[hi + 1].on) hi++;
    std::vector<Pt> P;
    for (size_t k = lo; k <= hi; k++) P.push_back({times[k], &holds[k]});
    size_t j = i - lo;
    HandHold out = a;
    out.at.x = curve(t, P, j, [](const HandHold& h) { return h.at.x; });
    out.at.y = curve(t, P, j, [](const HandHold& h) { return h.at.y; });
    double u = smooth(std::clamp((t - times[i]) / std::max(1e-6, times[i + 1] - times[i]), 0.0, 1.0));
    out.angle = a.angle + std::remainder(b.angle - a.angle, 360.0) * u;
    out.elbow = a.elbow + (b.elbow - a.elbow) * u;
    out.twist = a.twist + (b.twist - a.twist) * u;
    out.dz = a.dz + (b.dz - a.dz) * u;
    if (a.digitsSet || b.digitsSet || a.cradle != b.cradle) {   // the fingers: from one key's to the next's
        DigitPose da[DIGIT_COUNT], db[DIGIT_COUNT];
        digitsOf(a, firing ? "firing" : "support", da, &d);
        digitsOf(b, firing ? "firing" : "support", db, &d);
        out.digitsSet = true;
        for (int d = 0; d < DIGIT_COUNT; d++) {
            for (int s = 0; s < 3; s++) out.digits[d].bend[s] = da[d].bend[s] + (db[d].bend[s] - da[d].bend[s]) * u;
            out.digits[d].spread = da[d].spread + (db[d].spread - da[d].spread) * u;
            out.digits[d].oppose = da[d].oppose + (db[d].oppose - da[d].oppose) * u;
        }
    }
    if (u > 0.5) { out.part = b.part; out.cradle = b.cradle; }
    return out;
}
}  // namespace

// While an animation is being edited: as it plays (animAt), except that past the last key the hands, their grips and
// the gun stay where that key left them, so the next key starts from there. (Played, they go back to the hold.)
AnimHands animEditAt(const Design& d, const Animation& a, double t) {
    if (a.keys.empty() || t <= a.keys.back().t) return animAt(d, a, t);
    AnimHands o = animAt(d, a, a.keys.back().t);
    o.uF = o.uS = -1;
    return o;
}
Animation defaultInspect(const Design& d) {
    // brought in and up, turned to show its right side, then rolled over to show the left, then back to the hold
    static const double K[][7] = {{0.45, -70, 70, -70, 8, -30, 0}, {1.3, -90, 80, -70, 6, -45, -15},
                                  {2.0, -90, 80, -60, 6, 25, 40}, {2.7, -80, 75, -60, 10, 30, 45}};
    Animation a;
    for (auto& k : K) {
        AnimKey key;
        key.t = k[0]; key.firing = d.pose.firing; key.support = d.pose.support;
        for (int q = 0; q < 6; q++) key.gun[q] = k[q + 1];
        a.keys.push_back(key);
    }
    return a;
}
AnimHands animAt(const Design& d, const Animation& a, double t) {
    AnimHands o;
    o.firing = d.pose.firing; o.support = d.pose.support;
    if (a.keys.empty()) return o;
    double end = animLength(a);
    t = std::clamp(t, 0.0, end);
    o.firing = handAt(d, d.pose.firing, a.keys, true, t, end, &o.fromF, &o.toF, &o.uF);
    o.support = handAt(d, d.pose.support, a.keys, false, t, end, &o.fromS, &o.toS, &o.uS);
    for (auto& k : a.keys) if (k.t <= t + 1e-9) { o.gripF = k.gripF; o.gripS = k.gripS; }   // the latest key so far says
    if (t > a.keys.back().t + 1e-9) o.gripF = o.gripS = false;                               // (going back to the hold: let go)
    // the turn of a gripped part (a bolt): eased from key to key while both keys turn it
    for (size_t i = 0; i < a.keys.size(); i++) {
        const AnimKey& k = a.keys[i];
        if (k.t > t + 1e-9) break;
        if (k.turn < 0) { o.turn = -1; continue; }
        o.turn = k.turn;
        if (i + 1 < a.keys.size() && a.keys[i + 1].turn >= 0 && a.keys[i + 1].t > t) {
            double u = smooth(std::clamp((t - k.t) / std::max(1e-6, a.keys[i + 1].t - k.t), 0.0, 1.0));
            o.turn = k.turn + (a.keys[i + 1].turn - k.turn) * u;
        }
    }
    if (!(o.gripF || o.gripS)) o.turn = -1;
    // the gun: from the hold, through every key (a curve, like the hands), back to the hold
    {
        std::vector<double> times{0};
        for (auto& k : a.keys) times.push_back(k.t);
        times.push_back(end);
        size_t i = 0;
        while (i + 2 < times.size() && t >= times[i + 1]) i++;
        static const double zero[6] = {0, 0, 0, 0, 0, 0};
        auto g = [&](size_t k) -> const double* { return k == 0 || k + 1 == times.size() ? zero : a.keys[k - 1].gun; };
        double t0 = times[i], t1 = times[i + 1], h = std::max(1e-6, t1 - t0), u = std::clamp((t - t0) / h, 0.0, 1.0);
        double u2 = u * u, u3 = u2 * u;
        for (int q = 0; q < 6; q++) {
            double p0 = g(i)[q], p1 = g(i + 1)[q];
            double m0 = i > 0 ? (p1 - g(i - 1)[q]) / std::max(1e-6, t1 - times[i - 1]) * h : 0;
            double m1 = i + 2 < times.size() ? (g(i + 2)[q] - p0) / std::max(1e-6, times[i + 2] - t0) * h : 0;
            o.gun[q] = (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1;
        }
    }
    return o;
}
