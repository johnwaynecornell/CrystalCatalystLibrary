
#target_sources(CrystalCatalyst PUBLIC
#        Synchronization/CrystalSync.cpp
#        Synchronization/CrystalSync.h

#        Windowing/CrystalWindow.cpp
#        Windowing/CrystalWindow.h

#        Windowing/DragDrop.cpp
#        Windowing/DragDrop.h
#)

set(PLATFORM_SOURCES
        Platform/Linux/Platform.cpp
        Platform/Linux/Platform.h

        Platform/Linux/Synchronization/CrystalSync.cpp
        Platform/Linux/Synchronization/CrystalSync.h

        Platform/Linux/Windowing/CrystalWindow_X11.cpp
        Platform/Linux/Windowing/CrystalWindow_X11.h

        Platform/Linux/Windowing/Clipboard_X11.cpp
        Platform/Linux/Windowing/Clipboard_X11.h

        Platform/Linux/Windowing/Clipboard_Wayland.cpp
        Platform/Linux/Windowing/Clipboard_Wayland.h

        Platform/Linux/Windowing/FileUri_Linux.cpp
        Platform/Linux/Windowing/FileUri_Linux.h

        Platform/Linux/Windowing/DragDrop_X11.cpp
        Platform/Linux/Windowing/DragDrop_X11.h

        Platform/Linux/Windowing/DragProvide_X11.cpp
        Platform/Linux/Windowing/DragProvide_X11.h

        Platform/Linux/CrystalApplication_X11.cpp
        Platform/Linux/CrystalApplication_X11.h

        Platform/Linux/Fonts/Fonts.cpp
        Platform/Linux/Fonts/Fonts.h
)

set(WAYLAND_CLIPBOARD_SOURCES
        Platform/Linux/Wayland/WaylandClientAPI.cpp
        Platform/Linux/Wayland/DataControlConnection.cpp
        Platform/Linux/Wayland/DataControlClipboard.cpp
)
list(APPEND PLATFORM_SOURCES ${WAYLAND_CLIPBOARD_SOURCES}
        Platform/Linux/Windowing/Clipboard_WaylandNative.cpp)
add_executable(crystal-clipboard
        Platform/Linux/Wayland/ClipboardOwnerMain.cpp
        Platform/DynamicLibrary.cpp
        ${WAYLAND_CLIPBOARD_SOURCES})
# The native library resolves the helper relative to its loaded location.
# Mirror the shared-library layout even when a preset separates bin and lib.
get_target_property(clipboard_library_directory CrystalCatalystLibrary LIBRARY_OUTPUT_DIRECTORY)
if(clipboard_library_directory STREQUAL "clipboard_library_directory-NOTFOUND")
    set(clipboard_library_directory "${CMAKE_CURRENT_BINARY_DIR}")
endif()
set_property(TARGET crystal-clipboard PROPERTY RUNTIME_OUTPUT_DIRECTORY "${clipboard_library_directory}")
foreach(configuration IN ITEMS ${CMAKE_CONFIGURATION_TYPES} ${CMAKE_BUILD_TYPE})
    string(TOUPPER "${configuration}" configuration_upper)
    get_target_property(clipboard_library_directory CrystalCatalystLibrary
        "LIBRARY_OUTPUT_DIRECTORY_${configuration_upper}")
    if(clipboard_library_directory)
        set_property(TARGET crystal-clipboard PROPERTY
            "RUNTIME_OUTPUT_DIRECTORY_${configuration_upper}" "${clipboard_library_directory}")
    else()
        set_property(TARGET crystal-clipboard PROPERTY "RUNTIME_OUTPUT_DIRECTORY_${configuration_upper}")
    endif()
endforeach()
target_link_libraries(crystal-clipboard PRIVATE ${CMAKE_DL_LIBS})
add_dependencies(CrystalCatalystLibrary crystal-clipboard)

target_link_libraries(CrystalCatalystLibrary PUBLIC pthread X11 GL Xcursor)

#include_directories(${CMAKE_CURRENT_LIST_DIR})
