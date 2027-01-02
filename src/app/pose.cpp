// PolyGun - the pose editor (see pose.hpp).
#include <map>
#include "app/pose.hpp"
#include "app/perf.hpp"
#include "app/app.hpp"
#include "app/render.hpp"
#include "app/fonts.hpp"
#include "app/gfx.hpp"
#include "app/settings.hpp"
#include "app/view.hpp"
#include "app/gizmo.hpp"
#include <cstdio>
#include <functional>
#include "raymath.h"
#include "hand.hpp"
#include "stance.hpp"
#include "moves.hpp"
#include "app/npcedit.hpp"
#include "rlgl.h"

#include <algorithm>
#include <cmath>
#include <cstring>

Ray mouseRay();  // (view.cpp)

int poseStanceKind();   // (below) standing, kneeling, sitting or prone: Pose's choice, or the range's in first person
bool poseRestedProne(); // ...lying prone with the gun rested on something

// the hands as shown, and (an animation taking one onto or off the gun) the two places it's moving between
struct ViewHands { Pose P; HandHold from[2], to[2]; double u[2] = {-1, -1}; };

// (0.10.36) the hands' moves (core moves.hpp): what the game reads off the gun (worked out again when the design is
// committed), and the move for the slot shown in Pose (made again when the design or its changes to the move change)
const moves::Gun& movesGun() {
    static moves::Gun g;
    static unsigned long long key = 0;
    const unsigned long long k = designRev();
    if (k != key) { g = moves::read(A.design); key = k; }
    return g;
}
const Animation& moveShownAnim() {
    static Animation a;
    static std::string key;
    std::string k = A.moveSlot + "|" + std::to_string(designRev());
    auto it = A.design.moves.find(A.moveSlot);
    if (it != A.design.moves.end()) {
        k += "|" + it->second.kind;
        for (auto& [n, v] : it->second.spots) k += TextFormat("|%s%.2f,%.2f,%.2f", n.c_str(), v[0], v[1], v[2]);
        for (auto& [n, v] : it->second.set) k += TextFormat("|%s%.3f", n.c_str(), v);
    }
    if (k != key) { a = moves::make(A.design, movesGun(), A.moveSlot); key = k; }
    return a;
}

// The pose as shown: the hold's hands, or a move's where it has got to (playing on the gun, or shown in Pose > Moves).
// The butt and the body always stay as posed.
ViewHands viewHands() {
    ViewHands V;
    V.P = A.design.pose;
    AnimHands h;
    bool anim = false;
    if (A.S && sim::animPlaying(*A.S)) { h = sim::animHandsNow(*A.S); anim = true; }
    else if (A.posing && A.moveShow) {
        const Animation& an = moveShownAnim();
        if (!an.keys.empty()) { h = animAt(A.design, an, A.moveT); anim = true; }
    }
    if (anim) {
        V.P.firing = h.firing; V.P.support = h.support;
        V.from[0] = h.fromF; V.to[0] = h.toF; V.u[0] = h.uF;
        V.from[1] = h.fromS; V.to[1] = h.toS; V.u[1] = h.uS;
    } else if (poseRestedProne()) {   // (0.10.30) the gun rested: the support hand back under the stock by the butt
        HandHold S;
        if (supportUnderButt(A.design, S)) { S.elbow = V.P.support.elbow; V.P.support = S; }
    }
    return V;
}
Pose viewPose() { return viewHands().P; }
// the gun as a move takes it from the hold (playing on the gun, or shown in Pose > Moves); false: not moved
bool viewGun(double g[6]) {
    for (int q = 0; q < 6; q++) g[q] = 0;
    AnimHands h;
    if (A.S && sim::animPlaying(*A.S)) h = sim::animHandsNow(*A.S);
    else if (A.posing && A.moveShow) {
        const Animation& an = moveShownAnim();
        if (an.keys.empty()) return false;
        h = animAt(A.design, an, A.moveT);
    } else return false;
    for (int q = 0; q < 6; q++) g[q] = h.gun[q];
    return gunMoved(g);
}
// (0.10.41) the move's hands now (what they hold, the ramrod, the cylinder swung out, where the eyes look): playing on
// the gun, or shown in Pose > Moves; false: no move
bool moveHandsNow(AnimHands& h) {
    if (A.S && sim::animPlaying(*A.S)) { h = sim::animHandsNow(*A.S); return true; }
    if (A.posing && A.moveShow) {
        const Animation& an = moveShownAnim();
        if (!an.keys.empty()) { h = animAt(A.design, an, A.moveT); return true; }
    }
    return false;
}
// the move as a matrix in the gun's drawing frame: turned about `pivot` (drawing units), then shifted
Matrix gunMoveMatrix(const double g[6], Vector3 pivot) {
    Matrix R = MatrixMultiply(MatrixMultiply(MatrixRotateX((float)(g[5] * DEG2RAD)), MatrixRotateZ((float)(g[3] * DEG2RAD))), MatrixRotateY((float)(-g[4] * DEG2RAD)));
    return MatrixMultiply(MatrixMultiply(MatrixMultiply(MatrixTranslate(-pivot.x, -pivot.y, -pivot.z), R), MatrixTranslate(pivot.x, pivot.y, pivot.z)),
                          MatrixTranslate((float)g[0] * U, (float)g[1] * U, (float)g[2] * U));
}
// The hand that dragging edits: the hold's (0 firing, 1 support, 2 butt)
HandHold* editHand(int which) {
    auto& P = A.design.pose;
    return which == 0 ? &P.firing : which == 1 ? &P.support : &P.butt;
}

void poseApplyRig();   // (below) the shoulders and arm lengths: the mannequin's, or your character's
void stancePocketNow(double out[3]);   // (below) the shoulder pocket as the body takes up the gun: body frame mm from the eye

// ---------------------------------------------------------------- the body
// Body frame, millimetres: forward, up, right, from the aiming (right) eye. A grown man, roughly.
bool gTriggerOn = true;   // (the range: the trigger finger goes on the trigger while aiming or firing, else along the frame)
int gFPStance = STANCE_STAND;   // (the range: how you're down: standing, crouched (kneeling) or prone)
bool gFPRested = false;
namespace {
constexpr double UPPER_ARM = 320, FOREARM = 290;
struct Frame { Vector3 o, f, u, r; };
const Color SKIN{212, 168, 138, 255}, SHIRT{72, 86, 78, 255}, MUFF{44, 48, 52, 255}, MUFF2{196, 120, 46, 255}, STRAIN{224, 92, 78, 255};

BodyHold cur() { return holdOf(A.design, A.poseHold); }
BodyHold& editable() {
    BodyHold& h = A.design.pose.hold[A.poseHold];
    if (!h.set) { h = holdOf(A.design, A.poseHold); h.set = true; }
    return h;
}
Vector3 eyeWorld(const BodyHold& h) { return W3(h.eye, (float)h.eyeZ * U); }
bool gFP = false;     // drawing the arms in first person (the range): the body frame is the player's own, the gun unmoved
Frame gFPFrame;
}
int poseStanceKind() { return gFP ? gFPStance : A.poseStance; }
bool poseRestedProne() { return poseStanceKind() == STANCE_PRONE && (gFP ? gFPRested : A.poseRested) && A.design.pose.butt.on; }
namespace {
Frame bodyFrame() {
    poseApplyRig();
    if (gFP) return gFPFrame;
    BodyHold h = cur();
    double y = h.yaw * DEG2RAD;
    return {eyeWorld(h), {(float)std::cos(y), 0, (float)std::sin(y)}, {0, 1, 0}, {-(float)std::sin(y), 0, (float)std::cos(y)}};
}
Vector3 bp(const Frame& F, double f, double u, double r) {
    return Vector3Add(F.o, Vector3Scale(Vector3Add(Vector3Add(Vector3Scale(F.f, (float)f), Vector3Scale(F.u, (float)u)), Vector3Scale(F.r, (float)r)), U));
}
Vector3 pocketPt(const Frame& F) { double p[3]; stancePocketNow(p); return bp(F, p[0], p[1], p[2]); }   // (the body's own, 0.10.28)
Vector3 gunPt(V2 mm, double zmm) { return Vector3Transform(W3(mm, (float)zmm * U), poseGunMatrix()); }
double partZ(const std::string& id) { int i = A.design.bodyIndex(id); return i >= 0 ? A.design.bodies[i].z : 0; }


// the arms' lengths (mm): the mannequin's, or the player's character's
double gUpperArm[2] = {UPPER_ARM, UPPER_ARM}, gForearm[2] = {FOREARM, FOREARM};   // [0] right (firing), [1] left
struct Arm { Vector3 s, e, w; double shortBy = 0; };
// Two bones from the shoulder to the wrist. The elbow points along `pole`, swung round the shoulder-wrist line by
// `elbowDeg` (+ up). An arm that's short first pushes its shoulder forward toward the hand (up to 70 mm), as people do.
Arm reach(Vector3 s, Vector3 target, Vector3 pole, double elbowDeg = 0, Vector3 up = {0, 1, 0}, int armIdx = 0) {
    Arm A_{s, s, target, 0};
    float L1 = (float)gUpperArm[armIdx] * U, L2 = (float)gForearm[armIdx] * U;
    Vector3 d = Vector3Subtract(target, s);
    float dist = Vector3Length(d);
    if (dist < 1e-4f) return A_;
    if (dist > L1 + L2 - 1e-3f) {   // the shoulder comes forward
        float push = std::min(dist - (L1 + L2) + 1e-3f, 70.f * U);
        s = Vector3Add(s, Vector3Scale(d, push / dist));
        A_.s = s;
        d = Vector3Subtract(target, s);
        dist = Vector3Length(d);
    }
    Vector3 dir = Vector3Scale(d, 1 / dist);
    if (dist > L1 + L2 - 1e-3f) { A_.shortBy = (dist - (L1 + L2)) / U; dist = L1 + L2 - 1e-3f; A_.w = Vector3Add(s, Vector3Scale(dir, dist)); }
    float a = (L1 * L1 - L2 * L2 + dist * dist) / (2 * dist), h = std::sqrt(std::max(0.f, L1 * L1 - a * a));
    Vector3 p = Vector3Subtract(pole, Vector3Scale(dir, Vector3DotProduct(pole, dir)));
    if (Vector3Length(p) < 1e-5f) p = {0, -1, 0};
    p = Vector3Normalize(p);
    if (elbowDeg != 0) {   // swung round the shoulder-wrist line, + toward up
        float sg = Vector3DotProduct(Vector3CrossProduct(dir, p), up) >= 0 ? 1.f : -1.f;
        p = Vector3RotateByAxisAngle(p, dir, sg * (float)(elbowDeg * DEG2RAD));
    }
    A_.e = Vector3Add(Vector3Add(s, Vector3Scale(dir, a)), Vector3Scale(p, h));
    return A_;
}
// (the hand's frame on the gun: core hand.cpp handFrame, from the design being edited)
HandFrame handFrame(const HandHold& h, int side) { return ::handFrame(A.design, h, side); }
// a hand's frame in the world: a point in hand space (mm) is o + x p.x + y p.y + z p.z
struct WF { Vector3 o, x, y, z; };
Vector3 handPt(const WF& f, HV p) {
    return Vector3Add(f.o, Vector3Add(Vector3Scale(f.x, (float)p.x), Vector3Add(Vector3Scale(f.y, (float)p.y), Vector3Scale(f.z, (float)p.z))));
}
WF worldFrame(const HandFrame& f) {
    auto G = [](HV p) { return gunPt({p.x, p.y}, p.z); };
    Vector3 o = G(f.o);
    return {o, Vector3Subtract(G({f.o.x + f.X.x, f.o.y + f.X.y, f.o.z + f.X.z}), o), Vector3Subtract(G({f.o.x + f.Y.x, f.o.y + f.Y.y, f.o.z + f.Y.z}), o),
            Vector3Subtract(G({f.o.x + f.Z.x, f.o.y + f.Z.y, f.o.z + f.Z.z}), o)};
}
// The finger handles: 20 + digit is a fingertip; 40 + digit x 2 + joint a knuckle (0 the one past the base, 1 the next)
bool fingerId(int id, int& digit, int& seg) {
    if (id >= 20 && id < 20 + DIGIT_COUNT) { digit = id - 20; seg = 2; return true; }
    if (id >= 40 && id < 40 + DIGIT_COUNT * 2) { digit = (id - 40) / 2; seg = (id - 40) % 2; return true; }
    return false;
}
bool isFinger(int id) { int d, s; return fingerId(id, d, s); }
struct HandGeo { bool on = false; Vector3 c, wrist; WF f; std::vector<HandBone> bones; DigitPose dg[DIGIT_COUNT]; };
static bool triggerFingerOn() { return gFP ? gTriggerOn : A.poseHold == HOLD_AIM; }
void finishGeo(HandGeo& g, const HandHold& h, int side) {
    DigitPose* dg = g.dg;
    digitsOf(h, side > 0 ? "firing" : "support", dg, &A.design, triggerFingerOn());
    g.bones = handBones(dg);
    g.c = handPt(g.f, {0, 0, 0});
    g.wrist = handPt(g.f, handWrist());
}
HandGeo handGeo(const HandHold& h, int side) {   // a hand on the gun
    HandGeo g;
    if (!h.on) return g;
    g.f = worldFrame(handFrame(h, side));
    g.on = true;
    finishGeo(g, h, side);
    return g;
}
void capsule(Vector3 a, Vector3 b, float r, Color c) { drawCyl(a, b, r, c); drawSphereLit(a, r, c); drawSphereLit(b, r, c); }

// ---- the hand: the characters' Blender-made hand (core charmesh "hand"), its finger bones bent to the pose. Hand space
// -> the world is the hand's frame; a mirrored frame (the left hand) is drawn with culling off.
charmesh::Xf handWorldXf(const WF& f) {
    double o[3] = {f.o.x, f.o.y, f.o.z}, x[3] = {f.x.x, f.x.y, f.x.z}, y[3] = {f.y.x, f.y.y, f.y.z}, z[3] = {f.z.x, f.z.y, f.z.z};
    return charmesh::frameXf(o, x, y, z);
}
// the forearm's way from the wrist, in hand space
HV armDirOf(const WF& f, Vector3 elbow) {
    Matrix M{f.x.x, f.y.x, f.z.x, f.o.x, f.x.y, f.y.y, f.z.y, f.o.y, f.x.z, f.y.z, f.z.z, f.o.z, 0, 0, 0, 1};
    Vector3 l = Vector3Transform(elbow, MatrixInvert(M));
    HV w = handWrist(), d{l.x - w.x, l.y - w.y, l.z - w.z};
    double len = std::sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
    return len > 1 ? HV{d.x / len, d.y / len, d.z / len} : HV{-1, 0, 0};
}
void drawHandSkin(const HandGeo& g, Color c, int picked, int slot, Vector3 elbow) {
    (void)picked; (void)slot;
    drawHandModel(handWorldXf(g.f), g.dg, armDirOf(g.f, elbow), c);
}

// ---- the mannequin's shapes: smooth tubes through rings (each a rounded-square section: a half-width across, a
// half-depth front to back), in millimetres. Built once.
struct Ring { float y, cx, a, b; };   // height (or length along a limb, 0..1), forward offset, half-width, half-depth
Mesh loft(const std::vector<Ring>& R, float p, int seg = 28, bool caps = true) {
    int n = (int)R.size();
    std::vector<Vector3> P((size_t)n * seg);
    for (int i = 0; i < n; i++)
        for (int j = 0; j < seg; j++) {
            float th = 2 * PI * j / seg, c = std::cos(th), s = std::sin(th);
            float x = R[i].b * (c < 0 ? -1 : 1) * std::pow(std::fabs(c), 2 / p), z = R[i].a * (s < 0 ? -1 : 1) * std::pow(std::fabs(s), 2 / p);
            P[(size_t)i * seg + j] = {R[i].cx + x, R[i].y, z};
        }
    auto at = [&](int i, int j) { return P[(size_t)std::clamp(i, 0, n - 1) * seg + ((j % seg) + seg) % seg]; };
    auto nrm = [&](int i, int j) {
        Vector3 t1 = Vector3Subtract(at(i, j + 1), at(i, j - 1)), t2 = Vector3Subtract(at(i + 1, j), at(i - 1, j));
        Vector3 nn = Vector3Normalize(Vector3CrossProduct(t1, t2));
        Vector3 out = Vector3Subtract(at(i, j), Vector3{R[i].cx, R[i].y, 0});
        return Vector3DotProduct(nn, out) < 0 ? Vector3Negate(nn) : nn;
    };
    struct Vtx { Vector3 p, n; };
    std::vector<Vtx> V;
    auto tri = [&](Vtx a, Vtx b, Vtx c) {   // wound so the face looks outward
        Vector3 f = Vector3CrossProduct(Vector3Subtract(b.p, a.p), Vector3Subtract(c.p, a.p));
        if (Vector3DotProduct(f, Vector3Add(Vector3Add(a.n, b.n), c.n)) < 0) std::swap(b, c);
        V.push_back(a); V.push_back(b); V.push_back(c);
    };
    for (int i = 0; i + 1 < n; i++)
        for (int j = 0; j < seg; j++) {
            Vtx a{at(i, j), nrm(i, j)}, b{at(i, j + 1), nrm(i, j + 1)}, c{at(i + 1, j + 1), nrm(i + 1, j + 1)}, d{at(i + 1, j), nrm(i + 1, j)};
            tri(a, b, c); tri(a, c, d);
        }
    for (int e = 0; e < (caps ? 2 : 0); e++) {   // flat caps at both ends
        int i = e ? n - 1 : 0;
        Vector3 cn{0, e ? 1.f : -1.f, 0};
        Vtx m{{R[i].cx, R[i].y, 0}, cn};
        for (int j = 0; j < seg; j++) tri(m, Vtx{at(i, j), cn}, Vtx{at(i, j + 1), cn});
    }
    Mesh m{};
    m.vertexCount = (int)V.size(); m.triangleCount = m.vertexCount / 3;
    m.vertices = (float*)MemAlloc(m.vertexCount * 3 * sizeof(float));
    m.normals = (float*)MemAlloc(m.vertexCount * 3 * sizeof(float));
    m.texcoords = (float*)MemAlloc(m.vertexCount * 2 * sizeof(float));
    for (int k = 0; k < m.vertexCount; k++) {
        m.vertices[k * 3] = V[k].p.x; m.vertices[k * 3 + 1] = V[k].p.y; m.vertices[k * 3 + 2] = V[k].p.z;
        m.normals[k * 3] = V[k].n.x; m.normals[k * 3 + 1] = V[k].n.y; m.normals[k * 3 + 2] = V[k].n.z;
        m.texcoords[k * 2] = 0; m.texcoords[k * 2 + 1] = 0;
    }
    UploadMesh(&m, false);
    return m;
}
struct Shapes { bool ok = false; Mesh torso, upper, sleeve, fore, neck; };
Shapes& shapes() {
    static Shapes S;
    if (S.ok) return S;
    // the torso, from the base of the neck down to the hips, centred across under the head (body frame: x forward, y up)
    S.torso = loft({{-150, -105, 58, 52}, {-182, -118, 118, 74}, {-212, -128, 165, 98}, {-250, -132, 178, 116}, {-330, -128, 168, 121},
                    {-420, -134, 150, 108}, {-500, -141, 137, 98}, {-575, -147, 148, 103}, {-645, -150, 152, 100}, {-672, -150, 140, 88}}, 2.6f, 36);
    // limbs: 0..1 along their length, round
    S.upper = loft({{0, 0, 50, 50}, {0.15f, 0, 52, 52}, {0.4f, 0, 46, 46}, {0.7f, 0, 40, 40}, {1, 0, 35, 35}, {1.07f, 0, 30, 30}, {1.11f, 0, 18, 18}}, 2, 28, true);
    S.sleeve = loft({{-0.02f, 0, 58, 58}, {0.3f, 0, 55, 55}, {0.55f, 0, 51, 51}}, 2);
    S.fore = loft({{-0.11f, 0, 18, 18}, {-0.07f, 0, 30, 30}, {0, 0, 35, 35}, {0.2f, 0, 40, 40}, {0.5f, 0, 35, 35}, {0.85f, 0, 28, 28}, {1, 0, 25, 25}}, 2, 28, true);
    S.neck = loft({{0, 0, 50, 46}, {0.6f, 0, 52, 48}, {1, 0, 60, 54}}, 2);
    S.ok = true;
    return S;
}
// a limb shape from a to b (its rings round, so any turn about its length will do)
void limb(const Mesh& m, Vector3 a, Vector3 b, Color c) {
    Vector3 d = Vector3Subtract(b, a);
    float len = Vector3Length(d);
    if (len < 1e-6f) return;
    Vector3 y = Vector3Scale(d, 1 / len), ref = std::fabs(y.y) < 0.9f ? Vector3{0, 1, 0} : Vector3{1, 0, 0};
    Vector3 x = Vector3Normalize(Vector3CrossProduct(ref, y)), z = Vector3CrossProduct(x, y);
    drawMesh(m, Matrix{x.x * U, d.x, z.x * U, a.x, x.y * U, d.y, z.y * U, a.y, x.z * U, d.z, z.z * U, a.z, 0, 0, 0, 1}, c);
}
}  // namespace

// the gun as the hold has it, before any animation moves it: the muzzle dropped about the butt (in the shoulder), or the
// firing hand, or the eye
static Matrix holdGunMatrix() {
    BodyHold h = cur();
    const Pose& P = A.design.pose;
    Vector3 e = P.butt.on ? W3(P.butt.at, (float)partZ(P.butt.part) * U) : P.firing.on ? W3(P.firing.at, (float)partZ(P.firing.part) * U) : eyeWorld(h);
    return MatrixMultiply(MatrixMultiply(MatrixTranslate(-e.x, -e.y, -e.z), MatrixRotateZ((float)(-h.tilt * DEG2RAD))), MatrixTranslate(e.x, e.y, e.z));
}
Matrix poseGunMatrix() {  // the muzzle drops about the butt (in the shoulder), or the firing hand, or the eye
    if (gFP) return MatrixIdentity();   // (first person: the range has already placed the gun, animation and all)
    const Pose& P = A.design.pose;
    Matrix M = holdGunMatrix();
    double g[6];
    if (viewGun(g)) {   // an animation moving the gun: about the firing hand where it's held in the hold
        BodyHold h = cur();
        Vector3 e = P.butt.on ? W3(P.butt.at, (float)partZ(P.butt.part) * U) : P.firing.on ? W3(P.firing.at, (float)partZ(P.firing.part) * U) : eyeWorld(h);
        Vector3 pv = P.firing.on ? W3(P.firing.at, (float)partZ(P.firing.part) * U) : e;
        M = MatrixMultiply(M, gunMoveMatrix(g, Vector3Transform(pv, M)));
    }
    return M;
}

void poseDefaultHands() {
    auto& P = A.design.pose;
    if (P.firing.on) return;
    if (autoHolds(A.design)) return;   // (0.10.29: held the usual way for its shape)
    const auto& br = A.design.breech;
    V2 c{0, 0};
    if (br.on && br.hasFace) c = {br.face.x - 40, br.face.y + 45};
    else if (!A.design.bodies.empty()) c = centroidOf(A.design.bodies[0]);
    P.firing.on = true; P.firing.at = c; P.firing.angle = defaultHandAngle("firing");
    for (int i = (int)A.design.bodies.size() - 1; i >= 0; i--)
        if (sim::inPoly(c.x, c.y, A.design.bodies[i].pts)) { P.firing.part = A.design.bodies[i].id; break; }
    if (P.firing.part.empty() && !A.design.bodies.empty()) P.firing.part = A.design.bodies[0].id;
}

void poseView() {
    Frame F = bodyFrame();
    Vector3 chest = bp(F, -60, -220, -32);
    A.target = Vector3Lerp(chest, W3({A.design.pose.firing.at.x, A.design.pose.firing.at.y}, 0), 0.35f);
    A.ortho = false;
    A.dist = 1900 * U;
    A.yaw = 0.95f; A.pitch = 0.22f;
}

void enterPose() {
    A.posing = true;
    A.running = false;
    poseDefaultHands();
    poseView();
}
void leavePose() { A.posing = false; A.poseDrag = -1; fitView(); }

// The shoulders (body frame mm): the mannequin's, or the character's
double gShoulder[2][3] = {{-140, -215, 153}, {-140, -215, -217}};

// ---- (0.10.28, the owner's: "why does she put it to her face like that?") the body takes up the gun: it leans in,
// the neck and head bend the cheek down onto the stock and turn the face down the bore, the firing shoulder comes up
// into the butt (core stance.cpp). Worked out for the hold as posed: an animation moving the gun doesn't bend the body.
namespace {
Frame holdFrame() {   // the body's frame as the hold puts it (bodyFrame without first person or the rig)
    BodyHold h = cur();
    double y = h.yaw * DEG2RAD;
    return {eyeWorld(h), {(float)std::cos(y), 0, (float)std::sin(y)}, {0, 1, 0}, {-(float)std::sin(y), 0, (float)std::cos(y)}};
}
// what the gun asks: the butt plate's line (the stock's back edge through the butt's spot, along its line, in from its
// ends), in the body's frame from the eye
// a point on the gun (mm, its drawing z) in the hold's body frame: mm forward, up and right of the eye
void toHold(V2 mm, float z, double out[3]) {
    Frame F = holdFrame();
    Vector3 w = Vector3Subtract(Vector3Transform(W3(mm, z), holdGunMatrix()), F.o);
    out[0] = Vector3DotProduct(w, F.f) / U; out[1] = Vector3DotProduct(w, F.u) / U; out[2] = Vector3DotProduct(w, F.r) / U;
}
StanceAim stanceAimNow() {
    StanceAim a;
    BodyHold h = cur();
    a.yaw = h.yaw;
    a.cheek = A.poseHold != HOLD_HIGH;   // (at high ready the head is up, the gun off the face)
    a.kind = A.poseHold == HOLD_AIM ? poseStanceKind() : STANCE_STAND;   // (down low only while aiming: the readies stand)
    a.style = pistolStyle(A.design);
    const Pose& P = A.design.pose;
    a.butt = P.butt.on;
    for (int k = 0; k < 2; k++) {   // each hand on the gun: its wrist (an arm too short for it brings the shoulder forward)
        const HandHold& hh = k == 0 ? P.firing : P.support;
        if (!hh.on || hh.free) continue;
        HandFrame f = handFrame(hh, k == 0 ? 1 : -1);
        HV hw = handWrist();
        const double gx = f.o.x + f.X.x * hw.x + f.Y.x * hw.y + f.Z.x * hw.z, gy = f.o.y + f.X.y * hw.x + f.Y.y * hw.y + f.Z.y * hw.z;
        const double gz = f.o.z + f.X.z * hw.x + f.Y.z * hw.y + f.Z.z * hw.z;
        a.hand[k] = true;
        toHold({gx, gy}, (float)gz * U, a.wrist[k]);
    }
    if (!a.butt) return a;
    const double ang = P.butt.angle * DEG2RAD, dx = std::cos(ang), dy = std::sin(ang);
    double t0 = -25, t1 = 25;
    int k = A.design.bodyIndex(P.butt.part);
    if (k >= 0) {
        double lo = 1e9, hi = -1e9;
        for (const V2& q : outlineOf(A.design.bodies[k])) {
            double rx = q.x - P.butt.at.x, ry = q.y - P.butt.at.y;
            if (std::fabs(-rx * dy + ry * dx) < 12) { double al = rx * dx + ry * dy; lo = std::min(lo, al); hi = std::max(hi, al); }
        }
        if (hi - lo > 30) { t0 = std::min(0.0, lo + 12); t1 = std::max(0.0, hi - 12); }
    }
    const float z = (float)partZ(P.butt.part) * U;
    toHold({P.butt.at.x + dx * t0, P.butt.at.y + dy * t0}, z, a.buttA);
    toHold({P.butt.at.x + dx * t1, P.butt.at.y + dy * t1}, z, a.buttB);
    return a;
}
// the plain mannequin bends as a grown man would: the character maker's man stands in for the sums
const NpcDef& standIn() {
    static NpcDef n = [] { CharLook L; L.on = true; L.body = "male"; return characterFromLook(L); }();
    return n;
}
struct StanceNow {
    std::string key;
    Stance st;
    std::vector<NpcBoneAt> P, P0;   // the body bent so, and standing (its own frame, mm)
    double eye[3] = {0, 0, 0}, eye0[3] = {0, 0, 0}, rs = 1;
    double pocket[3] = {0, 0, 0};   // body frame, mm from the eye
};
double fingerprint(const NpcDef& n) {
    double f = (double)n.bones.size();
    for (const NpcBone& b : n.bones) f += b.len * 1.3 + b.r0 * 1.7 + b.r1 * 1.9 + b.side * 2.3 + b.at * 3.7 + b.fwd * 4.1 + b.bend * 5.3 + b.turn * 7.1 + b.twist * 11.3 + b.depth * 13.7;
    return f;
}
const StanceNow& stanceNow(const NpcDef& n) {
    static StanceNow S[2];   // (your character, and the mannequin's stand-in)
    StanceNow& c = S[&n == &standIn() ? 1 : 0];
    StanceAim a = stanceAimNow();
    if (&n == &standIn()) a.arm[0] = a.arm[1] = UPPER_ARM + FOREARM;   // (the mannequin's own arms)
    char k[600];
    std::snprintf(k, sizeof k, "%.6f|%d|%d|%d|%d|%d|%.2f|%.2f %.2f %.2f|%.2f %.2f %.2f|%d %.1f %.1f %.1f|%d %.1f %.1f %.1f", fingerprint(n), A.poseHold, a.kind, a.style,
                  (int)a.butt, (int)a.cheek, a.yaw, a.buttA[0], a.buttA[1], a.buttA[2], a.buttB[0], a.buttB[1], a.buttB[2],
                  (int)a.hand[0], a.wrist[0][0], a.wrist[0][1], a.wrist[0][2], (int)a.hand[1], a.wrist[1][0], a.wrist[1][1], a.wrist[1][2]);
    if (c.key == k) return c;
    c.key = k;
    c.st = solveStance(n, a);
    NpcDef m = npcStanced(n, c.st);
    c.P = npcPose(m);
    c.P0 = npcPose(n);
    stanceEye(m, c.P, c.eye);
    stanceEye(n, c.P0, c.eye0);
    c.rs = stanceSide(n);
    stancePocketFromEye(n, c.st, c.pocket);
    return c;
}
// (the mannequin) a stand-in bone's move from standing to bent, as a transform of body-frame mm about the eye
Matrix standInMove(const char* bone) {
    const NpcDef& n = standIn();
    const StanceNow& S = stanceNow(n);
    int i = -1;
    for (int q = 0; q < (int)n.bones.size(); q++) if (n.bones[q].name == bone) { i = q; break; }
    if (i < 0) return MatrixIdentity();
    const NpcBoneAt &b0 = S.P0[i], &b1 = S.P[i];
    const double rs = S.rs;
    // body (f, u, r) <-> its frame (x, y, z): f = z, u = y, r = x rs
    auto toB = [&](const double v[3], double o[3]) { o[0] = v[2]; o[1] = v[1]; o[2] = v[0] * rs; };
    double R[3][3];   // b1's frame times b0's undone, in its own frame
    for (int r = 0; r < 3; r++)
        for (int c2 = 0; c2 < 3; c2++) R[r][c2] = b1.x[r] * b0.x[c2] + b1.y[r] * b0.y[c2] + b1.z[r] * b0.z[c2];
    double M[3][3];   // in the body frame: B R B^-1 (B^-1 (f, u, r) = (r rs, u, f))
    for (int c2 = 0; c2 < 3; c2++) {
        double e[3] = {0, 0, 0}, v[3], w[3], o[3];
        e[c2] = 1;
        v[0] = e[2] * rs; v[1] = e[1]; v[2] = e[0];
        for (int r = 0; r < 3; r++) w[r] = R[r][0] * v[0] + R[r][1] * v[1] + R[r][2] * v[2];
        toB(w, o);
        for (int r = 0; r < 3; r++) M[r][c2] = o[r];
    }
    double d[3], w[3], t[3];
    for (int r = 0; r < 3; r++) d[r] = S.eye0[r] - b0.a[r];
    for (int r = 0; r < 3; r++) w[r] = R[r][0] * d[0] + R[r][1] * d[1] + R[r][2] * d[2] + b1.a[r] - S.eye[r];
    toB(w, t);
    return Matrix{(float)M[0][0], (float)M[0][1], (float)M[0][2], (float)t[0], (float)M[1][0], (float)M[1][1], (float)M[1][2], (float)t[1],
                  (float)M[2][0], (float)M[2][1], (float)M[2][2], (float)t[2], 0, 0, 0, 1};
}
}  // namespace

// ---- your character in place of the mannequin: its body as it stands, placed so its aiming (right) eye is the
// pose's eye; its arms reach for the hands with its own shoulders and lengths
struct CharFit {
    bool ok = false;
    const NpcDef* n = nullptr;
    std::vector<NpcBoneAt> P;    // standing (NPC frame, mm: y up, facing +z)
    double eye[3] = {0, 0, 0};
    double rs = 1;               // +1: its right is +x
    int upper[2] = {-1, -1}, fore[2] = {-1, -1}, hand[2] = {-1, -1};   // [0] right, [1] left
};
static CharFit charFit() {
    CharFit c;
    if (!CFG.poseCharacter) return c;
    const NpcDef* n = playerCharacter();
    if (!n) return c;
    auto find = [&](const char* nm) { for (int i = 0; i < (int)n->bones.size(); i++) if (n->bones[i].name == nm) return i; return -1; };
    int head = find("Head");
    c.upper[0] = find("Upper arm (right)"); c.upper[1] = find("Upper arm (left)");
    c.fore[0] = find("Forearm (right)"); c.fore[1] = find("Forearm (left)");
    c.hand[0] = find("Hand (right)"); c.hand[1] = find("Hand (left)");
    if (head < 0 || c.upper[0] < 0 || c.upper[1] < 0 || c.fore[0] < 0 || c.fore[1] < 0) return c;
    c.n = n;
    const StanceNow& S = stanceNow(*n);   // (bent to take up the gun; its eye where the bent head has it)
    c.P = S.P;
    c.rs = c.P[c.upper[0]].a[0] >= c.P[c.upper[1]].a[0] ? 1 : -1;
    for (int q = 0; q < 3; q++) c.eye[q] = S.eye[q];
    c.ok = true;
    return c;
}
void stancePocketNow(double out[3]) {
    CharFit c = charFit();
    const StanceNow& S = stanceNow(c.ok ? *c.n : standIn());
    for (int q = 0; q < 3; q++) out[q] = S.pocket[q];
}
const Stance& poseStance() { CharFit c = charFit(); return stanceNow(c.ok ? *c.n : standIn()).st; }
// a point / a direction of its own frame, in the pose's body frame (forward, up, right of the eye)
static void toBody(const CharFit& c, const double q[3], double out[3]) { out[0] = q[2] - c.eye[2]; out[1] = q[1] - c.eye[1]; out[2] = (q[0] - c.eye[0]) * c.rs; }
static Vector3 charPt(const Frame& F, const CharFit& c, const double q[3]) { double b[3]; toBody(c, q, b); return bp(F, b[0], b[1], b[2]); }
static Vector3 charDir(const Frame& F, const CharFit& c, const double v[3]) {
    return Vector3Add(Vector3Scale(F.f, (float)v[2]), Vector3Add(Vector3Scale(F.u, (float)v[1]), Vector3Scale(F.r, (float)(v[0] * c.rs))));
}
void poseApplyRig() {
    CharFit c = charFit();
    if (!c.ok) {
        const double s0[2][3] = {{-140, -215, 153}, {-140, -215, -217}};
        for (int k = 0; k < 2; k++) {   // (carried as the stand-in's shoulders are by the stance)
            Vector3 v = Vector3Transform({(float)s0[k][0], (float)s0[k][1], (float)s0[k][2]}, standInMove(k == 0 ? "Upper arm (right)" : "Upper arm (left)"));
            gShoulder[k][0] = v.x; gShoulder[k][1] = v.y; gShoulder[k][2] = v.z;
        }
        gUpperArm[0] = gUpperArm[1] = UPPER_ARM; gForearm[0] = gForearm[1] = FOREARM;
        return;
    }
    for (int k = 0; k < 2; k++) {
        toBody(c, c.P[c.upper[k]].a, gShoulder[k]);
        gUpperArm[k] = c.n->bones[c.upper[k]].len;
        gForearm[k] = c.n->bones[c.fore[k]].len;
    }
}
static Matrix boneM(Vector3 o, Vector3 X, Vector3 Y, Vector3 Z) {   // (X, Y, Z already scaled to world units per mm)
    return Matrix{X.x, Y.x, Z.x, o.x, X.y, Y.y, Z.y, o.y, X.z, Y.z, Z.z, o.z, 0, 0, 0, 1};
}
static Vector3 shoulderPt(const Frame& F, bool right) { const double* s = gShoulder[right ? 0 : 1]; return bp(F, s[0], s[1], s[2]); }
static Vector3 elbowPole(const Frame& F, bool right, const HandHold& h) {
    double p[3];
    if (!right && !h.on && !h.free) {   // (0.10.37) a pistol stance rests the free hand: its elbow out (on the hip) or down
        const Stance& st = poseStance();
        if (st.offOn) return Vector3Add(Vector3Scale(F.f, (float)st.offPole[0]), Vector3Add(Vector3Scale(F.u, (float)st.offPole[1]), Vector3Scale(F.r, (float)st.offPole[2])));
    }
    ::elbowPole(h, right ? 1 : -1, p, A.design.pose.butt.on, A.poseHold == HOLD_AIM ? poseStanceKind() : STANCE_STAND);
    return Vector3Add(Vector3Scale(F.f, (float)p[0]), Vector3Add(Vector3Scale(F.u, (float)p[1]), Vector3Scale(F.r, (float)p[2])));
}
// where a hand off the gun goes: placed, or hanging at the side
static Vector3 offGunWrist(const Frame& F, const HandHold& h, bool right) {
    if (h.free) return bp(F, h.pos[0], h.pos[1], h.pos[2]);
    if (!right) {   // (0.10.37) where a pistol stance rests it: a fist on the hip, or held at the chest
        const Stance& st = poseStance();
        if (st.offOn) return bp(F, st.off[0], st.off[1], st.off[2]);
    }
    const double* s = gShoulder[right ? 0 : 1];
    return bp(F, s[0] + 30, s[1] - 555, s[2] + (right ? 22 : -22));
}
// which way round a hand is built (its frame's handedness), so a hand off the gun matches the same hand on it
static float handedness(int side) {
    const HandHold& h = side > 0 ? A.design.pose.firing : A.design.pose.support;
    if (h.on) { WF f = worldFrame(handFrame(h, side)); return Vector3DotProduct(f.x, Vector3CrossProduct(f.y, f.z)) >= 0 ? 1.f : -1.f; }
    return (float)-side;
}
// a hand off the gun: its fingers carry on from the forearm, the palm turned toward the body, rolled by its twist
static HandGeo freeGeo(const Frame& F, const HandHold& h, int side, const Arm& a) {
    HandGeo g;
    g.on = true;
    Vector3 X = Vector3Normalize(Vector3Subtract(a.w, a.e));
    Vector3 Y0 = side > 0 ? Vector3Negate(F.r) : F.r;
    Vector3 Y = Vector3Subtract(Y0, Vector3Scale(X, Vector3DotProduct(X, Y0)));
    if (Vector3Length(Y) < 1e-4f) Y = F.f;
    Y = Vector3Normalize(Y);
    if (h.twist != 0) Y = Vector3RotateByAxisAngle(Y, X, (float)(h.twist * DEG2RAD));
    Vector3 Z = Vector3CrossProduct(X, Y);
    if (handedness(side) < 0) Z = Vector3Negate(Z);
    g.f = {{0, 0, 0}, Vector3Scale(X, U), Vector3Scale(Y, U), Vector3Scale(Z, U)};
    HV hw = handWrist();
    g.f.o = Vector3Subtract(a.w, Vector3Add(Vector3Scale(g.f.x, (float)hw.x), Vector3Add(Vector3Scale(g.f.y, (float)hw.y), Vector3Scale(g.f.z, (float)hw.z))));
    finishGeo(g, h, side);
    return g;
}
struct Limb { Arm arm; HandGeo g; };
static Limb limbFor(const Frame& F, const HandHold& h, int side) {
    bool right = side > 0;
    Limb L;
    if (h.on) {
        L.g = handGeo(h, side);
        L.arm = reach(shoulderPt(F, right), L.g.wrist, elbowPole(F, right, h), h.elbow, F.u, right ? 0 : 1);
    } else {
        L.arm = reach(shoulderPt(F, right), offGunWrist(F, h, right), elbowPole(F, right, h), h.elbow, F.u, right ? 0 : 1);
        L.g = freeGeo(F, h, side, L.arm);
    }
    return L;
}
// a side's arm as shown: where its hand is, or (an animation taking it onto or off the gun) on its way between two
static Limb sideLimb(const Frame& F, const ViewHands& V, int k) {
    int side = k == 0 ? 1 : -1;
    const HandHold& h = k == 0 ? V.P.firing : V.P.support;
    if (V.u[k] < 0) return limbFor(F, h, side);
    Limb a = limbFor(F, V.from[k], side), b = limbFor(F, V.to[k], side);
    float u = (float)V.u[k];
    Limb L = u < 0.5f ? a : b;   // (the fingers: the nearer key's)
    auto lerp3 = [&](Vector3 p, Vector3 q) { return Vector3Lerp(p, q, u); };
    Vector3 wrist = lerp3(a.g.wrist, b.g.wrist);
    Vector3 X = Vector3Normalize(lerp3(a.g.f.x, b.g.f.x)), Y = lerp3(a.g.f.y, b.g.f.y);
    Y = Vector3Normalize(Vector3Subtract(Y, Vector3Scale(X, Vector3DotProduct(X, Y))));
    Vector3 Z = Vector3CrossProduct(X, Y);
    if (Vector3DotProduct(Z, lerp3(a.g.f.z, b.g.f.z)) < 0) Z = Vector3Negate(Z);
    L.g.f = {{0, 0, 0}, Vector3Scale(X, U), Vector3Scale(Y, U), Vector3Scale(Z, U)};
    HV hw = handWrist();
    L.g.f.o = Vector3Subtract(wrist, Vector3Add(Vector3Scale(L.g.f.x, (float)hw.x), Vector3Add(Vector3Scale(L.g.f.y, (float)hw.y), Vector3Scale(L.g.f.z, (float)hw.z))));
    L.g.c = handPt(L.g.f, {0, 0, 0}); L.g.wrist = wrist;
    double elbow = V.from[k].elbow + (V.to[k].elbow - V.from[k].elbow) * u;
    HandHold mid = u < 0.5f ? V.from[k] : V.to[k];   // (the elbow's way: the nearer key's hold)
    L.arm = reach(shoulderPt(F, side > 0), wrist, elbowPole(F, side > 0, mid), elbow, F.u, side > 0 ? 0 : 1);
    return L;
}

void poseFocusHand(int hand) {
    HandGeo g = sideLimb(bodyFrame(), viewHands(), hand == 0 ? 0 : 1).g;
    if (!g.on) return;
    A.poseHand = hand;
    A.target = g.c;
    A.dist = 420 * U;
    A.ortho = false;
    A.yaw = hand == 0 ? 0.6f : -2.4f;  // from the side the hand is on
    A.pitch = 0.25f;
}

PoseReport poseReport() {
    PoseReport R;
    Frame F = bodyFrame();
    const Pose P = viewPose();
    ViewHands V = viewHands();
    R.rightShort = sideLimb(F, V, 0).arm.shortBy;
    R.leftShort = sideLimb(F, V, 1).arm.shortBy;
    if (P.butt.on) {   // (how far the body's own pocket is left from the butt plate: the stance comes as close as a body can)
        R.buttOff = poseStance().miss;
        R.buttIn = R.buttOff < 25;
    }
    return R;
}


// a stripper clip in the support hand (a move's "clipin" / "strip" keys): pinched between the
// thumb and the index finger, its rounds hanging below it pointing down the bore, as many as are still on it
static int clipShown() {
    if (A.S && sim::animPlaying(*A.S)) return sim::clipInHand(*A.S);
    if (A.posing && A.moveShow) {
        if (clipSeatedAt(A.design, moveShownAnim(), A.moveT, nullptr, nullptr)) return -1;   // (0.10.45) in its guides (render.cpp)
        return clipAt(A.design, moveShownAnim(), A.moveT);
    }
    return -1;
}
static void drawHeldClip(const HandGeo& g, int left, double slide = -1) {
    if (!g.on || left < 0) return;
    HV th{0, 0, 0}, ix{0, 0, 0};
    int got = 0;
    for (auto& b : g.bones) {
        if (b.digit == DIGIT_THUMB && b.seg == 2) { th = b.b; got |= 1; }
        if (b.digit == DIGIT_INDEX && b.seg == 2) { ix = b.b; got |= 2; }
    }
    Vector3 pinch = got == 3 ? Vector3Lerp(handPt(g.f, th), handPt(g.f, ix), 0.5f) : g.c;
    const auto& br = A.design.breech;
    const Cartridge& c = br.cart;
    V2 dir{1, 0};
    if (br.on && br.hasFace && br.hasMuzzle) {
        double dx = br.muzzle.x - br.face.x, dy = br.muzzle.y - br.face.y, l = std::hypot(dx, dy);
        if (l > 1) dir = {dx / l, dy / l};
    }
    Vector3 o = gunPt({0, 0}, 0);
    Vector3 fwd = Vector3Normalize(Vector3Subtract(gunPt({dir.x * 100, dir.y * 100}, 0), o));
    Vector3 down = Vector3Subtract(gunPt({-dir.y * 100, dir.x * 100}, 0), o);   // (y is down in the gun's drawing)
    down = Vector3Normalize(Vector3Subtract(down, Vector3Scale(fwd, Vector3DotProduct(down, fwd))));
    if (Vector3DotProduct(down, Vector3Subtract(gunPt({0, 100}, 0), o)) < 0) down = Vector3Negate(down);
    int n = std::max(1, clipSizeOf(A.design));
    // (0.10.20) the clip: its thumb end just under the hand (where the thumb and finger hold it), the rims a little behind
    // the case heads; the model is the one seated over the magazine while it's stripped
    // (0.10.45) clear of the pinching thumb and index only: over the whole hand, a hand with its fingers up (over the
    // action, the clip about to go into its guides) put the clip below the palm and wrist, down inside the gun
    float under = -1e9f;
    for (auto& b : g.bones) {
        if (got == 3 && b.digit != DIGIT_THUMB && b.digit != DIGIT_INDEX) continue;
        for (HV q : {b.a, b.b}) under = std::max(under, Vector3DotProduct(Vector3Subtract(handPt(g.f, q), pinch), down) + (float)b.radius * U);
    }
    under = std::min(under, (float)(12 * U));
    Vector3 top = Vector3Add(pinch, Vector3Scale(fwd, (float)(-c.rimThick * 0.5) * U));
    if (under > 0) top = Vector3Add(top, Vector3Scale(down, under + 1 * U));
    drawStripperClip(top, fwd, down, n, left, c, slide, 18);
}
// (0.10.38) the fresh magazine in the support hand, from the pouch until it's pushed home: held where the hand holds it
// as it goes in (the "freshmag" key's hold), so it rides with the hand on the way. Before, the hand came back empty and
// the magazine appeared in the gun.
static void drawHeldMag(const HandGeo& g) {
    if (!g.on) return;
    const Animation* an = nullptr;
    double t = -1;
    const Design* D = &A.design;
    if (A.S && sim::animPlaying(*A.S)) { an = &A.S->anim; t = A.S->animT; D = &A.S->design; }
    else if (A.posing && A.moveShow) { an = &moveShownAnim(); t = A.moveT; }
    HandHold seat;
    if (!an || !freshMagAt(*an, t, &seat) || !seat.on) return;
    const BodyDef* mb = nullptr;
    for (auto& b : D->bodies) if (b.id == seat.part && b.magazine) { mb = &b; break; }
    if (!mb) return;
    // the magazine alone with the gun's breech (its rounds), kept while it's the same part
    static Design mini;
    static std::string miniKey;
    unsigned long long h = 1469598103934665603ULL;
    auto mix = [&](double v) { h = (h ^ (unsigned long long)std::llround(v * 100)) * 1099511628211ULL; };
    for (auto& q : mb->pts) { mix(q.x); mix(q.y); }
    mix(mb->thick); mix(mb->z); mix(mb->magCap); mix(mb->roundPath.size()); mix(mb->carves.size()); mix(mb->wear);
    std::string key = "heldmag|" + D->name + "|" + mb->id + "|" + mb->color + "|" + mb->texture + "|" + std::to_string(h) + "|" + D->breech.cart.name;
    if (key != miniKey) { mini = Design(); mini.name = key; mini.breech = D->breech; mini.bodies.push_back(*mb); miniKey = key; }
    auto toM = [](const WF& f) { return Matrix{f.x.x, f.y.x, f.z.x, f.o.x, f.x.y, f.y.y, f.z.y, f.o.y, f.x.z, f.y.z, f.z.z, f.o.z, 0, 0, 0, 1}; };
    // (0.10.45) the support hand's own frame (side -1: as a right hand it was mirrored, 4-6 cm off the real hand), and the
    // model from its middle (buildPartMesh makes it about its centroid) to where the magazine sits in the gun: without
    // it the magazine was drawn at the gun's origin, behind the slide, whatever the hand did
    WF seatF = worldFrame(handFrame(seat, -1));
    V2 cm = centroidOf(*mb);
    Matrix seated = MatrixMultiply(MatrixTranslate((float)cm.x * U, -(float)cm.y * U, (float)mb->z * U), poseGunMatrix());
    Matrix W = MatrixMultiply(MatrixMultiply(seated, MatrixInvert(toM(seatF))), toM(g.f));
    drawLooseMagazine(key, mini, W, std::max(0, mb->magCap));
}
// (0.10.41) what a move puts in a hand (AnimKey::hold): the flask, a paper cartridge, a ball, a cap, rounds, a
// speedloader, a belt, the ramrod; drawn in the hand's own frame (x along the fingers, z from the index to the pinky)
static void drawHeldThing(const HandGeo& g, const AnimHands& H, int k) {
    const std::string& what = H.hold[k];
    if (!g.on || what.empty() || what == "rodbore") return;   // (down the bore: render.cpp draws it there)
    const moves::Gun& G = movesGun();
    const Cartridge& c = A.design.breech.cart;
    auto dirOf = [](Vector3 v) { return Vector3Normalize(v); };
    Vector3 X = dirOf(g.f.x), Z = dirOf(g.f.z);
    HV th{0, 0, 0}, ix{0, 0, 0};
    int got = 0;
    for (auto& b : g.bones) {
        if (b.digit == DIGIT_THUMB && b.seg == 2) { th = b.b; got |= 1; }
        if (b.digit == DIGIT_INDEX && b.seg == 2) { ix = b.b; got |= 2; }
    }
    Vector3 pinch = got == 3 ? Vector3Lerp(handPt(g.f, th), handPt(g.f, ix), 0.5f) : handPt(g.f, {60, 20, -10});
    auto fist = [&](double r) { return handPt(g.f, {12, 12 + r, 0}); };   // (the middle of something held in the fist)
    // the bore's way in the drawing (face to muzzle), and the gun's down
    Vector3 o = gunPt({0, 0}, 0), fwd{1, 0, 0}, down{0, -1, 0};
    {
        const auto& br = A.design.breech;
        V2 dir{1, 0};
        if (br.on && br.hasFace && br.hasMuzzle) {
            double dx = br.muzzle.x - br.face.x, dy = br.muzzle.y - br.face.y, l = std::hypot(dx, dy);
            if (l > 1) dir = {dx / l, dy / l};
        }
        fwd = dirOf(Vector3Subtract(gunPt({dir.x * 100, dir.y * 100}, 0), o));
        down = Vector3Subtract(gunPt({-dir.y * 100, dir.x * 100}, 0), o);
        down = dirOf(Vector3Subtract(down, Vector3Scale(fwd, Vector3DotProduct(down, fwd))));
        if (Vector3DotProduct(down, Vector3Subtract(gunPt({0, 100}, 0), o)) < 0) down = Vector3Negate(down);
    }
    auto at = [](Vector3 p, Vector3 d, float mm) { return Vector3Add(p, Vector3Scale(d, mm * U)); };
    const double bore = std::max(4.0, G.boreDia);
    if (what == "flask") {   // a copper powder flask in the fist, its brass spout up past the thumb
        Vector3 m = fist(22);
        setSurface(0.9f, 0.38f);
        drawCyl(at(m, Z, -30), at(m, Z, 34), 22 * U, Color{168, 102, 58, 255});
        drawSphereLit(at(m, Z, 34), 23 * U, Color{168, 102, 58, 255});
        drawCyl(at(m, Z, -30), at(m, Z, -38), 14 * U, Color{196, 160, 92, 255});
        drawCyl(at(m, Z, -38), at(m, Z, -72), 4.5f * U, Color{196, 160, 92, 255});
        setSurface(0.7f, 0.4f);
    } else if (what == "paper") {   // a paper cartridge between thumb and finger, along the fingers
        setSpecular(0.15f);
        drawCyl(at(pinch, X, -18), at(pinch, X, 40), (float)(bore / 2 + 0.8) * U, Color{226, 214, 186, 255});
        setSurface(0.7f, 0.4f);
    } else if (what == "ball") {   // a lead ball pinched
        setSurface(0.6f, 0.55f);
        drawSphereLit(at(pinch, X, (float)(bore / 2)), (float)(bore / 2) * U, Color{120, 122, 128, 255});
        setSurface(0.7f, 0.4f);
    } else if (what == "cap") {   // a percussion cap on the thumb's tip
        setSurface(0.9f, 0.35f);
        drawCyl(at(pinch, X, 1), at(pinch, X, 5), 3 * U, Color{176, 104, 62, 255});
        setSurface(0.7f, 0.4f);
    } else if (what == "round" || what == "rounds") {   // by the rim, the bullet away from the palm
        int n = what == "rounds" ? 2 : 1;
        for (int q = 0; q < n; q++) {
            float side = n == 1 ? 0.f : (q - 0.5f) * (float)(c.rimDia * 1.08);
            drawCartridgeHere(at(at(pinch, X, -4), Z, side), X, false);
        }
    } else if (what == "speedloader") {   // the rounds round a dark disc, held by its knob, pointing along the fingers
        int n = std::max(2, G.cylN);
        double rr = G.cylR > 1 ? G.cylR : c.rimDia;
        Vector3 Y = Vector3Normalize(Vector3CrossProduct(Z, X)), Zp = Vector3CrossProduct(X, Y);
        Vector3 back = at(pinch, X, 6), face = at(back, X, 10);
        setSurface(0.3f, 0.5f);
        drawCyl(at(pinch, X, -6), back, 7 * U, Color{48, 48, 52, 255});
        drawCyl(back, face, (float)(rr + c.rimDia * 0.5 + 1.5) * U, Color{40, 40, 44, 255});
        for (int j = 0; j < n; j++) {
            double a = 2 * PI * j / n;
            Vector3 p = Vector3Add(face, Vector3Add(Vector3Scale(Y, (float)(std::cos(a) * rr) * U), Vector3Scale(Zp, (float)(std::sin(a) * rr) * U)));
            drawCartridgeHere(p, X, false);
        }
        setSurface(0.7f, 0.4f);
    } else if (what == "belt") {   // a length of belt hanging from the fingers, rounds side by side, links between
        double pitch = c.rimDia * 1.25;
        Vector3 top = at(pinch, fwd, -(float)(c.caseLen * 0.35));
        for (int i = 0; i < 9; i++) {
            Vector3 head = at(top, down, (float)(i * pitch));
            drawCartridgeHere(head, fwd, false);
            if (i < 8) {
                setSurface(0.6f, 0.5f);
                drawCyl(at(head, fwd, (float)(c.caseLen * 0.3)), at(at(head, down, (float)pitch), fwd, (float)(c.caseLen * 0.3)), 1.3f * U, Color{70, 70, 74, 255});
            }
        }
        setSurface(0.7f, 0.4f);
    } else if (what.rfind("rod", 0) == 0) {   // the ramrod (rod+ tip toward the muzzle, rod- tip down into it, rodx across)
        int ch = std::clamp(H.rodCh, 0, (int)std::max<size_t>(1, G.faces.size()) - 1);
        double L = ch < (int)G.faces.size() && ch < (int)G.muzzles.size() ? std::hypot(G.muzzles[ch].x - G.faces[ch].x, G.muzzles[ch].y - G.faces[ch].y) : G.boreLen;
        double Lr = std::max(120.0, L + 90), f = std::clamp(H.rod < 0 ? 0.5 : H.rod, 0.0, 1.0);
        double rr = bore * 0.42 / 2;
        Vector3 grip = fist(rr), d = what == "rodx" ? Z : what == "rod-" ? Vector3Negate(fwd) : fwd;
        Vector3 tip = at(grip, d, (float)(f * Lr)), tail = at(tip, d, -(float)Lr);
        setSurface(0.75f, 0.4f);
        drawCyl(tail, tip, (float)rr * U, Color{150, 152, 158, 255});
        drawCyl(at(tip, d, -8), tip, (float)(bore * 0.86 / 2) * U, Color{170, 160, 140, 255});
        setSurface(0.7f, 0.4f);
    }
}
static void drawHeldThings(const HandGeo& g, int side) {
    AnimHands H;
    if (!g.on || !moveHandsNow(H)) return;
    drawHeldThing(g, H, side);
}
// (0.10.41) the head turned to the work (a move's look: the magwell, the chamber, the muzzle), up to 70 degrees, the
// neck taking half; the turn about the given point (world), as a matrix applied after a head bone's own; identity
// when it isn't looking
static bool lookTurn(Vector3 eye, Vector3 gaze, Vector3& ax, float& T) {
    static const bool off = std::getenv("GUNSMITH_NOLOOK") != nullptr;   // (screenshots: the head kept still, to compare)
    AnimHands H;
    if (off || !moveHandsNow(H) || H.look[3] < 0.01) return false;
    Vector3 p = gunPt({H.look[0], H.look[1]}, H.look[2]);
    Vector3 d = Vector3Normalize(Vector3Subtract(p, eye)), g0 = Vector3Normalize(gaze);
    float ang = std::acos(std::clamp(Vector3DotProduct(g0, d), -1.f, 1.f));
    ax = Vector3CrossProduct(g0, d);
    if (ang < 1e-3f || Vector3Length(ax) < 1e-5f) return false;
    ax = Vector3Normalize(ax);
    T = std::min(ang, 70 * DEG2RAD) * (float)std::clamp(H.look[3], 0.0, 1.0);
    if (std::getenv("GUNSMITH_LOOKDBG")) std::printf("look at %.0f %.0f %.0f w %.2f: eye %.1f %.1f %.1f p %.1f %.1f %.1f gaze %.2f %.2f %.2f angle %.1f turn %.1f\n", H.look[0], H.look[1], H.look[2], H.look[3],
                                                     eye.x, eye.y, eye.z, p.x, p.y, p.z, g0.x, g0.y, g0.z, ang / DEG2RAD, T / DEG2RAD);
    return true;
}
static Matrix turnAbout(Vector3 pivot, Vector3 ax, float a) {
    return MatrixMultiply(MatrixMultiply(MatrixTranslate(-pivot.x, -pivot.y, -pivot.z), MatrixRotate(ax, a)), MatrixTranslate(pivot.x, pivot.y, pivot.z));
}
// (0.10.30) the ground under your character as posed (world y), for the floor: under its feet standing, its knee and
// foot kneeling, its seat sitting, its hips and chest lying prone; false with the mannequin (it has no legs)
static bool gPoseFloorOn = false;
static float gPoseFloorAt = 0;
bool poseFloorY(float& y) { if (!gPoseFloorOn || !A.posing) return false; y = gPoseFloorAt; return true; }
void drawPoseBody() {
    Frame F = bodyFrame();
    const Pose P = viewPose();
    Shapes& SH = shapes();
    // the body's own frame (mm): forward, up, right from the aiming eye; the middle of the body is 32 mm left of it
    Matrix BM{F.f.x * U, F.u.x * U, F.r.x * U, F.o.x, F.f.y * U, F.u.y * U, F.r.y * U, F.o.y, F.f.z * U, F.u.z * U, F.r.z * U, F.o.z, 0, 0, 0, 1};
    CharFit CF = charFit();
    gPoseFloorOn = CF.ok;
    if (CF.ok) {
        double q[3] = {0, stanceGround(*CF.n, CF.P), 0}, b[3];
        toBody(CF, q, b);
        gPoseFloorAt = bp(F, 0, b[1], 0).y;
    }
    // your character: its body as it stands (everything but its arms, which reach for the hands below)
    std::vector<int> armOf, anchor;      // which arm a bone belongs to (-1: none); the arm bone it rides with
    std::vector<Matrix> stand;           // each bone's standing frame, in the world
    std::vector<char> onHand;            // a hand, or a finger on one
    float handed = 1;                    // (a mirrored fit draws its meshes inside out unless culling is off)
    if (CF.ok) {
        const NpcDef& n = *CF.n;
        armOf.assign(n.bones.size(), -1); anchor.assign(n.bones.size(), -1); onHand.assign(n.bones.size(), 0);
        for (int i = 0; i < (int)n.bones.size(); i++) {
            for (int k = 0; k < 2; k++) if (i == CF.upper[k]) armOf[i] = k;
            if (armOf[i] < 0 && n.bones[i].parent >= 0) armOf[i] = armOf[n.bones[i].parent];
            onHand[i] = i == CF.hand[0] || i == CF.hand[1] || (n.bones[i].parent >= 0 && n.bones[i].parent < i && onHand[n.bones[i].parent] && n.bones[i].gen);
            anchor[i] = (i == CF.upper[0] || i == CF.upper[1] || i == CF.fore[0] || i == CF.fore[1]) ? i
                      : (i == CF.hand[0] ? CF.fore[0] : i == CF.hand[1] ? CF.fore[1] : n.bones[i].parent >= 0 ? anchor[n.bones[i].parent] : -1);
            const NpcBoneAt& q = CF.P[i];
            stand.push_back(boneM(charPt(F, CF, q.a), Vector3Scale(charDir(F, CF, q.x), U), Vector3Scale(charDir(F, CF, q.y), U), Vector3Scale(charDir(F, CF, q.z), U)));
        }
        {   // (0.10.41) looking at the work: the neck turns half way, the head (and all on it) the rest
            int head = -1, neck = -1;
            for (int i = 0; i < (int)n.bones.size(); i++) { if (n.bones[i].name == "Head") head = i; if (n.bones[i].name == "Neck") neck = i; }
            if (head >= 0) {
                Vector3 hp{stand[head].m12, stand[head].m13, stand[head].m14};
                Vector3 np = neck >= 0 ? Vector3{stand[neck].m12, stand[neck].m13, stand[neck].m14} : hp;
                Vector3 ax;
                float T;
                if (lookTurn(F.o, F.f, ax, T)) {
                    Matrix Ln = turnAbout(np, ax, 0.45f * T);
                    std::vector<char> onHead(n.bones.size(), 0);
                    for (int i = 0; i < (int)n.bones.size(); i++) onHead[i] = i == head || (n.bones[i].parent >= 0 && n.bones[i].parent < i && onHead[n.bones[i].parent]);
                    if (neck >= 0) stand[neck] = MatrixMultiply(stand[neck], Ln);
                    Matrix Lh = MatrixMultiply(Ln, turnAbout(Vector3Transform(hp, Ln), ax, 0.55f * T));
                    for (int i = 0; i < (int)n.bones.size(); i++) if (onHead[i]) stand[i] = MatrixMultiply(stand[i], Lh);
                }
            }
        }
        Vector3 X = charDir(F, CF, CF.P[0].x), Y = charDir(F, CF, CF.P[0].y), Z = charDir(F, CF, CF.P[0].z);
        handed = Vector3DotProduct(X, Vector3CrossProduct(Y, Z)) >= 0 ? 1.f : -1.f;
        if (handed < 0) rlDisableBackfaceCulling();
        for (int i = 0; i < (int)n.bones.size(); i++)
            if (armOf[i] < 0 && !npcBodyBone(n, i)) drawNpcBone(n.bones[i], stand[i], hexColor(n.bones[i].color));
        if (handed < 0) rlEnableBackfaceCulling();
    } else {
    // torso in a shirt, the neck, the head (eyes, nose), ear defenders on a band over the top; bent as the stand-in man
    // takes up the gun (the chest and the head carried by its bones)
    const Matrix MC = standInMove("Chest"), MH = standInMove("Head");
    auto atM = [&](const Matrix& Mv, float f, float u, float r) { return MatrixMultiply(MatrixMultiply(MatrixTranslate(f, u, r), Mv), BM); };
    auto bpM = [&](const Matrix& Mv, float f, float u, float r) { Vector3 v = Vector3Transform({f, u, r}, Mv); return bp(F, v.x, v.y, v.z); };
    Matrix LOOK = MatrixIdentity();   // (0.10.41) the head turned to the work, about the top of the neck
    { Vector3 ax; float T; if (lookTurn(F.o, F.f, ax, T)) LOOK = turnAbout(bpM(MH, -86, -45, -32), ax, T); }
    auto atH = [&](float f, float u, float r) { return MatrixMultiply(atM(MH, f, u, r), LOOK); };
    auto bpH = [&](float f, float u, float r) { return Vector3Transform(bpM(MH, f, u, r), LOOK); };
    drawMesh(SH.torso, atM(MC, 0, 0, -32), SHIRT);
    limb(SH.neck, bpH(-86, -45, -32), bpM(MC, -112, -165, -32), SKIN);
    drawMesh(G.sphere, MatrixMultiply(MatrixScale(88, 110, 76), atH(-90, 4, -32)), SKIN);
    capsule(bpH(-9, -24, -32), bpH(9, -44, -32), 10 * U, SKIN);                       // the nose
    drawSphereLit(bpH(-5, 0, -64), 6 * U, Color{60, 50, 46, 255});                         // the other eye
    for (int s = 0; s < 2; s++) {
        float r = s ? 46.f : -110.f, out = s ? 22.f : -22.f;
        drawCyl(bpH(-98, -8, r), bpH(-98, -8, r + out), 44 * U, MUFF);
        drawCyl(bpH(-98, -8, r + out * 0.4f), bpH(-98, -8, r + out * 1.05f), 38 * U, MUFF2);
    }
    for (int k = 0; k < 8; k++) {   // the headband, over the top of the head
        float a0 = PI * k / 8, a1 = PI * (k + 1) / 8;
        Vector3 p0 = bpH(-98, 6 + 120 * std::sin(a0), -32 + 98 * std::cos(a0)), p1 = bpH(-98, 6 + 120 * std::sin(a1), -32 + 98 * std::cos(a1));
        capsule(p0, p1, 8 * U, MUFF);
    }
    }
    // the shoulder pocket, where a butt beds in
    if (P.butt.on) {
        PoseReport R = poseReport();
        drawSphereLit(pocketPt(F), 30 * U, R.buttIn ? Color{110, 230, 140, 255} : Color{232, 161, 58, 255}, 0.5f);
    }
    // the line of sight: from the aiming eye, straight along the bore, far out past the muzzle, to line the sights up on
    {
        BodyHold h = cur();
        const auto& br = A.design.breech;
        V2 dir{1, 0};
        if (br.on && br.hasFace && br.hasMuzzle) {
            double dx = br.muzzle.x - br.face.x, dy = br.muzzle.y - br.face.y, l = std::hypot(dx, dy);
            if (l > 1) dir = {dx / l, dy / l};
        }
        Vector3 e = eyeWorld(h);
        Matrix M = poseGunMatrix();   // the eye looks along the gun as the hold (and an animation) turns it
        Vector3 d = Vector3Normalize(Vector3Subtract(Vector3Transform(W3({h.eye.x + dir.x * 100, h.eye.y + dir.y * 100}, (float)h.eyeZ * U), M), Vector3Transform(e, M)));
        drawSphereLit(e, 4 * U, Color{255, 80, 70, 255});
        drawCyl(Vector3Add(e, Vector3Scale(d, 8 * U)), Vector3Add(e, Vector3Scale(d, 6000 * U)), 0.8f * U, Color{255, 80, 70, 255});
        if (!gDepthPrepass) DrawLine3D(e, Vector3Add(e, Vector3Scale(d, 6000 * U)), Color{255, 80, 70, 255});
    }
    // arms and hands
    ViewHands VH = viewHands();
    std::vector<Matrix> bodyM = stand;   // (the one-piece body: as it stands, its arms where they reach, drawn after both)
    bool bodyStrain = false;
    for (int side = 0; side < 2; side++) {
        Limb LB = sideLimb(F, VH, side);
        HandGeo& g = LB.g;
        Arm& a = LB.arm;
        bool strain = a.shortBy > 0.5;
        Color handCol = SKIN;
        if (CF.ok) {   // its own upper arm and forearm along the arm as it reaches; its gear on them rides along
            const NpcDef& n = *CF.n;
            auto segM = [&](int bi, Vector3 from, Vector3 to) {
                Vector3 Y = Vector3Normalize(Vector3Subtract(to, from));
                const NpcBoneAt& q = CF.P[bi];
                Vector3 X0 = charDir(F, CF, q.x);
                Vector3 X = Vector3Subtract(X0, Vector3Scale(Y, Vector3DotProduct(X0, Y)));
                if (Vector3Length(X) < 1e-4f) X = Vector3CrossProduct(Y, F.u);
                X = Vector3Normalize(X);
                Vector3 Z = Vector3Scale(Vector3CrossProduct(X, Y), handed);
                return boneM(from, Vector3Scale(X, U), Vector3Scale(Y, U), Vector3Scale(Z, U));
            };
            Matrix now[2] = {segM(CF.upper[side], a.s, a.e), segM(CF.fore[side], a.e, a.w)};
            bodyM[CF.upper[side]] = now[0]; bodyM[CF.fore[side]] = now[1];
            bodyStrain |= strain;
            if (handed < 0) rlDisableBackfaceCulling();
            for (int i = 0; i < (int)n.bones.size(); i++) {
                if (armOf[i] != side || onHand[i] || npcBodyBone(n, i)) continue;   // (the hand and its fingers: the posed finger skeleton, below)
                Color c = strain ? STRAIN : hexColor(n.bones[i].color);
                if (i == CF.upper[side]) drawNpcBone(n.bones[i], now[0], c);
                else if (i == CF.fore[side]) drawNpcBone(n.bones[i], now[1], c);
                else if (anchor[i] >= 0) {   // gear: where it sits on its arm bone, as that bone has moved
                    Matrix an = anchor[i] == CF.upper[side] ? now[0] : now[1];
                    drawNpcBone(n.bones[i], MatrixMultiply(MatrixMultiply(stand[i], MatrixInvert(stand[anchor[i]])), an), c);
                }
            }
            if (handed < 0) rlEnableBackfaceCulling();
            if (CF.hand[side] >= 0) handCol = hexColor(n.bones[CF.hand[side]].color);
        } else {
        drawSphereLit(a.s, 54 * U, strain ? STRAIN : SHIRT);   // the shoulder
        limb(SH.upper, a.s, a.e, strain ? STRAIN : SKIN);
        limb(SH.sleeve, a.s, a.e, strain ? STRAIN : SHIRT);
        limb(SH.fore, a.e, a.w, strain ? STRAIN : SKIN);
        }
        const Color SKIN = handCol;   // (the hand: the character's hand colour)
        if (CF.ok && CF.n->look.on && CF.hand[side] >= 0 && (g.on || true)) {
            // the character's own hand; its Hand bone put where the hand is, so the wrist of the body follows it
            const NpcDef& n = *CF.n;
            const int cs = side == 0 ? 1 : -1;
            charmesh::Xf hw = handWorldXf(g.f);
            if (!g.on) {   // (no hold: a relaxed hand on the end of the arm, the fingers on along the forearm)
                Vector3 X = Vector3Normalize(Vector3Subtract(a.w, a.e)), Y0 = F.r;
                Vector3 Y = Vector3Normalize(Vector3Subtract(Y0, Vector3Scale(X, Vector3DotProduct(Y0, X))));
                if (side == 1) Y = Vector3Negate(Y);
                Vector3 Z = Vector3Scale(Vector3CrossProduct(X, Y), side == 0 ? 1.f : -1.f);
                WF f{{0, 0, 0}, Vector3Scale(X, U), Vector3Scale(Y, U), Vector3Scale(Z, U)};
                HV hwr = handWrist();
                f.o = Vector3Subtract(a.w, Vector3Add(Vector3Scale(f.x, (float)hwr.x), Vector3Add(Vector3Scale(f.y, (float)hwr.y), Vector3Scale(f.z, (float)hwr.z))));
                hw = handWorldXf(f);
                g.f = f;
                charmesh::relaxedDigits(g.dg);
            }
            charmesh::Xf bf = charmesh::handBoneFrame(n, cs, hw);
            auto det = [](const double* r) { return r[0] * (r[4] * r[8] - r[5] * r[7]) - r[1] * (r[3] * r[8] - r[5] * r[6]) + r[2] * (r[3] * r[7] - r[4] * r[6]); };
            const Matrix& fm = bodyM[CF.fore[side]];
            const double fd = fm.m0 * (fm.m5 * fm.m10 - fm.m9 * fm.m6) - fm.m4 * (fm.m1 * fm.m10 - fm.m9 * fm.m2) + fm.m8 * (fm.m1 * fm.m6 - fm.m5 * fm.m2);
            if ((det(bf.r) < 0) != (fd < 0)) {   // (a mirrored fit: the bone turned over too, so the wrist doesn't fold)
                charmesh::Xf hz = hw;
                for (int i = 0; i < 3; i++) hz.r[i * 3 + 2] = -hz.r[i * 3 + 2];
                bf = charmesh::handBoneFrame(n, cs, hz);
            }
            bodyM[CF.hand[side]] = matOf(bf);
            {   // the forearm takes half the hand's roll (as the real one turns along its length), so neither the
                // wrist nor the elbow is wrung flat
                auto col = [](const Matrix& M, int c) { return c == 0 ? Vector3{M.m0, M.m1, M.m2} : c == 1 ? Vector3{M.m4, M.m5, M.m6} : Vector3{M.m8, M.m9, M.m10}; };
                auto about = [](Vector3 a, Vector3 b, Vector3 ax) {
                    a = Vector3Subtract(a, Vector3Scale(ax, Vector3DotProduct(a, ax)));
                    b = Vector3Subtract(b, Vector3Scale(ax, Vector3DotProduct(b, ax)));
                    return std::atan2(Vector3DotProduct(Vector3CrossProduct(a, b), ax), Vector3DotProduct(a, b));
                };
                const int fo = CF.fore[side], ha = CF.hand[side];
                Matrix& fm2 = bodyM[fo];
                const Vector3 ys = Vector3Normalize(col(stand[fo], 1)), yf = Vector3Normalize(col(fm2, 1));
                float tw = about(col(fm2, 0), col(bodyM[ha], 0), yf) - about(col(stand[fo], 0), col(stand[ha], 0), ys);
                while (tw > PI) tw -= 2 * PI;
                while (tw < -PI) tw += 2 * PI;
                const Vector3 X = Vector3RotateByAxisAngle(col(fm2, 0), yf, tw * 0.5f), Z = Vector3RotateByAxisAngle(col(fm2, 2), yf, tw * 0.5f);
                fm2.m0 = X.x; fm2.m1 = X.y; fm2.m2 = X.z; fm2.m8 = Z.x; fm2.m9 = Z.y; fm2.m10 = Z.z;
            }
            Color red = STRAIN;
            drawCharacterHand(n, cs, hw, g.dg, armDirOf(g.f, a.e), strain ? &red : nullptr);
        } else if (g.on) {
            drawHandSkin(g, SKIN, A.poseHand == side ? A.poseDigit : -1, side, a.e);
        } else drawSphereLit(a.w, 45 * U, SKIN);
        if (side == 1) { drawHeldClip(g, clipShown(), A.S && sim::animPlaying(*A.S) ? sim::clipSlide(*A.S) : -1); drawHeldMag(g); }
        drawHeldThings(g, side);
    }
    if (CF.ok && CF.n->look.on) { Color red = STRAIN; drawCharacterBody(*CF.n, bodyM, bodyStrain ? &red : nullptr, false); }   // the body, arms reaching (its hands above)
}

// First person (the range): your arms and hands on the gun, as posed (and as an animation moves them). Drawn in the
// gun's drawing frame; eye, forward and up are the player's, in that frame. Only the arms: the rest of you is behind
// the camera. Your character's skin and sleeve colours, or the mannequin's.
void drawFirstPersonArms(Vector3 eye, Vector3 fwd, Vector3 up) {
    int keepHold = A.poseHold;
    A.poseHold = HOLD_AIM;
    gFP = true;
    BodyHold h = cur();
    Vector3 u = Vector3Normalize(up), f0 = Vector3Normalize(Vector3Subtract(fwd, Vector3Scale(u, Vector3DotProduct(fwd, u))));
    Vector3 r0 = Vector3CrossProduct(f0, u);
    double y = h.yaw * DEG2RAD;   // (the body turned against the gun, as posed)
    Vector3 f = Vector3Add(Vector3Scale(f0, (float)std::cos(y)), Vector3Scale(r0, (float)std::sin(y)));
    gFPFrame = {eye, f, u, Vector3CrossProduct(f, u)};
    Frame F = bodyFrame();
    Shapes& SH = shapes();
    Color skin = SKIN, shirt = SHIRT, hand = SKIN, fore = SKIN, upper = SKIN;
    bool sleeve = true;
    CharFit CF = charFit();
    if (CF.ok) {
        const NpcDef& n = *CF.n;
        if (n.look.on) {   // the character's own colours: its skin, gloves and top (long sleeves to the wrist)
            const CharLook& L = n.look;
            skin = hexColor(L.skin); shirt = hexColor(L.topColor);
            hand = L.gloves ? hexColor(L.glovesColor) : skin;
            const bool shortSl = L.top == "tshirt" || L.top == "polo", none = L.top == "tank";
            upper = skin; sleeve = !none; fore = shortSl || none ? skin : shirt;
        } else {
            if (CF.hand[0] >= 0) skin = hexColor(n.bones[CF.hand[0]].color);
            if (CF.upper[0] >= 0) shirt = hexColor(n.bones[CF.upper[0]].color);
            hand = fore = upper = skin;
        }
    } else hand = fore = upper = skin;
    ViewHands VH = viewHands();
    for (int side = 0; side < 2; side++) {
        Limb LB = sideLimb(F, VH, side);
        HandGeo& g = LB.g;
        Arm& a = LB.arm;
        limb(SH.upper, a.s, a.e, upper);
        if (sleeve) limb(SH.sleeve, a.s, a.e, shirt);
        limb(SH.fore, a.e, a.w, fore);
        if (!g.on) { drawSphereLit(a.w, 45 * U, hand); continue; }
        if (side == 1) { drawHeldClip(g, clipShown(), A.S && sim::animPlaying(*A.S) ? sim::clipSlide(*A.S) : -1); drawHeldMag(g); }
        drawHeldThings(g, side);
        drawHandSkin(g, hand, -1, side, a.e);
    }
    gFP = false;
    A.poseHold = keepHold;
}

static void poseRingsDraw();   // (below)
namespace { void poseArrowsDraw(); }
// the gun's own handles in an animation: its middle (move it) and its muzzle (aim it)
static Vector3 gunMidWorld() {
    double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    for (auto& b : A.design.bodies) if (!b.magazine) for (auto& q : b.pts) { x0 = std::min(x0, q.x); x1 = std::max(x1, q.x); y0 = std::min(y0, q.y); y1 = std::max(y1, q.y); }
    if (x0 > x1) return gunPt({0, 0}, 0);
    return gunPt({(x0 + x1) / 2, (y0 + y1) / 2 - 40}, 0);
}
static Vector3 muzzleWorld() {
    const auto& br = A.design.breech;
    if (br.on && br.hasMuzzle) return gunPt(br.muzzle, 0);
    double x1 = -1e9, y = 0;
    for (auto& b : A.design.bodies) for (auto& q : b.pts) if (q.x > x1) { x1 = q.x; y = q.y; }
    return gunPt({x1, y}, 0);
}

// ---------------------------------------------------------------- handles
namespace {
BodyHold gEyeStart;           // the body's hold when its drag began
Vector3 dragN, dragP0;          // a free drag: the plane it moves in (facing the camera at the press), and where it began
// the body's drag: the eye follows the cursor in the plane facing the camera (set at the press), so seen from the
// front or above it moves across the gun as well, putting the gun off to the shooter's side
static void bodyDragTo(Ray r) {
    BodyHold& h = editable();
    float den = Vector3DotProduct(r.direction, dragN);
    if (std::fabs(den) < 1e-6f) return;
    float t = Vector3DotProduct(Vector3Subtract(dragP0, r.position), dragN) / den;
    if (t < 0) return;
    Vector3 p = Vector3Add(r.position, Vector3Scale(r.direction, t)), d = Vector3Subtract(p, dragP0);
    Vector3 g = Vector3Transform(d, MatrixRotateZ((float)(gEyeStart.tilt * DEG2RAD)));  // back into the gun's frame
    h.eye.x = std::round(gEyeStart.eye.x + g.x / U); h.eye.y = std::round(gEyeStart.eye.y - g.y / U);
    h.eyeZ = std::round(gEyeStart.eyeZ + g.z / U);
}
struct PH { Vector2 s; int id; };  // 0/1 firing middle/end, 2/3 support, 4/5 butt, 6 the head
std::vector<PH> handles;
}
// ---------------------------------------------------------------- the move's spots (Pose > Moves)
// Where the game guessed each hand goes in the move shown (the slide's grab, the magazine's base, the pouch...): a dot
// each, dragged to put it right. A spot on the gun is dragged along the gun's side; one off it (a pouch) in the plane
// facing the view. What's saved is how far it's been moved from the guess (core MoveTweak), so it follows the gun.
namespace {
int gSpotDrag = -1;              // the spot being dragged (its index), or -1
Vector3 gSpotP0, gSpotN;         // the plane it's dragged in
std::string gSpotSlot;
std::vector<moves::Spot> spotsNow() { return moves::spots(A.design, movesGun(), A.moveSlot); }
Vector3 spotWorld(const moves::Spot& sp) {
    if (sp.onGun) return gunPt({sp.at.x, sp.at.y}, partZ(sp.part));
    return bp(bodyFrame(), sp.at.x, sp.at.y, sp.at.z);
}
}  // namespace
void drawMoveSpots() {
    auto S = spotsNow();
    Vector2 m = GetMousePosition();
    const Color ON{255, 200, 70, 255}, OFF{120, 200, 255, 255};
    for (int i = 0; i < (int)S.size(); i++) {
        const auto& sp = S[i];
        Vector2 s = toScreen(spotWorld(sp));
        bool moved = std::fabs(sp.at.x - sp.guess.x) + std::fabs(sp.at.y - sp.guess.y) + std::fabs(sp.at.z - sp.guess.z) > 0.05;
        bool hot = Vector2Distance(s, m) < 10 || gSpotDrag == i || A.moveSpot == i;
        Color c = sp.onGun ? ON : OFF;
        if (moved) {   // where the game guessed it: a faint ring, and a line to where it's been put
            moves::Spot g = sp; g.at = sp.guess;
            Vector2 gs = toScreen(spotWorld(g));
            DrawLineEx(gs, s, 1.5f, Color{c.r, c.g, c.b, 110});
            DrawCircleLinesV(gs, 4.f, Color{c.r, c.g, c.b, 120});
        }
        DrawCircleV(s, hot ? 8.f : 6.f, Color{20, 24, 32, 230});
        DrawCircleV(s, hot ? 5.f : 4.f, c);
        if (hot || A.moveSpot == i) viewText(TextFormat("%s: drag to put it right", sp.name.c_str()), s.x + 11, s.y - 18 * CFG.uiScale, 12, c);
        else viewText(sp.name.c_str(), s.x + 9, s.y - 16 * CFG.uiScale, 11, Color{c.r, c.g, c.b, 200});
        handles.push_back({s, 100 + i});
    }
}
void moveSpotsInput(bool overUI) {
    auto S = spotsNow();
    if (gSpotSlot != A.moveSlot) { gSpotDrag = -1; A.moveSpot = -1; gSpotSlot = A.moveSlot; }
    if (gSpotDrag >= (int)S.size()) gSpotDrag = -1;
    if (gSpotDrag < 0) {
        if (overUI || !IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return;
        Vector2 m = GetMousePosition();
        float best = 12;
        int id = -1;
        for (int i = 0; i < (int)S.size(); i++) { float d = Vector2Distance(toScreen(spotWorld(S[i])), m); if (d < best) { best = d; id = i; } }
        A.moveSpot = id;
        if (id < 0) return;
        gSpotDrag = id;
        gSpotP0 = spotWorld(S[id]);
        if (S[id].onGun) {   // along the gun's side (its own plane through the spot)
            Vector3 a = gunPt({S[id].at.x, S[id].at.y}, partZ(S[id].part)), b = gunPt({S[id].at.x, S[id].at.y}, partZ(S[id].part) + 10);
            gSpotN = Vector3Normalize(Vector3Subtract(b, a));
        } else gSpotN = Vector3Negate(mouseRay().direction);
        return;
    }
    if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { gSpotDrag = -1; commit(); return; }
    Ray r = mouseRay();
    float den = Vector3DotProduct(r.direction, gSpotN);
    if (std::fabs(den) < 1e-6f) return;
    float t = Vector3DotProduct(Vector3Subtract(gSpotP0, r.position), gSpotN) / den;
    if (t < 0) return;
    Vector3 q = Vector3Add(r.position, Vector3Scale(r.direction, t));
    const auto& sp = S[gSpotDrag];
    auto& tw = A.design.moves[A.moveSlot].spots[sp.key];
    double z0 = tw[2];
    if (sp.onGun) {
        Vector3 g = Vector3Transform(q, MatrixInvert(poseGunMatrix()));
        double x = g.x / U, y = -g.y / U;
        tw = {std::round((x - sp.guess.x) * 2) / 2, std::round((y - sp.guess.y) * 2) / 2, z0};
    } else {
        Frame F = bodyFrame();
        Vector3 d = Vector3Scale(Vector3Subtract(q, F.o), 1 / U);
        double p[3] = {Vector3DotProduct(d, F.f), Vector3DotProduct(d, F.u), Vector3DotProduct(d, F.r)};
        tw = {std::round(p[0] - sp.guess.x), std::round(p[1] - sp.guess.y), std::round(p[2] - sp.guess.z)};
    }
}

void poseBodyDragTest(float px);
extern float gBodyDragPending;
void drawPoseOverlay() {
    static int frames = 0;
    if (gBodyDragPending != 0 && ++frames > 10) poseBodyDragTest(gBodyDragPending);
    handles.clear();
    if (A.S && sim::animPlaying(*A.S)) return;   // playing on the gun: nothing to grab
    if (A.moveShow) { drawMoveSpots(); return; }   // (0.10.36) a move shown: only its spots to drag
    const Pose P = viewPose();
    Vector2 m = GetMousePosition();
    auto dot = [&](Vector2 s, int id, Color c, const char* label) {
        if (A.poseFingers) return;   // (fingers mode: only the fingertips)
        bool hot = Vector2Distance(s, m) < 10 || A.poseDrag == id || A.posePicked == id;
        DrawCircleV(s, hot ? 7.f : 5.f, Color{20, 24, 32, 230});
        DrawCircleLinesV(s, hot ? 7.f : 5.f, c);
        if (label) viewText(label, s.x + 10, s.y - 18 * CFG.uiScale, 12, c);
        handles.push_back({s, id});
    };
    const HandHold* hs[3] = {&P.firing, &P.support, &P.butt};
    const char* names[3] = {"Firing hand", "Support hand", "Butt"};
    for (int k = 0; k < 3; k++) {
        const HandHold& h = *hs[k];
        if (!h.on) continue;
        double z = partZ(h.part), an = h.angle * DEG2RAD, half = k == 2 ? 60 : 42;
        Vector2 a = toScreen(gunPt({h.at.x - std::cos(an) * half, h.at.y - std::sin(an) * half}, z));
        Vector2 b = toScreen(gunPt({h.at.x + std::cos(an) * half, h.at.y + std::sin(an) * half}, z));
        Color c{110, 230, 140, 255};
        DrawLineEx(a, b, 2.5f, Color{c.r, c.g, c.b, 160});
        dot(toScreen(gunPt(h.at, z)), k * 2, c, names[k]);
        dot(b, k * 2 + 1, c, nullptr);
    }
    // the picked hand's fingertips: drag one and it follows the mouse (Shift: just curl it)
    if (A.poseHand >= 0) {
        HandGeo g = sideLimb(bodyFrame(), viewHands(), A.poseHand == 0 ? 0 : 1).g;
        if (g.on)
            for (auto& b : g.bones) {
                if (b.digit >= 0 && b.seg < 2) {   // the knuckles: drag one to bend the finger up to there; the wheel bends it
                    int kid = 40 + b.digit * 2 + b.seg;
                    Vector2 s = toScreen(handPt(g.f, b.b));
                    bool hot = Vector2Distance(s, m) < 7 || A.poseDrag == kid || A.posePicked == kid;
                    float rr = hot ? 5.f : (A.poseFingers ? 4.f : 3.f);
                    DrawCircleV(s, rr + 1.5f, Color{20, 24, 32, 200});
                    DrawCircleV(s, rr, hot ? Color{255, 205, 60, 255} : Color{150, 210, 255, 255});
                    if (hot) viewText(TextFormat("%s, %s joint: drag to bend up to here (wheel bends it, Shift+wheel spreads)", digitName(b.digit), b.seg == 0 ? "middle" : "end"), s.x + 10, s.y - 18 * CFG.uiScale, 12, Color{150, 210, 255, 255});
                    handles.push_back({s, kid});
                }
                if (b.digit >= 0 && b.seg == 2) {
                    Vector2 s = toScreen(handPt(g.f, b.b));
                    bool picked = b.digit == A.poseDigit;
                    Color c = picked ? Color{255, 205, 60, 255} : Color{240, 196, 150, 255};
                    bool hot = Vector2Distance(s, m) < 8 || A.poseDrag == 20 + b.digit || A.posePicked == 20 + b.digit;
                    float rr = A.poseFingers ? (hot || picked ? 8.f : 6.f) : (hot || picked ? 5.f : 3.5f);
                    if (A.poseFingers) DrawCircleV(s, rr + 2, Color{20, 24, 32, 200});
                    DrawCircleV(s, rr, c);
                    if (hot) viewText(TextFormat(A.poseFingers || A.posePicked == 20 + b.digit ? "%s: drag it anywhere (Shift: curl; wheel: bend the tip)" : "%s: click to pick it, then drag", digitName(b.digit)), s.x + 10, s.y - 18 * CFG.uiScale, 12, c);
                    handles.push_back({s, 20 + b.digit});
                }
            }
    }
    Frame F = bodyFrame();
    {   // the elbows (drag one to swing it round), and hands off the gun (drag one to place it anywhere: a pouch, the
        // magazine on a vest, the charging handle's far side)
        ViewHands VH = viewHands();
        const Color EL{120, 190, 255, 255};
        for (int k = 0; k < 2; k++) {
            const HandHold& h = k == 0 ? VH.P.firing : VH.P.support;
            Limb L = sideLimb(F, VH, k);
            bool hot = A.posePicked == 8 + k || A.poseDrag == 8 + k;
            dot(toScreen(L.arm.e), 8 + k, EL, hot ? "Elbow: drag to swing it round" : nullptr);
            if (!h.on) {
                bool hh = A.posePicked == 10 + k || A.poseDrag == 10 + k;
                dot(toScreen(L.g.wrist), 10 + k, EL, hh ? "Drag to place the hand anywhere" : (k == 0 ? "Firing hand (off the gun)" : "Support hand (off the gun)"));
            }
        }
    }
    dot(toScreen(bp(F, -90, 140, -32)), 6, Color{232, 161, 58, 255}, "Drag to move the body");
    {   // name the line of sight, a little way out past the eye
        BodyHold h = cur();
        Vector3 e = eyeWorld(h), far = Vector3Transform(W3({h.eye.x + 450, h.eye.y}, (float)h.eyeZ * U), poseGunMatrix());
        (void)e;
        Vector2 s = toScreen(far);
        viewText("Line of sight", s.x + 6, s.y - 18 * CFG.uiScale, 11, Color{255, 120, 110, 255});
    }
    poseRingsDraw();
    poseArrowsDraw();
}

// ---------------------------------------------------------------- rotation rings
// The picked joint's rings: a hand on the gun (its angle round the gun's side, its roll round the grip), an elbow (its
// swing round the shoulder-wrist line), a finger (curl, spread), the body (turn, tilt) and, in an animation, the gun
// (muzzle up, turn, roll). Each axis says what it changes; which way is measured at the press by nudging the value.
namespace {
struct PJ { std::function<void(int, double)> set; std::function<Vector3(int)> probe; };
Rings gPR;
PJ gPJ;
double gPRsign = 1;
Pose gPoseSnap;
void restoreSnap() { A.design.pose = gPoseSnap; }
Vector3 tipOf(const HandGeo& g, int digit) {
    for (auto& b : g.bones) if (b.digit == digit && b.seg == 2) return handPt(g.f, b.b);
    return g.wrist;
}
// set up the rings for joint `id` (A.posePicked's numbering); false if it has none
bool jointFor(int id, Rings& g, PJ& J) {
    g.ax[0] = g.ax[1] = g.ax[2] = {0, 0, 0};
    g.label[0] = g.label[1] = g.label[2] = nullptr;
    const Pose P = viewPose();
    Frame F = bodyFrame();
    auto nrm = [](Vector3 v) { return Vector3Length(v) > 1e-9f ? Vector3Normalize(v) : Vector3{0, 0, 0}; };
    if (id >= 0 && id <= 5) {   // a hand (or the butt) on the gun
        int k = id / 2;
        const HandHold& hv = k == 0 ? P.firing : k == 1 ? P.support : P.butt;
        if (!hv.on) return false;
        double z = partZ(hv.part), an = hv.angle * DEG2RAD;
        g.c = gunPt(hv.at, z);
        g.ax[0] = nrm(Vector3Subtract(gunPt(hv.at, z + 10), g.c)); g.label[0] = "Angle ";
        if (k < 2) { g.ax[1] = nrm(Vector3Subtract(gunPt({hv.at.x + std::cos(an) * 10, hv.at.y + std::sin(an) * 10}, z), g.c)); g.label[1] = "Roll "; }
        J.set = [k](int a, double d) { HandHold& h = *editHand(k); if (a == 0) h.angle += d; else h.twist += d; };
        J.probe = [k](int a) {
            HandHold& h = *editHand(k);
            if (a == 0) { double an2 = h.angle * DEG2RAD; return gunPt({h.at.x + std::cos(an2) * 42, h.at.y + std::sin(an2) * 42}, partZ(h.part)); }
            return tipOf(limbFor(bodyFrame(), h, k == 0 ? 1 : -1).g, 1);
        };
        return true;
    }
    if (id == 8 || id == 9) {   // an elbow: swung round the line from the shoulder to the wrist
        int k = id - 8, side = k == 0 ? 1 : -1;
        Limb L = limbFor(F, k == 0 ? P.firing : P.support, side);
        g.ax[0] = nrm(Vector3Subtract(L.arm.w, L.arm.s)); g.label[0] = "Elbow ";
        g.c = Vector3Add(L.arm.s, Vector3Scale(g.ax[0], Vector3DotProduct(Vector3Subtract(L.arm.e, L.arm.s), g.ax[0])));   // (on the line it swings round)
        J.set = [k](int, double d) { editHand(k)->elbow += d; };
        J.probe = [k, side](int) { return limbFor(bodyFrame(), *editHand(k), side).arm.e; };
        return true;
    }
    if (id == 6) {   // the body: turned against the gun, and the muzzle tilted
        g.c = F.o;   // (the body turns about the aiming eye)
        g.ax[0] = F.u; g.label[0] = "Turn ";
        g.ax[1] = nrm(Vector3Subtract(gunPt({0, 0}, 100), gunPt({0, 0}, 0))); g.label[1] = "Tilt ";   // (the muzzle tilts about the gun's side)
        J.set = [](int a, double d) { BodyHold& h = editable(); if (a == 0) h.yaw += d; else h.tilt += d; };
        J.probe = [](int a) { return a == 0 ? bp(bodyFrame(), 300, 0, 0) : gunPt({5000, 0}, 0); };   // (far down the bore: where the pivot is hardly matters)
        return true;
    }
    if (int kd, ks; fingerId(id, kd, ks) && ks < 2 && A.poseHand >= 0) {   // a knuckle: that joint bent on its own (the base one spreads too)
        int digit = kd, seg = ks, k = A.poseHand == 0 ? 0 : 1, side = k == 0 ? 1 : -1;
        Limb L = limbFor(F, k == 0 ? P.firing : P.support, side);
        if (!L.g.on) return false;
        const HandBone* b0 = nullptr;
        for (auto& b : L.g.bones) if (b.digit == digit && b.seg == seg) b0 = &b;
        if (!b0) return false;
        HV dir{b0->b.x - b0->a.x, b0->b.y - b0->a.y, b0->b.z - b0->a.z}, up = b0->up;
        HV side3{dir.y * up.z - dir.z * up.y, dir.z * up.x - dir.x * up.z, dir.x * up.y - dir.y * up.x};
        g.c = handPt(L.g.f, b0->a);
        g.ax[0] = nrm(Vector3Subtract(handPt(L.g.f, {b0->a.x + side3.x, b0->a.y + side3.y, b0->a.z + side3.z}), g.c)); g.label[0] = "Bend ";
        if (seg == 0) { g.ax[1] = nrm(Vector3Subtract(handPt(L.g.f, {b0->a.x + up.x, b0->a.y + up.y, b0->a.z + up.z}), g.c)); g.label[1] = "Spread "; }
        J.set = [k, digit, seg](int a, double d) {
            HandHold& h = *editHand(k);
            if (!h.digitsSet) { digitsOf(h, k == 0 ? "firing" : "support", h.digits, &A.design); h.digitsSet = true; }
            DigitPose& p = h.digits[digit];
            if (a == 0) p.bend[seg] += d; else p.spread += d;
            clampDigit(digit, p);
        };
        J.probe = [k, side, digit, seg](int) {
            HandGeo hg = limbFor(bodyFrame(), *editHand(k), side).g;
            for (auto& b : hg.bones) if (b.digit == digit && b.seg == seg) return handPt(hg.f, b.b);
            return Vector3{0, 0, 0};
        };
        return true;
    }
    if (id >= 20 && id < 20 + DIGIT_COUNT && A.poseHand >= 0) {   // a finger: curled (all its joints together) and spread
        int digit = id - 20, k = A.poseHand == 0 ? 0 : 1, side = k == 0 ? 1 : -1;
        Limb L = limbFor(F, k == 0 ? P.firing : P.support, side);
        if (!L.g.on) return false;
        const HandBone* b0 = nullptr;
        for (auto& b : L.g.bones) if (b.digit == digit && b.seg == 0) b0 = &b;
        if (!b0) return false;
        HV dir{b0->b.x - b0->a.x, b0->b.y - b0->a.y, b0->b.z - b0->a.z}, up = b0->up;
        HV side3{dir.y * up.z - dir.z * up.y, dir.z * up.x - dir.x * up.z, dir.x * up.y - dir.y * up.x};
        g.c = handPt(L.g.f, b0->a);
        g.ax[0] = nrm(Vector3Subtract(handPt(L.g.f, {b0->a.x + side3.x, b0->a.y + side3.y, b0->a.z + side3.z}), g.c)); g.label[0] = "Curl ";
        g.ax[1] = nrm(Vector3Subtract(handPt(L.g.f, {b0->a.x + up.x, b0->a.y + up.y, b0->a.z + up.z}), g.c)); g.label[1] = "Spread ";
        J.set = [k, digit](int a, double d) {
            HandHold& h = *editHand(k);
            if (!h.digitsSet) { digitsOf(h, k == 0 ? "firing" : "support", h.digits, &A.design); h.digitsSet = true; }
            DigitPose& p = h.digits[digit];
            const double share[3] = {0.35, 0.4, 0.25};
            if (a == 0) for (int s2 = 0; s2 < 3; s2++) p.bend[s2] += d * share[s2] * 1.6;   // (the fingertip goes round about as far as the ring)
            else p.spread += d;
            clampDigit(digit, p);
        };
        J.probe = [k, side, digit](int) { return tipOf(limbFor(bodyFrame(), *editHand(k), side).g, digit); };
        return true;
    }
    return false;
}
ToScreen poseTS() { return [](Vector3 w) { return toScreen(w); }; }
// true while the rings have the mouse
bool poseRingsInput(bool overUI) {
    if (!CFG.poseRings && gPR.axis < 0) return false;
    if (gPR.axis >= 0) {
        if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { gPR.axis = -1; commit(); return true; }
        double deg = ringsDrag(gPR, GetMousePosition(), IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL));
        int a = gPR.axis;
        double v = ringsSolve([&](double x) { restoreSnap(); gPJ.set(a, x); return gPJ.probe(a); }, gPR.c, gPR.ax[a], deg, 1.0 / gPRsign);
        restoreSnap();
        gPJ.set(a, v);
        return true;
    }
    gPR.hot = -1;
    if (A.poseDrag >= 0 || A.posePicked < 0) return false;
    PJ J;
    if (!jointFor(A.posePicked, gPR, J)) return false;
    ringsFit(gPR, poseTS(), 55);
    gPR.hot = overUI ? -1 : ringsPick(gPR, poseTS(), GetMousePosition());
    if (gPR.hot < 0 || !IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return false;
    // the press: make sure what's edited exists (an animation's key at this moment), set it aside, and find which way
    // the value turns things
    J.set(gPR.hot, 0);
    gPoseSnap = A.design.pose;
    gPJ = J;
    int a = gPR.hot;
    Vector3 c = gPR.c, ax = gPR.ax[a];
    gPRsign = 1.0 / ringsGain([&](double v) { restoreSnap(); gPJ.set(a, v); return gPJ.probe(a); }, c, ax);
    restoreSnap();
    ringsBegin(gPR, a, poseTS(), GetMousePosition());
    return true;
}

// ---------------------------------------------------------------- move arrows (Sprocket-style)
// The picked point's arrows along the gun's length, height and across it: a fingertip (its finger reaches there), a
// hand on the gun (slid along the gun's side), a hand off the gun, and the gun in an animation.
Arrows gPA;
Vector3 gPAp0;
// where the arrows sit for `id`, and which axes it can move along; false if it has none
bool arrowsFor(int id, Arrows& g) {
    g.ax[0] = g.ax[1] = g.ax[2] = {0, 0, 0};
    const Pose P = viewPose();
    Frame F = bodyFrame();
    Vector3 O = gunPt({0, 0}, 0);
    Vector3 X = Vector3Normalize(Vector3Subtract(gunPt({10, 0}, 0), O)), Y = Vector3Normalize(Vector3Subtract(gunPt({0, -10}, 0), O)),
            Z = Vector3Normalize(Vector3Subtract(gunPt({0, 0}, 10), O));
    g.label[0] = "Along the gun"; g.label[1] = "Up"; g.label[2] = "Across";
    if (int fd, fs; fingerId(id, fd, fs) && A.poseHand >= 0) {
        int k = A.poseHand == 0 ? 0 : 1;
        Limb L = limbFor(F, k == 0 ? P.firing : P.support, k == 0 ? 1 : -1);
        if (!L.g.on) return false;
        g.c = tipOf(L.g, fd);
        for (auto& b : L.g.bones) if (b.digit == fd && b.seg == fs) g.c = handPt(L.g.f, b.b);
        g.ax[0] = X; g.ax[1] = Y; g.ax[2] = Z;
        return true;
    }
    if (id == 0 || id == 2 || id == 4) {
        const HandHold& h = id == 0 ? P.firing : id == 2 ? P.support : P.butt;
        if (!h.on) return false;
        g.c = gunPt(h.at, partZ(h.part));
        g.ax[0] = X; g.ax[1] = Y;   // (it stays on the part's side)
        return true;
    }
    if (id == 10 || id == 11) {
        ViewHands VH = viewHands();
        const HandHold& h = id == 10 ? VH.P.firing : VH.P.support;
        if (h.on) return false;
        g.c = sideLimb(F, VH, id - 10).g.wrist;
        g.ax[0] = X; g.ax[1] = Y; g.ax[2] = Z;
        return true;
    }
    return false;
}
// put `id` at `q` (world)
void arrowsApply(int id, Vector3 q) {
    Frame F = bodyFrame();
    if (int fd, fs; fingerId(id, fd, fs) && A.poseHand >= 0) {
        int k = A.poseHand == 0 ? 0 : 1, digit = fd;
        HandHold& h = *editHand(k);
        if (!h.digitsSet) { digitsOf(h, k == 0 ? "firing" : "support", h.digits, &A.design); h.digitsSet = true; }
        HandGeo g = limbFor(F, h, k == 0 ? 1 : -1).g;
        if (!g.on) return;
        Vector3 o = handPt(g.f, {0, 0, 0});
        Vector3 cx = Vector3Subtract(handPt(g.f, {1, 0, 0}), o), cy = Vector3Subtract(handPt(g.f, {0, 1, 0}), o), cz = Vector3Subtract(handPt(g.f, {0, 0, 1}), o);
        Matrix Mi = MatrixInvert(Matrix{cx.x, cy.x, cz.x, o.x, cx.y, cy.y, cz.y, o.y, cx.z, cy.z, cz.z, o.z, 0, 0, 0, 1});
        Vector3 l = Vector3Transform(q, Mi);
        for (int i = 0; i < 3; i++) reachJoint(h.digits, digit, fs, {l.x, l.y, l.z});   // (a few goes: it reaches in steps)
        return;
    }
    if (id == 0 || id == 2 || id == 4) {
        HandHold& h = *editHand(id / 2);
        Vector3 g = Vector3Transform(q, MatrixInvert(poseGunMatrix()));
        h.at = {std::round(g.x / U * 2) / 2, std::round(-g.y / U * 2) / 2};
        return;
    }
    if (id == 10 || id == 11) {
        HandHold& h = *editHand(id - 10);
        Vector3 d = Vector3Scale(Vector3Subtract(q, F.o), 1 / U);
        h.on = false; h.free = true;
        h.pos[0] = std::round(Vector3DotProduct(d, F.f)); h.pos[1] = std::round(Vector3DotProduct(d, F.u)); h.pos[2] = std::round(Vector3DotProduct(d, F.r));
        return;
    }
}
bool poseArrowsInput(bool overUI) {
    if (!CFG.poseArrows && gPA.axis < 0) return false;
    if (gPA.axis >= 0) {
        if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { gPA.axis = -1; commit(); return true; }
        bool snap = IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL);
        double d = arrowsDrag(gPA, GetMousePosition(), snap ? 5 * U : 0);
        arrowsApply(A.posePicked, Vector3Add(gPAp0, Vector3Scale(gPA.ax[gPA.axis], (float)d)));
        return true;
    }
    gPA.hot = -1;
    if (A.poseDrag >= 0 || A.posePicked < 0 || !arrowsFor(A.posePicked, gPA)) return false;
    arrowsFit(gPA, poseTS(), 60);
    gPA.hot = overUI ? -1 : arrowsPick(gPA, poseTS(), GetMousePosition());
    if (gPA.hot < 0 || !IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return false;
    gPAp0 = gPA.c;
    arrowsBegin(gPA, gPA.hot, poseTS(), GetMousePosition());
    return true;
}
void poseArrowsDraw() {
    if (!CFG.poseArrows && gPA.axis < 0) return;
    if (A.S && sim::animPlaying(*A.S)) return;
    if (gPA.axis < 0) {
        if (A.poseDrag >= 0 || A.posePicked < 0 || !arrowsFor(A.posePicked, gPA)) return;
        arrowsFit(gPA, poseTS(), 60);
    } else gPA.c = Vector3Add(gPAp0, Vector3Scale(gPA.ax[gPA.axis], (float)gPA.moved));
    arrowsDraw(gPA, poseTS(), "mm", 1 / U);
}
}  // namespace

// (tests) slide point `id` along arrow `axis` by `mm`, as a drag would; prints how far it really went that way
void poseArrowTest(int id, int axis, double mm) {
    A.posePicked = id;
    if (isFinger(id) && A.poseHand < 0) A.poseHand = 0;
    if (!arrowsFor(id, gPA) || Vector3Length(gPA.ax[axis]) < 0.5f) { std::printf("ARROWTEST: no arrow %d on %d\n", axis, id); return; }
    if (id <= 5 || isFinger(id)) editHand(isFinger(id) ? (A.poseHand == 0 ? 0 : 1) : id / 2);
    gPAp0 = gPA.c;
    Vector3 ax = gPA.ax[axis];
    arrowsApply(id, Vector3Add(gPAp0, Vector3Scale(ax, (float)(mm * U))));
    Arrows after; arrowsFor(id, after);
    Vector3 d = Vector3Subtract(after.c, gPAp0);
    float along = Vector3DotProduct(d, ax) / U, off = Vector3Length(Vector3Subtract(d, Vector3Scale(ax, Vector3DotProduct(d, ax)))) / U;
    std::printf("ARROWTEST point %d arrow %d (%s): asked %+.1f mm, moved %+.1f mm along it, %.1f mm off it\n", id, axis, gPA.label[axis], mm, along, off);
    commit();
}
// (tests) turn joint `id`'s ring `axis` by `deg`, as a drag would
void poseRingTest(int id, int axis, double deg) {
    A.posePicked = id;
    PJ J;
    if (!jointFor(id, gPR, J) || Vector3Length(gPR.ax[axis]) < 0.5f) { std::printf("RINGTEST: no ring %d on %d\n", axis, id); return; }
    J.set(axis, 0);
    gPoseSnap = A.design.pose;
    gPJ = J;
    Vector3 c = gPR.c, ax = gPR.ax[axis];
    Vector3 before = gPJ.probe(axis);
    gPRsign = 1.0 / ringsGain([&](double v) { restoreSnap(); gPJ.set(axis, v); return gPJ.probe(axis); }, c, ax);
    double v = ringsSolve([&](double x) { restoreSnap(); gPJ.set(axis, x); return gPJ.probe(axis); }, c, ax, deg, 1.0 / gPRsign);
    restoreSnap();
    gPJ.set(axis, v);
    Vector3 after = gPJ.probe(axis);
    // how far round the axis the probe went
    Vector3 a0 = Vector3Subtract(before, c), a1 = Vector3Subtract(after, c);
    a0 = Vector3Subtract(a0, Vector3Scale(ax, Vector3DotProduct(a0, ax))); a1 = Vector3Subtract(a1, Vector3Scale(ax, Vector3DotProduct(a1, ax)));
    double turned = std::atan2(Vector3DotProduct(Vector3CrossProduct(a0, a1), ax), Vector3DotProduct(a0, a1)) * RAD2DEG;
    std::printf("RINGTEST joint %d axis %d (%s): asked %+.1f, scale %+.2f, the joint turned %+.1f degrees about the ring's axis\n", id, axis, gPR.label[axis] ? gPR.label[axis] : "", deg, gPRsign, turned);
    commit();
}
static void poseRingsDraw() {
    if (!CFG.poseRings && gPR.axis < 0) return;
    if (A.S && sim::animPlaying(*A.S)) return;
    PJ J;
    if (gPR.axis < 0) {   // (what's picked now: its rings, where it is now)
        if (A.poseDrag >= 0 || A.posePicked < 0 || !jointFor(A.posePicked, gPR, J)) return;
        ringsFit(gPR, poseTS(), 55);
    }
    ringsDraw(gPR, poseTS(), A.cam.position);
}
// the finger dot under the mouse (-1: none)
static int fingerUnderMouse() {
    Vector2 m = GetMousePosition();
    int id = -1; float best = 9;
    for (auto& h : handles) if (isFinger(h.id)) { float d = Vector2Distance(h.s, m); if (d < best) { best = d; id = h.id; } }
    return id;
}
bool poseWantsWheel() { return A.posing && A.poseHand >= 0 && fingerUnderMouse() >= 0; }
void poseInput(bool overUI) {
    if (!overUI && GetMouseWheelMove() != 0 && !(A.S && sim::animPlaying(*A.S))) {   // the wheel over a finger's dot bends that joint
        int id = fingerUnderMouse(), fd, fs;
        if (id >= 0 && fingerId(id, fd, fs)) {
            HandHold& h = *editHand(A.poseHand == 0 ? 0 : 1);
            if (!h.digitsSet) { digitsOf(h, A.poseHand == 0 ? "firing" : "support", h.digits, &A.design); h.digitsSet = true; }
            DigitPose& d = h.digits[fd];
            float w = GetMouseWheelMove() * 5.f;
            if (IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT)) d.spread += w;
            else d.bend[fs] += w;
            clampDigit(fd, d);
            A.poseDigit = fd;
            commit();
        }
    }
    if (A.moveShow) { if (!(A.S && sim::animPlaying(*A.S))) moveSpotsInput(overUI); return; }   // (0.10.36) a move shown: its spots
    if (!(A.S && sim::animPlaying(*A.S)) && poseArrowsInput(overUI)) return;
    if (!(A.S && sim::animPlaying(*A.S)) && poseRingsInput(overUI)) return;
    if (A.S && sim::animPlaying(*A.S)) return;   // playing on the gun
    if (A.poseDrag < 0) {
        if (overUI || !IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return;
        Vector2 m = GetMousePosition();
        float best = 12;
        int id = -1;
        for (auto& h : handles) { float d = Vector2Distance(h.s, m); if (d < best) { best = d; id = h.id; } }
        if (id == 0) A.poseHand = 0;
        if (id == 2) A.poseHand = 1;
        if (int fd, fs; fingerId(id, fd, fs)) A.poseDigit = fd;
        // the first click picks a dot; press on it again to drag it, so picking never moves anything; a finger's dots
        // drag at once (the hand is already picked, and fingers are what's posed most)
        if (id < 0 || (id != A.posePicked && !isFinger(id))) { A.posePicked = id; return; }
        A.posePicked = id;
        A.poseDrag = id; A.posePress = m; A.poseLive = false;
        {   // a free drag starts: the plane facing the camera through what's dragged
            Ray r = mouseRay();
            dragN = Vector3Negate(r.direction);
            if (id == 10 || id == 11) { ViewHands VH = viewHands(); dragP0 = sideLimb(bodyFrame(), VH, id - 10).g.wrist; }
            if (id == 6) { gEyeStart = editable(); dragP0 = eyeWorld(gEyeStart); }   // the body: any way the view allows, across the gun too
        }
        return;
    }
    if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { if (A.poseLive) commit(); A.poseDrag = -1; return; }
    if (!A.poseLive) {   // a few pixels before anything moves
        if (Vector2Distance(GetMousePosition(), A.posePress) < 5 * CFG.uiScale) return;
        A.poseLive = true;
    }
    if (int fd, fs; fingerId(A.poseDrag, fd, fs)) {
        int side = A.poseHand == 0 ? 1 : -1, digit = fd;
        HandHold& h = *editHand(A.poseHand == 0 ? 0 : 1);
        if (!h.digitsSet) { digitsOf(h, A.poseHand == 0 ? "firing" : "support", h.digits, &A.design); h.digitsSet = true; }
        DigitPose& d = h.digits[digit];
        if (IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT)) {   // Shift: just curl it, up opens, down closes
            float dy = GetMouseDelta().y;
            const double share[3] = {0.35, 0.4, 0.25};
            if (fs < 2) d.bend[fs] += dy * 0.8;   // (a knuckle: only that joint)
            else for (int s = 0; s < 3; s++) d.bend[s] += dy * share[s] * 1.2;
            clampDigit(digit, d);
            return;
        }
        // the tip follows the mouse: along the mouse's line of sight, at the tip's present depth if it can reach that,
        // or else the nearest depth it can reach (so dragging over the palm brings the thumb onto the palm)
        HandGeo g = limbFor(bodyFrame(), h, side).g;
        if (!g.on) return;
        Vector3 o = handPt(g.f, {0, 0, 0});   // handPt is affine: origin plus three columns
        Vector3 cx = Vector3Subtract(handPt(g.f, {1, 0, 0}), o), cy = Vector3Subtract(handPt(g.f, {0, 1, 0}), o), cz = Vector3Subtract(handPt(g.f, {0, 0, 1}), o);
        Matrix Mi = MatrixInvert(Matrix{cx.x, cy.x, cz.x, o.x, cx.y, cy.y, cz.y, o.y, cx.z, cy.z, cz.z, o.z, 0, 0, 0, 1});
        Ray r = mouseRay();
        Vector3 ro = Vector3Transform(r.position, Mi), rd = Vector3Normalize(Vector3Subtract(Vector3Transform(Vector3Add(r.position, r.direction), Mi), ro));
        HV tip = digitJoint(h.digits, digit, fs), root{};
        double reach = 0;
        for (auto& b : g.bones) if (b.digit == digit && b.seg <= fs) { if (b.seg == 0) root = b.a; reach += std::sqrt((b.b.x - b.a.x) * (b.b.x - b.a.x) + (b.b.y - b.a.y) * (b.b.y - b.a.y) + (b.b.z - b.a.z) * (b.b.z - b.a.z)); }
        reach *= 0.95;
        auto along = [&](HV p) { return (p.x - ro.x) * rd.x + (p.y - ro.y) * rd.y + (p.z - ro.z) * rd.z; };
        double t = along(tip), tr = along(root);
        Vector3 c = Vector3Add(ro, Vector3Scale(rd, (float)tr));
        double off2 = (c.x - root.x) * (c.x - root.x) + (c.y - root.y) * (c.y - root.y) + (c.z - root.z) * (c.z - root.z);
        if (off2 < reach * reach) { double hw = std::sqrt(reach * reach - off2); t = std::clamp(t, tr - hw, tr + hw); }
        else t = tr;
        if (t <= 0) return;
        Vector3 hp = Vector3Add(ro, Vector3Scale(rd, (float)t));
        reachJoint(h.digits, digit, fs, {hp.x, hp.y, hp.z});
        return;
    }
    if (A.poseDrag >= 8 && A.poseDrag <= 11) {
        Ray rr = mouseRay();
        auto onDragPlane = [&](Vector3& out) {
            float den = Vector3DotProduct(rr.direction, dragN);
            if (std::fabs(den) < 1e-6f) return false;
            float t = Vector3DotProduct(Vector3Subtract(dragP0, rr.position), dragN) / den;
            if (t < 0) return false;
            out = Vector3Add(rr.position, Vector3Scale(rr.direction, t));
            return true;
        };
        Frame F = bodyFrame();
        if (A.poseDrag == 8 || A.poseDrag == 9) {   // swing the elbow round the shoulder-wrist line
            int k = A.poseDrag - 8, side = k == 0 ? 1 : -1;
            HandHold& h = *editHand(k);
            Limb L = limbFor(F, h, side);
            Vector3 s = L.arm.s, w = L.arm.w, dir = Vector3Normalize(Vector3Subtract(w, s));
            Vector3 pole = elbowPole(F, side > 0, h);
            Vector3 p0 = Vector3Normalize(Vector3Subtract(pole, Vector3Scale(dir, Vector3DotProduct(pole, dir))));
            Vector3 c = Vector3Lerp(s, w, 0.5f);
            float den = Vector3DotProduct(rr.direction, dir);
            Vector3 q;
            if (std::fabs(den) > 1e-4f) q = Vector3Add(rr.position, Vector3Scale(rr.direction, Vector3DotProduct(Vector3Subtract(c, rr.position), dir) / den));
            else q = Vector3Add(rr.position, Vector3Scale(rr.direction, Vector3Distance(rr.position, c)));
            Vector3 v = Vector3Subtract(q, c);
            v = Vector3Subtract(v, Vector3Scale(dir, Vector3DotProduct(v, dir)));
            if (Vector3Length(v) < 1e-5f) return;
            v = Vector3Normalize(v);
            double th = std::atan2(Vector3DotProduct(Vector3CrossProduct(p0, v), dir), Vector3DotProduct(p0, v)) * RAD2DEG;
            float sg = Vector3DotProduct(Vector3CrossProduct(dir, p0), F.u) >= 0 ? 1.f : -1.f;
            h.elbow = std::round(std::remainder(th * sg, 360.0));
            return;
        }
        if (A.poseDrag == 10 || A.poseDrag == 11) {   // place the hand: off the gun, anywhere
            HandHold& h = *editHand(A.poseDrag - 10);
            Vector3 q;
            if (!onDragPlane(q)) return;
            Vector3 d = Vector3Scale(Vector3Subtract(q, F.o), 1 / U);
            h.on = false; h.free = true;
            h.pos[0] = std::round(Vector3DotProduct(d, F.f)); h.pos[1] = std::round(Vector3DotProduct(d, F.u)); h.pos[2] = std::round(Vector3DotProduct(d, F.r));
            return;
        }
        return;
    }
    Ray r = mouseRay();
    auto onPlane = [&](float z, Vector3& out) {
        if (std::fabs(r.direction.z) < 1e-6f) return false;
        float t = (z - r.position.z) / r.direction.z;
        if (t < 0) return false;
        out = Vector3Add(r.position, Vector3Scale(r.direction, t));
        return true;
    };
    Matrix inv = MatrixInvert(poseGunMatrix());
    if (A.poseDrag == 6) { bodyDragTo(r); return; }
    HandHold& h = *editHand(A.poseDrag < 2 ? 0 : A.poseDrag < 4 ? 1 : 2);
    Vector3 p;
    if (!onPlane((float)partZ(h.part) * U, p)) return;
    Vector3 q = Vector3Transform(p, inv);
    V2 mm{q.x / U, -q.y / U};
    if (A.poseDrag % 2 == 0) {  // move it, onto whichever part is there
        h.at = mm;
        for (int i = (int)A.design.bodies.size() - 1; i >= 0; i--)
            if (sim::inPoly(mm.x, mm.y, A.design.bodies[i].pts)) { h.part = A.design.bodies[i].id; break; }
    } else {                     // turn it
        double a = std::atan2(mm.y - h.at.y, mm.x - h.at.x) * RAD2DEG;
        h.angle = std::round(a < 0 ? a + 360 : a);
    }
}

// (test) drag the body dot sideways on screen by px pixels, the way a mouse would
float gBodyDragPending = 0;
void poseBodyDragTest(float px) {
    static bool started = false;
    if (!started) { started = true; gBodyDragPending = px; return; }   // (later, once the view is set up)
    gBodyDragPending = 0;
    gEyeStart = editable();
    dragP0 = eyeWorld(gEyeStart);
    Vector2 sc = GetWorldToScreenEx(dragP0, A.cam, A.vw, A.vh);
    dragN = Vector3Negate(GetScreenToWorldRayEx(sc, A.cam, A.vw, A.vh).direction);
    bodyDragTo(GetScreenToWorldRayEx({sc.x + px, sc.y}, A.cam, A.vw, A.vh));
    BodyHold& h = editable(); h.set = true;
    std::printf("BODYDRAG: eye %.0f,%.0f,%.0f -> %.0f,%.0f,%.0f\n", gEyeStart.eye.x, gEyeStart.eye.y, gEyeStart.eyeZ, h.eye.x, h.eye.y, h.eyeZ);
}

