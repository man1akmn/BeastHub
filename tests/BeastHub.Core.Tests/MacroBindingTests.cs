namespace BeastHub.Core.Tests;

public sealed class MacroBindingTests
{
    private readonly MacroBindingService _service = new();
    private static Macro Sequence(string name = "Test")
    {
        var now = DateTimeOffset.UtcNow;
        return new(Guid.NewGuid(), name, now, now,
            [new(MacroActionType.KeyDown, 65), new(MacroActionType.Delay, 25), new(MacroActionType.KeyUp, 65)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60000)]
    public void AllowsDelayBounds(int delay)
    {
        MacroValidator.Validate(Sequence() with
        {
            RepeatDelayMs = delay, Actions = [new(MacroActionType.Delay, delay)]
        });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(60001)]
    [InlineData(int.MaxValue)]
    public void RejectsBadDelayInBothPlaces(int delay)
    {
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(Sequence() with { RepeatDelayMs = delay }));
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(new MacroAction(MacroActionType.Delay, delay)));
    }

    [Fact]
    public void RejectsInvalidActions()
    {
        MacroAction[] actions =
        [
            new(MacroActionType.KeyDown, 1), new(MacroActionType.KeyUp, 0xFF),
            new(MacroActionType.KeyDown, 0x5F), new(MacroActionType.KeyDown, 0xE7),
            new(MacroActionType.MouseDown, -1), new(MacroActionType.MouseUp, 5),
            new(MacroActionType.MouseWheel, 0), new(MacroActionType.MouseWheel, -12001),
            new(MacroActionType.MouseMove, 0, 32768, 0), new(MacroActionType.MouseMove, 1, 0, 0),
            new(MacroActionType.Delay, 1, 1, 0), new((MacroActionType)42)
        ];
        foreach (var action in actions)
            Assert.Throws<ArgumentException>(() => MacroValidator.Validate(action));
    }

    [Fact]
    public void RejectsOrphanReleasesButAllowsOpenHoldsAndKeyRepeat()
    {
        var macro = Sequence();
        var down = macro.Actions[0];
        var up = macro.Actions[2];
        MacroValidator.Validate(macro with { Actions = [down, down, up, new(MacroActionType.MouseDown, 0)] });
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(macro with { Actions = [up] }));
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(macro with { Actions = [down, up, up] }));
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(macro with
        {
            Actions = [new(MacroActionType.MouseDown, 2), new(MacroActionType.MouseUp, 4)]
        }));
    }

    [Fact]
    public void RejectsInvalidMetadataAndUnknownModes()
    {
        var m = Sequence();
        Macro[] invalid =
        [
            m with { Id = Guid.Empty }, m with { Name = " " }, m with { Name = new string('A', 65) },
            m with { Name = "a\tb" }, m with { CreatedUtc = default }, m with { ModifiedUtc = m.CreatedUtc.AddTicks(-1) },
            m with { Mode = (MacroPlaybackMode)99 }, m with { RepeatCount = 0 }, m with { RepeatCount = 1001 },
            m with { Actions = Enumerable.Repeat(m.Actions[0], MacroValidator.MaxActions + 1).ToArray() }
        ];
        foreach (var item in invalid)
            Assert.Throws<ArgumentException>(() => MacroValidator.Validate(item));
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(new MacroLibrary([m, Sequence("test")], [])));
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(new MacroLibrary([m, m with { Name = "B" }], [])));
    }

    [Fact]
    public void HotkeyRequiresAnAllowedModifierPairAndF1ThroughF11()
    {
        Assert.True(MacroValidator.TryParseShortcut("Ctrl+Alt+F1", out var shift, out var key));
        Assert.False(shift);
        Assert.Equal(0x70, key);
        Assert.True(MacroValidator.TryParseShortcut("Ctrl+Shift+F11", out shift, out key));
        Assert.True(shift);
        Assert.Equal(0x7A, key);
        foreach (var invalid in new[] { null, "", "Ctrl+F1", "Ctrl+Shift+F12", "Ctrl+Shift+F01", "Ctrl+Alt+F0" })
            Assert.False(MacroValidator.TryParseShortcut(invalid, out _, out _));
    }

    [Fact]
    public void SwitchingGamesSelectsOnlyThatProfilesAssignments()
    {
        var app = AppState.Create() with { AutoSwitch = true };
        var profiles = new ProfileService();
        var desktop = app.ActiveId;
        app = profiles.Create(app, "Game");
        var game = app.ActiveId;
        app = profiles.Update(app, app.Active with { Executable = @"C:\Games\Test.exe" });
        var a = Sequence("Desktop");
        var b = Sequence("Game");
        var initial = new MacroLibrary([a, b], []);
        var library = _service.Bind(initial, desktop, 2, a.Id);
        library = _service.Bind(library, game, 2, b.Id);
        Assert.Empty(initial.Bindings);
        Assert.Same(b, _service.Resolve(library, app.ActiveId, 2));
        app = profiles.SwitchFor(app, @"C:\Windows\explorer.exe");
        Assert.Same(a, _service.Resolve(library, app.ActiveId, 2));
        app = profiles.SwitchFor(app, @"C:\Games\test.exe");
        Assert.Same(b, _service.Resolve(library, app.ActiveId, 2));
        Assert.Same(library, _service.Prune(library, app.Profiles.Select(p => p.Id)));
        app = profiles.Delete(app, game);
        library = _service.Prune(library, app.Profiles.Select(p => p.Id));
        Assert.Null(_service.Resolve(library, game, 2));
        Assert.Same(a, _service.Resolve(library, desktop, 2));
        Assert.Equal(2, library.Macros.Length);
    }

    [Fact]
    public void ReassignmentDeletionAndUnbindingDoNotAffectOtherButtons()
    {
        var profile = Guid.NewGuid();
        var a = Sequence("A");
        var b = Sequence("B");
        var library = new MacroLibrary([a, b], []);
        library = _service.Bind(library, profile, 3, a.Id);
        library = _service.Bind(library, profile, 4, a.Id);
        library = _service.Bind(library, profile, 3, b.Id);
        Assert.Equal(2, library.Bindings.Length);
        Assert.Same(b, _service.Resolve(library, profile, 3));
        var removed = _service.RemoveMacro(library, a.Id);
        Assert.Null(_service.Resolve(removed, profile, 4));
        Assert.Same(b, _service.Resolve(removed, profile, 3));
        Assert.Single(removed.Macros);
        Assert.Empty(_service.Bind(removed, profile, 3, null).Bindings);
    }

    [Fact]
    public void NeverBindsPrimaryClicksEmptyMacrosOrUnknownIds()
    {
        var profile = Guid.NewGuid();
        var empty = Sequence("Empty") with { Actions = [] };
        var macro = Sequence();
        var library = new MacroLibrary([empty, macro], []);
        MacroValidator.Validate(library);
        foreach (var button in new[] { -1, 0, 1, 5 })
        {
            Assert.Throws<ArgumentException>(() => _service.Bind(library, profile, button, macro.Id));
            Assert.Null(_service.Resolve(library, profile, button));
        }
        Assert.Throws<ArgumentException>(() => _service.Bind(library, profile, 2, empty.Id));
        Assert.Throws<ArgumentException>(() => _service.Bind(library, profile, 3, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => _service.Bind(library, Guid.Empty, 3, macro.Id));
        var binding = new MacroBinding(profile, 4, macro.Id);
        Assert.Throws<ArgumentException>(() => MacroValidator.Validate(library with { Bindings = [binding, binding] }));
    }
}
