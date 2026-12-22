namespace BeastHub.Core.Tests;

public sealed class MacroSequenceTests
{
    private static readonly MacroAction Down = new(MacroActionType.KeyDown, 65);
    private static readonly MacroAction Up = new(MacroActionType.KeyUp, 65);
    private static MacroAction Wait(int ms) => new(MacroActionType.Delay, ms);

    [Fact]
    public void InsertUpdateDuplicateDeleteAndMoveAdjustDuration()
    {
        var editor = new MacroSequence();
        editor.Insert(0, Down, Up);
        editor.Insert(1, Wait(25));
        editor.Update(1, Wait(50));
        editor.Duplicate(1);
        Assert.Equal(100, editor.DurationMs);
        editor.Move(1, 3);
        Assert.Equal(new[] { Down, Wait(50), Up, Wait(50) }, editor.Items);
        editor.Move(3, 0);
        Assert.Equal(new[] { Wait(50), Down, Wait(50), Up }, editor.Items);
        editor.Delete(0);
        Assert.Equal(new[] { Down, Wait(50), Up }, editor.Items);
        Assert.Equal(50, editor.DurationMs);
    }

    [Fact]
    public void UndoRedoRestoreExactStepsAndNewEditStartsNewHistoryBranch()
    {
        var editor = new MacroSequence();
        var source = new[] { Down, Up };
        editor.Reset(source);
        source[0] = Wait(50);
        Assert.False(editor.CanUndo);
        editor.Insert(1, Wait(50));
        editor.Clear();
        Assert.Empty(editor.Items);
        editor.Undo();
        Assert.Equal(new[] { Down, Wait(50), Up }, editor.Items);
        editor.Undo();
        Assert.Equal(new[] { Down, Up }, editor.Items);
        editor.Redo();
        Assert.Equal(50, editor.DurationMs);
        Assert.True(editor.CanRedo);
        editor.Update(1, Wait(150));
        Assert.False(editor.CanRedo);
        editor.Redo();
        Assert.Equal(150, editor.DurationMs);
        editor.Reset([]);
        Assert.False(editor.CanUndo);
        Assert.False(editor.CanRedo);
    }

    [Fact]
    public void EqualizeAddsExactlyOneDelayBetweenActionsAndCanRemoveDelays()
    {
        var editor = new MacroSequence();
        var wheel = new MacroAction(MacroActionType.MouseWheel, -120);
        var original = new[] { Wait(30), Down, Wait(50), Wait(50), Up, wheel, Wait(10) };
        editor.Reset(original);
        editor.Equalize(125);
        Assert.Equal(new[] { Down, Wait(125), Up, Wait(125), wheel }, editor.Items);
        Assert.Equal(250, editor.DurationMs);
        editor.Equalize(0);
        Assert.Equal(new[] { Down, Up, wheel }, editor.Items);
        editor.Undo();
        editor.Undo();
        Assert.Equal(original, editor.Items);
    }

    [Fact]
    public void InvalidOrOversizedEditDoesNotChangeContentsOrHistory()
    {
        var editor = new MacroSequence();
        editor.Reset(Enumerable.Repeat(Down, MacroValidator.MaxActions));
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Duplicate(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Equalize(1));
        Assert.Throws<ArgumentException>(() => editor.Update(0, Wait(-1)));
        Assert.Throws<ArgumentException>(() => editor.Equalize(MacroValidator.MaxDelayMs + 1));
        Assert.Equal(MacroValidator.MaxActions, editor.Items.Count);
        Assert.All(editor.Items, item => Assert.Equal(Down, item));
        Assert.False(editor.CanUndo);
    }
}
