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
                string separator = mainText.Length == 0 || mainText.EndsWith('\n')
                    ? string.Empty
                    : Environment.NewLine;
                string updatedMainConfig = mainText + separator + Environment.NewLine
                    + "# Added by WhynotEQ" + Environment.NewLine
                    + IncludeLine + Environment.NewLine;

                File.WriteAllText(mainTempPath, updatedMainConfig, new UTF8Encoding(false));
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
