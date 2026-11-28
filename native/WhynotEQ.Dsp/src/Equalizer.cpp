#include "WhynotEQ/Dsp/Equalizer.h"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace whynoteq::dsp
{
    namespace
    {
        constexpr double MinSampleRate = 8000.0;
        constexpr double MaxSampleRate = 384000.0;
        constexpr double MinFrequency = 20.0;
        constexpr double MaxFrequency = 20000.0;
        constexpr double MinGainDb = -12.0;
        constexpr double MaxGainDb = 12.0;
        constexpr double MinQ = 0.1;
        constexpr double MaxQ = 10.0;

        bool IsFiniteInRange(double value, double minimum, double maximum) noexcept
        {
            return std::isfinite(value) && value >= minimum && value <= maximum;
        }
    }

    bool Equalizer::MakePeaking(
        double sampleRate,
        double frequencyHz,
        double gainDb,
        double q,
        Coefficients& result) noexcept
    {
        if (!IsFiniteInRange(sampleRate, MinSampleRate, MaxSampleRate) ||
            !IsFiniteInRange(frequencyHz, MinFrequency, std::min(MaxFrequency, sampleRate * 0.49)) ||
            !IsFiniteInRange(gainDb, MinGainDb, MaxGainDb) ||
            !IsFiniteInRange(q, MinQ, MaxQ))
        {
            return false;
        }

        const double a = std::pow(10.0, gainDb / 40.0);
        const double omega = 2.0 * std::numbers::pi_v<double> * frequencyHz / sampleRate;
        const double sine = std::sin(omega);
        const double cosine = std::cos(omega);
        const double alpha = sine / (2.0 * q);
        const double a0 = 1.0 + alpha / a;

        if (!std::isfinite(a0) || std::abs(a0) < 1.0e-12)
            return false;

        const double b0 = (1.0 + alpha * a) / a0;
        const double b1 = (-2.0 * cosine) / a0;
        const double b2 = (1.0 - alpha * a) / a0;
        const double a1 = (-2.0 * cosine) / a0;
        const double a2 = (1.0 - alpha / a) / a0;

        if (!std::isfinite(b0) || !std::isfinite(b1) || !std::isfinite(b2) ||
            !std::isfinite(a1) || !std::isfinite(a2))
            return false;

        result = {
            static_cast<float>(b0),
            static_cast<float>(b1),
            static_cast<float>(b2),
            static_cast<float>(a1),
            static_cast<float>(a2)
        };
        return true;
    }

    bool Equalizer::Configure(
        const Parameters& parameters,
        double sampleRate,
        std::uint32_t channels) noexcept
    {
        if (!IsFiniteInRange(sampleRate, MinSampleRate, MaxSampleRate) ||
            channels == 0 || channels > MaxChannels ||
            !IsFiniteInRange(parameters.preampDb, MinGainDb, MaxGainDb))
        {
            configured_ = false;
            return false;
        }

        std::array<Coefficients, SectionCount> next{};
        for (std::size_t i = 0; i < GraphicFrequenciesHz.size(); ++i)
        {
            // Bands above the current Nyquist limit are inert at this sample rate.
            if (GraphicFrequenciesHz[i] > sampleRate * 0.49)
                continue;

            if (!MakePeaking(sampleRate, GraphicFrequenciesHz[i],
                parameters.graphicGainDb[i], 1.0, next[i]))
            {
                configured_ = false;
                return false;
            }
        }

        for (std::size_t i = 0; i < parameters.parametric.size(); ++i)
        {
            const auto& filter = parameters.parametric[i];
            if (!IsFiniteInRange(filter.frequencyHz, MinFrequency, MaxFrequency) ||
                !IsFiniteInRange(filter.gainDb, MinGainDb, MaxGainDb) ||
                !IsFiniteInRange(filter.q, MinQ, MaxQ))
            {
                configured_ = false;
                return false;
            }

            if (filter.enabled)
            {
                if (filter.frequencyHz > sampleRate * 0.49 ||
                    !MakePeaking(sampleRate, filter.frequencyHz, filter.gainDb, filter.q,
                        next[GraphicFrequenciesHz.size() + i]))
                {
                    configured_ = false;
                    return false;
                }
            }
        }

        const double preamp = std::pow(10.0, static_cast<double>(parameters.preampDb) / 20.0);
        if (!std::isfinite(preamp))
        {
            configured_ = false;
            return false;
        }

        coefficients_ = next;
        preampLinear_ = static_cast<float>(preamp);
        channels_ = channels;
        Reset();
        configured_ = true;
        return true;
    }

    void Equalizer::Process(float* interleaved, std::uint32_t frames) noexcept
    {
        if (!configured_ || interleaved == nullptr || frames == 0)
            return;

        for (std::uint32_t frame = 0; frame < frames; ++frame)
        {
            for (std::uint32_t channel = 0; channel < channels_; ++channel)
            {
                float sample = interleaved[static_cast<std::size_t>(frame) * channels_ + channel] * preampLinear_;
                auto& channelStates = states_[channel];

                for (std::size_t section = 0; section < coefficients_.size(); ++section)
                {
                    const auto& c = coefficients_[section];
                    auto& s = channelStates[section];

                    const float output = c.b0 * sample + s.z1;
                    s.z1 = c.b1 * sample - c.a1 * output + s.z2;
                    s.z2 = c.b2 * sample - c.a2 * output;

                    // Flush denormals to zero to avoid pathological CPU cost on silence.
                    if (std::abs(s.z1) < 1.0e-20F) s.z1 = 0.0F;
                    if (std::abs(s.z2) < 1.0e-20F) s.z2 = 0.0F;
                    sample = output;
                }

                interleaved[static_cast<std::size_t>(frame) * channels_ + channel] = sample;
            }
        }
    }

    void Equalizer::Reset() noexcept
    {
        for (auto& channel : states_)
            for (auto& state : channel)
                state = {};
    }
}
