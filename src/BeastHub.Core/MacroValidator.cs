namespace BeastHub.Core;

public static class MacroValidator
{
    public const int MaxNameLength = 64;
    public const int MaxMacros = 256;
    public const int MaxBindings = 256 * 3; // Three eligible buttons on each profile.
    public const int MaxActions = 4096;
    public const int MaxDelayMs = 60000;
    public const int MaxRepeatCount = 1000;
    public const int MaxWheelDelta = 12000;
    public const int MaxMovement = 32767;

    // Keyboard subset of Winuser.h. Exclude pointer/gamepad, system power,
    // Windows logo, reserved codes and non-keyboard packets such as VK_PACKET.
    public static bool IsKey(int vk) => vk is
        0x08 or 0x09 or 0x0C or 0x0D or >= 0x10 and <= 0x14 or 0x1B
        or >= 0x20 and <= 0x39 or >= 0x41 and <= 0x5A or 0x5D
        or >= 0x60 and <= 0x87 or 0x90 or 0x91 or >= 0xA0 and <= 0xB7
        or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2;

    // RegisterHotKey reserves F12 for the debugger. Accept canonical names only.
    public static bool TryParseShortcut(string? shortcut, out bool withShift, out int virtualKey)
    {
        const string shift = "Ctrl+Shift+F", alt = "Ctrl+Alt+F";
        withShift = shortcut?.StartsWith(shift, StringComparison.Ordinal) == true;
        virtualKey = 0;
        if (shortcut == null || (!withShift && !shortcut.StartsWith(alt, StringComparison.Ordinal)))
            return false;
        var suffix = shortcut.AsSpan(withShift ? shift.Length : alt.Length);
        virtualKey = suffix switch
        {
            [>= '1' and <= '9'] => 0x70 + suffix[0] - '1',
            ['1', '0'] => 0x79,
            ['1', '1'] => 0x7A,
            _ => 0
        };
        return virtualKey != 0;
    }

    public static void Validate(MacroAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        bool valid = action.Type switch
        {
            MacroActionType.KeyDown or MacroActionType.KeyUp => IsKey(action.Value),
            MacroActionType.MouseDown or MacroActionType.MouseUp => action.Value is >= 0 and <= 4,
            MacroActionType.MouseWheel => action.Value is >= -MaxWheelDelta and <= MaxWheelDelta and not 0,
            MacroActionType.Delay => action.Value is >= 0 and <= MaxDelayMs,
            MacroActionType.MouseMove => action.Value == 0 &&
                action.X is >= -MaxMovement and <= MaxMovement && action.Y is >= -MaxMovement and <= MaxMovement,
            _ => false
        };
        if (!valid || (action.Type != MacroActionType.MouseMove && (action.X != 0 || action.Y != 0)))
            throw new ArgumentException("Invalid macro action.", nameof(action));
    }

    public static void Validate(Macro macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        if (macro.Id == Guid.Empty || string.IsNullOrWhiteSpace(macro.Name) ||
            macro.Name.Length > MaxNameLength || macro.Name != macro.Name.Trim() ||
            macro.Name.Any(char.IsControl) || macro.CreatedUtc == default || macro.ModifiedUtc < macro.CreatedUtc)
            throw new ArgumentException("Invalid macro identity or dates.", nameof(macro));
        if (!Enum.IsDefined(macro.Mode) || macro.RepeatCount is < 1 or > MaxRepeatCount ||
            macro.RepeatDelayMs is < 0 or > MaxDelayMs || macro.Actions is not { Length: <= MaxActions })
            throw new ArgumentException("Invalid playback settings or action count.", nameof(macro));

        // A held-down input may repeat, and the player releases remaining holds.
        // An imported key-up must never release input that the macro did not press.
        var held = new HashSet<(bool Mouse, int Value)>();
        foreach (var action in macro.Actions)
        {
            Validate(action);
            var input = (action.Type is MacroActionType.MouseDown or MacroActionType.MouseUp, action.Value);
            if (action.Type is MacroActionType.KeyDown or MacroActionType.MouseDown)
                held.Add(input);
            if ((action.Type is MacroActionType.KeyUp or MacroActionType.MouseUp) && !held.Remove(input))
                throw new ArgumentException("Release without a corresponding press.", nameof(macro));
        }
    }

    public static void Validate(MacroLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (library.SchemaVersion != 1 || library.Macros is not { Length: <= MaxMacros } ||
            library.Bindings is not { Length: <= MaxBindings } || !TryParseShortcut(library.StopShortcut, out _, out _))
            throw new ArgumentException("Invalid macro library.", nameof(library));

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var macros = new Dictionary<Guid, Macro>();
        foreach (var macro in library.Macros)
        {
            Validate(macro);
            if (!macros.TryAdd(macro.Id, macro) || !names.Add(macro.Name))
                throw new ArgumentException("Duplicate macro name or ID.", nameof(library));
        }

        var buttons = new HashSet<(Guid ProfileId, int ButtonIndex)>();
        foreach (var binding in library.Bindings)
        {
            if (binding == null || binding.ProfileId == Guid.Empty || binding.ButtonIndex is < 2 or > 4 ||
                !macros.TryGetValue(binding.MacroId, out var macro) || macro.Actions.Length == 0 ||
                !buttons.Add((binding.ProfileId, binding.ButtonIndex)))
                throw new ArgumentException("Invalid or conflicting macro binding.", nameof(library));
        }
    }
}
