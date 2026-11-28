#include "WhynotEQ/Dsp/Equalizer.h"

#include <cmath>
#include <cstdlib>
#include <iostream>
#include <numbers>
#include <vector>

namespace
{
    void Require(bool condition, const char* message)
    {
        if (!condition)
        {
            std::cerr << "FAILED: " << message << '\n';
            std::exit(1);
        }
    }

    void TestFlatIsPassThrough()
    {
        whynoteq::dsp::Equalizer eq;
        whynoteq::dsp::Parameters parameters{};
        Require(eq.Configure(parameters, 48000.0, 2), "flat configuration accepted");

        std::vector<float> samples{
            0.0F, 0.25F, -0.5F, 0.75F, 1.0F, -1.0F, 0.125F, -0.125F
        };
        const auto original = samples;
        eq.Process(samples.data(), 4);

        for (std::size_t i = 0; i < samples.size(); ++i)
            Require(std::abs(samples[i] - original[i]) < 1.0e-6F, "flat output equals input");
    }

    void TestGraphicBandBoost()
    {
        whynoteq::dsp::Equalizer eq;
        whynoteq::dsp::Parameters parameters{};
        parameters.graphicGainDb[5] = 6.0F;
        Require(eq.Configure(parameters, 48000.0, 1), "boost configuration accepted");

        constexpr std::uint32_t sampleRate = 48000;
        constexpr std::uint32_t frames = sampleRate;
        std::vector<float> samples(frames);
        for (std::uint32_t i = 0; i < frames; ++i)
            samples[i] = std::sin(2.0 * std::numbers::pi * 1000.0 * i / sampleRate);

        eq.Process(samples.data(), frames);

        double sumSquares = 0.0;
        for (std::uint32_t i = 1000; i < frames; ++i)
            sumSquares += static_cast<double>(samples[i]) * samples[i];
        const double rms = std::sqrt(sumSquares / (frames - 1000));
        Require(rms > 1.25 && rms < 1.55, "1 kHz band boost increases the tone near +6 dB");
    }

    void TestInvalidConfigurationRejected()
    {
        whynoteq::dsp::Equalizer eq;
        whynoteq::dsp::Parameters parameters{};
        parameters.preampDb = 99.0F;
        Require(!eq.Configure(parameters, 48000.0, 2), "out-of-range preamp rejected");
        Require(!eq.IsConfigured(), "invalid configuration does not arm processing");
    }

    void TestLowSampleRateSkipsUnreachableBands()
    {
        whynoteq::dsp::Equalizer eq;
        whynoteq::dsp::Parameters parameters{};
        Require(eq.Configure(parameters, 8000.0, 1), "8 kHz stream accepts only reachable graphic bands");

        std::vector<float> samples(256, 0.25F);
        eq.Process(samples.data(), 256);
        for (float sample : samples)
            Require(std::isfinite(sample), "low-rate processing remains finite");
    }

    void TestChannelIsolation()
    {
        whynoteq::dsp::Equalizer eq;
        whynoteq::dsp::Parameters parameters{};
        parameters.graphicGainDb[5] = 6.0F;
        Require(eq.Configure(parameters, 48000.0, 2), "stereo configuration accepted");

        std::vector<float> samples(48000 * 2, 0.0F);
        for (std::uint32_t i = 0; i < 48000; ++i)
            samples[static_cast<std::size_t>(i) * 2] =
                std::sin(2.0 * std::numbers::pi * 1000.0 * i / 48000.0);

        eq.Process(samples.data(), 48000);

        double rightEnergy = 0.0;
        for (std::uint32_t i = 0; i < 48000; ++i)
        {
            const double value = samples[static_cast<std::size_t>(i) * 2 + 1];
            rightEnergy += value * value;
        }
        Require(rightEnergy < 1.0e-12, "left-channel signal does not leak into right channel");
    }
}

int main()
{
    TestFlatIsPassThrough();
    TestGraphicBandBoost();
    TestInvalidConfigurationRejected();
    TestLowSampleRateSkipsUnreachableBands();
    TestChannelIsolation();
    std::cout << "All WhynotEQ DSP tests passed.\n";
    return 0;
}
