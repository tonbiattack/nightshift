using System.Text.Json.Serialization;

namespace Nightshift.Core.State;

public enum SessionPhase
{
    Planned,
    PlanCreated,
    PlanConfigured,
    NightActive,
    Restoring
}

/// <summary>
/// Recovery record persisted in the local app data directory. It stores only power-plan identifiers
/// and operation phase; no user, agent, or process information is collected.
/// </summary>
public sealed class SessionState
{
    public const int CurrentSchemaVersion = 1;
    public const string NightPlanFriendlyName = "Nightshift Night";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid OriginalPlanId { get; set; }
    public string OriginalPlanName { get; set; } = "";
    public Guid NightPlanId { get; set; }
    public string NightPlanName { get; set; } = NightPlanFriendlyName;
    public SessionPhase Phase { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public string? LastError { get; set; }
}

public sealed class SessionCorruptException : Exception
{
    public SessionCorruptException(string message, Exception? innerException = null) : base(message, innerException) { }
}

public interface ISessionStore
{
    /// <summary>Returns the stored session, or null when no session exists. Throws <see cref="SessionCorruptException"/> for unreadable/invalid content.</summary>
    SessionState? Load();

    void Save(SessionState state);

    void Delete();
}
