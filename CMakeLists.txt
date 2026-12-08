 cmake_minimum_required(VERSION 3.25)

set(CMAKE_CXX_STANDARD 17)

set(CRYSTAL_FUNDAMENTALS_VERSION_MAJOR 0)
set(CRYSTAL_FUNDAMENTALS_VERSION_MINOR 0)
set(CRYSTAL_FUNDAMENTALS_VERSION_BUILD 1)

project(CrystalCatalyst VERSION "${CRYSTAL_FUNDAMENTALS_VERSION_MAJOR}.${CRYSTAL_FUNDAMENTALS_VERSION_MINOR}.${CRYSTAL_FUNDAMENTALS_VERSION_BUILD}")
include(CTest)
include(PlatformConfig.cmake)

initPlatformConfig()
 include($ENV{NewAge}/include/JWCEssentials/JWCEssentials.cmake)

 add_library(CrystalCatalystLibrary SHARED)

 include(Platform/${CRYSTAL_PLATFORM}/Platform.cmake)

 # Linux consumers link the shared library. Propagating its implementation
 # would compile a second copy into each consumer and break module-relative lookup.
 set(CRYSTAL_SOURCE_SCOPE PUBLIC)
 if(CRYSTAL_PLATFORM STREQUAL "Linux")
     set(CRYSTAL_SOURCE_SCOPE PRIVATE)
 endif()
 target_sources(CrystalCatalystLibrary ${CRYSTAL_SOURCE_SCOPE}
         CrystalCatalystLibrary.cpp
         include/CrystalCatalystLibrary/CrystalCatalystLibrary.h

         Synchronization/CrystalSync.cpp
         include/CrystalCatalystLibrary/Synchronization/CrystalSync.h

         Windowing/CrystalWindow.cpp
         include/CrystalCatalystLibrary/Windowing/CrystalWindow.h

         Windowing/Pixels.cpp
         include/CrystalCatalystLibrary/Windowing/Pixels.h

         Windowing/DataInterchange.cpp
         include/CrystalCatalystLibrary/Windowing/DataInterchange.h

         Windowing/Clipboard.cpp
         include/CrystalCatalystLibrary/Windowing/Clipboard.h

         Windowing/DragDrop.cpp

         include/CrystalCatalystLibrary/Windowing/DragDrop.h
         Windowing/CrystalCatalyst_StockIcon.cpp

         Fonts/Fonts.cpp
         include/CrystalCatalystLibrary/Fonts.h

         Application.cpp
         include/CrystalCatalystLibrary/Application.h

         Platform.cpp
         Platform/DynamicLibrary.cpp
         include/CrystalCatalystLibrary/Platform.h

     ${PLATFORM_SOURCES})

 add_definitions(-DBUILD_CRYSTALCATALYSTLIBRARY)

#set_target_output(CrystalCatalystLibrary ${CRYSTAL_FUNDAMENTALS_VERSION_MAJOR} ${CRYSTAL_FUNDAMENTALS_VERSION_MINOR} ${CRYSTAL_FUNDAMENTALS_VERSION_BUILD})

 newage_configure_native_paths(CrystalCatalystLibrary)

 find_library(LIBJWCEssentials JWCEssentials)
target_link_libraries(CrystalCatalystLibrary PUBLIC ${LIBJWCEssentials})
target_link_libraries(CrystalCatalystLibrary PRIVATE ${CMAKE_DL_LIBS})

add_subdirectory(Test)
add_subdirectory(Tools/clipboard_html)

shuttle(CrystalCatalystLibrary lib)
if(TARGET crystal-clipboard)
    # Stage the owner beside the Linux shared library in the same NewAge lane.
    shuttle(crystal-clipboard lib)
endif()
 