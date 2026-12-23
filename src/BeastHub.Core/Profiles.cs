using System.Text.Json.Serialization;

namespace BeastHub.Core;

public sealed record GameProfile(Guid Id, string Name, MouseSettings Settings, string? Executable = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] int? Rgb = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ProfileOrigin? Origin = null);

public sealed record AppState(
    GameProfile[] Profiles,
    Guid ActiveId,
    Guid DefaultId,
    string Language = "ru",
    bool AutoSwitch = false,
    bool Notifications = true,
    int BatteryThreshold = 20,
    bool MinimizeToTray = false,
    bool StartWithWindows = false,
    int SchemaVersion = 1,
    bool OnlineArtwork = true)
{
    [JsonIgnore]
    public GameProfile Active => Profiles.First(p => p.Id == ActiveId);

    public static AppState Create(bool demo = false)
    {
        var desktop = new GameProfile(Guid.NewGuid(), "Desktop", MouseSettings.Default);
        if (!demo) return new([desktop], desktop.Id, desktop.Id);

        var game = new GameProfile(Guid.NewGuid(), "Counter-Strike 2", MouseSettings.Default with
        {
            Stages = [400, 800, 1600, 3200], ActiveStage = 1, PollingRate = 4000
        });
        return new([desktop, game], game.Id, desktop.Id);
    }
}

public interface ISettingsStorage
{
    bool HasState { get; }
    bool Recovered { get; }
    AppState Load();
    void Save(AppState state);
    void Reset();
    GameProfile Import(string path);
    void Export(string path, GameProfile profile);
}

public interface IActiveApplicationService
{
    // Unknown or our own window: leave the current profile alone.
    string? GetForegroundExecutable();
}

public interface IProfileService
{
    AppState Create(AppState state, string name, MouseSettings? settings = null);
    AppState Update(AppState state, GameProfile profile);
    AppState Delete(AppState state, Guid id);
    AppState Duplicate(AppState state, Guid id);
    AppState Activate(AppState state, Guid id);
    AppState SetDefault(AppState state, Guid id);
    AppState Import(AppState state, GameProfile profile);
    AppState SwitchFor(AppState state, string? executable);
}

// Bounds of the offline profile editor. Device adapters must apply their own
// narrower constraints for the actual firmware and connection before writing.
public static class ProfileValidator
{
    public const int MaxNameLength = 64;

    public static void Validate(MouseSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        static bool InvalidDpi(int value) => value is < 50 or > 30000 || value % 50 != 0;
        if (settings.DpiColors is { } colors && (colors.Length != 6 || colors.Any(c => c is < 0 or > 0xFFFFFF)))
            throw new ArgumentException("Expected six RGB values.");
        if (settings.Stages is not { Length: >= 1 and <= 6 } || settings.Stages.Any(InvalidDpi) ||
            settings.ActiveStage < 0 || settings.ActiveStage >= settings.Stages.Length ||
            settings.YStages is { } y && (y.Length != settings.Stages.Length || y.Any(InvalidDpi)))
            throw new ArgumentException("Invalid DPI values or active stage.", nameof(settings));
        if (settings.PollingRate is not (125 or 250 or 500 or 1000 or 2000 or 4000 or 8000))
            throw new ArgumentException("Unsupported polling rate.", nameof(settings));
        if (settings.DebounceMs is < 0 or > 15 || settings.LiftOffMm is not (0.7 or 1 or 2) ||
            settings.SleepMinutes is < 0 or > 30)
            throw new ArgumentException("Invalid sensor or timing settings.", nameof(settings));
        if (settings.Buttons is { } buttons && (buttons.Length != 5 || !buttons.Contains("Left") ||
            !buttons.Contains("Right") || !buttons.All(IsButton)))
            throw new ArgumentException("Keep left and right clicks assigned to valid buttons.", nameof(settings));
    }

    public static bool IsButton(string? action)
    {
        if (action is "Left" or "Right" or "Middle" or "Back" or "Forward" or "Dpi") return true;
        if (action is null || action.Length > 48 || !action.StartsWith("Key:", StringComparison.Ordinal))
            return false;
        var key = action[4..];
        if (key.StartsWith("Ctrl+", StringComparison.Ordinal)) key = key[5..];
        if (key.StartsWith("Shift+", StringComparison.Ordinal)) key = key[6..];
        if (key.StartsWith("Alt+", StringComparison.Ordinal)) key = key[4..];
        return key is "Enter" or "Escape" or "Backspace" or "Tab" or "Space" or "F10" or "F11" or "F12"
            or ['F', >= '1' and <= '9'] or [>= 'A' and <= 'Z'] or [>= '0' and <= '9'];
    }

    public static void Validate(GameProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Rgb is < 0 or > 0xffffff || profile.Id == Guid.Empty || string.IsNullOrWhiteSpace(profile.Name) ||
            profile.Name.Length > MaxNameLength || profile.Name.Any(char.IsControl) ||
            profile.Name != profile.Name.Trim())
            throw new ArgumentException("Invalid profile name or ID.", nameof(profile));
        if(profile.Origin is {} origin && (string.IsNullOrWhiteSpace(origin.Application) ||
            string.IsNullOrWhiteSpace(origin.Format) || new[]{origin.Application,origin.Format,origin.Version,origin.Model}
                .Any(s=>s!=null && (s.Length>64 || s.Any(char.IsControl)))))
            throw new ArgumentException("Invalid profile origin.",nameof(profile));
        if (profile.Executable is { } path && !IsExecutable(path))
            throw new ArgumentException("Use an absolute .exe file path.", nameof(profile));
        Validate(profile.Settings);
    }

    private static bool IsExecutable(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length > 32767 ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\") ||
            path.AsSpan(2).Contains(':') || path.Any(c => char.IsControl(c) || "<>\"|?*".Contains(c)))
            return false;
        return Path.GetFileName(path).Length > 4 && path.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
    }

    public static void Validate(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.SchemaVersion != 1 || state.Language is not ("ru" or "en") ||
            state.BatteryThreshold is < 1 or > 100 || state.Profiles is not { Length: >= 1 and <= 256 })
            throw new ArgumentException("Invalid application settings.", nameof(state));
        HashSet<Guid> ids = [];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in state.Profiles)
        {
            Validate(profile);
            if (!ids.Add(profile.Id) || !names.Add(profile.Name) ||
                profile.Executable is { } path && !paths.Add(path))
                throw new ArgumentException("Duplicate profile name, ID or executable.", nameof(state));
        }
        if (!ids.Contains(state.DefaultId) || !ids.Contains(state.ActiveId))
            throw new ArgumentException("Unknown default or active profile.", nameof(state));
    }
}

public sealed class ProfileService : IProfileService
{
    public AppState Create(AppState state, string name, MouseSettings? settings = null) =>
        Add(state, new(Guid.NewGuid(), name.Trim(), settings ?? MouseSettings.Default));

    public AppState Update(AppState state, GameProfile profile)
    {
        Find(state, profile.Id);
        var updated = Copy(profile with { Name = profile.Name.Trim() });
        return Check(state with { Profiles = state.Profiles.Select(p => p.Id == profile.Id ? updated : p).ToArray() });
    }

    public AppState Delete(AppState state, Guid id)
    {
        Find(state, id);
        if (state.Profiles.Length == 1) throw new ArgumentException("Cannot delete the last profile.", nameof(id));
        var remaining = state.Profiles.Where(p => p.Id != id).ToArray();
        var nextDefault = id == state.DefaultId ? remaining[0].Id : state.DefaultId;
        return Check(state with
        {
            Profiles = remaining, DefaultId = nextDefault, ActiveId = id == state.ActiveId ? nextDefault : state.ActiveId
        });
    }

    public AppState Duplicate(AppState state, Guid id) =>
        Import(state, Find(state, id) with { Executable = null });

    public AppState Activate(AppState state, Guid id)
    {
        Find(state, id);
        return state.ActiveId == id ? state : state with { ActiveId = id };
    }

    public AppState SetDefault(AppState state, Guid id)
    {
        Find(state, id);
        return state.DefaultId == id ? state : state with { DefaultId = id };
    }

    public AppState Import(AppState state, GameProfile profile)
    {
        ProfileValidator.Validate(profile);
        var name = profile.Name;
        for (var i = 2; state.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); i++)
        {
            var suffix = $" ({i})";
            int cut = Math.Min(profile.Name.Length, ProfileValidator.MaxNameLength - suffix.Length);
            if (char.IsHighSurrogate(profile.Name[cut - 1])) cut--;
            name = profile.Name[..cut].TrimEnd() + suffix;
        }
        bool conflict = state.Profiles.Any(p => string.Equals(profile.Executable, p.Executable, StringComparison.OrdinalIgnoreCase));
        return Add(state, profile with { Id = Guid.NewGuid(), Name = name, Executable = conflict ? null : profile.Executable });
    }

    public AppState SwitchFor(AppState state, string? executable)
    {
        if (!state.AutoSwitch || executable is null) return state;
        var match = state.Profiles.FirstOrDefault(p => executable.Equals(p.Executable, StringComparison.OrdinalIgnoreCase));
        return Activate(state, match?.Id ?? state.DefaultId);
    }

    private static AppState Add(AppState state, GameProfile item) =>
        Check(state with { Profiles = [.. state.Profiles, Copy(item)], ActiveId = item.Id });

    private static GameProfile Copy(GameProfile profile)
    {
        ProfileValidator.Validate(profile);
        return profile with { Settings = profile.Settings.Copy() };
    }

    private static AppState Check(AppState state)
    {
        ProfileValidator.Validate(state);
        return state;
    }

    private static GameProfile Find(AppState state, Guid id) =>
        state.Profiles.FirstOrDefault(p => p.Id == id) ?? throw new ArgumentException("Unknown profile.", nameof(id));
}
