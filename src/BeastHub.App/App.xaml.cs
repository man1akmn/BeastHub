using Microsoft.Extensions.DependencyInjection;

namespace BeastHub.App;

public partial class App : Application
{
    Mutex? singleton;
    EventWaitHandle? activate;
    RegisteredWaitHandle? listener;
    ServiceProvider? services;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        singleton = new Mutex(true, @"Local\BeastHub.0d315059",out var first);
        activate = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\BeastHub.Show.0d315059");
        if (!first)
        {
            activate.Set();
            singleton.Dispose();
            singleton = null;
            Shutdown();
            return;
        }
        try
        {
            var demo = e.Args.Contains("--demo",StringComparer.OrdinalIgnoreCase);
            var startHidden = e.Args.Contains("--tray",StringComparer.OrdinalIgnoreCase);
            var directory=PreviewData.Prepare(demo);
            services = new ServiceCollection()
                .AddSingleton<IMouseDevice>(_=>demo ? new MockMouseDevice() : new BeastXMaxDevice())
                .AddSingleton<ISettingsStorage>(_=>new JsonSettingsStorage(directory,demo))
                .AddSingleton<IActiveApplicationService, ActiveApplicationService>()
                .AddSingleton<IProfileService, ProfileService>()
                .AddSingleton<LocalDiagnostics>()
                .AddSingleton<HubViewModel>()
                .AddSingleton<IMacroRepository>(_=>new MacroStorageService(directory,demo))
                .AddSingleton<IMacroBindingService,MacroBindingService>()
                .AddSingleton(TimeProvider.System)
                .AddSingleton<IMacroRecorder,MacroRecorderService>()
                .AddSingleton<IMacroInput,WindowsMacroInput>()
                .AddSingleton<IMacroPlayer,MacroPlaybackService>()
                .AddSingleton<MacroTriggerService>()
                .AddSingleton<MacrosViewModel>()
                .AddSingleton(sp => new MainWindow(sp.GetRequiredService<HubViewModel>(),sp.GetRequiredService<MacrosViewModel>(),startHidden))
                .BuildServiceProvider();
            var shell = services.GetRequiredService<MainWindow>();
            MainWindow = shell;
            listener = ThreadPool.RegisterWaitForSingleObject(activate,(_,_)=> Dispatcher.InvokeAsync(shell.Restore),null,-1,false);
            if (startHidden) shell.StartInTray();
            else shell.Show();
        }
        catch (Exception ex)
        {
            new LocalDiagnostics().Log("startup.failed",ex);
            Resources.Source ??= new Uri("pack://application:,,,/BeastHub;component/Themes/Graphite.xaml");
            HubDialog.Info(null,"Не удалось запустить Beast Hub. Проверьте доступ и версию файлов в %LocalAppData%\\BeastHub.\nBeast Hub could not start. Check local storage access and file versions.",
                "Beast Hub");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        activate?.Dispose();
        services?.Dispose();
        singleton?.ReleaseMutex();
        singleton?.Dispose();
        base.OnExit(e);
    }
}
