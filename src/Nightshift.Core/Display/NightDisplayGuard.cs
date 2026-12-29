namespace Nightshift.Core.Display;

/// <summary>Abstraction over the physical display power state. Tests replace it with an in-memory implementation.</summary>
public interface IDisplayController
{
    /// <summary>Requests that the display turn off (standby). Returns false when Windows rejects the request.</summary>
    bool TurnOff();

    /// <summary>Requests that the display turn on.</summary>
    bool TurnOn();
}

/// <summary>
/// Keeps the display off while night mode is active. Operating the PC (mouse, keyboard, remote
/// input, or another application) can wake the display; the periodic <see cref="EnforceOff"/>
/// request turns it back off. This does not depend on the power-plan idle timeout or media
/// display power requests. <see cref="Wake"/> turns the display on and leaves the guard.
/// </summary>
public sealed class NightDisplayGuard
{
    private readonly IDisplayController _display;
    private readonly object _gate = new();
    private readonly object _displayGate = new();

    private bool _nightActive;
    private bool _displayOn = true;
    private int _offRequests;
    private int _onRequests;

    public NightDisplayGuard(IDisplayController display)
    {
        _display = display ?? throw new ArgumentNullException(nameof(display));
    }

    public bool NightActive
    {
        get
        {
            lock (_gate)
            {
                return _nightActive;
            }
        }
    }

    public bool DisplayOn
    {
        get
        {
            lock (_gate)
            {
                return _displayOn;
            }
        }
    }

    public int OffRequestCount => Volatile.Read(ref _offRequests);
    public int OnRequestCount => Volatile.Read(ref _onRequests);

    public void SetNightActive(bool active)
    {
        lock (_gate)
        {
            _nightActive = active;
        }
    }

    /// <summary>
    /// Called when Windows reports that the display state changed. During night mode the
    /// periodic enforcement turns the display back off; the notification only records the state
    /// so the callback thread never blocks on a synchronous display command.
    /// </summary>
    public void OnDisplayState(bool on)
    {
        lock (_gate)
        {
            _displayOn = on;
        }
    }

    /// <summary>
    /// Enforces the night display policy immediately: while night mode is active the display
    /// must stay off, independent of user input, the idle timeout, or media power requests.
    /// Called periodically, so a missed display-state notification cannot leave the screen on.
    /// </summary>
    public void EnforceOff()
    {
        lock (_displayGate)
        {
            lock (_gate)
            {
                if (!_nightActive)
                {
                    return;
                }
            }

            Interlocked.Increment(ref _offRequests);
            var turnedOff = _display.TurnOff();
            lock (_gate)
            {
                if (turnedOff)
                {
                    _displayOn = false;
                }
            }
        }
    }

    /// <summary>Turns the display on and leaves night guarding (temporary wake / normal mode).</summary>
    public void Wake()
    {
        lock (_displayGate)
        {
            lock (_gate)
            {
                _nightActive = false;
                _displayOn = true;
            }

            Interlocked.Increment(ref _onRequests);
            _display.TurnOn();
        }
    }
}
