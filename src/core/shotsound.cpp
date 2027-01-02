// Gunsmith3D - How a shot and a moving part sound (see shotsound.hpp).
#include "shotsound.hpp"

#include <algorithm>
#include <cmath>

static double clampd(double v, double lo, double hi) { return std::max(lo, std::min(hi, v)); }
static double smooth(double u) { u = clampd(u, 0, 1); return u * u * (3 - 2 * u); }

ShotMix shotMix(double energy, double velocity, double barrelMm) {
    ShotMix m;
    double E = std::max(1.0, energy);
    m.energy = E;
    // pistol-sized to rifle-sized: all .380 at 300 J and below, all AR-15 at 1500 J and up, blended between
    double w = smooth((std::log(E) - std::log(300.0)) / (std::log(1500.0) - std::log(300.0)));
    // blast: energy per mm of barrel, against what the recordings had (.380 in the Thunder's 3.5" barrel: 2.9 J/mm;
    // 5.56 in the AR-15's 16": 4.3 J/mm). A stubby barrel on a big round is harsher and louder; a long one gentler.
    double refPerMm = 2.9 + (4.3 - 2.9) * w;
    m.blast = barrelMm > 1 ? clampd(E / barrelMm / refPerMm, 0.5, 3.0) : 1.0;
    // bigger rounds sound lower (and ring longer, played slower); each set against its own cartridge
    auto pitch = [&](double ref) { return (float)clampd(std::pow(E / ref, -0.2), 0.6, 1.4); };
    m.pistolPitch = pitch(SHOT_PISTOL_REF_J);
    m.riflePitch = pitch(SHOT_RIFLE_REF_J);
    // louder with energy and blast, kept under full scale; equal-power blend
    auto loud = [&](double ref) { return clampd(0.8 * std::pow(E / ref, 0.18) * std::pow(m.blast, 0.15), 0.3, 1.0); };
    m.pistolGain = (float)(loud(SHOT_PISTOL_REF_J) * std::cos(w * 1.5707963));
    m.rifleGain = (float)(loud(SHOT_RIFLE_REF_J) * std::sin(w * 1.5707963));
    if (m.pistolGain < 0.03f) m.pistolGain = 0;
    if (m.rifleGain < 0.03f) m.rifleGain = 0;
    // the crack: the rifle recordings have their own; the pistol side gets one layered on when the bullet is
    // faster than sound (from about 340 m/s, full by 450)
    m.crackGain = (float)(0.7 * smooth((velocity - 340) / 110) * (1 - w) * clampd(std::pow(E / SHOT_PISTOL_REF_J, 0.15), 0.5, 1.0));
    if (m.crackGain < 0.03f) m.crackGain = 0;
    // the made-up layers: a thump that grows with energy (and blast) and drops in pitch, and the range's echo, mostly
    // for the pistol side (the rifle recordings ring on by themselves); bigger rounds ring longer (played slower)
    m.boomGain = (float)clampd(0.55 * std::pow(E / 500, 0.2) * std::pow(m.blast, 0.1), 0.25, 0.9);
    m.boomPitch = (float)clampd(std::pow(E / 500, -0.12), 0.7, 1.3);
    m.tailGain = (float)clampd(0.55 * m.pistolGain + 0.5 * m.rifleGain, 0, 0.8);   // (both recordings are cut short: this is their echo)
    m.tailPitch = (float)clampd(std::pow(E / 500, -0.1), 0.75, 1.25);
    return m;
}

ShotMix shotMix(const Cartridge& c, double barrelMm) { return shotMix(c.energy(), c.velocity, barrelMm); }

ActionMix actionMix(double massKg, double speed) {
    ActionMix a;
    double m = massKg > 1e-4 ? massKg : ACTION_REF_KG;
    a.pitch = (float)clampd(std::pow(m / ACTION_REF_KG, -0.15), 0.6, 1.6);   // heavier: deeper
    a.gain = speed < 0 ? 0.8f : (float)clampd(0.35 + speed / 6.0, 0.25, 1.0); // harder: louder
    return a;
}

// ---------------------------------------------------------------- the made-up layers
namespace {
struct Rng { unsigned s; float next() { s = s * 1664525u + 1013904223u; return ((s >> 8) & 0xFFFF) / 32768.f - 1; } };
}
std::vector<float> synthBoom(int variant, int rate) {
    // a falling low sine (110 Hz down to about 42) with a quick noise thump at the start, softly saturated
    int n = (int)(0.4 * rate);
    std::vector<float> y(n);
    Rng r{1234u + 77u * (unsigned)variant};
    double ph = 0, lp = 0, f0 = 110 + 8 * variant, f1 = 42 + 3 * variant;
    for (int i = 0; i < n; i++) {
        double t = (double)i / rate;
        double f = f1 + (f0 - f1) * std::exp(-t * 30);
        ph += 2 * 3.14159265358979 * f / rate;
        double att = std::min(1.0, t / 0.0015);
        double tone = std::sin(ph) * std::exp(-t * 11) * att;
        lp += (r.next() - lp) * 0.08;                      // a dull noise burst: the thump
        double thump = lp * 3.0 * std::exp(-t * 60) * att;
        y[i] = (float)std::tanh(1.6 * (tone + thump)) * 0.9f;
    }
    return y;
}
std::vector<float> synthTail(int variant, int rate) {
    // dull noise that swells for a moment and dies away over about a second, with a few early echoes off the roof
    int n = (int)(1.5 * rate);
    std::vector<float> dry(n), y(n, 0.f);
    Rng r{9876u + 131u * (unsigned)variant};
    double a = 0, b = 0;
    for (int i = 0; i < n; i++) {
        double t = (double)i / rate;
        a += (r.next() - a) * 0.12; b += (a - b) * 0.12;   // two gentle low-passes: a dull rumble
        double env = std::min(1.0, t / 0.02) * std::exp(-t * 4.2);
        dry[i] = (float)(b * 4.0 * env);
    }
    const double taps[][2] = {{0, 1.0}, {0.023, 0.55}, {0.061, 0.4}, {0.112, 0.28}, {0.17, 0.18}};
    for (auto& tp : taps) {
        int d = (int)((tp[0] + 0.004 * variant) * rate);
        for (int i = 0; i + d < n; i++) y[i + d] += (float)(dry[i] * tp[1]);
    }
    float pk = 1e-6f;
    for (float v : y) pk = std::max(pk, std::fabs(v));
    for (float& v : y) v *= 0.85f / pk;
    return y;
}
// (0.10.42) airsoft shots: a thump, a ring, a pop of air, a whirr; quiet next to powder
std::vector<float> synthAirShot(int kind, int variant, int rate) {
    const double PI2 = 2 * 3.14159265358979;
    double len = kind == 2 ? 0.11 : 0.16;
    int n = (int)(len * rate);
    std::vector<float> y(n, 0.f);
    Rng r{4321u + 97u * (unsigned)variant + 1009u * (unsigned)kind};
    double hp = 0, prev = 0, lp = 0, ph = 0, ph2 = 0, ring = 620 + 45 * variant;
    for (int i = 0; i < n; i++) {
        double t = (double)i / rate, nz = r.next();
        hp = 0.92 * (hp + nz - prev); prev = nz;       // bright noise: the air leaving the barrel
        lp += (nz - lp) * 0.06;                         // dull noise: a body knock
        double s = 0;
        if (kind == 0) {        // spring: the piston slams forward (a low knock), the spring rings, the air pops
            double f = 150 + 60 * std::exp(-t * 80);
            ph += PI2 * f / rate; ph2 += PI2 * ring / rate;
            s = std::sin(ph) * std::exp(-t * 55) * 0.9 + lp * 2.2 * std::exp(-t * 90)
              + std::sin(ph2) * std::exp(-t * 26) * 0.22 + hp * 0.5 * std::exp(-t * 140);
        } else if (kind == 1) { // gas: a sharp hiss-pop
            double d = std::max(0.0, t - 0.0015);
            s = hp * 1.3 * std::exp(-d * 95) * std::min(1.0, t / 0.0008) + lp * 1.0 * std::exp(-t * 120);
        } else {                // electric: the gearbox's short whirr (a buzzing tone), then the piston's thwip
            double f = 165 + 12 * variant, w = std::min(1.0, t / 0.01) * (t < 0.06 ? 1.0 : std::exp(-(t - 0.06) * 120));
            ph += PI2 * f / rate;
            double saw = 2 * (ph / PI2 - std::floor(ph / PI2 + 0.5));
            double d = std::max(0.0, t - 0.055);
            s = saw * 0.18 * w + (t > 0.055 ? hp * 1.1 * std::exp(-d * 120) + lp * 0.9 * std::exp(-d * 140) : 0);
        }
        y[i] = (float)std::tanh(1.3 * s) * 0.8f;
    }
    for (int i = 0; i < std::min(n, rate / 200); i++) y[n - 1 - i] *= (float)i / (rate / 200);   // (no click at the end)
    return y;
}

// (0.10.43) footsteps: a heel strike then the toe a moment later, coloured by what's underfoot
std::vector<float> synthFootstep(int kind, int variant, int rate) {
    const double PI2 = 2 * 3.14159265358979;
    double len = kind == 2 ? 0.28 : kind == 3 || kind == 4 ? 0.2 : 0.14;
    int n = (int)(len * rate);
    std::vector<float> y(n, 0.f);
    Rng r{7331u + 131u * (unsigned)variant + 2003u * (unsigned)kind};
    double toe = 0.045 + 0.012 * variant + (kind == 3 || kind == 4 ? 0.02 : 0);   // heel to toe
    double lp = 0, lp2 = 0, hp = 0, prev = 0, ph = 0, ph1 = 0, ph2 = 0, ph3 = 0;
    double grit = 0;
    for (int i = 0; i < n; i++) {
        double t = (double)i / rate, nz = r.next();
        hp = 0.9 * (hp + nz - prev); prev = nz;
        double heel = t < toe ? t : -1, tt = t - toe;   // time since the heel, and since the toe
        auto env = [&](double since, double decay) { return since < 0 ? 0.0 : std::min(1.0, since / 0.0015) * std::exp(-since * decay); };
        double s = 0;
        if (kind == 0) {          // hard: a dull knock and a sharp scuff
            lp += (nz - lp) * 0.25;
            ph += PI2 * (110 - 20 * t * 8) / rate;
            s = (lp * 1.6 + std::sin(ph) * 0.9) * env(t, 70) + (lp * 1.0 + hp * 0.25) * env(tt, 90) * 0.55;
        } else if (kind == 1) {   // wood: a hollow knock, the board giving a little
            lp += (nz - lp) * 0.18;
            ph += PI2 * (165 + 12 * variant) / rate; ph1 += PI2 * (290 + 20 * variant) / rate;
            s = (std::sin(ph) * 1.0 + std::sin(ph1) * 0.35 + lp * 0.9) * env(t, 38) + (std::sin(ph) * 0.5 + lp * 0.6) * env(tt, 55) * 0.6;
        } else if (kind == 2) {   // metal: a clank, the plate ringing on
            lp += (nz - lp) * 0.3;
            ph1 += PI2 * (720 + 40 * variant) / rate; ph2 += PI2 * (1170 + 55 * variant) / rate; ph3 += PI2 * (1930 + 70 * variant) / rate;
            ph += PI2 * 130 / rate;
            double ring = std::sin(ph1) * 0.35 + std::sin(ph2) * 0.22 + std::sin(ph3) * 0.12;
            s = (lp * 1.3 + std::sin(ph) * 0.7) * env(t, 60) + ring * env(t, 14) + (lp * 0.8 + ring * 0.6) * env(tt, 30) * 0.5;
        } else if (kind == 3) {   // grass: a soft swish and a muffled thump
            lp += (nz - lp) * 0.08; lp2 += (hp - lp2) * 0.35;
            double sw = t < 0.004 ? t / 0.004 : std::exp(-(t - 0.004) * 22);
            s = lp * 1.4 * env(t, 55) + lp2 * 0.55 * sw + lp2 * 0.35 * (tt < 0 ? 0 : std::exp(-tt * 28));
        } else if (kind == 4) {   // gravel: a crunch of little stones
            lp += (nz - lp) * 0.2;
            double dens = env(t, 18) + env(tt, 24) * 0.8;
            if (r.next() > 1 - 0.09 * dens) grit = (r.next() > 0 ? 1 : -1) * (0.4 + 0.6 * std::fabs(r.next()));
            grit *= 0.82;
            s = grit * 0.9 * dens + lp * 0.9 * env(t, 60);
        } else {                  // carpet: a muffled pad
            lp += (nz - lp) * 0.05; lp2 += (lp - lp2) * 0.2;
            ph += PI2 * 85 / rate;
            s = (lp2 * 3.0 + std::sin(ph) * 0.5) * env(t, 50) + lp2 * 1.6 * env(tt, 60) * 0.5;
        }
        (void)heel;
        y[i] = (float)std::tanh(1.2 * s);
    }
    float pk = 1e-6f;
    for (float v : y) pk = std::max(pk, std::fabs(v));
    for (float& v : y) v *= 0.7f / pk;
    for (int i = 0; i < std::min(n, rate / 100); i++) y[n - 1 - i] *= (float)i / (rate / 100);   // (no click at the end)
    return y;
}
