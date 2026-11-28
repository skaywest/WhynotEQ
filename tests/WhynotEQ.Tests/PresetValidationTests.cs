using System.Text;
using System.Text.Json;
using WhynotEQ;
using Xunit;

namespace WhynotEQ.Tests;

public sealed class PresetValidationTests
{
    [Fact]
    public void RejectsPresetFilesLargerThanOneMiBBeforeDeserializing()
    {
        string path = Path.Combine(Path.GetTempPath(), $"WhynotEQ-oversized-{Guid.NewGuid():N}.json");
        try
        {
            using (var stream = File.Create(path))
                stream.SetLength(MainWindow.MaxPresetFileSizeBytes + 1);

            InvalidDataException error = Assert.Throws<InvalidDataException>(
                () => MainWindow.ReadPresetFile(path));

            Assert.Contains("cannot exceed 1024 KiB", error.Message);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ReadPresetFileAcceptsUtf8Bom()
    {
        string path = Path.Combine(Path.GetTempPath(), $"WhynotEQ-bom-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(CreateValidPreset()), new UTF8Encoding(true));

            MainWindow.CustomPreset? preset = MainWindow.ReadPresetFile(path);

            Assert.NotNull(preset);
            MainWindow.ValidateCustomPreset(preset);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void AcceptsACompleteValidPreset()
    {
        MainWindow.ValidateCustomPreset(CreateValidPreset());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsBlankPresetNames(string name)
    {
        var preset = CreateValidPreset();
        preset.Name = name;

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsPresetNameLongerThan48Characters()
    {
        var preset = CreateValidPreset();
        preset.Name = new string('x', 49);

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsNonFinitePreamp()
    {
        var preset = CreateValidPreset();
        preset.Preamp = double.NaN;

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsOutOfRangeGraphicGain()
    {
        var preset = CreateValidPreset();
        preset.Gains![4] = 12.01;

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsIncorrectGraphicBandCount()
    {
        var preset = CreateValidPreset();
        preset.Gains = new double[9];

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsMissingPeqSlots()
    {
        var preset = CreateValidPreset();
        preset.ParametricFilters = new MainWindow.ParametricFilter[4];

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void RejectsNullPeqEntry()
    {
        var preset = CreateValidPreset();
        preset.ParametricFilters![2] = null!;

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Theory]
    [InlineData(19.99, 0, 1)]
    [InlineData(20000.01, 0, 1)]
    [InlineData(1000, 12.01, 1)]
    [InlineData(1000, 0, 0.09)]
    [InlineData(1000, 0, 10.01)]
    public void RejectsOutOfRangePeqValues(double frequency, double gain, double q)
    {
        var preset = CreateValidPreset();
        preset.ParametricFilters![0].Frequency = frequency;
        preset.ParametricFilters[0].Gain = gain;
        preset.ParametricFilters[0].Q = q;

        Assert.Throws<InvalidOperationException>(() => MainWindow.ValidateCustomPreset(preset));
    }

    [Fact]
    public void JsonRoundTripPreservesValidPreset()
    {
        var original = CreateValidPreset();
        string json = JsonSerializer.Serialize(original);
        var restored = JsonSerializer.Deserialize<MainWindow.CustomPreset>(json);

        Assert.NotNull(restored);
        MainWindow.ValidateCustomPreset(restored);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Gains, restored.Gains);
        Assert.Equal(original.ParametricFilters![0].Frequency, restored.ParametricFilters![0].Frequency);
    }

    private static MainWindow.CustomPreset CreateValidPreset() => new()
    {
        Name = "Test preset",
        Preamp = -3,
        Gains = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9],
        ParametricFilters =
        [
            new() { Enabled = true, Frequency = 80, Gain = 3, Q = 1 },
            new() { Frequency = 250, Gain = -2, Q = 0.7 },
            new() { Frequency = 1000, Gain = 0, Q = 1 },
            new() { Frequency = 4000, Gain = 1.5, Q = 2 },
            new() { Frequency = 10000, Gain = -1, Q = 1.2 }
        ]
    };
}
