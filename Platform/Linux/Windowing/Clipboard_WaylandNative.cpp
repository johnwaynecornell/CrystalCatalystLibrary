#include "Clipboard_WaylandNative.h"
#include "CrystalCatalystLibrary/CrystalCatalystLibrary.h"
#include "FileUri_Linux.h"
#include "../Wayland/ClipboardOwnerIPC.h"
#include "../Wayland/DataControlClipboard.h"

#include <algorithm>
#include <cstdlib>
#include <cstring>
#include <dlfcn.h>
#include <fcntl.h>
#include <filesystem>
#include <spawn.h>
#include <signal.h>
#include <sys/wait.h>
#include <unistd.h>
#include <utility>

extern char** environ;

namespace NewAge {
    void handleDataInterchangeError(WindowHandle*, DataInterchange*, std::string);
}

namespace NewAge::NativeWaylandClipboard {
    using namespace Wayland;
    static char pasteContext;

    static void Diagnostic(const std::string& message) {
        Application_DiagnosticMessage(message.c_str());
    }

    static bool Open(DataControlClipboard& clipboard, const char* operation) {
        const char* display = std::getenv("WAYLAND_DISPLAY");
        if (!display || !*display || std::getenv("CRYSTAL_DISABLE_NATIVE_WAYLAND_CLIPBOARD"))
            return false;
        if (clipboard.Open()) return true;
        Diagnostic(std::string("Native Wayland clipboard unavailable for ") + operation + ": " + clipboard.Error());
        return false;
    }

    static std::string Canonical(const std::string& mime) {
        if (mime == "text/uri-list") return "text/file-uri";
        if (mime == "image/x-bmp" || mime == "image/x-MS-bmp") return "image/bmp";
        if (mime == "text/plain;charset=utf-8" || mime == "UTF8_STRING" || mime == "TEXT" || mime == "STRING")
            return "text/plain";
        return mime;
    }

    bool TryPaste(DataInterchange* data) {
        auto clipboard = std::make_unique<DataControlClipboard>();
        if (!Open(*clipboard, "paste/show-avail")) return false;
        Diagnostic("Clipboard backend: Wayland (native data control) operation=paste/show-avail");
        for (const auto& mime : clipboard->Formats()) {
            const auto format = Canonical(mime);
            if (!DataInterchange_FormatExists(data, format.c_str()))
                DataInterchange_FormatAdd(data, format.c_str());
        }
        data->context = &pasteContext;
        data->os_specific = clipboard.release();
        data->os_specific_free = [](void* payload) { delete static_cast<DataControlClipboard*>(payload); };
        return true;
    }

    bool IsPaste(const DataInterchange* data) { return data->context == &pasteContext; }

    void Select(DataInterchange* data, const char* format) {
        if (!format || !*format) return;
        auto& clipboard = *static_cast<DataControlClipboard*>(data->os_specific);
        const auto& formats = clipboard.Formats();
        const auto exact = std::find(formats.begin(), formats.end(), format);
        const auto alias = std::find_if(formats.begin(), formats.end(),
            [format](const auto& mime) { return Canonical(mime) == format; });
        const auto selected = exact != formats.end() ? exact : alias;
        auto* handle = data->m_handle;
        if (selected == formats.end()) {
            handleDataInterchangeError(handle, data, std::string("Native Wayland clipboard format unavailable: ") + format);
            return;
        }
        // Receive dispatches selection events, which may replace the format list.
        const std::string mime = *selected;
        std::vector<uint8_t> bytes;
        if (!clipboard.Receive(mime, bytes)) {
            handleDataInterchangeError(handle, data, clipboard.Error());
            return;
        }
        if (mime == "text/uri-list" && std::strcmp(format, "text/file-uri") == 0) {
            const auto* buffer = bytes.empty() ? "" : reinterpret_cast<const char*>(bytes.data());
            auto paths = UriListToLocalPaths(buffer, bytes.size());
            DataInterchange_SelectionSet(data, format, paths.data(), paths.size());
        } else {
            DataInterchange_SelectionSet(data, format, bytes.data(), bytes.size());
        }
        if (handle && handle->crystal_window && handle->crystal_window->callbacks.on_clipboard_receive_data)
            handle->crystal_window->callbacks.on_clipboard_receive_data(handle, data);
    }

    static std::string OwnerPath(std::string& error) {
        Dl_info location{};
        if (!dladdr(&pasteContext, &location) || !location.dli_fname) {
            error = "could not identify the loaded Crystal native library";
            return {};
        }

        std::error_code pathError;
        const auto loaded = std::filesystem::absolute(location.dli_fname, pathError);
        if (pathError) {
            error = std::string("could not resolve the loaded library path: ") + location.dli_fname;
            return {};
        }
        const auto findOwner = [](const std::filesystem::path& library) -> std::string {
            const auto executable = library.parent_path() / "crystal-clipboard";
            std::error_code error;
            if (std::filesystem::is_regular_file(executable, error) && access(executable.c_str(), X_OK) == 0)
                return executable.string();
            return {};
        };
        // A deployment can place the helper beside the library's symlink.
        auto owner = findOwner(loaded);
        if (!owner.empty()) return owner;
        const auto resolved = std::filesystem::canonical(loaded, pathError);
        if (!pathError && resolved.parent_path() != loaded.parent_path()) {
            owner = findOwner(resolved);
            if (!owner.empty()) return owner;
        }
        error = "no executable crystal-clipboard beside " + loaded.string();
        if (!pathError && resolved.parent_path() != loaded.parent_path())
            error += " or beside " + resolved.string();
        return {};
    }

    static int StartOwner(const std::string& path, bool persistent,
                          std::vector<Representation>& payloads) {
        int sockets[2];
        if (socketpair(AF_UNIX, SOCK_STREAM | SOCK_CLOEXEC, 0, sockets) != 0) return -1;
        // Keep both descriptors out of the standard streams, even if the host closed stdin.
        const int input = fcntl(sockets[1], F_DUPFD_CLOEXEC, 3);
        close(sockets[1]);
        if (input < 0) {
            close(sockets[0]);
            return -1;
        }

        posix_spawn_file_actions_t actions;
        if (posix_spawn_file_actions_init(&actions) != 0) {
            close(input);
            close(sockets[0]);
            return -1;
        }
        pid_t child = 0;
        char* args[] = {const_cast<char*>(path.c_str()),
                        const_cast<char*>(persistent ? "--persist" : "--transient"), nullptr};
        const bool spawned =
            posix_spawn_file_actions_adddup2(&actions, input, STDIN_FILENO) == 0 &&
            posix_spawn_file_actions_addopen(&actions, STDOUT_FILENO, "/dev/null", O_WRONLY, 0) == 0 &&
            posix_spawn_file_actions_addopen(&actions, STDERR_FILENO, "/dev/null", O_WRONLY, 0) == 0 &&
            posix_spawn(&child, path.c_str(), &actions, nullptr, args, environ) == 0;
        posix_spawn_file_actions_destroy(&actions);
        close(input);
        if (!spawned) {
            close(sockets[0]);
            return -1;
        }

        const auto deadline = OwnerIPC::Clock::now() + OwnerIPC::StartupTimeout;
        auto send = [&](void* value, size_t size) {
            return OwnerIPC::Transfer(sockets[0], value, size, true, deadline);
        };
        uint32_t count = payloads.size();
        bool success = send(&count, sizeof(count));
        for (auto& entry : payloads) {
            if (!success) break;
            uint32_t sizes[] = {static_cast<uint32_t>(entry.mime.size()), static_cast<uint32_t>(entry.bytes.size())};
            success = send(sizes, sizeof(sizes)) && send(entry.mime.data(), entry.mime.size()) &&
                      send(entry.bytes.data(), entry.bytes.size());
        }
        uint8_t ready = 0;
        success = success && OwnerIPC::Transfer(sockets[0], &ready, sizeof(ready), false, deadline) && ready == 1;
        // The launcher forks its long-lived owner before reading the frame.
        int status = 0;
        for (;;) {
            const auto result = waitpid(child, &status, WNOHANG);
            if (result == child) {
                success = success && WIFEXITED(status) && WEXITSTATUS(status) == 0;
                break;
            }
            if (result < 0 && errno != EINTR) {
                success = success && errno == ECHILD;
                break;
            }
            if (OwnerIPC::Clock::now() >= deadline && result == 0) {
                kill(child, SIGKILL);
                while (waitpid(child, nullptr, 0) < 0 && errno == EINTR) {}
                success = false;
                break;
            }
            poll(nullptr, 0, 1);
        }
        if (success) return sockets[0];
        close(sockets[0]);
        return -1;
    }

    bool TryCopy(WindowHandle* handle, DataInterchange* data, bool persistent, int& lifetimeFd) {
        {
            DataControlClipboard clipboard;
            if (!Open(clipboard, persistent ? "copy-persist" : "copy")) return false;
        }
        std::string pathError;
        const auto path = OwnerPath(pathError);
        if (path.empty()) {
            Diagnostic("Native Wayland clipboard copy unavailable: " + pathError);
            return false;
        }
        std::vector<std::string> names;
        for (auto* node = DataInterchange_FormatEnum(data); node; node = DataInterchange_FormatEnumNext(node)) {
            utf8_string_struct format;
            DataInterchange_FormatEnumText(node, &format);
            if (format.c_str && *format.c_str) names.emplace_back(format.c_str);
        }

        auto fail = [&](const std::string& reason) {
            handleDataInterchangeError(handle, data, "Native Wayland clipboard copy failed: " + reason);
            return true;
        };
        if (names.empty() || names.size() > OwnerIPC::MaxFormats) return fail("invalid number of clipboard formats");

        std::vector<Representation> payloads;
        size_t total = 0;
        for (const auto& name : names) {
            if (name.size() > OwnerIPC::MaxMime) return fail("clipboard MIME name is too long");
            const bool files = name == "text/file-uri";
            const std::string mime = files ? "text/uri-list" : name;
            if (std::any_of(payloads.begin(), payloads.end(),
                    [&](const auto& entry) { return entry.mime == mime; })) continue;
            if (data->provide_chosen) {
                data->selected_format = nullptr;
                data->provide_chosen(data, name.c_str());
            }
            if (!data->selected_format.c_str || name != data->selected_format.c_str || !data->selected_data)
                return fail("provider supplied no data for " + name);
            const auto size = data->selected_size;
            if (size > OwnerIPC::MaxBytes - total) return fail("clipboard payload exceeds size limit");
            const auto* bytes = static_cast<const uint8_t*>(data->selected_data);
            Representation item{mime, {}};
            if (files) {
                const auto uris = LocalPathsToUriList(reinterpret_cast<const char*>(bytes), size);
                if (uris.size() > OwnerIPC::MaxBytes - total) return fail("clipboard payload exceeds size limit");
                item.bytes.assign(uris.begin(), uris.end());
            } else {
                item.bytes.assign(bytes, bytes + size);
            }
            total += item.bytes.size();
            payloads.push_back(std::move(item));
        }

        if (!handle->crystal_window || handle->crystal_window->is_closed)
            return fail("the source window closed during clipboard publication");
        const int owner = StartOwner(path, persistent, payloads);
        if (owner < 0) return fail("clipboard owner did not confirm publication");
        if (lifetimeFd >= 0) close(std::exchange(lifetimeFd, -1));
        if (persistent) close(owner);
        else lifetimeFd = owner;
        Diagnostic(persistent ? "Clipboard backend: Wayland (native data control) operation=copy-persist" :
                                "Clipboard backend: Wayland (native data control) operation=copy");
        return true;
    }

    bool TryClear() {
        DataControlClipboard clipboard;
        if (!Open(clipboard, "clear")) return false;
        Diagnostic("Clipboard backend: Wayland (native data control) operation=clear");
        if (!clipboard.Clear()) handleDataInterchangeError(nullptr, nullptr, clipboard.Error());
        return true;
    }
}
