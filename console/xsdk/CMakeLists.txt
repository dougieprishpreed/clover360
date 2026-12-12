# Clover360's Xbox 360 build on the open xSDK (github.com/xenosworks/xsdk)
# and vulkan4xenon. console/xsdk/build.sh writes the shaders and configures
# this with xsdk's toolchain file.
cmake_minimum_required(VERSION 3.22)
project(clover360 C CXX ASM)

if(NOT XSDK)
    message(FATAL_ERROR "Configure with -DCMAKE_TOOLCHAIN_FILE=<xsdk>/cmake/xsdk.cmake")
endif()

set(VULKAN4XENON "" CACHE PATH "vulkan4xenon checkout, with build/libvulkan4xenon.a built")
set(U360_SHADERS "" CACHE PATH "the shaders' folder: u360_shaders.c/.h (build.sh)")
set(U360_PLAYER_C "" CACHE PATH "the translated player (work/managed/c, tools/build_managed.py --stage wasm,c)")
set(U360_RUNTIME "" CACHE PATH "the wasm runtime and w2c2 headers: a Spire360 checkout")
set(U360_GIT_COMMIT "" CACHE STRING "Source commit for the log's first line")
set(U360_TITLE_ID "0x434C3630" CACHE STRING "The XEX's title ID ('CL60')")

get_filename_component(CONSOLE "${CMAKE_CURRENT_LIST_DIR}/.." ABSOLUTE)

# A title runs in 32-bit mode, where a record form sets CR0 from its result's
# low word: GCC's record forms of 64-bit values get a 64-bit compare after
# them (record_forms.py; a change to it needs a clean build).
set(CMAKE_C_COMPILER_LAUNCHER python3 "${CMAKE_CURRENT_LIST_DIR}/record_forms.py")
set(CMAKE_CXX_COMPILER_LAUNCHER python3 "${CMAKE_CURRENT_LIST_DIR}/record_forms.py")

# char is signed and no strict aliasing (w2c2's C expects both); no fused
# multiply-adds, so floats match the PC build's. No counted loops (bdnz):
# GCC 15.3 gets the check that sets the count register to 1 wrong for some
# loops it turns into one, so RhBulkMoveWithWriteBarrier copied one 32-byte
# block where the loop needed three (string-keyed dictionaries lost entries
# when they grew) and gc_heap::compact_plug moved too little (the thirty-fifth
# run; the memory base hoist exposed both, and the plain build has the same
# kind of check in about 220 functions).
set(COMMON_FLAGS -O2 -fsigned-char -fno-strict-aliasing -ffp-contract=off -ffunction-sections -fdata-sections
    -fno-branch-count-reg)

# The translated player and its runtime (w2c2's C, the wasm runtime on xsdk's
# POSIX calls), started by u360_imports.c.
file(GLOB PLAYER_SOURCES "${U360_PLAYER_C}/*.c")
add_library(u360_player STATIC ${PLAYER_SOURCES}
    "${U360_RUNTIME}/runtime/src/srt_core.c" "${U360_RUNTIME}/runtime/src/srt_wasi.c"
    "${U360_RUNTIME}/runtime/src/srt_wasi_p2.c" "${U360_RUNTIME}/runtime/src/srt_plat_posix.c"
    "${CONSOLE}/u360_imports.c" "${CONSOLE}/u360_ogg.c" "${CONSOLE}/u360_pack.c")
# console/w2c2/w2c2_base.h comes first: Spire360's copy with 64-bit memory
# accesses as two 32-bit ones.
target_include_directories(u360_player PRIVATE "${CONSOLE}/w2c2"
    "${U360_RUNTIME}/runtime/include" "${U360_RUNTIME}/runtime/src" "${U360_RUNTIME}/third_party/w2c2/w2c2"
    "${U360_PLAYER_C}" "${CONSOLE}")
target_compile_definitions(u360_player PRIVATE W2C2_HOST_MEMORY)
# No unwind tables for the C: nothing unwinds through it (the runtime traps with longjmp; an uncaught
# exception ends the title either way), and they were 10 MB of the image the console keeps in memory.
target_compile_options(u360_player PRIVATE ${COMMON_FLAGS} -std=gnu99 -w -fno-asynchronous-unwind-tables -fno-unwind-tables)
# The functions that rarely run (the C stage's split with --cold-os: tools/hot_functions.py's list of those sampled
# over every level, the rest in <file>_cold.c) compiled for size: 12-16% smaller, the console keeping all code
# resident. Off by default: the first build with it stopped at start-up on the console (hw31).
file(GLOB PLAYER_COLD "${U360_PLAYER_C}/*_cold.c")
set(U360_COLD_OPTIONS "-Os" CACHE STRING "the rarely-run files' options (build.sh: U360_COLD_OPTIONS)")
set_source_files_properties(${PLAYER_COLD} PROPERTIES COMPILE_OPTIONS "${U360_COLD_OPTIONS}")

add_executable(clover360 "${CONSOLE}/xsdk/main.cpp" "${CONSOLE}/xsdk/big_alloc.c" "${CONSOLE}/xsdk/probe64.c"
    "${CONSOLE}/xsdk/probe64_raw.S" "${U360_SHADERS}/u360_shaders.c")
target_include_directories(clover360 PRIVATE "${CONSOLE}" "${U360_SHADERS}")
target_include_directories(clover360 SYSTEM PRIVATE
    "${VULKAN4XENON}/include" "${VULKAN4XENON}/third_party/vulkan-headers/include")
target_compile_options(clover360 PRIVATE ${COMMON_FLAGS})
set_source_files_properties("${CONSOLE}/xsdk/main.cpp" PROPERTIES COMPILE_OPTIONS
    "-std=gnu++11;-Wall;-Wextra;-Wno-unused-parameter;-Wno-missing-field-initializers;-Wno-unused-function")
set_source_files_properties("${U360_SHADERS}/u360_shaders.c" PROPERTIES COMPILE_OPTIONS "-std=gnu99;-w")
set_source_files_properties("${CONSOLE}/xsdk/big_alloc.c" "${CONSOLE}/xsdk/probe64.c" PROPERTIES COMPILE_OPTIONS
    "-std=gnu99;-Wall;-Wextra")
if(U360_GIT_COMMIT)
    target_compile_definitions(clover360 PRIVATE U360_GIT_COMMIT="${U360_GIT_COMMIT}")
endif()
# The 64-bit test build (build.sh with U360_TEST64=1: clover360_test.xex): its own log, the player started
# with --test64 (Test64.cs logs every result and stops before the saves).
# The release build (build.sh with U360_RELEASE=1, tools/build_console.py --stage xsdk --release): quiet by default, no
# diagnostic lines, no development switch files. Only main.cpp and u360_imports.c see it (the player's C is the same).
option(U360_RELEASE "the release build" OFF)
if(U360_RELEASE)
    target_compile_definitions(clover360 PRIVATE U360_RELEASE)
    set_source_files_properties("${CONSOLE}/u360_imports.c" PROPERTIES COMPILE_DEFINITIONS U360_RELEASE)
endif()
option(U360_TEST64 "the 64-bit test build" OFF)
set(U360_TEST_NAME "clover360_test" CACHE STRING "the test build's name: its .xex and .txt log")
if(U360_TEST64)
    target_compile_definitions(clover360 PRIVATE U360_TEST64 U360_TEST_NAME="${U360_TEST_NAME}")
endif()

# The hot code first (isaac360's layout, xsdk-far-branch-stubs): xsdk's linker script with the frame's code ahead of
# the rest of .text: main.cpp, the wasm runtime and glue, the player's -O2 files (the hot list's functions: the C
# stage moves the rarely-run ones to the *_cold.c twins), vulkan4xenon, then the C libraries (newlib's software
# floorf and the like, memset, the SDK's locks). In the plain order the hot 6 MB lay spread over 84 MB of .text
# among the cold files, and 21,341 calls from it went through ld's far-branch stubs (lis, addi, mtctr, bctr), 327,561
# in all (bd232c6's map). U360_HOT_FIRST=OFF: the plain order.
option(U360_HOT_FIRST "link the hot code ahead of the rest of .text" ON)
if(U360_HOT_FIRST)
    set(XSDK_LD "${XSDK_ROOT}/src/xsdk.ld")
    set(TEXT_RULE "*(.text .text.*)")
    file(READ "${XSDK_LD}" LD_TEXT)
    string(FIND "${LD_TEXT}" "${TEXT_RULE}" TEXT_AT)
    string(FIND "${LD_TEXT}" "${TEXT_RULE}" TEXT_LAST REVERSE)
    if(TEXT_AT EQUAL -1 OR NOT TEXT_AT EQUAL TEXT_LAST)
        message(FATAL_ERROR "${XSDK_LD}: not one ${TEXT_RULE} for the hot code to go before")
    endif()
    set(HOT_RULES "/* clover360: the hot code first (console/xsdk/CMakeLists.txt) */\n")
    string(APPEND HOT_RULES "\t\t*clover360.dir/*(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libu360_player.a:srt_*(.text .text.*)\n\t\t*libu360_player.a:u360_*(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libu360_player.a:player_stubs*(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libu360_player.a:m6_player.s??????????.c.obj(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libvulkan4xenon.a:*(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libm.a:*(.text .text.*)\n\t\t*libc.a:*(.text .text.*)\n\t\t*libgcc.a:*(.text .text.*)\n")
    string(APPEND HOT_RULES "\t\t*libstdc++.a:*(.text .text.*)\n\t\t*libsupc++.a:*(.text .text.*)\n\t\t*libxsdk.a:*(.text .text.*)\n")
    string(REPLACE "${TEXT_RULE}" "${HOT_RULES}\t\t${TEXT_RULE}" LD_TEXT "${LD_TEXT}")
    file(WRITE "${CMAKE_CURRENT_BINARY_DIR}/clover360.ld" "${LD_TEXT}")
    set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${XSDK_LD}")
    string(FIND "${CMAKE_EXE_LINKER_FLAGS}" "-T ${XSDK_LD}" LD_FLAG_AT)
    if(LD_FLAG_AT EQUAL -1)
        message(FATAL_ERROR "the link flags name no -T ${XSDK_LD} to replace: ${CMAKE_EXE_LINKER_FLAGS}")
    endif()
    string(REPLACE "-T ${XSDK_LD}" "-T ${CMAKE_CURRENT_BINARY_DIR}/clover360.ld" CMAKE_EXE_LINKER_FLAGS "${CMAKE_EXE_LINKER_FLAGS}")
    set_property(TARGET clover360 APPEND PROPERTY LINK_DEPENDS "${CMAKE_CURRENT_BINARY_DIR}/clover360.ld")
    message(STATUS "clover360: hot code linked first (${CMAKE_CURRENT_BINARY_DIR}/clover360.ld)")
endif()

target_link_libraries(clover360 PRIVATE u360_player "${VULKAN4XENON}/build/libvulkan4xenon.a")
set_property(TARGET clover360 APPEND PROPERTY LINK_DEPENDS "${VULKAN4XENON}/build/libvulkan4xenon.a")
target_link_options(clover360 PRIVATE "-Wl,--gc-sections,--no-warn-execstack,-Map,${CMAKE_CURRENT_BINARY_DIR}/clover360.map")
# Big blocks from the kernel's pages, given back whole (big_alloc.c).
target_link_options(clover360 PRIVATE "-Wl,--wrap=malloc,--wrap=free,--wrap=realloc,--wrap=calloc")
# The runtime's waits, sleeps and file calls pass through main.cpp, which marks
# and counts them in the log's heartbeat.
target_link_options(clover360 PRIVATE "-Wl,--wrap=srt_clock_wait_until,--wrap=srt_plat_sleep_ns"
    "-Wl,--wrap=srt_plat_open,--wrap=srt_plat_read,--wrap=srt_plat_seek")
# The player's memory growth makes room from textures first (main.cpp).
target_link_options(clover360 PRIVATE "-Wl,--wrap=srt_plat_commit")
# Code paging (tools/paging.py, console/xsdk/paging.c; from cult360 and Cuphead360): the functions the PC's coverage
# runs never saw run are in groups of their own (paged/gNNNNN.c), compiled apart and packed into CODE.PAK
# (page_pack.py) beside PLAYER.DAT; the XEX keeps a stub and a slot for each one called from outside its group, and
# loads a group into the .jit region when one of its functions is first called.
set(U360_PAGED_DIR "${U360_PLAYER_C}/paged")
set(U360_PAGE_REGION_MB 8 CACHE STRING "the region paged code is loaded into, MB")
if(EXISTS "${U360_PAGED_DIR}/stubs.S")
    file(GLOB PAGED_SOURCES "${U360_PAGED_DIR}/g*.c")
    add_library(u360_paged OBJECT ${PAGED_SOURCES})
    target_include_directories(u360_paged PRIVATE "${CONSOLE}/w2c2"
        "${U360_RUNTIME}/runtime/include" "${U360_RUNTIME}/runtime/src" "${U360_RUNTIME}/third_party/w2c2/w2c2"
        "${U360_PLAYER_C}" "${U360_PAGED_DIR}" "${CONSOLE}")
    target_compile_definitions(u360_paged PRIVATE W2C2_HOST_MEMORY)
    # one .text and one .rodata each (no merged constants shared between groups: page_pack.py lays out each alone)
    target_compile_options(u360_paged PRIVATE ${COMMON_FLAGS} -std=gnu99 -w -fno-asynchronous-unwind-tables
        -fno-unwind-tables ${U360_COLD_OPTIONS} -fno-function-sections -fno-data-sections)
    set(PAGED_EXTERN "${CMAKE_CURRENT_BINARY_DIR}/paged_extern.ld")
    add_custom_command(OUTPUT "${PAGED_EXTERN}"
        COMMAND python3 "${CMAKE_CURRENT_LIST_DIR}/page_pack.py" extern
            --objdir "${CMAKE_CURRENT_BINARY_DIR}/CMakeFiles/u360_paged.dir" --out "${PAGED_EXTERN}"
            --list "${U360_PAGED_DIR}/paged.txt"
        DEPENDS $<TARGET_OBJECTS:u360_paged> "${CMAKE_CURRENT_LIST_DIR}/page_pack.py" "${U360_PAGED_DIR}/paged.txt"
        COMMENT "paging: what the groups use from the XEX")
    add_custom_target(u360_paged_extern DEPENDS "${PAGED_EXTERN}")
    add_dependencies(u360_paged_extern u360_paged)
    add_dependencies(clover360 u360_paged_extern)
    target_link_options(clover360 PRIVATE "${PAGED_EXTERN}")
    set_property(TARGET clover360 APPEND PROPERTY LINK_DEPENDS "${PAGED_EXTERN}")
    target_sources(clover360 PRIVATE "${U360_PAGED_DIR}/stubs.S" "${CONSOLE}/xsdk/paging.c" "${CONSOLE}/xsdk/paging_entry.S")
    target_compile_definitions(clover360 PRIVATE U360_PAGED)
    target_include_directories(clover360 PRIVATE "${U360_RUNTIME}/runtime/include")
    set_source_files_properties("${CONSOLE}/xsdk/paging.c" PROPERTIES COMPILE_OPTIONS "-std=gnu99;-Wall;-Wextra;-Wno-unused-function"
        COMPILE_DEFINITIONS "U360_PAGE_REGION_MB=${U360_PAGE_REGION_MB}")
    add_custom_command(TARGET clover360 POST_BUILD
        COMMAND python3 "${CMAKE_CURRENT_LIST_DIR}/page_pack.py" pack --elf "$<TARGET_FILE:clover360>"
            --objdir "${CMAKE_CURRENT_BINARY_DIR}/CMakeFiles/u360_paged.dir" --list "${U360_PAGED_DIR}/paged.txt"
            --out "${CMAKE_CURRENT_BINARY_DIR}/CODE.PAK"
        COMMENT "paging: CODE.PAK")
    message(STATUS "clover360: code paging, ${U360_PAGE_REGION_MB} MB region")
endif()
xsdk_add_xex(clover360 TITLE_ID ${U360_TITLE_ID} NAME "Clover360")
