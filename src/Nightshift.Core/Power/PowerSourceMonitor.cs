using System.Runtime.InteropServices;

namespace Nightshift.Core.Power;

public interface IPowerSourceMonitor
{
    /// <summary>True on AC, false on battery, null when Windows cannot report it.</summary>
    bool? IsOnAcPower();
}

public sealed class NativePowerSourceMonitor : IPowerSourceMonitor
{
    public bool? IsOnAcPower()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return null;
        }

        return status.AcLineStatus switch
        {
            0 => false,
            1 => true,
            _ => null
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}
