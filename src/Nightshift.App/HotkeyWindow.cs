using System.Runtime.InteropServices;

namespace Nightshift.App;

/// <summary>
/// Hidden message window that receives WM_HOTKEY. Registering a hotkey needs a window handle and
/// a message loop; the tray app's UI thread provides both.
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint VirtualKeyN = 0x4E;
    private const int HotkeyId = 0x4E53;

    public event Action? Pressed;

    public bool Registered { get; private set; }

    public bool Register()
    {
        CreateHandle(new CreateParams { Caption = "NightshiftHotkeyWindow" });
        Registered = RegisterHotKey(Handle, HotkeyId, ModControl | ModAlt | ModNoRepeat, VirtualKeyN);
        return Registered;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Registered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            Registered = false;
        }

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
