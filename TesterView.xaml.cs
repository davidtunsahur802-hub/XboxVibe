using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Windows.Gaming.Input;

namespace XboxVibe;

public partial class TesterView : UserControl
{
    private readonly StickPad _left = new("Левый стик"), _right = new("Правый стик");
    private readonly List<(GamepadButtons Button, FrameworkElement Glow)> _keys = new();
    private readonly FrameworkElement _lt, _rt;
    private readonly TranslateTransform _ls = new(), _rs = new();

    private static SolidColorBrush Hex(string c) => new((Color)ColorConverter.ConvertFromString(c));

    public TesterView()
    {
        InitializeComponent();
        Sticks.Children.Add(_left.View);
        Sticks.Children.Add(_right.View);

        const string lt = "M100,82 C103,25 125,8 150,10 C170,12 180,35 180,78 Z";
        const string rt = "M420,82 C417,25 395,8 370,10 C350,12 340,35 340,78 Z";
        Draw(lt, "#303030");
        Draw(rt, "#303030");
        _lt = Glow(Draw(lt, "#1ED9C6"), "#1ED9C6");
        _rt = Glow(Draw(rt, "#1ED9C6"), "#1ED9C6");
        Draw("M150,70 C190,60 330,60 370,70 C430,70 460,110 475,170 C495,240 510,310 465,320 C420,330 395,250 350,240 " +
             "L170,240 C125,250 100,330 55,320 C10,310 25,240 45,170 C60,110 90,70 150,70 Z", "#222222").Stroke = Hex("#107C10");

        Key(GamepadButtons.LeftShoulder, "M108,58 H190 V70 L108,76 Z", "#2ECC71");
        Key(GamepadButtons.RightShoulder, "M412,58 H330 V70 L412,76 Z", "#2ECC71");
        Key(GamepadButtons.DPadUp, "M190,172 h18 v17 h-18 Z", "#2ECC71");
        Key(GamepadButtons.DPadDown, "M190,207 h18 v17 h-18 Z", "#2ECC71");
        Key(GamepadButtons.DPadLeft, "M173,189 h17 v18 h-17 Z", "#2ECC71");
        Key(GamepadButtons.DPadRight, "M208,189 h17 v18 h-17 Z", "#2ECC71");
        Draw("M190,189 h18 v18 h-18 Z", "#303030");

        Round(GamepadButtons.Y, 385, 114, 14, "#F5C542", "Y");
        Round(GamepadButtons.X, 359, 140, 14, "#3B9EFF", "X");
        Round(GamepadButtons.B, 411, 140, 14, "#E5484D", "B");
        Round(GamepadButtons.A, 385, 166, 14, "#2ECC71", "A");
        Round(GamepadButtons.View, 232, 140, 10, "#FFFFFF", "⧉");
        Round(GamepadButtons.Menu, 288, 140, 10, "#FFFFFF", "≡");

        Draw(Circle(135, 140, 32), "#121212");
        Draw(Circle(320, 195, 30), "#121212");
        Round(GamepadButtons.LeftThumbstick, 135, 140, 22, "#2ECC71", "L", _ls);
        Round(GamepadButtons.RightThumbstick, 320, 195, 21, "#2ECC71", "R", _rs);
        Show(default);
    }

    private static Geometry Circle(double x, double y, double r) => new EllipseGeometry(new Point(x, y), r, r);

    private Path Draw(string data, string fill) => Draw(Geometry.Parse(data), fill);

    private Path Draw(Geometry data, string fill, Transform? move = null)
    {
        var path = new Path { Data = data, Fill = Hex(fill), Stroke = Hex("#555"), StrokeThickness = 1.5, RenderTransform = move };
        Pad.Children.Add(path);
        return path;
    }

    private static Path Glow(Path path, string color)
    {
        path.Opacity = 0;
        path.Effect = new DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString(color), BlurRadius = 30, ShadowDepth = 0 };
        return path;
    }

    private void Key(GamepadButtons button, string data, string color)
    {
        Draw(data, "#303030");
        _keys.Add((button, Glow(Draw(data, color), color)));
    }

    // Круглая кнопка: основа, вспышка и подпись
    private void Round(GamepadButtons button, double x, double y, double r, string color, string label, Transform? move = null)
    {
        Draw(Circle(x, y, r), "#303030", move).Stroke = Hex(color);
        var glow = Glow(Draw(Circle(x, y, r), color, move), color);
        _keys.Add((button, glow));
        var text = new TextBlock
        {
            Text = label, Width = 2 * r, TextAlignment = TextAlignment.Center, FontWeight = FontWeights.Bold,
            Foreground = Brushes.White, RenderTransform = move
        };
        Canvas.SetLeft(text, x - r);
        Canvas.SetTop(text, y - 9);
        Pad.Children.Add(text);
    }

    public void Show(GamepadReading g)
    {
        _left.Move(g.LeftThumbstickX, g.LeftThumbstickY);
        _right.Move(g.RightThumbstickX, g.RightThumbstickY);
        _ls.X = g.LeftThumbstickX * 12; _ls.Y = -g.LeftThumbstickY * 12;
        _rs.X = g.RightThumbstickX * 12; _rs.Y = -g.RightThumbstickY * 12;

        // Вспыхивает сразу, гаснет плавно
        foreach (var (button, glow) in _keys)
            glow.Opacity = (g.Buttons & button) != 0 ? 1 : glow.Opacity * 0.82;
        _lt.Opacity = g.LeftTrigger;
        _rt.Opacity = g.RightTrigger;
        TriggerText.Text = $"LT {g.LeftTrigger:P0}      RT {g.RightTrigger:P0}";
    }

    // Круг стика: точка, след крайних положений и числа
    private sealed class StickPad
    {
        private const double C = 110, R = 80;
        private readonly double[] _reach = new double[48];
        private int _last = -1;
        private readonly Polygon _trace = new() { Fill = Hex("#332ECC71"), Stroke = Hex("#2ECC71") };
        private readonly Ellipse _dot = new() { Width = 14, Height = 14, Fill = Brushes.White };
        private readonly TextBlock _info = new() { TextAlignment = TextAlignment.Center };
        public StackPanel View { get; } = new() { Margin = new Thickness(18, 0, 18, 0) };

        public StickPad(string title)
        {
            var canvas = new Canvas { Width = 2 * C, Height = 2 * C };
            var ring = new Ellipse { Width = 2 * R, Height = 2 * R, Stroke = Hex("#555"), Fill = Hex("#1E1E1E") };
            Canvas.SetLeft(ring, C - R);
            Canvas.SetTop(ring, C - R);
            canvas.Children.Add(ring);
            canvas.Children.Add(_trace);
            canvas.Children.Add(_dot);
            View.Children.Add(new TextBlock { Text = title, TextAlignment = TextAlignment.Center, FontSize = 16 });
            View.Children.Add(canvas);
            View.Children.Add(_info);
            Reset();
        }

        public void Reset() => Array.Clear(_reach);

        public void Move(double x, double y)
        {
            double length = Math.Sqrt(x * x + y * y), turn = (Math.Atan2(y, x) / Math.Tau + 1) % 1;
            int sector = (int)(turn * _reach.Length) % _reach.Length;
            if (length > 0.7)
            {
                int gap = _last < 0 ? 0 : (sector - _last + 72) % 48 - 24; // кратчайший путь по кругу
                if (Math.Abs(gap) > 12) gap = 0;
                for (int k = 0; k <= Math.Abs(gap); k++)
                {
                    int i = (sector - Math.Sign(gap) * k + 48) % 48;
                    _reach[i] = Math.Max(_reach[i], length);
                }
                _last = sector;
            }
            else _last = -1;
            Canvas.SetLeft(_dot, C + x * R - 7);
            Canvas.SetTop(_dot, C - y * R - 7);
            var points = new PointCollection();
            for (int i = 0; i < _reach.Length; i++)
            {
                if (_reach[i] == 0) continue;
                double a = (i + 0.5) / _reach.Length * Math.Tau;
                points.Add(new Point(C + Math.Cos(a) * _reach[i] * R, C - Math.Sin(a) * _reach[i] * R));
            }
            _trace.Points = points;
            // Погрешность считаем только после полного круга
            string error = _reach.All(v => v > 0.7) ? $"{_reach.Average(v => Math.Abs(v - 1)):P1}" : "сделайте круг";
            _info.Text = $"X {x:0.000}   Y {y:0.000}\nПогрешность: {error}";
            _info.Foreground = Hex(length is > 0.1 and < 0.25 ? "#FF6B6B" : "#AAA");
        }
    }
}
