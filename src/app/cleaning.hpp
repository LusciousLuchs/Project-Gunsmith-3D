// PolyGun - career mode: cleaning a customer's gun yourself, at the cleaning bench or the blast cabinet (the rules are
// core cleaning.hpp). Walk up and press F: the gun lies on the mat (the metal on the cabinet's grate) and you work it
// with the mouse: a cloth, a sanding block, the blast nozzle, a bluing dauber. Hooked in through minigame.cpp.
#pragma once
#include "raylib.h"
#include <string>

namespace gmap { struct Entity; }

bool cleanWants(const gmap::Entity& e, std::string* prompt);   // a cleaning station with a step waiting: the F prompt
bool cleanStation(const std::string& type);                     // station_clean or station_blast
bool cleanStart(int entityIndex);
bool cleanActive();
bool cleanUpdate(float dt);
bool cleanCamera(Camera3D& cam);
void cleanDraw3D();
void cleanHud();
void cleanDebugStart();   // screenshots and measuring: GUNSMITH_CLEANGAME=step[,bot seconds (-1: to the end)[,error]][,kind]
