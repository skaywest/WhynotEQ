using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhynotEQ;

public partial class MainWindow : Window
{
    private static readonly int[] Frequencies = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    private readonly double[] _gains = new double[Frequencies.Length];
    private double _preamp;
    private bool _bypassed;
    private bool _applyingPreset;
    private readonly string _settingsPath = Path.Combine(AppContext.BaseDirectory, "WhynotEQ.settings.json");

    public MainWindow()
    {
        InitializeComponent();
        ConfigPathBox.Text = FindEqualizerApoConfigDirectory() ?? string.Empty;
        BuildBandControls();
        LoadSettings();
        UpdateModeLabel();
    }

    private static string? FindEqualizerApoConfigDirectory()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO", "config"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "EqualizerAPO", "config")
        ];

        return candidates.FirstOrDefault(path => Directory.Exists(path) && File.Exists(Path.Combine(path, "config.txt")));
    }

    private void BuildBandControls()
    {
        BandPanel.Children.Clear();

        for (int i = 0; i < Frequencies.Length; i++)
        {
            int index = i;
            var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });

            var frequency = new TextBlock
            {
                Text = Frequencies[i] >= 1000 ? $"{Frequencies[i] / 1000.0:0.#} kHz" : $"{Frequencies[i]} Hz",
                Foreground = (Brush)FindResource("TextBrush"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(frequency, 0);
            row.Children.Add(frequency);

            var slider = new Slider
            {
                Minimum = -12,
                Maximum = 12,
                Value = _gains[i],
                TickFrequency = 0.5,
                IsSnapToTickEnabled = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 12, 0),
                Foreground = (Brush)FindResource("AccentBrush")
            };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);

            var value = new TextBlock
            {
                Text = FormatGain(_gains[i]),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(value, 2);
            row.Children.Add(value);

            slider.ValueChanged += (_, args) =>
            {
                _gains[index] = Math.Round(args.NewValue, 1);
                value.Text = FormatGain(_gains[index]);
                if (!_applyingPreset && PresetCombo is not null && PresetCombo.SelectedIndex >= 0)
                    PresetCombo.SelectedIndex = -1;
            };

            BandPanel.Children.Add(row);
        }
    }

    private static string FormatGain(double value) =>
        $"{(value > 0 ? "+" : string.Empty)}{value.ToString("0.0", CultureInfo.InvariantCulture)} dB";

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BandPanel is null || sender is not ComboBox combo || combo.SelectedIndex < 0)
            return;

        double[] gains = combo.SelectedIndex switch
        {
            0 => [0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
            1 => [4, 3, 2, 1, 0, 0, 0, 0, 0, 0],
            2 => [-4, -3, -2, -1, 0, 0, 0, 0, 0, 0],
            3 => [-2, -1, 0, 1, 2, 2, 1, 0, 0, 0],
            4 => [0, 0, 0, 0, 0, 0, 1, 2, 3, 3],
            5 => [-4, -3, -2, 0, 1, 2, 3, 4, 3, 1],
            _ => [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
        };

        _applyingPreset = true;
        Array.Copy(gains, _gains, _gains.Length);
        BuildBandControls();
        _applyingPreset = false;
        StatusText.Text = $"Preset selected: {((ComboBoxItem)combo.SelectedItem).Content}. Click Apply settings to send it to Equalizer APO.";
        StatusText.Foreground = (Brush)FindResource("MutedBrush");
    }

    private void PreampSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _preamp = Math.Round(e.NewValue, 1);
        if (PreampValue is not null)
            PreampValue.Text = FormatGain(_preamp);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Equalizer APO config.txt",
            Filter = "Equalizer APO config (config.txt)|config.txt|Text files (*.txt)|*.txt",
            FileName = "config.txt",
            CheckFileExists = true,
            InitialDirectory = Directory.Exists(ConfigPathBox.Text)
                ? ConfigPathBox.Text
                : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };

        if (dialog.ShowDialog() == true)
            ConfigPathBox.Text = Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e) => ApplyConfiguration(bypass: false);

    private void BypassButton_Click(object sender, RoutedEventArgs e)
    {
        bool requestedBypass = !_bypassed;
        ApplyConfiguration(requestedBypass);
    }

    private void ApplyConfiguration(bool bypass)
    {
        try
        {
            string directory = ConfigPathBox.Text.Trim().Trim('"');
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("The selected Equalizer APO config folder does not exist.");

            string mainConfig = Path.Combine(directory, "config.txt");
            if (!File.Exists(mainConfig))
                throw new FileNotFoundException("config.txt was not found. Install Equalizer APO and enable it for your playback device with its Configurator first.", mainConfig);

            string includePath = Path.Combine(directory, "WhynotEQ.txt");
            string mainText = File.ReadAllText(mainConfig, Encoding.UTF8);
            const string includeLine = "Include: WhynotEQ.txt";

            // Keep one untouched recovery copy of whatever was present before WhynotEQ
            // first takes ownership of this include filename. Never overwrite that copy.
            if (File.Exists(includePath))
            {
                string includeBackupPath = includePath + ".whynoteq-original-backup";
                if (!File.Exists(includeBackupPath))
                    File.Copy(includePath, includeBackupPath, overwrite: false);
            }

            // Write our dedicated include first. If this fails, the user's main config is untouched.
            string generated = BuildEqualizerConfig(bypass);
            string includeTempPath = includePath + ".tmp";
            File.WriteAllText(includeTempPath, generated, new UTF8Encoding(false));
            File.Move(includeTempPath, includePath, overwrite: true);

            bool includeAlreadyPresent = mainText
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim().Equals(includeLine, StringComparison.OrdinalIgnoreCase));

            if (!includeAlreadyPresent)
            {
                string backupPath = mainConfig + $".whynoteq-backup-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Copy(mainConfig, backupPath, overwrite: false);

                string separator = mainText.Length == 0 || mainText.EndsWith('\n')
                    ? string.Empty
                    : Environment.NewLine;
                string updatedMainConfig = mainText + separator + Environment.NewLine
                    + "# Added by WhynotEQ" + Environment.NewLine
                    + includeLine + Environment.NewLine;

                string mainTempPath = mainConfig + ".whynoteq.tmp";
                File.WriteAllText(mainTempPath, updatedMainConfig, new UTF8Encoding(false));
                File.Move(mainTempPath, mainConfig, overwrite: true);
            }

            _bypassed = bypass;
            UpdateModeLabel();
            SaveSettings();
            StatusText.Text = bypass
                ? "WhynotEQ bypassed. The system audio device remains unchanged."
                : "Settings applied. Equalizer APO must be enabled for this playback device.";
            StatusText.Foreground = (Brush)FindResource("AccentBrush");
        }
        catch (UnauthorizedAccessException)
        {
            SetError("Access denied. If Equalizer APO is installed under Program Files, close the app and run WhynotEQ as administrator only when applying settings.");
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
    }

    private string BuildEqualizerConfig(bool bypass)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# WhynotEQ generated settings. You can edit these in the app.");
        builder.AppendLine("# Bypass means this include contains no active filters.");
        if (bypass)
            return builder.ToString();

        builder.AppendLine($"Preamp: {_preamp.ToString("0.0", CultureInfo.InvariantCulture)} dB");
        builder.Append("GraphicEQ: ");
        for (int i = 0; i < Frequencies.Length; i++)
        {
            if (i > 0) builder.Append("; ");
            builder.Append(Frequencies[i].ToString(CultureInfo.InvariantCulture));
            builder.Append(' ');
            builder.Append(_gains[i].ToString("0.0", CultureInfo.InvariantCulture));
        }
        builder.AppendLine();
        return builder.ToString();
    }

    private void SetError(string message)
    {
        StatusText.Text = message;
        StatusText.Foreground = Brushes.Orange;
    }

    private void UpdateModeLabel()
    {
        ModeText.Text = _bypassed ? "BYPASS ON" : "APP READY";
        ModeDot.Fill = _bypassed ? Brushes.Gray : (Brush)FindResource("AccentBrush");
        BypassButton.Content = _bypassed ? "Enable EQ" : "Bypass";
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath));
            if (settings is null) return;

            if (!string.IsNullOrWhiteSpace(settings.ConfigDirectory))
                ConfigPathBox.Text = settings.ConfigDirectory;
            _preamp = Math.Clamp(settings.Preamp, -12, 12);
            PreampSlider.Value = _preamp;
            _bypassed = settings.Bypassed;
            if (settings.Gains.Length == _gains.Length)
                for (int i = 0; i < _gains.Length; i++)
                    _gains[i] = Math.Clamp(settings.Gains[i], -12, 12);
            BuildBandControls();
        }
        catch
        {
            SetError("Could not read settings file. Default settings loaded.");
        }
    }

    private void SaveSettings()
    {
        var settings = new AppSettings
        {
            ConfigDirectory = ConfigPathBox.Text.Trim(),
            Preamp = _preamp,
            Gains = _gains.ToArray(),
            Bypassed = _bypassed
        };
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }

    protected override void OnClosed(EventArgs e)
    {
        try { SaveSettings(); } catch { /* Portable settings are best-effort if the folder is read-only. */ }
        base.OnClosed(e);
    }

    private sealed class AppSettings
    {
        public string ConfigDirectory { get; set; } = string.Empty;
        public double Preamp { get; set; }
        public double[] Gains { get; set; } = new double[10];
        public bool Bypassed { get; set; }
    }
}
