// Gunsmith3D - heat (see heat.hpp).
#include "heat.hpp"
#include "solver.hpp"

#include <algorithm>
#include <cmath>

namespace heat {
namespace {
// how hot a part gets (J/(kg K)), how well it carries heat to its surface (W/(m K)), and how much hotter than steel
// it can run before it melts
struct Row { const char* id; MatHeat h; };
const Row ROWS[] = {
    {"steel", {460, 50, 1.0}},          {"iron", {450, 55, 0.95}},         {"brass", {380, 110, 0.7}},
    {"aluminum", {900, 205, 0.5}},      {"alloy", {880, 150, 0.55}},       {"wood", {1700, 0.15, 0.2}},
    {"polymer", {1500, 0.3, 0.25}},     {"rubber", {2000, 0.15, 0.15}},    {"glass", {840, 1, 0.6}},
    {"clear", {1200, 0.2, 0.2}},        {"titanium", {560, 7, 1.4}},       {"ceramic", {750, 120, 3.0}},
    {"tungsten", {134, 170, 3.5}},      {"carbon", {800, 10, 0.4}},        {"copper", {385, 400, 0.75}},
    {"bronze", {380, 60, 0.68}},        {"gunmetal", {380, 75, 0.68}},
};
double surfaceM2(const BodyDef& b) {   // both faces and the sides
    double a = std::fabs(sim::polyArea(b.pts)), per = 0;
    for (size_t i = 0; i < b.pts.size(); i++) { const V2& p = b.pts[i]; const V2& q = b.pts[(i + 1) % b.pts.size()]; per += std::hypot(q.x - p.x, q.y - p.y); }
    return (2 * a + per * b.thick) * 1e-6;
}
double shed(const BodyDef& b) {   // how much of its surface counts (m^2): heat has to get there through the material
    double k = matHeat(b.material).cond;
    return surfaceM2(b) * (k / (k + 20)) * (b.heatSink ? 3.0 : 1.0);
}
constexpr double SHED_G = 150;      // W per m^2 per kelvin (a barrel in air)
}  // namespace

MatHeat matHeat(const std::string& m) {
    for (auto& r : ROWS) if (m == r.id) return r.h;
    return ROWS[0].h;
}
double partMassKg(const BodyDef& b) { return partMassKgOf(b); }   // (0.10.33: cuts and hollow walls counted, as the physics)

Barrel barrel(const Design& d) {
    Barrel o;
    int ci = d.bodyIndex(d.breech.chamber);
    if (ci < 0) return o;
    // the barrel: the chamber part and any Barrel-tool barrels, and everything welded to them (0.9.26, the owner's:
    // "welded parts to the barrel should heat up and add heat sink capacity")
    std::vector<char> in(d.bodies.size(), 0);
    auto take = [&](int i) { for (int k : weldedWith(d, i)) if (k >= 0 && k < (int)in.size()) in[k] = 1; };
    take(ci);
    for (int i = 0; i < (int)d.bodies.size(); i++) if (d.bodies[i].barrel.on) take(i);
    double cap = 0, area = 0;
    for (int i = 0; i < (int)d.bodies.size(); i++) {
        if (!in[i]) continue;
        const BodyDef& b = d.bodies[i];
        double m = partMassKg(b);
        o.massKg += m; cap += m * matHeat(b.material).cp; area += shed(b);
    }
    // (heat also leaks into the rest of the gun: a little steel's worth on top. It used to be a floor of a quarter
    // kilo, which hid anything welded on until the piece passed it)
    cap += 0.12 * 460.0;
    o.perShot = 0.8 * d.breech.cart.energy() / cap;   // (a share of the powder's heat, about the bullet's energy)
    o.cool = SHED_G * area / cap;
    o.cool = std::clamp(o.cool, 0.002, 0.2);
    return o;
}
}  // namespace heat
