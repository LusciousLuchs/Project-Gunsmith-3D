// The WebView2 SDK asks for "EventToken.h"; MinGW's header is lower case (eventtoken.h), which matters when
// cross-compiling on Linux. This just passes it on.
#pragma once
#include_next <eventtoken.h>
