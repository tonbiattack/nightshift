using System.Runtime.InteropServices;

namespace Nightshift.Core.Display;/// <summary>Win32 implementation of display off/on using the documented SC_MONITORPOWER command.</summary>
public sealed class NativeDisplayController : IDisplayController
{
    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSysCommand = 0x0112;
    private const int ScMonitorPower = 0xF170;
    private const int MonitorOff = 2;
    private const int MonitorOn = -1;
    private const uint SmtoAbortIfHung = 0x0002;

    public bool TurnOff() => Broadcast(MonitorOff);

    public bool TurnOn() => Broadcast(MonitorOn);

    private static bool Broadcast(int monitorPower)
    {
        var result = SendMessageTimeout(
            new IntPtr(HwndBroadcast),
            WmSysCommand,
            new IntPtr(ScMonitorPower),
            new IntPtr(monitorPower),
            SmtoAbortIfHung,
            1000,
            out _);
        return result != IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        uint flags,
        uint timeout,
        out IntPtr result);
}

/// <summary>
/// Receives GUID_CONSOLE_DISPLAY_STATE notifications through a user-mode power setting callback.
/// The callback may run on a system thread, so consumers should hand work off to their own thread.
/// </summary>
public sealed class NativeDisplayNotificationSource : IDisposable
{
    private const uint DeviceNotifyCallback = 2;
    private static readonly Guid ConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private NotifyCallback? _callback;
    private IntPtr _handle;

    /// <summary>True when the display turned on; false when it turned off/low power.</summary>
    public event Action<bool>? DisplayStateChanged;

    public bool Start()
    {
        if (_handle != IntPtr.Zero)
        {
            return true;
        }

        _callback = OnNotify;
        var callbackPointer = Marshal.GetFunctionPointerForDelegate(_callback);
        var parameters = new DeviceNotifySubscribeParameters
        {
            Callback = callbackPointer,
            Context = IntPtr.Zero
        };

        var guid = ConsoleDisplayState;
        var result = PowerSettingRegisterNotification(ref guid, DeviceNotifyCallback, ref parameters, out _handle);
        if (result != 0)
        {
            _handle = IntPtr.Zero;
            _callback = null;
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            PowerSettingUnregisterNotification(_handle);
            _handle = IntPtr.Zero;
        }

        _callback = null;
    }

    private uint OnNotify(IntPtr context, uint type, IntPtr setting)
    {
        try
        {
            if (setting == IntPtr.Zero)
            {
                return 0;
            }

            // POWER_SETTING_NOTIFY: GUID PowerSetting (0), ULONG DataLength (16), DWORD Data[0] (20).
            var guid = Marshal.PtrToStructure<Guid>(setting);
            if (guid != ConsoleDisplayState)
            {
                return 0;
            }

            var dataLength = unchecked((uint)Marshal.ReadInt32(setting, 16));
            if (dataLength < sizeof(int))
            {
                return 0;
            }

            var state = Marshal.ReadInt32(setting, 20);
            DisplayStateChanged?.Invoke(state != 0);
        }
        catch
        {
            // A failure while decoding a system notification must not escape into the system thread.
        }

        return 0;
    }

    private delegate uint NotifyCallback(IntPtr context, uint type, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceNotifySubscribeParameters
    {
        public IntPtr Callback;
        public IntPtr Context;
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerSettingRegisterNotification(
        ref Guid settingGuid,
        uint flags,
        ref DeviceNotifySubscribeParameters recipient,
        out IntPtr handle);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSettingUnregisterNotification(IntPtr handle);
}
