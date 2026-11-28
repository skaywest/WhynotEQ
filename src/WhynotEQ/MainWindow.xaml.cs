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
                RenderResponseGraph();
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
            frequency.TextChanged += (_, _) => { MarkBuiltInPresetCustom(); RenderResponseGraph(); };
            gain.TextChanged += (_, _) => { MarkBuiltInPresetCustom(); RenderResponseGraph(); };
            q.TextChanged += (_, _) => { MarkBuiltInPresetCustom(); RenderResponseGraph(); };
            enabled.Checked += (_, _) => { MarkBuiltInPresetCustom(); RenderResponseGraph(); };
            enabled.Unchecked += (_, _) => { MarkBuiltInPresetCustom(); RenderResponseGraph(); };
            ParametricPanel.Children.Add(row);
        }

        RenderResponseGraph();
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
        if (_parametricControls.Count != _parametricFilters.Length)
            throw new InvalidOperationException("The parametric EQ controls are not initialized correctly.");

        var parsed = new ParametricFilter[_parametricControls.Count];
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

            parsed[i] = new ParametricFilter
            {
                Enabled = controls.Enabled.IsChecked == true,
                Frequency = frequency,
                Gain = gain,
                Q = q
            };
        }

        for (int i = 0; i < parsed.Length; i++)
        {
            _parametricFilters[i].Enabled = parsed[i].Enabled;
            _parametricFilters[i].Frequency = parsed[i].Frequency;
            _parametricFilters[i].Gain = parsed[i].Gain;
            _parametricFilters[i].Q = parsed[i].Q;
        }
    }

    private void MarkBuiltInPresetCustom()
    {
        if (!_applyingPreset && PresetCombo is not null && PresetCombo.SelectedIndex >= 0)
            PresetCombo.SelectedIndex = -1;
    }

    private void ResponseCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderResponseGraph();

    private void RenderResponseGraph()
    {
        if (ResponseCanvas is null || BandPanel is null)
            return;

        double width = ResponseCanvas.ActualWidth;
        double height = ResponseCanvas.ActualHeight;
        if (width < 120 || height < 80)
            return;

        // Keep the preview synchronized with valid PEQ edits. Invalid in-progress text
        // leaves the last valid preview intact and is still rejected by Apply.
        var previewFilters = new List<ParametricFilter>();
        bool validFilters = _parametricControls.Count == _parametricFilters.Length;
        foreach (var controls in _parametricControls)
        {
            if (!TryParseNumber(controls.Frequency.Text, out double fc) ||
                !TryParseNumber(controls.Gain.Text, out double gain) ||
                !TryParseNumber(controls.Q.Text, out double q) ||
                !double.IsFinite(fc) || fc < 20 || fc > 20000 ||
                !double.IsFinite(gain) || gain < -12 || gain > 12 ||
                !double.IsFinite(q) || q < 0.1 || q > 10)
            {
                validFilters = false;
                break;
            }

            previewFilters.Add(new ParametricFilter
            {
                Enabled = controls.Enabled.IsChecked == true,
                Frequency = fc,
                Gain = gain,
                Q = q
            });
        }

        if (!validFilters)
            previewFilters = _parametricFilters.Select(filter => new ParametricFilter
            {
                Enabled = filter.Enabled,
                Frequency = filter.Frequency,
                Gain = filter.Gain,
                Q = filter.Q
            }).ToList();

        ResponseCanvas.Children.Clear();
        const double left = 38;
        const double right = 8;
        const double top = 8;
        const double bottom = 22;
        const double minDb = -24;
        const double maxDb = 18;
        double plotWidth = width - left - right;
        double plotHeight = height - top - bottom;
        if (plotWidth <= 0 || plotHeight <= 0)
            return;

        double X(double frequency) =>
            left + Math.Log10(Math.Clamp(frequency, 20, 20000) / 20.0) /
            Math.Log10(20000.0 / 20.0) * plotWidth;
        double Y(double db) =>
            top + (maxDb - Math.Clamp(db, minDb, maxDb)) / (maxDb - minDb) * plotHeight;

        foreach (double db in new[] { -24.0, -12.0, 0.0, 12.0, 18.0 })
        {
            var line = new System.Windows.Shapes.Line
            {
                X1 = left, X2 = width - right, Y1 = Y(db), Y2 = Y(db),
                Stroke = new SolidColorBrush(Color.FromRgb(39, 61, 84)),
                StrokeThickness = db == 0 ? 1.2 : 0.7
            };
            ResponseCanvas.Children.Add(line);
            var label = new TextBlock
            {
                Text = db.ToString("0", CultureInfo.InvariantCulture),
                Foreground = new SolidColorBrush(Color.FromRgb(143, 168, 194)),
                FontSize = 9
            };
            Canvas.SetLeft(label, 1);
            Canvas.SetTop(label, Y(db) - 7);
            ResponseCanvas.Children.Add(label);
        }

        foreach (double frequency in new[] { 20.0, 100.0, 1000.0, 10000.0, 20000.0 })
        {
            double x = X(frequency);
            ResponseCanvas.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = x, X2 = x, Y1 = top, Y2 = height - bottom,
                Stroke = new SolidColorBrush(Color.FromRgb(29, 47, 66)),
                StrokeThickness = 0.7
            });
            var label = new TextBlock
            {
                Text = frequency >= 1000
                    ? $"{frequency / 1000:0.#}k"
                    : frequency.ToString("0", CultureInfo.InvariantCulture),
                Foreground = new SolidColorBrush(Color.FromRgb(143, 168, 194)),
                FontSize = 9
            };
            Canvas.SetLeft(label, Math.Clamp(x - 10, left - 2, width - right - 22));
            Canvas.SetTop(label, height - bottom + 5);
            ResponseCanvas.Children.Add(label);
        }


        var curve = new System.Windows.Shapes.Polyline
        {
            Stroke = new SolidColorBrush(Color.FromRgb(66, 183, 255)),
            StrokeThickness = 2,
            SnapsToDevicePixels = true
        };
        const int samples = 240;
        for (int i = 0; i < samples; i++)
        {
            double fraction = i / (double)(samples - 1);
            double frequency = 20 * Math.Pow(20000.0 / 20.0, fraction);
            double db = _preamp + InterpolateGraphicGain(_gains, frequency);
            foreach (ParametricFilter filter in previewFilters)
                db += CalculatePeakingGain(filter, frequency);
            curve.Points.Add(new Point(X(frequency), Y(db)));
        }
        ResponseCanvas.Children.Add(curve);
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
        RenderResponseGraph();
        StatusText.Text = $"Preset selected: {((ComboBoxItem)combo.SelectedItem).Content}. Click Apply settings to send it to Equalizer APO.";
        StatusText.Foreground = (Brush)FindResource("MutedBrush");
    }

    private void RefreshSavedPresets(string? selectName = null)
    {
        SavedPresetCombo.Items.Clear();
        if (!Directory.Exists(_presetsDirectory))
            return;

        try
        {
            var presets = new List<(string Name, string Path)>();
            foreach (string path in Directory.GetFiles(_presetsDirectory, "*.json"))
            {
                try
                {
                    CustomPreset? preset = ReadPresetFile(path);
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
        catch (Exception ex)
        {
            // A read-only or temporarily unavailable Presets folder must not prevent app startup.
            StatusText.Text = $"Could not read the portable Presets folder: {ex.Message}";
            StatusText.Foreground = Brushes.Orange;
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
                    CustomPreset? existing = ReadPresetFile(path);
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
            try
            {
                File.WriteAllText(tempPath,
                    JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }),
                    new UTF8Encoding(false));
                File.Move(tempPath, presetPath, overwrite: true);
            }
            finally
            {
                TryDeleteTemporaryFile(tempPath);
            }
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

            CustomPreset? preset = ReadPresetFile(path);
            if (preset is null)
                throw new InvalidOperationException("This preset file is invalid or incomplete.");

            // Validate the entire file before changing any live controls or model values.
            // A damaged preset must never be partially loaded or silently clamped.
            ValidateCustomPreset(preset);

            double[] validatedGains = preset.Gains!;
            _preamp = preset.Preamp;
            PreampSlider.Value = _preamp;
            for (int i = 0; i < _gains.Length; i++)
                _gains[i] = validatedGains[i];

            if (preset.ParametricFilters is { Length: 5 })
            {
                for (int i = 0; i < _parametricFilters.Length; i++)
                {
                    ParametricFilter? saved = preset.ParametricFilters[i];
                    if (saved is null)
                        continue;
                    _parametricFilters[i].Enabled = saved.Enabled;
                    _parametricFilters[i].Frequency = saved.Frequency;
                    _parametricFilters[i].Gain = saved.Gain;
                    _parametricFilters[i].Q = saved.Q;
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

    internal const int MaxPresetFileSizeBytes = 1024 * 1024;

    internal static CustomPreset? ReadPresetFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxPresetFileSizeBytes)
            throw new InvalidDataException($"Preset files cannot exceed {MaxPresetFileSizeBytes / 1024} KiB.");

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return JsonSerializer.Deserialize<CustomPreset>(reader.ReadToEnd());
    }

    internal static void ValidateCustomPreset(CustomPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Trim().Length > 48 ||
            preset.Name.Any(char.IsControl))
            throw new InvalidOperationException("Preset name must contain 1–48 printable characters.");
        if (!double.IsFinite(preset.Preamp) || preset.Preamp < -12 || preset.Preamp > 12)
            throw new InvalidOperationException("Preset preamp must be between -12 and +12 dB.");
        if (preset.Gains is not { Length: 10 } ||
            preset.Gains.Any(value => !double.IsFinite(value) || value < -12 || value > 12))
            throw new InvalidOperationException("Preset must contain 10 valid graphic EQ gains between -12 and +12 dB.");
        if (preset.ParametricFilters is not { Length: 5 })
            throw new InvalidOperationException("Preset must contain exactly five parametric filter slots.");

        foreach (ParametricFilter? filter in preset.ParametricFilters)
        {
            if (filter is null ||
                !double.IsFinite(filter.Frequency) || filter.Frequency < 20 || filter.Frequency > 20000 ||
                !double.IsFinite(filter.Gain) || filter.Gain < -12 || filter.Gain > 12 ||
                !double.IsFinite(filter.Q) || filter.Q < 0.1 || filter.Q > 10)
                throw new InvalidOperationException("Preset contains an invalid PEQ filter. Check frequency, gain and Q values.");
        }
    }

    private void ImportPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import WhynotEQ preset",
                Filter = "WhynotEQ preset (*.json)|*.json|JSON files (*.json)|*.json",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog() != true)
                return;

            CustomPreset? preset = ReadPresetFile(dialog.FileName);
            if (preset is null)
                throw new InvalidOperationException("The selected file is not a valid WhynotEQ preset.");
            ValidateCustomPreset(preset);
            preset.Name = preset.Name.Trim();

            Directory.CreateDirectory(_presetsDirectory);
            string? existingPath = null;
            foreach (string path in Directory.GetFiles(_presetsDirectory, "*.json"))
            {
                try
                {
                    CustomPreset? existing = ReadPresetFile(path);
                    if (string.Equals(existing?.Name?.Trim(), preset.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        existingPath = path;
                        break;
                    }
                }
                catch { }
            }

            if (existingPath is not null &&
                MessageBox.Show(this, $"A preset named \"{preset.Name}\" already exists. Replace it?",
                    "WhynotEQ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            string targetPath = existingPath ?? Path.Combine(_presetsDirectory, $"{Guid.NewGuid():N}.json");
            string tempPath = targetPath + ".tmp";
            try
            {
                File.WriteAllText(tempPath,
                    JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }),
                    new UTF8Encoding(false));
                File.Move(tempPath, targetPath, overwrite: true);
            }
            finally
            {
                TryDeleteTemporaryFile(tempPath);
            }
            RefreshSavedPresets(preset.Name);
            StatusText.Text = $"Preset \"{preset.Name}\" imported. Load it and click Apply settings to activate it.";
            StatusText.Foreground = (Brush)FindResource("AccentBrush");
        }
        catch (Exception ex)
        {
            SetError($"Preset import failed: {ex.Message}");
        }
    }

    private void ExportPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (SavedPresetCombo.SelectedItem is not ComboBoxItem item ||
                item.Tag is not string sourcePath || !File.Exists(sourcePath))
                throw new InvalidOperationException("Select a saved preset to export.");

            string presetName = item.Content?.ToString() ?? "WhynotEQ preset";
            string safeName = string.Concat(presetName.Select(character =>
                Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export WhynotEQ preset",
                Filter = "WhynotEQ preset (*.json)|*.json",
                DefaultExt = ".json",
                AddExtension = true,
                FileName = safeName + ".json",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog() != true)
                return;

            File.Copy(sourcePath, dialog.FileName, overwrite: true);
            StatusText.Text = $"Preset \"{presetName}\" exported.";
            StatusText.Foreground = (Brush)FindResource("AccentBrush");
        }
        catch (Exception ex)
        {
            SetError($"Preset export failed: {ex.Message}");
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
        MarkBuiltInPresetCustom();
        RenderResponseGraph();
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
        SetError("The current build is a legacy prototype. Applying and bypassing Equalizer APO settings are disabled while WhynotEQ is being migrated to its own Windows audio engine.");
        return;

        try
        {
            string directory = ConfigPathBox.Text.Trim().Trim('"');
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("The selected Equalizer APO config folder does not exist.");

            // Validate PEQ values before the file manager touches any configuration files.
            if (!bypass)
                ReadParametricControls();

            string generated = BuildEqualizerConfig(_preamp, _gains, _parametricFilters, bypass);
            string mainText = ConfigFileManager.Apply(directory, generated);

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

    internal static string BuildEqualizerConfig(double preamp, IReadOnlyList<double> gains,
        IReadOnlyList<ParametricFilter> filters, bool bypass)
    {
        if (gains.Count != Frequencies.Length)
            throw new ArgumentException("Graphic EQ must contain exactly ten gains.", nameof(gains));
        if (filters.Count != 5)
            throw new ArgumentException("PEQ must contain exactly five filter slots.", nameof(filters));
        if (!double.IsFinite(preamp) || preamp < -12 || preamp > 12 ||
            gains.Any(value => !double.IsFinite(value) || value < -12 || value > 12))
            throw new ArgumentOutOfRangeException(nameof(preamp), "Preamp and graphic gains must be finite values between -12 and +12 dB.");
        foreach (ParametricFilter filter in filters)
        {
            if (filter is null || !double.IsFinite(filter.Frequency) || filter.Frequency < 20 || filter.Frequency > 20000 ||
                !double.IsFinite(filter.Gain) || filter.Gain < -12 || filter.Gain > 12 ||
                !double.IsFinite(filter.Q) || filter.Q < 0.1 || filter.Q > 10)
                throw new ArgumentException("PEQ contains an invalid filter.", nameof(filters));
        }

        var builder = new StringBuilder();
        builder.AppendLine("# WhynotEQ generated settings. You can edit these in the app.");
        builder.AppendLine("# Bypass means this include contains no active filters.");
        if (bypass)
            return builder.ToString();

        builder.AppendLine($"Preamp: {preamp.ToString("0.0", CultureInfo.InvariantCulture)} dB");
        builder.Append("GraphicEQ: ");
        for (int i = 0; i < Frequencies.Length; i++)
        {
            if (i > 0) builder.Append("; ");
            builder.Append(Frequencies[i].ToString(CultureInfo.InvariantCulture));
            builder.Append(' ');
            builder.Append(gains[i].ToString("0.0", CultureInfo.InvariantCulture));
        }
        builder.AppendLine();

        int filterNumber = 1;
        foreach (ParametricFilter filter in filters.Where(item => item.Enabled))
        {
            builder.AppendLine(
                $"Filter {filterNumber++}: ON PK Fc {filter.Frequency.ToString("0.##", CultureInfo.InvariantCulture)} Hz " +
                $"Gain {filter.Gain.ToString("0.##", CultureInfo.InvariantCulture)} dB " +
                $"Q {filter.Q.ToString("0.##", CultureInfo.InvariantCulture)}");
        }

        return builder.ToString();
    }

    internal static double InterpolateGraphicGain(IReadOnlyList<double> gains, double frequency)
    {
        if (gains.Count != Frequencies.Length)
            throw new ArgumentException("Graphic EQ must contain exactly ten gains.", nameof(gains));
        if (!double.IsFinite(frequency) || frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequency));

        double logFrequency = Math.Log10(frequency);
        if (frequency <= Frequencies[0]) return gains[0];
        if (frequency >= Frequencies[^1]) return gains[^1];

        for (int i = 0; i < Frequencies.Length - 1; i++)
        {
            if (frequency < Frequencies[i] || frequency > Frequencies[i + 1])
                continue;
            double start = Math.Log10(Frequencies[i]);
            double end = Math.Log10(Frequencies[i + 1]);
            double amount = (logFrequency - start) / (end - start);
            return gains[i] + (gains[i + 1] - gains[i]) * amount;
        }
        return 0;
    }

    internal static double CalculatePeakingGain(ParametricFilter filter, double frequency, double sampleRate = 48000)
    {
        if (!double.IsFinite(frequency) || frequency <= 0 ||
            !double.IsFinite(sampleRate) || sampleRate <= 0 || frequency >= sampleRate / 2)
            throw new ArgumentOutOfRangeException(nameof(frequency));
        if (filter is null || !double.IsFinite(filter.Frequency) || filter.Frequency <= 0 || filter.Frequency >= sampleRate / 2 ||
            !double.IsFinite(filter.Gain) || filter.Gain < -12 || filter.Gain > 12 ||
            !double.IsFinite(filter.Q) || filter.Q < 0.1 || filter.Q > 10)
            throw new ArgumentException("Invalid peaking filter.", nameof(filter));
        if (!filter.Enabled || Math.Abs(filter.Gain) < 0.0001)
            return 0;

        double a = Math.Pow(10, filter.Gain / 40.0);
        double omega = 2 * Math.PI * filter.Frequency / sampleRate;
        double alpha = Math.Sin(omega) / (2 * filter.Q);
        double cos = Math.Cos(omega);
        double b0 = 1 + alpha * a;
        double b1 = -2 * cos;
        double b2 = 1 - alpha * a;
        double a0 = 1 + alpha / a;
        double a1 = -2 * cos;
        double a2 = 1 - alpha / a;
        double w = 2 * Math.PI * frequency / sampleRate;
        double cos1 = Math.Cos(w);
        double sin1 = Math.Sin(w);
        double cos2 = Math.Cos(2 * w);
        double sin2 = Math.Sin(2 * w);
        double numeratorReal = b0 + b1 * cos1 + b2 * cos2;
        double numeratorImag = -b1 * sin1 - b2 * sin2;
        double denominatorReal = a0 + a1 * cos1 + a2 * cos2;
        double denominatorImag = -a1 * sin1 - a2 * sin2;
        double numerator = Math.Sqrt(numeratorReal * numeratorReal + numeratorImag * numeratorImag);
        double denominator = Math.Sqrt(denominatorReal * denominatorReal + denominatorImag * denominatorImag);
        return denominator > 0 && numerator > 0
            ? 20 * Math.Log10(numerator / denominator)
            : 0;
    }

    internal static bool HasIncludeDirective(string configText, string includeLine) =>
        configText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Any(line => line.Trim().Equals(includeLine, StringComparison.OrdinalIgnoreCase));

    internal static string GetConfigurationScopeNotice(string configText)
    {
        string? deviceScope = null;
        string? channelScope = null;
        string? stageScope = null;
        string? includeDeviceScope = null;
        string? includeChannelScope = null;
        string? includeStageScope = null;
        int whynotIncludeCount = 0;
        int conditionalDepth = 0;
        bool includeUnderConditional = false;
        bool hasOtherInclude = false;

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
            else if (command.Equals("If", StringComparison.OrdinalIgnoreCase))
                conditionalDepth++;
            else if (command.Equals("EndIf", StringComparison.OrdinalIgnoreCase))
                conditionalDepth = Math.Max(0, conditionalDepth - 1);
            else if (command.Equals("Include", StringComparison.OrdinalIgnoreCase))
            {
                if (value.Equals("WhynotEQ.txt", StringComparison.OrdinalIgnoreCase))
                {
                    whynotIncludeCount++;
                    if (whynotIncludeCount == 1)
                    {
                        includeDeviceScope = deviceScope;
                        includeChannelScope = channelScope;
                        includeStageScope = stageScope;
                        includeUnderConditional = conditionalDepth > 0;
                    }
                }
                else
                    hasOtherInclude = true;
            }
        }

        string? effectiveDeviceScope = whynotIncludeCount > 0 ? includeDeviceScope : deviceScope;
        string? effectiveChannelScope = whynotIncludeCount > 0 ? includeChannelScope : channelScope;
        string? effectiveStageScope = whynotIncludeCount > 0 ? includeStageScope : stageScope;

        var activeScopes = new List<string>();
        if (!string.IsNullOrWhiteSpace(effectiveDeviceScope) && !effectiveDeviceScope.Equals("all", StringComparison.OrdinalIgnoreCase))
            activeScopes.Add($"Device: {effectiveDeviceScope}");
        if (!string.IsNullOrWhiteSpace(effectiveChannelScope) && !effectiveChannelScope.Equals("all", StringComparison.OrdinalIgnoreCase))
            activeScopes.Add($"Channel: {effectiveChannelScope}");
        if (!string.IsNullOrWhiteSpace(effectiveStageScope))
            activeScopes.Add($"Stage: {effectiveStageScope}");

        var notices = new List<string>();
        if (activeScopes.Count > 0)
        {
            string scopeSubject = whynotIncludeCount > 0
                ? "The existing WhynotEQ include is under"
                : "The config ends under";
            notices.Add($"{scopeSubject} {string.Join("; ", activeScopes)}. This may limit where WhynotEQ is applied.");
        }
        if (whynotIncludeCount > 1)
            notices.Add($"Found {whynotIncludeCount} WhynotEQ include directives; the same EQ may be applied more than once. Keep only one.");
        if (includeUnderConditional)
            notices.Add("The WhynotEQ include is inside an If block and may be applied only when that condition is true.");
        if (hasOtherInclude)
            notices.Add("Existing Include directives may change the active scope; WhynotEQ only inspects config.txt and does not parse nested include files.");

        return notices.Count == 0 ? string.Empty : " " + string.Join(" ", notices);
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

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Cleanup is best-effort and must not hide the original write/move failure.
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
        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(tempPath, _settingsPath, overwrite: true);
        }
        finally
        {
            TryDeleteTemporaryFile(tempPath);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        try { ReadParametricControls(); }
        catch { /* Keep the last valid PEQ values if the user closes with an invalid edit in progress. */ }

        try { SaveSettings(); }
        catch { /* Portable settings are best-effort if the folder is read-only. */ }

        base.OnClosed(e);
    }

    internal sealed class ParametricFilter
    {
        public ParametricFilter() { }

        public bool Enabled { get; set; }
        public double Frequency { get; set; } = 1000;
        public double Gain { get; set; }
        public double Q { get; set; } = 1;
    }

    internal sealed class CustomPreset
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
