using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    void Preview(StackPanel panel,MigrationResult result,bool final=false)
    {
        var m=Migration;
        var options=m.Options;
        var device=m.Target!;
        void Refresh()=>MigrationRender();
        foreach(var group in Enum.GetValues<Category>())
        {
            var rows=result.Reports.SelectMany(r=>r.Entries.Where(e=>e.Group==group)
                .Select(e=>(Source:(UniversalMouseProfile?)r.Source,Entry:e))).ToList();
            if(group==Category.Macros)rows.AddRange(result.Macros.Select(e=>((UniversalMouseProfile?)null,e)));
            if(rows.Count==0)continue;
            bool open=m.Expanded.Contains(group);
            var head=Btn((open?"−   ":"+   ")+GroupName(group)+"   ·   "+rows.Count(x=>x.Entry.Included)+"/"+rows.Count,
                ()=>{if(open)m.Expanded.Remove(group);else m.Expanded.Add(group);Refresh();},"Clear","Ink",2);
            head.HorizontalAlignment=HorizontalAlignment.Left;
            var content=Stack(Split(head,final?Space():Toggle(GroupName(group),!options.Excluded.Contains(group),v=>
            {
                if(v)options.Excluded.Remove(group);else options.Excluded.Add(group);Refresh();
            })));
            if(open)
            {
                Guid? previous=null;
                int macroIndex=0;
                foreach(var (profile,e) in rows)
                {
                    if(profile!=null && previous!=profile.Id)
                    {
                        content.Children.Add(Text(profile.Name,14,"Accent",true,8));
                        previous=profile.Id;
                    }
                    var line=Stack(Split(Text(e.Key,14,"Ink",true),
                        Text(StatusName(e.Status),13,e.Included?"Accent":"Muted")),
                        Text(e.Source+"     →     "+e.Result,14,"Soft"));
                    if(e.Reason.Length>0 && e.Status!=Compatibility.Missing)line.Children.Add(Text(e.Reason,13,"Muted"));
                    if(group==Category.Macros)
                    {
                        var macro=m.Source!.Data.Macros[macroIndex++];
                        line.Children.Add(Split(Btn(T("Действия","Actions"),()=>
                        {
                            var preview=string.Join(Environment.NewLine,macro.Actions.Select((a,i)=>
                                $"{i+1}.  {macros.ActionName(a.Type)}   "+(a.Type==MacroActionType.MouseMove?$"{a.X}, {a.Y}":a.Value.ToString())));
                            HubDialog.Info(this,preview,macro.Name);
                        }),final?Space():Toggle(macro.Name,options.MacroConsent.Contains(macro.Id),v=>
                        {
                            if(v)options.MacroConsent.Add(macro.Id);else options.MacroConsent.Remove(macro.Id);
                            Refresh();
                        })));
                    }
                    if(!final && profile!=null && e.Status==Compatibility.RequiresMapping && device.Available!=0)
                    {
                        var id=profile.Id;
                        if(e.Field==Features.Polling && device.Snapshot.Rates is {Length:>0} rates)
                        {
                            line.Children.Add(MacroDialogs.Picker(T("Выбрать частоту","Choose rate"),
                                rates.Prepend(0).Select(hz=>(hz==0?T("Пропустить","Skip"):hz+" "+vm.Hz,(Action)(()=>
                                {if(hz==0)options.Rates.Remove(id);else options.Rates[id]=hz;Refresh();})))));
                        }
                        if(e.Field==Features.Dpi)
                        {
                            line.Children.Add(Btn(T("Заменить одним уровнем…","Use a single level…"),()=>
                            {
                                var box=new TextBox{MaxLength=6};
                                if(HubDialog.Show(this,T("Один уровень DPI","Single DPI level"),Stack(Text(
                                    $"{device.MinDpi}–{device.MaxDpi}  ·  Δ {device.DpiStep}",14,"Soft",false,10),box),
                                    "OK",T("Отмена","Cancel")))
                                {
                                    if(int.TryParse(box.Text,out var n) && device.SupportsDpi(n))options.SingleDpi[id]=n;
                                    else vm.Message(T("Недопустимый DPI","Invalid DPI"),true);
                                    Refresh();
                                }
                            }));
                            if(options.SingleDpi.ContainsKey(id))line.Children.Add(Btn(T("Отменить выбор","Clear choice"),
                                ()=>{options.SingleDpi.Remove(id);Refresh();}));
                        }
                        if(group==Category.Buttons)
                        {
                            var position=e.Key.StartsWith("Macro · ")?e.Key[8..]:e.Key;
                            line.Children.Add(MacroDialogs.Picker(T("Назначить на…","Map to…"),
                                device.Positions.Prepend("").Select(pos=>(pos==""?T("Сбросить","Reset"):pos,(Action)(()=>
                                {if(pos=="")options.Positions.Remove((id,position));else options.Positions[(id,position)]=pos;Refresh();})))));
                        }
                    }
                    content.Children.Add(Box(line,12,"Base",10,6));
                }
            }
            panel.Children.Add(Box(content,15,bottom:9));
        }
    }
}
