#pragma once

#include "wayland-util.h"

namespace NewAge::Wayland {
    struct DataControlProtocol {
        explicit DataControlProtocol(const wl_interface* seatInterface) : seat(seatInterface) {}
        DataControlProtocol(const DataControlProtocol&) = delete;
        DataControlProtocol& operator=(const DataControlProtocol&) = delete;

        const wl_interface* seat;
#include "DataControlProtocol.inc"
    };
}
