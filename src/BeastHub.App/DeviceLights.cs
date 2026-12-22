using Windows.Devices.Enumeration;
using Windows.Devices.Lights;

namespace BeastHub.App;

internal sealed record DeviceLights(LampArray Array, int[] Zones)
{
    public static async Task<DeviceLights?> Find(MouseIdentity mouse)
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,26100) || mouse.IsMax || mouse.Artwork is "superstrike" or "superlight2") return null;
        var ids=mouse.Id.Split(':');
        var matches=(await DeviceInformation.FindAllAsync(LampArray.GetDeviceSelector()))
            .Where(d=>d.Id.Contains($"VID_{ids[0]}&PID_{ids[1]}",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(matches.Length!=1) return null;
        var array=await LampArray.FromIdAsync(matches[0].Id);
        if(array is not { IsAvailable:true, LampArrayKind:LampArrayKind.Mouse }) return null;
        var zones=Enumerable.Range(0,array.LampCount).Where(i=>
        {
            var lamp=array.GetLampInfo(i);
            return lamp.RedLevelCount>1 && lamp.BlueLevelCount>1 && lamp.GreenLevelCount>1 &&
                (lamp.Purposes & (LampPurposes.Accent|LampPurposes.Branding|LampPurposes.Illumination))!=0 &&
                !lamp.Purposes.HasFlag(LampPurposes.Status);
        }).ToArray();
        return zones.Length==0?null:new(array,zones);
    }

    public void Set(int rgb)
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,26100) || !Array.IsAvailable) throw new InvalidOperationException();
        var color=Windows.UI.Color.FromArgb(255,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        Array.SetColorsForIndices(Enumerable.Repeat(color,Zones.Length).ToArray(),Zones);
    }
}
