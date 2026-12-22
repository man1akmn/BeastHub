namespace BeastHub.Core;

/// <summary>Consumes events only from the foreground recording surface. No keyboard listener is installed.</summary>
public sealed class MacroRecorderService(TimeProvider clock) : IMacroRecorder
{
    readonly List<MacroAction> events = [];
    readonly HashSet<(bool Mouse, int Code)> held = [];
    long lastTime;
    int limit;
    bool movement;

    public int Count => events.Count;
    public bool IsRecording { get; private set; }

    public void Start(bool movement, int capacity)
    {
        if (IsRecording || capacity is < 1 or > MacroValidator.MaxActions) throw new InvalidOperationException();
        Cancel();
        this.movement = movement;
        limit = capacity;
        IsRecording = true;
    }

    public bool Capture(MacroAction action, bool synthetic = false)
    {
        if (!IsRecording || synthetic || action.Type == MacroActionType.Delay) return false;
        if (action.Type == MacroActionType.MouseMove && (!movement || action.X == 0 && action.Y == 0)) return false;
        try { MacroValidator.Validate(action); }
        catch (ArgumentException) { return false; }
        var now = clock.GetTimestamp();
        var elapsed = Count == 0 ? 0 : (long)clock.GetElapsedTime(lastTime, now).TotalMilliseconds;
        if (action.Type == MacroActionType.MouseMove && elapsed < 12 && Count != 0) return false;
        var down = action.Type is MacroActionType.KeyDown or MacroActionType.MouseDown;
        var up = action.Type is MacroActionType.KeyUp or MacroActionType.MouseUp;
        var key = (action.Type is MacroActionType.MouseDown or MacroActionType.MouseUp, action.Value);
        if (up && !held.Contains(key) || down && held.Contains(key)) return false;
        var waits = (elapsed + MacroValidator.MaxDelayMs - 1) / MacroValidator.MaxDelayMs;
        if (waits + Count + 1 > limit) { IsRecording = false; return false; }
        while (elapsed > 0)
        {
            int delay = (int)Math.Min(elapsed, MacroValidator.MaxDelayMs);
            events.Add(new(MacroActionType.Delay, delay));
            elapsed -= delay;
        }
        if (down) held.Add(key);
        if (up) held.Remove(key);
        events.Add(action);
        lastTime = now;
        if (Count >= limit) IsRecording = false;
        return true;
    }

    public MacroAction[] Stop()
    {
        var result = events.ToArray();
        Cancel();
        return result;
    }

    public void Cancel()
    {
        IsRecording = false;
        events.Clear();
        held.Clear();
    }
}

/// <summary>All transitions run on the window thread. Ignore auto-repeat, foreign releases and concurrent starts.</summary>
public sealed class MacroTriggerGate
{
    readonly HashSet<int> held = [];
    int? activeButton;
    MacroPlaybackMode? mode;

    public enum Decision { Ignore, Start, Stop }

    public Decision Button(int button, bool down, Macro? bound, bool busy, bool synthetic = false)
    {
        if (synthetic || button is < 2 or > 4) return Decision.Ignore;
        if (!down)
        {
            if (!held.Remove(button)) return Decision.Ignore;
            if (button == activeButton && mode == MacroPlaybackMode.RepeatWhileHolding)
            {
                Completed();
                return Decision.Stop;
            }
            return Decision.Ignore;
        }
        if (!held.Add(button)) return Decision.Ignore;
        if (button == activeButton && mode == MacroPlaybackMode.Toggle)
        {
            Completed();
            return Decision.Stop;
        }
        if (busy || activeButton != null || bound == null || bound.Actions.Length == 0) return Decision.Ignore;
        activeButton = button;
        mode = bound.Mode;
        return Decision.Start;
    }

    public void Completed() { activeButton = null; mode = null; }
    public void Reset() { Completed(); held.Clear(); }
}
