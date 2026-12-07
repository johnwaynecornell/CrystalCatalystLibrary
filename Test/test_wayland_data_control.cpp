#include "../Platform/Linux/Wayland/DataControlConnection.h"

#include <array>
#include <cerrno>
#include <csignal>
#include <fcntl.h>
#include <fstream>
#include <iostream>
#include <iterator>
#include <poll.h>
#include <unistd.h>
#include <vector>

using NewAge::Wayland::DataControlConnection;

struct Publisher {
    DataControlConnection connection;
    wl_proxy* source = nullptr;
    bool cancelled = false;
    bool failed = false;
    const std::array<std::pair<std::string, std::vector<char>>, 2> images;

    ~Publisher() { connection.Destroy(source, 1); }

    static void Send(void* context, wl_proxy*, const char* mime, int fd) {
        auto& self = *static_cast<Publisher*>(context);
        for (const auto& image : self.images) {
            if (image.first != mime) continue;
            size_t offset = 0;
            const int flags = fcntl(fd, F_GETFL);
            if (flags >= 0 && fcntl(fd, F_SETFL, flags | O_NONBLOCK) == 0) {
                const auto deadline = DataControlConnection::Clock::now() + std::chrono::seconds(5);
                while (offset < image.second.size() && DataControlConnection::Clock::now() < deadline) {
                    auto count = write(fd, image.second.data() + offset, image.second.size() - offset);
                    if (count > 0) offset += count;
                    else if (count < 0 && errno == EAGAIN) {
                        pollfd output{fd, POLLOUT, 0};
                        if (poll(&output, 1, 50) > 0 && !(output.revents & POLLOUT)) break;
                    } else if (count >= 0 || errno != EINTR) break;
                }
            }
            self.failed |= offset != image.second.size();
            break;
        }
        close(fd);
    }

    static void Cancel(void* context, wl_proxy*) {
        auto& self = *static_cast<Publisher*>(context);
        self.cancelled = true;
        self.connection.Destroy(self.source, 1);
    }

    bool Publish() {
        if (!connection.Open()) return false;
        auto& api = connection.api;
        static struct {
            void (*offer)(void*, wl_proxy*, wl_proxy*);
            void (*selection)(void*, wl_proxy*, wl_proxy*);
            void (*finished)(void*, wl_proxy*);
            void (*primary)(void*, wl_proxy*, wl_proxy*);
        } deviceListener{
            [](void* context, wl_proxy*, wl_proxy* offer) {
                auto& self = *static_cast<Publisher*>(context);
                static struct { void (*mime)(void*, wl_proxy*, const char*); } listener{
                    [](void*, wl_proxy*, const char*) {}
                };
                self.connection.api.listen(offer, reinterpret_cast<void (**)(void)>(&listener), nullptr);
            },
            [](void* context, wl_proxy*, wl_proxy* offer) {
                static_cast<Publisher*>(context)->connection.Destroy(offer, 1);
            },
            [](void* context, wl_proxy*) {
                static_cast<Publisher*>(context)->connection.error = "Wayland data control device finished";
            },
            [](void* context, wl_proxy*, wl_proxy* offer) {
                static_cast<Publisher*>(context)->connection.Destroy(offer, 1);
            }
        };
        static struct {
            decltype(&Send) send;
            decltype(&Cancel) cancel;
        } sourceListener{Send, Cancel};
        if (api.listen(connection.device, reinterpret_cast<void (**)(void)>(&deviceListener), this) < 0)
            return false;
        source = api.marshal(connection.manager, 0, &connection.protocol->source, 1, 0, nullptr);
        if (!source || api.listen(source, reinterpret_cast<void (**)(void)>(&sourceListener), this) < 0)
            return false;
        for (const auto& image : images)
            api.marshal(source, 0, nullptr, 1, 0, image.first.c_str());
        api.marshal(connection.device, 0, nullptr, 1, 0, source);
        return connection.Sync() && !cancelled;
    }
};

int main(int argc, char** argv) {
    if (argc != 3) {
        std::cerr << "Usage: test_wayland_data_control sample.png sample.bmp\n";
        return 2;
    }
    std::ifstream png(argv[1], std::ios::binary);
    std::ifstream bmp(argv[2], std::ios::binary);
    if (!png || !bmp) {
        std::cerr << "Could not open both image inputs\n";
        return 2;
    }
    std::signal(SIGPIPE, SIG_IGN); // The standalone probe owns its signal policy.
    Publisher publisher{{}, nullptr, false, false, {{
        {"image/png", {std::istreambuf_iterator<char>(png), {}}},
        {"image/bmp", {std::istreambuf_iterator<char>(bmp), {}}}
    }}};
    if (!publisher.Publish()) {
        std::cerr << "Publication failed: " << publisher.connection.error << '\n';
        return 1;
    }
    std::cout << "Published image/png and image/bmp. Waiting for replacement.\n" << std::flush;
    const auto deadline = DataControlConnection::Clock::now() + std::chrono::minutes(2);
    while (!publisher.cancelled && !publisher.failed && publisher.connection.Pump(deadline)) {}
    if (publisher.cancelled && !publisher.failed) {
        std::cout << "Source cancelled by compositor\n";
        return 0;
    }
    std::cerr << (publisher.failed ? "Transfer failed" : publisher.connection.error) << '\n';
    return 1;
}
