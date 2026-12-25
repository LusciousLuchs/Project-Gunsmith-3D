#pragma once
// The in-game browser's web engine (0.10.34, the owner's: "an in-game browser that can play anything from any audio
// source"). A real browser runs on its own thread and shows its page in a window of its own laid over the game, at
// the place the game gives it; hidden, it keeps playing. Windows: Microsoft's WebView2 (the Edge engine that comes
// with Windows 10/11, loaded through WebView2Loader.dll beside the game). Linux: WebKitGTK, opened at run time
// (libwebkit2gtk-4.1 or 4.0), so the game still starts on a computer without it. No raylib or windows.h here.
#include <string>

namespace webview {

struct State {
    int status = 0;          // 0 not started, 1 starting, 2 ready, -1 can't on this computer (`why` says)
    std::string why;         // what's missing or went wrong, in words
    std::string url, title;
    bool canBack = false, canForward = false, loading = false, playing = false, muted = false;
};

// `gameWindow`: the game's window (Windows: its HWND; Linux: its X11 window id); `dataFolder`: where the browser
// keeps its cookies and logins (UTF-8). Starting again does nothing.
void start(void* gameWindow, const std::string& dataFolder);
void place(int x, int y, int w, int h);   // shown over this part of the screen (screen pixels)
void hide();                              // out of sight; what's playing keeps playing
void go(const std::string& url);
void page(const std::string& html);       // a page the game made (the start page)
void back();
void forward();
void reload();
void mute(bool on);
void hideKey(int fkey);                   // F1..F12 pressed inside the page asks the game to hide it (0: none)
bool hideAsked();                         // that key was pressed inside the page since last asked
State state();
void shutdown();                          // (quitting) the engine closed

}  // namespace webview
