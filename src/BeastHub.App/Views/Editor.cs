using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    Button? save,apply,revert,capture;
    TextBlock? editorHint;
    Features currentMask;
    bool valid = true;
    static readonly Features Sensor = Features.Polling | Features.Debounce | Features.Ripple | Features.LiftOff |
        Features.MotionSync | Features.AngleSnap | Features.HighPerformance | Features.Sleep;
    MouseSettings Draft => vm.LiveDpi ?? vm.Draft;
    TextBlock? currentDpi;

    void UpdateDpiLabel()
    {
        if(currentDpi==null || vm.Page!=Section.Sensitivity) return;
        currentDpi.Text="";
        if(!vm.Connected || !vm.Device.Readable.HasFlag(Features.Dpi) || vm.Device.Settings is not {} actual)return;
        var dpi=actual.YStages==null?actual.Dpi.ToString():$"{actual.Dpi} × {actual.YStages[actual.ActiveStage]}";
        currentDpi.Text=T($"На мыши   {dpi} DPI",
            $"On device   {dpi} DPI");
    }

    Button? applyColors;
    void UpdateActions()
    {
        if (save == null || vm.Page is Section.Settings or Section.Overview) return;
        UpdateDpiLabel();
        var changes = vm.Changes(currentMask);
        if(vm.LiveDpi!=null) changes &= ~Features.Dpi;
        if (applyColors!=null) applyColors.IsEnabled=!vm.Busy && vm.Allowed(vm.Changes(Features.DpiColors));
        save.IsEnabled=vm.Dirty && valid && !vm.Writing;
        revert!.IsEnabled=vm.Dirty || !valid;
        capture!.IsEnabled=vm.Connected && !vm.Busy && vm.Device.Settings!=null;
        apply!.IsEnabled=vm.Allowed(changes) && !vm.Busy && valid;
        editorHint!.Text=vm.Writing?T("Запись и проверка…","Writing and verifying…"):
            !vm.Connected?T("Редактирование локального профиля. Запись недоступна.","Local profile only. Device writes unavailable."):
            vm.Busy?T("Чтение настроек…","Reading settings…"):
            !valid?T("Проверьте значения DPI","Check DPI values"):
            !vm.Allowed(changes) && changes!=Features.None ? T("Прошивка или подключение не поддерживает эти изменения.","Firmware or connection does not support these changes."):
            changes==Features.None ? T("Доступные значения совпадают","Available values match"):
            T("Профиль отличается от мыши","Profile differs from device");
    }

    FrameworkElement Actions(Features mask)
    {
        applyColors=null;
        currentMask=mask;
        valid=true;
        save=Btn(T("Сохранить профиль","Save profile"),()=>vm.Guard(vm.SaveDraft));
        revert=Tool("close",T("Отменить все правки","Discard all edits"),()=>vm.Edit(vm.State.Active.Settings.Copy()));
        capture=Tool("copy",T("Скопировать все настройки мыши в редактор","Copy all mouse settings to editor"),()=>
        {
            if (!vm.Dirty || Ask(T("Заменить все правки значениями мыши?","Replace all edits with device settings?"))) vm.Capture();
        });
        apply=Primary(T("Применить","Apply"),()=>ConfirmApply(mask));
        editorHint=Text("",13,"Muted");
        UpdateActions();
        var result=Split(editorHint, Row(capture,revert,Space(6),save,Space(8),apply));
        result.Margin=new Thickness(0,0,0,17);
        return result;
    }

    async void ConfirmApply(Features mask,bool fromTray=false)
    {
        if(vm.LiveDpi!=null && !fromTray) mask &= ~Features.Dpi;
        var changes=vm.Changes(mask);
        var draft=Draft;
        var device=vm.Device;
        if (!vm.Allowed(changes) || device.Settings is not {} actual) return;
        if ((!fromTray && !NeedsConfirmation(changes)) || Review(changes,actual,draft))
        {
            if (!ReferenceEquals(draft,Draft) || !ReferenceEquals(device,vm.Device)) return;
            await vm.Apply(mask);
        }
    }

    string Summary(Features mask, MouseSettings values)
    {
        var lines=new List<string>();
        foreach(var f in Enum.GetValues<Features>())
            if (f is not (Features.None or Features.All or Features.SeparateAxes) && mask.HasFlag(f))
                lines.Add(f switch
                {
                    Features.Dpi => "DPI   "+string.Join(" / ",values.Stages)+"   •   "+values.Dpi+
                        (values.YStages==null?"":"\nY   "+string.Join(" / ",values.YStages)),
                    Features.DpiColors => T("Цвета DPI   ","DPI colors   ")+string.Join("  ",(values.DpiColors??[]).Select(x=>$"#{x:X6}")),
                    Features.Polling => values.PollingRate+" "+vm.Hz,
                    Features.Buttons => string.Join(", ",values.Buttons??MouseSettings.StandardButtons),
                    Features.Debounce => "Debounce   "+values.DebounceMs+" ms",
                    Features.LiftOff => "LOD   "+values.LiftOffMm+" mm",
                    Features.Sleep => T("Сон   ","Sleep   ")+values.SleepMinutes+" min",
                    _ => f+"   "+(f switch
                    {
                        Features.MotionSync => values.MotionSync,
                        Features.HighPerformance => values.HighPerformance,
                        Features.Ripple => values.Ripple,
                        _ => values.AngleSnap
                    } ? "ON":"OFF")
                });
        return string.Join("\n",lines);
    }

    static SolidColorBrush Swatch(int rgb) => new(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));

    int? ChooseColor(int rgb)
    {
        confirming=true;
        try { return HubDialog.Pick(this,rgb,T); }
        finally { confirming=false; }
    }

    internal DpiReorder? dpiReorder;
    Vector[]? dpiLanding;

    FrameworkElement Sensitivity()
    {
        var palette=vm.Device.Readable.HasFlag(Features.DpiColors) ? Draft.DpiColors ?? vm.Device.Settings?.DpiColors : null;
        MouseSettings WithPalette()=>Draft.DpiColors==null && palette!=null ? Draft with { DpiColors=palette } : Draft;
        currentDpi=Text("",13,"Accent",true);
        var layout=Stack(Actions(Features.Dpi | (palette!=null ? Features.DpiColors : Features.None)));
        var active=Draft.ActiveStage;
        var numbers=new TextBlock[Draft.Stages.Length];
        var stages=Strip(Draft.Stages.Select((dpi,i)=>
        {
            var color=i==active?"Accent":"Ink";
            var heading=Row(Icon("grip",14,i==active?"Accent":"Muted"),Space(4),
                numbers[i]=Text("DPI "+(i+1),12,i==active?"Accent":"Muted"));
            heading.Margin=new Thickness(0,0,0,4);
            heading.HorizontalAlignment=HorizontalAlignment.Center;
            var label=Stack(heading,
                    Text(dpi.ToString(),21,color,true));
            if (palette!=null) label.Children.Add(new Border { Background=Swatch(palette[i]), Width=34, Height=4,
                CornerRadius=new CornerRadius(2), Margin=new Thickness(0,7,0,0) });
            var b=Btn(label,
                ()=>vm.Edit(Draft with {ActiveStage=i}),i==active?"Selection":"Hover",pad:7);
            ((TextBlock)label.Children[1]).TextAlignment=TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(b,$"DPI {i+1} · {dpi}");
            b.BorderBrush=B(i==active?"Accent":"Clear");
            return b;
        }));
        var slot=new Border { Background=B("Selection"), BorderBrush=B("Accent"), Opacity=.42,
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10), HorizontalAlignment=HorizontalAlignment.Left,
            IsHitTestVisible=false, Visibility=Visibility.Collapsed };
        var rack=new Grid();
        rack.Children.Add(slot);
        rack.Children.Add(stages);
        dpiReorder=new DpiReorder(stages,numbers,slot,(from,to,landing)=>
        {
            if(!stages.IsLoaded || vm.Page!=Section.Sensitivity || vm.Writing)return;
            dpiLanding=landing;
            try { vm.Edit(DpiOrder.Move(WithPalette(),from,to)); }
            finally { dpiLanding=null; }
        },dpiLanding,T("Перетащите для смены порядка · Ctrl + ← / →","Drag to reorder · Ctrl + ← / →"));
        var plus=Tool("plus",T("Добавить уровень DPI","Add stage"),()=>
        {
            var s=Draft;
            vm.Edit(s with {Stages=[..s.Stages,s.Dpi],ActiveStage=s.Stages.Length,
                YStages=s.YStages==null?null:[..s.YStages,s.YStages[active]]});
        },"Accent");
        var minus=Tool("remove", T("Удалить активный уровень DPI","Remove active stage"),()=>
        {
            vm.Edit(DpiOrder.RemoveActive(WithPalette()));
        });
        plus.IsEnabled=Draft.Stages.Length<6;
        minus.IsEnabled=Draft.Stages.Length>1;
        var group=Stack(Split(Row(Text(T("Уровни DPI","DPI levels"),18,"Ink",true),Space(16),currentDpi),Row(minus,plus)),Space(0,12),rack);
        if (palette!=null)
        {
            group.Children.Add(Space(0,16));
            var pick=Btn(Row(new Border { Width=17,Height=17,CornerRadius=new CornerRadius(9),Background=Swatch(palette[active]) },
                Space(9),Text($"#{palette[active]:X6}",14,"Ink",true)),()=>
            {
                if (ChooseColor(palette[active]) is not int value) return;
                int[] next=[..palette];
                next[active]=value;
                vm.Edit(Draft with { DpiColors=next });
            });
            pick.IsEnabled=vm.Device.Writable.HasFlag(Features.DpiColors);
            applyColors=Btn(T("Только цвета","Colors only"),()=>ConfirmApply(Features.DpiColors));
            applyColors.ToolTip=T("Записать палитру без изменения DPI","Apply the palette without changing DPI");
            UpdateActions();
            var caption=Text("",14,"Soft",true);
            caption.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text")
            {
                Source=numbers[active],
                StringFormat=T("Цвет индикатора · {0}","Indicator color · {0}")
            });
            group.Children.Add(Split(caption,Row(pick,Space(10),applyColors)));
        }
        layout.Children.Add(Box(group,bottom:15));
        var title=Text(T("Чувствительность","Sensitivity"),17,"Ink",true);
        var split=Toggle("X / Y",Draft.YStages!=null,on=>vm.Edit(Draft with { YStages=on?[.. Draft.Stages]:null }));
        var editor=Stack(Split(title,Row(Text(T("Разделить X и Y","Separate X and Y"),13,"Soft"),Space(12),split)),Space(0,12));
        bool[] errors=[false,false];
        void Axis(int axis)
        {
            var initial=(axis==0?Draft.Stages:Draft.YStages!)[active];
            var big=Text(initial.ToString(),46,"Ink",true);
            var input=new TextBox { Width=98,Text=initial.ToString(),MaxLength=5, FontSize=16,VerticalAlignment=VerticalAlignment.Center };
            var slider=new Slider { Minimum=50,Maximum=30000,Value=initial,TickFrequency=50,SmallChange=50,LargeChange=400,IsSnapToTickEnabled=true };
            var value=Row(big,Space(10),Text(Draft.YStages==null?"DPI":axis==0?"DPI   X":"DPI   Y",16,"Accent",true));
            editor.Children.Add(Split(value,input));
            editor.Children.Add(slider);
            editor.Children.Add(Split(Text("50",12,"Muted"),Text("30 000",12,"Muted")));
            void Set(int dpi)
            {
                var stage=(int[])(axis==0?Draft.Stages:Draft.YStages!).Clone();
                stage[active]=dpi;
                vm.Edit(axis==0?Draft with {Stages=stage}:Draft with {YStages=stage},false);
                big.Text=dpi.ToString();
                if (axis==0) ((TextBlock)((StackPanel)((Button)stages.Children[active]).Content).Children[1]).Text=dpi.ToString();
                UpdateActions();
            }
            slider.ValueChanged+=(_,_)=>input.Text=((int)slider.Value).ToString();
            input.TextChanged+=(_,_) =>
            {
                errors[axis]=!int.TryParse(input.Text,out var dpi) || dpi is <50 or >30000 || dpi%50!=0;
                input.BorderBrush=B(errors[axis]?"Error":"Line");
                valid=!errors.Any(x=>x);
                if (!errors[axis]) { slider.Value=dpi; Set(dpi); }
                else UpdateActions();
            };
            editor.Children.Add(Space(0,13));
            editor.Children.Add(Strip(new[]{400,800,1600,3200}.Select(p=>Btn(p.ToString(),()=>input.Text=p.ToString()))));
        }
        Axis(0);
        if (Draft.YStages!=null) { editor.Children.Add(Space(0,15)); Axis(1); }
        editor.Children.Add(Space(0,20));
        editor.Children.Add(Text(T("Шаг 50 DPI. Чем выше значение, тем дальше перемещается курсор при том же движении мыши.",
            "Adjust in steps of 50 DPI. Higher values move the cursor farther for the same mouse movement."),13,"Muted"));
        layout.Children.Add(Box(editor,26));
        return layout;
    }

    static FrameworkElement Setting(string label,string description,FrameworkElement control, bool enabled=true)
    {
        control.IsEnabled=enabled;
        control.Margin=new Thickness(14,0,0,0);
        var row=Split(Stack(Text(label,15,"Ink",true,4),Text(description,13,"Muted")),control);
        row.Margin=new Thickness(0,10,0,10);
        return row;
    }
    static Border Group(string title,params FrameworkElement[] rows)
    {
        var list=Stack(Text(title,18,"Ink",true,6));
        foreach(var row in rows) list.Children.Add(row);
        return Box(list,21,bottom:14);
    }

    static FrameworkElement Choice<TValue>(IEnumerable<TValue> values, TValue current, Action<TValue> change, Func<TValue,string>? display=null)
    {
        return Strip(values.Select(x=>
        {
            var selected=Equals(current,x);
            return Btn(display?.Invoke(x)??x!.ToString()!,()=>change(x),selected?"Accent":"Hover",selected?"Base":"Soft",9);
        }),5);
    }
    static StackPanel Stepper(int value,int min,int max,Action<int> change,string unit,string? zero=null)
    {
        var down=Tool("remove","−",()=>change(value-1));
        var up=Tool("plus","+",()=>change(value+1));
        down.IsEnabled=value>min;
        up.IsEnabled=value<max;
        var text=Text(value==0 && zero!=null?zero:value+" "+unit,14,"Accent",true);
        text.Width=76; text.TextAlignment=TextAlignment.Center;
        return Row(down,text,up);
    }

    FrameworkElement Performance()
    {
        var p=Draft;
        var rates=vm.Device.Rates??[125,250,500,1000,2000,4000,8000];
        var poll=Stack(Text(T("Частота опроса","Polling rate")+"   •   "+vm.Hz,18,"Ink",true,7),
            Text(T("Выше частота — чаще обновляется позиция и быстрее расходуется заряд.",
              "Higher rates report movement more often and consume more power."),13,"Muted",false,17),
            Choice(rates,p.PollingRate,x=>vm.Edit(p with { PollingRate=x })));
        FrameworkElement Switch(string name,string hint,bool current,Func<bool,MouseSettings> update)=>
            Setting(name,hint,Toggle(name,current,x=>vm.Edit(update(x))));
        return Stack(Actions(Sensor), Box(poll,21,bottom:14),
            Group(T("Сенсор","Sensor"),
                Switch("Motion Sync",T("Синхронизирует данные сенсора и USB. Возможна небольшая задержка.","Aligns sensor data to USB reports. May add slight latency."),p.MotionSync,x=>p with {MotionSync=x}),
                Setting(T("Высота отрыва","Lift-off distance"),T("Выше этого уровня сенсор перестаёт отслеживать движение.","Stops tracking when lifted above this height."),
                    Choice(new[]{.7,1d,2d},p.LiftOffMm,x=>vm.Edit(p with {LiftOffMm=x}),x=>x+T(" мм"," mm"))),
                Switch("Ripple Control",T("Сглаживает дрожание при высоком DPI, добавляет фильтрацию.","Filters jitter at high DPI and adds smoothing."),p.Ripple,x=>p with {Ripple=x}),
                Switch("Angle Snapping",T("Выпрямляет траектории. Может мешать точному прицеливанию.","Straightens lines and can affect precision aiming."),p.AngleSnap,x=>p with {AngleSnap=x})),
            Group(T("Отклик","Responsiveness"),
                Setting(T("Подавление дребезга","Debounce time"),T("0–15 мс. Меньше задержка — выше риск двойного клика.","0–15 ms. Lower delays increase the risk of double clicks."),
                    Stepper(p.DebounceMs,0,15,x=>vm.Edit(p with {DebounceMs=x}),T("мс","ms"))),
                Switch("Hyper Mode",T("Повышает производительность за счёт заряда.","Prioritizes performance over battery life."),p.HighPerformance,x=>p with {HighPerformance=x})),
            Group(T("Энергосбережение","Power management"),
                Setting(T("Спящий режим","Sleep timer"),T("1–30 минут без движения. Отключение сна увеличит расход.","1–30 minutes idle. Disabling sleep uses more power."),
                    Stepper(p.SleepMinutes,0,30,x=>vm.Edit(p with {SleepMinutes=x}),T("мин","min"),T("Выкл.","Off")))));
    }
}
