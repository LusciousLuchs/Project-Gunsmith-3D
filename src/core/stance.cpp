// Gunsmith3D - how a person's body takes up a gun (see stance.hpp).
#include "stance.hpp"
#include "design.hpp"   // (PSTYLE_*)

#include <algorithm>
#include <cmath>
#include <string>

namespace {
int boneNamed(const NpcDef& n, const char* name) {
    for (int i = 0; i < (int)n.bones.size(); i++) if (n.bones[i].name == name) return i;
    return -1;
}
// only the bones the stance moves and measures (the solve poses this a few hundred times)
NpcDef coreOf(const NpcDef& n) {
    static const char* KEEP[] = {"Pelvis", "Chest", "Neck", "Head", "Upper arm (left)", "Upper arm (right)", "Eye (right)"};
    NpcDef c = n;
    c.bones.clear();
    std::vector<int> map(n.bones.size(), -1);
    for (int i = 0; i < (int)n.bones.size(); i++) {
        bool keep = i == 0;
        for (const char* k : KEEP) keep |= n.bones[i].name == k;
        if (!keep) continue;
        int p = n.bones[i].parent;
        if (i > 0 && (p < 0 || p >= i || map[p] < 0)) continue;   // (its parent isn't kept: it can't hang off anything)
        NpcBone b = n.bones[i];
        b.parent = i == 0 ? -1 : map[p];
        map[i] = (int)c.bones.size();
        c.bones.push_back(b);
    }
    return c;
}
void toBodyFrame(const NpcDef& n, const double q[3], const double eye[3], double out[3]) {
    const double rs = stanceSide(n);
    out[0] = q[2] - eye[2]; out[1] = q[1] - eye[1]; out[2] = (q[0] - eye[0]) * rs;
}
// the nearest point to p on the segment a-b
void nearestOn(const double a[3], const double b[3], const double p[3], double out[3]) {
    double d[3] = {b[0] - a[0], b[1] - a[1], b[2] - a[2]}, L = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
    double t = L > 1e-9 ? ((p[0] - a[0]) * d[0] + (p[1] - a[1]) * d[1] + (p[2] - a[2]) * d[2]) / L : 0;
    t = std::clamp(t, 0.0, 1.0);
    for (int k = 0; k < 3; k++) out[k] = a[k] + d[k] * t;
}
// a small dense solve (Gaussian elimination with pivoting); false if singular
bool solveN(int n, double* A, double* b) {
    for (int c = 0; c < n; c++) {
        int p = c;
        for (int r = c + 1; r < n; r++) if (std::fabs(A[r * n + c]) > std::fabs(A[p * n + c])) p = r;
        if (std::fabs(A[p * n + c]) < 1e-12) return false;
        if (p != c) { for (int k = 0; k < n; k++) std::swap(A[c * n + k], A[p * n + k]); std::swap(b[c], b[p]); }
        for (int r = c + 1; r < n; r++) {
            double f = A[r * n + c] / A[c * n + c];
            for (int k = c; k < n; k++) A[r * n + k] -= f * A[c * n + k];
            b[r] -= f * b[c];
        }
    }
    for (int r = n - 1; r >= 0; r--) {
        double s = b[r];
        for (int k = r + 1; k < n; k++) s -= A[r * n + k] * b[k];
        b[r] = s / A[r * n + r];
    }
    return true;
}
}  // namespace

const char* stanceName(int kind) {
    static const char* N[STANCE_COUNT] = {"Standing", "Kneeling", "Sitting", "Prone"};
    return N[std::clamp(kind, 0, STANCE_COUNT - 1)];
}

void stanceLegs(NpcDef& m, int kind, double kneeFix, double toeFix, int style) {
    if (kind == STANCE_STAND && (style <= PSTYLE_NONE || style >= PSTYLE_COUNT)) return;
    const double rs = stanceSide(m);
    // (the character maker's skeleton: a thigh's bend + swings it forward, a shin's bend - folds the knee, a foot's
    // bend + lifts the toes; a thigh's turn tips it toward -x, out for the left leg and in for the right; its twist
    // turns the knee's hinge, + swinging the left shin inward. rs flips left and right for a mirrored skeleton.)
    auto bone = [&](const char* nm) -> NpcBone* { int i = boneNamed(m, nm); return i >= 0 ? &m.bones[i] : nullptr; };
    // the support (left) and firing (right) legs as the character's own sides
    const char* TL = rs > 0 ? "Thigh (left)" : "Thigh (right)";
    const char* TR = rs > 0 ? "Thigh (right)" : "Thigh (left)";
    const char* SL = rs > 0 ? "Shin (left)" : "Shin (right)";
    const char* SR = rs > 0 ? "Shin (right)" : "Shin (left)";
    const char* FL = rs > 0 ? "Foot (left)" : "Foot (right)";
    const char* FR = rs > 0 ? "Foot (right)" : "Foot (left)";
    NpcBone *tl = bone(TL), *tr = bone(TR), *sl = bone(SL), *sr = bone(SR), *fl = bone(FL), *fr = bone(FR);
    auto set = [](NpcBone* b, double bend, double turn, double twist) { if (b) { b->bend += bend; b->turn += turn; b->twist += twist; } };
    if (kind == STANCE_STAND) {
        // (0.10.37) a pistol's stances. The legs as the character's own: a thigh's turn of -rs swings the right leg out
        // to its side (+x), +rs the left; a knee bent forward by the thigh and the shin folded back twice as far keeps
        // the foot under the hip, the foot turned back up by the difference so its sole stays flat.
        auto knee = [&](NpcBone* t, NpcBone* s, NpcBone* f, double k, double out, double fwd, double twist) {
            set(t, k + fwd, out, twist); set(s, -2 * k, 0, 0); set(f, k - fwd, 0, 0);
        };
        if (style == PSTYLE_DUEL) {
            // the old target and duelling stance: side on, upright, the legs almost straight; the firing foot toward
            // the mark (the right leg out to the side, turned so its knee and toes point along the line of fire), the
            // other foot behind it on the same line, at right angles
            knee(tr, sr, fr, 3, -rs * 9, 0, -rs * 70);
            knee(tl, sl, fl, 3, rs * 8, 0, 0);
        } else if (style == PSTYLE_DEFENCE) {
            // one hand, ready to move: knees bent, the feet a little apart, the firing side a half step forward
            knee(tr, sr, fr, 16, -rs * 6, 8, -rs * 10);
            knee(tl, sl, fl, 16, rs * 6, -6, 0);
        } else if (style == PSTYLE_TACTICAL) {
            // square to the target, feet about shoulder width, knees flexed, the support foot a little forward
            knee(tr, sr, fr, 20, -rs * 11, -3, -rs * 8);
            knee(tl, sl, fl, 20, rs * 11, 5, rs * 4);
        }
        return;
    }
    if (kind == STANCE_KNEEL) {
        // on the firing-side knee, sitting back toward its heel, the shin along the ground and the toes tucked under;
        // the support foot planted well forward, its knee up under the support elbow
        set(tl, 110, rs * 6, 0); set(sl, -110, 0, 0);
        set(tr, 40 + kneeFix, -rs * 6, 0); set(sr, -130, 0, 0); set(fr, -55 + toeFix, 0, 0);
    } else if (kind == STANCE_SIT) {
        // cross-legged: the knees out to the sides at hip height, the shins folded across in front, one over the other
        set(tl, 50, rs * 85, rs * 170); set(sl, -125, 0, 0);
        set(tr, 50, -rs * 85, -rs * 170); set(sr, -140, 0, 0);
    } else if (kind == STANCE_PRONE) {
        // lying face down: the whole body tipped onto the ground; the support leg straight back, a little out, its toes
        // down; the firing-side leg drawn up and out to the side, its knee bent along the ground
        if (NpcBone* pv = bone("Pelvis")) pv->bend += 88;
        set(tl, 0, rs * 8, 0); set(fl, -60, 0, 0);
        set(tr, 0, -rs * 45, -rs * 90); set(sr, -70, 0, 0);
    }
}

namespace {
// how far a bone's skin reaches below its end (y down in its frame): its cross-section, width across and depth
// front to back, as an ellipsoid round the end
double reachDown(const NpcBone& b, const NpcBoneAt& q, double r) {
    const double ax = b.width * q.x[1], ay = q.y[1], az = b.depth * q.z[1];
    return r * std::sqrt(ax * ax + ay * ay + az * az);
}
bool groundBone(const std::string& nm) {
    return nm == "Pelvis" || nm == "Chest" || nm.rfind("Thigh", 0) == 0 || nm.rfind("Shin", 0) == 0 || nm.rfind("Foot", 0) == 0;
}
}  // namespace

double stanceGround(const NpcDef& n, const std::vector<NpcBoneAt>& P) {
    double y = 1e18;
    for (int i = 0; i < (int)n.bones.size() && i < (int)P.size(); i++) {
        const NpcBone& b = n.bones[i];
        if (!groundBone(b.name)) continue;
        double k = b.name == "Pelvis" || b.name == "Chest" ? 0.85 : 1;   // (the round of the hips and ribs, not their widest)
        y = std::min({y, P[i].a[1] - k * reachDown(b, P[i], b.r0), P[i].b[1] - k * reachDown(b, P[i], b.r1)});
    }
    return y > 1e17 ? 0 : y;
}

void stanceFitLegs(const NpcDef& n, int kind, double& kneeFix, double& toeFix) {
    kneeFix = toeFix = 0;
    if (kind != STANCE_KNEEL) return;
    const double rs = stanceSide(n);
    const int fl = boneNamed(n, rs > 0 ? "Foot (left)" : "Foot (right)");
    const int sr = boneNamed(n, rs > 0 ? "Shin (right)" : "Shin (left)");
    const int fr = boneNamed(n, rs > 0 ? "Foot (right)" : "Foot (left)");
    if (fl < 0 || sr < 0 || fr < 0) return;
    // the knee's and the toes' height over the support foot's sole
    auto gaps = [&](double k, double t, double& knee, double& toe) {
        NpcDef m = n;
        stanceLegs(m, kind, k, t);
        const auto P = npcPose(m);
        const NpcBone &F = m.bones[fl], &S = m.bones[sr], &T = m.bones[fr];
        const double sole = std::min(P[fl].a[1] - reachDown(F, P[fl], F.r0), P[fl].b[1] - reachDown(F, P[fl], F.r1));
        knee = P[sr].a[1] - reachDown(S, P[sr], S.r0) - sole;
        toe = P[fr].b[1] - reachDown(T, P[fr], T.r1) - sole;
    };
    // (secant steps: the knee by the thigh, then the toes by the foot, which the thigh also moves)
    for (int it = 0; it < 5; it++) {
        double k0, t0, k1, t1;
        gaps(kneeFix, toeFix, k0, t0);
        if (std::fabs(k0) < 0.5 && std::fabs(t0) < 0.5) break;
        gaps(kneeFix + 1, toeFix, k1, t1);
        if (std::fabs(k1 - k0) > 1e-3) kneeFix = std::clamp(kneeFix - k0 / (k1 - k0), -25.0, 25.0);
        gaps(kneeFix, toeFix, k0, t0);
        gaps(kneeFix, toeFix + 1, k1, t1);
        if (std::fabs(t1 - t0) > 1e-3) toeFix = std::clamp(toeFix - t0 / (t1 - t0), -40.0, 40.0);
    }
}

double stanceSide(const NpcDef& n) {
    int r = boneNamed(n, "Upper arm (right)"), l = boneNamed(n, "Upper arm (left)");
    if (r < 0 || l < 0) return 1;
    return n.bones[r].side >= n.bones[l].side ? 1 : -1;
}

void stanceEye(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3]) {
    int e = boneNamed(n, "Eye (right)");
    if (e >= 0 && e < (int)P.size()) {   // the character maker's eyeball: its middle
        const double h = n.bones[e].len / 2;
        for (int k = 0; k < 3; k++) out[k] = P[e].a[k] + P[e].y[k] * h;
        return;
    }
    int hd = boneNamed(n, "Head");
    if (hd < 0 || hd >= (int)P.size()) { for (int k = 0; k < 3; k++) out[k] = P.empty() ? 0 : P[0].b[k]; return; }
    // (older characters: on the front of the head, a little above its middle, to the right; in the head's own frame)
    const NpcBone& hb = n.bones[hd];
    const NpcBoneAt& q = P[hd];
    const double R = (hb.r0 + hb.r1) / 2 * hb.depth, rs = stanceSide(n);
    for (int k = 0; k < 3; k++) out[k] = (q.a[k] + q.b[k]) / 2 + q.x[k] * rs * 32 + q.y[k] * 8 + q.z[k] * R * 0.82;
}

void stancePocket(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3], double in, double up) {
    int ch = boneNamed(n, "Chest"), ur = boneNamed(n, "Upper arm (right)");
    if (ch < 0 || ur < 0 || ch >= (int)P.size() || ur >= (int)P.size()) {
        double e[3];
        stanceEye(n, P, e);
        out[0] = e[0] + 90 * stanceSide(n); out[1] = e[1] - 240; out[2] = e[2] - 10;
        return;
    }
    // inside the joint (a third of the shoulder's width unless told), a little under it, on the front of the chest
    // (measured on the character maker's bodies: the skin there is 85-100 mm in front of the joint, man or woman); a
    // spot up on top of the shoulder lies further back
    const NpcBoneAt &c = P[ch], &u = P[ur];
    const double side = std::fabs(n.bones[ur].side), rs = stanceSide(n);
    if (in < 0) in = 0.3 * side;
    const double front = 85 * n.bones[ch].depth, top = 45 * n.bones[ch].depth;
    const double fwd = up <= -15 ? front : front + (top - front) * std::min(1.0, (up + 15) / 45);
    for (int k = 0; k < 3; k++) out[k] = u.a[k] - c.x[k] * in * rs + c.y[k] * up + c.z[k] * fwd;
}

NpcDef npcStanced(const NpcDef& n, const Stance& s) {
    NpcDef m = n;
    const double rs = stanceSide(n);
    stanceLegs(m, s.kind, s.kneeFix, s.toeFix, s.style);
    int ch = boneNamed(m, "Chest"), nk = boneNamed(m, "Neck"), hd = boneNamed(m, "Head");
    int ur = boneNamed(m, "Upper arm (right)"), ul = boneNamed(m, "Upper arm (left)");
    if (ch >= 0) { m.bones[ch].bend += s.lean; m.bones[ch].twist += rs * s.twist; }   // (a twist swings its front toward +x)
    for (int i : {nk, hd}) {
        if (i < 0) continue;
        NpcBone& b = m.bones[i];
        b.bend += i == nk ? s.neck : s.head;
        b.turn += rs * s.roll * 0.5;                   // (a bone's turn tips it toward its +x: the firing side when rs is +1)
        b.twist += rs * (s.turn - s.twist) * 0.5;      // (the chest's turn taken back out: the face turns by s.turn)
    }
    if (ur >= 0 && ch >= 0) m.bones[ur].at = std::min(1.0, m.bones[ur].at + s.shrug / std::max(1.0, m.bones[ch].len));
    if (ur >= 0) m.bones[ur].fwd += s.fwdR;   // (along the chest's front: the shoulder blade sliding round the ribs)
    if (ul >= 0) m.bones[ul].fwd += s.fwdL;
    return m;
}

namespace {
// the pocket and both shoulder joints, from the eye in the body's frame, for this stance (one posing)
void evalStance(const NpcDef& n, const Stance& s, double pocket[3], double sh[2][3]) {
    NpcDef m = npcStanced(n, s);
    auto P = npcPose(m);
    double e[3], p[3];
    stanceEye(m, P, e);
    stancePocket(m, P, p, s.pocketIn, s.pocketUp);
    toBodyFrame(m, p, e, pocket);
    const char* U[2] = {"Upper arm (right)", "Upper arm (left)"};
    for (int k = 0; k < 2; k++) {
        int u = boneNamed(m, U[k]);
        if (u < 0 || u >= (int)P.size()) { sh[k][0] = -140; sh[k][1] = -215; sh[k][2] = k ? -180 : 180; continue; }
        toBodyFrame(m, P[u].a, e, sh[k]);
    }
}
double dist3(const double a[3], const double b[3]) {
    return std::sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}
}  // namespace

void stancePocketFromEye(const NpcDef& n, const Stance& s, double out[3]) {
    double sh[2][3];
    evalStance(n, s, out, sh);
}
void stanceShouldersFromEye(const NpcDef& n, const Stance& s, double out[2][3]) {
    double p[3];
    evalStance(n, s, p, out);
}

void stanceOffHand(const NpcDef& n, Stance& s) {
    s.offOn = false;
    if (s.style != PSTYLE_DUEL && s.style != PSTYLE_DEFENCE) return;
    NpcDef m = npcStanced(n, s);
    const auto P = npcPose(m);
    const int pv = boneNamed(m, "Pelvis"), ch = boneNamed(m, "Chest");
    if (pv < 0 || ch < 0 || pv >= (int)P.size() || ch >= (int)P.size()) return;
    const double rs = stanceSide(m);
    double e[3], q[3];
    stanceEye(m, P, e);
    const NpcBone &B = m.bones[pv], &C = m.bones[ch];
    const NpcBoneAt &bp = P[pv], &cp = P[ch];
    if (s.style == PSTYLE_DUEL) {
        // the free hand on the hip: a fist, its knuckles on the side of the waist, the wrist out from it along the
        // forearm, the elbow out to the side and back
        const double half = B.r1 * B.width;
        for (int k = 0; k < 3; k++) q[k] = bp.b[k] - bp.x[k] * rs * (half + 78) + bp.y[k] * 30 - bp.z[k] * 15;
        s.offPole[0] = -0.4; s.offPole[1] = 0.05; s.offPole[2] = -1;
    } else {
        // a fist held against the chest, a little to the support side of the breastbone, the elbow down by the ribs
        // (the wrist well out in front: the fist carries on from the forearm, up and in toward the breastbone)
        const double t = 0.7, r = (C.r0 + (C.r1 - C.r0) * t) * C.depth;
        for (int k = 0; k < 3; k++) q[k] = cp.a[k] + (cp.b[k] - cp.a[k]) * t + cp.z[k] * (r + 85) - cp.x[k] * rs * 85;
        s.offPole[0] = 0.35; s.offPole[1] = -1; s.offPole[2] = -0.55;
    }
    toBodyFrame(m, q, e, s.off);
    s.offOn = true;
}

Stance solveStance(const NpcDef& n, const StanceAim& aim) {
    Stance s;
    s.turn = -aim.yaw;   // (the body stands bladed: the face turns back to look down the gun)
    // with the cheek down on a stock: lean, neck, head, roll, shrug, the chest's turn and the spot on the shoulder found
    // so the pocket meets the butt plate. Otherwise (no stock to bed in, a pistol; or the head up at the ready) leaning
    // in a little, the head kept about level. Either way a hand out of easy reach (its arm bent less than about 30
    // degrees) brings its shoulder forward round the chest. Each held near an easy middle and inside what a body does
    // (Levenberg-Marquardt, slopes by small steps).
    const bool bed = aim.butt && aim.cheek;
    const double lean0 = bed ? 6 : aim.cheek ? 8 : 5;
    double L[2] = {0, 0};   // each arm, shoulder to wrist
    {
        const char* U[2] = {"Upper arm (right)", "Upper arm (left)"};
        const char* F[2] = {"Forearm (right)", "Forearm (left)"};
        for (int k = 0; k < 2; k++) {
            int u = boneNamed(n, U[k]), f = boneNamed(n, F[k]);
            L[k] = aim.arm[k] > 0 ? aim.arm[k] : u >= 0 && f >= 0 ? n.bones[u].len + n.bones[f].len : 0;
        }
    }
    const bool hands = (aim.hand[0] && L[0] > 0) || (aim.hand[1] && L[1] > 0);
    const NpcDef c = coreOf(n);
    double side = 150;
    { int ur = boneNamed(c, "Upper arm (right)"); if (ur >= 0) side = std::max(60.0, std::fabs(c.bones[ur].side)); }
    constexpr int NV = 10, NR = 3 + NV + 1 + 2;
    // lean, neck, head, roll, twist (degrees), shrug, in, up, forward right, forward left (mm)
    double x0[NV] = {6, 10, 8, 5, 0, 10, 0.3 * side, -25, 0, 0};
    if (!bed) { x0[0] = lean0; x0[1] = -lean0 * 0.5; x0[2] = -lean0 * 0.5 + 3; x0[3] = 0; x0[5] = 0; }
    const double w[NV] = {1.5, 0.5, 0.6, 0.5, 0.4, 0.3, 0.05, 0.05, 0.08, 0.03};   // what straying from it costs (squared)
    double lo[NV] = {-4, -12, -12, -6, -10, 0, 0.12 * side, -50, 0, 0};
    double hi[NV] = {14, 32, 26, 24, 25, 30, 0.65 * side, 30, 30, 50};
    double tipped = 0;   // (lying prone: the body is already tipped this far forward from the hips down)
    if (aim.kind == STANCE_KNEEL || aim.kind == STANCE_SIT) {
        // down low the chest leans further over the knees (kneeling about 15 degrees, sitting about 25)
        const double more = aim.kind == STANCE_KNEEL ? 9 : 19;
        x0[0] += more; lo[0] += more - 4; hi[0] += more + 6;
        if (!bed) { x0[1] = -x0[0] * 0.5; x0[2] = -x0[0] * 0.5 + 3; }
    } else if (aim.kind == STANCE_PRONE) {
        // lying on the ground: the chest raised on the elbows, the neck and head bent back to look ahead
        tipped = 88;
        x0[0] = -15; lo[0] = -40; hi[0] = 5;
        x0[1] = bed ? -38 : -45; lo[1] = -75; hi[1] = 5;
        x0[2] = -25; lo[2] = -60; hi[2] = 20;
        // the cheek laid right over onto the stock, the firing shoulder hunched up into the butt, the butt high on it
        hi[3] = 36; hi[5] = 42; hi[7] = 55;
    }
    // (0.10.37) a pistol's stance: the body as the style holds it (the face kept about level), only the shoulders solved
    const int ps = aim.butt || aim.style <= PSTYLE_NONE || aim.style >= PSTYLE_COUNT ? PSTYLE_NONE : aim.style;
    if (ps && aim.kind == STANCE_STAND) {
        // lean, neck, head, roll, twist, shrug: duelling stands tall (the firing shoulder up behind the raised arm);
        // one hand leans in over bent knees; two hands lean in further, nose over the toes
        static const double SX[PSTYLE_COUNT][6] = {{0}, {-2, 1, 2, 0, 0, 10}, {11, -5, -4, 0, 0, 4}, {15, -7, -6, 0, 0, 0}};
        for (int k = 0; k < 6; k++) x0[k] = SX[ps][k];
        lo[8] = lo[9] = -45; hi[8] = hi[9] = 45;   // (the shoulders may also draw back, to straighten an arm the style holds out straight)
    }
    // the arms the style holds out (both with two hands), as straight as it holds them: duelling straight, one hand
    // nearly, two hands extended but not locked
    static const double STRAIGHT[PSTYLE_COUNT] = {0, 0.985, 0.965, 0.95};
    bool act[NV];
    for (int k = 0; k < NV; k++) act[k] = bed || k >= 8;   // (standing easy: only the shoulders come forward)
    s.kind = aim.kind;
    s.style = ps;
    stanceFitLegs(n, s.kind, s.kneeFix, s.toeFix);
    auto stanceOf = [&](const double x[NV]) {
        Stance t = s;
        t.lean = x[0]; t.neck = x[1]; t.head = x[2]; t.roll = x[3]; t.twist = x[4]; t.shrug = x[5]; t.pocketIn = x[6]; t.pocketUp = x[7];
        t.fwdR = x[8]; t.fwdL = x[9];
        return t;
    };
    auto resid = [&](const double x[NV], double r[NR]) {
        double p[3], q[3], sh[2][3];
        evalStance(c, stanceOf(x), p, sh);
        if (bed) { nearestOn(aim.buttA, aim.buttB, p, q); for (int k = 0; k < 3; k++) r[k] = p[k] - q[k]; }
        else r[0] = r[1] = r[2] = 0;
        for (int k = 0; k < NV; k++) r[3 + k] = std::sqrt(w[k]) * (x[k] - x0[k]);
        if (x[7] > x0[7] && !tipped) r[3 + 7] *= 2.5;   // (up on top of the shoulder only when the stock is high; lying down it rides up there)
        const double pitch = tipped + x[0] + x[1] + x[2];   // the face tipped down: past 30 degrees the eyes strain to look up
        r[3 + NV] = bed && pitch > 30 ? 2 * (pitch - 30) : 0;
        for (int k = 0; k < 2; k++) {              // a hand past easy reach (the arm bent under about 30 degrees)
            const double over = aim.hand[k] && L[k] > 0 ? dist3(sh[k], aim.wrist[k]) - 0.96 * L[k] : 0;
            r[3 + NV + 1 + k] = over > 0 ? 0.6 * over : 0;
            if (ps && aim.hand[k] && L[k] > 0) r[3 + NV + 1 + k] = 1.4 * (dist3(sh[k], aim.wrist[k]) - STRAIGHT[ps] * L[k]);
        }
    };
    auto cost = [&](const double r[NR]) { double t = 0; for (int k = 0; k < NR; k++) t += r[k] * r[k]; return t; };
    double x[NV];
    std::copy(x0, x0 + NV, x);
    double r[NR];
    resid(x, r);
    double f = cost(r), mu = 1;
    for (int it = 0; it < 60 && (bed || hands) && f > 1e-9; it++) {
        double J[NR][NV];
        for (int j = 0; j < NV; j++) {
            if (!act[j]) { for (int k = 0; k < NR; k++) J[k][j] = 0; continue; }
            double xs[NV];
            std::copy(x, x + NV, xs);
            const double h = 0.25;
            xs[j] += h;
            double rj[NR];
            resid(xs, rj);
            for (int k = 0; k < NR; k++) J[k][j] = (rj[k] - r[k]) / h;
        }
        double A[NV * NV], g[NV];
        for (int a = 0; a < NV; a++) {
            g[a] = 0;
            for (int k = 0; k < NR; k++) g[a] -= J[k][a] * r[k];
            for (int b = 0; b < NV; b++) {
                double t = 0;
                for (int k = 0; k < NR; k++) t += J[k][a] * J[k][b];
                A[a * NV + b] = t + (a == b ? mu * (1 + t) : 0);
            }
        }
        if (!solveN(NV, A, g)) break;
        double xn[NV];
        for (int k = 0; k < NV; k++) xn[k] = act[k] ? std::clamp(x[k] + g[k], lo[k], hi[k]) : x[k];
        double rn[NR];
        resid(xn, rn);
        double fn = cost(rn);
        if (fn < f) {
            const bool small = f - fn < 1e-4 * f + 1e-5;
            std::copy(xn, xn + NV, x); std::copy(rn, rn + NR, r); f = fn;
            mu = std::max(1e-4, mu * 0.4);
            if (small) break;
        } else {
            mu *= 4;
            if (mu > 1e6) break;
        }
    }
    s = stanceOf(x);
    double p[3], sh[2][3];
    evalStance(c, s, p, sh);
    if (aim.butt) { double q[3]; nearestOn(aim.buttA, aim.buttB, p, q); s.miss = dist3(p, q); }
    for (int k = 0; k < 2; k++) s.shortBy[k] = aim.hand[k] && L[k] > 0 ? dist3(sh[k], aim.wrist[k]) - L[k] : 0;
    stanceOffHand(c, s);
    return s;
}
