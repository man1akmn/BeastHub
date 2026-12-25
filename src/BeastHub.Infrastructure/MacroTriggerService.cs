using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using BeastHub.Core;

[assembly: InternalsVisibleTo("BeastHub.Infrastructure.Tests")]
[assembly: InternalsVisibleTo("BeastHub.Smoke")]

namespace BeastHub.Infrastructure;

/// <summary>
/// Runs on the thread that owns the application's native event window. The caller
/// must still invoke DefWindowProc for WM_INPUT and dispose before destroying HWND.
/// </summary>
public sealed class MacroTriggerService : IDisposable
{
    private const int WmHotkey = 0x0312, WmInput = 0x00FF, WmDeviceChange = 0x00FE;
    private const uint ModCtrl = 2, ModShift = 4, ModAlt = 1, NoRepeat = 0x4000;
    private const uint InputSink = 0x0100, DeviceNotify = 0x2000, Remove = 0x0001;
    private readonly IMacroTriggerNative native;
    private nint hotkeyWindow, mouseWindow, device;
    private Link link;
    private int hotkeyId;
    private string? hotkey;
    private bool disposed;

    public event Action<int, bool>? Button;
    public event Action? StopRequested;
    public event Action? Disconnected;

    public MacroTriggerService() : this(new WindowsTriggerNative()) { }
    internal MacroTriggerService(IMacroTriggerNative native) => this.native = native;

    public static string[] ConnectedMousePaths()
    {
        var reader = new WindowsTriggerNative();
        return reader.MouseHandles().Select(reader.DeviceName).OfType<string>()
            .Where(s=>s.StartsWith(@"\\?\HID#",StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public bool SetHotkey(nint hwnd, string shortcut)
    {
        if (disposed || hwnd == 0 || !MacroValidator.TryParseShortcut(shortcut, out var withShift, out var key))
            return false;
        if (hotkeyWindow == hwnd && hotkey == shortcut) return true;

        // Windows keeps both registrations if a second shortcut reuses the same ID.
        // Reserve the replacement first so a conflict leaves the previous stop key working.
        int nextId = hotkeyId == 0x4248 ? 0x4249 : 0x4248;
        uint modifiers = NoRepeat | ModCtrl | (withShift ? ModShift : ModAlt);
        if (!native.RegisterShortcut(hwnd, nextId, modifiers, (uint)key)) return false;
        if (hotkeyWindow != 0 && !native.UnregisterShortcut(hotkeyWindow, hotkeyId))
        {
            native.UnregisterShortcut(hwnd, nextId);
            return false;
        }
        hotkeyWindow = hwnd;
        hotkeyId = nextId;
        hotkey = shortcut;
        return true;
    }

    public void ClearHotkey()
    {
        if (hotkeyWindow != 0) native.UnregisterShortcut(hotkeyWindow, hotkeyId);
        hotkeyWindow = 0;
        hotkey = null;
    }

    /// <summary>Supply only the link reported by a verified, ready mouse.</summary>
    public bool SetMouse(nint hwnd, Link connection)
    {
        if (disposed) return false;
        if (connection is not (Link.Wireless or Link.Wired) || hwnd == 0)
            return DisableMouse() && connection == Link.Disconnected;
        if (mouseWindow == hwnd && link == connection && device != 0) return true;
        if (mouseWindow != hwnd && !native.RegisterMouse(hwnd, InputSink | DeviceNotify))
        {
            DisableMouse();
            return false;
        }
        mouseWindow = hwnd;
        // Establish the exact handle now so removal is recognized before any clicks.
        // A second receiver with identical IDs makes the target ambiguous.
        nint selected = 0;
        foreach (var handle in native.MouseHandles())
        {
            if (handle == 0 || !MatchDevice(handle, connection)) continue;
            if (selected != 0) { selected = 0; break; }
            selected = handle;
        }
        if (selected == 0)
        {
            DisableMouse();
            return false;
        }
        device = selected;
        link = connection;
        return true;
    }

    private bool DisableMouse()
    {
        device = 0;
        link = Link.Disconnected;
        if (mouseWindow != 0 && !native.RegisterMouse(0, Remove)) return false;
        mouseWindow = 0;
        return true;
    }

    public void Process(int message, nint wParam, nint lParam)
    {
        if (disposed) return;
        if (message == WmHotkey && hotkeyWindow != 0 && wParam == hotkeyId)
        {
            StopRequested?.Invoke();
            return;
        }
        if (link == Link.Disconnected || lParam == 0) return;
        if (message == WmDeviceChange)
        {
            bool duplicate = wParam == 1 && device != lParam && MatchDevice(lParam, link);
            if (duplicate || (wParam == 2 && device == lParam))
            {
                DisableMouse();
                Disconnected?.Invoke();
            }
            return;
        }
        if (message != WmInput || !native.ReadMouse(lParam, out var report)) return;
        // Mouse reports can arrive at 8 kHz. Ignore motion, wheel and primary clicks
        // immediately, without allocations or requesting device names for every packet.
        var flags = report.Mouse.ButtonFlags;
        if ((flags & 0x03F0) == 0 || report.Mouse.Extra == WindowsMacroInput.Mark ||
            report.Header.Type != 0 || report.Header.Size != RawMouseReport.ByteCount ||
            report.Header.Device != device) return;

        // RAWMOUSE uses successive DOWN/UP bit pairs for middle, XBUTTON1 and XBUTTON2.
        for (int bit = 4; bit <= 9 && device == report.Header.Device; bit++)
            if ((flags & (1 << bit)) != 0) Button?.Invoke(bit / 2, (bit & 1) == 0);
    }

    private bool MatchDevice(nint handle, Link connection)
    {
        var prefix = connection == Link.Wireless
            ? @"\\?\HID#VID_36A7&PID_A880&MI_00#"
            : @"\\?\HID#VID_36A7&PID_A881&MI_00#";
        return native.DeviceName(handle)?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true;
    }

    public void Dispose()
    {
        if (disposed) return;
        ClearHotkey();
        DisableMouse();
        disposed = true;
    }
}

internal interface IMacroTriggerNative
{
    bool RegisterShortcut(nint hwnd, int id, uint modifiers, uint key);
    bool UnregisterShortcut(nint hwnd, int id);
    bool RegisterMouse(nint hwnd, uint flags);
    IEnumerable<nint> MouseHandles();
    bool ReadMouse(nint rawInput, out RawMouseReport report);
    string? DeviceName(nint device);
}

[StructLayout(LayoutKind.Sequential)]
internal struct RawMouseReport
{
    internal static readonly uint ByteCount = (uint)Marshal.SizeOf<RawMouseReport>();
    internal static readonly uint HeaderSize = (uint)Marshal.SizeOf<InputHeader>();
    internal InputHeader Header;
    internal MouseData Mouse;

    [StructLayout(LayoutKind.Sequential)]
    internal struct InputHeader
    {
        internal uint Type, Size;
        internal nint Device, WParam;
    }

    // RAWMOUSE layout including its aligned ulButtons union.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct MouseData
    {
        [FieldOffset(0)] internal ushort Flags;
        [FieldOffset(4)] internal ushort ButtonFlags;
        [FieldOffset(6)] internal short Wheel;
        [FieldOffset(12)] internal int X;
        [FieldOffset(16)] internal int Y;
        [FieldOffset(20)] internal uint Extra;
    }
}

internal sealed class WindowsTriggerNative : IMacroTriggerNative
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDeviceList
    {
        internal nint Device;
        internal uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        internal ushort UsagePage, Usage;
        internal uint Flags;
        internal nint Target;
    }

    public bool RegisterShortcut(nint hwnd, int id, uint modifiers, uint key) =>
        RegisterHotKey(hwnd, id, modifiers, key);

    public bool UnregisterShortcut(nint hwnd, int id) => UnregisterHotKey(hwnd, id);

    public bool RegisterMouse(nint hwnd, uint flags)
    {
        // Generic Desktop / Mouse. Keep normal mouse messages in all applications.
        var mouse = new RawInputDevice { UsagePage = 1, Usage = 2, Flags = flags, Target = hwnd };
        return RegisterRawInputDevices(in mouse, 1, (uint)Marshal.SizeOf<RawInputDevice>());
    }

    public bool ReadMouse(nint rawInput, out RawMouseReport report)
    {
        const uint ridInput = 0x10000003;
        uint size = RawMouseReport.ByteCount;
        return GetRawInputData(rawInput, ridInput, out report, ref size, RawMouseReport.HeaderSize)
            == RawMouseReport.ByteCount;
    }

    public IEnumerable<nint> MouseHandles()
    {
        uint count = 0, size = (uint)Marshal.SizeOf<RawInputDeviceList>();
        if (GetRawInputDeviceList(null, ref count, size) != 0 || count is 0 or > 4096) yield break;
        var devices = new RawInputDeviceList[count];
        uint found = GetRawInputDeviceList(devices, ref count, size);
        if (found > devices.Length) yield break;
        for (int i = 0; i < found; i++)
            if (devices[i].Type == 0) yield return devices[i].Device;
    }

    public string? DeviceName(nint device)
    {
        const uint ridDeviceName = 0x20000007;
        uint chars = 0;
        if (GetRawInputDeviceInfoW(device, ridDeviceName, null, ref chars) != 0 || chars is 0 or > 4096)
            return null;
        var path = new StringBuilder((int)chars);
        return GetRawInputDeviceInfoW(device, ridDeviceName, path, ref chars) == uint.MaxValue
            ? null : path.ToString();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(in RawInputDevice device, uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputDeviceList([Out] RawInputDeviceList[]? list, ref uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint rawInput, uint command, out RawMouseReport report,
        ref uint size, uint headerSize);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetRawInputDeviceInfoW(nint device, uint command,
        [Out] StringBuilder? path, ref uint chars);
}
