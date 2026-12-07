// MIT License
// Copyright (c) 2024 John W. Cornell
// See LICENSE file in the project root for full license information.
#ifndef CRYSTALCATALYST_RESIZE_DEBOUNCER_H
#define CRYSTALCATALYST_RESIZE_DEBOUNCER_H

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <limits>
#include <optional>
#include <stdexcept>

namespace NewAge {
    // Time values are seconds from the caller's monotonic clock.
    class ResizeDebouncer {
    public:
        struct Size {
            int32_t width;
            int32_t height;

            bool operator==(Size other) const {
                return width == other.width && height == other.height;
            }
        };

        ResizeDebouncer(double quietPeriod, double timeout)
            : quietPeriod(quietPeriod), timeout(timeout) {
            if (!std::isfinite(quietPeriod) || quietPeriod < 0 ||
                !std::isfinite(timeout) || timeout < 0)
                throw std::invalid_argument("Resize intervals must be finite and nonnegative.");
        }

        void Submit(Size size, double timeSeconds) {
            if (pending && *pending == size) return;
            if (!pending)
                limit = timeout == 0 ? std::numeric_limits<double>::infinity() : timeSeconds + timeout;
            pending = size;
            deadline = std::min(timeSeconds + quietPeriod, limit);
        }

        bool HasPending() const { return pending.has_value(); }
        std::optional<double> Deadline() const {
            return pending ? std::optional<double>(deadline) : std::nullopt;
        }

        std::optional<Size> Poll(double timeSeconds) {
            return pending && timeSeconds >= deadline ? Flush() : std::nullopt;
        }

        std::optional<Size> Flush() {
            auto size = pending;
            Cancel();
            return size;
        }

        void Cancel() { pending.reset(); }

    private:
        double quietPeriod;
        double timeout;
        double limit = 0;
        double deadline = 0;
        std::optional<Size> pending;
    };
}

#endif
