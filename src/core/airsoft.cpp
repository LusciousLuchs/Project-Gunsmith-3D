// Airsoft (0.10.42): see airsoft.hpp.
#include "airsoft.hpp"
#include "solver.hpp"
#include <algorithm>
#include <cmath>

namespace air {
using namespace sim;
static const double PI = 3.14159265358979323846;

bool isAir(const BreechDef& b) { return b.air.on && b.cart.bb(); }
bool isAir(const Design& d) { return isAir(d.breech); }
double barrelMM(const Design& d) {
    const BreechDef& br = d.breech;
    double L = br.hasMuzzle && br.hasFace ? std::hypot(br.muzzle.x - br.face.x, br.muzzle.y - br.face.y) : 0;
    return L > 5 ? L : 100;
}
// Vapour pressure (absolute, bar). Propane by its Antoine fit (NIST; green gas is propane with a little silicone oil,
// about 8% lower); CO2 by Clausius-Clapeyron through 34.8 bar at 0 C and 57.3 at 20, up to its critical point.
double gasBar(const AirDef& a, double tempC) {
    if (a.gas == "hpa") return std::clamp(a.hpaBar, 1.0, 25.0);
    double T = std::clamp(tempC, -40.0, 45.0) + 273.15, abs;
    if (a.gas == "co2") abs = std::min(73.8, 57.3 * std::exp(1996.0 * (1 / 293.15 - 1 / T)));
    else abs = 0.92 * std::pow(10.0, 4.53678 - 1149.36 / (T + 24.906));
    return std::max(0.0, abs - 1);
}
double gasPerShot(const AirDef& a) {
    double v = std::clamp(a.valve, 0.3, 3.0);
    if (a.gas == "co2") return 0.25 * v;
    if (a.gas == "hpa") return 0;
    return 0.10 * v * (1 + std::clamp(a.blowback, 0.0, 30.0) / 30);   // (a blowback piston takes its own gas too)
}
double gasFill(const AirDef& a) {
    if (a.gas == "hpa") return 0;
    if (a.gasGrams > 0) return a.gasGrams;
    return a.gas == "co2" ? 12 : 25 * gasPerShot(a);   // (a green gas magazine holds about 25 shots' worth)
}
double coolPerShot(const AirDef& a) {
    if (a.gas == "hpa") return 0;
    // the liquid boils to make each shot's gas: propane 356 J/g, CO2 about 150 J/g near room temperature, out of the
    // magazine and the liquid in it (about 90 J/K that keeps up)
    return gasPerShot(a) * (a.gas == "co2" ? 150.0 : 356.0) / 90.0;
}
double cylinderCC(const Design& d) {
    const AirDef& a = d.breech.air;
    if (a.cylinder > 0) return a.cylinder;
    return 1.8 * PI / 4 * (BORE / 10) * (BORE / 10) * barrelMM(d) / 10;
}
double volumeRatio(const Design& d) {
    double vb = PI / 4 * (BORE / 10) * (BORE / 10) * barrelMM(d) / 10;
    return vb > 0 ? cylinderCC(d) / vb : 1.8;
}
// too little air for the barrel: the BB is still in it when the piston stops, and slows (a vacuum behind it); a lot
// too much: the piston slams the head, and some is wasted
double pistonEff(double r) {
    if (r <= 0) return 0;
    if (r < 1.8) return std::pow(r / 1.8, 0.8);
    return 1 / (1 + 0.15 * std::log(r / 1.8));
}
double joules(const Design& d, const Cartridge& c, double tempC) {
    const AirDef& a = d.breech.air;
    double m = std::max(0.05, c.bulletMass);
    if (a.power == "gas") {
        // the valve lets out a charge worth x0 of the bore at the gas's pressure; it expands behind the BB as it goes:
        // work = p A x0 ln(1 + L / x0), less friction and the hop-up's drag
        double p = gasBar(a, tempC) * 1e5, A = PI / 4 * (BORE / 1000) * (BORE / 1000);
        double x0 = (a.gas == "co2" ? 0.0035 : 0.030) * std::clamp(a.valve, 0.3, 3.0);
        double L = barrelMM(d) / 1000;
        return p * A * x0 * std::log(1 + L / x0) * 0.85 * std::pow(m / 0.20, 0.2);
    }
    // a spring: its rating is the speed it gives a 0.20 g BB with a cylinder that suits the barrel
    double R = std::clamp(a.spring, 30.0, 250.0);
    double e = 0.5 * 0.0002 * R * R * pistonEff(volumeRatio(d)) / pistonEff(1.8);
    if (a.power == "electric" && locksUp(a)) return 0;
    return e * std::pow(m / 0.20, 0.12);   // (a heavier BB gives the air a moment longer: a little more energy)
}
double velocity(const Design& d, const Cartridge& c, double tempC) {
    double m = std::max(0.05, c.bulletMass) / 1000;
    return std::sqrt(2 * std::max(0.0, joules(d, c, tempC)) / m);
}
double fps(double ms) { return ms * 3.28084; }
double dwellMs(const AirDef& a) { return 5 * std::sqrt(std::clamp(a.valve, 0.3, 3.0)); }
double blowbackImpulse(const AirDef& a, double tempC) {
    if (a.power != "gas" || a.blowback <= 0) return 0;
    // the gas in the blowback chamber behind the nozzle, about 80% of the reservoir's pressure, for as long as the valve
    // stays open (the slide's first few millimetres)
    double A = PI / 4 * (a.blowback / 1000) * (a.blowback / 1000);
    return gasBar(a, tempC) * 1e5 * A * dwellMs(a) / 1000 * 0.8;
}
// A motor's torque goes with the battery's voltage; the force to pull a spring back with its energy (rating squared)
double springLimit(const AirDef& a) {
    double base = a.motor == "torque" ? 165 : a.motor == "speed" ? 118 : 135;
    return base * std::sqrt(std::clamp(a.volts, 3.0, 16.8) / 11.1);
}
bool locksUp(const AirDef& a) { return a.power == "electric" && a.spring > springLimit(a); }
double rateOf(const AirDef& a) {
    if (locksUp(a)) return 0;
    double k = a.motor == "torque" ? 0.75 : a.motor == "speed" ? 1.4 : 1.0;
    double r = std::clamp(a.rate, 1.0, 60.0) * k * std::clamp(a.volts, 3.0, 16.8) / 11.1 * std::sqrt(100 / std::clamp(a.spring, 30.0, 250.0));
    double load = a.spring / springLimit(a);   // near its limit the motor labours
    if (load > 0.85) r *= std::max(0.25, 1 - (load - 0.85) / 0.15 * 0.7);
    return std::max(0.5, r);
}
// Backspin from the hop-up's rubber: spin from the speed it leaves with; the lift goes with spin x speed (Magnus).
// Tuned so a 0.20 g BB at 100 m/s with the hop at a half is held level as it leaves; a heavier BB, or a slower one,
// needs more.
double liftK(const AirDef& a, double v0, double massG) {
    return 3.92e-4 * std::clamp(a.hop, 0.0, 1.0) * v0 / std::max(0.05, massG);
}
double hopFor(double v0, double massG) { return 9.81 * std::max(0.05, massG) / (3.92e-4 * std::max(1.0, v0) * std::max(1.0, v0)); }
const char* powerName(const std::string& p) { return p == "gas" ? "Gas" : p == "electric" ? "Electric (gearbox)" : "Spring"; }
const char* gasName(const std::string& g) { return g == "co2" ? "CO2" : g == "hpa" ? "HPA (air from a tank)" : "Green gas"; }

std::vector<std::string> warnings(const Design& d) {
    std::vector<std::string> w;
    const BreechDef& br = d.breech;
    const AirDef& a = br.air;
    if (!a.on) return w;
    if (!br.cart.bb()) w.push_back("It's set to fire by air, but its round isn't a BB: pick a BB in Breech and barrel.");
    if (a.power == "electric" && locksUp(a))
        w.push_back("The motor can't pull this spring at this voltage: it locks up. A softer spring, a bigger battery or a torque motor.");
    if (a.power != "gas") {
        double r = volumeRatio(d);
        if (r < 1.2) w.push_back("The cylinder is small for this barrel: the BB slows before it leaves. A shorter barrel or a bigger cylinder.");
        else if (r > 3.5) w.push_back("The cylinder is far bigger than this barrel needs: the piston slams, and the extra air is wasted.");
    }
    if (a.power == "spring" && br.cockAt > 0 && br.cockAt < 10) w.push_back("A spring gun's piston is cocked by opening the action at least 10 mm.");
    if (a.power == "gas" && a.blowback > 0 && br.breech.empty()) w.push_back("Gas blowback needs a moving breech (the slide) for the gas to push.");
    double j = joules(d, br.cart);
    if (j > 3.3) w.push_back("Hotter than most sites allow anywhere (over 3.3 J).");
    else if (j > 1.5) w.push_back("Over 1.5 J: only for a sniper's or a support gun's limits at most sites.");
    return w;
}

// ---------------------------------------------------------------- in the simulation
static double* gasOf(Sim& S, double** temp) {
    if (Body* m = seatedMag(S)) { *temp = &m->gasC; return &m->gas; }
    *temp = &S.gunGasC; return &S.gunGas;
}
void setup(Sim& S) {
    S.airSpeed = 0; S.gunGas = -1; S.gunGasC = 20; S.gearT = -1;
}
double gasLeft(const Sim& S) {
    const AirDef& a = S.design.breech.air;
    if (!isAir(S.design) || a.power != "gas" || gasFill(a) <= 0) return -1;
    double* t; double* g = gasOf(const_cast<Sim&>(S), &t);
    return *g < 0 ? gasFill(a) : *g;
}
double gasTemp(const Sim& S) {
    double* t; gasOf(const_cast<Sim&>(S), &t);
    return *t;
}
void refill(Sim& S) { S.gunGas = -1; }
bool topUp(Sim& S) {
    const AirDef& a = S.design.breech.air;
    if (!isAir(S.design) || a.power != "gas" || gasFill(a) <= 0) return false;
    bool any = false;
    double fill = gasFill(a);
    auto top = [&](double& g) { if (g >= 0 && g < 0.9 * fill) { g = -1; any = true; } };
    top(S.gunGas);
    for (auto& b : S.bodies) if (b.d && b.d->magazine) top(b.gas);
    return any;
}
bool shot(Sim& S) {
    const BreechDef& br = S.design.breech;
    if (!isAir(br)) return true;
    const AirDef& a = br.air;
    double T = 20;
    S.shotPower = 1;
    if (a.power == "gas") {
        double* tp; double* g = gasOf(S, &tp);
        double fill = gasFill(a), per = gasPerShot(a);
        if (fill > 0) {
            if (*g < 0) *g = fill;
            if (*g < per * 0.5) {   // out of gas: the valve opens on nothing (the BB stays in the hop-up)
                S.events.push_back({Ev::Click, S.t});
                if (S.notices.empty() || S.notices.back().find("gas") == std::string::npos) S.notices.push_back("Out of gas: a fresh magazine, or fill it (R).");
                return false;
            }
            *g -= per;
        }
        T = *tp;
        *tp -= coolPerShot(a);
        double b0 = blowbackImpulse(a, 20);
        S.shotPower = b0 > 0 ? blowbackImpulse(a, T) / b0 : 1;
    }
    S.airSpeed = velocity(S.design, br.cart, T);
    return true;
}
void tick(Sim& S, double dt) {
    if (!isAir(S.design) || S.design.breech.air.power != "gas" || dt <= 0) return;
    double k = 1 - std::exp(-dt / 45);   // (a magazine warms back up in your hand in about a minute)
    S.gunGasC += (20 - S.gunGasC) * k;
    for (auto& b : S.bodies) if (b.isMag) b.gasC += (20 - b.gasC) * k;
}

}  // namespace air
