using Nightshift.Core.State;

namespace Nightshift.Core.Tests;

public sealed class SessionStoreTests
{
    private static string TempPath() => Path.Combine(Path.GetTempPath(), "nightshift-tests", Guid.NewGuid().ToString("N"), "session.json");

    private static SessionState ValidState() => new()
    {
        OriginalPlanId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        OriginalPlanName = "Balanced",
        NightPlanId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
        NightPlanName = "Nightshift Night",
        Phase = SessionPhase.NightActive,
        StartedAtUtc = DateTimeOffset.UtcNow
    };

    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        var path = TempPath();
        try
        {
            var store = new SessionStore(path);
            var state = ValidState();

            store.Save(state);
            var loaded = store.Load();

            Assert.NotNull(loaded);
            Assert.Equal(state.OriginalPlanId, loaded!.OriginalPlanId);
            Assert.Equal(state.NightPlanId, loaded.NightPlanId);
            Assert.Equal(state.Phase, loaded.Phase);
            Assert.Equal(state.OriginalPlanName, loaded.OriginalPlanName);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Load_NoFile_ReturnsNull()
    {
        var store = new SessionStore(TempPath());
        Assert.Null(store.Load());
    }

    [Fact]
    public void Delete_RemovesState()
    {
        var path = TempPath();
        try
        {
            var store = new SessionStore(path);
            store.Save(ValidState());
            store.Delete();
            Assert.False(File.Exists(path));
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path)!)) Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Load_InvalidJson_ThrowsCorrupt()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{not json");
            Assert.Throws<SessionCorruptException>(() => new SessionStore(path).Load());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Load_SameGuid_ThrowsCorrupt()
    {
        var path = TempPath();
        try
        {
            var store = new SessionStore(path);
            var state = ValidState();
            state.NightPlanId = state.OriginalPlanId;
            Assert.Throws<SessionCorruptException>(() => store.Save(state));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """{"schemaVersion":1,"originalPlanId":"11111111-1111-1111-1111-111111111111","nightPlanId":"11111111-1111-1111-1111-111111111111","nightPlanName":"Nightshift Night","phase":"NightActive"}""");
            Assert.Throws<SessionCorruptException>(() => store.Load());
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path)!)) Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Load_UnsupportedSchema_ThrowsCorrupt()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """{"schemaVersion":99,"originalPlanId":"11111111-1111-1111-1111-111111111111","nightPlanId":"22222222-2222-2222-2222-222222222222","nightPlanName":"Nightshift Night","phase":"NightActive"}""");
            Assert.Throws<SessionCorruptException>(() => new SessionStore(path).Load());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}
