using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using BeastHub.Core;
using static BeastHub.Core.MacroActionType;
using static BeastHub.Core.MacroPlaybackMode;

namespace BeastHub.Infrastructure.Tests;

// All playback tests use a fake sink. Packet tests exercise the pure encoder only.
public sealed class MacroPlaybackTests
{
    private static readonly MacroAction Press = new(KeyDown, 0x41);
    private static readonly MacroAction Release = new(KeyUp, 0x41);
    private static readonly MacroAction Click = new(MouseDown, 3);
    private static readonly MacroAction Lift = new(MouseUp, 3);
    private static readonly MacroAction Wheel = new(MouseWheel, -120);
    private static readonly MacroAction Move = new(MouseMove, X: -42, Y: 7);
    private static readonly MacroAction Pause = new(Delay, 60_000);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static Macro Sequence(params MacroAction[] actions) =>
        new(Guid.NewGuid(), "Test", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, actions,
            RepeatDelayMs: 0, RecordMovement: true);

    private sealed class Sink : IMacroInput
    {
        public nint TargetWindow { get; set; } = 1;
        public readonly ConcurrentQueue<MacroAction> Events = new();
        public Func<MacroAction, bool>? Held { get; set; }
        public Action<MacroAction>? Before { get; set; }
        public Action<MacroAction>? After { get; set; }
        public bool IsDown(MacroAction down) => Held?.Invoke(down) == true;

        public void Send(MacroAction action)
        {
            Before?.Invoke(action);
            Events.Enqueue(action);
            After?.Invoke(action);
        }

        public Task WaitFor(MacroAction action, int count = 1)
        {
            TaskCompletionSource source = new(TaskCreationOptions.RunContinuationsAsynchronously);
            After = value =>
            {
                if (action == value && --count == 0) source.TrySetResult();
            };
            return source.Task.WaitAsync(Timeout);
        }
    }

    [Fact]
    public async Task FocusChangeReleasesHeldInputsAndPreventsFurtherActions()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var pressed = sink.WaitFor(Click);
        var run = player.PlayAsync(Sequence(Press,Click,Pause,Wheel),default);
        await pressed;
        sink.TargetWindow = 2;
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Timeout));
        Assert.Equal(new[] {Press,Click,Lift,Release},sink.Events);
    }

    [Fact]
    public async Task InvalidTargetNeverReceivesInput()
    {
        var sink = new Sink { TargetWindow = 0 };
        using var player = new MacroPlaybackService(sink);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>player.PlayAsync(Sequence(Press),default));
        Assert.Empty(sink.Events);
    }

    [Fact]
    public async Task SingleRunPreservesInputOrderAndReleasesUnpairedHoldsExactlyOnce()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var macro = Sequence(Press, Press, new(Delay, 1), Wheel, Move, Click);
        await player.PlayAsync(macro, default).WaitAsync(Timeout);
        Assert.Equal(new[] { Press, Press, Wheel, Move, Click, Lift, Release }, sink.Events);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task FixedRepeatReleasesUnfinishedPressBeforeNextIteration()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var macro = Sequence(Click) with { Mode = FixedRepeat, RepeatCount = 3 };
        await player.PlayAsync(macro, default).WaitAsync(Timeout);
        Assert.Equal(new[] { Click, Lift, Click, Lift, Click, Lift }, sink.Events);
    }

    [Theory]
    [InlineData(RepeatWhileHolding)]
    [InlineData(Toggle)]
    public async Task ContinuousModeStopsOnCoordinatorSignal(MacroPlaybackMode mode)
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var twice = sink.WaitFor(Click, 2);
        var run = player.PlayAsync(Sequence(Click) with { Mode = mode }, default);
        await twice;
        await player.StopAsync().WaitAsync(Timeout);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(sink.Events.Count >= 4);
        Assert.Equal(Lift, sink.Events.Last());
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task StopInterruptsRepeatDelay()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var first = sink.WaitFor(Release);
        var run = player.PlayAsync(Sequence(Press, Release) with
        {
            Mode = FixedRepeat, RepeatCount = 2, RepeatDelayMs = 60_000
        }, default);
        await first;
        player.Stop();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Timeout));
        Assert.Equal(new[] { Press, Release }, sink.Events);
    }

    [Fact]
    public async Task ExternalCancellationReleasesOwnedInputsInReverseOrderAndRejectsParallelRun()
    {
        using var cancel = new CancellationTokenSource();
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var pressed = sink.WaitFor(Click);
        var run = player.PlayAsync(Sequence(Press, Click, Pause, Wheel), cancel.Token);
        await pressed;
        Assert.True(player.IsPlaying);
        await Assert.ThrowsAsync<InvalidOperationException>(() => player.PlayAsync(Sequence(Wheel), default));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Timeout));
        Assert.Equal(new[] { Press, Click, Lift, Release }, sink.Events);
        await player.PlayAsync(Sequence(Wheel), default);
        Assert.Equal(Wheel, sink.Events.Last());
    }

    [Fact]
    public async Task DisposeWaitsForFinalReleaseAndBlocksNewStarts()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        var pressed = sink.WaitFor(Press);
        var run = player.PlayAsync(Sequence(Press, Pause), default);
        await pressed;
        player.Dispose();
        Assert.Equal(new[] { Press, Release }, sink.Events);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => player.PlayAsync(Sequence(Wheel), default));
    }

    [Fact]
    public async Task FailedDownReleasesOnlySuccessfulPress()
    {
        var sink = new Sink { Before = a => { if (a == Click) throw new IOException(); } };
        using var player = new MacroPlaybackService(sink);
        await Assert.ThrowsAsync<IOException>(() => player.PlayAsync(Sequence(Press, Click), default));
        Assert.Equal(new[] { Press, Release }, sink.Events);
    }

    [Fact]
    public async Task PhysicalHoldsAreNeverReleased()
    {
        var sink = new Sink { Held = a => a == Click };
        using var player = new MacroPlaybackService(sink);
        await Assert.ThrowsAsync<InvalidOperationException>(() => player.PlayAsync(Sequence(Press, Click), default));
        Assert.Equal(new[] { Press, Release }, sink.Events);
    }

    [Fact]
    public async Task FailedReleaseDoesNotBlockOtherReleasesAndIsRetriedOnce()
    {
        int failures = 0;
        var sink = new Sink { Before = a => { if (a == Lift && ++failures == 1) throw new IOException(); } };
        using var player = new MacroPlaybackService(sink);
        await player.PlayAsync(Sequence(Press, Click), default);
        Assert.Equal(new[] { Press, Click, Release, Lift }, sink.Events);
        Assert.Equal(2, failures);
    }

    [Fact]
    public async Task PersistentReleaseFailureIsReported()
    {
        var sink = new Sink { Before = a => { if (a == Lift) throw new IOException(); } };
        using var player = new MacroPlaybackService(sink);
        await Assert.ThrowsAsync<IOException>(() => player.PlayAsync(Sequence(Press, Click), default));
        Assert.Equal(new[] { Press, Click, Release }, sink.Events);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task EmptyInvalidAndPrecancelledMacrosNeverReachInput()
    {
        var sink = new Sink();
        using var player = new MacroPlaybackService(sink);
        await Assert.ThrowsAsync<ArgumentException>(() => player.PlayAsync(Sequence(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => player.PlayAsync(Sequence(Press, Lift), default));
        await Assert.ThrowsAsync<ArgumentException>(() => player.PlayAsync(Sequence(Press, new(Delay, -1)), default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => player.PlayAsync(Sequence(Press), new(true)));
        Assert.Empty(sink.Events);
    }

    [Fact]
    public async Task RunningSequenceIsIsolatedFromEdits()
    {
        var macro = Sequence(Press, Release);
        var sink = new Sink { After = _ => macro.Actions[1] = Click };
        using var player = new MacroPlaybackService(sink);
        await player.PlayAsync(macro, default);
        Assert.Equal(new[] { Press, Release }, sink.Events);
    }

    [Fact]
    public void Win32PacketMatchesInputLayoutAndTagsExtendedKeyUp()
    {
        Assert.Equal(IntPtr.Size == 8 ? 40 : 28, Marshal.SizeOf<WindowsMacroInput.Packet>());
        Assert.Equal(IntPtr.Size, (int)Marshal.OffsetOf<WindowsMacroInput.Packet>("Data"));
        Assert.Equal(IntPtr.Size == 8 ? 24 : 20, (int)Marshal.OffsetOf<WindowsMacroInput.MouseData>("ExtraInfo"));
        Assert.Equal(IntPtr.Size == 8 ? 16 : 12, (int)Marshal.OffsetOf<WindowsMacroInput.KeyData>("ExtraInfo"));
        var packet = WindowsMacroInput.Encode(new(KeyUp, 0x27), 0xE04D);
        Assert.Equal(1u, packet.Type);
        Assert.Equal(0x27, packet.Data.Keyboard.Key);
        Assert.Equal(0x4D, packet.Data.Keyboard.Scan);
        Assert.Equal(3u, packet.Data.Keyboard.Flags);
        Assert.Equal((nuint)WindowsMacroInput.Mark, packet.Data.Keyboard.ExtraInfo);
    }

    [Theory]
    [InlineData(0, 0x02, 0x04, 0)]
    [InlineData(1, 0x08, 0x10, 0)]
    [InlineData(2, 0x20, 0x40, 0)]
    [InlineData(3, 0x80, 0x100, 1)]
    [InlineData(4, 0x80, 0x100, 2)]
    public void Win32ButtonsHaveCorrectFlagsAndSyntheticTag(int button, int down, int up, int data)
    {
        var packet = WindowsMacroInput.Encode(new(MouseDown, button));
        Assert.Equal(0u, packet.Type);
        Assert.Equal((uint)down, packet.Data.Mouse.Flags);
        Assert.Equal((uint)data, packet.Data.Mouse.Data);
        Assert.Equal((nuint)WindowsMacroInput.Mark, packet.Data.Mouse.ExtraInfo);
        var release = WindowsMacroInput.Encode(new(MouseUp, button));
        Assert.Equal((uint)up, release.Data.Mouse.Flags);
        Assert.Equal((uint)data, release.Data.Mouse.Data);
    }

    [Fact]
    public void SignedWheelAndMotionUseRelativeMovement()
    {
        var wheel = WindowsMacroInput.Encode(Wheel).Data.Mouse;
        Assert.Equal(0x0800u, wheel.Flags);
        Assert.Equal(-120, unchecked((int)wheel.Data));
        var move = WindowsMacroInput.Encode(Move).Data.Mouse;
        Assert.Equal(1u, move.Flags);
        Assert.Equal((-42, 7), (move.X, move.Y));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsMacroInput.Encode(Pause));
    }
}
