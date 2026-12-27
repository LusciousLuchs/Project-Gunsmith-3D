// Gunsmith3D - the hand skeleton (see hand.hpp). Proportions of an adult hand, roughly.
#include "hand.hpp"
#include "solver.hpp"
#include <cmath>
#include <algorithm>
#include <cstdint>
#include <cstring>
#include <cstdio>
#include <cstdlib>

namespace {
constexpr double PI_ = 3.14159265358979323846, D2R_ = PI_ / 180;
HV add(HV a, HV b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
HV mul(HV a, double s) { return {a.x * s, a.y * s, a.z * s}; }
double dot(HV a, HV b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
HV cross(HV a, HV b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
HV norm(HV a) { double l = std::sqrt(dot(a, a)); return l > 1e-12 ? mul(a, 1 / l) : HV{1, 0, 0}; }
HV rotate(HV v, HV k, double ang) {  // about unit axis k (Rodrigues)
    double c = std::cos(ang), s = std::sin(ang);
    return add(add(mul(v, c), mul(cross(k, v), s)), mul(k, dot(k, v) * (1 - c)));
}
// knuckle (or thumb base) position, natural splay (deg), segment lengths and thickness, per digit
struct DigitShape { HV base; double splay; double len[3]; double r; };
const DigitShape SHAPE[DIGIT_COUNT] = {
    // thumb: its first bone (the metacarpal) starts down by the wrist, beside the index finger's, and lies in the
    // ball of the thumb; only its two phalanges stand free. Lengths from a real hand: 43, 30, 22 (+ the pad)
    {{-35, 8, -21}, 0, {43, 30, 22}, 10.5},
    {{40, 0, -27}, -4, {44, 25, 21}, 9},
    {{43, 0, -8}, 0, {49, 29, 23}, 9.5},
    {{40, 0, 11}, 4, {46, 28, 22}, 9},
    {{34, 0, 28}, 9, {36, 21, 19}, 8},
};
const char* NAMES[DIGIT_COUNT] = {"thumb", "index", "middle", "ring", "pinky"};
const char* PRESET_IDS[] = {"grip", "trigger", "offtrigger", "open", "fist"};
}  // namespace

const char* digitName(int d) {
    static const char* n[DIGIT_COUNT] = {"Thumb", "Index", "Middle", "Ring", "Little"};
    return d >= 0 && d < DIGIT_COUNT ? n[d] : "?";
}
const char* handPresets() { return "Wrapped round\0Finger on the trigger\0Finger off the trigger\0Open\0Fist\0"; }
const char* handPresetId(int i) { return PRESET_IDS[i < 0 ? 0 : i > 4 ? 4 : i]; }
HV handWrist() { return {-48, 0, 0}; }

void applyHandPreset(HandHold& h, const std::string& which, const std::string& preset) {
    auto set = [&](int d, double a, double b, double c, double s) { h.digits[d].bend[0] = a; h.digits[d].bend[1] = b; h.digits[d].bend[2] = c; h.digits[d].spread = s; };
    double wrap[3] = {72, 80, 42};
    if (preset == "open") wrap[0] = 4, wrap[1] = 6, wrap[2] = 4;
    if (preset == "fist") wrap[0] = 92, wrap[1] = 100, wrap[2] = 65;
    for (int d = DIGIT_INDEX; d <= DIGIT_PINKY; d++) set(d, wrap[0], wrap[1], wrap[2], 0);
    if (preset == "trigger") set(DIGIT_INDEX, 48, 52, 24, 0);          // its pad on a trigger in front of the grip
    if (preset == "offtrigger") set(DIGIT_INDEX, 8, 6, 2, -2);         // straight along the frame
    if (preset == "open") set(DIGIT_THUMB, 0, 5, 5, 35);
    else if (preset == "fist") set(DIGIT_THUMB, 30, 45, 40, 0);
    else set(DIGIT_THUMB, 25, 20, 15, 0);
    (void)which;
    h.digitsSet = true;
}
void digitsOf(const HandHold& h, const std::string& which, DigitPose out[DIGIT_COUNT], const Design* dz, bool triggerOn, const HandHold* other) {
    if (h.digitsSet) { for (int d = 0; d < DIGIT_COUNT; d++) out[d] = h.digits[d]; return; }
    if (dz && h.on && h.cradle) { cradleDigits(*dz, h, which == "firing" ? 1 : -1, out); return; }
    if (dz && h.on) {   // (0.10.29) round whatever it holds, the index finger on the trigger
        bool firing = which == "firing";
        if (!other && !firing && dz->pose.firing.on) other = &dz->pose.firing;   // (both on one grip: over the firing fingers)
        gripDigits(*dz, h, firing ? 1 : -1, out, triggerOn, firing ? nullptr : other);
        return;
    }
    HandHold t = h;
    applyHandPreset(t, which, which == "firing" ? "trigger" : "grip");
    for (int d = 0; d < DIGIT_COUNT; d++) out[d] = t.digits[d];
}

std::vector<HandBone> handBones(const DigitPose digits[DIGIT_COUNT]) {
    std::vector<HandBone> out;
    const HV Y{0, 1, 0}, W = handWrist();
    for (int d = DIGIT_INDEX; d <= DIGIT_PINKY; d++) {  // the palm: wrist to each knuckle
        HandBone p; p.name = std::string("palm_") + NAMES[d]; p.a = {W.x, W.y, SHAPE[d].base.z * 0.55}; p.b = SHAPE[d].base; p.up = {0, -1, 0}; p.radius = 11;
        out.push_back(p);
    }
    for (int d = 0; d < DIGIT_COUNT; d++) {
        const DigitShape& S = SHAPE[d];
        const DigitPose& P = digits[d];
        HV dir, k;
        HV up = {0, -1, 0}, at = S.base;
        if (d == DIGIT_THUMB) {
            // at rest it leaves the palm about 30 degrees out from the index finger and tipped toward the palm side;
            // it is turned on its own axis, so its nail faces sideways and it curls across the palm toward the
            // little finger, not straight down like a finger
            dir = norm({0.84, 0.26, -0.48});
            HV curl = {0, 0.45, 0.89};
            curl = norm(add(curl, mul(dir, -dot(curl, dir))));
            HV away = {0, -0.25, -0.97};   // spread: out from the index finger, the way a hand opens into an L
            away = norm(add(away, mul(dir, -dot(away, dir))));
            HV ka = norm(cross(dir, away));
            dir = rotate(dir, ka, P.spread * D2R_);
            curl = rotate(curl, ka, P.spread * D2R_);
            // opposition: the whole thumb swings round the palm's long axis, from beside the index finger to in front
            // of the palm, turning as it goes so its pad comes to face the fingers' pads
            dir = rotate(dir, {1, 0, 0}, P.oppose * D2R_);
            curl = rotate(curl, {1, 0, 0}, P.oppose * D2R_);
            k = norm(cross(dir, curl));
            up = mul(curl, -1);
        } else {
            dir = rotate({1, 0, 0}, Y, -(S.splay + P.spread) * D2R_);   // + spread swings toward the little finger
            k = norm(cross(dir, Y));
        }
        for (int s = 0; s < 3; s++) {
            dir = rotate(dir, k, P.bend[s] * D2R_);
            up = rotate(up, k, P.bend[s] * D2R_);
            HandBone b;
            b.name = std::string(NAMES[d]) + "_0" + std::to_string(s + 1);
            b.digit = d; b.seg = s;
            b.a = at; b.b = add(at, mul(dir, S.len[s])); b.up = up;
            b.radius = d == DIGIT_THUMB ? (s == 0 ? 14 : s == 1 ? 10.5 : 9.5) : S.r * (1 - 0.1 * s);   // the thumb's first bone: the ball of the thumb
            out.push_back(b);
            at = b.b;
        }
    }
    return out;
}

void digitLimits(int digit, double lo[5], double hi[5]) {
    if (digit == DIGIT_THUMB) {   // spread, root, knuckle, tip, across the palm
        const double l[5] = {-30, -30, -25, -35, -10}, h[5] = {80, 65, 80, 90, 110};   // (a little past a real hand's: more room to pose)
        for (int i = 0; i < 5; i++) lo[i] = l[i], hi[i] = h[i];
    } else {
        const double l[5] = {-30, -35, -5, -20, 0}, h[5] = {30, 100, 115, 95, 0};
        for (int i = 0; i < 5; i++) lo[i] = l[i], hi[i] = h[i];
    }
}
namespace {
double* param(DigitPose& p, int i) { return i == 0 ? &p.spread : i == 4 ? &p.oppose : &p.bend[i - 1]; }
}
void clampDigit(int digit, DigitPose& p) {
    double lo[5], hi[5];
    digitLimits(digit, lo, hi);
    for (int i = 0; i < 5; i++) { double* v = param(p, i); *v = std::fmin(hi[i], std::fmax(lo[i], *v)); }
}
HV digitTip(const DigitPose digits[DIGIT_COUNT], int digit) {
    for (auto& b : handBones(digits)) if (b.digit == digit && b.seg == 2) return b.b;
    return {};
}
HV digitJoint(const DigitPose digits[DIGIT_COUNT], int digit, int seg) {
    for (auto& b : handBones(digits)) if (b.digit == digit && b.seg == seg) return b.b;
    return {};
}
double reachDigit(DigitPose digits[DIGIT_COUNT], int digit, HV target, int iterations) { return reachJoint(digits, digit, 2, target, iterations); }
double reachJoint(DigitPose digits[DIGIT_COUNT], int digit, int seg, HV target, int iterations) {
    if (digit < 0 || digit >= DIGIT_COUNT) return 0;
    seg = std::max(0, std::min(2, seg));
    double lo[5], hi[5];
    digitLimits(digit, lo, hi);
    int np = digit == DIGIT_THUMB ? 5 : 4;
    bool use[5] = {true, true, seg >= 1, seg >= 2, digit == DIGIT_THUMB};   // (only the joints before this one move it)
    DigitPose& P = digits[digit];
    // how readily each joint moves: the base joints carry most of a reach, the tip joint follows
    const double weight[5] = {0.7, 1.0, 0.9, 0.6, 1.6};
    auto err = [&]() { HV t = digitJoint(digits, digit, seg); return HV{target.x - t.x, target.y - t.y, target.z - t.z}; };
    HV e = err();
    for (int it = 0; it < iterations; it++) {
        double left = std::sqrt(dot(e, e));
        if (left < 0.2) break;
        double J[3][5] = {};
        for (int i = 0; i < np; i++) {   // how the tip moves for a small turn of each joint (mm per degree)
            if (!use[i]) continue;
            double* v = param(P, i), keep = *v, h = *v + 0.5 > hi[i] ? -0.5 : 0.5;
            HV t0 = digitJoint(digits, digit, seg);
            *v = keep + h;
            HV t1 = digitJoint(digits, digit, seg);
            *v = keep;
            J[0][i] = (t1.x - t0.x) / h * weight[i]; J[1][i] = (t1.y - t0.y) / h * weight[i]; J[2][i] = (t1.z - t0.z) / h * weight[i];
        }
        // damped least squares: step = W J^T (J J^T + l^2 I)^-1 e
        double A[3][3], lam2 = 0.25;
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++) { A[r][c] = r == c ? lam2 : 0; for (int i = 0; i < np; i++) A[r][c] += J[r][i] * J[c][i]; }
        double det = A[0][0] * (A[1][1] * A[2][2] - A[1][2] * A[2][1]) - A[0][1] * (A[1][0] * A[2][2] - A[1][2] * A[2][0]) +
                     A[0][2] * (A[1][0] * A[2][1] - A[1][1] * A[2][0]);
        if (std::fabs(det) < 1e-12) break;
        double I[3][3] = {
            {(A[1][1] * A[2][2] - A[1][2] * A[2][1]) / det, (A[0][2] * A[2][1] - A[0][1] * A[2][2]) / det, (A[0][1] * A[1][2] - A[0][2] * A[1][1]) / det},
            {(A[1][2] * A[2][0] - A[1][0] * A[2][2]) / det, (A[0][0] * A[2][2] - A[0][2] * A[2][0]) / det, (A[0][2] * A[1][0] - A[0][0] * A[1][2]) / det},
            {(A[1][0] * A[2][1] - A[1][1] * A[2][0]) / det, (A[0][1] * A[2][0] - A[0][0] * A[2][1]) / det, (A[0][0] * A[1][1] - A[0][1] * A[1][0]) / det}};
        double y[3] = {I[0][0] * e.x + I[0][1] * e.y + I[0][2] * e.z, I[1][0] * e.x + I[1][1] * e.y + I[1][2] * e.z, I[2][0] * e.x + I[2][1] * e.y + I[2][2] * e.z};
        DigitPose before = P;
        double steps[5] = {};
        for (int i = 0; i < np; i++)
            steps[i] = std::fmax(-10.0, std::fmin(10.0, (J[0][i] * y[0] + J[1][i] * y[1] + J[2][i] * y[2]) * weight[i]));
        bool better = false;
        for (double scale = 1; scale > 0.06 && !better; scale *= 0.5) {   // a shorter step if the full one overshoots
            P = before;
            for (int i = 0; i < np; i++) { double* v = param(P, i); *v = std::fmin(hi[i], std::fmax(lo[i], *v + steps[i] * scale)); }
            HV e2 = err();
            if (dot(e2, e2) < dot(e, e)) { e = e2; better = true; }
        }
        if (!better) { P = before; break; }   // no better: stop where it was nearest
    }
    return std::sqrt(dot(e, e));
}

// ---------------------------------------------------------------- the hand on the gun
V2 wristOff(double angleDeg) {
    double a = angleDeg * 3.14159265358979 / 180;
    V2 n1{-std::sin(a), std::cos(a)}, n2{std::sin(a), -std::cos(a)};
    // the wrist behind the grip, toward the shooter: back first, then down (0.10.29: "down first, then back" put the
    // wrist under a raked grip past 117 degrees, a rifle's wrist among them, so the hand came at it from below,
    // fingers up over the top and the index finger at the back)
    auto score = [](V2 n) { return -n.x + 0.5 * n.y; };
    return score(n1) >= score(n2) ? n1 : n2;
}
void gunSpan(const Design& d, V2 at, const std::string& part, double& zc, double& half) {
    double z0 = 1e9, z1 = -1e9;
    for (auto& b : d.bodies)
        if (!b.magazine && sim::inPoly(at.x, at.y, b.pts)) { z0 = std::min(z0, b.z - b.thick / 2); z1 = std::max(z1, b.z + b.thick / 2); }
    if (z0 > z1) {
        int i = d.bodyIndex(part);
        double t = i >= 0 ? d.bodies[i].thick : 20, z = i >= 0 ? d.bodies[i].z : 0;
        z0 = z - t / 2; z1 = z + t / 2;
    }
    zc = (z0 + z1) / 2; half = (z1 - z0) / 2;
}
void elbowPole(const HandHold& h, int side, double out[3], bool shouldered, int stance) {
    bool cradled = h.on && h.cradle;
    out[0] = cradled ? -0.25 : -0.3;
    out[1] = -1;
    out[2] = side * (cradled ? 0.25 : 0.7);
    if (shouldered && side > 0 && h.on && !cradled) { out[0] = -0.25; out[1] = -0.4; out[2] = 1; }   // (the firing elbow out, about level with the shoulder)
    // (0.10.30) down low the elbows come down onto something: kneeling, the support elbow onto its knee ahead; sitting,
    // both inside the knees; prone, both on the ground under the shoulders
    if (stance == 1 && side < 0) { out[0] = 0.25; out[1] = -1; out[2] = side * 0.1; }
    else if (stance == 2) { out[0] = 0.15; out[1] = -1; out[2] = side * (side > 0 ? 0.35 : 0.15); }
    else if (stance == 3) { out[0] = 0.1; out[1] = -1; out[2] = side * (side > 0 ? 0.5 : 0.2); }
}
HandFrame handFrame(const Design& d, const HandHold& h, int side) {
    HandFrame f;
    if (!h.on) return f;
    double zc, half;
    gunSpan(d, h.at, h.part, zc, half);
    double an = h.angle * 3.14159265358979 / 180;
    V2 g{std::cos(an), std::sin(an)}, n = wristOff(h.angle);
    // the index finger's end of the grip line: the one that makes the firing hand a right hand and the support hand a
    // left hand, whichever way the line runs (0.10.27: it was "the higher end, or the one toward the muzzle", which on
    // a fore-end built the support hand as a mirror image, a right hand with its thumb toward the muzzle)
    V2 toPinky{n.y, -n.x};
    f.on = true;
    f.o = {h.at.x + n.x * 12, h.at.y + n.y * 12, zc + side * (half + 12 + h.dz)};   // (dz: lifted off the gun's side)
    f.X = {-n.x, -n.y, 0}; f.Y = {0, 0, (double)-side}; f.Z = {toPinky.x, toPinky.y, 0};
    if (h.cradle) {   // (0.10.27, the owner's: "this is NOT how you hold a rifle") the part rests in the palm: the hand
                      // under it, palm up, the fingers across its bottom and up the far side, the thumb along the near side
        auto solid = [&](double x, double y) {
            for (auto& b : d.bodies) if (!b.magazine && sim::inPoly(x, y, b.pts)) return true;
            return false;
        };
        // the part's underside below the hand's point (n points down, away from the part's top)
        double sx = h.at.x, sy = h.at.y;
        if (!solid(sx, sy))   // (the point below the part: find it above)
            for (int k = 0; k < 160 && !solid(sx, sy); k++) { sx -= n.x; sy -= n.y; }
        if (solid(sx, sy))
            for (int k = 0; k < 400 && solid(sx + n.x * 0.5, sy + n.y * 0.5); k++) { sx += n.x * 0.5; sy += n.y * 0.5; }
        else { sx = h.at.x; sy = h.at.y; }
        double cz, ch;
        gunSpan(d, {sx - n.x, sy - n.y}, h.part, cz, ch);   // how wide it is just above its underside
        // The part rests on the palm (as a fore-end does: across the palm toward the fingers, the fingers going on under
        // it and up the far side, the thumb along the near side); the fingers point a little ahead. (`tip` would turn the
        // palm up toward the far side; measured, any tip left the knuckles hanging below the part.)
        const double D = 3.14159265358979 / 180, tip = 0 * D, lean = 12 * D;
        double far = -side;   // the far side, across the gun (z)
        // in the part's cross-section: across (z, toward the far side) and up (-n, in the side view)
        auto sect = [&](double ac, double upv) { return HV{-n.x * upv, -n.y * upv, far * ac}; };
        HV Y = sect(std::sin(tip), std::cos(tip));                    // out of the palm: up and in
        HV X0 = sect(std::cos(tip), -std::sin(tip));                  // the fingers, flat: across and a little down
        HV X{X0.x * std::cos(lean) + g.x * std::sin(lean), X0.y * std::cos(lean) + g.y * std::sin(lean), X0.z * std::cos(lean)};
        HV Z{X.y * Y.z - X.z * Y.y, X.z * Y.x - X.x * Y.z, X.x * Y.y - X.y * Y.x};
        Z = {Z.x * side, Z.y * side, Z.z * side};   // (the same left or right hand as on any other grip)
        // the near lower edge rests on the palm's skin (12 mm out), so far along it that the knuckles come a finger's
        // half-width past the far lower edge (so the fingers rise against that side): a slim part lies on the top of
        // the palm by the fingers, a wide one across the whole palm
        HV edge{sx, sy, cz - far * ch};
        double along = std::clamp(40 - (2 * ch + 8) / (std::cos(tip) * std::cos(lean)), -25.0, 25.0), skin = 12 + h.dz;
        f.o = {edge.x - X.x * along - Y.x * skin, edge.y - X.y * along - Y.y * skin, edge.z - X.z * along - Y.z * skin};
        f.X = X; f.Y = Y; f.Z = Z;
    } else if (h.under) {   // snug: the hand slid down the part's side until its knuckles are at the top edge, so the fingers
                     // wrap over the top instead of standing up past it (into the line of sight, over a slim fore-end)
        double yt = h.at.y;   // the part's top above the hand (design y runs down)
        for (int k = 0; k < 200; k++) {
            bool in = false;
            for (auto& b : d.bodies) if (!b.magazine && sim::inPoly(h.at.x, yt - 1, b.pts)) { in = true; break; }
            if (!in) break;
            yt -= 1;
        }
        double along = (yt - f.o.y) / (-n.y != 0 ? -n.y : 1) - 40;   // (how far the middle moves along X to get there)
        if (-n.y < -0.5 && along < 0) { f.o.x += -n.x * along; f.o.y += -n.y * along; }
    }
    if (h.twist != 0) {   // rolled about the grip line (Z)
        double c = std::cos(h.twist * 3.14159265358979 / 180), s = std::sin(h.twist * 3.14159265358979 / 180);
        HV X = f.X, Y = f.Y;
        f.X = {X.x * c + Y.x * s, X.y * c + Y.y * s, X.z * c + Y.z * s};
        f.Y = {-X.x * s + Y.x * c, -X.y * s + Y.y * c, -X.z * s + Y.z * c};
    }
    return f;
}

// ---------------------------------------------------------------- a hand closing round what it holds
namespace {
double segDist(HV p, HV a, HV b) {
    HV e{b.x - a.x, b.y - a.y, b.z - a.z}, q{p.x - a.x, p.y - a.y, p.z - a.z};
    double l2 = dot(e, e), u = l2 > 1e-12 ? std::clamp(dot(q, e) / l2, 0.0, 1.0) : 0;
    HV c{q.x - e.x * u, q.y - e.y * u, q.z - e.z * u};
    return std::sqrt(dot(c, c));
}
// A hand at its frame on the gun, for fitting its fingers: hand-space points tested against the gun's parts (each
// part's side-view outline through its thickness) and against the other hand's bones (two hands on one grip).
struct Fit {
    const Design& d;
    HandFrame f;
    struct Cap { HV a, b; double r; };
    std::vector<Cap> other;   // (gun mm)
    Fit(const Design& d_, const HandFrame& f_) : d(d_), f(f_) {}
    HV gun(HV p) const { return handToGun(f, p); }
    HV hand(HV g) const { HV q{g.x - f.o.x, g.y - f.o.y, g.z - f.o.z}; return {dot(q, f.X), dot(q, f.Y), dot(q, f.Z)}; }
    bool solid(double x, double y) const {   // (magazines too: a hand doesn't go through one, and a thumb can lie along it)
        for (auto& b : d.bodies) if (b.pts.size() >= 3 && sim::inPoly(x, y, b.pts)) return true;
        return false;
    }
    // is a ball of radius r at this gun point into a part (its outline, through its thickness)?
    bool intoGun(HV g, double r, int skip = -1) const {
        double z0 = 1e9, z1 = -1e9;   // the gun's span across, over this point in the side view: a hand doesn't get between its parts
        for (size_t i = 0; i < d.bodies.size(); i++) {
            auto& b = d.bodies[i];
            if ((int)i == skip || b.pts.size() < 3) continue;
            bool in = sim::inPoly(g.x, g.y, b.pts);
            if (in) { z0 = std::min(z0, b.z - b.thick / 2); z1 = std::max(z1, b.z + b.thick / 2); }
            double outZ = std::max(0.0, std::fabs(g.z - b.z) - b.thick / 2);   // (how far off its near or far face)
            if (outZ >= r) continue;
            double out = 0;   // how far outside its outline, in the side view
            if (!in) {
                out = 1e9;
                for (size_t k = 0, m = b.pts.size(); k < m; k++) {
                    V2 a = b.pts[k], c = b.pts[(k + 1) % m];
                    double ex = c.x - a.x, ey = c.y - a.y, l2 = ex * ex + ey * ey;
                    double u = l2 > 1e-12 ? std::clamp(((g.x - a.x) * ex + (g.y - a.y) * ey) / l2, 0.0, 1.0) : 0;
                    out = std::min(out, std::hypot(g.x - a.x - ex * u, g.y - a.y - ey * u));
                }
            }
            if (out * out + outZ * outZ < r * r) return true;
        }
        return z0 <= z1 && std::max({0.0, z0 - g.z, g.z - z1}) < r;
    }
    bool into(HV p, double r, int skip = -1) const {
        HV g = gun(p);
        if (intoGun(g, r, skip)) return true;
        for (auto& c : other) if (segDist(g, c.a, c.b) < r + c.r) return true;
        return false;
    }
    HV thumbTip{0, 0, 0};   // (the other hand's thumb tip, gun mm)
    bool otherThumb = false;
    void addHand(const HandFrame& of, const DigitPose dg[DIGIT_COUNT]) {
        if (!of.on) return;
        for (auto& b : handBones(dg)) {
            other.push_back({handToGun(of, b.a), handToGun(of, b.b), std::min(b.radius, 10.0) * 0.8});
            if (b.digit == DIGIT_THUMB && b.seg == 2) { thumbTip = other.back().b; otherThumb = true; }
        }
    }
    bool boneHits(const HandBone& b, int skip = -1) const {
        double r = std::min(b.radius, 10.0) * 0.75;
        for (double s : {0.34, 0.67, 1.0}) {
            HV q{b.a.x + (b.b.x - b.a.x) * s, b.a.y + (b.b.y - b.a.y) * s, b.a.z + (b.b.z - b.a.z) * s};
            if (into(q, r, skip)) return true;
        }
        return false;
    }
    // A digit closes as a hand does round a thing: the joint nearest the palm bends until its bone meets something,
    // then the next joint, then the last. `stop` can end a joint's bending early (the bone, its joint).
    template <class Stop> void close(DigitPose out[DIGIT_COUNT], int dg, const double M[3], Stop stop) const {
        DigitPose& p = out[dg];
        for (int s = 0; s < 3; s++) p.bend[s] = 0;
        double lo[5], hi[5];
        digitLimits(dg, lo, hi);
        for (int s = 0; s < 3; s++) {
            double a = 0;
            for (; a <= std::min(M[s], hi[s + 1]) + 1e-9; a += 3) {
                p.bend[s] = a;
                bool hit = false;
                for (auto& b : handBones(out)) {
                    if (b.digit != dg) continue;
                    if (stop(b, s)) { hit = true; break; }
                    if (b.seg == s && boneHits(b)) { hit = true; break; }
                }
                if (hit) break;
            }
            p.bend[s] = std::max(0.0, a - 3);
        }
    }
};
uint64_t holdKey(const Design& d, const HandHold& h, int side, double extra) {
    uint64_t key = 1469598103934665603ull;
    auto mix = [&](double v) { int64_t q = (int64_t)std::llround(v * 64); key = (key ^ (uint64_t)q) * 1099511628211ull; };
    mix(h.at.x); mix(h.at.y); mix(h.angle); mix(h.twist); mix(h.dz); mix(side); mix(h.cradle); mix(h.under); mix(extra);
    for (char c : h.part) mix(c);
    for (auto& b : d.bodies) {   // (every part's shape near it: the hand meets whatever is there, not only its own part)
        if (b.magazine) continue;
        if (std::fabs(b.pts.empty() ? 0 : b.pts[0].x - h.at.x) > 400) { mix(b.pts.size()); continue; }
        mix(b.z); mix(b.thick); mix(b.pts.size());
        for (auto& p : b.pts) { mix(p.x); mix(p.y); }
        mix(b.key.size() + 7 * b.ctrl.size() + 31 * b.fcg);
    }
    return key;
}
struct DigitCache {
    struct Entry { uint64_t key; DigitPose dg[DIGIT_COUNT]; };
    std::vector<Entry> v;
    bool get(uint64_t key, DigitPose out[DIGIT_COUNT]) {
        for (auto& e : v) if (e.key == key) { for (int k = 0; k < DIGIT_COUNT; k++) out[k] = e.dg[k]; return true; }
        return false;
    }
    void put(uint64_t key, const DigitPose dg[DIGIT_COUNT]) {
        if (v.size() >= 32) v.erase(v.begin());
        Entry e; e.key = key;
        for (int k = 0; k < DIGIT_COUNT; k++) e.dg[k] = dg[k];
        v.push_back(e);
    }
};
}  // namespace

int triggerPart(const Design& d) {
    for (size_t i = 0; i < d.bodies.size(); i++) {
        auto& b = d.bodies[i];
        if (!b.magazine && b.pts.size() >= 3 && (b.key == "fire" || b.ctrl == "trigger")) return (int)i;
    }
    for (size_t i = 0; i < d.bodies.size(); i++) {   // (a fire control group part shaped like a trigger, not a whole frame)
        auto& b = d.bodies[i];
        if (!b.fcg || b.magazine || b.pts.size() < 3) continue;
        double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
        for (auto& p : b.pts) { x0 = std::min(x0, p.x); x1 = std::max(x1, p.x); y0 = std::min(y0, p.y); y1 = std::max(y1, p.y); }
        if (x1 - x0 < 40 && y1 - y0 < 70) return (int)i;
    }
    return -1;
}
bool triggerSpot(const Design& d, double& x, double& y, double& z, double* top) {
    int i = triggerPart(d);
    if (i < 0) return false;
    const auto& P = d.bodies[i].pts;
    double y0 = 1e9, y1 = -1e9;
    for (auto& p : P) { y0 = std::min(y0, p.y); y1 = std::max(y1, p.y); }
    // the blade: the lowest part of its outline (a trigger can carry a bar or a lever up into the frame)
    double ty = y0 + 0.68 * (y1 - y0), fx = -1e9;
    for (size_t k = 0, m = P.size(); k < m; k++) {
        V2 a = P[k], c = P[(k + 1) % m];
        if ((a.y - ty) * (c.y - ty) > 0 || a.y == c.y) continue;
        fx = std::max(fx, a.x + (ty - a.y) / (c.y - a.y) * (c.x - a.x));
    }
    if (fx < -1e8) return false;
    x = fx; y = ty; z = d.bodies[i].z;
    if (top) *top = y0;
    return true;
}

// ---------------------------------------------------------------- a hand cradling a part: its fingers
void cradleDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT]) {
    uint64_t key = holdKey(d, h, side, 1);
    thread_local DigitCache cache;
    if (cache.get(key, out)) return;

    HandFrame f = handFrame(d, h, side);
    HandHold t = h;
    applyHandPreset(t, side > 0 ? "firing" : "support", "grip");
    for (int k = 0; k < DIGIT_COUNT; k++) out[k] = t.digits[k];
    if (f.on) {
        Fit F(d, f);
        // the held part's top (above the palm, in the side view) and its middle across: a finger may come over the top
        // edge but not on past the middle (it doesn't hook right over, onto the far side's top or a barrel there)
        V2 n = wristOff(h.angle);   // (down, away from the part's top)
        HV pc = handToGun(f, {0, 0, 0});
        double x = pc.x, y = pc.y;
        int k = 0;
        for (; k < 120 && !F.solid(x, y); k++) { x -= n.x; y -= n.y; }
        double bottom = (pc.x - x) * n.x + (pc.y - y) * n.y;   // (heights: up from the palm's middle)
        for (; k < 400 && F.solid(x, y); k++) { x -= n.x; y -= n.y; }
        double top = (pc.x - x) * n.x + (pc.y - y) * n.y, zc = 0, half = 0;
        gunSpan(d, {pc.x - n.x * (bottom + top) / 2, pc.y - n.y * (bottom + top) / 2}, h.part, zc, half);
        auto overTop = [&](HV p) {   // over the top and past the middle, toward the hand's own side
            HV g = handToGun(f, p);
            double hgt = (pc.x - g.x) * n.x + (pc.y - g.y) * n.y;
            return hgt > top && (g.z - zc) * -side < 0;
        };
        static const double MAXF[3] = {90, 105, 75}, MAXT[3] = {5, 12, 12};
        // the middle joint stops once the fingertip (the last bone still straight) would come over the top past the
        // middle: the last joint then bends it down onto whatever is there
        auto stop = [&](const HandBone& b, int s) { return s == 1 && b.seg == 2 && overTop(b.b); };
        // the thumb lies ahead along the near side, halfway up it: its swing out from the palm and round it picked so its
        // last two bones come nearest that line without going into anything
        {
            DigitPose& p = out[DIGIT_THUMB];
            for (int s = 0; s < 3; s++) p.bend[s] = 0;
            double midH = (bottom + top) / 2;
            double best = 1e18, bs = 45, bo = 0;
            for (double sp = 5; sp <= 70; sp += 5)
                for (double op = -20; op <= 45; op += 5) {
                    p.spread = sp; p.oppose = op;
                    double cost = 0;
                    bool bad = false;
                    for (auto& b : handBones(out)) {
                        if (b.digit != DIGIT_THUMB || b.seg == 0) continue;
                        double r = std::min(b.radius, 10.0) * 0.75;
                        for (double s : {0.5, 1.0}) {
                            HV q{b.a.x + (b.b.x - b.a.x) * s, b.a.y + (b.b.y - b.a.y) * s, b.a.z + (b.b.z - b.a.z) * s};
                            if (F.into(q, r)) bad = true;
                            HV g = handToGun(f, q);
                            double hgt = (pc.x - g.x) * n.x + (pc.y - g.y) * n.y;
                            double dz = (g.z - zc) * side - (half + b.radius * 0.8 + 1);   // (out from the near side's skin)
                            double high = std::max(0.0, hgt - (top - 4));   // (not up over the top edge)
                            cost += dz * dz + 0.5 * (hgt - midH) * (hgt - midH) + 4 * high * high;
                        }
                    }
                    if (bad) cost += 1e6;
                    if (cost < best) { best = cost; bs = sp; bo = op; }
                }
            p.spread = bs; p.oppose = bo;
        }
        for (int dg = 0; dg < DIGIT_COUNT; dg++) F.close(out, dg, dg == DIGIT_THUMB ? MAXT : MAXF, stop);
    }
    cache.put(key, out);
}

// ---------------------------------------------------------------- a hand round a grip: its fingers
// (0.10.29, the owner's: a rifle held like a rifle, a pistol thumbs forward) The fingers close round whatever is there
// until they meet it (the grip, or the other hand's fingers when both are on one grip); the firing hand's index finger
// goes on the trigger (or lies straight along the frame above it, off the trigger); the firing thumb goes round the
// back of the grip and lies along the far side, high; a support hand's thumb lies forward along its own side, lower.
void gripDigits(const Design& d, const HandHold& h, int side, DigitPose out[DIGIT_COUNT], bool triggerOn, const HandHold* other) {
    double extra = 2 + triggerOn * 3;
    if (other && other->on) extra += other->at.x * 0.37 + other->at.y * 0.53 + other->angle * 0.71 + other->dz * 0.29 + other->twist * 0.13 + (other->digitsSet ? 11 : 0);
    uint64_t key = holdKey(d, h, side, extra);
    thread_local DigitCache cache;
    if (cache.get(key, out)) return;

    HandFrame f = handFrame(d, h, side);
    HandHold t = h;
    applyHandPreset(t, side > 0 ? "firing" : "support", "grip");
    for (int k = 0; k < DIGIT_COUNT; k++) out[k] = t.digits[k];
    if (!f.on) { cache.put(key, out); return; }
    Fit F(d, f);
    if (other && other->on) {
        DigitPose od[DIGIT_COUNT];
        digitsOf(*other, side > 0 ? "support" : "firing", od, &d, triggerOn);
        F.addHand(handFrame(d, *other, -side), od);
    }
    static const double MAXF[3] = {95, 110, 80};
    auto none = [](const HandBone&, int) { return false; };
    // the fingers (the index finger with them, unless it's a firing hand's and there's a trigger to go to)
    for (int dg = DIGIT_MIDDLE; dg <= DIGIT_PINKY; dg++) F.close(out, dg, MAXF, none);

    HV kIndex = F.gun({40, 0, -27});   // (the index finger's base knuckle, in the gun)
    double tx, ty, tz, ttop;
    bool trig = side > 0 && triggerSpot(d, tx, ty, tz, &ttop);
    bool placed = false;
    if (trig) {
        DigitPose& ip = out[DIGIT_INDEX];
        int ti = triggerPart(d);
        if (triggerOn) {   // its pad on the trigger's face, the bone just in front of it
            HV tg{tx + 6.5, ty + 5, tz};
            if (std::sqrt((tg.x - kIndex.x) * (tg.x - kIndex.x) + (tg.y - kIndex.y) * (tg.y - kIndex.y) + (tg.z - kIndex.z) * (tg.z - kIndex.z)) < 92) {
                ip = DigitPose{};
                ip.bend[0] = 30; ip.bend[1] = 40; ip.bend[2] = 20;
                reachDigit(out, DIGIT_INDEX, F.hand(tg), 60);
                clampDigit(DIGIT_INDEX, ip);
                placed = true;
            }
        } else {   // straight along the frame's side above the trigger guard, its tip well forward
            double zc, half;
            gunSpan(d, {tx + 30, ttop + 2}, d.bodies[ti].id, zc, half);
            HV tg{tx + 34, std::min(ttop + 2, kIndex.y + 4), zc + side * (half + 8)};
            ip = DigitPose{};
            ip.bend[0] = 6; ip.bend[1] = 4; ip.bend[2] = 2;
            reachDigit(out, DIGIT_INDEX, F.hand(tg), 60);
            clampDigit(DIGIT_INDEX, ip);
            placed = true;
        }
    }
    if (!placed) F.close(out, DIGIT_INDEX, MAXF, none);

    // the thumb: firing, round the back to the far side, level with the top of the hand and pointing ahead; support,
    // forward along its own side a little lower (both thumbs forward, the support one under the firing one)
    {
        DigitPose& p = out[DIGIT_THUMB];
        // the side the thumb lies on (z, from the gun's middle): the firing hand's far side, the support hand's own side;
        // with the firing hand on the gun's right (+z), both are the left
        const double fz = -1;
        HV tgt{kIndex.x + (side > 0 ? 10 : 22), kIndex.y - 12, 0};
        if (side < 0 && other && other->on && other->part == h.part && F.otherThumb)   // two hands on one grip: the
            tgt = {F.thumbTip.x + 8, F.thumbTip.y + 12, 0};                            // support thumb just under the firing one
        double zc, half;
        gunSpan(d, {tgt.x, tgt.y}, h.part, zc, half);
        if (!F.solid(tgt.x, tgt.y)) {   // off the gun: back along it toward the knuckle (a magazine ahead of the grip,
            // say), else down onto its side (off the top)
            HV t0 = tgt;
            for (int k = 0; k < 40 && !F.solid(tgt.x, tgt.y); k++) tgt.x -= 1;
            if (!F.solid(tgt.x, tgt.y)) { tgt = t0; for (int k = 0; k < 40 && !F.solid(tgt.x, tgt.y); k++) tgt.y += 1; }
            gunSpan(d, {tgt.x, tgt.y}, h.part, zc, half);
        }
        tgt.z = zc + fz * (half + 9);
        double best = 1e18;
        DigitPose bp = p;
        auto tryThumb = [&](double sp, double op, double cu) {
                    p = DigitPose{};
                    p.spread = sp; p.oppose = op; p.bend[0] = cu * 0.4; p.bend[1] = cu; p.bend[2] = cu * 0.7;
                    clampDigit(DIGIT_THUMB, p);
                    double cost = 0;
                    bool bad = false;
                    for (auto& b : handBones(out)) {
                        if (b.digit != DIGIT_THUMB || b.seg == 0) continue;
                        double r = std::min(b.radius, 10.0) * 0.75;
                        for (double s : {0.5, 1.0}) {
                            HV q{b.a.x + (b.b.x - b.a.x) * s, b.a.y + (b.b.y - b.a.y) * s, b.a.z + (b.b.z - b.a.z) * s};
                            if (F.into(q, r)) bad = true;
                            HV gq = handToGun(f, q);
                            // out from that side's skin: the gun's, or the other hand's fingers over it there
                            double skin = (zc - half) * -fz;
                            for (auto& c : F.other) {
                                HV m{(c.a.x + c.b.x) / 2, (c.a.y + c.b.y) / 2, (c.a.z + c.b.z) / 2};
                                if (std::hypot(m.x - gq.x, m.y - gq.y) < 14) skin = std::max(skin, std::max(c.a.z * fz, c.b.z * fz) + c.r);
                            }
                            double side2 = gq.z * fz - (skin + b.radius * 0.8 + 1);
                            double hgt = (gq.y - tgt.y);   // (design y: + is lower)
                            cost += side2 * side2 + 0.6 * hgt * hgt;
                            if (b.seg == 2 && s == 1.0) cost += 0.4 * std::max(0.0, tgt.x - gq.x) * std::max(0.0, tgt.x - gq.x);   // (the tip well ahead)
                        }
                    }
                    if (bad) cost += 1e6;
                    if (cost < best) { best = cost; bp = p; }
        };
        // coarse, then finer round the best
        for (double sp = -30; sp <= 70; sp += 10)
            for (double op = -20; op <= 60; op += 10)
                for (double cu = 0; cu <= 60; cu += 20) tryThumb(sp, op, cu);
        DigitPose c = bp;
        for (double sp = -5; sp <= 5; sp += 5)
            for (double op = -5; op <= 5; op += 5)
                for (double cu = -10; cu <= 10; cu += 10) tryThumb(c.spread + sp, c.oppose + op, c.bend[1] + cu);
        p = bp;
    }
    cache.put(key, out);
}

// ---------------------------------------------------------------- holds worked out from the gun
namespace {
struct SolidMap {   // the gun as seen from the side (not magazines, unless asked), with the parts near a spot picked out first
    const Design& d;
    std::vector<int> near;
    SolidMap(const Design& d_, double x0, double y0, double x1, double y1, bool mags = false) : d(d_) {
        for (size_t i = 0; i < d.bodies.size(); i++) {
            auto& b = d.bodies[i];
            if ((b.magazine && !mags) || b.pts.size() < 3) continue;
            double a0 = 1e9, a1 = -1e9, c0 = 1e9, c1 = -1e9;
            for (auto& p : b.pts) { a0 = std::min(a0, p.x); a1 = std::max(a1, p.x); c0 = std::min(c0, p.y); c1 = std::max(c1, p.y); }
            if (a1 < x0 || a0 > x1 || c1 < y0 || c0 > y1) continue;
            near.push_back((int)i);
        }
    }
    int at(double x, double y) const {
        for (int k = (int)near.size() - 1; k >= 0; k--) if (sim::inPoly(x, y, d.bodies[near[k]].pts)) return near[k];
        return -1;
    }
    // along direction (ux, uy) through (x, y): the solid run nearest the point, [s0, s1]; false if none within reach
    bool run(double x, double y, double ux, double uy, double reach, double& s0, double& s1) const {
        const double st = 2;
        int n = (int)(reach / st);
        int best = 1 << 30;
        for (int k = -n; k <= n; k++) if (at(x + ux * k * st, y + uy * k * st) >= 0 && std::abs(k) < std::abs(best)) best = k;
        if (best == 1 << 30) return false;
        int a = best, b = best;
        while (a - 1 >= -n - 30 && at(x + ux * (a - 1) * st, y + uy * (a - 1) * st) >= 0) a--;
        while (b + 1 <= n + 30 && at(x + ux * (b + 1) * st, y + uy * (b + 1) * st) >= 0) b++;
        s0 = a * st; s1 = b * st;
        return true;
    }
};
// How well a firing grip fits at this spot and angle: the fingers' line (X, forward round the grip) crosses the gun
// in a stretch like a grip, back strap a little behind the palm's middle and front strap under the knuckles, all the
// way down the hand, with the back strap straight along the palm (the same distance behind it on every line); and room round it: the fingers' way round the front clear, the thumb's way round the back clear
// below the web (`all`: the gun with its magazines, which fingers can't go through either)
double gripCost(const SolidMap& M, V2 at, double angleDeg, const SolidMap* all = nullptr, bool trigger = false) {
    double a = angleDeg * PI_ / 180;
    V2 g{std::cos(a), std::sin(a)}, n = wristOff(angleDeg), X{-n.x, -n.y};
    V2 toPinky{n.y, -n.x};
    if (toPinky.x * g.x + toPinky.y * g.y < 0) g = {-g.x, -g.y};
    double cost = 0, backs[4];
    int nb = 0;
    for (double l : {-22.0, -6.0, 10.0, 26.0}) {
        double s0, s1, px = at.x + g.x * l, py = at.y + g.y * l;
        if (!M.run(px, py, X.x, X.y, 40, s0, s1)) { cost += 900; continue; }
        double b = std::min(0.0, s0 + 26) + std::max(0.0, s0 + 10), f = std::min(0.0, s1 - 12) + std::max(0.0, s1 - 30);
        cost += b * b + f * f;
        backs[nb++] = s0;
        if (all) {
            if (!(trigger && l < -15))   // (the index finger goes into a trigger guard)
                for (double e : {6.0, 12.0, 18.0}) if (all->at(px + X.x * (s1 + e), py + X.y * (s1 + e)) >= 0) cost += 120;
            if (l > -10) for (double e : {6.0, 12.0}) if (all->at(px + X.x * (s0 - e), py + X.y * (s0 - e)) >= 0) cost += 80;
        }
    }
    // the palm lies along a pistol grip's back strap: a grip line tilted across it leaves the heel or the web in air
    // (not a rifle's wrist, held with the line along it, where the stock's edges needn't run with the hand)
    double wb = 0.8 * std::clamp((145 - angleDeg) / 20, 0.0, 1.0);
    if (nb > 1 && wb > 0) {
        double m = 0;
        for (int i = 0; i < nb; i++) m += backs[i] / nb;
        for (int i = 0; i < nb; i++) cost += wb * (backs[i] - m) * (backs[i] - m);
    }
    return cost;
}
}  // namespace

double fitGripAngle(const Design& d, V2 at, double near, double spread) {
    SolidMap M(d, at.x - 90, at.y - 90, at.x + 90, at.y + 90);
    double best = 1e18, ba = near;
    for (double a = near - spread; a <= near + spread + 1e-9; a += 2.5) {
        double c = gripCost(M, at, a) + 0.02 * (a - near) * (a - near);
        if (c < best) { best = c; ba = a; }
    }
    return ba;
}

bool autoHolds(Design& d) {
    auto& P = d.pose;
    const auto& br = d.breech;
    double gx0 = 1e9, gx1 = -1e9, gy0 = 1e9, gy1 = -1e9;
    for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) { gx0 = std::min(gx0, p.x); gx1 = std::max(gx1, p.x); gy0 = std::min(gy0, p.y); gy1 = std::max(gy1, p.y); }
    if (gx0 > gx1) return false;
    V2 face = br.on && br.hasFace ? br.face : V2{(gx0 + gx1) / 2, gy0 + 20};
    double tx, ty, tz;
    bool trig = triggerSpot(d, tx, ty, tz);
    SolidMap M(d, gx0, gy0, gx1, gy1), Mall(d, gx0 - 100, gy0 - 100, gx1 + 100, gy1 + 200, true);
    // the firing grip: the index finger's base knuckle K a trigger's reach behind the trigger (or anywhere behind the
    // breech, under the bore, with none drawn), the grip line at an angle that wraps the hand round the gun there
    double best = 1e18;
    HandHold F;
    F.on = true;
    std::vector<V2> ks;
    if (trig) for (double dx = -80; dx <= 16; dx += 6) for (double dy = -20; dy <= 40; dy += 6) ks.push_back({tx + dx, ty + dy});
    else for (double x = face.x - 260; x <= face.x + 40; x += 8) for (double y = face.y + 10; y <= std::min(face.y + 90, gy1); y += 6) ks.push_back({x, y});
    for (V2 K : ks)
        for (double ang = 85; ang <= 170; ang += 5) {
            double a = ang * PI_ / 180;
            V2 g{std::cos(a), std::sin(a)}, n = wristOff(ang), X{-n.x, -n.y}, toPinky{n.y, -n.x};
            // K = at + n 12 + X 40 - toPinky 27 (hand space (40, 0, -27), the palm 12 mm behind the line)
            V2 at{K.x - n.x * 12 - X.x * 40 + toPinky.x * 27, K.y - n.y * 12 - X.y * 40 + toPinky.y * 27};
            if (M.at(at.x, at.y) < 0) continue;
            double c = gripCost(M, at, ang, &Mall, trig);
            if (trig) {   // the trigger within the index finger's reach (it comes off the knuckle forward and in to the
                // gun's middle, so a trigger close in front of the grip is fine), not far above or below the knuckle
                double r = std::hypot(tx - K.x, ty - K.y), lo = std::max(0.0, 6 - r), hi = std::max(0.0, r - 62);
                double up = std::max(0.0, (ty - 18) - K.y), dn = std::max(0.0, K.y - (ty + 22));
                double ahead = std::max(0.0, K.x - (tx - 12));   // (the knuckle behind the trigger, where a finger can reach it from)
                c += 0.3 * (lo * lo + hi * hi + up * up + dn * dn + ahead * ahead) + 0.003 * (K.x - (tx - 40)) * (K.x - (tx - 40));
            }
            else c += 0.004 * (K.x - (face.x - 70)) * (K.x - (face.x - 70));
            if (c < best) { best = c; F.at = at; F.angle = ang; }
        }
    if (best > 1e17) return false;
    {   // high on the grip: slid up its line (toward the index finger) until the web of the hand is just under whatever
        // hangs over the back of the grip (a frame's tang, a receiver), so the gun sits low in the hand; with a trigger
        // drawn, no further than keeps the finger on it
        double a = F.angle * PI_ / 180;
        V2 g{std::cos(a), std::sin(a)}, n = wristOff(F.angle), toPinky{n.y, -n.x};
        if (toPinky.x * g.x + toPinky.y * g.y < 0) g = {-g.x, -g.y};
        auto webClear = [&](V2 at) {   // the web, 34 mm up the line: round the back of the grip there, its top clear
            if (M.at(at.x, at.y) < 0) return false;
            double lx = at.x - g.x * 34, ly = at.y - g.y * 34, k = 0;
            for (; k < 60 && M.at(lx + n.x * k, ly + n.y * k) >= 0; k += 1) {}
            for (double e : {3.0, 8.0}) if (Mall.at(lx + n.x * (k + e) - g.x * 3, ly + n.y * (k + e) - g.y * 3) >= 0) return false;
            return true;
        };
        auto knuckleOk = [&](V2 at) {   // with a trigger: the index knuckle no higher than a little over it, still in reach
            if (!trig) return true;
            V2 K{at.x + n.x * 12 - n.x * 40 - toPinky.x * 27, at.y + n.y * 12 - n.y * 40 - toPinky.y * 27};
            return K.y >= ty - 18 && std::hypot(tx - K.x, ty - K.y) <= 66;
        };
        for (double u = 0; u < 60 && webClear({F.at.x - g.x, F.at.y - g.y}) && knuckleOk({F.at.x - g.x, F.at.y - g.y}); u += 1) { F.at.x -= g.x; F.at.y -= g.y; }
    }
    int fp = M.at(F.at.x, F.at.y);
    if (fp < 0) return false;
    F.part = d.bodies[fp].id;
    P.firing = F;
    // a stock: the gun goes on well behind the hand and is tall enough there to bed in the shoulder
    double back = F.at.x - gx0;
    HandHold B;
    if (back > 150) {
        double y0 = 1e9, y1 = -1e9, xt = 0, xb = 0;
        for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) if (p.x < gx0 + 12) {
            if (p.y < y0) { y0 = p.y; xt = p.x; }
            if (p.y > y1) { y1 = p.y; xb = p.x; }
        }
        if (y1 - y0 > 45) {
            B.on = true;
            B.at = {gx0 + 6, (y0 + y1) / 2};
            B.angle = std::atan2(y1 - y0, xb - xt) * 180 / PI_;
            int bp = M.at(B.at.x, B.at.y);
            if (bp < 0) bp = M.at(gx0 + 12, (y0 + y1) / 2);
            if (bp >= 0) B.part = d.bodies[bp].id; else B.on = false;
        }
    }
    P.butt = B;
    // the support hand: under the fore-end of a shouldered or long gun; a handgun's on the grip, thumbs forward
    HandHold S;
    if (!usualSupport(d, S)) S.on = false;
    P.support = S;
    return true;
}

bool supportOnGrip(const Design& d, HandHold& s) {   // below the firing hand on its grip, thumbs forward along the frame
    const HandHold& F = d.pose.firing;
    if (!F.on || d.bodyIndex(F.part) < 0) return false;
    double a = F.angle * PI_ / 180;
    V2 g{std::cos(a), std::sin(a)}, n = wristOff(F.angle), toPinky{n.y, -n.x};
    if (toPinky.x * g.x + toPinky.y * g.y < 0) g = {-g.x, -g.y};
    HandHold S;
    S.on = true; S.part = F.part; S.angle = F.angle - 8; S.cradle = false; S.under = false;
    S.at = {F.at.x + g.x * 17 + 4, F.at.y + g.y * 17};   // (its index finger under the trigger guard, a finger below the firing one)
    S.dz = 13;      // (its palm over the firing hand's fingertips)
    S.twist = -50;  // (rolled forward so its thumb lies ahead along the frame, under the firing thumb)
    s = S;
    return true;
}

bool supportUnderForeEnd(const Design& d, HandHold& s) {   // resting in the palm under the gun well ahead of the firing hand
    double gx0 = 1e9, gx1 = -1e9, gy0 = 1e9, gy1 = -1e9;
    for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) { gx0 = std::min(gx0, p.x); gx1 = std::max(gx1, p.x); gy0 = std::min(gy0, p.y); gy1 = std::max(gy1, p.y); }
    if (gx0 > gx1) return false;
    const auto& br = d.breech;
    V2 face = br.on && br.hasFace ? br.face : V2{(gx0 + gx1) / 2, gy0 + 20};
    double fx = d.pose.firing.on ? d.pose.firing.at.x : face.x - 60;
    double muzzle = br.on && br.hasMuzzle ? br.muzzle.x : gx1;
    SolidMap M(d, gx0, gy0, gx1, gy1);
    double x = fx + std::clamp(0.45 * (muzzle - fx), 170.0, 330.0);
    x = std::min(x, muzzle - 40);
    // the lowest solid below the bore at that x (not a magazine), the hand's point just inside it
    double yb = -1e9;
    for (double y = face.y; y <= gy1 + 1; y += 1) if (M.at(x, y) >= 0) yb = y;
    if (yb < -1e8) return false;
    HandHold S;
    S.on = true; S.cradle = true; S.under = false; S.angle = defaultHandAngle("support");
    S.at = {x, yb - 6};
    int sp = M.at(S.at.x, S.at.y);
    if (sp < 0) { S.at.y = yb; sp = M.at(x, yb); }
    if (sp < 0) return false;
    S.part = d.bodies[sp].id;
    s = S;
    return true;
}

bool supportUnderButt(const Design& d, HandHold& s) {   // prone, the gun rested: under the stock just ahead of the butt
    const HandHold& B = d.pose.butt;
    if (!B.on || d.bodyIndex(B.part) < 0) return false;
    double gx0 = 1e9, gx1 = -1e9, gy0 = 1e9, gy1 = -1e9;
    for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) { gx0 = std::min(gx0, p.x); gx1 = std::max(gx1, p.x); gy0 = std::min(gy0, p.y); gy1 = std::max(gy1, p.y); }
    if (gx0 > gx1) return false;
    SolidMap M(d, gx0, gy0, gx1, gy1);
    // the butt plate's middle and the toe below it; the hand a palm's width ahead of the plate, under the stock
    const double fx = d.pose.firing.on ? d.pose.firing.at.x : gx1;
    for (double ahead : {75.0, 60.0, 95.0, 45.0, 120.0}) {
        double x = B.at.x + ahead;
        if (x > fx - 50) continue;   // (well behind the firing hand on the wrist)
        double yb = -1e9;
        for (double y = gy0; y <= gy1 + 1; y += 1) if (M.at(x, y) >= 0) yb = y;
        if (yb < -1e8) continue;
        HandHold S;
        S.on = true; S.cradle = true; S.under = false; S.angle = defaultHandAngle("support");
        S.at = {x, yb - 6};
        int sp = M.at(S.at.x, S.at.y);
        if (sp < 0) { S.at.y = yb; sp = M.at(x, yb); }
        if (sp < 0) continue;
        S.part = d.bodies[sp].id;
        s = S;
        return true;
    }
    return false;
}

bool usualSupport(const Design& d, HandHold& s) {
    double gx0 = 1e9, gx1 = -1e9;
    for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) { gx0 = std::min(gx0, p.x); gx1 = std::max(gx1, p.x); }
    if (gx0 > gx1) return false;
    if (d.pose.butt.on || gx1 - gx0 > 500 || !d.pose.firing.on) return supportUnderForeEnd(d, s) || supportOnGrip(d, s);
    return supportOnGrip(d, s) || supportUnderForeEnd(d, s);
}
bool applyPistolStyle(Design& d, int style) {
    if (d.pose.butt.on || style < 0 || style >= PSTYLE_COUNT) return false;
    d.pose.style = pistolStyleId(style);
    for (auto& h : d.pose.hold) h.set = false;
    HandHold S;
    if (style == PSTYLE_DUEL || style == PSTYLE_DEFENCE) applyHandPreset(S, "support", "fist");
    else if (!supportOnGrip(d, S) && !usualSupport(d, S)) S = HandHold();
    d.pose.support = S;
    return true;
}

// ---------------------------------------------------------------- the skin
namespace {
struct Cone { HV a, b; double r1, r2; double x0, y0, z0, x1, y1, z1; };   // a round cone and its box
double roundCone(const Cone& c, HV p) {   // signed distance to a cone with round ends (radius r1 at a, r2 at b)
    HV ba{c.b.x - c.a.x, c.b.y - c.a.y, c.b.z - c.a.z};
    double l2 = dot(ba, ba);
    if (l2 < 1e-9) { HV d{p.x - c.a.x, p.y - c.a.y, p.z - c.a.z}; return std::sqrt(dot(d, d)) - c.r1; }
    double rr = c.r1 - c.r2, a2 = l2 - rr * rr, il2 = 1.0 / l2;
    HV pa{p.x - c.a.x, p.y - c.a.y, p.z - c.a.z};
    double y = dot(pa, ba), z = y - l2;
    HV xv{pa.x * l2 - ba.x * y, pa.y * l2 - ba.y * y, pa.z * l2 - ba.z * y};
    double x2 = dot(xv, xv), y2 = y * y * l2, z2 = z * z * l2;
    double k = (rr > 0 ? 1 : rr < 0 ? -1 : 0) * rr * rr * x2;
    if ((z > 0 ? 1 : z < 0 ? -1 : 0) * a2 * z2 > k) return std::sqrt(x2 + z2) * il2 - c.r2;
    if ((y > 0 ? 1 : y < 0 ? -1 : 0) * a2 * y2 < k) return std::sqrt(x2 + y2) * il2 - c.r1;
    return (std::sqrt(x2 * a2 * il2) + y * rr) * il2 - c.r1;
}
double smin(double a, double b, double k) { double h = std::max(k - std::fabs(a - b), 0.0) / k; return std::min(a, b) - h * h * k * 0.25; }
}  // namespace

HandSurface handSurface(const DigitPose digits[DIGIT_COUNT], double cell, HV armDir) {
    HandSurface out;
    std::vector<HandBone> bones = handBones(digits);
    // the shapes: the palm from its long bones (flattened by keeping them thin and blending them wide), each digit's
    // bones as round cones that taper toward the tip
    std::vector<Cone> palm, dig[DIGIT_COUNT];
    auto box = [](Cone& c) {
        double r = std::max(c.r1, c.r2);
        c.x0 = std::min(c.a.x, c.b.x) - r; c.x1 = std::max(c.a.x, c.b.x) + r;
        c.y0 = std::min(c.a.y, c.b.y) - r; c.y1 = std::max(c.a.y, c.b.y) + r;
        c.z0 = std::min(c.a.z, c.b.z) - r; c.z1 = std::max(c.a.z, c.b.z) + r;
    };
    for (auto& b : bones) {
        Cone c{b.a, b.b, 0, 0};
        if (b.digit < 0) {   // a palm bone: thick at the knuckle, thinner toward the wrist; pushed a little palm-side
            c.r1 = 9; c.r2 = 10.5;
            c.a.y += 1.5; c.b.y += 1.5;
            box(c); palm.push_back(c);
            continue;
        }
        double r = b.radius;
        if (b.digit == DIGIT_THUMB) { c.r1 = b.seg == 0 ? 15 : b.seg == 1 ? 10.5 : 9.3; c.r2 = b.seg == 0 ? 10.5 : b.seg == 1 ? 9.3 : 8.2; }
        // (0.10.22: slimmer, tapering more to the tip, as a real finger does: they read as sausages)
        else { double base = r * (0.87 - 0.03 * b.seg); c.r1 = base; c.r2 = b.seg == 2 ? base * 0.8 : r * (1 - 0.1 * (b.seg + 1)) * 0.86; }
        box(c);
        dig[b.digit].push_back(c);
        if (b.digit != DIGIT_THUMB && b.seg == 0) {   // the knuckle: a rise on the back of the hand where the finger starts
            Cone k{{b.a.x + b.up.x * 3.5, b.a.y + b.up.y * 3.5, b.a.z + b.up.z * 3.5}, {b.a.x + b.up.x * 3.5 - 4, b.a.y + b.up.y * 3.5, b.a.z + b.up.z * 3.5}, r * 0.78, r * 0.7};
            box(k);
            dig[b.digit].push_back(k);
        }
    }
    // the wrist: a round cone just wider than the forearm's end where they meet (so the forearm's flat end is
    // covered), tapering back inside the forearm (which widens toward the elbow), so the hand and arm join smoothly
    // instead of meeting in a step round a ball
    {
        HV w = handWrist(), d = norm(armDir);
        if (d.x > 0.2) d = norm({0.2, d.y, d.z});   // (never folded back over the palm)
        Cone heel{{w.x + 12, 1, 0}, w, 22, 25.2}; box(heel); palm.push_back(heel);                 // palm to wrist
        Cone fore{w, {w.x + d.x * 30, w.y + d.y * 30, w.z + d.z * 30}, 25.2, 24.2}; box(fore); palm.push_back(fore);   // into the forearm
    }
    const double kPalm = 14, kDigit[DIGIT_COUNT] = {12, 7, 7, 7, 7}, M = 1e9;
    auto field = [&](HV p, int* which = nullptr) {
        double pd = M;
        for (auto& c : palm) if (p.x > c.x0 - kPalm && p.x < c.x1 + kPalm && p.y > c.y0 - kPalm && p.y < c.y1 + kPalm && p.z > c.z0 - kPalm && p.z < c.z1 + kPalm) {
            double d = roundCone(c, p);
            pd = pd >= M ? d : smin(pd, d, kPalm);
        }
        if (pd >= M) pd = 40;   // (far from the palm: only its sign matters there)
        double best = pd, nearest = M; int who = -1;
        for (int d = 0; d < DIGIT_COUNT; d++) {
            double dd = M;
            for (auto& c : dig[d]) if (p.x > c.x0 - 2 && p.x < c.x1 + 2 && p.y > c.y0 - 2 && p.y < c.y1 + 2 && p.z > c.z0 - 2 && p.z < c.z1 + 2)
                dd = std::min(dd, roundCone(c, p));
            if (dd >= M) continue;
            best = std::min(best, smin(pd, dd, kDigit[d]));   // each digit blends into the palm; the digits stay apart
            if (dd < nearest) { nearest = dd; who = d; }
        }
        if (which) *which = nearest < pd + 1 ? who : -1;
        return best;
    };
    // the grid round it all
    double x0 = 1e9, y0 = 1e9, z0 = 1e9, x1 = -1e9, y1 = -1e9, z1 = -1e9;
    auto grow = [&](const Cone& c) { x0 = std::min(x0, c.x0); y0 = std::min(y0, c.y0); z0 = std::min(z0, c.z0); x1 = std::max(x1, c.x1); y1 = std::max(y1, c.y1); z1 = std::max(z1, c.z1); };
    for (auto& c : palm) grow(c);
    for (auto& D : dig) for (auto& c : D) grow(c);
    const double pad = 3 * cell;
    x0 -= pad; y0 -= pad; z0 -= pad; x1 += pad; y1 += pad; z1 += pad;
    const int nx = (int)std::ceil((x1 - x0) / cell) + 1, ny = (int)std::ceil((y1 - y0) / cell) + 1, nz = (int)std::ceil((z1 - z0) / cell) + 1;
    auto at = [&](int i, int j, int k) { return (size_t)i + (size_t)nx * ((size_t)j + (size_t)ny * (size_t)k); };
    std::vector<float> f((size_t)nx * ny * nz);
    // in blocks: a block whose middle is far from the skin has no crossing in it, so it's filled with that value
    const int B = 4;
    const double reach = std::sqrt(3.0) * B * cell * 0.5 + cell;
    for (int bk = 0; bk < nz; bk += B)
        for (int bj = 0; bj < ny; bj += B)
            for (int bi = 0; bi < nx; bi += B) {
                int ei = std::min(nx, bi + B), ej = std::min(ny, bj + B), ek = std::min(nz, bk + B);
                HV mid{x0 + (bi + (ei - 1 - bi) * 0.5) * cell, y0 + (bj + (ej - 1 - bj) * 0.5) * cell, z0 + (bk + (ek - 1 - bk) * 0.5) * cell};
                double dm = field(mid);
                bool far = std::fabs(dm) > reach;
                for (int k = bk; k < ek; k++)
                    for (int j = bj; j < ej; j++)
                        for (int i = bi; i < ei; i++)
                            f[at(i, j, k)] = far ? (float)dm : (float)field({x0 + i * cell, y0 + j * cell, z0 + k * cell});
            }
    // surface nets: a corner in each cell the skin passes through (the average of where it crosses the cell's edges),
    // and a quad across every grid edge the skin crosses, joining the four cells round that edge
    std::vector<int> vid((size_t)nx * ny * nz, -1);
    static const int E[12][2] = {{0, 1}, {2, 3}, {4, 5}, {6, 7}, {0, 2}, {1, 3}, {4, 6}, {5, 7}, {0, 4}, {1, 5}, {2, 6}, {3, 7}};
    for (int k = 0; k + 1 < nz; k++)
        for (int j = 0; j + 1 < ny; j++)
            for (int i = 0; i + 1 < nx; i++) {
                float c[8];
                int in = 0;
                for (int q = 0; q < 8; q++) { c[q] = f[at(i + (q & 1), j + ((q >> 1) & 1), k + ((q >> 2) & 1))]; if (c[q] < 0) in++; }
                if (in == 0 || in == 8) continue;
                double sx = 0, sy = 0, sz = 0; int n = 0;
                for (auto& e : E) {
                    float a = c[e[0]], b = c[e[1]];
                    if ((a < 0) == (b < 0)) continue;
                    double t = a / (a - b);
                    double ax = e[0] & 1, ay = (e[0] >> 1) & 1, az = (e[0] >> 2) & 1, bx = e[1] & 1, by = (e[1] >> 1) & 1, bz = (e[1] >> 2) & 1;
                    sx += ax + (bx - ax) * t; sy += ay + (by - ay) * t; sz += az + (bz - az) * t; n++;
                }
                HV p{x0 + (i + sx / n) * cell, y0 + (j + sy / n) * cell, z0 + (k + sz / n) * cell};
                vid[at(i, j, k)] = (int)(out.v.size() / 3);
                out.v.push_back((float)p.x); out.v.push_back((float)p.y); out.v.push_back((float)p.z);
                int who = -1; field(p, &who);
                out.digit.push_back((signed char)who);
            }
    auto quad = [&](int a, int b, int c, int d, bool flip) {
        if (a < 0 || b < 0 || c < 0 || d < 0) return;
        if (flip) std::swap(b, d);
        out.idx.insert(out.idx.end(), {(unsigned)a, (unsigned)b, (unsigned)c, (unsigned)a, (unsigned)c, (unsigned)d});
    };
    for (int k = 1; k + 1 < nz; k++)
        for (int j = 1; j + 1 < ny; j++)
            for (int i = 1; i + 1 < nx; i++) {
                bool s0 = f[at(i, j, k)] < 0;
                if (s0 != (f[at(i + 1, j, k)] < 0))   // an x edge: the cells round it in y and z
                    quad(vid[at(i, j - 1, k - 1)], vid[at(i, j, k - 1)], vid[at(i, j, k)], vid[at(i, j - 1, k)], !s0);
                if (s0 != (f[at(i, j + 1, k)] < 0))   // a y edge: round it in z and x
                    quad(vid[at(i - 1, j, k - 1)], vid[at(i - 1, j, k)], vid[at(i, j, k)], vid[at(i, j, k - 1)], !s0);
                if (s0 != (f[at(i, j, k + 1)] < 0))   // a z edge: round it in x and y
                    quad(vid[at(i - 1, j - 1, k)], vid[at(i, j - 1, k)], vid[at(i, j, k)], vid[at(i - 1, j, k)], !s0);
            }
    // (0.10.22) smoothed (Taubin: a shrink step then a swell step, so it smooths without getting smaller): the
    // corners of surface nets sit on a grid and the skin looked lumpy close up
    {
        const size_t nv = out.v.size() / 3;
        std::vector<std::vector<unsigned>> nb(nv);
        for (size_t t = 0; t + 2 < out.idx.size(); t += 3)
            for (int e = 0; e < 3; e++) {
                unsigned a = out.idx[t + e], b = out.idx[t + (e + 1) % 3];
                nb[a].push_back(b); nb[b].push_back(a);
            }
        for (auto& l : nb) { std::sort(l.begin(), l.end()); l.erase(std::unique(l.begin(), l.end()), l.end()); }
        std::vector<float> tmp(out.v.size());
        for (int it = 0; it < 16; it++) {
            const float k = it % 2 ? -0.53f : 0.5f;
            for (size_t i = 0; i < nv; i++) {
                float sx = 0, sy = 0, sz = 0;
                for (unsigned j : nb[i]) { sx += out.v[j * 3]; sy += out.v[j * 3 + 1]; sz += out.v[j * 3 + 2]; }
                float n = (float)nb[i].size();
                if (n < 1) { for (int c = 0; c < 3; c++) tmp[i * 3 + c] = out.v[i * 3 + c]; continue; }
                tmp[i * 3] = out.v[i * 3] + k * (sx / n - out.v[i * 3]);
                tmp[i * 3 + 1] = out.v[i * 3 + 1] + k * (sy / n - out.v[i * 3 + 1]);
                tmp[i * 3 + 2] = out.v[i * 3 + 2] + k * (sz / n - out.v[i * 3 + 2]);
            }
            out.v.swap(tmp);
        }
    }
    // normals: each corner the area-weighted average of the faces round it
    out.n.assign(out.v.size(), 0.f);
    for (size_t t = 0; t + 2 < out.idx.size(); t += 3) {
        unsigned a = out.idx[t], b = out.idx[t + 1], c = out.idx[t + 2];
        HV A{out.v[a * 3], out.v[a * 3 + 1], out.v[a * 3 + 2]}, Bv{out.v[b * 3], out.v[b * 3 + 1], out.v[b * 3 + 2]}, C{out.v[c * 3], out.v[c * 3 + 1], out.v[c * 3 + 2]};
        HV nn = cross({Bv.x - A.x, Bv.y - A.y, Bv.z - A.z}, {C.x - A.x, C.y - A.y, C.z - A.z});
        for (unsigned q : {a, b, c}) { out.n[q * 3] += (float)nn.x; out.n[q * 3 + 1] += (float)nn.y; out.n[q * 3 + 2] += (float)nn.z; }
    }
    for (size_t q = 0; q + 2 < out.n.size(); q += 3) {
        double l = std::sqrt((double)out.n[q] * out.n[q] + (double)out.n[q + 1] * out.n[q + 1] + (double)out.n[q + 2] * out.n[q + 2]);
        if (l > 1e-12) { out.n[q] /= (float)l; out.n[q + 1] /= (float)l; out.n[q + 2] /= (float)l; }
    }
    return out;
}
