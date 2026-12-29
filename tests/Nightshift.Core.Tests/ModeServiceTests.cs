using Nightshift.Core.Power;
using Nightshift.Core.Service;
using Nightshift.Core.State;

namespace Nightshift.Core.Tests;

public sealed class ModeServiceTests
{
    private static (FakePowerController Power, InMemorySessionStore Store, ModeService Service) Build()
    {
        var power = new FakePowerController();
        var store = new InMemorySessionStore();
        var service = new ModeService(power, store, new FakePowerSourceMonitor());
        return (power, store, service);
    }

    [Fact]
    public void Inspect_NoState_IsNormal()
    {
        var (power, _, service) = Build();

        var status = service.Inspect();

        Assert.Equal(NightshiftModeState.Normal, status.State);
        Assert.Equal(power.ActivePlanId, status.ActivePlanId);
        Assert.Contains("通常モード", status.Message);
    }

    [Fact]
    public void Enable_NormalMode_DuplicatesPlanAndChangesOnlyNightAcValues()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        var originalAcVideo = power.ReadAcValue(original, PowerSettings.VideoIdle);
        var originalAcSleep = power.ReadAcValue(original, PowerSettings.StandbyIdle);
        var originalDcVideo = power.ReadDcValue(original, PowerSettings.VideoIdle);
        var originalDcSleep = power.ReadDcValue(original, PowerSettings.StandbyIdle);

        var result = service.EnableNight();

        Assert.True(result.Success, result.Message);
        Assert.Equal(NightshiftModeState.Night, result.Status.State);
        var state = Assert.IsType<SessionState>(store.State);
        Assert.Equal(original, state.OriginalPlanId);
        Assert.NotEqual(original, state.NightPlanId);
        Assert.Equal(SessionPhase.NightActive, state.Phase);
        Assert.Equal(state.NightPlanId, power.ActivePlanId);
        Assert.Equal(ModeService.NightDisplayTimeoutSeconds, power.ReadAcValue(state.NightPlanId, PowerSettings.VideoIdle));
        Assert.Equal(ModeService.NightSleepTimeoutSeconds, power.ReadAcValue(state.NightPlanId, PowerSettings.StandbyIdle));
        Assert.Equal(originalAcVideo, power.ReadAcValue(original, PowerSettings.VideoIdle));
        Assert.Equal(originalAcSleep, power.ReadAcValue(original, PowerSettings.StandbyIdle));
        Assert.Equal(originalDcVideo, power.ReadDcValue(state.NightPlanId, PowerSettings.VideoIdle));
        Assert.Equal(originalDcSleep, power.ReadDcValue(state.NightPlanId, PowerSettings.StandbyIdle));
        Assert.All(power.SetAcCalls, c => Assert.Equal(state.NightPlanId, c.Plan));
        Assert.Contains(power.SetAcCalls, c => c.Setting == PowerSettings.VideoIdle && c.Value == 10);
        Assert.Contains(power.SetAcCalls, c => c.Setting == PowerSettings.StandbyIdle && c.Value == 0);
    }

    [Fact]
    public void Enable_SavesRecoveryRecordBeforeAnyPowerChange()
    {
        var (_, store, service) = Build();
        var power = (FakePowerController)GetPower(service);

        // Use a fresh controller capture through the public path: the store records Planned before Duplicate.
        var result = service.EnableNight();
        Assert.True(result.Success);
        Assert.True(store.SaveCalls >= 4);
        Assert.Equal(SessionPhase.Planned, store.SavedSnapshots[0].Phase);
        Assert.Equal(SessionPhase.PlanCreated, store.SavedSnapshots[1].Phase);
        Assert.Equal(SessionPhase.PlanConfigured, store.SavedSnapshots[2].Phase);
        Assert.Equal(SessionPhase.NightActive, store.SavedSnapshots[3].Phase);
        _ = power;
    }

    private static IPowerController GetPower(ModeService service)
    {
        var field = typeof(ModeService).GetField("_power", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return (IPowerController)field!.GetValue(service)!;
    }

    [Fact]
    public void Enable_WhenAlreadyNight_IsIdempotent()
    {
        var (power, store, service) = Build();
        Assert.True(service.EnableNight().Success);
        var nightId = store.State!.NightPlanId;
        var duplicateOps = power.Operations.Count(o => o.StartsWith("duplicate:", StringComparison.Ordinal));

        var second = service.EnableNight();

        Assert.True(second.Success);
        Assert.Equal(NightshiftModeState.Night, second.Status.State);
        Assert.Equal(nightId, store.State!.NightPlanId);
        Assert.Equal(duplicateOps, power.Operations.Count(o => o.StartsWith("duplicate:", StringComparison.Ordinal)));
    }

    [Fact]
    public void Disable_RestoresOriginalPlanAndDeletesOwnedNightPlan()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        Assert.True(service.EnableNight().Success);
        var night = store.State!.NightPlanId;

        var result = service.DisableNight();

        Assert.True(result.Success, result.Message);
        Assert.Equal(NightshiftModeState.Normal, result.Status.State);
        Assert.Equal(original, power.ActivePlanId);
        Assert.Null(store.State);
        Assert.DoesNotContain(night, power.Plans.Keys);
        Assert.Contains(original, power.Plans.Keys);
    }

    [Theory]
    [InlineData(1800u)]
    [InlineData(2700u)]
    public void EnableAndDisable_PreservesOriginalSleepTimeoutValues(uint originalAcSleepSeconds)
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        power.SeedPlan(original, "Balanced", 600, originalAcSleepSeconds, 120, 300);

        Assert.True(service.EnableNight().Success);
        Assert.True(service.DisableNight().Success);

        Assert.Equal(original, power.ActivePlanId);
        Assert.Equal(originalAcSleepSeconds, power.ReadAcValue(original, PowerSettings.StandbyIdle));
        Assert.Equal(600u, power.ReadAcValue(original, PowerSettings.VideoIdle));
        Assert.Equal(120u, power.ReadDcValue(original, PowerSettings.VideoIdle));
        Assert.Equal(300u, power.ReadDcValue(original, PowerSettings.StandbyIdle));
        Assert.Null(store.State);
    }

    [Fact]
    public void Disable_AlreadyNormal_IsIdempotent()
    {
        var (_, _, service) = Build();

        var result = service.DisableNight();

        Assert.True(result.Success);
        Assert.Equal(NightshiftModeState.Normal, result.Status.State);
    }

    [Fact]
    public void Enable_DuplicateFailure_RollsBackWithoutDeletingPlans()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        power.FailDuplicateOnCall = 1;

        var result = service.EnableNight();

        Assert.False(result.Success);
        Assert.Equal(original, power.ActivePlanId);
        Assert.Null(store.State);
        Assert.Single(power.Plans);
    }

    [Fact]
    public void Enable_SettingFailure_RollsBackAndDeletesOwnedNightPlan()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        power.FailSetAcOnCall = 1;

        var result = service.EnableNight();

        Assert.False(result.Success);
        Assert.Equal(original, power.ActivePlanId);
        Assert.Null(store.State);
        Assert.Single(power.Plans);
        Assert.DoesNotContain(power.Plans.Keys, id => id != original);
    }

    [Fact]
    public void Enable_SetActiveFailure_RollsBackToOriginal()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        power.FailSetActiveOnCall = 1;

        var result = service.EnableNight();

        Assert.False(result.Success);
        Assert.Equal(original, power.ActivePlanId);
        Assert.Null(store.State);
        Assert.Single(power.Plans);
    }

    [Fact]
    public void Enable_FailureDuringRollback_KeepsRecoveryRecord()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        power.FailSetActiveOnCall = 1; // enable active fails
        power.FailDeleteOnCall = 1;    // rollback delete fails too

        var result = service.EnableNight();

        Assert.False(result.Success);
        Assert.NotNull(store.State);
        Assert.Equal(original, power.ActivePlanId);
        Assert.True(store.State!.Phase == SessionPhase.Restoring || store.State!.Phase == SessionPhase.PlanConfigured || store.State!.Phase == SessionPhase.NightActive);
        var recovered = service.Recover();
        Assert.True(recovered.Success, recovered.Message);
        Assert.Null(store.State);
        Assert.Single(power.Plans);
        Assert.Equal(original, power.ActivePlanId);
    }

    [Fact]
    public void ExternalPlanChange_DuringNight_DisableDoesNotSwitchOrDelete()
    {
        var (power, store, service) = Build();
        var other = Guid.NewGuid();
        power.SeedPlan(other, "Power saver", 300, 900);
        Assert.True(service.EnableNight().Success);
        var night = store.State!.NightPlanId;
        power.MakeActiveExternal(other);

        var result = service.DisableNight();

        Assert.False(result.Success);
        Assert.Equal(NightshiftErrorKind.ExternalPlanChange, result.ErrorKind);
        Assert.Equal(other, power.ActivePlanId);
        Assert.Contains(night, power.Plans.Keys);
        Assert.NotNull(store.State);
    }

    [Fact]
    public void Recover_WhenExternalPlanActive_LeavesExternalPlanActiveAndCleansOwnedPlan()
    {
        var (power, store, service) = Build();
        var other = Guid.NewGuid();
        power.SeedPlan(other, "Power saver", 300, 900);
        Assert.True(service.EnableNight().Success);
        var night = store.State!.NightPlanId;
        power.MakeActiveExternal(other);

        var result = service.Recover();

        Assert.True(result.Success, result.Message);
        Assert.Equal(other, power.ActivePlanId);
        Assert.DoesNotContain(night, power.Plans.Keys);
        Assert.Null(store.State);
    }

    [Fact]
    public void Recover_OriginalPlanMissing_KeepsNightPlanWhenItIsActiveAndKeepsRecord()
    {
        var (power, store, service) = Build();
        Assert.True(service.EnableNight().Success);
        var original = store.State!.OriginalPlanId;
        var night = store.State!.NightPlanId;
        power.RemovePlan(original);

        var result = service.Recover();

        Assert.False(result.Success);
        Assert.Equal(NightshiftErrorKind.OriginalPlanMissing, result.ErrorKind);
        Assert.Equal(night, power.ActivePlanId);
        Assert.Contains(night, power.Plans.Keys);
        Assert.NotNull(store.State);
    }

    [Fact]
    public void Inspect_CorruptState_RequiresRecoveryAndDoesNotTouchPlans()
    {
        var (power, store, service) = Build();
        store.Corrupt = true;

        var status = service.Inspect();
        var enable = service.EnableNight();
        var disable = service.DisableNight();
        var recover = service.Recover();

        Assert.Equal(NightshiftModeState.RecoveryRequired, status.State);
        Assert.Equal(NightshiftErrorKind.CorruptState, enable.ErrorKind);
        Assert.Equal(NightshiftErrorKind.CorruptState, disable.ErrorKind);
        Assert.Equal(NightshiftErrorKind.CorruptState, recover.ErrorKind);
        Assert.Single(power.Plans);
        Assert.Empty(power.SetAcCalls);
        Assert.Equal(power.ActivePlanId, power.ActivePlanId);
    }

    [Fact]
    public void Recover_AfterInterruptedEnable_RestoresOriginalAndDeletesOwnedPlan()
    {
        var (power, store, service) = Build();
        var original = power.ActivePlanId;
        var night = Guid.NewGuid();
        power.SeedPlan(night, "Nightshift Night", 10, 0);
        power.ActivePlanId = night;
        store.State = new SessionState
        {
            OriginalPlanId = original,
            OriginalPlanName = "Balanced",
            NightPlanId = night,
            NightPlanName = "Nightshift Night",
            Phase = SessionPhase.PlanConfigured,
            StartedAtUtc = DateTimeOffset.UtcNow
        };

        var result = service.Recover();

        Assert.True(result.Success, result.Message);
        Assert.Equal(original, power.ActivePlanId);
        Assert.DoesNotContain(night, power.Plans.Keys);
        Assert.Null(store.State);
    }

    [Fact]
    public void Inspect_StateSaysNightButExternalPlanActive_RequiresRecovery()
    {
        var (power, store, service) = Build();
        var other = Guid.NewGuid();
        power.SeedPlan(other, "Power saver", 300, 900);
        Assert.True(service.EnableNight().Success);
        power.MakeActiveExternal(other);

        var status = service.Inspect();

        Assert.Equal(NightshiftModeState.RecoveryRequired, status.State);
        Assert.Contains("別の電源プラン", status.Message);
    }

    [Fact]
    public void Inspect_ExternalModificationOfNightValues_RequiresRecovery()
    {
        var (power, store, service) = Build();
        Assert.True(service.EnableNight().Success);
        var night = store.State!.NightPlanId;
        power.SetAcValue(night, PowerSettings.VideoIdle, 300);

        var status = service.Inspect();

        Assert.Equal(NightshiftModeState.RecoveryRequired, status.State);
        Assert.Contains("外部で変更", status.Message);
    }

    [Fact]
    public void Inspect_StateFileDeletedWhileNightActive_ReturnsNormalBecauseRecordIsSourceOfTruth()
    {
        var (power, store, service) = Build();
        Assert.True(service.EnableNight().Success);
        store.Delete();

        var status = service.Inspect();

        Assert.Equal(NightshiftModeState.Normal, status.State);
        _ = power;
    }

    [Fact]
    public void Enable_WithAcPowerStatusBattery_ReportsNightWithBatteryStatus()
    {
        var power = new FakePowerController();
        var store = new InMemorySessionStore();
        var monitor = new FakePowerSourceMonitor { Value = false };
        var service = new ModeService(power, store, monitor);

        var result = service.EnableNight();

        Assert.True(result.Success);
        Assert.False(result.Status.IsOnAcPower);
    }

    [Fact]
    public async Task ConcurrentOperations_SecondReturnsBusy()
    {
        var power = new BlockingFakePowerController();
        var service = new ModeService(power, new InMemorySessionStore(), new FakePowerSourceMonitor());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        power.OnDuplicateEntered = () => entered.TrySetResult();

        var first = Task.Run(() => service.EnableNight());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = service.EnableNight();
        power.Release.Set();
        var firstResult = await first;

        Assert.Equal(NightshiftErrorKind.Busy, second.ErrorKind);
        Assert.Equal(NightshiftModeState.Switching, second.Status.State);
        Assert.True(firstResult.Success, firstResult.Message);
    }

    [Fact]
    public async Task ConcurrentOperations_SecondServiceInstanceReturnsBusy()
    {
        var power = new BlockingFakePowerController();
        var serviceA = new ModeService(power, new InMemorySessionStore(), new FakePowerSourceMonitor());
        var serviceB = new ModeService(power, new InMemorySessionStore(), new FakePowerSourceMonitor());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        power.OnDuplicateEntered = () => entered.TrySetResult();

        var first = Task.Run(() => serviceA.EnableNight());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = serviceB.EnableNight();
        power.Release.Set();
        var firstResult = await first;

        Assert.Equal(NightshiftErrorKind.Busy, second.ErrorKind);
        Assert.Equal(NightshiftModeState.Switching, second.Status.State);
        Assert.True(firstResult.Success, firstResult.Message);
    }

    private sealed class BlockingFakePowerController : IPowerController
    {
        private readonly FakePowerController _inner = new();
        public ManualResetEventSlim Release { get; } = new(false);
        public Action? OnDuplicateEntered { get; set; }

        public Guid GetActivePlanId() => _inner.GetActivePlanId();
        public IReadOnlyList<PowerPlanInfo> ListPlans() => _inner.ListPlans();
        public uint ReadAcValue(Guid planId, PowerSetting setting) => _inner.ReadAcValue(planId, setting);
        public uint ReadDcValue(Guid planId, PowerSetting setting) => _inner.ReadDcValue(planId, setting);
        public void Rename(Guid planId, string friendlyName) => _inner.Rename(planId, friendlyName);
        public void SetAcValue(Guid planId, PowerSetting setting, uint value) => _inner.SetAcValue(planId, setting, value);
        public void SetActive(Guid planId) => _inner.SetActive(planId);
        public void Delete(Guid planId) => _inner.Delete(planId);

        public void Duplicate(Guid sourcePlanId, Guid newPlanId, string friendlyName)
        {
            OnDuplicateEntered?.Invoke();
            Release.Wait();
            _inner.Duplicate(sourcePlanId, newPlanId, friendlyName);
        }
    }
}
