// PolyGun - moves: the hands' animations, made by the game for each gun (see moves.hpp).
#include "moves.hpp"
#include "solver.hpp"
#include "reliability.hpp"
#include "muzzle.hpp"

#include <algorithm>
#include <cmath>
#include <cstdarg>
#include <cstdio>

namespace moves {

namespace {
const double PI = 3.14159265358979, DEG = PI / 180;

std::string fmt(const char* f, ...) {
    char buf[400];
    va_list ap; va_start(ap, f); std::vsnprintf(buf, sizeof buf, f, ap); va_end(ap);
    return buf;
}

const KindInfo KINDS[KIND_COUNT] = {
    {"rack", "Pull back and let go", "Take hold near its back end, pull it back as far as it goes and let it go: its own spring sends it home (a slide, a charging handle)."},
    {"pull", "Pull back, push home", "Take hold, draw it back as far as it goes and push it home again by hand."},
    {"bolt", "Bolt handle", "Lift the handle, draw the bolt back, push it home and turn the handle down."},
    {"swing", "Swing it open", "Swing the part open about its pin, and shut again."},
    {"mag", "Change the magazine", "The magazine out, a fresh one from the pouch, lined up under the well and pushed home."},
    {"clip", "Stripper clip", "Open the action, set a clip over the magazine, push the rounds down off it, flick the clip away, close the action."},
    {"load", "Load by hand", "Open the action, push rounds in one at a time, and close it."},
    {"inspect", "Look it over", "Bring the gun in and turn it to look at one side, then the other."},
    {"press", "Press it", "Reach the control and push it the way it works."},
};

V2 add(V2 a, V2 b) { return {a.x + b.x, a.y + b.y}; }
V2 sub(V2 a, V2 b) { return {a.x - b.x, a.y - b.y}; }
V2 mul(V2 a, double k) { return {a.x * k, a.y * k}; }
double dot(V2 a, V2 b) { return a.x * b.x + a.y * b.y; }
double len(V2 a) { return std::hypot(a.x, a.y); }
V2 unit(V2 a, V2 fb = {1, 0}) { double l = len(a); return l > 1e-9 ? mul(a, 1 / l) : fb; }

bool solidAt(const Design& d, double x, double y, bool mags = false) {
    for (auto& b : d.bodies) if ((mags || !b.magazine) && b.pts.size() >= 3 && sim::inPoly(x, y, b.pts)) return true;
    return false;
}
double area(const std::vector<V2>& P) {
    double a = 0;
    for (size_t i = 0; i < P.size(); i++) { const V2 &p = P[i], &q = P[(i + 1) % P.size()]; a += p.x * q.y - q.x * p.y; }
    return std::fabs(a) / 2;
}
// the gun's top over x (smallest y of the parts that aren't magazines, within 25 mm of x), or `fb`
double gunTopAt(const Design& d, double x, double fb) {
    double top = fb;
    for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) if (std::fabs(p.x - x) < 25) top = std::min(top, p.y);
    return top;
}

// ---------------------------------------------------------------- the gun as solid slabs, for fitting fingers round a part
struct Slab { const BodyDef* b; double x0, y0, x1, y1, z0, z1; };
std::vector<Slab> slabsOf(const Design& d) {
    std::vector<Slab> S;
    for (auto& b : d.bodies) {
        if (b.pts.size() < 3) continue;
        Slab k{&b, 1e9, 1e9, -1e9, -1e9, b.z - b.thick / 2, b.z + b.thick / 2};
        for (auto& p : b.pts) { k.x0 = std::min(k.x0, p.x); k.x1 = std::max(k.x1, p.x); k.y0 = std::min(k.y0, p.y); k.y1 = std::max(k.y1, p.y); }
        S.push_back(k);
    }
    return S;
}
double segDist(double px, double py, V2 a, V2 b) {
    double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
    double t = l2 > 0 ? std::clamp(((px - a.x) * dx + (py - a.y) * dy) / l2, 0.0, 1.0) : 0;
    return std::hypot(a.x + dx * t - px, a.y + dy * t - py);
}
bool inSlabs(const std::vector<Slab>& S, HV p, double r) {
    for (auto& k : S) {
        if (p.x < k.x0 - r || p.x > k.x1 + r || p.y < k.y0 - r || p.y > k.y1 + r || p.z < k.z0 - r || p.z > k.z1 + r) continue;
        if (sim::inPoly(p.x, p.y, k.b->pts)) return true;
        const auto& P = k.b->pts;
        for (size_t i = 0; i < P.size(); i++) if (segDist(p.x, p.y, P[i], P[(i + 1) % P.size()]) < r) return true;
    }
    return false;
}
const char* whichOf(int side) { return side > 0 ? "firing" : "support"; }
int touching(const std::vector<Slab>& S, const Design& d, const HandHold& h, int side, int digit) {
    HandFrame f = handFrame(d, h, side);
    if (!f.on) return 0;
    int n = 0;
    for (auto& b : handBones(h.digits)) {
        if (b.digit != digit) continue;
        double r = std::min(b.radius, 10.0) * 0.7;
        for (double t : {0.35, 0.7, 1.0}) {
            HV p{b.a.x + (b.b.x - b.a.x) * t, b.a.y + (b.b.y - b.a.y) * t, b.a.z + (b.b.z - b.a.z) * t};
            if (inSlabs(S, handToGun(f, p), r)) n++;
        }
    }
    return n;
}
// fingers closed round the part until each touches it, no further (a hand that takes hold)
void closeFingers(const std::vector<Slab>& S, const Design& d, HandHold& h, int side) {
    if (!h.on) return;
    if (h.cradle) { cradleDigits(d, h, side, h.digits); h.digitsSet = true; return; }
    digitsOf(h, whichOf(side), h.digits, &d); h.digitsSet = true;
    static const double FULL[3] = {80, 95, 65}, THUMB[3] = {30, 40, 35};
    for (int dg = 0; dg < DIGIT_COUNT; dg++) {
        DigitPose base = h.digits[dg];
        const double* F = dg == DIGIT_THUMB ? THUMB : FULL;
        double best = 0;
        int straight = -1;
        for (double t = 0; t <= 1.0001; t += 0.1) {
            DigitPose p = base;
            for (int s = 0; s < 3; s++) p.bend[s] = F[s] * t;
            clampDigit(dg, p);
            h.digits[dg] = p;
            int n = touching(S, d, h, side, dg);
            if (straight < 0) straight = n;
            if (n > 0) break;
            best = t;
        }
        if (straight > 0) {   // (0.10.38) already against it held straight: the curl that's least inside it (it stayed flat)
            int fewest = straight;
            for (double t = 0.1; t <= 1.0001; t += 0.1) {
                DigitPose p = base;
                for (int s = 0; s < 3; s++) p.bend[s] = F[s] * t;
                clampDigit(dg, p);
                h.digits[dg] = p;
                int n = touching(S, d, h, side, dg);
                if (n < fewest) { fewest = n; best = t; }
            }
        }
        DigitPose p = base;
        for (int s = 0; s < 3; s++) p.bend[s] = F[s] * best;
        clampDigit(dg, p);
        h.digits[dg] = p;
    }
}
// a loose fist round something the drawing doesn't have as a part (a bolt's handle knob is drawn from settings): the
// fingers curled most of the way, the thumb over them
void fistFingers(const Design& d, HandHold& h, int side, double k) {
    if (!h.on) return;
    digitsOf(h, whichOf(side), h.digits, &d); h.digitsSet = true;
    static const double FULL[3] = {80, 95, 65}, THUMB[3] = {30, 40, 35};
    for (int dg = 0; dg < DIGIT_COUNT; dg++) {
        const double* F = dg == DIGIT_THUMB ? THUMB : FULL;
        for (int s = 0; s < 3; s++) h.digits[dg].bend[s] = F[s] * k;
        clampDigit(dg, h.digits[dg]);
    }
}
void openFingers(const Design& d, HandHold& h, int side, double k) {
    if (!h.digitsSet) { digitsOf(h, whichOf(side), h.digits, &d); h.digitsSet = true; }
    for (int dg = 0; dg < DIGIT_COUNT; dg++) { for (int s = 0; s < 3; s++) h.digits[dg].bend[s] *= k; clampDigit(dg, h.digits[dg]); }
}
}  // namespace

const KindInfo& kindInfo(int k) { return KINDS[std::clamp(k, 0, KIND_COUNT - 1)]; }
int kindFromKey(const std::string& key) {
    for (int k = 0; k < KIND_COUNT; k++) if (key == KINDS[k].key) return k;
    return -1;
}

// ---------------------------------------------------------------- where things are, in the aiming hold's world
namespace {
struct BodyFrame { HV o, f, u, r; };
BodyFrame bodyFrame(const Design& d) {
    BodyHold h = holdOf(d, HOLD_AIM);
    double y = h.yaw * DEG;
    return {{h.eye.x, -h.eye.y, h.eyeZ}, {std::cos(y), 0, std::sin(y)}, {0, 1, 0}, {-std::sin(y), 0, std::cos(y)}};
}
}  // namespace
HV gunToWorld(V2 p, double z) { return {p.x, -p.y, z}; }
HV bodyToWorld(const Design& d, const double p[3]) {
    BodyFrame F = bodyFrame(d);
    return {F.o.x + F.f.x * p[0] + F.u.x * p[1] + F.r.x * p[2], F.o.y + F.f.y * p[0] + F.u.y * p[1] + F.r.y * p[2],
            F.o.z + F.f.z * p[0] + F.u.z * p[1] + F.r.z * p[2]};
}
void worldToBody(const Design& d, HV w, double p[3]) {
    BodyFrame F = bodyFrame(d);
    HV v{w.x - F.o.x, w.y - F.o.y, w.z - F.o.z};
    p[0] = v.x * F.f.x + v.y * F.f.y + v.z * F.f.z;
    p[1] = v.x * F.u.x + v.y * F.u.y + v.z * F.u.z;
    p[2] = v.x * F.r.x + v.y * F.r.y + v.z * F.r.z;
}
HV wristWorld(const Design& d, const HandHold& h, int side) {
    if (h.on) {
        HandFrame f = handFrame(d, h, side);
        if (f.on) { HV p = handToGun(f, handWrist()); return {p.x, -p.y, p.z}; }
    }
    if (h.free) return bodyToWorld(d, h.pos);
    if (double rest[3]; pistolRestSpot(d, side, rest)) return bodyToWorld(d, rest);   // (on the hip, at the chest)
    double hang[3] = {-110, -770, side > 0 ? 175.0 : -239.0};   // (hanging at the side, below the shoulder)
    return bodyToWorld(d, hang);
}

// ---------------------------------------------------------------- reading the gun
Gun read(sim::Sim& S) {
    Gun g;
    const Design& d = S.design;
    g.ok = true;
    const BreechDef& br = d.breech;
    g.holdOpen = br.holdOpen;
    g.muzzleLoaded = muzzle::anyMuzzle(S);
    g.cylinder = sim::hasCylinder(S);
    if (br.hasFace) { double zc, half; gunSpan(d, br.face, br.chamber, zc, half); g.gunMid = zc; }
    // the action
    sim::ActionInfo I = sim::actionOf(S);
    if (I.ok && I.B && I.B->d) {
        g.action = true;
        g.dir = unit(I.dir);
        g.stroke = I.stroke * 1000;
        // (a bolt turned by a cam as it moves, a self-loader's rotating bolt, is racked like a slide: the cam turns it;
        // only one turned by the hand is lifted by its handle)
        g.turns = I.rolling && !I.camTurned; g.turnDeg = I.rollDeg;
        g.hinged = I.hinged; g.hinge = mul(I.hinge, 1000); g.swingSign = I.sign;
        g.sprung = I.sprung;
        g.handlePart = I.handle != nullptr;
        // the parts of the assembly (the root and what's welded to it)
        std::vector<const BodyDef*> parts;
        for (auto& b : S.bodies) {
            if (b.gone || b.slice || !b.d || !b.tmpl.empty() || b.isRound || b.isMag) continue;
            if (&b == I.B || b.root == I.B) parts.push_back(b.d);
        }
        if (parts.empty()) parts.push_back(I.B->d);
        V2 up{g.dir.y, -g.dir.x};   // across the bore, toward the gun's top (design y runs down)
        if (I.handle) { g.part = I.handle->id; g.grab = I.handle->ctrlPt; }
        else if (g.hinged) {
            const BodyDef* big = parts.front();
            for (auto* p : parts) if (area(p->pts) > area(big->pts)) big = p;
            g.part = big->id; g.grab = centroidOf(*big);
        } else if (g.turns) {   // the bolt's handle: its knob, out at the side and tipped down by its rest
            const BodyDef* bolt = nullptr;
            for (auto* p : parts) if (p->rollOn && p->handle > 0) { bolt = p; break; }
            if (!bolt) for (auto* p : parts) if (p->handle > 0) { bolt = p; break; }
            if (!bolt) bolt = I.B->d;
            g.part = bolt->id;
            V2 c = centroidOf(*bolt);
            double s0 = 1e18, s1 = -1e18;
            for (auto& p : bolt->pts) { s0 = std::min(s0, dot(p, g.dir)); s1 = std::max(s1, dot(p, g.dir)); }
            double s = s0 + (s1 - s0) * std::clamp(bolt->handleAt, 0.0, 1.0);
            V2 at = add(c, mul(g.dir, s - dot(c, g.dir)));
            double out = bolt->handle + bolt->thick / 2, rest = bolt->handleRest * DEG;
            at = add(at, mul(up, -out * std::sin(rest)));   // (tipped down)
            g.grab = at;
            double zc, half;
            gunSpan(d, at, bolt->id, zc, half);
            g.knobOut = std::max(0.0, bolt->z + out * std::cos(rest) - (zc + half) - 4);
        } else {   // a slide, a bolt pulled straight back: the biggest part of it, near its back end, toward its top
            const BodyDef* big = parts.front();
            for (auto* p : parts) if (area(p->pts) > area(big->pts)) big = p;
            g.part = big->id;
            g.slide = !big->rollOn;
            double s0 = 1e18, s1 = -1e18;
            for (auto& p : big->pts) { s0 = std::min(s0, dot(p, g.dir)); s1 = std::max(s1, dot(p, g.dir)); }
            double L = s1 - s0, s = s0 + std::min(L * 0.5, std::max(12.0, L * 0.22));
            V2 c = centroidOf(*big);
            V2 base = add(c, mul(g.dir, s - dot(c, g.dir)));
            double hi = -1e18, lo = 1e18;
            for (double h = -150; h <= 150; h += 0.5) {
                V2 p = add(base, mul(up, h));
                if (sim::inPoly(p.x, p.y, big->pts)) { hi = std::max(hi, h); lo = std::min(lo, h); }
            }
            g.grab = hi >= lo ? add(base, mul(up, hi - 0.35 * (hi - lo))) : c;
        }
        // which hand: a turning bolt's handle is on the firing hand's side; the other hand works the rest (a pistol held
        // in one hand too: the free hand comes up from your side to rack it, as a person does)
        g.worker = g.turns ? 0 : 1;
        // a support hand that already holds that part where it's posed (a pump's fore-end) works it from there
        const HandHold& sh = d.pose.support;
        if (g.worker == 1 && sh.on) {
            for (auto* p : parts) if (p->id == sh.part) { g.workerHolds = true; g.part = p->id; g.grab = sh.at; break; }
        }
    }
    // feeding
    const BodyDef* mag = nullptr;
    const JointDef* well = nullptr;
    for (auto& j : d.joints) if (j.type == "magwell" && d.bodyIndex(j.a) >= 0) { well = &j; mag = &d.bodies[d.bodyIndex(j.a)]; break; }
    if (!mag) for (auto& b : d.bodies) if (b.magazine && b.magFixed) { mag = &b; break; }
    if (mag) {
        g.mag = mag->id;
        g.well = well != nullptr && !mag->magFixed;
        g.builtIn = mag->magFixed;
        g.cap = std::max(1, mag->magCap);
        g.clip = mag->clip == "stripper";
        g.clipSize = std::max(1, mag->clipSize);
        V2 c = centroidOf(*mag), mid, fwd;
        bool top = magMouth(d, *mag, mid, fwd);
        V2 out{0, 1};
        if (well && well->path.size() >= 2 && len(sub(well->path.back(), well->path.front())) > 1) out = unit(sub(well->path.back(), well->path.front()));
        else if (top && len(sub(c, mid)) > 1) out = unit(sub(c, mid));
        g.magOut = out;
        double far = -1e18;
        for (auto& p : mag->pts) far = std::max(far, dot(p, out));
        V2 sum{0, 0}; int n = 0;
        for (auto& p : mag->pts) if (dot(p, out) > far - 2) { sum = add(sum, p); n++; }
        g.magBase = n ? mul(sum, 1.0 / n) : c;
        if (!top) {   // (no top round worked out: the outline's end the other way)
            double near = 1e18;
            for (auto& p : mag->pts) near = std::min(near, dot(p, out));
            V2 s2{0, 0}; int m = 0;
            for (auto& p : mag->pts) if (dot(p, out) < near + 2) { s2 = add(s2, p); m++; }
            mid = m ? mul(s2, 1.0 / m) : c;
        }
        g.magTop = mid;
        g.clipAt = {mid.x, gunTopAt(d, mid.x, mid.y) - 30};
    }
    // where rounds go in by hand: the built-in magazine's point nearest the breech face, else the open chamber
    if (br.hasFace) {
        const BodyDef* bm = nullptr;
        for (auto& b : d.bodies) if (b.magazine && b.magFixed) { bm = &b; break; }
        if (bm) {
            double best = 1e18;
            for (auto& p : outlineOf(*bm)) { double dd = len(sub(p, br.face)); if (dd < best) { best = dd; g.port = p; } }
            g.portPart = bm->id;
        } else {
            V2 u = br.hasMuzzle ? unit(sub(br.muzzle, br.face)) : V2{1, 0};
            g.port = add(br.face, mul(u, std::max(8.0, br.roundLen * 0.5) * 0.2));
            g.portPart = d.bodyIndex(br.chamber) >= 0 ? br.chamber : (d.bodies.empty() ? "" : d.bodies.front().id);
        }
    }
    return g;
}
Gun read(const Design& d) {
    auto S = sim::build(d);
    if (!S) return {};
    sim::run(*S, 0.05);
    return read(*S);
}

// ---------------------------------------------------------------- which moves suit a slot
namespace {
int actionKind(const Gun& g) {
    if (!g.action) return -1;
    if (g.hinged) return SWING;
    if (g.turns) return BOLT;
    return g.sprung ? RACK : PULL;
}
bool isControl(const std::string& slot) { return slot.rfind("control:", 0) == 0; }
}  // namespace
std::vector<int> fits(const Design& d, const Gun& g, const std::string& slot) {
    std::vector<int> v;
    int ak = actionKind(g);
    if (slot == "work_action" || slot == "clear_jam") {
        if (ak >= 0) v.push_back(ak);
        if (ak == RACK) v.push_back(PULL);
        if (ak == PULL) v.push_back(RACK);
    } else if (slot == "reload" || slot == "reload_empty") {
        if (g.muzzleLoaded || g.cylinder) return v;   // (loaded their own way: the powder-and-ball steps, the cylinder)
        // (a magazine marked for stripper clips is filled from them in the gun, as it was meant to be; changing it is the
        // other way)
        if (g.well) { if (g.clip && ak >= 0) v.push_back(CLIP); v.push_back(MAG); }
        else if (ak >= 0) {
            if (g.clip && !g.mag.empty()) v.push_back(CLIP);
            v.push_back(LOAD);
        }
    } else if (slot == "inspect") v.push_back(INSPECT);
    else if (isControl(slot)) { if (d.bodyIndex(slot.substr(8)) >= 0) v.push_back(PRESS); }
    return v;
}
int chosen(const Design& d, const Gun& g, const std::string& slot) {
    std::vector<int> v = fits(d, g, slot);
    if (v.empty()) return -1;
    auto it = d.moves.find(slot);
    if (it != d.moves.end() && !it->second.kind.empty()) {
        int k = kindFromKey(it->second.kind);
        if (std::find(v.begin(), v.end(), k) != v.end()) return k;
    }
    return v.front();
}

// ---------------------------------------------------------------- spots and settings
namespace {
const MoveTweak* tweakOf(const Design& d, const std::string& slot) {
    auto it = d.moves.find(slot);
    return it == d.moves.end() ? nullptr : &it->second;
}
struct Plan {
    int kind = -1;
    std::vector<Spot> spots;
    std::vector<Setting> sets;
    const Spot* spot(const std::string& k) const { for (auto& s : spots) if (s.key == k) return &s; return nullptr; }
    double set(const std::string& k, double fb = 0) const { for (auto& s : sets) if (s.key == k) return s.value; return fb; }
};
int supportSide(const Design&) { return -1; }   // (the other hand is always there, held on the gun or not)
Plan plan(const Design& d, const Gun& g, const std::string& slot) {
    Plan P;
    P.kind = chosen(d, g, slot);
    if (P.kind < 0) return P;
    const MoveTweak* tw = tweakOf(d, slot);
    auto spot = [&](const char* key, const char* name, const char* tip, bool onGun, const std::string& part, HV guess) {
        Spot s; s.key = key; s.name = name; s.tip = tip; s.onGun = onGun; s.part = part; s.guess = guess; s.at = guess;
        if (tw) { auto f = tw->spots.find(key); if (f != tw->spots.end()) { s.at.x += f->second[0]; s.at.y += f->second[1]; s.at.z += f->second[2]; } }
        P.spots.push_back(s);
    };
    auto set = [&](const char* key, const char* name, const char* unit, double def, double lo, double hi, const char* tip, bool toggle = false) {
        Setting s; s.key = key; s.name = name; s.unit = unit; s.def = def; s.lo = lo; s.hi = hi; s.tip = tip; s.toggle = toggle; s.value = def;
        if (tw) { auto f = tw->set.find(key); if (f != tw->set.end()) s.value = toggle ? (f->second > 0.5 ? 1 : 0) : std::clamp(f->second, lo, hi); }
        P.sets.push_back(s);
    };
    int hs = supportSide(d);
    auto actionSpots = [&](int k) {
        const char* name = k == BOLT ? "Takes the bolt handle" : g.workerHolds ? "Works it from" : g.slide && k != SWING ? "Takes the slide" : "Takes hold";
        spot("grab", name, "Where the hand takes hold of the part that works the action.", true, g.part, {g.grab.x, g.grab.y, g.knobOut});
    };
    auto actionSets = [&](int k) {
        if (k == RACK || k == PULL || k == BOLT) set("back", "Pulls past its travel", "mm", 3, 0, 25, "How far past the part's full travel the hand pulls (it stops at the end anyway).");
        if (k == BOLT) set("turn", "Lifts the handle", "degrees", g.turnDeg, 0, std::max(30.0, g.turnDeg + 20), "How far the handle is lifted before the bolt is drawn back (less than the bolt's throw and it stays locked).");
        if (k == PULL || k == RACK) set("pause", "Holds it open", "s", k == RACK ? 0.1 : 0.08, 0, 1.5, k == RACK ? "How long it's held back before it's let go." : "How long it's held open before it's pushed home.");
        if (k == SWING) { set("open", "Swings open", "degrees", 80, 10, 150, "How far it's swung open."); set("dip", "Muzzle down", "degrees", 25, 0, 70, "How far the muzzle is tipped down while it's open."); }
        if (k != SWING && !g.workerHolds) set("lift", "Comes in off the side", "mm", k == BOLT ? 18 : 30, 0, 90, "How far off the gun's side the hand comes in and leaves, so it clears the gun.");
    };
    switch (P.kind) {
    case RACK: case PULL: case BOLT: case SWING:
        actionSpots(P.kind);
        actionSets(P.kind);
        if (P.kind == RACK || P.kind == PULL) {
            set("tip", "Tips the gun", "degrees", P.kind == RACK && g.slide ? -15 : 0, -60, 60, "Rolls the gun toward the working hand while it works the action (+ the top to the right).");
            set("in", "Brings the gun in", "mm", P.kind == RACK && g.slide ? 40 : 0, 0, 200, "Brings the gun in toward you while the action is worked.");
        }
        if (slot == "clear_jam") {
            set("times", "Works it", "times", 2, 1, 4, "How many times the action is worked to clear what's stuck.");
            if (g.well) set("tap", "Taps the magazine first", "", 1, 0, 1, "Slaps the magazine's base first, to seat it.", true);
        }
        break;
    case MAG:
        spot("base", "Takes the magazine", "Where the hand takes the magazine to pull it out (and holds the fresh one).", true, g.mag,
             {g.magBase.x - g.magOut.x * 14, g.magBase.y - g.magOut.y * 14, 0});
        spot("pouch", "The pouch", "Where the fresh magazine comes from (in front of you, mm: forward, up, right).", false, "", {80, -560, hs * 170.0});
        spot("lineup", "Lines it up", "Where the fresh magazine is held under the well before it's pushed in.", true, g.mag,
             {g.magBase.x - g.magOut.x * 14 + g.magOut.x * 45, g.magBase.y - g.magOut.y * 14 + g.magOut.y * 45, 15});
        set("tip", "Tips the gun", "degrees", 20, -60, 60, "Rolls the gun so the well faces the hand (+ the top to the right).");
        set("in", "Brings the gun in", "mm", 40, 0, 200, "Brings the gun in toward you for the change.");
        set("tap", "Taps it home", "", 1, 0, 1, "Slaps the fresh magazine's base once it's in.", true);
        if (slot == "reload_empty") {
            if (g.holdOpen) set("release", "Drops the slide with the catch", "", 1, 0, 1, "Empty, the catch holds the action open: on, the catch is pressed to let it go home; off, the action is worked instead.", true);
            if (g.action) { actionSpots(actionKind(g)); actionSets(actionKind(g)); }
        }
        break;
    case CLIP: case LOAD: {
        int ak = actionKind(g);
        actionSpots(ak);
        actionSets(ak);
        spot("pouch", P.kind == CLIP ? "The clip pouch" : "The rounds' pouch", "Where the clip or rounds come from (in front of you, mm: forward, up, right).", false, "", {80, -560, hs * 170.0});
        if (P.kind == CLIP) {
            spot("clip", "Sets the clip", "Where the clip is set over the magazine.", true, g.mag, {g.clipAt.x, g.clipAt.y, 0});
            set("push", "Pushes the rounds down", "mm", 14, 0, 60, "How far the thumb pushes down on the clip's rounds.");
        } else {
            spot("port", "Pushes rounds in", "Where each round is pushed in.", true, g.portPart, {g.port.x, g.port.y - 18, 0});
            set("trips", "Rounds a reload", "rounds", std::min(g.cap, 5), 1, std::max(1, std::min(g.cap, 12)), "How many rounds are pushed in one by one.");
            if (g.cap > 1) set("fill", "Fills the rest on the last", "", 1, 0, 1, "The last trip tops the magazine up.", true);
        }
        set("tip", "Tips the gun", "degrees", -10, -60, 60, "Rolls the gun while it's loaded (+ the top to the right).");
        break;
    }
    case INSPECT:
        set("in", "Brings it in", "mm", 80, 0, 250, "How near the gun is brought to look at it.");
        set("turn", "Turns it", "degrees", 40, 0, 90, "How far the gun is turned to see each side.");
        set("roll", "Rolls it over", "degrees", 45, 0, 120, "How far it's rolled over to see the other side.");
        set("look", "Looks at each side", "s", 0.7, 0.2, 2.5, "How long each side is looked at.");
        if (g.action && !g.turns && !g.hinged) {
            actionSpots(PULL);
            set("check", "Checks the chamber", "", g.slide ? 1 : 0, 0, 1, "Pulls the action back a little to look into the chamber.", true);
        }
        break;
    case PRESS: {
        int i = d.bodyIndex(slot.substr(8));
        const BodyDef& c = d.bodies[i];
        spot("press", "Presses here", "Where the finger or thumb pushes the control.", true, c.id, {c.ctrlPt.x, c.ctrlPt.y, 0});
        set("hand", "Its key plays this", "", 0, 0, 1, "On: its key plays this move (a hand reaches and presses it). Off: the key pushes it straight away.", true);
        set("push", "Pushes it", "mm", 5, 1, 40, "How far it's pushed along the way it works.");
        set("hold", "Holds it", "s", 0.15, 0, 2, "How long it's held there.");
        break;
    }
    }
    set("speed", "Speed", "x", 1, 0.4, 2.5, "Faster or slower than a steady person.");
    return P;
}
}  // namespace
std::vector<Spot> spots(const Design& d, const Gun& g, const std::string& slot) { return plan(d, g, slot).spots; }
std::vector<Setting> settings(const Design& d, const Gun& g, const std::string& slot) { return plan(d, g, slot).sets; }
double setting(const Design& d, const Gun& g, const std::string& slot, const std::string& key) { return plan(d, g, slot).set(key); }

// ---------------------------------------------------------------- the keys
namespace {
struct Maker {
    const Design& d;
    const Gun& g;
    const Plan& P;
    std::vector<Slab> slabs;
    Animation a;
    AnimKey cur;
    double t = 0, speed = 1;
    int hs = -1;   // the support hand's side
    Maker(const Design& d_, const Gun& g_, const Plan& p) : d(d_), g(g_), P(p), slabs(slabsOf(d_)) {
        cur.firing = d.pose.firing; cur.support = d.pose.support;
        speed = std::max(0.2, P.set("speed", 1));
        hs = supportSide(d);
    }
    static int sideOf(int k) { return k == 0 ? 1 : -1; }
    HandHold& hand(int k) { return k == 0 ? cur.firing : cur.support; }
    bool& grip(int k) { return k == 0 ? cur.gripF : cur.gripS; }
    const HandHold& hold(int k) const { return k == 0 ? d.pose.firing : d.pose.support; }
    // a key `dt` seconds (at a steady pace; the speed setting divides it) after the last
    void key(double dt, const char* ev = nullptr) {
        t += std::max(0.02, dt) / speed;
        AnimKey k = cur; k.t = t; if (ev) k.event = ev;
        a.keys.push_back(k);
    }
    // the time a hand takes to get from where it is to `h`: about a metre a second, a quick start and a settle at the end
    double travel(int k, const HandHold& h) {
        HV p = wristWorld(d, hand(k), sideOf(k)), q = wristWorld(d, h, sideOf(k));
        double dist = std::sqrt((p.x - q.x) * (p.x - q.x) + (p.y - q.y) * (p.y - q.y) + (p.z - q.z) * (p.z - q.z));
        return std::clamp(0.08 + dist / 1400, 0.12, 0.6);   // (a long reach, up from your side, is quicker per mm)
    }
    void moveTo(int k, const HandHold& h, double extra = 0, const char* ev = nullptr) {
        double dt = travel(k, h) + extra;
        hand(k) = h;
        key(dt, ev);
    }
    HandHold onGun(int k, const std::string& part, V2 at, double angle, double dz) {
        HandHold h = hold(k);
        h.on = true; h.free = false; h.part = part; h.at = at; h.angle = angle; h.under = false; h.cradle = false;
        h.dz = dz; h.twist = 0; h.elbow = 0; h.digitsSet = false;
        return h;
    }
    HandHold offGun(int k, const HV& pos) {
        HandHold h = hold(k);
        h.on = false; h.free = true; h.pos[0] = pos.x; h.pos[1] = pos.y; h.pos[2] = pos.z; h.digitsSet = false; h.dz = 0;
        return h;
    }
    void fitted(int k, HandHold& h) { closeFingers(slabs, d, h, sideOf(k)); }
    void opened(int k, HandHold& h, double kk = 0.3) { openFingers(d, h, sideOf(k), kk); }
    // the hand off its own hold (lifted off the gun's side, fingers opening), if it's on the gun
    void leaveHold(int k) {
        const HandHold& H = hold(k);
        if (!H.on || !hand(k).on || hand(k).part != H.part || std::hypot(hand(k).at.x - H.at.x, hand(k).at.y - H.at.y) > 1) return;
        HandHold h = H; h.dz += 22; opened(k, h, 0.5);
        grip(k) = false; cur.turn = -1;
        hand(k) = h;
        key(0.12);
    }
    // ...and back onto it at the end (lifted; the animation's end sets it down)
    void backToHold(int k) {
        const HandHold& H = hold(k);
        grip(k) = false;
        if (!H.on) return;
        if (g.workerHolds && k == g.worker) { hand(k) = H; key(0.1); return; }   // (it never left: a pump's fore-end)
        HandHold h = H; h.dz += 22; opened(k, h, 0.6);
        moveTo(k, h);
    }
    void gunMove(const double gm[6]) { for (int q = 0; q < 6; q++) cur.gun[q] = gm[q]; }
    void gunBack() { static const double z[6] = {0, 0, 0, 0, 0, 0}; gunMove(z); }
    // ---- the action, opened and closed by hand k (with the plan's "grab", "back", "turn", "lift", "open", "dip", "pause")
    V2 grabAt() const { const Spot* s = P.spot("grab"); return s ? V2{s->at.x, s->at.y} : g.grab; }
    double grabDz() const { const Spot* s = P.spot("grab"); return s ? s->at.z : g.knobOut; }
    double angleFor(int kind) const {
        if (g.workerHolds) return hold(g.worker).angle;
        if (kind == BOLT || g.handlePart || kind == SWING) return 90;
        return 0;   // (a slide: overhand, the grip line along it, fingers over its top)
    }
    V2 swingPoint(V2 p, double deg) const {
        double an = g.swingSign * deg * DEG, c = std::cos(an), s = std::sin(an);
        V2 r = sub(p, g.hinge);
        return add(g.hinge, V2{c * r.x - s * r.y, s * r.x + c * r.y});
    }
    HandHold held;   // the hand as it holds the action (fingers round it)
    void takeAction(int k, int kind) {
        double lift = P.set("lift", 25);
        if (g.workerHolds && k == g.worker) {   // already holds it: just takes a firm grip where it is
            HandHold h = hold(k); fitted(k, h);
            hand(k) = h; grip(k) = true; held = h;
            key(0.1);
            return;
        }
        leaveHold(k);
        HandHold h = onGun(k, g.part, grabAt(), angleFor(kind), grabDz());
        if (kind != BOLT && kind != SWING && g.slide && !g.handlePart) h.under = true;   // (over the top, knuckles at the top edge)
        HandHold in = h; in.dz += lift; opened(k, in, 0.25);
        grip(k) = false; cur.turn = -1;
        moveTo(k, in);
        if (kind == BOLT && !g.handlePart) fistFingers(d, h, sideOf(k), 0.75);   // (the knob is drawn from the bolt's settings)
        else fitted(k, h);
        held = h;
        hand(k) = h; grip(k) = true; if (kind == BOLT) cur.turn = 0;
        key(0.12);
    }
    double pullTime() const { return std::max(0.14, (g.stroke + P.set("back", 3)) / 1000 / 0.55); }
    // pushed home briskly: a round being fed is driven into the chamber, as a shooter slams a bolt shut (slower, a
    // straight-pull's round stalled half way in)
    double pushTime() const { return std::max(0.08, (g.stroke + P.set("back", 3)) / 1000 / 1.2); }
    // drawn open (and left held there)
    void openAction(int k, int kind, const char* atOpen = nullptr) {
        if (kind == SWING) {
            double open = P.set("open", 80), dip = P.set("dip", 25);
            for (double f : {0.5, 1.0}) {
                hand(k).at = swingPoint(grabAt(), open * f);
                cur.gun[3] = -dip * f;
                key(0.22, f >= 1 ? atOpen : nullptr);
            }
            return;
        }
        if (kind == BOLT) { cur.turn = P.set("turn", g.turnDeg); key(0.16 * std::max(0.4, cur.turn / 90)); }
        hand(k).at = sub(grabAt(), mul(g.dir, g.stroke + P.set("back", 3)));
        key(pullTime(), atOpen);
    }
    // closed again: pushed home (and turned down), or let go for its spring to close it; the hand let go after
    void closeAction(int k, int kind, bool letSpringGo) {
        if (kind == SWING) {
            double open = P.set("open", 80), dip = P.set("dip", 25);
            hand(k).at = swingPoint(grabAt(), open * 0.4); cur.gun[3] = -dip * 0.4; key(0.2);
            hand(k).at = grabAt(); cur.gun[3] = 0; key(0.2);
        } else if (letSpringGo) {
            grip(k) = false; opened(k, hand(k), 0.4);
            key(0.05);
        } else {
            hand(k).at = add(grabAt(), mul(g.dir, P.set("home", 1.5)));   // (pushed a little past home, against its stop)
            key(pushTime());
            if (kind == BOLT) { cur.turn = 0; key(0.16); }
        }
        grip(k) = false; cur.turn = -1;
        HandHold out = hand(k); out.dz += g.workerHolds && k == g.worker ? 0 : P.set("lift", 25); opened(k, out, 0.4);
        hand(k) = out;
        key(g.workerHolds && k == g.worker ? 0.06 : 0.12);
    }
    // the whole action worked, start to finish
    void workAction(int k, int kind, bool home = true) {
        takeAction(k, kind);
        openAction(k, kind);
        if (kind == PULL || kind == RACK) key(P.set("pause", 0.08));
        closeAction(k, kind, kind == RACK);
        if (home) backToHold(k);
    }
};

bool tilts(int kind) { return kind == RACK || kind == PULL || kind == MAG || kind == CLIP || kind == LOAD; }
void tipGun(Maker& M, int kind) {
    if (!tilts(kind)) return;
    double tip = M.P.set("tip", 0), in = M.P.set("in", 0);
    double gm[6] = {-in, in * 0.3, 0, 0, 0, tip};
    M.gunMove(gm);
}
}  // namespace

Animation make(const Design& d, const Gun& g, const std::string& slot) {
    Plan P = plan(d, g, slot);
    if (P.kind < 0) return {};
    Maker M(d, g, P);
    int ak = actionKind(g);
    int worker = g.worker;
    int other = worker == 0 ? 1 : 0;
    int loader = 1;   // the hand that fetches magazines, clips and rounds: the one not holding the grip
    switch (P.kind) {
    case RACK: case PULL: case BOLT: case SWING: {
        int times = slot == "clear_jam" ? (int)std::lround(P.set("times", 2)) : 1;
        if (slot == "clear_jam" && P.set("tap", 0) > 0.5 && g.well) {   // a slap on the magazine's base first
            M.leaveHold(loader);
            HandHold h = M.onGun(loader, g.mag, {g.magBase.x + g.magOut.x * 20, g.magBase.y + g.magOut.y * 20}, 0, 20);
            M.opened(loader, h, 0.2);
            M.moveTo(loader, h);
            h.at = sub(g.magBase, mul(g.magOut, 10)); h.dz = 6;
            M.hand(loader) = h; M.key(0.07);
            h.at = add(g.magBase, mul(g.magOut, 25)); h.dz = 20;
            M.hand(loader) = h; M.key(0.08);
            if (loader != worker) M.backToHold(loader);
        }
        tipGun(M, P.kind);
        for (int i = 0; i < times; i++) {
            M.takeAction(worker, P.kind);
            M.openAction(worker, P.kind);
            M.key(P.kind == SWING ? 0.3 : P.kind == BOLT ? 0.06 : P.set("pause", 0.08));
            M.closeAction(worker, P.kind, P.kind == RACK);
        }
        M.gunBack();
        M.backToHold(worker);
        break;
    }
    case MAG: {
        const Spot* base = P.spot("base");
        const Spot* pouch = P.spot("pouch");
        const Spot* line = P.spot("lineup");
        // (0.10.38) held as a pistol grip is, round the magazine's lower end: the grip line along the magazine, the palm on
        // its near side, the fingers round its front. (Across it, the palm lay flat on its side with the fingers standing up
        // straight: the owner's "rough edges".)
        double ang = std::atan2(g.magOut.y, g.magOut.x) / DEG;
        tipGun(M, MAG);
        M.leaveHold(loader);
        HandHold on = M.onGun(loader, g.mag, {base->at.x, base->at.y}, ang, base->at.z);
        HandHold in = on; in.at = add(in.at, mul(g.magOut, 20)); in.dz += 20; M.opened(loader, in, 0.25);
        M.moveTo(loader, in);
        M.fitted(loader, on);
        M.hand(loader) = on; M.key(0.12, "dropmag");                    // the magazine let go: it drops out
        HandHold out = on; out.at = add(out.at, mul(g.magOut, 60)); M.opened(loader, out, 0.5);
        M.hand(loader) = out; M.key(0.1);                                // the hand follows it down a little
        HandHold fetch = M.offGun(loader, pouch->at);                    // to the pouch: a fresh one, held as it'll go in
        for (int dg = 0; dg < DIGIT_COUNT; dg++) fetch.digits[dg] = on.digits[dg];
        fetch.digitsSet = true;
        M.moveTo(loader, fetch);
        M.key(0.1);
        HandHold lined = on; lined.at = {line->at.x, line->at.y}; lined.dz = line->at.z;
        M.moveTo(loader, lined, 0.05);                                   // lined up under the well
        M.hand(loader) = on; M.key(std::clamp(0.06 + std::hypot(line->at.x - base->at.x, line->at.y - base->at.y) / 600, 0.1, 0.3), "freshmag");   // pushed home
        if (P.set("tap", 1) > 0.5) {
            HandHold down = on; down.at = add(down.at, mul(g.magOut, 22)); down.dz += 6; M.opened(loader, down, 0.5);
            M.hand(loader) = down; M.key(0.08);
            M.hand(loader) = on; M.key(0.06);
        }
        HandHold away = on; away.dz += 25; M.opened(loader, away, 0.4);
        M.hand(loader) = away; M.key(0.1);
        if (slot == "reload_empty" && g.action) {
            if (g.holdOpen && P.set("release", 1) > 0.5) { M.key(0.12, "release"); M.gunBack(); M.key(0.1); M.backToHold(loader); }
            else {
                if (worker != loader) M.backToHold(loader);
                M.workAction(worker, ak, false);
                M.gunBack();
                M.backToHold(worker);
                if (worker == loader) break;
            }
        } else { M.gunBack(); M.backToHold(loader); }
        break;
    }
    case CLIP: case LOAD: {
        const Spot* pouch = P.spot("pouch");
        tipGun(M, P.kind);
        bool same = worker == loader;
        bool lock = same && g.holdOpen && ak != SWING;
        M.takeAction(worker, ak);
        M.openAction(worker, ak, lock ? "lockback" : nullptr);
        if (same) {   // the same hand goes for the rounds: it lets go (a bolt stays open; a catch holds a slide)
            M.grip(worker) = false; M.cur.turn = -1;
            HandHold off = M.hand(worker); off.dz += 20; M.opened(worker, off, 0.4);
            M.hand(worker) = off; M.key(0.08);
        }
        HandHold heldOpen = M.hand(worker);
        bool heldGrip = M.grip(worker); double heldTurn = M.cur.turn;
        V2 up{g.dir.y, -g.dir.x};
        if (P.kind == CLIP) {
            const Spot* cs = P.spot("clip");
            HandHold over = M.onGun(loader, g.mag, {cs->at.x, cs->at.y}, 0, cs->at.z);
            M.opened(loader, over, 0.3);
            HandHold above = over; above.at = add(above.at, mul(up, 30));
            HandHold pressed = over; pressed.at = sub(pressed.at, mul(up, P.set("push", 14)));
            M.moveTo(loader, M.offGun(loader, pouch->at), 0, "clipin");   // a clip from the pouch
            M.key(0.12);
            M.moveTo(loader, above);                                       // over the action
            M.hand(loader) = over; M.key(0.18, "strip");                   // set in its guides: the thumb pushes the rounds down
            M.hand(loader) = pressed; M.key(0.45);
            M.key(0.1, "clipout");                                         // the empty clip flicked away
            M.hand(loader) = above; M.key(0.18);
        } else {
            const Spot* ps = P.spot("port");
            int trips = std::max(1, (int)std::lround(P.set("trips", 1)));
            bool fill = P.set("fill", 0) > 0.5;
            HandHold at = M.onGun(loader, g.portPart, {ps->at.x, ps->at.y}, 0, ps->at.z);
            M.opened(loader, at, 0.35);
            HandHold above = at; above.at = add(above.at, mul(up, 30)); above.dz += 15;
            HandHold pushed = at; pushed.at = {g.port.x + ps->at.x - ps->guess.x, g.port.y + ps->at.y - ps->guess.y};
            for (int q = 0; q < trips; q++) {
                bool last = q == trips - 1;
                M.moveTo(loader, M.offGun(loader, pouch->at));             // a round from the pouch
                M.key(0.08);
                M.moveTo(loader, above);
                M.hand(loader) = at; M.key(0.12);
                M.hand(loader) = pushed; M.key(0.12, last && fill && g.cap > trips ? "loadfill" : "loadround");   // pushed in
                M.hand(loader) = above; M.key(0.12);
            }
        }
        if (same) {   // back onto the action to close it (the catch let go first)
            HandHold h = heldOpen; h.dz = M.held.dz; h.digitsSet = M.held.digitsSet;
            for (int q = 0; q < DIGIT_COUNT; q++) h.digits[q] = M.held.digits[q];
            M.moveTo(worker, h);
            M.grip(worker) = true; M.cur.turn = ak == BOLT ? heldTurn >= 0 ? heldTurn : M.P.set("turn", g.turnDeg) : -1;
            M.key(0.08, lock ? "release" : nullptr);
        } else {
            M.backToHold(loader);
            M.hand(worker) = heldOpen; M.grip(worker) = heldGrip; M.cur.turn = heldTurn;
        }
        M.closeAction(worker, ak, ak == RACK);
        M.gunBack();
        M.backToHold(worker);
        if (!same) M.hand(other) = M.hold(other);
        break;
    }
    case INSPECT: {
        double in = P.set("in", 80), turn = P.set("turn", 40), roll = P.set("roll", 45), look = P.set("look", 0.7);
        double up[6] = {-in, in * 0.9, -in * 0.8, 8, 0, 0};
        M.gunMove(up); M.key(0.45);
        double right[6] = {-in * 1.1, in, -in * 0.8, 6, -turn, -turn * 0.3};
        M.gunMove(right); M.key(0.5);
        M.key(look);
        if (P.set("check", 0) > 0.5 && g.action) {   // a look into the chamber: pulled back a little, let forward
            int k = loader;
            double pull = std::min(12.0, g.stroke * 0.4);
            M.takeAction(k, PULL);
            M.hand(k).at = sub(M.grabAt(), mul(g.dir, pull)); M.key(0.2);
            M.key(0.35);
            M.hand(k).at = add(M.grabAt(), mul(g.dir, 0.5)); M.key(0.15);
            M.grip(k) = false; HandHold off = M.hand(k); off.dz += 25; M.opened(k, off, 0.4); M.hand(k) = off; M.key(0.1);
            M.backToHold(k);
        }
        double left[6] = {-in * 1.1, in, -in * 0.7, 6, turn * 0.6, roll};
        M.gunMove(left); M.key(0.6);
        M.key(look);
        M.gunBack(); M.key(0.5);
        break;
    }
    case PRESS: {
        const Spot* ps = P.spot("press");
        int i = d.bodyIndex(slot.substr(8));
        const BodyDef& c = d.bodies[i];
        // the nearer hand (by its wrist as held)
        int k = 0;
        {
            HV p = gunToWorld({ps->at.x, ps->at.y}, c.z);
            HV f = wristWorld(d, d.pose.firing, 1), s = wristWorld(d, d.pose.support, -1);
            auto d2 = [&](HV q) { return (q.x - p.x) * (q.x - p.x) + (q.y - p.y) * (q.y - p.y) + (q.z - p.z) * (q.z - p.z); };
            k = d2(s) < d2(f) ? 1 : 0;
        }
        double an = c.ctrlDir * DEG;
        V2 pushDir{std::cos(an), std::sin(an)};
        M.leaveHold(k);
        HandHold h = M.onGun(k, c.id, {ps->at.x, ps->at.y}, 90, ps->at.z);
        HandHold in = h; in.dz += 15; M.opened(k, in, 0.3);
        M.grip(k) = false;
        M.moveTo(k, in);
        M.fitted(k, h);
        M.hand(k) = h; M.grip(k) = true; M.key(0.08);
        M.hand(k).at = add(h.at, mul(pushDir, P.set("push", 5))); M.key(0.12);
        M.key(P.set("hold", 0.15));
        M.grip(k) = false; HandHold off = M.hand(k); off.dz += 15; M.opened(k, off, 0.4); M.hand(k) = off; M.key(0.08);
        M.backToHold(k);
        break;
    }
    }
    return M.a;
}

std::string describe(const Design& d, const Gun& g, const std::string& slot) {
    Plan P = plan(d, g, slot);
    if (P.kind < 0) {
        if (slot == "reload" || slot == "reload_empty") {
            if (g.muzzleLoaded) return "Loaded from the muzzle: R goes through the loading steps.";
            if (g.cylinder) return "A revolving cylinder: R fills its chambers (no hand move for it yet).";
            return "Nothing to reload by hand: it has no action to open.";
        }
        if (slot == "work_action" || slot == "clear_jam") return "Nothing to work: this gun has no moving breech.";
        if (slot.rfind("control:", 0) == 0) return "That control is gone.";
        return "No move for this.";
    }
    std::string s = kindInfo(P.kind).blurb;
    int ak = actionKind(g);
    if (P.kind == CLIP || P.kind == LOAD) {
        if (g.worker == 1 && ak == RACK && !g.holdOpen)
            s += " Its spring shuts the action while the hand fetches the rounds: give it a bolt catch (Operation > Bolt catch), or the rounds won't go in.";
    }
    if ((P.kind == RACK || P.kind == PULL || P.kind == BOLT) && g.stroke > 0) s += fmt(" (It comes back %.0f mm.)", g.stroke);
    if (P.kind == BOLT && g.turnDeg > 0) s += fmt(" (The handle lifts %.0f degrees.)", g.turnDeg);
    return s;
}

}  // namespace moves
