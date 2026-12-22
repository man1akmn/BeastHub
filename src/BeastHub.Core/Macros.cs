namespace BeastHub.Core;

public enum MacroActionType { KeyDown, KeyUp, MouseDown, MouseUp, MouseWheel, Delay, MouseMove }
public enum MacroPlaybackMode { NoRepeat, RepeatWhileHolding, Toggle, FixedRepeat }

// Value is a virtual key, zero-based mouse button, signed wheel delta or milliseconds.
// Motion uses relative X and Y. Actions are immutable so the editor can share snapshots.
public sealed record MacroAction(MacroActionType Type, int Value = 0, int X = 0, int Y = 0);
public sealed record Macro(Guid Id, string Name, DateTimeOffset CreatedUtc, DateTimeOffset ModifiedUtc,
    MacroAction[] Actions, MacroPlaybackMode Mode = MacroPlaybackMode.NoRepeat, int RepeatCount = 2,
    int RepeatDelayMs = 100, bool RecordMovement = false);
public sealed record MacroBinding(Guid ProfileId, int ButtonIndex, Guid MacroId);
public sealed record MacroLibrary(Macro[] Macros, MacroBinding[] Bindings,
    string StopShortcut = "Ctrl+Shift+F11", int SchemaVersion = 1)
{
    public static MacroLibrary Empty => new([], []);
}

public interface IMacroRepository
{
    bool Recovered { get; }
    MacroLibrary Load();
    void Save(MacroLibrary library);
    Macro Import(string path);
    void Export(string path, Macro macro);
}

public interface IMacroBindingService
{
    MacroLibrary Bind(MacroLibrary library, Guid profileId, int buttonIndex, Guid? macroId);
    Macro? Resolve(MacroLibrary library, Guid profileId, int buttonIndex);
    MacroLibrary RemoveMacro(MacroLibrary library, Guid macroId);
    MacroLibrary Prune(MacroLibrary library, IEnumerable<Guid> profileIds);
}

public interface IMacroInput
{
    nint TargetWindow { get; }
    bool IsDown(MacroAction down) => false;
    void Send(MacroAction action);
}
public interface IMacroPlayer : IDisposable
{
    bool IsPlaying { get; }
    Task PlayAsync(Macro macro, CancellationToken token);
    void Stop();
    Task StopAsync();
}

public interface IMacroRecorder
{
    bool IsRecording { get; }
    int Count { get; }
    void Start(bool movement, int capacity);
    bool Capture(MacroAction action, bool synthetic = false);
    MacroAction[] Stop();
    void Cancel();
}
