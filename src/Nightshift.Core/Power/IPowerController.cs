namespace Nightshift.Core.Power;

/// <summary>Power setting identifiers that Nightshift treats as identifiers, never as localized aliases.</summary>
public sealed record PowerSetting(Guid SubGroup, Guid Setting);

public static class PowerSettings
{
    public static readonly PowerSetting VideoIdle = new(
        new Guid("7516b95f-f776-4464-8c53-06167f40cc99"),
        new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"));

    public static readonly PowerSetting StandbyIdle = new(
        new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20"),
        new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"));
}

public sealed record PowerPlanInfo(Guid Id, string Name);

public enum PowerFailureKind
{
    AccessDenied,
    PlanNotFound,
    Unsupported,
    Unknown
}

public sealed class PowerOperationException : Exception
{
    public PowerOperationException(PowerFailureKind kind, string message, int? nativeErrorCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        NativeErrorCode = nativeErrorCode;
    }

    public PowerFailureKind Kind { get; }
    public int? NativeErrorCode { get; }
}

/// <summary>Abstraction over Windows power-plan storage. Tests replace it with an in-memory implementation.</summary>
public interface IPowerController
{
    Guid GetActivePlanId();

    IReadOnlyList<PowerPlanInfo> ListPlans();

    uint ReadAcValue(Guid planId, PowerSetting setting);

    uint ReadDcValue(Guid planId, PowerSetting setting);

    /// <summary>Duplicates <paramref name="sourcePlanId"/> into exactly <paramref name="newPlanId"/> and names it.</summary>
    void Duplicate(Guid sourcePlanId, Guid newPlanId, string friendlyName);

    void Rename(Guid planId, string friendlyName);

    void SetAcValue(Guid planId, PowerSetting setting, uint value);

    void SetActive(Guid planId);

    void Delete(Guid planId);
}
