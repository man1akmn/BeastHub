namespace BeastHub.Core;

public sealed record MigrationResult(AppState State,MacroLibrary Library,MigrationReport[] Reports,
    MigrationEntry[] Macros,string[] Warnings)
{
    public IEnumerable<MigrationEntry> Entries=>Reports.SelectMany(r=>r.Entries).Concat(Macros);
    public int Included=>Entries.Count(e=>e.Included);
    public int Skipped=>Entries.Count(e=>!e.Included && e.Status!=Compatibility.Missing);
}

public sealed class MigrationService(CompatibilityEngine engine)
{
    public MigrationResult Prepare(UniversalBundle bundle,DeviceCapabilities target,MigrationOptions options,
        AppState state,MacroLibrary library,bool ru=true)
    {
        string T(string r,string e)=>ru?r:e;
        var profiles=new ProfileService();
        var reports=new List<MigrationReport>();
        var software=new List<MigrationEntry>();
        var warnings=new List<string>();
        var macroMap=new Dictionary<Guid,Guid>();
        var macros=library.Macros.ToList();
        var bindings=library.Bindings.ToList();
        var original=state;
        var replaced=new HashSet<Guid>();
        bool Same(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase);
        var duplicate=T("Совпадение имени. Выберите переименование или замену.","Duplicate. Choose rename or replace.");
        var protectedName=T("Активные, назначенные и связанные записи защищены от замены.",
            "Active, bound and linked items are protected from replacement.");
        foreach(var m in bundle.Macros)
        {
            MacroValidator.Validate(m);
            bool enabled=target.SoftwareMacros && options.MacroConsent.Contains(m.Id) && !options.Excluded.Contains(Category.Macros);
            string reason=enabled?"":T("Нужно отдельное согласие","Explicit consent required");
            var conflict=macros.FirstOrDefault(x=>Same(x.Name,m.Name));
            var item=m with {Id=Guid.NewGuid()};
            if(enabled && conflict!=null)
            {
                if(options.Duplicates==DuplicateMode.Skip){enabled=false;reason=duplicate;}
                else if(options.Duplicates==DuplicateMode.Replace)
                {
                    if(bindings.Any(b=>b.MacroId==conflict.Id) || !library.Macros.Any(x=>x.Id==conflict.Id) || !replaced.Add(conflict.Id))
                    {enabled=false;reason=protectedName;}
                    else {macros.Remove(conflict);item=item with {Id=conflict.Id};}
                }
                else for(int n=2;macros.Any(x=>Same(x.Name,item.Name));n++)
                {
                    var suffix=$" ({n})";
                    int cut=Math.Min(64-suffix.Length,m.Name.Length);
                    if(char.IsHighSurrogate(m.Name[cut-1]))cut--;
                    item=item with {Name=m.Name[..cut].TrimEnd()+suffix};
                }
            }
            if(enabled && macros.Count>=MacroValidator.MaxMacros){enabled=false;reason=T("Лимит макросов","Macro limit");}
            if(enabled){macros.Add(item);macroMap.Add(m.Id,item.Id);}
            software.Add(new(Category.Macros,m.Name,$"{m.Actions.Length} · {m.Mode}",enabled?item.Name:"—",
                target.SoftwareMacros?Compatibility.SoftwareOnly:Compatibility.Unsupported,reason,enabled));
        }
        foreach(var p in bundle.Profiles)
        {
            var report=engine.Analyze(p,target,options,ru);
            if(report.Profile is not {} next){reports.Add(report);continue;}
            string? blocked=null;
            var conflict=state.Profiles.FirstOrDefault(x=>Same(x.Name,next.Name));
            if(conflict!=null && options.Duplicates==DuplicateMode.Skip)blocked=duplicate;
            else if(conflict!=null && options.Duplicates==DuplicateMode.Replace)
            {
                if(conflict.Id==state.ActiveId || conflict.Id==state.DefaultId || conflict.Executable!=null ||
                    !original.Profiles.Any(x=>x.Id==conflict.Id) || !replaced.Add(conflict.Id) ||
                    bindings.Any(b=>b.ProfileId==conflict.Id))blocked=protectedName;
                else
                {
                    next=next with {Id=conflict.Id};
                    state=profiles.Update(state,next);
                }
            }
            else if(state.Profiles.Length>=256)blocked=T("Лимит профилей","Profile limit");
            else
            {
                state=profiles.Import(state,next) with {ActiveId=state.ActiveId};
                next=state.Profiles[^1];
            }
            if(blocked!=null)
            {
                warnings.Add(p.Name+" · "+blocked);
                reports.Add(report with {Profile=null,Entries=report.Entries.Select(e=>e.Included?
                    e with {Included=false,Reason=blocked,Result="—"}:e).ToArray()});
                continue;
            }
            var entries=report.Entries.ToArray();
            foreach(var b in p.Buttons??[])
            {
                if(b.MacroId is not Guid old)continue;
                int row=Array.FindIndex(entries,e=>e.Key=="Macro · "+b.Position && e.Included);
                if(row<0)continue;
                int button=ButtonMappingService.Index(target,entries[row].Result);
                if(macroMap.TryGetValue(old,out var id) && macros.Any(m=>m.Id==id && m.Actions.Length>0) && button is >=2 and <=4)
                    bindings.Add(new(next.Id,button,id));
                else entries[row]=entries[row] with {Included=false,Result="—",Reason=T("Макрос пропущен","Macro skipped")};
            }
            if(entries.Any(e=>e.Included))reports.Add(report with {Profile=next,Entries=entries});
            else
            {
                if(conflict?.Id==next.Id)state=profiles.Update(state,conflict);
                else state=profiles.Delete(state,next.Id);
                reports.Add(report with {Profile=null,Entries=entries});
            }
        }
        var merged=macroMap.Count==0?library:library with {Macros=macros.ToArray(),Bindings=bindings.ToArray()};
        MacroValidator.Validate(merged);
        ProfileValidator.Validate(state);
        return new(state,merged,reports.ToArray(),software.ToArray(),warnings.ToArray());
    }
}
