using System.Windows;
using Windows.Gaming.Input;

namespace XboxVibe;

public partial class App : Application
{
    public App()
    {
        // Даже при аварии не оставляем моторы включёнными
        DispatcherUnhandledException += (_, _) =>
        {
            foreach (var pad in Gamepad.Gamepads) pad.Vibration = new GamepadVibration();
        };
    }
}
