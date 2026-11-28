using System.Text;
using Xunit;

namespace WhynotEQ.Tests;

public sealed class ConfigFileManagerTests
{
    [Fact]
    public void ReplaceMainConfigIfUnchangedRefusesToOverwriteConcurrentEdit()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string temp = Path.Combine(folder.Path, "config.txt.whynoteq.tmp");
        byte[] original = Encoding.UTF8.GetBytes("Device: all\\n");
        byte[] externalEdit = Encoding.UTF8.GetBytes("Device: Headphones\\n# edited while applying\\n");
        File.WriteAllBytes(main, externalEdit);
        File.WriteAllText(temp, "replacement");

        IOException error = Assert.Throws<IOException>(
            () => ConfigFileManager.ReplaceMainConfigIfUnchanged(main, temp, original));

        Assert.Contains("config.txt changed while WhynotEQ", error.Message);
        Assert.Equal(externalEdit, File.ReadAllBytes(main));
        Assert.True(File.Exists(temp));
    }

    [Fact]
    public void ApplyPreservesMainConfigBackupAndOriginalIncludeBackup()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        const string originalMain = "Preamp: -2 dB\n";
        const string originalInclude = "# user's previous include\n";
        File.WriteAllText(main, originalMain);
        File.WriteAllText(include, originalInclude);

        string returned = ConfigFileManager.Apply(folder.Path, "# generated EQ\n", new DateTime(2026, 11, 28, 12, 30, 0));

        Assert.Equal(originalMain, returned);
        Assert.Equal(originalInclude, File.ReadAllText(include + ".whynoteq-original-backup"));
        Assert.Equal(originalMain, File.ReadAllText(main + ".whynoteq-backup-20261128-123000"));
        Assert.Equal("# generated EQ\n", File.ReadAllText(include));
        Assert.Equal(1, CountIncludeLines(File.ReadAllText(main)));
    }

    [Fact]
    public void RepeatedApplyDoesNotDuplicateIncludeOrCreateAnotherMainBackup()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        File.WriteAllText(main, "Device: all\n");
        var timestamp = new DateTime(2026, 11, 28, 12, 30, 0);

        ConfigFileManager.Apply(folder.Path, "# first\n", timestamp);
        ConfigFileManager.Apply(folder.Path, "# second\n", timestamp);

        Assert.Equal(1, CountIncludeLines(File.ReadAllText(main)));
        Assert.Equal("# second\n", File.ReadAllText(Path.Combine(folder.Path, "WhynotEQ.txt")));
        Assert.Contains("no WhynotEQ.txt existed", File.ReadAllText(Path.Combine(folder.Path, "WhynotEQ.txt.whynoteq-original-backup")));
        Assert.Single(Directory.GetFiles(folder.Path, "config.txt.whynoteq-backup-*"));
        Assert.Equal("# first\n", File.ReadAllText(Directory.GetFiles(folder.Path, "WhynotEQ.txt.whynoteq-backup-*").Single()));
    }

    [Fact]
    public void FailedMainConfigUpdateRestoresPreviouslyExistingInclude()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        const string originalMain = "Preamp: -1 dB\n";
        const string originalInclude = "# existing settings\n";
        File.WriteAllText(main, originalMain);
        File.WriteAllText(include, originalInclude);
        Directory.CreateDirectory(main + ".whynoteq.tmp");

        Assert.ThrowsAny<Exception>(() => ConfigFileManager.Apply(folder.Path, "# new settings\n"));

        Assert.Equal(originalMain, File.ReadAllText(main));
        Assert.Equal(originalInclude, File.ReadAllText(include));
        Assert.Equal(originalInclude, File.ReadAllText(include + ".whynoteq-original-backup"));
    }

    [Fact]
    public void FailedMainConfigUpdateRemovesNewIncludeFile()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        File.WriteAllText(main, "Device: all\n");
        Directory.CreateDirectory(main + ".whynoteq.tmp");

        Assert.ThrowsAny<Exception>(() => ConfigFileManager.Apply(folder.Path, "# generated\n"));

        Assert.Equal("Device: all\n", File.ReadAllText(main));
        Assert.False(File.Exists(include));
    }

    [Fact]
    public void FailedAutomaticRollbackReportsRecoveryBackupAndPreservesIt()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        const string originalInclude = "# existing user settings\n";
        File.WriteAllText(main, "Device: all\n");
        File.WriteAllText(include, originalInclude);

        // Force the main-config update to fail after the include was replaced,
        // then make the rollback staging path unusable as a second failure.
        Directory.CreateDirectory(main + ".whynoteq.tmp");
        Directory.CreateDirectory(include + ".whynoteq.rollback");

        IOException error = Assert.Throws<IOException>(
            () => ConfigFileManager.Apply(folder.Path, "# generated settings\n"));

        Assert.Contains("automatic rollback also failed", error.Message);
        Assert.Contains("WhynotEQ.txt.whynoteq-original-backup", error.Message);
        Assert.IsType<AggregateException>(error.InnerException);
        Assert.Equal(originalInclude,
            File.ReadAllText(include + ".whynoteq-original-backup"));
        Assert.Equal("# generated settings\n", File.ReadAllText(include));
    }

    [Fact]
    public void FailedOriginalIncludeBackupLeavesBothActiveFilesUntouched()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        const string originalMain = "Device: all\n";
        const string originalInclude = "# user-owned include\n";
        File.WriteAllText(main, originalMain);
        File.WriteAllText(include, originalInclude);
        Directory.CreateDirectory(include + ".whynoteq-original-backup");

        Assert.ThrowsAny<Exception>(() => ConfigFileManager.Apply(folder.Path, "# generated\n"));

        Assert.Equal(originalMain, File.ReadAllText(main));
        Assert.Equal(originalInclude, File.ReadAllText(include));
    }

    [Fact]
    public void ApplyPreservesUtf8BomAndOriginalBytes()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        byte[] original = new UTF8Encoding(true).GetPreamble()
            .Concat(Encoding.UTF8.GetBytes("Device: all\r\nPreamp: -2 dB\r\n"))
            .ToArray();
        File.WriteAllBytes(main, original);

        ConfigFileManager.Apply(folder.Path, "# generated\n");

        byte[] updated = File.ReadAllBytes(main);
        Assert.True(updated.AsSpan(0, original.Length).SequenceEqual(original));
        Assert.Equal(original, File.ReadAllBytes(Directory.GetFiles(folder.Path, "config.txt.whynoteq-backup-*").Single()));
        Assert.Contains("Include: WhynotEQ.txt", Encoding.UTF8.GetString(updated));
    }

    [Fact]
    public void ApplyPreservesUtf16LittleEndianBomAndOriginalBytes()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        byte[] original = new UnicodeEncoding(false, true).GetPreamble()
            .Concat(new UnicodeEncoding(false, false).GetBytes("Device: all\r\nPreamp: -2 dB\r\n"))
            .ToArray();
        File.WriteAllBytes(main, original);

        ConfigFileManager.Apply(folder.Path, "# generated\n");

        byte[] updated = File.ReadAllBytes(main);
        Assert.True(updated.AsSpan(0, original.Length).SequenceEqual(original));
        Assert.Equal(original, File.ReadAllBytes(Directory.GetFiles(folder.Path, "config.txt.whynoteq-backup-*").Single()));
        Assert.Contains("Include: WhynotEQ.txt", File.ReadAllText(main));
    }

    [Theory]
    [InlineData("utf16be")]
    [InlineData("utf32le")]
    [InlineData("utf32be")]
    public void ApplyPreservesOtherSupportedUnicodeBomEncodings(string encodingName)
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        Encoding encoding = encodingName switch
        {
            "utf16be" => new UnicodeEncoding(true, true),
            "utf32le" => new UTF32Encoding(false, true),
            "utf32be" => new UTF32Encoding(true, true),
            _ => throw new ArgumentOutOfRangeException(nameof(encodingName))
        };
        Encoding contentEncoding = encodingName switch
        {
            "utf16be" => new UnicodeEncoding(true, false),
            "utf32le" => new UTF32Encoding(false, false),
            "utf32be" => new UTF32Encoding(true, false),
            _ => throw new ArgumentOutOfRangeException(nameof(encodingName))
        };
        byte[] original = encoding.GetPreamble()
            .Concat(contentEncoding.GetBytes("Device: all\r\nPreamp: -2 dB\r\n"))
            .ToArray();
        File.WriteAllBytes(main, original);

        ConfigFileManager.Apply(folder.Path, "# generated\n");

        byte[] updated = File.ReadAllBytes(main);
        Assert.True(updated.AsSpan(0, original.Length).SequenceEqual(original));
        Assert.Equal(original, File.ReadAllBytes(
            Directory.GetFiles(folder.Path, "config.txt.whynoteq-backup-*").Single()));
        Assert.Contains("Include: WhynotEQ.txt", File.ReadAllText(main, contentEncoding));
    }

    [Fact]
    public void ApplyBacksUpAUserCreatedIncludeAfterTheNoOriginalMarkerWasWritten()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        string include = Path.Combine(folder.Path, "WhynotEQ.txt");
        File.WriteAllText(main, "Device: all\n");

        ConfigFileManager.Apply(folder.Path, "# first generated\n", new DateTime(2026, 11, 28, 12, 30, 0));
        File.WriteAllText(include, "# user edited this file\n");

        ConfigFileManager.Apply(folder.Path, "# second generated\n", new DateTime(2026, 11, 28, 12, 31, 0));

        Assert.Equal("# user edited this file\n",
            File.ReadAllText(include + ".whynoteq-backup-20261128-123100"));
        Assert.Contains("no WhynotEQ.txt existed",
            File.ReadAllText(include + ".whynoteq-original-backup"));
        Assert.Equal("# second generated\n", File.ReadAllText(include));
    }

    [Fact]
    public void RepeatedApplyDetectsExistingIncludeInUtf16ConfigWithoutAddingDuplicate()
    {
        using var folder = new TemporaryDirectory();
        string main = Path.Combine(folder.Path, "config.txt");
        var encoding = new UnicodeEncoding(false, true);
        string originalText = "Device: all\r\nInclude: WhynotEQ.txt\r\n";
        File.WriteAllBytes(main, encoding.GetPreamble().Concat(new UnicodeEncoding(false, false).GetBytes(originalText)).ToArray());

        ConfigFileManager.Apply(folder.Path, "# generated\n");
        byte[] afterFirstApply = File.ReadAllBytes(main);
        ConfigFileManager.Apply(folder.Path, "# regenerated\n");

        string finalText = File.ReadAllText(main);
        Assert.Equal(1, CountIncludeLines(finalText));
        Assert.Equal(afterFirstApply, File.ReadAllBytes(main));
        Assert.Equal("# regenerated\n", File.ReadAllText(Path.Combine(folder.Path, "WhynotEQ.txt")));
    }

    private static int CountIncludeLines(string text) =>
        text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Count(line => line.Trim().Equals("Include: WhynotEQ.txt", StringComparison.OrdinalIgnoreCase));

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WhynotEQ-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
