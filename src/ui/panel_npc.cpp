// Gunsmith3D - the NPC editor's top bar and side panel (see app/npcedit.hpp).
#include "app/npcedit.hpp"
#include "core/charpaint.hpp"
#include "app/paths.hpp"
#include "app/usertex.hpp"
#include <filesystem>
#include "app/app.hpp"
#include "app/fonts.hpp"
#include "app/settings.hpp"
#include "ui/ui.hpp"
#include "extras/IconsFontAwesome6.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace {
constexpr ImGuiWindowFlags FIXED = ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove | ImGuiWindowFlags_NoSavedSettings | ImGuiWindowFlags_NoBringToFrontOnFocus;
char saveName[96] = "";
bool showOpen = false;
}

void npcToolbar() {
    ImGui::SetNextWindowPos({0, 0});
    ImGui::SetNextWindowSize({(float)GetScreenWidth(), TOOLBAR_H});
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, {10 * CFG.uiScale, 7 * CFG.uiScale});
    ImGui::Begin("##npctoolbar", nullptr, FIXED);
    ImGui::PopStyleVar();
    if (ImGui::Button(ICON_FA_BARS)) A.showPause = true;
    if (tipHover()) ImGui::SetTooltip("Menu (Esc)");
    ImGui::SameLine(0, 14 * CFG.uiScale);
    ImGui::AlignTextToFramePadding();
    ImGui::TextDisabled(NE.player ? "Your character" : "NPC editor");
    ImGui::SameLine(0, 18 * CFG.uiScale);
    if (NE.player) {   // the character is kept as you go; Start again is the only other choice
        if (ImGui::Button(ICON_FA_ROTATE_LEFT "  Start again")) ImGui::OpenPopup("##charreset");
        if (ImGui::BeginPopup("##charreset")) {
            ImGui::TextUnformatted("Start your character again from the character maker's first choices? (Undo brings it back.)");
            if (ImGui::Button("Start again")) { std::string nm = NE.npc.name; CharLook L; L.on = true; NE.npc = characterFromLook(L); NE.npc.name = nm; NE.sel = 0; npcCommit(); npcFrame(); ImGui::CloseCurrentPopup(); }
            ImGui::EndPopup();
        }
    } else {
    if (ImGui::Button(ICON_FA_FLOPPY_DISK "  Save")) {
        if (npcSave(NE.file.empty() ? NE.npc.name : NE.file)) toast("Saved " + NE.file + " to your NPCs folder.");
        else toast("Couldn't save it.");
    }
    ImGui::SameLine();
    if (ImGui::Button(ICON_FA_FOLDER_OPEN "  Open")) showOpen = true;
    }
    ImGui::SameLine();
    if (ImGui::Button(ICON_FA_ROTATE_LEFT)) npcUndo();
    if (tipHover()) ImGui::SetTooltip("Undo (Ctrl+Z)");
    ImGui::SameLine();
    if (ImGui::Button(ICON_FA_ROTATE_RIGHT)) npcRedo();
    if (tipHover()) ImGui::SetTooltip("Redo (Ctrl+Y)");
    if (!NE.player) {   // (the character maker has nothing to turn by hand)
    ImGui::SameLine(0, 18 * CFG.uiScale);
    if (accentButton(ICON_FA_ARROWS_ROTATE "  Rings", CFG.editRings)) { CFG.editRings = !CFG.editRings; saveSettings(); }
    if (tipHover()) ImGui::SetTooltip("The rotation circles round the picked bone's joint (on or off)");
    ImGui::SameLine(0, 4 * CFG.uiScale);
    if (accentButton(ICON_FA_ARROWS_TO_CIRCLE "  Arrows", CFG.editArrows)) { CFG.editArrows = !CFG.editArrows; saveSettings(); }
    if (tipHover()) ImGui::SetTooltip("Move arrows on a picked bone end: drag one to aim the bone that way only (on or off)");
    }
    ImGui::End();
    if (showOpen) { ImGui::OpenPopup("Open an NPC"); showOpen = false; }
    ImGui::SetNextWindowSize({420 * CFG.uiScale, 0});
    if (ImGui::BeginPopupModal("Open an NPC", nullptr, ImGuiWindowFlags_NoSavedSettings)) {
        auto files = npcFiles();
        if (files.empty()) ImGui::TextDisabled("Nothing saved in your NPCs folder yet.");
        for (auto& f : files)
            if (ImGui::Selectable(f.c_str())) { if (npcOpen(f)) toast("Opened " + f + "."); ImGui::CloseCurrentPopup(); }
        ImGui::Separator();
        ImGui::TextDisabled("Start from:");
        for (auto& [k, label] : npcPresets())
            if (ImGui::Selectable(label.c_str())) { NE.npc = npcPreset(k); NE.sel = 0; NE.file.clear(); npcCommit(); npcFrame(); ImGui::CloseCurrentPopup(); }
        ImGui::Dummy({0, 4});
        if (ImGui::Button("Cancel")) ImGui::CloseCurrentPopup();
        ImGui::EndPopup();
    }
}

// ---------------------------------------------------------------- your character: the character maker
namespace {
// a row of choice buttons; true if one was clicked
bool choices(const char* id, std::string& v, std::initializer_list<std::pair<const char*, const char*>> opts) {
    bool hit = false;
    float avail = ImGui::GetContentRegionAvail().x, x = 0, sp = 2 * CFG.uiScale;
    ImGui::PushID(id);
    for (auto& [key, label] : opts) {
        float w = ImGui::CalcTextSize(label).x + ImGui::GetStyle().FramePadding.x * 2;
        if (x > 0 && x + sp + w <= avail) ImGui::SameLine(0, sp); else x = 0;
        if (accentButton(label, v == key)) { if (v != key) { v = key; hit = true; } }
        x += w + sp;
    }
    ImGui::PopID();
    return hit;
}
bool colour(const char* id, std::string& hex) {
    Color c = hexColor(hex);
    float col[3] = {c.r / 255.f, c.g / 255.f, c.b / 255.f};
    if (ImGui::ColorEdit3(id, col, ImGuiColorEditFlags_NoInputs)) { hex = colorHex(col); return true; }
    return false;
}
// a type from a list (a drop-down); true if another was picked
bool kindCombo(const char* id, std::string& v, const std::vector<charpaint::Choice>& opts, float w) {
    const char* cur = opts.empty() ? "" : opts[0].name;
    for (auto& o : opts) if (v == o.id) cur = o.name;
    bool hit = false;
    ImGui::SetNextItemWidth(w);
    if (ImGui::BeginCombo(id, cur, ImGuiComboFlags_HeightLarge)) {
        for (auto& o : opts)
            if (ImGui::Selectable(o.name, v == o.id) && v != o.id) { v = o.id; hit = true; }
        ImGui::EndCombo();
    }
    return hit;
}
// a colour: a swatch that opens the usual colours for it and a picker; `done` when an edit is finished (for undo)
const std::vector<const char*>& swatchesOf(int kind) {
    static const std::vector<const char*> skin = {"#f6dccb", "#f1d3bd", "#e0b394", "#c8a088", "#a5785a", "#8a5e40", "#7a5238", "#4e3424"};
    static const std::vector<const char*> hair = {"#1c1a18", "#3b2a1e", "#6a4a2e", "#7a3a20", "#c8a060", "#e0c890", "#8a8682", "#dcdad6",
                                                  "#a02030", "#2a4a9a", "#c84a8a", "#3a8a4a"};
    static const std::vector<const char*> eyes = {"#2a1c14", "#5a3a22", "#7a6a3a", "#4a6a3a", "#4a6a8a", "#6a7680"};
    static const std::vector<const char*> cloth = {"#e8e6e0", "#a8aaa8", "#5d6064", "#3a3c3e", "#1e1f22", "#2a3550", "#3a5a8a", "#3b4f6e",
                                                   "#8a2e2a", "#5a2228", "#e8641c", "#e3e83a", "#56603e", "#2f4a3a", "#a58f6a", "#5f5a46",
                                                   "#8a7050", "#5a3d26"};
    static const std::vector<const char*> leather = {"#26231f", "#1e1f22", "#4a3626", "#5a3d26", "#6e4a2c", "#8a6440", "#a58f6a", "#2e4a2a",
                                                     "#8c7a5a", "#d8c8a0", "#3a4038", "#c8402a"};
    switch (kind) { case 0: return skin; case 1: return hair; case 2: return eyes; case 4: return leather; default: return cloth; }
}
bool colourPick(const char* id, std::string& hex, int kind, bool& done) {
    Color c = hexColor(hex);
    ImVec4 cv(c.r / 255.f, c.g / 255.f, c.b / 255.f, 1);
    bool hit = false;
    ImGui::PushID(id);
    const float h = ImGui::GetFrameHeight();
    if (ImGui::ColorButton("##sw", cv, ImGuiColorEditFlags_NoTooltip, {h * 1.6f, h})) ImGui::OpenPopup("##pick");
    if (tipHover()) ImGui::SetTooltip("Its colour: click to change it");
    if (ImGui::BeginPopup("##pick")) {
        const auto& sw = swatchesOf(kind);
        const float s = 22 * CFG.uiScale;
        for (size_t i = 0; i < sw.size(); i++) {
            Color q = hexColor(sw[i]);
            ImGui::PushID((int)i);
            if (i % 6) ImGui::SameLine(0, 3 * CFG.uiScale);
            if (ImGui::ColorButton("##q", ImVec4(q.r / 255.f, q.g / 255.f, q.b / 255.f, 1), ImGuiColorEditFlags_NoTooltip, {s, s})) { hex = sw[i]; hit = done = true; }
            ImGui::PopID();
        }
        float col[3] = {c.r / 255.f, c.g / 255.f, c.b / 255.f};
        ImGui::SetNextItemWidth(6 * s + 15 * CFG.uiScale);
        if (ImGui::ColorPicker3("##p", col, ImGuiColorEditFlags_NoSidePreview | ImGuiColorEditFlags_NoInputs | ImGuiColorEditFlags_PickerHueBar)) { hex = colorHex(col); hit = true; }
        if (ImGui::IsItemDeactivatedAfterEdit()) done = true;
        ImGui::EndPopup();
    }
    ImGui::PopID();
    return hit;
}
// one row: its name, the kind, and (when it has one) its colour
bool kindRow(const char* label, const char* id, std::string& v, const std::vector<charpaint::Choice>& opts, std::string* col, int ckind, bool& done,
             bool showColour = true) {
    prop(label);
    const float h = ImGui::GetFrameHeight(), sp = ImGui::GetStyle().ItemSpacing.x;
    bool hit = kindCombo(id, v, opts, col && showColour ? ImGui::GetContentRegionAvail().x - h * 1.6f - sp : ImGui::GetContentRegionAvail().x);
    if (hit) done = true;
    if (col && showColour) { ImGui::SameLine(0, sp); hit |= colourPick(id, *col, ckind, done); }
    return hit;
}
// a look's whole outfit at once
struct Outfit { const char* name; const char* tip; void (*apply)(CharLook&); };
const std::vector<Outfit>& outfits() {
    static const std::vector<Outfit> v = {
        {"Gunsmith", "A work shirt, a canvas shop apron, work trousers, boots, safety glasses",
         [](CharLook& L) { L.top = "workshirt"; L.topColor = "#5d7088"; L.pants = "work"; L.pantsColor = "#4a4034"; L.feet = "boots"; L.shoes = "#4a3626";
                           L.apron = "shop"; L.apronColor = "#6b5a44"; L.toolBelt.clear(); L.belt = true; L.gloves = false; L.hat = false; L.headphones = false;
                           L.glasses = true; L.glassesStyle = "safety"; L.glassesColor = "#3a3d42"; L.lensColor.clear(); }},
        {"Machinist", "Coveralls, a bump cap, safety glasses, ear defenders and gloves",
         [](CharLook& L) { L.top = "coveralls"; L.topColor = "#3a4a66"; L.feet = "boots"; L.shoes = "#26231f"; L.apron.clear(); L.toolBelt.clear();
                           L.hat = true; L.hatStyle = "bump"; L.hatColor = "#2a3550"; L.headphones = true; L.headphonesColor = "#c8402a";
                           L.glasses = true; L.glassesStyle = "safety"; L.glassesColor = "#3a3d42"; L.lensColor.clear(); L.gloves = true; L.glovesColor = "#8c7a5a"; }},
        {"Shop floor", "A shop coat, jeans, a leather tool belt and work boots",
         [](CharLook& L) { L.top = "shopcoat"; L.topColor = "#8e969c"; L.pants = "jeans"; L.pantsColor = "#3b4f6e"; L.feet = "boots"; L.shoes = "#4a3626";
                           L.apron.clear(); L.toolBelt = "leather"; L.toolBeltColor = "#6e4a2c"; L.hat = false; L.headphones = false; L.glasses = false; L.gloves = false; }},
        {"Leather apron", "A flannel shirt under a heavy leather apron, gloves",
         [](CharLook& L) { L.top = "flannel"; L.topColor = "#8a2e2a"; L.pants = "jeans"; L.pantsColor = "#3b4f6e"; L.feet = "boots"; L.shoes = "#4a3626";
                           L.apron = "leather"; L.apronColor = "#6e4a2c"; L.toolBelt.clear(); L.gloves = true; L.glovesColor = "#8c7a5a"; L.hat = false;
                           L.headphones = false; L.glasses = true; L.glassesStyle = "square"; L.glassesColor = "#1c1e22"; L.lensColor.clear(); }},
        {"Range day", "A polo shirt, cargo trousers, a cap, shooting glasses and ear defenders",
         [](CharLook& L) { L.top = "polo"; L.topColor = "#2f4a3a"; L.pants = "cargo"; L.pantsColor = "#5f5a46"; L.feet = "boots"; L.shoes = "#4a3626";
                           L.apron.clear(); L.toolBelt.clear(); L.belt = true; L.gloves = false; L.hat = true; L.hatStyle = "cap"; L.hatColor = "#4a5240";
                           L.headphones = true; L.headphonesColor = "#3a4038"; L.glasses = true; L.glassesStyle = "shooting"; L.glassesColor = "#26282c"; L.lensColor.clear(); }},
        {"Hunting", "A blaze orange jacket, camo trousers and rubber boots",
         [](CharLook& L) { L.top = "hunting"; L.topColor = "#e8641c"; L.pants = "camo"; L.pantsColor = "#56603e"; L.feet = "wellies"; L.shoes = "#2e4a2a";
                           L.apron.clear(); L.toolBelt.clear(); L.gloves = false; L.hat = true; L.hatStyle = "beanie"; L.hatColor = "#e8641c"; L.headphones = false; L.glasses = false; }},
        {"Weekend", "An open flannel shirt over a T-shirt, jeans, boots and a beanie",
         [](CharLook& L) { L.top = "openflannel"; L.topColor = "#8a2e2a"; L.underColor = "#e4dac6"; L.pants = "jeans"; L.pantsColor = "#3b4f6e"; L.feet = "boots";
                           L.shoes = "#4a3626"; L.apron.clear(); L.toolBelt.clear(); L.belt = false; L.gloves = false; L.hat = true; L.hatStyle = "beanie";
                           L.hatColor = "#3a3a3e"; L.headphones = false; L.glasses = false; }},
        {"Casual", "A T-shirt, jeans and shoes",
         [](CharLook& L) { L.top = "tshirt"; L.topColor = "#4f5d52"; L.pants = "jeans"; L.pantsColor = "#3b4f6e"; L.feet = "shoes"; L.shoes = "#26231f";
                           L.apron.clear(); L.toolBelt.clear(); L.belt = true; L.gloves = false; L.hat = false; L.headphones = false; L.glasses = false; }},
    };
    return v;
}
}  // namespace

// The character maker (0.10.23): a body, then a kind and a colour for each thing it wears. Nothing is shaped by hand.
static void characterPanel() {
    auto& n = NE.npc;
    CharLook& L = n.look;
    bool rebuild = false, done = false;
    auto fin = [&]() { if (ImGui::IsItemDeactivatedAfterEdit()) done = true; };
    ImGui::PushTextWrapPos(0);
    ImGui::TextDisabled("You, in Pose, on the range and in your shop. Pick a kind and a colour for each; it's kept as you go.");
    ImGui::PopTextWrapPos();
    prop("Name"); inputText("##cname", n.name); fin();

    if (section("Outfits", true)) {
        ImGui::TextDisabled("A whole outfit at once (change any of it after):");
        float avail = ImGui::GetContentRegionAvail().x, x = 0, sp = 3 * CFG.uiScale;
        for (auto& o : outfits()) {
            float w = ImGui::CalcTextSize(o.name).x + ImGui::GetStyle().FramePadding.x * 2;
            if (x > 0 && x + sp + w <= avail) ImGui::SameLine(0, sp); else x = 0;
            if (ImGui::Button(o.name)) { o.apply(L); rebuild = done = true; }
            if (tipHover()) ImGui::SetTooltip("%s", o.tip);
            x += w + sp;
        }
    }
    if (section("Body", true)) {
        rebuild |= choices("body", L.body, {{"male", "Male"}, {"female", "Female"}});
        float hp = (float)L.height * 100, bp = (float)L.build * 100;
        prop("Height");
        if (ImGui::SliderFloat("##h", &hp, 85, 115, "%.0f%%")) { L.height = hp / 100.0; rebuild = true; }
        fin();
        prop("Build");
        if (ImGui::SliderFloat("##b", &bp, 80, 130, bp < 95 ? "Slim (%.0f%%)" : bp > 110 ? "Heavy (%.0f%%)" : "%.0f%%")) { L.build = bp / 100.0; rebuild = true; }
        fin();
        ImGui::TextDisabled("%.2f m tall", npcHeight(n) / 1000);
        prop("Skin"); rebuild |= colourPick("skin", L.skin, 0, done);
        ImGui::SameLine();
        for (const char* sk : swatchesOf(0)) {   // the usual tones, right here
            Color c = hexColor(sk);
            ImGui::PushID(sk);
            ImGui::SameLine(0, 2 * CFG.uiScale);
            if (ImGui::ColorButton("##sw", ImVec4(c.r / 255.f, c.g / 255.f, c.b / 255.f, 1), ImGuiColorEditFlags_NoTooltip, {14 * CFG.uiScale, ImGui::GetFrameHeight()})) { L.skin = sk; rebuild = done = true; }
            ImGui::PopID();
        }
        prop("Eyes"); rebuild |= colourPick("eyes", L.eyes, 2, done);
        rebuild |= kindRow("Hair", "##hair", L.hair, charpaint::hairs(), &L.hairColor, 1, done, L.hair != "none");
    }
    if (section("Clothes", true)) {
        std::string was = L.top;
        if (kindRow("Top", "##top", L.top, charpaint::tops(), &L.topColor, 3, done)) {
            rebuild = true;
            if (L.top != was) { std::string u = charpaint::usualColor("top", L.top); if (!u.empty()) L.topColor = u; }
        }
        if (L.top == "openflannel") { prop("T-shirt under it"); rebuild |= colourPick("under", L.underColor, 3, done); }
        if (L.top != "coveralls") {
            std::string wasP = L.pants;
            if (kindRow("Trousers", "##pants", L.pants, charpaint::pants(), &L.pantsColor, 3, done)) {
                rebuild = true;
                if (L.pants != wasP) { std::string u = charpaint::usualColor("pants", L.pants); if (!u.empty()) L.pantsColor = u; }
            }
        } else ImGui::TextDisabled("Coveralls are top and trousers in one.");
        std::string wasF = L.feet;
        if (kindRow("Feet", "##feet", L.feet, charpaint::feet(), &L.shoes, 4, done)) {
            rebuild = true;
            if (L.feet != wasF) L.shoes = L.feet == "wellies" ? "#2e4a2a" : L.feet == "boots" ? "#4a3626" : "#26231f";
        }
        static const std::vector<charpaint::Choice> gloves = {{"", "None"}, {"on", "Work gloves"}};
        std::string g = L.gloves ? "on" : "";
        if (kindRow("Gloves", "##gloves", g, gloves, &L.glovesColor, 4, done, L.gloves)) { L.gloves = !g.empty(); rebuild = true; }
    }
    if (section("Workshop", true)) {
        std::string wasA = L.apron;
        if (kindRow("Apron", "##apron", L.apron, charpaint::aprons(), &L.apronColor, 4, done, !L.apron.empty())) {
            rebuild = true;
            if (L.apron != wasA && !L.apron.empty()) L.apronColor = charpaint::usualColor("apron", L.apron);
        }
        std::string wasT = L.toolBelt;
        if (kindRow("Tool belt", "##tbelt", L.toolBelt, charpaint::toolBelts(), &L.toolBeltColor, 4, done, !L.toolBelt.empty())) {
            rebuild = true;
            if (L.toolBelt != wasT && !L.toolBelt.empty()) L.toolBeltColor = charpaint::usualColor("toolbelt", L.toolBelt);
        }
        static const std::vector<charpaint::Choice> belts = {{"", "None"}, {"on", "Belt"}};
        std::string b = L.belt ? "on" : "";
        if (kindRow("Belt", "##belt", b, belts, &L.beltColor, 4, done, L.belt)) { L.belt = !b.empty(); rebuild = true; }
    }
    if (section("Head", true)) {
        std::string h = L.hat ? L.hatStyle : "";
        if (kindRow("Hat", "##hat", h, charpaint::hats(), &L.hatColor, 3, done, L.hat)) {
            L.hat = !h.empty();
            if (L.hat) { if (h == "bump" && L.hatStyle != "bump") L.hatColor = "#2a3550"; L.hatStyle = h; }
            rebuild = true;
        }
        static const std::vector<charpaint::Choice> ears = {{"", "None"}, {"on", "Ear defenders"}};
        std::string e = L.headphones ? "on" : "";
        if (kindRow("Ears", "##ears", e, ears, &L.headphonesColor, 3, done, L.headphones)) { L.headphones = !e.empty(); rebuild = true; }
        static const std::vector<charpaint::Choice> glasses = {{"", "None"}, {"sun", "Round sunglasses"}, {"aviator", "Aviators"}, {"square", "Square frames"},
                                                               {"shooting", "Shooting glasses"}, {"safety", "Safety glasses"}};
        std::string gs = L.glasses ? L.glassesStyle : "";
        if (kindRow("Glasses", "##glasses", gs, glasses, &L.glassesColor, 3, done, L.glasses)) {
            L.glasses = !gs.empty();
            if (L.glasses && gs != L.glassesStyle) {   // the style's own frame and lenses to start from
                L.glassesStyle = gs;
                L.lensColor.clear();
                L.glassesColor = gs == "aviator" ? "#c9a85a" : gs == "shooting" ? "#26282c" : gs == "safety" ? "#3a3d42" : "#1c1e22";
            }
            rebuild = true;
        }
        if (L.glasses) {
            static const std::vector<charpaint::Choice> lenses = {{"", "Usual"}, {"clear", "Clear"}, {"#1a1c1e", "Dark"}, {"#e8b41cb8", "Yellow"},
                                                                  {"#e0703090", "Amber"}, {"#4b5646", "Green"}, {"#3c6a9ab0", "Blue"}};
            rebuild |= kindRow("Lenses", "##lens", L.lensColor, lenses, nullptr, 3, done);
        }
    }
    L.height = std::clamp(L.height, 0.85, 1.15);
    L.build = std::clamp(L.build, 0.8, 1.3);
    if (rebuild) {
        std::string nm = n.name;
        n = characterFromLook(L);   // (nothing else kept: the maker is only these choices)
        n.name = nm;
        NE.sel = 0;
        if (ImGui::IsMouseReleased(ImGuiMouseButton_Left) || !ImGui::IsMouseDown(ImGuiMouseButton_Left)) done = true;
    }
    if (done) npcCommit();
}

void npcPanel() {
    auto& n = NE.npc;
    if (NE.player) {
        ImGui::SetNextWindowPos({GetScreenWidth() - PANEL_W, TOOLBAR_H});
        ImGui::SetNextWindowSize({PANEL_W, GetScreenHeight() - TOOLBAR_H});
        ImGui::Begin("##npcpanel", nullptr, FIXED);
        characterPanel();
        ImGui::End();
        return;
    }
    ImGui::SetNextWindowPos({GetScreenWidth() - PANEL_W, TOOLBAR_H});
    ImGui::SetNextWindowSize({PANEL_W, GetScreenHeight() - TOOLBAR_H});
    ImGui::Begin("##npcpanel", nullptr, FIXED);
    bool done = false;   // an edit finished this frame: it goes on the undo list
    auto fin = [&]() { if (ImGui::IsItemDeactivatedAfterEdit()) done = true; };
    prop("Name"); if (inputText("##nname", n.name)) {} fin();
    ImGui::TextDisabled("%d bones, %.2f m tall", (int)n.bones.size(), npcHeight(n) / 1000);
    ImGui::Dummy({0, 4 * CFG.uiScale});

    if (section("Body", true)) {
        ImGui::TextDisabled("Click a bone in the view, or here.");
        ImGui::BeginChild("##bones", {0, 150 * CFG.uiScale}, ImGuiChildFlags_Borders);
        // the tree, by depth
        std::vector<int> depth(n.bones.size(), 0);
        for (size_t i = 1; i < n.bones.size(); i++) depth[i] = n.bones[i].parent >= 0 && n.bones[i].parent < (int)i ? depth[n.bones[i].parent] + 1 : 1;
        for (size_t i = 0; i < n.bones.size(); i++) {
            ImGui::SetCursorPosX(ImGui::GetCursorPosX() + depth[i] * 12 * CFG.uiScale);
            ImGui::PushID((int)i);
            if (ImGui::Selectable(n.bones[i].name.c_str(), NE.sel == (int)i)) { NE.sel = (int)i; NE.endPicked = false; }
            ImGui::PopID();
        }
        ImGui::EndChild();
        float w3 = (ImGui::GetContentRegionAvail().x - 2 * ImGui::GetStyle().ItemSpacing.x) / 3;
        if (ImGui::Button(NE.player ? "Add gear" : "Add a bone", {w3, 0})) {
            NpcBone b; b.parent = NE.sel; b.name = "Bone " + std::to_string(n.bones.size() + 1);
            const NpcBone& p = n.bones[NE.sel];
            b.len = p.len * 0.8; b.r0 = p.r1; b.r1 = p.r1 * 0.8; b.color = p.color;
            n.bones.push_back(b); NE.sel = (int)n.bones.size() - 1; done = true;
        }
        if (tipHover()) ImGui::SetTooltip(NE.player ? "A piece of gear hanging off the selected bone (a helmet off the head, a pouch off the pelvis).\nShape and place it like any bone." : "A new bone hanging off the end of the selected one.");
        ImGui::SameLine();
        bool core = NE.player && NE.sel < (int)n.bones.size() && npcCoreBone(n.bones[NE.sel].name);   // (a human keeps its own bones)
        ImGui::BeginDisabled(NE.sel == 0 || core);
        if (ImGui::Button("Mirror it", {w3, 0})) { npcMirrorBone(n, NE.sel); done = true; }
        if (tipHover()) ImGui::SetTooltip("A copy of this bone and everything on it, on the other side (an arm, a leg).");
        ImGui::SameLine();
        if (dangerButton("Delete", {w3, 0})) { npcRemoveBone(n, NE.sel); NE.sel = 0; done = true; }
        ImGui::EndDisabled();
    }
    if (NE.sel >= (int)n.bones.size()) NE.sel = 0;
    NpcBone& b = n.bones[NE.sel];
    if (section("This bone", true)) {
        prop("Name"); inputText("##bname", b.name); fin();
        if (NE.player && npcCoreBone(b.name)) ImGui::TextDisabled("One of a human's own bones: shape it, it stays.");
        if (NE.sel > 0 && !(NE.player && npcCoreBone(b.name))) {
            prop("Hangs off");
            if (ImGui::BeginCombo("##bparent", n.bones[b.parent].name.c_str())) {
                for (int k = 0; k < NE.sel; k++)
                    if (ImGui::Selectable((n.bones[k].name + "##p" + std::to_string(k)).c_str(), b.parent == k)) { b.parent = k; done = true; }
                ImGui::EndCombo();
            }
            pNum("Where on it", b.at, 0.01, "%.2f", "0: its start, 1: its end."); b.at = std::clamp(b.at, 0.0, 1.0); fin();
            pNumU("Across", b.side, 1, Q::Length, 0, "How far to the side of that point (+ its right).", SIGNED); fin();
        } else {
            pNumU("Height", n.rootHeight, 5, Q::Length, 0, "Where the root bone starts, above the ground."); fin();
            pNum("Lean forward", n.rootBend, 1, "%.0f\xc2\xb0", "90: the body lies forward (four legs)."); fin();
        }
        pNumU("Length", b.len, 2, Q::Length, 0); b.len = std::max(1.0, b.len); fin();
        pNumU("Thick at start", b.r0, 1, Q::Length, 0, "Its radius where it starts."); b.r0 = std::max(0.5, b.r0); fin();
        pNumU("Thick at end", b.r1, 1, Q::Length, 0, "Its radius where it ends."); b.r1 = std::max(0.5, b.r1); fin();
        static const char* shapes[] = {"capsule", "cylinder", "box", "ball", "wedge"};
        int sh = 0;
        for (int k = 0; k < 5; k++) if (b.shape == shapes[k]) sh = k;
        prop("Shape", "Rounded: round ends. Cylinder: flat ends. Box: a rounded square across.\nBall: an egg as long as the bone. Wedge: a box thinning to an edge at its end (a foot, a blade).");
        if (ImGui::Combo("##bshape", &sh, "Rounded\0Cylinder\0Box\0Ball / egg\0Wedge\0")) { b.shape = shapes[sh]; done = true; }
        double wp = b.width * 100, dp = b.depth * 100, bp = b.bulge * 100;
        if (pNum("Width", wp, 1, "%.0f%%", "Stretches it side to side: 50% is half as wide (a flat chest, a hand).")) b.width = std::clamp(wp / 100, 0.05, 10.0);
        fin();
        if (pNum("Depth", dp, 1, "%.0f%%", "Stretches it front to back.")) b.depth = std::clamp(dp / 100, 0.05, 10.0);
        fin();
        if (pNum("Bulge", bp, 1, "%+.0f%%", "Swells its middle (a calf, a bicep, a belly). Negative pinches it in.")) b.bulge = std::clamp(bp / 100, -0.9, 3.0);
        fin();
        Color c = hexColor(b.color);
        float col[3] = {c.r / 255.f, c.g / 255.f, c.b / 255.f};
        prop("Colour");
        if (ImGui::ColorEdit3("##bcol", col, ImGuiColorEditFlags_NoInputs)) b.color = colorHex(col);
        fin();
        prop("Picture", "A picture on the bone: one of the gun finishes, or your own from your Textures folder. Its colour tints it (white shows it true).");
        if (texturePicker(b.texture)) done = true;
        if (!b.texture.empty()) { pNumU("Picture size", b.texScale, 5, Q::Length, 0, "How big one copy of the picture is before it repeats."); b.texScale = std::clamp(b.texScale, 1.0, 5000.0); fin(); }
        if (ImGui::Button("Use this look on its mirror twin", {-1, 0})) {   // the same bone on the other side: same look
            std::string nm = b.name, other = nm;
            auto swap = [&](const char* x, const char* y) { size_t q = nm.find(x); if (q != std::string::npos) other = nm.substr(0, q) + y + nm.substr(q + std::strlen(x)); };
            swap("(left)", "(right)"); if (other == nm) swap("(right)", "(left)");
            for (auto& o : n.bones)
                if (&o != &b && o.name == other) { o.shape = b.shape; o.width = b.width; o.depth = b.depth; o.bulge = b.bulge; o.color = b.color; o.texture = b.texture; o.texScale = b.texScale; o.r0 = b.r0; o.r1 = b.r1; o.len = b.len; done = true; }
        }
        if (tipHover()) ImGui::SetTooltip("Copies shape, size, colour and picture to the bone with the same name on the other side: (left) and (right).");
        heading("Pose");
        ImGui::TextDisabled("Or drag the dot at its end in the view.");
        pNum("Bend", b.bend, 1, "%.0f\xc2\xb0", "Forward (+) or back, from the bone it hangs off."); fin();
        pNum("Turn", b.turn, 1, "%.0f\xc2\xb0", "To its right (+) or left."); fin();
        pNum("Twist", b.twist, 1, "%.0f\xc2\xb0", "About its own length."); fin();
        if (!NE.player) {   // (your character: armour is the armour bar, plates you pick up)
            heading("When it's hit");
            pCheck("Weak spot", b.vital, "Hits here do triple damage: a head, a glowing core.");
            if (ImGui::IsItemEdited()) done = true;
            double ar = b.armor * 100;
            if (pNum("Armour", ar, 1, "%.0f%%", "How much of a hit it stops.")) b.armor = std::clamp(ar / 100, 0.0, 1.0);
            fin();
        }
    }
    if (!NE.player && section("In a fight", false)) {
        ImGui::PushTextWrapPos(0);
        ImGui::TextDisabled("Saved with it now; used once NPCs come alive on maps (coming next).");
        ImGui::PopTextWrapPos();
        pNum("Health", n.health, 1, "%.0f"); n.health = std::max(1.0, n.health); fin();
        pNum("Armour", n.armorBar, 5, "%.0f", "Its armour bar, as armour plates give the player (50 a plate, so 150 is three plates).\nWhile it lasts it soaks 70% of each hit; the rest goes to health. 0: no armour.");
        n.armorBar = std::clamp(n.armorBar, 0.0, 1000.0); fin();
        pNum("Speed", n.speed, 0.1, "%.1f m/s", "Walking pace about 1.4, a sprint about 6."); n.speed = std::max(0.0, n.speed); fin();
        int at = n.attack == "ranged" ? 1 : n.attack == "explode" ? 2 : 0;
        prop("Attacks");
        if (ImGui::Combo("##natt", &at, "Up close\0With a gun\0Explodes\0")) { n.attack = at == 1 ? "ranged" : at == 2 ? "explode" : "melee"; done = true; }
        if (at == 1) {   // a gun made for NPCs (Firing > Made for NPCs in the gun designer)
            prop("Gun", "A gun made for NPCs: in the gun designer, Firing > Made for NPCs.\nIt never needs reloading and never runs out.");
            if (ImGui::BeginCombo("##ngun", n.gun.empty() ? "Choose..." : n.gun.c_str())) {
                static std::vector<std::string> guns; static double when = -10;
                if (GetTime() - when > 2) { guns = npcGunFiles(); when = GetTime(); }
                if (guns.empty()) ImGui::TextDisabled("None yet. In the gun designer, tick Firing > Made for NPCs and save it.");
                for (auto& g : guns) if (ImGui::Selectable(g.c_str(), n.gun == g)) { n.gun = g; done = true; }
                ImGui::EndCombo();
            }
        }
        else { pNum("Damage", n.damage, 1, "%.0f"); fin(); }
        pNum(at == 1 ? "Shoots from" : "Reach", n.reach, 0.1, "%.1f m"); fin();
        pNum("Sees you at", n.sight, 1, "%.0f m"); fin();
        int bh = n.behaviour == "stand" ? 0 : n.behaviour == "wander" ? 1 : n.behaviour == "guard" ? 3 : 2;
        prop("Behaviour");
        if (ImGui::Combo("##nbeh", &bh, "Stands still\0Wanders\0Chases you\0Guards its spot\0")) {
            const char* v[] = {"stand", "wander", "chase", "guard"}; n.behaviour = v[bh]; done = true;
        }
    }
    ImGui::Dummy({0, 8 * CFG.uiScale});
    if (!NE.player) {
    heading("Save as");
    if (!saveName[0]) std::snprintf(saveName, sizeof saveName, "%s", NE.file.empty() ? n.name.c_str() : NE.file.c_str());
    ImGui::SetNextItemWidth(-1);
    ImGui::InputText("##nsave", saveName, sizeof saveName);
    if (ImGui::Button("Save to my NPCs", {-1, 0})) {
        if (npcSave(saveName)) toast("Saved " + NE.file + " to your NPCs folder."); else toast("Couldn't save it.");
    }
    }
    ImGui::End();
    if (done) npcCommit();
}
