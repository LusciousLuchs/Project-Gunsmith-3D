// Gunsmith3D - how a person's body takes up a gun (see stance.hpp).
#include "stance.hpp"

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
    const double lo[NV] = {-4, -12, -12, -6, -10, 0, 0.12 * side, -50, 0, 0};
    const double hi[NV] = {14, 32, 26, 24, 25, 30, 0.65 * side, 30, 30, 50};
    bool act[NV];
    for (int k = 0; k < NV; k++) act[k] = bed || k >= 8;   // (standing easy: only the shoulders come forward)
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
        if (x[7] > x0[7]) r[3 + 7] *= 2.5;         // (up on top of the shoulder only when the stock is high)
        const double pitch = x[0] + x[1] + x[2];   // the face tipped down: past 30 degrees the eyes strain to look up
        r[3 + NV] = bed && pitch > 30 ? 2 * (pitch - 30) : 0;
        for (int k = 0; k < 2; k++) {              // a hand past easy reach (the arm bent under about 30 degrees)
            const double over = aim.hand[k] && L[k] > 0 ? dist3(sh[k], aim.wrist[k]) - 0.96 * L[k] : 0;
            r[3 + NV + 1 + k] = over > 0 ? 0.6 * over : 0;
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
    return s;
}
