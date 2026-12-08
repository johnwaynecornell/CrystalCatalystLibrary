#pragma once

#include "DataControlProtocol.h"
#include "WaylandClientAPI.h"

#include <chrono>
#include <memory>
#include <poll.h>
#include <string>

namespace NewAge::Wayland {
    class DataControlConnection {
    public:
        using Clock = std::chrono::steady_clock;
        ~DataControlConnection();
        bool Open();
        bool Sync();
        bool Pump(Clock::time_point deadline);
        int Poll(pollfd* fds, nfds_t count, int timeout);
        void Destroy(wl_proxy*& proxy, uint32_t opcode);

        WaylandClientAPI api;
        std::unique_ptr<DataControlProtocol> protocol;
        wl_proxy* device = nullptr;
        wl_proxy* manager = nullptr;
        std::string error;

    private:
        static void Global(void*, wl_proxy*, uint32_t, const char*, uint32_t);
        static void Removed(void*, wl_proxy*, uint32_t);
        wl_display* display = nullptr;
        wl_proxy* registry = nullptr;
        wl_proxy* seat = nullptr;
        uint32_t managerName = 0;
        uint32_t seatName = 0;
    };
}
