using System.Runtime.InteropServices;
using System.Text;

namespace BeastHub.Devices;

internal static class UsbDescription
{
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Format; public uint Id; }

    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_DevNode_PropertyW(uint node,ref PropertyKey key,out uint type,
        [Out] byte[] value,ref uint size,uint flags);

    public static string? Read(string path)
    {
        if(!path.StartsWith(@"\\?\HID#",StringComparison.OrdinalIgnoreCase)) return null;
        int end=path.IndexOf("#{",StringComparison.Ordinal);
        if(end<=4 || CM_Locate_DevNodeW(out var node,path[4..end].Replace('#','\\'),0)!=0) return null;
        // Only walk from the HID interface to its USB function / composite device.
        var key=new PropertyKey { Format=new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),Id=4 };
        var bytes=new byte[512];
        for(int i=0;i<3;i++)
        {
            uint size=(uint)bytes.Length;
            if(CM_Get_DevNode_PropertyW(node,ref key,out var type,bytes,ref size,0)==0 && type==18 && size>2)
                return Encoding.Unicode.GetString(bytes,0,(int)size).TrimEnd('\0');
            if(CM_Get_Parent(out var next,node,0)!=0) break;
            node=next;
        }
        return null;
    }
}
