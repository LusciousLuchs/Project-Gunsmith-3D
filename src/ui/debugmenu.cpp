// The debug menu (0.10.43, the owner's: "a debug menu with cheats and the ability to debug test out of the garage").
// F7 (Act::DebugMenu) on any screen, or the pause menu's button. Always: the cheats (the same switches as Settings >
// Cheats). In career mode: money, reputation, days, customers of any kind, stock, guns marked tested, staff and
// machines, and any property for free, taken straight there (out of the home garage without earning it). On the
// range: health, ammunition, enemies, the level. A career the menu changed is marked (`Career::debugUsed`).
#include "app/app.hpp"
#include "app/audio.hpp"
#include "app/careermode.hpp"
#include "app/keys.hpp"
#include "app/mapedit.hpp"
#include "app/perf.hpp"
#include "app/range.hpp"
#include "app/settings.hpp"
#include "app/shop3d.hpp"
#include "career.hpp"
#include "extras/IconsFontAwesome6.h"
#include "ui/ui.hpp"
#include "imgui.h"
#include "raylib.h"
#include <algorithm>
#include <cstdlib>
#include <string>
#include <vector>

namespace {
float sc() { return CFG.uiScale; }
career::Career& C() { return CAREER; }
void used() { C().debugUsed = true; careerSave(); }
// another small button on this row if it fits, else the next row
bool flowButton(const char* label, bool first) {
    float w = ImGui::CalcTextSize(label, nullptr, true).x + ImGui::GetStyle().FramePadding.x * 2;
    if (!first) {
        float used = ImGui::GetItemRectMax().x - ImGui::GetWindowPos().x, room = ImGui::GetWindowContentRegionMax().x;
        if (used + ImGui::GetStyle().ItemSpacing.x + w <= room) ImGui::SameLine();
    }
    return ImGui::SmallButton(label);
}
const career::Property* here() { return career::propertyById(C(), C().here); }
int waitingHere() {
    int n = 0;
    for (auto& w : C().walkins) if (w.state == 0 && (C().props.empty() || w.prop == C().here)) n++;
    return n;
}
void endDays(int n) {
    for (int i = 0; i < n; i++) career::endDay(C());
    used();
    if (shopActive()) shopNewDay();
}
// a property of this kind, free, and off there at once (the garage is left behind if it's a proper store)
void getProperty(const career::PropertyKind& k) {
    career::Career& c = C();
    int city = here() ? here()->city : -1;
    if (shopActive()) { meSaveQuiet(); careerNoteMap(ME.map, c.here); }   // (the place you're standing in, as it is)
    c.money += k.price;
    std::string why;
    if (!career::buyProperty(c, k.id, "both", &why)) { c.money -= k.price; toast(why); return; }
    career::Property& p = c.props.back();
    career::setLocation(c, p, city >= 0 ? city : 0);
    c.here = p.id;
    career::sumStations(c);
    used();
    toast(std::string("Debug: a ") + k.name + " of your own. Taking you there.");
    if (shopActive()) careerOpenWorkshop(true);
}

void careerSection() {
    career::Career& c = C();
    if (c.debugUsed) ImGui::TextDisabled("This career has been changed with the debug menu.");
    // money and name
    ImGui::SeparatorText("Money and reputation");
    ImGui::Text("Money %s", TextFormat("$%.0f", c.money));
    for (double add : {1000.0, 10000.0, 100000.0, 1000000.0}) {
        ImGui::SameLine();
        if (ImGui::SmallButton(TextFormat("+$%s", add >= 1e6 ? "1M" : add >= 1e5 ? "100k" : add >= 1e4 ? "10k" : "1k"))) { c.money += add; used(); }
    }
    float rep = (float)c.reputation;
    ImGui::SetNextItemWidth(220 * sc());
    if (ImGui::SliderFloat("Reputation", &rep, 0, 100, "%.0f")) { c.reputation = rep; c.debugUsed = true; }
    if (ImGui::IsItemDeactivatedAfterEdit()) careerSave();
    ImGui::SameLine(); ImGui::TextDisabled("(%s)", career::tierName(c.reputation));
    // days
    ImGui::SeparatorText("Days");
    ImGui::Text("Day %d", c.day);
    ImGui::SameLine(); if (ImGui::SmallButton("End the day")) endDays(1);
    ImGui::SameLine(); if (ImGui::SmallButton("Skip a week")) endDays(7);
    ImGui::SameLine(); if (ImGui::SmallButton("Skip 30 days")) endDays(30);
    if (shopActive() && ImGui::SmallButton("Open the shop again (8:00)")) shopNewDay();
    // the properties: out of the garage without earning it
    ImGui::SeparatorText("Properties");
    if (const career::Property* h = here()) ImGui::TextDisabled("You're in: %s (%s)", h->name.empty() ? career::placeName(h->kind) : h->name.c_str(), h->role.c_str());
    for (auto& k : career::propertyKinds()) {
        if (std::string(k.id) == "garage") continue;
        ImGui::PushID(k.id);
        if (ImGui::Button(TextFormat("Get a %s free", k.name))) { getProperty(k); ImGui::PopID(); return; }
        if (ImGui::IsItemHovered()) ImGui::SetTooltip("A %s of your own for nothing, and you're taken straight there.%s", k.name,
                                                      std::string(k.id) == "retail" || std::string(k.id) == "warehouse" ? "\nYou move out of the home garage (as buying one does)." : "");
        ImGui::PopID();
    }
    for (auto& p : c.props) {
        if (p.id == c.here) continue;
        ImGui::PushID(p.id);
        if (ImGui::SmallButton(TextFormat("Go to %s", p.name.empty() ? career::placeName(p.kind) : p.name.c_str()))) { int id = p.id; ImGui::PopID(); careerGoTo(id); return; }
        ImGui::PopID();
    }
    if (career::Property* p = career::propertyById(c, c.here)) {
        float r = (float)p->rating;
        ImGui::SetNextItemWidth(220 * sc());
        if (ImGui::SliderFloat("Store rating", &r, 0, 5, "%.1f stars")) { p->rating = r; c.debugUsed = true; }
        if (ImGui::IsItemDeactivatedAfterEdit()) careerSave();
        if (ImGui::IsItemHovered()) ImGui::SetTooltip("Until the store is next changed in build mode (then it's worked out from what's in it again).");
        ImGui::TextDisabled("Up to %d customers a day here (a random number each day).", career::customerCap(c, *p));
    }
    // customers
    ImGui::SeparatorText("Customers");
    static int kind = 0;
    static const char* kinds[] = {"After a gun", "After a gun (fails the check)", "Ammunition", "Accessories", "A gun to clean", "Airsoft"};
    static const char* wants[] = {"gun", "trouble", "ammo", "accessory", "cleaning", "airsoft"};
    ImGui::SetNextItemWidth(220 * sc());
    ImGui::Combo("##dbgkind", &kind, kinds, IM_ARRAYSIZE(kinds));
    ImGui::SameLine();
    if (ImGui::Button("Send one in")) { c.walkins.push_back(career::customerOfKind(c, wants[kind], c.here)); used(); }
    ImGui::Text("%d waiting here", waitingHere());
    ImGui::SameLine();
    if (ImGui::SmallButton("Fill the store")) {
        const career::Property* p = here();
        int cap = p ? career::customerCap(c, *p) : 5;
        for (int i = waitingHere(); i < cap; i++) {
            double r = GetRandomValue(0, 999) / 1000.0;
            c.walkins.push_back(career::customerOfKind(c, r < 0.5 ? "gun" : r < 0.65 ? "airsoft" : r < 0.8 ? "ammo" : r < 0.9 ? "cleaning" : "accessory", c.here));
        }
        used();
    }
    ImGui::SameLine();
    if (ImGui::SmallButton("Send them all away")) {
        c.walkins.erase(std::remove_if(c.walkins.begin(), c.walkins.end(), [&](const career::Walkin& w) { return w.state == 0 && (c.props.empty() || w.prop == c.here); }), c.walkins.end());
        used();
    }
    // stock and guns
    ImGui::SeparatorText("Stock and guns");
    ImGui::Text("Ammunition %d   Accessories %d", c.ammo, c.accessories);
    if (flowButton("+20 ammunition", false)) { c.ammo += 20; used(); }
    if (flowButton("+20 accessories", false)) { c.accessories += 20; used(); }
    const auto& guns = careerGuns();
    static int gunPick = 0;
    if (guns.empty()) ImGui::TextDisabled("No guns in your Blueprints folder yet.");
    else {
        gunPick = std::clamp(gunPick, 0, (int)guns.size() - 1);
        ImGui::SetNextItemWidth(220 * sc());
        if (ImGui::BeginCombo("##dbggun", guns[gunPick].name.c_str())) {
            for (int i = 0; i < (int)guns.size(); i++) if (ImGui::Selectable(guns[i].name.c_str(), i == gunPick)) gunPick = i;
            ImGui::EndCombo();
        }
        const CareerGun& g = guns[gunPick];
        ImGui::SameLine();
        if (ImGui::Button("+3 copies")) {
            if (!c.sheets.count(g.name)) c.sheets[g.name] = g.fresh;
            c.stock[g.name] += 3;
            used();
        }
        if (ImGui::IsItemHovered()) ImGui::SetTooltip("Three finished copies in stock, no building needed.");
    }
    if (ImGui::SmallButton("Mark every gun tested (no jams)")) {
        for (auto& g : guns) { career::GunSheet s = g.fresh; s.rated = true; s.jamRate = 0; s.fired = 30; c.sheets[g.name] = s; }
        used();
    }
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("Skips the bench test: every gun rated as if it fired 30 rounds without a jam.");
    ImGui::SameLine();
    if (ImGui::SmallButton("Finish every build now")) { int n = career::finishAllBuilds(c); used(); toast(TextFormat("Debug: %d cop%s finished.", n, n == 1 ? "y" : "ies")); }
    // staff and machines
    ImGui::SeparatorText("Staff and machines");
    if (c.candidates.empty()) career::refreshCandidates(c);
    for (int i = 0; i < (int)c.candidates.size(); i++) {
        ImGui::PushID(i);
        bool hired = false;
        if (flowButton(TextFormat("Hire %s", c.candidates[i].name.c_str()), i == 0)) {
            std::string why;
            if (career::hire(c, i, &why)) used(); else toast(why);
            hired = true;
        }
        ImGui::PopID();
        if (hired) break;
    }
    if (flowButton("New people looking for work", c.candidates.empty())) { career::refreshCandidates(c); used(); }
    bool first = true;
    for (auto& m : career::machineKinds()) {
        ImGui::PushID(m.id);
        if (flowButton(TextFormat("A %s free", m.name), first)) {
            c.money += m.price;
            std::string why;
            if (career::buyMachine(c, m.id, &why)) { used(); toast(std::string("Debug: a ") + m.name + ". Place it with the Workstation tool in build mode."); }
            else { c.money -= m.price; toast(why); }
        }
        first = false;
        ImGui::PopID();
    }
}
}  // namespace

void debugTick() {
    if (std::getenv("GUNSMITH_DEBUGMENU")) { static int fr = 0; if (++fr == 3) A.showDebug = true; }   // (screenshots)
    if (const char* e = std::getenv("GUNSMITH_DEBUGPROP")) {   // (tests, screenshots) at frame 20, a property of that kind for free
        static int fr = 0;
        if (++fr == 20 && CAREER.on) for (auto& k : career::propertyKinds()) if (std::string(k.id) == e) getProperty(k);
    }
    if (actPressed(Act::DebugMenu)) { uiTick(); A.showDebug = !A.showDebug; }
}

void debugWindow() {
    if (!A.showDebug) return;
    if (A.showPause || A.showSettings || A.showTutorials) return;
    ImGui::SetNextWindowSize({440 * sc(), 0}, ImGuiCond_Appearing);
    ImGui::SetNextWindowPos({ImGui::GetIO().DisplaySize.x - 460 * sc(), 70 * sc()}, ImGuiCond_Appearing);
    ImGui::SetNextWindowSizeConstraints({320 * sc(), 120 * sc()}, {900 * sc(), ImGui::GetIO().DisplaySize.y - 90 * sc()});
    bool open = true;
    if (!ImGui::Begin(ICON_FA_SCREWDRIVER_WRENCH "  Debug menu (F7)###debugmenu", &open, ImGuiWindowFlags_NoCollapse)) { ImGui::End(); if (!open) A.showDebug = false; return; }
    if (!open) { A.showDebug = false; ImGui::End(); return; }
    ImGui::SeparatorText("Cheats");
    bool ch = false;
    ch |= ImGui::Checkbox("Auto feed", &CFG.cheatAutoFeed);
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("Every time the action opens far enough, a round goes from the magazine into the chamber.");
    ImGui::SameLine();
    ch |= ImGui::Checkbox("Brute force", &CFG.cheatBruteForce);
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("An action that didn't cycle, or jammed, is worked at once by an unseen strong hand.");
    if (ch) { applyCheats(); saveSettings(); }
    ImGui::SameLine();
    bool pf = CFG.perfOverlay > 0;
    if (ImGui::Checkbox("Frame times (F3)", &pf)) { if (pf) perf::toggle(); else while (CFG.perfOverlay > 0) perf::toggle(); }
    if (inCareer() || A.screen == Screen::Career || shopActive()) careerSection();
    if (A.screen == Screen::Range) { ImGui::SeparatorText("Range"); rangeDebugSection(); }
    if (!inCareer() && A.screen != Screen::Range) ImGui::TextDisabled("Career mode and the range have more in here.");
    ImGui::End();
}
