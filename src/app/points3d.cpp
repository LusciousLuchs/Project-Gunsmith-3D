// Gunsmith3D - the Move tool's 3D points (see points3d.hpp). Points are core's partPoints: a flat part's corners on its
// near face then its far face, a 3D mesh part's own corners. Moving single corners across the gun shapes a flat part in
// depth (its rounded corners made real corners first: shaping in depth keeps edges straight); a leaned part that needs
// that becomes a 3D mesh. Moving every corner alike, or pairs straight through it along and up, keeps it a plain part.
#include "app/points3d.hpp"
#include "app/view.hpp"
#include "app/gizmo.hpp"
#include "app/fonts.hpp"
#include "app/settings.hpp"
#include "app/units.hpp"
#include "carve.hpp"
#include "imgui.h"
#include "raymath.h"

#include <algorithm>
#include <cmath>
#include <set>
#include <cstdio>
#include <cstdlib>
#include <cstring>

namespace {
struct St {
    std::string part; int count = -1;       // whose points these are, and how many it had
    std::vector<int> sel;                   // picked points
    std::vector<std::pair<int, int>> edges; // picked edges (Edges)
    std::vector<int> lastVs;                // A.selVs as these picks left it (changed elsewhere: the picks follow it)
    int hover = -1, hoverPair = -1;         // the dot under the mouse, and the one on top of it (the same corner, far face)
    int hoverE = -1, hoverE2 = -1;          // the edge under the mouse (into pointEdges), and one on top of it
    // the drag
    bool drag = false, live = false;
    int how = 0;                            // 0 a dot or an edge, in the plane the view faces; 1 an arrow; 2 a square
    int plane = 2;                          // (how 0) the axis that plane faces
    Vector3 refHit{}, anchorW{};
    Vector2 press{};
    int lock = 0;                           // (how 0) X, Y or Z pressed while dragging: only that way
    bool converted = false;                 // made shaped in depth (or a mesh) for this drag
    bool own = false;                       // a leaned part moved in its own drawing
    BodyDef start, before;                  // the part at the press; and as the drag works from (after any conversion)
    std::vector<P3d> orig;                  // its points then
    std::vector<int> moving; std::vector<float> zs;   // what moves, and which way across (-1: a mirrored partner, 0: on the middle)
    P3d last{0, 0, 0};                      // the move so far (mm)
} P;
Arrows gA;

int selPart() { return A.sel.kind == 1 && A.sel.idx >= 0 && A.sel.idx < (int)A.design.bodies.size() ? A.sel.idx : -1; }
bool shiftDown() { return IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT); }
bool ctrlDown() { return IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL); }
bool has(const std::vector<int>& v, int k) { return std::find(v.begin(), v.end(), k) != v.end(); }
void addU(std::vector<int>& v, int k) { if (k >= 0 && !has(v, k)) v.push_back(k); }
void toggle(std::vector<int>& v, int k) { auto it = std::find(v.begin(), v.end(), k); if (it != v.end()) v.erase(it); else if (k >= 0) v.push_back(k); }
Vector3 pw(int i, const P3d& p) { return leanW(i, W3({p.x, p.y}, (float)(p.z * U) + bodyBias(i))); }
int pointCount(const BodyDef& b) { return meshShaped(b) ? (int)b.mesh.v.size() : points3DOn(b) ? 2 * (int)b.pts.size() : 0; }
ToScreen TS() { return [](Vector3 w) { return toScreen(w); }; }

bool modeOn() {
    return A.mode == Mode::Build && A.tool == Tool::Select && !A.rotateMode && !A.posing && (A.selMode == 1 || A.selMode == 2);
}
// Faces picked (Faces mode): their corners get the arrows too, to move a face any way, not just out along itself
bool facesOn() {
    int i = selPart();
    if (i < 0 || A.mode != Mode::Build || A.tool != Tool::Select || A.rotateMode || A.posing || A.selMode != 3 || A.selFaces.empty()) return false;
    const BodyDef& b = A.design.bodies[i];
    return !meshShaped(b) && points3DOn(b) && !A.faceDragging;
}
std::vector<int> facePoints(const BodyDef& b) {
    std::vector<int> out;
    int n = (int)b.pts.size();
    for (auto& f : A.selFaces) {
        if (f.kind == 0 && f.edge >= 0 && f.edge < n) for (int k : {f.edge, (f.edge + 1) % n, n + f.edge, n + (f.edge + 1) % n}) addU(out, k);
        if (f.kind == 1) for (int k = 0; k < n; k++) addU(out, k);
        if (f.kind == 2) for (int k = 0; k < n; k++) addU(out, n + k);
    }
    return out;
}
std::vector<int> cornersOf(const BodyDef& b, const std::vector<int>& sel) {
    std::vector<int> out;
    if (meshShaped(b)) return out;
    int n = (int)b.pts.size();
    std::set<int> s;
    for (int k : sel) if (k >= 0 && k < 2 * n) s.insert(k % n);
    return std::vector<int>(s.begin(), s.end());
}
void syncVs() {
    int i = selPart();
    if (i < 0) return;
    A.selVs = cornersOf(A.design.bodies[i], P.sel);
    P.lastVs = A.selVs;
    A.sel.v = A.selVs.empty() ? -1 : A.selVs[0];
}
void pairsFromVs(const BodyDef& b) {
    P.sel.clear(); P.edges.clear();
    if (meshShaped(b)) return;
    int n = (int)b.pts.size();
    for (int v : A.selVs) if (v >= 0 && v < n) { addU(P.sel, v); addU(P.sel, n + v); }
    P.lastVs = A.selVs;
}
void selFromEdges() {
    P.sel.clear();
    for (auto& e : P.edges) { addU(P.sel, e.first); addU(P.sel, e.second); }
}
bool hasEdge(std::pair<int, int> e) {
    for (auto& f : P.edges) if ((f.first == e.first && f.second == e.second) || (f.first == e.second && f.second == e.first)) return true;
    return false;
}
void toggleEdge(std::pair<int, int> e) {
    for (size_t k = 0; k < P.edges.size(); k++)
        if ((P.edges[k].first == e.first && P.edges[k].second == e.second) || (P.edges[k].first == e.second && P.edges[k].second == e.first)) { P.edges.erase(P.edges.begin() + k); return; }
    P.edges.push_back(e);
}
// the plane facing the view most (0: x, 1: y, 2: z) and a ray's hit on it through p
int facingAxis() {
    Vector3 v = mouseRay().direction;
    float vx = std::fabs(v.x), vy = std::fabs(v.y), vz = std::fabs(v.z);
    return vz >= vx && vz >= vy ? 2 : vy >= vx ? 1 : 0;
}
bool rayAxisPlane(Ray r, int ax, Vector3 p, Vector3& hit) {
    float dir = ax == 0 ? r.direction.x : ax == 1 ? r.direction.y : r.direction.z;
    float org = ax == 0 ? r.position.x : ax == 1 ? r.position.y : r.position.z;
    float at = ax == 0 ? p.x : ax == 1 ? p.y : p.z;
    if (std::fabs(dir) < 0.03f) return false;
    float t = (at - org) / dir;
    if (t <= 0) return false;
    hit = Vector3Add(r.position, Vector3Scale(r.direction, t));
    return true;
}
float perPxWorld() { return (A.ortho ? A.orthoH : A.dist * 2 * std::tan(20 * DEG2RAD)) / std::max(1, A.vh); }

// what a move takes along: the picks, and with Symmetry each one's partner on the other side of the part (mirrored across)
void buildMoving(const BodyDef& b) {
    P.moving = P.sel; P.zs.assign(P.sel.size(), 1.f);
    if (!CFG.symmetry) return;
    for (size_t k = 0; k < P.sel.size(); k++) {
        int q = pointPartner(b, P.sel[k]);
        if (q < 0) continue;
        if (q == P.sel[k]) { P.zs[k] = 0; continue; }   // (on the middle: it stays there)
        if (has(P.moving, q)) continue;
        P.moving.push_back(q); P.zs.push_back(-1.f);
    }
}
bool pairClosed(const BodyDef& b) {
    for (int k : P.moving) { int q = pointPartner(b, k); if (q >= 0 && q != k && !has(P.moving, q)) return false; }
    return true;
}
// A move that needs the part shaped in depth (corners going their own way across): rounded corners become real corners
// first (only straight edges are shaped in depth), and a leaned part becomes a 3D mesh (its lean put into its corners).
// The picks follow onto the new corners.
void ensureForm(int i, P3d d, Vector3 ownZ) {
    if (P.converted || meshShaped(P.before)) return;
    const BodyDef& b0 = P.before;
    int n0 = (int)b0.pts.size();
    bool all = (int)P.moving.size() == 2 * n0;
    for (float z : P.zs) all = all && z > 0;
    bool need = !pairClosed(b0) || (std::fabs(d.z) > 1e-9 && !all);
    if (P.own) need = need || std::fabs(ownZ.z) > 1e-7f;
    if (!need) return;
    BodyDef b = b0;
    std::vector<int> from;
    bool baked = bakeCurves(b, &from);
    if (baked) {
        int n1 = (int)b.pts.size();
        auto picked = [&](const std::vector<int>& set, int src, int off) {   // was this new corner's source picked (on this face)?
            if (src >= 0) return has(set, src + off);
            int e = -1 - src;
            return has(set, e + off) && has(set, (e + 1) % n0 + off);
        };
        auto zsOf = [&](int src, int off) -> float {
            int k = src >= 0 ? src : -1 - src;
            for (size_t m = 0; m < P.moving.size(); m++) if (P.moving[m] == k + off) return P.zs[m];
            return 1.f;
        };
        std::vector<int> sel, mov; std::vector<float> zs;
        for (int face = 0; face < 2; face++)
            for (int j = 0; j < n1; j++) {
                int src = from[j];
                if (picked(P.sel, src, face * n0)) sel.push_back(j + face * n1);
                if (picked(P.moving, src, face * n0)) { mov.push_back(j + face * n1); zs.push_back(zsOf(src, face * n0)); }
            }
        P.sel = sel; P.moving = mov; P.zs = zs;
        std::vector<std::pair<int, int>> ed;
        for (auto& e : pointEdges(b)) if (has(P.sel, e.first) && has(P.sel, e.second)) ed.push_back(e);
        P.edges = ed;
    }
    if (P.own) {
        meshFromPart(b);   // (meshSync puts the lean into the corners: near ones first, then far, as the points were)
        P.own = false;
        toast("This part was leaned: it's a 3D mesh now, so its corners can go anywhere.");
    } else if (baked) {
        static bool told = false;
        if (!told) { told = true; toast("Its rounded corners are real corners now, so each one can be moved on its own."); }
    }
    P.before = b;
    P.orig = partPoints(b);
    P.converted = true;
    A.design.bodies[i] = b;
    P.count = pointCount(b);
    syncVs();
}
void apply(int i, P3d d) {
    std::vector<P3d> p = P.orig;
    for (size_t k = 0; k < P.moving.size(); k++) {
        int v = P.moving[k];
        if (v < 0 || v >= (int)p.size()) continue;
        p[v].x += d.x; p[v].y += d.y; p[v].z += d.z * P.zs[k];
    }
    BodyDef b = P.before;
    setPartPoints(b, p);
    A.design.bodies[i] = b;
    P.last = d;
}
// the move since the press: in the world, then in design mm (a leaned part: its own drawing)
Vector3 worldDelta() {
    Vector2 m = GetMousePosition();
    if (P.how == 1) return Vector3Scale(gA.ax[gA.axis], (float)arrowsDrag(gA, m));
    if (P.how == 2) return arrowsPlaneDrag(gA, mouseRay());
    if (P.lock) {
        Vector3 a = P.lock == 1 ? Vector3{1, 0, 0} : P.lock == 2 ? Vector3{0, 1, 0} : Vector3{0, 0, 1};
        Vector2 s0 = toScreen(P.anchorW), s1 = toScreen(Vector3Add(P.anchorW, a));
        Vector2 dir = Vector2Subtract(s1, s0);
        float l2 = Vector2LengthSqr(dir);
        if (l2 > 4) return Vector3Scale(a, Vector2DotProduct(Vector2Subtract(m, P.press), dir) / l2);
        return Vector3Scale(a, -(m.y - P.press.y) * perPxWorld());   // (looking straight along it: the mouse's up and down)
    }
    Vector3 hit;
    if (!rayAxisPlane(mouseRay(), P.plane, P.anchorW, hit)) return W3({P.last.x, P.last.y}, (float)(P.last.z * U));
    return Vector3Subtract(hit, P.refHit);
}
P3d toMMd(int i, Vector3 dw, Vector3* ownOut) {
    Vector3 o = dw;
    if (P.own) { Ray r{{0, 0, 0}, dw}; o = unleanRay(i, r).direction; }
    if (ownOut) *ownOut = o;
    bool snap = A.snapOn && !IsKeyDown(KEY_LEFT_ALT) && !IsKeyDown(KEY_RIGHT_ALT);
    return {snapv(o.x / U, snap), snapv(-o.y / U, snap), snapv(o.z / U, snap)};
}
void setupGizmo(int i) {
    const BodyDef& b = A.design.bodies[i];
    auto pts = partPoints(b);
    Vector3 c{0, 0, 0}; int n = 0;
    for (int k : P.sel) if (k >= 0 && k < (int)pts.size()) { c = Vector3Add(c, pw(i, pts[k])); n++; }
    if (n) c = Vector3Scale(c, 1.f / n);
    gA.c = c;
    gA.ax[0] = {1, 0, 0}; gA.ax[1] = {0, 1, 0}; gA.ax[2] = {0, 0, 1};
    gA.label[0] = "Along"; gA.label[1] = "Up"; gA.label[2] = "Across";
    gA.planes = true;
    arrowsFit(gA, TS(), 70);
}
void begin(int i, int how, Vector3 anchorW) {
    P.drag = true; P.live = false; P.how = how; P.press = GetMousePosition(); P.lock = 0; P.converted = false; P.last = {0, 0, 0};
    P.start = P.before = A.design.bodies[i];
    P.orig = partPoints(P.before);
    P.own = leaned(i) && !meshShaped(P.before);
    buildMoving(P.before);
    P.plane = facingAxis();
    P.anchorW = anchorW;
    if (!rayAxisPlane(mouseRay(), P.plane, anchorW, P.refHit)) P.refHit = anchorW;
    if (how == 1) arrowsBegin(gA, gA.hot, TS(), P.press);
    if (how == 2) arrowsPlaneBegin(gA, gA.hot, mouseRay());
}
void finish(int i) {
    bool moved = P.live && (std::fabs(P.last.x) > 1e-9 || std::fabs(P.last.y) > 1e-9 || std::fabs(P.last.z) > 1e-9);
    P.drag = false; gA.axis = -1;
    if (i < 0) return;
    if (moved || P.converted) {
        A.nextLabel = TextFormat("Moved %d point%s of %s", (int)P.sel.size(), P.sel.size() == 1 ? "" : "s", A.design.bodies[i].name.c_str());
        commit();
    } else A.design.bodies[i] = P.start;
}
void hoverAt(int i, Vector2 m) {
    P.hover = P.hoverPair = P.hoverE = P.hoverE2 = -1;
    const BodyDef& b = A.design.bodies[i];
    auto pts = partPoints(b);
    std::vector<Vector2> s(pts.size());
    for (size_t k = 0; k < pts.size(); k++) s[k] = toScreen(pw(i, pts[k]));
    if (A.selMode == 1) {
        float best = 1e9f;
        for (size_t k = 0; k < pts.size(); k++) {
            float d = Vector2Distance(s[k], m);
            if (d > 8) continue;
            float score = std::floor(d / 3) * 1000 + Vector3Distance(A.cam.position, pw(i, pts[k])) / U;
            if (score < best) { best = score; P.hover = (int)k; }
        }
        if (P.hover >= 0) {
            int q = pointPartner(b, P.hover);
            if (q >= 0 && q != P.hover && Vector2Distance(s[q], s[P.hover]) < 2.5f) P.hoverPair = q;   // (seen straight through: both)
        }
        return;
    }
    auto ed = pointEdges(b);
    float best = 1e9f;
    for (size_t e = 0; e < ed.size(); e++) {
        Vector2 a = s[ed[e].first], c = s[ed[e].second];
        if (Vector2Distance(a, c) < 4) continue;   // (end on)
        double d2; sim::closestOnSeg({m.x, m.y}, {a.x, a.y}, {c.x, c.y}, &d2);
        float d = (float)std::sqrt(d2);
        if (d > 8) continue;
        P3d mid{(pts[ed[e].first].x + pts[ed[e].second].x) / 2, (pts[ed[e].first].y + pts[ed[e].second].y) / 2, (pts[ed[e].first].z + pts[ed[e].second].z) / 2};
        float score = std::floor(d / 3) * 1000 + Vector3Distance(A.cam.position, pw(i, mid)) / U;
        if (score < best) { best = score; P.hoverE = (int)e; }
    }
    if (P.hoverE >= 0) {   // the same edge on the other face, right on top of it (seen straight through): both
        int a = pointPartner(b, ed[P.hoverE].first), c = pointPartner(b, ed[P.hoverE].second);
        for (size_t e = 0; e < ed.size() && a >= 0 && c >= 0; e++) {
            if ((int)e == P.hoverE) continue;
            if (!((ed[e].first == a && ed[e].second == c) || (ed[e].first == c && ed[e].second == a))) continue;
            if (Vector2Distance(s[a], s[ed[P.hoverE].first]) < 2.5f && Vector2Distance(s[c], s[ed[P.hoverE].second]) < 2.5f) P.hoverE2 = (int)e;
        }
    }
}
}  // namespace

bool p3Shown() {
    int i = selPart();
    return i >= 0 && modeOn() && points3DOn(A.design.bodies[i]) && partShown(A.design, A.design.bodies[i]);
}
bool p3Busy() { return P.drag; }
bool p3Hovering() { return P.drag || ((p3Shown() || facesOn()) && (P.hover >= 0 || P.hoverE >= 0 || gA.hot >= 0)); }
int p3Count() { return (int)P.sel.size(); }
void p3Clear() { P.sel.clear(); P.edges.clear(); }

namespace {
// (tests, screenshots) GUNSMITH_P3="mode:k,k,...[:dx,dy,dz]": with --select, Points (1) or Edges (2), those points picked
// at frame 8, then moved by that much (mm; symmetry as set); the part's points and kind are printed before and after
void p3TestHook() {
    static int frame = 0;
    const char* e = std::getenv("GUNSMITH_P3");
    if (!e || ++frame != 8) return;
    int i = selPart();
    if (i < 0) { std::printf("P3: nothing selected\n"); return; }
    std::string s = e;
    int mode = std::atoi(s.c_str());
    size_t c1 = s.find(':'), c2 = c1 == std::string::npos ? c1 : s.find(':', c1 + 1);
    A.tool = Tool::Select; A.rotateMode = false; A.selMode = mode;
    P.sel.clear(); P.edges.clear(); P.part = A.design.bodies[i].id; P.count = pointCount(A.design.bodies[i]);
    std::string ks = c1 == std::string::npos ? "" : s.substr(c1 + 1, c2 == std::string::npos ? std::string::npos : c2 - c1 - 1);
    for (const char* q = ks.c_str(); *q;) { P.sel.push_back(std::atoi(q)); const char* n = std::strchr(q, ','); if (!n) break; q = n + 1; }
    if (getenv("GUNSMITH_P3ALL")) { P.sel.clear(); for (int k = 0; k < P.count; k++) P.sel.push_back(k); }
    syncVs();
    auto dump = [&](const char* when) {
        const BodyDef& b = A.design.bodies[A.sel.idx];
        auto pts = partPoints(b);
        std::printf("P3 %s: %s, %d points, %s, z %.2f thick %.2f\n", when, b.name.c_str(), (int)pts.size(),
                    meshShaped(b) ? "mesh" : depthShaped(b) ? "shaped in depth" : "plain", b.z, b.thick);
        for (size_t k = 0; k < pts.size() && k < 24; k++) std::printf("  %zu: %.2f %.2f %.2f%s\n", k, pts[k].x, pts[k].y, pts[k].z, has(P.sel, (int)k) ? "  *" : "");
    };
    dump("before");
    if (c2 != std::string::npos) {
        P3d d{0, 0, 0};
        std::sscanf(s.c_str() + c2 + 1, "%lf,%lf,%lf", &d.x, &d.y, &d.z);
        p3MoveBy(d, "Moved points (test)");
        dump("after");
    }
}
}  // namespace

void p3Frame() {
    p3TestHook();
    if (P.drag) return;   // (nothing changes under a drag)
    int i = selPart();
    std::string id = i >= 0 ? A.design.bodies[i].id : "";
    int cnt = i >= 0 ? pointCount(A.design.bodies[i]) : -1;
    if (id != P.part) { P.sel.clear(); P.edges.clear(); P.part = id; P.count = cnt; P.lastVs.clear(); }
    if (i < 0) return;
    const BodyDef& b = A.design.bodies[i];
    if (facesOn()) { P.sel = facePoints(b); P.edges.clear(); P.count = cnt; return; }
    if (cnt != P.count) {   // corners added or taken away (split, deleted, made a mesh...): what A.selVs says now
        P.count = cnt;
        if (meshShaped(b)) { P.sel.clear(); P.edges.clear(); } else pairsFromVs(b);
        return;
    }
    if (!meshShaped(b)) {   // the picked corners changed elsewhere (the panel, the old tools): both faces of each
        std::vector<int> a = A.selVs, c = cornersOf(b, P.sel);
        std::sort(a.begin(), a.end());
        a.erase(std::unique(a.begin(), a.end()), a.end());
        if (a != c) pairsFromVs(b);
    }
    for (size_t k = 0; k < P.sel.size();) { if (P.sel[k] < 0 || P.sel[k] >= cnt) P.sel.erase(P.sel.begin() + k); else k++; }
}

bool p3Input(bool overUI) {
    p3Frame();
    int i = selPart();
    if (P.drag) {
        if (i < 0 || A.design.bodies[i].id != P.part) { P.drag = false; gA.axis = -1; return true; }
        if (IsKeyPressed(KEY_ESCAPE) || IsMouseButtonPressed(MOUSE_BUTTON_RIGHT)) {   // put it back as it was
            A.design.bodies[i] = P.start; P.drag = false; gA.axis = -1;
            P.count = pointCount(P.start);
            return true;
        }
        if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { finish(i); return true; }
        if (!P.live && Vector2Distance(GetMousePosition(), P.press) >= 5 * CFG.uiScale) P.live = true;
        if (!P.live) return true;
        if (P.how == 0 && !ImGui::GetIO().WantCaptureKeyboard)
            for (auto [key, ax] : {std::pair{KEY_X, 1}, std::pair{KEY_Y, 2}, std::pair{KEY_Z, 3}})
                if (IsKeyPressed(key)) P.lock = P.lock == ax ? 0 : ax;
        Vector3 dw = worldDelta(), own;
        auto oneWay = [&](P3d& d) {   // (a lock: exactly the one way)
            if (P.how != 0 || !P.lock) return;
            if (P.lock != 1) d.x = 0;
            if (P.lock != 2) d.y = 0;
            if (P.lock != 3) d.z = 0;
        };
        P3d d = toMMd(i, dw, &own);
        oneWay(d);
        ensureForm(i, d, own);   // (a leaned part may have become a mesh: then it moves the world's way)
        if (!P.own) { d = toMMd(i, dw, nullptr); oneWay(d); }
        apply(i, d);
        return true;
    }
    bool points = p3Shown(), faces = facesOn();
    if (!points && !faces) { P.hover = P.hoverPair = P.hoverE = P.hoverE2 = -1; gA.hot = -1; return false; }
    Vector2 m = GetMousePosition();
    gA.hot = -1;
    if (!P.sel.empty() && CFG.editArrows && !overUI && A.dragKind == 0 && !A.boxing) { setupGizmo(i); gA.hot = arrowsPick(gA, TS(), m); }
    if (faces && !points) {
        if (gA.hot >= 0 && IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) { begin(i, gA.hot < 3 ? 1 : 2, gA.c); return true; }
        return false;
    }
    if (ctrlDown() && IsKeyPressed(KEY_A) && !ImGui::GetIO().WantCaptureKeyboard) {   // every point
        P.sel.clear(); P.edges.clear();
        for (int k = 0; k < pointCount(A.design.bodies[i]); k++) P.sel.push_back(k);
        if (A.selMode == 2) for (auto& e : pointEdges(A.design.bodies[i])) P.edges.push_back(e);
        syncVs();
        return true;
    }
    if (overUI || A.dragKind != 0 || A.boxing) { P.hover = P.hoverE = -1; return false; }
    hoverAt(i, m);
    if (!IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return false;
    if (gA.hot >= 0) { begin(i, gA.hot < 3 ? 1 : 2, gA.c); return true; }
    if (A.selMode == 2 && ctrlDown()) return false;   // (Ctrl-drag an edge: pull out a step, as before)
    const BodyDef& b = A.design.bodies[i];
    auto pts = partPoints(b);
    {   // a second click on an edge: a new corner there
        float now = (float)GetTime();
        bool dbl = now - A.lastClickT < 0.32f && Vector2Distance(m, A.lastClickPos) < 6;
        if (dbl && P.hover < 0) {
            if (A.selMode == 2 && P.hoverE >= 0 && !meshShaped(b)) {   // through the part (a corner's line across it): split it there
                auto e = pointEdges(b)[P.hoverE];
                int n = (int)b.pts.size();
                if (pointPartner(b, e.first) == e.second && !b.round && b.tiltX == 0 && b.tiltY == 0) {
                    BodyDef nb = b;
                    int nv = splitSideEdge(nb, e.first % n);
                    if (nv < 0) { toast("This part's side edge can't be split."); return true; }
                    A.design.bodies[i] = nb;
                    P.sel = {nv}; P.edges.clear(); P.count = pointCount(nb);
                    A.nextLabel = "Split a side edge";
                    commit();
                    toast("Split it: the part is a 3D mesh now, with a corner in the middle to pull.");
                    return true;
                }
            }
            return false;   // (on the front face's outline: the usual new corner)
        }
        A.lastClickT = now; A.lastClickPos = m;
    }
    if (A.selMode == 1 && P.hover >= 0) {
        if (shiftDown()) {   // Shift: add it (or take it out)
            toggle(P.sel, P.hover);
            if (P.hoverPair >= 0) { if (has(P.sel, P.hover)) addU(P.sel, P.hoverPair); else toggle(P.sel, P.hoverPair); }
            syncVs();
            return true;
        }
        if (!has(P.sel, P.hover)) { P.sel = {P.hover}; if (P.hoverPair >= 0) P.sel.push_back(P.hoverPair); P.edges.clear(); syncVs(); }
        begin(i, 0, pw(i, pts[P.hover]));
        return true;
    }
    if (A.selMode == 2 && P.hoverE >= 0) {
        auto ed = pointEdges(b);
        auto e = ed[P.hoverE];
        if (shiftDown()) {
            toggleEdge(e);
            if (P.hoverE2 >= 0) { if (hasEdge(e)) { if (!hasEdge(ed[P.hoverE2])) P.edges.push_back(ed[P.hoverE2]); } else if (hasEdge(ed[P.hoverE2])) toggleEdge(ed[P.hoverE2]); }
            selFromEdges(); syncVs();
            return true;
        }
        if (!hasEdge(e)) { P.edges = {e}; if (P.hoverE2 >= 0) P.edges.push_back(ed[P.hoverE2]); selFromEdges(); syncVs(); }
        P3d mid{(pts[e.first].x + pts[e.second].x) / 2, (pts[e.first].y + pts[e.second].y) / 2, (pts[e.first].z + pts[e.second].z) / 2};
        begin(i, 0, pw(i, mid));
        return true;
    }
    return false;
}

bool p3BoxPick(Rectangle r, bool add) {
    int i = selPart();
    if (i < 0 || !p3Shown()) return false;
    const BodyDef& b = A.design.bodies[i];
    auto pts = partPoints(b);
    std::vector<Vector2> s(pts.size());
    for (size_t k = 0; k < pts.size(); k++) s[k] = toScreen(pw(i, pts[k]));
    if (!add) { P.sel.clear(); P.edges.clear(); }
    if (A.selMode == 1) {
        for (size_t k = 0; k < pts.size(); k++) if (CheckCollisionPointRec(s[k], r)) addU(P.sel, (int)k);
        if (!P.sel.empty()) toast(TextFormat("%d point%s picked. Drag the arrows (or a picked dot) to move them.", (int)P.sel.size(), P.sel.size() == 1 ? "" : "s"));
    } else {
        for (auto& e : pointEdges(b)) if (CheckCollisionPointRec(s[e.first], r) && CheckCollisionPointRec(s[e.second], r) && !hasEdge(e)) P.edges.push_back(e);
        selFromEdges();
        if (!P.edges.empty()) toast(TextFormat("%d edge%s picked. Drag the arrows (or a picked edge) to move them.", (int)P.edges.size(), P.edges.size() == 1 ? "" : "s"));
    }
    syncVs();
    return true;
}

bool p3Middle(P3d& c) {
    int i = selPart();
    if (i < 0 || P.sel.empty()) return false;
    auto pts = partPoints(A.design.bodies[i]);
    c = {0, 0, 0}; int n = 0;
    for (int k : P.sel) if (k >= 0 && k < (int)pts.size()) { c.x += pts[k].x; c.y += pts[k].y; c.z += pts[k].z; n++; }
    if (!n) return false;
    c = {c.x / n, c.y / n, c.z / n};
    return true;
}

void p3MoveBy(P3d d, const char* label, bool doCommit) {
    int i = selPart();
    if (i < 0 || P.sel.empty() || P.drag) return;
    P.start = P.before = A.design.bodies[i];
    P.orig = partPoints(P.before);
    P.own = leaned(i) && !meshShaped(P.before);
    P.converted = false;
    buildMoving(P.before);
    Vector3 own{0, 0, 0};
    if (P.own) {   // (the move as seen, into a leaned part's own drawing)
        Ray r{{0, 0, 0}, {(float)(d.x * U), (float)(-d.y * U), (float)(d.z * U)}};
        own = unleanRay(i, r).direction;
    }
    ensureForm(i, d, own);
    if (P.own) d = {own.x / U, -own.y / U, own.z / U};
    apply(i, d);
    A.nextLabel = label ? label : "Moved points";
    if (doCommit) commit();
}

bool p3Nudge(double dx, double dy, double dz) {
    if (!p3Shown() || P.sel.empty()) return false;
    p3MoveBy({dx, dy, dz}, "Nudged points");
    return true;
}

bool p3Delete() {
    int i = selPart();
    if (i < 0 || !p3Shown() || P.sel.empty()) return false;
    BodyDef& b = A.design.bodies[i];
    if (!meshShaped(b)) return false;   // (a flat part's corners go both faces at once: the usual way)
    if (!meshRemoveVerts(b.mesh, P.sel)) { toast("That would leave too little of the part."); return true; }
    P.sel.clear(); P.edges.clear(); P.count = pointCount(b);
    A.nextLabel = "Removed corners of " + b.name;
    commit();
    return true;
}

void p3Draw() {
    int i = selPart();
    bool points = p3Shown(), faces = facesOn();
    if (!points && !faces) return;
    const BodyDef& b = A.design.bodies[i];
    Vector2 m = GetMousePosition();
    if (points) {
        auto pts = partPoints(b);
        int np = (int)pts.size();
        bool flat = !meshShaped(b);
        int n = flat ? np / 2 : 0;
        bool camFront = A.cam.position.z >= bodyZ(i);
        std::vector<Vector2> s(np);
        for (int k = 0; k < np; k++) s[k] = toScreen(pw(i, pts[k]));
        auto front = [&](int k) { return !flat || ((k < n) == camFront); };
        std::vector<int> follow;   // what Symmetry takes along
        if (CFG.symmetry) for (int k : P.sel) { int q = pointPartner(b, k); if (q >= 0 && q != k && !has(P.sel, q)) follow.push_back(q); }
        if (A.selMode == 2) {   // edges: the picked ones thick, the one under the mouse lit
            auto ed = pointEdges(b);
            for (auto& e : P.edges) if (e.first < np && e.second < np) DrawLineEx(s[e.first], s[e.second], 4.f, Color{255, 160, 40, 255});
            for (int e : {P.hoverE, P.hoverE2})
                if (e >= 0 && e < (int)ed.size() && !P.drag) DrawLineEx(s[ed[e].first], s[ed[e].second], 3.f, Color{120, 230, 200, 230});
            for (int k : P.sel) if (k < np) DrawCircleV(s[k], 3.f, Color{255, 205, 60, 255});
            if (P.hoverE >= 0 && !P.drag && P.edges.size() < 2)
                viewText("Click: pick this edge   Shift: add it   Drag: move it (X, Y or Z: only that way)", m.x + 14, m.y + 14, 12, Color{120, 230, 200, 230});
        } else {
            // the face away from you first (round dots, fainter), then the one toward you (squares); a corner seen straight
            // through (both on one spot) is one square
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < np; k++) {
                    bool fr = front(k);
                    if ((pass == 0) == fr) continue;
                    int q = flat ? pointPartner(b, k) : -1;
                    bool stacked = q >= 0 && Vector2Distance(s[k], s[q]) < 2.5f;
                    if (stacked && !fr) continue;
                    bool picked = has(P.sel, k), pickedQ = stacked && has(P.sel, q);
                    bool hot = (k == P.hover || (stacked && q == P.hover)) && !P.drag;
                    bool follows = has(follow, k) || (stacked && has(follow, q));
                    Color line{255, 205, 60, 255}, fill{20, 24, 32, 230};
                    if (picked || pickedQ) fill = Color{255, 205, 60, 255};
                    if (follows && !(picked || pickedQ)) line = Color{255, 140, 60, 255};
                    if (fr) {
                        float r = hot ? 6.f : 4.5f;
                        DrawRectangleRec({s[k].x - r, s[k].y - r, 2 * r, 2 * r}, fill);
                        if (stacked && picked != pickedQ) DrawTriangle({s[k].x - r, s[k].y + r}, {s[k].x + r, s[k].y + r}, {s[k].x + r, s[k].y - r}, Color{20, 24, 32, 230});   // (half: one face of it)
                        DrawRectangleLinesEx({s[k].x - r, s[k].y - r, 2 * r, 2 * r}, 1.5f, line);
                    } else {
                        float r = hot ? 5.f : 3.5f;
                        Color f2 = fill; if (!(picked || pickedQ)) f2.a = 150;
                        Color l2 = line; l2.a = picked ? 255 : 170;
                        DrawCircleV(s[k], r, f2);
                        DrawCircleLinesV(s[k], r, l2);
                    }
                    if (flat && fr) A.handles.insert(A.handles.begin(), {s[k], 0, i, k % n});   // (right click: delete the corner)
                }
            if (P.hover >= 0 && !P.drag) {
                const char* t = P.hoverPair >= 0 ? "This corner (both faces): click to pick, Shift: add, drag: move"
                              : flat ? (front(P.hover) ? "Corner on the face toward you: click to pick, Shift: add, drag: move"
                                                       : "Corner on the far face: click to pick, Shift: add, drag: move")
                                     : "Corner: click to pick, Shift: add, drag: move";
                viewText(t, m.x + 14, m.y + 14, 12, Color{255, 205, 60, 230});
            }
        }
    }
    if (P.drag && P.how == 0 && P.live) {
        static const char* L[4] = {"", "  (along only)", "  (up only)", "  (across only)"};
        viewText(TextFormat("%+.1f along, %+.1f up, %+.1f across mm%s", P.last.x, -P.last.y, P.last.z, L[P.lock]), m.x + 16, m.y + 16, 13, Color{255, 225, 90, 255});
    }
    if (!P.sel.empty() && CFG.editArrows && !(P.drag && P.how == 0)) {
        setupGizmo(i);
        arrowsDraw(gA, TS(), "mm", 1 / U);
    }
}

// ---------------------------------------------------------------- shapes drawn from the top or the front
namespace {
struct Sh { bool on = false; int ax = 2; double at = 0; P3d a{0, 0, 0}, b{0, 0, 0}; } SH;
double middleAlong(int ax) {   // the plane's place: through the selected part's middle, else the middle of the gun
    auto& D = A.design;
    auto pick = [&](const BodyDef& d) { V2 c = centroidOf(d); return ax == 1 ? c.y : c.x; };
    int i = selPart();
    if (i >= 0) return pick(D.bodies[i]);
    double s = 0; int n = 0;
    for (auto& d : D.bodies) if (!d.magazine && d.pts.size() >= 3) { s += pick(d); n++; }
    return n ? s / n : 0;
}
bool planePoint(int ax, double at, P3d& out) {   // the mouse on the plane (design mm), snapped
    Ray r = mouseRay();
    Vector3 p = W3({ax == 0 ? at : 0, ax == 1 ? at : 0}, 0), hit;
    if (!rayAxisPlane(r, ax, p, hit)) return false;
    bool snap = A.snapOn && !IsKeyDown(KEY_LEFT_ALT) && !IsKeyDown(KEY_RIGHT_ALT);
    out = {snapv(hit.x / U, snap), snapv(-hit.y / U, snap), snapv(hit.z / U, snap)};
    if (ax == 0) out.x = at; else out.y = at;
    return true;
}
// a point's two coordinates in the plane: from the top (x along, z across), from the front (z across, y down)
V2 inPlane(int ax, P3d p) { return ax == 1 ? V2{p.x, p.z} : V2{p.z, p.y}; }
P3d outOfPlane(int ax, double at, V2 q) { return ax == 1 ? P3d{q.x, at, q.y} : P3d{at, q.y, q.x}; }
}  // namespace

bool p3ShapeOn() { return SH.on; }

bool p3ShapeBegin() {
    if (A.tool != Tool::Rect && A.tool != Tool::Circle) return false;
    int ax = facingAxis();
    if (ax == 2) return false;
    SH = {};
    SH.ax = ax; SH.at = middleAlong(ax);
    if (!planePoint(ax, SH.at, SH.a)) return false;
    SH.b = SH.a; SH.on = true;
    return true;
}

void p3ShapeEnd() {
    if (!SH.on) return;
    SH.on = false;
    planePoint(SH.ax, SH.at, SH.b);
    V2 a = inPlane(SH.ax, SH.a), c = inPlane(SH.ax, SH.b);
    double u0 = std::min(a.x, c.x), u1 = std::max(a.x, c.x), v0 = std::min(a.y, c.y), v1 = std::max(a.y, c.y);
    const double TALL = 12;   // how far it reaches the way you look (a block's height from the top, a rod's length from the front)
    double lo = SH.at - TALL / 2, hi = SH.at + TALL / 2;
    BodyDef b;
    std::string what;
    bool circle = A.tool == Tool::Circle && !A.circleLong;
    if (A.tool == Tool::Rect) {
        if (u1 - u0 < 1 || v1 - v0 < 1) { A.tool = Tool::Select; return; }
        std::vector<V2> o = {{u0, v0}, {u1, v0}, {u1, v1}, {u0, v1}};
        double L = u1 - u0, W = v1 - v0;
        if (A.blockKind == 1) {   // rounded corners (in this view's plane: a 3D mesh part)
            double r = std::min(L, W) * 0.25;
            o.clear();
            V2 cs[4] = {{u1 - r, v0 + r}, {u1 - r, v1 - r}, {u0 + r, v1 - r}, {u0 + r, v0 + r}};
            for (int k = 0; k < 4; k++)
                for (int s = 0; s <= 6; s++) {
                    double t = (-90 + 90 * k + 15 * s) * PI / 180;
                    o.push_back({cs[k].x + r * std::cos(t), cs[k].y + r * std::sin(t)});
                }
            what = "Rounded block";
        } else if (A.blockKind == 2) { o = {{u0, v0 + W * 0.6}, {u1, v0}, {u1, v1}, {u0, v1}}; what = "Wedge"; }
        else what = "Block";
        if (A.blockKind == 3) toast("Drawn as a plain block from this view: cut its slot with Holes.");
        b = partFromView(SH.ax, o, lo, hi);
    } else if (circle) {   // a disc standing up from the top (or a short rod along the gun from the front)
        double r = std::hypot(c.x - a.x, c.y - a.y);
        if (r < 1) { A.tool = Tool::Select; return; }
        b.round = true;
        if (SH.ax == 1) { b.pts = {{a.x - r, lo}, {a.x + r, lo}, {a.x + r, hi}, {a.x - r, hi}}; b.roundAxis = 1; b.z = a.y; what = "Disc"; }
        else { b.pts = {{lo, a.y - r}, {hi, a.y - r}, {hi, a.y + r}, {lo, a.y + r}}; b.roundAxis = 0; b.z = a.x; what = "Rod"; }
        b.thick = 2 * r;
    } else {   // lengthwise: a rod along the longer side
        if (u1 - u0 < 1 || v1 - v0 < 1) { A.tool = Tool::Select; return; }
        double du = u1 - u0, dv = v1 - v0, d = std::min(du, dv);
        double mu = (u0 + u1) / 2, mv = (v0 + v1) / 2;
        what = "Rod";
        if (SH.ax == 1 && du >= dv) {   // from the top, along the gun: a level rod
            b.round = true; b.roundAxis = 0; b.pts = {{u0, SH.at - d / 2}, {u1, SH.at - d / 2}, {u1, SH.at + d / 2}, {u0, SH.at + d / 2}}; b.z = mv; b.thick = d;
        } else if (SH.ax == 0 && dv > du) {   // from the front, upright: a post
            b.round = true; b.roundAxis = 1; b.pts = {{SH.at - d / 2, v0}, {SH.at + d / 2, v0}, {SH.at + d / 2, v1}, {SH.at - d / 2, v1}}; b.z = mu; b.thick = d;
        } else {   // across the gun: a circle in the side view, as wide as the drag
            V2 mid = SH.ax == 1 ? V2{mu, SH.at} : V2{SH.at, mv};
            b.pts = circlePts(mid, d / 2, &b.bulge);
            b.z = SH.ax == 1 ? mv : mu; b.thick = SH.ax == 1 ? dv : du;
            what = "Cross pin";
        }
        if (A.circleTube) toast("Drawn as a solid rod from this view: bore it with Holes.");
    }
    if (b.pts.size() < 3 && b.mesh.v.empty()) { A.tool = Tool::Select; return; }
    static const char* pal[] = {"#3f7fe0", "#c9ccd2", "#f0a43a", "#5cb85c", "#d9534f", "#9b7fd4", "#e8d44d"};
    b.id = uid(); b.name = what + " " + std::to_string(A.design.bodies.size() + 1);
    b.layer = "ABC"; b.color = pal[A.design.bodies.size() % 7];
    if (b.thick <= 0) b.thick = 12;
    fixShape(b);
    if (meshShaped(b)) meshSync(b);
    A.design.bodies.push_back(b);
    A.sel = {1, (int)A.design.bodies.size() - 1, -1};
    A.nextLabel = std::string("Drew a ") + (what == "Block" ? "block" : what == "Rod" ? "rod" : what == "Disc" ? "disc" : "part") + (SH.ax == 1 ? " from the top" : " from the front");
    commit();
    A.tool = Tool::Select;
}

void p3ShapeDraw() {
    if (!SH.on) return;
    planePoint(SH.ax, SH.at, SH.b);
    V2 a = inPlane(SH.ax, SH.a), c = inPlane(SH.ax, SH.b);
    std::vector<V2> o;
    if (A.tool == Tool::Circle && !A.circleLong) {
        double r = std::hypot(c.x - a.x, c.y - a.y);
        for (int k = 0; k < 48; k++) o.push_back({a.x + r * std::cos(k * 2 * PI / 48), a.y + r * std::sin(k * 2 * PI / 48)});
    } else o = {{a.x, a.y}, {c.x, a.y}, {c.x, c.y}, {a.x, c.y}};
    Color col{255, 205, 60, 255};
    for (size_t k = 0; k < o.size(); k++) {
        P3d p = outOfPlane(SH.ax, SH.at, o[k]), q = outOfPlane(SH.ax, SH.at, o[(k + 1) % o.size()]);
        DrawLineEx(toScreen(W3({p.x, p.y}, (float)(p.z * U))), toScreen(W3({q.x, q.y}, (float)(q.z * U))), 2.f, col);
    }
    Vector2 m = GetMousePosition();
    double du = std::fabs(c.x - a.x), dv = std::fabs(c.y - a.y);
    const char* t = A.tool == Tool::Circle && !A.circleLong ? TextFormat("%.1f mm across", 2 * std::hypot(c.x - a.x, c.y - a.y))
                  : SH.ax == 1 ? TextFormat("%.1f along x %.1f across mm (from the top)", du, dv)
                               : TextFormat("%.1f across x %.1f up mm (from the front)", du, dv);
    viewText(t, m.x + 16, m.y + 16, 13, col);
}
