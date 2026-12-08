#pragma once

#include <cerrno>
#include <chrono>
#include <cstddef>
#include <cstdint>
#include <poll.h>
#include <sys/socket.h>

namespace NewAge::Wayland::OwnerIPC {
    using Clock = std::chrono::steady_clock;
    constexpr uint32_t MaxFormats = 256;
    constexpr uint32_t MaxMime = 4096;
    constexpr uint32_t MaxBytes = 256u * 1024u * 1024u;
    constexpr auto StartupTimeout = std::chrono::seconds(10);

    // The endpoints are private to the parent and its local helper. Both use
    // the same host byte order and fixed-width frame fields.
    inline bool Transfer(int fd, void* buffer, size_t size, bool sending, Clock::time_point deadline) {
        auto* bytes = static_cast<uint8_t*>(buffer);
        while (size) {
            const auto remaining = std::chrono::ceil<std::chrono::milliseconds>(deadline - Clock::now());
            if (remaining.count() <= 0) return false;
            const auto count = sending ? send(fd, bytes, size, MSG_DONTWAIT | MSG_NOSIGNAL) :
                                         recv(fd, bytes, size, MSG_DONTWAIT);
            if (count > 0) {
                bytes += count;
                size -= count;
            } else if (count < 0 && errno == EINTR) {
                continue;
            } else if (count < 0 && (errno == EAGAIN || errno == EWOULDBLOCK)) {
                pollfd socket{fd, static_cast<short>(sending ? POLLOUT : POLLIN), 0};
                const int ready = poll(&socket, 1, remaining.count());
                if (ready < 0 && errno == EINTR) continue;
                if (ready <= 0) return false;
            } else {
                return false;
            }
        }
        return true;
    }
}
