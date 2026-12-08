#include "DataControlClipboard.h"
#include "ClipboardOwnerIPC.h"

#include <algorithm>
#include <cerrno>
#include <fcntl.h>
#include <unistd.h>

namespace NewAge::Wayland {
    using Clock = DataControlConnection::Clock;
    static constexpr auto transferTimeout = std::chrono::seconds(5);

    DataControlClipboard::~DataControlClipboard() {
        for (const auto& transfer : transfers) close(transfer.fd);
        connection.Destroy(source, 1);
        connection.Destroy(selection, 1);
        connection.Destroy(pending, 1);
    }

    bool DataControlClipboard::Open() {
        if (!connection.Open()) return false;
        static struct {
            decltype(&Offer) offer;
            decltype(&Selection) selection;
            decltype(&Finished) finished;
            decltype(&Primary) primary;
        } listener{Offer, Selection, Finished, Primary};
        if (connection.api.listen(connection.device, reinterpret_cast<void (**)(void)>(&listener), this) < 0) {
            connection.error = "Wayland clipboard device listener setup failed";
            return false;
        }
        return connection.Sync();
    }

    void DataControlClipboard::Offer(void* context, wl_proxy*, wl_proxy* offer) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        self.connection.Destroy(self.pending, 1);
        self.pending = offer;
        self.pendingFormats.clear();
        static struct { decltype(&Mime) mime; } listener{Mime};
        if (self.connection.api.listen(offer, reinterpret_cast<void (**)(void)>(&listener), context) < 0)
            self.connection.error = "Wayland clipboard offer listener setup failed";
    }

    void DataControlClipboard::Mime(void* context, wl_proxy*, const char* mime) {
        static_cast<DataControlClipboard*>(context)->pendingFormats.emplace_back(mime);
    }

    void DataControlClipboard::Selection(void* context, wl_proxy*, wl_proxy* offer) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        ++self.selectionVersion;
        self.connection.Destroy(self.selection, 1);
        self.formats.clear();
        if (offer && offer == self.pending) {
            self.selection = offer;
            self.pending = nullptr;
            self.formats.swap(self.pendingFormats);
        }
    }

    void DataControlClipboard::Primary(void* context, wl_proxy*, wl_proxy* offer) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        if (offer && offer == self.pending) self.connection.Destroy(self.pending, 1);
    }

    void DataControlClipboard::Finished(void* context, wl_proxy*) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        self.connection.error = "Wayland data control device finished";
    }

    bool DataControlClipboard::Clear() {
        connection.api.marshal(connection.device, 0, nullptr, 1, 0, nullptr);
        return connection.Sync();
    }

    bool DataControlClipboard::Receive(const std::string& mime, std::vector<uint8_t>& bytes) {
        operationError.clear();
        const auto selectionAtDiscovery = selectionVersion;
        if (!connection.Sync()) return false;
        if (selectionAtDiscovery != selectionVersion || !selection ||
            std::find(formats.begin(), formats.end(), mime) == formats.end()) {
            operationError = "Wayland selection changed or no longer offers " + mime;
            return false;
        }
        int pipe[2];
        if (pipe2(pipe, O_CLOEXEC) < 0) {
            operationError = "Could not open Wayland clipboard transfer pipe";
            return false;
        }
        if (fcntl(pipe[0], F_SETFL, O_NONBLOCK) < 0) {
            close(pipe[0]);
            close(pipe[1]);
            operationError = "Could not configure Wayland clipboard transfer pipe";
            return false;
        }
        connection.api.marshal(selection, 0, nullptr, 1, 0, mime.c_str(), pipe[1]);
        close(pipe[1]);
        pollfd fds[] = {{}, {pipe[0], POLLIN, 0}};
        const auto deadline = Clock::now() + transferTimeout;
        bool complete = false;
        while (Clock::now() < deadline) {
            const auto remaining = std::chrono::ceil<std::chrono::milliseconds>(deadline - Clock::now());
            if (connection.Poll(fds, 2, remaining.count()) <= 0) break;
            if (!fds[1].revents) continue;
            uint8_t chunk[16384];
            const auto count = read(pipe[0], chunk, sizeof(chunk));
            if (count == 0) {
                complete = true;
                break;
            }
            if (count < 0) {
                if (errno == EINTR || errno == EAGAIN) continue;
                break;
            }
            if (bytes.size() + count > OwnerIPC::MaxBytes) break;
            bytes.insert(bytes.end(), chunk, chunk + count);
        }
        close(pipe[0]);
        if (!complete) {
            bytes.clear();
            operationError = "Wayland clipboard transfer timed out or failed";
        }
        return complete;
    }

    bool DataControlClipboard::Publish(std::vector<Representation> contents) {
        payloads = std::move(contents);
        auto& api = connection.api;
        source = api.marshal(connection.manager, 0, &connection.protocol->source, 1, 0, nullptr);
        static struct {
            decltype(&Send) send;
            decltype(&Cancel) cancel;
        } listener{Send, Cancel};
        if (!source || api.listen(source, reinterpret_cast<void (**)(void)>(&listener), this) < 0) {
            connection.error = "Wayland clipboard source setup failed";
            return false;
        }
        for (const auto& entry : payloads) api.marshal(source, 0, nullptr, 1, 0, entry.mime.c_str());
        api.marshal(connection.device, 0, nullptr, 1, 0, source);
        if (!connection.Sync()) return false;
        if (!source) operationError = "Wayland clipboard source was replaced during publication";
        return source != nullptr;
    }

    void DataControlClipboard::Send(void* context, wl_proxy*, const char* mime, int fd) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        const auto entry = std::find_if(self.payloads.begin(), self.payloads.end(),
            [mime](const auto& item) { return item.mime == mime; });
        const int flags = fcntl(fd, F_GETFL);
        if (entry == self.payloads.end() || entry->bytes.empty() || self.transfers.size() >= 64 ||
            flags < 0 || fcntl(fd, F_SETFL, flags | O_NONBLOCK) < 0) {
            close(fd);
            return;
        }
        self.transfers.push_back({fd, static_cast<size_t>(entry - self.payloads.begin()), 0,
                                  Clock::now() + transferTimeout});
    }

    void DataControlClipboard::Cancel(void* context, wl_proxy*) {
        auto& self = *static_cast<DataControlClipboard*>(context);
        self.connection.Destroy(self.source, 1);
    }

    bool DataControlClipboard::Serve(int lifetimeFd) {
        while (source || !transfers.empty()) {
            std::vector<pollfd> fds{{}, {lifetimeFd, POLLIN, 0}};
            auto deadline = Clock::time_point::max();
            for (const auto& transfer : transfers) {
                fds.push_back({transfer.fd, POLLOUT, 0});
                deadline = std::min(deadline, transfer.deadline);
            }
            const auto now = Clock::now();
            const int timeout = transfers.empty() ? -1 :
                std::max<int64_t>(0, std::chrono::ceil<std::chrono::milliseconds>(deadline - now).count());
            if (connection.Poll(fds.data(), fds.size(), timeout) < 0) return false;
            if (fds[1].revents) break;
            for (size_t index = fds.size() - 2; index > 0; --index) {
                auto& transfer = transfers[index - 1];
                const auto& bytes = payloads[transfer.representation].bytes;
                const auto events = fds[index + 1].revents;
                bool done = Clock::now() >= transfer.deadline || (events & (POLLERR | POLLHUP | POLLNVAL));
                if (!done && (events & POLLOUT)) {
                    const auto remaining = std::min<size_t>(bytes.size() - transfer.offset, 65536);
                    const auto count = write(transfer.fd, bytes.data() + transfer.offset, remaining);
                    if (count > 0) transfer.offset += count;
                    done = transfer.offset == bytes.size() ||
                        (count < 0 && errno != EINTR && errno != EAGAIN);
                }
                if (done) {
                    close(transfer.fd);
                    transfers.erase(transfers.begin() + index - 1);
                }
            }
        }
        return true;
    }
}
