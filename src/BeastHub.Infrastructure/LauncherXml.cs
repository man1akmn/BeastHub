using System.Runtime.InteropServices;
using System.Xml.Linq;
using BeastHub.Core;
using static BeastHub.Core.MacroActionType;

namespace BeastHub.Infrastructure;

public sealed partial class LauncherImport
{
    static IEnumerable<XElement> All(XElement? node,string tag)=>node?.Descendants().Where(x=>x.Name.LocalName==tag)??[];
    static XElement? Child(XElement? node,string tag)=>node?.Elements().FirstOrDefault(x=>x.Name.LocalName==tag);
    static string Value(XElement? node,string key)=>Child(node,key)?.Value.Trim()??"";
    static string Attr(XElement node,string key)=>node.Attribute(key)?.Value??"";
    static int Int(string text)=>Num(text)??throw new FormatException();

    void Xml(XElement root)
    {
        if(root.Name.LocalName=="cereal" && All(root,"profile").FirstOrDefault() is {} cue)
        {
            Source="Corsair iCUE";
            Corsair(root,cue);
        }
        else if(root.Name.LocalName=="Macro" && Child(root,"MacroEvents") is {} events)
        {
            Source="Razer Synapse";
            Sequence(Value(root,"Name"),()=>Razer(events));
        }
        else if(root.Name.LocalName is "profiles" or "profile" or "obprofiles")
        {
            Source="Logitech Gaming Software";
            foreach(var p in root.DescendantsAndSelf().Where(e=>e.Name.LocalName=="profile"))
            {
                int firstProfile=Profiles.Count;
                var mappings=new List<UniversalButton>();
                foreach(var dev in All(p,"device").Where(x=>Child(x,"dpitable")!=null))
                {
                    var table=Child(dev,"dpitable")!;
                    var levels=All(table,"dpi").ToArray();
                    var active=Num(Attr(table,"currentindex"))??Num(Attr(table,"defaultindex"))??-1;
                    var enabled=levels.Where(x=>Attr(x,"enabled")!="0").ToArray();
                    int[] xs=enabled.Select(x=>Num(Attr(x,"x"))??0).ToArray();
                    int[] ys=enabled.Select(x=>Num(Attr(x,"y"))??Num(Attr(x,"x"))??0).ToArray();
                    Profile(Attr(p,"name"),xs,Array.IndexOf(enabled,levels.ElementAtOrDefault(active)),Num(Attr(dev,"reportrate")),
                        xs.SequenceEqual(ys)?null:ys,snap:Attr(dev,"anglesnapping") switch {"0"=>false,"1"=>true,_=>null},model:Attr(dev,"model"));
                }
                foreach(var m in All(p,"macro").Concat(All(p,"button").Where(b=>Child(b,"keystroke")!=null || Child(b,"multikey")!=null)))
                {
                    var action=m.Elements().FirstOrDefault(x=>x.Name.LocalName is "keystroke" or "multikey");
                    if(action==null){SkippedMacros++;continue;}
                    int before=Macros.Count;
                    Sequence(Attr(m,"name"),()=>LgsKeys(action));
                    if(before!=Macros.Count && m.Name.LocalName=="button" && Num(Attr(m,"number")) is int number)
                        mappings.Add(new("LGS "+number,MacroId:Macros[^1].Id));
                }
                if(Profiles.Count==firstProfile+1 && mappings.Count>0)
                    Profiles[^1]=Profiles[^1] with {Buttons=mappings.DistinctBy(b=>b.Position).Take(64).ToArray()};
            }
        }
        else if(root.Name.LocalName=="Root" && All(root,"DefaultMacro").FirstOrDefault() is {} amc)
        {
            Source="A4Tech Oscar";
            if(Value(Child(amc,"KeyUp"),"Syntax").Length!=0)SkippedMacros++;
            else Sequence(Value(amc,"Name"),()=>Oscar(Value(Child(amc,"KeyDown"),"Syntax")));
        }
        else throw new InvalidDataException();
    }

    static int NamedKey(string key)
    {
        var name=key.ToUpperInvariant();
        if(name.Length==1 && char.IsAsciiLetterOrDigit(name[0]))return name[0];
        if(name.StartsWith('F') && Num(name[1..]) is int n && n is >=1 and <=12)return 111+n;
        return name switch
        {
            "TAB"=>9,"ESC" or "ESCAPE"=>27,"SPACE"=>32,"RETURN" or "ENTER"=>13,"BACKSPACE"=>8,
            "LEFT"=>37,"UP"=>38,"RIGHT"=>39,"DOWN"=>40,"DELETE"=>46,"HOME"=>36,"END"=>35,
            "LCTRL" or "CTRL" or "LCONTROL"=>162,"RCTRL" or "RCONTROL"=>163,"LSHIFT" or "SHIFT"=>160,
            "RSHIFT"=>161,"LALT" or "ALT"=>164,"RALT"=>165,_=>throw new FormatException()
        };
    }

    static IEnumerable<MacroAction> LgsKeys(XElement action)
    {
        var up=new Stack<int>();
        var steps=action.Elements();
        if(action.Name.LocalName=="keystroke")
            steps=steps.OrderBy(x=>x.Name.LocalName=="modifier"?0:1);
        foreach(var step in steps)
        {
            if(step.Name.LocalName=="delay"){yield return new(Delay,Int(Attr(step,"milliseconds")));continue;}
            if(step.Name.LocalName is not ("key" or "modifier"))throw new FormatException();
            int key=NamedKey(Attr(step,"value"));
            var dir=Attr(step,"direction");
            if(dir=="" && action.Name.LocalName=="keystroke")up.Push(key);
            else if(dir is not ("down" or "up"))throw new FormatException();
            yield return new(dir=="up"?KeyUp:KeyDown,key);
        }
        foreach(int key in up)yield return new(KeyUp,key);
    }

    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code,uint mode);
    static IEnumerable<MacroAction> Razer(XElement events)
    {
        foreach(var e in events.Elements())
        {
            if(Child(e,"Delay") is {} pause) yield return new(Delay,Int(pause.Value));
            if(Child(e,"KeyEvent") is {} key)
            {
                int scan=Int(Value(key,"Makecode"));
                if(scan is <1 or >255)throw new FormatException();
                var vk=(int)MapVirtualKeyW((uint)(scan|(Value(key,"IsExtended") is "true" or "1"?0xe000:0)),3);
                yield return new(Value(key,"State") switch {"0" or ""=>KeyDown,"1"=>KeyUp,_=>throw new FormatException()},vk);
            }
            else if(Child(e,"MouseEvent") is {} mouse)
            {
                int button=Int(Value(mouse,"MouseButton"));
                if(button==0)
                {
                    var points=All(mouse,"MouseMovement").ToArray();
                    if(points.Length==0)throw new FormatException();
                    foreach(var point in points)yield return new(MouseMove,0,Int(Value(point,"X")),Int(Value(point,"Y")));
                }
                else yield return new(Value(mouse,"State") switch {"0" or ""=>MouseDown,"1"=>MouseUp,_=>throw new FormatException()},button-1);
            }
            else if(Child(e,"Delay")==null || Value(e,"Type")!="0")throw new FormatException();
        }
    }

    static IEnumerable<MacroAction> Oscar(string text)
    {
        foreach(var line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var fields=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(fields.Length>3)throw new FormatException();
            yield return fields switch
            {
                ["KeyDown",var k,"1"]=>new(KeyDown,Hid(Int(k))),
                ["KeyUp",var k,"1"]=>new(KeyUp,Hid(Int(k))),
                ["Delay",var d,"ms"]=>new(Delay,Int(d)),
                ["MoveR",var x,var y]=>new(MouseMove,0,Int(x),Int(y)),
                ["LeftDown","1"]=>new(MouseDown,0),["LeftUp","1"]=>new(MouseUp,0),
                ["RightDown","1"]=>new(MouseDown,1),["RightUp","1"]=>new(MouseUp,1),
                ["MiddleDown","1"]=>new(MouseDown,2),["MiddleUp","1"]=>new(MouseUp,2),
                _=>throw new FormatException()
            };
        }
    }

    void Corsair(XElement root,XElement profile)
    {
        var mouse=Child(profile,"properties")?.Elements().FirstOrDefault(x=>Value(x,"key")=="Mouse");
        var lights=All(mouse,"lighting").Where(x=>Value(x,"polymorphic_name")=="StaticLighting")
            .SelectMany(x=>All(x,"color")).Select(x=>Color(x.Value)).OfType<int>().Distinct().ToArray();
        int? rgb=lights.Length==1?lights[0]:null;
        if(lights.Length>1)Warn(T("Несколько зон RGB пропущены.","Multiple RGB zones skipped."));
        foreach(var mode in root.Descendants().Where(x=>x.Name.LocalName is "dpiMode" or "dpiModeAdditional"))
        {
            var slots=Child(mode,"settings")?.Elements().Where(x=>Value(x,"key") is ['D','p','i',>='1' and <='6'])
                .OrderBy(x=>Value(x,"key")).Select(x=>(Key:Value(x,"key"),Data:All(x,"data").FirstOrDefault()))
                .Where(x=>Value(x.Data,"enabled")!="false").ToArray();
            if(slots==null || slots.Length==0)continue;
            int[] xs=slots.Select(x=>Num(Value(x.Data,"dpiX"))??0).ToArray();
            int[] ys=slots.Select(x=>Num(Value(x.Data,"dpiY"))??Num(Value(x.Data,"dpiX"))??0).ToArray();
            Profile(Value(profile,"name"),xs,Array.FindIndex(slots,x=>x.Key==Value(mode,"defaultIndex")),null,
                xs.SequenceEqual(ys)?null:ys,slots.Select(x=>Color(Value(x.Data,"color"))).ToArray(),rgb);
        }
        if(Profiles.Count==0 && rgb!=null)Profile(Value(profile,"name"),[],0,null,rgb:rgb);
        foreach(var events in All(profile,"events"))
        {
            var meta=Child(events.Parent,"base");
            var repeat=Child(meta,"repeatOptions");
            var count=Num(Value(repeat,"repeatCount"))??1;
            var mode=Value(repeat,"repeatMode")=="RepeatConstantly"?
                Value(Child(meta,"executionHints"),"execHint")=="Toggle"?MacroPlaybackMode.Toggle:MacroPlaybackMode.RepeatWhileHolding:
                count>1?MacroPlaybackMode.FixedRepeat:MacroPlaybackMode.NoRepeat;
            Sequence(Value(meta,"name"),()=>CueEvents(events),mode,Math.Max(1,count),Num(Value(repeat,"delay"))??0);
        }
    }

    static IEnumerable<MacroAction> CueEvents(XElement events)
    {
        foreach(var e in events.Elements())
        {
            var data=Child(Child(e,"ptr_wrapper"),"data");
            if(Child(data,"delay") is {} pause && Value(data,"useRandom")!="true")yield return new(Delay,Int(pause.Value));
            else if(Child(data,"keys") is {} keys)
            {
                var type=Value(data,"sub") switch {"KeyPress"=>KeyDown,"KeyRelease"=>KeyUp,_=>throw new FormatException()};
                foreach(var k in keys.Elements()) yield return new(type,NamedKey(k.Value));
            }
            else throw new FormatException();
        }
    }
}
