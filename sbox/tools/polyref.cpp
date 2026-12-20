// Reference outputs of the C++ core, for checking the C# port against (sbox/Tests/ref). Build against the headless core:
//   cmake -S . -B build && cmake --build build --target gunsmith_core
//   g++ -std=c++17 -O2 -Isrc/core -Ithird_party -o polyref sbox/tools/polyref.cpp build/libgunsmith_core.a -lpthread
//   ./polyref json <preset or file> | rel <preset> [rounds] [seed] | trace <preset>
#include "design.hpp"
#include "solver.hpp"
#include "reliability.hpp"
#include <cstdio>
#include <fstream>
#include <sstream>
#include <string>
static Design load(const std::string& k) {
    std::ifstream f(k);
    if (f) {
        std::stringstream ss; ss << f.rdbuf();
        Design d; std::string err;
        if (!designFromJson(ss.str(), d, &err)) std::fprintf(stderr, "load failed: %s\n", err.c_str());
        return d;
    }
    return loadPreset(k);
}
int main(int argc, char** argv) {
    if (argc < 3) return 1;
    std::string cmd = argv[1], key = argv[2];
    Design d = load(key);
    if (cmd == "json") { std::printf("%s\n", designToJson(d, true).c_str()); return 0; }
    if (cmd == "rel") {
        sim::ReliabilityOptions o; o.rounds = argc > 3 ? std::atoi(argv[3]) : 20; o.seed = argc > 4 ? (unsigned)std::atoi(argv[4]) : 1;
        auto r = sim::runReliability(d, o);
        std::printf("fired %d attempts %d jams %d reloads %d gaveUp %d manual %d single %d\n", r.fired, r.attempts, r.jams, r.reloads, (int)r.gaveUp, (int)r.manual, (int)r.singleLoad);
        for (auto& e : r.events) std::printf("event shot %d malf %d power %.9g limp %.9g\n", e.shot, (int)e.malf, e.power, e.limp);
        std::printf("note %s\n", r.note.c_str());
        return 0;
    }
    if (cmd == "trace") {
        auto S = sim::build(d);
        sim::run(*S, 0.003);
        S->pressed = true; S->trigger = true; sim::setKey(*S, "fire", true);
        for (int i = 0; i < 600; i++) {
            sim::run(*S, 0.0001);
            if (i == 150) { sim::setKey(*S, "fire", false); S->trigger = false; }
            if (i % 25 == 24) {
                std::printf("t %d shots %d chambered %d\n", i, S->shots, (int)S->chambered);
                for (auto& b : S->bodies) if (b.d) std::printf("  %s %.9g %.9g %.9g\n", b.d->id.c_str(), b.x, b.y, b.a);
            }
        }
        return 0;
    }
    return 1;
}
