using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    internal string? ChooseLauncher()
    {
        var title=T("Импорт настроек","Import settings");
        var dialog=HubDialog.Create(this,title,530);
        var body=Stack(Text(title,23,"Ink",true,8),
            Text(T("Выберите источник для предпросмотра.","Choose a source to preview."),14,"Soft",false,20));
        string? path=null;
        void Source(string label,string file)
        {
            body.Children.Add(Btn(label,()=>{path=file;dialog.DialogResult=true;}));
            body.Children.Add(Space(0,10));
        }
        if(File.Exists(LauncherImport.GhubPath))Source("Logitech G HUB",LauncherImport.GhubPath);
        if(File.Exists(LauncherImport.SteelPath))Source("SteelSeries GG  ·  Beta",LauncherImport.SteelPath);
        if(!vm.Demo && vm.Connected && vm.Device.Settings!=null && vm.Device.Readable.HasFlag(Features.Dpi))
            Source(T("WLMOUSE  ·  Снимок настроек мыши","WLMOUSE  ·  Current device settings"),"");
        body.Children.Add(Box(Stack(Text(T("Из файла","From a file"),16,"Ink",true,8),
            Text("Logitech G HUB / LGS  ·  iCUE  ·  SteelSeries GG  ·  Rivalcfg",13,"Soft",false,4),
            Text(T("Только макросы — Razer Synapse и A4Tech Oscar","Macros only — Razer Synapse and A4Tech Oscar"),13,"Soft",false,12),
            Text(".db    .json    .xml    .dat    .cueprofile    .amc",13,"Accent",true)),16,"Base",12,16));
        body.Children.Add(Primary(T("Выбрать файл","Choose file"),()=>dialog.DialogResult=true));
        HubDialog.Frame(dialog,body);
        if(dialog.ShowDialog()!=true)return null;
        return path??HubFiles.Select(this,T,".db|.json|.xml|.dat|.cueprofile|.amc");
    }

    async void ImportLauncher()
    {
        if(confirming || vm.Writing || macros.Busy)return;
        confirming=true;
        try
        {
            if(ChooseLauncher() is not string path)return;
            var state=vm.State;
            var snapshot=vm.Device;
            bool ru=state.Language=="ru";
            LauncherImport batch;
            IsEnabled=false;
            Cursor=Cursors.Wait;
            try
            {
                batch=await Task.Run(()=>path.Length==0?LauncherImport.FromDevice(snapshot,ru,state.Active.Settings):
                    LauncherImport.Read(path,state.Active.Settings,ru));
            }
            finally { Cursor=null; IsEnabled=true; }
            if(!IsLoaded || !ReferenceEquals(state,vm.State) || !ReviewImport(batch))return;
            if(await macros.ImportBatch(batch))
                vm.Message(T("Добавлено профилей — ","Profiles added — ")+batch.Profiles.Count+
                    T("   ·   Макросов — ","   ·   Macros — ")+batch.Macros.Count);
        }
        catch(Exception)
        {
            if(IsLoaded)HubDialog.Info(this,T("Проверьте формат и размер файла. Если база занята, закройте программу производителя и повторите попытку.",
                "Check the format and file size. If the database is busy, close the vendor app and retry."),
                T("Не удалось прочитать настройки","Could not read settings"));
        }
        finally { confirming=false; }
    }

    internal bool ReviewImport(LauncherImport batch)
    {
        var body=Stack(Text(batch.Source,17,"Accent",true,10),
            Text(T("Новые копии сохранятся в библиотеке. Активный профиль и мышь останутся без изменений.",
                "New copies will be saved. Your active profile and mouse will stay unchanged."),14,"Soft",false,8));
        if(batch.Profiles.Count!=0)
            body.Children.Add(Text(T("Недостающие настройки берутся из сохранённого профиля «","Missing settings come from the saved profile “")+
                vm.State.Active.Name+T("».","”."),13,"Muted",false,8));
        body.Children.Add(Text(T("Привязки программ и макросов, скрипты и эффекты RGB не переносятся.",
            "App links, macro bindings, scripts and RGB effects are excluded."),13,"Muted",false,12));
        if(batch.SkippedProfiles+batch.SkippedMacros>0)
            body.Children.Add(Text(T("Пропущено профилей — ","Skipped profiles — ")+batch.SkippedProfiles+
                T("   ·   Команд — ","   ·   Commands — ")+batch.SkippedMacros,14,"Soft",true,8));
        foreach(var note in batch.Notes)body.Children.Add(Text(note,13,"Soft",false,6));

        var choices=new List<Action>();
        void Choice(string name,string detail,Action exclude)
        {
            var toggle=Toggle(name,true,_=>{});
            choices.Add(()=>{if(toggle.IsChecked!=true)exclude();});
            body.Children.Add(Box(Split(Stack(Text(name,15,"Ink",true,4),Text(detail,13,"Soft")),toggle),14,"Base",12,8));
        }
        if(batch.Profiles.Count>0)
        {
            body.Children.Add(Text(T("Профили","Profiles")+"   ·   "+batch.Profiles.Count,16,"Ink",true,4));
            if(batch.Profiles.Any(p=>p.Fields.HasFlag(Features.Dpi)))
                body.Children.Add(Text(T("В скобках [ ] указан выбранный уровень DPI.","Brackets [ ] mark the selected DPI level."),13,"Muted",false,10));
        }
        foreach(var item in batch.Profiles)
        {
            var s=item.Profile.Settings;
            var values=new List<string>();
            if(item.Fields.HasFlag(Features.Dpi))
            {
                var levels=s.Stages.Select((x,i)=>s.YStages==null?x.ToString():$"{x}×{s.YStages[i]}");
                values.Add(string.Join("  /  ",levels.Select((v,i)=>i==s.ActiveStage?"["+v+"]":v))+" DPI");
            }
            if(item.Fields.HasFlag(Features.Polling))values.Add(s.PollingRate+" "+vm.Hz);
            if(item.Fields.HasFlag(Features.DpiColors) && s.DpiColors!=null)
                values.Add(T("Цвета DPI","DPI colors")+"  "+string.Join("  ",s.DpiColors.Take(s.Stages.Length).Select(c=>$"#{c:X6}")));
            var extra=item.Fields & ~(Features.Dpi | Features.DpiColors | Features.Polling);
            foreach(var row in ChangeRows(extra,vm.State.Active.Settings,s))
                values.Add(row.Label+" "+row.After);
            if(item.Profile.Rgb is int color)values.Add($"RGB #{color:X6}");
            Choice(item.Profile.Name,string.Join("   ·   ",values),()=>batch.Profiles.Remove(item));
        }
        if(batch.Macros.Count>0)body.Children.Add(Text(T("Макросы","Macros")+"   ·   "+batch.Macros.Count,16,"Ink",true,10));
        foreach(var m in batch.Macros)
            Choice(m.Name,T("Действий — ","Actions — ")+m.Actions.Length+"   ·   "+macros.ModeName(m.Mode),()=>batch.Macros.Remove(m));
        if(choices.Count==0)
        {
            HubDialog.Show(this,T("Нет совместимых настроек","No compatible settings"),body,"OK",width:540);
            return false;
        }
        if(!HubDialog.Show(this,T("Проверить импорт","Review import"),body,T("Импортировать","Import"),T("Отмена","Cancel"),580))return false;
        foreach(var apply in choices)apply();
        return batch.Profiles.Count+batch.Macros.Count>0;
    }
}
