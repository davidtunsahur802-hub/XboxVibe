using System.Windows;
using System.Windows.Controls;

namespace XboxVibe;

public partial class MainWindow
{
    private void AddExtraModes()
    {
        AddExtra("♥ Для меня", ForMe, 0);
        AddExtra("♪ Jingle Bells", JingleBells, 1);
    }

    private void AddExtra(string name, Func<CancellationToken, Task> mode, int index)
    {
        var button = new Button { Content = name, Tag = mode, Height = 48, FontSize = 14, Margin = new Thickness(4) };
        button.Click += PresetClick;
        Presets.Children.Insert(index, button);
    }

    // Чем глубже нажат курок, тем сильнее вибрирует его сторона
    private async Task ForMe(CancellationToken t)
    {
        while (true)
        {
            var reading = _active?.GetCurrentReading();
            double left = reading?.LeftTrigger ?? 0, right = reading?.RightTrigger ?? 0;
            Set(left, right, left, right);
            await Task.Delay(15, t);
        }
    }

    // Припев: нота и длительность в долях. Чем выше нота, тем сильнее сигнал
    private async Task JingleBells(CancellationToken t)
    {
        const string song =
            "E1 E1 E2 E1 E1 E2 E1 G1 C1.5 D.5 E4 " +
            "F1 F1 F1.5 F.5 F1 E1 E1 E.5 E.5 E1 D1 D1 E1 D2 G2 " +
            "E1 E1 E2 E1 E1 E2 E1 G1 C1.5 D.5 E4 " +
            "F1 F1 F1.5 F.5 F1 E1 E1 E.5 E.5 G1 G1 F1 D1 C4";
        const int beat = 260, gap = 70;
        while (true)
        {
            foreach (var note in song.Split(' '))
            {
                double level = note[0] switch { 'C' => 0.35, 'D' => 0.5, 'E' => 0.65, 'F' => 0.8, _ => 1 };
                double length = double.Parse(note[1..], System.Globalization.CultureInfo.InvariantCulture);
                Set(level * 0.5, level, level * 0.6, level * 0.6);
                await Task.Delay((int)(length * beat) - gap, t);
                Set(0, 0, 0, 0);
                await Task.Delay(gap, t);
            }
            await Task.Delay(1200, t);
        }
    }
}
