using HidSharp;
using System.Text.RegularExpressions;

namespace BeastHub.Devices;

// Identity and artwork never grant permission to send vendor commands.
public sealed record MouseIdentity(string Id, string Brand, string Model, string? Artwork = null)
{
    public bool IsMax => Id is "36A7:A880" or "36A7:A881";
    public static MouseIdentity Max => new("36A7:A880","WLMOUSE","BEAST X MAX");
}

public static class MouseCatalog
{
    static readonly Dictionary<string,(string Name,string Folder)> Models = new()
    {
        ["A864"]=("HUAN","WLX_HUAN"), ["A859"]=("HUAN M","WLX_HUANM"),
        ["A867"]=("BEAST MIAO","WLX_MIAO"), ["A873"]=("STRIDER","WLX_STRIDER"),
        ["A875"]=("YING","WL_YING"), ["A879"]=("SWORD X","WL_SWORD_X"),
        ["A886"]=("BEAST X MINI","WL"), ["A869"]=("BEAST X MINI PRO","WL_MINI_PRO"),
        ["A881"]=("BEAST X MAX","WLX_MAX"), ["A884"]=("BEAST X","WLX_EID"),
        ["A871"]=("BEAST X PRO","WL_X_PRO"), ["A861"]=("BEAST G","WL_G"),
        ["A857"]=("BEAST X V2","WL_X_V2")
    };
    static readonly Dictionary<string,string> Receivers=new()
    {
        ["A866"]="A867",["A872"]="A873",["A874"]="A875",["A878"]="A879",
        ["A885"]="A886",["A868"]="A869",["A880"]="A881",["A883"]="A884",
        ["A870"]="A871",["A860"]="A861",["A856"]="A857"
    };

    static string Clean(string? text) => new string((text??"").Where(c=>!char.IsControl(c) &&
        char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(48).ToArray()).Trim();

    public static MouseIdentity? Identify(string path, string? vendor=null, string? product=null)
    {
        var match=Regex.Match(path.ToUpperInvariant(),@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&|#|$)");
        if(!match.Success) return null;
        string vid=match.Groups[1].Value, pid=match.Groups[2].Value, id=vid+":"+pid;
        var reported=Clean(product);
        if((id=="320F:5055" && reported.Contains("Rainy",StringComparison.OrdinalIgnoreCase)) ||
            reported.Contains("keyboard",StringComparison.OrdinalIgnoreCase)) return null;
        if(vid=="36A7")
        {
            if(pid=="A882") return new(id,"WLMOUSE","1K Receiver");
            if(pid=="A863") return new(id,"WLMOUSE","HUAN / HUAN M Receiver");
            if(Models.TryGetValue(Receivers.GetValueOrDefault(pid,pid),out var model))
                return new(id,"WLMOUSE",model.Name,model.Folder);
        }
        var brand=vid switch { "046D"=>"Logitech", "1532"=>"Razer","36A7"=>"WLMOUSE",
            "1038"=>"SteelSeries","1B1C"=>"Corsair", _=>Clean(vendor) };
        var name=reported;
        if(vid=="046D")
        {
            var key=Regex.Replace(name.ToUpperInvariant(),"[^A-Z0-9]","");
            if(key.Contains("PROX2SUPERSTRIKE")) return new(id,brand,"PRO X2 SUPERSTRIKE","superstrike");
            if(Regex.IsMatch(key,"PROXSUPERLIGHT2($|GAMINGMOUSE|WIRELESS)"))
                return new(id,brand,"PRO X SUPERLIGHT 2","superlight2");
        }
        return new(id,brand.Length>0?brand:"USB HID",name.Length>0?name:id);
    }

    public static MouseIdentity[] Discover(IEnumerable<string> paths)
    {
        var devices=DeviceList.Local.GetHidDevices().ToArray();
        var result=new List<MouseIdentity>();
        foreach(var path in paths)
        {
            var hid=devices.FirstOrDefault(d=>path.Equals(d.DevicePath,StringComparison.OrdinalIgnoreCase));
            string? vendor=null, product=null;
            try { product=hid?.GetProductName(); vendor=hid?.GetManufacturer(); }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
            var bus=UsbDescription.Read(path);
            if(!string.IsNullOrWhiteSpace(bus) && (string.IsNullOrWhiteSpace(product) || bus.Contains("Rainy",StringComparison.OrdinalIgnoreCase) ||
                product.Contains("receiver",StringComparison.OrdinalIgnoreCase))) product=bus;
            if(Identify(path,vendor,product) is { } item) result.Add(item);
        }
        return result.Distinct().OrderByDescending(x=>x.IsMax).ThenByDescending(x=>x.Artwork!=null)
            .ThenBy(x=>x.Id).ToArray();
    }
}
