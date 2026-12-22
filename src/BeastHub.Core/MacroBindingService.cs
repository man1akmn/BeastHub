namespace BeastHub.Core;

// Software assignments never replace the hardware profile's button array.
public sealed class MacroBindingService : IMacroBindingService
{
    public MacroLibrary Bind(MacroLibrary library, Guid profileId, int buttonIndex, Guid? macroId)
    {
        if (profileId == Guid.Empty || buttonIndex is < 2 or > 4)
            throw new ArgumentException("Only a middle or side button can trigger a macro.");
        var bindings = library.Bindings.Where(b => b.ProfileId != profileId || b.ButtonIndex != buttonIndex);
        if (macroId is { } id) bindings = bindings.Append(new(profileId, buttonIndex, id));
        var updated = library with { Bindings = bindings.ToArray() };
        MacroValidator.Validate(updated);
        return updated;
    }

    public Macro? Resolve(MacroLibrary library, Guid profileId, int buttonIndex)
    {
        if (profileId == Guid.Empty || buttonIndex is < 2 or > 4) return null;
        var binding = library.Bindings.FirstOrDefault(b => b.ProfileId == profileId && b.ButtonIndex == buttonIndex);
        if (binding == null) return null;
        return library.Macros.FirstOrDefault(m => m.Id == binding.MacroId && m.Actions.Length != 0);
    }

    public MacroLibrary RemoveMacro(MacroLibrary library, Guid macroId) => library with
    {
        Macros = library.Macros.Where(m => m.Id != macroId).ToArray(),
        Bindings = library.Bindings.Where(b => b.MacroId != macroId).ToArray()
    };

    public MacroLibrary Prune(MacroLibrary library, IEnumerable<Guid> profileIds)
    {
        if (library.Bindings.Length == 0) return library;
        var valid = profileIds.ToHashSet();
        var kept = library.Bindings.Where(b => valid.Contains(b.ProfileId)).ToArray();
        return kept.Length == library.Bindings.Length ? library : library with { Bindings = kept };
    }
}
