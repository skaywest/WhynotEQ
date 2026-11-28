cmake_minimum_required(VERSION 3.20)
project(WhynotEQ.AudioEngine LANGUAGES CXX)

if(NOT WIN32)
    message(FATAL_ERROR "WhynotEQ.AudioEngine is a Windows-only WASAPI component.")
endif()

add_executable(WhynotEQ.AudioEngine
    src/main.cpp
)

target_compile_features(WhynotEQ.AudioEngine PRIVATE cxx_std_20)
target_compile_definitions(WhynotEQ.AudioEngine PRIVATE UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(WhynotEQ.AudioEngine PRIVATE ole32 uuid propsys)

if(MSVC)
    target_compile_options(WhynotEQ.AudioEngine PRIVATE /W4 /permissive- /EHsc)
endif()
