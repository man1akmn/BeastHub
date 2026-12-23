using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using BeastHub.Core;

namespace BeastHub.Infrastructure;

public sealed class MacroStorageService : IMacroRepository
{
    private const int LibraryBytes = 16 * 1024 * 1024;
    private const int MacroBytes = 1024 * 1024;
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly string _backup;
    public bool Recovered { get; private set; }

    // Export deliberately excludes bindings, shortcuts and all profile data.
    private sealed record MacroFile(int SchemaVersion, Macro Macro);

    // The standard string converter accepts comma-separated enum values and
    // combines their bits. Combining two action names could mean a third action.
    internal sealed class SingleName<T> : JsonConverter<T> where T : struct, Enum
    {
        private static readonly Dictionary<T, string> Names = Enum.GetValues<T>().ToDictionary(
            value => value, value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
        private static readonly Dictionary<string, T> Values = Names.ToDictionary(pair => pair.Value, pair => pair.Key);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && Values.TryGetValue(reader.GetString()!, out var value)
                ? value : throw new JsonException("Unknown macro action or playback mode.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(Names[value]);
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Optional record constructor arguments are useful in the editor, but a
        // truncated file must not silently turn a missing button into left-click.
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(info =>
        {
            if (info.Type != typeof(MacroAction) && info.Type != typeof(Macro)) return;
            foreach (var field in info.Properties) field.IsRequired = true;
        }),
        MaxDepth = 12,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters =
        {
            new SingleName<MacroActionType>(),
            new SingleName<MacroPlaybackMode>()
        }
    };

    public MacroStorageService(string? directory = null, bool demo = false)
    {
        _path = Path.Combine(directory ?? LocalFiles.DirectoryPath, demo ? "demo-macros.json" : "macros.json");
        _backup = _path + ".bak";
    }

    public MacroLibrary Load()
    {
        lock (_gate)
        {
            Recovered = false;
            var current = TryLoad(_path, out bool corrupt);
            if (current != null) return current;
            var backup = TryLoad(_backup, out bool badBackup);
            if (!corrupt && !badBackup && backup == null) return MacroLibrary.Empty;

            var recovered = backup ?? MacroLibrary.Empty;
            if (corrupt) Quarantine(_path);
            if (badBackup) Quarantine(_backup);
            LocalFiles.Write(_path, Serialize(recovered, LibraryBytes));
            Recovered = true;
            return recovered;
        }
    }

    public void Save(MacroLibrary library)
    {
        MacroValidator.Validate(library);
        var data = Serialize(library, LibraryBytes);
        lock (_gate)
        {
            // Read first to avoid downgrading an unknown version or copying a
            // malformed primary file over the last good backup.
            if (TryLoad(_path, out bool corrupt) != null)
            {
                LocalFiles.Write(_path, data, _backup);
                return;
            }
            var previous = TryLoad(_backup, out bool badBackup);
            if (corrupt) Quarantine(_path);
            if (badBackup) Quarantine(_backup);
            if (previous == null) LocalFiles.Write(_backup, data);
            LocalFiles.Write(_path, data);
        }
    }

    public Macro Import(string path)
    {
        try
        {
            var macro = Read<MacroFile>(path, MacroBytes).Macro;
            MacroValidator.Validate(macro);
            // A file must never take over an already-bound identifier.
            return macro with { Id = Guid.NewGuid() };
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Invalid Beast Hub macro.", ex);
        }
    }

    public void Export(string path, Macro macro)
    {
        MacroValidator.Validate(macro);
        LocalFiles.CheckExportPath(path, Path.GetDirectoryName(Path.GetFullPath(_path))!);
        LocalFiles.Write(path, Serialize(new MacroFile(1, macro), MacroBytes));
    }

    private static MacroLibrary? TryLoad(string path, out bool corrupt)
    {
        corrupt = false;
        try
        {
            var library = Read<MacroLibrary>(path, LibraryBytes);
            MacroValidator.Validate(library);
            return library;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            corrupt = true;
            return null;
        }
    }

    private static T Read<T>(string path, int limit)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > limit) throw new JsonException("Macro file too large.");
        using var json = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            MaxDepth = Options.MaxDepth, AllowDuplicateProperties = false
        });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int v))
            throw new JsonException("Missing macro schema version.");
        if (v != 1) throw new InvalidDataException("Unknown macro schema version.");
        // Reject oversized arrays before allocating records for every element.
        if (typeof(T) == typeof(MacroLibrary))
        {
            var macros = ArrayProperty(root, "macros", MacroValidator.MaxMacros);
            ArrayProperty(root, "bindings", MacroValidator.MaxBindings);
            foreach (var item in macros.EnumerateArray()) ArrayProperty(item, "actions", MacroValidator.MaxActions);
        }
        else if (root.TryGetProperty("macro", out var macro))
            ArrayProperty(macro, "actions", MacroValidator.MaxActions);
        return root.Deserialize<T>(Options) ?? throw new JsonException("Empty macro file.");
    }

    private static JsonElement ArrayProperty(JsonElement parent, string name, int maximum)
    {
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out var array) ||
            array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > maximum)
            throw new JsonException("Invalid macro array.");
        return array;
    }

    private static byte[] Serialize<T>(T value, int limit)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (bytes.Length > limit) throw new InvalidDataException("Macro file too large.");
        return bytes;
    }

    private static void Quarantine(string path) =>
        File.Move(path, $"{path}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.{Guid.NewGuid():N}.corrupt");
}
