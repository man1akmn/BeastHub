using System.Text.Json;
using BeastHub.Core;

namespace BeastHub.Infrastructure.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("BeastHub.Tests.");
    private JsonSettingsStorage Open(bool demo = false) => new(_root.FullName, demo);
    private string Settings => Path.Combine(_root.FullName, "settings.json");
    private string Profile => Path.Combine(_root.FullName, "profile.json");

    [Fact]
    public void RestartPreservesNestedProfilesAndOptions()
    {
        var state = AppState.Create() with { Language = "en", Notifications = false, AutoSwitch = true, BatteryThreshold = 10 };
        var profiles = new ProfileService();
        state = profiles.Create(state, "Тест", new([800, 1600], 1, 2000, true, 6, 0.7, true, true, 15, true,
            ["Left", "Right", "Middle", "Key:Ctrl+K", "Dpi"], [1600, 3200]));
        state = profiles.Update(state, state.Active with { Executable = @"D:\Программы\game.exe" });
        Open().Save(state);
        var loaded = Open().Load();
        Assert.Equal(JsonSerializer.Serialize(state), JsonSerializer.Serialize(loaded));
        Open().Export(Profile, loaded.Active);
        var imported = Open().Import(Profile);
        Assert.Equal(JsonSerializer.Serialize(loaded.Active), JsonSerializer.Serialize(imported));
        Assert.Equal(1, JsonDocument.Parse(File.ReadAllText(Profile)).RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public void DemoUsesAnotherStoreAndCannotEnableStartup()
    {
        var live = Open().Load();
        Open().Save(live);
        var demo = Open(true).Load();
        Open(true).Save(demo);
        Assert.Throws<ArgumentException>(() => Open(true).Save(demo with { StartWithWindows = true }));
        Open(true).Reset();
        Assert.Equal("Counter-Strike 2", Open(true).Load().Active.Name);
        Assert.Equal(live.ActiveId, Open().Load().ActiveId);
        Assert.Single(Open().Load().Profiles);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":1}")]
    [InlineData("{\"schemaVersion\":1,\"profiles\":[null]}")]
    public void BrokenFileRestoresLastGoodBackupAndRetainsDamagedCopy(string invalid)
    {
        var state = AppState.Create();
        var store = Open();
        store.Save(state);
        store.Save(state with { AutoSwitch = true });
        File.WriteAllText(Settings, invalid);
        var restored = store.Load();
        Assert.True(store.Recovered);
        Assert.False(restored.AutoSwitch);
        Assert.Equal(state.ActiveId, restored.ActiveId);
        Assert.Equal(invalid, File.ReadAllText(Assert.Single(_root.GetFiles("*.corrupt")).FullName));
        Assert.Equal(restored.ActiveId, store.Load().ActiveId);
        Assert.False(store.Recovered);
    }

    [Fact]
    public void TwoBadFilesRecoverDefaultsWithoutDeletingEvidence()
    {
        var store = Open();
        store.Save(AppState.Create() with { AutoSwitch = true });
        File.WriteAllText(Settings, "[]");
        File.WriteAllText(Settings + ".bak", "bad");
        Assert.False(store.Load().AutoSwitch);
        Assert.True(store.Recovered);
        Assert.Equal(2, _root.GetFiles("*.corrupt").Length);
    }

    [Fact]
    public void NewerVersionNeverOverwrittenByFallback()
    {
        var state = AppState.Create();
        var store = Open();
        store.Save(state);
        const string future = "{\"schemaVersion\":2,\"newField\":true}";
        File.WriteAllText(Settings, future);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Throws<InvalidDataException>(() => store.Save(state));
        Assert.Equal(future, File.ReadAllText(Settings));
    }

    [Fact]
    public void FailedSaveLeavesLastSnapshotIntact()
    {
        var state = AppState.Create();
        var store = Open();
        store.Save(state);
        using (File.OpenRead(Settings))
            Assert.ThrowsAny<IOException>(() => store.Save(state with { AutoSwitch = true }));
        Assert.False(store.Load().AutoSwitch);
        Assert.Empty(_root.GetFiles("*.tmp"));
        Assert.False(store.Recovered);
    }

    [Fact]
    public void ImportRejectsDuplicateFieldsUnknownSchemaInvalidDpiAndOversizeInput()
    {
        var store = Open();
        store.Export(Profile, AppState.Create().Active);
        var valid = File.ReadAllText(Profile);
        foreach (var bad in new[]
        {
            valid.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 1, \"schemaVersion\": 1"),
            valid.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99"),
            valid.Replace("1600,", "1601,"),
            valid.Replace("\"stages\": [", "\"stages\": [null,"),
            valid.Replace("Desktop", "\\uDFFF"),
            valid + new string(' ', 256 * 1024)
        })
        {
            Assert.NotEqual(valid, bad);
            File.WriteAllText(Profile, bad);
            Assert.Throws<InvalidDataException>(() => store.Import(Profile));
        }
    }

    [Fact]
    public void DiagnosticsExcludeExceptionMessagePathAndMalformedLines()
    {
        var diagnostics = new LocalDiagnostics(_root.FullName);
        diagnostics.Log("Storage.Fail", new IOException(@"C:\private\secret.exe"));
        diagnostics.Log(@"C:\private\secret.exe");
        File.AppendAllText(Path.Combine(_root.FullName, "events.jsonl"), "{malformed\n");
        diagnostics.Export(Profile);
        var report = File.ReadAllText(Profile);
        Assert.Contains("Storage.Fail", report);
        Assert.Contains("IOException", report);
        Assert.DoesNotContain("private", report);
        Assert.DoesNotContain("malformed", report);
    }

    [Fact]
    public void ExportsCannotOverwriteReservedAppFiles()
    {
        var store = Open();
        var state = store.Load();
        store.Save(state);
        Assert.Throws<InvalidDataException>(() => store.Export(Settings, state.Active));
        Assert.Throws<InvalidDataException>(() => new LocalDiagnostics(_root.FullName).Export(Settings));
        Assert.Equal(state.ActiveId, Open().Load().ActiveId);
    }

    [Fact]
    public void LogRotatesAndBoundsBothFiles()
    {
        var diagnostics = new LocalDiagnostics(_root.FullName);
        File.WriteAllText(Path.Combine(_root.FullName, "events.jsonl"), new string('A', 256 * 1024));
        diagnostics.Log("New.Entry");
        Assert.Equal(2, _root.GetFiles("*.jsonl").Length);
        Assert.All(_root.GetFiles("*.jsonl"), file => Assert.True(file.Length <= 256 * 1024));
        Assert.Contains("New.Entry", File.ReadAllText(Path.Combine(_root.FullName, "events.jsonl")));
    }

    public void Dispose()
    {
        foreach (var file in _root.GetFiles()) file.Delete();
        _root.Delete();
    }
}
