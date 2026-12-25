// Gunsmith3D - heat (0.9.24, the owner's: "all weapons, even guns, need cooling; too hot and the weapon fails").
//
// The barrel (the chamber part and everything welded to it) warms by a share of each shot's energy and cools
// slowly. Hot (350 C) shots wander; past 500 C it starts refusing to fire until it cools; past 750 C the barrel is ruined.
#pragma once
#include "design.hpp"

namespace heat {
struct MatHeat { double cp; double cond; double melt; };   // J/(kg K), W/(m K), how much hotter than steel it melts (1)
MatHeat matHeat(const std::string& material);
double partMassKg(const BodyDef& b);

struct Barrel { double perShot = 0; double cool = 0; double massKg = 0; };   // C a shot, share shed a second
Barrel barrel(const Design& d);
constexpr double AMBIENT = 20, HOT = 350, FAILS = 500, RUINED = 750;
}
