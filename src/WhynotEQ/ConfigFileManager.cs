using System.IO;
using System.Text;

namespace WhynotEQ;

internal static class ConfigFileManager
{
    private const string IncludeLine = "Include: WhynotEQ.txt";

    // Returns the original main config text for scope diagnostics in the UI.
    internal static string Apply(string directory, string generatedInclude, DateTime? timestamp = null)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("The selected Equalizer APO config folder does not exist.");

        string mainConfig = Path.Combine(directory, "config.txt");
        if (!File.Exists(mainConfig))
            throw new FileNotFoundException("config.txt was not found. Install Equalizer APO and enable it for your playback device with its Configurator first.", mainConfig);

        string includePath = Path.Combine(directory, "WhynotEQ.txt");
        byte[] previousMainBytes = File.ReadAllBytes(mainConfig);
        string mainText = File.ReadAllText(mainConfig, Encoding.UTF8);
        bool includeAlreadyPresent = MainWindow.HasIncludeDirective(mainText, IncludeLine);
        bool includeExisted = File.Exists(includePath);
        byte[]? previousInclude = includeExisted ? File.ReadAllBytes(includePath) : null;

        // Create recovery copies before changing either active configuration file.
        string originalIncludeBackup = includePath + ".whynoteq-original-backup";
        if (!File.Exists(originalIncludeBackup))
        {
            if (includeExisted)
                File.Copy(includePath, originalIncludeBackup, overwrite: false);
            else
                File.WriteAllText(originalIncludeBackup,
                    "# WhynotEQ backup marker: no WhynotEQ.txt existed before the first apply.\n",
                    new UTF8Encoding(false));
        }

        if (!includeAlreadyPresent)
        {
            string backupPath = CreateMainBackupPath(mainConfig, timestamp ?? DateTime.Now);
            File.Copy(mainConfig, backupPath, overwrite: false);
        }

        string includeTempPath = includePath + ".whynoteq.tmp";
        string mainTempPath = mainConfig + ".whynoteq.tmp";
        bool includeReplaced = false;

        try
        {
            File.WriteAllText(includeTempPath, generatedInclude, new UTF8Encoding(false));
            File.Move(includeTempPath, includePath, overwrite: true);
            includeReplaced = true;

            if (!includeAlreadyPresent)
            {
                byte[] updatedMainBytes = AppendIncludePreservingEncoding(previousMainBytes);
                File.WriteAllBytes(mainTempPath, updatedMainBytes);
                File.Move(mainTempPath, mainConfig, overwrite: true);
            }

            return mainText;
        }
        catch
        {
            // If the second file operation fails, restore the include exactly as it was
            // before this attempt so a failed Apply cannot leave a half-updated setup.
            if (includeReplaced)
            {
                if (previousInclude is null)
                    File.Delete(includePath);
                else
                {
                    string rollbackPath = includePath + ".whynoteq.rollback";
                    File.WriteAllBytes(rollbackPath, previousInclude);
                    File.Move(rollbackPath, includePath, overwrite: true);
                }
            }
            throw;
        }
        finally
        {
            TryDelete(includeTempPath);
            TryDelete(mainTempPath);
            TryDelete(includePath + ".whynoteq.rollback");
        }
    }

    // Appends only ASCII-compatible directives while retaining every original byte,
    // including any BOM, legacy byte sequence, and existing line endings.
    private static byte[] AppendIncludePreservingEncoding(byte[] originalBytes)
    {
        Encoding encoding = DetectEncoding(originalBytes, out int preambleLength);
        string originalText = encoding.GetString(
            originalBytes, preambleLength, originalBytes.Length - preambleLength);

        string newline = originalText.Contains("\r\n", StringComparison.Ordinal)
            ? "\r\n"
            : originalText.Contains('\n') ? "\n"
            : originalText.Contains('\r') ? "\r"
            : Environment.NewLine;

        bool endsWithNewline = originalText.EndsWith("\n", StringComparison.Ordinal) ||
                               originalText.EndsWith("\r", StringComparison.Ordinal);
        string separator = endsWithNewline ? string.Empty : newline;
        string addition = separator + newline
            + "# Added by WhynotEQ" + newline
            + IncludeLine + newline;
        byte[] additionBytes = encoding.GetBytes(addition);
        byte[] result = new byte[originalBytes.Length + additionBytes.Length];
        Buffer.BlockCopy(originalBytes, 0, result, 0, originalBytes.Length);
        Buffer.BlockCopy(additionBytes, 0, result, originalBytes.Length, additionBytes.Length);
        return result;
    }

    private static Encoding DetectEncoding(byte[] bytes, out int preambleLength)
    {
        // Check UTF-32 before UTF-16 because the little-endian BOMs share a prefix.
        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE &&
            bytes[2] == 0x00 && bytes[3] == 0x00)
        {
            preambleLength = 4;
            return new UTF32Encoding(false, false);
        }
        if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 &&
            bytes[2] == 0xFE && bytes[3] == 0xFF)
        {
            preambleLength = 4;
            return new UTF32Encoding(true, false);
        }
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            preambleLength = 3;
            return new UTF8Encoding(false);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            preambleLength = 2;
            return new UnicodeEncoding(false, false);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            preambleLength = 2;
            return new UnicodeEncoding(true, false);
        }

        preambleLength = 0;
        return new UTF8Encoding(false);
    }

    private static string CreateMainBackupPath(string mainConfig, DateTime timestamp)
    {
        string stem = mainConfig + $".whynoteq-backup-{timestamp:yyyyMMdd-HHmmss}";
        string candidate = stem;
        int suffix = 1;
        while (File.Exists(candidate))
            candidate = $"{stem}-{suffix++}";
        return candidate;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Temporary-file cleanup is best-effort; never hide the original failure.
        }
    }
}
