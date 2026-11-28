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
    private readonly ParametricFilter[] _parametricFilters =
    [
        new() { Frequency = 80 },
        new() { Frequency = 250 },
        new() { Frequency = 1000 },
        new() { Frequency = 4000 },
        new() { Frequency = 10000 }
    ];
    private readonly List<(CheckBox Enabled, TextBox Frequency, TextBox Gain, TextBox Q)> _parametricControls = [];
    private readonly string _settingsPath = Path.Combine(AppContext.BaseDirectory, "WhynotEQ.settings.json");
    private readonly string _presetsDirectory = Path.Combine(AppContext.BaseDirectory, "Presets");

    public MainWindow()
    {
        InitializeComponent();
        ConfigPathBox.Text = FindEqualizerApoConfigDirectory() ?? string.Empty;
        BuildBandControls();
        LoadSettings();
        BuildParametricControls();
        RefreshSavedPresets();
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

    private static double ClampFinite(double value, double minimum, double maximum, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : fallback;

    private static string FormatGain(double value) =>
        $"{(value > 0 ? "+" : string.Empty)}{value.ToString("0.0", CultureInfo.InvariantCulture)} dB";

    private void BuildParametricControls()
    {
        ParametricPanel.Children.Clear();
        _parametricControls.Clear();

        for (int i = 0; i < _parametricFilters.Length; i++)
        {
            int index = i;
            ParametricFilter filter = _parametricFilters[i];
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var enabled = new CheckBox
            {
                Content = $"PEQ {i + 1}",
                IsChecked = filter.Enabled,
                Foreground = (Brush)FindResource("TextBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(enabled, 0);
            row.Children.Add(enabled);

            TextBox frequency = CreateParametricTextBox(filter.Frequency);
            TextBox gain = CreateParametricTextBox(filter.Gain);
            TextBox q = CreateParametricTextBox(filter.Q);
            Grid.SetColumn(frequency, 1);
            Grid.SetColumn(gain, 2);
            Grid.SetColumn(q, 3);
            row.Children.Add(frequency);
            row.Children.Add(gain);
            row.Children.Add(q);

            _parametricControls.Add((enabled, frequency, gain, q));
            ParametricPanel.Children.Add(row);
        }
    }

    private static TextBox CreateParametricTextBox(double value) => new()
    {
        Text = value.ToString("0.##", CultureInfo.InvariantCulture),
        Margin = new Thickness(4, 0, 4, 0),
        Padding = new Thickness(6, 4, 6, 4),
        MinWidth = 60,
        HorizontalContentAlignment = HorizontalAlignment.Center
    };

    private static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);

    private void ReadParametricControls()
    {
        for (int i = 0; i < _parametricControls.Count; i++)
        {
            var controls = _parametricControls[i];
            if (!TryParseNumber(controls.Frequency.Text, out double frequency) ||
                !TryParseNumber(controls.Gain.Text, out double gain) ||
                !TryParseNumber(controls.Q.Text, out double q))
                throw new InvalidOperationException($"PEQ {i + 1}: enter valid numbers. A dot or comma decimal separator is accepted according to Windows regional settings.");

            if (!double.IsFinite(frequency) || frequency < 20 || frequency > 20000)
                throw new InvalidOperationException($"PEQ {i + 1}: frequency must be a finite number between 20 and 20000 Hz.");
            if (!double.IsFinite(gain) || gain < -12 || gain > 12)
                throw new InvalidOperationException($"PEQ {i + 1}: gain must be a finite number between -12 and +12 dB.");
            if (!double.IsFinite(q) || q < 0.1 || q > 10)
                throw new InvalidOperationException($"PEQ {i + 1}: Q must be a finite number between 0.1 and 10.");

            _parametricFilters[i].Enabled = controls.Enabled.IsChecked == true;
            _parametricFilters[i].Frequency = frequency;
            _parametricFilters[i].Gain = gain;
            _parametricFilters[i].Q = q;
        }
    }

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

    private void RefreshSavedPresets(string? selectName = null)
    {
        SavedPresetCombo.Items.Clear();
        if (!Directory.Exists(_presetsDirectory))
            return;

        var presets = new List<(string Name, string Path)>();
        foreach (string path in Directory.GetFiles(_presetsDirectory, "*.json"))
        {
            try
            {
                CustomPreset? preset = JsonSerializer.Deserialize<CustomPreset>(File.ReadAllText(path));
                if (preset is not null && !string.IsNullOrWhiteSpace(preset.Name))
                    presets.Add((preset.Name.Trim(), path));
            }
            catch
            {
                // Ignore damaged preset files without blocking the rest of the library.
            }
        }

        foreach (var preset in presets.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
            SavedPresetCombo.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Path });

        if (!string.IsNullOrWhiteSpace(selectName))
        {
            foreach (ComboBoxItem item in SavedPresetCombo.Items)
            {
                if (string.Equals(item.Content?.ToString(), selectName, StringComparison.OrdinalIgnoreCase))
                {
                    SavedPresetCombo.SelectedItem = item;
                    PresetNameBox.Text = selectName;
                    break;
                }
            }
        }
    }

    private void SavePresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string name = PresetNameBox.Text.Trim();
            if (name.Length == 0 || name.Length > 48 || name.Any(char.IsControl))
                throw new InvalidOperationException("Enter a preset name between 1 and 48 characters.");

            ReadParametricControls();
            Directory.CreateDirectory(_presetsDirectory);

            string? existingPath = null;
            foreach (string path in Directory.GetFiles(_presetsDirectory, "*.json"))
            {
                try
                {
                    CustomPreset? existing = JsonSerializer.Deserialize<CustomPreset>(File.ReadAllText(path));
                    if (string.Equals(existing?.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase))
                    {
                        existingPath = path;
                        break;
                    }
                }
                catch { }
            }

            if (existingPath is not null &&
                MessageBox.Show(this, $"A preset named \"{name}\" already exists. Replace it?",
                    "WhynotEQ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            string presetPath = existingPath ?? Path.Combine(_presetsDirectory, $"{Guid.NewGuid():N}.json");
            var preset = new CustomPreset
            {
                Name = name,
                Preamp = _preamp,
                Gains = _gains.ToArray(),
                ParametricFilters = _parametricFilters.Select(filter => new ParametricFilter
                {
                    Enabled = filter.Enabled,
                    Frequency = filter.Frequency,
                    Gain = filter.Gain,
                    Q = filter.Q
                }).ToArray()
            };

            string tempPath = presetPath + ".tmp";
            File.WriteAllText(tempPath,
                JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
            File.Move(tempPath, presetPath, overwrite: true);
            RefreshSavedPresets(name);
            StatusText.Text = $"Preset \"{name}\" saved in the portable Presets folder. Click Apply settings to send it to Equalizer APO.";
            StatusText.Foreground = (Brush)FindResource("AccentBrush");
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
    }

    private void LoadPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (SavedPresetCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string path || !File.Exists(path))
                throw new InvalidOperationException("Select a saved preset first.");

            CustomPreset? preset = JsonSerializer.Deserialize<CustomPreset>(File.ReadAllText(path));
            if (preset is null || preset.Gains is not { Length: 10 })
                throw new InvalidOperationException("This preset file is invalid or incomplete.");

            _preamp = ClampFinite(preset.Preamp, -12, 12, 0);
            PreampSlider.Value = _preamp;
            for (int i = 0; i < _gains.Length; i++)
                _gains[i] = ClampFinite(preset.Gains[i], -12, 12, 0);

            if (preset.ParametricFilters is { Length: 5 })
            {
                for (int i = 0; i < _parametricFilters.Length; i++)
                {
                    ParametricFilter? saved = preset.ParametricFilters[i];
                    if (saved is null)
                        continue;
                    _parametricFilters[i].Enabled = saved.Enabled;
                    _parametricFilters[i].Frequency = ClampFinite(saved.Frequency, 20, 20000, _parametricFilters[i].Frequency);
                    _parametricFilters[i].Gain = ClampFinite(saved.Gain, -12, 12, 0);
                    _parametricFilters[i].Q = ClampFinite(saved.Q, 0.1, 10, 1);
                }
            }

            _applyingPreset = true;
            BuildBandControls();
            _applyingPreset = false;
            BuildParametricControls();
            PresetCombo.SelectedIndex = -1;
            PresetNameBox.Text = preset.Name;
            StatusText.Text = $"Preset \"{preset.Name}\" loaded. Click Apply settings to activate it in Equalizer APO.";
            StatusText.Foreground = (Brush)FindResource("AccentBrush");
        }
        catch (Exception ex)
        {
            _applyingPreset = false;
            SetError(ex.Message);
        }
    }

    private void DeletePresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (SavedPresetCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string path || !File.Exists(path))
                throw new InvalidOperationException("Select a saved preset first.");

            string name = item.Content?.ToString() ?? Path.GetFileNameWithoutExtension(path);
            if (MessageBox.Show(this, $"Delete preset \"{name}\"?", "WhynotEQ",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            File.Delete(path);
            RefreshSavedPresets();
            StatusText.Text = $"Preset \"{name}\" deleted.";
            StatusText.Foreground = (Brush)FindResource("MutedBrush");
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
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

            // Validate PEQ values before touching any configuration files.
            if (!bypass)
                ReadParametricControls();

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
            string? settingsWarning = null;
            try { SaveSettings(); }
            catch (Exception settingsException) { settingsWarning = $" Settings were applied, but preferences could not be saved: {settingsException.Message}"; }
            double conservativeBoost = bypass
                ? 0
                : Math.Max(0, _gains.Max()) + _parametricFilters
                    .Where(filter => filter.Enabled)
                    .Sum(filter => Math.Max(0, filter.Gain));
            bool clippingRisk = !bypass && _preamp + conservativeBoost > 0.1;
            string clippingWarning = clippingRisk
                ? $" Potential clipping risk: consider lowering Preamp by at least {(_preamp + conservativeBoost).ToString("0.0", CultureInfo.InvariantCulture)} dB."
                : string.Empty;

            string scopeNotice = GetConfigurationScopeNotice(mainText);
            StatusText.Text = (bypass
                ? "WhynotEQ bypassed. The system audio device remains unchanged."
                : "Settings applied. Equalizer APO must be enabled for this playback device.") + settingsWarning + clippingWarning + scopeNotice;
            StatusText.Foreground = settingsWarning is not null || clippingRisk || scopeNotice.Length > 0
                ? Brushes.Orange
                : (Brush)FindResource("AccentBrush");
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

        int filterNumber = 1;
        foreach (ParametricFilter filter in _parametricFilters.Where(item => item.Enabled))
        {
            builder.AppendLine(
                $"Filter {filterNumber++}: ON PK Fc {filter.Frequency.ToString("0.##", CultureInfo.InvariantCulture)} Hz " +
                $"Gain {filter.Gain.ToString("0.##", CultureInfo.InvariantCulture)} dB " +
                $"Q {filter.Q.ToString("0.##", CultureInfo.InvariantCulture)}");
        }

        return builder.ToString();
    }

    private static string GetConfigurationScopeNotice(string configText)
    {
        string? deviceScope = null;
        string? channelScope = null;
        string? stageScope = null;

        foreach (string rawLine in configText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            int separator = line.IndexOf(':');
            if (separator <= 0)
                continue;

            string command = line[..separator].Trim();
            string value = line[(separator + 1)..].Trim();
            if (command.Equals("Device", StringComparison.OrdinalIgnoreCase))
                deviceScope = value;
            else if (command.Equals("Channel", StringComparison.OrdinalIgnoreCase))
                channelScope = value;
            else if (command.Equals("Stage", StringComparison.OrdinalIgnoreCase))
                stageScope = value;
        }

        var activeScopes = new List<string>();
        if (!string.IsNullOrWhiteSpace(deviceScope) && !deviceScope.Equals("all", StringComparison.OrdinalIgnoreCase))
            activeScopes.Add($"Device: {deviceScope}");
        if (!string.IsNullOrWhiteSpace(channelScope) && !channelScope.Equals("all", StringComparison.OrdinalIgnoreCase))
            activeScopes.Add($"Channel: {channelScope}");
        if (!string.IsNullOrWhiteSpace(stageScope))
            activeScopes.Add($"Stage: {stageScope}");

        return activeScopes.Count == 0
            ? string.Empty
            : $" Check config scope: {string.Join("; ", activeScopes)}. The WhynotEQ include is appended at the end and follows these scope directives.";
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
            _preamp = ClampFinite(settings.Preamp, -12, 12, 0);
            PreampSlider.Value = _preamp;
            _bypassed = settings.Bypassed;
            if (settings.Gains is { Length: 10 })
                for (int i = 0; i < _gains.Length; i++)
                    _gains[i] = ClampFinite(settings.Gains[i], -12, 12, 0);
            if (settings.ParametricFilters is { Length: 5 })
            {
                for (int i = 0; i < _parametricFilters.Length; i++)
                {
                    ParametricFilter? savedFilter = settings.ParametricFilters[i];
                    if (savedFilter is null)
                        continue;

                    _parametricFilters[i].Enabled = savedFilter.Enabled;
                    _parametricFilters[i].Frequency = ClampFinite(savedFilter.Frequency, 20, 20000, _parametricFilters[i].Frequency);
                    _parametricFilters[i].Gain = ClampFinite(savedFilter.Gain, -12, 12, 0);
                    _parametricFilters[i].Q = ClampFinite(savedFilter.Q, 0.1, 10, 1);
                }
            }
            BuildBandControls();
            if (_gains.Any(value => Math.Abs(value) > 0.05))
                PresetCombo.SelectedIndex = -1;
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
            ParametricFilters = _parametricFilters,
            Bypassed = _bypassed
        };
        string tempPath = _settingsPath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(tempPath, _settingsPath, overwrite: true);
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            ReadParametricControls();
            SaveSettings();
        }
        catch { /* Portable settings are best-effort if the folder is read-only or fields are invalid. */ }
        base.OnClosed(e);
    }

    private sealed class ParametricFilter
    {
        public ParametricFilter() { }

        public bool Enabled { get; set; }
        public double Frequency { get; set; } = 1000;
        public double Gain { get; set; }
        public double Q { get; set; } = 1;
    }

    private sealed class CustomPreset
    {
        public CustomPreset() { }

        public string Name { get; set; } = string.Empty;
        public double Preamp { get; set; }
        public double[]? Gains { get; set; } = new double[10];
        public ParametricFilter[]? ParametricFilters { get; set; } = [];
    }

    private sealed class AppSettings
    {
        public AppSettings() { }

        public string ConfigDirectory { get; set; } = string.Empty;
        public double Preamp { get; set; }
        public double[] Gains { get; set; } = new double[10];
        public ParametricFilter[] ParametricFilters { get; set; } = [];
        public bool Bypassed { get; set; }
    }
}
