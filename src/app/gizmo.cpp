// Gunsmith3D - rotation rings (see gizmo.hpp).
#include "app/gizmo.hpp"
#include "app/fonts.hpp"
#include "raymath.h"

#include <cmath>
#include <cstdio>

namespace {
const Color COL[3] = {{235, 80, 80, 255}, {100, 210, 110, 255}, {80, 140, 245, 255}};
const int SEG = 72;
void basis(Vector3 a, Vector3& u, Vector3& v) {   // two directions across the axis
    Vector3 t = std::fabs(a.y) < 0.9f ? Vector3{0, 1, 0} : Vector3{1, 0, 0};
    u = Vector3Normalize(Vector3CrossProduct(a, t));
    v = Vector3CrossProduct(a, u);
}
Vector3 ringPt(const Rings& g, int k, int i) {
    Vector3 u, v; basis(g.ax[k], u, v);
    float t = 2 * PI * i / SEG;
    return Vector3Add(g.c, Vector3Add(Vector3Scale(u, g.r * std::cos(t)), Vector3Scale(v, g.r * std::sin(t))));
}
bool has(const Rings& g, int k) { return Vector3Length(g.ax[k]) > 0.5f; }
float segDist(Vector2 p, Vector2 a, Vector2 b) {
    Vector2 ab = Vector2Subtract(b, a);
    float l2 = Vector2LengthSqr(ab);
    float t = l2 > 0 ? std::fmax(0.f, std::fmin(1.f, Vector2DotProduct(Vector2Subtract(p, a), ab) / l2)) : 0;
    return Vector2Distance(p, Vector2Add(a, Vector2Scale(ab, t)));
}
bool onScreen(Vector2 s) { return s.x > -1e4f && s.y > -1e4f && s.x < 1e5f && s.y < 1e5f; }
}  // namespace

void ringsFit(Rings& g, const ToScreen& ts, float px) {
    Vector2 c = ts(g.c);
    float best = 0;
    for (int k = 0; k < 3; k++) {   // how many pixels a unit (world) across the view makes, from the axes that show most
        if (!has(g, k)) continue;
        Vector3 u, v; basis(g.ax[k], u, v);
        for (Vector3 d : {u, v}) { Vector2 s = ts(Vector3Add(g.c, d)); if (onScreen(s)) best = std::fmax(best, Vector2Distance(s, c)); }
    }
    g.r = best > 1e-4f ? px / best : 1;
}

int ringsPick(const Rings& g, const ToScreen& ts, Vector2 m) {
    int best = -1; float bd = 7;
    for (int k = 0; k < 3; k++) {
        if (!has(g, k)) continue;
        Vector2 prev = ts(ringPt(g, k, 0));
        for (int i = 1; i <= SEG; i++) {
            Vector2 s = ts(ringPt(g, k, i));
            if (onScreen(s) && onScreen(prev)) { float d = segDist(m, prev, s); if (d < bd) { bd = d; best = k; } }
            prev = s;
        }
    }
    return best;
}

void ringsBegin(Rings& g, int axis, const ToScreen& ts, Vector2 m) {
    g.axis = axis; g.press = m; g.deg = 0;
    // the point on the ring nearest the mouse, and which way round the ring goes there on the screen
    int bi = 0; float bd = 1e9f;
    for (int i = 0; i < SEG; i++) { float d = Vector2Distance(ts(ringPt(g, axis, i)), m); if (d < bd) { bd = d; bi = i; } }
    Vector3 p = ringPt(g, axis, bi);
    Vector3 t = Vector3CrossProduct(g.ax[axis], Vector3Subtract(p, g.c));   // the right-hand way round, a radius long
    Vector2 a = ts(p), b = ts(Vector3Add(p, Vector3Scale(t, 0.05f)));      // 0.05 rad on
    g.tan = Vector2Scale(Vector2Subtract(b, a), 1 / 0.05f);                  // pixels per radian along the ring
}

double ringsDrag(Rings& g, Vector2 m, bool snap) {
    Vector2 d = Vector2Subtract(m, g.press);
    float l = Vector2Length(g.tan);
    double rad;
    if (l < 15) rad = d.x * 0.01;   // (the ring seen edge on there: across the screen turns it)
    else rad = Vector2DotProduct(d, Vector2Scale(g.tan, 1 / l)) / std::fmax(l, 40.f);
    double deg = rad * 180 / PI;
    if (snap) deg = std::round(deg / 15) * 15;
    g.deg = deg;
    return deg;
}

void ringsDraw(const Rings& g, const ToScreen& ts, Vector3 eye) {
    for (int k = 0; k < 3; k++) {
        if (!has(g, k)) continue;
        bool hot = g.axis == k || (g.axis < 0 && g.hot == k);
        Color c = COL[k];
        Vector2 prev = ts(ringPt(g, k, 0));
        Vector3 pprev = ringPt(g, k, 0);
        for (int i = 1; i <= SEG; i++) {
            Vector3 p = ringPt(g, k, i);
            Vector2 s = ts(p);
            Vector3 mid = Vector3Scale(Vector3Add(p, pprev), 0.5f);
            bool near = Vector3DotProduct(Vector3Subtract(mid, g.c), Vector3Subtract(eye, g.c)) >= -1e-6f;
            if (onScreen(s) && onScreen(prev))
                DrawLineEx(prev, s, hot ? 3.5f : 2.f, near ? c : Color{c.r, c.g, c.b, (unsigned char)(hot ? 120 : 60)});
            prev = s; pprev = p;
        }
    }
    if (g.axis >= 0) {   // how far, while turning
        Vector2 s = ts(g.c);
        char b[64];
        std::snprintf(b, sizeof b, "%s%+.0f\xc2\xb0", g.label[g.axis] ? g.label[g.axis] : "", g.deg);
        viewText(b, s.x + 14, s.y - 26, 13, COL[g.axis]);
    } else if (g.hot >= 0 && g.label[g.hot]) {
        Vector2 s = ts(g.c);
        viewText(g.label[g.hot], s.x + 14, s.y - 26, 12, COL[g.hot]);
    }
}

double ringsSign(const std::function<Vector3(double)>& probe, Vector3 c, Vector3 axis) {
    Vector3 p0 = probe(0), p1 = probe(1);
    Vector3 want = Vector3CrossProduct(axis, Vector3Subtract(p0, c));
    return Vector3DotProduct(Vector3Subtract(p1, p0), want) >= 0 ? 1 : -1;
}

double ringsGain(const std::function<Vector3(double)>& probe, Vector3 c, Vector3 axis) {
    // how far round the axis the probe goes for a few degrees of the value, per degree (signed)
    const double step = 4;
    Vector3 p0 = Vector3Subtract(probe(0), c), p1 = Vector3Subtract(probe(step), c);
    p0 = Vector3Subtract(p0, Vector3Scale(axis, Vector3DotProduct(p0, axis)));
    p1 = Vector3Subtract(p1, Vector3Scale(axis, Vector3DotProduct(p1, axis)));
    if (Vector3Length(p0) < 1e-6f || Vector3Length(p1) < 1e-6f) return 1;
    double turned = std::atan2(Vector3DotProduct(Vector3CrossProduct(p0, p1), axis), Vector3DotProduct(p0, p1)) * 180 / PI;
    double g = turned / step;
    if (std::fabs(g) < 0.05) return g < 0 ? -1 : 1;   // (it hardly shows round this axis: one for one)
    return g;
}

namespace {
double turnedBy(Vector3 p0, Vector3 p1, Vector3 c, Vector3 axis) {
    p0 = Vector3Subtract(p0, c); p1 = Vector3Subtract(p1, c);
    p0 = Vector3Subtract(p0, Vector3Scale(axis, Vector3DotProduct(p0, axis)));
    p1 = Vector3Subtract(p1, Vector3Scale(axis, Vector3DotProduct(p1, axis)));
    return std::atan2(Vector3DotProduct(Vector3CrossProduct(p0, p1), axis), Vector3DotProduct(p0, p1)) * 180 / PI;
}
}  // namespace

double ringsSolve(const std::function<Vector3(double)>& probe, Vector3 c, Vector3 axis, double deg, double gain) {
    if (std::fabs(deg) < 1e-9 || std::fabs(gain) < 1e-9) return 0;
    Vector3 p0 = probe(0);
    double v0 = 0, t0 = 0, v1 = deg / gain, t1 = turnedBy(p0, probe(v1), c, axis);
    for (int i = 0; i < 4 && std::fabs(t1 - deg) > 0.05; i++) {   // secant steps toward the asked turn
        double dt = t1 - t0;
        if (std::fabs(dt) < 1e-6) break;
        double v2 = v1 + (deg - t1) * (v1 - v0) / dt;
        if (!std::isfinite(v2) || std::fabs(v2) > 4 * std::fabs(deg / gain) + 30) break;   // (it won't go that far: keep the last)
        v0 = v1; t0 = t1; v1 = v2; t1 = turnedBy(p0, probe(v1), c, axis);
    }
    return v1;
}

// ---------------------------------------------------------------- move arrows
namespace {
bool hasA(const Arrows& g, int k) { return Vector3Length(g.ax[k]) > 0.5f; }
Vector3 tipOf(const Arrows& g, int k) { return Vector3Add(g.c, Vector3Scale(g.ax[k], g.len)); }
}  // namespace

void arrowsFit(Arrows& g, const ToScreen& ts, float px) {
    Vector2 c = ts(g.c);
    float best = 0;   // pixels per world unit, from the axis that shows longest (an arrow pointing at you stays short)
    for (int k = 0; k < 3; k++) {
        if (!hasA(g, k)) continue;
        Vector3 u, v; basis(g.ax[k], u, v);
        for (Vector3 d : {g.ax[k], u, v}) { Vector2 s = ts(Vector3Add(g.c, d)); if (onScreen(s)) best = std::fmax(best, Vector2Distance(s, c)); }
    }
    g.len = best > 1e-4f ? px / best : 1;
}

namespace {
// a plane square's corners (world): between the two arrows that lie in it, from 22% to 42% of their length
bool planeQuad(const Arrows& g, int k, Vector3 q[4]) {
    int a = (k + 1) % 3, b = (k + 2) % 3;
    if (!hasA(g, a) || !hasA(g, b)) return false;
    float s0 = g.len * 0.22f, s1 = g.len * 0.42f;
    Vector3 A0 = Vector3Scale(g.ax[a], s0), A1 = Vector3Scale(g.ax[a], s1), B0 = Vector3Scale(g.ax[b], s0), B1 = Vector3Scale(g.ax[b], s1);
    q[0] = Vector3Add(g.c, Vector3Add(A0, B0)); q[1] = Vector3Add(g.c, Vector3Add(A1, B0));
    q[2] = Vector3Add(g.c, Vector3Add(A1, B1)); q[3] = Vector3Add(g.c, Vector3Add(A0, B1));
    return true;
}
bool inQuad(Vector2 m, const Vector2 s[4]) {
    int sg = 0;
    for (int i = 0; i < 4; i++) {
        Vector2 a = s[i], b = s[(i + 1) % 4];
        float cr = (b.x - a.x) * (m.y - a.y) - (b.y - a.y) * (m.x - a.x);
        int v = cr > 0 ? 1 : cr < 0 ? -1 : 0;
        if (v == 0) continue;
        if (sg == 0) sg = v; else if (v != sg) return false;
    }
    return true;
}
float quadArea(const Vector2 s[4]) {
    float a = 0;
    for (int i = 0; i < 4; i++) a += s[i].x * s[(i + 1) % 4].y - s[(i + 1) % 4].x * s[i].y;
    return std::fabs(a) / 2;
}
}  // namespace

int arrowsPick(const Arrows& g, const ToScreen& ts, Vector2 m) {
    int best = -1; float bd = 8;
    Vector2 c = ts(g.c);
    if (g.planes)   // the squares first: they sit inside the arrows' reach
        for (int k = 0; k < 3; k++) {
            Vector3 q[4]; if (!planeQuad(g, k, q)) continue;
            Vector2 s[4]; bool ok = true;
            for (int i = 0; i < 4; i++) { s[i] = ts(q[i]); ok = ok && onScreen(s[i]); }
            if (ok && quadArea(s) > 30 && inQuad(m, s)) return 3 + k;
        }
    for (int k = 0; k < 3; k++) {
        if (!hasA(g, k)) continue;
        Vector2 t = ts(tipOf(g, k));
        if (!onScreen(t) || Vector2Distance(t, c) < 6) continue;   // (end on: can't be grabbed)
        Vector2 a = Vector2Lerp(c, t, 0.18f);                       // (not right at the point: that's for picking it)
        float d = segDist(m, a, t);
        if (d < bd) { bd = d; best = k; }
    }
    return best;
}

void arrowsBegin(Arrows& g, int axis, const ToScreen& ts, Vector2 m) {
    g.axis = axis; g.press = m; g.moved = 0;
    Vector2 a = ts(g.c), b = ts(Vector3Add(g.c, Vector3Scale(g.ax[axis], g.len)));
    g.dir = Vector2Scale(Vector2Subtract(b, a), 1 / g.len);
}

double arrowsDrag(Arrows& g, Vector2 m, double snap) {
    float l2 = Vector2LengthSqr(g.dir);
    double d = l2 > 1e-6f ? Vector2DotProduct(Vector2Subtract(m, g.press), g.dir) / l2 : 0;
    if (snap > 0) d = std::round(d / snap) * snap;
    g.moved = d;
    return d;
}

bool arrowsPlaneHit(const Arrows& g, int axis, Ray r, Vector3& hit) {
    int k = axis - 3;
    if (k < 0 || k > 2) return false;
    Vector3 n = g.ax[k];
    if (!hasA(g, k)) n = Vector3CrossProduct(g.ax[(k + 1) % 3], g.ax[(k + 2) % 3]);
    float den = Vector3DotProduct(n, r.direction);
    if (std::fabs(den) < 0.04f * Vector3Length(r.direction)) return false;   // (seen edge on: no sure point)
    float t = Vector3DotProduct(n, Vector3Subtract(g.c, r.position)) / den;
    if (t <= 0) return false;
    hit = Vector3Add(r.position, Vector3Scale(r.direction, t));
    return true;
}
void arrowsPlaneBegin(Arrows& g, int axis, Ray r) {
    g.axis = axis; g.moved = 0; g.planeMoved = {0, 0, 0};
    if (!arrowsPlaneHit(g, axis, r, g.pressHit)) g.pressHit = g.c;
}
Vector3 arrowsPlaneDrag(Arrows& g, Ray r) {
    Vector3 h;
    if (arrowsPlaneHit(g, g.axis, r, h)) g.planeMoved = Vector3Subtract(h, g.pressHit);
    return g.planeMoved;
}

void arrowsDraw(const Arrows& g, const ToScreen& ts, const char* unit, double perUnit) {
    Vector2 c = ts(g.c);
    if (!onScreen(c)) return;
    if (g.planes)
        for (int k = 0; k < 3; k++) {
            Vector3 q[4]; if (!planeQuad(g, k, q)) continue;
            Vector2 s[4]; bool ok = true;
            for (int i = 0; i < 4; i++) { s[i] = ts(q[i]); ok = ok && onScreen(s[i]); }
            if (!ok || quadArea(s) <= 30) continue;
            bool hot = g.axis == 3 + k || (g.axis < 0 && g.hot == 3 + k);
            Color col = hot ? Color{255, 225, 90, 255} : COL[k];
            if (g.axis >= 0 && g.axis != 3 + k) col.a = 50;
            Color fill{col.r, col.g, col.b, (unsigned char)(hot ? 120 : 55)};
            DrawTriangle(s[0], s[1], s[2], fill); DrawTriangle(s[0], s[2], s[1], fill);
            DrawTriangle(s[0], s[2], s[3], fill); DrawTriangle(s[0], s[3], s[2], fill);
            for (int i = 0; i < 4; i++) DrawLineEx(s[i], s[(i + 1) % 4], hot ? 2.f : 1.2f, col);
        }
    for (int k = 0; k < 3; k++) {
        if (!hasA(g, k)) continue;
        Vector2 t = ts(tipOf(g, k));
        if (!onScreen(t)) continue;
        Vector2 d = Vector2Subtract(t, c);
        float l = Vector2Length(d);
        if (l < 6) continue;
        bool hot = g.axis == k || (g.axis < 0 && g.hot == k);
        Color col = hot ? Color{255, 225, 90, 255} : COL[k];
        if (g.axis >= 0 && g.axis != k) col.a = 70;   // (the others fade while one is dragged)
        Vector2 u = Vector2Scale(d, 1 / l), n{-u.y, u.x};
        float head = std::fmin(14.f, l * 0.35f);
        Vector2 base = Vector2Subtract(t, Vector2Scale(u, head));
        DrawLineEx(Vector2Add(c, Vector2Scale(u, 5)), base, hot ? 3.5f : 2.5f, col);
        Vector2 p1 = Vector2Add(base, Vector2Scale(n, head * 0.42f)), p2 = Vector2Subtract(base, Vector2Scale(n, head * 0.42f));
        DrawTriangle(t, p1, p2, col); DrawTriangle(t, p2, p1, col);   // (either winding)
    }
    DrawCircleV(c, 3.5f, Color{255, 255, 255, 220});
    if (g.axis >= 3) {
        static const char* PN[3] = {"Up and across", "Along and across", "Along and up"};
        Vector3 d = g.planeMoved;
        if (unit) viewText(TextFormat("%s  %+.1f, %+.1f, %+.1f %s", PN[g.axis - 3], d.x * perUnit, d.y * perUnit, d.z * perUnit, unit), c.x + 14, c.y + 10, 13, COL[g.axis - 3]);
    } else if (g.axis < 0 && g.hot >= 3) {
        static const char* PN[3] = {"Up and across", "Along and across", "Along and up"};
        viewText(TextFormat("%s: drag in this plane", PN[g.hot - 3]), c.x + 14, c.y + 10, 12, COL[g.hot - 3]);
    } else if (g.axis >= 0) {
        char b[64];
        if (unit) std::snprintf(b, sizeof b, "%s %+.1f %s", g.label[g.axis], g.moved * perUnit, unit);
        else std::snprintf(b, sizeof b, "%s %+.3f", g.label[g.axis], g.moved * perUnit);
        viewText(b, c.x + 14, c.y + 10, 13, COL[g.axis]);
    } else if (g.hot >= 0) {
        viewText(TextFormat("%s: drag along it", g.label[g.hot]), c.x + 14, c.y + 10, 12, COL[g.hot]);
    }
}
