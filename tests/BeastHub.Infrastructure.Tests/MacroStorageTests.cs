using System.Text.Json;
using BeastHub.Core;

namespace BeastHub.Infrastructure.Tests;

public sealed class MacroStorageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("BeastHub.MacroTests.");
    private MacroStorageService Open(bool demo = false) => new(_root.FullName, demo);
    private string LibraryFile => Path.Combine(_root.FullName, "macros.json");
    private string ExportFile => Path.Combine(_root.FullName, "saved.json");

    private static MacroLibrary Sample()
    {
        var now = DateTimeOffset.UtcNow;
        var macro = new Macro(Guid.NewGuid(), "Быстрая команда", now, now.AddMinutes(1),
            [
                new(MacroActionType.KeyDown, 65), new(MacroActionType.Delay, 75),
                new(MacroActionType.KeyUp, 65), new(MacroActionType.MouseDown, 4),
                new(MacroActionType.MouseUp, 4), new(MacroActionType.MouseWheel, -120),
                new(MacroActionType.MouseMove, 0, 100, -15)
            ], MacroPlaybackMode.FixedRepeat, 3, 500, true);
        return new([macro], [new(Guid.NewGuid(), 2, macro.Id)], "Ctrl+Alt+F8");
    }

    [Fact]
    public void RestartPreservesAllActionTypesMetadataAndBindings()
    {
        var original = Sample();
        var store = Open();
        Assert.Empty(store.Load().Macros);
        Assert.False(store.Recovered);
        store.Save(original);
        var loaded = Open().Load();
        Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(loaded));
        using var document = JsonDocument.Parse(File.ReadAllText(LibraryFile));
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.True(File.Exists(LibraryFile + ".bak"));
    }

    [Fact]
    public void ImportNeverRestoresBindingsOrTakesOverAnExistingMacro()
    {
        var library = Sample();
        var macro = library.Macros.Single();
        var store = Open();
        store.Save(library);
        var before = File.ReadAllBytes(LibraryFile);
        store.Export(ExportFile, macro);
        var json = File.ReadAllText(ExportFile);
        Assert.DoesNotContain("bindings", json);
        Assert.DoesNotContain("stopShortcut", json);
        var imported = store.Import(ExportFile);
        Assert.NotEqual(macro.Id, imported.Id);
        Assert.NotEqual(imported.Id, store.Import(ExportFile).Id);
        Assert.Equal(JsonSerializer.Serialize(macro), JsonSerializer.Serialize(imported with { Id = macro.Id }));
        Assert.Equal(before, File.ReadAllBytes(LibraryFile));
    }

    [Fact]
    public void ImportRejectsInjectedBindingsUnknownTypesMalformedFilesAndExcesses()
    {
        var store = Open();
        store.Export(ExportFile, Sample().Macros[0]);
        var source = File.ReadAllText(ExportFile);
        foreach (var invalid in new[]
        {
            "{", "null", "{\"schemaVersion\":1}", "{\"schemaVersion\":1,\"macro\":null}",
            source.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"),
            source.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1"),
            source.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"bindings\":[]"),
            source.Replace("\"keyDown\"", "\"runProgram\""),
            source.Replace("\"fixedRepeat\"", "\"fixedRepeat,noRepeat\""),
            source.Replace("\"keyDown\"", "\"keyDown,keyDown\""),
            source.Replace("\"keyDown\"", "0"),
            source.Replace("\"keyDown\"", "\"keyUp\""),
            source.Replace("\"value\":75", "\"value\":60001"),
            source.Replace("\"value\":4,", ""),
            source.Replace("\"mode\":\"fixedRepeat\",", ""),
            source.Replace("\"repeatCount\":3", "\"repeatCount\":0"),
            source.Replace("\"actions\":[", "\"actions\":[null,"),
            source + new string(' ', 1024 * 1024)
        })
        {
            Assert.NotEqual(source, invalid);
            File.WriteAllText(ExportFile, invalid);
            Assert.Throws<InvalidDataException>(() => store.Import(ExportFile));
            Assert.False(File.Exists(LibraryFile));
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{\"schemaVersion\":1,\"macros\":[null],\"bindings\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"macros\":[],\"bindings\":[null]}")]
    public void RecoveryRestoresPreviousLibraryAndRetainsDamagedFile(string damage)
    {
        var original = Sample();
        var store = Open();
        store.Save(original);
        store.Save(MacroLibrary.Empty);
        File.WriteAllText(LibraryFile, damage);
        Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(store.Load()));
        Assert.True(store.Recovered);
        Assert.Equal(damage, File.ReadAllText(Assert.Single(_root.GetFiles("*.corrupt")).FullName));
        Assert.Single(store.Load().Macros);
        Assert.False(store.Recovered);
    }

    [Fact]
    public void InvalidBackupAndPrimaryLeaveNoTriggers()
    {
        var store = Open();
        store.Save(Sample());
        File.WriteAllText(LibraryFile, "bad");
        File.WriteAllText(LibraryFile + ".bak", "bad");
        var library = store.Load();
        Assert.True(store.Recovered);
        Assert.Empty(library.Macros);
        Assert.Empty(library.Bindings);
        Assert.Equal(2, _root.GetFiles("*.corrupt").Length);
    }

    [Fact]
    public void NewerVersionCannotBeSilentlyOverwritten()
    {
        var store = Open();
        store.Save(Sample());
        const string future = "{\"schemaVersion\":2,\"futureProperty\":true}";
        File.WriteAllText(LibraryFile, future);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Throws<InvalidDataException>(() => store.Save(MacroLibrary.Empty));
        Assert.Equal(future, File.ReadAllText(LibraryFile));
    }

    [Fact]
    public void FailedReplacePreservesPrimaryAndRemovesTemp()
    {
        var store = Open();
        store.Save(Sample());
        var before = File.ReadAllBytes(LibraryFile);
        using (File.OpenRead(LibraryFile))
            Assert.ThrowsAny<IOException>(() => store.Save(MacroLibrary.Empty));
        Assert.Equal(before, File.ReadAllBytes(LibraryFile));
        Assert.Empty(_root.GetFiles("*.tmp"));
    }

    [Fact]
    public void ProfileAndMacroFilesCannotClobberOneAnotherDuringExport()
    {
        var store = Open();
        var profiles = new JsonSettingsStorage(_root.FullName);
        var state = AppState.Create();
        profiles.Save(state);
        var path = Path.Combine(_root.FullName, "settings.json");
        var before = File.ReadAllBytes(path);
        var library = Sample();
        store.Save(library);
        Assert.Throws<InvalidDataException>(() => store.Export(path, library.Macros[0]));
        Assert.Throws<InvalidDataException>(() => profiles.Export(LibraryFile, state.Active));
        Assert.Throws<InvalidDataException>(() => store.Export(LibraryFile + ".bak", library.Macros[0]));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(state.ActiveId, profiles.Load().ActiveId);
        Assert.Single(store.Load().Bindings);
    }

    [Fact]
    public void DemoAndHardwareHaveIndependentLibraries()
    {
        var live = Sample();
        Open().Save(live);
        Assert.Empty(Open(true).Load().Macros);
        Open(true).Save(Sample());
        Assert.NotEqual(live.Macros[0].Id, Open(true).Load().Macros[0].Id);
        Assert.Equal(live.Macros[0].Id, Open().Load().Macros[0].Id);
    }

    public void Dispose()
    {
        foreach (var file in _root.GetFiles()) file.Delete();
        _root.Delete();
    }
}
