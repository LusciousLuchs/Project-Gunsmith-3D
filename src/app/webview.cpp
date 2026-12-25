// The in-game browser's web engine: see webview.hpp. One engine thread; the game's calls are queued for it.
#include "webview.hpp"

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <deque>
#include <mutex>
#include <string>

namespace {
struct Cmd {
    enum Kind { Place, Hide, Go, Page, Back, Forward, Reload, Mute, Quit } kind;
    std::string s;
    int x = 0, y = 0, w = 0, h = 0;
    bool on = false;
};
std::mutex gMu;                  // guards gState and gCmds
webview::State gState;
std::deque<Cmd> gCmds;
std::atomic<bool> gHideAsked{false};
std::atomic<int> gHideKey{0};    // F1..F12
bool gStarted = false;

void push(Cmd c);                // (per system) queue it and wake the engine thread
void setStatus(int status, const std::string& why) { std::lock_guard<std::mutex> l(gMu); gState.status = status; gState.why = why; }
bool popCmd(Cmd& c) {
    std::lock_guard<std::mutex> l(gMu);
    if (gCmds.empty()) return false;
    c = gCmds.front(); gCmds.pop_front();
    return true;
}
// (several places in a row: only the last matters)
void queue(Cmd c) {
    std::lock_guard<std::mutex> l(gMu);
    if (c.kind == Cmd::Place || c.kind == Cmd::Hide)
        for (auto it = gCmds.begin(); it != gCmds.end();)
            it = (it->kind == Cmd::Place || it->kind == Cmd::Hide) ? gCmds.erase(it) : it + 1;
    gCmds.push_back(std::move(c));
}
}  // namespace

// ============================================================================================ Windows: WebView2
#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <objbase.h>
#ifndef DECLSPEC_XFGVIRT
#define DECLSPEC_XFGVIRT(base, func)   // (an MSVC-only marking in the SDK's header)
#endif
#include "WebView2.h"

namespace {
// the interfaces' ids (the SDK keeps them in a library made for Microsoft's compiler)
const GUID G_ENVDONE = {0x4e8a3389, 0xc9d8, 0x4bd2, {0xb6, 0xb5, 0x12, 0x4f, 0xee, 0x6c, 0xc1, 0x4d}};
const GUID G_CTRLDONE = {0x6c4819f3, 0xc9b7, 0x4260, {0x81, 0x27, 0xc9, 0xf5, 0xbd, 0xe7, 0xf6, 0x8c}};
const GUID G_NEWWINDOW = {0xd4c185fe, 0xc81c, 0x4989, {0x97, 0xaf, 0x2d, 0x3f, 0xa7, 0xab, 0x56, 0x51}};
const GUID G_ACCEL = {0xb29c7e28, 0xfa79, 0x41a8, {0x8e, 0x44, 0x65, 0x81, 0x1c, 0x76, 0xdc, 0xb2}};
const GUID G_VIEW8 = {0xE9632730, 0x6E1E, 0x43AB, {0xB7, 0xB8, 0x7B, 0x2C, 0x9E, 0x62, 0xE0, 0x94}};
const GUID G_UNKNOWN = {0x00000000, 0x0000, 0x0000, {0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46}};

HWND gOwner = nullptr, gHost = nullptr;
HANDLE gThread = nullptr;
DWORD gThreadId = 0;
std::wstring gData;
ICoreWebView2Environment* gEnv = nullptr;
ICoreWebView2Controller* gCtrl = nullptr;
ICoreWebView2* gView = nullptr;
ICoreWebView2_8* gView8 = nullptr;   // (mute and "playing audio": runtimes from 2021 on)
std::deque<Cmd> gWaiting;            // what the game asked for before the page was ready
bool gShown = false;
RECT gAt{0, 0, 0, 0};
const UINT WM_WAKE = WM_APP + 1;

std::wstring wide(const std::string& s) {
    if (s.empty()) return L"";
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}
std::string narrow(const wchar_t* w) {
    if (!w || !*w) return "";
    int n = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
    std::string s(n > 0 ? n - 1 : 0, '\0');
    if (n > 1) WideCharToMultiByte(CP_UTF8, 0, w, -1, &s[0], n, nullptr, nullptr);
    return s;
}
std::string taken(LPWSTR w) { std::string s = narrow(w); if (w) CoTaskMemFree(w); return s; }

template <class I> struct Unk : I {   // the COM bookkeeping every handler needs
    LONG refs = 1;
    const GUID* iid;
    explicit Unk(const GUID* g) : iid(g) {}
    virtual ~Unk() = default;
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID r, void** p) override {
        if (!p) return E_POINTER;
        if (IsEqualGUID(r, G_UNKNOWN) || IsEqualGUID(r, *iid)) { *p = static_cast<I*>(this); this->AddRef(); return S_OK; }
        *p = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return (ULONG)InterlockedIncrement(&refs); }
    ULONG STDMETHODCALLTYPE Release() override { LONG r = InterlockedDecrement(&refs); if (r == 0) delete this; return (ULONG)r; }
};

void run(const Cmd& c);
void fit() {   // the page fills the host window
    if (!gCtrl || !gHost) return;
    RECT r; GetClientRect(gHost, &r);
    gCtrl->put_Bounds(r);
}

struct NewWindow : Unk<ICoreWebView2NewWindowRequestedEventHandler> {   // a link that wants a new window opens here instead
    NewWindow() : Unk(&G_NEWWINDOW) {}
    HRESULT STDMETHODCALLTYPE Invoke(ICoreWebView2*, ICoreWebView2NewWindowRequestedEventArgs* a) override {
        if (!a) return S_OK;
        LPWSTR u = nullptr;
        if (SUCCEEDED(a->get_Uri(&u)) && u) { a->put_Handled(TRUE); if (gView) gView->Navigate(u); CoTaskMemFree(u); }
        return S_OK;
    }
};
struct Accel : Unk<ICoreWebView2AcceleratorKeyPressedEventHandler> {   // the game's browser key, pressed inside the page
    Accel() : Unk(&G_ACCEL) {}
    HRESULT STDMETHODCALLTYPE Invoke(ICoreWebView2Controller*, ICoreWebView2AcceleratorKeyPressedEventArgs* a) override {
        if (!a) return S_OK;
        COREWEBVIEW2_KEY_EVENT_KIND k; UINT vk = 0;
        int f = gHideKey.load();
        if (f >= 1 && f <= 12 && SUCCEEDED(a->get_KeyEventKind(&k)) && SUCCEEDED(a->get_VirtualKey(&vk)) &&
            (k == COREWEBVIEW2_KEY_EVENT_KIND_KEY_DOWN || k == COREWEBVIEW2_KEY_EVENT_KIND_SYSTEM_KEY_DOWN) && vk == (UINT)(VK_F1 + f - 1)) {
            a->put_Handled(TRUE);
            gHideAsked = true;
        }
        return S_OK;
    }
};
struct CtrlDone : Unk<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler> {
    CtrlDone() : Unk(&G_CTRLDONE) {}
    HRESULT STDMETHODCALLTYPE Invoke(HRESULT hr, ICoreWebView2Controller* c) override {
        if (FAILED(hr) || !c) { setStatus(-1, "The web page couldn't be made (WebView2 error 0x" + std::to_string((unsigned)hr) + ")."); return S_OK; }
        gCtrl = c; gCtrl->AddRef();
        gCtrl->get_CoreWebView2(&gView);
        if (!gView) { setStatus(-1, "The web page couldn't be made."); return S_OK; }
        gView->QueryInterface(G_VIEW8, (void**)&gView8);
        ICoreWebView2Settings* st = nullptr;
        if (SUCCEEDED(gView->get_Settings(&st)) && st) { st->put_AreDefaultContextMenusEnabled(TRUE); st->put_IsStatusBarEnabled(TRUE); st->Release(); }
        EventRegistrationToken tk;
        NewWindow* nw = new NewWindow(); gView->add_NewWindowRequested(nw, &tk); nw->Release();
        Accel* ac = new Accel(); gCtrl->add_AcceleratorKeyPressed(ac, &tk); ac->Release();
        fit();
        gCtrl->put_IsVisible(TRUE);
        setStatus(2, "");
        for (auto& w : gWaiting) run(w);
        gWaiting.clear();
        return S_OK;
    }
};
struct EnvDone : Unk<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler> {
    EnvDone() : Unk(&G_ENVDONE) {}
    HRESULT STDMETHODCALLTYPE Invoke(HRESULT hr, ICoreWebView2Environment* e) override {
        if (FAILED(hr) || !e) {
            setStatus(-1, "Microsoft Edge WebView2 isn't on this computer (it comes with Windows 10 and 11; it can be installed free from Microsoft).");
            return S_OK;
        }
        gEnv = e; gEnv->AddRef();
        CtrlDone* d = new CtrlDone();
        HRESULT h2 = gEnv->CreateCoreWebView2Controller(gHost, d);
        d->Release();
        if (FAILED(h2)) setStatus(-1, "The web page couldn't be made.");
        return S_OK;
    }
};

void poll() {   // what the page is doing, for the game's bar
    if (!gView) return;
    LPWSTR u = nullptr, t = nullptr;
    BOOL b = FALSE, f = FALSE, playing = FALSE, muted = FALSE;
    gView->get_Source(&u);
    gView->get_DocumentTitle(&t);
    gView->get_CanGoBack(&b);
    gView->get_CanGoForward(&f);
    if (gView8) { gView8->get_IsDocumentPlayingAudio(&playing); gView8->get_IsMuted(&muted); }
    std::string su = taken(u), stt = taken(t);
    std::lock_guard<std::mutex> l(gMu);
    gState.url = su; gState.title = stt; gState.canBack = b; gState.canForward = f; gState.playing = playing; gState.muted = muted;
}

void run(const Cmd& c) {
    if (c.kind == Cmd::Place || c.kind == Cmd::Hide) {
        if (c.kind == Cmd::Hide) { if (gShown) { ShowWindow(gHost, SW_HIDE); gShown = false; if (gOwner) SetForegroundWindow(gOwner); } return; }
        RECT r{c.x, c.y, c.x + c.w, c.y + c.h};
        if (!gShown || !EqualRect(&r, &gAt)) {
            SetWindowPos(gHost, nullptr, c.x, c.y, std::max(1, c.w), std::max(1, c.h), SWP_NOACTIVATE | SWP_NOZORDER | SWP_SHOWWINDOW);
            gAt = r; gShown = true;
            fit();
            if (gCtrl) gCtrl->NotifyParentWindowPositionChanged();
        }
        return;
    }
    if (c.kind == Cmd::Quit) {
        if (gCtrl) gCtrl->Close();
        DestroyWindow(gHost);
        return;
    }
    if (!gView) { gWaiting.push_back(c); return; }   // (not ready yet: done once it is)
    switch (c.kind) {
    case Cmd::Go: gView->Navigate(wide(c.s).c_str()); break;
    case Cmd::Page: gView->NavigateToString(wide(c.s).c_str()); break;
    case Cmd::Back: gView->GoBack(); break;
    case Cmd::Forward: gView->GoForward(); break;
    case Cmd::Reload: gView->Reload(); break;
    case Cmd::Mute: if (gView8) gView8->put_IsMuted(c.on ? TRUE : FALSE); break;
    default: break;
    }
}

LRESULT CALLBACK hostProc(HWND w, UINT m, WPARAM wp, LPARAM lp) {
    switch (m) {
    case WM_WAKE: { Cmd c; while (popCmd(c)) run(c); return 0; }
    case WM_TIMER: poll(); return 0;
    case WM_SIZE: fit(); return 0;
    case WM_CLOSE: return 0;   // (Alt+F4 on it: the game's own key hides it)
    case WM_DESTROY: PostQuitMessage(0); return 0;
    default: return DefWindowProcW(w, m, wp, lp);
    }
}

DWORD WINAPI engine(void*) {
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    HINSTANCE hi = GetModuleHandleW(nullptr);
    WNDCLASSW wc{};
    wc.lpfnWndProc = hostProc; wc.hInstance = hi; wc.lpszClassName = L"PolyGunBrowser";
    wc.hbrBackground = (HBRUSH)GetStockObject(BLACK_BRUSH); wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    RegisterClassW(&wc);
    // owned by the game's window: it stays above the game and goes with it when the game is minimised
    gHost = CreateWindowExW(WS_EX_TOOLWINDOW, L"PolyGunBrowser", L"PolyGun browser", WS_POPUP | WS_CLIPCHILDREN, 0, 0, 64, 64, gOwner, nullptr, hi, nullptr);
    if (!gHost) { setStatus(-1, "The browser's window couldn't be made."); CoUninitialize(); return 0; }
    SetTimer(gHost, 1, 250, nullptr);
    wchar_t exe[MAX_PATH] = {0};
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    std::wstring dir = exe;
    size_t sl = dir.find_last_of(L"\\/");
    dir = sl == std::wstring::npos ? L"" : dir.substr(0, sl + 1);
    HMODULE lib = LoadLibraryW((dir + L"WebView2Loader.dll").c_str());
    if (!lib) lib = LoadLibraryW(L"WebView2Loader.dll");
    typedef HRESULT(STDAPICALLTYPE * CreateFn)(PCWSTR, PCWSTR, ICoreWebView2EnvironmentOptions*, ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler*);
    CreateFn create = lib ? (CreateFn)(void*)GetProcAddress(lib, "CreateCoreWebView2EnvironmentWithOptions") : nullptr;
    if (!create) setStatus(-1, "WebView2Loader.dll is missing beside the game: download the game again or run its installer.");
    else {
        EnvDone* d = new EnvDone();
        HRESULT hr = create(nullptr, gData.empty() ? nullptr : gData.c_str(), nullptr, d);
        d->Release();
        if (FAILED(hr)) setStatus(-1, "Microsoft Edge WebView2 isn't on this computer (it comes with Windows 10 and 11; it can be installed free from Microsoft).");
    }
    PostMessageW(gHost, WM_WAKE, 0, 0);   // (anything the game asked for meanwhile)
    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    if (gView8) gView8->Release();
    if (gView) gView->Release();
    if (gCtrl) gCtrl->Release();
    if (gEnv) gEnv->Release();
    gView8 = nullptr; gView = nullptr; gCtrl = nullptr; gEnv = nullptr;
    CoUninitialize();
    return 0;
}

void push(Cmd c) {
    queue(std::move(c));
    if (gHost) PostMessageW(gHost, WM_WAKE, 0, 0);
}
void startEngine(void* win, const std::string& data) {
    gOwner = (HWND)win;
    gData = wide(data);
    if (!data.empty()) CreateDirectoryW(gData.c_str(), nullptr);
    gThread = CreateThread(nullptr, 0, engine, nullptr, 0, &gThreadId);
    if (!gThread) setStatus(-1, "The browser couldn't start.");
}
void stopEngine() {
    if (!gThread) return;
    push({Cmd::Quit});
    WaitForSingleObject(gThread, 3000);
    CloseHandle(gThread);
    gThread = nullptr;
}
}  // namespace

// ============================================================================================ Linux: WebKitGTK
#elif defined(__linux__)
#include <dlfcn.h>
#include <thread>

namespace {
typedef void* gp;
typedef int gboolean;
struct Gtk {   // what's used of GTK 3, GLib, GDK and WebKitGTK, found at run time
    int (*gtk_init_check)(int*, char***);
    void (*gdk_set_allowed_backends)(const char*);
    gp (*gtk_window_new)(int);
    void (*gtk_window_set_decorated)(gp, gboolean);
    void (*gtk_window_set_skip_taskbar_hint)(gp, gboolean);
    void (*gtk_window_set_skip_pager_hint)(gp, gboolean);
    void (*gtk_window_set_keep_above)(gp, gboolean);
    void (*gtk_window_set_type_hint)(gp, int);
    void (*gtk_window_set_title)(gp, const char*);
    void (*gtk_window_move)(gp, int, int);
    void (*gtk_window_resize)(gp, int, int);
    void (*gtk_container_add)(gp, gp);
    void (*gtk_widget_show_all)(gp);
    void (*gtk_widget_hide)(gp);
    void (*gtk_widget_realize)(gp);
    void (*gtk_widget_grab_focus)(gp);
    gp (*gtk_widget_get_window)(gp);
    void (*gtk_main)();
    void (*gtk_main_quit)();
    unsigned (*g_timeout_add)(unsigned, gboolean (*)(gp), gp);
    unsigned (*g_idle_add)(gboolean (*)(gp), gp);
    unsigned long (*g_signal_connect_data)(gp, const char*, void (*)(), gp, gp, int);
    gboolean (*gdk_event_get_keyval)(gp, unsigned*);
    gp (*gdk_display_get_default)();
    gp (*gdk_x11_window_foreign_new_for_display)(gp, unsigned long);
    void (*gdk_window_set_transient_for)(gp, gp);
    gp (*webkit_web_context_get_default)();
    gp (*webkit_web_context_get_cookie_manager)(gp);
    void (*webkit_cookie_manager_set_persistent_storage)(gp, const char*, int);
    gp (*webkit_web_view_new)();
    void (*webkit_web_view_load_uri)(gp, const char*);
    void (*webkit_web_view_load_html)(gp, const char*, const char*);
    void (*webkit_web_view_go_back)(gp);
    void (*webkit_web_view_go_forward)(gp);
    void (*webkit_web_view_reload)(gp);
    const char* (*webkit_web_view_get_uri)(gp);
    const char* (*webkit_web_view_get_title)(gp);
    gboolean (*webkit_web_view_can_go_back)(gp);
    gboolean (*webkit_web_view_can_go_forward)(gp);
    gboolean (*webkit_web_view_is_loading)(gp);
    gboolean (*webkit_web_view_is_playing_audio)(gp);   // (may be missing on old WebKit)
    void (*webkit_web_view_set_is_muted)(gp, gboolean); // (2.30 on)
    gboolean (*webkit_web_view_get_is_muted)(gp);
} G;

gp gWin = nullptr, gView = nullptr;
unsigned long gGameX11 = 0;
std::string gData;
std::thread gThread;
std::atomic<bool> gRunning{false};
std::atomic<bool> gWakePending{false};
bool gShown = false;
int gAt[4] = {0, 0, 0, 0};

void* openLib(std::initializer_list<const char*> names) {
    for (const char* n : names) if (void* h = dlopen(n, RTLD_NOW | RTLD_GLOBAL)) return h;
    return nullptr;
}
template <class F> bool sym(void* lib, const char* name, F& f, bool needed = true) {
    f = lib ? (F)dlsym(lib, name) : nullptr;
    if (!f) f = (F)dlsym(RTLD_DEFAULT, name);
    return f || !needed;
}
std::string loadLibs() {   // "" when everything's there, else what's missing
    void* wk = openLib({"libwebkit2gtk-4.1.so.0", "libwebkit2gtk-4.0.so.37"});
    if (!wk) return "The web engine (WebKitGTK) isn't installed: install libwebkit2gtk-4.1 (on Ubuntu or Debian: sudo apt install libwebkit2gtk-4.1-0).";
    void* gtk = openLib({"libgtk-3.so.0"});
    void* gdk = openLib({"libgdk-3.so.0"});
    void* glib = openLib({"libglib-2.0.so.0"});
    void* gobj = openLib({"libgobject-2.0.so.0"});
    bool ok = true;
#define S(lib, name) ok &= sym(lib, #name, G.name)
#define SO(lib, name) sym(lib, #name, G.name, false)
    S(gtk, gtk_init_check); SO(gdk, gdk_set_allowed_backends);
    S(gtk, gtk_window_new); S(gtk, gtk_window_set_decorated); S(gtk, gtk_window_set_skip_taskbar_hint); S(gtk, gtk_window_set_skip_pager_hint);
    S(gtk, gtk_window_set_keep_above); S(gtk, gtk_window_set_type_hint); S(gtk, gtk_window_set_title); S(gtk, gtk_window_move); S(gtk, gtk_window_resize);
    S(gtk, gtk_container_add); S(gtk, gtk_widget_show_all); S(gtk, gtk_widget_hide); S(gtk, gtk_widget_realize); S(gtk, gtk_widget_grab_focus);
    S(gtk, gtk_widget_get_window); S(gtk, gtk_main); S(gtk, gtk_main_quit);
    S(glib, g_timeout_add); S(glib, g_idle_add); S(gobj, g_signal_connect_data);
    S(gdk, gdk_event_get_keyval); S(gdk, gdk_display_get_default);
    SO(gdk, gdk_x11_window_foreign_new_for_display); SO(gdk, gdk_window_set_transient_for);
    S(wk, webkit_web_context_get_default); S(wk, webkit_web_context_get_cookie_manager); S(wk, webkit_cookie_manager_set_persistent_storage);
    S(wk, webkit_web_view_new); S(wk, webkit_web_view_load_uri); S(wk, webkit_web_view_load_html);
    S(wk, webkit_web_view_go_back); S(wk, webkit_web_view_go_forward); S(wk, webkit_web_view_reload);
    S(wk, webkit_web_view_get_uri); S(wk, webkit_web_view_get_title); S(wk, webkit_web_view_can_go_back); S(wk, webkit_web_view_can_go_forward);
    S(wk, webkit_web_view_is_loading);
    SO(wk, webkit_web_view_is_playing_audio); SO(wk, webkit_web_view_set_is_muted); SO(wk, webkit_web_view_get_is_muted);
#undef S
#undef SO
    return ok ? "" : "The web engine (WebKitGTK) on this computer is too old or incomplete.";
}

void run(const Cmd& c) {
    switch (c.kind) {
    case Cmd::Place:
        if (!gShown || gAt[0] != c.x || gAt[1] != c.y || gAt[2] != c.w || gAt[3] != c.h) {
            G.gtk_window_move(gWin, c.x, c.y);
            G.gtk_window_resize(gWin, std::max(1, c.w), std::max(1, c.h));
            if (!gShown) G.gtk_widget_show_all(gWin);
            gAt[0] = c.x; gAt[1] = c.y; gAt[2] = c.w; gAt[3] = c.h; gShown = true;
        }
        break;
    case Cmd::Hide: if (gShown) { G.gtk_widget_hide(gWin); gShown = false; } break;
    case Cmd::Go: G.webkit_web_view_load_uri(gView, c.s.c_str()); break;
    case Cmd::Page: G.webkit_web_view_load_html(gView, c.s.c_str(), "about:blank"); break;
    case Cmd::Back: G.webkit_web_view_go_back(gView); break;
    case Cmd::Forward: G.webkit_web_view_go_forward(gView); break;
    case Cmd::Reload: G.webkit_web_view_reload(gView); break;
    case Cmd::Mute: if (G.webkit_web_view_set_is_muted) G.webkit_web_view_set_is_muted(gView, c.on); break;
    case Cmd::Quit: G.gtk_main_quit(); break;
    }
}
gboolean drain(gp) { gWakePending = false; Cmd c; while (popCmd(c)) run(c); return 0; }
gboolean poll(gp) {
    const char* u = G.webkit_web_view_get_uri(gView);
    const char* t = G.webkit_web_view_get_title(gView);
    std::lock_guard<std::mutex> l(gMu);
    gState.url = u ? u : ""; gState.title = t ? t : "";
    gState.canBack = G.webkit_web_view_can_go_back(gView); gState.canForward = G.webkit_web_view_can_go_forward(gView);
    gState.loading = G.webkit_web_view_is_loading(gView);
    gState.playing = G.webkit_web_view_is_playing_audio ? G.webkit_web_view_is_playing_audio(gView) : false;
    gState.muted = G.webkit_web_view_get_is_muted ? G.webkit_web_view_get_is_muted(gView) : false;
    return 1;
}
gboolean keyPress(gp, gp ev, gp) {   // the game's browser key, pressed inside the page
    unsigned kv = 0;
    int f = gHideKey.load();
    if (f >= 1 && f <= 12 && G.gdk_event_get_keyval(ev, &kv) && kv == 0xffbeu + (unsigned)(f - 1)) { gHideAsked = true; return 1; }
    return 0;
}
gboolean noDelete(gp, gp, gp) { return 1; }   // (closing it from the window manager: the game's key hides it)

void engine() {
    if (G.gdk_set_allowed_backends) G.gdk_set_allowed_backends("x11");   // (the game's window is X11: placing over it needs X11 too)
    if (!G.gtk_init_check(nullptr, nullptr)) { setStatus(-1, "The browser couldn't open a window (GTK couldn't start)."); gRunning = false; return; }
    gp ctx = G.webkit_web_context_get_default();
    if (!gData.empty()) G.webkit_cookie_manager_set_persistent_storage(G.webkit_web_context_get_cookie_manager(ctx), (gData + "/cookies.sqlite").c_str(), 1);
    gWin = G.gtk_window_new(0);
    G.gtk_window_set_title(gWin, "PolyGun browser");
    G.gtk_window_set_decorated(gWin, 0);
    G.gtk_window_set_skip_taskbar_hint(gWin, 1);
    G.gtk_window_set_skip_pager_hint(gWin, 1);
    G.gtk_window_set_type_hint(gWin, 5 /* GDK_WINDOW_TYPE_HINT_UTILITY */);
    gView = G.webkit_web_view_new();
    G.gtk_container_add(gWin, gView);
    G.gtk_widget_realize(gWin);
    bool over = false;   // kept over the game's window: transient for it, else simply above everything
    if (gGameX11 && G.gdk_x11_window_foreign_new_for_display && G.gdk_window_set_transient_for) {
        gp game = G.gdk_x11_window_foreign_new_for_display(G.gdk_display_get_default(), gGameX11);
        gp mine = G.gtk_widget_get_window(gWin);
        if (game && mine) { G.gdk_window_set_transient_for(mine, game); over = true; }
    }
    if (!over) G.gtk_window_set_keep_above(gWin, 1);
    G.g_signal_connect_data(gWin, "key-press-event", (void (*)())keyPress, nullptr, nullptr, 0);
    G.g_signal_connect_data(gWin, "delete-event", (void (*)())noDelete, nullptr, nullptr, 0);
    G.g_timeout_add(250, poll, nullptr);
    setStatus(2, "");
    drain(nullptr);
    G.gtk_main();
    gRunning = false;
}

void push(Cmd c) {
    queue(std::move(c));
    if (gRunning && G.g_idle_add && !gWakePending.exchange(true)) G.g_idle_add(drain, nullptr);
}
void startEngine(void* win, const std::string& data) {
    gGameX11 = (unsigned long)(uintptr_t)win;
    gData = data;
    std::string why = loadLibs();
    if (!why.empty()) { setStatus(-1, why); return; }
    gRunning = true;
    gThread = std::thread(engine);
}
void stopEngine() {
    if (!gThread.joinable()) return;
    if (gRunning) push({Cmd::Quit});
    gThread.join();
}
}  // namespace

// ============================================================================================ elsewhere: none
#else
namespace {
void push(Cmd c) { queue(std::move(c)); }
void startEngine(void*, const std::string&) { setStatus(-1, "The in-game browser isn't made for this system yet."); }
void stopEngine() {}
}  // namespace
#endif

namespace webview {
void start(void* gameWindow, const std::string& dataFolder) {
    if (gStarted) return;
    gStarted = true;
    setStatus(1, "");
    startEngine(gameWindow, dataFolder);
}
void place(int x, int y, int w, int h) { Cmd c{Cmd::Place}; c.x = x; c.y = y; c.w = w; c.h = h; push(c); }
void hide() { push({Cmd::Hide}); }
void go(const std::string& url) { Cmd c{Cmd::Go}; c.s = url; push(c); }
void page(const std::string& html) { Cmd c{Cmd::Page}; c.s = html; push(c); }
void back() { push({Cmd::Back}); }
void forward() { push({Cmd::Forward}); }
void reload() { push({Cmd::Reload}); }
void mute(bool on) { Cmd c{Cmd::Mute}; c.on = on; push(c); }
void hideKey(int fkey) { gHideKey = fkey; }
bool hideAsked() { return gHideAsked.exchange(false); }
State state() { std::lock_guard<std::mutex> l(gMu); return gState; }
void shutdown() { if (gStarted) stopEngine(); }
}  // namespace webview
