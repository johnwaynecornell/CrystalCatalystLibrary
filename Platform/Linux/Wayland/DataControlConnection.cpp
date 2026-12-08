#include "DataControlConnection.h"

#include <cerrno>
#include <cstring>
#include <poll.h>

namespace NewAge::Wayland {
    DataControlConnection::~DataControlConnection() {
        if (!display) return;
        Destroy(device, 1);
        Destroy(manager, 2);
        if (seat) api.destroy(seat);
        if (registry) api.destroy(registry);
        api.flush(display);
        api.disconnect(display);
    }

    void DataControlConnection::Destroy(wl_proxy*& proxy, uint32_t opcode) {
        if (!proxy) return;
        constexpr uint32_t destroyFlag = 1; // WL_MARSHAL_FLAG_DESTROY
        api.marshal(proxy, opcode, nullptr, 1, destroyFlag);
        proxy = nullptr;
    }

    void DataControlConnection::Global(void* context, wl_proxy* registry, uint32_t name,
                                       const char* interface, uint32_t) {
        auto& self = *static_cast<DataControlConnection*>(context);
        auto bind = [&](const wl_interface* type) {
            return self.api.marshal(registry, 0, type, 1, 0, name, type->name, 1u, nullptr);
        };
        if (!self.manager && std::strcmp(interface, self.protocol->manager.name) == 0) {
            self.manager = bind(&self.protocol->manager);
            self.managerName = name;
        }
        if (!self.seat && std::strcmp(interface, self.api.seat->name) == 0) {
            self.seat = bind(self.api.seat);
            self.seatName = name;
        }
    }

    void DataControlConnection::Removed(void* context, wl_proxy*, uint32_t name) {
        auto& self = *static_cast<DataControlConnection*>(context);
        if (name == self.seatName || name == self.managerName)
            self.error = "Wayland clipboard global removed";
    }

    bool DataControlConnection::Open() {
        if (!api.Load()) {
            error = api.library.Error();
            return false;
        }
        display = api.connect(nullptr);
        if (!display) {
            error = std::string("Wayland display connection failed: ") + std::strerror(errno);
            return false;
        }
        protocol = std::make_unique<DataControlProtocol>(api.seat);
        registry = api.marshal(reinterpret_cast<wl_proxy*>(display), 1, api.registry, 1, 0, nullptr);
        static struct {
            decltype(&Global) global;
            decltype(&Removed) removed;
        } listener{Global, Removed};
        if (!registry || api.listen(registry, reinterpret_cast<void (**)(void)>(
                &listener), this) < 0) {
            error = "Wayland registry listener setup failed";
            return false;
        }
        if (!Sync()) return false;
        if (!manager || !seat) {
            error = "Wayland compositor did not advertise ext_data_control_manager_v1 and a seat";
            return false;
        }
        device = api.marshal(manager, 1, &protocol->device, 1, 0, nullptr, seat);
        if (!device) error = "Wayland data control device setup failed";
        return device != nullptr;
    }

    bool DataControlConnection::Sync() {
        auto* callback = api.marshal(reinterpret_cast<wl_proxy*>(display), 0, api.callback, 1, 0, nullptr);
        static struct {
            void (*done)(void*, wl_proxy*, uint32_t);
        } listener{[](void* context, wl_proxy*, uint32_t) { *static_cast<bool*>(context) = true; }};
        bool done = false;
        if (!callback || api.listen(callback, reinterpret_cast<void (**)(void)>(&listener), &done) < 0) {
            if (callback) api.destroy(callback);
            error = "Wayland display sync setup failed";
            return false;
        }
        const auto deadline = Clock::now() + std::chrono::seconds(5);
        while (!done && Pump(deadline)) {}
        api.destroy(callback);
        return done && error.empty();
    }

    int DataControlConnection::Poll(pollfd* fds, nfds_t count, int timeout) {
        if (!error.empty()) return -1;
        const int pending = api.dispatchPending(display);
        if (pending >= 0 && error.empty()) {
            const int flushed = api.flush(display);
            if (flushed >= 0 || errno == EAGAIN) {
                fds[0] = {api.fd(display), static_cast<short>(POLLIN | (flushed < 0 ? POLLOUT : 0)), 0};
                const int ready = poll(fds, count, pending ? 0 : timeout);
                if (ready < 0 && errno == EINTR) return 1;
                if (ready >= 0 && !(fds[0].revents & (POLLERR | POLLHUP | POLLNVAL)) &&
                    (!(fds[0].revents & POLLIN) || api.dispatch(display) >= 0))
                    return error.empty() ? (pending && !ready ? 1 : ready) : -1;
            }
        }
        if (error.empty()) error = "Wayland clipboard connection lost";
        return -1;
    }

    bool DataControlConnection::Pump(Clock::time_point deadline) {
        const auto remaining = std::chrono::ceil<std::chrono::milliseconds>(deadline - Clock::now());
        pollfd socket{};
        if (remaining.count() > 0) {
            const int ready = Poll(&socket, 1, remaining.count());
            if (ready != 0) return ready > 0;
        }
        error = "Wayland clipboard connection timed out";
        return false;
    }
}
