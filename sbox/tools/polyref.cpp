#include <chrono>
// Reference outputs of the C++ core, for checking the C# port against (sbox/Tests/ref). Build against the headless core:
//   cmake -S . -B build && cmake --build build --target gunsmith_core
//   g++ -std=c++17 -O2 -Isrc/core -Ithird_party -o polyref sbox/tools/polyref.cpp build/libgunsmith_core.a -lpthread
//   ./polyref json <preset or file> | rel <preset> [rounds] [seed] | trace <preset> | career <seed>
#include "career.hpp"
#include "places.hpp"
#include "design.hpp"
#include "solver.hpp"
#include "reliability.hpp"
#include "autoanim.hpp"
#include <cmath>
#include <cstdio>
#include <cstdlib>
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
// 60 days of a career played by a fixed script (the same in Tests/Reference.cs): every money flow, the counter, the
// paperwork, builds and steps by hand, contracts, staff, properties and a machine. Prints the news each day and the save
// at the end of days 1, 10, 30 and 60.
static std::string gunFor(int hands) { return hands == 2 ? "Rifle" : "Pistol"; }
static int careerRef(unsigned seed) {
    using namespace career;
    Career c = newCareer(seed);
    // the places tables and the made-up numbers first
    const auto& cs = places::cities();
    for (int i = 0; i < (int)cs.size(); i++) {
        places::StateTax t = places::stateTax(cs[i].state);
        std::printf("city %d %s | %s | %s %.9g %.9g tax %.9g %.9g near %d named %d\n", i, places::cityLine(i).c_str(), cs[i].name, cs[i].zip, cs[i].lat, cs[i].lon, t.sales, t.business,
                    places::nearestCity(cs[i].lat + 0.4, cs[i].lon - 0.3), places::cityByName(cs[i].name, cs[i].state));
    }
    std::printf("tax ?? %.9g %.9g named %d\n", places::stateTax("??").sales, places::stateTax("??").business, places::cityByName("Nowhere", "TX"));
    for (auto& q : places::usOutline()) std::printf("outline %.9g %.9g\n", q.first, q.second);
    for (unsigned k = 0; k < 40; k++) {
        unsigned x = seed * 2654435761u + k * 40503u;
        std::printf("made %u %s | %s | %s | %s\n", k, places::streetLine(x, k % 2 == 1).c_str(), places::address(x + 1, (int)(k % cs.size()), k % 3 == 0).c_str(),
                    places::licenceNumber(x).c_str(), places::transferNumber(x).c_str());
    }
    auto rated = [](const char* key, const char* name, double jam, int fired) {
        GunSheet s = sheetOf(loadPreset(key));
        s.name = name; s.rated = true; s.jamRate = jam; s.fired = fired;
        return s;
    };
    c.sheets["Pistol"] = rated("blowback", "Pistol", 1.5, 30);
    c.sheets["Rifle"] = rated("boltaction", "Rifle", 3.0, 30);
    c.listings.push_back({"Pistol", 450, true, 0});
    c.listings.push_back({"Rifle", 1150, true, 0});
    setLocation(c, c.props[0], 5);
    std::printf("retired %d %d %d\n", (int)retiredCareer("{\"kind\":\"neon\",\"gunsmithCareer\":1}"), (int)retiredCareer(careerToJson(c)), (int)retiredCareer("not json"));
    std::printf("value %.9g %.9g quality %.9g %.9g\n", c.sheets["Pistol"].value(), c.sheets["Rifle"].value(), c.sheets["Pistol"].quality(), c.sheets["Rifle"].quality());
    const char* kinds[] = {"mill", "turn", "print", "weld", "fold", "heat"};
    const double scores[] = {0.9, 0.55, 0.3, 0.1, 0.75};
    int contract = -1, demoContract = -1;
    bool shack = false, store = false, machine = false;
    for (int day = 1; day <= 60; day++) {
        std::string why;
        std::printf("== day %d\n", day);
        if (day % 5 == 1) { why = ""; bool ok = startBuild(c, "Pistol", 3, &why); std::printf("build pistols %d %s\n", (int)ok, why.c_str()); }
        if (day % 7 == 2) { why = ""; bool ok = startBuild(c, "Rifle", 2, &why); std::printf("build rifles %d %s\n", (int)ok, why.c_str()); }
        if (day % 4 == 0) { why = ""; bool ok = buyAccessories(c, 5, &why); std::printf("accessories %d %s\n", (int)ok, why.c_str()); }
        if (day % 6 == 0) { why = ""; bool ok = buyAmmo(c, 6, &why); std::printf("ammo %d %s\n", (int)ok, why.c_str()); }
        if (day == 30) c.listings[0].price = 520;
        if (day % 3 == 0)
            for (int k = 0; k < 6; k++) {
                if (k == 0 && day >= 27 && day % 2 == 1) continue;   // (some days the mill is left to the machine)
                int bi = buildNeeding(c, kinds[k]);
                if (bi < 0) continue;
                StepResult r = doStep(c, bi, kinds[k], scores[(day + k) % 5]);
                std::printf("step %s %d %d %d %d %.9g: %s\n", kinds[k], (int)r.done, (int)r.scrapped, (int)r.copyFinished, (int)r.flawed, r.lost, r.msg.c_str());
            }
        if (day == 42) { c.reputation = 70; std::printf("featured: reputation 70\n"); }
        if (day == 3) { refreshCandidates(c); why = ""; bool ok = hire(c, 0, &why); std::printf("hire %d %s\n", (int)ok, why.c_str()); }
        if (!shack && day >= 15) {
            if (c.money < 20000) { c.money += 25000; std::printf("loan 25000\n"); }
            why = ""; shack = buyProperty(c, "shack", "both", &why);
            std::printf("shack %d %s\n", (int)shack, why.c_str());
            if (shack) {
                Property& p = c.props.back();
                p.stations = {{"bench", 2}, {"lathe", 1}, {"mill", 1}, {"qc", 1}, {"cnc", 1}, {"counter", 1}};
                p.rating = 2.5; p.shown = {"Pistol"};
                setLocation(c, p, 5);
                sumStations(c);
                std::printf("address %s\n", propertyAddress(p).c_str());
                for (int i = 0; i < 2; i++) { why = ""; bool ok = hire(c, 0, &why); std::printf("hire %d %s\n", (int)ok, why.c_str()); }
            }
        }
        if (shack && !machine && day >= 25) {
            if (c.money < 21000) { c.money += 20000; std::printf("loan 20000\n"); }
            why = ""; machine = buyMachine(c, "cnc", &why);
            std::printf("machine %d %s working %d\n", (int)machine, why.c_str(), machinesWorking(c, "cnc"));
        }
        if (!store && day >= 40) {
            c.money += 70000; std::printf("loan 70000\n");
            why = ""; store = buyProperty(c, "retail", "store", &why);
            std::printf("store %d %s here %d props %d\n", (int)store, why.c_str(), c.here, (int)c.props.size());
            if (store) {
                Property& p = c.props.back();
                p.stations = {{"counter", 1}};
                p.rating = 4.0; p.shown = {"Rifle", "Pistol"};
                setLocation(c, p, 12);
                sumStations(c);
                std::printf("address %s\n", propertyAddress(p).c_str());
            }
        }
        if (day == 50 && c.staff.size() > 1) { letGo(c, 1); std::printf("let go, staff %d\n", (int)c.staff.size()); }
        // the counter: the first two waiting
        int served = 0;
        for (size_t i = 0; i < c.walkins.size() && served < 2; i++) {
            if (c.walkins[i].state != 0) continue;
            served++;
            Walkin w = c.walkins[i];
            int id = w.id;
            why = "";
            if (w.want == "ammo" || w.want == "accessory") { bool ok = sellSupplies(c, id, w.qty, &why); std::printf("counter %d %s %d: %d %s\n", id, w.want.c_str(), w.qty, (int)ok, why.c_str()); continue; }
            if (w.want == "cleaning") { bool ok = takeJob(c, id, &why); std::printf("counter %d cleaning: %d %s\n", id, (int)ok, why.c_str()); continue; }
            std::string res;
            if (served == 2) {
                for (auto& p : paperworkProblems(w)) std::printf("  problem %s\n", p.c_str());
                res = doPaperwork(c, id);
                std::printf("counter %d paperwork %s\n", id, res.c_str());
            } else {
                bool fixed = fixForm(c, id);
                std::string scan = scanId(c, id);
                std::string nm = w.idName;
                std::string first = nm.substr(0, nm.find(' ')), last = nm.substr(nm.rfind(' ') + 1);
                res = submitCheck(c, id, last, first, w.idDob, w.idNumber);
                std::printf("counter %d form %d scan %s check %s\n", id, (int)fixed, scan.c_str(), res.c_str());
            }
            if (!w.trouble.empty()) { refuseWalkin(c, id, true); std::printf("counter %d refused (%s)\n", id, w.trouble.c_str()); continue; }
            std::string gun = gunFor(w.hands);
            double price = std::round(w.budget * 0.9);
            why = "";
            bool ok = sellToWalkin(c, id, gun, price, &why);
            std::printf("counter %d sell %s %.0f: %d %s\n", id, gun.c_str(), price, (int)ok, why.c_str());
            if (!ok) refuseWalkin(c, id, false);
        }
        // contracts: take the first offered, deliver it every other day until it's done
        int ki = -1;
        for (size_t i = 0; i < c.contracts.size(); i++) if (c.contracts[i].id == contract) ki = (int)i;
        if (ki < 0 || c.contracts[ki].state == 2 || c.contracts[ki].state == 3) {
            contract = -1;
            for (auto& k : c.contracts) if (k.state == 0) { k.state = 1; contract = k.id; std::printf("accepted %d %s (%s) x%d hands %d demo %d\n", k.id, k.title.c_str(), k.client.c_str(), k.qty, k.hands, (int)k.demo); break; }
        } else if (c.contracts[ki].state == 1 && day % 2 == 0) {
            std::string gun = gunFor(c.contracts[ki].hands);
            bool ok = deliver(c, contract, gun, c.sheets[gun]);
            std::printf("deliver %d %s: %d %s\n", contract, gun.c_str(), (int)ok, c.contracts[ki].verdict.c_str());
        } else if (c.contracts[ki].state == 4) {
            bool ok = demoResult(c, contract, c.contracts[ki].delivered, 14, 20);
            std::printf("demo %d: %d %s\n", contract, (int)ok, c.contracts[ki].verdict.c_str());
        }
        // and from day 42 a big order with a range demonstration (given the stock, delivered with a better test sheet)
        if (day >= 42) {
            int di = -1;
            for (size_t i = 0; i < c.contracts.size(); i++) if (c.contracts[i].id == demoContract) di = (int)i;
            if (di >= 0) { int& n = c.stock[gunFor(c.contracts[di].hands)]; n = std::max(n, c.contracts[di].qty); }
            if (di < 0 || c.contracts[di].state == 2 || c.contracts[di].state == 3) {
                demoContract = -1;
                for (auto& k : c.contracts) if (k.state == 0 && k.demo) {
                    k.state = 1; demoContract = k.id;
                    std::printf("accepted demo %d %s (%s) x%d hands %d\n", k.id, k.title.c_str(), k.client.c_str(), k.qty, k.hands);
                    break;
                }
            } else if (c.contracts[di].state == 1) {
                std::string gun = gunFor(c.contracts[di].hands);
                GunSheet t = c.sheets[gun];
                t.jamRate = 0.5; t.capacity = 30; t.moa = 1.5; t.massKg = std::min(t.massKg, 1.0);
                bool ok = deliver(c, demoContract, gun, t);
                std::printf("deliver demo %d %s: %d %s\n", demoContract, gun.c_str(), (int)ok, c.contracts[di].verdict.c_str());
            } else if (c.contracts[di].state == 4) {
                bool ok = demoResult(c, demoContract, c.contracts[di].delivered, day % 2 == 0 ? 14 : 9, 20);
                std::printf("demo %d: %d %s\n", demoContract, (int)ok, c.contracts[di].verdict.c_str());
            }
        }
        endDay(c);
        for (auto& n : c.news) std::printf("news %s\n", n.c_str());
        if (day == 1 || day == 10 || day == 30 || day == 60) {
            std::printf("status work %.9g tax %.9g tier %s room %d staff room %d upkeep %.9g chance %.9g\n", workHours(c), taxRate(c), tierName(c.reputation),
                        stationRoom(c), staffRoom(c), dailyUpkeep(c), accessoryChance(c.props.back()));
            std::printf("json day %d\n%s\n", day, careerToJson(c).c_str());
        }
    }
    std::string js = careerToJson(c);
    Career back;
    bool ok = careerFromJson(js, back);
    std::printf("roundtrip %d %d retired %d\n", (int)ok, (int)(careerToJson(back) == js), (int)retiredCareer(js));
    return 0;
}
int main(int argc, char** argv) {
    if (argc < 3) return 1;
    std::string cmd = argv[1], key = argv[2];
    if (cmd == "career") return careerRef((unsigned)std::strtoul(key.c_str(), nullptr, 10));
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
    if (cmd == "anim") {   // an animation made for you: its keys, and how long it took (stderr)
        std::string slot = argc > 3 ? argv[3] : "work_action";
        auto t0 = std::chrono::steady_clock::now();
        AutoAnimReport rep;
        Animation a = autoAnimate(d, slot, &rep);
        double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
        std::fprintf(stderr, "autoAnimate %s: %.0f ms\n", slot.c_str(), ms);
        std::printf("ok %d clips %d %d opened %.6g needed %.6g body %d %d keys %d\nnote %s\n", (int)rep.ok, rep.clipsBefore, rep.clipsAfter, rep.opened, rep.needed, (int)rep.bodyChecked, rep.bodyHits, (int)a.keys.size(), rep.note.c_str());
        for (auto& k : a.keys)
            std::printf("key %.6g F %d %s %.6g %.6g %.6g %d S %d %s %.6g %.6g %.6g %d ev %s gun %.6g %.6g %.6g %.6g %.6g %.6g\n", k.t, (int)k.firing.on, k.firing.part.c_str(), k.firing.at.x, k.firing.at.y, k.firing.angle, (int)k.gripF,
                        (int)k.support.on, k.support.part.c_str(), k.support.at.x, k.support.at.y, k.support.angle, (int)k.gripS, k.event.c_str(), k.gun[0], k.gun[1], k.gun[2], k.gun[3], k.gun[4], k.gun[5]);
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
