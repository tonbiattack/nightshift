using Nightshift.Core.Display;

namespace Nightshift.Core.Tests;

public sealed class NightDisplayGuardTests
{
    private sealed class FakeDisplayController : IDisplayController
    {
        public int OffCalls { get; private set; }
        public int OnCalls { get; private set; }
        public bool AcceptOff { get; set; } = true;

        public bool TurnOff()
        {
            OffCalls++;
            return AcceptOff;
        }

        public bool TurnOn()
        {
            OnCalls++;
            return true;
        }
    }

    private sealed class FakeClock
    {
        public DateTime UtcNow { get; set; } = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);

        public void Advance(double seconds) => UtcNow = UtcNow.AddSeconds(seconds);
    }

    private static (NightDisplayGuard Guard, FakeDisplayController Display, FakeClock Clock) CreateActive()
    {
        var display = new FakeDisplayController();
        var clock = new FakeClock();
        var guard = new NightDisplayGuard(display, () => clock.UtcNow);
        guard.SetNightActive(true);
        return (guard, display, clock);
    }

    [Fact]
    public void IdleLongerThanGrace_TurnsOffAfterNightGrace()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(10);

        guard.EnforceOff(TimeSpan.FromSeconds(11));

        Assert.Equal(1, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void RecentInput_DoesNotTurnOff_WhileInputContinues()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(30);
        guard.OnDisplayState(true);
        clock.Advance(1);

        guard.EnforceOff(TimeSpan.FromSeconds(1));

        Assert.Equal(0, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void InputStops_ThenDisplayTurnsOffAfterGrace()
    {
        var (guard, display, clock) = CreateActive();
        guard.OnDisplayState(true);

        guard.EnforceOff(TimeSpan.FromSeconds(3));
        Assert.Equal(0, display.OffCalls);

        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(1, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void FreshNightMode_WaitsForGraceBeforeForcingOff()
    {
        var (guard, display, clock) = CreateActive();

        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(0, display.OffCalls);

        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(1, display.OffCalls);

        clock.Advance(1);
        guard.OnDisplayState(true);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(1, display.OffCalls);

        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(2, display.OffCalls);
    }

    [Fact]
    public void Inactive_DoesNotTurnOff()
    {
        var display = new FakeDisplayController();
        var clock = new FakeClock();
        var guard = new NightDisplayGuard(display, () => clock.UtcNow);

        guard.EnforceOff(TimeSpan.FromSeconds(60));

        Assert.Equal(0, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void FailedOffRequest_KeepsDisplayOn_AndRetries()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(10);
        display.AcceptOff = false;

        guard.EnforceOff(TimeSpan.FromSeconds(11));
        guard.EnforceOff(TimeSpan.FromSeconds(11));

        Assert.Equal(2, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void Wake_ClearsNightAndTurnsDisplayOn()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));

        guard.Wake();

        Assert.Equal(1, display.OnCalls);
        Assert.False(guard.NightActive);
        Assert.True(guard.DisplayOn);

        guard.EnforceOff(TimeSpan.FromSeconds(60));
        Assert.Equal(1, display.OffCalls);
    }

    [Fact]
    public void ResumeNightAfterWake_KeepsDisplayOnUntilGrace()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        guard.Wake();

        guard.ResumeNightAfterWake();
        Assert.True(guard.NightActive);
        Assert.Equal(1, display.OffCalls);

        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(1, display.OffCalls);

        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(2, display.OffCalls);
    }

    [Fact]
    public void ReActivatingNight_ForcesDisplayOffAfterGrace()
    {
        var (guard, display, clock) = CreateActive();
        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        guard.Wake();

        guard.SetNightActive(true);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(1, display.OffCalls);

        clock.Advance(10);
        guard.EnforceOff(TimeSpan.FromSeconds(11));
        Assert.Equal(2, display.OffCalls);
    }
}
