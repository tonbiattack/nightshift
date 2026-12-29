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

    [Fact]
    public void NightActive_TurnOff_IsForcedImmediately()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);

        guard.EnforceOff();

        Assert.Equal(1, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void Inactive_DoesNotTurnOff()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);

        guard.EnforceOff();

        Assert.Equal(0, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void DisplayWakes_DuringNight_IsTurnedOffAgain()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);
        guard.EnforceOff();

        guard.OnDisplayState(true);
        guard.EnforceOff();

        Assert.Equal(2, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void EnforceOff_RepeatsRequest_EvenWhenDisplayReportsOn()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);

        guard.EnforceOff();
        guard.EnforceOff();

        Assert.Equal(2, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void DisplayOnEvent_Alone_DoesNotBlockOrLoop()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);

        guard.OnDisplayState(true);

        Assert.Equal(0, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void DisplayWakes_AfterNightEnforce_IsTurnedOffAgain()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);
        guard.EnforceOff();

        guard.OnDisplayState(true);
        guard.EnforceOff();

        Assert.Equal(2, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }

    [Fact]
    public void FailedOffRequest_KeepsDisplayOn_AndRetries()
    {
        var display = new FakeDisplayController { AcceptOff = false };
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);

        guard.EnforceOff();
        guard.EnforceOff();

        Assert.Equal(2, display.OffCalls);
        Assert.True(guard.DisplayOn);
    }

    [Fact]
    public void Wake_ClearsNightAndTurnsDisplayOn()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);
        guard.EnforceOff();

        guard.Wake();

        Assert.Equal(1, display.OnCalls);
        Assert.False(guard.NightActive);
        Assert.True(guard.DisplayOn);

        guard.EnforceOff();
        Assert.Equal(1, display.OffCalls);
    }

    [Fact]
    public void ReActivatingNight_ForcesDisplayOff()
    {
        var display = new FakeDisplayController();
        var guard = new NightDisplayGuard(display);
        guard.SetNightActive(true);
        guard.EnforceOff();
        guard.Wake();

        guard.SetNightActive(true);
        guard.EnforceOff();

        Assert.Equal(2, display.OffCalls);
        Assert.False(guard.DisplayOn);
    }
}
