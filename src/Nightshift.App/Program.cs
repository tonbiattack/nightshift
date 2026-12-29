using Nightshift.Core.Power;
using Nightshift.Core.Service;
using Nightshift.Core.State;

namespace Nightshift.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var singleInstance = new Mutex(true, @"Local\Nightshift.TrayApp", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                Strings.AlreadyRunning,
                Strings.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var statePath = SessionStore.DefaultStateFilePath;
        var state = new SessionStore(statePath);
        var power = new NativePowerController();
        var service = new ModeService(power, state, new NativePowerSourceMonitor());

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext(service));
    }
}
