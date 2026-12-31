// Ammunition (0.10.31): powders, case materials, bad loads and guns that give way. See ammo.hpp.
#include "ammo.hpp"
#include "solver.hpp"
#include <algorithm>
#include <cmath>
#include <cstdio>

namespace ammo {

static const double PI = 3.14159265358979;

const std::vector<Powder>& powders() {
    // id, name, blurb, strength, durK, falloff, burnR, fouling, heatK, flashK, smoke, wear
    static const std::vector<Powder> P = {
        {"", "Standard", "Modern smokeless powder, as every round has had until now. Its velocity is what you typed, whatever the barrel.",
         1.00, 1.00, 2.0, 0.0, 0.00, 1.00, 1.0, 0.00, 0.0},
        {"black", "Black powder", "The old powder: much weaker for its weight, clouds of white smoke and sparks, and a sticky fouling that builds up shot by shot until the action drags. Clean it.",
         0.55, 1.50, 2.6, 0.50, 1.00, 0.80, 1.6, 1.00, 0.2},
        {"fast", "Fast smokeless (pistol)", "Burns almost at once: all its push is spent near the chamber, so a short barrel loses little and a long one gains little. A port far down the bore sees less gas.",
         1.00, 0.75, 3.0, 0.35, 0.06, 0.90, 0.8, 0.05, 1.0},
        {"medium", "Medium smokeless", "In between: a usual rifle or carbine powder.",
         1.00, 1.00, 2.0, 0.70, 0.05, 1.00, 1.0, 0.05, 1.0},
        {"slow", "Slow smokeless (magnum)", "Keeps pushing the whole way down a long barrel for the most speed; in a short one it's still burning as it leaves, with a big flash and less speed. A far gas port sees more gas.",
         1.00, 1.30, 1.3, 1.40, 0.05, 1.10, 1.4, 0.05, 1.2},
        {"cordite", "Cordite", "Sticks of old double-base propellant: burns hot, heats the barrel faster and wears the bore out.",
         1.05, 1.15, 1.6, 1.00, 0.08, 1.40, 1.2, 0.08, 3.0},
    };
    return P;
}
int powderIndex(const std::string& id) {
    const auto& P = powders();
    for (size_t i = 0; i < P.size(); i++) if (id == P[i].id) return (int)i;
    return 0;
}
const Powder& powderOf(const std::string& id) { return powders()[powderIndex(id)]; }

const std::vector<CaseMat>& caseMats() {
    static const std::vector<CaseMat> C = {
        {"", "Brass", "Springs back after the shot and lets go of the chamber: the easiest to extract.", 1.0, 1.0, 0xD9A441FFu},
        {"steel", "Steel", "Cheap and strong, but it doesn't spring back like brass: it grips the chamber, and an action that pulls it early tears the rim off.", 1.6, 1.3, 0x7C8076FFu},
        {"copper", "Copper", "Soft: it swells into the chamber and sticks, and its walls hold less.", 1.9, 0.7, 0xB8673EFFu},
        {"aluminum", "Aluminium", "Light and weak: fine for gentle pistol rounds, splits under rifle pressure.", 1.3, 0.6, 0xB9BEC6FFu},
    };
    return C;
}
int caseMatIndex(const std::string& id) {
    const auto& C = caseMats();
    if (id == "brass") return 0;
    for (size_t i = 0; i < C.size(); i++) if (id == C[i].id) return (int)i;
    return 0;
}
const CaseMat& caseMatOf(const std::string& id) { return caseMats()[caseMatIndex(id)]; }

bool hasCase(const Cartridge& c) { return !c.burnsAway(); }
bool checked(const Cartridge& c) { return !(c.rocket() || c.kind == "recoilless" || c.kind == "muzzle" || c.bb()); }
double caseVolume(const Cartridge& c) { return PI / 4 * c.baseDia * c.baseDia * std::max(1.0, c.caseLen); }
static double boreDia(const Cartridge& c) { return c.kind == "shotshell" ? c.baseDia * 0.92 : c.bulletDia; }
// (measured against published maximum pressures: 9 mm 232 / 235 MPa, 5.56 389 / 380, .50 BMG 366 / 380, .45 134 / 148,
// 7.62x39 383 / 355, .38 Special 125 / 117)
// A factory load is within its own limits whatever the estimate says (the estimate runs high for cannon rounds, whose long
// barrels get more from their pressure: a 37 mm shot came out at 842 MPa against a real 340), so it's held to 420.
// Rimfire, shotgun and paper rounds are loaded far below what their case volume suggests (thin rims, hulls, black powder;
// a .22's quoted velocity is from a rifle-length barrel): scaled to their published figures (.22 LR 163 / 165 MPa,
// 12 gauge slug 83 / 79).
static double kindK(const Cartridge& c) { return c.kind == "rimfire" ? 0.52 : c.kind == "shotshell" ? 0.75 : c.kind == "paper" ? 0.45 : 1.0; }
double usualPressureMPa(const Cartridge& c) { return std::min(420.0, kindK(c) * 712 * c.energy() / std::max(1.0, caseVolume(c))); }
double pressureMPa(const Cartridge& c) { return usualPressureMPa(c) * std::pow(std::clamp(c.load, 0.3, 2.0), 1.5); }
static const double R0 = 4.0;   // bore volume / case volume a round's typed velocity is for
double usualBarrelMM(const Cartridge& c) {
    double a = PI / 4 * boreDia(c) * boreDia(c);
    return a > 0 ? R0 * caseVolume(c) / a + c.caseLen : 0;
}
static double ratioOf(const Cartridge& c, double barrelMM) {
    double a = PI / 4 * boreDia(c) * boreDia(c);
    return std::max(0.05, (barrelMM - c.caseLen) * a / std::max(1.0, caseVolume(c)));
}
static double work(const Powder& p, double R) {   // share of its energy the bullet gets by the time it's R down the bore
    double b = p.burnR > 0 ? 1 - std::exp(-R / p.burnR) : 1;
    double g = 1 - std::pow(1 + R, -0.25);
    return b * g;
}
double barrelFactor(const Cartridge& c, double barrelMM) {
    const Powder& p = powderOf(c.powder);
    if (!p.id[0] || barrelMM <= 0) return 1;   // standard powder: as typed in any barrel (older rounds)
    return std::clamp(std::sqrt(work(p, ratioOf(c, barrelMM)) / work(p, R0)), 0.2, 1.8);
}
double unburnt(const Cartridge& c, double barrelMM) {
    const Powder& p = powderOf(c.powder);
    if (p.burnR <= 0 || barrelMM <= 0) return 0;
    return std::exp(-ratioOf(c, barrelMM) / p.burnR);
}
double velocityIn(const Cartridge& c, double barrelMM) {
    return c.velocity * std::sqrt(std::clamp(c.load, 0.3, 2.0)) * barrelFactor(c, barrelMM);
}
double flashK(const Cartridge& c, double barrelMM) { return powderOf(c.powder).flashK * (1 + 2 * unburnt(c, barrelMM)); }
double caseHoldsMPa(const Cartridge& c) { return 700 * caseMatOf(c.caseMat).strength * std::clamp(c.wall, 0.5, 2.0); }
double primerHoldsMPa(const Cartridge& c) {   // (a primer is made for its round: a factory load never blows through it)
    return std::max(c.kind == "rimfire" ? 260.0 : c.kind == "shotshell" ? 200.0 : 470.0, 1.1 * usualPressureMPa(c));
}
double splitChance(const Cartridge& c) {
    if (!checked(c) || !hasCase(c)) return 0;
    return std::clamp((pressureMPa(c) / caseHoldsMPa(c) - 0.6) / 0.5, 0.0, 0.9);
}
double squibChance(const Cartridge& c) { return checked(c) ? std::clamp((0.62 - c.load) / 0.25, 0.0, 0.95) : 0; }
double pierceChance(const Cartridge& c) {
    if (!checked(c) || c.kind == "caseless") return 0;
    double h = primerHoldsMPa(c);
    return std::clamp((pressureMPa(c) - h) / (0.4 * h), 0.0, 0.9);
}
double burstsAtMPa(const std::string& m) { return materialStrengthMPa(m) * 0.9; }
double crackSpeed(const std::string& m) { return 30 * std::sqrt(std::max(1.0, materialStrengthMPa(m)) / 900); }
double ruptureIndex(const Cartridge& c, double gapMM) {
    double web = 0.35 * c.headDia() * caseMatOf(c.caseMat).strength * std::clamp(c.wall, 0.5, 2.0);
    return pressureMPa(c) / 250 * std::max(0.0, gapMM) / std::max(0.5, web);
}

std::vector<std::string> warnings(const Cartridge& c) {
    std::vector<std::string> w;
    if (!checked(c)) return w;
    char b[200];
    if (double q = squibChance(c); q > 0) { std::snprintf(b, sizeof b, "So little powder the bullet may stop in the bore (%.0f%% of shots). The next shot would burst the barrel.", q * 100); w.push_back(b); }
    if (double q = pierceChance(c); q > 0) { std::snprintf(b, sizeof b, "Hot enough to blow through primers (%.0f%% of shots): each marks the firing pin.", q * 100); w.push_back(b); }
    if (double q = splitChance(c); q > 0) { std::snprintf(b, sizeof b, "The case walls may split (%.0f%% of shots) and stick in the chamber.", q * 100); w.push_back(b); }
    double P = pressureMPa(c);
    if (P > burstsAtMPa("steel")) { std::snprintf(b, sizeof b, "%.0f MPa is more than a steel chamber holds: it will burst the gun.", P); w.push_back(b); }
    else if (P > burstsAtMPa("alloy")) { std::snprintf(b, sizeof b, "Only a steel or titanium chamber holds %.0f MPa.", P); w.push_back(b); }
    return w;
}

// ---------------------------------------------------------------- in the simulation
using namespace sim;
static double roll(Sim& S) {
    S.ammoRng ^= S.ammoRng << 13; S.ammoRng ^= S.ammoRng >> 17; S.ammoRng ^= S.ammoRng << 5;
    return (S.ammoRng & 0xFFFFFF) / 16777216.0;
}
static double barrelOf(const Sim& S) {   // the swapped-in chamber's barrel, face to muzzle (mm); 0: none drawn
    const BreechDef& br = S.design.breech;
    int k = S.cur;
    V2 f = k == 0 ? br.face : br.more[k - 1].face, m = k == 0 ? br.muzzle : br.more[k - 1].muzzle;
    bool has = k == 0 ? br.hasMuzzle : br.more[k - 1].hasMuzzle;
    return has ? std::hypot(m.x - f.x, m.y - f.y) : 0;
}
static std::string matName(const std::string& m) {
    std::string n = materialOf(m).name;
    if (!n.empty() && n[0] >= 'A' && n[0] <= 'Z') n[0] = (char)(n[0] - 'A' + 'a');
    return n;
}
static void count(Sim& S, Malf m) { S.malfCount[(int)m]++; S.events.push_back({Ev::Malfunction, S.t}); }

void wreck(Sim& S, int malf, const std::string& why) {
    if (!S.wrecked.empty()) return;
    S.wrecked = why; S.wreckMalf = malf;
    S.malf = (Malf)malf;
    count(S, (Malf)malf);
    S.events.push_back({Ev::Broke, S.t});
}

void onShot(Sim& S) {
    const Cartridge& c = S.design.breech.cart;
    S.breechPeak = 0; S.crackArmed = false; S.squibShot = false; S.ruptureI = 0;
    if (S.boreBlocked) {   // a bullet already stuck in the bore: this one has nowhere to go
        S.boreBlocked = false;
        wreck(S, (int)Malf::Burst, "A round was fired into the bullet stuck in the bore (a squib): the barrel burst.");
        return;
    }
    if (!checked(c)) return;
    const Powder& p = powderOf(c.powder);
    double load = std::clamp(c.load, 0.3, 2.0);
    double L = barrelOf(S);
    double vk = velocityIn(c, L) / std::max(1.0, c.velocity);
    if (vk != 1) S.shotPower *= vk;
    S.barrelC += S.barrelPer * (p.heatK * load - 1);
    S.fouling += p.fouling * load;
    S.boreWear += p.wear * load * load;
    if (roll(S) < squibChance(c)) {   // too little powder: it pops, and the bullet stops somewhere down the bore
        S.squibShot = true; S.boreBlocked = true;
        S.shotPower *= 0.12;
        S.malf = Malf::Squib; count(S, Malf::Squib);
        return;
    }
    double P = pressureMPa(c);
    if (S.CH && S.CH->d) {
        const std::string& m = S.CH->d->material;
        double holds = burstsAtMPa(m);
        if (P > holds) {
            char b[240];
            std::snprintf(b, sizeof b, "The chamber burst: about %.0f MPa is more than %s holds (about %.0f).", P, matName(m).c_str(), holds);
            wreck(S, (int)Malf::Burst, b);
            return;
        }
    }
    if (hasCase(c) && roll(S) < pierceChance(c)) { S.pinDamage++; count(S, Malf::PiercedPrimer); }
    if (hasCase(c) && roll(S) < splitChance(c)) {
        S.caseStuck = std::max(S.caseStuck, 1); S.stuckWhy = (int)Malf::SplitCase;
        S.shotPower *= 0.95;
        count(S, Malf::SplitCase);
    }
}

bool strikeFails(Sim& S) {
    if (S.pinDamage <= 0) return false;
    return roll(S) < std::min(0.4, 0.015 * S.pinDamage);   // (a few pierced primers hardly tell; dozens wear the pin's tip away)
}

void pressureEnd(Sim& S, int, double gapMM, double openMM) {
    const Cartridge& c = S.design.breech.cart;
    if (!checked(c) || !hasCase(c) || !S.wrecked.empty() || S.squibShot) return;
    double I = ruptureIndex(c, gapMM) * S.powerScale * S.shotPower;
    S.ruptureI = I;
    if (I < 0.8) return;
    if (I < 1.2) {
        if (roll(S) < (I - 0.8) / 0.4 * 0.7 && S.stuckWhy != (int)Malf::SplitCase) {
            S.caseStuck = std::max(S.caseStuck, 1); S.stuckWhy = (int)Malf::SplitCase;
            count(S, Malf::SplitCase);
        }
        return;
    }
    if (I < 3) {
        S.caseStuck = 2; S.stuckWhy = (int)Malf::CaseRupture;
        count(S, Malf::CaseRupture);
        if (roll(S) < (I - 1.2) / 1.8) {
            char b[240];
            std::snprintf(b, sizeof b, "The breech opened %.1f mm before the pressure dropped: the case head blew out into the action and cracked it.", openMM);
            wreck(S, (int)Malf::Cracked, b);
        }
        return;
    }
    char b[240];
    std::snprintf(b, sizeof b, "The breech was %.1f mm open while the pressure was still high: the case blew apart and so did the gun.", openMM);
    wreck(S, (int)Malf::Burst, b);
}

bool slips(Sim& S, double pressureLeft) {
    const Cartridge& c = S.design.breech.cart;
    if (!hasCase(c)) { S.caseStuck = 0; S.stuckWhy = 0; return false; }
    if (S.caseStuck > 0) { S.caseStuck--; return true; }
    const CaseMat& cm = caseMatOf(c.caseMat);
    double f = std::min(S.fouling, 80.0);
    if (cm.stick <= 1 && f <= 0) { S.stuckWhy = 0; return false; }   // clean brass: as always
    // a case that grips harder than brass, or a fouled chamber, holds on to it: worst while the pressure still swells
    // it against the walls (an action that opens early). Measured on the examples (20 rounds): steel cases in the
    // blowback pistol 3 stuck, copper 8, the locked (tilting) pistol 3 with steel; black powder 6 of 30 in the blowback,
    // none in 30 in the tilting pistol
    double pl = std::clamp(pressureLeft, 0.0, 1.0);
    double p = (cm.stick - 1) * (0.15 + 0.45 * pl) + 0.012 * f * (0.3 + 0.7 * pl) - 0.05;
    if (roll(S) < std::clamp(p, 0.0, 0.9)) { S.stuckWhy = (int)Malf::FailureToEject; return true; }
    S.stuckWhy = 0;
    return false;
}

void breechSpeed(Sim& S, double v) {
    if (!S.wrecked.empty() || !S.BR || !S.BR->d) return;
    const Body& R = S.BR->root ? *S.BR->root : *S.BR;
    const std::string& m = R.d ? R.d->material : S.BR->d->material;
    double crack = crackSpeed(m);
    if (v > S.breechPeak) S.breechPeak = v;
    if (S.breechPeak > crack) S.crackArmed = true;
    if (S.crackArmed && v < 0.35 * S.breechPeak) {   // it stopped hard against something
        char b[240];
        std::snprintf(b, sizeof b, "The breech hit its stop at %.0f m/s and cracked (%s takes about %.0f).", S.breechPeak, matName(m).c_str(), crack);
        wreck(S, (int)Malf::Cracked, b);
    }
}

void clean(Sim& S) { S.fouling = 0; }
bool knockOut(Sim& S) {
    if (!(S.spent && (S.stuckWhy != 0 || S.caseStuck > 0))) return false;
    S.spent = false; S.gripped = false; S.caseStuck = 0; S.stuckWhy = 0;
    return true;
}
void clearBore(Sim& S) { S.boreBlocked = false; }

std::string state(const Sim& S) {
    std::string s;
    char b[160];
    if (S.fouling >= 1) { std::snprintf(b, sizeof b, "Fouling %.0f (the action drags %.0f%% more)", S.fouling, 1.2 * std::min(S.fouling, 80.0)); s += b; }
    if (S.pinDamage > 0) { std::snprintf(b, sizeof b, "%sFiring pin marked by %d pierced primer%s", s.empty() ? "" : "\n", S.pinDamage, S.pinDamage == 1 ? "" : "s"); s += b; }
    if (S.boreWear >= 50) { std::snprintf(b, sizeof b, "%sBore worn (%.0f)", s.empty() ? "" : "\n", S.boreWear); s += b; }
    if (S.boreBlocked) s += std::string(s.empty() ? "" : "\n") + "A bullet is stuck in the bore";
    return s;
}

}  // namespace ammo
