using BeastHub.Core;
using System.Xml;
using System.Xml.Linq;
using System.Globalization;

namespace BeastHub.Infrastructure;


public sealed partial class LauncherImport
{
    public string Source {get;private set;}="";
    public List<UniversalMouseProfile> Profiles {get;}=[];
    public List<Macro> Macros {get;}=[];
    public List<string> Notes {get;}=[];
    public int SkippedMacros {get;private set;}
    public int SkippedProfiles {get;private set;}
    readonly string format;
    readonly bool ru;
    string T(string russian,string english)=>ru?russian:english;
    LauncherImport(string format,bool ru){this.format=format;this.ru=ru;}

    public static string GhubPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LGHUB","settings.db");
    public static string SteelPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"SteelSeries","GG","apps","engine","db","database.db");

    public static LauncherImport Read(string path,bool ru=true)
    {
        var result=new LauncherImport(Path.GetExtension(path).ToLowerInvariant(),ru);
        var file=new FileInfo(path);
        if(!file.Exists || file.Length==0) throw new InvalidDataException();
        if(file.Extension.Equals(".msmacro",StringComparison.OrdinalIgnoreCase))
        {
            if(file.Length>65536)throw new InvalidDataException();
            result.Source="Redragon";
            result.Sequence(Path.GetFileNameWithoutExtension(path),()=>Redragon(File.ReadAllLines(path)));
        }
        else if(file.Extension.Equals(".db",StringComparison.OrdinalIgnoreCase))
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

    static string Name(string? name,string fallback)
    {
        var clean=new string((name??"").Where(c=>!char.IsControl(c) && char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(64).ToArray()).Trim();
        if(clean.Length>0 && char.IsHighSurrogate(clean[^1]))clean=clean[..^1].Trim();
        return clean.Length==0?fallback:clean;
    }
    void Warn(string note){if(Notes.Count<32 && !Notes.Contains(note))Notes.Add(note);}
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

    void Profile(string? name,int[] xs,int index,int? hz,int[]? ys=null,int?[]? colors=null,int? rgb=null,
        bool? snap=null,string? model=null,int? shift=null)
    {
        if(Profiles.Count>=256)throw new InvalidDataException();
        if(xs.Length>64 || xs.Any(n=>n<=0) || ys?.Any(n=>n<=0)==true)
        {
            xs=[];ys=null;colors=null;
            Warn(T("Пропущена повреждённая таблица DPI.","Invalid DPI table skipped."));
        }
        if(xs.Length==0 && hz==null && snap==null && rgb==null){SkippedProfiles++;return;}
        Profiles.Add(new(Guid.NewGuid(),Name(name,Source),new(Source,format,string.IsNullOrWhiteSpace(model)?null:Name(model,Source)))
        {
            Levels=xs.Length>0?xs:null,YLevels=ys,ActiveStage=index>=0 && index<xs.Length?index:null,
            ShiftDpi=shift,Polling=hz,AngleSnap=snap,Colors=colors?.Any(c=>c!=null)==true?colors:null,
            Lighting=rgb!=null?new(rgb):null
        });
    }

    public UniversalBundle Bundle=>new(1,Profiles.ToArray(),Macros.ToArray());
}
