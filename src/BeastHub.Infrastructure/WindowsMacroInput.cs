using System.ComponentModel;
using System.Runtime.InteropServices;
using BeastHub.Core;

namespace BeastHub.Infrastructure;

/// <summary>Documented Win32 input only. Windows enforces UIPI and focus restrictions.</summary>
public sealed class WindowsMacroInput : IMacroInput
{
    // Both RAWMOUSE.ulExtraInformation and GetMessageExtraInfo can carry this tag.
    public const uint Mark = 0x42485542;
    private const uint MapVkToScanEx = 4;
    private const uint KeyExtended = 0x0001, KeyUp = 0x0002;
    private const uint MouseMove = 0x0001, MouseWheel = 0x0800;
    private const uint LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010;
    private const uint MiddleDown = 0x0020, MiddleUp = 0x0040, SideDown = 0x0080, SideUp = 0x0100;
    private static readonly int PacketSize = Marshal.SizeOf<Packet>();

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    public nint TargetWindow
    {
        get
        {
            nint hwnd=GetForegroundWindow();
            return hwnd!=0 && GetWindowThreadProcessId(hwnd,out uint pid)!=0 && pid!=Environment.ProcessId ? hwnd : 0;
        }
    }

    public bool IsDown(MacroAction down)
    {
        int key = down.Type switch
        {
            MacroActionType.KeyDown => down.Value,
            MacroActionType.MouseDown => down.Value switch
            {
                0 => 0x01, 1 => 0x02, 2 => 0x04, 3 => 0x05, 4 => 0x06,
                _ => throw new ArgumentOutOfRangeException(nameof(down))
            },
            _ => throw new ArgumentOutOfRangeException(nameof(down))
        };
        return GetAsyncKeyState(key) < 0;
    }

    public void Send(MacroAction action)
    {
        var scan = action.Type is MacroActionType.KeyDown or MacroActionType.KeyUp
            ? MapVirtualKeyW((uint)action.Value, MapVkToScanEx) : 0;
        var packet = Encode(action, scan);
        if (SendInput(1, in packet, PacketSize) != 1)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows rejected macro input.");
    }

    internal static Packet Encode(MacroAction action, uint scan = 0)
    {
        MacroValidator.Validate(action);
        if (action.Type is MacroActionType.KeyDown or MacroActionType.KeyUp)
        {
            // wVk controls the key. A mapped E0 prefix identifies an extended key.
            uint flags = (scan & 0xFF00) == 0xE000 ? KeyExtended : 0;
            if (action.Type == MacroActionType.KeyUp) flags |= KeyUp;
            return new Packet
            {
                Type = 1,
                Data = new Payload
                {
                    Keyboard = new KeyData
                    {
                        Key = (ushort)action.Value, Scan = (ushort)(scan & 0xFF), Flags = flags, ExtraInfo = Mark
                    }
                }
            };
        }

        var mouse = new MouseData { ExtraInfo = Mark };
        switch (action.Type)
        {
            case MacroActionType.MouseMove:
                mouse.Flags = MouseMove;
                mouse.X = action.X;
                mouse.Y = action.Y;
                break;
            case MacroActionType.MouseWheel:
                mouse.Flags = MouseWheel;
                mouse.Data = unchecked((uint)action.Value);
                break;
            case MacroActionType.MouseDown:
            case MacroActionType.MouseUp:
                bool down = action.Type == MacroActionType.MouseDown;
                mouse.Flags = action.Value switch
                {
                    0 => down ? LeftDown : LeftUp,
                    1 => down ? RightDown : RightUp,
                    2 => down ? MiddleDown : MiddleUp,
                    3 or 4 => down ? SideDown : SideUp,
                    _ => throw new ArgumentOutOfRangeException(nameof(action))
                };
                if (action.Value >= 3) mouse.Data = (uint)(action.Value - 2);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
        return new Packet { Type = 0, Data = new Payload { Mouse = mouse } };
    }

    // INPUT contains an aligned union. Native pointer alignment places Payload
    // at byte 8 on x64, with a total size of 40 bytes (offset 4, size 28 on x86).
    [StructLayout(LayoutKind.Sequential)]
    internal struct Packet
    {
        public uint Type;
        public Payload Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct Payload
    {
        [FieldOffset(0)] public MouseData Mouse;
        [FieldOffset(0)] public KeyData Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyData
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseData
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, in Packet packet, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
