using static BeastHub.App.UI;
using Microsoft.Win32;

namespace BeastHub.App;

public partial class MainWindow
{
    string? editing;
    FrameworkElement ProfilesPage()
    {
        var state=vm.State;
        var ps=vm.Profiles;
        var panel=Stack(Actions(Features.All));
        void EditName(string? id) { editing=id; Render(true); }
        var add=Primary(T("+   Создать","+   New profile"),()=>EditName(""));
        var import=Btn(T("Импорт","Import"),()=>
        {
            var dialog=new OpenFileDialog { Filter="Beast Hub (*.json)|*.json" };
            if(dialog.ShowDialog(this)==true) vm.Guard(()=>vm.Import(dialog.FileName));
        });
        panel.Children.Add(Split(Text(T("Мои профили","My profiles"),19,"Ink",true),Row(import,Space(10),add)));
        panel.Children.Add(Space(0,14));
        if (editing!=null)
        {
            var item=state.Profiles.FirstOrDefault(x=>x.Id.ToString()==editing);
            var input=new TextBox { Text=item?.Name??"", MaxLength=64,MinWidth=185,Margin=new Thickness(0,0,10,0) };
            void Submit()=>vm.Guard(()=>
            {
                var next=item==null?ps.Create(state,input.Text,Draft):ps.Update(state,item with {Name=input.Text});
                editing=null;
                vm.Commit(next,reload:item==null);
            });
            input.KeyDown+=(_,e)=>{ if(e.Key==Key.Enter) Submit(); if(e.Key==Key.Escape) EditName(null); };
            panel.Children.Add(Box(Stack(Text(item==null?T("Новый профиль с текущими значениями","New profile with current settings"):T("Название","Name"),15,"Soft",true,9),
                Split(input,Row(Primary(T("Сохранить","Save"),Submit),Space(6),Btn(T("Отмена","Cancel"),()=>EditName(null))))),18,bottom:13));
            input.Loaded+=(_,_)=>{ input.Focus(); input.SelectAll(); };
        }
        foreach(var p in state.Profiles.OrderByDescending(x=>x.Id==state.ActiveId))
        {
            var active=p.Id==state.ActiveId;
            var preferred=p.Id==state.DefaultId;
            void Update(GameProfile next)=>vm.Guard(()=>vm.Commit(ps.Update(state,next)));
            void LinkApp()
            {
                var dialog=new OpenFileDialog { Filter="Windows (*.exe)|*.exe" };
                if (dialog.ShowDialog(this)==true) Update(p with { Executable=dialog.FileName });
            }
            var name=Text(p.Name,18,active?"Accent":"Ink",true,4);
            var sub=Text($"{p.Settings.Dpi} DPI     /     {p.Settings.PollingRate} {vm.Hz}"+
                (preferred?T("     /     По умолчанию","     /     Default"):""),13,"Soft");
            var tools=Row(
                Tool("edit",T("Переименовать","Rename"),()=>EditName(p.Id.ToString())),
                Tool("copy",T("Дублировать","Duplicate"),()=>vm.Guard(()=>vm.Commit(ps.Duplicate(state,p.Id)))),
                Tool("export",T("Экспорт","Export"),()=>ExportFile("BeastHub-profile.json",file=>vm.Export(file,p))),
                Tool("trash",T("Удалить","Delete"),()=>
                {
                    if (Ask(T("Удалить профиль «","Delete profile “")+p.Name+T("»?","”?")))
                        vm.Guard(()=>vm.Commit(ps.Delete(state,p.Id)));
                },"Error"));
            tools.Children[3].IsEnabled=state.Profiles.Length>1;
            var controls=Row();
            if (!preferred) controls.Children.Add(Btn(T("По умолчанию","Set default"),()=>vm.Guard(()=>vm.Commit(ps.SetDefault(state,p.Id))),"Clear","Soft",10));
            if (!active) controls.Children.Add(Btn(T("Выбрать","Select"),()=>vm.Guard(()=>vm.Commit(ps.Activate(state,p.Id)))));
            else controls.Children.Add(Box(Text(T("Активен","Active"),13,"Accent",true),10,"Selection",9));
            var exe=Btn(p.Executable==null?T("+   Привязать .exe","+   Link .exe"):Path.GetFileName(p.Executable),LinkApp,"Hover","Soft",10);
            exe.MaxWidth=190; exe.ToolTip=p.Executable;
            var link=Row(exe);
            if(p.Executable!=null) link.Children.Add(Tool("close",T("Отвязать","Unlink"),()=>Update(p with {Executable=null})));
            var card=Box(Stack(Split(Stack(name,sub),tools),Space(0,15),Split(link,controls)),19,bottom:13);
            if(active) { card.BorderThickness=new Thickness(1);card.BorderBrush=B("Accent"); }
            panel.Children.Add(card);
        }
        panel.Children.Add(Text(T("Выбор профиля меняет редактор. Для записи на мышь нажмите «Применить». Автопереключение доступно в настройках.",
            "Selecting a profile loads the editor. Use Apply to write to the mouse. Enable automatic switching in Settings."),13,"Muted"));
        return panel;
    }

    void ExportFile(string name,Action<string> export)
    {
        var dialog=new SaveFileDialog { Filter="JSON (*.json)|*.json",FileName=name,OverwritePrompt=true };
        if(dialog.ShowDialog(this)==true) vm.Guard(()=>
        {
            export(dialog.FileName);
            vm.Message(T("Экспорт завершён","Export complete"));
        });
    }

    FrameworkElement SettingsPage()
    {
        var s=vm.State;
        void Set(AppState next)
        {
            vm.Guard(()=>vm.Commit(next));
            if (!ReferenceEquals(next,vm.State)) Render(true);
        }
        FrameworkElement Switch(string label,string description,bool value,Func<bool,AppState> change,bool enabled=true) =>
            Setting(label,description,Toggle(label,value,on=>Set(change(on))),enabled);
        var autocaption=T("Переключать профили","Automatic profile switching");
        var auto=Toggle(autocaption,s.AutoSwitch,on=>
        {
            if (!on || vm.Demo || Ask(T("Разрешить автоматически записывать настройки активного профиля на мышь при смене приложений? Для остальных программ будет применяться профиль по умолчанию.",
                    "Allow automatic writes to your mouse when switching apps? Unlinked programs will apply the default profile.")))
                Set(s with {AutoSwitch=on});
            Render(true);
        });
        return Stack(
            Group(T("Приложение","Application"),
                Setting(T("Язык","Language"),T("Язык интерфейса и уведомлений","Interface and notification language"),
                    Choice(new[]{"ru","en"},s.Language,value=>Set(s with {Language=value}),value=>value=="ru"?"Русский":"English")),
                Switch(T("Запуск вместе с Windows","Start with Windows"),vm.Demo?T("Недоступно в деморежиме","Unavailable in demo mode"):T("Для текущего пользователя","For this Windows account"),s.StartWithWindows,on=>s with {StartWithWindows=on},!vm.Demo),
                Switch(T("Сворачивать в трей","Minimize to tray"),T("Оставлять приложение в трее при закрытии окна","Keep the app in the system tray when closing"),s.MinimizeToTray,on=>s with {MinimizeToTray=on}),
                Switch(T("Иллюстрации устройств","Device artwork"),T("Загружать недостающие изображения из каталогов производителей и сохранять на этом ПК.","Download missing artwork from manufacturer catalogs and cache it locally."),s.OnlineArtwork,on=>s with {OnlineArtwork=on}),
                Setting(autocaption,T("Записывать профиль игры на мышь и возвращать профиль по умолчанию при выходе.","Apply game settings to the mouse and restore the default profile on exit."),auto)),
            Group(T("Уведомления","Notifications"),
                Switch(T("Показывать уведомления","Show notifications"),T("Смена профиля и низкий заряд","Profile switches and low battery"),s.Notifications,on=>s with {Notifications=on}),
                Setting(T("Низкий заряд","Low battery"),T("Порог предупреждения в процентах","Battery warning threshold"),
                    Stepper(s.BatteryThreshold,1,100,x=>Set(s with {BatteryThreshold=x}),"%"),s.Notifications)),
            Group(T("О программе","About"),
                Setting("Beast Hub   •   0.3.0",T("Независимый проект. Лицензия MIT.","Independent project. MIT license."),
                    Btn(T("Лицензии","Licenses"),()=>MessageBox.Show(this,
                        "Beast Hub  •  MIT\n.NET / WPF  •  MIT\nCommunityToolkit.Mvvm  •  MIT\nMicrosoft.Extensions.DependencyInjection  •  MIT\nHidSharp  •  Apache 2.0\n\nTHIRD_PARTY_NOTICES.md  /  docs\\licenses","Beast Hub"))),
                Setting(T("Диагностика","Diagnostics"),T("Версии и события без путей и содержимого профилей","Versions and events, excluding paths and profile data"),
                    Btn(T("Экспорт JSON","Export JSON"),()=>ExportFile("BeastHub-diagnostics.json",vm.Diagnostics))),
                Setting(T("Сбросить приложение","Reset application"),T("Удаляет локальные профили и настройки приложения","Removes local profiles and app preferences"),
                    Btn(T("Сбросить","Reset"),()=>
                    {
                        if(Ask(T("Удалить локальные профили и сбросить настройки приложения? Мышь не изменится.",
                            "Remove local profiles and reset the app? Mouse settings will stay unchanged."))) vm.Guard(vm.Reset);
                    },"Hover","Error"))));
    }
}
