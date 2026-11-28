using WhynotEQ;
using Xunit;

namespace WhynotEQ.Tests;

public sealed class EqualizerLogicTests
{
    private static readonly double[] FlatGains = new double[10];

    [Fact]
    public void GraphicInterpolationReturnsBandGainAtBandCenter()
    {
        double[] gains = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

        Assert.Equal(4, MainWindow.InterpolateGraphicGain(gains, 500), 10);
        Assert.Equal(0, MainWindow.InterpolateGraphicGain(gains, 31), 10);
        Assert.Equal(9, MainWindow.InterpolateGraphicGain(gains, 16000), 10);
    }

    [Fact]
    public void GraphicInterpolationUsesLogFrequencyBetweenBands()
    {
        double[] gains = [0, 2, 0, 0, 0, 0, 0, 0, 0, 0];
        double midpoint = Math.Sqrt(31.0 * 62.0);

        Assert.Equal(1, MainWindow.InterpolateGraphicGain(gains, midpoint), 8);
    }

    [Fact]
    public void GraphicInterpolationRejectsWrongBandCountAndInvalidFrequency()
    {
        Assert.Throws<ArgumentException>(() => MainWindow.InterpolateGraphicGain(new double[9], 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => MainWindow.InterpolateGraphicGain(FlatGains, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => MainWindow.InterpolateGraphicGain(FlatGains, 0));
    }

    [Theory]
    [InlineData(6.0)]
    [InlineData(-6.0)]
    public void PeakingFilterHasRequestedGainAtCenterFrequency(double gain)
    {
        var filter = new MainWindow.ParametricFilter
        {
            Enabled = true, Frequency = 1000, Gain = gain, Q = 1
        };

        Assert.Equal(gain, MainWindow.CalculatePeakingGain(filter, 1000), 6);
    }

    [Fact]
    public void DisabledOrZeroGainPeakingFilterIsFlat()
    {
        var disabled = new MainWindow.ParametricFilter
        {
            Enabled = false, Frequency = 1000, Gain = 6, Q = 1
        };
        var zeroGain = new MainWindow.ParametricFilter
        {
            Enabled = true, Frequency = 1000, Gain = 0, Q = 1
        };

        Assert.Equal(0, MainWindow.CalculatePeakingGain(disabled, 1000), 10);
        Assert.Equal(0, MainWindow.CalculatePeakingGain(zeroGain, 1000), 10);
    }

    [Fact]
    public void PeakingFilterRejectsFrequencyAtOrAboveNyquist()
    {
        var filter = new MainWindow.ParametricFilter
        {
            Enabled = true, Frequency = 1000, Gain = 6, Q = 1
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => MainWindow.CalculatePeakingGain(filter, 24000));
    }

    [Fact]
    public void ConfigGenerationWritesGraphicEqAndOnlyEnabledPeqFilters()
    {
        var filters = CreateFilters();
        string config = MainWindow.BuildEqualizerConfig(-3, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], filters, false);

        Assert.Contains("Preamp: -3.0 dB", config);
        Assert.Contains("GraphicEQ: 31 1.0; 62 2.0; 125 3.0", config);
        Assert.Contains("Filter 1: ON PK Fc 80 Hz Gain 3 dB Q 1", config);
        Assert.DoesNotContain("Filter 2:", config);
    }

    [Fact]
    public void BypassConfigContainsNoActiveAudioCommands()
    {
        string config = MainWindow.BuildEqualizerConfig(0, FlatGains, CreateFilters(), true);

        Assert.DoesNotContain("Preamp:", config);
        Assert.DoesNotContain("GraphicEQ:", config);
        Assert.DoesNotContain("Filter 1:", config);
    }

    [Fact]
    public void ConfigGenerationRejectsInvalidInputShapeAndValues()
    {
        Assert.Throws<ArgumentException>(() =>
            MainWindow.BuildEqualizerConfig(0, new double[9], CreateFilters(), false));
        Assert.Throws<ArgumentException>(() =>
            MainWindow.BuildEqualizerConfig(0, FlatGains, new MainWindow.ParametricFilter[4], false));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MainWindow.BuildEqualizerConfig(double.NaN, FlatGains, CreateFilters(), false));
    }

    [Theory]
    [InlineData("Preamp: 0 dB\nInclude: WhynotEQ.txt\n", true)]
    [InlineData("# Include: WhynotEQ.txt\n", false)]
    [InlineData("Include: other.txt\n", false)]
    [InlineData("  include: whynoteq.txt  \r\n", true)]
    public void IncludeDetectionIsTrimmedCaseInsensitiveAndIgnoresComments(string config, bool expected)
    {
        Assert.Equal(expected, MainWindow.HasIncludeDirective(config, "Include: WhynotEQ.txt"));
    }

    [Fact]
    public void ScopeNoticeReportsActiveDeviceChannelAndStage()
    {
        string config = "Device: Headphones\nChannel: L R\nStage: pre-mix\n";

        string notice = MainWindow.GetConfigurationScopeNotice(config);

        Assert.Contains("Device: Headphones", notice);
        Assert.Contains("Channel: L R", notice);
        Assert.Contains("Stage: pre-mix", notice);
    }

    [Fact]
    public void ScopeNoticeChecksScopeAtExistingWhynotIncludePosition()
    {
        string config = "Device: Headphones\nChannel: L\nInclude: WhynotEQ.txt\nDevice: all\nChannel: all\n";

        string notice = MainWindow.GetConfigurationScopeNotice(config);

        Assert.Contains("existing WhynotEQ include is under", notice);
        Assert.Contains("Device: Headphones", notice);
        Assert.Contains("Channel: L", notice);
    }

    [Fact]
    public void ScopeNoticeWarnsAboutDuplicateWhynotIncludes()
    {
        string config = "Include: WhynotEQ.txt\nInclude: whynoteq.txt\n";

        string notice = MainWindow.GetConfigurationScopeNotice(config);

        Assert.Contains("Found 2 WhynotEQ include directives", notice);
    }

    [Fact]
    public void ScopeNoticeWarnsWhenWhynotIncludeIsInsideIfBlock()
    {
        string config = "If: sampleRate > 44100\nInclude: WhynotEQ.txt\nEndIf:\n";

        string notice = MainWindow.GetConfigurationScopeNotice(config);

        Assert.Contains("inside an If block", notice);
    }

    [Fact]
    public void ScopeNoticeWarnsWhenOtherIncludeFilesMayChangeScope()
    {
        string config = "Device: all\nChannel: all\nStage: post-mix\nInclude: presets\\headphones.txt\n";

        string notice = MainWindow.GetConfigurationScopeNotice(config);

        Assert.Contains("does not parse nested include files", notice);
    }

    [Fact]
    public void ScopeNoticeIsEmptyForGlobalScopes()
    {
        string config = "Device: all\nChannel: all\n# Stage: pre-mix\n";

        Assert.Equal(string.Empty, MainWindow.GetConfigurationScopeNotice(config));
    }

    private static MainWindow.ParametricFilter[] CreateFilters() =>
    [
        new() { Enabled = true, Frequency = 80, Gain = 3, Q = 1 },
        new() { Enabled = false, Frequency = 250, Gain = 2, Q = 1 },
        new() { Enabled = false, Frequency = 1000, Gain = 0, Q = 1 },
        new() { Enabled = false, Frequency = 4000, Gain = 0, Q = 1 },
        new() { Enabled = false, Frequency = 10000, Gain = 0, Q = 1 }
    ];
}
