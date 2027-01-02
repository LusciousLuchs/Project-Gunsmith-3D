// (0.10.44) Range-of-motion ghosts: see motionghost.hpp. The physics runs on a worker thread (the design copied): the
// designer never waits for it. Stale answers (the design or the pick changed meanwhile) are thrown away.
#include "app/motionghost.hpp"
#include "app/app.hpp"
#include "app/settings.hpp"
#include "app/view.hpp"
#include "imgui.h"
#include "raylib.h"
#include <chrono>
#include <cmath>
#include <functional>
#include <future>
#include <string>

namespace {
std::future<motion::Range> gJob;
unsigned long long gJobKey = 0, gKey = 0, gSeenKey = 0;
double gSeenAt = 0;
motion::Range gRange;
bool gRunning = false;

int pickedPart() {
    if (A.mode != Mode::Build || A.screen != Screen::Workshop || A.benchOnly) return -1;
    if (A.sel.kind != 1 || A.sel.idx < 0 || A.sel.idx >= (int)A.design.bodies.size()) return -1;
    return A.sel.idx;
}
unsigned long long keyNow(int part) {
    if (part < 0) return 0;
    return designRev() * 1000003ull + std::hash<std::string>()(A.design.bodies[part].id) + 1;
}
}  // namespace

bool motionGhostOn() { return CFG.motionGhosts && pickedPart() >= 0; }

void motionGhostTick() {
    if (gRunning && gJob.valid() && gJob.wait_for(std::chrono::seconds(0)) == std::future_status::ready) {
        gRange = gJob.get();
        gKey = gJobKey;
        gRunning = false;
    }
    int part = pickedPart();
    if (!CFG.motionGhosts || part < 0) return;
    unsigned long long k = keyNow(part);
    if (k != gSeenKey) { gSeenKey = k; gSeenAt = GetTime(); }
    if (k == gKey || gRunning) return;
    // (wait for the design to settle: not while a mouse button is held, and 0.25 s after the last change)
    if (IsMouseButtonDown(MOUSE_BUTTON_LEFT) || A.dragKind != 0 || GetTime() - gSeenAt < 0.25) return;
    if (A.design.bodies[part].fixed || A.design.bodies[part].magazine) {   // (nothing to run: answered at once)
        gRange = motion::rangeOf(A.design, part);
        gKey = k;
        return;
    }
    Design d = A.design;
    gJobKey = k;
    gRunning = true;
    gJob = std::async(std::launch::async, [d = std::move(d), part]() { return motion::rangeOf(d, part); });
}

const motion::Range* motionGhostRange() {
    int part = pickedPart();
    if (!CFG.motionGhosts || part < 0 || gKey != keyNow(part)) return nullptr;
    return &gRange;
}

bool motionGhostBusy() {
    int part = pickedPart();
    return CFG.motionGhosts && part >= 0 && gKey != keyNow(part);
}

// each end's label: how far it goes that way and what stops it, beside the ghost
void motionGhostLabels() {
    const motion::Range* r = motionGhostRange();
    if (!r || !r->ok || A.dragKind != 0) return;
    float S = CFG.uiScale;
    ImDrawList* dl = ImGui::GetBackgroundDrawList();
    for (int e = 0; e < 2; e++) {
        const motion::End& en = r->end[e];
        if (en.atRest || en.poses.empty()) continue;
        int t = A.design.bodyIndex(en.poses[0].id);
        if (t < 0) continue;
        float z = bodyZ(t) + bodyDepth(A.design.bodies[t]) / 2;
        Vector2 s = toScreen(W3({en.poses[0].x, en.poses[0].y}, z));
        char head[96];
        if (r->kind == 1) std::snprintf(head, sizeof head, "%.0f\xC2\xB0 %s", std::fabs(en.turned), en.way.c_str());
        else std::snprintf(head, sizeof head, "%.1f mm %s", std::fabs(en.along), en.way.c_str());
        std::string sub = "stopped by " + en.stop;
        float fs = ImGui::GetFontSize() * 0.86f;
        ImVec2 t1 = ImGui::CalcTextSize(head), t2 = ImGui::CalcTextSize(sub.c_str());
        t1 = {t1.x * 0.86f, t1.y * 0.86f}; t2 = {t2.x * 0.86f, t2.y * 0.86f};
        float w = std::max(t1.x, t2.x) + 10 * S, h = t1.y + t2.y + 6 * S;
        ImVec2 a{s.x - w / 2, s.y - h / 2}, b{s.x + w / 2, s.y + h / 2};
        ImU32 ink = e == 0 ? IM_COL32(140, 200, 255, 255) : IM_COL32(255, 180, 110, 255);
        dl->AddRectFilled(a, b, IM_COL32(16, 18, 22, 200), 4 * S);
        dl->AddRect(a, b, ink, 4 * S);
        dl->AddText(ImGui::GetFont(), fs, {a.x + 5 * S, a.y + 3 * S}, ink, head);
        dl->AddText(ImGui::GetFont(), fs, {a.x + 5 * S, a.y + 3 * S + t1.y}, IM_COL32(200, 204, 212, 230), sub.c_str());
    }
}
