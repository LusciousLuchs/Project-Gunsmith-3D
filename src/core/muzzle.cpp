// Muzzle loaders and percussion caps (0.10.2): see muzzle.hpp.
#include "muzzle.hpp"
#include <algorithm>
#include <cmath>
#include <cstdio>
#include "solver.hpp"

namespace muzzle {
using namespace sim;
static constexpr double PI = 3.14159265358979;
static constexpr double GRAIN = 0.0647989;   // g
static constexpr double LEAD = 11.34;        // g/cm^3

// Caps: the standard sizes (across the inside of the cap, mm), how long one takes to put on with cold fingers, and how
// often one pops without lighting the charge. The big winged musket cap is quick to handle; a #10 is fiddly.
const std::vector<CapSize>& capSizes() {
    static const std::vector<CapSize> v = {
        {"#10", "#10 (small pistols)", 4.17, 1.8, 0.012},
        {"#11", "#11 (revolvers, rifles)", 4.37, 1.6, 0.010},
        {"#12", "#12 (big rifles)", 4.52, 1.5, 0.010},
        {"musket", "Musket cap (top hat)", 5.80, 1.2, 0.006},
    };
    return v;
}
const CapSize& capOf(const std::string& id, double boreMM) {
    const auto& v = capSizes();
    for (auto& c : v) if (id == c.id) return c;
    if (boreMM >= 14.0) return v[3];   // .55 and up: musket caps
    if (boreMM >= 12.0) return v[2];
    if (boreMM >= 9.0) return v[1];
    return v[0];
}
static const BodyDef* firstMuzzleBarrel(const Design& d) {
    for (auto& b : d.bodies) if (b.barrel.on) return b.barrel.muzzle() ? &b : nullptr;   // (the first barrel is chamber 0)
    return nullptr;
}
const CapSize& capFor(const Design& d) {
    const BodyDef* b = firstMuzzleBarrel(d);
    return capOf(d.breech.nipple, b ? b->barrel.bore : d.breech.cart.bulletDia);
}
const std::vector<Caliber>& calibers() {
    static const std::vector<Caliber> v = {
        {".31", 7.87}, {".36", 9.14}, {".40", 10.16}, {".44", 11.18}, {".45", 11.43}, {".50", 12.70}, {".54", 13.72},
        {".58", 14.73}, {".62 (20 bore)", 15.75}, {".69", 17.53}, {".75", 19.05},
    };
    return v;
}
std::string caliberName(double mm) {
    char b[16]; int h = (int)std::lround(mm / 0.254);
    if (h >= 100) std::snprintf(b, sizeof b, "%.2f", h / 100.0); else std::snprintf(b, sizeof b, ".%02d", h);
    return b;
}
const char* shotName(const std::string& s) { return s == "minie" ? "Minie ball" : s == "conical" ? "conical bullet" : s == "iron" ? "iron round shot" : s == "shell" ? "explosive shell" : "round ball"; }
static bool ironShot(const BarrelDef& b) { return b.shot == "iron" || b.shot == "shell"; }   // (0.10.17) a cannon's: cast iron, doesn't swage

double plugLength(const BarrelDef& b) { return std::max(6.0, b.bore * 0.9); }
bool boreEnds(const BodyDef& b, V2& face, V2& muz) {
    V2 rear;
    if (!barrelEnds(b, rear, muz)) return false;
    double L = std::hypot(muz.x - rear.x, muz.y - rear.y);
    if (L < 1e-6) { face = rear; return true; }
    double p = std::min(plugLength(b.barrel), L * 0.4);
    face = {rear.x + (muz.x - rear.x) / L * p, rear.y + (muz.y - rear.y) / L * p};
    return true;
}
double boreLength(const BodyDef& b) {
    V2 f, m;
    return boreEnds(b, f, m) ? std::hypot(m.x - f.x, m.y - f.y) : 0;
}
double usualGrains(const BarrelDef& b, double L) {
    double cal = b.bore / 0.254;                                        // hundredths of an inch
    double k = 0.8 + 0.5 * std::clamp((L - 150) / 450, 0.0, 1.0);      // a pistol about 0.8 grain per hundredth, a long gun 1.3
    if (b.shot != "ball") k *= 0.85;                                    // heavy conicals take a lighter charge
    if (ironShot(b)) return std::max(5.0, std::round(ballMass(b) / 3 / GRAIN));   // a cannon: about a third of the shot's weight
    return std::max(5.0, std::round(cal * k));
}
double grains(const BarrelDef& b, double L) { return b.powder > 0 ? b.powder : usualGrains(b, L); }
static bool wrapped(const BarrelDef& b) { return b.shot == "ball" && (b.patch || b.paper); }   // a patch (or the cartridge's paper) round it
double ballDia(const BarrelDef& b) {
    if (b.ball > 0) return b.ball;
    if (ironShot(b)) return b.bore * 0.97;                                // a cannon's windage: the shot rolls down loose
    if (b.shot == "minie") return std::max(1.0, b.bore - 0.08);           // goes down loose; its hollow base flares into the grooves
    if (b.shot == "conical") return b.bore + 0.05;                        // soft lead: a touch over, pressed in by the muzzle
    if (wrapped(b)) return std::max(1.0, b.bore - 0.25);                  // the patch takes up the rest
    return b.rifled ? b.bore + 0.05 : std::max(1.0, b.bore - 0.4);        // bare: swaged into a rifle; a loose musket ball
}
static double shotLen(const BarrelDef& b, double d) {
    if (ironShot(b)) return d;
    return b.shot == "minie" ? 2.2 * d : b.shot == "conical" ? 2.0 * d : d; }
double ballMass(const BarrelDef& b) {
    double d = ballDia(b) / 10, r = d / 2;   // cm
    if (b.shot == "minie") return PI * r * r * shotLen(b, d) * 0.52 * LEAD;     // the hollow base and the grooves
    if (b.shot == "conical") return PI * r * r * shotLen(b, d) * 0.62 * LEAD;   // the rounded nose
    if (b.shot == "iron") return 4.0 / 3.0 * PI * r * r * r * 7.2;               // cast iron
    if (b.shot == "shell") return 4.0 / 3.0 * PI * r * r * r * 7.2 * 0.62;      // hollow, with its powder inside
    return 4.0 / 3.0 * PI * r * r * r * LEAD;
}
Fit fitOf(const BarrelDef& b) {
    Fit f;
    double d = ballDia(b), eff = d + (wrapped(b) ? 0.5 : 0);
    f.over = eff - b.bore;
    // soft lead gives: up to most of a millimetre over still goes (the grooves take some more), it just rams hard
    double limit = ironShot(b) ? 0.02 : b.rifled ? 0.95 : 0.75;   // (iron gives nothing: it fits or it doesn't)
    f.goes = f.over <= limit;
    f.rams = 1 + 2.5 * std::max(0.0, f.over);
    double w = std::max(0.0, -f.over), wl = b.shot == "minie" ? std::max(0.0, w - 0.6) : w;   // a Minie's skirt seals up to 0.6
    if (ironShot(b)) wl = std::max(0.0, w - b.bore * 0.03) + 0.1 * std::min(w, b.bore * 0.03) / std::max(0.1, b.bore * 0.03);   // a wad and the usual windage: a little lost
    f.loss = std::max(0.35, 1 - 0.6 * wl);
    if (!b.rifled || ironShot(b)) f.grips = false;
    else if (b.shot == "minie") f.grips = w <= 0.6;
    else if (b.shot == "conical") f.grips = f.over >= -0.1;
    else f.grips = wrapped(b) ? f.over >= -0.1 : f.over >= 0;
    if (f.grips) f.spread = 0.0012;
    else if (b.shot == "ball" || ironShot(b)) f.spread = 0.006;   // a round ball from a smooth bore (or one the rifling doesn't take): a musket's
    else f.spread = 0.02;                          // a long bullet not spun: it tumbles
    f.spread += 0.01 * (ironShot(b) ? std::max(0.0, w - b.bore * 0.03) : w);   // (a cannon's usual windage isn't sloppiness)
    char buf[200];
    if (!f.goes) std::snprintf(buf, sizeof buf, "%.2f mm too big for the bore: it won't start down it.", f.over);
    else if (f.over > 0.5) std::snprintf(buf, sizeof buf, "Very tight (%.2f mm over): soft lead, so it goes, but it takes a lot of ramming.", f.over);
    else if (f.over > 0.05) std::snprintf(buf, sizeof buf, "A snug fit (%.2f mm over): pressed into the bore, it seals well.", f.over);
    else if (f.over >= -0.1) std::snprintf(buf, sizeof buf, "A close fit.");
    else if (b.shot == "minie" && w <= 0.6) std::snprintf(buf, sizeof buf, "Goes down loose (%.2f mm under); its hollow base flares out and seals when it fires.", w);
    else std::snprintf(buf, sizeof buf, "Loose (%.2f mm under): gas blows past it (%.0f%% of the speed) and it goes wider.", w, f.loss * 100);
    f.words = buf;
    return f;
}
double velocity(const BarrelDef& b, double gr, double massG, double L) {
    if (gr <= 0 || massG <= 0) return 0;
    double use = usualGrains(b, L);
    double eff = use * std::log1p(gr / use) / std::log(2.0);   // more powder than usual gives less for each grain (unburnt)
    double E = 0.147 * (1 - std::exp(-std::max(0.0, L) / 440)) * eff * GRAIN * 3000;   // J: black powder, ~15% into the ball in a long bore
    return std::min(900.0, std::sqrt(2 * E / (massG / 1000)));
}
Cartridge loadOf(const BodyDef& bar) {
    const BarrelDef& b = bar.barrel;
    Cartridge c;
    double L = boreLength(bar), gr = grains(b, L), d = ballDia(b);
    double area = PI * b.bore * b.bore / 4;
    double column = gr * GRAIN / 0.95 * 1000 / std::max(1.0, area);   // mm of loose powder (0.95 g/cm3)
    c.kind = "muzzle";
    c.caseLen = std::max(2.0, column);
    c.rimDia = c.baseDia = c.shoulderDia = c.neckDia = b.bore; c.rimThick = 0; c.rimmed = false; c.shoulderAt = c.caseLen;
    c.bulletDia = d;
    c.oal = c.caseLen + shotLen(b, d);
    c.nose = b.shot == "ball" || ironShot(b) ? "ball" : "round";
    c.noseLen = b.shot == "ball" || ironShot(b) ? d : 0.7 * d;
    if (b.shot == "shell") {   // its powder burst, lit by a fuse as it fires (it goes off when it lands, or in the air if it flies long)
        c.fill = "he"; c.fillGrams = ballMass(b) * 0.05 * 0.5; c.fuzeTime = 4; c.bodyColor = 0x2A2A2CFF;
    } else if (b.shot == "iron") c.bodyColor = 0x34343AFF;
    c.bulletMass = ballMass(b);
    c.velocity = velocity(b, gr, c.bulletMass, L) * fitOf(b).loss;
    c.projectiles = 1;
    char nm[96]; std::snprintf(nm, sizeof nm, "%s %s, %.0f gr", caliberName(b.bore).c_str(), shotName(b.shot), gr);
    c.name = nm;
    return c;
}
V2 nippleAt(const Design& d, int k) {
    const BreechDef& br = d.breech;
    V2 f0 = br.face, f = k == 0 ? br.face : (k - 1 < (int)br.more.size() ? br.more[k - 1].face : br.face);
    V2 m = k == 0 ? br.muzzle : (k - 1 < (int)br.more.size() ? br.more[k - 1].muzzle : br.muzzle);
    if (br.nippleSet) return {br.nippleAt.x - f0.x + f.x, br.nippleAt.y - f0.y + f.y};   // set: the same place over each breech
    double L = std::hypot(m.x - f.x, m.y - f.y);
    V2 u = L > 1e-6 ? V2{(m.x - f.x) / L, (m.y - f.y) / L} : V2{1, 0}, n{u.y, -u.x};
    if (n.y > 0) n = {-n.x, -n.y};   // the side that's up
    double r = br.roundDia / 2;
    return {f.x - u.x * 2 + n.x * (r + 6), f.y - u.y * 2 + n.y * (r + 6)};   // on a bolster over the back of the bore
}

// ---------------------------------------------------------------- locks (0.10.34)
// Figures from period trials and modern shooters' experience: a good flintlock misfires about one pull in eight and
// fires some 40 ms after the flint falls; a wheellock is surer and slower (the wheel has to spin up); a matchlock's
// serpentine lowers the match slowly and the match can blow out of the pan. Hang fires: a damp or poorly primed pan.
const std::vector<LockKind>& lockKinds() {
    static const std::vector<LockKind> v = {
        {"", "Percussion cap", "A copper cap on a nipple: the hammer crushes it and its flash goes straight down to the charge. Quick and sure.", 0, 0, 0, 0, 0, 0},
        {"flint", "Flintlock", "The flint strikes the steel frizzen, flipping the pan open; its sparks light the priming, whose flash goes in through the touch hole. "
                                "A moment's delay after the flint falls, now and then a flash in the pan, and the flint dulls with use (it's changed when you reload).",
         2.2, 0.12, 0.045, 0.05, 0.25, 0.9},
        {"wheel", "Wheellock", "A spring-wound steel wheel spins against a piece of pyrite, showering sparks into the pan. Wound with a spanner before each shot. "
                               "Surer than a flint, a little slower to go off.",
         2.2, 0.06, 0.12, 0.03, 0.3, 0.8},
        {"match", "Matchlock", "The trigger lowers a smouldering match into the pan. Nothing to cock, but slow to fire and the match can blow out of the pan.",
         2.0, 0.10, 0.18, 0.07, 0.4, 1.2},
    };
    return v;
}
const LockKind& lockOf(const Design& d) {
    for (auto& l : lockKinds()) if (d.breech.lock == l.id) return l;
    return lockKinds()[0];
}
bool panLock(const Design& d) { return d.breech.lock == "flint" || d.breech.lock == "match" || d.breech.lock == "wheel"; }
double lockMisfire(const Design& d, int uses) {
    if (!panLock(d)) return capFor(d).misfire;
    double m = lockOf(d).misfire;
    if (d.breech.lock == "flint") m += 0.012 * std::max(0, uses - FLINT_LIFE);   // a dull flint: weaker sparks
    return std::min(0.7, m);
}

// ---------------------------------------------------------------- cap and ball (0.10.34)
bool frontCylinder(const Design& d) { return d.breech.cylinder.on && d.breech.cylinder.frontLoad; }
double cylinderBore(const Design& d) {
    const CylinderDef& c = d.breech.cylinder;
    if (c.bore > 0) return c.bore;
    return d.breech.cart.kind == "muzzle" ? d.breech.cart.baseDia : std::max(2.0, d.breech.cart.bulletDia);
}
double cylinderUsualGrains(const Design& d) { double b = cylinderBore(d) / 11.43; return std::max(3.0, std::round(30 * b * b)); }   // .44 Army 30 gr, .36 Navy 20, .31 15
double cylinderGrains(const Design& d) { return d.breech.cylinder.powder > 0 ? d.breech.cylinder.powder : cylinderUsualGrains(d); }
double cylinderBall(const Design& d) { return d.breech.cylinder.ball > 0 ? d.breech.cylinder.ball : cylinderBore(d) + 0.1; }
CylFit cylinderFit(const Design& d) {
    CylFit f;
    double bore = cylinderBore(d), ball = cylinderBall(d);
    f.over = ball - bore;
    f.goes = f.over <= 0.5;                   // the loading lever can't press anything bigger in
    f.seals = f.over >= 0.04;                 // a ring of lead shaved off: sealed
    f.rams = 1 + 3 * std::max(0.0, f.over);
    f.loss = f.over < 0 ? std::max(0.4, 1 + 0.6 * f.over) : 1;
    bool grease = d.breech.cylinder.grease;
    f.chainChance = f.seals ? (grease ? 0.0 : 0.005) : (grease ? 0.02 : 0.12);
    double gr = cylinderGrains(d), usual = cylinderUsualGrains(d);
    char b[220];
    if (!f.goes) std::snprintf(b, sizeof b, "%.2f mm over the chamber: the loading lever can't press it in.", f.over);
    else if (gr > usual * 1.35) std::snprintf(b, sizeof b, "Too much powder: the ball can't be seated over it (the chamber holds about %.0f gr).", usual * 1.35);
    else if (!f.seals && !grease) std::snprintf(b, sizeof b, "The ball doesn't fill the chamber and there's no grease over it: a shot's flash can set off the chambers beside it (about %.0f%% of shots).", f.chainChance * 100);
    else if (!f.seals) std::snprintf(b, sizeof b, "The ball doesn't fill the chamber; the grease over it keeps most flashes out (chain fires about %.0f%% of shots).", f.chainChance * 100);
    else std::snprintf(b, sizeof b, "The chamber's mouth shaves a ring of lead off the ball (%.2f mm over): sealed.", f.over);
    f.words = b;
    return f;
}
Cartridge cylinderLoad(const Design& d) {
    Cartridge c;
    double bore = cylinderBore(d), ball = cylinderBall(d), gr = std::min(cylinderGrains(d), cylinderUsualGrains(d) * 1.35);
    BarrelDef B; B.kind = "muzzle"; B.bore = bore; B.ball = ball; B.shot = "ball"; B.rifled = true;
    double L = d.breech.hasFace && d.breech.hasMuzzle ? std::hypot(d.breech.muzzle.x - d.breech.face.x, d.breech.muzzle.y - d.breech.face.y) + 20 : 200;
    double area = PI * bore * bore / 4, column = gr * GRAIN / 0.95 * 1000 / std::max(1.0, area);
    c.kind = "muzzle";
    c.caseLen = std::max(2.0, column);
    c.rimDia = c.baseDia = c.shoulderDia = c.neckDia = bore; c.rimThick = 0; c.rimmed = false; c.shoulderAt = c.caseLen;
    c.bulletDia = ball; c.nose = "ball"; c.noseLen = ball;
    c.oal = c.caseLen + ball;
    c.bulletMass = 4.0 / 3.0 * PI * std::pow(ball / 20, 3) * LEAD;
    c.velocity = velocity(B, gr, c.bulletMass, L) * cylinderFit(d).loss * 0.96;   // (a little lost at the gap to the barrel)
    c.projectiles = 1;
    char nm[96]; std::snprintf(nm, sizeof nm, "%s ball, %.0f gr (cap and ball)", caliberName(bore).c_str(), gr);
    c.name = nm;
    return c;
}

// ---------------------------------------------------------------- in the simulation
static int nCh(const Sim& S) { return chamberCount(S); }
bool isMuzzle(const Sim& S, int k) { return k >= 0 && k < (int)S.muzzleCh.size() && S.muzzleCh[k]; }
bool anyMuzzle(const Sim& S) { if (frontCylinder(S.design) && hasCylinder(S)) return true; for (char c : S.muzzleCh) if (c) return true; return false; }   // (a cap-and-ball cylinder is loaded from the front too)
static const Cartridge& cartOf(const Sim& S, int k) {
    if (k == S.cur || S.chambers.empty() || k >= (int)S.chambers.size()) return S.design.breech.cart;
    return S.chambers[k].cart;
}
bool needsCap(const Sim& S, int k) { return isMuzzle(S, k) || cartOf(S, k).capFired(); }
bool anyCaps(const Sim& S) { for (int k = 0; k < nCh(S); k++) if (needsCap(S, k)) return true; return false; }
int capIndex(const Sim& S, int k) {
    if (hasCylinder(S) && k == 0) return nCh(S) + S.cylAt;
    return k;
}
static const BodyDef* barrelOf(const Sim& S, int k) {
    const BreechDef& br = S.design.breech;
    const std::string& id = k == 0 ? br.chamber : br.more[k - 1].chamber;
    for (auto& b : S.design.bodies) if (b.id == id) return &b;
    return nullptr;
}
void setup(Sim& S) {
    int n = nCh(S);
    S.muzzleCh.assign(n, 0); S.charge.assign(n, {}); S.fired.assign(n, {});
    S.capped.assign(n + (hasCylinder(S) ? S.cyl.size() : 0), 0);
    for (int k = 0; k < n; k++) {
        const BodyDef* b = barrelOf(S, k);
        S.muzzleCh[k] = b && b->barrel.muzzle();
    }
    S.handCocked = isMuzzle(S, 0) && !S.strikerIgnition && !S.design.breech.openBolt && S.design.breech.lock != "match";   // (a matchlock has nothing to cock)
    if (frontCylinder(S.design)) {   // (0.10.34) cap and ball: each chamber's load is worked out from the cylinder
        int w = S.cur; useChamber(S, 0);
        S.design.breech.cart = cylinderLoad(S.design);
        if (S.design.breech.cartImpulse) S.design.breech.impulse = std::round(S.design.breech.cart.impulse() * 100) / 100;
        useChamber(S, w);
    }
    // as drawn: loaded (unless the design says it starts empty), capped, cocked
    int was = S.cur;
    for (int k = 0; k < n; k++) {
        useChamber(S, k);
        if (isMuzzle(S, k)) {
            const BodyDef* b = barrelOf(S, k);
            if (S.chambered && b) { S.charge[k] = {grains(b->barrel, boreLength(*b)), 0, 1, true}; }
            S.spent = false;
        }
        if (needsCap(S, k)) S.capped[capIndex(S, k)] = S.chambered ? 1 : 0;
    }
    useChamber(S, was);
    if (hasCylinder(S)) for (size_t j = 0; j < S.cyl.size(); j++) if (S.cyl[j] == 1 && needsCap(S, 0)) S.capped[n + j] = 1;
    S.matchLock = S.design.breech.lock == "match" && anyCaps(S) && !S.strikerIgnition && !S.design.breech.openBolt;
}
bool capFails(Sim& S) {
    S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
    return (S.capRng & 0xFFFF) / 65536.0 < lockMisfire(S.design, S.flintUses);
}
double hangTime(Sim& S) {
    const LockKind& L = lockOf(S.design);
    if (!panLock(S.design)) return 0;
    S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
    double u = (S.capRng & 0xFFFF) / 65536.0;
    S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
    double v = (S.capRng & 0xFFFF) / 65536.0;
    if (u < L.longChance) {
        double t = L.longMin + (L.longMax - L.longMin) * v;
        char b[120]; std::snprintf(b, sizeof b, "Hang fire: the pan flashed and the charge went off %.1f s later.", t);
        S.notices.push_back(b);
        return t;
    }
    return L.hang * (0.8 + 0.4 * v);
}
void cylinderShot(Sim& S) {
    if (!frontCylinder(S.design) || !hasCylinder(S)) return;
    double p = cylinderFit(S.design).chainChance;
    if (p <= 0) return;
    S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
    if ((S.capRng & 0xFFFF) / 65536.0 >= p) return;
    int n = (int)S.cyl.size();
    for (int step : {1, n - 1}) {   // the chamber either side: whichever is loaded
        int j = (S.cylAt + step) % n;
        if (j == S.cylAt || S.cyl[j] != 1) continue;
        S.cyl[j] = 2;
        S.malfCount[(int)Malf::ChainFire]++;
        S.events.push_back({Ev::Malfunction, S.t});
        S.notices.push_back("Chain fire: the flash set off the chamber beside it too, and its ball hit the frame.");
        return;
    }
}
void shot(Sim& S) {
    int k = S.cur;
    if (!isMuzzle(S, k)) return;
    const BodyDef* b = barrelOf(S, k);
    Sim::Charge& c = S.charge[k];
    Sim::Fired& f = S.fired[k];
    if (!b) { c = {}; return; }
    const BarrelDef& B = b->barrel;
    double L = boreLength(*b), use = usualGrains(B, L), m = ballMass(B);
    const Cartridge& cart = S.design.breech.cart;   // (this chamber's, swapped in)
    double nominal = std::max(1e-6, cart.impulse());
    if (c.grains > 0) {   // the charge under the balls throws them all (powder poured on top just blows out first)
        int n = std::max(0, c.balls);
        double v = n > 0 ? velocity(B, c.grains + c.over * 0.3, m * n, L) * fitOf(B).loss : 0;
        f = {v, m, n};
        double gasV = std::sqrt(2 * 0.12 * (c.grains * GRAIN * 3000) / std::max(1e-6, c.grains * GRAIN / 1000));   // the powder gas alone
        S.shotPower = n > 0 ? (m * n / 1000 * v * 1.35) / nominal : (c.grains * GRAIN / 1000 * std::min(gasV, 1200.0)) / nominal;
        double total = c.grains + c.over;
        if (total > 3 * use || (n >= 3 && total > 1.5 * use)) {
            S.barrelRuined = true;
            S.notices.push_back("The barrel burst: far too much powder (or too many balls) for it.");
        } else if (!c.rammed && n > 0) {   // a ball short of the powder: the gap bulges the barrel, as often as not
            S.capRng ^= S.capRng << 13; S.capRng ^= S.capRng >> 17; S.capRng ^= S.capRng << 5;
            if (S.capRng & 1) { S.barrelRuined = true; S.notices.push_back("The ball wasn't rammed down onto the powder: the barrel bulged."); }
        }
        c = {};
    } else {   // only powder poured on top of a ball that went down dry: a bang, and the ball stays where it is
        f = {0, m, 0};
        S.shotPower = (c.over * GRAIN / 1000 * 900) / nominal;
        c.over = 0;
        S.notices.push_back("Only the powder on top of the ball went off: the ball's still stuck down the barrel. Pull it.");
    }
    S.chambered = false;
}

const char* stepName(int s) {
    static const char* n[STEPS] = {"Pouring the powder", "Starting the ball", "Biting the cartridge, pouring, ball in", "Ramming it home",
                                   "Putting a cap on", "Cocking the hammer", "Pulling the ball out", "Changing the flint"};
    return s >= 0 && s < STEPS ? n[s] : "";
}
double stepTime(const Sim& S, int s, int k) {
    const BodyDef* b = k < nCh(S) && isMuzzle(S, k) ? barrelOf(S, k) : nullptr;
    switch (s) {
        case Powder: return 3.0;
        case Ball: return b && wrapped(b->barrel) ? 2.5 : 1.4;
        case Paper: return 4.5;
        case Ram: return b ? (1.0 + boreLength(*b) / 700) * fitOf(b->barrel).rams : 2.0;
        case Cap: return panLock(S.design) ? lockOf(S.design).primeSec : capFor(S.design).seconds;
        case Cock: return S.design.breech.lock == "wheel" ? 2.5 : 0.5;   // (a wheellock: wound with the spanner)
        case PullBall: return 12.0;
        case Flint: return 7.0;
    }
    return 1;
}
static double cylStepTime(const Sim& S, int s) {   // (0.10.34) a cap-and-ball chamber: a flask's measure, a ball, the loading lever
    switch (s) {
        case Powder: return 1.6;
        case Ball: return 0.9;
        case Ram: return 1.3 * cylinderFit(S.design).rams;
        case Cap: return panLock(S.design) ? lockOf(S.design).primeSec : capFor(S.design).seconds;
    }
    return 1;
}
void queue(Sim& S, int s, int k, double gr, int cyl) {
    S.loading.push_back({s, k, cyl >= 0 ? cylStepTime(S, s) : stepTime(S, s, k), gr, cyl});
}
std::string stepWords(const Sim& S, int kind, int chamber, int cyl) {
    std::string w = kind == Cap && panLock(S.design) ? "Priming the pan" : kind == Cock && S.design.breech.lock == "wheel" ? "Winding the wheel"
                  : kind == Ram && cyl >= 0 ? "Pressing the ball in" : stepName(kind);
    if (cyl >= 0) w += " (chamber " + std::to_string(cyl + 1) + ")";
    else if (nCh(S) > 1 && kind != Flint && kind != Cock) w += " (barrel " + std::to_string(chamber + 1) + ")";
    return w;
}
bool busy(const Sim& S) { return !S.loading.empty(); }
static bool builtInHammer(const Sim& S) { return !S.strikerIgnition && !S.design.breech.openBolt; }
int reload(Sim& S) {
    if (busy(S)) return -1;
    int loads = 0;
    for (int k = 0; k < nCh(S); k++) {
        if (!isMuzzle(S, k)) continue;
        const BodyDef* b = barrelOf(S, k);
        if (!b) continue;
        Sim::Charge& c = S.charge[k];
        if (c.balls > 0 && c.grains <= 0) queue(S, PullBall, k);   // a ball down dry: out it comes first
        bool empty = c.grains <= 0;
        if (empty) {
            if (!fitOf(b->barrel).goes) { S.notices.push_back("The ball is too big to start down this bore."); S.loading.clear(); return -1; }
            if (b->barrel.paper) queue(S, Paper, k); else { queue(S, Powder, k, grains(b->barrel, boreLength(*b))); queue(S, Ball, k); }
            queue(S, Ram, k);
            loads++;
        } else if (c.balls > 0 && !c.rammed) queue(S, Ram, k);
    }
    if (frontCylinder(S.design) && hasCylinder(S)) {   // (0.10.34) cap and ball: every empty or fired chamber from the front
        CylFit f = cylinderFit(S.design);
        if (!f.goes) { S.notices.push_back("The balls are too big for the loading lever to press into the chambers."); S.loading.clear(); return -1; }
        int n = (int)S.cyl.size();
        std::vector<char> load(n, 0);
        for (int i = 0; i < n; i++) {
            int j = (S.cylAt + i) % n;
            bool live = j == S.cylAt ? (S.cur == 0 ? S.chambered : S.chambers[0].chambered) : S.cyl[j] == 1;
            if (!live) { load[j] = 1; queue(S, Powder, 0, 0, j); queue(S, Ball, 0, 0, j); queue(S, Ram, 0, 0, j); loads++; }
        }
        for (int i = 0; i < n; i++) {
            int j = (S.cylAt + i) % n;
            bool live = j == S.cylAt ? (S.cur == 0 ? S.chambered : S.chambers[0].chambered) : S.cyl[j] == 1;
            if ((live || load[j]) && !S.capped[nCh(S) + j]) queue(S, Cap, 0, 0, j);
        }
    }
    if (S.design.breech.lock == "flint" && S.flintUses >= FLINT_LIFE) queue(S, Flint, 0);   // a dull flint: a fresh one
    // caps: every loaded chamber (and those just being loaded) that hasn't one
    for (int k = 0; k < nCh(S); k++) {
        if (!needsCap(S, k) || (k == 0 && frontCylinder(S.design) && hasCylinder(S))) continue;
        bool willLoad = false;
        for (auto& st : S.loading) if (st.chamber == k && (st.kind == Powder || st.kind == Paper)) willLoad = true;
        bool loaded = isMuzzle(S, k) ? S.charge[k].grains + S.charge[k].over > 0 : (k == S.cur ? S.chambered : S.chambers[k].chambered);
        if ((loaded || willLoad) && !S.capped[capIndex(S, k)]) queue(S, Cap, k);
    }
    if (S.handCocked && builtInHammer(S) && !S.cocked) queue(S, Cock, 0);
    if (S.loading.empty()) return -1;
    S.loadT = 0;
    return loads;
}
std::string doing(const Sim& S) {
    if (S.loading.empty()) return "";
    const auto& st = S.loading.front();
    char b[160];
    std::snprintf(b, sizeof b, "%s  %.1f s", stepWords(S, st.kind, st.chamber, st.cyl).c_str(), std::max(0.0, st.dur - S.loadT));
    return b;
}
static void apply(Sim& S, const Sim::LoadStep& st) {
    if (st.kind == Flint) { S.flintUses = 0; return; }
    if (st.cyl >= 0) {   // (0.10.34) a cap-and-ball chamber: live once its ball is pressed home; its cap on its own nipple
        if (!hasCylinder(S) || st.cyl >= (int)S.cyl.size()) return;
        if (st.kind == Ram) {
            if (st.cyl == S.cylAt) { int w = S.cur; useChamber(S, 0); S.chambered = true; S.spent = false; S.gripped = false; useChamber(S, w); }
            else S.cyl[st.cyl] = 1;
        }
        if (st.kind == Cap && nCh(S) + st.cyl < (int)S.capped.size()) S.capped[nCh(S) + st.cyl] = 1;
        return;
    }
    int k = st.chamber;
    if (k < 0 || k >= nCh(S)) return;
    const BodyDef* b = isMuzzle(S, k) ? barrelOf(S, k) : nullptr;
    int was = S.cur;
    useChamber(S, k);
    if (b) {
        Sim::Charge& c = S.charge[k];
        switch (st.kind) {
            case Powder: { double g = st.grains > 0 ? st.grains : grains(b->barrel, boreLength(*b)); if (c.balls > 0) c.over += g; else c.grains += g; break; }
            case Paper: { double g = grains(b->barrel, boreLength(*b)); if (c.balls > 0) c.over += g; else c.grains += g; c.balls++; c.rammed = false; break; }
            case Ball:
                if (!fitOf(b->barrel).goes) { S.notices.push_back("The ball is too big to start down this bore."); break; }
                c.balls++; c.rammed = false; break;
            case Ram: c.rammed = true; break;
            case PullBall: c = {}; break;
        }
        S.chambered = c.grains + c.over > 0;
        S.spent = false;
    }
    if (st.kind == Cap && needsCap(S, k)) S.capped[capIndex(S, k)] = 1;
    useChamber(S, was);
    if (st.kind == Cock && S.handCocked) S.cocked = true;
}
void tick(Sim& S, double dt) {
    // a cap fired breech-loader (paper cartridges): the cap goes on as the round is chambered (a pellet primer's job)
    bool frontCyl = frontCylinder(S.design);   // (0.10.34: cap and ball is capped by hand)
    for (int k = 0; k < nCh(S); k++) {
        if (isMuzzle(S, k) || !needsCap(S, k) || (k == 0 && frontCyl)) continue;
        bool loaded = k == S.cur ? S.chambered : (k < (int)S.chambers.size() && S.chambers[k].chambered);
        if (loaded) S.capped[capIndex(S, k)] = 1;
    }
    if (hasCylinder(S) && needsCap(S, 0) && !isMuzzle(S, 0) && !frontCyl)
        for (size_t j = 0; j < S.cyl.size(); j++) if (S.cyl[j] == 1) S.capped[nCh(S) + j] = 1;
    if (S.loading.empty()) return;
    S.loadT += dt;
    while (!S.loading.empty() && S.loadT >= S.loading.front().dur) {
        S.loadT -= S.loading.front().dur;
        Sim::LoadStep st = S.loading.front();
        S.loading.pop_front();
        apply(S, st);
    }
    if (S.loading.empty()) S.loadT = 0;
}
int stepFromName(const std::string& n) {
    static const char* N[] = {"powder", "ball", "paper", "ram", "cap", "cock", "pull", "flint"};
    static const int K[] = {Powder, Ball, Paper, Ram, Cap, Cock, PullBall, Flint};
    for (int i = 0; i < 8; i++) if (n == N[i]) return K[i];
    return -1;
}
void doStep(Sim& S, const std::string& step, int chamber, int cyl) {
    int kind = stepFromName(step);
    if (kind < 0) return;
    Sim::LoadStep st;
    st.kind = kind; st.chamber = std::clamp(chamber, 0, std::max(0, nCh(S) - 1)); st.cyl = cyl; st.dur = 0; st.grains = 0;
    apply(S, st);
    if (kind == Cap) S.events.push_back({Ev::MagLoaded, S.t});   // (a click: a cap pressed on, the pan primed)
}
double ramrod(const Sim& S, int& k) {
    if (S.animRod >= 0) { k = S.animRodCh; return std::clamp(S.animRod, 0.0, 1.0); }   // (0.10.41) the move's own rod
    if (S.loading.empty()) return -1;
    const auto& st = S.loading.front();
    k = st.chamber;
    if (st.cyl >= 0) return -1;   // (a cylinder's chambers: the loading lever, no ramrod)
    double u = std::clamp(S.loadT / std::max(0.01, st.dur), 0.0, 1.0);
    if (st.kind == Ram) return u < 0.6 ? u / 0.6 : 1 - (u - 0.6) / 0.4;                // down to the powder, then out
    if (st.kind == PullBall) return u < 0.3 ? u / 0.3 : u < 0.7 ? 1 : 1 - (u - 0.7) / 0.3;
    if (st.kind == Ball || st.kind == Paper) return u > 0.75 ? (u - 0.75) / 0.25 * 0.06 : -1;   // the short starter pushes it in
    return -1;
}
void loadNow(Sim& S) {
    S.loading.clear(); S.loadT = 0;
    int was = S.cur;
    for (int k = 0; k < nCh(S); k++) {
        useChamber(S, k);
        if (isMuzzle(S, k)) {
            const BodyDef* b = barrelOf(S, k);
            if (b && S.charge[k].grains <= 0) { S.charge[k] = {grains(b->barrel, boreLength(*b)), 0, 1, true}; S.chambered = true; S.spent = false; }
        }
        if (needsCap(S, k) && S.chambered) S.capped[capIndex(S, k)] = 1;
    }
    if (frontCylinder(S.design) && hasCylinder(S) && cylinderFit(S.design).goes) {   // (0.10.34) every chamber loaded and capped
        useChamber(S, 0);
        for (size_t j = 0; j < S.cyl.size(); j++) { S.cyl[j] = 1; if (nCh(S) + j < S.capped.size()) S.capped[nCh(S) + j] = 1; }
        S.chambered = true; S.spent = false; S.gripped = false;
    }
    useChamber(S, was);
    if (S.handCocked) S.cocked = true;
}
bool cock(Sim& S) {
    if (!S.handCocked) return false;
    S.cocked = true;
    return true;
}
std::string state(const Sim& S, int k) {
    if (k == 0 && frontCylinder(S.design) && hasCylinder(S)) {   // (0.10.34) cap and ball
        int n = (int)S.cyl.size(), caps = 0;
        for (int j = 0; j < n; j++) if (nCh(S) + j < (int)S.capped.size() && S.capped[nCh(S) + j]) caps++;
        char b[120]; std::snprintf(b, sizeof b, "%d of %d chambers loaded, %d capped", cylinderLive(S), n, caps);
        return b;
    }
    if (!isMuzzle(S, k)) return "";
    const Sim::Charge& c = S.charge[k];
    std::string s;
    char b[96];
    if (c.grains <= 0 && c.over <= 0 && c.balls == 0) s = "Empty";
    else {
        if (c.grains > 0) { std::snprintf(b, sizeof b, "%.0f gr of powder", c.grains); s = b; }
        else if (c.balls > 0) s = "No powder under the ball";
        if (c.balls > 0) { std::snprintf(b, sizeof b, ", %d ball%s %s", c.balls, c.balls > 1 ? "s" : "", c.rammed ? "rammed home" : "not rammed"); s += b; }
        else if (c.grains > 0) s += ", no ball";
        if (c.over > 0) { std::snprintf(b, sizeof b, ", %.0f gr on top", c.over); s += b; }
    }
    if (needsCap(S, k)) s += S.capped[capIndex(S, k)] ? ", capped" : ", no cap";
    return s;
}
bool lastShot(const Sim& S, int k, double& v, double& m, int& n) {
    if (!isMuzzle(S, k) || k >= (int)S.fired.size()) return false;
    v = S.fired[k].v; m = S.fired[k].mass; n = S.fired[k].balls;
    return true;
}

}  // namespace muzzle
