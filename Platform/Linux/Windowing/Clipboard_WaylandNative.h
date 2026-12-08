#pragma once

namespace NewAge {
    class DataInterchange;
    class WindowHandle;

    namespace NativeWaylandClipboard {
        // Try functions return false only when a compatibility route should be tried.
        bool TryPaste(DataInterchange*);
        bool TryCopy(WindowHandle*, DataInterchange*, bool persistent, int& lifetimeFd);
        bool TryClear();
        bool IsPaste(const DataInterchange*);
        void Select(DataInterchange*, const char* format);
    }
}
