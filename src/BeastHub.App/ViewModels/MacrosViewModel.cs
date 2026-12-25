using CommunityToolkit.Mvvm.ComponentModel;

namespace BeastHub.App;

/// <summary>Owns the independent macro library, recording lifetime and the single playback session.</summary>
public sealed class MacrosViewModel : ObservableObject, IDisposable
{
    readonly HubViewModel hub;
    readonly IMacroRepository repository;
    readonly IMacroBindingService bindings;
    readonly IMacroPlayer player;
    readonly MacroTriggerService triggers;
    readonly IActiveApplicationService foreground;
    readonly MacroTriggerGate gate = new();
    readonly LocalDiagnostics log;
    CancellationTokenSource? run;
    Guid active;
    DeviceState? lastDevice;
    nint handle;
    bool closed, detached, loadingFailed;
    public MacroLibrary Library { get; private set; } = MacroLibrary.Empty;
    public MacroEditorViewModel Editor { get; } = new();
    public IMacroRecorder Recorder { get; }
    public bool Playing => run!=null;
    public bool Testing { get; private set; }
    public int Countdown { get; private set; }
    public bool Demo => hub.Demo;
    public bool Busy { get; private set; }
    public bool ShortcutOk { get; private set; }
    public bool MouseOk { get; private set; }
    public string Search { get; set; } = "";
    public int BindingButton { get; set; } = 3;
    public Guid BindingProfile { get; set; }
    public AppState State => hub.State;
    public string T(string ru,string en) => hub.T(ru,en);
    public event Action? Changed;
    public event Action? EndRecording;
    public event Action? ConnectionLost;
    public string ButtonName(int i) => T(new[]{"Левая","Правая","Колесо","Назад","Вперёд"}[i],
        new[]{"Left","Right","Middle","Back","Forward"}[i]);
    public string ModeName(MacroPlaybackMode mode) => T(new[]{"Один раз","Удержание","Переключатель","По счётчику"}[(int)mode],
        new[]{"No repeat","While holding","Toggle","Fixed repeat"}[(int)mode]);
    public string ActionName(MacroActionType type) => T(
        new[]{"Нажать клавишу","Отпустить клавишу","Нажать кнопку","Отпустить кнопку","Прокрутка","Задержка","Движение"}[(int)type],
        new[]{"Key down","Key up","Mouse down","Mouse up","Mouse wheel","Delay","Mouse move"}[(int)type]);
    public void Error(string ru,string en)=>hub.Message(T(ru,en),true);

    public MacrosViewModel(HubViewModel hub,IMacroRepository repository,IMacroBindingService bindings,
        IMacroPlayer player, IMacroRecorder recorder,MacroTriggerService triggers,IActiveApplicationService foreground,LocalDiagnostics log)
    {
        this.hub=hub; this.repository=repository; this.bindings=bindings; this.player=player;
        this.triggers=triggers; this.foreground=foreground; this.log=log;
        Recorder=recorder;
        active=BindingProfile=State.ActiveId;
        try
        {
            Library=bindings.Prune(repository.Load(),State.Profiles.Select(p=>p.Id));
            Editor.Load(Library.Macros.FirstOrDefault());
        }
        catch(Exception ex) { log.Log("macro.load",ex); loadingFailed=true; }
        triggers.Button+=PhysicalButton;
        triggers.StopRequested+=Stop;
        triggers.Disconnected+=Disconnect;
        hub.Changed+=Sync;
    }

    public void Attach(nint window)
    {
        handle=window;
        Sync(false);
        if(loadingFailed) Error("Библиотека макросов недоступна. Проверьте версию файла и права.",
            "Macro library unavailable. Check file version and permissions.");
        else if(repository.Recovered) Error("Библиотека макросов восстановлена. Проверьте назначения.",
            "Macro library recovered. Review assignments.");
    }

    public void Process(int message,nint w,nint l)
    {
        if(closed) return;
        if(message==0x218 && w==4) Disconnect();
        if(message==0x219 && w==0x8004 && Playing) Stop();
        triggers.Process(message,w,l);
    }

    void Disconnect()
    {
        detached=true;
        MouseOk=false;
        Stop();
        ConnectionLost?.Invoke();
    }

    bool measuring;
    internal void MeasureMouse(bool enabled)
    {
        measuring=enabled;
        if(enabled)Stop();
        Sync(false);
    }

    void Sync(bool full)
    {
        if(closed || handle==0) return;
        bool profileChange=active!=State.ActiveId;
        if(profileChange || hub.Writing || lastDevice?.Status==DeviceStatus.Ready &&
            (!hub.Connected || hub.Device.Connection!=lastDevice.Connection)) Stop();
        if(!ReferenceEquals(lastDevice,hub.Device))
        {
            detached=false;
            lastDevice=hub.Device;
        }
        if(profileChange || !State.Profiles.Any(p=>p.Id==BindingProfile)) BindingProfile=State.ActiveId;
        active=State.ActiveId;
        if(full && !Busy)
        {
            var clean=bindings.Prune(Library,State.Profiles.Select(p=>p.Id));
            if(!ReferenceEquals(clean,Library)) _=Persist(clean);
        }
        bool configured=!hub.Demo && Library.Bindings.Any(b=>b.ProfileId==active);
        var previous=(ShortcutOk,MouseOk);
        if(configured || Playing || hub.Page==Section.Macros || Recorder.IsRecording)
            ShortcutOk=triggers.SetHotkey(handle,Library.StopShortcut);
        else { triggers.ClearHotkey(); ShortcutOk=false; }
        bool enable=!measuring && ShortcutOk && (configured && hub.Device.Readable.HasFlag(Features.Buttons) || Testing && !hub.Demo)
            && !detached && hub.Connected && !hub.Writing;
        MouseOk=triggers.SetMouse(handle,enable?hub.Device.Connection:Link.Disconnected) && enable;
        if(previous.MouseOk && !MouseOk && Playing) Stop();
        if(previous!=(ShortcutOk,MouseOk) && !full) Changed?.Invoke();
    }

    public Macro? Bound(Guid profile,int button) => bindings.Resolve(Library,profile,button);
    public bool StandardButton(int button) => hub.Device.Readable.HasFlag(Features.Buttons) &&
        (hub.Device.Settings?.Buttons??MouseSettings.StandardButtons)[button]==MouseSettings.StandardButtons[button];

    void PhysicalButton(int button,bool down)
    {
        if(measuring || !MouseOk || Testing || Recorder.IsRecording || Busy && down || closed) return;
        var macro=Bound(active,button);
        if(down && !Playing && (macro==null || !StandardButton(button) || foreground.GetForegroundExecutable()==null)) return;
        switch(gate.Button(button,down,macro,Playing))
        {
            case MacroTriggerGate.Decision.Start: _=Play(macro!,false); break;
            case MacroTriggerGate.Decision.Stop: Stop(); break;
        }
    }

    public void Stop()
    {
        gate.Reset();
        run?.Cancel();
        player.Stop();
        if(Recorder.IsRecording) EndRecording?.Invoke();
    }

    public async Task Test()
    {
        if(Playing || Busy || Recorder.IsRecording) return;
        try
        {
            var macro=Editor.Snapshot();
            if(macro.Actions.Length==0) throw new ArgumentException();
            await Play(macro with { Mode=MacroPlaybackMode.NoRepeat },true);
        }
        catch(ArgumentException) { Invalid(); }
    }

    async Task Play(Macro macro,bool test)
    {
        if(Playing || !ShortcutOk || closed) return;
        using var source=new CancellationTokenSource();
        run=source;
        Testing=test;
        Sync(false);
        Changed?.Invoke();
        try
        {
            if(test)
            {
                for(Countdown=3;Countdown>0;Countdown--)
                {
                    Changed?.Invoke();
                    await Task.Delay(1000,source.Token);
                }
                if(foreground.GetForegroundExecutable()==null)
                {
                    Error("Перейдите в другое окно за три секунды. Тест отменён.",
                        "Switch to another window within three seconds. Test cancelled.");
                    return;
                }
                Changed?.Invoke();
            }
            await player.PlayAsync(macro,source.Token);
        }
        catch(OperationCanceledException) when(source.IsCancellationRequested) { }
        catch(Exception ex)
        {
            log.Log("macro.play",ex);
            Error("Воспроизведение остановлено. Проверьте активное окно, зажатые клавиши и ограничения Windows.",
                "Playback stopped. Check window focus, held inputs and Windows restrictions.");
        }
        finally
        {
            gate.Completed();
            run=null;
            Countdown=0;
            Testing=false;
            if(!closed) { Sync(false); Changed?.Invoke(); }
        }
    }

    public bool StartRecording()
    {
        if(Playing || Busy || Editor.Count>=MacroValidator.MaxActions || Editor.Source==null) return false;
        Recorder.Start(Editor.Movement,MacroValidator.MaxActions-Editor.Count);
        return true;
    }

    public void FinishRecording(bool accept)
    {
        if(accept) Editor.Append(Recorder.Stop());
        else Recorder.Cancel();
    }

    public void Select(Macro? macro)
    {
        LoadEditor(macro);
        Changed?.Invoke();
    }

    void LoadEditor(Macro? macro)
    {
        Editor.Load(macro);
        var binding=Library.Bindings.FirstOrDefault(b=>b.MacroId==macro?.Id && b.ProfileId==active);
        BindingProfile=active;
        BindingButton=binding?.ButtonIndex??3;
    }

    public async Task Create(bool duplicate)
    {
        var now=DateTimeOffset.UtcNow;
        var source=duplicate?Editor.Source:null;
        var macro=source==null?new Macro(Guid.NewGuid(),T("Новый макрос","New macro"),now,now,[]):
            source with { Id=Guid.NewGuid(),CreatedUtc=now,ModifiedUtc=now,Actions=[..source.Actions] };
        await Add(macro);
    }

    async Task Add(Macro macro)
    {
        string name=macro.Name;
        for(int i=2; Library.Macros.Any(m=>m.Name.Equals(name,StringComparison.OrdinalIgnoreCase)); i++)
        {
            var suffix=" ("+i+")";
            int end=Math.Min(macro.Name.Length,MacroValidator.MaxNameLength-suffix.Length);
            if(char.IsHighSurrogate(macro.Name[end-1])) end--;
            name=macro.Name[..end].TrimEnd()+suffix;
        }
        macro=macro with {Name=name};
        await Persist(Library with { Macros=[.. Library.Macros,macro] },()=>
        {
            Search="";
            LoadEditor(macro);
        });
    }

    public async Task Delete()
    {
        if(Editor.Source is { } macro)
            await Persist(bindings.RemoveMacro(Library,macro.Id),()=>LoadEditor(Library.Macros.FirstOrDefault()));
    }

    public async Task Import(string path)
    {
        if(Busy) return;
        Stop();
        Busy=true;
        Changed?.Invoke();
        try
        {
            var item=await Task.Run(()=>repository.Import(path));
            Busy=false;
            await Add(item);
        }
        catch(Exception ex) { Failure(ex); }
        finally { Busy=false; Changed?.Invoke(); }
    }

    public async Task Export(string path)
    {
        if(Busy || Editor.Source is not { } item) return;
        Stop();
        Busy=true;
        Changed?.Invoke();
        try { await Task.Run(()=>repository.Export(path,item)); hub.Message(T("Макрос экспортирован","Macro exported")); }
        catch(Exception ex) { Failure(ex); }
        finally { Busy=false; Changed?.Invoke(); }
    }

    public async Task Save()
    {
        try
        {
            var item=Editor.Snapshot();
            var updated=Library with {Macros=Library.Macros.Select(m=>m.Id==item.Id?item:m).ToArray()};
            if(await Persist(updated,()=>Editor.Load(item)))
                hub.Message(T("Макрос сохранён","Macro saved"));
        }
        catch(ArgumentException) { Invalid(); }
    }

    public async Task Bind(Guid profile,int button,Guid? id)
    {
        if(!State.Profiles.Any(p=>p.Id==profile)) return;
        try
        {
            var next=bindings.Bind(Library,profile,button,id);
            hub.EnsureProfileIds();
            if(await Persist(next))
                hub.Message(id==null?T("Назначение снято","Binding removed"):T("Назначение сохранено","Binding saved"));
        }
        catch(ArgumentException) { Invalid(); }
        catch(Exception ex) { Failure(ex); }
    }

    public async Task Shortcut(string shortcut)
    {
        if(!triggers.SetHotkey(handle,shortcut))
        {
            Error("Комбинация занята. Выберите другую.","Shortcut in use. Choose another.");
            return;
        }
        if(!await Persist(Library with { StopShortcut=shortcut })) Sync(false);
    }

    internal async Task<bool> ImportBatch(MigrationResult next)
    {
        bool saveMacros=!ReferenceEquals(next.Library,Library);
        if(next.Included==0)return false;
        if(closed || Busy || hub.Writing || (saveMacros && loadingFailed))
        {
            Error("Сохранение недоступно","Saving unavailable");
            return false;
        }
        var original=Library;
        var state=State;
        Stop();
        Busy=true;
        Changed?.Invoke();
        try
        {
            if(saveMacros)await Task.Run(()=>repository.Save(next.Library));
            try
            {
                if(closed || hub.Writing || !ReferenceEquals(state,State))throw new InvalidOperationException();
                if(!ReferenceEquals(next.State,state))hub.Commit(next.State);
            }
            catch
            {
                if(saveMacros)await Task.Run(()=>repository.Save(original));
                throw;
            }
            if(saveMacros)
            {
                Library=next.Library;
                if(!Editor.Dirty)LoadEditor(Library.Macros[^1]);
            }
            return true;
        }
        catch(ArgumentException) { Error("Проверьте размер библиотеки и профили.","Check the library size and profiles."); }
        catch(Exception ex)
        {
            log.Log("launcher.save",ex);
            Error("Не удалось сохранить импорт. Проверьте доступ к файлам и свободное место.",
                "Could not save the import. Check file access and available storage.");
        }
        finally { Busy=false; Sync(false); Changed?.Invoke(); }
        return false;
    }

    async Task<bool> Persist(MacroLibrary library,Action? applied=null)
    {
        if(Busy || closed || loadingFailed)
        {
            Error("Сохранение недоступно","Saving unavailable");
            return false;
        }
        Stop();
        Busy=true;
        Changed?.Invoke();
        try
        {
            await Task.Run(()=>repository.Save(library));
            Library=library;
            applied?.Invoke();
            return true;
        }
        catch(ArgumentException) { Invalid(); }
        catch(Exception ex) { Failure(ex); }
        finally { Busy=false; Sync(false); Changed?.Invoke(); }
        return false;
    }

    public void Invalid() => Error("Проверьте имя, числа, пары нажатий и отпусканий. Назначенный макрос не может быть пустым.",
        "Check the name, numbers and down/up order. An assigned macro cannot be empty.");
    void Failure(Exception ex)
    {
        log.Log("macro.file",ex);
        Error("Не удалось прочитать или сохранить макрос. Проверьте формат, размер файла и доступ.",
            "Unable to load or save macro. Check file format, size and permissions.");
    }

    public void Dispose()
    {
        if(closed) return;
        closed=true;
        hub.Changed-=Sync;
        Stop();
        Recorder.Cancel();
        triggers.Dispose();
    }
}
