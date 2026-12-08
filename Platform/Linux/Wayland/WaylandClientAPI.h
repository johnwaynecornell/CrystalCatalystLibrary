#pragma once

#include "../../DynamicLibrary.h"
#include "wayland-util.h"

struct wl_display;
struct wl_proxy;

namespace NewAge::Wayland {
    struct WaylandClientAPI {
        DynamicLibrary library;
        wl_display* (*connect)(const char*) = nullptr;
        void (*disconnect)(wl_display*) = nullptr;
        int (*fd)(wl_display*) = nullptr;
        int (*dispatch)(wl_display*) = nullptr;
        int (*dispatchPending)(wl_display*) = nullptr;
        int (*flush)(wl_display*) = nullptr;
        wl_proxy* (*marshal)(wl_proxy*, uint32_t, const wl_interface*, uint32_t, uint32_t, ...) = nullptr;
        int (*listen)(wl_proxy*, void (**)(void), void*) = nullptr;
        void (*destroy)(wl_proxy*) = nullptr;
        const wl_interface* registry = nullptr;
        const wl_interface* seat = nullptr;
        const wl_interface* callback = nullptr;

        bool Load(const char* path = "libwayland-client.so.0");
    };
}
