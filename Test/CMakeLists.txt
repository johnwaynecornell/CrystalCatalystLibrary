 cmake_minimum_required(VERSION 3.25)

 set(CMAKE_CXX_STANDARD 17)

 include( "$ENV{NewAge}/include/JWCEssentials/JWCEssentials.cmake")

 add_executable(test_client
         test_client.cpp
 )

 add_executable(test_multi_thread
         test_multi_thread.cpp
 )

 add_executable(test_data_interchange
         test_data_interchange.cpp
 )

 add_executable(test_window_lifecycle
         test_window_lifecycle.cpp
 )

 find_library(LIBJWCEssentials JWCEssentials)
 find_package(Threads)

 target_link_libraries(test_client PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials})
 target_link_libraries(test_multi_thread PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials} ${CMAKE_THREAD_LIBS_INIT})
 target_link_libraries(test_data_interchange PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials} ${CMAKE_THREAD_LIBS_INIT})
 target_link_libraries(test_window_lifecycle PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials} ${CMAKE_THREAD_LIBS_INIT})

 add_executable(test_clipboard_persistence test_clipboard_persistence.cpp)
 target_link_libraries(test_clipboard_persistence PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials})
 # Assertions are the native regression contract, including Release builds.
 if(MSVC)
     target_compile_options(test_clipboard_persistence PRIVATE /UNDEBUG)
     target_compile_options(test_data_interchange PRIVATE /UNDEBUG)
 else()
     target_compile_options(test_clipboard_persistence PRIVATE -UNDEBUG)
     target_compile_options(test_data_interchange PRIVATE -UNDEBUG)
 endif()

 file(READ "${CMAKE_CURRENT_SOURCE_DIR}/../Project/CrystalCatalystLibrary.net/CrystalCatalystLibrary.net/KeyCode.cs" MANAGED_KEYCODE_CONTRACT)
 set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS
     "${CMAKE_CURRENT_SOURCE_DIR}/../Project/CrystalCatalystLibrary.net/CrystalCatalystLibrary.net/KeyCode.cs")
 configure_file(keycode_contract.h.in keycode_contract.h @ONLY)
 add_executable(test_keycodes test_keycodes.cpp)
 target_include_directories(test_keycodes PRIVATE "${CMAKE_CURRENT_BINARY_DIR}")
 target_link_libraries(test_keycodes PUBLIC CrystalCatalystLibrary ${LIBJWCEssentials})
 if(MSVC)
     target_compile_options(test_keycodes PRIVATE /UNDEBUG)
 else()
     target_compile_options(test_keycodes PRIVATE -UNDEBUG)
 endif()

 add_executable(test_resize_debouncer test_resize_debouncer.cpp)
 if(MSVC)
     target_compile_options(test_resize_debouncer PRIVATE /UNDEBUG)
 else()
     target_compile_options(test_resize_debouncer PRIVATE -UNDEBUG)
 endif()

 if(CRYSTAL_PLATFORM STREQUAL "Linux")
     add_executable(test_x11_resize_policy test_x11_resize_policy.cpp)
     target_link_libraries(test_x11_resize_policy PRIVATE CrystalCatalystLibrary ${CMAKE_THREAD_LIBS_INIT})
     target_compile_options(test_x11_resize_policy PRIVATE -UNDEBUG)
     add_executable(test_x11_resize_queue test_x11_resize_queue.cpp)
     target_link_libraries(test_x11_resize_queue PRIVATE CrystalCatalystLibrary)
     target_compile_options(test_x11_resize_queue PRIVATE -UNDEBUG)
 endif()

 add_library(dynamic_library_fixture SHARED dynamic_library_fixture.cpp)
 add_executable(test_dynamic_library test_dynamic_library.cpp ../Platform/DynamicLibrary.cpp)
 add_dependencies(test_dynamic_library dynamic_library_fixture)
 target_link_libraries(test_dynamic_library PRIVATE ${CMAKE_DL_LIBS})
 if(MSVC)
     target_compile_options(test_dynamic_library PRIVATE /UNDEBUG)
 else()
     target_compile_options(test_dynamic_library PRIVATE -UNDEBUG)
 endif()

 if(CRYSTAL_PLATFORM STREQUAL "Linux")
     add_executable(test_wayland_data_control
         test_wayland_data_control.cpp
         ../Platform/DynamicLibrary.cpp
         ../Platform/Linux/Wayland/WaylandClientAPI.cpp
         ../Platform/Linux/Wayland/DataControlConnection.cpp)
     target_link_libraries(test_wayland_data_control PRIVATE ${CMAKE_DL_LIBS})
 endif()

 foreach(regression IN ITEMS test_keycodes test_resize_debouncer)
     register_native_test(NAME "${regression}" TARGET "${regression}" LABELS unit TIMEOUT 30)
 endforeach()
 register_native_test(NAME test_dynamic_library TARGET test_dynamic_library
     ARGS "$<TARGET_FILE:dynamic_library_fixture>" LABELS unit dynamic-library TIMEOUT 30)
 register_native_test(NAME data_interchange_common TARGET test_data_interchange
     ARGS --common LABELS unit clipboard TIMEOUT 30)

 option(CRYSTAL_DESKTOP_TESTS "Register tests requiring an isolated desktop session" OFF)
 if(CRYSTAL_PLATFORM STREQUAL "Linux")
     register_native_test(NAME test_clipboard_persistence TARGET test_clipboard_persistence
         LABELS unit clipboard TIMEOUT 30)
 endif()
 if(CRYSTAL_DESKTOP_TESTS)
     if(WIN32)
         register_native_test(NAME test_clipboard_persistence TARGET test_clipboard_persistence
             LABELS desktop clipboard INTERACTIVE SERIAL TIMEOUT 60)
     endif()
     if(MSVC)
         target_compile_options(test_window_lifecycle PRIVATE /UNDEBUG)
     else()
         target_compile_options(test_window_lifecycle PRIVATE -UNDEBUG)
     endif()
     register_native_test(NAME test_window_lifecycle TARGET test_window_lifecycle
         LABELS desktop INTERACTIVE SERIAL TIMEOUT 90)
     if(CRYSTAL_PLATFORM STREQUAL "Linux")
         foreach(regression IN ITEMS test_x11_resize_policy test_x11_resize_queue)
             register_native_test(NAME "${regression}" TARGET "${regression}"
                 LABELS desktop x11 REQUIRES_ENVIRONMENT DISPLAY INTERACTIVE SERIAL TIMEOUT 60)
         endforeach()
         set(CRYSTAL_CLIPBOARD_TEST_BACKEND "" CACHE STRING "Clipboard integration group: x11, wayland, or wayland-native")
         set(clipboard_test_environment DISPLAY)
         if(CRYSTAL_CLIPBOARD_TEST_BACKEND MATCHES "^wayland")
             list(APPEND clipboard_test_environment WAYLAND_DISPLAY XDG_RUNTIME_DIR)
         endif()
         if(CRYSTAL_CLIPBOARD_TEST_BACKEND MATCHES "^(x11|wayland|wayland-native)$")
             register_native_test(NAME "clipboard_${CRYSTAL_CLIPBOARD_TEST_BACKEND}" TARGET test_data_interchange
                 ARGS "--${CRYSTAL_CLIPBOARD_TEST_BACKEND}" LABELS desktop clipboard
                 REQUIRES_ENVIRONMENT ${clipboard_test_environment} INTERACTIVE SERIAL TIMEOUT 120)
         elseif(CRYSTAL_CLIPBOARD_TEST_BACKEND)
             message(FATAL_ERROR "Invalid CRYSTAL_CLIPBOARD_TEST_BACKEND")
         endif()
     endif()
 endif()
