// PolyGun - moves: the hands' animations, made by the game for each gun (see moves.hpp).
#include "moves.hpp"
#include "solver.hpp"
#include "reliability.hpp"
#include "muzzle.hpp"
#include "carve.hpp"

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
    {"cylinder", "Reload the cylinder", "Swing the cylinder out (or open the loading gate), punch the fired cases out with the ejector, put fresh rounds in and close it."},
    {"front", "Load each chamber", "Muzzle up: powder from the flask into each chamber, a ball on top, pressed in with the loading lever; then a cap on every nipple."},
    {"muzzle", "Load down the muzzle", "Stand the gun up: powder (or a paper cartridge, torn open with the teeth), the ball, the ramrod drawn and the load rammed home, the rod put back; then prime it or cap it and cock it."},
    {"belt", "Lay in a belt", "Open the cover if it has one, lay the belt in the tray from the ammunition box, close it and charge the action."},
    {"sweep", "Sweep the case out", "A stovepipe: the hand sweeps back over the top, knocking the case stuck in the port away, and racks the action."},
    {"clear", "Lock, strip, rack", "A double feed or a case left in the chamber: lock the action open, strip the magazine out, rack it until it's clear, a fresh magazine in and rack."},
    {"push", "Push it home", "The action stopped short of closing: the heel of the hand pushes it home."},
    {"rod", "Rod it out", "A bullet stuck in the bore or a case stuck in the chamber: the action opened, a rod run down from the muzzle knocks it out the back."},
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
    // (0.10.41) the chambers: their muzzles, faces, barrels and nipples
    if (br.hasFace) {
        for (int k = 0; k <= (int)br.more.size(); k++) {
            const V2 face = k == 0 ? br.face : br.more[k - 1].face;
            const bool hm = k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle;
            V2 mz = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
            if (!hm) mz = add(face, {100, 0});
            g.faces.push_back(face); g.muzzles.push_back(mz);
            g.barrels.push_back(k == 0 ? br.chamber : br.more[k - 1].chamber);
            g.nipples.push_back(muzzle::nippleAt(d, k));
        }
        g.boreLen = len(sub(g.muzzles[0], g.faces[0]));
        // (as the ramrod is drawn, render.cpp: its head stops on the powder, a ball's width over it)
        int ci = d.bodyIndex(br.chamber);
        g.boreDia = ci >= 0 && d.bodies[ci].barrel.muzzle() ? d.bodies[ci].barrel.bore : br.cart.bulletDia;
        for (size_t k = 0; k < g.faces.size(); k++) {
            int bi = d.bodyIndex(g.barrels[k]);
            g.barrelZ.push_back(bi >= 0 ? d.bodies[bi].z : 0);
            g.rodRun.push_back(std::max(0.0, len(sub(g.muzzles[k], g.faces[k])) - br.cart.caseLen - g.boreDia));
        }
    }
    g.pan = muzzle::panLock(d);
    g.lock = br.lock;
    g.handCocked = S.handCocked;
    {
        double x0 = 1e18, x1 = -1e18;
        for (auto& b : d.bodies) if (!b.magazine) for (auto& p : b.pts) { x0 = std::min(x0, p.x); x1 = std::max(x1, p.x); }
        g.longGun = d.pose.butt.on || x1 - x0 > 550;
    }
    // what loading it takes now (the steps the loading queue would take, in its order; the queue is put back as it was)
    g.frontCyl = muzzle::frontCylinder(d) && g.cylinder;
    if (g.muzzleLoaded || g.frontCyl) {
        auto keep = S.loading; double keepT = S.loadT; size_t notes = S.notices.size();
        S.loading.clear();
        if (muzzle::reload(S) >= 0 || !S.loading.empty())
            for (auto& st : S.loading) g.loadSteps.push_back({st.kind, st.chamber, st.cyl, st.dur});
        S.loading = keep; S.loadT = keepT; S.notices.resize(notes);
    }
    // a revolving cylinder
    if (g.cylinder) {
        sim::CylGeo cg = sim::cylinderGeo(d);
        if (cg.ok) {
            g.cylPart = br.chamber; g.cylU = cg.u; g.cylZ = cg.z; g.cylFoot = cg.foot; g.cylR = cg.r; g.cylOutR = cg.outR;
            g.cylBack = cg.back; g.cylFront = cg.front;
        }
        g.cylN = (int)S.cyl.size(); g.cylAt = S.cylAt;
        for (int j = 0; j < g.cylN; j++) g.cylState.push_back(sim::cylinderState(S, j));
    }
    // a belt, and a cover over its tray: a moving part on a pin to a fixed part, its middle above the tray's top round
    if (mag && !mag->feedPawl.empty()) {
        g.belt = true;
        for (auto& j : d.joints) {
            if (j.type != "pin") continue;
            int ia = d.bodyIndex(j.a), ib = d.bodyIndex(j.b);
            if (ia < 0 || ib < 0) continue;
            const BodyDef *A = &d.bodies[ia], *B = &d.bodies[ib];
            if (A->fixed && !B->fixed) std::swap(A, B);
            if (A->fixed || !B->fixed || A->magazine || A->ctrl == "trigger" || A->id == g.part) continue;
            V2 c = centroidOf(*A);
            if (c.y > g.magTop.y || std::fabs(c.x - g.magTop.x) > 90) continue;
            g.cover = A->id; g.coverHinge = j.p;
            double far = -1; for (auto& p : A->pts) { double dd = len(sub(p, j.p)); if (dd > far) { far = dd; g.coverGrab = p; } }
            g.coverGrab = add(mul(g.coverGrab, 0.85), mul(j.p, 0.15));
            break;
        }
    }
    // the thumb's controls
    for (auto& b : d.bodies) {
        if (b.key == "magrelease" && g.magRelease.empty()) { g.magRelease = b.id; g.magReleaseAt = b.ctrlPt; }
        if (b.key == "sliderelease" && g.slideStop.empty()) { g.slideStop = b.id; g.slideStopAt = b.ctrlPt; }
    }
    g.malf = (int)S.malf;
    return g;
}
Gun read(const Design& d) {
    auto S = sim::build(d);
    if (!S) return {};
    sim::run(*S, 0.05);
    // (0.10.41) shown as just fired: every bore and chamber to be loaded again (a fresh one is loaded and capped)
    for (int k = 0; k < sim::chamberCount(*S); k++) {
        if (!muzzle::isMuzzle(*S, k)) continue;
        sim::useChamber(*S, k);
        S->charge[k] = {}; S->chambered = false; S->spent = false;
    }
    sim::useChamber(*S, 0);
    for (auto& c : S->capped) c = 0;
    if (S->handCocked) S->cocked = false;
    if (sim::hasCylinder(*S)) {
        bool front = muzzle::frontCylinder(S->design);
        for (int j = 0; j < (int)S->cyl.size(); j++) sim::setCylinderState(*S, j, front ? 0 : 2);
    }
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
    auto add = [&](int k) { if (std::find(v.begin(), v.end(), k) == v.end()) v.push_back(k); };
    if (slot == "work_action") {
        if (ak >= 0) v.push_back(ak);
        if (ak == RACK) v.push_back(PULL);
        if (ak == PULL) v.push_back(RACK);
    } else if (slot == "clear_jam") {
        // (0.10.41) the drill for the jam it's in (read from a design: none, so tap and rack), then the others that suit
        const bool straight = ak == RACK || ak == PULL;
        const sim::Malf m = (sim::Malf)g.malf;
        if (m == sim::Malf::Squib && g.boreLen > 0) add(ROD);
        if ((m == sim::Malf::SplitCase || m == sim::Malf::CaseRupture) && g.boreLen > 0) add(ROD);
        if ((m == sim::Malf::DoubleFeed || m == sim::Malf::FailureToEject) && g.well && ak >= 0 && ak != SWING) add(CLEAR);
        if (m == sim::Malf::Stovepipe && straight) add(SWEEP);
        if (m == sim::Malf::FailureToReturn && ak >= 0 && ak != SWING) add(PUSH);
        if (ak >= 0) add(ak);
        if (ak == RACK) add(PULL);
        if (ak == PULL) add(RACK);
        if (straight) add(SWEEP);
        if (g.well && ak >= 0 && ak != SWING) add(CLEAR);
        if (ak >= 0 && ak != SWING) add(PUSH);
        if (g.boreLen > 0 && ak >= 0) add(ROD);
    } else if (slot == "reload" || slot == "reload_empty") {
        if (g.cylinder) { v.push_back(g.frontCyl ? FRONT : CYL); return v; }   // (0.10.41) a revolving cylinder
        if (g.muzzleLoaded) { v.push_back(MUZZLE); return v; }                   // powder and ball down the muzzle
        if (g.belt && ak >= 0) { v.push_back(BELT); v.push_back(LOAD); return v; }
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
            // (0.10.45) a handgun comes in toward the chest to be racked (it stayed out at arm's length)
            set("in", "Brings the gun in", "mm", P.kind == RACK && g.slide ? (g.longGun ? 40 : 100) : 0, 0, 300, "Brings the gun in toward you while the action is worked.");
            if (!g.longGun) set("lower", "Lowers it", "mm", P.kind == RACK && g.slide ? 60 : 0, 0, 250, "How far the gun comes down while the action is worked.");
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
        set("tip", "Tips the gun", "degrees", g.longGun ? 20 : 25, -60, 60, "Rolls the gun so the well faces the hand (+ the top to the right).");
        // (0.10.45, the owner's pistols: the change was done out at arm's length, at eye height) a handgun comes in to the
        // chest, below the eyes, its muzzle up a little so the well faces the hand coming up with the fresh magazine
        set("in", "Brings the gun in", "mm", g.longGun ? 40 : 170, 0, 300, "Brings the gun in toward you for the change.");
        if (!g.longGun) {
            set("lower", "Lowers it", "mm", 130, 0, 250, "How far the gun comes down for the change (to the chest, where the eyes see the well).");
            set("raise", "Muzzle up", "degrees", 15, -30, 60, "Points the muzzle up a little, so the well faces the hand coming up.");
        }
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
        if (!g.longGun) {   // (0.10.45) a handgun loaded from the top: brought in and down where the hands can work on it
            set("in", "Brings the gun in", "mm", 150, 0, 300, "Brings the gun in toward you to load it.");
            set("lower", "Lowers it", "mm", 110, 0, 250, "How far the gun comes down to be loaded.");
        }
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
    case CYL:
        spot("cyl", "Takes the cylinder", "Where the other hand holds the cylinder while it's out.", true, g.cylPart,
             {g.cylFoot.x + g.cylU.x * (g.cylFront * 0.5), g.cylFoot.y + g.cylU.y * (g.cylFront * 0.5), 0});
        spot("pouch", "The pouch", "Where the rounds or the speedloader come from (in front of you, mm: forward, up, right).", false, "", {60, -540, 170});
        set("gate", "Through a loading gate", "", 0, 0, 1, "On: the cylinder stays in the frame and each chamber is turned to the gate, its case punched out and a round put in. Off: it swings out.", true);
        set("speedloader", "With a speedloader", "", 1, 0, 1, "Swung out: every chamber filled at once from a speedloader. Off: rounds put in two at a time.", true);
        set("dump", "Dumps the live rounds too", "", 1, 0, 1, "The ejector pushes everything out, live rounds too (they're lost on the range). Off: only the fired cases come out (picked out, slower).", true);
        set("up", "Muzzle up to eject", "degrees", 70, 20, 90, "How far the muzzle is tipped up for the cases to fall clear.");
        set("down", "Muzzle down to load", "degrees", 40, 0, 80, "How far the muzzle points down while the rounds go in.");
        break;
    case FRONT:
        spot("pouch", "The flask and balls", "Where the powder flask, balls and caps come from (in front of you, mm: forward, up, right).", false, "", {60, -540, 170});
        spot("hold", "Holds the gun", "Where the other hand holds the gun while its chambers are loaded.", true, g.barrels.empty() ? g.cylPart : g.barrels[0],
             {g.cylFoot.x + g.cylU.x * (g.cylFront + 30) - g.cylU.y * 0, g.cylFoot.y + g.cylU.y * (g.cylFront + 30), 0});
        set("up", "Muzzle up", "degrees", 60, 20, 90, "How far the muzzle is tipped up while the chambers are loaded.");
        set("in", "Brings the gun in", "mm", 90, 0, 250, "Brings the gun in toward you to load it.");
        break;
    case MUZZLE:
        spot("pouch", g.loadSteps.size() && std::any_of(g.loadSteps.begin(), g.loadSteps.end(), [](const Gun::Step& s) { return s.kind == muzzle::Paper; }) ? "The cartridge box" : "The flask and pouch",
             "Where the powder, balls and caps come from (in front of you, mm: forward, up, right).", false, "", {40, -520, 175});
        if (!g.barrels.empty() && !g.muzzles.empty()) {
            V2 u = unit(sub(g.muzzles[0], g.faces[0]));
            V2 at = sub(g.muzzles[0], mul(u, std::min(140.0, g.boreLen * 0.25)));
            spot("barrel", "Holds the barrel", "Where the other hand holds the gun up while it's loaded.", true, g.barrels[0], {at.x, at.y, 0});
        }
        spot("muzzleAt", "The muzzle's held here", "Where the muzzle is held while it's loaded (in front of you, mm: forward, up, right).", false, "",
             g.longGun ? HV{230, -400, -120} : HV{280, -240, -40});   // (a long gun stood close on your left, the muzzle by your chest)
        set("stand", "Stands it up", "degrees", g.longGun ? 84 : 64, 20, 95, "How far the muzzle is raised to load it (a long gun stands on its butt).");
        set("stroke", "Ramrod strokes", "mm", 260, 80, 600, "How far each push of the ramrod goes before the hand takes a new hold higher up it.");
        break;
    case BELT:
        actionSpots(actionKind(g));
        actionSets(actionKind(g));
        spot("box", "The ammunition box", "Where the belt comes from (in front of you, mm: forward, up, right).", false, "", {120, -540, -200});
        spot("tray", "Lays it in", "Where the belt's first round is laid in the tray.", true, g.mag, {g.magTop.x, g.magTop.y, 0});
        set("tip", "Tips the gun", "degrees", 15, -60, 60, "Rolls the gun so the tray faces the hand (+ the top to the right).");
        break;
    case SWEEP: case PUSH:
        actionSpots(RACK);
        actionSets(P.kind == SWEEP ? RACK : PULL);
        if (P.kind == SWEEP) set("tip", "Rolls the port down", "degrees", 35, -60, 60, "Rolls the gun so the ejection port faces the ground while it's swept and racked.");
        break;
    case CLEAR:
        actionSpots(actionKind(g));
        actionSets(actionKind(g));
        spot("base", "Strips the magazine", "Where the hand takes the magazine to rip it out.", true, g.mag, {g.magBase.x - g.magOut.x * 14, g.magBase.y - g.magOut.y * 14, 0});
        spot("pouch", "The pouch", "Where the fresh magazine comes from (in front of you, mm: forward, up, right).", false, "", {80, -560, -170});
        set("times", "Racks it", "times", 3, 1, 5, "How many times the action is racked with the magazine out, to shake everything out of it.");
        set("tip", "Tips the gun", "degrees", 30, -60, 60, "Rolls the gun so the port faces down while it's racked.");
        break;
    case ROD:
        actionSpots(actionKind(g));
        actionSets(actionKind(g));
        spot("pouch", "The rod", "Where the cleaning rod comes from (in front of you, mm: forward, up, right).", false, "", {40, -520, -175});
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
    // (0.10.41) a hand at a point (gun mm) with its palm at depth z, the grip line at `angle` (the point can be off the
    // part's outline: in front of a muzzle, beside a nipple)
    HandHold atPoint(int k, const std::string& part, V2 p, double z, double angle) {
        double zc, half; gunSpan(d, p, part, zc, half);
        HandHold h = onGun(k, part, p, angle, 0);
        h.dz = sideOf(k) * (z - zc) - half - 12;
        return h;
    }
    void holding(int k, const char* what) { cur.hold[k] = what; }
    void lookAt(V2 p, double z) { cur.look[0] = p.x; cur.look[1] = p.y; cur.look[2] = z; cur.look[3] = 1; }
    void lookAway() { cur.look[3] = 0; }
    void thumb(int k, double deg) { cur.thumb[k] = deg; }
    // waits until `dur` seconds (at speed 1) have gone since t0: a step takes at least as long as the game's loading
    // step for it (core muzzle.cpp's timings)
    void padTo(double t0, double dur) { double want = t0 + dur / speed; if (t < want - 0.02) key((want - t) * speed); }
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
        openHold = hand(k); openTurn = cur.turn;
    }
    // (0.10.41) the hand back onto an action left open, where it is now (not where it is when shut), to close it
    HandHold openHold; double openTurn = -1;
    void retakeOpen(int k, int kind, const char* ev = nullptr) {
        HandHold h = openHold;
        if (kind == SWING) { h = onGun(k, g.part, swingPoint(grabAt(), P.set("open", 80)), angleFor(kind), grabDz()); fitted(k, h); }
        HandHold in = h; in.dz += 15; opened(k, in, 0.3);
        grip(k) = false; cur.turn = -1;
        moveTo(k, in);
        hand(k) = h; grip(k) = true; cur.turn = kind == BOLT ? openTurn : -1;
        key(0.1, ev);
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
    double tip = M.P.set("tip", 0), in = M.P.set("in", 0), lower = M.P.set("lower", 0), raise = M.P.set("raise", 0);
    double gm[6] = {-in, in * 0.3 - lower, 0, raise, 0, tip};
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
        // (0.10.41) the firing thumb presses the magazine catch (a drawn one is pushed in the physics), let go after
        const bool cat = !g.magRelease.empty() && loader != 0;
        if (loader != 0) M.thumb(0, 30);
        M.hand(loader) = on; M.key(0.12, cat ? "press:magrelease;dropmag" : "dropmag");   // the magazine let go: it drops out
        if (loader != 0) M.thumb(0, 0);
        HandHold out = on; out.at = add(out.at, mul(g.magOut, 60)); M.opened(loader, out, 0.5);
        M.hand(loader) = out; M.key(0.1, cat ? "unpress:magrelease" : nullptr);   // the hand follows it down a little
        HandHold fetch = M.offGun(loader, pouch->at);                    // to the pouch: a fresh one, held as it'll go in
        for (int dg = 0; dg < DIGIT_COUNT; dg++) fetch.digits[dg] = on.digits[dg];
        fetch.digitsSet = true;
        M.moveTo(loader, fetch);
        M.key(0.1);
        HandHold lined = on; lined.at = {line->at.x, line->at.y}; lined.dz = line->at.z;
        M.lookAt({line->at.x, line->at.y}, base->at.z);                 // (0.10.41) eyes on the well as it goes in
        M.moveTo(loader, lined, 0.05);                                   // lined up under the well
        M.hand(loader) = on; M.key(std::clamp(0.06 + std::hypot(line->at.x - base->at.x, line->at.y - base->at.y) / 600, 0.1, 0.3), "freshmag");   // pushed home
        if (P.set("tap", 1) > 0.5) {
            HandHold down = on; down.at = add(down.at, mul(g.magOut, 22)); down.dz += 6; M.opened(loader, down, 0.5);
            M.hand(loader) = down; M.key(0.08);
            M.hand(loader) = on; M.key(0.06);
        }
        HandHold away = on; away.dz += 25; M.opened(loader, away, 0.4);
        M.lookAway();
        M.hand(loader) = away; M.key(0.1);
        if (slot == "reload_empty" && g.action) {
            if (g.holdOpen && P.set("release", 1) > 0.5) {   // the firing thumb down on the slide stop
                const bool stop = !g.slideStop.empty();
                M.thumb(0, 35); M.key(0.12, stop ? "press:sliderelease;release" : "release");
                M.thumb(0, 0); M.gunBack(); M.key(0.1, stop ? "unpress:sliderelease" : nullptr);
                M.backToHold(loader);
            }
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
            M.lookAt({cs->at.x, cs->at.y}, cs->at.z);                      // (0.10.41) eyes on the guides
            M.moveTo(loader, above);                                       // over the action
            M.hand(loader) = over; M.key(0.18, "strip");                   // set in its guides: the thumb pushes the rounds down
            M.hand(loader) = pressed; M.key(0.45);
            M.key(0.1, "clipout");                                         // the empty clip flicked away
            M.lookAway();
            M.hand(loader) = above; M.key(0.18);
        } else {
            const Spot* ps = P.spot("port");
            int trips = std::max(1, (int)std::lround(P.set("trips", 1)));
            bool fill = P.set("fill", 0) > 0.5;
            HandHold at = M.onGun(loader, g.portPart, {ps->at.x, ps->at.y}, 0, ps->at.z);
            M.opened(loader, at, 0.35);
            HandHold above = at; above.at = add(above.at, mul(up, 30)); above.dz += 15;
            HandHold pushed = at; pushed.at = {g.port.x + ps->at.x - ps->guess.x, g.port.y + ps->at.y - ps->guess.y};
            M.lookAt({ps->at.x, ps->at.y}, ps->at.z);                      // (0.10.41) eyes on the port
            for (int q = 0; q < trips; q++) {
                bool last = q == trips - 1;
                M.holding(loader, "");
                M.moveTo(loader, M.offGun(loader, pouch->at));             // a round from the pouch
                M.holding(loader, "round");
                M.key(0.08);
                M.moveTo(loader, above);
                M.hand(loader) = at; M.key(0.12);
                M.hand(loader) = pushed; M.holding(loader, ""); M.key(0.12, last && fill && g.cap > trips ? "loadfill" : "loadround");   // pushed in
                M.hand(loader) = above; M.key(0.12);
            }
            M.lookAway();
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
        if (!g.faces.empty()) M.lookAt(g.faces[0], g.barrelZ.empty() ? g.gunMid : g.barrelZ[0]);   // (0.10.41) eyes on the action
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
        M.lookAway();
        M.gunBack(); M.key(0.5);
        break;
    }
    // ---------------------------------------------------------------- (0.10.41) a revolver's cylinder
    case CYL: {
        if (g.cylN <= 0) break;
        const Spot* pouch = P.spot("pouch");
        const Spot* cs = P.spot("cyl");
        bool gate = P.set("gate", 0) > 0.5, speedy = P.set("speedloader", 1) > 0.5, dump = P.set("dump", 1) > 0.5;
        double upDeg = P.set("up", 70), downDeg = P.set("down", 40);
        sim::CylGeo cg = sim::cylinderGeo(d);
        V2 u = g.cylU, upv{u.y, -u.x};
        V2 mid = add(g.cylFoot, mul(u, (g.cylFront + std::max(0.0, g.cylBack)) * 0.5));
        int W = 0, H2 = 1;   // the firing hand works the ejector and puts the rounds in; the other holds the gun
        int fired = 0, live = 0;
        for (int st : g.cylState) { fired += st == 2; live += st == 1; }
        if (!gate) {
            // the gun brought in, the other hand under the cylinder, the latch pushed by the firing thumb, the cylinder
            // swung out onto the fingers
            double inG[6] = {-120, -110, -70, 12, 0, -10};   // (brought in and down to the chest, where the eyes can see the work)
            M.gunMove(inG);
            M.lookAt(mid, g.cylZ);
            M.leaveHold(H2);
            HandHold hc = M.atPoint(H2, g.cylPart, {cs->at.x, cs->at.y}, g.cylZ - g.cylOutR - 12, std::atan2(u.y, u.x) / DEG);
            fistFingers(d, hc, -1, 0.35);
            M.moveTo(H2, hc);
            M.thumb(W, 28); M.key(0.12);   // the latch
            M.thumb(W, 0);
            // out: the hand follows the cylinder round on its crane
            for (double f : {0.5, 1.0}) {
                HV c = sim::cylinderSwung(cg, {mid.x, mid.y, g.cylZ}, f);
                HandHold h = M.atPoint(H2, g.cylPart, {c.x, c.y}, c.z - g.cylOutR - 10, std::atan2(u.y, u.x) / DEG);
                fistFingers(d, h, -1, 0.55);
                M.hand(H2) = h; M.cur.cylOut = f; M.key(0.12);
            }
            HV cOut = sim::cylinderSwung(cg, {mid.x, mid.y, g.cylZ}, 1);
            M.lookAt({cOut.x, cOut.y}, cOut.z);
            // muzzle up: the firing hand lets go of the grip and slaps the ejector rod; the cases fall out
            M.leaveHold(W);
            double upG[6] = {-140, -60, -80, upDeg, 0, -10};
            M.gunMove(upG);
            HV rod = sim::cylinderSwung(cg, {g.cylFoot.x + u.x * (g.cylFront + 28), g.cylFoot.y + u.y * (g.cylFront + 28), g.cylZ}, 1);
            HandHold slap = M.atPoint(W, g.cylPart, add({rod.x, rod.y}, mul(u, 30)), rod.z + 10, std::atan2(u.y, u.x) / DEG + 90);
            M.opened(W, slap, 0.6);
            M.moveTo(W, slap, 0.1);
            HandHold hit = slap; hit.at = sub(hit.at, mul(u, 34));
            M.hand(W) = hit; M.key(0.09, dump || live == 0 ? "ejectall" : "eject");
            M.key(0.18);
            if (!dump && live > 0) M.key(0.6);   // (picking the fired ones out, the live ones left in)
            // muzzle down: the rounds in from the back
            double downG[6] = {-130, -160, -70, -downDeg, 0, -10};
            M.gunMove(downG);
            HV back = sim::cylinderSwung(cg, {g.cylFoot.x + u.x * (g.cylBack - 22), g.cylFoot.y + u.y * (g.cylBack - 22), g.cylZ}, 1);
            HandHold load = M.atPoint(W, g.cylPart, {back.x, back.y}, back.z + 6, std::atan2(u.y, u.x) / DEG + 180);
            fistFingers(d, load, 1, 0.55);
            HandHold fetch = M.offGun(W, pouch->at);
            for (int dg = 0; dg < DIGIT_COUNT; dg++) fetch.digits[dg] = load.digits[dg];
            fetch.digitsSet = true;
            int toFill = dump ? g.cylN : g.cylN - live;
            if (speedy) {
                M.moveTo(W, fetch); M.holding(W, "speedloader"); M.key(0.15);
                M.moveTo(W, load, 0.12);
                HandHold in = load; in.at = add(in.at, mul(u, 14));
                M.hand(W) = in; M.key(0.12, "cylfill");
                M.hand(W).twist = 35; M.key(0.15);   // the knob turned: the rounds let go
                M.holding(W, ""); HandHold off = M.hand(W); off.at = sub(off.at, mul(u, 50)); off.twist = 0; M.opened(W, off, 0.5);
                M.hand(W) = off; M.key(0.15);
            } else {
                for (int q = 0; q < toFill; q += 2) {
                    M.moveTo(W, fetch); M.holding(W, toFill - q >= 2 ? "rounds" : "round"); M.key(0.12);
                    M.moveTo(W, load, 0.05);
                    HandHold in = load; in.at = add(in.at, mul(u, 10));
                    M.hand(W) = in; M.key(0.14, toFill - q >= 2 ? "cylround;cylround" : "cylround");
                    M.holding(W, "");
                    M.hand(W) = load; M.key(0.08);
                }
            }
            // closed: the firing hand back on the grip, the cylinder swung in with the other hand's thumb
            M.gunMove(inG);
            M.hand(W) = M.hold(W); M.grip(W) = false; M.key(0.3);
            for (double f : {0.5, 0.0}) {
                HV c = sim::cylinderSwung(cg, {mid.x, mid.y, g.cylZ}, f);
                HandHold h = M.atPoint(H2, g.cylPart, {c.x, c.y}, c.z - g.cylOutR - 10, std::atan2(u.y, u.x) / DEG);
                fistFingers(d, h, -1, 0.45);
                M.hand(H2) = h; M.cur.cylOut = f; M.thumb(H2, f > 0 ? 25 : 0); M.key(f > 0 ? 0.1 : 0.09);
            }
            M.lookAway();
            M.gunBack();
            M.backToHold(H2);
            break;
        }
        // through a loading gate: each chamber turned to the gate in turn, its case punched out with the ejector rod and
        // a round thumbed in
        double gateG[6] = {-110, -120, -60, 25, 0, 25};
        M.gunMove(gateG);
        V2 gateAt = add(g.cylFoot, mul(u, g.cylBack - 6));
        double gateZ = g.cylZ + g.cylOutR + 8;
        M.lookAt(gateAt, gateZ);
        M.thumb(W, 20); M.key(0.35);   // the hammer to half cock, the gate opened
        M.thumb(W, 0);
        M.leaveHold(H2);
        HandHold rodH = M.atPoint(H2, g.cylPart, add(g.cylFoot, add(mul(u, g.cylFront + 40), mul(upv, -g.cylOutR * 0.2))), g.cylZ + g.cylOutR + 14, std::atan2(u.y, u.x) / DEG);
        M.opened(H2, rodH, 0.4);
        HandHold loadH = M.atPoint(H2, g.cylPart, add(gateAt, mul(u, -18)), gateZ + 10, std::atan2(u.y, u.x) / DEG + 180);
        fistFingers(d, loadH, -1, 0.55);
        HandHold fetch = M.offGun(H2, {pouch->at.x, pouch->at.y, -std::fabs(pouch->at.z)});
        for (int i = 0; i < g.cylN; i++) {
            int j = (g.cylAt + i) % g.cylN, st = g.cylState[j];
            if (st == 2) {   // the ejector rod pushed back: the fired case out of the gate
                M.moveTo(H2, rodH);
                HandHold pushed = rodH; pushed.at = sub(pushed.at, mul(u, 26));
                M.hand(H2) = pushed; M.key(0.12, "ejectone");
                M.hand(H2) = rodH; M.key(0.1);
            }
            if (st != 1) {   // a fresh round in
                M.moveTo(H2, fetch); M.holding(H2, "round"); M.key(0.1);
                M.moveTo(H2, loadH);
                HandHold in = loadH; in.at = add(in.at, mul(u, 14));
                M.hand(H2) = in; M.key(0.12, "cylround");
                M.holding(H2, "");
            }
            M.thumb(H2, 18); M.key(0.14, "cylturn");   // on to the next
            M.thumb(H2, 0);
        }
        M.thumb(W, 15); M.key(0.25);   // the gate shut
        M.thumb(W, 0);
        M.lookAway();
        M.gunBack();
        M.backToHold(H2);
        break;
    }
    // ---------------------------------------------------------------- (0.10.41) cap and ball: each chamber from the front
    case FRONT: {
        if (g.cylN <= 0 || g.loadSteps.empty()) break;
        const Spot* pouch = P.spot("pouch");
        const Spot* hs2 = P.spot("hold");
        double upDeg = P.set("up", 60), inMM = P.set("in", 90);
        V2 u = g.cylU, upv{u.y, -u.x};
        int W = 0, H2 = 1;
        double th = 2 * 3.14159265358979 / g.cylN;   // the chamber by the loading cut (one along, on the right)
        V2 rad = sub(g.faces.empty() ? add(g.cylFoot, mul(upv, g.cylR)) : g.faces[0], g.cylFoot);
        V2 chFront = add(add(g.cylFoot, mul(u, g.cylFront)), mul(rad, std::cos(th)));
        double chZ = g.cylZ + g.cylR * std::sin(th);
        V2 chBack = add(add(g.cylFoot, mul(u, std::max(g.cylBack, 0.0) - 3)), mul(rad, std::cos(th)));
        double angU = std::atan2(u.y, u.x) / DEG;
        // muzzle up, the other hand holding the gun ahead of the cylinder
        double upG[6] = {-inMM, -inMM * 1.1, -inMM * 0.7, upDeg, 0, -20};
        M.gunMove(upG);
        M.leaveHold(H2);
        HandHold hh = M.onGun(H2, hs2->part, {hs2->at.x, hs2->at.y}, angU, hs2->at.z);
        M.fitted(H2, hh);
        M.moveTo(H2, hh, 0.1);
        M.leaveHold(W);
        M.lookAt(chFront, chZ);
        HandHold pour = M.atPoint(W, g.cylPart, add(chFront, mul(u, 40)), chZ + 22, angU + 90);
        fistFingers(d, pour, 1, 0.6);
        HandHold ball = M.atPoint(W, g.cylPart, add(chFront, mul(u, 12)), chZ + 16, angU + 90);
        fistFingers(d, ball, 1, 0.7);
        HandHold lever = M.atPoint(W, g.cylPart, add(add(g.cylFoot, mul(u, g.cylFront + 45)), mul(upv, -g.cylOutR * 1.1)), g.cylZ + 18, angU);
        fistFingers(d, lever, 1, 0.8);
        HandHold fetch = M.offGun(W, pouch->at);
        int done = 0, nLoads = 0;
        for (auto& st : g.loadSteps) nLoads += st.kind == muzzle::Ram && st.cyl >= 0;
        for (int i = 0, si = 0; i < g.cylN; i++) {
            int j = (g.cylAt + i) % g.cylN;
            // this chamber's steps (powder, ball, lever), in the loading queue's order
            bool any = false;
            for (; si < (int)g.loadSteps.size() && g.loadSteps[si].cyl == j && g.loadSteps[si].kind != muzzle::Cap; si++) {
                const Gun::Step& st = g.loadSteps[si];
                double t0 = M.t;
                std::string ev = fmt("ml:%s:0:%d", st.kind == muzzle::Powder ? "powder" : st.kind == muzzle::Ball ? "ball" : "ram", j);
                if (st.kind == muzzle::Powder) {
                    if (!any) { M.moveTo(W, fetch); M.holding(W, "flask"); M.key(0.15); }
                    M.moveTo(W, pour);
                    HandHold tip = pour; tip.twist = 55; M.hand(W) = tip; M.key(0.25);
                    M.key(0.35, ev.c_str());
                    M.hand(W) = pour; M.key(0.15);
                    M.moveTo(W, fetch); M.holding(W, ""); M.key(0.1);
                } else if (st.kind == muzzle::Ball) {
                    M.holding(W, "ball"); M.key(0.12);
                    M.moveTo(W, ball);
                    M.thumb(W, 30); M.key(0.15, ev.c_str());
                    M.thumb(W, 0); M.holding(W, "");
                } else {   // the loading lever drawn down: the ball pressed into the chamber
                    M.moveTo(W, lever);
                    HandHold down = lever; down.at = add(down.at, mul(upv, -26)); down.angle = angU - 25;
                    M.hand(W) = down; M.key(0.3, ev.c_str());
                    M.hand(W) = lever; M.key(0.22);
                    done++;
                }
                any = true;
                M.padTo(t0, st.dur * 0.8);
            }
            M.thumb(H2, 22); M.key(0.16, "cylturn");   // turned on by the holding hand's thumb
            M.thumb(H2, 0);
        }
        // the caps, one on each nipple at the back
        double capG[6] = {-inMM, -inMM * 1.3, -inMM * 0.6, 15, 0, -35};
        M.gunMove(capG);
        M.lookAt(chBack, chZ);
        M.moveTo(W, fetch); M.holding(W, "cap"); M.key(0.2);
        HandHold capH = M.atPoint(W, g.cylPart, sub(chBack, mul(u, 6)), chZ + 16, angU + 180);
        fistFingers(d, capH, 1, 0.7);
        for (int i = 0; i < g.cylN; i++) {
            int j = (g.cylAt + i) % g.cylN;
            auto it = std::find_if(g.loadSteps.begin(), g.loadSteps.end(), [&](const Gun::Step& st) { return st.kind == muzzle::Cap && st.cyl == j; });
            if (it != g.loadSteps.end()) {
                double t0 = M.t;
                M.moveTo(W, capH);
                M.thumb(W, 32); M.key(0.14, fmt("ml:cap:0:%d", j).c_str());
                M.thumb(W, 0); M.key(0.08);
                M.padTo(t0, it->dur * 0.8);
            }
            M.thumb(H2, 22); M.key(0.16, "cylturn");
            M.thumb(H2, 0);
        }
        M.holding(W, "");
        for (auto& st : g.loadSteps) if (st.kind == muzzle::Cock) { M.hand(W) = M.hold(W); M.key(0.3); M.thumb(W, 35); M.key(0.2, "ml:cock"); M.thumb(W, 0); }
        M.lookAway();
        M.gunBack();
        M.hand(W) = M.hold(W); M.key(0.3);
        M.backToHold(H2);
        break;
    }
    // ---------------------------------------------------------------- (0.10.41) down the muzzle
    case MUZZLE: {
        if (g.loadSteps.empty() || g.muzzles.empty()) break;
        const Spot* pouch = P.spot("pouch");
        const Spot* bs = P.spot("barrel");
        const Spot* ms = P.spot("muzzleAt");
        double stand = P.set("stand", 80), stroke = P.set("stroke", 260);
        int W = 0, H2 = 1;
        const HV mouth{70, -88, -20};   // (a cartridge's paper bitten off)
        // the steps in order, a pan's priming first when it's primed from the cartridge (as the drill has it)
        std::vector<Gun::Step> steps = g.loadSteps;
        bool paper = std::any_of(steps.begin(), steps.end(), [](const Gun::Step& s) { return s.kind == muzzle::Paper; });
        if (g.pan && paper) std::stable_partition(steps.begin(), steps.end(), [](const Gun::Step& s) { return s.kind == muzzle::Cap; });
        double upG[6] = {0, 0, 0, 0, 0, 0}, primeG[6] = {0, 0, 0, 0, 0, 0};
        {   // stood up: turned about the firing hand (as the gun move turns it) and moved so its muzzle is where it's held
            const double tgt[3] = {ms->at.x, ms->at.y, ms->at.z};
            HV T = bodyToWorld(d, tgt);
            V2 mz = g.muzzles[0];
            HV Wm = gunToWorld(mz, g.barrelZ.empty() ? 0 : g.barrelZ[0]), pv;
            const Pose& PO = d.pose;
            auto partZ = [&](const std::string& id) { int i = d.bodyIndex(id); return i >= 0 ? d.bodies[i].z : 0.0; };
            if (PO.firing.on) pv = gunToWorld(PO.firing.at, partZ(PO.firing.part));
            else { BodyHold h = holdOf(d, HOLD_AIM); pv = PO.butt.on ? gunToWorld(PO.butt.at, partZ(PO.butt.part)) : HV{h.eye.x, -h.eye.y, h.eyeZ}; }
            double a = stand * DEG, c = std::cos(a), sn = std::sin(a), rx = Wm.x - pv.x, ry = Wm.y - pv.y;
            HV R{pv.x + c * rx - sn * ry, pv.y + sn * rx + c * ry, Wm.z};
            upG[0] = T.x - R.x; upG[1] = T.y - R.y; upG[2] = T.z - R.z; upG[3] = stand; upG[5] = -10;
            // primed (or capped) brought down in front of you, the lock side turned up a little
            double in = g.longGun ? 120 : 70;
            primeG[0] = -in; primeG[1] = -(g.longGun ? 230 : 120); primeG[2] = -(g.longGun ? 110 : 60); primeG[3] = 12; primeG[5] = -25;
        }
        bool stood = false, primed = false;
        auto toStand = [&]() {
            if (stood) return;
            M.gunMove(upG); M.key(primed ? 0.5 : 0.7);
            stood = true; primed = false;
            if (bs) {
                M.leaveHold(H2);
                HandHold hb = M.onGun(H2, bs->part, {bs->at.x, bs->at.y}, std::atan2(g.muzzles[0].y - g.faces[0].y, g.muzzles[0].x - g.faces[0].x) / DEG, bs->at.z);
                M.fitted(H2, hb);
                M.moveTo(H2, hb);
            }
            M.leaveHold(W);
        };
        auto toPrime = [&]() {
            if (primed) return;
            M.gunMove(primeG); M.key(stood ? 0.5 : 0.4);
            primed = true; stood = false;
            M.leaveHold(W);
        };
        HandHold fetch = M.offGun(W, pouch->at);
        auto muzzleHand = [&](int ch, double above, double sideOff, double angAdd, double fist) {
            V2 mz = g.muzzles[ch], u = unit(sub(mz, g.faces[ch]));
            HandHold h = M.atPoint(W, g.barrels[ch], add(mz, mul(u, above)), g.barrelZ[ch] + sideOff, std::atan2(u.y, u.x) / DEG + angAdd);
            fistFingers(d, h, 1, fist);
            return h;
        };
        for (auto& st : steps) {
            int ch = std::clamp(st.chamber, 0, (int)g.muzzles.size() - 1);
            V2 mz = g.muzzles[ch], u = unit(sub(mz, g.faces[ch])), upv{u.y, -u.x};
            double zb = g.barrelZ[ch], ang = std::atan2(u.y, u.x) / DEG;
            double t0 = M.t;
            switch (st.kind) {
            case muzzle::Powder: {   // the flask's measure poured down the muzzle
                toStand();
                M.lookAt(mz, zb);
                M.moveTo(W, fetch); M.holding(W, "flask"); M.key(0.2);
                HandHold over = muzzleHand(ch, 50, 30, 90, 0.6);
                M.moveTo(W, over);
                HandHold tip = over; tip.twist = 70; M.hand(W) = tip; M.key(0.3);
                tip.dz += 3; M.hand(W) = tip; M.key(0.6, fmt("ml:powder:%d", ch).c_str());
                M.hand(W) = over; M.key(0.2);
                M.moveTo(W, fetch); M.holding(W, ""); M.key(0.1);
                break;
            }
            case muzzle::Paper: {   // a paper cartridge: torn open with the teeth, the powder in, the ball and paper after it
                if (!(g.pan && primed)) {
                    M.moveTo(W, fetch); M.holding(W, "paper"); M.key(0.2);
                    M.moveTo(W, M.offGun(W, mouth)); M.key(0.35);   // bitten open
                }
                toStand();
                M.lookAt(mz, zb);
                HandHold over = muzzleHand(ch, 40, 26, 90, 0.75);
                M.moveTo(W, over);
                HandHold tip = over; tip.twist = 80; M.hand(W) = tip; M.key(0.45);
                M.hand(W) = over; M.key(0.12);
                HandHold push = muzzleHand(ch, 10, 14, 90, 0.8);
                M.hand(W) = push; M.thumb(W, 30); M.key(0.2, fmt("ml:paper:%d", ch).c_str());
                M.thumb(W, 0); M.holding(W, "");
                break;
            }
            case muzzle::Ball: {   // a ball (in its patch) started into the muzzle with the thumb
                toStand();
                M.lookAt(mz, zb);
                M.moveTo(W, fetch); M.holding(W, "ball"); M.key(0.15);
                HandHold over = muzzleHand(ch, 18, 18, 90, 0.8);
                M.moveTo(W, over);
                HandHold push = over; push.at = sub(push.at, mul(u, 12));
                M.hand(W) = push; M.thumb(W, 32); M.key(0.22, fmt("ml:ball:%d", ch).c_str());
                M.thumb(W, 0); M.holding(W, "");
                M.hand(W) = over; M.key(0.1);
                break;
            }
            case muzzle::Ram: case muzzle::PullBall: {   // the ramrod: drawn, turned over, driven home in strokes, put back
                toStand();
                M.lookAt(mz, zb);
                double L = len(sub(mz, g.faces[ch])), Lr = L + 90, run = ch < (int)g.rodRun.size() ? g.rodRun[ch] : L * 0.8;
                V2 under = add(mz, mul(upv, -(g.boreDia * 0.5 + 9)));   // (the rod's pipes under the barrel)
                auto onRod = [&](V2 p, double zOff) {
                    HandHold h = M.atPoint(W, g.barrels[ch], p, zb + zOff, ang);
                    fistFingers(d, h, 1, 0.85);
                    return h;
                };
                const double zr = 12 + 4;   // (the palm beside the rod, its fingers round it)
                // drawn out of its pipes in two pulls
                M.moveTo(W, onRod(sub(under, mul(u, 12)), zr));
                M.holding(W, "rod+"); M.cur.rod = 0.04; M.key(0.12);
                M.hand(W) = onRod(add(under, mul(u, 0.4 * Lr)), zr); M.key(0.35);
                M.hand(W) = onRod(add(under, mul(u, 0.04 * Lr)), zr); M.cur.rod = 0.40; M.key(0.18);
                M.hand(W) = onRod(add(under, mul(u, 0.64 * Lr)), zr); M.key(0.4);
                // turned over, its head down into the muzzle
                HandHold fl = M.hand(W); fl.dz += 80; fl.twist = 40; M.hand(W) = fl; M.holding(W, "rodx"); M.cur.rod = 0.5; M.key(0.2);
                double above = std::min(stroke, 0.8 * Lr);
                M.hand(W) = onRod(add(mz, mul(u, above + 8)), zr); M.holding(W, "rod-"); M.cur.rod = (above + 8) / Lr; M.key(0.25);
                // in the bore: the head pushed down, the hand taking a new hold higher up after each stroke
                M.holding(W, "rodbore"); M.cur.rodCh = ch; M.cur.rod = 0; M.hand(W) = onRod(add(mz, mul(u, above)), zr); M.key(0.06);
                double in = 0;
                int guard = 0;
                while (in < run - 0.5 && guard++ < 40) {
                    double push = std::min(run - in, above - 45);
                    if (push < 12) { above = std::min(stroke, Lr - in - 20); M.hand(W) = onRod(add(mz, mul(u, above)), zr); M.key(0.16); continue; }
                    in += push; above -= push;
                    M.cur.rod = run > 0 ? in / run : 1; M.hand(W) = onRod(add(mz, mul(u, above)), zr); M.key(0.1 + push / 650);
                }
                // seated hard on the powder: two taps
                for (int q = 0; q < 2; q++) {
                    M.cur.rod = run > 0 ? (run - 14) / run : 1; M.hand(W) = onRod(add(mz, mul(u, above + 14)), zr); M.key(0.1);
                    M.cur.rod = 1; M.hand(W) = onRod(add(mz, mul(u, above)), zr);
                    M.key(0.09, q == 0 ? fmt(st.kind == muzzle::Ram ? "ml:ram:%d" : "ml:pull:%d", ch).c_str() : nullptr);
                }
                // drawn back out in pulls
                guard = 0;
                while (in > 0.5 && guard++ < 40) {
                    if (above > 120) { above = 45; M.hand(W) = onRod(add(mz, mul(u, above)), zr); M.key(0.15); }
                    double pull = std::min(in, stroke * 1.4);
                    in -= pull; above += pull;
                    M.cur.rod = run > 0 ? in / run : 0; M.hand(W) = onRod(add(mz, mul(u, above)), zr); M.key(0.1 + pull / 900);
                }
                M.holding(W, "rod-"); M.cur.rod = std::clamp(above / Lr, 0.0, 1.0); M.key(0.03);
                M.hand(W) = onRod(add(mz, mul(u, above + 30)), zr); M.key(0.1);
                fl = M.hand(W); fl.dz += 80; fl.twist = 40; M.hand(W) = fl; M.holding(W, "rodx"); M.cur.rod = 0.5; M.key(0.2);
                // back into its pipes
                M.hand(W) = onRod(add(under, mul(u, 0.64 * Lr)), zr); M.holding(W, "rod+"); M.cur.rod = 0.40; M.key(0.25);
                M.hand(W) = onRod(add(under, mul(u, 0.22 * Lr)), zr); M.key(0.3);
                M.hand(W) = onRod(add(under, mul(u, 0.58 * Lr)), zr); M.cur.rod = 0.04; M.key(0.16);
                M.hand(W) = onRod(add(under, mul(u, 0.0 * Lr)), zr); M.key(0.3);
                M.holding(W, ""); M.cur.rod = -1;
                HandHold off = M.hand(W); off.dz += 25; M.opened(W, off, 0.5); M.hand(W) = off; M.key(0.1);
                break;
            }
            case muzzle::Cap: {   // a cap pressed onto the nipple (or the pan primed from the flask or cartridge)
                toPrime();
                V2 np = st.chamber < (int)g.nipples.size() ? g.nipples[st.chamber] : g.faces[ch];
                M.lookAt(np, zb + 10);
                M.moveTo(W, fetch);
                M.holding(W, g.pan ? (paper ? "paper" : "flask") : "cap"); M.key(0.15);
                if (g.pan && paper) { M.moveTo(W, M.offGun(W, mouth)); M.key(0.35); }   // (bitten open: some of it for the pan)
                HandHold at = M.atPoint(W, g.barrels[ch], add(np, mul(upv, 14)), zb + 26, ang + 180);
                fistFingers(d, at, 1, 0.7);
                M.moveTo(W, at);
                if (g.pan) { HandHold tip = at; tip.twist = 60; M.hand(W) = tip; M.key(0.3); }
                M.thumb(W, 30); M.key(0.18, fmt("ml:cap:%d", st.chamber).c_str());
                M.thumb(W, 0); M.key(0.1);
                if (g.pan) { M.hand(W) = at; M.key(0.15); M.thumb(W, 35); M.key(0.12); M.thumb(W, 0); }   // (the pan's cover shut)
                if (!(g.pan && paper)) M.holding(W, "");
                break;
            }
            case muzzle::Cock: {   // the thumb draws the hammer (or the cock) back; a wheel lock is wound with its spanner
                if (stood) { M.gunBack(); M.key(0.5); stood = false; }
                M.hand(W) = M.hold(W); M.grip(W) = false; M.key(0.3);
                if (g.lock == "wheel") { HandHold w = M.hold(H2); M.hand(H2) = w; M.key(0.2); for (int q = 0; q < 3; q++) { HandHold s2 = M.hand(W); s2.twist = 50; M.hand(W) = s2; M.key(0.3); M.hand(W) = M.hold(W); M.key(0.25); } }
                M.thumb(W, 40); M.key(0.2, "ml:cock");
                M.thumb(W, 0); M.key(0.1);
                break;
            }
            case muzzle::Flint: {   // a new flint screwed into the cock's jaws
                toPrime();
                M.lookAt(g.nipples.empty() ? g.faces[0] : g.nipples[0], zb + 10);
                M.moveTo(W, fetch); M.key(0.3);
                HandHold at = M.atPoint(W, g.barrels[ch], add(g.nipples.empty() ? g.faces[0] : g.nipples[0], mul(upv, 24)), zb + 26, ang + 180);
                fistFingers(d, at, 1, 0.7);
                M.moveTo(W, at);
                for (int q = 0; q < 4; q++) { HandHold s2 = at; s2.twist = 45; M.hand(W) = s2; M.key(0.35); M.hand(W) = at; M.key(0.3); }
                M.key(0.1, "ml:flint");
                break;
            }
            }
            M.padTo(t0, st.dur);
        }
        M.holding(W, "");
        M.lookAway();
        if (stood || primed) { M.gunBack(); M.key(0.5); }
        M.hand(W) = M.hold(W); M.grip(W) = false; M.key(0.3);
        M.backToHold(H2);
        break;
    }
    // ---------------------------------------------------------------- (0.10.41) a belt laid in the tray
    case BELT: {
        const Spot* box = P.spot("box");
        const Spot* tray = P.spot("tray");
        int W = 1;   // the other hand lays the belt; the firing hand stays on the grip
        tipGun(M, LOAD);
        double tip[6] = {-60, 30, -40, 0, 0, P.set("tip", 15)};
        M.gunMove(tip);
        M.lookAt({tray->at.x, tray->at.y}, tray->at.z);
        M.leaveHold(W);
        V2 up{g.dir.y, -g.dir.x};
        if (!g.cover.empty()) {   // the cover lifted on its hinge
            HandHold c = M.onGun(W, g.cover, g.coverGrab, 0, 6);
            M.opened(W, c, 0.3);
            HandHold in = c; in.dz += 25;
            M.moveTo(W, in);
            M.fitted(W, c); M.hand(W) = c; M.grip(W) = true; M.key(0.12);
            V2 r = sub(g.coverGrab, g.coverHinge);
            double an = -75 * DEG;   // (up and back over the hinge)
            V2 open = add(g.coverHinge, V2{std::cos(an) * r.x - std::sin(an) * r.y, std::sin(an) * r.x + std::cos(an) * r.y});
            M.hand(W).at = open; M.key(0.3);
            M.grip(W) = false; HandHold off = M.hand(W); off.dz += 25; M.opened(W, off, 0.4); M.hand(W) = off; M.key(0.1);
        }
        M.moveTo(W, M.offGun(W, box->at)); M.holding(W, "belt"); M.key(0.25);
        HandHold lay = M.onGun(W, g.mag, {tray->at.x, tray->at.y}, 0, tray->at.z + 4);
        fistFingers(d, lay, -1, 0.6);
        HandHold above = lay; above.at = add(above.at, mul(up, 30)); above.dz += 20;
        M.moveTo(W, above);
        M.hand(W) = lay; M.key(0.2, "loadfill");
        HandHold pulled = lay; pulled.dz += 40; M.hand(W) = pulled; M.key(0.25);   // drawn across, the first round against its stop
        M.holding(W, "");
        if (!g.cover.empty()) {
            V2 r = sub(g.coverGrab, g.coverHinge);
            double an = -75 * DEG;
            V2 open = add(g.coverHinge, V2{std::cos(an) * r.x - std::sin(an) * r.y, std::sin(an) * r.x + std::cos(an) * r.y});
            HandHold c = M.onGun(W, g.cover, open, 0, 6); M.fitted(W, c);
            M.moveTo(W, c); M.grip(W) = true; M.key(0.08);
            M.hand(W).at = add(g.coverGrab, mul(up, -1.5)); M.key(0.22);   // slapped shut
            M.grip(W) = false; HandHold off = M.hand(W); off.dz += 25; M.opened(W, off, 0.4); M.hand(W) = off; M.key(0.1);
        }
        M.lookAway();
        if (g.action) { M.workAction(g.worker, ak, false); }
        M.gunBack();
        M.backToHold(g.worker);
        if (g.worker != W) M.backToHold(W);
        break;
    }
    // ---------------------------------------------------------------- (0.10.41) the jam drills
    case SWEEP: {   // a stovepipe: the case standing up in the port swept away, then racked
        double tipDeg = P.set("tip", 35);
        int k = worker;
        double rollG[6] = {-30, 20, -20, 0, 0, tipDeg};
        M.gunMove(rollG);
        M.lookAt(g.port, g.gunMid);
        M.leaveHold(k);
        V2 up{g.dir.y, -g.dir.x};
        HandHold a0 = M.onGun(k, g.portPart, add(add(g.port, mul(g.dir, 50)), mul(up, 30)), 0, 10);
        M.opened(k, a0, 0.6);
        M.moveTo(k, a0);
        HandHold a1 = a0; a1.at = add(g.port, mul(up, 6)); a1.dz = 2;
        M.hand(k) = a1; M.key(0.09, "knock");
        HandHold a2 = a0; a2.at = add(sub(g.port, mul(g.dir, 70)), mul(up, 40)); a2.dz = 30;
        M.hand(k) = a2; M.key(0.1);
        M.workAction(k, ak == PULL ? PULL : RACK, false);
        M.lookAway();
        M.gunBack();
        M.backToHold(k);
        break;
    }
    case CLEAR: {   // a double feed: lock the action back, strip the magazine out, rack it clear, a fresh magazine in, rack
        const Spot* base = P.spot("base");
        const Spot* pouch = P.spot("pouch");
        int times = (int)std::lround(P.set("times", 3));
        double tipDeg = P.set("tip", 30);
        double rollG[6] = {-50, 30, -40, 0, 0, tipDeg};
        M.gunMove(rollG);
        M.lookAt(g.port, g.gunMid);
        bool lock = g.holdOpen && ak != SWING && ak != BOLT;
        // locked open by its catch, or held open by the working hand while the other strips the magazine (a hand that
        // has to do both strips it with the action shut)
        bool holdIt = !lock && worker != loader && ak != SWING;
        if (lock || holdIt) {
            M.takeAction(worker, ak);
            M.openAction(worker, ak, lock ? "lockback" : nullptr);
            if (lock) {
                M.grip(worker) = false; M.cur.turn = -1;
                HandHold off = M.hand(worker); off.dz += 20; M.opened(worker, off, 0.4); M.hand(worker) = off; M.key(0.1);
            }
        }
        // the magazine ripped out (the catch pressed by the firing thumb)
        double ang = std::atan2(g.magOut.y, g.magOut.x) / DEG;
        {
            M.leaveHold(loader);
            HandHold on = M.onGun(loader, g.mag, {base->at.x, base->at.y}, ang, base->at.z);
            M.fitted(loader, on);
            M.moveTo(loader, on);
            if (!g.magRelease.empty()) { M.thumb(0, 30); M.key(0.1, "press:magrelease"); }
            M.key(0.08, g.magRelease.empty() ? "dropmag" : "dropmag;unpress:magrelease");
            M.thumb(0, 0);
            HandHold out = on; out.at = add(out.at, mul(g.magOut, 90)); out.dz += 30;
            M.hand(loader) = out; M.key(0.14);
            M.opened(loader, out, 0.6); M.hand(loader) = out; M.key(0.08);   // dropped
        }
        // shut again (whatever was stuck in it shaken loose), then racked clear
        if (lock) { M.retakeOpen(worker, ak, "release;knock"); M.closeAction(worker, ak, ak == RACK); }
        else if (holdIt) { M.key(0.05, "knock"); M.closeAction(worker, ak, ak == RACK); }
        for (int i = 0; i < times; i++) {
            M.takeAction(worker, ak);
            M.openAction(worker, ak);
            M.key(0.05, "knock");
            M.closeAction(worker, ak, ak == RACK);
        }
        // a fresh magazine in, and racked to chamber a round
        HandHold on = M.onGun(loader, g.mag, {base->at.x, base->at.y}, ang, base->at.z);
        M.fitted(loader, on);
        HandHold fetch = M.offGun(loader, pouch->at);
        for (int dg = 0; dg < DIGIT_COUNT; dg++) fetch.digits[dg] = on.digits[dg];
        fetch.digitsSet = true;
        M.moveTo(loader, fetch); M.key(0.1);
        HandHold lined = on; lined.at = add(lined.at, mul(g.magOut, 45)); lined.dz += 15;
        M.lookAt(g.magBase, g.gunMid);
        M.moveTo(loader, lined, 0.05);
        M.hand(loader) = on; M.key(0.16, "freshmag");
        HandHold tapd = on; tapd.at = add(tapd.at, mul(g.magOut, 22)); M.opened(loader, tapd, 0.5);
        M.hand(loader) = tapd; M.key(0.08); M.hand(loader) = on; M.key(0.06);
        HandHold away = on; away.dz += 25; M.opened(loader, away, 0.4); M.hand(loader) = away; M.key(0.1);
        if (loader != worker) M.backToHold(loader);
        M.workAction(worker, ak, false);
        M.lookAway();
        M.gunBack();
        M.backToHold(worker);
        if (worker == loader) {} else M.hand(loader) = M.hold(loader);
        break;
    }
    case PUSH: {   // stopped short: the heel of the hand drives it home
        int k = worker;
        M.lookAt(M.grabAt(), g.gunMid);
        M.leaveHold(k);
        HandHold h = M.onGun(k, g.part, sub(M.grabAt(), mul(g.dir, 8)), M.angleFor(ak), M.grabDz());
        M.opened(k, h, 0.3);
        HandHold in = h; in.dz += P.set("lift", 25);
        M.moveTo(k, in);
        M.hand(k) = h; M.grip(k) = true; M.key(0.08);
        M.hand(k).at = add(M.grabAt(), mul(g.dir, 2.5)); M.key(0.12);   // shoved home against its stop
        M.grip(k) = false; HandHold off = M.hand(k); off.dz += 25; M.opened(k, off, 0.4); M.hand(k) = off; M.key(0.1);
        M.lookAway();
        M.backToHold(k);
        break;
    }
    case ROD: {   // a rod run down the bore from the muzzle: a stuck bullet or case knocked out the back
        const Spot* pouch = P.spot("pouch");
        if (g.muzzles.empty()) break;
        V2 mz = g.muzzles[0], u = unit(sub(mz, g.faces[0]));
        double zb = g.barrelZ.empty() ? 0 : g.barrelZ[0], angB = std::atan2(u.y, u.x) / DEG;
        bool lock = g.holdOpen && ak != SWING && ak != BOLT;
        bool stays = lock || ak == SWING;   // (left open by a catch, or swung open; else the working hand holds it open)
        M.takeAction(worker, ak);
        M.openAction(worker, ak, lock ? "lockback" : nullptr);
        int R2 = 1;   // the hand that runs the rod
        if (stays) {
            M.grip(worker) = false; M.cur.turn = -1;
            HandHold off = M.hand(worker); off.dz += 20; M.opened(worker, off, 0.4); M.hand(worker) = off; M.key(0.1);
            if (worker == 0) M.backToHold(0);
        } else R2 = worker == 1 ? 0 : 1;
        M.leaveHold(R2);
        M.lookAt(mz, zb);
        M.moveTo(R2, M.offGun(R2, pouch->at)); M.holding(R2, "rod+"); M.cur.rod = 0.8; M.key(0.3);
        double Lr = g.boreLen + 90, run = std::max(1.0, g.boreLen - 4);
        auto onRod = [&](V2 p) { HandHold h = M.atPoint(R2, g.barrels[0], p, zb + Maker::sideOf(R2) * 16, angB); fistFingers(d, h, Maker::sideOf(R2), 0.85); return h; };
        double above = std::min(300.0, 0.8 * Lr);
        M.moveTo(R2, onRod(add(mz, mul(u, above + 8)))); M.holding(R2, "rod-"); M.cur.rod = (above + 8) / Lr; M.key(0.2);
        M.holding(R2, "rodbore"); M.cur.rodCh = 0; M.cur.rod = 0; M.hand(R2) = onRod(add(mz, mul(u, above))); M.key(0.06);
        double in = 0; int guard = 0;
        while (in < run - 0.5 && guard++ < 40) {
            double push = std::min(run - in, above - 45);
            if (push < 12) { above = std::min(300.0, Lr - in - 20); M.hand(R2) = onRod(add(mz, mul(u, above))); M.key(0.16); continue; }
            in += push; above -= push;
            M.cur.rod = in / run; M.hand(R2) = onRod(add(mz, mul(u, above))); M.key(0.12 + push / 500, in >= run - 0.5 ? "unsquib" : nullptr);
        }
        while (in > 0.5 && guard++ < 80) {
            if (above > 120) { above = 45; M.hand(R2) = onRod(add(mz, mul(u, above))); M.key(0.15); }
            double pull = std::min(in, 380.0);
            in -= pull; above += pull;
            M.cur.rod = in / run; M.hand(R2) = onRod(add(mz, mul(u, above))); M.key(0.1 + pull / 900);
        }
        M.holding(R2, "rod-"); M.cur.rod = std::clamp(above / Lr, 0.0, 1.0); M.key(0.03);
        M.moveTo(R2, M.offGun(R2, pouch->at)); M.holding(R2, ""); M.cur.rod = -1; M.key(0.15);
        M.lookAway();
        if (stays) M.retakeOpen(worker, ak, lock ? "release" : nullptr);
        M.closeAction(worker, ak, ak == RACK);
        M.backToHold(worker);
        M.backToHold(R2);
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
            if (g.cylinder) return "A revolving cylinder: R fills its chambers.";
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
    // (0.10.41) what the new moves will do with this gun
    if (P.kind == CYL) s += g.cylN > 0 ? fmt(" (%d chambers.)", g.cylN) : "";
    if ((P.kind == FRONT || P.kind == MUZZLE) && !g.loadSteps.empty()) {
        double t = 0;
        for (auto& st : g.loadSteps) t += st.dur;
        s += fmt(" (%d steps, at least %.0f seconds.)", (int)g.loadSteps.size(), t);
    }
    if (P.kind == MUZZLE && g.pan) s += " The pan is primed from the flask (or the paper cartridge) before the ball goes down.";
    if (P.kind == BELT && !g.cover.empty()) s += " The cover is lifted first.";
    if ((P.kind == MAG || P.kind == CLEAR) && !g.magRelease.empty()) s += " The firing thumb presses the magazine catch.";
    if (P.kind == MAG && slot == "reload_empty" && !g.slideStop.empty() && g.holdOpen) s += " The thumb drops the slide with its stop.";
    return s;
}

}  // namespace moves
