// The in-game browser (0.10.34, the owner's: "an in-game browser that can play anything from any audio source"):
// the game's bar (back, forward, reload, home, the address, mute, hide) round a real web page laid over the game by
// app/webview.cpp. Hidden, it keeps playing. F9 (Act::Browser) shows and hides it, also from inside the page.
#include "app/app.hpp"
#include "app/keys.hpp"
#include "app/paths.hpp"
#include "app/settings.hpp"
#include "app/audio.hpp"
#include "app/usertex.hpp"
#include "app/webview.hpp"
#include "extras/IconsFontAwesome6.h"
#include "ui/ui.hpp"
#include "imgui.h"
#include "raylib.h"
#include <algorithm>
#include <cctype>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

#if defined(__linux__)
extern "C" unsigned long glfwGetX11Window(void* window);   // (the game's GLFW window as X11 knows it)
#endif

namespace {
float sc() { return CFG.uiScale; }
bool gStarted = false;
char gAddr[2048] = "";
bool gTyping = false;        // the address being typed in: not overwritten by the page's own
std::string gShownUrl;

std::string encode(const std::string& s) {   // for a search
    std::string o;
    for (unsigned char c : s) {
        if (std::isalnum(c) || c == '-' || c == '_' || c == '.' || c == '~') o += (char)c;
        else if (c == ' ') o += '+';
        else { char b[4]; std::snprintf(b, sizeof b, "%%%02X", c); o += b; }
    }
    return o;
}
// what was typed into the address bar as an address: a link, a file on this computer, or else a search
std::string toUrl(std::string t) {
    while (!t.empty() && std::isspace((unsigned char)t.back())) t.pop_back();
    size_t a = 0; while (a < t.size() && std::isspace((unsigned char)t[a])) a++;
    t = t.substr(a);
    if (t.empty()) return "";
    auto starts = [&](const char* p) { return t.rfind(p, 0) == 0; };
    if (starts("http://") || starts("https://") || starts("file://") || starts("about:") || starts("data:")) return t;
    if (t[0] == '/') return "file://" + t;
    if (t.size() > 2 && std::isalpha((unsigned char)t[0]) && t[1] == ':' && (t[2] == '\\' || t[2] == '/')) {
        for (auto& c : t) if (c == '\\') c = '/';
        return "file:///" + t;
    }
    if (t.find(' ') == std::string::npos && t.find('.') != std::string::npos) return "https://" + t;
    return "https://duckduckgo.com/?q=" + encode(t);
}

// the start page: places to play music from, and a player for music files on this computer or any stream link
std::string startPage() {
    return R"HTML(<!DOCTYPE html><html><head><meta charset="utf-8"><title>PolyGun browser</title><style>
body{background:#16191e;color:#e6e8eb;font-family:Segoe UI,Inter,Ubuntu,sans-serif;margin:0;padding:28px 40px}
h1{font-size:22px;margin:0 0 4px}h1 b{color:#ee7a20}p.q{color:#9aa3ad;margin:0 0 22px}
h2{font-size:14px;text-transform:uppercase;letter-spacing:.12em;color:#9aa3ad;margin:26px 0 10px}
.g{display:grid;grid-template-columns:repeat(auto-fill,minmax(170px,1fr));gap:10px}
a.t{display:block;background:#222730;border:1px solid #2e3440;border-left:4px solid #ee7a20;border-radius:6px;padding:12px 14px;color:#fff;text-decoration:none}
a.t:hover{background:#2b313c}a.t span{display:block;color:#9aa3ad;font-size:12px;margin-top:3px}
.box{background:#1d2128;border:1px solid #2e3440;border-radius:8px;padding:16px}
button,input[type=text]{background:#2b313c;color:#fff;border:1px solid #3a4150;border-radius:5px;padding:8px 12px;font-size:14px}
button{cursor:pointer}button.o{background:#ee7a20;border-color:#ee7a20}input[type=text]{width:60%}
audio{width:100%;margin-top:12px}ol{margin:10px 0 0;padding-left:22px;max-height:220px;overflow:auto}
li{padding:3px 0;cursor:pointer;color:#c9ced5}li.on{color:#ee7a20;font-weight:600}
</style></head><body>
<h1><b>PolyGun</b> browser</h1>
<p class="q">Play anything while you build and shoot. F9 hides this and the music keeps going; F9 brings it back.</p>
<h2>Your own music</h2>
<div class="box">
 <button class="o" onclick="document.getElementById('f').click()">Play music files from this computer</button>
 <input id="f" type="file" accept="audio/*,video/*,.mp3,.ogg,.oga,.opus,.flac,.wav,.m4a,.aac,.webm" multiple style="display:none">
 <button onclick="shuffle()">Shuffle</button>
 <div style="margin-top:12px"><input id="u" type="text" placeholder="Or paste a stream or music link (.mp3, .aac, .ogg, a radio stream...)"> <button onclick="playLink()">Play it</button></div>
 <audio id="a" controls></audio>
 <ol id="l"></ol>
</div>
<h2>Music and videos</h2>
<div class="g">
 <a class="t" href="https://music.youtube.com/">YouTube Music<span>songs, albums, mixes</span></a>
 <a class="t" href="https://www.youtube.com/">YouTube<span>videos and music</span></a>
 <a class="t" href="https://soundcloud.com/discover">SoundCloud<span>tracks and DJ sets</span></a>
 <a class="t" href="https://open.spotify.com/">Spotify<span>needs your account</span></a>
 <a class="t" href="https://bandcamp.com/">Bandcamp<span>independent artists</span></a>
 <a class="t" href="https://www.twitch.tv/directory/category/music">Twitch<span>live music streams</span></a>
</div>
<h2>Internet radio</h2>
<div class="g">
 <a class="t" href="https://somafm.com/">SomaFM<span>listener-supported stations</span></a>
 <a class="t" href="https://radioparadise.com/player">Radio Paradise<span>eclectic, no ads</span></a>
 <a class="t" href="https://www.radio-browser.info/">Radio Browser<span>thousands of stations</span></a>
 <a class="t" href="https://radio.garden/">Radio Garden<span>stations round the world</span></a>
</div>
<script>
var list=[],at=-1,a=document.getElementById('a'),l=document.getElementById('l');
function draw(){l.innerHTML='';list.forEach(function(x,i){var e=document.createElement('li');e.textContent=x.name;if(i==at)e.className='on';e.onclick=function(){play(i)};l.appendChild(e)})}
function play(i){if(i<0||i>=list.length)return;at=i;a.src=list[i].url;a.play();document.title=list[i].name;draw()}
document.getElementById('f').onchange=function(e){var fs=Array.prototype.slice.call(e.target.files);var s=list.length;
 fs.forEach(function(f){list.push({name:f.name.replace(/\.[^.]+$/,''),url:URL.createObjectURL(f)})});draw();if(at<0||a.paused)play(s)};
a.onended=function(){if(at+1<list.length)play(at+1)};
function shuffle(){for(var i=list.length-1;i>0;i--){var j=Math.floor(Math.random()*(i+1));var t=list[i];list[i]=list[j];list[j]=t}play(0)}
function playLink(){var u=document.getElementById('u').value.trim();if(!u)return;list.push({name:u,url:u});play(list.length-1)}
document.getElementById('u').onkeydown=function(e){if(e.key=='Enter')playLink()};
</script></body></html>)HTML";
}

void startOnce() {
    if (gStarted) return;
    gStarted = true;
    void* win = GetWindowHandle();
#if defined(__linux__)
    win = (void*)(uintptr_t)glfwGetX11Window(win);
#endif
    webview::start(win, appFolder() + "/Browser");
    webview::page(startPage());
}
int fkeyOf(int k) { return k >= KEY_F1 && k <= KEY_F12 ? 1 + (k - KEY_F1) : 0; }
}  // namespace

void browserToggle() {
    A.showBrowser = !A.showBrowser;
    if (A.showBrowser) startOnce();
    else webview::hide();
}

void browserTick() {   // every frame, every screen: the key (in the game or inside the page)
    webview::hideKey(fkeyOf(keyOf(Act::Browser)));
    if (const char* e = std::getenv("GUNSMITH_BROWSER")) {   // (screenshots) the browser up at frame 3; "url" opens that page
        static int fr = 0;
        if (++fr == 3) { if (!A.showBrowser) browserToggle(); if (*e && std::strcmp(e, "1") != 0) webview::go(toUrl(e)); }
        if (const char* h = std::getenv("GUNSMITH_BROWSERHIDE")) if (fr == std::atoi(h) && A.showBrowser) browserToggle();   // (then hidden at that frame)
        if (fr % 60 == 0) { webview::State st = webview::state(); std::printf("BROWSER status %d | %s | %s | playing %d | %s\n", st.status, st.url.c_str(), st.title.c_str(), (int)st.playing, st.why.c_str()); std::fflush(stdout); }
    }
    if (actPressed(Act::Browser) || (gStarted && webview::hideAsked())) { uiTick(); browserToggle(); }
}

void browserShutdown() { webview::shutdown(); }

void browserWindow() {
    if (!A.showBrowser) return;
    bool covered = A.showPause || A.showSettings || A.showTutorials || A.showAbout || A.showReport || IsWindowMinimized();
    if (covered) { webview::hide(); return; }   // (a menu over it: the page goes, its sound doesn't)
    webview::State st = webview::state();
    float W = (float)GetScreenWidth(), H = (float)GetScreenHeight();
    float m = std::max(12.f, std::min(W, H) * 0.04f);
    ImGui::SetNextWindowPos({m, m});
    ImGui::SetNextWindowSize({W - 2 * m, H - 2 * m});
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, {8 * sc(), 8 * sc()});
    ImGui::Begin("##browser", nullptr, ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove | ImGuiWindowFlags_NoSavedSettings | ImGuiWindowFlags_NoScrollbar);
    float bh = ImGui::GetFrameHeight();
    ImVec2 ib{bh * 1.25f, bh};
    bool ready = st.status == 2;
    ImGui::BeginDisabled(!ready || !st.canBack);
    if (ImGui::Button(ICON_FA_ARROW_LEFT "##wb", ib)) webview::back();
    ImGui::EndDisabled();
    if (ImGui::IsItemHovered(ImGuiHoveredFlags_AllowWhenDisabled)) ImGui::SetTooltip("Back");
    ImGui::SameLine(0, 4 * sc());
    ImGui::BeginDisabled(!ready || !st.canForward);
    if (ImGui::Button(ICON_FA_ARROW_RIGHT "##wf", ib)) webview::forward();
    ImGui::EndDisabled();
    if (ImGui::IsItemHovered(ImGuiHoveredFlags_AllowWhenDisabled)) ImGui::SetTooltip("Forward");
    ImGui::SameLine(0, 4 * sc());
    ImGui::BeginDisabled(!ready);
    if (ImGui::Button(ICON_FA_ROTATE_RIGHT "##wr", ib)) webview::reload();
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("Load it again");
    ImGui::SameLine(0, 4 * sc());
    if (ImGui::Button(ICON_FA_HOUSE "##wh", ib)) { webview::page(startPage()); gTyping = false; }
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("The start page: music sites, radio, and your own music files");
    ImGui::SameLine(0, 8 * sc());
    // the address: the page's own unless you're typing one
    std::string url = st.url == "about:blank" ? "" : st.url;
    if (!gTyping && url != gShownUrl) { std::snprintf(gAddr, sizeof gAddr, "%s", url.c_str()); gShownUrl = url; }
    float rightW = ib.x * 3 + 16 * sc();
    ImGui::SetNextItemWidth(std::max(120.f, ImGui::GetContentRegionAvail().x - rightW));
    if (ImGui::InputTextWithHint("##waddr", "Type an address, or what to search for", gAddr, sizeof gAddr, ImGuiInputTextFlags_EnterReturnsTrue)) {
        std::string u = toUrl(gAddr);
        if (!u.empty()) webview::go(u);
        gTyping = false;
    } else gTyping = ImGui::IsItemActive();
    ImGui::SameLine(0, 8 * sc());
    if (ImGui::Button(st.muted ? ICON_FA_VOLUME_XMARK "##wm" : ICON_FA_VOLUME_HIGH "##wm", ib)) webview::mute(!st.muted);
    if (ImGui::IsItemHovered()) ImGui::SetTooltip(st.muted ? "Sound back on" : "Mute it (the page's own controls set the volume)");
    ImGui::EndDisabled();
    ImGui::SameLine(0, 4 * sc());
    if (ImGui::Button(ICON_FA_STOP "##ws", ib)) { if (ready) webview::page(startPage()); gTyping = false; }
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("Stop what's playing (back to the start page)");
    ImGui::SameLine(0, 4 * sc());
    if (accentButton(ICON_FA_CHEVRON_DOWN "##wx", true, ib)) { uiTick(); browserToggle(); }
    if (ImGui::IsItemHovered()) ImGui::SetTooltip("%s", (std::string("Hide it: what's playing keeps playing (") + keyName(keyOf(Act::Browser)) + ")").c_str());
    // the page's place, with a word behind it while it loads (or why it can't)
    float foot = ImGui::GetTextLineHeightWithSpacing() + 4 * sc();
    ImVec2 p = ImGui::GetCursorScreenPos();
    ImVec2 sz = ImGui::GetContentRegionAvail();
    sz.y -= foot;
    ImDrawList* dl = ImGui::GetWindowDrawList();
    dl->AddRectFilled(p, {p.x + sz.x, p.y + sz.y}, IM_COL32(16, 18, 22, 255));
    bool exclusive = IsWindowFullscreen();   // (a page can't be laid over a game that has the screen to itself)
    if (st.status == -1 || exclusive) {
        ImGui::SetCursorScreenPos({p.x + 24 * sc(), p.y + 24 * sc()});
        ImGui::PushTextWrapPos(p.x + sz.x - 24 * sc());
        if (exclusive) {
            ImGui::TextUnformatted("The browser can't show over the game in Fullscreen. Borderless looks the same and lets it show.");
            if (ImGui::Button("Switch to borderless")) { CFG.windowMode = WindowMode::Borderless; applyDisplay(); saveSettings(); }
        } else {
            ImGui::TextUnformatted("The browser can't start on this computer:");
            ImGui::TextDisabled("%s", st.why.c_str());
#if defined(_WIN32)
            if (st.why.find("WebView2 isn't") != std::string::npos && ImGui::Button("Get WebView2 from Microsoft"))
                openWebPage("https://developer.microsoft.com/microsoft-edge/webview2/");
#endif
        }
        ImGui::PopTextWrapPos();
        webview::hide();
    } else {
        const char* w = st.status == 2 ? "" : "Starting the browser...";
        ImVec2 ts = ImGui::CalcTextSize(w);
        dl->AddText({p.x + (sz.x - ts.x) / 2, p.y + (sz.y - ts.y) / 2}, IM_COL32(150, 158, 168, 255), w);
        Vector2 wp = GetWindowPosition();
        webview::place((int)(wp.x + p.x), (int)(wp.y + p.y), (int)sz.x, (int)sz.y);
    }
    ImGui::SetCursorScreenPos({p.x, p.y + sz.y + 4 * sc()});
    std::string line;
    if (st.playing) line = ICON_FA_MUSIC "  ";
    line += st.title.empty() ? std::string("PolyGun browser") : st.title;
    if (st.loading) line += "   (loading)";
    ImGui::TextUnformatted(line.c_str());
    std::string tip = std::string(keyName(keyOf(Act::Browser))) + " hides it; the sound keeps playing";
    ImGui::SameLine(std::max(ImGui::GetCursorPosX() + 20 * sc(), ImGui::GetWindowWidth() - ImGui::CalcTextSize(tip.c_str()).x - 12 * sc()));
    ImGui::TextDisabled("%s", tip.c_str());
    if (IsKeyPressed(KEY_ESCAPE) && A.modalAtFrameStart && !ImGui::IsAnyItemActive()) browserToggle();   // (Esc in the game's bar)
    ImGui::End();
    ImGui::PopStyleVar();
}
