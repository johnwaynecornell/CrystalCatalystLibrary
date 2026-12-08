#include "DynamicLibrary.h"

#include <utility>
#include <string_view>
#ifdef _WIN32
#include <windows.h>
#else
#include <dlfcn.h>
#endif

namespace NewAge {
    DynamicLibrary::~DynamicLibrary() { Unload(); }

    DynamicLibrary::DynamicLibrary(DynamicLibrary&& other) noexcept
        : handle(std::exchange(other.handle, nullptr)), error(std::move(other.error)) {}

    DynamicLibrary& DynamicLibrary::operator=(DynamicLibrary&& other) noexcept {
        if (this != &other) {
            Unload();
            handle = std::exchange(other.handle, nullptr);
            error = std::move(other.error);
        }
        return *this;
    }

    bool DynamicLibrary::Load(const char* path) {
        if (!path || !*path) {
            error = "Library path is empty";
            return false;
        }
#ifdef _WIN32
        const int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path, -1, nullptr, 0);
        if (!length) {
            error = "UTF-8 library path conversion failed (" + std::to_string(GetLastError()) + ")";
            return false;
        }
        std::wstring wide(length, L'\0');
        MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path, -1, wide.data(), length);
        const bool hasPath = wide.find_first_of(L"/\\:") != std::wstring::npos;
        // LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR requires a fully qualified path.
        const DWORD flags = LOAD_LIBRARY_SEARCH_DEFAULT_DIRS |
            (hasPath ? LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR : 0);
        void* loaded = LoadLibraryExW(wide.c_str(), nullptr, flags);
        if (!loaded) error = "LoadLibraryExW failed (" + std::to_string(GetLastError()) + ")";
#else
        if (path[0] != '/' && std::string_view(path).find('/') != std::string_view::npos) {
            error = "Library paths with directory components must be absolute";
            return false;
        }
        void* loaded = dlopen(path, RTLD_NOW | RTLD_LOCAL);
        if (!loaded) {
            const char* details = dlerror();
            error = details ? details : "dlopen failed";
        }
#endif
        if (!loaded) return false;
        Unload();
        handle = loaded;
        return true;
    }

    void DynamicLibrary::Unload() noexcept {
        if (handle) {
#ifdef _WIN32
            FreeLibrary(static_cast<HMODULE>(handle));
#else
            dlclose(handle);
#endif
            handle = nullptr;
        }
        error.clear();
    }

    void* DynamicLibrary::GetSymbol(const char* name) {
        if (!handle || !name || !*name) {
            error = "Symbol lookup requires a loaded library and a symbol name";
            return nullptr;
        }
        error.clear();
#ifdef _WIN32
        auto address = GetProcAddress(static_cast<HMODULE>(handle), name);
        if (!address) error = "GetProcAddress failed (" + std::to_string(GetLastError()) + ")";
        return reinterpret_cast<void*>(address);
#else
        dlerror();
        void* address = dlsym(handle, name);
        if (const char* details = dlerror()) {
            error = details;
            return nullptr;
        }
        return address;
#endif
    }
}
