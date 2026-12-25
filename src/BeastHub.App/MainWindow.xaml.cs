using System.Windows.Threading;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;
using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow : Window
{
    readonly HubViewModel vm;
    readonly MacrosViewModel macros;
    readonly DispatcherTimer timer = new() { Interval=TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer hideNotice = new() { Interval=TimeSpan.FromSeconds(5) };
    readonly Forms.NotifyIcon tray = new();
    readonly Forms.ContextMenuStrip menu = new();
    readonly EventWindow events;
    long nextRead;
    long lastRead;
    bool exiting, loaded, confirming;
    int[] visibleRates = [];
    int buttonIndex;
    string T(string ru,string en) => vm.T(ru,en);
    string StatusColor => vm.Connected || OtherMouse ? "Accent" : "Warning";

    public MainWindow(HubViewModel hub, MacrosViewModel macros, bool deferView=false,MouseTestHistory? testHistory=null)
    {
        vm=hub;
        this.macros=macros;
        SetupTests(testHistory??new MouseTestHistory(demo:hub.Demo));
        events=new EventWindow(()=>nextRead=Environment.TickCount64+800,macros);
        macros.Changed+=()=>
        {
            if (!IsVisible) return;
            Body.IsEnabled=!vm.Writing && !macros.Busy;
            if(vm.Page is Section.Macros or Section.Buttons) Render(true);
        };
        macros.Editor.Changed+=()=>{ if (IsVisible && vm.Page==Section.Macros) Render(true); };
        macros.ConnectionLost+=()=>nextRead=Environment.TickCount64+800;
        Activated+=(_,_)=>{ if(macros.Playing) macros.Stop(); };
        if (!deferView) PrepareView();
        vm.Changed += Render;
        vm.Notice += ShowNotice;
        vm.Notify += message => tray.ShowBalloonTip(4000,"Beast Hub",message,Forms.ToolTipIcon.Info);
        hideNotice.Tick += (_,_)=>Dismiss(null,null);
        timer.Tick += Tick;
        Loaded += (_,_)=>Start();
        IsVisibleChanged += (_,_) =>
        {
            if (IsVisible) Render(true);
            else
            {
                CancelMeasurement();
                Body.Content=null;
                save=apply=capture=revert=null;
                editorHint=null;
                rendered=null;
            }
        };
        StateChanged += (_,_) =>
        {
            FrameGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(0);
            if (WindowState==WindowState.Minimized && vm.State.MinimizeToTray) Hide();
        };
        Closing += (_,e) =>
        {
            CancelMeasurement();
            macros.Stop();
            if (macros.Busy) { e.Cancel=true; exiting=false; vm.Message(T("Дождитесь сохранения","Please wait for saving")); return; }
            if (!exiting && vm.State.MinimizeToTray) { e.Cancel=true; Hide(); return; }
            if (vm.Writing) { e.Cancel=true; exiting=false; vm.Message(T("Дождитесь проверки записи","Wait for write verification")); return; }
            if ((vm.Dirty || macros.Editor.Dirty) && !Ask(T("Закрыть без сохранения правок?", "Discard unsaved edits and exit?")))
            { e.Cancel=true; exiting=false; }
        };
        Closed += (_,_) =>
        {
            discovery?.Cancel();
            discovery?.Dispose();
            timer.Stop();
            macros.Dispose();
            events.DestroyHandle();
            hideNotice.Stop();
            tray.Visible=false;
            tray.Icon?.Dispose();
            tray.Dispose();
            menu.Dispose();
            Application.Current.Shutdown();
        };
    }

    void PrepareView()
    {
        if (FrameGrid!=null) return;
        Application.Current.Resources.Source=new Uri("pack://application:,,,/BeastHub;component/Themes/Graphite.xaml");
        InitializeComponent();
        var area=SystemParameters.WorkArea;
        Width=Math.Min(Width,area.Width);
        Height=Math.Min(Height,area.Height);
        MinWidth=Math.Min(MinWidth,area.Width);
        MinHeight=Math.Min(MinHeight,area.Height);
        DataContext=vm;
    }

    internal void StartInTray() => Start();

    async void Start()
    {
        if (loaded) return;
        loaded=true;
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Restore();
        menu.Opening+=(_,e)=>{ BuildMenu(); e.Cancel=false; };
        tray.Visible=true;
        events.CreateHandle(new Forms.CreateParams { Caption="Beast Hub system events" });
        macros.Attach(events.Handle);
        if (vm.Recovered) vm.Message(T("Конфигурация восстановлена. Проверьте профили.", "Configuration recovered. Check profiles."));
        timer.Start();
        await RefreshDevice();
    }

    // Keep receiving power and device broadcasts without allocating the WPF views.
    sealed class EventWindow(Action changed, MacrosViewModel macros) : Forms.NativeWindow
    {
        protected override void WndProc(ref Forms.Message message)
        {
            macros.Process(message.Msg,message.WParam,message.LParam);
            if (message.Msg==0x219 || (message.Msg==0x218 && (message.WParam==18 || message.WParam==7))) changed();
            base.WndProc(ref message);
        }
    }

    async void Tick(object? sender,EventArgs args)
    {
        if (tests?.Running==true || dpiReorder?.Tracking==true || vm.Busy || !IsEnabled || menu.Visible || confirming || macros.Busy) return;
        if (!vm.Demo && (Environment.TickCount64 >= nextRead ||
            macros.Playing && Environment.TickCount64-lastRead>=8000)) await RefreshDevice();
        if (vm.Page is not (Section.Migration or Section.Tests) && !macros.Recorder.IsRecording && !macros.Testing) await vm.ForegroundTick();
    }

    async Task RefreshDevice()
    {
        lastRead=Environment.TickCount64;
        nextRead = lastRead+45000;
        await vm.Refresh();
        if(!vm.Demo) _=DiscoverModels();
        if (vm.Device.Status is DeviceStatus.Sleeping or DeviceStatus.Timeout)
            nextRead = Math.Min(nextRead,Environment.TickCount64+10000);
    }

    void BuildMenu()
    {
        while (menu.Items.Count>0)
        {
            var old=menu.Items[0];
            menu.Items.RemoveAt(0);
            old.Dispose();
        }
        void Item(string text, Action? action=null)
        {
            var entry=menu.Items.Add(text.Replace("&","&&"));
            entry.Enabled=action!=null;
            entry.Click+=(_,_)=>action?.Invoke();
        }
        Item(T("Открыть Beast Hub","Open Beast Hub"),Restore);
        if (macros.Playing) Item(T("Остановить макрос","Stop macro"),macros.Stop);
        Item(T("Заряд  ","Battery  ")+(vm.Device.Battery is int b ? b+"%" : vm.Unknown));
        Item(T("Активный профиль  ","Active profile  ")+vm.State.Active.Name);
        var profiles = new Forms.ToolStripMenuItem(T("Выбрать профиль","Switch profile"));
        foreach(var p in vm.State.Profiles)
        {
            var entry=new Forms.ToolStripMenuItem(p.Name.Replace("&","&&")) { Checked=p.Id==vm.State.ActiveId, Enabled=!vm.Dirty && !vm.Busy };
            entry.Click+=(_,_)=>vm.Guard(()=>
            {
                if (p.Id==vm.State.ActiveId) return;
                vm.Commit(vm.Profiles.Activate(vm.State,p.Id));
                if (!vm.Demo && vm.Changes(Features.All)!=Features.None)
                {
                    Restore();
                    vm.Navigate(Section.Profiles);
                    if (vm.Allowed(vm.Changes(Features.All))) ConfirmApply(Features.All,fromTray:true);
                }
            });
            profiles.DropDownItems.Add(entry);
        }
        menu.Items.Add(profiles);
        Item(T("Настройки","Settings"),()=>{ Restore(); vm.Navigate(Section.Settings); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Item(T("Выйти","Exit"),()=>{ if (vm.Writing || vm.Dirty || macros.Editor.Dirty) Restore(); exiting=true; Close(); });
    }

    public void Restore()
    {
        PrepareView();
        Show();
        if (WindowState == WindowState.Minimized) WindowState=WindowState.Normal;
        Activate();
        nextRead=0;
    }

    void Minimize(object sender, RoutedEventArgs args) => WindowState=WindowState.Minimized;
    void Zoom(object sender, RoutedEventArgs args) => WindowState=WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void ExitWindow(object sender, RoutedEventArgs args) => Close();
    void Dismiss(object? sender, MouseButtonEventArgs? e) { hideNotice.Stop(); Toast.Visibility=Visibility.Collapsed; }
    void ShowNotice(string message,bool error)
    {
        if (!IsVisible)
        {
            if (error && vm.State.Notifications) tray.ShowBalloonTip(4000,"Beast Hub",message,Forms.ToolTipIcon.Warning);
            return;
        }
        Notice.Text=message;
        Notice.Foreground=B(error?"Warning":"Ink");
        Toast.Visibility=Visibility.Visible;
        hideNotice.Stop();
        hideNotice.Start();
    }
    bool Ask(string text)
    {
        confirming=true;
        try { return HubDialog.Show(this,T("Подтверждение","Confirm"),Text(text,15,"Soft"),T("Продолжить","Continue"),T("Отмена","Cancel")); }
        finally { confirming=false; }
    }

    Button Tab(Section section)
    {
        bool on = vm.Page==section;
        string label=vm.Label(section), col=on?"Accent":"Soft";
        var tab=Btn(Row(Icon(section.ToString(),20,col),Space(13),Text(label,14,col,on)),()=>{},"Clear",pad:13);
        if(section==Section.Sensitivity) tab.Click+=(_,_)=>OpenSensitivity();
        else tab.Command=vm.NavigateCommand;
        tab.CommandParameter=section;
        tab.Background=B(on?"Selection":"Clear");
        tab.Height=42;
        tab.Margin=new Thickness(0,0,0,3);
        tab.HorizontalContentAlignment=HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetName(tab,label);
        return tab;
    }

    bool paletteAvailable;
    Section? rendered;
    void Render(bool full)
    {
        Title="Beast Hub"+(vm.Demo?"  •  DEMO MODE":"");
        tray.Text=(vm.Demo?"DEMO MODE • ":"")+"Beast Hub • "+DisplayStatus+(vm.Device.Battery is int b ? $" • {b}%" : "");
        if (!IsVisible) return;
        var changed = rendered != vm.Page;
        if(vm.Page!=Section.Tests && tests?.Running==true)CancelMeasurement();
        if(changed && vm.Page==Section.Tests)
        {
            Tests.Load();
            vm.Guard(Tests.RefreshDevices);
        }
        if(changed)Dismiss(null,null);
        rendered = vm.Page;
        if (full)
        {
            Navigation.Children.Clear();
            foreach(var section in Enum.GetValues<Section>().Except([Section.Settings])) Navigation.Children.Add(Tab(section));
        }
        Foot.Children.Clear();
        Foot.Children.Add(Tab(Section.Settings));
        Foot.Children.Add(new Border { Background=B("Line"),Height=1,Margin=new Thickness(10,11,10,19) });
        var status=Stack(Row(Dot(StatusColor),Space(9),Text(DisplayStatus,13,"Soft",true)),Space(0,8),Text("Beast Hub   v0.6.0",12,"Muted"));
        status.Margin=new Thickness(13,0,0,6);
        Foot.Children.Add(status);
        HeaderActions.Children.Clear();
        var refresh=Tool("refresh",T("Считать с устройства","Read device"),()=>_ = RefreshDevice());
        refresh.IsEnabled=!vm.Busy;
        HeaderActions.Children.Add(refresh);
        HeaderActions.Children.Add(Space(10));
        var name=Text(vm.State.Active.Name+(vm.Dirty ? " *" : ""),14,"Ink",true);
        name.MaxWidth=162;
        name.TextWrapping=TextWrapping.NoWrap;
        name.TextTrimming=TextTrimming.CharacterEllipsis;
        HeaderActions.Children.Add(Btn(Row(Icon("game",20,"Accent"),Space(10),name,Space(16),Icon("right",15)),
            ()=>vm.Navigate(Section.Profiles),"Panel"));
        Body.IsEnabled=!vm.Writing && !macros.Busy;
        var hasPalette=vm.Device.Readable.HasFlag(Features.DpiColors);
        if (paletteAvailable!=hasPalette && vm.Page==Section.Sensitivity) full=true;
        paletteAvailable=hasPalette;
        if (vm.Page==Section.Performance && !visibleRates.SequenceEqual(vm.Device.Rates??[]))
        {
            visibleRates = vm.Device.Rates??[];
            full = true;
        }
        if (!full && vm.Page!=Section.Overview) { if(vm.Page!=Section.Macros) UpdateActions(); return; }
        dpiReorder=null;
        if (vm.Page == Section.Overview) Body.Content=Overview();
        else if (OtherMouse && vm.Page is Section.Sensitivity or Section.Buttons or Section.Performance)
            Body.Content=UnsupportedPage();
        else if (vm.Page == Section.Macros) Body.Content=new MacrosView(macros,this);
        else
        {
            var offset = !changed && Body.Content is ScrollViewer old ? old.VerticalOffset : 0;
            var scroll=new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Padding=new Thickness(0,0,8,2),
                Content=vm.Page switch
                {
                    Section.Sensitivity => Sensitivity(),
                    Section.Performance => Performance(),
                    Section.Buttons => Assignments(),
                    Section.Profiles => ProfilesPage(),
                    Section.Migration => MigrationPage(),
                    Section.Tests => TestsPage(),
                    _ => SettingsPage()
                } };
            Body.Content=scroll;
            if (offset>0) scroll.ScrollToVerticalOffset(offset);
        }
        if (changed) Body.BeginAnimation(OpacityProperty,new DoubleAnimation(.5,1,TimeSpan.FromMilliseconds(155)));
    }

    static Border Dot(string color) => new() { Background=B(color), CornerRadius=new CornerRadius(5), Width=8,Height=8 };
}
