// PolyGun - cleaning a customer's gun by hand (see cleaning.hpp).
#include "cleaning.hpp"
#include "solver.hpp"
#include <algorithm>
#include <cmath>

namespace clean {

const std::vector<std::string>& steps() { static const std::vector<std::string> S = {"sand", "blast", "refinish", "wipe"}; return S; }
const char* stepName(const std::string& s) {
    return s == "sand" ? "Sanding the wood" : s == "blast" ? "Blasting the rust off" : s == "refinish" ? "Bluing and oiling" : "Wiping it down";
}
const char* stepVerb(const std::string& s) {
    return s == "sand" ? "Sand the wood" : s == "blast" ? "Blast the rust off" : s == "refinish" ? "Blue the metal and oil the wood" : "Wipe it down";
}
const char* stepStation(const std::string& s) { return s == "blast" ? "station_blast" : "station_clean"; }

// ---------------------------------------------------------------- the customer's gun
namespace {
std::vector<V2> P(std::initializer_list<V2> l) { return std::vector<V2>(l); }
std::vector<V2> box(double x0, double y0, double x1, double y1) { return {{x0, y0}, {x1, y0}, {x1, y1}, {x0, y1}}; }
}
std::vector<Part> customerGun(const std::string& kind) {
    std::vector<Part> g;
    auto has = [&](const char* w) { return kind.find(w) != std::string::npos; };
    if (has("revolver")) {
        g.push_back({"Grip", P({{4, 14}, {14, 30}, {2, 104}, {-28, 112}, {-40, 96}, {-24, 22}}), 30, true});
        g.push_back({"Frame", P({{-4, -20}, {72, -20}, {76, 8}, {62, 30}, {12, 30}, {-2, 14}}), 24, false});
        g.push_back({"Cylinder", box(16, -17, 62, 17), 34, false});
        g.push_back({"Barrel", P({{72, -15}, {178, -13}, {178, 3}, {72, 5}}), 16, false});
        g.push_back({"Trigger guard", P({{20, 30}, {58, 30}, {54, 52}, {26, 52}}), 8, false});
        return g;
    }
    if (has("pistol")) {
        g.push_back({"Grip", P({{2, 14}, {46, 14}, {36, 116}, {-12, 118}, {-20, 44}}), 30, true});
        g.push_back({"Frame", P({{-8, 0}, {164, 0}, {164, 12}, {66, 12}, {56, 34}, {-2, 34}}), 22, false});
        g.push_back({"Slide", box(-12, -26, 172, 0), 26, false});
        g.push_back({"Trigger guard", P({{56, 12}, {100, 12}, {94, 40}, {60, 40}}), 8, false});
        return g;
    }
    // a long gun: a stock, a receiver, a barrel, a fore-end
    bool shot = has("shotgun") || has("bird");
    double L = shot ? 700 : has("lever") ? 520 : 600, bore = shot ? 12 : 9;
    g.push_back({"Stock", P({{0, -4}, {-150, 0}, {-380, 6}, {-384, 20}, {-384, 112}, {-380, 125}, {-250, 90}, {-120, 45}, {-80, 70},
                             {-50, 78}, {-35, 60}, {0, 28}}), 40, true});
    g.push_back({"Receiver", P({{0, -18}, {150, -18}, {150, 22}, {0, 22}}), 30, false});
    g.push_back({"Barrel", P({{150, -bore - 2}, {150 + L, -bore}, {150 + L, bore}, {150, bore + 2}}), shot ? 24.0 : 18.0, false});
    g.push_back({"Fore-end", P({{152, bore + 1}, {150 + 0.55 * L, bore + 2}, {150 + 0.55 * L, bore + 18}, {162, bore + 22}}), 34, true});
    if (has("lever")) g.push_back({"Lever", P({{40, 22}, {112, 22}, {112, 28}, {64, 34}, {58, 60}, {46, 60}, {48, 30}, {40, 28}}), 10, false});
    else g.push_back({"Trigger guard", P({{36, 22}, {98, 22}, {92, 46}, {44, 46}}), 8, false});
    if (has("bolt") || has("deer")) g.push_back({"Bolt handle", P({{112, -12}, {126, -12}, {130, 30}, {120, 36}, {114, 30}}), 22, false});
    return g;
}

// ---------------------------------------------------------------- setting it up
namespace {
double hash2(int i, int j, unsigned s) {
    unsigned h = (unsigned)i * 374761393u + (unsigned)j * 668265263u + s * 2246822519u;
    h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
    return (h & 0xffffff) / 16777216.0;
}
double vnoise(double x, double y, unsigned s) {   // smooth value noise, 0..1
    int i = (int)std::floor(x), j = (int)std::floor(y);
    double fx = x - i, fy = y - j;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
    double a = hash2(i, j, s), b = hash2(i + 1, j, s), c = hash2(i, j + 1, s), d = hash2(i + 1, j + 1, s);
    return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
}
double fbm(double x, double y, unsigned s) { return 0.55 * vnoise(x, y, s) + 0.3 * vnoise(x * 2.1, y * 2.1, s + 7) + 0.15 * vnoise(x * 4.3, y * 4.3, s + 13); }
double clamp01(double v) { return std::clamp(v, 0.0, 1.0); }
bool metalStep(const std::string& s) { return s == "blast"; }
// how far a cell is from its part's edge (mm), roughly: crevices and edges hold more grime and rust
double edgeDist(const std::vector<V2>& p, double x, double y) {
    double best = 1e9;
    for (size_t i = 0; i < p.size(); i++) {
        V2 a = p[i], b = p[(i + 1) % p.size()];
        double ex = b.x - a.x, ey = b.y - a.y, l2 = ex * ex + ey * ey;
        double u = l2 > 1e-9 ? std::clamp(((x - a.x) * ex + (y - a.y) * ey) / l2, 0.0, 1.0) : 0;
        best = std::min(best, std::hypot(x - a.x - ex * u, y - a.y - ey * u));
    }
    return best;
}
}  // namespace

double toolRadius(const Work& w) {
    double r = w.step == "wipe" ? 14 : w.step == "sand" ? 20 : w.step == "blast" ? 18 : 20;
    return r * w.size;
}

Work start(const std::string& step, const std::string& kind, const Condition& c) {
    Work w;
    w.step = step; w.kind = kind;
    w.parts = customerGun(kind);
    int n = (int)w.parts.size();
    w.g.resize(n); w.shown.assign(n, 1); w.dirty.assign(n, 1);
    bool anyBlast = c.blasted || step == "blast";
    for (int p = 0; p < n; p++) {
        const Part& pt = w.parts[p];
        if (step == "blast") w.shown[p] = !pt.wood;   // (the stock comes off for the cabinet)
        else if (step == "sand") w.shown[p] = pt.wood;
        else if (step == "refinish") w.shown[p] = pt.wood ? c.sanded : (c.blasted || !c.sanded);
    }
    // the gun's size
    double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    for (auto& pt : w.parts) for (auto& q : pt.pts) { x0 = std::min(x0, q.x); x1 = std::max(x1, q.x); y0 = std::min(y0, q.y); y1 = std::max(y1, q.y); }
    double area = 0;
    for (auto& pt : w.parts) area += std::fabs(sim::polyArea(pt.pts));
    w.size = std::clamp(std::sqrt(area) / 110, 0.6, 2.4);   // (a long gun about 2.2, a pistol or revolver about 1)
    double cell = std::clamp(2.5 * w.size, 2.0, 4.5);
    double lx0 = 1e9, lx1 = -1e9, ly0 = 1e9, ly1 = -1e9;
    for (int p = 0; p < n; p++) {
        const Part& pt = w.parts[p];
        Grid& G = w.g[p];
        double a0 = 1e9, a1 = -1e9, b0 = 1e9, b1 = -1e9;
        for (auto& q : pt.pts) { a0 = std::min(a0, q.x); a1 = std::max(a1, q.x); b0 = std::min(b0, q.y); b1 = std::max(b1, q.y); }
        if (w.shown[p]) { lx0 = std::min(lx0, a0); lx1 = std::max(lx1, a1); ly0 = std::min(ly0, b0); ly1 = std::max(ly1, b1); }
        G.cell = cell; G.x0 = a0; G.y0 = b0;
        G.w = std::max(1, (int)std::ceil((a1 - a0) / cell)); G.h = std::max(1, (int)std::ceil((b1 - b0) / cell));
        size_t N = (size_t)G.w * G.h;
        G.in.assign(N, 0);
        for (auto* v : {&G.grime, &G.rust, &G.fin, &G.over, &G.cross, &G.coat, &G.pit, &G.noise}) v->assign(N, 0.f);
        unsigned s = c.seed * 31u + (unsigned)p * 977u + 5u;
        for (int j = 0; j < G.h; j++) for (int i = 0; i < G.w; i++) {
            double x = G.x0 + (i + 0.5) * cell, y = G.y0 + (j + 0.5) * cell;
            if (!sim::inPoly(x, y, pt.pts)) continue;
            bool top = true;   // nothing thicker (and shown, or not: it's on the gun either way) over this spot
            for (int o = 0; o < n; o++) if (o != p && w.parts[o].thick > pt.thick && sim::inPoly(x, y, w.parts[o].pts)) { top = false; break; }
            if (!top) continue;
            int k = G.at(i, j);
            G.in[k] = 1;
            double e = edgeDist(pt.pts, x, y), edge = std::exp(-e / (5 * w.size));
            G.noise[k] = (float)fbm(x / 9, y / 9, s + 3);
            G.grime[k] = (float)clamp01(c.grime * (0.45 + 0.55 * fbm(x / 22, y / 22, s)) + 0.25 * edge * c.grime);
            if (!pt.wood) {
                if (c.blasted && step != "blast") { G.rust[k] = 0; G.coat[k] = c.refinished ? 1.f : 0.f; }
                else {
                    double r = fbm(x / 16, y / 16, s + 1) + 0.35 * edge;
                    G.rust[k] = (float)clamp01((r - (1.15 - c.rust)) * 2.6);
                    G.coat[k] = (float)clamp01(0.9 - 0.4 * fbm(x / 30, y / 30, s + 9));   // the old bluing, worn in places
                }
            } else {
                if (c.sanded && step != "sand") { G.fin[k] = 0; G.coat[k] = c.refinished ? 1.f : 0.f; }
                else {
                    double f = 0.7 + 0.25 * fbm(x / 26, y / 26, s + 2);
                    // dings and scratches in the old finish: lines that go deeper
                    double sc = std::fabs(std::sin(x * 0.05 + y * 0.31 + 6 * vnoise(x / 40, y / 40, s + 4)));
                    if (sc > 0.985 && c.worn > 0.3) f += 0.35;
                    G.fin[k] = (float)std::min(1.3, f * std::max(0.35, c.worn));
                    G.coat[k] = 1;
                }
            }
            if (step == "refinish") { G.grime[k] *= 0.25f; if (!pt.wood && !anyBlast) G.coat[k] = 0.3f; }
        }
    }
    if (lx0 > lx1) { lx0 = x0; lx1 = x1; ly0 = y0; ly1 = y1; }
    w.lo = {lx0, ly0}; w.hi = {lx1, ly1};
    w.total0 = 0;
    for (int p = 0; p < n; p++) if (w.shown[p]) {
        const Grid& G = w.g[p];
        for (size_t k = 0; k < G.in.size(); k++) if (G.in[k]) {
            w.total0 += step == "wipe" ? G.grime[k] : step == "sand" ? G.fin[k] : step == "blast" ? G.rust[k] + 0.5 * G.coat[k] : 1 - std::min(1.f, G.coat[k]);
        }
    }
    // the bot's way: rows across everything on the bench, back and forth (each row from the first shown cell near it
    // to the last)
    double R = toolRadius(w);
    double sp = w.step == "wipe" ? 1.2 * R : w.step == "sand" ? 0.8 * R : w.step == "blast" ? 0.75 * R : 0.9 * R;
    w.botSpeed = (w.step == "wipe" ? 300 : w.step == "sand" ? 120 : w.step == "blast" ? 64 : 52) * w.size;
    int passes = w.step == "wipe" || w.step == "sand" ? 2 : 1;
    {
        int rows = std::max(1, (int)std::ceil((ly1 - ly0) / sp));
        for (int pass = 0; pass < passes; pass++)
            for (int r = 0; r < rows; r++) {
                double y = rows == 1 ? (ly0 + ly1) / 2 : ly0 + (ly1 - ly0) * (r + 0.5) / rows;
                double a = 1e9, b = -1e9;
                for (int p = 0; p < n; p++) {
                    if (!w.shown[p]) continue;
                    const Grid& G = w.g[p];
                    for (int j = 0; j < G.h; j++) {
                        double cy = G.y0 + (j + 0.5) * G.cell;
                        if (std::fabs(cy - y) > sp / 2 + G.cell) continue;
                        for (int i = 0; i < G.w; i++) if (G.in[G.at(i, j)]) { a = std::min(a, G.x0 + i * G.cell); b = std::max(b, G.x0 + (i + 1) * G.cell); }
                    }
                }
                if (a > b) continue;
                bool fwd = (r + pass) % 2 == 0;
                w.path.push_back({fwd ? a : b, y});
                w.path.push_back({fwd ? b : a, y});
            }
    }
    if (w.path.empty()) w.path.push_back({(lx0 + lx1) / 2, (ly0 + ly1) / 2});
    w.pathAt.assign(w.path.size(), 0);
    for (size_t i = 1; i < w.path.size(); i++) w.pathAt[i] = w.pathAt[i - 1] + std::hypot(w.path[i].x - w.path[i - 1].x, w.path[i].y - w.path[i - 1].y);
    w.limit = std::clamp(botTime(w) * 1.8 + 10, 40.0, 150.0);
    w.at = w.path[0];
    return w;
}

// ---------------------------------------------------------------- the tools
namespace {
template <class F> void under(Work& w, V2 p, double rx, double ry, bool round, F f) {
    for (size_t pi = 0; pi < w.g.size(); pi++) {
        if (!w.shown[pi]) continue;
        Grid& G = w.g[pi];
        int i0 = std::max(0, (int)std::floor((p.x - rx - G.x0) / G.cell)), i1 = std::min(G.w - 1, (int)std::floor((p.x + rx - G.x0) / G.cell));
        int j0 = std::max(0, (int)std::floor((p.y - ry - G.y0) / G.cell)), j1 = std::min(G.h - 1, (int)std::floor((p.y + ry - G.y0) / G.cell));
        bool any = false;
        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) {
            int k = G.at(i, j);
            if (!G.in[k]) continue;
            double dx = (G.x0 + (i + 0.5) * G.cell - p.x) / rx, dy = (G.y0 + (j + 0.5) * G.cell - p.y) / ry;
            double wgt;
            if (round) { double d2 = dx * dx + dy * dy; if (d2 >= 1) continue; wgt = d2; }
            else { if (std::fabs(dx) > 1 || std::fabs(dy) > 1) continue; wgt = 0; }
            f(G, (int)pi, k, wgt);
            any = true;
        }
        if (any) w.dirty[pi] = 1;
    }
}
}  // namespace

void tick(Work& w, double dt, V2 at, bool held) {
    if (dt <= 0) return;
    int n = std::max(1, (int)std::ceil(dt / (1 / 120.0)));
    double h = dt / n;
    V2 from = w.at;
    double R = toolRadius(w);
    for (int s = 1; s <= n; s++) {
        V2 p{from.x + (at.x - from.x) * s / n, from.y + (at.y - from.y) * s / n};
        double mx = p.x - w.at.x, my = p.y - w.at.y, mv = std::hypot(mx, my);
        w.at = p;
        w.t += h;
        if (w.foldT > 0) { w.foldT -= h; continue; }
        if (!held || !w.had) { w.had = held; continue; }
        if (w.step == "wipe") {
            double eff = 1 - 0.85 * w.cloth, took = 0, cellA = 0;
            double smear = w.cloth > 0.55 ? 0.4 * (w.cloth - 0.55) / 0.45 : 0;
            under(w, p, R, R, true, [&](Grid& G, int, int k, double d2) {
                double wgt = (1 - d2) * (1 - d2);
                double g0 = G.grime[k];
                double dg = g0 * (1 - std::exp(-0.1 / w.size * mv * eff * wgt));
                G.grime[k] -= (float)dg;
                took += dg; cellA = G.cell * G.cell;
                if (smear > 0 && G.grime[k] < smear) G.grime[k] += (float)((smear - G.grime[k]) * std::min(1.0, 0.03 * mv * wgt));
            });
            w.cloth = std::min(1.0, w.cloth + took * cellA / (6000.0 * w.size * w.size));
        } else if (w.step == "sand") {
            double ax = std::fabs(mx), ay = std::fabs(my);   // along the grain (the gun's length) and across it
            under(w, p, R, R * 0.45, false, [&](Grid& G, int, int k, double) {
                double dfin = (0.012 * ax + 0.006 * ay) / w.size;
                if (G.fin[k] > 0) G.fin[k] = (float)std::max(0.0, G.fin[k] - dfin);
                else G.over[k] += (float)(0.002 / w.size * (ax + ay));
                G.cross[k] = (float)clamp01(G.cross[k] + (0.03 * ay - 0.045 * ax) / w.size);
                G.grime[k] = (float)std::max(0.0, G.grime[k] - 0.05 / w.size * (ax + ay));
            });
        } else if (w.step == "blast") {
            under(w, p, R, R, true, [&](Grid& G, int, int k, double d2) {
                double wgt = std::exp(-2.5 * d2) * h;
                G.grime[k] = (float)std::max(0.0, G.grime[k] - 4 * wgt);
                if (G.rust[k] > 0) G.rust[k] = (float)std::max(0.0, G.rust[k] - 5.0 * wgt);
                else if (G.coat[k] > 0) G.coat[k] = (float)std::max(0.0, G.coat[k] - 4.2 * wgt);
                else G.pit[k] = (float)std::min(1.0, G.pit[k] + 0.42 * wgt);
            });
        } else {   // refinish
            under(w, p, R, R, true, [&](Grid& G, int, int k, double d2) {
                double wgt = (1 - d2) * (1 - d2) * h;
                G.coat[k] = (float)std::min(2.5, G.coat[k] + 2.6 * wgt);
            });
        }
    }
    w.had = held;
}

bool fold(Work& w) {
    if (w.step != "wipe" || w.faces <= 0 || w.foldT > 0) return false;
    w.faces--; w.cloth = 0; w.foldT = 0.6;
    return true;
}

double cellScore(const Work& w, int p, int k) {
    const Grid& G = w.g[p];
    if (w.step == "wipe") return clamp01(1 - 1.2 * G.grime[k]);
    if (w.step == "sand") return clamp01(1 - G.fin[k] - 0.6 * G.cross[k] - 2 * std::max(0.f, G.over[k] - 0.3f));
    if (w.step == "blast") return clamp01(1 - G.rust[k] - 0.5 * G.coat[k] - 1.5 * std::max(0.f, G.pit[k] - 0.15f));
    double c = G.coat[k];
    return c < 1 ? clamp01(c) : c <= 1.3 ? 1 : clamp01(1 - (c - 1.3) * 2.5);
}
double score(const Work& w) {
    double s = 0, n = 0;
    for (size_t p = 0; p < w.g.size(); p++) {
        if (!w.shown[p]) continue;
        const Grid& G = w.g[p];
        for (size_t k = 0; k < G.in.size(); k++) if (G.in[k]) { s += cellScore(w, (int)p, (int)k); n++; }
    }
    return n > 0 ? s / n : 0;
}
double progress(const Work& w) {
    if (w.total0 <= 1e-9) return 1;
    double left = 0;
    for (size_t p = 0; p < w.g.size(); p++) {
        if (!w.shown[p]) continue;
        const Grid& G = w.g[p];
        for (size_t k = 0; k < G.in.size(); k++) if (G.in[k]) {
            left += w.step == "wipe" ? G.grime[k] : w.step == "sand" ? G.fin[k] : w.step == "blast" ? G.rust[k] + 0.5 * G.coat[k] : 1 - std::min(1.f, G.coat[k]);
        }
    }
    return clamp01(1 - left / w.total0);
}

double botTime(const Work& w) { return w.pathAt.empty() ? 0 : w.pathAt.back() / std::max(1.0, w.botSpeed); }
void botAt(const Work& w, double t, double err, V2& at, bool& held, bool& foldNow) {
    held = true;
    foldNow = w.step == "wipe" && w.cloth > 0.5 && w.faces > 0;
    double d = t * w.botSpeed;
    if (w.path.size() < 2 || d >= w.pathAt.back()) { at = w.path.back(); held = false; return; }
    size_t i = 1;
    while (i < w.path.size() && w.pathAt[i] < d) i++;
    double seg = w.pathAt[i] - w.pathAt[i - 1], u = seg > 1e-9 ? (d - w.pathAt[i - 1]) / seg : 0;
    at = {w.path[i - 1].x + (w.path[i].x - w.path[i - 1].x) * u, w.path[i - 1].y + (w.path[i].y - w.path[i - 1].y) * u};
    if (w.step == "wipe") at.y += 0.45 * toolRadius(w) * std::sin(t * 30);   // (rubbing: little circles as it goes)
    if (err > 0) {
        double R = toolRadius(w);
        at.x += err * 2.2 * R * std::sin(t * 1.7 + 1.3);
        at.y += err * 2.2 * R * std::sin(t * 2.3);
    }
}

}  // namespace clean
