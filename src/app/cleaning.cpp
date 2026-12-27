// PolyGun - cleaning a customer's gun yourself (see cleaning.hpp).
#include "app/cleaning.hpp"
#include "app/app.hpp"
#include "app/careermode.hpp"
#include "app/mapedit.hpp"
#include "app/gfx.hpp"
#include "app/fonts.hpp"
#include "app/settings.hpp"
#include "app/perf.hpp"
#include "raymath.h"
#include "rlgl.h"
#include "map.hpp"
#include "career.hpp"
#include "../core/cleaning.hpp"   // (the rules: core/cleaning.hpp, not this folder's)

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <string>
#include <vector>

namespace {

struct Mote { Vector3 p, v; float life; };
struct Clean {
    bool on = false;
    int ent = -1, job = -1;
    std::string step, station, who, gun;
    clean::Work w;
    Vector3 base{};
    Matrix R = MatrixIdentity(), Ri = MatrixIdentity();
    Camera3D cam{};
    float top = 0.913f;          // the mat's (or grate's) top, local y
    double cx = 0, cy = 0;       // the shown parts' middle (mm)
    float lift = 0.02f;          // the gun's middle plane above it (m)
    std::vector<Mesh> mesh;
    std::vector<Texture2D> tex;
    std::vector<Image> img;
    bool held = false;
    double score = 0;
    float botFor = 0, botErr = 0, botT = 0; bool botToEnd = false;
    std::vector<Mote> motes;
    unsigned seed = 1;
};
Clean C;

float frand() { C.seed = C.seed * 1664525u + 1013904223u; return (C.seed >> 8) / 16777216.0f; }
Vector3 L(float x, float y, float z) { return Vector3Add(C.base, Vector3Transform({x, y, z}, C.R)); }
Matrix rotL(Matrix local) { return MatrixMultiply(local, C.R); }
float workY() { return C.top + C.lift + 0.008f; }   // (the level the tools work on: the parts' faces, about)
// gun mm <-> the station's local metres: the gun lies on its side, its muzzle to your right, its top away from you
Vector3 gunL(V2 mm, float y) { return L((float)((mm.y - C.cy) * 0.001), y, (float)(-(mm.x - C.cx) * 0.001)); }
bool mouseGun(V2& out) {
    Ray r = GetMouseRay(GetMousePosition(), C.cam);
    Vector3 o = Vector3Transform(Vector3Subtract(r.position, C.base), C.Ri), d = Vector3Transform(r.direction, C.Ri);
    if (std::fabs(d.y) < 1e-5f) return false;
    float t = (workY() - o.y) / d.y;
    if (t <= 0) return false;
    float x = o.x + d.x * t, z = o.z + d.z * t;
    out = {C.cx - z * 1000.0, C.cy + x * 1000.0};
    return true;
}

// ---------------------------------------------------------------- how a cell looks
Color mix(Color a, Color b, float u) {
    u = std::clamp(u, 0.0f, 1.0f);
    return Color{(unsigned char)(a.r + (b.r - a.r) * u), (unsigned char)(a.g + (b.g - a.g) * u), (unsigned char)(a.b + (b.b - a.b) * u), 255};
}
Color scaled(Color a, float k) {
    auto c = [&](unsigned char v) { return (unsigned char)std::clamp((int)std::lround(v * k), 0, 255); };
    return Color{c(a.r), c(a.g), c(a.b), 255};
}
Color cellColor(int p, int k, int i, int j) {
    const clean::Grid& G = C.w.g[p];
    const bool wood = C.w.parts[p].wood;
    float n = G.noise[k];
    double x = G.x0 + (i + 0.5) * G.cell, y = G.y0 + (j + 0.5) * G.cell;
    Color c;
    if (wood) {
        Color raw{204, 160, 108, 255}, oiled{128, 72, 36, 255}, old{88, 46, 22, 255};
        float coat = G.coat[k];
        if (C.w.step == "sand") coat *= std::min(1.0f, G.fin[k] * 3);   // (the old oil comes off with the old finish)
        c = mix(raw, oiled, std::min(1.0f, coat));
        if (coat > 1.3f) c = mix(c, Color{70, 38, 20, 255}, std::min(1.0f, (coat - 1.3f) * 1.6f) * (0.5f + n));
        c = mix(c, old, std::min(1.0f, G.fin[k] * 1.25f));
        if (G.fin[k] > 0.95f) c = mix(c, Color{178, 138, 96, 255}, 0.5f);   // (dings and scratches through the old finish)
        float grain = 0.86f + 0.14f * std::sin((float)y * 0.9f + n * 9.0f + std::sin((float)x * 0.02f) * 2);
        c = scaled(c, grain);
        if (G.over[k] > 0.3f) c = mix(c, Color{228, 200, 156, 255}, std::min(1.0f, (G.over[k] - 0.3f) * 2.2f));
        if (G.cross[k] > 0.05f) c = mix(c, Color{222, 190, 146, 255}, G.cross[k] * (0.35f + 0.35f * std::sin((float)x * 1.4f + n * 3)));
    } else {
        Color bare{168, 172, 178, 255}, blued{38, 44, 58, 255};
        float coat = G.coat[k];
        c = scaled(bare, 0.88f + 0.22f * n);
        c = mix(c, blued, std::min(1.0f, coat));
        if (coat > 1.3f) c = mix(c, Color{22, 22, 26, 255}, std::min(1.0f, (coat - 1.3f) * 1.4f) * (0.3f + n));
        if (G.pit[k] > 0.05f) c = scaled(mix(c, Color{120, 116, 110, 255}, G.pit[k]), 1 - 0.35f * G.pit[k] * (n > 0.5f ? 1.0f : 0.4f));
        if (G.rust[k] > 0.01f) c = mix(c, scaled(Color{158, 78, 32, 255}, 0.7f + 0.55f * n), std::pow(G.rust[k], 0.7f));
    }
    if (G.grime[k] > 0.01f) c = mix(c, scaled(Color{122, 106, 80, 255}, 0.75f + 0.4f * n), G.grime[k] * 0.78f);   // (dusty brown: shows on blued steel)
    return c;
}
void paint(int p) {
    const clean::Grid& G = C.w.g[p];
    Color* px = (Color*)C.img[p].data;
    const bool wood = C.w.parts[p].wood;
    Color edge = wood ? Color{110, 66, 34, 255} : Color{58, 62, 70, 255};
    for (int j = 0; j < G.h; j++) for (int i = 0; i < G.w; i++) {
        int k = G.at(i, j);
        px[k] = G.in[k] ? cellColor(p, k, i, j) : edge;
    }
    // cells off the part take a neighbour's colour, so the edges don't bleed a stripe when the picture's smoothed
    for (int j = 0; j < G.h; j++) for (int i = 0; i < G.w; i++) {
        int k = G.at(i, j);
        if (G.in[k]) continue;
        for (int d = 0; d < 4; d++) {
            int ii = i + (d == 0) - (d == 1), jj = j + (d == 2) - (d == 3);
            if (ii < 0 || jj < 0 || ii >= G.w || jj >= G.h) continue;
            int kk = G.at(ii, jj);
            if (G.in[kk]) { px[k] = cellColor(p, kk, ii, jj); break; }
        }
    }
    UpdateTexture(C.tex[p], px);
}

void freeGfx() {
    for (auto& m : C.mesh) UnloadMesh(m);
    for (auto& t : C.tex) UnloadTexture(t);
    for (auto& im : C.img) UnloadImage(im);
    C.mesh.clear(); C.tex.clear(); C.img.clear();
}
void buildGfx() {
    freeGfx();
    int n = (int)C.w.parts.size();
    C.mesh.resize(n); C.tex.resize(n); C.img.resize(n);
    for (int p = 0; p < n; p++) {
        const clean::Part& pt = C.w.parts[p];
        const clean::Grid& G = C.w.g[p];
        Mesh m = extrude(pt.pts, (float)(pt.thick * U), pt.wood ? 4.0f : 1.5f);
        double gw = std::max(1e-6, G.w * G.cell), gh = std::max(1e-6, G.h * G.cell);
        for (int v = 0; v < m.vertexCount; v++) {
            double dx = m.vertices[v * 3] / U, dy = -m.vertices[v * 3 + 1] / U;
            m.texcoords[v * 2] = (float)((dx - G.x0) / gw);
            m.texcoords[v * 2 + 1] = (float)((dy - G.y0) / gh);
        }
        UpdateMeshBuffer(m, 1, m.texcoords, m.vertexCount * 2 * sizeof(float), 0);
        C.mesh[p] = m;
        C.img[p] = GenImageColor(G.w, G.h, WHITE);
        ImageFormat(&C.img[p], PIXELFORMAT_UNCOMPRESSED_R8G8B8A8);
        C.tex[p] = LoadTextureFromImage(C.img[p]);
        SetTextureFilter(C.tex[p], TEXTURE_FILTER_BILINEAR);
        paint(p);
    }
}

void finish(bool keep) {
    C.on = false;
    freeGfx();
    C.motes.clear();
    if (!keep) { toast("Stopped. Nothing's changed: come back to it any time."); return; }
    double s = clean::score(C.w);
    std::string msg = career::doCleanStep(CAREER, C.job, C.step, s);
    careerSave();
    if (msg.empty()) msg = "Done.";
    toast(msg);
    if (std::getenv("GUNSMITH_CLEANGAME")) std::printf("cleaning %s on a %s: score %.3f, progress %.3f, %.1f s: %s\n", C.step.c_str(), C.gun.c_str(), s, clean::progress(C.w), C.w.t, msg.c_str());
}

}  // namespace

bool cleanStation(const std::string& type) { return type == "station_clean" || type == "station_blast"; }
bool cleanActive() { return C.on; }

bool cleanWants(const gmap::Entity& e, std::string* prompt) {
    if (!cleanStation(e.type)) return false;
    std::string st;
    int j = career::jobNeeding(CAREER, e.type, &st);
    if (j < 0) return false;
    if (prompt) *prompt = std::string("F  ") + clean::stepVerb(st) + " on " + CAREER.jobs[j].who + "'s " + CAREER.jobs[j].what;
    return true;
}

bool cleanStart(int ei) {
    if (ei < 0 || ei >= (int)ME.map.ents.size()) return false;
    const gmap::Entity& e = ME.map.ents[ei];
    if (!cleanStation(e.type)) return false;
    std::string st;
    int j = career::jobNeeding(CAREER, e.type, &st);
    if (j < 0) {
        toast(e.type == "station_blast" ? "No customer's gun needs the rust blasted off right now." : "No customer's gun is waiting to be cleaned here right now.");
        return false;
    }
    float botFor = C.botFor, botErr = C.botErr; bool botToEnd = C.botToEnd;
    freeGfx();
    C = Clean{};
    C.botFor = botFor; C.botErr = botErr; C.botToEnd = botToEnd;
    const career::Job& jb = CAREER.jobs[j];
    clean::Condition c;
    c.grime = jb.grime; c.rust = jb.rust; c.worn = jb.worn;
    auto did = [&](const char* s) { return std::find(jb.did.begin(), jb.did.end(), s) != jb.did.end(); };
    c.sanded = did("sand"); c.blasted = did("blast"); c.refinished = did("refinish");
    c.seed = (unsigned)jb.id * 2654435761u + 17u;
    C.on = true; C.ent = ei; C.job = j; C.step = st; C.station = e.type; C.who = jb.who; C.gun = jb.what;
    C.w = clean::start(st, jb.what, c);
    C.seed = c.seed | 1;
    C.base = {(float)e.pos.x, (float)e.pos.y, (float)e.pos.z};
    C.R = MatrixRotateY(-(float)e.yaw * DEG2RAD);
    C.Ri = MatrixTranspose(C.R);
    C.top = e.type == "station_blast" ? 0.925f : 0.913f;
    C.cx = (C.w.lo.x + C.w.hi.x) / 2; C.cy = (C.w.lo.y + C.w.hi.y) / 2;
    double thickest = 0;
    for (size_t p = 0; p < C.w.parts.size(); p++) if (C.w.shown[p]) thickest = std::max(thickest, C.w.parts[p].thick);
    C.lift = (float)(thickest * 0.0005 + 0.001);
    buildGfx();
    EnableCursor();
    return true;
}

bool cleanCamera(Camera3D& cam) {
    if (!C.on) return false;
    double halfLen = std::max(0.12, (C.w.hi.x - C.w.lo.x) * 0.0005 + 0.05), halfH = std::max(0.08, (C.w.hi.y - C.w.lo.y) * 0.0005 + 0.04);
    float aspect = (float)GetScreenWidth() / std::max(1, GetScreenHeight());
    float vf = 50 * DEG2RAD, tv = std::tan(vf / 2), th = tv * aspect;
    float d = (float)std::max(halfLen / th, halfH / tv * 1.35) + 0.02f;
    Vector3 to = L(0.02f, workY(), 0);
    Vector3 dir = Vector3Normalize(Vector3Transform({0.42f, 1.0f, 0}, C.R));
    if (C.station == "station_blast") d = std::min(d, 0.52f / dir.y);   // (inside the cabinet, under its top)
    cam = Camera3D{};
    cam.position = Vector3Add(to, Vector3Scale(dir, d)); cam.target = to; cam.up = {0, 1, 0}; cam.fovy = 50; cam.projection = CAMERA_PERSPECTIVE;
    C.cam = cam;
    return true;
}

bool cleanUpdate(float dtIn) {
    if (!C.on) return false;
    if (IsKeyPressed(KEY_ESCAPE)) { finish(false); return true; }
    bool accept = IsKeyPressed(KEY_ENTER) || IsKeyPressed(KEY_KP_ENTER);
    bool held = IsMouseButtonDown(MOUSE_BUTTON_LEFT) || IsKeyDown(KEY_SPACE);
    bool foldNow = IsMouseButtonPressed(MOUSE_BUTTON_RIGHT) || IsKeyPressed(KEY_Q);
    float dt = std::min(dtIn, 0.1f);
    V2 want = C.w.at;
    mouseGun(want);
    int reps = 1;
    if (C.botToEnd) { dt = 1 / 60.0f; reps = 15; }   // (measuring: a quarter of a second a frame, in small steps)
    for (int rep = 0; rep < reps; rep++) {
        bool h = held, fn = foldNow && rep == 0;
        if (C.botFor > 0 || C.botToEnd) {
            bool bf = false;
            clean::botAt(C.w, C.botT, C.botErr, want, h, bf);
            fn = fn || bf;
            C.botT += dt;
            C.botFor -= dt;
            if (!C.botToEnd && C.botFor <= 0) { C.botFor = 0; h = false; }
            if (C.botToEnd && C.botT > clean::botTime(C.w) + 0.3f) accept = true;
        }
        if (fn && C.w.step == "wipe") { if (!clean::fold(C.w) && C.w.faces <= 0) toast("No clean side left on the cloth."); }
        C.held = h;
        clean::tick(C.w, dt, want, h);
        if (accept) break;
    }
    held = C.held;
    for (size_t p = 0; p < C.w.dirty.size(); p++) if (C.w.dirty[p]) { paint((int)p); C.w.dirty[p] = 0; }
    // blasting: grit and rust dust bouncing off the work
    if (C.w.step == "blast" && held && C.w.foldT <= 0) {
        Vector3 at = gunL(C.w.at, workY());
        for (int k = 0; k < 4; k++) {
            float a = frand() * 6.2832f, s = 0.08f + frand() * 0.3f;
            C.motes.push_back({at, Vector3Transform({std::cos(a) * s, 0.15f + frand() * 0.45f, std::sin(a) * s}, C.R), 0.2f + frand() * 0.3f});
        }
    }
    for (auto& m : C.motes) { m.v.y -= 6 * dt; m.v = Vector3Scale(m.v, 1 - 1.5f * dt); m.p = Vector3Add(m.p, Vector3Scale(m.v, dt)); m.life -= dt; }
    C.motes.erase(std::remove_if(C.motes.begin(), C.motes.end(), [](const Mote& m) { return m.life <= 0; }), C.motes.end());
    if (C.motes.size() > 400) C.motes.erase(C.motes.begin(), C.motes.begin() + (C.motes.size() - 400));
    C.score = clean::score(C.w);
    if (accept) { finish(true); return true; }
    if (C.w.step == "wipe" && clean::progress(C.w) > 0.995 && !held) { finish(true); return true; }
    if (C.w.t >= C.w.limit) { finish(true); return true; }
    return true;
}

void cleanDraw3D() {
    if (!C.on) return;
    Matrix Mloc = {0, -0.01f, 0, (float)(-C.cy * 0.001), 0, 0, 0.01f, C.top + C.lift, -0.01f, 0, 0, (float)(C.cx * 0.001), 0, 0, 0, 1};
    Matrix W = MatrixMultiply(Mloc, MatrixMultiply(C.R, MatrixTranslate(C.base.x, C.base.y, C.base.z)));
    for (size_t p = 0; p < C.w.parts.size(); p++) {
        if (!C.w.shown[p] || p >= C.mesh.size()) continue;
        const bool wood = C.w.parts[p].wood;
        if (wood) setSurface(0, 0.55f); else setSurface(0.75f, 0.42f);
        drawMeshTex(C.mesh[p], W, WHITE, C.tex[p]);
    }
    setSpecular(0.3f);
    // the parts set aside (the stock off for the cabinet, the metal while the wood's sanded): faded at the far side
    // (not drawn: the bench stays clear)
    // the tool
    double R = clean::toolRadius(C.w) * 0.001;
    float y = workY() + 0.004f;
    Vector3 at = gunL(C.w.at, y);
    Matrix yawR = rotL(MatrixIdentity());
    if (C.w.step == "wipe") {
        float dirt = (float)C.w.cloth, fold = C.w.foldT > 0 ? 1 - C.w.foldT / 0.6f : 1;
        Color cloth = mix(Color{236, 232, 222, 255}, Color{70, 62, 52, 255}, dirt);
        float s = (float)R * 2.1f * (0.6f + 0.4f * fold);
        drawBox(Vector3Add(at, {0, C.held ? 0.003f : 0.012f, 0}), {s, 0.006f, s * 0.9f}, cloth, rotL(MatrixRotateY(0.4f + 0.15f * std::sin((float)C.w.t * 3))));
        drawBox(Vector3Add(at, {0, C.held ? 0.008f : 0.017f, 0}), {s * 0.55f, 0.008f, s * 0.5f}, mix(cloth, Color{255, 255, 255, 255}, 0.15f), rotL(MatrixRotateY(0.1f)));
    } else if (C.w.step == "sand") {
        float lift = C.held ? 0.0f : 0.012f;
        drawBox(Vector3Add(at, {0, 0.004f + lift, 0}), {(float)R * 0.9f, 0.004f, (float)R * 2}, Color{120, 118, 110, 255}, yawR);    // the paper
        drawBox(Vector3Add(at, {0, 0.019f + lift, 0}), {(float)R * 0.9f, 0.026f, (float)R * 2}, Color{176, 132, 80, 255}, yawR);     // the block
        drawBox(Vector3Add(at, {0, 0.036f + lift, 0}), {(float)R * 0.5f, 0.01f, (float)R * 1.6f}, Color{40, 44, 52, 255}, yawR);     // its rubber top
    } else if (C.w.step == "blast") {
        Vector3 tip = Vector3Add(at, Vector3Transform({0.03f, 0.07f, 0}, C.R)), back = Vector3Add(at, Vector3Transform({0.11f, 0.17f, 0}, C.R));
        drawCyl(back, tip, 0.012f, Color{70, 74, 82, 255});
        drawCyl(tip, Vector3Add(tip, Vector3Scale(Vector3Normalize(Vector3Subtract(tip, back)), 0.018f)), 0.006f, Color{30, 32, 36, 255});
        drawCyl(back, Vector3Add(back, Vector3Transform({0.06f, 0.2f, 0}, C.R)), 0.009f, Color{24, 24, 26, 255});   // the hose
        if (C.held) {
            rlDrawRenderBatchActive();
            rlDisableDepthMask();
            drawCyl(tip, at, (float)R * 0.5f, Color{220, 214, 200, 255}, 0.16f);
            for (auto& m : C.motes) drawSphereLit(m.p, 0.0012f, Color{150, 120, 96, 255}, std::min(1.0f, m.life * 3));
            rlDrawRenderBatchActive();
            rlEnableDepthMask();
        }
    } else {   // refinish: a dauber, its tip wet with bluing (or oil on wood)
        Vector3 tip = Vector3Add(at, {0, C.held ? 0.004f : 0.016f, 0});
        drawSphereLit(tip, (float)R * 0.45f, Color{30, 34, 44, 255});
        drawCyl(tip, Vector3Add(tip, Vector3Transform({0.07f, 0.12f, 0}, C.R)), 0.006f, Color{196, 168, 120, 255});
    }
}

void cleanHud() {
    if (!C.on) return;
    float s = CFG.uiScale, Wd = (float)GetScreenWidth(), H = (float)GetScreenHeight();
    auto box = [&](float x, float y, float w, float h) { DrawRectangleRounded({x, y, w, h}, 0.25f, 6, Color{20, 23, 28, 200}); };
    const Color txt{235, 238, 242, 245}, dim{190, 196, 206, 220}, acc{238, 122, 32, 255}, good{110, 200, 120, 255}, bad{220, 90, 80, 255};
    std::string title = std::string(clean::stepName(C.step)) + ": " + C.who + "'s " + C.gun;
    const char* how = "";
    if (C.step == "wipe") how = "Hold the left button and rub: the cloth lifts the grime as it moves. Right button (or Q) folds it to a clean side: a dirty cloth smears.";
    else if (C.step == "sand") how = "Hold the left button and sand along the grain (left and right). Across it scratches; keep going once the old finish is off and you sand a dip.";
    else if (C.step == "blast") how = "Hold the left button to blast. Take off the rust and the old bluing, and move on: blasting bare steel pits it.";
    else how = "Hold the left button to lay on bluing (oil on the wood). One even coat: thin spots look patchy, too much goes blotchy.";
    float bw = std::min(Wd - 40 * s, 820 * s);
    const float ty = 50 * s;   // (under the shop's own top bar)
    box(Wd / 2 - bw / 2, ty, bw, 62 * s);
    float tw = viewTextWidth(title.c_str(), 17);
    viewText(title.c_str(), Wd / 2 - tw / 2, ty + 8 * s, 17, txt);
    float hw = viewTextWidth(how, 12.5f);
    if (hw > bw - 20 * s) viewText(how, Wd / 2 - bw / 2 + 10 * s, ty + 36 * s, 11, dim);
    else viewText(how, Wd / 2 - hw / 2, ty + 36 * s, 12.5f, dim);
    const char* q = C.score >= 0.85 ? "Like new" : C.score >= 0.6 ? "Good" : C.score >= 0.35 ? "Patchy" : "Poor";
    Color qc = C.score >= 0.6 ? good : C.score >= 0.35 ? acc : bad;
    box(Wd - 240 * s, 126 * s, 220 * s, 66 * s);
    viewText(TextFormat("How it looks  %s  %d%%", q, (int)std::lround(C.score * 100)), Wd - 228 * s, 136 * s, 14, qc);
    viewText(TextFormat("Time  %d s", std::max(0, (int)std::ceil(C.w.limit - C.w.t))), Wd - 228 * s, 162 * s, 14, txt);
    float gw = std::min(Wd - 60 * s, 620 * s), gx = Wd / 2 - gw / 2, gy = H - 150 * s;
    box(gx, gy, gw, 64 * s);
    float pr = (float)clean::progress(C.w);
    const char* what = C.step == "wipe" ? "Grime lifted" : C.step == "sand" ? "Old finish off" : C.step == "blast" ? "Rust and old bluing off" : "Covered";
    std::string line = TextFormat("%s  %d%%", what, (int)(pr * 100));
    if (C.step == "wipe") line += TextFormat("      cloth: %s, %d clean side%s left", C.w.cloth < 0.3 ? "clean" : C.w.cloth < 0.55 ? "getting dirty" : "dirty, it's smearing", C.w.faces, C.w.faces == 1 ? "" : "s");
    viewText(line.c_str(), gx + 14 * s, gy + 10 * s, 13, C.step == "wipe" && C.w.cloth >= 0.55 ? bad : txt);
    DrawRectangle((int)(gx + 14 * s), (int)(gy + 38 * s), (int)((gw - 28 * s) * pr), (int)(12 * s), acc);
    DrawRectangleLines((int)(gx + 14 * s), (int)(gy + 38 * s), (int)(gw - 28 * s), (int)(12 * s), dim);
    const char* keys = C.step == "wipe" ? "Right button / Q  fold the cloth      Enter  done      Esc  stop (nothing changes)" : "Enter  done      Esc  stop (nothing changes)";
    float kw = viewTextWidth(keys, 12);
    viewText(keys, Wd / 2 - kw / 2, H - 30 * s, 12, Color{200, 204, 212, 190});
}

// screenshots and measuring: GUNSMITH_CLEANGAME=step[,bot seconds (negative: to the end)[,error 0..1][,gun kind]]
void cleanDebugStart() {
    static bool done = false;
    if (std::getenv("GUNSMITH_CLEANSHOW") && !done && perf::frameNo() >= 8) {   // (screenshots: both stations in front of you)
        done = true;
        gmap::V3 fw = gmap::playerForward(ME.pl);
        double fl = std::hypot(fw.x, fw.z), fx = fw.x / fl, fz = fw.z / fl;
        const char* types[] = {"station_clean", "station_blast"};
        for (int k = 0; k < 2; k++) {
            gmap::Entity e; e.type = types[k];
            double side = k ? 0.9 : -0.9;
            e.pos = ME.pl.feet + gmap::V3{fx * 2.4 - fz * side, 0, fz * 2.4 + fx * side};
            e.yaw = std::atan2(-fz, -fx) * 180 / 3.14159265358979;
            ME.map.ents.push_back(e);
        }
        return;
    }
    const char* env = std::getenv("GUNSMITH_CLEANGAME");
    if (done || !env || perf::frameNo() < 4) return;
    done = true;
    std::string a = env, st, kind = "deer rifle";
    float secs = 0, err = 0;
    std::vector<std::string> f;
    for (size_t i = 0, j; i <= a.size(); i = j + 1) { j = a.find(',', i); if (j == std::string::npos) j = a.size(); f.push_back(a.substr(i, j - i)); }
    st = f.size() > 0 ? f[0] : "wipe";
    if (f.size() > 1) secs = (float)std::atof(f[1].c_str());
    if (f.size() > 2) err = (float)std::atof(f[2].c_str());
    if (f.size() > 3) kind = f[3];
    std::string type = clean::stepStation(st);
    if (career::jobNeeding(CAREER, type) < 0) {   // a customer's gun that needs it
        career::Job jb; jb.id = CAREER.nextId++; jb.who = "Sam Carter"; jb.what = kind; jb.hours = 2; jb.pay = 120;
        jb.grime = 0.85; jb.rust = 0.85; jb.worn = 0.85;
        jb.needs = {"sand", "blast", "refinish", "wipe"};
        for (auto& s2 : clean::steps()) { if (s2 == st) break; jb.did.push_back(s2); jb.scores.push_back(0.9); }
        CAREER.jobs.push_back(jb);
    }
    int ei = -1;
    for (int i = 0; i < (int)ME.map.ents.size(); i++) if (ME.map.ents[i].type == type) { ei = i; break; }
    if (ei < 0) {   // its station, in front of you
        gmap::Entity e; e.type = type;
        gmap::V3 fw = gmap::playerForward(ME.pl);
        double fl = std::hypot(fw.x, fw.z);
        e.pos = ME.pl.feet + gmap::V3{fw.x / fl * 1.6, 0, fw.z / fl * 1.6};
        e.yaw = std::atan2(-fw.z, -fw.x) * 180 / 3.14159265358979;
        if (const char* at = std::getenv("GUNSMITH_MINIAT")) { double x = 0, z = 0, yaw = 0; std::sscanf(at, "%lf,%lf,%lf", &x, &z, &yaw); e.pos = {x, 0, z}; e.yaw = yaw; }
        ME.map.ents.push_back(e);
        ei = (int)ME.map.ents.size() - 1;
    }
    C.botFor = secs > 0 ? secs : 0; C.botToEnd = secs < 0; C.botErr = err;
    if (!cleanStart(ei)) std::printf("cleaning %s: couldn't start\n", st.c_str());
}
