# The speech engine for the Linux app, from the same layer over whisper.cpp as the phone's. make-audio.sh runs this.
cmake_minimum_required(VERSION 3.22)
project(kn_speech C CXX)

set(WHISPER_SOURCE "" CACHE PATH "The unpacked whisper.cpp")
foreach(off WHISPER_BUILD_IS_DEV WHISPER_BUILD_TESTS WHISPER_BUILD_EXAMPLES WHISPER_BUILD_SERVER GGML_NATIVE GGML_OPENMP)
    set(${off} OFF CACHE BOOL "" FORCE)
endforeach()
# One build for each kind of processor, of which the app takes the best that runs.
foreach(on BUILD_SHARED_LIBS GGML_BACKEND_DL GGML_CPU_ALL_VARIANTS)
    set(${on} ON CACHE BOOL "" FORCE)
endforeach()
# The libraries stay together in the app's folder and find each other there.
set(CMAKE_INSTALL_RPATH "$ORIGIN")
set(CMAKE_BUILD_WITH_INSTALL_RPATH ON)
add_subdirectory(${WHISPER_SOURCE} whisper)
set(older ${CMAKE_CURRENT_SOURCE_DIR}/older-glibc.c)
target_sources(ggml-base PRIVATE ${older})
set_source_files_properties(${older} TARGET_DIRECTORY ggml-base PROPERTIES COMPILE_DEFINITIONS KN_OLDER_GLIBC)

add_library(kn_speech SHARED ../android/kn_speech.c)
target_compile_options(kn_speech PRIVATE -fvisibility=hidden -Wall -Wextra)
target_link_libraries(kn_speech PRIVATE whisper)
# The same four as on Windows. The AVX-512 builds add little for speech.
set(names "")
foreach(one x64 sse42 sandybridge haswell)
    if(NOT TARGET ggml-cpu-${one})
        message(FATAL_ERROR "whisper.cpp no longer has the build ${one}")
    endif()
    add_dependencies(kn_speech ggml-cpu-${one})
    list(APPEND names "\"libggml-cpu-${one}.so\"")
endforeach()
list(JOIN names "," names)
target_compile_definitions(kn_speech PRIVATE "KN_SPEECH_VARIANTS=${names}")
