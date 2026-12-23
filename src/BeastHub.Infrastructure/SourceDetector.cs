using Microsoft.Win32;

namespace BeastHub.Infrastructure;

public sealed record SourceSupport(string Name,string Status,string Formats,string Fields,string? Location=null);
public sealed record DetectedSource(SourceSupport Support,string? Path,string? Version);

public static class SourceDetector
{
    static string Lgs=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Logitech","Logitech Gaming Software","Profiles");
    static string Redragon=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "REDRAGON Gaming Mouse","MacroDB");
    public static readonly SourceSupport[] Matrix=[
        new("Beast Hub","Partial","bhprofile v1 · JSON v1","P D H B M L*"),
        new("Logitech G HUB","Partial","db · JSON","P D H B* M* L*",LauncherImport.GhubPath),
        new("Logitech Gaming Software","Partial","XML · DAT","P D H B* M",Lgs),
        new("Corsair iCUE","Partial","cueprofile · XML","P D M L*"),
        new("Razer Synapse","Partial","Macro XML","M"),
        new("WLMOUSE","Partial","Beast X Max · HID","P D H B"),
        new("SteelSeries GG","Experimental","db · JSON","P D H L*",LauncherImport.SteelPath),
        new("Rivalcfg","Experimental","device.json","P D H L*"),
        new("A4Tech Oscar","Experimental","AMC","M"),
        new("Redragon","Experimental","MSMACRO · 2","M",Redragon),
        ..new[]{"Logitech Onboard Memory Manager","Razer Synapse 3 / 4 · Profiles","SteelSeries Engine",
            "WLMOUSE Web Hub","Pulsar Fusion","LAMZU Software","LAMZU Web Driver","ATK HUB","VXE / VGN V HUB",
            "ASUS Armoury Crate","HyperX NGENUITY","Glorious CORE","ZOWIE","ROCCAT Swarm","Turtle Beach Swarm II",
            "Cooler Master MasterPlus+","Endgame Gear","Finalmouse XPanel"}.Select(n=>new SourceSupport(n,"Unsupported","—","—"))
    ];

    public static DetectedSource[] Scan()
    {
        var versions=new Dictionary<string,string>();
        foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
        foreach(var sub in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"})
        {
            try
            {
                using var root=hive.OpenSubKey(sub);
                foreach(var name in root?.GetSubKeyNames()??[])
                {
                    using var app=root!.OpenSubKey(name);
                    if(app?.GetValue("DisplayName") is not string title)continue;
                    var match=Matrix.FirstOrDefault(s=>title.StartsWith(s.Name,StringComparison.OrdinalIgnoreCase));
                    if(match!=null)versions[match.Name]=app.GetValue("DisplayVersion") as string??"—";
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException) {}
        }
        var legacy=Path.ChangeExtension(LauncherImport.GhubPath,".json");
        var files=File.Exists(legacy)?new[]{new DetectedSource(Matrix[1] with {Name="G HUB · JSON"},legacy,null)}:[];
        return Matrix.Select(s=>new DetectedSource(s,
            File.Exists(s.Location) || Directory.Exists(s.Location)?s.Location:null,versions.GetValueOrDefault(s.Name)))
            .Where(s=>s.Path!=null || s.Version!=null && s.Support.Name!="Beast Hub").Concat(files).ToArray();
    }
}
