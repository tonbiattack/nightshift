using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nightshift.Core.State;

/// <summary>Atomic local JSON store. Writes go to a same-directory temporary file, flush to disk, then replace.</summary>
public sealed class SessionStore : ISessionStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _filePath;

    public SessionStore(string filePath)
    {
        _filePath = filePath;
    }

    public static string DefaultStateDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightshift");

    public static string DefaultStateFilePath
    {
        get
        {
            var overridePath = Environment.GetEnvironmentVariable("NIGHTSHIFT_STATE_FILE");
            return string.IsNullOrWhiteSpace(overridePath)
                ? Path.Combine(DefaultStateDirectory, "session.json")
                : overridePath;
        }
    }

    public SessionState? Load()
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        string json;
        try
        {
            json = File.ReadAllText(_filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SessionCorruptException($"状態ファイルを読み取れません: {ex.Message}", ex);
        }

        SessionState? state;
        try
        {
            state = JsonSerializer.Deserialize<SessionState>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new SessionCorruptException("状態ファイルの内容がJSONとして解釈できません。", ex);
        }

        if (state is null)
        {
            throw new SessionCorruptException("状態ファイルが空です。");
        }

        Validate(state);
        return state;
    }

    public void Save(SessionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Validate(state);

        var directory = Path.GetDirectoryName(_filePath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new InvalidOperationException("状態ファイルの保存先ディレクトリが決まっていません。");
        }

        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $".session.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, state, SerializerOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best effort cleanup of a temporary file; the committed file is unaffected.
            }
        }
    }

    public void Delete()
    {
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }
    }

    private static void Validate(SessionState state)
    {
        if (state.SchemaVersion != SessionState.CurrentSchemaVersion)
        {
            throw new SessionCorruptException($"未対応の状態スキーマバージョンです: {state.SchemaVersion}");
        }

        if (state.OriginalPlanId == Guid.Empty || state.NightPlanId == Guid.Empty)
        {
            throw new SessionCorruptException("状態ファイルに電源プランGUIDがありません。");
        }

        if (state.OriginalPlanId == state.NightPlanId)
        {
            throw new SessionCorruptException("元のプランと夜間プランに同じGUIDが記録されています。");
        }

        if (!Enum.IsDefined(state.Phase))
        {
            throw new SessionCorruptException($"未対応の処理段階です: {state.Phase}");
        }

        if (string.IsNullOrWhiteSpace(state.NightPlanName))
        {
            throw new SessionCorruptException("夜間プラン名が記録されていません。");
        }
    }
}
