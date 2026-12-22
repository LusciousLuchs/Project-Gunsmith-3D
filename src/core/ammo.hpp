#pragma once
// Ammunition (0.10.31, the owner's list: "propellant types: black powder (lots of smoke, fouling that builds up shot by
// shot and makes actions stick, slower and weaker, sparks), smokeless powders of different burn rates, cordite (hot,
// wears the bore)"; "case materials: brass, copper and steel cases with their own friction and spring-back"; "badly
// designed cartridges are unreliable: weak or overpressure loads, thin case walls: misfires, split cases, pierced
// primers, and an overloaded round can burst"; "badly designed guns fail: a .50 BMG in a straight blowback should not
// survive: case ruptures, cracked slides and bolts, blown-out chambers, from the pressure and the parts' strength").
//
// Everything here is off for older cartridges: powder "" keeps the velocity as typed in any barrel, a brass case at the
// usual charge and walls never splits, sticks or bursts in a gun that holds it. What still applies to every gun is what
// was always true of the design: an unsupported case in a breech that opens under pressure (the rupture check) and a
// breech slamming into its stop far faster than its material takes (the crack check); no example comes near either.
#include <string>
#include <vector>
#include "design.hpp"

namespace sim { struct Sim; }

namespace ammo {

struct Powder {
    const char* id; const char* name; const char* blurb;
    double strength;   // energy from the same charge against modern smokeless (black powder much less)
    double durK;       // how long its push lasts against the gun's usual pressure time (slow powders push longer)
    double falloff;    // how fast the pressure falls along the bore (fast powders: high near the chamber, little at a far port)
    double burnR;      // how far down the bore (bore volume / case volume) before it has mostly burnt; 0: always all
    double fouling;    // fouling left a shot
    double heatK;      // barrel heat a shot against the usual
    double flashK;     // muzzle flash
    double smoke;      // smoke a shot (0..1)
    double wear;       // bore wear a shot
};
const std::vector<Powder>& powders();          // [0] = "" standard
const Powder& powderOf(const std::string& id); // unknown: standard
int powderIndex(const std::string& id);

struct CaseMat {
    const char* id; const char* name; const char* blurb;
    double stick;      // how hard it grips the chamber once fired (brass springs back: 1)
    double strength;   // how much it holds against brass
    unsigned color;    // RGBA
};
const std::vector<CaseMat>& caseMats();        // [0] = "" brass
const CaseMat& caseMatOf(const std::string& id);
int caseMatIndex(const std::string& id);

bool hasCase(const Cartridge& c);              // a case is left to extract (not caseless, paper, a muzzle load or a rocket)
bool checked(const Cartridge& c);              // pressure rules apply (not rockets, recoilless rounds or muzzle loads, which have their own)
double caseVolume(const Cartridge& c);         // mm3, gross
double pressureMPa(const Cartridge& c);        // peak chamber pressure, estimated from the energy and the case (the load included)
double usualPressureMPa(const Cartridge& c);   // the same at the usual charge
double usualBarrelMM(const Cartridge& c);      // the barrel its velocity is for (bore about 4.5 times the case's volume)
double barrelFactor(const Cartridge& c, double barrelMM);   // velocity in that barrel against its usual one (1 for standard powder)
double unburnt(const Cartridge& c, double barrelMM);        // share of the powder still burning at the muzzle (flash)
double velocityIn(const Cartridge& c, double barrelMM);     // m/s from that barrel with this load (barrelMM 0: its usual one)
double flashK(const Cartridge& c, double barrelMM);         // the muzzle flash against usual (powder still burning flashes more)
double caseHoldsMPa(const Cartridge& c);       // what the case's walls take before they split
double primerHoldsMPa(const Cartridge& c);     // past this, primers pierce
double splitChance(const Cartridge& c);        // a shot's chance of a split case from its own walls and pressure
double squibChance(const Cartridge& c);        // a shot's chance of a bullet that stops in the bore (too little powder)
double pierceChance(const Cartridge& c);
double burstsAtMPa(const std::string& chamberMaterial);     // a chamber of this material bursts past this
double crackSpeed(const std::string& material);             // m/s a breech of this material takes into its stop
std::vector<std::string> warnings(const Cartridge& c);      // for the cartridge designer, in game terms
// (0.10.31) the pressure judgement at the end of the push: (P / 250 MPa) x (how far the breech had opened, weighed by
// the pressure still behind the case at that moment, at its worst) / (the
// case head's web, 0.35 x its width x its walls x its strength). Under 0.8 the case is held; up to 1.2 it may split;
// up to 3 it ruptures (gas into the action, the case stuck, the gun may crack); past 3 the gun comes apart.
double ruptureIndex(const Cartridge& c, double gapMM);

// ---- in the simulation (Sim's fields: fouling, boreWear, pinDamage, boreBlocked, caseStuck, stuckWhy, wrecked...)
void onShot(sim::Sim& S);                      // a round just went off in the swapped-in chamber (fireChamber)
bool strikeFails(sim::Sim& S);                 // a pierced primer earlier has damaged the pin: this strike may be too light
void pressureEnd(sim::Sim& S, int chamber, double gapMM, double openMM);   // the push has ended: was the case held? (gapMM:
                                               // the worst opening weighed by the pressure left; openMM: how far open it was then)
bool slips(sim::Sim& S, double pressureLeft);  // extraction: does the claw tear off the rim this time?
void breechSpeed(sim::Sim& S, double v);       // the breech's speed against the chamber, each substep (cracks)
void wreck(sim::Sim& S, int malf, const std::string& why);  // it's broken: no more shots until it's mended (restarted)
void clean(sim::Sim& S);                       // fouling gone
bool knockOut(sim::Sim& S);                    // a case stuck in the chamber (the claw tore off it) pried out; false if none
void clearBore(sim::Sim& S);                   // a squib's bullet driven out of the bore with a rod
std::string state(const sim::Sim& S);          // fouling / wear / pin, in words ("" when there's nothing to say)

}  // namespace ammo
