using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    FrameworkElement MigrationPage()
    {
        var m=Migration;
        int n=m.Step;
        var panel=Stack(Split(Text(StepName(n),20,"Ink",true),Text($"{n:00}   /   08",14,"Accent",true)),Space(0,12),
            Strip(Enumerable.Range(1,8).Select(i=>Box(Space(0,4),0,i<=n?"Accent":"Hover",2)),5),Space(0,18));
        void Go(int step){m.Step=step;MigrationRender(true);}
        void Reset(){m.Open(null);Go(1);}
        void Refresh()=>MigrationRender();
        if(n==1){SourcePage(panel);panel.IsEnabled=!m.Busy;return panel;}
        var source=m.Source!;
        panel.Children.Add(Text(source.Name,15,"Accent",true,12));
        if(n==2)
        {
            panel.Children.Add(Text(T("Выберите профили исходной мыши. Макросы требуют отдельного согласия.",
                "Select source profiles. Each macro needs separate consent."),14,"Soft",false,14));
            panel.Children.Add(Btn(T("Сохранить исходные данные .bhprofile","Back up source as .bhprofile"),()=>
            {
                if(HubFiles.Select(this,T,".bhprofile","Source.bhprofile") is string path)
                    vm.Guard(()=>{PortableFormat.Save(path,source.Data);vm.Message(T("Копия сохранена","Backup saved"));});
            }));
            panel.Children.Add(Space(0,12));
            void Choice(string name,string detail,Guid id,HashSet<Guid> set)
            {
                panel.Children.Add(Box(Split(Stack(Text(name,16,"Ink",true,5),Text(detail,13,"Soft")),
                    Toggle(name,set.Contains(id),v=>{if(v)set.Add(id);else set.Remove(id);Refresh();})),16,bottom:9));
            }
            foreach(var p in source.Data.Profiles)
                Choice(p.Name,(p.Origin.Model??T("Модель неизвестна","Unknown model"))+"   ·   "+p.Origin.Format+
                    (p.Origin.Version!=null?"   ·   "+p.Origin.Version:"")+
                    (p.Levels!=null?"   ·   "+string.Join(" / ",p.Levels)+" DPI":"")+
                    (p.Polling!=null?"   ·   "+p.Polling+" "+vm.Hz:""),p.Id,m.Selected);
            if(source.Data.Macros.Length>0)panel.Children.Add(Text(T("Программные макросы · без автозапуска","Software macros · no automatic playback"),15,"Ink",true,10));
            foreach(var macro in source.Data.Macros)
                Choice(macro.Name,macros.ModeName(macro.Mode)+"   ·   "+T("Действий — ","Actions — ")+macro.Actions.Length,
                    macro.Id,m.Options.MacroConsent);
        }
        else if(n==3)
        {
            var target=m.Target!;
            var state=target.Snapshot;
            var connection=state.Connection switch
            {
                Link.Wired=>T("Кабель","Wired"),Link.Wireless=>T("Радиоканал","Wireless"),
                _=>T("Нет подключения","Disconnected")
            };
            panel.Children.Add(Box(Stack(Text(state.Status==DeviceStatus.Ready?target.Manufacturer+"  "+target.Model:
                T("Нет доступной мыши","No available mouse"),19,"Ink",true,10),
                Text(T("Прошивка  ","Firmware  ")+(state.Firmware??"—")+"     ·     "+connection+
                    (state.ReceiverFirmware!=null?T("   ·   Приёмник ","   ·   Receiver ")+state.ReceiverFirmware:"")+
                    (state.HardwareProfile!=null?T("   ·   Слот ","   ·   Slot ")+state.HardwareProfile:""),14,"Soft",false,10),
                Text(target.Available==0?T("Запись не подтверждена. Доступны только программные макросы.",
                    "No verified write support. Software macros only."):
                    $"{target.MinDpi}–{target.MaxDpi} DPI   ·   Δ {target.DpiStep}   ·   "+target.StageCount+T(" уровней"," stages")+
                    "   ·   "+target.Positions.Length+T(" кнопок"," buttons"),14,"Soft",false,10),
                Text(string.Join(" / ",state.Rates??[])+" "+(state.Rates==null?"":vm.Hz),14,"Accent",false,16),
                Btn(T("Обновить устройство","Refresh target"),async ()=>{await vm.Refresh();m.Capture();Refresh();})),20,bottom:12));
        }
        else
        {
            var result=m.Result??m.Analyze();
            var entries=result.Entries.ToArray();
            if(n is 4 or 8)
            {
                foreach(var s in Enum.GetValues<Compatibility>())
                    panel.Children.Add(Box(Split(Text(StatusName(s),14,"Soft"),
                        Text(entries.Count(e=>e.Status==s).ToString(),16,s==Compatibility.Compatible?"Accent":"Ink",true)),11,bottom:5));
            }
            if(n==5)Preview(panel,result);
            if(n==6 && result.Included==0)
            {
                panel.Children.Add(Text(T("Нет выбранных совместимых настроек. Вернитесь к предпросмотру или сохраните отчёт.",
                    "No compatible settings selected. Go back to preview or export a report."),14,"Soft",false,8));
                panel.Children.Add(Btn(T("Экспорт анализа","Export analysis"),()=>ExportReport(result)));
            }
            if(n==6)
            {
                var policy=m.Options.Duplicates;
                string Mode(DuplicateMode d)=>T(new[]{"Добавить копии","Пропустить","Заменить"}[(int)d],d.ToString());
                panel.Children.Add(Box(Stack(Text(T("Если имя совпадает","Duplicate names"),16,"Ink",true,12),
                    Strip(Enum.GetValues<DuplicateMode>().Select(d=>Btn(Mode(d),()=>{m.Options.Duplicates=d;Refresh();},
                        d==policy?"Selection":"Hover",d==policy?"Accent":"Ink",8))),
                    Space(0,14),Text(T("Сохраняются локальные копии. Активный профиль, привязки программ и настройки мыши останутся без изменений.",
                        "Saves local copies. The active profile, app links and mouse settings will stay unchanged."),14,"Soft")),18,bottom:14));
                foreach(var r in result.Reports)
                    panel.Children.Add(Text(r.Source.Name+"   →   "+(r.Profile?.Name??"—"),14,"Soft",false,6));
            }
            if(n==7)
            {
                panel.Children.Add(Text(T("Копии сохранены. Запись в мышь необязательна. Перед ней вы увидите изменения.",
                    "Copies saved. Writing to the mouse is optional. Review changes first."),14,"Soft",false,12));
                foreach(var report in result.Reports.Where(r=>r.Profile!=null))
                {
                    var apply=Btn(T("Применить…","Apply…"),()=>ApplyMigrated(report));
                    bool different=(SettingsMerge.Differences(m.Target!.Snapshot.Settings!,report.Profile!.Settings)&report.Mask)!=0;
                    apply.IsEnabled=m.Applied.Count==0;
                    panel.Children.Add(Box(Split(Text(report.Profile!.Name,15,"Ink",true),
                        different?apply:Text(T("Нет изменений для записи","No device changes"),13,"Muted")),14,bottom:10));
                }
            }
            if(n is 6 or 7 or 8)
                panel.Children.Add(Text((n==6?T("К переносу — ","Selected — "):T("Сохранено — ","Saved — "))+result.Included+
                    T("    ·    Пропущено — ","    ·    Skipped — ")+(result.Skipped+source.SkippedProfiles+source.SkippedMacros),15,"Accent",true,12));
            foreach(var note in result.Warnings.Concat(m.Applied))panel.Children.Add(Text(note,14,"Soft",false,8));
            if(n==8)
            {
                panel.Children.Add(Btn(T("Экспорт отчёта","Export report"),()=>ExportReport(result)));
                panel.Children.Add(Space(0,14));
                Preview(panel,result,true);
            }
        }
        if(n is 2 or 4 or 8)
        {
            if(source.SkippedMacros+source.SkippedProfiles>0)
                panel.Children.Add(Text(T("Не распознано профилей / команд  ","Unrecognized profiles / commands  ")+
                    source.SkippedProfiles+" / "+source.SkippedMacros,13,"Soft",false,8));
            foreach(var note in source.Warnings)panel.Children.Add(Text(note,13,"Muted",false,8));
        }
        var back=Btn(T("Назад","Back"),()=>{if(n==2)Reset();else Go(n-1);});
        var next=Primary(n switch{6=>T("Импортировать совместимые настройки","Import compatible settings"),
            7=>StepName(8),8=>T("Готово","Done"),_=>T("Далее","Next")},async ()=>
        {
            if(m.Busy || vm.Busy && n is 2 or 6)return;
            if(n==8){Reset();return;}
            if(n==2)
            {
                if(!vm.Demo && !vm.Busy)
                {
                    m.Busy=true;
                    try {await vm.Refresh();}
                    finally {m.Busy=false;}
                }
                m.Capture();
            }
            if(n==6)
            {
                if(!m.Current)
                {
                    vm.Message(T("Мышь или её настройки изменились. Повторите анализ.","Target changed. Review again."),true);
                    m.Capture();Go(3);return;
                }
                if(m.Options.Duplicates==DuplicateMode.Replace &&
                    !Ask(T("Заменить совпадающие локальные записи?","Replace matching local entries?")))return;
                await m.Save();
                MigrationRender(true);
                return;
            }
            Go(n+1);
        });
        next.IsEnabled=n switch{2=>m.CanContinue,6=>m.Analyze().Included>0,_=>true};
        panel.Children.Add(Space(0,16));
        panel.Children.Add(Split(n<7?Row(back,Space(8),Btn(T("Отмена","Cancel"),Reset)):Space(),next));
        panel.IsEnabled=!m.Busy;
        return panel;
    }

    void ExportReport(MigrationResult result)
    {
        if(HubFiles.Select(this,T,saveAs:"Migration-report.json") is not string path)return;
        vm.Guard(()=>
        {
            PortableFormat.SaveReport(path,Migration.Report(result));
            vm.Message(T("Отчёт сохранён","Report saved"));
        });
    }

    async void ApplyMigrated(MigrationReport report)
    {
        var m=Migration;
        if(m.Step!=7 || report.Profile==null || m.Busy || vm.Busy || m.Applied.Count>0)return;
        m.Busy=true;
        try
        {
            await vm.Refresh();
            if(!m.Current || vm.Page!=Section.Migration)
            {
                m.Applied.Add(T("Запись отменена. Состояние мыши изменилось. Повторите анализ.",
                    "Write canceled. Device changed. Repeat analysis."));return;
            }
            var before=vm.Device.Settings!;
            var settings=report.Profile.Settings;
            var changes=SettingsMerge.Differences(before,settings)&report.Mask;
            if(changes==0 || !Review(changes,before,settings))return;
            bool ok=await vm.ApplyMigration(settings,changes,m.Target!);
            m.Applied.Add(report.Profile.Name+" · "+(ok?T("Запись подтверждена","Write verified"):T("Запись не подтверждена","Write unconfirmed")));
            if(vm.Device.Settings is {} after && vm.Connected)
            {
                var actual=SettingsMerge.Differences(before,after)&vm.Device.Readable;
                foreach(var row in ChangeRows(actual,before,after))m.Applied.Add(row.Label+"   "+row.Before+" → "+row.After);
                var remaining=SettingsMerge.Differences(after,settings)&changes;
                if(remaining!=0)m.Applied.Add(T("Не совпало — ","Mismatch — ")+remaining);
            }
            else m.Applied.Add(T("Повторное чтение недоступно","Readback unavailable"));
            m.Step=8;
        }
        finally{m.Busy=false;MigrationRender(true);}
    }
}
