namespace BeastHub.Core;

public sealed record ProfileOrigin(string Application,string Format,string? Model=null,string? Version=null);
public sealed record UniversalButton(string Position,string? Action=null,Guid? MacroId=null);
public sealed record LightingZone(string Name,int? Color,string? Effect);
public sealed record UniversalLighting(int? Color=null,bool? Enabled=null,int? Brightness=null,
    int? Speed=null,string? Mode=null,LightingZone[]? Zones=null);

public sealed record UniversalMouseProfile(Guid Id,string Name,ProfileOrigin Origin)
{
    public int[]? Levels { get; init; }
    public int[]? YLevels { get; init; }
    public int? ActiveStage { get; init; }
    public int? ShiftDpi { get; init; }
    public string? DpiSwitch { get; init; }
    public int?[]? Colors { get; init; }
    public int? Polling { get; init; }
    public int? Debounce { get; init; }
    public double? LiftOff { get; init; }
    public bool? MotionSync { get; init; }
    public bool? AngleSnap { get; init; }
    public bool? Ripple { get; init; }
    public bool? HighPerformance { get; init; }
    public int? Sleep { get; init; }
    public string? SensorMode { get; init; }
    public string? PowerMode { get; init; }
    public UniversalButton[]? Buttons { get; init; }
    public UniversalLighting? Lighting { get; init; }
    public string? Executable { get; init; }
    public bool? Active { get; init; }
    public bool? AutoSwitch { get; init; }
    public bool? Default { get; init; }

    public static UniversalMouseProfile Capture(GameProfile profile,Features mask=Features.All,
        IEnumerable<MacroBinding>? bindings=null)
    {
        bool Has(Features f)=>mask.HasFlag(f);
        var s=profile.Settings;
        var buttons=new List<UniversalButton>();
        for(int i=0;i<MouseSettings.StandardButtons.Length;i++)
        {
            var action=Has(Features.Buttons)?s.Buttons?[i]:null;
            var id=bindings?.FirstOrDefault(b=>b.ProfileId==profile.Id && b.ButtonIndex==i)?.MacroId;
            if(action!=null || id!=null)buttons.Add(new(MouseSettings.StandardButtons[i],action,id));
        }
        return new(profile.Id,profile.Name,profile.Origin??new("Beast Hub","Profile v1"))
        {
            Levels=Has(Features.Dpi)?[..s.Stages]:null, ActiveStage=Has(Features.Dpi)?s.ActiveStage:null,
            YLevels=Has(Features.Dpi)?s.YStages?.ToArray():null,
            Colors=Has(Features.DpiColors)?s.DpiColors?.Select(c=>(int?)c).ToArray():null,
            Polling=Has(Features.Polling)?s.PollingRate:null,Debounce=Has(Features.Debounce)?s.DebounceMs:null,
            LiftOff=Has(Features.LiftOff)?s.LiftOffMm:null,MotionSync=Has(Features.MotionSync)?s.MotionSync:null,
            AngleSnap=Has(Features.AngleSnap)?s.AngleSnap:null,Ripple=Has(Features.Ripple)?s.Ripple:null,
            Sleep=Has(Features.Sleep)?s.SleepMinutes:null, HighPerformance=Has(Features.HighPerformance)?s.HighPerformance:null,
            Buttons=buttons.Count==0?null:buttons.ToArray(),Executable=profile.Executable,
            Lighting=profile.Rgb is int color?new(color):null
        };
    }
}

public sealed record UniversalBundle(int Version,UniversalMouseProfile[] Profiles,Macro[] Macros)
{
    public static UniversalBundle Export(AppState state,MacroLibrary library,Guid? only=null)
    {
        var profiles=state.Profiles.Where(p=>only==null || p.Id==only).Select(p=>
            UniversalMouseProfile.Capture(p,bindings:library.Bindings) with
            {Active=state.ActiveId==p.Id,Default=state.DefaultId==p.Id,AutoSwitch=state.AutoSwitch}).ToArray();
        if(profiles.Length==0)throw new ArgumentException();
        var ids=library.Bindings.Where(b=>b.ProfileId==only).Select(b=>b.MacroId).ToHashSet();
        return new(1,profiles,library.Macros.Where(m=>only==null || ids.Contains(m.Id)).ToArray());
    }
}

public sealed record SensorLimits(int MaxDebounce,int MaxSleep,double[] LiftOffs);
public sealed record DeviceCapabilities(string Manufacturer,string Model,DeviceState Snapshot,
    int MinDpi,int MaxDpi,int DpiStep,int StageCount,string[] Positions,
    bool SoftwareMacros,bool HardwareMacros=false,string[]? LightingModes=null,int? MemorySlots=null,SensorLimits? Sensor=null,string[]? ButtonActions=null)
{
    public Features Available=>Snapshot.Status==DeviceStatus.Ready && Snapshot.Settings!=null
        ?Snapshot.Readable & Snapshot.Writable:Features.None;
    public bool SupportsDpi(int n)=>n>=MinDpi && n<=MaxDpi && (n-MinDpi)%DpiStep==0;
    public bool Matches(DeviceState other)=>other.Status==Snapshot.Status && other.Firmware==Snapshot.Firmware &&
        other.Connection==Snapshot.Connection && other.ReceiverFirmware==Snapshot.ReceiverFirmware &&
        other.HardwareProfile==Snapshot.HardwareProfile && other.Writable==Snapshot.Writable && other.Readable==Snapshot.Readable &&
        (other.Rates??[]).SequenceEqual(Snapshot.Rates??[]) && other.Settings!=null && Snapshot.Settings!=null &&
        SettingsMerge.Differences(other.Settings,Snapshot.Settings)==Features.None;
}
public interface IDeviceCapabilitiesProvider
{
    DeviceCapabilities Describe(DeviceState state);
}
