using BeastHub.Core;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeastHub.Infrastructure;

public sealed record ImportSource(string Name,UniversalBundle Data,string[] Warnings,int SkippedProfiles=0,int SkippedMacros=0);
public interface ISettingsImporter
{
    string[] Extensions {get;}
    ImportSource Read(string path,bool ru);
}

public sealed class ImporterRegistry
{
    readonly Dictionary<string,ISettingsImporter> formats=new(StringComparer.OrdinalIgnoreCase);
    public ImporterRegistry()
    {
        Register(new PortableFormat());
        Register(new VendorFiles());
    }
    public void Register(ISettingsImporter importer)
    {
        foreach(var ext in importer.Extensions)formats.Add(ext,importer);
    }
    public string Filter=>string.Join('|',formats.Keys);
    public ImportSource Read(string path,bool ru)
    {
        var file=new FileInfo(path);
        if(!formats.TryGetValue(file.Extension,out var reader) || !file.Exists || file.Length==0 ||
            file.Length>(file.Extension.Equals(".db",StringComparison.OrdinalIgnoreCase)?512L:32L)*1024*1024)
            throw new InvalidDataException();
        var data=reader.Read(path,ru);
        PortableFormat.Validate(data.Data);
        return data;
    }
    public string[] Folder(string path)=>Directory.EnumerateFiles(path,"*",new EnumerationOptions
    {
        RecurseSubdirectories=true,MaxRecursionDepth=3,IgnoreInaccessible=true,
        AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System
    }).Where(p=>formats.ContainsKey(Path.GetExtension(p))).Take(101).ToArray();
}

public sealed class VendorFiles : ISettingsImporter
{
    public string[] Extensions=>[".db",".json",".xml",".dat",".cueprofile",".amc",".msmacro"];
    public ImportSource Read(string path,bool ru)
    {
        if(Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase))
        {
            using var stream=File.OpenRead(path);
            using var json=JsonDocument.Parse(stream,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=48});
            var root=json.RootElement;
            if(root.TryGetProperty("schemaVersion",out var version) && version.GetInt32()==1)
            {
                if(root.TryGetProperty("profile",out _))
                {
                    var p=new JsonSettingsStorage().Import(path);
                    return new("Beast Hub JSON",new(1,[UniversalMouseProfile.Capture(p)],[]),[]);
                }
                if(root.TryGetProperty("macro",out _))
                    return new("Beast Hub JSON",new(1,[],[new MacroStorageService().Import(path)]),[]);
            }
            if(root.TryGetProperty("SchemaVersion",out var schema) && schema.GetInt32()==1 &&
                root.TryGetProperty("Snapshot",out var snap) && snap.TryGetProperty("State",out var state))
            {
                var device=state.Deserialize<DeviceState>(new JsonSerializerOptions
                {
                    RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
                    UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
                    Converters={new JsonStringEnumConverter()}
                })??throw new InvalidDataException();
                return FromDevice(device,"HID backup v1");
            }
        }
        var batch=LauncherImport.Read(path,ru);
        return new(batch.Source,batch.Bundle,batch.Notes.ToArray(),batch.SkippedProfiles,batch.SkippedMacros);
    }
    public static ImportSource FromDevice(DeviceState state,string format="HID")
    {
        if(state.Status!=DeviceStatus.Ready || state.Settings==null || state.Readable==0 || (state.Readable & ~Features.All)!=0)
            throw new InvalidDataException();
        ProfileValidator.Validate(state.Settings);
        var capture=UniversalMouseProfile.Capture(new(Guid.NewGuid(),"Beast X Max",state.Settings,
            Origin:new("WLMOUSE",format,"Beast X Max",state.Firmware)),state.Readable);
        return new("WLMOUSE · "+format,new(1,[capture],[]),[]);
    }
}

public sealed class PortableFormat : ISettingsImporter
{
    public string[] Extensions=>[".bhprofile"];
    static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,MaxDepth=16,
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull,
        AllowDuplicateProperties=false,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new MacroStorageService.SingleName<MacroActionType>(),new MacroStorageService.SingleName<MacroPlaybackMode>()}
    };
    public static void Validate(UniversalBundle data)
    {
        static void Check(string? s,int max=64)
        {
            if(s!=null && (s.Length>max || string.IsNullOrWhiteSpace(s) || s.Any(char.IsControl)))throw new InvalidDataException();
        }
        if(data.Version!=1 || data.Profiles is not {Length:<=256} || data.Macros is not {Length:<=256})
            throw new InvalidDataException();
        var ids=new HashSet<Guid>();
        var macros=new HashSet<Guid>();
        foreach(var m in data.Macros)
        {
            MacroValidator.Validate(m);
            if(!macros.Add(m.Id))throw new InvalidDataException();
        }
        foreach(var p in data.Profiles)
        {
            if(p==null || p.Id==Guid.Empty || !ids.Add(p.Id) || p.Origin==null || p.Name==null || p.Name!=p.Name.Trim() ||
                p.Levels is {Length:0 or >64} || p.Levels?.Any(x=>x is <=0 or >1000000)==true ||
                p.YLevels!=null && (p.YLevels.Length!=p.Levels?.Length || p.YLevels.Any(y=>y is <=0 or >1000000)) ||
                p.ActiveStage is int active && (p.Levels==null || active<0 || active>=p.Levels.Length) ||
                p.Colors is {Length:>64} || p.Colors?.Any(c=>c is <0 or >0xffffff)==true ||
                p.ShiftDpi is <=0 or >1000000 || p.Polling is <=0 or >100000 || p.LiftOff is <0 or >1000 ||
                p.Debounce is <0 or >60000 || p.Sleep is <0 or >100000 ||
                p.Buttons is {Length:>64} || p.Lighting?.Color is <0 or >0xffffff ||
                p.Lighting?.Brightness is <0 or >100 || p.Lighting?.Speed is <0 or >100 ||
                p.Lighting?.Zones is {Length:>64})throw new InvalidDataException();
            Check(p.Name);Check(p.Origin.Application);Check(p.Origin.Model);Check(p.Origin.Format);Check(p.Origin.Version);
            Check(p.PowerMode);Check(p.SensorMode);Check(p.DpiSwitch);Check(p.Lighting?.Mode);
            if(p.Executable!=null)ProfileValidator.Validate(new GameProfile(p.Id,p.Name,MouseSettings.Default,p.Executable));
            var buttons=new HashSet<string>();
            foreach(var b in p.Buttons??[])
            {
                if(b==null || !buttons.Add(b.Position) || b.MacroId is Guid id && !macros.Contains(id)
                    || b.Action==null && b.MacroId==null)throw new InvalidDataException();
                Check(b.Position);Check(b.Action);
            }
            foreach(var z in p.Lighting?.Zones??[])
            {
                if(z==null || z.Color is <0 or >0xffffff)throw new InvalidDataException();
                Check(z.Name);Check(z.Effect);
            }
        }
    }

    public ImportSource Read(string path,bool ru)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>32*1024*1024)throw new InvalidDataException();
        var data=JsonSerializer.Deserialize<UniversalBundle>(stream,Options)??throw new InvalidDataException();
        Validate(data);
        return new("Beast Hub · v1",data,[]);
    }
    public static void SaveReport(string path,object report)
    {
        var name=Path.GetFileName(path);
        if(!name.EndsWith(".json",StringComparison.OrdinalIgnoreCase) ||
            new[]{"macros.json","settings.json","demo.json","demo-macros.json"}.Contains(name,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException();
        LocalFiles.Write(path,JsonSerializer.SerializeToUtf8Bytes(report,new JsonSerializerOptions
            {WriteIndented=true,Converters={new JsonStringEnumConverter()}}));
    }
    public static void Save(string path,UniversalBundle data)
    {
        Validate(data);
        if(!path.EndsWith(".bhprofile",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        var bytes=JsonSerializer.SerializeToUtf8Bytes(data,Options);
        if(bytes.Length>32*1024*1024)throw new InvalidDataException();
        LocalFiles.Write(path,bytes);
    }
}
