using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace XboxVibe;

public partial class MainWindow
{
    private sealed record Step(double Left, double Right, double Lt, double Rt, int Ms,
        bool Smooth, int Repeat, List<Step>? Steps);
    private sealed record Preset(string Name, List<Step> Steps, bool? Loop);

    private readonly Dictionary<string, (Button Button, string File)> _loaded = new();
    private static readonly string PresetDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XboxVibe", "presets");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private void LoadModes()
    {
        if (!Directory.Exists(PresetDir)) return;
        foreach (var file in Directory.GetFiles(PresetDir, "*.json"))
        {
            try { ShowPreset(Read(file), file); }
            catch (Exception e) { Warn($"{Path.GetFileName(file)}: {e.Message}"); }
        }
    }

    private static Preset Read(string file) => Parse(File.ReadAllText(file));

    private static Preset Parse(string json)
    {
        var p = JsonSerializer.Deserialize<Preset>(json, JsonOptions);
        if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Steps is null)
            throw new InvalidDataException("нужны поля name и steps");
        if (Expand(p).Length == 0) throw new InvalidDataException("в пресете нет шагов");
        return p;
    }

    // Разворачивает группы с repeat в плоский список: L, R, LT, RT, мс, плавность
    private static double[][] Expand(Preset preset)
    {
        var result = new List<double[]>();
        void Add(List<Step> steps, int depth)
        {
            if (depth > 5) throw new InvalidDataException("слишком много вложенных групп");
            foreach (var s in steps)
            {
                if (s is null) throw new InvalidDataException("пустой шаг (null)");
                int times = Math.Clamp(s.Repeat, 1, 100);
                for (int i = 0; i < times; i++)
                {
                    if (s.Steps != null) { Add(s.Steps, depth + 1); continue; }
                    if (s.Ms < 20) throw new InvalidDataException("ms в каждом шаге должно быть не меньше 20");
                    if (result.Count >= 10000) throw new InvalidDataException("больше 10000 шагов");
                    result.Add(new[] { s.Left / 100, s.Right / 100, s.Lt / 100, s.Rt / 100, s.Ms, s.Smooth ? 1.0 : 0 });
                }
            }
        }
        Add(preset.Steps, 0);
        return result.ToArray();
    }

    private void LoadJsonClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Пресет JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var preset = Read(dialog.FileName);
            // Копия в AppData, чтобы пресет остался после перезапуска
            Directory.CreateDirectory(PresetDir);
            var copy = Path.Combine(PresetDir, Path.GetFileName(dialog.FileName));
            if (!string.Equals(Path.GetFullPath(dialog.FileName), copy, StringComparison.OrdinalIgnoreCase))
                File.Copy(dialog.FileName, copy, true);
            ShowPreset(preset, copy);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    private void ShowPreset(Preset preset, string file)
    {
        // Пресет с тем же названием или из того же файла заменяется
        foreach (var (name, old) in _loaded.ToList())
        {
            if (name != preset.Name && !old.File.Equals(file, StringComparison.OrdinalIgnoreCase)) continue;
            Presets.Children.Remove(old.Button);
            _loaded.Remove(name);
            if (!old.File.Equals(file, StringComparison.OrdinalIgnoreCase)) File.Delete(old.File);
        }

        var steps = Expand(preset);
        bool loop = preset.Loop ?? true;
        var button = new Button
        {
            Content = "★ " + preset.Name, Height = 48, FontSize = 14, Margin = new Thickness(4),
            ToolTip = "Правая кнопка мыши: удалить",
            Tag = new Func<CancellationToken, Task>(t => Play(steps, t, loop))
        };
        button.Click += PresetClick;
        button.MouseRightButtonUp += (_, _) =>
        {
            if (MessageBox.Show($"Удалить «{preset.Name}»?", "Xbox Vibe", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            StopAll();
            try { File.Delete(file); }
            catch (Exception ex) { Warn(ex.Message); return; }
            Presets.Children.Remove(button);
            _loaded.Remove(preset.Name);
        };
        _loaded[preset.Name] = (button, file);
        Presets.Children.Insert(0, button);
    }

    private static void Warn(string text) =>
        MessageBox.Show(text, "Не удалось загрузить пресет", MessageBoxButton.OK, MessageBoxImage.Warning);

    private async Task Play(double[][] steps, CancellationToken t, bool loop = true)
    {
        var now = new double[4];
        do
            foreach (var s in steps)
            {
                int ms = (int)s[4];
                if (s[5] > 0) // плавный переход от прошлых уровней
                {
                    var from = (double[])now.Clone();
                    int frames = Math.Max(1, ms / 20);
                    for (int i = 1; i <= frames; i++)
                    {
                        for (int m = 0; m < 4; m++) now[m] = from[m] + (s[m] - from[m]) * i / frames;
                        Set(now[0], now[1], now[2], now[3]);
                        await Wait(ms / frames, t);
                    }
                }
                else
                {
                    Array.Copy(s, now, 4);
                    Set(now[0], now[1], now[2], now[3]);
                    await Wait(ms, t);
                }
            }
        while (loop);
        Set(0, 0, 0, 0);
        CancelPreset();
    }
}
