// PolyGun - hand keys played (see AnimKey in design.hpp): the slots, and where the hands are at a moment. The keys are
// made by the game (core moves.hpp); the hands start in the aiming hold, pass smoothly through the keys (a curve through
// the points, not straight lines between them) and come back to the hold at the end.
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
std::string animSlotName(const Design& d, const std::string& slot) {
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
// (0.10.45) while a clip is being stripped (from the "strip" key until "clipout" or the end): it sits in its guides over
// the magazine, not in the hand. `left`: rounds still on it; `slide`: the next round's way off it (0..1)
bool clipSeatedAt(const Design& d, const Animation& a, double t, int* left, double* slide) {
    int from = -1;
    for (size_t i = 0; i < a.keys.size() && a.keys[i].t <= t; i++) {
        const std::string& e = a.keys[i].event;
        if (e == "strip") from = (int)i;
        else if (e == "clipout" || e == "clipin") from = -1;
    }
    if (from < 0 || t > animLength(a)) return false;
    int n = clipSizeOf(d), cap = 1 << 20;
    for (auto& b : d.bodies) if (b.magazine) { cap = b.magCap; break; }
    int m = std::min(n, cap);
    double t0 = a.keys[from].t, t1 = from + 1 < (int)a.keys.size() ? std::max(t0 + 0.02, a.keys[from + 1].t) : t0 + 0.35;
    double u = m * std::clamp((t - t0) / (t1 - t0), 0.0, 1.0);
    int gone = std::min(m, (int)std::floor(u + 1e-9));
    if (left) *left = n - gone;
    if (slide) *slide = gone >= m ? -1 : u - gone;
    return true;
}
// (0.10.38) a fresh magazine in the support hand: from the key where the hand reaches the pouch (after "dropmag") until
// "freshmag" pushes it home; `seat`: the hold it's pushed home with (where the magazine sits against that hand)
bool freshMagAt(const Animation& a, double t, HandHold* seat) {
    int drop = -1, fresh = -1;
    for (size_t i = 0; i < a.keys.size(); i++) {
        if (a.keys[i].event == "dropmag" && drop < 0) drop = (int)i;
        if (a.keys[i].event == "freshmag") { fresh = (int)i; break; }
    }
    if (fresh < 0) return false;
    double t0 = -1;
    for (int i = std::max(0, drop); i < fresh; i++) if (!a.keys[i].support.on) { t0 = a.keys[i].t; break; }
    if (t0 < 0 || t < t0 || t >= a.keys[fresh].t) return false;
    if (seat) *seat = a.keys[fresh].support;
    return true;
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
    // (0.10.41) the rest: what's held (the latest key so far), and eased from key to key (from nothing at the start,
    // back to nothing at the end): the ramrod's depth, the cylinder swung out, the eyes' point, a thumb's press
    {
        size_t n = a.keys.size(), i = 0;   // keys[i - 1] is the latest at or before t (0: none yet)
        while (i < n && a.keys[i].t <= t + 1e-9) i++;
        if (i > 0 && t <= a.keys.back().t + 1e-9) for (int k = 0; k < 2; k++) o.hold[k] = a.keys[i - 1].hold[k];
        const AnimKey* A0 = i > 0 ? &a.keys[i - 1] : nullptr;
        const AnimKey* A1 = i < n ? &a.keys[i] : nullptr;
        double t0 = A0 ? A0->t : 0, t1 = A1 ? A1->t : end;
        double u = smooth(std::clamp((t - t0) / std::max(1e-6, t1 - t0), 0.0, 1.0));
        auto mix = [&](double v0, double v1) { return v0 + (v1 - v0) * u; };
        o.cylOut = mix(A0 ? A0->cylOut : 0, A1 ? A1->cylOut : 0);
        double r0 = A0 ? A0->rod : -1, r1 = A1 ? A1->rod : -1;
        if (r0 >= 0 && r1 >= 0) { o.rod = mix(r0, r1); o.rodCh = A0->rodCh; }
        else if (r0 >= 0) { o.rod = r0; o.rodCh = A0->rodCh; }
        double w0 = A0 ? A0->look[3] : 0, w1 = A1 ? A1->look[3] : 0;
        o.look[3] = mix(w0, w1);
        for (int q = 0; q < 3; q++) {
            double p0 = A0 ? A0->look[q] : 0, p1 = A1 ? A1->look[q] : 0;
            o.look[q] = w0 > 0 && w1 > 0 ? mix(p0, p1) : w1 > 0 ? p1 : p0;
        }
        for (int k = 0; k < 2; k++) {
            double th = mix(A0 ? A0->thumb[k] : 0, A1 ? A1->thumb[k] : 0);
            if (std::fabs(th) < 0.05) continue;
            HandHold& h = k == 0 ? o.firing : o.support;
            if (!h.on) continue;
            if (!h.digitsSet) { digitsOf(h, k == 0 ? "firing" : "support", h.digits, &d); h.digitsSet = true; }
            h.digits[DIGIT_THUMB].bend[1] += th * 0.6; h.digits[DIGIT_THUMB].bend[2] += th * 0.8;
            clampDigit(DIGIT_THUMB, h.digits[DIGIT_THUMB]);
        }
    }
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
