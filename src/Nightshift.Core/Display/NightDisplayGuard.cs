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
/// Keeps the display off while night mode is active, without fighting the user. While mouse or
/// keyboard input is recent, the display is left alone so the PC stays usable. Once input has
/// been idle for the grace period, the display is turned off (for example when a notification or
/// another application woke it while nobody was operating the PC). This does not depend on the
/// power-plan idle timeout or media display power requests. <see cref="Wake"/> turns the display
/// on and leaves the guard for the temporary-wake period.
/// </summary>
public sealed class NightDisplayGuard
{
    public const int DefaultGraceSeconds = 10;

    private readonly IDisplayController _display;
    private readonly Func<DateTime> _utcNow;
    private readonly object _gate = new();
    private readonly object _displayGate = new();

    private bool _nightActive;
    private bool _displayOn = true;
    private DateTime? _displayOnSince;
    private DateTime? _lastOffRequestUtc;
    private int _offRequests;
    private int _onRequests;

    public NightDisplayGuard(IDisplayController display)
        : this(display, () => DateTime.UtcNow)
    {
    }

    public NightDisplayGuard(IDisplayController display, Func<DateTime> utcNow)
    {
        _display = display ?? throw new ArgumentNullException(nameof(display));
        _utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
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

    public DateTime? LastOffRequestUtc
    {
        get
        {
            lock (_gate)
            {
                return _lastOffRequestUtc;
            }
        }
    }

    public void SetNightActive(bool active)
    {
        lock (_gate)
        {
            _nightActive = active;
            if (active)
            {
                // Entering night mode starts a grace period if the display is on.
                _displayOnSince = _displayOn ? _utcNow() : null;
            }
            else
            {
                _displayOnSince = null;
            }
        }
    }

    /// <summary>
    /// Called when Windows reports that the display state changed. A display that turned on
    /// (manual wake or a system wake) gets the grace period before it is turned off again.
    /// The notification only records the state so the callback thread never blocks on a
    /// synchronous display command.
    /// </summary>
    public void OnDisplayState(bool on)
    {
        lock (_gate)
        {
            _displayOn = on;
            _displayOnSince = on ? _utcNow() : null;
        }
    }

    /// <summary>
    /// Enforces the night display policy while night mode is active. The display is turned off
    /// only when:
    /// - it is currently known to be on,
    /// - the last input is older than the grace period (the user is not operating the PC), and
    /// - the display has been on for at least the grace period.
    /// Otherwise the display is left alone so manual operation stays usable.
    /// </summary>
    public void EnforceOff(TimeSpan idleTime, int graceSeconds = DefaultGraceSeconds)
    {
        lock (_displayGate)
        {
            var now = _utcNow();
            var grace = TimeSpan.FromSeconds(Math.Max(0, graceSeconds));

            lock (_gate)
            {
                if (!_nightActive || !_displayOn)
                {
                    return;
                }

                if (idleTime < grace)
                {
                    // The user is operating the PC: never fight their input.
                    return;
                }

                if (_displayOnSince is { } onSince && now - onSince < grace)
                {
                    // The display just turned on (for example by a notification); give it a
                    // grace period before turning it off again.
                    return;
                }
            }

            Interlocked.Increment(ref _offRequests);
            var turnedOff = _display.TurnOff();
            lock (_gate)
            {
                _lastOffRequestUtc = now;
                if (turnedOff)
                {
                    _displayOn = false;
                    _displayOnSince = null;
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
                _displayOnSince = null;
            }

            Interlocked.Increment(ref _onRequests);
            _display.TurnOn();
        }
    }

    /// <summary>Re-activates night guarding after a temporary wake without turning the display on.</summary>
    public void ResumeNightAfterWake()
    {
        lock (_gate)
        {
            _nightActive = true;
            _displayOnSince = _displayOn ? _utcNow() : null;
        }
    }
}
