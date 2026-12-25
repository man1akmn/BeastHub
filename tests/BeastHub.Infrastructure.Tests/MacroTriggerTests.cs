using System.Runtime.InteropServices;
using BeastHub.Core;

namespace BeastHub.Infrastructure.Tests;

public sealed class MacroTriggerTests
{
    private const int WmInput = 0xff, WmDeviceChange = 0xfe, WmHotkey = 0x312;
    private const string Receiver = @"\\?\HID#VID_36A7&PID_A880&MI_00#example";
    private const string Cable = @"\\?\hid#vid_36a7&pid_a881&mi_00#example";
    private const int Window = 101;
    private const int Mouse = 202;

    [Fact]
    public void MouseReportMatchesWin32HeaderAndUnion()
    {
        Assert.Equal(IntPtr.Size == 8 ? 24u : 16u, RawMouseReport.HeaderSize);
        Assert.Equal(RawMouseReport.HeaderSize + 24, RawMouseReport.ByteCount);
        Assert.Equal((int)RawMouseReport.HeaderSize, (int)Marshal.OffsetOf<RawMouseReport>("Mouse"));
        Assert.Equal(4, (int)Marshal.OffsetOf<RawMouseReport.MouseData>("ButtonFlags"));
        Assert.Equal(20, (int)Marshal.OffsetOf<RawMouseReport.MouseData>("Extra"));
    }

    [Theory]
    [InlineData(Link.Wireless, Receiver)]
    [InlineData(Link.Wired, Cable)]
    public void OnlyMiddleAndSideTransitionsAreRaised(Link mode, string path)
    {
        var api = new FakeApi { Name = path };
        using var service = new MacroTriggerService(api);
        Assert.True(service.SetMouse(Window, mode));
        Assert.True(service.SetMouse(Window, mode));
        Assert.Equal(((nint)Window, 0x2100u), Assert.Single(api.Registrations));
        var buttons = new List<(int, bool)>();
        service.Button += (i, pressed) => buttons.Add((i, pressed));
        api.Report.Mouse.ButtonFlags = 0x0C0F;
        service.Process(WmInput, 0, 1);
        Assert.Equal(1, api.NameReads);
        api.Report.Mouse.ButtonFlags = 0x150;
        service.Process(WmInput, 0, 1);
        api.Report.Mouse.ButtonFlags = 0x2a0;
        service.Process(WmInput, 1, 1);
        Assert.Equal([(2,true), (3,true), (4,true), (2,false), (3,false), (4,false)], buttons);
        Assert.Equal(1, api.NameReads);
    }

    [Theory]
    [InlineData(Link.Wireless, null)]
    [InlineData(Link.Wireless, Cable)]
    [InlineData(Link.Wired, Receiver)]
    [InlineData(Link.Wireless, @"\\?\HID#VID_36A7&PID_A882&MI_00#example")]
    [InlineData(Link.Wireless, @"\\?\HID#VID_36A7&PID_A880&MI_02#example")]
    [InlineData(Link.Wireless, @"\\?\HID#VID_36A7&PID_A880&MI_000#example")]
    [InlineData(Link.Wireless, @"\\?\HID#VID_0001&PID_A880&MI_00#example")]
    [InlineData(Link.Wireless, @"\\?\ROOT#VID_36A7&PID_A880&MI_00#example")]
    public void UnknownMouseOrWrongConnectionIsIgnored(Link mode, string? path)
    {
        var api = new FakeApi { Name = path };
        using var service = new MacroTriggerService(api);
        Assert.False(service.SetMouse(Window, mode));
        int calls = 0;
        service.Button += (_, _) => calls++;
        service.Process(WmInput, 1, 1);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void SyntheticEventsInvalidHeadersAndUnreadableReportsCannotStartAnotherMacro()
    {
        var api = new FakeApi();
        using var service = new MacroTriggerService(api);
        service.SetMouse(Window, Link.Wireless);
        int calls = 0;
        service.Button += (_, _) => calls++;
        api.Report.Mouse.Extra = 0x42485542;
        service.Process(WmInput, 1, 1);
        api.Report.Mouse.Extra = 0;
        api.Report.Header.Device = Mouse + 1;
        service.Process(WmInput, 1, 1);
        api.Report.Header.Device = 0;
        service.Process(WmInput, 1, 1);
        api.Report.Header.Device = Mouse;
        api.Report.Header.Type = 1;
        service.Process(WmInput, 1, 1);
        api.Report.Header.Type = 0;
        api.Report.Header.Size--;
        service.Process(WmInput, 1, 1);
        api.Report.Header.Size++;
        api.Readable = false;
        service.Process(WmInput, 1, 1);
        Assert.Equal(0, calls);
        Assert.Equal(1, api.NameReads);
    }

    [Fact]
    public void UnplugDisarmsTheTriggerUntilDeviceIsRevalidated()
    {
        var api = new FakeApi();
        using var service = new MacroTriggerService(api);
        int presses = 0, removed = 0;
        service.Disconnected += () => removed++;
        service.Button += (_, _) => presses++;
        service.SetMouse(Window, Link.Wireless);
        service.Process(WmDeviceChange, 1, Mouse);
        service.Process(WmDeviceChange, 2, Mouse + 1);
        service.Process(WmInput, 1, 1);
        Assert.Equal(1, presses);
        Assert.Equal(0, removed);
        service.Process(WmDeviceChange, 2, Mouse);
        service.Process(WmDeviceChange, 2, Mouse);
        service.Process(WmInput, 1, 1);
        Assert.Equal(1, presses);
        Assert.Equal(1, removed);
        Assert.Equal((nint.Zero, 1u), api.Registrations.Last());
        Assert.False(service.SetMouse(Window, Link.Wired));
        service.Process(WmInput, 1, 1);
        Assert.Equal(1, presses);
        api.Name = Cable;
        Assert.True(service.SetMouse(Window, Link.Wired));
        service.Process(WmInput, 1, 1);
        Assert.Equal(2, presses);
    }

    [Fact]
    public void DisconnectDetectedEvenBeforeFirstInput()
    {
        var api = new FakeApi();
        using var service = new MacroTriggerService(api);
        int removed = 0;
        service.Disconnected += () => removed++;
        Assert.True(service.SetMouse(Window, Link.Wireless));
        service.Process(WmDeviceChange, 2, Mouse);
        Assert.Equal(1, removed);
        Assert.Equal((nint.Zero, 1u), api.Registrations.Last());
    }

    [Fact]
    public void DuplicateReceiverIsRejectedOnEnumerationAndOnArrival()
    {
        var api = new FakeApi { Handles = [Mouse, Mouse + 1] };
        using var service = new MacroTriggerService(api);
        Assert.False(service.SetMouse(Window, Link.Wireless));
        api.Handles = [Mouse];
        Assert.True(service.SetMouse(Window, Link.Wireless));
        int disarmed = 0;
        service.Disconnected += () => disarmed++;
        service.Process(WmDeviceChange, 1, Mouse + 1);
        Assert.Equal(1, disarmed);
        Assert.Equal((nint.Zero, 1u), api.Registrations.Last());
    }

    [Fact]
    public void OccupiedOrInvalidCombinationDoesNotReplaceStopKey()
    {
        var api = new FakeApi();
        using var service = new MacroTriggerService(api);
        int stopped = 0;
        service.StopRequested += () => stopped++;
        Assert.True(service.SetHotkey(Window, "Ctrl+Shift+F11"));
        Assert.True(service.SetHotkey(Window, "Ctrl+Shift+F11"));
        var old = Assert.Single(api.Shortcuts);
        Assert.Equal((0x4006u, 0x7Au), old.Value);
        Assert.False(service.SetHotkey(Window, "Ctrl+Shift+F12"));
        api.Occupied = true;
        Assert.False(service.SetHotkey(Window, "Ctrl+Alt+F1"));
        service.Process(WmHotkey, old.Key, 0);
        Assert.Equal(1, stopped);
        api.Occupied = false;
        Assert.True(service.SetHotkey(Window, "Ctrl+Alt+F1"));
        var replacement = Assert.Single(api.Shortcuts);
        Assert.Equal((0x4003u, 0x70u), replacement.Value);
        service.Process(WmHotkey, old.Key, 0);
        Assert.Equal(1, stopped);
        service.Process(WmHotkey, replacement.Key, 0);
        Assert.Equal(2, stopped);
        service.ClearHotkey();
        Assert.Empty(api.Shortcuts);
        service.Process(WmHotkey, replacement.Key, 0);
        Assert.Equal(2, stopped);
    }

    [Fact]
    public void DisposeReleasesBothRegistrationsAndStopsRouting()
    {
        var api = new FakeApi();
        var service = new MacroTriggerService(api);
        service.SetMouse(Window, Link.Wireless);
        service.SetHotkey(Window, "Ctrl+Alt+F2");
        var id = Assert.Single(api.Shortcuts).Key;
        service.Dispose();
        service.Dispose();
        service.Process(WmInput, 0, 1);
        service.Process(WmHotkey, id, 0);
        Assert.Empty(api.Shortcuts);
        Assert.Equal(2, api.Registrations.Count);
        Assert.Equal((nint.Zero, 1u), api.Registrations.Last());
        Assert.Equal(1, api.NameReads);
        Assert.False(service.SetHotkey(Window, "Ctrl+Shift+F8"));
        Assert.False(service.SetMouse(Window, Link.Wireless));
    }

    [Fact]
    public void ReaderUsesRelativeRawFieldsAndFiltersWrongDeviceAndPlayback()
    {
        var api=new FakeApi();
        var session=new MouseTestSession(new(MouseTestKind.Dpi),"Device",System.Diagnostics.Stopwatch.Frequency);
        using var reader=new TestMouseReader(api,Mouse,session);
        Assert.Equal(12,(int)Marshal.OffsetOf<RawMouseReport.MouseData>("X"));
        Assert.Equal(16,(int)Marshal.OffsetOf<RawMouseReport.MouseData>("Y"));
        Assert.Equal(6,(int)Marshal.OffsetOf<RawMouseReport.MouseData>("Wheel"));
        reader.Start(Window);
        api.Report.Mouse=new(){X=3,Y=4};
        reader.Process(WmInput,0,1);
        api.Report.Header.Device=Mouse+1;
        reader.Process(WmInput,0,1);
        api.Report.Header.Device=Mouse;
        api.Report.Mouse.Extra=WindowsMacroInput.Mark;
        reader.Process(WmInput,0,1);
        api.Report.Mouse.Extra=0;
        reader.Process(WmDeviceChange,2,Mouse);
        reader.Process(WmInput,0,1);
        Assert.True(reader.Lost);
        Assert.Equal(5,session.Read(System.Diagnostics.Stopwatch.GetTimestamp()).Data.Dpi!.Counts);
        reader.Dispose();
        Assert.Equal((nint.Zero,1u),api.Registrations[^1]);
    }

    private sealed class FakeApi : IMacroTriggerNative
    {
        public RawMouseReport Report = new()
        {
            Header = new() { Size = RawMouseReport.ByteCount, Device = Mouse },
            Mouse = new() { ButtonFlags = 0x40 }
        };
        public string? Name = Receiver;
        public nint[] Handles = [Mouse];
        public bool Occupied;
        public int NameReads;
        public bool Readable = true;
        public List<(nint, uint)> Registrations { get; } = [];
        public Dictionary<int, (uint, uint)> Shortcuts { get; } = [];
        public bool RegisterShortcut(nint hwnd, int id, uint modifiers, uint key) =>
            !Occupied && Shortcuts.TryAdd(id, (modifiers, key));
        public bool UnregisterShortcut(nint hwnd, int id) => Shortcuts.Remove(id);
        public bool RegisterMouse(nint hwnd, uint flags)
        {
            Registrations.Add((hwnd, flags));
            return true;
        }
        public bool ReadMouse(nint rawInput, out RawMouseReport report)
        {
            report = Report;
            return Readable;
        }
        public IEnumerable<nint> MouseHandles() => Handles;
        public string? DeviceName(nint device)
        {
            NameReads++;
            return Name;
        }
    }
}
