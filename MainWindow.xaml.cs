using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Gaming.Input;
using Windows.System.Power;

namespace XboxVibe;

public partial class MainWindow : Window
{
    private sealed class PadItem : INotifyPropertyChanged
    {
        private string _battery = "заряд н/д";

        public PadItem(Gamepad pad, int number)
        {
            Pad = pad;
            Number = number;
            Name = GetName(pad);
            Refresh();
        }

        public Gamepad Pad { get; }
        public int Number { get; }
        public string Name { get; }
        public string Title => $"{Name} #{Number}";

        public string Battery
        {
            get => _battery;
            private set
            {
                if (_battery == value) return;
                _battery = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Battery)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Refresh() => Battery = ReadBattery(Pad);

        public override string ToString() => $"{Title} · {Battery}";

        private static string GetName(Gamepad pad)
        {
            try
            {
                var name = RawGameController.FromGameController(pad)?.DisplayName;
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            catch (Exception) { /* имя недоступно */ }
            return "Геймпад";
        }

        private static string ReadBattery(Gamepad pad)
        {
            try
            {
                var r = pad.TryGetBatteryReport();
                if (r == null) return "заряд н/д";
                if (r.Status == BatteryStatus.NotPresent) return "по проводу";

                if (r.RemainingCapacityInMilliwattHours is int rem &&
                    r.FullChargeCapacityInMilliwattHours is int full && full > 0)
                {
                    int pct = Math.Clamp((int)Math.Round(rem * 100.0 / full), 0, 100);
                    return r.Status == BatteryStatus.Charging ? $"{pct}% (заряжается)" : $"{pct}%";
                }
                return r.Status == BatteryStatus.Charging ? "заряжается" : "заряд н/д";
            }
            catch (Exception) { return "заряд н/д"; }
        }
    }

    private readonly ObservableCollection<PadItem> _pads = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _batteryTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
    private Gamepad? _active;
    private CancellationTokenSource? _cts;
    private Button? _running;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        PadBox.ItemsSource = _pads;
        Tester.BackButton.Click += (_, _) => { StopAll(); Tester.Visibility = Visibility.Collapsed; };
        LoadModes();
        AddExtraModes();
        SourceInitialized += (_, _) =>
        {
            int dark = 1; // тёмный заголовок окна
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
        };

        // События приходят из фонового потока
        Gamepad.GamepadAdded += OnAdded;
        Gamepad.GamepadRemoved += OnRemoved;
        foreach (var pad in Gamepad.Gamepads) AddPad(pad);

        _timer.Tick += (_, _) => Update();
        _timer.Start();

        _batteryTimer.Tick += (_, _) => { foreach (var p in _pads) p.Refresh(); };
        _batteryTimer.Start();
    }

    private void OnAdded(object? s, Gamepad pad) => Dispatcher.BeginInvoke(() => AddPad(pad));
    private void OnRemoved(object? s, Gamepad pad) => Dispatcher.BeginInvoke(() => RemovePad(pad));

    private void AddPad(Gamepad pad)
    {
        if (_pads.Any(p => p.Pad.Equals(pad))) return;
        int n = 1;
        while (_pads.Any(p => p.Number == n)) n++;
        _pads.Add(new PadItem(pad, n));
        if (PadBox.SelectedItem == null) PadBox.SelectedIndex = 0;
        ShowStatus();
    }

    private void RemovePad(Gamepad pad)
    {
        var item = _pads.FirstOrDefault(p => p.Pad.Equals(pad));
        if (item == null) return;
        Send(item.Pad, new GamepadVibration());
        _pads.Remove(item);
        if (PadBox.SelectedItem == null && _pads.Count > 0) PadBox.SelectedIndex = 0;
        ShowStatus();
    }

    private void ShowStatus()
    {
        bool on = _pads.Count > 0;
        StatusDot.Fill = on ? Brushes.LimeGreen : Brushes.IndianRed;
        StatusText.Text = on ? $"Подключено: {_pads.Count}" : "Подключите геймпад";
    }

    private void PadChanged(object sender, SelectionChangedEventArgs e)
    {
        var next = (PadBox.SelectedItem as PadItem)?.Pad;
        if (_active != null)
        {
            StopAll();
            Send(_active, new GamepadVibration());
        }
        _active = next;
    }

    private static void Send(Gamepad pad, GamepadVibration v)
    {
        try { pad.Vibration = v; }
        catch (Exception) { /* устройство уже отключено */ }
    }

    // 60 раз в секунду: отправка на моторы и плавная подсветка
    private void Update()
    {
        double l = Out(SL), r = Out(SR), lt = Out(SLT), rt = Out(SRT);
        if (_active != null)
            Send(_active, new GamepadVibration { LeftMotor = l, RightMotor = r, LeftTrigger = lt, RightTrigger = rt });

        Ease(GlowL, l); Ease(GlowR, r);
        Ease(GlowLT, lt); Ease(GlowRT, rt);
        if (Tester.IsVisible) Tester.Show(_active?.GetCurrentReading() ?? default);
    }

    private static void Ease(UIElement glow, double level) =>
        glow.Opacity += (level - glow.Opacity) * 0.3;

    private void Set(double l, double r, double lt, double rt)
    {
        SL.Value = l * 100; SR.Value = r * 100; SLT.Value = lt * 100; SRT.Value = rt * 100;
    }

    private void CancelPreset()
    {
        _cts?.Cancel();
        _cts = null;
        _running?.ClearValue(BackgroundProperty);
        _running = null;
    }

    private void StopAll()
    {
        CancelPreset();
        Set(0, 0, 0, 0);
        foreach (var glow in new[] { GlowL, GlowR, GlowLT, GlowRT }) glow.Opacity = 0;
        if (_active != null) Send(_active, new GamepadVibration());
    }

    private void StopClick(object sender, RoutedEventArgs e) => StopAll();

    // Ручное управление прерывает пресет
    private void ManualInput(object sender, RoutedEventArgs e) => CancelPreset();

    private async void PresetClick(object sender, RoutedEventArgs e)
    {
        CancelPreset();
        var cts = _cts = new CancellationTokenSource();
        var t = cts.Token;
        _running = (Button)sender;
        _running.Background = new SolidColorBrush(Color.FromRgb(0x10, 0x7C, 0x10));
        try
        {
            var tag = ((Button)sender).Tag;
            await (tag is Func<CancellationToken, Task> run ? run(t) : tag is double[][] steps ? Play(steps, t) : (string)tag switch
            {
                "pulse" => Pulse(t),
                "wave" => Wave(t),
                "v8" => Engine(t),
                "storm" => Storm(t),
                "gun" => Gun(t),
                "boom" => Boom(t),
                "drift" => Drift(t),
                "rain" => Rain(t),
                "breath" => Breath(t),
                "pong" => Pong(t),
                "music" => Music(t),
                _ => Task.CompletedTask
            });
        }
        catch (OperationCanceledException) { }
        finally { cts.Dispose(); }
    }

    // Удары в такт любому звуку на ПК (плеер, YouTube, Spotify...): бочка слева, хлопок справа
    private async Task Music(CancellationToken t)
    {
        using var cap = new NAudio.Wave.WasapiLoopbackCapture();
        int fs = cap.WaveFormat.SampleRate, ch = cap.WaveFormat.Channels, bits = cap.WaveFormat.BitsPerSample;
        if (bits != 16 && bits != 32) return;

        // Три полосы: бас (<150 Гц), середина, верха (>2 кГц)
        double a1 = 1 - Math.Exp(-2 * Math.PI * 150 / fs);
        double a2 = 1 - Math.Exp(-2 * Math.PI * 2000 / fs);
        double lp1 = 0, lp2 = 0;
        double bass = 0, mid = 0, high = 0;
        var gate = new object();

        cap.DataAvailable += (_, e) =>
        {
            int bytes = bits / 8, frame = bytes * ch, n = e.BytesRecorded / frame;
            if (n == 0) return;
            double sb = 0, sm = 0, sh = 0;
            for (int i = 0; i < n; i++)
            {
                double mono = 0;
                for (int c = 0; c < ch; c++)
                {
                    int o = i * frame + c * bytes;
                    mono += bits == 32 ? BitConverter.ToSingle(e.Buffer, o) : BitConverter.ToInt16(e.Buffer, o) / 32768.0;
                }
                mono /= ch;
                lp1 += a1 * (mono - lp1);
                lp2 += a2 * (mono - lp2);
                double b = lp1, m = lp2 - lp1, h = mono - lp2;
                sb += b * b; sm += m * m; sh += h * h;
            }
            lock (gate)
            {
                bass = Math.Max(bass, Math.Sqrt(sb / n));
                mid = Math.Max(mid, Math.Sqrt(sm / n));
                high = Math.Max(high, Math.Sqrt(sh / n));
            }
        };

        cap.StartRecording();
        try
        {
            // Режим «только удары»: короткий толчок на каждую бочку и каждый хлопок, между ними тишина
            const double Gate = 0.35;   // минимальная громкость, чтобы считаться ударом
            const double Rise = 1.4;    // во сколько раз удар должен быть громче «фона» (больше = меньше ударов)
            const int Tick = 20;

            double pb = 0.01, pm = 0.01, ph = 0.01;      // пики для автогромкости
            double avgK = 0, avgS = 0, prevK = 0, prevS = 0;
            double pulseL = 0, pulseR = 0;
            int coolK = 0, coolS = 0;

            while (true)
            {
                double b, m, h;
                lock (gate) { b = bass; m = mid; h = high; bass = mid = high = 0; }

                pb = Math.Max(Math.Max(pb * 0.995, b), 0.01);
                pm = Math.Max(Math.Max(pm * 0.995, m), 0.01);
                ph = Math.Max(Math.Max(ph * 0.995, h), 0.01);
                double nk = b / pb;                           // бочка (бас)
                double ns = Math.Max(m / pm, h / ph * 0.8);   // хлопок / снейр

                if (coolK > 0) coolK--;
                if (coolS > 0) coolS--;

                if (coolK == 0 && nk > Gate && nk > avgK * Rise + 0.1 && nk > prevK)
                {
                    pulseL = Math.Clamp(0.5 + 0.5 * nk, 0, 1);
                    coolK = 7;   // не чаще ~7 раз в секунду
                }
                if (coolS == 0 && ns > Gate && ns > avgS * Rise + 0.1 && ns > prevS)
                {
                    pulseR = Math.Clamp(0.5 + 0.5 * ns, 0, 1);
                    coolS = 8;
                }

                avgK = avgK * 0.9 + nk * 0.1;
                avgS = avgS * 0.9 + ns * 0.1;
                prevK = nk; prevS = ns;

                // Толчок: мотор и курок с одной стороны, затухает примерно за 100 мс
                Set(pulseL, pulseR * 0.8, pulseL * 0.7, pulseR * 0.6);
                pulseL = pulseL < 0.06 ? 0 : pulseL * 0.55;
                pulseR = pulseR < 0.06 ? 0 : pulseR * 0.55;

                await Wait(Tick, t);
            }
        }
        finally
        {
            cap.StopRecording();
            Set(0, 0, 0, 0);
        }
    }

    private async Task Pulse(CancellationToken t)
    {
        async Task Beat(double power, int ms)
        {
            Set(power, power * 0.4, power * 0.25, power * 0.25);
            await Wait(ms, t);
            Set(0, 0, 0, 0);
        }
        while (true)
        {
            await Beat(1.0, 110);            // «тук»
            await Wait(120, t);
            await Beat(0.6, 90);             // «тук» слабее
            await Wait(620, t);
        }
    }

    private async Task Wave(CancellationToken t)
    {
        // Порядок: левый мотор → LT → RT → правый мотор
        static double Bump(double phase, double center) =>
            Math.Max(0, 1 - Math.Abs(phase - center) / 1.2);
        for (double x = 0; ; x = (x + 0.08) % 5)
        {
            Set(Bump(x, 0.5), Bump(x, 3.5), Bump(x, 1.5), Bump(x, 2.5));
            await Wait(25, t);
        }
    }

    private async Task Engine(CancellationToken t)
    {
        for (int i = 0; ; i++)
        {
            // 4 с разгона, затем сброс оборотов («переключение передачи»)
            double rpm = (i % 160) / 160.0;
            double fire = Math.Sin(i * (0.7 + rpm * 1.8)) * 0.5 + 0.5;
            Set(0.3 + rpm * 0.45 + fire * 0.25, 0.05 + rpm * 0.35,
                rpm * 0.2 * fire, 0.05 + rpm * rpm * 0.6);
            await Wait(25, t);
        }
    }

    private async Task Storm(CancellationToken t)
    {
        var rnd = Random.Shared;
        double Hit() => rnd.NextDouble() < 0.25 ? 0 : 0.5 + rnd.NextDouble() * 0.5;
        while (true)
        {
            Set(Hit(), Hit(), Hit(), Hit());
            await Wait(rnd.Next(50, 160), t);
        }
    }

    private async Task Gun(CancellationToken t)
    {
        while (true)
        {
            for (int i = 0; i < 6; i++)
            {
                Set(0.2, 0.7, 0, 1); await Wait(45, t);
                Set(0, 0, 0, 0); await Wait(55, t);
            }
            await Wait(500, t);
        }
    }

    private async Task Boom(CancellationToken t)
    {
        while (true)
        {
            for (double p = 1; p > 0.03; p *= 0.92)
            {
                Set(p, p * p, p * p * p, p * p * p);
                await Wait(30, t);
            }
            Set(0, 0, 0, 0);
            await Wait(900, t);
        }
    }

    private async Task Drift(CancellationToken t)
    {
        for (double x = 0; ; x += 0.12)
        {
            double side = (Math.Sin(x * 0.4) + 1) / 2, grit = Random.Shared.NextDouble() * 0.3;
            Set(side * 0.6 + grit, (1 - side) * 0.6 + grit, side * 0.4, (1 - side) * 0.4);
            await Wait(30, t);
        }
    }

    private async Task Rain(CancellationToken t)
    {
        var r = Random.Shared;
        while (true)
        {
            var v = new double[4];
            v[r.Next(4)] = 0.15 + r.NextDouble() * 0.45;
            Set(v[0], v[1], v[2], v[3]); await Wait(35, t);
            Set(0, 0, 0, 0); await Wait(r.Next(20, 140), t);
        }
    }

    private async Task Breath(CancellationToken t)
    {
        for (double x = 0; ; x += 0.04)
        {
            double p = (1 - Math.Cos(x)) / 2;
            Set(p * 0.7, p * 0.7, p * 0.35, p * 0.35);
            await Wait(30, t);
        }
    }

    private async Task Pong(CancellationToken t)
    {
        while (true)
        {
            Set(0.9, 0, 0, 0); await Wait(140, t);
            Set(0, 0, 0.7, 0); await Wait(100, t);
            Set(0, 0, 0, 0); await Wait(120, t);
            Set(0, 0.9, 0, 0); await Wait(140, t);
            Set(0, 0, 0, 0.7); await Wait(100, t);
            Set(0, 0, 0, 0); await Wait(120, t);
        }
    }

    private void OpenTesterClick(object sender, RoutedEventArgs e)
    {
        StopAll();
        Tester.Visibility = Visibility.Visible;
    }

    private static Task Wait(int ms, CancellationToken t) => Task.Delay(ms, t);

    private double Out(Slider s) => s.Value / 100 * Power.Value / 100;

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        _batteryTimer.Stop();
        Gamepad.GamepadAdded -= OnAdded;
        Gamepad.GamepadRemoved -= OnRemoved;
        StopAll();
        foreach (var p in _pads) Send(p.Pad, new GamepadVibration());
        base.OnClosing(e);
    }
}
