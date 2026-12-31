#pragma once
// Airsoft (0.10.42, the owner's: "add the airsoft stuff", after a player's suggestion: spring guns, electric guns, gas
// blowback, hop-ups; then "customers that want to buy airsoft guns"). A BB (Cartridge kind "bb") is fired by air:
//   spring    a piston and spring, cocked by opening the action (the breech's cockAt, at least 10 mm) and let go by the
//             trigger. Its rating is the speed it gives a 0.20 g BB when the cylinder suits the barrel; a cylinder too
//             small for a long barrel leaves the BB slowing in it, one too big wastes a little.
//   gas       a valve lets gas from a reservoir in behind the BB. Green gas (propane-based) and CO2 lose pressure as they
//             cool, and every shot cools them (the liquid boils to make the gas): shot fast, a gas gun gets weaker, and a
//             gas blowback's slide (pushed by `blowback` mm of piston) may stop short of picking up the next BB. HPA comes
//             through a regulator from a tank: steady, and it never runs out.
//   electric  a motor turns a gearbox that pulls a piston and spring back and feeds a BB each turn (an AEG). Its rate
//             goes with the battery and the motor; a spring too stiff for them stalls the motor: it locks up.
// The hop-up rolls backspin onto the BB: lift that holds it up against its drop, more the faster it goes and the
// lighter it is (heavier BBs need more hop). Too much and it climbs.
#include <string>
#include <vector>
#include "design.hpp"

namespace sim { struct Sim; }

namespace air {

constexpr double BORE = 6.03;          // mm: an inner barrel
bool isAir(const Design& d);           // breech.air.on with a BB round
bool isAir(const BreechDef& b);
double barrelMM(const Design& d);      // breech face to muzzle (100 if none drawn)
// gas pressure over the air outside, bar, at tempC
double gasBar(const AirDef& a, double tempC);
double gasPerShot(const AirDef& a);    // g
double gasFill(const AirDef& a);       // g a fill (0: never runs out: HPA)
double coolPerShot(const AirDef& a);   // degrees C a shot takes from the gas
// a piston gun: its cylinder against the barrel (1.8 is about right), and what that does to the BB's energy (0..1)
double cylinderCC(const Design& d);    // as set, or right for the barrel
double volumeRatio(const Design& d);
double pistonEff(double ratio);
// the BB's energy (J) and speed (m/s) from this gun, with this BB, at this gas temperature
double joules(const Design& d, const Cartridge& c, double tempC = 20);
double velocity(const Design& d, const Cartridge& c, double tempC = 20);
double fps(double ms);                 // feet a second
double blowbackImpulse(const AirDef& a, double tempC = 20);   // N s on the breech (0: no blowback)
double dwellMs(const AirDef& a);
// electric
double springLimit(const AirDef& a);   // the stiffest spring this motor pulls at this voltage (m/s rating)
bool locksUp(const AirDef& a);
double rateOf(const AirDef& a);        // shots a second (0: locked up)
// the hop-up: lift (m/s2) for every m/s the BB is still going, from its speed leaving the barrel and its weight
double liftK(const AirDef& a, double v0, double massG);
double hopFor(double v0, double massG);   // the hop that holds it level at the muzzle
const char* powerName(const std::string& p);
const char* gasName(const std::string& g);
std::vector<std::string> warnings(const Design& d);   // plain words for the panel

// in the simulation (solver.cpp)
void setup(sim::Sim& S);               // at build
bool shot(sim::Sim& S);                // as it fires: the gas, its cooling, the breech's push; false: nothing to fire it
void tick(sim::Sim& S, double dt);     // gas warming back up
double gasLeft(const sim::Sim& S);     // g in what's feeding it now (-1: never runs out)
double gasTemp(const sim::Sim& S);
void refill(sim::Sim& S);              // the gun's own reservoir filled (a magazine is filled when it's new)
bool topUp(sim::Sim& S);               // (R) the gun and every magazine filled with gas again; false: none was low
// (an electric gun's gearbox turns in solver.cpp, in the built-in fire control's place)

}  // namespace air
