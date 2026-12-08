#include "../Platform/DynamicLibrary.h"
#include <cassert>
#include <iostream>
#include <string_view>
#include <utility>

int main(int argc, char** argv) {
    constexpr auto usage = "Usage: test_dynamic_library <absolute-path-to-fixture-library>\n";
    if (argc != 2) {
        std::cerr << usage;
        return 2;
    }
    const std::string_view argument = argv[1];
    if (argument == "--help" || argument == "-h") {
        std::cout << usage;
        return 0;
    }

    NewAge::DynamicLibrary library;
    assert(!library.IsLoaded());
    assert(!library.Load("crystal_missing_library_21c81"));
    assert(!library.Error().empty());
    assert(library.Load(argv[1]));
    assert(library.Error().empty());
    assert(!library.GetSymbol("crystal_missing_symbol"));
    assert(!library.Error().empty());
    assert(!library.Load("crystal_missing_library_21c81"));
    auto function = library.GetFunction<int(*)()>("crystal_library_test_value");
    assert(function && function() == 42 && library.Error().empty());
    NewAge::DynamicLibrary moved(std::move(library));
    assert(!library.IsLoaded() && moved.IsLoaded());
    assert(library.Load(argv[1]));
    library = std::move(moved);
    assert(!moved.IsLoaded() && library.IsLoaded());
    assert(function() == 42);
    for (int count = 0; count < 3; ++count) {
        library.Unload();
        assert(!library.IsLoaded());
        assert(!library.GetSymbol("crystal_library_test_value"));
        assert(library.Load(argv[1]));
    }
}
