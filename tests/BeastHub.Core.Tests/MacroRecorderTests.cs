namespace BeastHub.Core.Tests;

public sealed class MacroRecorderTests
{
    private sealed class ManualClock : TimeProvider
    {
        private long _time;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _time;
        public void Advance(long milliseconds) => _time += milliseconds;
    }

    private static readonly MacroAction Down = new(MacroActionType.KeyDown, 65);
    private static readonly MacroAction Up = new(MacroActionType.KeyUp, 65);
    private static MacroAction Wait(int ms) => new(MacroActionType.Delay, ms);
    private readonly ManualClock _clock = new();

    [Fact]
    public void OnlyTheExplicitSessionOwnsAnInputBuffer()
    {
        var recorder = new MacroRecorderService(_clock);
        Assert.False(recorder.Capture(Down));
        recorder.Start(false, 10);
        Assert.Throws<InvalidOperationException>(() => recorder.Start(false, 10));
        Assert.True(recorder.Capture(Down));
        recorder.Cancel();
        Assert.False(recorder.IsRecording);
        Assert.Equal(0, recorder.Count);
        Assert.Empty(recorder.Stop());
        recorder.Start(false, 10);
        Assert.False(recorder.Capture(Up));
        Assert.True(recorder.Capture(Down));
        Assert.Equal(new[] { Down }, recorder.Stop());
        Assert.False(recorder.Capture(Up));
        Assert.Empty(recorder.Stop());
        Assert.Throws<InvalidOperationException>(() => recorder.Start(false, 0));
        Assert.Throws<InvalidOperationException>(() => recorder.Start(true, MacroValidator.MaxActions + 1));
    }

    [Fact]
    public void TimingIgnoresSyntheticInputAutoRepeatUnmatchedReleasesAndDisabledMotion()
    {
        var recorder = new MacroRecorderService(_clock);
        recorder.Start(false, 10);
        _clock.Advance(1000);
        Assert.False(recorder.Capture(Down, synthetic: true));
        Assert.False(recorder.Capture(Up));
        Assert.True(recorder.Capture(Down));
        _clock.Advance(25);
        Assert.False(recorder.Capture(Down));
        Assert.False(recorder.Capture(Up, synthetic: true));
        Assert.False(recorder.Capture(new(MacroActionType.MouseMove, 0, 7, -2)));
        Assert.False(recorder.Capture(new(MacroActionType.MouseDown, 7)));
        Assert.False(recorder.Capture(Wait(15)));
        _clock.Advance(50);
        Assert.True(recorder.Capture(Up));
        Assert.Equal(new[] { Down, Wait(75), Up }, recorder.Stop());
    }

    [Fact]
    public void MouseButtonsWheelAndThrottledRelativeMovementAreRecorded()
    {
        var recorder = new MacroRecorderService(_clock);
        var down = new MacroAction(MacroActionType.MouseDown, 4);
        var up = new MacroAction(MacroActionType.MouseUp, 4);
        var wheel = new MacroAction(MacroActionType.MouseWheel, -120);
        var move = new MacroAction(MacroActionType.MouseMove, 0, 7, -2);
        recorder.Start(true, 20);
        Assert.False(recorder.Capture(move with { X = 0, Y = 0 }));
        Assert.True(recorder.Capture(down));
        _clock.Advance(5);
        Assert.False(recorder.Capture(move));
        _clock.Advance(15);
        Assert.True(recorder.Capture(move));
        _clock.Advance(20);
        Assert.True(recorder.Capture(wheel));
        Assert.True(recorder.Capture(up));
        Assert.Equal(new[] { down, Wait(20), move, Wait(20), wheel, up }, recorder.Stop());
    }

    [Fact]
    public void LongPauseIsSplitIntoValidDelaysAndCapacityStopsSession()
    {
        var recorder = new MacroRecorderService(_clock);
        recorder.Start(false, 5);
        Assert.True(recorder.Capture(Down));
        _clock.Advance(120001);
        Assert.True(recorder.Capture(Up));
        Assert.False(recorder.IsRecording);
        Assert.False(recorder.Capture(Down));
        Assert.Equal(new[] { Down, Wait(60000), Wait(60000), Wait(1), Up }, recorder.Stop());
    }

    [Fact]
    public void NoTrailingDelayWhenNewEventDoesNotFit()
    {
        var recorder = new MacroRecorderService(_clock);
        recorder.Start(false, 2);
        Assert.True(recorder.Capture(Down));
        _clock.Advance(10);
        Assert.False(recorder.Capture(Up));
        Assert.False(recorder.IsRecording);
        Assert.Equal(new[] { Down }, recorder.Stop());
    }
}
