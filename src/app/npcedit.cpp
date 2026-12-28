// Gunsmith3D - the NPC editor (see npcedit.hpp).
#include "app/npcedit.hpp"
#include "app/gizmo.hpp"
#include "app/app.hpp"
#include "app/gfx.hpp"
#include "app/paths.hpp"
#include "app/perf.hpp"
#include "app/settings.hpp"
#include "app/usertex.hpp"
#include "raymath.h"
#include "rlgl.h"
#include "imgui.h"
#include "map.hpp"
#include "charmesh.hpp"
#include "charpaint.hpp"

#include <algorithm>
#include <array>
#include <functional>
#include <cmath>
#include <filesystem>
#include <fstream>
#include <sstream>
#include <map>
#include <cstdint>
#include <unordered_map>

namespace fs = std::filesystem;
NpcEdit NE;
static std::string npcAutosave() { return std::string(NPCS_DIR) + "/_editing.json"; }   // what's in the editor, kept between sessions

namespace {
constexpr float S = 0.01f;   // drawing units per millimetre (1 unit = 10 cm)
Camera3D cam{};
Vector3 W(const double p[3]) { return {(float)p[0] * S, (float)p[1] * S, (float)p[2] * S}; }
Vector3 V(const double p[3]) { return {(float)p[0], (float)p[1], (float)p[2]}; }

void updateCam() {
    Vector3 t{0, NE.targetY, 0};
    cam.target = t;
    cam.position = {t.x + NE.dist * std::cos(NE.pitch) * std::sin(NE.yaw), t.y + NE.dist * std::sin(NE.pitch), t.z + NE.dist * std::cos(NE.pitch) * std::cos(NE.yaw)};
    cam.up = {0, 1, 0}; cam.fovy = 40; cam.projection = CAMERA_PERSPECTIVE;
}
float viewW() { return (float)GetScreenWidth() - PANEL_W; }
Ray rayAt(Vector2 m) {   // the 3D view fills the screen left of the panel, under the toolbar
    float vw = viewW(), vh = (float)GetScreenHeight() - TOOLBAR_H;
    // build it by hand for the view's aspect
    Matrix view = MatrixLookAt(cam.position, cam.target, cam.up);
    Matrix proj = MatrixPerspective(cam.fovy * DEG2RAD, vw / std::max(1.f, vh), 0.05, 1000);
    float nx = 2 * m.x / vw - 1, ny = 1 - 2 * (m.y - TOOLBAR_H) / vh;
    Vector3 a = Vector3Unproject({nx, ny, -1}, proj, view), b = Vector3Unproject({nx, ny, 1}, proj, view);
    return {a, Vector3Normalize(Vector3Subtract(b, a))};
}
Vector2 toScreenV(Vector3 w) {
    float vw = viewW(), vh = (float)GetScreenHeight() - TOOLBAR_H;
    Matrix view = MatrixLookAt(cam.position, cam.target, cam.up);
    Matrix proj = MatrixPerspective(cam.fovy * DEG2RAD, vw / std::max(1.f, vh), 0.05, 1000);
    Quaternion q = {w.x, w.y, w.z, 1};
    q = QuaternionTransform(q, view); q = QuaternionTransform(q, proj);
    if (q.w <= 0) return {-1e5f, -1e5f};
    return {(q.x / q.w + 1) / 2 * vw, TOOLBAR_H + (1 - q.y / q.w) / 2 * vh};
}
// the bone nearest the ray, within its thickness
Rings gRings;   // the selected bone's rotation rings
Arrows gNArr;   // ...and its picked end's move arrows (red X, green up, blue Z)
Vector3 gNArrE0{};
int pickBone(Ray r) {
    auto P = npcPose(NE.npc);
    int best = -1; float bt = 1e30f;
    for (size_t i = 0; i < P.size(); i++) {
        Vector3 a = W(P[i].a), b = W(P[i].b);
        const NpcBone& bn = NE.npc.bones[i];
        for (int k = 0; k <= 16; k++) {   // along the bone: where the ray passes closest
            float t = k / 16.f;
            Vector3 p = Vector3Lerp(a, b, t);
            float rad = (float)(bn.r0 + (bn.r1 - bn.r0) * t) * S;
            Vector3 to = Vector3Subtract(p, r.position);
            float along = Vector3DotProduct(to, r.direction);
            if (along <= 0) continue;
            float off = Vector3Length(Vector3Subtract(to, Vector3Scale(r.direction, along)));
            if (off < rad && along < bt) { bt = along; best = (int)i; }
        }
    }
    return best;
}
void snapshotIfChanged() {
    std::string now = npcToJson(NE.npc);
    if (now == NE.last) return;
    NE.undo.push_back(NE.last);
    if (NE.undo.size() > 100) NE.undo.erase(NE.undo.begin());
    NE.redo.clear();
    NE.last = now;
    NE.dirty = true;
    std::ofstream(NE.player ? CHARACTER_FILE : npcAutosave()) << now;   // (the character is simply kept: no save as)
}
}  // namespace

void npcCommit() { snapshotIfChanged(); }
void npcFrame() {   // the camera on the whole NPC, whatever its size
    double h = npcHeight(NE.npc), len = 0;
    for (auto& p : npcPose(NE.npc)) len = std::max({len, std::fabs(p.b[2]), std::fabs(p.a[2]), std::fabs(p.b[0])});
    float size = (float)std::max(h, len * 1.6) * S;
    NE.targetY = (float)h * S / 2;
    NE.dist = std::clamp(size * 2.6f, 8.f, 150.f);
}
void npcUndo() {
    if (NE.undo.empty()) return;
    NE.redo.push_back(NE.last);
    NE.last = NE.undo.back(); NE.undo.pop_back();
    npcFromJson(NE.last, NE.npc);
    NE.sel = std::min(NE.sel, (int)NE.npc.bones.size() - 1);
}
void npcRedo() {
    if (NE.redo.empty()) return;
    NE.undo.push_back(NE.last);
    NE.last = NE.redo.back(); NE.redo.pop_back();
    npcFromJson(NE.last, NE.npc);
    NE.sel = std::min(NE.sel, (int)NE.npc.bones.size() - 1);
}

std::vector<std::string> npcFiles() {
    std::vector<std::string> out;
    std::error_code ec;
    for (auto& e : fs::directory_iterator(NPCS_DIR, ec))
        if (e.path().extension() == ".json" && e.path().stem().string()[0] != '_') out.push_back(e.path().stem().string());
    std::sort(out.begin(), out.end());
    return out;
}
std::vector<std::string> npcGunFiles() {
    std::vector<std::string> out;
    std::error_code ec;
    for (auto& e : fs::directory_iterator(GUNS_DIR, ec)) {
        if (e.path().extension() != ".json") continue;
        std::ifstream in(e.path()); std::stringstream ss; ss << in.rdbuf();
        Design d;
        if (designFromJson(ss.str(), d) && d.npcGun.on) out.push_back(e.path().stem().string());
    }
    std::sort(out.begin(), out.end());
    return out;
}
bool npcSave(const std::string& name) {
    std::string n = safeFileName(name.empty() ? NE.npc.name : name);
    if (n.empty()) n = "NPC";
    std::ofstream f(std::string(NPCS_DIR) + "/" + n + ".json");
    if (!f) return false;
    f << npcToJson(NE.npc);
    NE.file = n; NE.dirty = false;
    return true;
}
bool npcOpen(const std::string& file) {
    std::ifstream in(std::string(NPCS_DIR) + "/" + file + ".json");
    std::stringstream ss; ss << in.rdbuf();
    NpcDef n;
    if (!npcFromJson(ss.str(), n)) return false;
    NE.npc = n; NE.sel = 0; NE.file = file; NE.dirty = false; NE.endPicked = false;
    snapshotIfChanged();
    NE.dirty = false;
    npcFrame();
    return true;
}

void enterNpcEditor() {
    A.screen = Screen::NpcEditor;
    A.showPause = A.showSettings = false;
    setupUserFolders();
    static bool loaded = false;
    if (!loaded) {   // what was being edited last time, or a person to start from
        loaded = true;
        std::ifstream in(npcAutosave());
        std::stringstream ss; ss << in.rdbuf();
        if (!in || !npcFromJson(ss.str(), NE.npc)) NE.npc = npcPreset("human");
        NE.last = npcToJson(NE.npc);
    }
    npcFrame();
    setLighting(Lighting{});
    EnableCursor();
}
namespace { NpcEdit npcStash; bool stashed = false; int characterVersion = 0; }
void leaveNpcEditor() {
    if (NE.player) {   // the character is kept; the NPC editor comes back as it was
        std::ofstream(CHARACTER_FILE) << npcToJson(NE.npc);
        characterVersion++;
        if (stashed) { NE = npcStash; stashed = false; } else NE = NpcEdit();
        return;
    }
    std::ofstream(npcAutosave()) << npcToJson(NE.npc);
}
void enterCharacterEditor() {
    enterNpcEditor();   // (loads the NPC editor's own work the first time, so it can be set aside)
    npcStash = NE; stashed = true;
    NE = NpcEdit();
    NE.player = true;
    std::ifstream in(CHARACTER_FILE);
    std::stringstream ss; ss << in.rdbuf();
    if (!in || !npcFromJson(ss.str(), NE.npc)) { CharLook L; L.on = true; NE.npc = characterFromLook(L); NE.npc.name = "My character"; }
    else {   // built again from its choices (newer games build it better); 0.10.23: an older character shaped bone by bone
             // starts from the maker's first choices, keeping its name (the maker is only choices now)
        std::string nm = NE.npc.name;
        CharLook L = NE.npc.look;
        if (!L.on) { L = CharLook(); L.on = true; }
        NE.npc = characterFromLook(L);
        NE.npc.name = nm;
    }
    // a human: any of a human's bones missing (an older or hand-edited file) and it starts again from the human
    for (auto& b : npcPreset("human").bones) {
        bool has = false;
        for (auto& o : NE.npc.bones) if (o.name == b.name) has = true;
        if (!has) { std::string nm = NE.npc.name; NE.npc = npcPreset("human"); NE.npc.name = nm; break; }
    }
    NE.last = npcToJson(NE.npc);
    std::ofstream(CHARACTER_FILE) << NE.last;
    characterVersion++;
    npcFrame();
}
const NpcDef* playerCharacter() {
    static NpcDef ch; static bool have = false; static int seen = -1; static double checked = -10;
    if (NE.player && A.screen == Screen::NpcEditor) return &NE.npc;
    if (seen != characterVersion || GetTime() - checked > 2) {   // (a file dropped in by hand is picked up too)
        seen = characterVersion; checked = GetTime();
        std::ifstream in(CHARACTER_FILE);
        std::stringstream ss; ss << in.rdbuf();
        have = in && npcFromJson(ss.str(), ch);
    }
    return have ? &ch : nullptr;
}

void npcEditorUpdate(float dt, bool modal) {
    (void)dt;
    updateCam();
    if (modal) return;
    ImGuiIO& io = ImGui::GetIO();
    Vector2 m = GetMousePosition();
    bool overUI = io.WantCaptureMouse || m.x > viewW() || m.y < TOOLBAR_H;
    if (IsKeyPressed(KEY_ESCAPE)) { A.showPause = true; return; }
    if (!io.WantCaptureKeyboard) {
        bool ctrl = IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL);
        if (ctrl && IsKeyPressed(KEY_Z)) npcUndo();
        if (ctrl && IsKeyPressed(KEY_Y)) npcRedo();
        if (!NE.player && IsKeyPressed(KEY_DELETE) && NE.sel > 0) { npcRemoveBone(NE.npc, NE.sel); NE.sel = 0; npcCommit(); }
    }
    // the camera: right drag turns round it, the wheel zooms, middle drag raises and lowers
    if (!overUI) {
        if (IsMouseButtonDown(MOUSE_BUTTON_RIGHT)) { Vector2 d = GetMouseDelta(); NE.yaw -= d.x * 0.008f; NE.pitch = std::clamp(NE.pitch + d.y * 0.006f, -1.4f, 1.4f); }
        if (IsMouseButtonDown(MOUSE_BUTTON_MIDDLE)) NE.targetY += GetMouseDelta().y * 0.02f * NE.dist / 30;
        float wh = GetMouseWheelMove();
        if (wh != 0) NE.dist = std::clamp(NE.dist * std::pow(0.88f, wh), 3.f, 200.f);
    }
    if (NE.sel >= (int)NE.npc.bones.size()) NE.sel = 0;
    if (NE.player) return;   // (0.10.23: the character maker is only choices: nothing to pick or turn in the view)
    auto P = npcPose(NE.npc);
    {   // the selected bone's rotation rings, at its joint: drag one to turn the bone about that axis
        static NpcDef snap;
        ToScreen ts = [](Vector3 w) { return toScreenV(w); };
        if (!CFG.editRings && gRings.axis < 0) gRings.ax[0] = gRings.ax[1] = gRings.ax[2] = {0, 0, 0};
        else if (gRings.axis < 0) {
            gRings.c = W(P[NE.sel].a);
            gRings.ax[0] = Vector3Normalize(V(P[NE.sel].x)); gRings.ax[1] = Vector3Normalize(V(P[NE.sel].y)); gRings.ax[2] = Vector3Normalize(V(P[NE.sel].z));
            gRings.label[0] = "Bend "; gRings.label[1] = "Twist "; gRings.label[2] = "Swing ";
            ringsFit(gRings, ts, 55);
        }
        if (gRings.axis >= 0) {
            if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { gRings.axis = -1; npcCommit(); return; }
            double deg = ringsDrag(gRings, m, IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL));
            NE.npc = snap;
            Vector3 a = gRings.ax[gRings.axis];
            double ax[3] = {a.x, a.y, a.z};
            npcRotateBone(NE.npc, NE.sel, ax, deg);
            return;
        }
        gRings.hot = overUI || NE.aiming ? -1 : ringsPick(gRings, ts, m);
        if (gRings.hot >= 0 && IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) { snap = NE.npc; ringsBegin(gRings, gRings.hot, ts, m); return; }
    }
    {   // the picked end's move arrows: drag one and the bone points at its end slid that way (Shift: and stretches)
        ToScreen ts = [](Vector3 w) { return toScreenV(w); };
        if (gNArr.axis >= 0) {
            if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { gNArr.axis = -1; npcCommit(); return; }
            double d = arrowsDrag(gNArr, m, IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL) ? 10 * S : 0);
            Vector3 a = W(P[NE.sel].a), tgt = Vector3Add(gNArrE0, Vector3Scale(gNArr.ax[gNArr.axis], (float)d));
            Vector3 dv = Vector3Subtract(tgt, a);
            if (Vector3Length(dv) < 1e-4f) return;
            double dir[3] = {dv.x, dv.y, dv.z};
            npcAimBone(NE.npc, NE.sel, dir);
            if (IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT)) NE.npc.bones[NE.sel].len = std::max(5.0, (double)Vector3Length(dv) / S);
            return;
        }
        gNArr.hot = -1;
        if (NE.endPicked && !NE.aiming && CFG.editArrows) {
            gNArr.c = W(P[NE.sel].b);
            gNArr.ax[0] = {1, 0, 0}; gNArr.ax[1] = {0, 1, 0}; gNArr.ax[2] = {0, 0, 1};
            arrowsFit(gNArr, ts, 60);
            gNArr.hot = overUI ? -1 : arrowsPick(gNArr, ts, m);
            if (gNArr.hot >= 0 && IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) { gNArrE0 = gNArr.c; arrowsBegin(gNArr, gNArr.hot, ts, m); return; }
        }
    }
    Vector2 endS = toScreenV(W(P[NE.sel].b));
    if (NE.aiming) {   // the bone points at the mouse, in the plane through its end facing you (Shift: and stretches to it)
        if (!IsMouseButtonDown(MOUSE_BUTTON_LEFT)) { NE.aiming = false; npcCommit(); return; }
        Ray r = rayAt(m);
        Vector3 e = W(P[NE.sel].b), n = Vector3Normalize(Vector3Subtract(cam.position, e));
        float den = Vector3DotProduct(r.direction, n);
        if (std::fabs(den) < 1e-5f) return;
        float t = Vector3DotProduct(Vector3Subtract(e, r.position), n) / den;
        Vector3 hit = Vector3Add(r.position, Vector3Scale(r.direction, t));
        Vector3 a = W(P[NE.sel].a);
        Vector3 d = Vector3Subtract(hit, a);
        double dir[3] = {d.x, d.y, d.z};
        npcAimBone(NE.npc, NE.sel, dir);
        if (IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT)) NE.npc.bones[NE.sel].len = std::max(5.0, (double)Vector3Length(d) / S);
        return;
    }
    if (overUI || !IsMouseButtonPressed(MOUSE_BUTTON_LEFT)) return;
    if (Vector2Distance(m, endS) < 10) {   // the selected bone's end: pick it, then press again and drag to aim the bone
        if (!NE.endPicked) { NE.endPicked = true; return; }
        NE.aiming = true;
        return;
    }
    int b = pickBone(rayAt(m));
    if (b >= 0 && b != NE.sel) { NE.sel = b; NE.endPicked = false; }
    else if (b < 0) NE.endPicked = false;
}

// ---------------------------------------------------------------- how a bone looks
// Each bone is a smooth mesh in its own frame (millimetres; y along it from its start, x its right, z its front):
// rings round its length, each ring the cross-section (round, or a rounded square for boxes and wedges) stretched by
// its width and depth, swelled by its bulge, closed by rounded or flat ends. Built once per shape and size and kept.
namespace {
Mesh buildBoneMesh(const NpcBone& b) {
    const bool small = std::max(b.r0, b.r1) * std::max(b.width, b.depth) < 15 && b.len < 80;   // (a finger, an eye: fewer sides will do)
    const int SEG = small ? 16 : 40;
    const double PI_D = 3.14159265358979;
    std::string sh = b.shape;
    bool squarish = sh == "box" || sh == "wedge";
    double ex = squarish ? 6 : 2;   // the cross-section: an ellipse, or a rounded square
    struct Ring { double y, r, dk; };   // where along, its radius, its depth factor (a wedge thins out)
    std::vector<Ring> rings;
    const int BODY = small ? 6 : 20, CAP = small ? 4 : 10;
    double L = b.len;
    if (sh == "ball") {
        double R = (b.r0 + b.r1) / 2;
        for (int j = 0; j <= BODY + 4; j++) {
            double ph = PI_D * j / (BODY + 4);
            rings.push_back({L / 2 - std::cos(ph) * L / 2, std::sin(ph) * R * (1 + b.bulge * std::sin(ph)), 1});
        }
    } else {
        if (sh == "capsule")
            for (int j = 0; j < CAP; j++) { double ph = PI_D / 2 * j / CAP; rings.push_back({-b.r0 * std::cos(ph), b.r0 * std::sin(ph), 1}); }
        for (int j = 0; j <= BODY; j++) {
            double t = (double)j / BODY;
            rings.push_back({L * t, npcBoneRadius(b, t), sh == "wedge" ? std::max(0.03, 1 - t) : 1.0});
        }
        if (sh == "capsule")
            for (int j = 1; j <= CAP; j++) { double ph = PI_D / 2 * j / CAP; rings.push_back({L + b.r1 * std::sin(ph), b.r1 * std::cos(ph), 1}); }
    }
    double perim = 0;   // (texture: one copy across texScale mm, round the widest ring)
    for (auto& r : rings) perim = std::max(perim, 2 * PI_D * r.r * (b.width + b.depth) / 2);
    std::vector<float> P, N, T;
    std::vector<unsigned short> I;
    auto cs = [&](double th, double& cx, double& cz) {
        double c = std::cos(th), s = std::sin(th);
        cx = (c < 0 ? -1 : 1) * std::pow(std::fabs(c), 2 / ex);
        cz = (s < 0 ? -1 : 1) * std::pow(std::fabs(s), 2 / ex);
    };
    for (auto& r : rings)
        for (int q = 0; q <= SEG; q++) {
            double th = 2 * PI_D * q / SEG, cx, cz;
            cs(th, cx, cz);
            P.insert(P.end(), {(float)(cx * r.r * b.width), (float)r.y, (float)(cz * r.r * b.depth * r.dk)});
            N.insert(N.end(), {0, 0, 0});
            T.insert(T.end(), {(float)(perim / b.texScale * q / SEG), (float)(r.y / b.texScale)});
        }
    int W = SEG + 1;
    for (size_t j = 0; j + 1 < rings.size(); j++)
        for (int q = 0; q < SEG; q++) {
            unsigned short a = (unsigned short)(j * W + q), c = (unsigned short)(a + W);
            I.insert(I.end(), {a, c, (unsigned short)(a + 1), (unsigned short)(a + 1), c, (unsigned short)(c + 1)});   // (counter-clockwise from outside)
        }
    // smooth normals: each corner's faces added up (by area), the seam's two copies shared
    auto V = [&](int k) { return Vector3{P[k * 3], P[k * 3 + 1], P[k * 3 + 2]}; };
    for (size_t t = 0; t < I.size(); t += 3) {
        Vector3 n = Vector3CrossProduct(Vector3Subtract(V(I[t + 1]), V(I[t])), Vector3Subtract(V(I[t + 2]), V(I[t])));
        for (int k = 0; k < 3; k++) { N[I[t + k] * 3] += n.x; N[I[t + k] * 3 + 1] += n.y; N[I[t + k] * 3 + 2] += n.z; }
    }
    for (size_t j = 0; j < rings.size(); j++)
        for (int k = 0; k < 3; k++) { float s = N[(j * W) * 3 + k] + N[(j * W + SEG) * 3 + k]; N[(j * W) * 3 + k] = N[(j * W + SEG) * 3 + k] = s; }
    // a pole (a ring shrunk to a point): pointing straight out along the bone
    for (size_t j = 0; j < rings.size(); j++)
        if (rings[j].r < 1e-6)
            for (int q = 0; q <= SEG; q++) { size_t v = (j * W + q) * 3; N[v] = 0; N[v + 1] = j == 0 ? -1.f : 1.f; N[v + 2] = 0; }
    for (size_t v = 0; v < N.size(); v += 3) {
        float l = std::sqrt(N[v] * N[v] + N[v + 1] * N[v + 1] + N[v + 2] * N[v + 2]);
        if (l > 1e-12f) { N[v] /= l; N[v + 1] /= l; N[v + 2] /= l; } else N[v + 1] = 1;
    }
    // flat ends (cylinders, boxes, wedges): a disc at each end, its own corners so it stays sharp
    if (sh == "cylinder" || squarish)
        for (int end = 0; end < 2; end++) {
            const Ring& r = end == 0 ? rings.front() : rings.back();
            if (r.r < 1e-6) continue;
            float ny = end == 0 ? -1.f : 1.f;
            unsigned short c0 = (unsigned short)(P.size() / 3);
            P.insert(P.end(), {0, (float)r.y, 0}); N.insert(N.end(), {0, ny, 0}); T.insert(T.end(), {0, 0});
            for (int q = 0; q <= SEG; q++) {
                double th = 2 * PI_D * q / SEG, cx, cz;
                cs(th, cx, cz);
                float x = (float)(cx * r.r * b.width), z = (float)(cz * r.r * b.depth * r.dk);
                P.insert(P.end(), {x, (float)r.y, z}); N.insert(N.end(), {0, ny, 0});
                T.insert(T.end(), {(float)(x / b.texScale), (float)(z / b.texScale)});
            }
            for (int q = 0; q < SEG; q++) {
                unsigned short a = (unsigned short)(c0 + 1 + q);
                if (end == 0) I.insert(I.end(), {c0, a, (unsigned short)(a + 1)});
                else I.insert(I.end(), {c0, (unsigned short)(a + 1), a});
            }
        }
    Mesh m{};
    m.vertexCount = (int)P.size() / 3;
    m.triangleCount = (int)I.size() / 3;
    m.vertices = (float*)MemAlloc((unsigned)(P.size() * sizeof(float)));
    m.normals = (float*)MemAlloc((unsigned)(N.size() * sizeof(float)));
    m.texcoords = (float*)MemAlloc((unsigned)(T.size() * sizeof(float)));
    m.indices = (unsigned short*)MemAlloc((unsigned)(I.size() * sizeof(unsigned short)));
    std::copy(P.begin(), P.end(), m.vertices);
    std::copy(N.begin(), N.end(), m.normals);
    std::copy(T.begin(), T.end(), m.texcoords);
    std::copy(I.begin(), I.end(), m.indices);
    UploadMesh(&m, false);
    return m;
}
struct CachedMesh { Mesh mesh; double used; };
std::unordered_map<uint64_t, CachedMesh> gBoneMeshes;
// (0.10.39) the piece's shape as a number (it was written out as text for every piece of every person drawn), to the
// same steps as before: lengths and radii to 0.01 mm, the stretches and bulge to 0.001, the picture's size to 0.1
uint64_t boneKey(const NpcBone& b) {
    uint64_t h = 1469598103934665603ull;
    auto mix = [&](const void* p, size_t n) { const unsigned char* c = (const unsigned char*)p; for (size_t i = 0; i < n; i++) { h ^= c[i]; h *= 1099511628211ull; } };
    mix(b.shape.data(), b.shape.size());
    const long long q[7] = {std::llround(b.len * 100), std::llround(b.r0 * 100), std::llround(b.r1 * 100), std::llround(b.width * 1000),
                            std::llround(b.depth * 1000), std::llround(b.bulge * 1000), std::llround(b.texScale * 10)};
    mix(q, sizeof q);
    return h;
}
const Mesh& boneMesh(const NpcBone& b) {
    const uint64_t key = boneKey(b);
    auto it = gBoneMeshes.find(key);
    if (it == gBoneMeshes.end()) {
        if (gBoneMeshes.size() > 400) {   // (sizes tried while editing, long gone: let them go)
            for (auto e = gBoneMeshes.begin(); e != gBoneMeshes.end();)
                if (GetTime() - e->second.used > 3) { UnloadMesh(e->second.mesh); e = gBoneMeshes.erase(e); } else ++e;
        }
        it = gBoneMeshes.emplace(key, CachedMesh{buildBoneMesh(b), 0}).first;
    }
    it->second.used = GetTime();
    return it->second.mesh;
}
}  // namespace

void drawNpcBone(const NpcBone& b, Matrix M, Color c) {
    const Mesh& mesh = boneMesh(b);
    if (!b.texture.empty()) drawMeshTex(mesh, M, c, userTexture(b.texture), c.a / 255.f);
    else drawMesh(mesh, M, c, c.a / 255.f);
}
void drawNpcAt(const NpcDef& n, Vector3 origin, float yawDeg, float k, int highlight, Vector3 fallAxis, float fallAngle) {
    auto P = npcPose(n);
    // the NPC's own frame faces +z; turned so that it faces yawDeg (0 along +x); fallen: turned about its feet
    float th = (90 - yawDeg) * DEG2RAD, c0 = std::cos(th), s0 = std::sin(th);
    auto axis = [&](const double v[3]) { return Vector3{(float)v[0] * c0 + (float)v[2] * s0, (float)v[1], -(float)v[0] * s0 + (float)v[2] * c0}; };
    Matrix fall = fallAngle != 0 && Vector3Length(fallAxis) > 1e-6f ? MatrixRotate(Vector3Normalize(fallAxis), fallAngle) : MatrixIdentity();
    Matrix toWorld = MatrixMultiply(fall, MatrixTranslate(origin.x, origin.y, origin.z));
    auto frame = [&](int i, const double at[3], Vector3 X, Vector3 Y, Vector3 Z) {
        Vector3 a = axis(at);
        Matrix R = {X.x, Y.x, Z.x, 0, X.y, Y.y, Z.y, 0, X.z, Y.z, Z.z, 0, 0, 0, 0, 1};
        (void)i;
        return MatrixMultiply(MatrixMultiply(MatrixMultiply(MatrixScale(k, k, k), R), MatrixTranslate(a.x * k, a.y * k, a.z * k)), toWorld);
    };
    std::vector<Matrix> bodyM(n.look.on ? P.size() : 0);
    struct Clear { int i; Matrix M; Color c; };
    std::vector<Clear> clearOnes;
    for (size_t i = 0; i < P.size(); i++) {
        const NpcBone& b = n.bones[i];
        if (npcBodyBone(n, (int)i)) {   // (part of the one-piece body, drawn below)
            bodyM[i] = frame((int)i, P[i].a, axis(P[i].x), axis(P[i].y), axis(P[i].z));
            continue;
        }
        if (n.look.on) bodyM[i] = frame((int)i, P[i].a, axis(P[i].x), axis(P[i].y), axis(P[i].z));
        Color c = hexColor(b.color);
        if ((int)i == highlight) c = Color{(unsigned char)std::min(255, c.r + 50), (unsigned char)std::min(255, c.g + 40), (unsigned char)std::min(255, c.b + 10), 255};
        Vector3 X = axis(P[i].x), Y = axis(P[i].y), Z = axis(P[i].z);
        Matrix M = frame((int)i, P[i].a, X, Y, Z);
        const Mesh& mesh = boneMesh(b);
        if (c.a < 255) { clearOnes.push_back({(int)i, M, c}); continue; }   // (see-through: clear lenses, after everything behind them)
        if (!b.texture.empty()) drawMeshTex(mesh, M, c, userTexture(b.texture));
        else drawMesh(mesh, M, c);
        // a joint: a bone with flat or square ends, hanging off the end of another, gets a rounded knuckle where they
        // meet, so an elbow or a knee bends without a gap
        if (i > 0 && b.at > 0.97 && std::fabs(b.side) < 1 && b.shape != "capsule" && b.shape != "ball") {
            const NpcBone& pb = n.bones[b.parent];
            double r = std::min(b.r0, npcBoneRadius(pb, 1)) * 0.98;
            Matrix J = MatrixMultiply(MatrixMultiply(MatrixScale((float)(r * std::min(b.width, pb.width)), (float)r, (float)(r * std::min(b.depth, pb.depth))),
                                                     Matrix{X.x, Y.x, Z.x, 0, X.y, Y.y, Z.y, 0, X.z, Y.z, Z.z, 0, 0, 0, 0, 1}),
                                      MatrixTranslate(0, 0, 0));
            Vector3 a = axis(P[i].a);
            J = MatrixMultiply(MatrixMultiply(J, MatrixScale(k, k, k)), MatrixMultiply(MatrixTranslate(a.x * k, a.y * k, a.z * k), toWorld));
            if (!b.texture.empty()) drawMeshTex(G.sphere, J, c, userTexture(b.texture));
            else drawMesh(G.sphere, J, c);
        }
    }
    if (n.look.on) drawCharacterBody(n, bodyM);   // the torso, neck, arms and legs: one skin
    if (!clearOnes.empty()) {
        rlDrawRenderBatchActive(); rlDisableDepthMask(); rlDisableBackfaceCulling();
        for (auto& c : clearOnes) drawMesh(boneMesh(n.bones[c.i]), c.M, c.c, c.c.a / 255.f);
        rlDrawRenderBatchActive(); rlEnableDepthMask(); rlEnableBackfaceCulling();
    }
}

bool npcByName(const gmap::Map& m, const std::string& name, NpcDef& out) {
    for (auto& [nm, text] : m.npcs) if (nm == name && npcFromJson(text, out)) return true;
    std::ifstream in(std::string(NPCS_DIR) + "/" + safeFileName(name) + ".json");
    if (!in) return false;
    std::stringstream ss; ss << in.rdbuf();
    return npcFromJson(ss.str(), out);
}
void embedMapNpcs(gmap::Map& m) {
    std::vector<std::pair<std::string, std::string>> keep, guns;
    auto readFile = [](const std::string& path, std::string& out) { std::ifstream in(path); if (!in) return false; std::stringstream ss; ss << in.rdbuf(); out = ss.str(); return true; };
    for (auto& e : m.ents) {
        if (e.type != "npc_spawn" || e.ref.empty()) continue;
        bool have = false;
        for (auto& k : keep) if (k.first == e.ref) have = true;
        if (have) continue;
        std::string text;
        NpcDef t;
        if (readFile(std::string(NPCS_DIR) + "/" + safeFileName(e.ref) + ".json", text) && npcFromJson(text, t)) keep.push_back({e.ref, text});   // the latest version, if it's here
        else for (auto& [nm, tx] : m.npcs) if (nm == e.ref) { keep.push_back({nm, tx}); npcFromJson(tx, t); break; }   // else the copy it came with
        if (t.attack == "ranged" && !t.gun.empty()) {   // and the gun it carries
            bool got = false;
            for (auto& g : guns) if (g.first == t.gun) got = true;
            if (got) continue;
            std::string gt;
            if (readFile(std::string(GUNS_DIR) + "/" + t.gun + ".json", gt)) guns.push_back({t.gun, gt});
            else for (auto& [nm, tx] : m.npcGuns) if (nm == t.gun) { guns.push_back({nm, tx}); break; }
        }
    }
    m.npcs = keep;
    m.npcGuns = guns;
}
int installMapNpcs(const gmap::Map& m) {
    int n = 0;
    std::error_code ec;
    fs::create_directories(NPCS_DIR, ec);
    for (auto& [nm, text] : m.npcs) {
        std::string path = std::string(NPCS_DIR) + "/" + safeFileName(nm) + ".json";
        if (fs::exists(path, ec)) continue;
        std::ofstream(path) << text;
        n++;
    }
    for (auto& [nm, text] : m.npcGuns) {   // their guns, into user/guns
        std::string path = std::string(GUNS_DIR) + "/" + nm + ".json";
        if (fs::exists(path, ec)) continue;
        std::ofstream(path) << text;
    }
    return n;
}
bool npcGunByName(const gmap::Map& m, const std::string& name, Design& out) {
    for (auto& [nm, text] : m.npcGuns) if (nm == name && designFromJson(text, out)) return true;
    std::ifstream in(std::string(GUNS_DIR) + "/" + name + ".json");
    if (!in) return false;
    std::stringstream ss; ss << in.rdbuf();
    return designFromJson(ss.str(), out);
}

void npcEditorRender() {
    updateCam();
    float vw = viewW(), vh = (float)GetScreenHeight() - TOOLBAR_H;
    DrawRectangleGradientV(0, (int)TOOLBAR_H, (int)vw, (int)vh, Color{44, 50, 60, 255}, Color{22, 25, 30, 255});
    BeginMode3D(cam);
    float sx = (float)GetRenderWidth() / GetScreenWidth(), sy = (float)GetRenderHeight() / GetScreenHeight();
    rlViewport(0, (int)(GetRenderHeight() - (TOOLBAR_H + vh) * sy), (int)(vw * sx), (int)(vh * sy));
    rlMatrixMode(RL_PROJECTION); rlLoadIdentity();
    {
        double top = 0.05 * std::tan(cam.fovy * 0.5 * DEG2RAD), right = top * vw / std::max(1.f, vh);
        rlFrustum(-right, right, -top, top, 0.05, 1000);
    }
    rlMatrixMode(RL_MODELVIEW);
    float vp[3] = {cam.position.x, cam.position.y, cam.position.z};
    SetShaderValue(G.lit, G.locView, vp, SHADER_UNIFORM_VEC3);
    // the floor, a 1 m grid, and a 1.8 m pole for scale
    drawBox({0, -0.05f, 0}, {40, 0.1f, 40}, Color{58, 62, 68, 255});
    for (int k = -10; k <= 10; k++) {
        DrawLine3D({(float)k, 0.01f, -10}, {(float)k, 0.01f, 10}, Color{90, 96, 106, 255});
        DrawLine3D({-10, 0.01f, (float)k}, {10, 0.01f, (float)k}, Color{90, 96, 106, 255});
    }
    drawCyl({-12, 0, 0}, {-12, 18, 0}, 0.08f, Color{200, 120, 60, 255});
    for (int k = 0; k <= 18; k += 5) drawCyl({-12, (float)k, 0}, {-11.4f, (float)k, 0}, 0.05f, Color{200, 120, 60, 255});
    // the bones
    auto P = npcPose(NE.npc);
    drawNpcAt(NE.npc, {0, 0, 0}, 90, S, NE.player ? -1 : NE.sel);
    EndMode3D();
    rlViewport(0, 0, GetRenderWidth(), GetRenderHeight());   // (back to the whole window for the panels)
    if (NE.player) {
        DrawText("Right drag: turn   Wheel: zoom   Middle drag: up and down   Ctrl+Z: undo", 12, GetScreenHeight() - 26, 14, Color{170, 176, 186, 255});
        DrawText("1.8 m", (int)toScreenV({-12, 18.3f, 0}).x - 16, (int)toScreenV({-12, 18.3f, 0}).y - 16, 14, Color{220, 150, 90, 255});
        return;
    }
    // the selected bone: its end's dot (drag it to aim the bone) and its name
    if (NE.sel < (int)P.size()) {
        Vector2 s = toScreenV(W(P[NE.sel].b));
        Vector2 m = GetMousePosition();
        bool hot = Vector2Distance(s, m) < 10 || NE.endPicked || NE.aiming;
        Color y{255, 205, 60, 255};
        DrawCircleV(s, hot ? 7.f : 5.f, Color{20, 24, 32, 230});
        DrawCircleLinesV(s, hot ? 7.f : 5.f, y);
        const char* t = NE.aiming ? "Aiming the bone (Shift: stretch it to the mouse)"
                      : NE.endPicked ? "Picked: press again and drag to point the bone (Shift: stretch)"
                      : "Click the dot to pick it, then drag it to pose the bone";
        if (hot) DrawText(t, (int)s.x + 12, (int)s.y - 6, 14, y);
        Vector2 a = toScreenV(W(P[NE.sel].a));
        DrawText(NE.npc.bones[NE.sel].name.c_str(), (int)a.x + 10, (int)a.y + 6, 14, Color{230, 232, 236, 255});
    }
    if (NE.sel < (int)P.size() && (CFG.editRings || gRings.axis >= 0)) ringsDraw(gRings, [](Vector3 w) { return toScreenV(w); }, cam.position);
    if (NE.sel < (int)P.size() && CFG.editArrows && (gNArr.axis >= 0 || (NE.endPicked && !NE.aiming))) {
        gNArr.c = W(P[NE.sel].b);
        if (gNArr.axis < 0) arrowsFit(gNArr, [](Vector3 w) { return toScreenV(w); }, 60);
        arrowsDraw(gNArr, [](Vector3 w) { return toScreenV(w); }, "mm", 1.0 / S);
    }
    DrawText("Right drag: turn   Wheel: zoom   Middle drag: up and down   Click a bone to select it   Drag a ring to turn it (Ctrl: 15\xc2\xb0 steps)   Ctrl+Z: undo", 12, GetScreenHeight() - 26, 14, Color{170, 176, 186, 255});
    DrawText("1.8 m", (int)toScreenV({-12, 18.3f, 0}).x - 16, (int)toScreenV({-12, 18.3f, 0}).y - 16, 14, Color{220, 150, 90, 255});
}

// ---------------------------------------------------------------- the body (0.10.23)
// The character maker's people are low-poly models made in Blender (core charmodels.inc, tools/make_character_models.py):
// a body, its head, one hand for both sides, hair and clothes, each corner carried by up to four of the character's
// bones (core charmesh: skinned on the CPU each draw). Clothes are painted on (core charpaint: every texel knows where
// on the body it is); jackets and coats stand off the skin a little; aprons, belts, boots, collars and hair are their
// own meshes. The head is painted here (the face's features, from the measured head the eyes and glasses go by).
namespace {
int boneNamed(const NpcDef& n, const std::string& nm) { for (int i = 0; i < (int)n.bones.size(); i++) if (n.bones[i].name == nm) return i; return -1; }
Color mix(Color a, Color b, float t) {
    return Color{(unsigned char)(a.r + (b.r - a.r) * t), (unsigned char)(a.g + (b.g - a.g) * t), (unsigned char)(a.b + (b.b - a.b) * t), 255};
}
double hairline(double ang) {   // how far up the head (t) the hair starts, all the way round: high on the forehead, low at the back
    // (0.10.21, for the measured head: down the temples, over the ears' tops, down behind them to the nape)
    static const double F[] = {0.0, 0.16, 0.42, 0.62, 0.75, 1.0};
    static const double T[] = {0.82, 0.80, 0.62, 0.585, 0.26, 0.22};
    double f = std::min(1.0, std::fabs(ang) / PI);
    for (int i = 0; i + 1 < 6; i++)
        if (f <= F[i + 1]) { double u = (f - F[i]) / (F[i + 1] - F[i]); u = u * u * (3 - 2 * u); return T[i] + (T[i + 1] - T[i]) * u; }
    return T[5];
}
double ssf(double a, double b, double x) { double t = std::clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t); }

// the paint: u round the head (0 and 1 at the back, 0.5 straight ahead), v up it (= t)
Image headPaint(const NpcBone& h, const CharLook& L) {
    const int W = 1024, H = 512;   // (0.9.3: twice as fine: the lips and brows were blurry)
    Image img = GenImageColor(W, H, WHITE);
    Color* px = (Color*)img.data;
    const Color skin = hexColor(L.skin), hair = hexColor(L.hairColor);
    const Color lips = mix(skin, Color{160, 70, 74, 255}, 0.5f), brows = mix(hair, Color{24, 18, 16, 255}, 0.25f);
    const Color lid = mix(skin, Color{50, 34, 30, 255}, 0.55f);
    const Color white = mix(Color{236, 232, 226, 255}, skin, 0.08f);
    const bool fem = L.body == "female";
    const double R = (h.r0 + h.r1) / 2, hw = R * h.width;
    // (0.10.21) the features sit where the measured head has them (npcFace); t up the head, ax across (half-widths)
    const NpcFace& F = npcFace(h);
    const double mm = 1.0 / h.len;   // (one millimetre in t)
    // the eyes' openings: an almond between the measured corners, the upper lid more arched than the lower
    const double eyeXc = (F.eyeIn + F.eyeOut) / 2, eyeHw = (F.eyeOut - F.eyeIn) / 2 + 0.03;
    const double eyeTc = (F.eyeBot + F.eyeTop) / 2 + 0.3 * mm, eyeHh = (F.eyeTop - F.eyeBot) / 2 + 2.2 * mm;
    for (int j = 0; j < H; j++) {
        double t = (j + 0.5) / H;
        for (int i = 0; i < W; i++) {
            double ang = ((i + 0.5) / W - 0.5) * 2 * PI;
            double sx, sz;
            npcHeadPoint(h, t, ang, sx, sz);
            const double ax = sx / std::max(1e-6, hw), fax = std::fabs(ax);
            float r = skin.r, g = skin.g, b = skin.b;
            auto blend = [&](Color c, double a) { a = std::clamp(a, 0.0, 1.0); r += (c.r - r) * a; g += (c.g - g) * a; b += (c.b - b) * a; };
            if (std::cos(ang) > 0.2) {
                // a touch of colour on the cheeks and the nose's tip
                blend(Color{200, 110, 100, 255}, 0.08 * std::exp(-std::pow((t - (F.noseT + F.eyeT) / 2) / 0.06, 2)) * std::exp(-std::pow((fax - F.eyeAx * 1.35) / 0.17, 2)));
                blend(Color{205, 120, 110, 255}, 0.06 * std::exp(-std::pow((t - F.noseT) / 0.03, 2)) * std::exp(-std::pow(fax / 0.12, 2)));
                // the nose's underside catches little light: a touch lighter there, so the nostrils don't read as smudges
                blend(Color{255, 238, 226, 255}, 0.3 * std::exp(-std::pow((t - F.noseT + 0.035) / 0.022, 2)) * std::exp(-std::pow(fax / 0.17, 2)));
                // the lips: the upper a bow, the lower fuller, a darker line where they meet
                const double lw = F.eyeAx * 0.68;   // (a mouth about as wide as the eyes' middles are apart, a little less)
                double lt = (t - F.mouthT) / mm;   // mm above where they meet
                double k = std::min(1.0, fax / lw);
                double upperTop = 7.5 - 1.6 * std::exp(-std::pow(fax / 0.05, 2)) - 4.5 * k * k;
                double lowerBot = -(9.5 - 5.5 * k * k);
                double inLip = (lt >= 0 ? ssf(1.2, 0.0, lt - upperTop) : ssf(1.2, 0.0, lowerBot - lt)) * ssf(0.03, 0.0, fax - lw);
                blend(lips, inLip * (fem ? 1.0 : 0.8));
                blend(Color{70, 32, 30, 255}, 0.65 * ssf(0.9, 0.0, std::fabs(lt)) * ssf(0.03, 0.0, fax - lw * 1.02));
                // the eyes: white between the lids, a dark line along the upper lid's edge (the lashes), fainter under
                {
                    double u = (fax - eyeXc) / eyeHw;
                    if (std::fabs(u) < 1.3) {
                        double w = std::max(0.0, 1 - u * u);
                        double us = std::max(0.0, 1 - std::pow(u + 0.12, 2));   // (the upper lid's highest point a little toward the nose)
                        double top = eyeTc + eyeHh * std::pow(us, 0.7), bot = eyeTc - eyeHh * 0.8 * std::pow(w, 1.1);
                        double soft = 0.5 * mm;
                        double in = ssf(-soft, soft, t - bot) * ssf(soft, -soft, t - top) * ssf(1.0, 0.85, std::fabs(u));
                        blend(white, in);
                        double lash = (fem ? 1.1 : 0.85) * mm * (0.7 + 0.6 * std::max(0.0, u));   // (thicker toward the outer corner)
                        blend(lid, 0.9 * ssf(lash + 0.4 * mm, lash * 0.3, std::fabs(t - top - lash * 0.4)) * ssf(1.12, 0.9, std::fabs(u)));
                        blend(lid, 0.35 * ssf(0.8 * mm, 0.2 * mm, std::fabs(t - bot + 0.2 * mm)) * ssf(1.05, 0.7, std::fabs(u)));
                        blend(Color{120, 80, 70, 255}, 0.12 * std::exp(-std::pow((t - top - 3 * mm) / (2.5 * mm), 2)) * w);   // (the crease above)
                    }
                }
                // eyebrows: from the inner end over the eye, rising to a peak two thirds of the way out, then down
                {
                    const double b0 = F.eyeIn - 0.08, b1 = F.eyeOut + 0.07;
                    double u = (fax - b0) / (b1 - b0);   // (0 inner end .. 1 outer)
                    if (u > -0.1 && u < 1.1) {
                        double uc = std::clamp(u, 0.0, 1.0);
                        double lift = (fem ? 5.5 : 4.0) * std::sin(PI * std::pow(uc, 0.75)) * (1 - 0.35 * uc) - 1.0 * uc;   // mm
                        double mid = F.browT + lift * mm;
                        double half = (fem ? 1.5 : 2.6) * (1.05 - 0.65 * uc) * (0.75 + 0.25 * ssf(0.0, 0.2, uc)) * mm;   // (thicker inside, tapering out)
                        double a = ssf(0.9 * mm, 0.0, std::fabs(t - mid) - half) * ssf(-0.08, 0.1, u) * ssf(1.06, 0.92, u);
                        blend(brows, 0.9 * a);
                    }
                }
            }
            if (L.hair != "none") {
                double hl = hairline(ang);
                if (L.hair == "buzz") blend(mix(hair, skin, 0.3f), 0.85 * ssf(hl - 0.012, hl + 0.012, t));
                else blend(hair, ssf(hl - 0.01, hl + 0.01, t));
            }
            px[j * W + i] = Color{(unsigned char)r, (unsigned char)g, (unsigned char)b, 255};
        }
    }
    return img;
}


Texture2D upload(const charpaint::Picture& pic) {
    Image img{};
    img.data = (void*)pic.rgba.data(); img.width = pic.w; img.height = pic.h; img.mipmaps = 1; img.format = PIXELFORMAT_UNCOMPRESSED_R8G8B8A8;
    Texture2D t = LoadTextureFromImage(img);
    GenTextureMipmaps(&t);
    SetTextureFilter(t, TEXTURE_FILTER_TRILINEAR);
    SetTextureWrap(t, TEXTURE_WRAP_REPEAT);
    return t;
}
// a look's pictures and its body as it stands off the skin, kept while it's in use
struct LookCache {
    Texture2D body{}, head{};
    std::map<std::string, Texture2D> pieces;
    std::map<std::string, charmesh::Mesh> shapes;   // each piece as this look wears it (cut, stood off)
    std::map<std::string, std::vector<unsigned char>> legs;   // the corners the legs carry, per piece ("" the body)
    std::map<std::string, std::vector<std::vector<int>>> nbrs;   // each hanging piece's corners' neighbours
    charmesh::Mesh puffed;
    double used = 0;
};
std::map<std::string, LookCache> gLooks;
// (0.10.39) a person posed once a frame: the corner-shading pass and the picture each skinned every body, its clothes
// and hair again. What was skinned is kept until the frame ends, by who it is and where every bone is.
namespace {
struct Skinned { const charmesh::Mesh* m; std::vector<float> pos, nrm; const Texture2D* tex; };
struct SkinnedFrame { unsigned long long frame = ~0ull; std::unordered_map<unsigned long long, std::vector<Skinned>> people; };
SkinnedFrame gSkinned;
unsigned long long skinKey(const NpcDef& n, const std::vector<Matrix>& M, const Color* tint) {
    unsigned long long h = 1469598103934665603ull;
    auto mix = [&](const void* p, size_t len) { const unsigned char* c = (const unsigned char*)p; for (size_t i = 0; i < len; i++) { h ^= c[i]; h *= 1099511628211ull; } };
    const NpcDef* who = &n;
    mix(&who, sizeof who);
    mix(M.data(), sizeof(Matrix) * n.bones.size());
    if (tint) mix(tint, sizeof *tint);
    return h;
}
}  // namespace

LookCache& lookCache(const NpcDef& n, int hed) {
    const CharLook& L = n.look;
    const std::string body = charmesh::bodyOf(n);
    char hk[160] = "";
    if (hed >= 0) { const NpcBone& h = n.bones[hed]; std::snprintf(hk, sizeof hk, "|%.2f %.2f %.3f %d|%s", h.r0, h.len, h.width, h.face, L.eyes.c_str()); }
    const std::string key = charpaint::paintKey(L) + hk;
    auto it = gLooks.find(key);
    if (it != gLooks.end()) { it->second.used = GetTime(); return it->second; }
    if (gLooks.size() > 40) {   // (the longest unused go)
        auto old = gLooks.begin();
        for (auto i = gLooks.begin(); i != gLooks.end(); ++i) if (i->second.used < old->second.used) old = i;
        UnloadTexture(old->second.body); UnloadTexture(old->second.head);
        for (auto& [k, t] : old->second.pieces) UnloadTexture(t);
        gLooks.erase(old);
        gSkinned.people.clear();   // (what was kept this frame points into the looks)
    }
    LookCache c; c.used = GetTime();
    if (const charmesh::Mesh* bm = charmesh::mesh(body + "_body")) {
        const charpaint::Picture pic = charpaint::paintBody(L, *bm, 1024);
        if (const char* dir = std::getenv("GUNSMITH_PAINTPNG")) {   // (debugging: the body's picture as painted)
            Image im{}; im.data = (void*)pic.rgba.data(); im.width = pic.w; im.height = pic.h; im.mipmaps = 1; im.format = PIXELFORMAT_UNCOMPRESSED_R8G8B8A8;
            ExportImage(im, (std::string(dir) + "/" + body + "_" + L.top + ".png").c_str());
        }
        c.body = upload(pic);
        c.puffed = *bm;
        auto puff = charpaint::puffBody(L, *bm);
        for (int v = 0; v < bm->corners(); v++)
            for (int i = 0; i < 3; i++) c.puffed.pos[(size_t)v * 3 + i] += bm->nrm[(size_t)v * 3 + i] * puff[v];
    }
    if (hed >= 0) {
        Image img = headPaint(n.bones[hed], L);
        c.head = LoadTextureFromImage(img);
        UnloadImage(img);
        GenTextureMipmaps(&c.head);
        SetTextureFilter(c.head, TEXTURE_FILTER_TRILINEAR);
        SetTextureWrap(c.head, TEXTURE_WRAP_REPEAT);
    }
    if (const charmesh::Mesh* bm = charmesh::mesh(body + "_body"))
        for (const std::string& pc : charpaint::piecesOf(L))
            if (const charmesh::Mesh* pm = charmesh::mesh(body + "_" + charpaint::pieceMesh(pc))) {
                const bool cloth = pc.rfind("top_", 0) == 0 || pc == "trousers";   // (big pieces with details: a bigger picture)
                c.pieces[pc] = upload(charpaint::paintPiece(L, pc, *pm, *bm, cloth ? 512 : 256));
                c.shapes[pc] = charpaint::dressPiece(L, pc, *pm, *bm);
            }
    return gLooks[key] = std::move(c);
}
}  // namespace
Matrix matOf(const charmesh::Xf& f) {
    Matrix M{};
    M.m0 = (float)f.r[0]; M.m4 = (float)f.r[1]; M.m8 = (float)f.r[2];
    M.m1 = (float)f.r[3]; M.m5 = (float)f.r[4]; M.m9 = (float)f.r[5];
    M.m2 = (float)f.r[6]; M.m6 = (float)f.r[7]; M.m10 = (float)f.r[8];
    M.m12 = (float)f.t[0]; M.m13 = (float)f.t[1]; M.m14 = (float)f.t[2]; M.m15 = 1;
    return M;
}
namespace {
charmesh::Xf xfOf(const Matrix& M) {
    charmesh::Xf f;
    f.r[0] = M.m0; f.r[1] = M.m4; f.r[2] = M.m8;
    f.r[3] = M.m1; f.r[4] = M.m5; f.r[5] = M.m9;
    f.r[6] = M.m2; f.r[7] = M.m6; f.r[8] = M.m10;
    f.t[0] = M.m12; f.t[1] = M.m13; f.t[2] = M.m14;
    return f;
}
// a skinned mesh (positions and normals in the world, the mesh's own texture coordinates and triangles) drawn once
void drawSkinned(const charmesh::Mesh& m, std::vector<float>& pos, std::vector<float>& nrm, Color c, const Texture2D* tex) {
    Mesh mm{};
    mm.vertexCount = m.corners(); mm.triangleCount = (int)m.idx.size() / 3;
    mm.vertices = pos.data(); mm.normals = nrm.data();
    // (0.10.39) the mesh's own texture coordinates and triangles, not copies: the upload only reads them
    mm.texcoords = const_cast<float*>(m.uv.data());
    mm.indices = const_cast<unsigned short*>(m.idx.data());
    UploadMesh(&mm, false);
    if (tex && tex->id) drawMeshTex(mm, MatrixIdentity(), c, *tex);
    else drawMesh(mm, MatrixIdentity(), c);
    rlUnloadVertexArray(mm.vaoId);   // (the arrays are ours: free only what the upload made)
    for (int b = 0; b < 9; b++) if (mm.vboId[b]) rlUnloadVertexBuffer(mm.vboId[b]);
    RL_FREE(mm.vboId);
}
}  // namespace

bool npcBodyBone(const NpcDef& n, int i) { return n.look.on && i >= 0 && i < (int)n.bones.size() && n.bones[i].body; }

void drawCharacterHand(const NpcDef& n, int side, const charmesh::Xf& handToWorld, const DigitPose* digits, HV armDir, const Color* tint) {
    const CharLook& L = n.look;
    (void)side;
    drawHandModel(handToWorld, digits, armDir, tint ? *tint : L.gloves ? hexColor(L.glovesColor) : hexColor(L.skin));
}
void drawHandModel(const charmesh::Xf& handToWorld, const DigitPose* digits, HV armDir, Color c) {
    const charmesh::Mesh* hm = charmesh::mesh("hand");
    if (!hm) return;
    DigitPose dg[DIGIT_COUNT];
    if (digits) for (int d = 0; d < DIGIT_COUNT; d++) dg[d] = digits[d];
    else charmesh::relaxedDigits(dg);
    auto bones = charmesh::handBonesXf(*hm, dg, armDir);
    for (auto& b : bones) b = charmesh::mul(handToWorld, b);
    std::vector<float> pos, nrm;
    charmesh::skin(*hm, bones, pos, nrm);
    rlDisableBackfaceCulling();
    drawSkinned(*hm, pos, nrm, c, nullptr);
    rlEnableBackfaceCulling();
}


void drawCharacterBody(const NpcDef& n, const std::vector<Matrix>& M, const Color* tint, bool hands) {
    if (!n.look.on || M.size() < n.bones.size()) return;
    const std::string body = charmesh::bodyOf(n);
    const charmesh::Mesh* bm = charmesh::mesh(body + "_body");
    if (!bm) return;
    const int hed = boneNamed(n, "Head");
    LookCache& lc = lookCache(n, hed);
    if (gSkinned.frame != perf::frameNo()) { gSkinned.frame = perf::frameNo(); gSkinned.people.clear(); }
    const unsigned long long key = skinKey(n, M, tint);
    const Color W = tint ? *tint : WHITE;
    auto again = gSkinned.people.find(key);
    if (again != gSkinned.people.end()) {   // (posed already this frame: drawn as it was)
        rlDisableBackfaceCulling();
        for (auto& s : again->second) drawSkinned(*s.m, s.pos, s.nrm, W, s.tex);
        rlEnableBackfaceCulling();
    } else {
    std::vector<Skinned>& kept = gSkinned.people[key];
    auto drawKept = [&](const charmesh::Mesh& m, std::vector<float>& pos, std::vector<float>& nrm, const Texture2D* tex) {
        drawSkinned(m, pos, nrm, W, tex);
        kept.push_back({&m, pos, nrm, tex});
    };
    std::vector<charmesh::Xf> frames(n.bones.size());
    for (size_t i = 0; i < n.bones.size(); i++) frames[i] = xfOf(M[i]);
    std::vector<float> pos, nrm;
    rlDisableBackfaceCulling();   // (a mirrored frame turns the winding round: the shader lights either side)
    std::vector<float> legPts;   // (the legs as drawn: an apron is kept in front of them)
    auto keepLegs = [&](const std::string& key, const charmesh::Mesh& m) {
        auto it = lc.legs.find(key);
        if (it == lc.legs.end() || it->second.size() != (size_t)m.corners()) it = lc.legs.insert_or_assign(key, charmesh::legCorners(m)).first;
        const auto& mask = it->second;
        for (size_t v = 0; v < mask.size() && v * 3 + 2 < pos.size(); v++)
            if (mask[v]) legPts.insert(legPts.end(), pos.begin() + v * 3, pos.begin() + v * 3 + 3);
    };
    {
        const charmesh::Mesh& src = lc.puffed.corners() ? lc.puffed : *bm;
        charmesh::skin(src, charmesh::bodyBones(n, src, frames), pos, nrm);
        keepLegs("", src);
        drawKept(src, pos, nrm, &lc.body);
    }
    if (const charmesh::Mesh* hm = charmesh::mesh(body + "_head")) {
        charmesh::skin(*hm, charmesh::bodyBones(n, *hm, frames), pos, nrm);
        drawKept(*hm, pos, nrm, &lc.head);
    }
    for (int pass = 0; pass < 2; pass++)   // (aprons last: they're kept in front of the legs drawn before them)
    for (auto& [pc, tex] : lc.pieces) {
        if ((pc.rfind("apron_", 0) == 0) != (pass == 1)) continue;
        auto sh = lc.shapes.find(pc);
        if (sh == lc.shapes.end() || !sh->second.corners()) continue;
        const charmesh::Mesh& pm = sh->second;
        const auto bx = charmesh::bodyBones(n, pm, frames);
        charmesh::skin(pm, bx, pos, nrm);
        if (pc.rfind("apron_", 0) == 0) {   // (it hangs from the hips: kept in front of a leg stepping forward)
            auto nb = lc.nbrs.find(pc);
            if (nb == lc.nbrs.end() || nb->second.size() != (size_t)pm.corners()) nb = lc.nbrs.insert_or_assign(pc, charmesh::neighbours(pm)).first;
            if (const charmesh::Skeleton* sk = charmesh::skeleton(body)) charmesh::clearLegs(pm, *sk, bx, pos, legPts, nb->second);
        } else if (pc == "trousers" || pc == "boots" || pc == "wellies" || pc == "shoes")
            keepLegs(pc, pm);
        drawKept(pm, pos, nrm, &tex);
    }
    rlEnableBackfaceCulling();
    }
    if (hands) {
        std::vector<charmesh::Xf> frames(n.bones.size());
        for (size_t i = 0; i < n.bones.size(); i++) frames[i] = xfOf(M[i]);
        for (int side : {-1, 1}) {
            const int hb = boneNamed(n, side > 0 ? "Hand (right)" : "Hand (left)");
            if (hb < 0) continue;
            drawCharacterHand(n, side, charmesh::handXf(n, side, frames[hb]), nullptr, HV{-1, 0, 0}, tint);
        }
    }
}
