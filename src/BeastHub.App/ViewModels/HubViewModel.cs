using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BeastHub.App;

public enum Section { Overview, Sensitivity, Performance, Buttons, Macros, Profiles, Settings, Migration, Tests }

public sealed partial class HubViewModel : ObservableObject, IDisposable
{
    readonly IMouseDevice mouse;
    readonly ISettingsStorage storage;
    readonly IActiveApplicationService foreground;
    readonly LocalDiagnostics log;
    readonly CancellationTokenSource stop = new();
    public IProfileService Profiles { get; }
    public bool Demo => mouse is MockMouseDevice;
    public Visibility DemoVisibility => Demo ? Visibility.Visible : Visibility.Collapsed;
    public AppState State { get; private set; }
    public MouseSettings Draft { get; private set; }
    public DeviceState Device { get; private set; } = DeviceState.Offline;
    public bool Busy { get; private set; }
    public bool Writing { get; private set; }
    public bool Recovered => storage.Recovered;
    public bool Dirty => SettingsMerge.Differences(Draft, State.Active.Settings) != Features.None;
    public event Action<bool>? Changed;
    public event Action<string,bool>? Notice;
    public event Action<string>? Notify;
    public Section Page { get; private set; }
    bool low, firstRead, demoLoaded;
    string? lastForeground;
    public string T(string ru, string en) => State.Language == "ru" ? ru : en;
    public string Label(Section section) => T(
        new[] { "Обзор", "Чувствительность", "Производительность", "Кнопки", "Макросы", "Профили", "Настройки", "Перенос настроек", "Тесты мыши" }[(int)section],
        section==Section.Migration?"Migration Center":section==Section.Tests?"Mouse tests":section.ToString());
    public string Heading => Label(Page);
    public string Unknown => T("Недоступно", "Unavailable");
    public string Hz => T("Гц","Hz");
    public bool Connected => Device.Status == DeviceStatus.Ready;
    public string Status => Device.Status switch
    {
        DeviceStatus.Ready => T("Подключено","Connected"),
        DeviceStatus.Sleeping => T("Нет связи с мышью","Mouse asleep or off"),
        DeviceStatus.Busy => T("Устройство занято","Device busy"),
        DeviceStatus.Unsupported => T("Нет поддержки","Unsupported"),
        DeviceStatus.Error => T("Ошибка чтения","Read error"),
        DeviceStatus.Timeout => T("Нет ответа","Timed out"),
        DeviceStatus.Unconfirmed => T("Не подтверждено","Unconfirmed"),
        _ => T("Не подключено","Disconnected")
    };
    public string Hint => Device.Status switch
    {
        DeviceStatus.Sleeping => T("Включите мышь и пошевелите ей. Ресивер подключён.", "Wake or switch on the mouse. Receiver detected."),
        DeviceStatus.Busy => T("Закройте приложение WLMOUSE или вкладку Web Hub и повторите.", "Close the WLMOUSE app or Web Hub tab and retry."),
        DeviceStatus.Unsupported => T("Неизвестный ресивер или версия прошивки. Запись отключена.", "Unsupported receiver or firmware. Writes disabled."),
        DeviceStatus.Offline => T("Подключите кабель USB или ресивер Beast Max 8K.", "Connect the USB cable or Beast Max 8K receiver."),
        _ => T("Проверьте подключение и повторите чтение.", "Check the connection and try reading again.")
    };
    public string Connection => Device.Connection switch
    {
        Link.Wired => T("Кабель USB", "USB cable"),
        Link.Wireless => T("Ресивер 2,4 ГГц", "Wireless 2.4 GHz"),
        _ => Unknown
    };

    public HubViewModel(IMouseDevice mouse, ISettingsStorage storage, IActiveApplicationService foreground,
        IProfileService profiles, LocalDiagnostics log)
    {
        this.mouse = mouse;
        this.storage = storage;
        this.foreground = foreground;
        this.log = log;
        Profiles = profiles;
        firstRead = !Demo && !storage.HasState;
        State = storage.Load();
        firstRead &= !storage.Recovered;
        if (!Demo) State = State with { StartWithWindows = WindowsStartup.IsEnabled() };
        Draft = State.Active.Settings.Copy();
    }

    bool followDpi;
    public MouseSettings? LiveDpi { get; private set; }

    void SyncDpi()
    {
        LiveDpi=followDpi && Connected && Device.Readable.HasFlag(Features.Dpi) && Device.Settings is {} current
            ? SettingsMerge.Combine(Draft,current,Features.Dpi).Copy() : null;
    }

    [RelayCommand]
    public void Navigate(Section section)
    {
        Page = section;
        followDpi=section==Section.Sensitivity;
        SyncDpi();
        Changed?.Invoke(true);
        OnPropertyChanged(nameof(Heading));
    }

    public void Edit(MouseSettings next, bool redraw = true)
    {
        followDpi=false;
        LiveDpi=null;
        Draft = next;
        if (redraw) Changed?.Invoke(true);
    }

    public void Message(string text, bool error = false) => Notice?.Invoke(text,error);
    public void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { Fail(ex); }
    }

    void Fail(Exception ex)
    {
        log.Log("operation.failed",ex);
        Message(ex switch
        {
            ArgumentException => T("Проверьте значения, уникальность имени и пути к приложению.", "Check values and use a unique profile name and executable."),
            InvalidDataException => T("Повреждённый или несовместимый файл.", "Corrupt or incompatible file."),
            UnauthorizedAccessException => T("Отказано в доступе. Проверьте права и закройте WLMOUSE Hub.", "Access denied. Check permissions and close WLMOUSE Hub."),
            _ => T("Не удалось выполнить операцию. Проверьте доступ и подключение.", "Operation failed. Check access and connection.")
        }, true);
    }

    public void Commit(AppState next, bool reload = false)
    {
        if (Writing || ReferenceEquals(next, State)) return;
        var activeChanged = State.ActiveId != next.ActiveId;
        if (activeChanged && Dirty && !reload)
        {
            Message(T("Сначала сохраните или отмените правки профиля.", "Save or discard profile edits first."),true);
            return;
        }
        var startup = State.StartWithWindows != next.StartWithWindows && !Demo;
        if (startup) WindowsStartup.SetEnabled(next.StartWithWindows);
        try { storage.Save(next); }
        catch
        {
            if (startup) WindowsStartup.SetEnabled(State.StartWithWindows);
            throw;
        }
        firstRead = false;
        if (State.AutoSwitch != next.AutoSwitch || activeChanged || State.DefaultId != next.DefaultId ||
            !State.Profiles.Where(p=>p.Executable!=null).Select(p=>(p.Id,p.Executable)).SequenceEqual(next.Profiles.Where(p=>p.Executable!=null).Select(p=>(p.Id,p.Executable)))) lastForeground = null;
        State = next;
        if (reload || activeChanged) Draft = next.Active.Settings.Copy();
        SyncDpi();
        OnPropertyChanged(nameof(Heading));
        Changed?.Invoke(true);
        if (Demo && (reload || activeChanged)) _ = SyncDemo();
    }

    async Task SyncDemo()
    {
        try { Accept(await mouse.ApplyAsync(State.Active.Settings, Features.All, stop.Token)); }
        catch (Exception ex) { Fail(ex); }
    }

    public void SaveDraft()
    {
        Commit(Profiles.Update(State, State.Active with { Settings = LiveDpi ?? Draft }),true);
        Message(T("Профиль сохранён","Profile saved"));
    }

    // A first-run profile can exist only in memory until a device is detected.
    // Persist its ID before referring to it from the independent macro library.
    public void EnsureProfileIds()
    {
        if (!storage.HasState) storage.Save(State);
    }

    public void Capture()
    {
        if (Device.Settings == null) return;
        Edit(SettingsMerge.Combine(Draft,Device.Settings,Device.Readable).Copy());
        Message(T("Значения считаны в редактор профиля.", "Device settings copied to the editor."));
    }

    public void Import(string path) => Commit(Profiles.Import(State,storage.Import(path)));
    public void Export(string path, GameProfile profile) => storage.Export(path,profile);
    public void Diagnostics(string path) => log.Export(path);
    public void Reset() => Commit(AppState.Create(Demo), true);

    void Accept(DeviceState result)
    {
        Device = result;
        SyncDpi();
        if (result.Battery is int pct)
        {
            if (pct > State.BatteryThreshold + 3 || result.Charging == true) low = false;
            else if (!low && pct <= State.BatteryThreshold && State.Notifications)
            {
                low = true;
                Notify?.Invoke(T($"Заряд мыши {pct}%", $"Mouse battery at {pct}%"));
            }
        }
        Changed?.Invoke(followDpi);
    }

    public async Task Refresh()
    {
        if (Busy || stop.IsCancellationRequested) return;
        Busy = true;
        Changed?.Invoke(false);
        try
        {
            if (Demo && !demoLoaded)
            {
                await mouse.ApplyAsync(State.Active.Settings, Features.All, stop.Token);
                demoLoaded = true;
            }
            var result = await Task.Run(() => mouse.ReadAsync(stop.Token), stop.Token);
            if (stop.IsCancellationRequested) return;
            Accept(result);
            if (firstRead && Connected && result.Settings != null && !Dirty && Page == Section.Overview)
            {
                var settings = SettingsMerge.Combine(Draft,result.Settings,result.Readable);
                Commit(Profiles.Update(State, State.Active with { Settings = settings }),true);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { Fail(ex); }
        finally { Busy = false; Changed?.Invoke(false); }
    }

    public Features Changes(Features mask) => Device.Settings == null ? Features.None :
        SettingsMerge.Differences(Device.Settings, Draft) & mask &
        (Draft.DpiColors == null ? ~Features.DpiColors : Features.All);

    public bool Allowed(Features changes) => Connected && changes != Features.None &&
        (Device.Readable & Device.Writable & changes) == changes &&
        (!changes.HasFlag(Features.Polling) || Device.Rates?.Contains(Draft.PollingRate) == true) &&
        (!changes.HasFlag(Features.Dpi) || Draft.YStages == null || Device.Writable.HasFlag(Features.SeparateAxes));

    public Task<bool> Apply(Features mask)=>Write(Draft,Changes(mask));

    internal Task<bool> ApplyMigration(MouseSettings desired,Features selected,DeviceCapabilities expected)
    {
        if(!expected.Matches(Device) || (selected & ~expected.Available)!=0)return Task.FromResult(false);
        var changes=SettingsMerge.Differences(Device.Settings!,desired) & selected;
        return Write(desired,changes);
    }

    async Task<bool> Write(MouseSettings desired,Features changes)
    {
        if (Busy || stop.IsCancellationRequested) return false;
        if (!Connected || Device.Settings==null || (Device.Readable & Device.Writable & changes)!=changes ||
            changes.HasFlag(Features.Polling) && Device.Rates?.Contains(desired.PollingRate)!=true ||
            changes.HasFlag(Features.Dpi) && desired.YStages!=null && !Device.Writable.HasFlag(Features.SeparateAxes) ||
            changes==Features.None)
        {
            if (changes != Features.None || !Connected)
                Message(T("Не применено. Проверьте возможности устройства.", "Not applied. Check device capabilities."),true);
            return Connected && Device.Settings != null && changes == Features.None;
        }
        var target = SettingsMerge.Combine(Device.Settings,desired,changes).Copy();
        bool reread = false;
        try
        {
            ProfileValidator.Validate(target);
            Busy = Writing = true;
            Changed?.Invoke(false);
            var result = await Task.Run(() => mouse.ApplyAsync(target,changes,stop.Token));
            Accept(result);
            if (!Connected || result.Settings == null || (result.Readable & changes) != changes ||
                (SettingsMerge.Differences(result.Settings,target) & changes) != 0)
                throw new IOException("Unconfirmed");
            Message(T("Настройки подтверждены мышью", "Settings confirmed by the mouse"));
        }
        catch (Exception ex)
        {
            log.Log("device.apply.failed",ex);
            var msg = T("Изменения не подтверждены. Проверьте значения на вкладке «Обзор».",
                "Changes not confirmed. Check the Overview page.");
            Message(msg,true);
            reread = true;
        }
        finally { Writing = Busy = false; Changed?.Invoke(false); }
        if (reread) await Refresh();
        return !reread;
    }

    public async Task ForegroundTick()
    {
        if (!State.AutoSwitch || Dirty || Busy || stop.IsCancellationRequested) return;
        try
        {
            var executable = foreground.GetForegroundExecutable();
            if (executable == null || string.Equals(executable,lastForeground,StringComparison.OrdinalIgnoreCase)) return;
            lastForeground = executable;
            var next = Profiles.SwitchFor(State,executable);
            if (ReferenceEquals(next,State)) return;
            Commit(next);
            lastForeground = executable;
            bool applied = Demo || await Apply(Features.All);
            if (State.Notifications) Notify?.Invoke((applied ? T("Профиль • ","Profile • ") :
                T("Запись не подтверждена • ","Device change not confirmed • ")) + State.Active.Name);
        }
        catch (Exception ex) { Fail(ex); }
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
