#pragma once

#include <array>
#include <cstdint>

namespace whynoteq::dsp
{
    inline constexpr std::array<float, 10> GraphicFrequenciesHz{
        31.0F, 62.0F, 125.0F, 250.0F, 500.0F,
        1000.0F, 2000.0F, 4000.0F, 8000.0F, 16000.0F
    };

    struct PeakingFilter
    {
        bool enabled{ false };
        float frequencyHz{ 1000.0F };
        float gainDb{ 0.0F };
        float q{ 1.0F };
    };

    struct Parameters
    {
        float preampDb{ 0.0F };
        std::array<float, 10> graphicGainDb{};
        std::array<PeakingFilter, 5> parametric{};
    };

    // Configure on a non-real-time thread before processing starts.
    // Process() performs no allocation, locking, file/registry access, or system calls.
    class Equalizer final
    {
    public:
        static constexpr std::uint32_t MaxChannels = 8;
        static constexpr std::uint32_t SectionCount = 15;

        [[nodiscard]] bool Configure(
            const Parameters& parameters,
            double sampleRate,
            std::uint32_t channels) noexcept;

        // In-place interleaved float32 processing. The channel count is fixed by Configure().
        // Invalid pointers or an unconfigured instance are handled as pass-through.
        void Process(float* interleaved, std::uint32_t frames) noexcept;

        void Reset() noexcept;

        [[nodiscard]] std::uint32_t Channels() const noexcept { return channels_; }
        [[nodiscard]] bool IsConfigured() const noexcept { return configured_; }

    private:
        struct Coefficients
        {
            float b0{ 1.0F };
            float b1{ 0.0F };
            float b2{ 0.0F };
            float a1{ 0.0F };
            float a2{ 0.0F };
        };

        struct State
        {
            float z1{ 0.0F };
            float z2{ 0.0F };
        };

        static bool MakePeaking(
            double sampleRate,
            double frequencyHz,
            double gainDb,
            double q,
            Coefficients& result) noexcept;

        std::array<Coefficients, SectionCount> coefficients_{};
        std::array<std::array<State, SectionCount>, MaxChannels> states_{};
        float preampLinear_{ 1.0F };
        std::uint32_t channels_{ 0 };
        bool configured_{ false };
    };
}
