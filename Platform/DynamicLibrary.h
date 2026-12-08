#pragma once

#include <string>
#include <type_traits>

namespace NewAge {
    // A resolved address is borrowed until the owning library is unloaded.
    class DynamicLibrary {
    public:
        DynamicLibrary() = default;
        ~DynamicLibrary();
        DynamicLibrary(const DynamicLibrary&) = delete;
        DynamicLibrary& operator=(const DynamicLibrary&) = delete;
        DynamicLibrary(DynamicLibrary&& other) noexcept;
        DynamicLibrary& operator=(DynamicLibrary&& other) noexcept;

        // A failed load leaves the previous library intact.
        bool Load(const char* utf8Path);
        void Unload() noexcept;
        bool IsLoaded() const noexcept { return handle != nullptr; }
        void* GetSymbol(const char* name);
        const std::string& Error() const noexcept { return error; }

        template<typename T>
        T GetFunction(const char* name) {
            static_assert(std::is_pointer_v<T> && std::is_function_v<std::remove_pointer_t<T>>);
            return reinterpret_cast<T>(GetSymbol(name));
        }

    private:
        void* handle = nullptr;
        std::string error;
    };
}
