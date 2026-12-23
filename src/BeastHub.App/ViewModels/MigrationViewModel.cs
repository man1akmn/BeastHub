namespace BeastHub.App;

internal sealed class MigrationViewModel(HubViewModel hub,MacrosViewModel macros,IDeviceCapabilitiesProvider provider)
{
    readonly MigrationService service=new(new CompatibilityEngine());
    public readonly ImporterRegistry Registry=new();
    public int Step {get;set;}=1;
    public ImportSource? Source {get;private set;}
    public DeviceCapabilities? Target {get;private set;}
    public MigrationOptions Options {get;private set;}=new();
    public HashSet<Guid> Selected {get;}=[];
    public HashSet<Category> Expanded {get;}=[Category.Dpi,Category.Performance];
    public MigrationResult? Result {get;private set;}
    public List<string> Applied {get;}=[];
    public bool Busy {get;set;}
    public bool Current=>Target?.Matches(hub.Device)==true ||
        Target?.Snapshot.Settings==null && hub.Device.Settings==null;
    public bool CanContinue=>Selected.Count!=0 || Options.MacroConsent.Count!=0 || Source?.Data.Profiles.Length==0;
    public void Open(ImportSource? source)
    {
        Source=source;
        Options=new();
        Selected.Clear();
        Applied.Clear();
        Target=null;
        Result=null;
        Step=source==null?1:2;
        if(source!=null)foreach(var p in source.Data.Profiles)Selected.Add(p.Id);
    }
    public void Capture()=>Target=provider.Describe(hub.Device);
    public MigrationResult Analyze()
    {
        var data=Source!.Data;
        return service.Prepare(data with {Profiles=data.Profiles.Where(p=>Selected.Contains(p.Id)).ToArray()},
            Target!,Options,hub.State,macros.Library,hub.State.Language=="ru");
    }
    public async Task<bool> Save()
    {
        if(!Current || Step!=6 || Busy)return false;
        Busy=true;
        try
        {
            var result=Analyze();
            if(!await macros.ImportBatch(result))return false;
            Result=result;
            Step=7;
            return true;
        }
        finally{Busy=false;}
    }
    public object Report(MigrationResult result)=>new
    {
        Version=1,Source=Source!.Name,Target=Target!.Snapshot.Status==DeviceStatus.Ready?Target.Model:null,
        Target.Snapshot.Firmware,Target.Snapshot.ReceiverFirmware,Target.Snapshot.HardwareProfile,Target.Snapshot.Connection,
        Target.Snapshot.Status,Target.Available,Target.Snapshot.Rates,
        Saved=Result!=null,result.Included,Skipped=result.Skipped+Source.SkippedMacros+Source.SkippedProfiles,
        Warnings=Source.Warnings.Concat(result.Warnings),Profiles=result.Reports.Select(r=>new
        {r.Source.Name,r.Source.Origin,SavedAs=r.Profile?.Name,r.Entries}),result.Macros,Applied
    };
}
