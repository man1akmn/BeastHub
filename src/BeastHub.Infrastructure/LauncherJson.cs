using System.Text.Json;
using System.Globalization;
using BeastHub.Core;
using static BeastHub.Core.MacroActionType;

namespace BeastHub.Infrastructure;

public sealed partial class LauncherImport
{
    static JsonElement Get(JsonElement obj,string key)=>obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(key,out var v)?v:default;
    static IEnumerable<JsonElement> Items(JsonElement arr)=>arr.ValueKind==JsonValueKind.Array?arr.EnumerateArray():[];
    static string Str(JsonElement obj,string key)=>Get(obj,key).ToString();
    static int? Num(string? value)=>int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:null;
    static int? Number(JsonElement obj,string key)=>Num(Str(obj,key));
    static int? Color(string? hex)
    {
        var value=hex?.TrimStart('#');
        return value is {Length:6 or 8} && int.TryParse(value[^6..],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var color)?color:null;
    }
    static int? Rgb(JsonElement item)
    {
        if(item.ValueKind==JsonValueKind.String)return Color(item.GetString());
        int? r=Number(item,"r")??Number(item,"red"),g=Number(item,"g")??Number(item,"green"),b=Number(item,"b")??Number(item,"blue");
        return r is >=0 and <=255 && g is >=0 and <=255 && b is >=0 and <=255 ? r<<16|g<<8|b:null;
    }
    static int? FixedLight(JsonElement card)
    {
        var light=Get(card,"lighting");
        foreach(var key in new[]{"fixed","fixedColor","static","fixedEffect"})
        {
            var data=Get(light,key);
            if((Rgb(Get(data,"color"))??Rgb(data)) is int color)return color;
        }
        return Str(light,"type") is "FIXED" or "STATIC"?Rgb(Get(light,"color")):null;
    }

    void Json(string data)
    {
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions {MaxDepth=48,AllowDuplicateProperties=false});
        var root=doc.RootElement;
        if(Get(root,"cards").ValueKind==JsonValueKind.Object)
        {
            Source="Logitech G HUB";
            var cards=Items(Get(Get(root,"cards"),"cards")).Where(c=>Str(c,"id").Length>0)
                .ToDictionary(c=>Str(c,"id"));
            var used=new HashSet<string>();
            string? version=Str(root,"last_run_version");
            if(version.Length is 0 or >40 || !version.All(c=>char.IsAsciiDigit(c)||c=='.'))version=null;
            var sequences=new Dictionary<string,Guid>();
            foreach(var (id,card) in cards)
            {
                var macro=Get(card,"macro");
                if(Get(card,"readOnly").ValueKind==JsonValueKind.True || macro.ValueKind!=JsonValueKind.Object)continue;
                if(Str(macro,"type")=="ACTION"){SkippedMacros++;continue;}
                int before=Macros.Count;
                Sequence(Str(card,"name"),()=>GhubSequence(macro));
                if(Macros.Count!=before)sequences.Add(id,Macros[^1].Id);
            }
            foreach(var p in Items(Get(Get(root,"profiles"),"profiles")))
            {
                var links=Items(Get(p,"assignments")).Where(a=>cards.ContainsKey(Str(a,"cardId"))).ToArray();
                var linked=links.Where(a=>Str(a,"slotId").EndsWith("_mouse_settings",StringComparison.OrdinalIgnoreCase)).ToArray();
                foreach(var link in linked)
                {
                    var model=Str(link,"slotId")[..^"_mouse_settings".Length];
                    var card=cards[Str(link,"cardId")];
                    var light=links.Where(a=>Str(a,"slotId").StartsWith(model+"_lighting",StringComparison.OrdinalIgnoreCase))
                        .Select(a=>FixedLight(cards[Str(a,"cardId")])).FirstOrDefault(c=>c!=null);
                    int before=Profiles.Count;
                    GhubProfile(Str(p,"name")+" · "+model,Get(card,"mouseSettings"),light,model);
                    if(before!=Profiles.Count)
                    {
                        var mappings=links.Where(a=>sequences.ContainsKey(Str(a,"cardId")) &&
                            Str(a,"slotId").StartsWith(model+"_g",StringComparison.OrdinalIgnoreCase) &&
                            Str(a,"slotId").EndsWith("_m1",StringComparison.OrdinalIgnoreCase))
                            .Select(a=>new UniversalButton(Name(Str(a,"slotId"),"G"),MacroId:sequences[Str(a,"cardId")]))
                            .DistinctBy(b=>b.Position).Take(64).ToArray();
                        var profile=Profiles[^1];
                        Profiles[^1]=profile with {Origin=profile.Origin with {Version=version},Buttons=mappings.Length==0?null:mappings};
                    }
                    used.Add(Str(card,"id"));
                }
            }
            foreach(var (id,card) in cards)
            {
                if(!used.Contains(id) && Get(card,"mouseSettings").ValueKind==JsonValueKind.Object)
                    GhubProfile(Str(card,"name"),Get(card,"mouseSettings"),null);
            }
            if(Macros.Count>0)Warn(T("Макросы G HUB будут воспроизводиться один раз.","G HUB macros will play once."));
            Warn(T("G-Shift и команды программ пропускаются. Для кнопок G требуется ручное сопоставление.","G-Shift and app commands skipped. Map G buttons manually."));
        }
        else if(Get(root,"default") is {ValueKind:JsonValueKind.Object} defaults &&
            (Get(defaults,"sensitivity").ValueKind!=JsonValueKind.Undefined ||
             Get(defaults,"sensitivity1").ValueKind!=JsonValueKind.Undefined))
            Rival(root);
        else if(Get(root,"configurations").ValueKind==JsonValueKind.Array)
            Steel(Items(Get(root,"configurations")).Select(p=>new[]{Str(p,"name"),Str(p,"settings")}));
        else throw new InvalidDataException();
    }

    void GhubProfile(string name,JsonElement mouse,int? light,string? model=null)
    {
        var table=Get(mouse,"dpiTable");
        var levels=Items(Get(table,"levels")).Select(x=>Num(x.ToString())??Number(x,"dpi")??0).ToArray();
        int active=Number(table,"activeDpi")??-1;
        Profile(name,levels,Array.IndexOf(levels,active),Number(Get(mouse,"reportRate"),"value")??Number(mouse,"reportRate"),rgb:light,model:model,shift:Number(table,"shiftDpi"));
    }

    static IEnumerable<MacroAction> GhubSequence(JsonElement macro)
    {
        if(Str(macro,"type")=="KEYSTROKE")
        {
            var stroke=Get(macro,"keystroke");
            var vk=Items(Get(stroke,"modifiers")).Select(x=>Hid(x.GetInt32())).Append(Hid(Get(stroke,"code").GetInt32())).ToArray();
            foreach(var k in vk)yield return new(KeyDown,k);
            foreach(var k in vk.Reverse())yield return new(KeyUp,k);
            yield break;
        }
        if(Str(macro,"type")!="SEQUENCE")throw new FormatException();
        var seq=Get(macro,"sequence");
        var components=Get(Get(seq,"simpleSequence"),"components");
        if(components.ValueKind!=JsonValueKind.Array)components=Get(seq,"components");
        foreach(var step in Items(components))
        {
            if(Get(step,"keyboard") is {ValueKind:JsonValueKind.Object} key)
                yield return new(Get(key,"isDown").ValueKind==JsonValueKind.True?KeyDown:KeyUp,Hid(Get(key,"hidUsage").GetInt32()));
            else if(Get(Get(step,"mouse"),"button") is {ValueKind:JsonValueKind.Object} button)
                yield return new(Get(button,"isDown").ValueKind==JsonValueKind.True?MouseDown:MouseUp,Get(button,"hidUsage").GetInt32()-1);
            else if(Get(step,"delay") is {ValueKind:JsonValueKind.Object} delay)
                yield return new(Delay,Get(seq,"useDefaultDelay").ValueKind==JsonValueKind.True?
                    Number(seq,"defaultDelay")??throw new FormatException():Get(delay,"durationMs").GetInt32());
            else throw new FormatException();
        }
    }

    void Rival(JsonElement root)
    {
        Source="Rivalcfg · SteelSeries";
        foreach(var entry in root.EnumerateObject())
        {
            var p=entry.Value;
            if(p.ValueKind!=JsonValueKind.Object)continue;
            var sensitivity=Get(p,"sensitivity");
            int[] levels=sensitivity.ValueKind switch
            {
                JsonValueKind.Array=>Items(sensitivity).Select(v=>Num(v.ToString())??0).ToArray(),
                JsonValueKind.String or JsonValueKind.Number=>sensitivity.ToString().Split(',').Select(v=>Num(v)??0).ToArray(),
                _=>Enumerable.Range(1,6).Select(i=>Number(p,"sensitivity"+i)).OfType<int>().ToArray()
            };
            var colors=p.EnumerateObject().Where(f=>f.Name=="color" || f.Name.EndsWith("_color",StringComparison.Ordinal))
                .Select(f=>Rgb(f.Value)).Distinct().ToArray();
            int? rgb=colors.Length==1 && Str(p,"light_effect") is "" or "steady"?colors[0]:null;
            if(colors.Length>0 && rgb==null)Warn(T("Пропущена сложная подсветка или неизвестный цвет.","Unsupported lighting or color skipped."));
            Profile(entry.Name,levels,-1,Number(p,"polling_rate"),rgb:rgb);
        }
    }

    void Steel(IEnumerable<string[]> records)
    {
        Source="SteelSeries GG";
        foreach(var record in records)
        {
            try
            {
                using var doc=JsonDocument.Parse(record[1],new JsonDocumentOptions{MaxDepth=32,AllowDuplicateProperties=false});
                var obj=doc.RootElement;
                var mouse=Get(obj,"mouse");
                if(mouse.ValueKind==JsonValueKind.Object)obj=mouse;
                var levels=Items(Get(obj,"cpiLevels")).Select(x=>Num(x.ToString())??Number(x,"value")??0).ToArray();
                if(levels.Length==0)levels=Enumerable.Range(1,6).Select(i=>Number(obj,"cpi"+i)).OfType<int>().ToArray();
                if(levels.Length==0 && Number(obj,"cpi") is int dpi)levels=[dpi];
                if(levels.Length==0){SkippedProfiles++;continue;}
                Profile(record[0],levels,Number(obj,"activeCpiIndex")??-1,Number(obj,"pollingRate")??Number(obj,"polling_rate"),
                    rgb:Rgb(Get(obj,"color")));
            }
            catch(JsonException){SkippedProfiles++;}
        }
        Warn(T("Экспериментально. Читаются только явные поля CPI, частоты и цвета.","Experimental. Only explicit CPI, polling and color fields are supported."));
    }

    // Only the documented two-event MSMACRO variant is understood.
    static IEnumerable<MacroAction> Redragon(string[] lines)
    {
        if(lines.FirstOrDefault()?.Trim()!="[Setting]")throw new FormatException();
        var fields=lines.Skip(1).Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>l.Split('=',2))
            .ToDictionary(a=>a[0],a=>a.Length==2?Num(a[1]):null);
        if(fields.Count!=11 || fields["LoopTime"]!=1 || fields["LoopType"]!=0 || fields["DelayType"]!=0 ||
            fields["Count"]!=2 || fields["Map_0"]!=132 || fields["Map_1"]!=4 || fields["DataH_0"]!=0 ||
            fields["DataH_1"]!=0 || fields["DataL_0"]!=fields["DataL_1"] || fields["DataL_0"] is not int code)
            throw new FormatException();
        yield return new(KeyDown,Hid(code));
        yield return new(Delay,fields["DefaultDelay"]??throw new FormatException());
        yield return new(KeyUp,Hid(code));
    }

    static int Hid(int code)=>code switch
    {
        >=4 and <=29=>code+61,>=30 and <=38=>code+19,39=>48,40=>13,41=>27,42=>8,43=>9,44=>32,
        45=>189,46=>187,47=>219,48=>221,49=>220,51=>186,52=>222,53=>192,54=>188,55=>190,56=>191,57=>20,
        >=58 and <=69=>code+54,73=>45,74=>36,75=>33,76=>46,77=>35,78=>34,79=>39,80=>37,81=>40,82=>38,
        >=104 and <=115=>code+20,224=>162,225=>160,226=>164,228=>163,229=>161,230=>165,_=>throw new FormatException()
    };
}
