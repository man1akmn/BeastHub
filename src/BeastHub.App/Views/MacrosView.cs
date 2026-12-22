using Microsoft.Win32;
using static BeastHub.App.UI;
using static BeastHub.App.MacroDialogs;

namespace BeastHub.App;

internal sealed class MacrosView : Grid
{
    readonly MacrosViewModel vm;
    readonly Window owner;
    MacroEditorViewModel Editor=>vm.Editor;
    string T(string ru,string en)=>vm.T(ru,en);
    bool Confirm(string message)=>MessageBox.Show(owner,message,"Beast Hub",MessageBoxButton.YesNo,
        MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    bool Leave()=>!Editor.Dirty || Confirm(T("Отменить несохранённые правки макроса?","Discard unsaved macro changes?"));

    public MacrosView(MacrosViewModel vm,Window owner)
    {
        this.vm=vm;
        this.owner=owner;
        DataContext=vm;
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        void Panel(FrameworkElement element,double weight,double minimum)
        {
            int col=ColumnDefinitions.Count;
            ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(weight,GridUnitType.Star),MinWidth=minimum });
            var box=Box(element,col==0?12:14);
            box.Margin=new Thickness(col==0?0:6,0,col==2?0:6,0);
            SetColumn(box,col);
            Children.Add(box);
        }
        Panel(Library(),.85,153);
        Panel(new MacroEditorView(vm,owner),1.69,264);
        Panel(Playback(),1.08,204);
        var note=Text(T("Программные макросы требуют запущенного Beast Hub. В некоторых играх они запрещены.",
            "Software macros require Beast Hub to stay open. Some games prohibit macros."),12,"Soft");
        note.Margin=new Thickness(2,12,0,0);
        SetRow(note,1);
        SetColumnSpan(note,3);
        Children.Add(note);
    }

    FrameworkElement Library()
    {
        var library=new DockPanel();
        var count=Text(T("Библиотека","Library"),16,"Ink",true,12);
        var search=new TextBox {Text=vm.Search,Padding=new Thickness(9,8,7,8),ToolTip=T("Поиск","Search")};
        var hint=Text(T("Поиск…","Search…"),13,"Muted");
        hint.Margin=new Thickness(11,0,0,0);
        hint.IsHitTestVisible=false;
        var searchBox=new Grid();
        searchBox.Children.Add(search);
        searchBox.Children.Add(hint);
        var add=Btn(T("+  Создать","+  New"),async()=>{if(Leave())await vm.Create(false);},"Selection","Accent",7);
        var header=Stack(count,searchBox,Space(0,8),add,Space(0,12));
        DockPanel.SetDock(header,Dock.Top);
        library.Children.Add(header);
        var list=Stack();
        void Filter()
        {
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            vm.Search=search.Text;
            list.Children.Clear();
            foreach(var item in vm.Library.Macros.Where(m=>m.Name.Contains(vm.Search.Trim(),StringComparison.CurrentCultureIgnoreCase)))
            {
                bool on=Editor.Source?.Id==item.Id;
                var text=Text(item.Name,14,on?"Accent":"Ink",true,4);
                text.TextWrapping=TextWrapping.NoWrap;
                text.TextTrimming=TextTrimming.CharacterEllipsis;
                var meta=Text(T($"Действия · {item.Actions.Length}",$"Steps · {item.Actions.Length}"),12,"Muted");
                var b=Btn(Stack(text,meta),()=>{if(!on && Leave())vm.Select(item);},on?"Selection":"Clear",pad:8);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                b.Margin=new Thickness(0,0,4,4);
                b.ToolTip=item.Name;
                list.Children.Add(b);
            }
            if(list.Children.Count==0)list.Children.Add(Text(T("Список пуст","No macros"),13,"Muted"));
        }
        search.TextChanged+=(_,_)=>Filter();
        Filter();
        var duplicate=Tool("copy",T("Дублировать","Duplicate"),async()=>{if(Leave())await vm.Create(true);});
        var delete=Tool("trash",T("Удалить","Delete"),async()=>
        {
            if(Confirm(T("Удалить макрос и все его назначения?","Delete macro and all its bindings?"))) await vm.Delete();
        },"Error");
        var rename=Tool("edit",T("Переименовать","Rename"),()=>
        {
            var name=FindEditorName(this);
            name?.Focus();
            name?.SelectAll();
        });
        var import=Btn(T("Импорт","Import"),async()=>
        {
            if(!Leave())return;
            var dialog=new OpenFileDialog{Filter="JSON (*.json)|*.json"};
            if(dialog.ShowDialog(owner)==true)await vm.Import(dialog.FileName);
        },"Hover","Soft",6);
        var export=Btn(T("Экспорт","Export"),async()=>
        {
            if(Editor.Dirty){vm.Error("Сначала сохраните макрос.","Save the macro first.");return;}
            var dialog=new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="BeastHub-macro.json" };
            if(dialog.ShowDialog(owner)==true)await vm.Export(dialog.FileName);
        },"Hover","Soft",6);
        duplicate.IsEnabled=delete.IsEnabled=rename.IsEnabled=export.IsEnabled=Editor.Source!=null;
        var bottom=Stack(Strip([rename,duplicate,delete],1),Space(0,6),import,Space(0,5),export);
        DockPanel.SetDock(bottom,Dock.Bottom);
        library.Children.Add(bottom);
        library.Children.Add(new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        return library;
    }

    static TextBox? FindEditorName(DependencyObject parent)
    {
        if(parent is TextBox {Tag:"macroName"} box)return box;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            if(FindEditorName(VisualTreeHelper.GetChild(parent,i)) is { } input)return input;
        return null;
    }

    FrameworkElement Playback()
    {
        var side=new DockPanel();
        var controls=Stack();
        var playback=Stack();
        var bind=Stack();
        bool available=Editor.Source!=null;
        void Label(string ru,string en)=>controls.Children.Add(Text(T(ru,en),13,"Muted",false,6));
        void Add(UIElement view,double gap=12){controls.Children.Add(view);controls.Children.Add(Space(0,gap));}

        void Modes()
        {
            playback.Children.Clear();
            var choose=Picker(vm.ModeName(Editor.Mode),Enum.GetValues<MacroPlaybackMode>().Select(mode=>
                (vm.ModeName(mode),(Action)(()=>{Editor.Mode=mode;Modes();}))));
            playback.Children.Add(choose);
            void Number(string label,string current,Action<string> update)
            {
                var input=new TextBox { Width=61,MaxLength=5, Text=current,Padding=new Thickness(5,6,5,6) };
                input.TextChanged+=(_,_)=>update(input.Text);
                playback.Children.Add(Space(0,8));
                playback.Children.Add(Split(Text(label,12,"Soft"),input));
            }
            if(Editor.Mode==MacroPlaybackMode.FixedRepeat)
                Number(T("Повторы","Repeats"),Editor.CountText,x=>Editor.CountText=x);
            if(Editor.Mode!=MacroPlaybackMode.NoRepeat)
                Number(T("Пауза, мс","Gap, ms"),Editor.GapText,x=>Editor.GapText=x);
            playback.Children.Add(Space(0,13));
            playback.Children.Add(Split(Text(T("Запись движения","Record motion"),13,"Soft"),
                Toggle("Mouse Move",Editor.Movement,x=>Editor.Movement=x)));
        }
        void Bindings()
        {
            bind.Children.Clear();
            var selected=vm.State.Profiles.FirstOrDefault(p=>p.Id==vm.BindingProfile)??vm.State.Active;
            var profile=Picker(selected.Name,vm.State.Profiles.Select(p=>(p.Name,(Action)(()=>{vm.BindingProfile=p.Id; Bindings();}))));
            var button=Picker(vm.ButtonName(vm.BindingButton),Enumerable.Range(2,3).Select(i=>
                (vm.ButtonName(i),(Action)(()=>{vm.BindingButton=i;Bindings();}))));
            var existing=vm.Bound(selected.Id,vm.BindingButton);
            bool mine=existing!=null && existing.Id==Editor.Source?.Id;
            var apply=Btn(mine?T("Снять","Unbind"):T("Назначить","Assign"),async()=>
            {
                if(!mine && (Editor.Dirty || Editor.Source?.Actions.Length==0))
                {
                    vm.Error("Добавьте действия и сохраните макрос перед назначением.","Add steps and save the macro before assigning.");
                    return;
                }
                if(mine || Confirm(T("Назначить программный макрос? Штатное действие кнопки сохранится.",
                    "Assign a software macro? The button will retain its original action.")))
                    await vm.Bind(selected.Id,vm.BindingButton,mine?null:Editor.Source?.Id);
            },mine?"Hover":"Selection",mine?"Soft":"Accent",8);
            bind.Children.Add(profile);
            bind.Children.Add(Space(0,6));
            bind.Children.Add(button);
            bind.Children.Add(Space(0,6));
            bind.Children.Add(apply);
            if(existing!=null)
            {
                var line=Text(existing.Name,12,"Soft");
                line.TextTrimming=TextTrimming.CharacterEllipsis;
                line.TextWrapping=TextWrapping.NoWrap;
                bind.Children.Add(line);
                if(vm.Demo)
                    bind.Children.Add(Text(T("В деморежиме запуск кнопкой отключён.","Physical triggers are disabled in demo mode."),12,"Warning"));
                else if(selected.Id==vm.State.ActiveId && (!vm.MouseOk || !vm.StandardButton(vm.BindingButton)))
                    bind.Children.Add(Text(T("Нужны подключённая мышь и штатная функция кнопки.",
                        "Connect your mouse and use the default button function."),12,"Warning"));
            }
        }
        Modes(); Bindings();
        playback.IsEnabled=bind.IsEnabled=available;
        Label("Воспроизведение","Playback");
        Add(playback,15);
        Label("Профиль и кнопка","Profile and button");
        Add(bind,15);
        Label("Аварийный стоп","Emergency stop");
        var keys=from prefix in new[]{"Ctrl+Shift+F","Ctrl+Alt+F"} from i in Enumerable.Range(1,11) select prefix+i;
        Add(Picker(vm.Library.StopShortcut,keys.Select(k=>(k,(Action)(async()=>await vm.Shortcut(k))))),5);
        if(!vm.ShortcutOk)Add(Text(T("Комбинация занята. Выберите другую.","Shortcut in use. Choose another."),12,"Warning"));
        var test=Btn(Row(Icon("play",15,"Accent"),Space(5),Text(T("Тест","Test"),13,"Ink",true)),async()=>
        {
            if(Confirm(T("Через 3 секунды макрос один раз отправит реальные нажатия в активное окно. Переключитесь в тестовое приложение. Не используйте конфиденциальные данные.",
                "After 3 seconds, the macro sends real input once to the focused window. Switch to a test application. Avoid sensitive data.")+
                "\n\n"+T("Остановить — ","Stop with ")+vm.Library.StopShortcut))await vm.Test();
        },pad:6);
        var stop=Btn(T("Стоп","Stop"),vm.Stop,"Hover","Error",6);
        var save=Primary(T("Сохранить","Save"),async()=>await vm.Save());
        save.IsEnabled=available && !vm.Playing;
        stop.IsEnabled=vm.Playing;
        test.IsEnabled=available && !vm.Playing && vm.ShortcutOk;
        var footer=Stack();
        if(vm.Playing)
            footer.Children.Add(Text(vm.Countdown>0 ? T($"Выберите окно · {vm.Countdown} с",$"Switch windows · {vm.Countdown} s") :
                T("●  Воспроизведение","●  Playing"),13,"Accent",true));
        footer.Children.Add(Stack(Space(0,10),Strip([test,stop],5),Space(0,7),save));
        DockPanel.SetDock(footer,Dock.Bottom);
        side.Children.Add(footer);
        side.Children.Add(new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=controls,Padding=new Thickness(0,0,2,0) });
        return side;
    }
}
