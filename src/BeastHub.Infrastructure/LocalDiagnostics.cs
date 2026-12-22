using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace BeastHub.Infrastructure;

// Only static event identifiers and exception types belong in this log.
// In particular, never persist messages, stack traces, executable paths or HID payloads.
public sealed class LocalDiagnostics(string? directory = null)
{
    private const long MaxBytes = 256 * 1024;
    private readonly Lock _gate = new();
    private readonly string _directory = directory ?? LocalFiles.DirectoryPath;
    private string Current => Path.Combine(_directory, "events.jsonl");
    private string Previous => Path.Combine(_directory, "previous.jsonl");
    private sealed record Entry(DateTimeOffset Utc, string Code, string? ErrorType);

    public void Log(string code, Exception? error = null)
    {
        var entry = new Entry(DateTimeOffset.UtcNow, Clean(code), error == null ? null : Clean(error.GetType().Name));
        var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(_directory);
                var file = new FileInfo(Current);
                if (file.Exists && file.Length + line.Length > MaxBytes)
                    File.Move(Current, Previous, overwrite: true);
                File.AppendAllText(Current, line);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Logging is best effort, including when logging a storage failure.
        }
    }

    public void Export(string path)
    {
        LocalFiles.CheckExportPath(path, _directory);
        lock (_gate)
        {
            var report = new
            {
                Version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(),
                Windows = Environment.OSVersion.Version.ToString(),
                Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                Runtime = RuntimeInformation.FrameworkDescription,
                Events = ReadEntries(Previous).Concat(ReadEntries(Current)).ToArray()
            };
            LocalFiles.Write(path, JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static string Clean(string? code) =>
        code is { Length: > 0 and <= 80 } && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? code : "Unknown";

    private static IEnumerable<Entry> ReadEntries(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > MaxBytes) yield break;
        foreach (var line in File.ReadLines(path))
        {
            Entry? entry;
            try { entry = JsonSerializer.Deserialize<Entry>(line); }
            catch (JsonException) { continue; }
            if (entry != null)
                yield return entry with { Code = Clean(entry.Code), ErrorType = entry.ErrorType == null ? null : Clean(entry.ErrorType) };
        }
    }
}
