// Gunsmith3D - a part's corners as 3D points (the Move tool's Points, Edges and Faces): near and far corners of flat
// parts, the corners of 3D mesh parts. Moving them shapes a flat part in depth (BodyDef::depthOff) where it no longer
// goes straight through; parts drawn from the top or the front become plain blocks or meshes.
#include "design.hpp"
#include "carve.hpp"
#include <algorithm>
#include <cmath>
#include <map>
#include <set>

bool points3DOn(const BodyDef& b) {
    if (meshShaped(b)) return b.mesh.v.size() >= 4;
    return !b.round && b.pts.size() >= 3;
}

std::vector<P3d> partPoints(const BodyDef& b) {
    if (meshShaped(b)) return b.mesh.v;
    std::vector<P3d> out;
    if (!points3DOn(b)) return out;
    std::vector<P3d> N, F;
    depthRings(b, N, F);
    out = N;
    out.insert(out.end(), F.begin(), F.end());
    return out;
}

void setPartPoints(BodyDef& b, const std::vector<P3d>& p) {
    if (meshShaped(b)) { if (p.size() == b.mesh.v.size()) b.mesh.v = p; return; }
    size_t n = b.pts.size();
    if (!points3DOn(b) || p.size() != 2 * n) return;
    fixShape(b);
    const double t = std::max(0.5, b.thick) / 2;
    std::vector<V2> off(n);
    std::vector<double> zn(n), zf(n);
    for (size_t k = 0; k < n; k++) {
        b.pts[k] = {p[k].x, p[k].y};
        zn[k] = p[k].z - (b.z + t);
        zf[k] = p[n + k].z - (b.z - t);
        off[k] = {p[n + k].x - p[k].x, p[n + k].y - p[k].y};
    }
    // every corner moved across alike (the whole part moved in depth, or made thicker or thinner): that's the part's own
    // depth and thickness, so it stays a plain part
    bool same = true;
    for (size_t k = 0; k < n && same; k++)
        same = std::fabs(zn[k] - zn[0]) < 1e-7 && std::fabs(zf[k] - zf[0]) < 1e-7 && std::hypot(off[k].x, off[k].y) < 1e-7;
    double span = 2 * t + zn[0] - zf[0];
    if (same && span >= 0.5) {
        b.z += (zn[0] + zf[0]) / 2;
        b.thick = span;
        b.depthOff.clear(); b.depthZn.clear(); b.depthZf.clear(); b.depthRef.clear();
        return;
    }
    b.depthOff = off; b.depthZn = zn; b.depthZf = zf; b.depthRef = b.pts;
    normalizeDepth(b);
}

int pointPartner(const BodyDef& b, int k) {
    if (meshShaped(b)) {
        const auto& v = b.mesh.v;
        if (k < 0 || k >= (int)v.size()) return -1;
        double z0, z1;
        meshSpan(b.mesh, z0, z1);
        double mid = (z0 + z1) / 2;
        P3d want{v[k].x, v[k].y, 2 * mid - v[k].z};
        int best = -1; double bd = 0.05;
        for (int i = 0; i < (int)v.size(); i++) {
            double d = std::sqrt((v[i].x - want.x) * (v[i].x - want.x) + (v[i].y - want.y) * (v[i].y - want.y) + (v[i].z - want.z) * (v[i].z - want.z));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }
    int n = (int)b.pts.size();
    if (!points3DOn(b) || k < 0 || k >= 2 * n) return -1;
    return k < n ? k + n : k - n;
}

std::vector<std::pair<int, int>> pointEdges(const BodyDef& b) {
    std::vector<std::pair<int, int>> out;
    if (meshShaped(b)) {
        std::set<std::pair<int, int>> seen;
        for (auto& f : b.mesh.f)
            for (size_t k = 0; k < f.size(); k++) {
                int a = f[k], c = f[(k + 1) % f.size()];
                auto e = std::make_pair(std::min(a, c), std::max(a, c));
                if (a != c && seen.insert(e).second) out.push_back(e);
            }
        return out;
    }
    int n = (int)b.pts.size();
    if (!points3DOn(b)) return out;
    for (int k = 0; k < n; k++) out.push_back({k, (k + 1) % n});            // round the near face
    for (int k = 0; k < n; k++) out.push_back({n + k, n + (k + 1) % n});    // round the far face
    for (int k = 0; k < n; k++) out.push_back({k, n + k});                  // through the thickness
    return out;
}

BodyDef partFromView(int axis, const std::vector<V2>& o, double lo, double hi) {
    BodyDef b;
    if (o.size() < 3 || hi - lo < 0.1) return b;
    double u0 = 1e18, u1 = -1e18, v0 = 1e18, v1 = -1e18;
    for (auto& p : o) { u0 = std::min(u0, p.x); u1 = std::max(u1, p.x); v0 = std::min(v0, p.y); v1 = std::max(v1, p.y); }
    // a box seen from above or the front is a plain part: its side view, its depth and its thickness
    bool box = o.size() == 4;
    for (auto& p : o) box = box && (std::fabs(p.x - u0) < 1e-6 || std::fabs(p.x - u1) < 1e-6) && (std::fabs(p.y - v0) < 1e-6 || std::fabs(p.y - v1) < 1e-6);
    if (box) {
        if (axis == 1) {   // from the top: u = x along, v = z across
            b.pts = {{u0, lo}, {u1, lo}, {u1, hi}, {u0, hi}};
            b.z = (v0 + v1) / 2; b.thick = v1 - v0;
        } else {           // from the front: u = z across, v = y (down)
            b.pts = {{lo, v0}, {hi, v0}, {hi, v1}, {lo, v1}};
            b.z = (u0 + u1) / 2; b.thick = u1 - u0;
        }
        fixShape(b);
        return b;
    }
    // anything else: that outline pushed straight through, as a 3D mesh part
    int n = (int)o.size();
    MeshDef m;
    auto at = [&](V2 p, double w) -> P3d { return axis == 1 ? P3d{p.x, w, p.y} : P3d{w, p.y, p.x}; };
    for (auto& p : o) m.v.push_back(at(p, lo));
    for (auto& p : o) m.v.push_back(at(p, hi));
    std::vector<int> capLo, capHi;
    for (int i = 0; i < n; i++) { capLo.push_back(i); capHi.push_back(2 * n - 1 - i); }
    m.f.push_back(capLo); m.f.push_back(capHi);
    for (int i = 0; i < n; i++) { int j = (i + 1) % n; m.f.push_back({i, j, n + j, n + i}); }
    meshOrient(m);
    b.mesh = m;
    // a first outline for meshSync to replace: the box round it in the side view
    double z0 = 1e18, z1 = -1e18, x0 = 1e18, x1 = -1e18, y0 = 1e18, y1 = -1e18;
    for (auto& v : m.v) { x0 = std::min(x0, v.x); x1 = std::max(x1, v.x); y0 = std::min(y0, v.y); y1 = std::max(y1, v.y); z0 = std::min(z0, v.z); z1 = std::max(z1, v.z); }
    b.pts = {{x0, y0}, {x1, y0}, {x1, y1}, {x0, y1}};
    b.z = (z0 + z1) / 2; b.thick = std::max(0.5, z1 - z0);
    fixShape(b);
    meshSync(b);
    return b;
}
