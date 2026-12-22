namespace BeastHub.Core.Tests;

public sealed class ProfileTests
{
    private readonly ProfileService _service = new();
    private readonly AppState _initial = AppState.Create();

    [Theory]
    [InlineData(50)]
    [InlineData(800)]
    [InlineData(30000)]
    public void AllowsValidDpiForEachAxis(int dpi) =>
        ProfileValidator.Validate(new MouseSettings([dpi], 0, 1000, YStages: [dpi]));

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(29999)]
    [InlineData(30050)]
    public void RejectsInvalidDpiForEitherAxis(int dpi)
    {
        Assert.Throws<ArgumentException>(() => ProfileValidator.Validate(new MouseSettings([dpi], 0, 1000)));
        Assert.Throws<ArgumentException>(() => ProfileValidator.Validate(new MouseSettings([800], 0, 1000, YStages: [dpi])));
    }

    [Fact]
    public void RejectsUnknownStageOrInconsistentAxes()
    {
        MouseSettings[] invalid =
        [
            new([], 0, 1000),
            new([800], -1, 1000),
            new([800], 1, 1000),
            new([800, 900], 0, 1000, YStages: [400]),
            new([100, 200, 300, 400, 500, 600, 700], 0, 1000)
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(() => ProfileValidator.Validate(item));
    }

    [Theory]
    [InlineData(125)]
    [InlineData(250)]
    [InlineData(500)]
    [InlineData(1000)]
    [InlineData(2000)]
    [InlineData(4000)]
    [InlineData(8000)]
    public void AllowsEditorRates(int hz) =>
        ProfileValidator.Validate(MouseSettings.Default with { PollingRate = hz });

    [Fact]
    public void ValidatesSensorAndTimingRanges()
    {
        var m = MouseSettings.Default;
        ProfileValidator.Validate(m with { DebounceMs = 0, SleepMinutes = 0, LiftOffMm = 0.7 });
        ProfileValidator.Validate(m with { DebounceMs = 15, SleepMinutes = 30, LiftOffMm = 2 });
        MouseSettings[] invalid =
        [
            m with { PollingRate = 999 },
            m with { PollingRate = 16000 },
            m with { DebounceMs = -1 },
            m with { DebounceMs = 16 },
            m with { SleepMinutes = -1 },
            m with { SleepMinutes = 31 },
            m with { LiftOffMm = 1.5 },
            m with { LiftOffMm = double.NaN }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(() => ProfileValidator.Validate(item));
    }

    [Fact]
    public void PreservesPrimaryButtonsAndValidatesChordSyntax()
    {
        var m = MouseSettings.Default;
        ProfileValidator.Validate(m with { Buttons = ["Left", "Right", "Dpi", "Key:Ctrl+Shift+K", "Key:F2"] });
        ProfileValidator.Validate(m with { Buttons = ["Left", "Right", "Key:0", "Key:Ctrl+Shift+Alt+F12", "Key:Backspace"] });
        string[][] invalid =
        [
            ["Left", "Right"],
            ["Left", "Dpi", "Middle", "Forward", "Back"],
            ["Dpi", "Right", "Middle", "Forward", "Back"],
            ["Left", "Right", "Key:Ctrl+Ctrl+K", "Forward", "Back"],
            ["Left", "Right", "Key:Alt+Shift+K", "Forward", "Back"],
            ["Left", "Right", "Key:F13", "Forward", "Back"],
            ["Left", "Right", "Key:Unknown", "Forward", "Back"],
            ["Left", "Right", "Key:Alt+", "Forward", "Back"],
            ["Left", "Right", "UNKNOWN", "Forward", "Back"],
            ["Left", "Right", null!, "Forward", "Back"]
        ];
        foreach (var b in invalid) Assert.Throws<ArgumentException>(() => ProfileValidator.Validate(m with { Buttons = b }));
    }

    [Fact]
    public void DemoAndLiveHaveDistinctInitialState()
    {
        var demo = AppState.Create(true);
        Assert.Equal("Counter-Strike 2", demo.Active.Name);
        Assert.Equal(800, demo.Active.Settings.Dpi);
        Assert.Equal(4000, demo.Active.Settings.PollingRate);
        Assert.Equal("Desktop", _initial.Active.Name);
        Assert.False(_initial.AutoSwitch);
        Assert.False(_initial.StartWithWindows);
        Assert.False(demo.AutoSwitch);
    }

    [Fact]
    public void SwitchingIsOptInMatchesFullPathAndRestoresDefaultOnce()
    {
        var state = _service.Create(_initial, "Test");
        var id = state.ActiveId;
        state = _service.Update(state, state.Active with { Executable = @"C:\Games\Test.exe" });
        state = _service.Activate(state, _initial.DefaultId);
        Assert.Same(state, _service.SwitchFor(state, @"C:\Games\Test.exe"));
        state = state with { AutoSwitch = true };
        Assert.Same(state, _service.SwitchFor(state, @"C:\Other\Test.exe"));
        var playing = _service.SwitchFor(state, @"c:\games\test.EXE");
        Assert.Equal(id, playing.ActiveId);
        Assert.Same(playing, _service.SwitchFor(playing, @"C:\Games\Test.exe"));
        Assert.Same(playing, _service.SwitchFor(playing, null));
        var restored = _service.SwitchFor(playing, @"C:\Windows\explorer.exe");
        Assert.Equal(state.DefaultId, restored.ActiveId);
        Assert.Same(restored, _service.SwitchFor(restored, ""));
    }

    [Fact]
    public void CloneIsIndependentAndCannotStealExecutable()
    {
        var state = _service.Update(_initial, _initial.Active with
        {
            Name = "  工作  ",
            Executable = @"D:\Software\App.exe",
            Settings = new([800], 0, 125, Buttons: MouseSettings.StandardButtons, YStages: [1600])
        });
        var copy = _service.Duplicate(state, state.ActiveId);
        Assert.Null(copy.Active.Executable);
        Assert.NotEqual(state.ActiveId, copy.ActiveId);
        Assert.Equal("工作 (2)", copy.Active.Name);
        copy.Active.Settings.Stages[0] = 50;
        copy.Active.Settings.YStages![0] = 50;
        copy.Active.Settings.Buttons![2] = "Back";
        Assert.Equal(800, state.Active.Settings.Dpi);
        Assert.Equal(1600, state.Active.Settings.YStages![0]);
        Assert.Equal("Middle", state.Active.Settings.Buttons![2]);
        var imported = _service.Import(copy, state.Active);
        Assert.Equal("工作 (3)", imported.Active.Name);
        Assert.Null(imported.Active.Executable);
        Assert.NotEqual(copy.ActiveId, imported.ActiveId);
    }

    [Fact]
    public void DeleteRepairsBothReferencesAndPreservesLastProfile()
    {
        var state = _service.Create(_initial, "Test");
        var other = _service.SetDefault(state, state.ActiveId);
        Assert.Equal(other.ActiveId, other.DefaultId);
        var after = _service.Delete(other, other.ActiveId);
        Assert.Equal(_initial.ActiveId, after.ActiveId);
        Assert.Equal(_initial.DefaultId, after.DefaultId);
        Assert.Throws<ArgumentException>(() => _service.Delete(after, after.ActiveId));
        Assert.Throws<ArgumentException>(() => _service.Activate(after, other.ActiveId));
    }

    [Fact]
    public void InvalidNamesAndPathsNeverChangeExistingState()
    {
        foreach (var name in new[] { "    ", "DESKTOP", "line\nbreak", new string('A', 65) })
            Assert.Throws<ArgumentException>(() => _service.Create(_initial, name));
        foreach (var path in new[] { "app.exe", @"C:\App.cmd", @"C:\..\app.exe", @"C:\*.exe", @"C:\App.exe:ads.exe" })
            Assert.Throws<ArgumentException>(() => _service.Update(_initial, _initial.Active with { Executable = path }));
        Assert.Single(_initial.Profiles);
        Assert.Null(_initial.Active.Executable);
    }

    [Fact]
    public void MergeKeepsUnselectedHardwareFields()
    {
        var before = MouseSettings.Default with { Buttons = MouseSettings.StandardButtons };
        var draft = before with
        {
            Stages = [400, 800],
            ActiveStage = 1,
            YStages = [400, 850],
            Buttons = ["Left", "Right", "Key:K", "Dpi", "Back"],
            DebounceMs = 7,
            MotionSync = true,
            PollingRate = 4000
        };
        var selected = Features.Dpi | Features.MotionSync;
        var merged = SettingsMerge.Combine(before, draft, selected);
        Assert.Equal(selected, SettingsMerge.Differences(before, merged));
        Assert.Equal(800, merged.Dpi);
        Assert.Equal(850, merged.YStages![1]);
        Assert.Equal(before.Buttons, merged.Buttons);
        Assert.Equal(before.DebounceMs, merged.DebounceMs);
        Assert.Equal(before.PollingRate, merged.PollingRate);
        Assert.Equal(Features.None, SettingsMerge.Differences(before, MouseSettings.Default));
    }
}
