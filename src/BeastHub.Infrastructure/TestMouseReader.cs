using System.Diagnostics;
using BeastHub.Core;

namespace BeastHub.Infrastructure;

public sealed class TestMouseReader : IDisposable
{
    readonly IMacroTriggerNative native;
    readonly nint device;
    readonly MouseTestSession session;
    bool registered;
    public volatile bool Lost;
    public TestMouseReader(nint device,MouseTestSession session):this(new WindowsTriggerNative(),device,session) {}
    internal TestMouseReader(IMacroTriggerNative native,nint device,MouseTestSession session)
    {
        this.native=native;
        this.device=device;
        this.session=session;
    }

    // Only the UI keeps this list. Hardware paths never enter the results.
    public static (nint Handle,string Path)[] Enumerate()
    {
        var reader=new WindowsTriggerNative();
        return reader.MouseHandles().Where(h=>h!=0)
            .Select(h=>(h,reader.DeviceName(h)??"")).Where(x=>x.Item2.Length>0).ToArray();
    }

    public void Start(nint hwnd)
    {
        if(hwnd==0 || device==0 || !native.MouseHandles().Contains(device) ||
            !native.RegisterMouse(hwnd,0x0100|0x2000))throw new IOException("Mouse unavailable.");
        registered=true;
        session.Begin(Stopwatch.GetTimestamp());
    }

    public void Process(int message,nint w,nint l)
    {
        if(!registered || Lost)return;
        if(message==0xFE && w==2 && l==device){Lost=true;return;}
        if(message!=0xFF)return;
        long ticks=Stopwatch.GetTimestamp();
        if(!native.ReadMouse(l,out var report) || report.Header.Device!=device ||
            report.Header.Type!=0 || report.Header.Size!=RawMouseReport.ByteCount ||
            report.Mouse.Extra==WindowsMacroInput.Mark)return;
        ref var mouse=ref report.Mouse;
        session.Feed(ticks,new(mouse.X,mouse.Y,mouse.ButtonFlags,mouse.Wheel,(mouse.Flags&1)!=0));
    }
    public void Dispose()
    {
        if(registered)native.RegisterMouse(0,1);
        registered=false;
    }
}
