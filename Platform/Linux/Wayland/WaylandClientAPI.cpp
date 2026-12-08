#include "WaylandClientAPI.h"

namespace NewAge::Wayland {
    bool WaylandClientAPI::Load(const char* path) {
        if (!library.Load(path)) return false;
        return (connect = library.GetFunction<decltype(connect)>("wl_display_connect")) &&
               (disconnect = library.GetFunction<decltype(disconnect)>("wl_display_disconnect")) &&
               (fd = library.GetFunction<decltype(fd)>("wl_display_get_fd")) &&
               (dispatch = library.GetFunction<decltype(dispatch)>("wl_display_dispatch")) &&
               (dispatchPending = library.GetFunction<decltype(dispatchPending)>("wl_display_dispatch_pending")) &&
               (flush = library.GetFunction<decltype(flush)>("wl_display_flush")) &&
               (marshal = library.GetFunction<decltype(marshal)>("wl_proxy_marshal_flags")) &&
               (listen = library.GetFunction<decltype(listen)>("wl_proxy_add_listener")) &&
               (destroy = library.GetFunction<decltype(destroy)>("wl_proxy_destroy")) &&
               (registry = static_cast<const wl_interface*>(library.GetSymbol("wl_registry_interface"))) &&
               (seat = static_cast<const wl_interface*>(library.GetSymbol("wl_seat_interface"))) &&
               (callback = static_cast<const wl_interface*>(library.GetSymbol("wl_callback_interface")));
    }
}
