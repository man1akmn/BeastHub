using BeastHub.Core;
using System.Xml;
using System.Xml.Linq;
using System.Globalization;

namespace BeastHub.Infrastructure;

public sealed record ImportedProfile(GameProfile Profile,Features Fields);
public sealed partial class LauncherImport
{
    public string Source {get;private set;}="";
    public List<ImportedProfile> Profiles {get;}=[];
    public List<Macro> Macros {get;}=[];
    public List<string> Notes {get;}=[];
    public int SkippedMacros {get;private set;}
    public int SkippedProfiles {get;private set;}
    readonly MouseSettings baseline;
    readonly bool ru;
    string T(string russian,string english)=>ru?russian:english;
    LauncherImport(MouseSettings baseline,bool ru){this.baseline=baseline.Copy();this.ru=ru;}

    public static string GhubPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LGHUB","settings.db");
    public static string SteelPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"SteelSeries","GG","apps","engine","db","database.db");

    public static LauncherImport Read(string path,MouseSettings baseline,bool ru=true)
    {
        var result=new LauncherImport(baseline,ru);
        var file=new FileInfo(path);
        if(!file.Exists || file.Length==0) throw new InvalidDataException();
        if(file.Extension.Equals(".db",StringComparison.OrdinalIgnoreCase))
        {
            using var db=new LauncherDatabase(path);
            if(db.HasGhub) result.Json(db.Ghub());
            else result.Steel(db.Steel());
        }
        else
        {
            if(file.Length>32*1024*1024)throw new InvalidDataException();
            if(file.Extension.Equals(".json",StringComparison.OrdinalIgnoreCase))result.Json(File.ReadAllText(path));
            else
            {
                using var input=File.OpenRead(path);
                var options=new XmlReaderSettings{
                    DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16*1024*1024};
                // Bound the tree before allocating a node for every tag.
                using(var scan=XmlReader.Create(input,options))
                {
                    int elements=0;
                    while(scan.Read())
                        if(scan.Depth>96 || scan.NodeType==XmlNodeType.Element && ++elements>250000)
                            throw new InvalidDataException();
                }
                input.Position=0;
                using var reader=XmlReader.Create(input,options);
                var xml=XDocument.Load(reader);
                result.Xml(xml.Root??throw new InvalidDataException());
            }
        }
        return result;
    }

    public static LauncherImport FromDevice(DeviceState state,bool ru,MouseSettings? baseline=null)
    {
        if(state.Status!=DeviceStatus.Ready || state.Settings==null || !state.Readable.HasFlag(Features.Dpi))
            throw new InvalidDataException();
        var result=new LauncherImport(baseline??MouseSettings.Default,ru){Source="WLMOUSE Beast X Max"};
        var settings=SettingsMerge.Combine(result.baseline,state.Settings,state.Readable).Copy();
        ProfileValidator.Validate(settings);
        result.Profiles.Add(new(new(Guid.NewGuid(),"Beast X Max",settings),state.Readable));
        return result;
    }

    static string Name(string? name,string fallback)
    {
        var clean=new string((name??"").Where(c=>!char.IsControl(c) && char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(64).ToArray()).Trim();
        if(clean.Length>0 && char.IsHighSurrogate(clean[^1]))clean=clean[..^1].Trim();
        return clean.Length==0?fallback:clean;
    }
    void Warn(string note){if(Notes.Count<32 && !Notes.Contains(note))Notes.Add(note);}
    void Profile(string? name,int[] xs,int index,int? hz,int[]? ys=null,int?[]? colors=null,int? rgb=null,bool? snap=null)
    {
        if(Profiles.Count>=256)throw new InvalidDataException();
        var s=baseline.Copy();
        Features fields=Features.None;
        int Normal(int n)
        {
            int value=(int)Math.Clamp(Math.Round(n/50d,MidpointRounding.AwayFromZero)*50,50,30000);
            if(value!=n)Warn($"{n} → {value} DPI");
            return value;
        }
        if(xs.Length>0)
        {
            if(xs.Length>6 || xs.Any(x=>x<=0) || ys!=null && (ys.Length!=xs.Length || ys.Any(y=>y<=0)))
            {SkippedProfiles++;return;}
            if(index<0 || index>=xs.Length){index=0;Warn(T("Выбран первый доступный уровень DPI.","Using the first available DPI level."));}
            s=s with {Stages=xs.Select(Normal).ToArray(),ActiveStage=index,YStages=ys?.Select(Normal).ToArray()};
            fields|=Features.Dpi;
        }
        if(hz is 125 or 250 or 500 or 1000 or 2000 or 4000 or 8000)
        {s=s with {PollingRate=hz.Value};fields|=Features.Polling;}
        else if(hz.HasValue)Warn(T("Пропущена частота ","Unsupported rate ")+hz+" Hz");
        if(snap!=null){s=s with {AngleSnap=snap.Value};fields|=Features.AngleSnap;}
        if(colors?.Any(x=>x!=null)==true)
        {
            int[] palette=s.DpiColors??[0xff0000,0x0000ff,0x00ff00,0xffff00,0x00ffff,0xff00ff];
            for(int i=0;i<Math.Min(6,colors.Length);i++) if(colors[i] is int c)palette[i]=c;
            if(colors.Count(c=>c!=null)<6)Warn(T("Недостающие цвета DPI взяты из профиля или стандартной палитры.","Missing DPI colors use the profile or standard palette."));
            s=s with {DpiColors=palette}; fields|=Features.DpiColors;
        }
        if(fields==Features.None && rgb==null){SkippedProfiles++;return;}
        var profile=new GameProfile(Guid.NewGuid(),Name(name,Source),s,Rgb:rgb);
        ProfileValidator.Validate(profile);
        Profiles.Add(new(profile,fields));
    }

    void Sequence(string? name,Func<IEnumerable<MacroAction>> read,MacroPlaybackMode mode=MacroPlaybackMode.NoRepeat,int repeat=1,int gap=0)
    {
        if(Macros.Count>=256)throw new InvalidDataException();
        try
        {
            var actions=read().Take(MacroValidator.MaxActions+1).ToArray();
            if(actions.Length==0 || actions.All(a=>a.Type==MacroActionType.Delay))throw new FormatException();
            var now=DateTimeOffset.UtcNow;
            var macro=new Macro(Guid.NewGuid(),Name(name,Source),now,now,actions,mode,repeat,gap,actions.Any(x=>x.Type==MacroActionType.MouseMove));
            MacroValidator.Validate(macro);
            Macros.Add(macro);
        }
        catch(Exception ex) when(ex is ArgumentException or FormatException or InvalidOperationException or OverflowException or KeyNotFoundException){SkippedMacros++;}
    }

    public (AppState State,MacroLibrary Library) Merge(AppState state,MacroLibrary library)
    {
        var ps=new ProfileService();
        foreach(var item in Profiles)
            state=ps.Import(state,item.Profile with {Executable=null}) with {ActiveId=state.ActiveId};
        var names=new HashSet<string>(library.Macros.Select(m=>m.Name),StringComparer.OrdinalIgnoreCase);
        var list=library.Macros.ToList();
        foreach(var m in Macros)
        {
            string name=m.Name;
            for(int i=2;!names.Add(name);i++)
            {
                var suffix=$" ({i})";
                name=Name(m.Name[..Math.Min(m.Name.Length,64-suffix.Length)],Source)+suffix;
            }
            list.Add(m with {Id=Guid.NewGuid(),Name=name});
        }
        var merged=library with {Macros=list.ToArray()};
        MacroValidator.Validate(merged);
        ProfileValidator.Validate(state);
        return (state,merged);
    }
}
