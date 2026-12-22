using System.Text.Json;
using System.Text.Json.Serialization;
using BeastHub.Core;

namespace BeastHub.Infrastructure;

public sealed class JsonSettingsStorage : ISettingsStorage
{
    private const int MaxStateBytes = 2 * 1024 * 1024;
    private const int MaxProfileBytes = 256 * 1024;
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly string _backup;
    private readonly bool _demo;
    public bool HasState => File.Exists(_path) || File.Exists(_backup);
    public bool Recovered { get; private set; }

    private sealed record ProfileFile(int SchemaVersion, GameProfile Profile);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        MaxDepth = 12,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public JsonSettingsStorage(string? directory = null, bool demo = false)
    {
        _demo = demo;
        _path = Path.Combine(directory ?? LocalFiles.DirectoryPath, demo ? "demo.json" : "settings.json");
        _backup = _path + ".bak";
    }

    public AppState Load()
    {
        lock (_gate)
        {
            Recovered = false;
            var current = TryLoad(_path, out bool corrupt);
            if (current != null) return current;

            var backup = TryLoad(_backup, out bool badBackup);
            var recovered = backup ?? AppState.Create(_demo);
            if (!corrupt && !badBackup && backup == null) return recovered;
            // Quarantine malformed input. Never replace a valid backup with it.
            if (corrupt) Quarantine(_path);
            if (badBackup) Quarantine(_backup);
            LocalFiles.Write(_path, Serialize(recovered, MaxStateBytes));
            Recovered = true;
            return recovered;
        }
    }

    public void Save(AppState state)
    {
        ProfileValidator.Validate(state);
        if (_demo && state.StartWithWindows)
            throw new ArgumentException("Demo mode cannot start with Windows.", nameof(state));
        var data = Serialize(state, MaxStateBytes);
        lock (_gate)
        {
            // A newer installation might own this file. Don't silently downgrade it.
            var current = TryLoad(_path, out bool corrupt);
            if (corrupt) Quarantine(_path);
            if (current != null)
                LocalFiles.Write(_path, data, _backup);
            else
            {
                var previous = TryLoad(_backup, out bool badBackup);
                if (badBackup) Quarantine(_backup);
                if (previous == null) LocalFiles.Write(_backup, data);
                LocalFiles.Write(_path, data);
            }
        }
    }

    public void Reset() => Save(AppState.Create(_demo));

    public GameProfile Import(string path)
    {
        try
        {
            var profile = Read<ProfileFile>(path, MaxProfileBytes).Profile;
            ProfileValidator.Validate(profile);
            return profile;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Invalid Beast Hub profile.", e);
        }
    }

    public void Export(string path, GameProfile profile)
    {
        ProfileValidator.Validate(profile);
        LocalFiles.CheckExportPath(path, Path.GetDirectoryName(Path.GetFullPath(_path))!);
        LocalFiles.Write(path, Serialize(new ProfileFile(1, profile), MaxProfileBytes));
    }

    private static byte[] Serialize<T>(T value, int limit)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (data.Length > limit) throw new InvalidDataException("Configuration exceeds the size limit.");
        return data;
    }

    private AppState? TryLoad(string path, out bool corrupt)
    {
        corrupt = false;
        try
        {
            var state = Read<AppState>(path, MaxStateBytes);
            ProfileValidator.Validate(state);
            return _demo ? state with { StartWithWindows = false } : state;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            corrupt = true;
            return null;
        }
    }

    private static T Read<T>(string path, int limit)
    {
        using var file = File.OpenRead(path);
        if (file.Length > limit) throw new JsonException("File exceeds the size limit.");
        using var json = JsonDocument.Parse(file, new JsonDocumentOptions { MaxDepth = Options.MaxDepth });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int v))
            throw new JsonException("Missing schema version.");
        if (v != 1) throw new InvalidDataException("Unknown Beast Hub schema version.");
        return root.Deserialize<T>(Options) ?? throw new JsonException("Empty configuration.");
    }

    private static void Quarantine(string path) =>
        File.Move(path, $"{path}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.{Guid.NewGuid():N}.corrupt");
}

internal static class LocalFiles
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "settings.json", "demo.json", "settings.json.bak", "demo.json.bak", "events.jsonl", "previous.jsonl",
        "macros.json", "macros.json.bak", "demo-macros.json", "demo-macros.json.bak"
    };

    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeastHub");

    public static void CheckExportPath(string path, string stateDirectory)
    {
        var target = Path.GetFullPath(path);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stateDirectory));
        if (root.Equals(Path.GetDirectoryName(target), StringComparison.OrdinalIgnoreCase) &&
            Reserved.Contains(Path.GetFileName(target)))
            throw new InvalidDataException("This file is reserved by Beast Hub.");
    }

    public static void Write(string path, byte[] data, string? backup = null)
    {
        var target = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            if (backup == null) File.Move(temp, target, overwrite: true);
            else File.Replace(temp, target, backup);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temp);
        }
    }
}
