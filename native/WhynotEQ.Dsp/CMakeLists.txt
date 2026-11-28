cmake_minimum_required(VERSION 3.20)
project(WhynotEQ.Dsp LANGUAGES CXX)

add_library(WhynotEQ.Dsp STATIC
    src/Equalizer.cpp
)
target_include_directories(WhynotEQ.Dsp PUBLIC include)
target_compile_features(WhynotEQ.Dsp PUBLIC cxx_std_20)

if(MSVC)
    target_compile_options(WhynotEQ.Dsp PRIVATE /W4 /permissive- /EHsc)
else()
    target_compile_options(WhynotEQ.Dsp PRIVATE -Wall -Wextra -Wpedantic -Wconversion)
endif()

add_executable(WhynotEQ.Dsp.Tests tests/EqualizerTests.cpp)
target_link_libraries(WhynotEQ.Dsp.Tests PRIVATE WhynotEQ.Dsp)
target_compile_features(WhynotEQ.Dsp.Tests PRIVATE cxx_std_20)

enable_testing()
add_test(NAME WhynotEQ.Dsp.Tests COMMAND WhynotEQ.Dsp.Tests)
