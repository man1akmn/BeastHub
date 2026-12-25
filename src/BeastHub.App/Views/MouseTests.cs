using System.Windows.Threading;
using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    MouseTestsViewModel? tests;
    internal MouseTestsViewModel Tests=>tests!;
    readonly DispatcherTimer testTimer=new(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(50)};
    Action<TestFrame>? updateTest;
    Button? cancelTest;
    void SetupTests(MouseTestHistory history)
    {
        tests=new(vm,macros,history);
        testTimer.Tick+=(_,_)=>MeasureTick();
        Deactivated+=(_,_)=>CancelMeasurement();
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)CancelMeasurement();};
        PreviewMouseWheel+=(_,e)=>{if(Tests.Running)e.Handled=true;};
        PreviewMouseDown+=(_,e)=>
        {
            if(Tests.Running && (cancelTest?.IsMouseOver!=true || e.ChangedButton!=MouseButton.Left))
                e.Handled=true;
        };
        PreviewKeyDown+=(_,e)=>
        {
            if(vm.Page!=Section.Tests)return;
            if(Tests.Running)
            {
                if(e.Key==Key.Escape){e.Handled=true;EndMeasurement(false);}
                else if(e.Key is Key.Return or Key.Space)
                {
                    e.Handled=true;
                    if(!e.IsRepeat && Tests.Kind!=MouseTestKind.Polling)EndMeasurement(true);
                }
            }
            else if(!Tests.HistoryVisible && !e.IsRepeat && e.Key==Key.Space && e.OriginalSource is not TextBox)
            {e.Handled=true;StartMeasurement();}
        };
    }

    void TestRender(bool top=false)
    {
        if(vm.Page!=Section.Tests || !IsVisible)return;
        Render(true);
        if(top && Body.Content is ScrollViewer view)view.ScrollToTop();
    }
    internal void StartMeasurement()
    {
        if(Tests.Running || vm.Page!=Section.Tests)return;
        try
        {
            Tests.Start();
            Keyboard.ClearFocus();
            TestRender(true);
            Body.Focusable=true;
            Keyboard.Focus(Body);
            testTimer.Start();
        }
        catch(ArgumentException)
        {
            vm.Message(Tests.Kind==MouseTestKind.DoubleClick?T("Порог от 1 до 500 мс.","Threshold must be 1–500 ms."):
                T("Укажите DPI от 1 до 100 000 и расстояние от 0,1 до 1000 см.","Use 1–100,000 DPI and 0.1–1,000 cm."),true);
        }
        catch(Exception)
        {
            CancelMeasurement();
            vm.Message(T("Проверьте подключение мыши и остановите макросы.","Check the mouse and stop macros."),true);
        }
    }

    internal void MeasureTick()
    {
        if(!Tests.Running)return;
        if(Tests.Lost)
        {
            EndMeasurement(false);
            vm.Message(T("Мышь отключена. Измерение отменено.","Mouse disconnected. Test canceled."),true);
            return;
        }
        var frame=Tests.Sample();
        if(frame.Complete){EndMeasurement(true);return;}
        updateTest?.Invoke(frame);
    }
    void CancelMeasurement()
    {
        if(Tests.Running)EndMeasurement(false);
    }
    internal void EndMeasurement(bool save)
    {
        testTimer.Stop();
        Body.Focusable=false;
        cancelTest=null;
        updateTest=null;
        try
        {
            if(!Tests.Finish(save) && save)
                vm.Message(T("Недостаточно данных. Повторите тест.","Not enough data. Retry the test."),true);
        }
        catch(Exception){vm.Message(T("Не удалось сохранить результат. Проверьте историю и доступ к файлу.",
            "Could not save result. Check history and file access."),true);}
        TestRender(true);
    }

    string TestName(MouseTestKind kind)=>kind switch
    {
        MouseTestKind.Polling=>T("Частота опроса","Polling rate"),
        MouseTestKind.Dpi=>T("Точность DPI","DPI accuracy"),
        MouseTestKind.DoubleClick=>T("Двойной клик","Double click"),
        _=>T("Кнопки и колесо","Buttons & scroll")
    };

    FrameworkElement TestsPage()
    {
        var t=Tests;
        var panel=Stack();
        bool running=t.Running;
        updateTest=null;
        if(!running)
        {
            var tabs=Enum.GetValues<MouseTestKind>().Select(kind=>
            {
                bool on=!t.HistoryVisible && kind==t.Kind;
                return Btn(TestName(kind),()=>{t.Switch(kind);TestRender(true);},on?"Selection":"Panel",on?"Accent":"Soft",4);
            }).Append(Btn(T("История","History"),()=>{t.HistoryVisible=true;t.Load();TestRender(true);},
                t.HistoryVisible?"Selection":"Panel",t.HistoryVisible?"Accent":"Soft",5));
            panel.Children.Add(Strip(tabs,5));
            panel.Children.Add(Space(0,16));
        }
        if(t.HistoryVisible){TestHistoryPage(panel);return panel;}
        var title=Text(TestName(t.Kind),19,"Ink",true);
        var selected=Text(t.Selected?.Name??T("Нет мыши","No mouse"),13,"Muted");
        var status=Text("",14,"Accent",true);
        if(!running)
        {
            var devices=MacroDialogs.Picker(selected.Text,t.Devices.Select(x=>(x.Name,(Action)(()=>
            {
                t.Selected=x;t.ResetReading();TestRender();
            }))));
            devices.Width=212;
            devices.Background=B("Panel");
            var refresh=Tool("refresh",T("Обновить список","Refresh mice"),()=>vm.Guard(()=>
            {t.RefreshDevices();t.ResetReading();TestRender();}));
            panel.Children.Add(Split(title,Row(devices,Space(6),refresh)));
        }
        else panel.Children.Add(Split(Stack(title,selected),Row(Dot("Accent"),Space(8),status)));
        panel.Children.Add(Space(0,12));
        string instructions=t.Kind switch
        {
            MouseTestKind.Polling=>T("Непрерывно двигайте мышь по кругу. Отсчёт начнётся с первого движения.",
                "Move in continuous circles. Timing starts with the first movement."),
            MouseTestKind.Dpi=>T("Отметьте расстояние на коврике. Поставьте мышь в начало, запустите тест и проведите её по прямой без отрыва. В конце нажмите Enter.",
                "Mark the distance on your pad. Start the test, move straight without lifting, then press Enter."),
            MouseTestKind.DoubleClick=>T("Нажимайте по одному разу. Быстрые повторы одной кнопки после отпускания будут отмечены.",
                "Click once at a time. Rapid repeats of the same button after release will be flagged."),
            _=>T("Нажимайте кнопки и прокручивайте колесо над этой областью. Поддерживаются пять кнопок и две оси прокрутки.",
                "Click and scroll over this area. Up to five buttons and both scroll axes are supported.")
        };
        if(running && t.Kind==MouseTestKind.DoubleClick)
            instructions=T("Порог повтора  ","Repeat threshold  ")+t.Threshold+T(" мс. Нажимайте по одному разу."," ms. Click once at a time.");
        var setup=Stack(Text(instructions,14,"Soft",false,ActualHeight<730?8:12));
        if(!running)
        {
            FrameworkElement Input(string label,string value,Action<string> save)
            {
                var field=new TextBox{Text=value,Width=82,MaxLength=7,VerticalContentAlignment=VerticalAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(field,label);
                field.TextChanged+=(_,_)=>save(field.Text);
                field.KeyDown+=(_,e)=>{if(!e.IsRepeat && e.Key is Key.Enter or Key.Space){e.Handled=true;StartMeasurement();}};
                return Row(Text(label,13,"Soft",true),Space(9),field,Space(16));
            }
            var options=Row();
            if(t.Kind==MouseTestKind.Polling)
                foreach(int seconds in new[]{10,15,30})
                {
                    bool active=t.Duration==seconds;
                    options.Children.Add(Btn(seconds+T(" с"," s"),()=>{t.Duration=seconds;t.ResetReading();TestRender();},
                        active?"Selection":"Hover",active?"Accent":"Soft",14));
                    options.Children.Add(Space(7));
                }
            if(t.Kind==MouseTestKind.Dpi)
            {
                options.Children.Add(Input(T("Номинал DPI","Nominal DPI"),t.Nominal,x=>t.Nominal=x));
                options.Children.Add(Input(T("Путь, см","Distance, cm"),t.Distance,x=>t.Distance=x));
            }
            if(t.Kind==MouseTestKind.DoubleClick)
                options.Children.Add(Input(T("Порог, мс","Threshold, ms"),t.Threshold,x=>t.Threshold=x));
            var start=Primary(T("Начать тест","Start test"),StartMeasurement);
            start.ToolTip=T("Пробел или Enter в поле ввода","Space or Enter in an input field");
            start.IsEnabled=t.Selected!=null;
            setup.Children.Add(Split(options,start));
        }
        else
        {
            var cancel=Btn(T("Esc  ·  Отмена","Esc  ·  Cancel"),CancelMeasurement,"Hover","Soft",10);
            cancelTest=cancel;
            setup.Children.Add(Split(Text(t.Kind==MouseTestKind.Polling?T("Завершится автоматически","Stops automatically"):
                T("Enter  ·  Завершить и сохранить","Enter  ·  Finish and save"),14,"Accent",true),
                cancel));
        }
        panel.Children.Add(Box(setup,ActualHeight<730?12:17,bottom:13));
        if(!running && t.Saved?.Id==t.Frame?.Data.Id && t.Frame!=null)
            panel.Children.Add(Text(T("Сохранено в истории   ·   ","Saved to history   ·   ")+t.Saved!.Time.ToLocalTime().ToString("HH:mm:ss"),13,"Accent",true,8));
        Action<TestFrame> render=t.Kind switch
        {
            MouseTestKind.Polling=>PollingView(panel),
            MouseTestKind.Dpi=>DpiView(panel),
            _=>ClickView(panel,t.Kind==MouseTestKind.DoubleClick)
        };
        void Update(TestFrame frame)
        {
            status.Text=t.Kind==MouseTestKind.Polling && !frame.Started?T("Ожидание движения","Waiting for movement"):
                (t.Kind==MouseTestKind.Polling?(t.Duration-frame.Data.Seconds):frame.Data.Seconds).ToString("0.0")+T(" с"," s");
            render(frame);
        }
        if(running){updateTest=Update;Update(t.Sample());}
        else if(t.Frame!=null)Update(t.Frame);
        return panel;
    }
}
