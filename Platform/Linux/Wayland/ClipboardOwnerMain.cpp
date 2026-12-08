#include "ClipboardOwnerIPC.h"
#include "DataControlClipboard.h"

#include <csignal>
#include <cstring>
#include <cstdlib>
#include <dirent.h>
#include <unistd.h>

namespace {
    using namespace NewAge::Wayland;

    bool CloseInheritedDescriptors() {
        DIR* descriptors = opendir("/proc/self/fd");
        if (!descriptors) return false;
        const int directory = dirfd(descriptors);
        while (const auto* item = readdir(descriptors)) {
            char* end = nullptr;
            const long fd = std::strtol(item->d_name, &end, 10);
            if (!*end && fd > STDERR_FILENO && fd != directory) close(fd);
        }
        closedir(descriptors);
        return true;
    }

    int Run(bool persistent) {
        const auto deadline = OwnerIPC::Clock::now() + OwnerIPC::StartupTimeout;
        auto read = [&](void* buffer, size_t size) {
            return OwnerIPC::Transfer(STDIN_FILENO, buffer, size, false, deadline);
        };
        uint32_t count = 0;
        if (!read(&count, sizeof(count)) || !count || count > OwnerIPC::MaxFormats) return 1;
        uint32_t total = 0;
        std::vector<Representation> contents;
        for (uint32_t index = 0; index < count; ++index) {
            uint32_t sizes[2]{};
            if (!read(sizes, sizeof(sizes)) || !sizes[0] || sizes[0] > OwnerIPC::MaxMime ||
                sizes[1] > OwnerIPC::MaxBytes - total) return 1;
            total += sizes[1];
            Representation item{std::string(sizes[0], '\0'), std::vector<uint8_t>(sizes[1])};
            if (!read(item.mime.data(), item.mime.size()) || !read(item.bytes.data(), item.bytes.size()) ||
                item.mime.find('\0') != std::string::npos) return 1;
            contents.push_back(std::move(item));
        }

        DataControlClipboard clipboard;
        uint8_t ready = clipboard.Open() && clipboard.Publish(std::move(contents));
        if (!OwnerIPC::Transfer(STDIN_FILENO, &ready, sizeof(ready), true, deadline) || !ready) return 1;
        if (persistent) close(STDIN_FILENO);
        return clipboard.Serve(persistent ? -1 : STDIN_FILENO) ? 0 : 1;
    }
}

int main(int argc, char** argv) {
    if (argc != 2 || (std::strcmp(argv[1], "--persist") && std::strcmp(argv[1], "--transient"))) return 2;
    if (!CloseInheritedDescriptors()) return 1;
    unsetenv("WAYLAND_SOCKET"); // The helper opens an independent display connection.
    const pid_t owner = fork();
    if (owner < 0) return 1;
    if (owner > 0) return 0; // The launcher reaps this process before sending the frame.
    if (setsid() < 0) return 1;
    std::signal(SIGPIPE, SIG_IGN);
    return Run(std::strcmp(argv[1], "--persist") == 0);
}
