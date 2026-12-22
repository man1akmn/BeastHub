using static BeastHub.Core.MacroTriggerGate.Decision;

namespace BeastHub.Core.Tests;

public sealed class MacroTriggerTests
{
    private readonly MacroTriggerGate _gate = new();
    private static Macro Sample(MacroPlaybackMode mode)
    {
        var now = DateTimeOffset.UtcNow;
        return new(Guid.NewGuid(), "Test", now, now, [new(MacroActionType.MouseWheel, 120)], mode);
    }

    [Fact]
    public void HoldStopsOnlyForOriginalPhysicalRelease()
    {
        var macro = Sample(MacroPlaybackMode.RepeatWhileHolding);
        Assert.Equal(Ignore, _gate.Button(3, true, macro, false, synthetic: true));
        Assert.Equal(Start, _gate.Button(3, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(3, true, macro, true));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(4, false, macro, true));
        Assert.Equal(Ignore, _gate.Button(3, false, macro, true, synthetic: true));
        Assert.Equal(Stop, _gate.Button(3, false, null, true));
        Assert.Equal(Ignore, _gate.Button(3, false, null, false));
    }

    [Fact]
    public void ToggleRequiresReleaseThenSecondPhysicalPress()
    {
        var macro = Sample(MacroPlaybackMode.Toggle);
        Assert.Equal(Start, _gate.Button(4, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, true));
        Assert.Equal(Ignore, _gate.Button(4, false, macro, true));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, true, synthetic: true));
        Assert.Equal(Stop, _gate.Button(4, true, macro, true));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(4, false, macro, false));
        Assert.Equal(Start, _gate.Button(4, true, macro, false));
    }

    [Theory]
    [InlineData(MacroPlaybackMode.NoRepeat)]
    [InlineData(MacroPlaybackMode.FixedRepeat)]
    public void FinitePlaybackWaitsForCompletionAndFreshPress(MacroPlaybackMode mode)
    {
        var macro = Sample(mode);
        Assert.Equal(Start, _gate.Button(2, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(2, false, macro, true));
        Assert.Equal(Ignore, _gate.Button(2, true, macro, true));
        _gate.Completed();
        Assert.Equal(Ignore, _gate.Button(2, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(2, false, macro, false));
        Assert.Equal(Start, _gate.Button(2, true, macro, false));
    }

    [Theory]
    [InlineData(MacroPlaybackMode.NoRepeat)]
    [InlineData(MacroPlaybackMode.FixedRepeat)]
    [InlineData(MacroPlaybackMode.RepeatWhileHolding)]
    [InlineData(MacroPlaybackMode.Toggle)]
    public void DisconnectResetDropsTheActiveRunAndAllHeldButtons(MacroPlaybackMode mode)
    {
        var macro = Sample(mode);
        Assert.Equal(Start, _gate.Button(3, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, true));
        _gate.Reset();
        Assert.Equal(Ignore, _gate.Button(3, false, null, false));
        Assert.Equal(Start, _gate.Button(4, true, macro, false));
        _gate.Reset();
        Assert.Equal(Start, _gate.Button(4, true, macro, false));
    }

    [Fact]
    public void RejectsBusyUnboundPrimaryAndEmptyInputs()
    {
        var macro = Sample(MacroPlaybackMode.NoRepeat);
        Assert.Equal(Ignore, _gate.Button(0, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(1, true, macro, false));
        Assert.Equal(Ignore, _gate.Button(2, true, null, false));
        Assert.Equal(Ignore, _gate.Button(3, true, macro with { Actions = [] }, false));
        Assert.Equal(Ignore, _gate.Button(4, true, macro, true));
    }
}
