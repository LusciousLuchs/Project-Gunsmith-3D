// PolyGun - cleaning a customer's gun by hand (career mode; no graphics here: the app draws it and feeds the mouse).
// The gun lies on its side on the bench; each part's side is a grid of small cells, each with how much grime, rust and
// old finish it carries. The tools work the cells under them:
//   wipe      a cloth: rubbing lifts the grime; a dirty cloth smears it back, so fold it to a clean side
//   sand      a sanding block on the wood: strips the old finish; along the grain it's clean, across it scratches,
//             and going on once the finish is off sands a dip into the wood
//   blast     the blast cabinet's nozzle on the metal: rust and old bluing come off, but staying on bare metal pits it
//   refinish  a dauber: bluing on the blasted metal, oil on the sanded wood; it should go on evenly, and too much
//             goes blotchy
// How well it's done (0..1) is what the customer judges (career::doCleanStep).
#pragma once
#include "design.hpp"
#include <string>
#include <vector>

namespace clean {

const std::vector<std::string>& steps();              // in the order they're done: sand, blast, refinish, wipe
const char* stepName(const std::string& s);           // "Sanding the wood"...
const char* stepVerb(const std::string& s);           // "Sand the wood"...
const char* stepStation(const std::string& s);        // station_clean, or station_blast for blasting

// A customer's gun (side view, mm, y down): a stylised one of its kind ("lever-action rifle", "service revolver"...)
struct Part { std::string name; std::vector<V2> pts; double thick = 10; bool wood = false; };
std::vector<Part> customerGun(const std::string& kind);

struct Grid {
    double x0 = 0, y0 = 0, cell = 3;
    int w = 0, h = 0;
    std::vector<char> in;                                   // this part's side, and nothing thicker over it
    std::vector<float> grime, rust, fin, over, cross, coat, pit, noise;
    int at(int i, int j) const { return j * w + i; }
};

// What the gun came in with, and what's been done to it already
struct Condition {
    double grime = 0.7, rust = 0, worn = 0;
    bool blasted = false, sanded = false, refinished = false;
    unsigned seed = 1;
};

struct Work {
    std::string step, kind;
    std::vector<Part> parts;
    std::vector<Grid> g;
    std::vector<char> shown;           // parts on the bench for this step (blasting: the metal; sanding: the wood)
    double t = 0, limit = 75;
    double size = 1;                   // the gun's size against a 500 mm one: the tools scale with it
    V2 lo{0, 0}, hi{0, 0};             // the shown parts' box (mm)
    V2 at{0, 0}; bool had = false;     // the tool, and whether it was down last step
    double cloth = 0; int faces = 8;   // wipe: how dirty the cloth's face is, clean faces left
    double foldT = 0;                  // (folding it: no rubbing meanwhile)
    double total0 = 0;                 // the work there was to do at the start (progress)
    std::vector<char> dirty;           // parts changed since the drawing last looked
    std::vector<V2> path;              // the bot's way over the parts
    std::vector<double> pathAt;        // distance along it to each point
    double botSpeed = 100;
};
Work start(const std::string& step, const std::string& kind, const Condition& c);
double toolRadius(const Work& w);                     // mm (sanding: the block's half length; its half width is 0.45 of it)
void tick(Work& w, double dt, V2 at, bool held);      // the tool at `at` (gun mm), the button held, for dt seconds
bool fold(Work& w);                                   // wipe: a clean face of the cloth (false: none left)
double cellScore(const Work& w, int part, int idx);   // 0..1 for one cell, as this step judges it
double score(const Work& w);                          // 0..1 over the shown parts
double progress(const Work& w);                       // how much of the job is done, 0..1
// the bot (screenshots, tests): where it holds the tool at time t; `err` 0..1 wanders off its line
void botAt(const Work& w, double t, double err, V2& at, bool& held, bool& foldNow);
double botTime(const Work& w);                        // how long its pass takes

}  // namespace clean
