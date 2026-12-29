using Nightshift.Core.Power;
using Nightshift.Core.Service;
using Nightshift.Core.State;

namespace Nightshift.Core.Tests;

internal sealed class FakePowerController : IPowerController
{
    private readonly Dictionary<Guid, Dictionary<PowerSetting, uint>> _ac = new();
    private readonly Dictionary<Guid, Dictionary<PowerSetting, uint>> _dc = new();
    private readonly List<(Guid Plan, PowerSetting Setting, uint Value)> _setAcCallLog = new();

    public Guid ActivePlanId { get; set; } = Guid.NewGuid();
    public Dictionary<Guid, string> Plans { get; } = new();
    public List<string> Operations { get; } = new();

    // Fault injection
    public int? FailDuplicateOnCall { get; set; }
    public int? FailSetAcOnCall { get; set; }
    public int? FailSetActiveOnCall { get; set; }
    public int? FailDeleteOnCall { get; set; }
    public int? FailReadAcOnCall { get; set; }
    public bool FailGetActive { get; set; }
    public bool ExternalChangeOnDivide { get; set; }
    public bool DropActivePlanOnDelete { get; set; }

    private int _duplicateCalls;
    private int _setAcCalls;
    private int _setActiveCalls;
    private int _deleteCalls;
    private int _readAcCalls;

    public FakePowerController()
    {
        var plan = Guid.NewGuid();
        ActivePlanId = plan;
        Plans[plan] = "Balanced";
        _ac[plan] = new Dictionary<PowerSetting, uint>
        {
            [PowerSettings.VideoIdle] = 2700,
            [PowerSettings.StandbyIdle] = 0
        };
        _dc[plan] = new Dictionary<PowerSetting, uint>
        {
            [PowerSettings.VideoIdle] = 180,
            [PowerSettings.StandbyIdle] = 600
        };
        Operations.Add($"seed:{plan:D}");
    }

    public void SeedPlan(Guid id, string name, uint acVideo, uint acSleep, uint dcVideo = 180, uint dcSleep = 600)
    {
        Plans[id] = name;
        _ac[id] = new Dictionary<PowerSetting, uint>
        {
            [PowerSettings.VideoIdle] = acVideo,
            [PowerSettings.StandbyIdle] = acSleep
        };
        _dc[id] = new Dictionary<PowerSetting, uint>
        {
            [PowerSettings.VideoIdle] = dcVideo,
            [PowerSettings.StandbyIdle] = dcSleep
        };
    }

    public void RemovePlan(Guid id)
    {
        Plans.Remove(id);
        _ac.Remove(id);
        _dc.Remove(id);
    }

    public void MakeActiveExternal(Guid otherPlanId)
    {
        ActivePlanId = otherPlanId;
    }

    public IReadOnlyList<(Guid Plan, PowerSetting Setting, uint Value)> SetAcCalls => _setAcCallLog;

    public Guid GetActivePlanId()
    {
        Operations.Add("getActive");
        if (FailGetActive)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake getActive failure");
        }

        return ActivePlanId;
    }

    public IReadOnlyList<PowerPlanInfo> ListPlans()
    {
        Operations.Add("list");
        return Plans.Select(kv => new PowerPlanInfo(kv.Key, kv.Value)).ToList();
    }

    public uint ReadAcValue(Guid planId, PowerSetting setting)
    {
        Operations.Add($"readAc:{planId:D}:{setting.Setting:D}");
        _readAcCalls++;
        if (FailReadAcOnCall == _readAcCalls)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake readAc failure");
        }

        if (!_ac.TryGetValue(planId, out var map) || !map.TryGetValue(setting, out var value))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake missing plan/value");
        }

        return value;
    }

    public uint ReadDcValue(Guid planId, PowerSetting setting)
    {
        Operations.Add($"readDc:{planId:D}:{setting.Setting:D}");
        if (!_dc.TryGetValue(planId, out var map))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake missing plan");
        }

        return map[setting];
    }

    public void Duplicate(Guid sourcePlanId, Guid newPlanId, string friendlyName)
    {
        Operations.Add($"duplicate:{sourcePlanId:D}:{newPlanId:D}");
        _duplicateCalls++;
        if (FailDuplicateOnCall == _duplicateCalls)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake duplicate failure");
        }

        if (!Plans.ContainsKey(sourcePlanId))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake source not found");
        }

        SeedPlan(newPlanId, friendlyName, _ac[sourcePlanId][PowerSettings.VideoIdle], _ac[sourcePlanId][PowerSettings.StandbyIdle], _dc[sourcePlanId][PowerSettings.VideoIdle], _dc[sourcePlanId][PowerSettings.StandbyIdle]);
        if (ExternalChangeOnDivide)
        {
            ActivePlanId = newPlanId;
        }
    }

    public void Rename(Guid planId, string friendlyName)
    {
        Operations.Add($"rename:{planId:D}:{friendlyName}");
        if (Plans.ContainsKey(planId))
        {
            Plans[planId] = friendlyName;
        }
    }

    public void SetAcValue(Guid planId, PowerSetting setting, uint value)
    {
        Operations.Add($"setAc:{planId:D}:{setting.Setting:D}:{value}");
        _setAcCalls++;
        _setAcCallLog.Add((planId, setting, value));
        if (FailSetAcOnCall == _setAcCalls)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake setAc failure");
        }

        if (!_ac.TryGetValue(planId, out var map))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake missing plan");
        }

        map[setting] = value;
    }

    public void SetActive(Guid planId)
    {
        Operations.Add($"setActive:{planId:D}");
        _setActiveCalls++;
        if (FailSetActiveOnCall == _setActiveCalls)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake setActive failure");
        }

        if (!Plans.ContainsKey(planId))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake missing plan");
        }

        ActivePlanId = planId;
    }

    public void Delete(Guid planId)
    {
        Operations.Add($"delete:{planId:D}");
        _deleteCalls++;
        if (FailDeleteOnCall == _deleteCalls)
        {
            throw new PowerOperationException(PowerFailureKind.Unknown, "fake delete failure");
        }

        if (!Plans.ContainsKey(planId))
        {
            throw new PowerOperationException(PowerFailureKind.PlanNotFound, "fake missing plan");
        }

        Plans.Remove(planId);
        _ac.Remove(planId);
        _dc.Remove(planId);
        if (DropActivePlanOnDelete && ActivePlanId == planId)
        {
            ActivePlanId = Guid.NewGuid();
        }
    }
}

internal sealed class InMemorySessionStore : ISessionStore
{
    public SessionState? State { get; set; }
    public bool Corrupt { get; set; }
    public int SaveCalls { get; private set; }
    public List<SessionState> SavedSnapshots { get; } = new();

    public SessionState? Load()
    {
        if (Corrupt)
        {
            throw new SessionCorruptException("fake corrupt state");
        }

        return State is null ? null : Clone(State);
    }

    public void Save(SessionState state)
    {
        SaveCalls++;
        SavedSnapshots.Add(Clone(state));
        State = Clone(state);
    }

    public void Delete()
    {
        State = null;
    }

    public static SessionState Clone(SessionState s) => new()
    {
        SchemaVersion = s.SchemaVersion,
        OriginalPlanId = s.OriginalPlanId,
        OriginalPlanName = s.OriginalPlanName,
        NightPlanId = s.NightPlanId,
        NightPlanName = s.NightPlanName,
        Phase = s.Phase,
        StartedAtUtc = s.StartedAtUtc,
        LastError = s.LastError
    };
}

internal sealed class FakePowerSourceMonitor : IPowerSourceMonitor
{
    public bool? Value { get; set; } = true;
    public bool? IsOnAcPower() => Value;
}
