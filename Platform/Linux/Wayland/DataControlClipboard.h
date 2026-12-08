#pragma once

#include "DataControlConnection.h"

#include <cstdint>
#include <vector>

namespace NewAge::Wayland {
    struct Representation {
        std::string mime;
        std::vector<uint8_t> bytes;
    };

    class DataControlClipboard {
    public:
        ~DataControlClipboard();
        bool Open();
        bool Clear();
        bool Receive(const std::string& mime, std::vector<uint8_t>& bytes);
        bool Publish(std::vector<Representation> contents);
        bool Serve(int lifetimeFd);
        const std::vector<std::string>& Formats() const { return formats; }
        const std::string& Error() const { return connection.error.empty() ? operationError : connection.error; }

    private:
        struct Transfer {
            int fd;
            size_t representation;
            size_t offset;
            DataControlConnection::Clock::time_point deadline;
        };

        static void Offer(void*, wl_proxy*, wl_proxy*);
        static void Mime(void*, wl_proxy*, const char*);
        static void Selection(void*, wl_proxy*, wl_proxy*);
        static void Primary(void*, wl_proxy*, wl_proxy*);
        static void Finished(void*, wl_proxy*);
        static void Send(void*, wl_proxy*, const char*, int);
        static void Cancel(void*, wl_proxy*);

        DataControlConnection connection;
        wl_proxy* pending = nullptr;
        wl_proxy* selection = nullptr;
        wl_proxy* source = nullptr;
        uint64_t selectionVersion = 0;
        std::string operationError;
        std::vector<std::string> pendingFormats;
        std::vector<std::string> formats;
        std::vector<Representation> payloads;
        std::vector<Transfer> transfers;
    };
}
