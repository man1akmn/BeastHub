namespace BeastHub.Core;

public enum Compatibility { Compatible, Converted, RequiresMapping, SoftwareOnly, Unsupported, Unknown, Missing }
public enum Category { Dpi, Performance, Buttons, Lighting, Applications, Macros }
public enum DuplicateMode { Rename, Skip, Replace }
public sealed record MigrationEntry(Category Group,string Key,string Source,string Result,Compatibility Status,
    string Reason,bool Included,Features Field=Features.None);
public sealed record MigrationReport(UniversalMouseProfile Source,GameProfile? Profile,MigrationEntry[] Entries)
{
    public Features Mask=>Entries.Where(e=>e.Included).Aggregate(Features.None,(mask,e)=>mask|e.Field);
}
public sealed class MigrationOptions
{
    public HashSet<Category> Excluded {get;}=[];
    public HashSet<Guid> MacroConsent {get;}=[];
    public Dictionary<Guid,int> Rates {get;}=[];
    public Dictionary<Guid,int> SingleDpi {get;}=[];
    public Dictionary<(Guid,string),string> Positions {get;}=[];
    public DuplicateMode Duplicates {get;set;}
}

public static class ButtonMappingService
{
    public static int Index(DeviceCapabilities device,string position)=>
        Array.IndexOf(device.Positions,position) is >=0 and <5 && MouseSettings.StandardButtons.Contains(position)
            ?Array.IndexOf(MouseSettings.StandardButtons,position):-1;
}

public sealed class CompatibilityEngine
{
    public MigrationReport Analyze(UniversalMouseProfile p,DeviceCapabilities target,MigrationOptions options,bool ru=true)
    {
        string T(string r,string e)=>ru?r:e;
        var rows=new List<MigrationEntry>();
        var available=target.Available;
        var current=target.Snapshot.Settings;
        var result=current?.Copy();
        bool Has(Features f)=>available.HasFlag(f);
        string Show(object? v)=>v switch
        {
            null=>"—",true=>T("Вкл.","On"),false=>T("Выкл.","Off"),_=>v.ToString()!
        };
        bool Add(Category group,string key,object? from,object? old,object? to,Features field,
            Compatibility status=Compatibility.Compatible,string reason="",bool approved=false)
        {
            if(from==null){status=Compatibility.Missing;reason="";}
            else if(field!=Features.None && !Has(field))
            {
                status=current==null || available==Features.None?Compatibility.Unknown:Compatibility.Unsupported;
                reason=T("Запись недоступна на этом подключении или прошивке.","Writing is unavailable on this link or firmware.");
            }
            bool include=!options.Excluded.Contains(group) &&
                (status is Compatibility.Compatible or Compatibility.Converted || approved && status==Compatibility.RequiresMapping);
            if(options.Excluded.Contains(group) && from!=null)reason=T("Категория исключена","Category excluded");
            rows.Add(new(group,key,Show(from),Show(include?to:old),status,reason,include,field));
            return include;
        }
        string? Levels(int[]? x,int[]? y,int? active)=>x==null?null:string.Join(" / ",x.Select((n,i)=>
        {
            var v=y!=null && i<y.Length?$"{n}×{y[i]}":n.ToString();
            return active==i?"["+v+"]":v;
        }));
        var xs=p.Levels;
        var ys=p.YLevels;
        bool manual=options.SingleDpi.TryGetValue(p.Id,out int dpi) && xs!=null && target.SupportsDpi(dpi);
        if(manual){xs=[dpi];ys=null;}
        int? index=manual?0:p.ActiveStage??current?.ActiveStage;
        bool valid=xs is {Length:>0} && xs.Length<=target.StageCount && xs.All(target.SupportsDpi) &&
            (ys==null || ys.Length==xs.Length && ys.All(target.SupportsDpi)) && index>=0 && index<xs.Length;
        bool axes=(ys!=null || current?.YStages!=null) && !Has(Features.SeparateAxes);
        var dpiStatus=axes?Compatibility.Unsupported:manual || !valid?Compatibility.RequiresMapping:Compatibility.Compatible;
        bool dpiAccepted=Add(Category.Dpi,"DPI",Levels(p.Levels,p.YLevels,p.ActiveStage),
            Levels(current?.Stages,current?.YStages,current?.ActiveStage),Levels(xs,ys,index),Features.Dpi,dpiStatus,
            axes?T("Раздельные оси недоступны","Independent axes unavailable"):manual?T("Выбрано вручную","Manual choice"):
            !valid?$"{target.MinDpi}–{target.MaxDpi}, Δ {target.DpiStep}, ≤ {target.StageCount} "+T("уровней. Проверьте активный уровень.","levels. Check active level."):"",manual);
        if(dpiAccepted)result=result! with {Stages=xs!.ToArray(),YStages=ys?.ToArray(),ActiveStage=index!.Value};
        Add(Category.Dpi,"DPI Shift",p.ShiftDpi,null,null,0,Compatibility.Unsupported,T("Нет отдельной команды Shift","No separate Shift action"));
        Add(Category.Dpi,"DPI switch",p.DpiSwitch,null,null,0,Compatibility.Unknown,T("Неизвестный режим","Unconfirmed mode"));
        var rates=target.Snapshot.Rates??[];
        bool pick=options.Rates.TryGetValue(p.Id,out var rate) && rates.Contains(rate);
        bool supported=p.Polling is int hz && rates.Contains(hz);
        if(Add(Category.Performance,T("Частота, Гц","Polling, Hz"),p.Polling,current?.PollingRate,pick?rate:p.Polling,Features.Polling,
            pick || !supported?Compatibility.RequiresMapping:Compatibility.Compatible,
            pick?T("Выбрано вручную","Manual choice"):supported?"":T("Доступно ","Available ")+string.Join(", ",rates),pick))
            result=result! with {PollingRate=pick?rate:p.Polling!.Value};

        void Sensor(string name,object? value,object? old,Features field,Func<MouseSettings,MouseSettings> apply,bool allowed=true)
        {
            if(Add(Category.Performance,name,value,old,value,field,allowed?Compatibility.Compatible:Compatibility.Unsupported,
                allowed?"":T("Вне диапазона","Out of range")))result=apply(result!);
        }
        Sensor("Motion Sync",p.MotionSync,current?.MotionSync,Features.MotionSync,s=>s with {MotionSync=p.MotionSync!.Value});
        Sensor("Angle Snapping",p.AngleSnap,current?.AngleSnap,Features.AngleSnap,s=>s with {AngleSnap=p.AngleSnap!.Value});
        Sensor("Ripple",p.Ripple,current?.Ripple,Features.Ripple,s=>s with {Ripple=p.Ripple!.Value});
        Sensor("Debounce (ms)",p.Debounce,current?.DebounceMs,Features.Debounce,s=>s with {DebounceMs=p.Debounce!.Value},p.Debounce is >=0 and <=15 && p.Debounce<=target.Sensor?.MaxDebounce);
        Sensor("LOD (mm)",p.LiftOff,current?.LiftOffMm,Features.LiftOff,s=>s with {LiftOffMm=p.LiftOff!.Value},p.LiftOff is 0.7 or 1 or 2 && target.Sensor?.LiftOffs.Contains(p.LiftOff.Value)==true);
        Sensor(T("Сон, мин","Sleep, min"),p.Sleep,current?.SleepMinutes,Features.Sleep,s=>s with {SleepMinutes=p.Sleep!.Value},p.Sleep is >=0 and <=30 && p.Sleep<=target.Sensor?.MaxSleep);
        Sensor("High Performance",p.HighPerformance,current?.HighPerformance,Features.HighPerformance,s=>s with {HighPerformance=p.HighPerformance!.Value});
        foreach(var (name,value) in new[]{("Sensor",p.SensorMode),("Power",p.PowerMode)})
            Add(Category.Performance,name,value,null,null,0,Compatibility.Unknown,T("Семантика не подтверждена","Unverified semantics"));

        if(p.Buttons is not {Length:>0})Add(Category.Buttons,T("Назначения","Assignments"),null,null,null,0);
        var buttons=current?.Buttons?.ToArray()??MouseSettings.StandardButtons;
        var mapped=(p.Buttons??[]).Select(b=>(Button:b,Position:options.Positions.GetValueOrDefault((p.Id,b.Position),b.Position))).ToArray();
        foreach(var (button,position) in mapped)
        {
            int i=ButtonMappingService.Index(target,position);
            bool confirmed=position!=button.Position;
            bool safe=i>=0 && mapped.Count(x=>x.Position==position)==1 && ProfileValidator.IsButton(button.Action) &&
                target.ButtonActions?.Contains(button.Action!.StartsWith("Key:")?"Key":button.Action)==true;
            if(safe)
            {
                var proposed=buttons.ToArray();
                proposed[i]=button.Action!;
                safe=proposed.Contains("Left") && proposed.Contains("Right");
            }
            if(button.Action!=null && Add(Category.Buttons,button.Position,button.Action,i<0?null:buttons[i],button.Action,Features.Buttons,
                safe && !confirmed?Compatibility.Compatible:Compatibility.RequiresMapping,
                safe?confirmed?"→ "+position:"":T("Нужна свободная кнопка и допустимая команда. Сохраните оба основных клика.",
                "Choose a free button and supported action. Keep both main clicks."),safe && confirmed))
            {
                buttons[i]=button.Action;
                result=result! with {Buttons=buttons};
            }
            if(button.MacroId is Guid id)
            {
                bool canBind=i is >=2 and <=4 && mapped.Count(x=>x.Position==position)==1 && Has(Features.Buttons) && target.SoftwareMacros;
                bool accepted=canBind && options.MacroConsent.Contains(id) && !options.Excluded.Contains(Category.Buttons) &&
                    !options.Excluded.Contains(Category.Macros);
                rows.Add(new(Category.Buttons,"Macro · "+button.Position,id.ToString("N")[..8],accepted?position:"—",
                    canBind?Compatibility.SoftwareOnly:Compatibility.RequiresMapping,
                    canBind?T("Требуется согласие на макрос","Requires macro consent"):T("Нужна боковая или средняя кнопка","Needs a side or middle button"),accepted));
            }
        }
        static string? Palette(IEnumerable<int?>? values)=>values==null?null:string.Join(" ",values.Select(c=>c==null?"—":$"#{c:X6}"));
        var palette=current?.DpiColors?.ToArray();
        bool colorsOk=palette!=null && p.Colors is {Length:>0} && p.Colors.Any(c=>c!=null) && p.Colors.Length<=palette.Length && !manual &&
            (p.Levels==null || dpiAccepted) && p.Colors.All(c=>c is null or >=0 and <=0xffffff);
        if(colorsOk)for(int i=0;i<p.Colors!.Length;i++)if(p.Colors[i] is int c)palette![i]=c;
        if(Add(Category.Lighting,T("Цвета DPI","DPI colors"),Palette(p.Colors),Palette(current?.DpiColors?.Select(c=>(int?)c)),
            Palette(palette?.Select(c=>(int?)c)),Features.DpiColors,colorsOk?(p.Colors!.Length!=palette!.Length || p.Colors.Contains(null)?Compatibility.Converted:Compatibility.Compatible):Compatibility.Unsupported,
            colorsOk?T("Неуказанные цвета сохраняются","Unspecified colors are retained"):T("Не совпадают уровни или палитра","Levels or palette do not match")))
            result=result! with {DpiColors=palette};
        var light=p.Lighting;
        var rgb=light?.Color is int color?$"#{color:X6}":null;
        Add(Category.Lighting,"RGB",rgb,null,null,0,Compatibility.Unsupported,T("Нет подтверждённого управления RGB","No verified RGB control"));
        foreach(var (key,value) in new (string,object?)[]{("Enabled",light?.Enabled),("Brightness",light?.Brightness),
            ("Speed",light?.Speed),("Effect",light?.Mode),("Zones",light?.Zones?.Length)})
            if(value!=null)Add(Category.Lighting,key,value,null,null,0,Compatibility.Unsupported,T("Эффект недоступен","Lighting unavailable"));
        Add(Category.Applications,T("Программа","Application"),Path.GetFileName(p.Executable),null,null,0,
            Compatibility.RequiresMapping,T("Привяжите вручную в профилях","Relink manually in Profiles"));
        foreach(var (key,value) in new[]{("Active",p.Active),("Default",p.Default),("Auto",p.AutoSwitch)})
            if(value!=null)Add(Category.Applications,key,value,null,null,0,Compatibility.RequiresMapping,T("Только вручную","Manual only"));
        GameProfile? profile=result==null || !rows.Any(r=>r.Included)?null:new(p.Id,p.Name,result,Origin:p.Origin);
        if(profile!=null)ProfileValidator.Validate(profile);
        return new(p,profile,rows.ToArray());
    }
}
