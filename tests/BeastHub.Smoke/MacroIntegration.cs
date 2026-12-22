using System.Collections.Concurrent;
using System.IO;
using BeastHub.App;
using BeastHub.Core;
using BeastHub.Infrastructure;
using static BeastHub.Core.MacroActionType;

internal static class MacroIntegration
{
    const int Receiver = 42;
    const int WmInput = 0xff, WmHotkey = 0x312, WmInputDeviceChange = 0xfe;

    // Both ends are isolated. Only the production dispatcher, storage and player run.
    internal static async Task Run(Action<bool,string> check)
    {
        var path = Directory.CreateTempSubdirectory("BeastHub-integration-").FullName;
        var log = new LocalDiagnostics(path);
        var io = new FakeIo();
        using var mouse = new FakeMouse();
        using var hub = new HubViewModel(mouse, new JsonSettingsStorage(path), io, new ProfileService(), log);
        var profile = hub.State.ActiveId;
        var repo = new MacroStorageService(path);
        var now = DateTimeOffset.UtcNow;
        var hold = new Macro(Guid.NewGuid(), "Hold", now, now,
            [new(KeyDown,65),new(MouseDown,0),new(Delay,60000)], MacroPlaybackMode.RepeatWhileHolding);
        var toggle = hold with { Id = Guid.NewGuid(), Name = "Toggle", Mode = MacroPlaybackMode.Toggle };
        repo.Save(new([hold,toggle],[new(profile,3,hold.Id),new(profile,4,toggle.Id)]));
        using var player = new MacroPlaybackService(io);
        using var vm = new MacrosViewModel(hub, repo, new MacroBindingService(), player,
            new MacroRecorderService(TimeProvider.System), new MacroTriggerService(io), io, log);
        vm.Attach(1);
        await hub.Refresh();
        check(vm.MouseOk && vm.ShortcutOk, "Ready A880 enables software bindings");

        void Button(int flags) => vm.Process(WmInput,1,flags);
        async Task Begin(int down)
        {
            io.Output.Clear();
            io.Pressed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Button(down);
            await io.Pressed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        async Task Released(string name)
        {
            using var timeout = new CancellationTokenSource(3000);
            while (vm.Playing) await Task.Delay(10,timeout.Token);
            check(!player.IsPlaying && io.Output.SequenceEqual(
                [new MacroAction(KeyDown,65),new(MouseDown,0),new(MouseUp,0),new(KeyUp,65)]), name);
        }

        await Begin(0x40);
        Button(0x80);
        await Released("Hold releases on button-up");
        await Begin(0x100);
        Button(0x200);
        check(vm.Playing && player.IsPlaying, "Toggle survives button-up");
        Button(0x100);
        await Released("Toggle releases on second press");
        await Begin(0x40);
        vm.Process(WmHotkey,io.Hotkey,0);
        await Released("Emergency hotkey releases keyboard and mouse");
        await Begin(0x40);
        vm.Process(WmInputDeviceChange,2,Receiver);
        await Released("Receiver removal releases keyboard and mouse");
        Button(0x40);
        check(!vm.MouseOk && !vm.Playing, "Disconnected receiver cannot restart playback");
        await hub.Refresh();
        await Begin(0x40);
        hub.Commit(hub.Profiles.Create(hub.State,"Other"));
        await Released("Profile switch after reconnection releases keyboard and mouse");
        Button(0x40);
        check(!vm.MouseOk && !vm.Playing, "Unbound profile cannot restart playback");
    }

    sealed class FakeMouse : IMouseDevice
    {
        public Task<DeviceState> ReadAsync(CancellationToken token) => Task.FromResult(
            new DeviceState(Link.Wireless,DeviceStatus.Ready,Settings:MouseSettings.Default,Readable:Features.All));
        public Task<DeviceState> ApplyAsync(MouseSettings settings, Features changes, CancellationToken token) =>
            throw new InvalidOperationException("Hardware write attempted by software bindings.");
        public void Dispose() { }
    }

    sealed class FakeIo : IMacroTriggerNative, IMacroInput, IActiveApplicationService
    {
        public readonly ConcurrentQueue<MacroAction> Output = new();
        public TaskCompletionSource Pressed = new();
        public nint TargetWindow => 111;
        public int Hotkey { get; private set; }
        public string GetForegroundExecutable() => @"C:\Games\Example.exe";
        public void Send(MacroAction action)
        {
            Output.Enqueue(action);
            if (action.Type == MouseDown) Pressed.TrySetResult();
        }
        public bool RegisterShortcut(nint hwnd, int id, uint modifiers, uint key) { Hotkey=id; return true; }
        public bool UnregisterShortcut(nint hwnd, int id) => true;
        public bool RegisterMouse(nint hwnd, uint flags) => true;
        public IEnumerable<nint> MouseHandles() => [Receiver];
        public string DeviceName(nint device) => @"\\?\HID#VID_36A7&PID_A880&MI_00#TEST";
        public bool ReadMouse(nint rawInput, out RawMouseReport report)
        {
            report=default;
            report.Header.Size=RawMouseReport.ByteCount;
            report.Header.Device=Receiver;
            report.Mouse.ButtonFlags=(ushort)rawInput;
            return true;
        }
    }
}
