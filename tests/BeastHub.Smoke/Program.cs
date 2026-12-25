using BeastHub.App;
using BeastHub.Core;
using BeastHub.Devices;
using BeastHub.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;

internal class Program
{
    sealed class SimulatedPump:ITestInputPump
    {
        public bool Lost {get;set;}
        public bool Closed {get;private set;}
        public void Dispose()=>Closed=true;
    }
    static IEnumerable<T> Elements<T>(DependencyObject root) where T:DependencyObject
    {
        for(int i=0; i<VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is T control) yield return control;
            foreach(var descendant in Elements<T>(child)) yield return descendant;
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        var path = Path.GetFullPath(args.FirstOrDefault()??".tools/screens");
        Directory.CreateDirectory(path);
        var data=Directory.CreateTempSubdirectory("BeastHub-test-").FullName;
        var app=new Application();
        app.Resources.Source=new Uri("pack://application:,,,/BeastHub;component/Themes/Graphite.xaml");
        using var demo=new MockMouseDevice();
        var storage = new JsonSettingsStorage(data,true);
        var foreground=new FakeForeground();
        using var vm=new HubViewModel(demo,storage,foreground,new ProfileService(),new LocalDiagnostics(data));
        using var player=new MacroPlaybackService(new TestInput());
        var macrosStore=new MacroStorageService(data,true);
        using var macros=new MacrosViewModel(vm,macrosStore,new MacroBindingService(),player,
            new MacroRecorderService(TimeProvider.System),new MacroTriggerService(),foreground,new LocalDiagnostics(data));
        var window=new MainWindow(vm,macros,testHistory:new MouseTestHistory(data,true)) { Left=-20000,Top=-20000,ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false };
        window.Show();
        var root=(FrameworkElement)window.Content;
        int errors=0;
        window.Dispatcher.InvokeAsync(async ()=>
        {
            try
            {
                while(vm.Busy) await Task.Delay(50);
                void Click(string caption)
                {
                    root.UpdateLayout();
                    var target=Elements<Button>(root).First(b=>b.Content as string==caption || AutomationProperties.GetName(b)==caption);
                    if(!target.IsEnabled) throw new Exception($"Disabled {caption}");
                    target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    root.UpdateLayout();
                }
                void Check(bool test,string name)
                {
                    if(!test) throw new Exception(name);
                    Console.WriteLine("OK "+name);
                }
                var library=new DeviceArtwork(Path.Combine(data,"art"));
                var mini=MouseCatalog.Identify("VID_36A7&PID_A885")!;
                Check(await library.Load(mini,false,default)==null,"Artwork offline fallback");
                Check(await library.Load(mini with { Artwork="../escape" },true,default)==null,"Reject invalid artwork path");
                vm.Navigate(Section.Sensitivity);
                root.UpdateLayout();
                Check(Elements<TextBlock>(root).Any(t=>t.Text=="#458CFF"),"DPI indicator color in editor");
                if(args.Contains("--online"))
                {
                    foreach(var model in new[]{ mini,MouseCatalog.Identify("VID_046D&PID_0000","","PRO X2 SUPERSTRIKE")!,
                        MouseCatalog.Identify("VID_046D&PID_0000","","PRO X SUPERLIGHT 2")! })
                    {
                        var timer=System.Diagnostics.Stopwatch.StartNew();
                        var bitmap=await Task.Run(()=>library.Load(model,true,default));
                        Check(bitmap!=null && bitmap.IsFrozen,"Online artwork "+model.Model);
                        var first=timer.Elapsed.TotalMilliseconds;
                        timer.Restart();
                        var cached=await library.Load(model,false,default);
                        Console.WriteLine($"Artwork {model.Model} first={first:F2}ms cached={timer.Elapsed.TotalMilliseconds:F2}ms");
                        Check(cached!=null && cached.PixelWidth==bitmap!.PixelWidth,"Cached "+model.Model);
                    }
                    var devices=MouseCatalog.Discover(MacroTriggerService.ConnectedMousePaths());
                    foreach(var item in devices) Console.WriteLine($"Mouse {item.Id} {item.Brand} {item.Model}");
                }
                Check(!MainWindow.NeedsConfirmation(Features.Dpi),"DPI applies on click");
                Check(MainWindow.NeedsConfirmation(Features.Dpi|Features.Polling) &&
                    MainWindow.NeedsConfirmation(Features.DpiColors),"Mixed changes and palette require review");
                var before=vm.Device.Settings!.Copy();
                var after=before.Copy() with { PollingRate=1000,MotionSync=!before.MotionSync };
                after.Stages[1]=1200;
                var diff=SettingsMerge.Differences(before,after);
                var rows=window.ChangeRows(diff,before,after).ToArray();
                Check(rows.Length==3 && rows[0].Before=="800 DPI" && rows[0].After=="1200 DPI","Only changed values in review");
                void CaptureDialog(string file,string? accept=null)
                {
                    window.Dispatcher.InvokeAsync(()=>
                    {
                        var modal=window.OwnedWindows.OfType<Window>().Single(w=>w.IsVisible);
                        var card=(FrameworkElement)modal.Content;
                        card.UpdateLayout();
                        var bitmap=new RenderTargetBitmap((int)card.ActualWidth,(int)card.ActualHeight,96,96,PixelFormats.Pbgra32);
                        bitmap.Render(card);
                        var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var stream=File.Create(Path.Combine(path,file+".png"));
                        encoder.Save(stream);
                        if(accept==null) modal.Close();
                        else Elements<Button>(card).Single(b=>b.Content as string==accept).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    },DispatcherPriority.ApplicationIdle);
                }
                CaptureDialog("Review");
                Check(!window.Review(diff,before,after),"Dismiss review");
                CaptureDialog("Review","Применить");
                Check(window.Review(diff,before,after),"Accept review");
                CaptureDialog("Picker","Готово");
                Check(HubDialog.Pick(window,0xff8000,vm.T)==0xff8000,"Color selection");
                CaptureDialog("File");
                Check(HubFiles.Select(window,vm.T,saveAs:"example.json")==null,"Cancel file export");
                CaptureDialog("Action");
                Check(MacroDialogs.Edit(window,macros)==null,"Cancel macro action");
                var vendorFile=Path.Combine(data,"example.xml");
                File.WriteAllText(vendorFile,"""
                    <profile name="Desktop">
                      <device reportrate="1000"><dpitable currentindex="1">
                        <dpi x="400"/><dpi x="800"/><dpi x="1600"/>
                      </dpitable></device>
                      <macro name="Quick key"><keystroke><key value="A"/></keystroke></macro>
                    </profile>
                    """);
                var migration=window.Migration;
                var imported=migration.Registry.Read(vendorFile,true);
                migration.Open(imported);
                vm.Navigate(Section.Migration);
                Check(migration.Step==2 && migration.Options.MacroConsent.Count==0,"Migration excludes macros by default");
                Click("Далее");
                Click("Далее");
                Check(migration.Step==4 && !migration.Analyze().Macros.Single().Included,"Migration analysis");
                Click("Отмена");
                Check(migration.Step==1 && migration.Source==null,"Cancel migration");
                var local=vm.Draft;
                vm.Edit(local with {Stages=[400,950],ActiveStage=1,PollingRate=500});
                vm.Navigate(Section.Overview);
                Click("Обзор · Чувствительность");
                Check(vm.Page==Section.Sensitivity && vm.LiveDpi?.Dpi==800 &&
                    Elements<TextBox>(root).Single().Text=="800","Overview shows device DPI despite draft");
                Check(vm.Draft.Dpi==950 && vm.Draft.PollingRate==500,"Preview preserves unsaved settings");
                Check(Elements<TextBox>(root).Single().IsEnabled && Elements<TextBlock>(root).Any(t=>t.Text=="DPI 2"),"Live DPI remains editable");
                Elements<TextBox>(root).Single().Text="1050";
                Check(vm.Draft.Dpi==1050 && vm.Draft.PollingRate==500,"Edit live value without losing other settings");
                vm.Navigate(Section.Performance);
                Click("Чувствительность");
                Check(Elements<TextBox>(root).Single().Text=="800" && vm.LiveDpi?.ActiveStage==1,"Sidebar reopens hardware DPI");
                Click("Чувствительность");
                Check(Elements<TextBox>(root).Single().IsEnabled && vm.LiveDpi?.Dpi==800,"Repeated entry keeps active hardware value");
                vm.Edit(local);
                var hardware=before with { Stages=[400,800,800,1250,3200,6400], ActiveStage=3,
                    YStages=[400,800,800,1350,3200,6400] };
                await demo.ApplyAsync(hardware,Features.Dpi,default);
                await vm.Refresh();
                vm.Navigate(Section.Overview);
                Click("Обзор · Чувствительность");
                Check(vm.LiveDpi?.ActiveStage==3 && !vm.Dirty &&
                    Elements<TextBox>(root).Select(x=>x.Text).SequenceEqual(new[]{"1250","1350"}),"Actual stage and both axes without dirtying profile");
                await demo.ApplyAsync(before,Features.Dpi,default);
                await vm.Refresh();
                root.UpdateLayout();
                Check(vm.LiveDpi?.Dpi==800 && vm.Draft==local,"Refresh follows active stage");
                // Exercise the same drag calculations and redraw as the pointer handlers
                // without moving the physical cursor or sending Windows input.
                var initial=vm.LiveDpi!;
                window.dpiReorder!.Start(0,20);
                window.dpiReorder.Move(21);
                window.dpiReorder.Finish(true);
                root.UpdateLayout();
                Check(vm.Draft.ActiveStage==0,"Short press selects a level");
                Click("Удалить активный уровень DPI");
                Click("Добавить уровень DPI");
                Elements<TextBox>(root).Single().Text="400";
                root.UpdateLayout();
                var drag=window.dpiReorder!;
                Check(drag.Pitch>0 && vm.Draft.Stages[^1]==400,"Recreated 400 DPI is last");
                drag.Start(3,3.5*drag.Pitch);
                drag.Move(1.5*drag.Pitch);
                Check(drag.Destination==1 && vm.Draft.ActiveStage==3,"Drag preview leaves draft intact");
                drag.Finish(false);
                Check(vm.Draft.Stages[^1]==400 && !drag.Tracking,"Cancelled drag restores order");
                await Task.Delay(200);
                drag.Start(3,3.5*drag.Pitch);
                drag.Move(.85*drag.Pitch);
                await Task.Delay(180);
                Check(Elements<TextBlock>(root).Any(t=>t.Text=="Цвет индикатора · DPI 1"),"Color label follows drop position");
                var preview=new RenderTargetBitmap(1200,800,96,96,PixelFormats.Pbgra32);
                preview.Render(root);
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(preview));
                using(var output=File.Create(Path.Combine(path,"Drag.png")))png.Save(output);
                drag.Finish(true);
                root.UpdateLayout();
                Check(vm.Draft.ActiveStage==0 && vm.Draft.Stages.SequenceEqual(initial.Stages)
                    && vm.Draft.DpiColors!.SequenceEqual(before.DpiColors!),"Drop first carries color and selection");
                Check(vm.Device.Settings!.Dpi==800 && storage.Load().Active.Settings.Dpi==800,"Reorder does not write or save");
                await Task.Delay(190);
                drag=window.dpiReorder!;
                drag.Start(0,drag.Pitch/2);
                drag.Move(drag.Pitch*2.5);
                drag.Finish(true);
                root.UpdateLayout();
                Check(vm.Draft.ActiveStage==2 && vm.Draft.Dpi==400,"Move right preserves sensitivity");
                vm.Edit(local);
                await MacroIntegration.Run(Check);
                vm.Navigate(Section.Macros);
                Click("+  Создать");
                while(macros.Busy) await Task.Delay(20);
                Check(macros.Editor.Source!=null,"Create macro");
                Check(macros.StartRecording(),"Start explicit recording");
                macros.Recorder.Capture(new(MacroActionType.KeyDown,65));
                macros.Recorder.Capture(new(MacroActionType.KeyUp,65));
                macros.FinishRecording(true);
                macros.Editor.Add(new(MacroActionType.MouseDown,0));
                macros.Editor.Add(new(MacroActionType.MouseUp,0));
                macros.Editor.Equalize(100);
                root.UpdateLayout();
                Check(macros.Editor.Count==7 && macros.Editor.DurationMs==300,"Recorded sequence and fixed delays");
                Click("Дублировать действие");
                Check(macros.Editor.Count==8,"Duplicate action");
                Click("Отменить");
                Check(macros.Editor.Count==7 && macros.Editor.CanRedo,"Undo action");
                Click("Повторить");
                Check(macros.Editor.Count==8,"Redo action");
                Click("Отменить");
                Elements<TextBox>(root).Single(b=>b.Tag as string=="macroName").Text="Тест последовательности";
                Click("Сохранить");
                while(macros.Busy) await Task.Delay(20);
                Check(macrosStore.Load().Macros.Single().Name=="Тест последовательности","Rename and save");
                var savedId=macros.Editor.Source!.Id;
                await macros.Bind(vm.State.ActiveId,3,savedId);
                Check(macros.Bound(vm.State.ActiveId,3)?.Id==savedId && macros.Bound(vm.State.DefaultId,3)==null,"Isolated binding");
                var reloadedProfile=new JsonSettingsStorage(data,true).Load().ActiveId;
                var reloadedMacros=new MacroStorageService(data,true).Load();
                Check(new MacroBindingService().Resolve(reloadedMacros,reloadedProfile,3)?.Id==savedId,"First-run binding persists on restart");
                await macros.Create(true);
                Check(macros.Library.Macros.Length==2,"Duplicate macro");
                macros.Select(macros.Library.Macros[0]);
                var export=Path.Combine(data,"example.json");
                await macros.Export(export);
                await macros.Import(export);
                Check(macros.Library.Macros.Length==3 && !macros.Playing && macros.Library.Bindings.Length==1,"Import without activation");
                await macros.Delete();
                Check(macrosStore.Load().Macros.Length==2,"Delete macro");
                vm.Navigate(Section.Tests);
                await Task.Delay(250);
                var tests=window.Tests;
                if(tests.Devices.Length>0)
                {
                    window.StartMeasurement();
                    Check(tests.Running,"Register Raw Input worker");
                    window.EndMeasurement(false);
                    Check(!tests.Running && tests.History.Length==0,"Release Raw Input worker without saving");
                }
                var sim=new SimulatedPump();
                long clock=0,frequency=System.Diagnostics.Stopwatch.Frequency;
                tests.Selected=new InputMouse(8,"BEAST X MAX · DEMO");
                tests.Ticks=()=>clock;
                tests.CreatePump=(_,s)=>{s.Begin(clock);return sim=new SimulatedPump();};
                void CaptureTest(string file)
                {
                    root.UpdateLayout();
                    var bitmap=new RenderTargetBitmap(1200,800,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream=File.Create(Path.Combine(path,file+".png"));
                    encoder.Save(stream);
                }
                Click("15 с");
                Click("Начать тест");
                var watch=tests.Session!;
                for(int i=0;i<150;i++)
                {
                    int events=i is 32 or 33 or 67?726:790+(i*13)%11;
                    for(int j=0;j<events;j++)watch.Feed(clock+j*frequency/(10*events),new(1,1,0,0));
                    clock+=frequency/10;
                    if(i==111){window.MeasureTick();CaptureTest("PollingLive");}
                }
                window.MeasureTick();
                Check(sim.Closed && !tests.Running && tests.History.Single().Polling?.SamplesHz.Length==150,"Timed polling completion");
                CaptureTest("Polling");
                Click("Точность DPI");
                tests.Distance="2,54";tests.Nominal="800";
                Click("Начать тест");
                tests.Session!.Feed(clock+1,new(816,0,0,0));clock+=frequency;
                void TestKey(System.Windows.Input.Key key)
                {
                    window.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                        PresentationSource.FromVisual(window)!,Environment.TickCount,key)
                        {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
                }
                TestKey(System.Windows.Input.Key.Enter);
                CaptureTest("DpiAccuracy");
                Check(!tests.Running,"Enter finishes a manual test");
                Check(tests.History[0].Dpi is {} measured && Math.Abs(measured.DeviationPercent-2)<1e-8,
                    $"DPI accuracy and comma input ({tests.History[0].Dpi?.DeviationPercent})");
                Click("Двойной клик");
                Click("Начать тест");
                tests.Session!.Feed(clock,new(0,0,1,0));
                tests.Session.Feed(clock+1,new(0,0,2,0));
                tests.Session.Feed(clock+frequency/25,new(0,0,1,0));
                clock+=frequency/20;
                window.MeasureTick();
                CaptureTest("DoubleClick");
                window.EndMeasurement(true);
                Check(tests.History[0].Buttons!.Fast[0]==1,"Rapid click detection");
                Click("Кнопки и колесо");
                Click("Начать тест");
                tests.Session!.Feed(clock,new(0,0,0x401|0x40,-120));clock+=frequency/10;
                window.MeasureTick();
                Check(tests.Frame!.Pressed==9 && tests.Frame.LastWheel==-1,"Live buttons and wheel direction");
                CaptureTest("ButtonsLive");
                window.EndMeasurement(true);
                Click("Начать тест");
                tests.Session!.Feed(clock,new(0,0,0x400,120));clock+=frequency;
                window.EndMeasurement(true);
                Click("История");
                Check(tests.History.Length==5,"Persist mouse history");
                Click("Сравнить");
                CaptureDialog("TestCompare");
                Click("Сопоставить");
                Click("Отмена");
                CaptureTest("TestHistory");
                tests.Export(Path.Combine(data,"mouse-tests.csv"));
                tests.Export(Path.Combine(data,"mouse-tests.json"));
                Check(File.ReadAllLines(Path.Combine(data,"mouse-tests.csv")).Length==6,"Export mouse tests");
                Click("Частота опроса");
                Click("Начать тест");
                TestKey(System.Windows.Input.Key.Escape);
                Check(!tests.Running && sim.Closed && tests.History.Length==5,"Esc cancels without saving");
                Click("Начать тест");
                sim.Lost=true;
                window.MeasureTick();
                Check(!tests.Running && sim.Closed && tests.History.Length==5,"Cancel on device loss");
                tests.Delete(tests.History[0].Id);
                Check(tests.History.Length==4,"Remove one test");
                tests.Delete(null);
                Check(tests.History.Length==0,"Clear mouse history");
                foreach(var (width,height,language) in new[] { (1200,800,"ru"), (960,640,"ru"), (1200,800,"en") })
                {
                    window.Width=width; window.Height=height;
                    vm.Commit(vm.State with {Language=language});
                    foreach(var page in Enum.GetValues<Section>())
                    {
                        vm.Navigate(page);
                        await Task.Delay(200);
                        root.UpdateLayout();
                        var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                        bitmap.Render(root);
                        var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var stream=File.Create(Path.Combine(path,$"{language}-{width}-{page}.png"));
                        encoder.Save(stream);
                        Console.WriteLine($"{page} {language} {root.ActualWidth} x {root.ActualHeight}");
                    }
                }
                vm.Navigate(Section.Sensitivity);
                root.UpdateLayout();
                var input=Elements<TextBox>(root).Single();
                input.Text="913";
                Check(!Elements<Button>(root).Single(b=>b.Content as string=="Apply").IsEnabled, "Invalid DPI");
                input.Text="950";
                Check(vm.Draft.Dpi==950 && vm.Device.Settings?.Dpi==800, "Manual DPI isolation");
                Elements<Slider>(root).Single().Value=1200;
                Click("Apply");
                while (vm.Busy) await Task.Delay(20);
                await vm.Refresh();
                Check(vm.Device.Settings?.Dpi==1200 && storage.Load().Active.Settings.Dpi==800,"Mock apply and read");
                Click("Save profile");
                Check(storage.Load().Active.Settings.Dpi==1200,"Profile write");
                Click("Add stage");
                Check(vm.Draft.Stages.Length==5,"Add stage");
                Click("Remove active stage");
                Check(vm.Draft.Stages.Length==4,"Remove stage");
                vm.Edit(vm.State.Active.Settings.Copy());
                vm.Navigate(Section.Performance);
                Click("2000");
                Check(vm.Draft.PollingRate==2000,"Rate selection");
                vm.Navigate(Section.Buttons);
                Click("Side");
                Click("Next DPI");
                Check(vm.Draft.Buttons![3]=="Dpi","Side button");
                Click("Restore defaults");
                Click("Save profile");
                vm.Navigate(Section.Profiles);
                Click("+   New profile");
                Elements<TextBox>(root).Single().Text="Smoke";
                Click("Save");
                Check(storage.Load().Active.Name=="Smoke","New profile");
                var test=vm.State.Active with { Executable=@"C:\Games\app.exe" };
                vm.Commit(vm.Profiles.Update(vm.State,test) with {AutoSwitch=true});
                foreground.Path=@"C:\Windows\explorer.exe";
                await vm.ForegroundTick();
                Check(vm.State.ActiveId==vm.State.DefaultId,"Default on exit");
                foreground.Path=test.Executable;
                await vm.ForegroundTick();
                Check(vm.State.ActiveId==test.Id,"App switch");
                var current=vm.State;
                await vm.ForegroundTick();
                Check(ReferenceEquals(current,vm.State),"No repeated switch");
                vm.Navigate(Section.Settings);
                Click("Русский");
                Check(vm.Heading=="Настройки","Language");
                var original=vm.State;
                var macroCount=macros.Library.Macros.Length;
                var prevDevice=vm.Device.Settings;
                migration.Open(imported);
                migration.Options.MacroConsent.Add(imported.Data.Macros.Single().Id);
                vm.Navigate(Section.Migration);
                for(int i=2;i<=5;i++)
                {
                    Click("Далее");
                    await Task.Delay(190);
                    Check(migration.Step==i+1,"Migration step "+(i+1));
                    root.UpdateLayout();
                    var bitmap=new RenderTargetBitmap(1200,800,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream=File.Create(Path.Combine(path,"Step"+(i+1)+".png"));
                    encoder.Save(stream);
                }
                Click("Импортировать совместимые настройки");
                while(macros.Busy || migration.Busy) await Task.Delay(20);
                Check(migration.Step==7 && migration.Result!=null,"Local migration saved");
                Click("Отчёт");
                Check(migration.Step==8 && migration.Applied.Count==0,"Report without device write");
                Click("Готово");
                var persisted=storage.Load();
                Check(persisted.ActiveId==original.ActiveId && persisted.DefaultId==original.DefaultId &&
                    persisted.Profiles.Length==original.Profiles.Length+1 && persisted.Profiles[^1].Settings.Dpi==800 &&
                    vm.Device.Settings==prevDevice,"Import preserves device and existing profiles");
                Check(macrosStore.Load().Macros.Length==macroCount+1 && !macros.Playing &&
                    !macros.Library.Bindings.Any(b=>b.MacroId==macros.Library.Macros[^1].Id),"Imported macro stored and inactive");
                var manual=new UniversalMouseProfile(Guid.NewGuid(),"Manual",new("Demo","1"))
                    {Levels=[600,750],ActiveStage=1};
                migration.Open(new("Demo",new(1,[manual],[]),[]));
                migration.Capture();
                migration.Step=6;
                Check(vm.Demo && await migration.Save(),"Demo migration prepared");
                vm.Navigate(Section.Migration);
                async Task SimulateReview(string? caption)
                {
                    bool modalSeen=false;
                    var pump=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
                    pump.Tick+=(_,_)=>{
                        var modal=window.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible);
                        if(modal==null)return;
                        pump.Stop();
                        modalSeen=true;
                        if(caption==null)modal.Close();
                        else Elements<Button>(modal).Single(b=>b.Content as string==caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    pump.Start();
                    Click("Применить…");
                    while(migration.Busy)await Task.Delay(20);
                    pump.Stop();
                    Check(modalSeen,"Explicit migration confirmation");
                }
                var initialDpi=vm.Device.Settings!.Dpi;
                await SimulateReview(null);
                Check(vm.Device.Settings.Dpi==initialDpi && migration.Step==7,"Cancel migration write");
                await SimulateReview("Применить");
                Check(vm.Device.Settings.Dpi==750 && migration.Step==8 && migration.Applied.Count>0,"Verified demo write");
                string reportPath=Path.Combine(data,"report.json");
                PortableFormat.SaveReport(reportPath,migration.Report(migration.Result!));
                Check(File.ReadAllText(reportPath).Contains("750"),"Export migration report");
                vm.Commit(vm.State with {AutoSwitch=false,MinimizeToTray=true});
                window.Close();
                Check(!window.IsVisible,"Minimize to tray");
                window.Restore();
                Check(window.IsVisible,"Restore");
                vm.Commit(vm.State with {MinimizeToTray=false});
            }
            catch(Exception e) { Console.WriteLine(e); errors++; }
            finally
            {
                while (vm.Busy || macros.Busy) await Task.Delay(20);
                macros.Editor.Load(null);
                vm.Edit(vm.State.Active.Settings.Copy());
                vm.Commit(vm.State with {MinimizeToTray=false});
                window.Close();
            }
        },DispatcherPriority.ApplicationIdle);
        app.Run();
        Environment.ExitCode=errors;
    }

    sealed class FakeForeground : IActiveApplicationService
    {
        public string? Path {get;set;}
        public string? GetForegroundExecutable()=>Path;
    }

    sealed class TestInput : IMacroInput
    {
        public nint TargetWindow => 1;
        public void Send(MacroAction action)=>throw new InvalidOperationException("Unexpected input");
    }
}
